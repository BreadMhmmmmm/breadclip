using System.Buffers.Binary;
using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using NAudio.CoreAudioApi;

internal static class MicrophoneSmoke
{
    public static async Task RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Choose a new diagnostic directory.");
        Directory.CreateDirectory(directory);
        using var fixture = new Fixture();
        using var logWriter = File.CreateText(Path.Combine(directory, "recorder.jsonl"));
        var clock = new CaptureClock();
        using var devices = new MMDeviceEnumerator();
        using var endpoint = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        var muted = endpoint.AudioEndpointVolume.Mute;
        var volume = endpoint.AudioEndpointVolume.MasterVolumeLevelScalar;
        Console.WriteLine($"Microphone: {endpoint.FriendlyName}; muted: {muted}; Windows input volume: {volume:P0}.");
        clock.Start();
        await using var capture = new WasapiPcmBuffer(fixture.Root, clock, new JsonLog(logWriter), microphone: true);
        capture.Start();
        Console.WriteLine("Recording microphone input for six seconds; no sound is played and no desktop is recorded.");
        await Task.Delay(TimeSpan.FromSeconds(6));
        using var lease = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(5));
        await capture.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        long samples = 0;
        double squared = 0;
        var peak = 0;
        var block = new byte[8192];
        foreach (var segment in lease.Segments)
        {
            using var file = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var remaining = segment.ByteCount;
            while (remaining > 0)
            {
                var count = (int)Math.Min(block.Length, remaining);
                file.ReadExactly(block.AsSpan(0, count));
                for (var offset = 0; offset < count; offset += 2)
                {
                    var sample = BinaryPrimitives.ReadInt16LittleEndian(block.AsSpan(offset, 2));
                    peak = Math.Max(peak, Math.Abs((int)sample));
                    squared += (double)sample * sample;
                    samples++;
                }
                remaining -= count;
            }
        }
        if (samples == 0) throw new InvalidDataException("The microphone returned no captured PCM frames.");
        var peakDb = peak == 0 ? (double?)null : 20 * Math.Log10(peak / 32768.0);
        var rmsDb = squared == 0 ? (double?)null : 20 * Math.Log10(Math.Sqrt(squared / samples) / 32768.0);
        await File.WriteAllTextAsync(Path.Combine(directory, "input.json"), JsonSerializer.Serialize(new
        {
            device = endpoint.FriendlyName, muted, volume, capture.Format.SampleRate, capture.Format.Channels,
            capturedSamples = samples, peakDbFs = peakDb, rmsDbFs = rmsDb, pcmRetained = false
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"PASS microphone capture, timestamped PCM writes and stop; {samples} samples; peak {peakDb?.ToString("F1") ?? "silent"} dBFS.");
        Console.WriteLine(peak > 0 && !muted && volume > 0 ? "Input contains a signal; this does not establish speech intelligibility or lip sync." : "Input is silent or muted; unmute the selected microphone before checking voice in a replay.");
    }
}
