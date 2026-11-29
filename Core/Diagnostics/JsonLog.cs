using System.Text.Json;

namespace InstantReplay.Poc.Diagnostics;

internal sealed class JsonLog
{
    private readonly TextWriter _writer;
    private readonly object _gate = new();
    private Exception? _writeFailure;

    public JsonLog(TextWriter? writer = null) => _writer = writer ?? Console.Error;
    public Exception? WriteFailure => Volatile.Read(ref _writeFailure);

    public void Info(string name, object data) => Write("info", name, data);
    public void Error(string name, Exception error) => Write("error", name, new
    {
        error = error.GetType().Name, error.Message, hresult = $"0x{error.HResult:X8}", error.StackTrace,
        details = error.ToString()
    });

    private void Write(string level, string name, object data)
    {
        try
        {
            var entry = JsonSerializer.Serialize(new { time = DateTimeOffset.UtcNow, level, name, data });
            lock (_gate) _writer.WriteLine(entry);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Interlocked.CompareExchange(ref _writeFailure, error, null);
            try { if (!ReferenceEquals(_writer, Console.Error)) Console.Error.WriteLine(error); }
            catch { }
        }
    }
}
