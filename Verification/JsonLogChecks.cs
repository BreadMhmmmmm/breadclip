using System.Runtime.InteropServices;
using System.Text.Json;
using InstantReplay.Poc.Diagnostics;

internal static class JsonLogChecks
{
    public static void ErrorCauses()
    {
        using var output = new StringWriter();
        var log = new JsonLog(output);
        var native = CaptureNativeFailure();
        var wrapped = new IOException("Recording stopped.", native);
        var cleanup = new IOException("Expired video could not be deleted.");
        var errors = new Exception[]
        {
            native, wrapped, new AggregateException("Save and cleanup failed.", wrapped, cleanup)
        };
        foreach (var error in errors) log.Error("test_failure", error);
        if (log.WriteFailure is not null) throw new IOException("Error logging failed.", log.WriteFailure);
        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != errors.Length) throw new InvalidDataException("Error events were lost or split across lines.");
        for (var index = 0; index < errors.Length; index++)
        {
            using var entry = JsonDocument.Parse(lines[index]);
            var root = entry.RootElement;
            var data = root.GetProperty("data");
            var error = errors[index];
            if (root.GetProperty("level").GetString() != "error" ||
                root.GetProperty("name").GetString() != "test_failure" ||
                data.GetProperty("error").GetString() != error.GetType().Name ||
                data.GetProperty("Message").GetString() != error.Message ||
                data.GetProperty("hresult").GetString() != $"0x{error.HResult:X8}")
                throw new InvalidDataException("Error logging changed the existing event fields.");
            if (!data.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Error log omitted complete exception details.");
            var text = details.GetString()!;
            if (!text.Contains("0x887A0005", StringComparison.Ordinal) ||
                !text.Contains(native.Message, StringComparison.Ordinal) ||
                !text.Contains(nameof(CaptureNativeFailure), StringComparison.Ordinal) ||
                index >= 1 && !text.Contains(wrapped.Message, StringComparison.Ordinal) ||
                index == 2 && !text.Contains(cleanup.Message, StringComparison.Ordinal))
                throw new InvalidDataException("Error log lost a native HRESULT, cause stack, or aggregate cleanup failure.");
        }
    }

    private static COMException CaptureNativeFailure()
    {
        try { throw new COMException("Injected native device loss.", unchecked((int)0x887A0005)); }
        catch (COMException error) { return error; }
    }
}
