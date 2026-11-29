using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InstantReplay.Tray;

internal sealed record AppRelease(
    Version Version,
    Uri Download,
    long Bytes,
    string Sha256,
    string Notes = "",
    bool Prerelease = true,
    DateTimeOffset? PublishedAt = null,
    Uri? Sha256Asset = null);

internal readonly record struct UpdateDownloadProgress(
    int Percent,
    long DownloadedBytes,
    long TotalBytes,
    double BytesPerSecond,
    bool PausedForGame = false);

internal sealed record UpdateCheckResult(
    AppRelease? Latest,
    IReadOnlyList<AppRelease> History,
    string? ETag,
    bool NotModified);

internal sealed class AppUpdates : IDisposable
{
    internal const string Repository = "BreadMhmmmmm/breadclip";
    internal static readonly Uri Feed = new($"https://api.github.com/repos/{Repository}/releases?per_page=20");
    internal static Version Current => typeof(AppUpdates).Assembly.GetName().Version!;
    private readonly HttpClient _http;
    private byte[]? _cachedFeedJson;
    private string? _cachedEtag;

    internal AppUpdates(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("BreadClip/" + Current);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.Timeout = TimeSpan.FromMinutes(10);
    }

    internal async Task<AppRelease?> CheckAsync(CancellationToken cancel = default)
        => (await CheckDetailedAsync(UpdateChannel.Preview, null, cancel)).Latest;

    internal async Task<UpdateCheckResult> CheckDetailedAsync(
        UpdateChannel channel = UpdateChannel.Preview,
        string? etag = null,
        CancellationToken cancel = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));

        using var request = new HttpRequestMessage(HttpMethod.Get, Feed);
        var effectiveEtag = etag ?? _cachedEtag;
        if (!string.IsNullOrWhiteSpace(effectiveEtag) && _cachedFeedJson is not null)
            request.Headers.TryAddWithoutValidation("If-None-Match", effectiveEtag);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (response.StatusCode == HttpStatusCode.NotModified && _cachedFeedJson is not null)
        {
            var latestCached = ReadRelease(_cachedFeedJson, Current, channel);
            var historyCached = ReadHistory(_cachedFeedJson, channel);
            return new UpdateCheckResult(latestCached, historyCached, effectiveEtag, NotModified: true);
        }
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new IOException("The update repository is not publicly available yet.");
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            var resetText = FormatRateLimitReset(response);
            throw new IOException($"GitHub update check rate limit reached.{resetText} Try again shortly.");
        }
        response.EnsureSuccessStatusCode();

        var data = await ReadLimitedAsync(response, 2_000_000, deadline.Token);
        var newEtag = response.Headers.ETag?.Tag;
        _cachedFeedJson = data;
        _cachedEtag = newEtag;

        var latest = ReadRelease(data, Current, channel);
        if (latest is { Sha256.Length: 0, Sha256Asset: not null })
        {
            var resolvedHash = await FetchSha256AssetAsync(latest.Sha256Asset, deadline.Token);
            latest = latest with { Sha256 = resolvedHash };
        }
        var history = ReadHistory(data, channel);
        return new UpdateCheckResult(latest, history, newEtag, NotModified: false);
    }

    private static string FormatRateLimitReset(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var values) &&
            long.TryParse(values.FirstOrDefault(), out var unix))
        {
            var remaining = DateTimeOffset.FromUnixTimeSeconds(unix) - DateTimeOffset.UtcNow;
            if (remaining.TotalMinutes >= 1) return $" Resets in ~{Math.Ceiling(remaining.TotalMinutes):F0} min.";
        }
        return "";
    }

    private async Task<string> FetchSha256AssetAsync(Uri shaUrl, CancellationToken cancel)
    {
        ValidateAssetUrl(shaUrl);
        using var response = await _http.GetAsync(shaUrl, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != "https")
            throw new IOException("Update checksum download must stay on HTTPS.");
        var bytes = await ReadLimitedAsync(response, 4096, cancel);
        var text = System.Text.Encoding.ASCII.GetString(bytes).Trim();
        var match = Regex.Match(text, @"\A([0-9a-fA-F]{64})(?:\s|\z)");
        if (!match.Success) throw new InvalidDataException("The update has no valid SHA256 download checksum.");
        return match.Groups[1].Value;
    }

    private static void ValidateAssetUrl(Uri url)
    {
        if (url.Scheme != "https" || url.Host != "github.com" ||
            !url.AbsolutePath.StartsWith("/" + Repository + "/releases/download/", StringComparison.Ordinal))
            throw new InvalidDataException("Unexpected update download address.");
    }

    internal static AppRelease? ReadRelease(byte[] json, Version current)
        => ReadRelease(json, current, UpdateChannel.Preview);

    internal static AppRelease? ReadRelease(byte[] json, Version current, UpdateChannel channel)
    {
        using var document = JsonDocument.Parse(json);
        AppRelease? newest = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var prerelease = release.TryGetProperty("prerelease", out var pre) && pre.GetBoolean();
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            var isPreviewTag = prerelease || tag.Contains('-', StringComparison.Ordinal);
            if (channel == UpdateChannel.Stable && isPreviewTag) continue;
            if (!Version.TryParse(tag.TrimStart('v').Split('-')[0], out var parsed)) continue;
            var version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
            if (version <= current || newest is not null && version <= newest.Version) continue;
            var candidate = ParseReleaseAssets(release, version, isPreviewTag);
            if (candidate is not null) newest = candidate;
        }
        return newest;
    }

    internal static IReadOnlyList<AppRelease> ReadHistory(byte[] json, UpdateChannel channel = UpdateChannel.Preview)
    {
        using var document = JsonDocument.Parse(json);
        var list = new List<AppRelease>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var prerelease = release.TryGetProperty("prerelease", out var pre) && pre.GetBoolean();
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            var isPreviewTag = prerelease || tag.Contains('-', StringComparison.Ordinal);
            if (channel == UpdateChannel.Stable && isPreviewTag) continue;
            if (!Version.TryParse(tag.TrimStart('v').Split('-')[0], out var parsed)) continue;
            var version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
            try
            {
                var candidate = ParseReleaseAssets(release, version, isPreviewTag);
                if (candidate is not null) list.Add(candidate);
            }
            catch (InvalidDataException) { }
        }
        return list.OrderByDescending(r => r.Version).Take(12).ToArray();
    }

    private static AppRelease? ParseReleaseAssets(JsonElement release, Version version, bool prerelease)
    {
        Uri? shaAssetUrl = null;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() == "BreadClip-win-x64.zip.sha256")
            {
                var u = new Uri(asset.GetProperty("browser_download_url").GetString()!);
                ValidateAssetUrl(u);
                shaAssetUrl = u;
            }
        }
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != "BreadClip-win-x64.zip") continue;
            var url = new Uri(asset.GetProperty("browser_download_url").GetString()!);
            ValidateAssetUrl(url);
            var size = asset.GetProperty("size").GetInt64();
            var digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() ?? "" : "";
            string sha256;
            if (Regex.IsMatch(digest, @"\Asha256:[0-9a-fA-F]{64}\z")) sha256 = digest[7..];
            else if (shaAssetUrl is not null && string.IsNullOrEmpty(digest)) sha256 = "";
            else throw new InvalidDataException("The update has no valid SHA256 download checksum.");
            if (size <= 0 || size > 1_500_000_000)
                throw new InvalidDataException("The update package size is invalid.");
            var notes = release.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
            DateTimeOffset? published = release.TryGetProperty("published_at", out var pub) &&
                DateTimeOffset.TryParse(pub.GetString(), out var dt) ? dt : null;
            return new AppRelease(version, url, size, sha256,
                notes.Length > 12000 ? notes[..12000] + "…" : notes,
                prerelease, published, shaAssetUrl);
        }
        return null;
    }

    internal static void EnsureSufficientDiskSpace(string directory, long packageBytes)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(directory));
            if (string.IsNullOrEmpty(root)) return;
            var drive = new DriveInfo(root);
            // Reserve 3.5x package size (zip + extracted payload + headroom) or at least 256 MB.
            var required = Math.Max((long)(packageBytes * 3.5), 256L * 1024 * 1024);
            if (drive.IsReady && drive.AvailableFreeSpace < required)
                throw new IOException($"Not enough free disk space on {drive.Name} (need ~{required / 1_048_576} MB free, only {drive.AvailableFreeSpace / 1_048_576} MB available).");
        }
        catch (IOException) { throw; }
        catch { }
    }

    internal Task<string> DownloadAsync(AppRelease release, string installation, IProgress<int>? progress, CancellationToken cancel)
        => DownloadAsync(release, installation,
            progress is null ? null : new Progress<UpdateDownloadProgress>(p => progress.Report(p.Percent)),
            shouldPause: null, cancel: cancel);

    internal async Task<string> DownloadAsync(
        AppRelease release,
        string installation,
        IProgress<UpdateDownloadProgress>? progress,
        Func<bool>? shouldPause,
        CancellationToken cancel)
    {
        installation = Path.GetFullPath(installation).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Directory.GetParent(installation)?.FullName ?? throw new IOException("Invalid installation folder.");
        EnsureSufficientDiskSpace(parent, release.Bytes);

        // Stage beside the installation so the final replacement is an atomic same-volume rename.
        var staging = Path.Combine(parent, ".BreadClip-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var sha = release.Sha256;
            if (string.IsNullOrEmpty(sha))
            {
                if (release.Sha256Asset is null) throw new InvalidDataException("The update has no valid SHA256 download checksum.");
                sha = await FetchSha256AssetAsync(release.Sha256Asset, cancel);
            }

            var zip = Path.Combine(staging, "download.zip");
            await DownloadWithRetryAsync(release.Download, release.Bytes, zip, progress, shouldPause, cancel);

            await using (var file = File.OpenRead(zip))
            {
                var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancel));
                if (!actualHash.Equals(sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Update checksum did not match. Nothing was installed.");
            }

            var payload = await Task.Run(() => ExtractVerified(zip, staging, release.Version), cancel);
            File.Delete(zip);
            return payload;
        }
        catch
        {
            try { Directory.Delete(staging, true); } catch { }
            throw;
        }
    }

    private async Task DownloadWithRetryAsync(
        Uri url,
        long expectedBytes,
        string destinationZip,
        IProgress<UpdateDownloadProgress>? progress,
        Func<bool>? shouldPause,
        CancellationToken cancel)
    {
        const int maxAttempts = 4;
        long downloaded = 0;
        var sw = Stopwatch.StartNew();
        long speedWindowStart = 0;
        long speedWindowBytes = 0;
        double currentSpeed = 0;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (File.Exists(destinationZip)) downloaded = new FileInfo(destinationZip).Length;
                if (downloaded > expectedBytes) { File.Delete(destinationZip); downloaded = 0; }
                if (downloaded == expectedBytes) return;

                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (downloaded > 0) request.Headers.Range = new RangeHeaderValue(downloaded, null);

                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
                if (downloaded > 0 && response.StatusCode == HttpStatusCode.OK)
                {
                    // Server ignored Range header; restart cleanly from byte 0.
                    downloaded = 0;
                }
                else if (response.StatusCode is HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    downloaded = 0;
                    if (File.Exists(destinationZip)) File.Delete(destinationZip);
                    continue;
                }
                else if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    throw new IOException("GitHub download rate limit reached. Try again in a few minutes.");
                }
                else
                {
                    response.EnsureSuccessStatusCode();
                }

                if (response.RequestMessage?.RequestUri?.Scheme != "https")
                    throw new IOException("Update download must stay on HTTPS.");

                if (downloaded == 0 && response.Content.Headers.ContentLength is { } length && length != expectedBytes)
                    throw new InvalidDataException("Update download size changed.");

                var mode = downloaded > 0 ? FileMode.Append : FileMode.Create;
                await using var source = await response.Content.ReadAsStreamAsync(cancel);
                await using var output = new FileStream(destinationZip, mode, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                speedWindowStart = sw.ElapsedMilliseconds;
                speedWindowBytes = 0;

                for (int read; (read = await source.ReadAsync(buffer, cancel)) > 0;)
                {
                    while (shouldPause?.Invoke() == true)
                    {
                        progress?.Report(new UpdateDownloadProgress(
                            (int)(downloaded * 100 / Math.Max(1, expectedBytes)),
                            downloaded, expectedBytes, 0, PausedForGame: true));
                        await Task.Delay(500, cancel);
                    }

                    downloaded += read;
                    if (downloaded > expectedBytes)
                        throw new InvalidDataException("Update download is larger than expected.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel);

                    speedWindowBytes += read;
                    var nowMs = sw.ElapsedMilliseconds;
                    var deltaMs = nowMs - speedWindowStart;
                    if (deltaMs >= 250)
                    {
                        currentSpeed = speedWindowBytes * 1000.0 / deltaMs;
                        speedWindowStart = nowMs;
                        speedWindowBytes = 0;
                    }
                    progress?.Report(new UpdateDownloadProgress(
                        (int)(downloaded * 100 / Math.Max(1, expectedBytes)),
                        downloaded, expectedBytes, currentSpeed, PausedForGame: false));
                }

                if (downloaded != expectedBytes)
                    throw new IOException("Update download was interrupted before completion.");
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !cancel.IsCancellationRequested &&
                ex is HttpRequestException or IOException or TaskCanceledException &&
                ex is not InvalidDataException)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)), cancel);
            }
        }
    }

    internal static string ExtractVerified(string zip, string staging, Version expected)
    {
        var destination = Path.Combine(staging, "payload");
        Directory.CreateDirectory(destination);
        using (var archive = ZipFile.OpenRead(zip))
        {
            if (archive.Entries.Count > 5000) throw new InvalidDataException("Too many update files.");
            long bytes = 0;
            foreach (var entry in archive.Entries)
            {
                bytes += entry.Length;
                if (bytes > 4_000_000_000) throw new InvalidDataException("Update unpacked size is too large.");
                var name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith("BreadClip-win-x64/", StringComparison.Ordinal) || name.Contains(':') ||
                    name.Split('/').Any(p => p is ".." or ".") || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("Unsafe update archive path.");
                var relative = name["BreadClip-win-x64/".Length..];
                if (relative.Length == 0) continue;
                var path = SafePath(destination, relative);
                if (name.EndsWith('/')) Directory.CreateDirectory(path);
                else { Directory.CreateDirectory(Path.GetDirectoryName(path)!); entry.ExtractToFile(path, false); }
            }
        }
        VerifyPayload(destination, expected);
        return destination;
    }

    internal static string SafePath(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Contains(':') || relative.Split('/', '\\').Any(p => p is ".." or "."))
            throw new InvalidDataException("Unsafe update path.");
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Update path escapes its folder.");
        return path;
    }

    internal static void VerifyPayload(string root, Version expected)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        var version = manifest.RootElement.GetProperty("version").GetString()!.Split('-')[0];
        if (!Version.TryParse(version, out var parsed) || parsed.Major != expected.Major || parsed.Minor != expected.Minor || parsed.Build != expected.Build)
            throw new InvalidDataException("Update package version does not match the release.");
        if (manifest.RootElement.TryGetProperty("minimumWindowsBuild", out var minBuildEl) &&
            minBuildEl.TryGetInt32(out var minBuild) && Environment.OSVersion.Version.Build < minBuild)
            throw new InvalidDataException($"This update requires Windows 11 build {minBuild} or newer.");

        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(root, "manifest.json") };
        foreach (var item in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            var path = SafePath(root, item.GetProperty("path").GetString()!);
            if (!files.Add(path) || !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                new FileInfo(path).Length != item.GetProperty("bytes").GetInt64())
                throw new InvalidDataException("Update payload is missing or invalid.");
            using var input = File.OpenRead(path);
            var hash = Convert.ToHexString(SHA256.HashData(input));
            if (!hash.Equals(item.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Update file checksum failed.");
        }
        if (Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(path => !files.Contains(path)))
            throw new InvalidDataException("Update contains unlisted files.");
        foreach (var required in new[] { "Bread Clip.exe", "InstantReplay.Tray.dll", "InstantReplay.Core.dll", "coreclr.dll", "UpdateInstaller.ps1" })
            if (!files.Contains(Path.Combine(root, required)))
                throw new InvalidDataException("Update package is incomplete.");
        var exePath = Path.Combine(root, "Bread Clip.exe");
        if (FileVersionInfo.GetVersionInfo(exePath).FileVersion != expected.ToString())
            throw new InvalidDataException("Update executable version does not match.");
    }

    internal static string? ReadAuthenticodeSigner(string executablePath)
    {
        try
        {
#pragma warning disable SYSLIB0057 // CreateFromSignedFile is the built-in Authenticode PE signer reader on Windows.
            using var cert = X509Certificate.CreateFromSignedFile(executablePath);
#pragma warning restore SYSLIB0057
            return cert.Subject;
        }
        catch { return null; }
    }

    internal static void CleanupOldStagingAndRollbacks(string installation, string? keepStage = null)
    {
        try
        {
            var parent = Directory.GetParent(Path.GetFullPath(installation).TrimEnd(Path.DirectorySeparatorChar))?.FullName;
            if (parent is null || !Directory.Exists(parent)) return;

            // Remove abandoned staging folders older than 2 hours (never touching active staged payload).
            foreach (var dir in Directory.EnumerateDirectories(parent, ".BreadClip-update-*"))
            {
                if (keepStage is not null && dir.Equals(keepStage, StringComparison.OrdinalIgnoreCase)) continue;
                if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(dir) > TimeSpan.FromHours(2))
                    try { Directory.Delete(dir, true); } catch { }
            }

            // Retain only the single most recent rollback folder (if < 7 days old) to prevent disk bloat.
            var rollbacks = Directory.EnumerateDirectories(parent, ".BreadClip-rollback-*")
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .ToArray();
            for (var i = 0; i < rollbacks.Length; i++)
            {
                if (i == 0 && DateTime.UtcNow - Directory.GetLastWriteTimeUtc(rollbacks[i]) < TimeSpan.FromDays(7)) continue;
                try { Directory.Delete(rollbacks[i], true); } catch { }
            }
        }
        catch { }
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit, CancellationToken cancel)
    {
        await using var input = await response.Content.ReadAsStreamAsync(cancel);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        for (int read; (read = await input.ReadAsync(buffer, cancel)) > 0;)
        {
            if (output.Length + read > limit) throw new IOException("Update response is too large.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    public void Dispose() => _http.Dispose();
}
