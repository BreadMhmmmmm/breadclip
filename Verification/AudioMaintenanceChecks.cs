using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;

internal static class AudioMaintenanceChecks
{
    internal static void Expiration()
    {
        using var fixture = new Fixture();
        using var buffer = new AudioSegmentBuffer(fixture.Root, new(48000, 2), new JsonLog(TextWriter.Null));
        buffer.SetRetention(TimeSpan.FromSeconds(10));
        var packet = new byte[1920];
        foreach (var second in new[] { 0, 3, 6, 9 }) buffer.Append(new(TimeSpan.FromSeconds(second), packet));
        using var pinned = buffer.PinAvailable(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        var path = pinned.Segments.Single().Path;
        buffer.Append(new(TimeSpan.FromSeconds(9.99), packet));
        using (var before = buffer.PinAvailable(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)))
            if (!before.Segments.Any(segment => segment.Path == path)) throw new InvalidDataException("Audio expired before its retention deadline.");
        buffer.Append(new(TimeSpan.FromSeconds(10), packet));
        using (var after = buffer.PinAvailable(TimeSpan.FromSeconds(10.01), TimeSpan.FromSeconds(20)))
            if (after.Segments.Any(segment => segment.Path == path)) throw new InvalidDataException("Audio did not expire at its retention deadline within an existing segment.");
        if (!File.Exists(path)) throw new InvalidDataException("Pruning deleted pinned PCM.");
        pinned.Dispose();
        if (File.Exists(path)) throw new InvalidDataException("Releasing a pin deferred expired PCM cleanup.");
        buffer.SetRetention(TimeSpan.FromSeconds(1));
        using var shortened = buffer.PinAvailable(TimeSpan.FromSeconds(10.01), TimeSpan.FromSeconds(20));
        if (shortened.Segments.Count != 1 || shortened.Segments[0].Start != TimeSpan.FromSeconds(9))
            throw new InvalidDataException("Retention changes did not immediately prune old audio.");
    }
}
