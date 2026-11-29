using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;

internal static class AudioStudioCableChecks
{
    private const int Rate = 48000;
    private const int LeftHz = 700, RightHz = 1300;
    private const string RenderName = "Bread Clip Lab Render";
    private const string CaptureName = "Bread Clip Lab Capture";

    internal static void ListEndpoints()
    {
        using var enumerator = new MMDeviceEnumerator();
        var found = false;
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
        {
            using (device)
            {
                if (!IsLabEndpoint(device, DataFlow.Render, RenderName) &&
                    !IsLabEndpoint(device, DataFlow.Capture, CaptureName))
                    continue;

                Console.WriteLine($"{device.DataFlow}: \"{device.ID}\"");
                found = true;
            }
        }

        if (!found)
            Console.WriteLine("No active Bread Clip lab endpoints found.");
    }

    private static bool IsLabEndpoint(MMDevice device, DataFlow flow, string name) =>
        device.DataFlow == flow && device.State == DeviceState.Active &&
        device.FriendlyName.Equals(name, StringComparison.Ordinal);

    internal static async Task RunAsync(string renderId, string captureId)
    {
        using var endpoints = new MMDeviceEnumerator();
        using var render = endpoints.GetDevice(renderId);
        using var input = endpoints.GetDevice(captureId);
        if (!IsLabEndpoint(render, DataFlow.Render, RenderName) ||
            !IsLabEndpoint(input, DataFlow.Capture, CaptureName))
            throw new InvalidOperationException($"Select the active {RenderName} and {CaptureName} lab endpoints explicitly.");

        using var capture = new WasapiCapture(input, true, 50);
        var format = capture.WaveFormat;
        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        if (format.SampleRate != Rate || format.Channels != 2 ||
            !(isFloat || format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16))
            throw new NotSupportedException("The lab capture format must be 48 kHz stereo PCM16 or float32.");

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var played = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var buffer = new byte[format.AverageBytesPerSecond * 10];
        var offset = 0;
        var full = false;
        var gate = new object();
        capture.DataAvailable += (_, args) =>
        {
            lock (gate)
            {
                if (args.BytesRecorded > buffer.Length - offset) { full = true; return; }
                args.Buffer.AsSpan(0, args.BytesRecorded).CopyTo(buffer.AsSpan(offset));
                offset += args.BytesRecorded;
            }
        };
        capture.RecordingStopped += (_, args) => Complete(stopped, args.Exception);

        var tone = Signal();
        using var source = new RawSourceWaveStream(new MemoryStream(tone, writable: false), new WaveFormat(Rate, 16, 2));
        using var player = new WasapiOut(render, AudioClientShareMode.Shared, true, 50);
        player.PlaybackStopped += (_, args) => Complete(played, args.Exception);
        player.Init(source);
        capture.StartRecording();
        int tailOffset;
        try
        {
            await Task.Delay(250);
            player.Play();
            await played.Task.WaitAsync(TimeSpan.FromSeconds(8));
            player.Stop();
            await Task.Delay(250); // Leave room for Audio Client and cable buffers to drain.
            lock (gate) tailOffset = offset;
            await Task.Delay(750);
        }
        finally
        {
            capture.StopRecording();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        if (full || tailOffset % format.BlockAlign != 0 || offset % format.BlockAlign != 0)
            throw new InvalidDataException("Capture exceeded its bound or contained a partial frame.");

        Validate(buffer.AsSpan(0, offset), tailOffset, isFloat);
        Console.WriteLine("PASS explicit WASAPI lab endpoints carried both tones in the correct channels and went quiet after playback stopped.");
    }

    private static void Complete(TaskCompletionSource completion, Exception? error)
    {
        if (error is null) completion.TrySetResult();
        else completion.TrySetException(error);
    }

    private static byte[] Signal(bool swapped = false)
    {
        var data = new byte[Rate * 2 * 4];
        for (var frame = 0; frame < Rate * 2; frame++)
        {
            Write(frame, 0, swapped ? RightHz : LeftHz);
            Write(frame, 1, swapped ? LeftHz : RightHz);
        }
        return data;

        void Write(int frame, int channel, int hz) =>
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(frame * 4 + channel * 2, 2),
                (short)Math.Round(3200 * Math.Sin(2 * Math.PI * hz * frame / Rate)));
    }

    private static void Validate(ReadOnlySpan<byte> capture, int tailOffset, bool isFloat)
    {
        var sampleBytes = isFloat ? 4 : 2;
        var stride = 2 * sampleBytes;
        var block = Rate / 4 * stride;
        var consecutive = 0;
        var established = false;
        for (var start = 0; start + block <= tailOffset; start += block)
        {
            var part = capture.Slice(start, block);
            var left = Tone(part, 0, LeftHz, isFloat);
            var right = Tone(part, 1, RightHz, isFloat);
            var isolated = left > .02 && right > .02 &&
                Tone(part, 0, RightHz, isFloat) < left / 10 &&
                Tone(part, 1, LeftHz, isFloat) < right / 10;
            consecutive = isolated ? consecutive + 1 : 0;
            established |= consecutive >= 3;
        }
        if (!established) throw new InvalidDataException("Three consecutive blocks of isolated stereo signal were not captured.");
        var tail = capture[tailOffset..];
        if (tail.Length < block) throw new InvalidDataException("Not enough captured PCM followed render stop.");
        for (var i = 0; i < tail.Length; i += sampleBytes)
            if (!(Math.Abs(Read(tail[i..], isFloat)) <= .003))
                throw new InvalidDataException("The capture endpoint did not settle to silence.");
    }

    private static double Tone(ReadOnlySpan<byte> data, int channel, int hz, bool isFloat)
    {
        var sampleBytes = isFloat ? 4 : 2;
        var stride = sampleBytes * 2;
        var frames = data.Length / stride;
        var angle = 2 * Math.PI * hz / Rate;
        double real = 0, imaginary = 0;
        for (var frame = 0; frame < frames; frame++)
        {
            var sample = Read(data[(frame * stride + channel * sampleBytes)..], isFloat);
            real += sample * Math.Cos(angle * frame);
            imaginary += sample * Math.Sin(angle * frame);
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / frames;
    }

    private static float Read(ReadOnlySpan<byte> data, bool isFloat) => isFloat
        ? BinaryPrimitives.ReadSingleLittleEndian(data)
        : BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f;

    internal static void SelfTest()
    {
        var signal = Signal();
        var valid = new byte[signal.Length + Rate * 4];
        signal.CopyTo(valid, 0);
        Validate(valid, signal.Length, false);
        var floats = new byte[valid.Length * 2];
        for (var i = 0; i < valid.Length; i += 2)
            BinaryPrimitives.WriteSingleLittleEndian(floats.AsSpan(i * 2, 4), Read(valid.AsSpan(i), false));
        Validate(floats, signal.Length * 2, true);
        Reject(valid.AsSpan(0, signal.Length), signal.Length);
        Signal(swapped: true).CopyTo(valid, 0);
        Reject(valid, signal.Length);
        signal.CopyTo(valid, 0);
        signal.AsSpan(0, Rate * 4).CopyTo(valid.AsSpan(signal.Length));
        Reject(valid, signal.Length);
        Console.WriteLine("PASS cable signal analysis accepts isolated PCM16/float and rejects swapped channels, missing tail and stale audio.");
    }

    private static void Reject(ReadOnlySpan<byte> data, int tailOffset)
    {
        try { Validate(data, tailOffset, false); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid cable signal passed the fixture.");
    }
}
