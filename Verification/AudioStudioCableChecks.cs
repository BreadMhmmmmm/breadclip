using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;

internal static class AudioStudioCableChecks
{
    private const int Rate = 48000;
    private static readonly (int Left, int Right) First = (700, 1300);
    private static readonly (int Left, int Right) Second = (900, 1700);
    private const string RenderName = "Bread Clip Lab Render";
    private const string CaptureName = "Bread Clip Lab Capture";
    private const string WindowsRenderName = "Speakers (Bread Clip Lab Cable)";
    private const string WindowsCaptureName = "Microphone Array (Bread Clip Lab Cable)";

    internal static void ListEndpoints()
    {
        using var enumerator = new MMDeviceEnumerator();
        var found = false;
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
        {
            using (device)
            {
                if (!IsLabEndpoint(device, DataFlow.Render, RenderName, WindowsRenderName) &&
                    !IsLabEndpoint(device, DataFlow.Capture, CaptureName, WindowsCaptureName))
                    continue;

                Console.WriteLine($"{device.DataFlow}: \"{device.ID}\"");
                found = true;
            }
        }

        if (!found)
            Console.WriteLine("No active Bread Clip lab endpoints found.");
    }

    private static bool IsLabEndpoint(MMDevice device, DataFlow flow, string name, string windowsName) =>
        device.DataFlow == flow && device.State == DeviceState.Active &&
        (device.FriendlyName.Equals(name, StringComparison.Ordinal) || device.FriendlyName.Equals(windowsName, StringComparison.Ordinal));

    internal static void ListDefaults()
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        foreach (var role in Enum.GetValues<Role>())
        {
            try
            {
                using var device = enumerator.GetDefaultAudioEndpoint(flow, role);
                Console.WriteLine($"{flow} {role}: {device.ID} ({device.FriendlyName})");
            }
            catch (System.Runtime.InteropServices.COMException error) when (error.HResult == unchecked((int)0x80070490))
            {
                Console.WriteLine($"{flow} {role}: no default");
            }
        }
    }

    internal static void ProbeRender(string renderId)
    {
        using var endpoints = new MMDeviceEnumerator();
        using var render = endpoints.GetDevice(renderId);
        if (!IsLabEndpoint(render, DataFlow.Render, RenderName, WindowsRenderName))
            throw new ArgumentException("Select the active lab render endpoint.");

        foreach (var (name, flags, duration, useMix) in new[]
        {
            ("shared mix polling", AudioClientStreamFlags.None, 0L, true),
            ("shared mix event", AudioClientStreamFlags.EventCallback, 0L, true),
            ("PCM16 event with conversion", AudioClientStreamFlags.EventCallback |
                AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality, 500000L, false)
        })
        {
            using var client = render.AudioClient;
            var format = useMix ? client.MixFormat : new WaveFormat(Rate, 16, 2);
            try
            {
                client.Initialize(AudioClientShareMode.Shared, flags, duration, 0, format, Guid.Empty);
                Console.WriteLine($"{name}: accepted {format}");
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or IOException)
            {
                Console.WriteLine($"{name}: 0x{error.HResult:X8} ({format})");
            }
        }
    }

    internal static async Task RunAsync(string renderId, string captureId, bool sustained = false)
    {
        using var endpoints = new MMDeviceEnumerator();
        using var render = endpoints.GetDevice(renderId);
        using var input = endpoints.GetDevice(captureId);
        if (!IsLabEndpoint(render, DataFlow.Render, RenderName, WindowsRenderName) ||
            !IsLabEndpoint(input, DataFlow.Capture, CaptureName, WindowsCaptureName))
            throw new InvalidOperationException($"Select the active {RenderName} and {CaptureName} lab endpoints explicitly.");

        if (sustained)
        {
            const int seconds = 60;
            await CheckPassAsync(render, input, First, Second, seconds);
            Console.WriteLine($"PASS {seconds}-second WASAPI signal preserved stereo continuity and quiet lead and tail.");
            return;
        }

        await CheckPassAsync(render, input, First, Second);
        await CheckPassAsync(render, input, Second, First);
        Console.WriteLine("PASS both WASAPI runs preserved stereo and stayed quiet before playback and after stop.");
    }

    private static async Task CheckPassAsync(
        MMDevice render, MMDevice input, (int Left, int Right) tones, (int Left, int Right) other, int seconds = 2)
    {
        using var capture = new WasapiCapture(input, true, 50);
        var format = capture.WaveFormat;
        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        if (format.SampleRate != Rate || format.Channels != 2 ||
            !(isFloat || format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16))
            throw new NotSupportedException("The lab capture format must be 48 kHz stereo PCM16 or float32.");

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var played = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var leadCaptured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var minimumLeadBytes = format.AverageBytesPerSecond / 10;
        var buffer = new byte[format.AverageBytesPerSecond * (seconds + 8)];
        var offset = 0;
        var full = false;
        long playbackRequestQpc = 0;
        long firstAudibleCallbackQpc = 0;
        var sampleBytes = format.BitsPerSample / 8;
        var gate = new object();
        capture.DataAvailable += (_, args) =>
        {
            var callbackQpc = System.Diagnostics.Stopwatch.GetTimestamp();
            lock (gate)
            {
                if (args.BytesRecorded > buffer.Length - offset) { full = true; return; }
                args.Buffer.AsSpan(0, args.BytesRecorded).CopyTo(buffer.AsSpan(offset));
                offset += args.BytesRecorded;
                if (offset >= minimumLeadBytes && !leadCaptured.Task.IsCompleted)
                    leadCaptured.TrySetResult();
                if (playbackRequestQpc == 0 || firstAudibleCallbackQpc != 0 || callbackQpc < playbackRequestQpc)
                    return;

                var samples = args.Buffer.AsSpan(0, args.BytesRecorded);
                for (var i = 0; i + format.BlockAlign <= samples.Length; i += format.BlockAlign)
                {
                    if (!(Math.Abs(Read(samples[i..], isFloat)) > .003 &&
                        Math.Abs(Read(samples[(i + sampleBytes)..], isFloat)) > .003))
                        continue;

                    firstAudibleCallbackQpc = callbackQpc;
                    break;
                }
            }
        };
        capture.RecordingStopped += (_, args) =>
        {
            Complete(stopped, args.Exception);
            if (!leadCaptured.Task.IsCompleted)
                leadCaptured.TrySetException(args.Exception ?? new EndOfStreamException("Capture stopped before the quiet lead was available."));
        };

        var tone = Signal(tones, seconds);
        using var source = new RawSourceWaveStream(new MemoryStream(tone, writable: false), new WaveFormat(Rate, 16, 2));
        using var player = new WasapiOut(render, AudioClientShareMode.Shared, true, 50);
        player.PlaybackStopped += (_, args) => Complete(played, args.Exception);
        player.Init(source);
        var captureStartUtc = DateTimeOffset.UtcNow;
        var captureStartQpc = System.Diagnostics.Stopwatch.GetTimestamp();
        capture.StartRecording();
        int leadEnd, tailOffset;
        try
        {
            await Task.Delay(250);
            try
            {
                await leadCaptured.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException("The capture endpoint did not deliver 100 ms of lead audio before playback.", error);
            }

            lock (gate)
            {
                leadEnd = offset;
                playbackRequestQpc = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            player.Play();
            await played.Task.WaitAsync(TimeSpan.FromSeconds(seconds + 6));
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
        if (full || leadEnd % format.BlockAlign != 0 || tailOffset % format.BlockAlign != 0 || offset % format.BlockAlign != 0)
            throw new InvalidDataException("Capture exceeded its bound or contained a partial frame.");

        if (firstAudibleCallbackQpc != 0)
        {
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(playbackRequestQpc, firstAudibleCallbackQpc);
            Console.WriteLine($"Playback request to audible capture callback ({tones.Left}/{tones.Right} Hz): {elapsed.TotalMilliseconds:F2} ms.");
        }

        try
        {
            Validate(buffer.AsSpan(0, offset), leadEnd, tailOffset, isFloat, tones, other, seconds);
        }
        catch (InvalidDataException)
        {
            Console.Error.WriteLine($"Capture request window (UTC): {captureStartUtc:O} to {DateTimeOffset.UtcNow:O}; verifier PID {Environment.ProcessId}.");
            Console.Error.WriteLine($"Capture request QPC: {captureStartQpc}; frequency: {System.Diagnostics.Stopwatch.Frequency} Hz.");
            throw;
        }
    }

    private static void Complete(TaskCompletionSource completion, Exception? error)
    {
        if (error is null) completion.TrySetResult();
        else completion.TrySetException(error);
    }

    private static byte[] Signal((int Left, int Right) tones, int seconds = 2)
    {
        var data = new byte[Rate * seconds * 4];
        for (var frame = 0; frame < Rate * seconds; frame++)
        {
            Write(frame, 0, tones.Left);
            Write(frame, 1, tones.Right);
        }
        return data;

        void Write(int frame, int channel, int hz) =>
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(frame * 4 + channel * 2, 2),
                (short)Math.Round(3200 * Math.Sin(2 * Math.PI * hz * frame / Rate)));
    }

    private static void Validate(ReadOnlySpan<byte> capture, int leadEnd, int tailOffset, bool isFloat,
        (int Left, int Right) tones, (int Left, int Right) other, int seconds = 2)
    {
        var sampleBytes = isFloat ? 4 : 2;
        var stride = 2 * sampleBytes;
        var block = Rate / 50 * stride; // 20 ms contains whole cycles of all test tones.
        RequireSilence(capture[..leadEnd], "before playback");
        RequireSilence(capture[tailOffset..], "after stop");

        var firstGood = -1;
        var lastGood = -1;
        var good = 0;
        var firstGap = -1;
        var lowLevel = 0;
        var leakage = 0;
        for (var start = leadEnd; start + block <= tailOffset; start += block)
        {
            var part = capture.Slice(start, block);
            if (Tone(part, 0, other.Left, isFloat) > .02 || Tone(part, 1, other.Right, isFloat) > .02)
                throw new InvalidDataException("Audio from the other playback run was captured.");

            var left = Tone(part, 0, tones.Left, isFloat);
            var right = Tone(part, 1, tones.Right, isFloat);
            if (!(left > .025 && right > .025))
            {
                lowLevel++;
                continue;
            }
            if (!(Tone(part, 0, tones.Right, isFloat) < left / 10 &&
                Tone(part, 1, tones.Left, isFloat) < right / 10))
            {
                leakage++;
                continue;
            }

            if (firstGood < 0) firstGood = start;
            if (lastGood >= 0 && start - lastGood > block && firstGap < 0)
                firstGap = (lastGood + block) / stride;
            lastGood = start;
            good++;
        }

        // Allow up to 400 ms at the edges, independent of playback duration.
        var required = seconds * 50 - 20;
        var gaps = good == 0 ? 0 : (lastGood - firstGood) / block + 1 - good;
        if (good < required || gaps != 0)
            throw new InvalidDataException(
                $"Cable continuity failed for {tones.Left}/{tones.Right} Hz: {good}/{required} required stereo blocks, " +
                $"{gaps} interior gaps, {lowLevel} low-level blocks, {leakage} leaking blocks (20 ms each)." +
                (firstGap >= 0 ? DescribeGap(capture, firstGap) : ""));

        string DescribeGap(ReadOnlySpan<byte> data, int frame)
        {
            var samples = data.Slice(frame * stride, block);
            var quietFrames = 0;
            var currentQuietRun = 0;
            var longestQuietRun = 0;
            for (var i = 0; i < samples.Length; i += stride)
            {
                var quiet = Math.Abs(Read(samples[i..], isFloat)) <= .003 &&
                    Math.Abs(Read(samples[(i + sampleBytes)..], isFloat)) <= .003;
                if (quiet)
                {
                    quietFrames++;
                    longestQuietRun = Math.Max(longestQuietRun, ++currentQuietRun);
                }
                else
                {
                    currentQuietRun = 0;
                }
            }

            return $" First gap at capture frame {frame}. " +
                $"Quiet stereo frames in that block: {quietFrames}/{block / stride}, longest run: {longestQuietRun}.";
        }

        void RequireSilence(ReadOnlySpan<byte> data, string stage)
        {
            if (data.Length < block * 5)
                throw new InvalidDataException($"Less than 100 ms of capture {stage}.");
            for (var i = 0; i < data.Length; i += sampleBytes)
                if (!(Math.Abs(Read(data[i..], isFloat)) <= .003))
                    throw new InvalidDataException($"The capture endpoint was audible {stage}.");
        }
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
        const int quiet = Rate / 4 * 4;
        var signal = Signal(First);
        var tail = quiet + signal.Length;
        var valid = new byte[tail + quiet];
        signal.CopyTo(valid, quiet);
        Validate(valid, quiet, tail, false, First, Second);
        var floats = new byte[valid.Length * 2];
        for (var i = 0; i < valid.Length; i += 2)
            BinaryPrimitives.WriteSingleLittleEndian(floats.AsSpan(i * 2, 4), Read(valid.AsSpan(i), false));
        Validate(floats, quiet * 2, tail * 2, true, First, Second);
        Reject(valid.AsSpan(0, tail), quiet, tail);
        Signal((First.Right, First.Left)).CopyTo(valid, quiet);
        Reject(valid, quiet, tail);
        signal.CopyTo(valid, quiet);
        valid.AsSpan(quiet + Rate * 4, Rate / 50 * 4).Clear();
        Reject(valid, quiet, tail, "First gap at capture frame 60000. Quiet stereo frames in that block: 960/960, longest run: 960.");
        signal.CopyTo(valid, quiet);
        for (var i = quiet; i < tail; i += 4)
            valid.AsSpan(i, 2).CopyTo(valid.AsSpan(i + 2, 2));
        Reject(valid, quiet, tail);
        signal.CopyTo(valid, quiet);
        Signal(Second).AsSpan(0, Rate / 50 * 4).CopyTo(valid.AsSpan(quiet + Rate * 4));
        Reject(valid, quiet, tail);
        signal.CopyTo(valid, quiet);
        signal.AsSpan(0, quiet).CopyTo(valid.AsSpan(tail));
        Reject(valid, quiet, tail);
        valid.AsSpan(tail).Clear();
        signal.AsSpan(0, quiet).CopyTo(valid);
        Reject(valid, quiet, tail);
        valid.AsSpan(0, quiet).Clear();
        Signal(Second).CopyTo(valid, quiet);
        Validate(valid, quiet, tail, false, Second, First);
        Console.WriteLine("PASS cable analyzer rejects dropouts, leakage, swapped channels and stale audio across playback runs.");
    }

    private static void Reject(ReadOnlySpan<byte> data, int lead, int tail, string? expectedMessage = null)
    {
        try { Validate(data, lead, tail, false, First, Second); }
        catch (InvalidDataException error) when (expectedMessage is null || error.Message.Contains(expectedMessage, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("Invalid cable signal passed the fixture.");
    }
}
