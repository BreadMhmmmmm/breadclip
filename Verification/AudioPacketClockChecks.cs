using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;

internal static class AudioPacketClockChecks
{
    internal static void Continuity()
    {
        using var fixture = new Fixture();
        var folder = fixture.Child("microphone");
        var format = new AudioPcmFormat(48000, 1);
        using var buffer = new AudioSegmentBuffer(folder, format, new JsonLog(TextWriter.Null));
        var clock = new AudioPacketClock(format.SampleRate);
        var expected = new List<byte>();
        for (var packet = 0; packet < 600; packet++)
        {
            // Reproduce observed +/-26-frame QPC jumps despite contiguous device positions.
            var jitter = packet % 12 == 11 ? 26 : 0;
            var time = clock.Timestamp(12345 + packet * 480, 480,
                TimeSpan.FromTicks(104 + (packet * 480L + jitter) * TimeSpan.TicksPerSecond / 48000), packet == 0);
            var bytes = Enumerable.Range(0, 480).SelectMany(i => BitConverter.GetBytes((short)(1 + (packet * 480 + i) % 30000))).ToArray();
            expected.AddRange(bytes); buffer.Append(new AudioPacket(time, bytes));
        }
        buffer.Dispose();
        var actual = Directory.GetFiles(folder, "*.pcm").Order().SelectMany(File.ReadAllBytes).ToArray();
        if (!actual.SequenceEqual(expected)) throw new InvalidDataException("Microphone timestamp jitter inserted silence or discarded samples.");

        var gap = new AudioPacketClock(48000);
        var origin = TimeSpan.FromSeconds(2);
        if (gap.Timestamp(1000,480,origin,false) != origin ||
            gap.Timestamp(1960,480,origin + TimeSpan.FromSeconds(1),false) != origin + TimeSpan.FromMilliseconds(20))
            throw new InvalidDataException("A genuine missing device packet lost its timeline gap.");
        var reset = TimeSpan.FromSeconds(5);
        if (gap.Timestamp(0,480,reset,true) != reset ||
            gap.Timestamp(480,480,reset + TimeSpan.FromMilliseconds(80),false) != reset + TimeSpan.FromMilliseconds(10) ||
            gap.Timestamp(0,480,TimeSpan.FromSeconds(8),false) != TimeSpan.FromSeconds(8))
            throw new InvalidDataException("Device discontinuity/reset failed to establish a new QPC anchor.");
    }
}
