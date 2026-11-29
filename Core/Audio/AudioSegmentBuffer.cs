using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Poc.Audio;

internal sealed class AudioSegmentBuffer : IDisposable
{
    private const long SegmentTicks = 3 * TimeSpan.TicksPerSecond;
    private static readonly byte[] Silence = new byte[16 * 1024];
    internal sealed class Entry(long index, string path)
    {
        public long Index { get; } = index;
        public string Path { get; } = path;
        public TimeSpan Start { get; } = TimeSpan.FromTicks(index * SegmentTicks);
        public TimeSpan End;
        public long ByteCount;
        public int Pins;
        public bool Expired;
    }

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly AudioPcmFormat _format;
    private readonly JsonLog _log;
    private readonly List<Entry> _segments = [];
    private FileStream? _current;
    private Entry? _currentEntry;
    private long _latestTicks;
    private long _nextPruneTicks;
    private TimeSpan _retention = TimeSpan.FromMinutes(5);
    internal void SetRetention(TimeSpan retention)
    {
        if (retention < TimeSpan.FromSeconds(1) || retention > TimeSpan.FromHours(24)) throw new ArgumentOutOfRangeException(nameof(retention));
        lock (_gate) { ObjectDisposedException.ThrowIf(_disposed, this); _retention = retention; Prune(force: true); }
    }
    private bool _disposed;

    public AudioSegmentBuffer(string directory, AudioPcmFormat format, JsonLog log)
    {
        _directory = directory;
        _format = format;
        _log = log;
    }

    public void Append(AudioPacket packet)
    {
        var blockAlign = _format.BlockAlign;
        var totalFrames = packet.Pcm16.Length / blockAlign;
        // QPC timestamps are quantized to 100 ns. Snap once to the nearest
        // audio frame; repeated tick truncation can turn a contiguous packet
        // into an overlap and discard a valid sample.
        var firstFrame = checked((long)Math.Round(packet.Start.Ticks * (double)_format.SampleRate /
            TimeSpan.TicksPerSecond, MidpointRounding.AwayFromZero));
        var segmentFrames = SegmentTicks * _format.SampleRate / TimeSpan.TicksPerSecond;
        var sourceFrame = 0;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            while (sourceFrame < totalFrames)
            {
                var absoluteFrame = checked(firstFrame + sourceFrame);
                if (absoluteFrame < 0)
                {
                    sourceFrame += (int)Math.Min(totalFrames - sourceFrame, -absoluteFrame);
                    continue;
                }

                var index = absoluteFrame / segmentFrames;
                if (_currentEntry is not null && index < _currentEntry.Index)
                {
                    var skip = _currentEntry.Index * segmentFrames - absoluteFrame;
                    sourceFrame += (int)Math.Min(totalFrames - sourceFrame, skip);
                    continue;
                }

                EnsureSegment(index);
                var desiredFrame = absoluteFrame % segmentFrames;
                var writtenFrames = _currentEntry!.ByteCount / blockAlign;
                if (desiredFrame > writtenFrames) WriteSilence(desiredFrame - writtenFrames);
                if (desiredFrame < writtenFrames)
                {
                    sourceFrame += (int)Math.Min(totalFrames - sourceFrame, writtenFrames - desiredFrame);
                    continue;
                }

                var count = (int)Math.Min(totalFrames - sourceFrame, segmentFrames - desiredFrame);
                if (count <= 0) continue;
                _current!.Write(packet.Pcm16, sourceFrame * blockAlign, count * blockAlign);
                sourceFrame += count;
                _currentEntry!.ByteCount = _current.Position;
                _currentEntry.End = _currentEntry.Start + TimeSpan.FromTicks(_current.Position / blockAlign * TimeSpan.TicksPerSecond / _format.SampleRate);
                _latestTicks = Math.Max(_latestTicks, _currentEntry.End.Ticks);
            }

            Prune();
        }
    }

    private void EnsureSegment(long index)
    {
        if (_currentEntry?.Index == index) return;
        CloseCurrent();
        var path = Path.Combine(_directory, $"audio-{index:D6}.pcm");
        var entry = new Entry(index, path);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite,
            64 * 1024, FileOptions.SequentialScan);
        _segments.Add(entry);
        _currentEntry = entry;
        _current = stream;
        _nextPruneTicks = 0; // The previous current segment is now eligible.
    }

    private void WriteSilence(long frames)
    {
        var remaining = frames * _format.BlockAlign;
        while (remaining > 0)
        {
            var count = (int)Math.Min(remaining, Silence.Length);
            _current!.Write(Silence, 0, count);
            remaining -= count;
        }
        _currentEntry!.ByteCount = _current!.Position;
        _currentEntry.End = _currentEntry.Start + TimeSpan.FromTicks(_current.Position / _format.BlockAlign * TimeSpan.TicksPerSecond / _format.SampleRate);
        _latestTicks = Math.Max(_latestTicks, _currentEntry.End.Ticks);
    }

    public Lease Snapshot(TimeSpan end, TimeSpan duration)
    {
        lock (_gate)
        {
            _current?.Flush();
            return CreateLease(end, duration);
        }
    }

    public Lease PinAvailable(TimeSpan end, TimeSpan duration)
    {
        lock (_gate) return CreateLease(end, duration);
    }

    private Lease CreateLease(TimeSpan end, TimeSpan duration)
    {
        var start = end - duration;
        var selected = _segments.Where(x => !x.Expired && x.ByteCount > 0 && x.End > start && x.Start < end).ToArray();
        foreach (var entry in selected) entry.Pins++;
        return new Lease(this, selected.Select(x => new AudioSegment(x.Path, x.Start, x.End, x.ByteCount)).ToArray(), selected);
    }

    public void Flush()
    {
        lock (_gate) _current?.Flush();
    }

    private void CloseCurrent()
    {
        if (_current is null) return;
        var current = _current;
        var completed = _currentEntry;
        _current = null;
        _currentEntry = null;
        try
        {
            // Replay PCM is temporary, not a crash-recovery journal. Readers
            // need the stream buffer flushed, not a blocking disk-cache flush.
            current.Flush();
            if (completed is not null)
                _log.Info("audio_segment_written", new
                {
                    segment = completed.Index,
                    mediaSeconds = (completed.End - completed.Start).TotalSeconds,
                    fileBytes = completed.ByteCount
                });
        }
        catch (Exception original)
        {
            try { current.Dispose(); }
            catch (Exception cleanup)
            {
                throw new AggregateException("Audio segment flush and file cleanup both failed.", original, cleanup);
            }
            throw;
        }
        current.Dispose();
    }

    private void Prune(bool force = false)
    {
        if (!force && _latestTicks < _nextPruneTicks) return;
        var cutoff = _latestTicks - _retention.Ticks;
        _nextPruneTicks = long.MaxValue;
        foreach (var entry in _segments)
        {
            if (entry == _currentEntry) continue;
            if (entry.End.Ticks <= cutoff) entry.Expired = true;
            else if (!entry.Expired) _nextPruneTicks = Math.Min(_nextPruneTicks, entry.End.Ticks + _retention.Ticks);
        }

        for (var i = _segments.Count - 1; i >= 0; i--)
        {
            var entry = _segments[i];
            if (!entry.Expired || entry.Pins != 0) continue;
            File.Delete(entry.Path);
            _segments.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            CloseCurrent();
        }
    }

    public sealed class Lease : IDisposable
    {
        private readonly AudioSegmentBuffer _owner;
        private readonly Entry[] _entries;
        private bool _disposed;

        internal Lease(AudioSegmentBuffer owner, IReadOnlyList<AudioSegment> segments, Entry[] entries)
        {
            _owner = owner;
            Segments = segments;
            _entries = entries;
        }

        public IReadOnlyList<AudioSegment> Segments { get; }

        public IReadOnlyList<AudioSegment> RefreshSegments()
        {
            lock (_owner._gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _entries.Select(entry => new AudioSegment(entry.Path, entry.Start, entry.End, entry.ByteCount)).ToArray();
            }
        }

        public void Dispose()
        {
            lock (_owner._gate)
            {
                if (_disposed) return;
                _disposed = true;
                foreach (var entry in _entries) entry.Pins--;
                _owner.Prune(force: true);
            }
        }
    }
}
