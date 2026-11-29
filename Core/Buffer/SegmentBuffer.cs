namespace InstantReplay.Poc.Buffer;

internal sealed record Segment(string Path, TimeSpan Start, TimeSpan End);

internal sealed class SegmentBuffer : IDisposable
{
    internal sealed class Entry(Segment segment)
    {
        public Segment Segment { get; } = segment;
        public int Pins;
        public bool Expired;
    }

    private readonly object _gate = new();
    private readonly List<Entry> _segments = [];
    private TimeSpan _latestEnd = TimeSpan.MinValue;
    private TimeSpan _retention = TimeSpan.FromMinutes(5);
    internal void SetRetention(TimeSpan retention)
    {
        if (retention < TimeSpan.FromSeconds(1) || retention > TimeSpan.FromHours(24)) throw new ArgumentOutOfRangeException(nameof(retention));
        lock (_gate) { ObjectDisposedException.ThrowIf(_disposed, this); _retention = retention; }
    }
    private readonly string _directory;
    private readonly FileStream _activeMarker;
    private bool _disposed;

    public SegmentBuffer(string directory)
    {
        _directory = directory;
        _activeMarker = new FileStream(Path.Combine(directory, ".active"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
    }

    public string DirectoryPath => _directory;

    public static int CleanupAbandoned(string root, TimeSpan minimumAge)
    {
        if (!System.IO.Directory.Exists(root)) return 0;
        var removed = 0;
        foreach (var path in System.IO.Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(path), "N", out _)) continue;
            try
            {
                var directory = new DirectoryInfo(path);
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    DateTime.UtcNow - directory.LastWriteTimeUtc < minimumAge) continue;

                var marker = Path.Combine(path, ".active");
                if (File.Exists(marker))
                {
                    if ((File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0) continue;
                    using (new FileStream(marker, FileMode.Open,
                               FileAccess.ReadWrite, FileShare.None)) { }
                }
                System.IO.Directory.Delete(path, recursive: true);
                removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    public void Add(Segment segment)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var needsSort = _segments.Count > 0 && segment.Start <= _segments[^1].Segment.Start;
            _segments.Add(new Entry(segment));
            if (needsSort) _segments.Sort((a, b) => a.Segment.Start.CompareTo(b.Segment.Start));
            // The newest end cannot be pruned while retention is positive.
            if (segment.End > _latestEnd) _latestEnd = segment.End;
            var cutoff = _latestEnd - _retention;
            foreach (var entry in _segments)
                if (entry.Segment.End <= cutoff) entry.Expired = true;
            Prune();
        }
    }

    public Lease Snapshot(TimeSpan end, TimeSpan duration) =>
        TrySnapshot(end, duration) ?? throw new InvalidOperationException("The rolling buffer has no completed video yet.");

    public Lease? TrySnapshot(TimeSpan end, TimeSpan duration)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var start = end - duration;
            var selected = _segments.Where(x => !x.Expired && x.Segment.End > start && x.Segment.Start < end).ToArray();
            if (selected.Length == 0) return null;
            foreach (var entry in selected) entry.Pins++;
            return new Lease(this, selected);
        }
    }

    private void Prune()
    {
        try
        {
            for (var i = _segments.Count - 1; i >= 0; i--)
            {
                var entry = _segments[i];
                if (!entry.Expired || entry.Pins != 0) continue;
                File.Delete(entry.Segment.Path);
                _segments.RemoveAt(i);
            }
        }
        finally
        {
            // Deletion errors must not leave a stopped buffer locked against later cleanup.
            // A save lease still protects the marker until its last release.
            if (_disposed && _segments.All(entry => entry.Pins == 0)) _activeMarker.Dispose();
        }
        if (_disposed && _segments.Count == 0)
        {
            if (System.IO.Directory.Exists(_directory)) System.IO.Directory.Delete(_directory, recursive: true);
        }
    }

    public sealed class Lease : IDisposable
    {
        private readonly SegmentBuffer _owner;
        private readonly Entry[] _entries;
        private bool _disposed;

        internal Lease(SegmentBuffer owner, Entry[] entries) { _owner = owner; _entries = entries; }
        public IReadOnlyList<Segment> Segments => _entries.Select(x => x.Segment).ToArray();

        public void Dispose()
        {
            lock (_owner._gate)
            {
                if (_disposed) return;
                _disposed = true;
                foreach (var entry in _entries) entry.Pins--;
                _owner.Prune();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var entry in _segments) entry.Expired = true;
            Prune();
        }
    }
}
