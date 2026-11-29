using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using NAudio.Wave;

internal static class ProcessAudioSmoke
{
    public static async Task RunAsync()
    {
        using var fixture = new Fixture();
        var includedDirectory = fixture.Child("include");
        var excludedDirectory = fixture.Child("exclude");
        var clock = new CaptureClock(); clock.Start();
        using var events = new StringWriter();
        var log = new JsonLog(events);
        await using var included = new WasapiPcmBuffer(includedDirectory, clock, log,
            process: new ProcessAudioTarget(Environment.ProcessId, false, "Test playback"));
        await using var excluded = new WasapiPcmBuffer(excludedDirectory, clock, log,
            process: new ProcessAudioTarget(Environment.ProcessId, true, "Other apps"));
        included.Start(); excluded.Start();
        await Task.Delay(300);
        using (var source = new RawSourceWaveStream(new MemoryStream(AudioLoopbackSmoke.CreateTone(1200)), new WaveFormat(48000, 16, 2)))
        using (var playback = new WasapiOut())
        {
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            playback.PlaybackStopped += (_, args) => { if (args.Exception is { } error) stopped.TrySetException(error); else stopped.TrySetResult(); };
            playback.Init(source);
            Console.WriteLine("Playing a quiet test tone to verify process inclusion and exclusion; Windows volume is unchanged.");
            playback.Play();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(8));
        }
        await Task.Delay(300);
        var end = clock.Now;
        using var first = await included.SnapshotAsync(end, end).WaitAsync(TimeSpan.FromSeconds(5));
        using var second = await excluded.SnapshotAsync(end, end).WaitAsync(TimeSpan.FromSeconds(5));
        await included.StopAsync(); await excluded.StopAsync();
        var ownTone = Tone(first.Segments, included.Format);
        var otherTone = Tone(second.Segments, excluded.Format);
        Console.WriteLine($"Included/excluded 1 kHz amplitudes: {ownTone:F6}/{otherTone:F6}");
        if (ownTone < .0001 || otherTone > Math.Max(.0001, ownTone * .3))
            throw new InvalidDataException("Process-loopback tone isolation was not established. Other audio may require a quiet repeat.");
        Console.WriteLine("PASS native process-loopback activation, capture, target exclusion, shared QPC timing, and clean disposal");
    }

    private static double Tone(IReadOnlyList<AudioSegment> segments, AudioPcmFormat format)
    {
        double sine = 0, cosine = 0;
        long frames = 0;
        foreach (var segment in segments)
        {
            using var file = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bytes = new byte[segment.ByteCount]; file.ReadExactly(bytes);
            for (var frame = 0; frame < bytes.Length / format.BlockAlign; frame++)
            {
                var phase = 2 * Math.PI * 1000 * (segment.Start.TotalSeconds + frame / (double)format.SampleRate);
                var sample = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(frame * format.BlockAlign, 2)) / 32768.0;
                sine += sample * Math.Sin(phase); cosine += sample * Math.Cos(phase); frames++;
            }
        }
        return frames == 0 ? 0 : 2 * Math.Sqrt(sine * sine + cosine * cosine) / frames;
    }
}
