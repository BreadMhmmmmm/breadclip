using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using NAudio.CoreAudioApi;
using NAudio.Wave;

internal static class AudioLoopbackSmoke
{
    public static async Task RunAsync()
    {
        using var endpoints = new MMDeviceEnumerator();
        using var endpoint = endpoints.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Console.WriteLine($"Playback endpoint: {endpoint.FriendlyName}");
        if (endpoint.AudioEndpointVolume.Mute || endpoint.AudioEndpointVolume.MasterVolumeLevelScalar == 0)
            throw new InvalidOperationException("The default multimedia playback endpoint is muted or at zero volume. Unmute it before this opt-in test; the test does not change volume settings.");

        var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
            ?? throw new InvalidOperationException("No primary display is available.");
        using var fixture = new Fixture();
        using var events = new StringWriter();
        var log = new JsonLog(events);
        var stats = new RecorderStats();
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, stats, log);
        var recorder = new RollingRecorder(device, capture, display, log, stats);
        var bufferDirectory = recorder.BufferDirectory;
        var output = Path.Combine(fixture.Root, "loopback.mp4");
        try
        {
            if (!recorder.CapturesAudio)
                throw new InvalidOperationException("WASAPI loopback is unavailable; this test requires audio capture.");
            recorder.Start();
            await Task.Delay(TimeSpan.FromSeconds(2));

            using (var source = new RawSourceWaveStream(new MemoryStream(CreateTone()), new WaveFormat(48000, 16, 2)))
            using (var playback = new WasapiOut(endpoint, AudioClientShareMode.Shared, true, 100))
            {
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                playback.PlaybackStopped += (_, args) =>
                {
                    if (args.Exception is { } error) stopped.TrySetException(error);
                    else stopped.TrySetResult();
                };
                playback.Init(source);
                Console.WriteLine("Playing a quiet three-second 1 kHz tone; volume settings are unchanged.");
                playback.Play();
                await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
            if (recorder.Failure.IsCompleted) await recorder.Failure;
            var saved = await recorder.SaveAsync(TimeSpan.FromSeconds(30), output)
                .WaitAsync(TimeSpan.FromSeconds(15));
            if (saved.AudioSamples == 0)
                throw new InvalidDataException("The exported replay has no audio samples.");
            await recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Mp4Inspector.InspectAudio(output, requireSignal: true);
        }
        finally
        {
            try { await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15)); }
            finally { Console.Error.Write(events.ToString()); }
            if (Directory.Exists(bufferDirectory))
                throw new InvalidOperationException("The audio loopback test left its rolling buffer behind.");
        }
        if (events.ToString().Contains("\"level\":\"error\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The loopback test logged a recording error.");
        Console.WriteLine("PASS shared-mode playback, non-silent AAC replay, and buffer cleanup. Signal level does not prove tone identity or A/V synchronization.");
    }

    internal static byte[] CreateTone(int milliseconds = 3000, AudioPcmFormat? format = null)
    {
        format ??= new AudioPcmFormat(48000, 2);
        var sampleRate = format.SampleRate;
        var frames = checked(sampleRate * milliseconds / 1000);
        var pcm = new byte[frames * format.BlockAlign];
        for (var frame = 0; frame < frames; frame++)
        {
            var fade = Math.Min(1.0, Math.Min(frame, frames - 1 - frame) / (sampleRate * 0.01));
            var value = (short)(short.MaxValue * 0.03 * fade * Math.Sin(2 * Math.PI * 1000 * frame / sampleRate));
            for (var channel = 0; channel < format.Channels; channel++)
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(frame * format.BlockAlign + channel * 2), value);
        }
        return pcm;
    }
}
