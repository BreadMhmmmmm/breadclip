using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.VisualBasic.FileIO;

namespace InstantReplay.Tray;

internal sealed record GameFrameSample(string Chain, int Frames, double Seconds, double Fps, double P95Ms);
internal sealed record GameImpactResult(string Game, GameFrameSample Before, GameFrameSample Recording, GameFrameSample After)
{
    internal string Configuration { get; init; } = "";
    internal string Profile { get; init; } = "";
    internal DateTimeOffset MeasuredAt { get; init; } = DateTimeOffset.Now;
    internal double Baseline => (Before.Fps + After.Fps) / 2;
    internal double ChangePercent => (Recording.Fps / Baseline - 1) * 100;
    internal double DriftPercent => Math.Abs(Before.Fps - After.Fps) / Baseline * 100;
    internal bool Comparable => Before.Chain == Recording.Chain && Before.Chain == After.Chain && DriftPercent <= 5;
    internal string Summary => Comparable ? $"Last check: {ChangePercent:+0.0;-0.0;0.0}% FPS" : "Scene changed — repeat check";
}

// Optional, bounded observer. No injection, service, elevation or frame-event files.
// Only runs during an explicitly requested comparison; every session has a unique name.
internal static class GameFrameObserver
{
    private const string ExpectedHash = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";
    internal static string ToolPath => Path.Combine(AppContext.BaseDirectory, "Telemetry", "PresentMon-2.6.0-x64.exe");
    internal static async Task ValidateToolAsync(CancellationToken token)
    {
        if (!File.Exists(ToolPath)) throw new IOException("FPS measurement tool is missing. Reinstall Bread Clip to restore it.");
        using var file = File.OpenRead(ToolPath);
        if (Convert.ToHexString(await SHA256.HashDataAsync(file, token)) != ExpectedHash)
            throw new IOException("FPS measurement tool failed verification. Reinstall Bread Clip to restore it.");
    }
    private static Process Start(IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(ToolPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new IOException("Could not start FPS measurement.");
    }
    internal static async Task<GameFrameSample?> MeasureAsync(int pid, int seconds, bool preflight, CancellationToken token, IProgress<GameFrameSample>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        var session = "BreadClip-FPS-" + Guid.NewGuid().ToString("N");
        string[] options = ["--process_id", pid.ToString(CultureInfo.InvariantCulture), "--session_name", session,
            "--timed", seconds.ToString(CultureInfo.InvariantCulture), "--terminate_after_timed", "--terminate_on_proc_exit",
            "--no_console_stats", "--no_track_input", "--no_track_gpu", "--no_track_display", "--v1_metrics", preflight ? "--no_csv" : "--output_stdout"];
        using var process = Start(options);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds + 12));
        var error = process.StandardError.ReadToEndAsync();
        var data = Task.Run(() => Parse(process.StandardOutput, pid, !preflight, progress), CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            var message = await error;
            if (process.ExitCode != 0)
                throw new IOException(message.Contains("denied", StringComparison.OrdinalIgnoreCase)
                    ? "FPS check unavailable: Windows or this game blocked frame tracing. Recording still works. No settings or permissions were changed."
                    : $"FPS observer stopped (code {process.ExitCode}). This game may not support frame tracing.");
            return await data;
        }
        finally
        {
            // Stop the owned ETW session before terminating a stuck observer.
            if (!process.HasExited)
            {
                using var stop = Start(["--session_name", session, "--terminate_existing_session"]);
                var stdout = stop.StandardOutput.ReadToEndAsync(); var stderr = stop.StandardError.ReadToEndAsync();
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try { await stop.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { stop.Kill(); }
                await Task.WhenAll(stdout, stderr);
                using var exit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try { await process.WaitForExitAsync(exit.Token); } catch (OperationCanceledException) { process.Kill(); await process.WaitForExitAsync(); }
            }
            // Observe reader failures even on cancellation/startup failure.
            try { await data; } catch { }
            await error;
        }
    }
    internal static GameFrameSample? Parse(TextReader reader, int pid, bool required = true, IProgress<GameFrameSample>? progress = null)
    {
        using var csv = new TextFieldParser(reader) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true };
        csv.SetDelimiters(",");
        if (csv.EndOfData) { if (!required) return null; throw new IOException("No game frames were received."); }
        var header = csv.ReadFields()!;
        var process = Array.IndexOf(header, "ProcessID"); var chain = Array.IndexOf(header, "SwapChainAddress"); var interval = Array.IndexOf(header, "msBetweenPresents");
        if (process < 0 || chain < 0 || interval < 0) throw new IOException("FPS observer returned an unsupported frame format.");
        var chains = new Dictionary<string, List<double>>(); var rows = 0; var reported=Stopwatch.StartNew();
        while (!csv.EndOfData)
        {
            var fields = csv.ReadFields()!;
            if (++rows > 200_000 || fields.Length <= Math.Max(process, Math.Max(chain, interval))) throw new IOException("FPS sample exceeded its safe limits.");
            if (!int.TryParse(fields[process], out var actual) || actual != pid) throw new IOException("FPS observer returned frames from a different process.");
            if (!chains.TryGetValue(fields[chain], out var times))
            { if (chains.Count >= 32) throw new IOException("Too many game rendering surfaces to compare reliably."); chains[fields[chain]] = times = []; }
            if (double.TryParse(fields[interval], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value > 0) times.Add(value);
            if(progress is not null && reported.ElapsedMilliseconds>=750)
            {
                var dominant=chains.OrderByDescending(pair=>pair.Value.Count).First();
                var recent=new List<double>();double span=0;
                foreach(var ms in dominant.Value.Skip(1).Reverse()){recent.Add(ms);span+=ms;if(span>=2000)break;}
                if(recent.Count>2&&span>=500){recent.Sort();progress.Report(new(dominant.Key,recent.Count,span/1000,recent.Count*1000/span,recent[(int)Math.Ceiling(recent.Count*.95)-1]));reported.Restart();}
            }
        }
        var active = chains.OrderByDescending(pair => pair.Value.Count).FirstOrDefault();
        var values = active.Value?.Skip(1).Order().ToArray() ?? [];
        var duration = values.Sum() / 1000;
        if (values.Length < 2 || duration < 15) throw new IOException("Not enough game frames. Keep the game foreground and retry in a running scene.");
        return new(active.Key, values.Length, duration, values.Length / duration, values[(int)Math.Ceiling(values.Length * .95) - 1]);
    }
}
