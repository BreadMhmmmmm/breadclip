using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;

internal static class AudioBufferChecks
{
    public static void PacketBoundaries()
    {
        foreach (var format in new[]
        {
            new AudioPcmFormat(44100, 2), new AudioPcmFormat(48000, 2),
            new AudioPcmFormat(96000, 1), new AudioPcmFormat(8000, 1)
        })
        {
            using var fixture = new Fixture();
            using var buffer = new AudioSegmentBuffer(fixture.Root, format, new JsonLog(TextWriter.Null));
            var frames = format.SampleRate * 6 + 17;
            var expected = Samples(frames, format, 1);
            int[] packetSizes = [511, 480, 1024, 1, 997];
            for (int offset = 0, packet = 0; offset < frames; packet++)
            {
                var count = Math.Min(packetSizes[packet % packetSizes.Length], frames - offset);
                Append(buffer, format, offset, expected.AsSpan(offset * format.BlockAlign, count * format.BlockAlign).ToArray());
                offset += count;
            }
            RequireSamples(buffer, format, expected);
        }
    }

    public static void Discontinuities()
    {
        using var fixture = new Fixture();
        var format = new AudioPcmFormat(44100, 2);
        using var buffer = new AudioSegmentBuffer(fixture.Root, format, new JsonLog(TextWriter.Null));
        var expected = new byte[(format.SampleRate * 3 + 7) * format.BlockAlign];
        var initial = Samples(10, format, 11);
        Append(buffer, format, -3, initial);
        initial.AsSpan(3 * format.BlockAlign).CopyTo(expected);
        var overlap = Samples(10, format, 22);
        Append(buffer, format, 5, overlap);
        overlap.AsSpan(2 * format.BlockAlign).CopyTo(expected.AsSpan(7 * format.BlockAlign));
        // A fully duplicated packet must not overwrite accepted samples.
        Append(buffer, format, 1, Samples(5, format, 33));
        var afterGap = Samples(11, format, 44);
        Append(buffer, format, 21, afterGap);
        afterGap.CopyTo(expected, 21 * format.BlockAlign);
        var crossing = Samples(10, format, 55);
        var boundaryStart = format.SampleRate * 3 - 3;
        Append(buffer, format, boundaryStart, crossing);
        crossing.CopyTo(expected, boundaryStart * format.BlockAlign);
        // A late packet from the closed segment must not reopen or replace it.
        Append(buffer, format, format.SampleRate, Samples(20, format, 66));
        RequireSamples(buffer, format, expected);
    }

    public static void Retention()
    {
        using var fixture = new Fixture();
        var format = new AudioPcmFormat(48000, 2);
        using var buffer = new AudioSegmentBuffer(fixture.Root, format, new JsonLog(TextWriter.Null));
        var original = Samples(480, format, 11);
        Append(buffer, format, 0, original);
        using var first = buffer.Snapshot(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        using var second = buffer.PinAvailable(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        var old = first.Segments.Single();
        var recentStart = format.SampleRate * 303;
        var recent = Samples(480, format, 22);
        Append(buffer, format, recentStart, recent);
        using var current = buffer.Snapshot(TimeSpan.FromSeconds(304), TimeSpan.FromMinutes(5));
        var prefix = current.Segments.Single();
        if (prefix.Path == old.Path || !File.Exists(old.Path))
            throw new InvalidDataException("Audio retention offered expired audio or removed a pinned source.");

        // A late packet spans closed history, accepted recent audio, and a new suffix.
        var crossing = Samples(1440, format, 33);
        Append(buffer, format, recentStart - 480, crossing);
        buffer.Flush();
        var refreshed = current.RefreshSegments().Single();
        var expected = recent.Concat(crossing.Skip(960 * format.BlockAlign)).ToArray();
        if (!ReadPcm(old).AsSpan().SequenceEqual(original) ||
            !ReadPcm(prefix).AsSpan().SequenceEqual(recent) ||
            !ReadPcm(refreshed).AsSpan().SequenceEqual(expected) ||
            current.Segments.Single() != prefix)
            throw new InvalidDataException("Late audio changed a pinned prefix or lost its valid suffix.");
        first.Dispose();
        if (!File.Exists(old.Path)) throw new InvalidDataException("Audio expired before its last save lease released.");
        second.Dispose();
        if (File.Exists(old.Path)) throw new InvalidDataException("Expired audio survived its final save lease.");
        Append(buffer, format, 0, Samples(480, format, 44));
        buffer.Flush();
        if (File.Exists(old.Path) || !ReadPcm(refreshed).AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("A stale packet recreated expired audio or altered recent audio.");
    }

    private static void Append(AudioSegmentBuffer buffer, AudioPcmFormat format, long firstFrame, byte[] pcm) =>
        buffer.Append(new AudioPacket(TimeSpan.FromTicks(firstFrame * TimeSpan.TicksPerSecond / format.SampleRate), pcm));

    private static byte[] Samples(int frames, AudioPcmFormat format, int seed)
    {
        var pcm = new byte[frames * format.BlockAlign];
        for (var frame = 0; frame < frames; frame++)
            for (var channel = 0; channel < format.Channels; channel++)
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(frame * format.BlockAlign + channel * 2),
                    (short)((frame * 31 + channel * 101 + seed) % 30000 + 1));
        return pcm;
    }

    private static void RequireSamples(AudioSegmentBuffer buffer, AudioPcmFormat format, byte[] expected)
    {
        using var lease = buffer.Snapshot(TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(9));
        var actual = lease.Segments.SelectMany(ReadPcm).ToArray();
        if (actual.AsSpan().SequenceEqual(expected)) return;
        var difference = 0;
        while (difference < Math.Min(actual.Length, expected.Length) && actual[difference] == expected[difference]) difference++;
        throw new InvalidDataException($"{format.SampleRate} Hz {format.Channels}-channel buffer changed PCM at frame " +
            $"{difference / format.BlockAlign}: expected {expected.Length / format.BlockAlign} frames, got {actual.Length / format.BlockAlign}.");
    }

    private static byte[] ReadPcm(AudioSegment segment)
    {
        using var input = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[checked((int)segment.ByteCount)];
        input.ReadExactly(bytes);
        return bytes;
    }
}
