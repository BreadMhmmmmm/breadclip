using System.Text;

namespace InstantReplay.Poc.Diagnostics;

// Recording writes several diagnostic lines every three seconds, so an always-on
// recorder needs a bound. Keeps the live file plus one previous file.
internal sealed class RotatingLogWriter : TextWriter
{
    internal const long DefaultMaximumBytes = 16 * 1024 * 1024;
    private readonly object _gate = new();
    private readonly string _path;
    private readonly long _maximumBytes;
    private StreamWriter? _writer;
    private long _bytes;
    private long _rotateAt;
    private bool _disposed;

    internal RotatingLogWriter(string path, long maximumBytes = DefaultMaximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        _path = Path.GetFullPath(path);
        _maximumBytes = _rotateAt = maximumBytes;
        Open();
        if (_bytes >= _rotateAt) Rotate();
        TrimPrevious();
    }

    // Versions before the bound could leave a log of any size. Keep its newest entries.
    private void TrimPrevious()
    {
        var part = PreviousPath + ".trim";
        try
        {
            var previous = new FileInfo(PreviousPath);
            // Normal rotation can pass the bound by one entry.
            if (!previous.Exists || previous.Length <= _maximumBytes * 2) return;
            using (var source = new FileStream(PreviousPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.Seek(-_maximumBytes, SeekOrigin.End);
                int value;
                while ((value = source.ReadByte()) >= 0 && value != '\n') { }
                source.CopyTo(target);
            }
            File.Move(part, PreviousPath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(part); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }

    public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
    internal string PreviousPath => PreviousPathFor(_path);
    internal static string PreviousPathFor(string path) => Path.Combine(Path.GetDirectoryName(path)!,
        Path.GetFileNameWithoutExtension(path) + ".previous" + Path.GetExtension(path));

    public override void Write(char value) => Append(value.ToString());
    public override void Write(string? value) => Append(value ?? "");
    public override void WriteLine(string? value) => Append((value ?? "") + Environment.NewLine);

    private void Append(string text)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_writer is null) Open(); // A failed reopen retries on the next entry.
            if (_bytes >= _rotateAt) Rotate();
            _writer!.Write(text);
            _bytes += System.Text.Encoding.UTF8.GetByteCount(text);
        }
    }

    private void Open()
    {
        var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read);
        _bytes = stream.Length;
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }

    private void Rotate()
    {
        _writer!.Dispose();
        _writer = null;
        var moved = false;
        try { File.Move(_path, PreviousPath, overwrite: true); moved = true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Open();
        // Another program may hold the file open. Keep logging and try later.
        _rotateAt = moved ? _maximumBytes : _bytes + _maximumBytes;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) lock (_gate) { if (!_disposed) { _disposed = true; _writer?.Dispose(); _writer = null; } }
        base.Dispose(disposing);
    }
}
