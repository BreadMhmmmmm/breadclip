using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using NAudio.Wave;

namespace InstantReplay.Tray;

internal sealed record CaptionCue(double Start, double End, string Speaker, string Text);

// Optional tools live in user data, never in the recording pipeline. Native AI
// libraries run in a cancellable, low-priority process and unload when it exits.
internal sealed class LocalCaptionService(string appDirectory)
{
    internal static IReadOnlyList<CaptionCue> Retime(IReadOnlyList<CaptionCue> cues, VideoEdit edit) => cues
        .Where(c => c.End > edit.Start.TotalSeconds && c.Start < edit.End.TotalSeconds)
        .Select(c => c with { Start = edit.OutputAt(c.Start), End = edit.OutputAt(c.End) }).Where(c => c.End > c.Start).ToArray();

    private sealed record Download(string Url, string Sha256, long Bytes, string Path, string Kind);
    private sealed record Manifest(int Version, long DownloadBytes, Download[] Files);
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string Assets => Path.Combine(AppContext.BaseDirectory, "Captions");
    private static Manifest Downloads => JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(Assets, "downloads.json")), Json) ?? throw new InvalidDataException("Caption download manifest missing.");
    private readonly string _root = Path.Combine(appDirectory, "Addons");
    private string Installed => Path.Combine(_root, "Captions-v1");
    private static string Identity => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Assets, "downloads.json"))));
    internal bool InstalledAlready => File.Exists(Path.Combine(Installed, "ready.txt")) && File.ReadAllText(Path.Combine(Installed, "ready.txt")) == Identity;
    internal long DownloadBytes => Downloads.DownloadBytes;

    internal async Task InstallAsync(IProgress<string>? progress, CancellationToken token)
    {
        if (InstalledAlready) return;
        Directory.CreateDirectory(_root);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_root))!).AvailableFreeSpace < 1_000_000_000)
            throw new IOException("Free at least 1 GB on the app-data drive before downloading AI captions.");
        using var installLock = new FileStream(Path.Combine(_root, "captions-install.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (InstalledAlready) return;
        var stage = Path.Combine(_root, "captions-stage-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            long downloaded = 0;
            var manifest = Downloads;
            foreach (var item in manifest.Files)
            {
                token.ThrowIfCancellationRequested();
                var destination = Child(stage, item.Path); Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var response = await client.GetAsync(item.Url, HttpCompletionOption.ResponseHeadersRead, token); response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    var buffer = new byte[65536]; long bytes = 0; var last = -1;
                    while (true)
                    {
                        var count = await input.ReadAsync(buffer, token); if (count == 0) break;
                        bytes += count; if (bytes > item.Bytes) throw new InvalidDataException("Caption download exceeds its expected size.");
                        await output.WriteAsync(buffer.AsMemory(0, count), token);
                        var percent = (int)((downloaded + bytes) * 100 / manifest.DownloadBytes);
                        if (percent != last) { progress?.Report($"Downloading local AI tools · {percent}%"); last = percent; }
                    }
                    if (bytes != item.Bytes) throw new InvalidDataException("Caption download is incomplete.");
                }
                await using (var file = File.OpenRead(destination))
                    if (!Convert.ToHexString(await SHA256.HashDataAsync(file, token)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Caption download failed its integrity check.");
                downloaded += item.Bytes;
                if (item.Kind is "wheel" or "python")
                {
                    progress?.Report("Installing local AI tools…");
                    var target = item.Kind == "python" ? Path.Combine(stage, "runtime") : Path.Combine(stage, "runtime", "Lib", "site-packages");
                    await Task.Run(() => Extract(destination, target, token), token);
                }
            }
            await File.WriteAllTextAsync(Path.Combine(stage, "runtime", "python313._pth"), "python313.zip\n.\nLib/site-packages\nimport site\n", token);
            await RunAsync(stage, ["setup", stage], progress, token);
            foreach (var item in manifest.Files.Where(item => item.Kind is "wheel" or "python" or "archive")) File.Delete(Child(stage, item.Path));
            await File.WriteAllTextAsync(Path.Combine(stage, "ready.txt"), Identity, token);
            token.ThrowIfCancellationRequested();
            // A failed/replaced add-on stays recoverable until the new one is ready.
            var old = Path.Combine(_root, "captions-old-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(Installed)) Directory.Move(Installed, old);
            try { Directory.Move(stage, Installed); }
            catch { if (Directory.Exists(old)) Directory.Move(old, Installed); throw; }
            if (Directory.Exists(old)) DeleteOwnedDirectory(old, _root);
        }
        finally { if (Directory.Exists(stage)) DeleteOwnedDirectory(stage, _root); }
    }

    private static void Extract(string archive, string target, CancellationToken token)
    {
        Directory.CreateDirectory(target); long total = 0;
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > 50000) throw new InvalidDataException("Unexpected caption archive.");
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested(); total += entry.Length;
            if (total > 1_500_000_000) throw new InvalidDataException("Caption archive is too large.");
            var path = Child(target, entry.FullName);
            if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!); entry.ExtractToFile(path, overwrite: false);
        }
    }
    private static string Child(string root, string relative)
    {
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe caption asset path.");
        return path;
    }
    private static void DeleteOwnedDirectory(string path, string parent)
    {
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(parent), StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe caption cleanup path.");
        Directory.Delete(path, recursive: true);
    }
    private async Task<T> InWorkspaceAsync<T>(Func<string, Task<T>> operation)
    {
        var root = Path.Combine(_root, "Jobs"); Directory.CreateDirectory(root);
        var job = Path.Combine(root, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(job);
        try { return await operation(job); }
        finally { DeleteOwnedDirectory(job, root); }
    }
    internal Task<IReadOnlyList<CaptionCue>> GenerateAsync(string source, IReadOnlyDictionary<int, double> gains, double master, TimeSpan duration,
        IProgress<string>? progress, CancellationToken token) => InWorkspaceAsync<IReadOnlyList<CaptionCue>>(async job =>
    {
        if (!InstalledAlready) throw new InvalidOperationException("Download the optional AI captions tools first.");
        if (duration.TotalHours > 2) throw new ArgumentException("AI captions currently support clips up to two hours long.");
        progress?.Report("Preparing audio locally…");
        var audio = Path.Combine(job, "audio.wav");
        await Task.Run(() => WriteAudio(source, audio, gains, master, token), token);
        var output = Path.Combine(job, "captions.json");
        await RunAsync(Installed, ["transcribe", Installed, audio, output], progress, token);
        var cues = JsonSerializer.Deserialize<CaptionCue[]>(await File.ReadAllTextAsync(output, token), Json) ?? [];
        Validate(cues, duration.TotalSeconds);
        return cues;
    });
    internal static void Validate(IReadOnlyList<CaptionCue> cues, double duration)
    {
        if (cues.Count > 100000) throw new InvalidDataException("Too many captions.");
        var previous = 0d;
        foreach (var cue in cues)
        {
            if (!double.IsFinite(cue.Start) || !double.IsFinite(cue.End) || cue.Start < previous || cue.End <= cue.Start || cue.End > duration + 1 ||
                string.IsNullOrWhiteSpace(cue.Text) || cue.Text.Length > 500 || string.IsNullOrWhiteSpace(cue.Speaker) || cue.Speaker.Length > 80)
                throw new InvalidDataException("A caption has invalid timing, speaker or text.");
            previous = cue.Start;
        }
    }
    private static void WriteAudio(string source, string destination, IReadOnlyDictionary<int, double> gains, double master, CancellationToken token)
    {
        using var audio = new DecodedClipAudio(source); audio.MasterGain = master;
        foreach (var (stream, gain) in gains) audio.SetGain(stream, gain);
        if (audio.Tracks.Count == 0) throw new InvalidOperationException("This video has no audio to caption.");
        using var writer = new WaveFileWriter(destination, new WaveFormat(16000, 16, 1));
        var samples = 0; var sum = 0; var buffer = new byte[4096]; var at = 0;
        while (audio.ReadPacket(token: token) is { } packet)
        {
            for (var i = 0; i < packet.Mixed.Length; i += 4)
            {
                sum += BinaryPrimitives.ReadInt16LittleEndian(packet.Mixed.AsSpan(i, 2)) + BinaryPrimitives.ReadInt16LittleEndian(packet.Mixed.AsSpan(i + 2, 2));
                if (++samples < 3) continue;
                BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(at, 2), (short)(sum / 6)); at += 2; samples = sum = 0;
                if (at == buffer.Length) { writer.Write(buffer, 0, at); at = 0; }
            }
        }
        if (at > 0) writer.Write(buffer, 0, at);
    }
    internal Task BurnAsync(string source, string destination, IReadOnlyList<CaptionCue> cues, double offset, bool speakers, IProgress<string>? progress, CancellationToken token, double place = 1) =>
        InWorkspaceAsync(async job =>
        {
            source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
            if (!InstalledAlready) throw new InvalidOperationException("The local caption tools are unavailable.");
            if (source.Equals(destination, StringComparison.OrdinalIgnoreCase) || File.Exists(destination)) throw new IOException("Choose a new file for caption export.");
            if (!double.IsFinite(place) || place is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(place));
            if (!double.IsFinite(offset) || offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            double duration;
            using (var reader = new DecodedClipAudio(source)) duration = reader.Duration.TotalSeconds;
            cues = cues.Where(cue => cue.End > offset && cue.Start < offset + duration)
                .Select(cue => cue with { Start = Math.Max(offset, cue.Start), End = Math.Min(offset + duration, cue.End) }).ToArray();
            Validate(cues, offset + duration);
            var json = Path.Combine(job, "captions.json"); await File.WriteAllTextAsync(json, JsonSerializer.Serialize(cues, Json), token);
            try
            {
                await RunAsync(Installed, ["burn", source, destination, json, offset.ToString(CultureInfo.InvariantCulture), speakers ? "1" : "0", place.ToString(CultureInfo.InvariantCulture)], progress, token);
                ClipAudioLayout.Read(source)?.Append(destination);
                using var check = new DecodedClipAudio(destination); // Validate copied source-track mapping.
                _ = InstantReplay.Poc.Diagnostics.ClipMediaAnalysis.Thumbnail(destination, token);
            }
            catch { if (File.Exists(destination)) File.Delete(destination); throw; }
            return true;
        });
    private static async Task RunAsync(string installed, string[] arguments, IProgress<string>? progress, CancellationToken token)
    {
        var start = new ProcessStartInfo(Path.Combine(installed, "runtime", "python.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = installed };
        start.ArgumentList.Add("-I"); start.ArgumentList.Add("-u"); start.ArgumentList.Add(Path.Combine(Assets, "worker.py"));
        foreach (var value in arguments) start.ArgumentList.Add(value);
        start.Environment["HF_HUB_OFFLINE"] = "1"; start.Environment["HF_HUB_DISABLE_TELEMETRY"] = "1";
        start.Environment["OMP_NUM_THREADS"] = "2"; start.Environment["OPENBLAS_NUM_THREADS"] = "2";
        using var process = Process.Start(start) ?? throw new IOException("The local caption worker could not start.");
        try
        {
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (System.ComponentModel.Win32Exception) { }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromHours(4));
            var errors = ReadErrorsAsync(process.StandardError);
            var output = ReadProgressAsync(process.StandardOutput, progress);
            await process.WaitForExitAsync(deadline.Token); await output; var detail = await errors;
            if (process.ExitCode != 0)
            {
                var message = detail.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "The worker exited unexpectedly.";
                throw new IOException("Local captions failed: " + (message.Length > 300 ? message[..300] : message), new IOException(detail));
            }
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }
    private static async Task<string> ReadErrorsAsync(StreamReader reader)
    {
        var tail = "";
        while (await reader.ReadLineAsync() is { } line) { tail += line + "\n"; if (tail.Length > 4000) tail = tail[^4000..]; }
        return tail;
    }
    private static async Task ReadProgressAsync(StreamReader reader, IProgress<string>? progress)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                if (json.RootElement.TryGetProperty("message", out var message)) progress?.Report($"{message.GetString()} · {json.RootElement.GetProperty("percent").GetInt32()}%");
            }
            catch (JsonException) { } // Native inference libraries also emit diagnostics.
        }
    }
}
