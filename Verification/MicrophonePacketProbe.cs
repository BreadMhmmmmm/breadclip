using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;

internal static class MicrophonePacketProbe
{
    private sealed record Packet(int Frames, string Flags, long Position, long Qpc);
    internal static void Check(string directory)
    {
        var output = Path.Combine(directory, "clock-check");
        if (Directory.Exists(output)) throw new IOException("Clock evidence already exists.");
        Directory.CreateDirectory(output);
        var fixedDirectory = Directory.CreateDirectory(Path.Combine(output, "fixed")).FullName;
        var oldDirectory = Directory.CreateDirectory(Path.Combine(output, "legacy")).FullName;
        using var input = new WaveFileReader(Path.Combine(directory, "native-microphone.wav"));
        var standard = input.WaveFormat is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : input.WaveFormat;
        var convert = typeof(WasapiPcmBuffer).GetMethod("ConvertToPcm16", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var format = new AudioPcmFormat(standard.SampleRate, standard.Channels);
        using var corrected = new AudioSegmentBuffer(fixedDirectory, format, new JsonLog(TextWriter.Null));
        using var legacy = new AudioSegmentBuffer(oldDirectory, format, new JsonLog(TextWriter.Null));
        using var expected = new MemoryStream();
        var clock = new AudioPacketClock(format.SampleRate);
        long? first = null;
        foreach (var line in File.ReadLines(Path.Combine(directory, "packets.jsonl")))
        {
            var packet = JsonSerializer.Deserialize<Packet>(line, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var bytes = new byte[checked(packet.Frames * standard.BlockAlign)]; input.ReadExactly(bytes);
            var pcm = (byte[])convert.Invoke(null, [bytes, bytes.Length, standard])!;
            first ??= packet.Qpc;
            var qpc = TimeSpan.FromTicks(packet.Qpc - first.Value);
            corrected.Append(new AudioPacket(clock.Timestamp(packet.Position, packet.Frames, qpc, packet.Flags.Contains("DataDiscontinuity")), pcm));
            legacy.Append(new AudioPacket(qpc, pcm)); expected.Write(pcm);
        }
        corrected.Dispose(); legacy.Dispose();
        var actual = Directory.GetFiles(fixedDirectory, "*.pcm").Order().SelectMany(File.ReadAllBytes).ToArray();
        var old = Directory.GetFiles(oldDirectory, "*.pcm").Order().SelectMany(File.ReadAllBytes).ToArray();
        var original = expected.ToArray();
        if (!actual.SequenceEqual(original)) throw new InvalidDataException("Corrected microphone clock lost or changed native samples.");
        if (old.SequenceEqual(original)) throw new InvalidDataException("The native probe did not reproduce microphone timestamp damage.");
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new { nativeBytes = original.Length,
            correctedBytes = actual.Length, legacyBytes = old.Length, correctedMatchesEveryNativeByte = true, legacyMatches = false }));
        Console.WriteLine($"PASS real microphone packet replay: all {actual.Length / format.BlockAlign} native frames preserved exactly; legacy QPC path changes the samples.");
    }

    internal static void Run(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        using var client = device.AudioClient;
        var format = client.MixFormat;
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset);
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, 1_000_000, 0, format, Guid.Empty);
        client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
        using var capture = client.AudioCaptureClient;
        using var audio = new WaveFileWriter(Path.Combine(directory, "native-microphone.wav"), format);
        using var packets = new StreamWriter(Path.Combine(directory, "packets.jsonl"));
        var clock = Stopwatch.StartNew();
        long? previousDeviceEnd = null, previousQpc = null;
        var previousFrames = 0;
        client.Start();
        try
        {
            while (clock.Elapsed < TimeSpan.FromSeconds(6))
            {
                signal.WaitOne(500);
                while (capture.GetNextPacketSize() > 0)
                {
                    var pointer = capture.GetBuffer(out var frames, out var flags, out var position, out var qpc);
                    try
                    {
                        var bytes = new byte[checked(frames * format.BlockAlign)];
                        if ((flags & AudioClientBufferFlags.Silent) == 0) Marshal.Copy(pointer, bytes, 0, bytes.Length);
                        audio.Write(bytes, 0, bytes.Length);
                        packets.WriteLine(JsonSerializer.Serialize(new { frames, flags = flags.ToString(), position, qpc,
                            deviceGapFrames = previousDeviceEnd is { } end ? position - end : (long?)null,
                            qpcGapFrames = previousQpc is { } last ? (qpc-last) * (double)format.SampleRate / TimeSpan.TicksPerSecond - previousFrames : (double?)null }));
                        previousDeviceEnd = position + frames; previousQpc = qpc; previousFrames = frames;
                    }
                    finally { capture.ReleaseBuffer(frames); }
                }
            }
        }
        finally { client.Stop(); }
        Console.WriteLine($"Microphone packet probe: {device.FriendlyName}, {format}, {clock.Elapsed.TotalSeconds:F1}s.");
    }
}
