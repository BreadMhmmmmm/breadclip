using System.Drawing;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InstantReplay.Tray;

internal static class AppUpdateChecks
{
    static void Check(bool test,string message){if(!test)throw new InvalidDataException(message);}
    static byte[] Feed(string url="https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.0.0-preview/BreadClip-win-x64.zip",string? digest=null)=>JsonSerializer.SerializeToUtf8Bytes(new[]{new{draft=false,prerelease=true,tag_name="v9.0.0-preview",published_at="2026-11-24T12:00:00Z",body="## Features\n- **New feature**\n## Bug fixes\n- Fixed preview.",assets=new[]{new{name="BreadClip-win-x64.zip",browser_download_url=url,size=6,digest=digest??"sha256:"+new string('a',64)}}}});
    static void Reject(Action action){try{action();throw new Exception("Unsafe update was accepted.");}catch(InvalidDataException){}}
    internal static void Core()
    {
        var release=AppUpdates.ReadRelease(Feed(),new(1,0,0,0));Check(release?.Version==new Version(9,0,0,0),"Preview update was not discovered.");
        Check(release!.Notes.Contains("Bug fixes")&&UpdateAvailableDialog.PlainNotes(release.Notes).Contains("• New feature"),"Release notes were lost or not converted to display-only text.");
        Check(AppUpdates.ReadRelease(Feed(),new(9,0,0,0)) is null,"Same version was offered as an update.");
        Reject(()=>AppUpdates.ReadRelease(Feed("https://example.com/file.zip"),new(1,0,0,0)));
        Reject(()=>AppUpdates.ReadRelease(Feed(digest:"sha256:bad"),new(1,0,0,0)));

        // Channel filtering & history
        var mixedFeed = JsonSerializer.SerializeToUtf8Bytes(new object[]
        {
            new { draft = false, prerelease = true, tag_name = "v9.2.0-preview", published_at = "2026-11-25T00:00:00Z", body = "Preview notes",
                assets = new[] { new { name = "BreadClip-win-x64.zip", browser_download_url = "https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.2.0-preview/BreadClip-win-x64.zip", size = 6, digest = "sha256:" + new string('b', 64) } } },
            new { draft = false, prerelease = false, tag_name = "v9.1.0", published_at = "2026-11-20T00:00:00Z", body = "Stable notes",
                assets = new[] { new { name = "BreadClip-win-x64.zip", browser_download_url = "https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.1.0/BreadClip-win-x64.zip", size = 6, digest = "sha256:" + new string('c', 64) } } }
        });
        Check(AppUpdates.ReadRelease(mixedFeed, new(1, 0, 0, 0), UpdateChannel.Stable)?.Version == new Version(9, 1, 0, 0), "Stable channel did not filter out preview release.");
        Check(AppUpdates.ReadRelease(mixedFeed, new(1, 0, 0, 0), UpdateChannel.Preview)?.Version == new Version(9, 2, 0, 0), "Preview channel did not pick newest preview release.");
        Check(AppUpdates.ReadHistory(mixedFeed, UpdateChannel.Preview).Count == 2, "Release history did not return all matching releases.");
        Check(AppUpdates.ReadHistory(mixedFeed, UpdateChannel.Stable).Count == 1, "Stable release history included preview release.");

        // ETag 304 (two-step: first fetches & caches feed+ETag, second sends If-None-Match and receives 304)
        var etagCall = 0;
        using (var etagService = new AppUpdates(new ScriptedHandler(req =>
        {
            etagCall++;
            if (etagCall == 1)
            {
                var ok = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = req, Content = new ByteArrayContent(mixedFeed) };
                ok.Headers.ETag = new EntityTagHeaderValue("\"etag-1\"");
                return ok;
            }
            Check(req.Headers.IfNoneMatch.Any(t => t.Tag == "\"etag-1\""), "If-None-Match header was not sent on second check.");
            return new HttpResponseMessage(HttpStatusCode.NotModified) { RequestMessage = req };
        })))
        {
            var first = etagService.CheckDetailedAsync(UpdateChannel.Preview, null, CancellationToken.None).GetAwaiter().GetResult();
            Check(!first.NotModified && first.ETag == "\"etag-1\"" && first.Latest?.Version == new Version(9, 2, 0, 0), "Initial ETag check failed.");
            var second = etagService.CheckDetailedAsync(UpdateChannel.Preview, first.ETag, CancellationToken.None).GetAwaiter().GetResult();
            Check(second.NotModified && second.Latest?.Version == new Version(9, 2, 0, 0), "304 Not Modified did not return cached release.");
        }

        // Rate-limit 403 surfaces friendly rate-limit IOException
        using (var rateService = new AppUpdates(new ScriptedHandler(req =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.Forbidden) { RequestMessage = req };
            resp.Headers.Add("X-RateLimit-Remaining", "0");
            resp.Headers.Add("X-RateLimit-Reset", DateTimeOffset.UtcNow.AddMinutes(12).ToUnixTimeSeconds().ToString());
            return resp;
        })))
        {
            string? rateMsg = null;
            try { rateService.CheckDetailedAsync(UpdateChannel.Preview, null, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (IOException ex) { rateMsg = ex.Message; }
            Check(rateMsg is not null && rateMsg.Contains("rate limit", StringComparison.OrdinalIgnoreCase), "GitHub rate limit was not detected gracefully.");
        }

        // .sha256 sibling asset fallback when GitHub digest is absent
        var fallbackHash = new string('d', 64);
        var noDigestFeed = JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            new
            {
                draft = false, prerelease = false, tag_name = "v9.5.0", published_at = "2026-11-25T00:00:00Z", body = "Fallback test",
                assets = new object[]
                {
                    new { name = "BreadClip-win-x64.zip", browser_download_url = "https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.5.0/BreadClip-win-x64.zip", size = 6 },
                    new { name = "BreadClip-win-x64.zip.sha256", browser_download_url = "https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.5.0/BreadClip-win-x64.zip.sha256", size = 86 }
                }
            }
        });
        using (var fallbackService = new AppUpdates(new ScriptedHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = req, Content = new StringContent($"{fallbackHash}  BreadClip-win-x64.zip") };
            var ok = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = req, Content = new ByteArrayContent(noDigestFeed) };
            ok.Headers.ETag = new EntityTagHeaderValue("\"etag-2\"");
            return ok;
        })))
        {
            var res = fallbackService.CheckDetailedAsync(UpdateChannel.Stable, null, CancellationToken.None).GetAwaiter().GetResult();
            Check(res.Latest?.Version == new Version(9, 5, 0, 0) && res.Latest.Sha256.Equals(fallbackHash, StringComparison.OrdinalIgnoreCase) && res.ETag == "\"etag-2\"", ".sha256 asset fallback or ETag capture failed.");
        }

        var root=Path.Combine(Path.GetTempPath(),"breadclip-updates-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            Reject(()=>AppUpdates.SafePath(root,"../escaped"));Reject(()=>AppUpdates.SafePath(root,"x:stream"));
            var zip=Path.Combine(root,"unsafe.zip");using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(archive.CreateEntry("BreadClip-win-x64/../escaped").Open());writer.Write("bad");}
            Reject(()=>AppUpdates.ExtractVerified(zip,root,new(9,0,0,0)));Check(!File.Exists(Path.Combine(root,"escaped")),"Archive traversal created an outside file.");
            using(var service=new AppUpdates(new Handler(new byte[]{1,2,3,4,5,6})))
            {
                var target=Path.Combine(root,"installed");Directory.CreateDirectory(target);File.WriteAllText(Path.Combine(target,"keep.txt"),"original");
                try{service.DownloadAsync(release!,target,null,CancellationToken.None).GetAwaiter().GetResult();throw new Exception("Bad checksum accepted.");}catch(InvalidDataException){}
                Check(File.ReadAllText(Path.Combine(target,"keep.txt"))=="original"&&!Directory.EnumerateDirectories(root,".BreadClip-update-*").Any(),"Failed update changed installed data or retained partial staging.");
            }

            // Resumable Range download + gameplay pause hook + full manifest verification
            var trayExe = Path.Combine(AppContext.BaseDirectory, "InstantReplay.Tray.exe");
            if (!File.Exists(trayExe))
                trayExe = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Tray", "bin", "Release", "net10.0-windows10.0.22621.0", "win-x64", "InstantReplay.Tray.exe"));
            var goodZipPath = Path.Combine(root, "resumable.zip");
            var payloadFiles = new Dictionary<string, byte[]>
            {
                ["Bread Clip.exe"] = File.ReadAllBytes(trayExe),
                ["InstantReplay.Tray.dll"] = Encoding.UTF8.GetBytes("tray-stub"),
                ["InstantReplay.Core.dll"] = Encoding.UTF8.GetBytes("core-stub"),
                ["coreclr.dll"] = Encoding.UTF8.GetBytes("clr-stub"),
                ["UpdateInstaller.ps1"] = Encoding.UTF8.GetBytes("# installer"),
                ["hello.txt"] = Encoding.UTF8.GetBytes(new string('X', 240_000))
            };
            var manifestObj = new
            {
                version = AppUpdates.Current.ToString(),
                channel = "preview",
                minimumWindowsBuild = 22621,
                files = payloadFiles.Select(kv => new { path = kv.Key, bytes = kv.Value.Length, sha256 = Convert.ToHexString(SHA256.HashData(kv.Value)) }).ToArray()
            };
            using (var archive = ZipFile.Open(goodZipPath, ZipArchiveMode.Create))
            {
                foreach (var kv in payloadFiles)
                {
                    using var s = archive.CreateEntry("BreadClip-win-x64/" + kv.Key).Open();
                    s.Write(kv.Value);
                }
                using var ms = archive.CreateEntry("BreadClip-win-x64/manifest.json").Open();
                ms.Write(JsonSerializer.SerializeToUtf8Bytes(manifestObj));
            }
            var goodBytes = File.ReadAllBytes(goodZipPath);
            var goodHash = Convert.ToHexString(SHA256.HashData(goodBytes)).ToLowerInvariant();
            var resumableRelease = new AppRelease(AppUpdates.Current,
                new Uri("https://github.com/BreadMhmmmmm/breadclip/releases/download/v9.6.0/BreadClip-win-x64.zip"),
                goodBytes.Length, goodHash);
            int attempts = 0;
            bool sawRange = false;
            int pauseChecks = 0;
            bool sawPausedProgress = false;
            using (var resumeService = new AppUpdates(new ResumableDropHandler(goodBytes, () => attempts++, () => sawRange = true)))
            {
                var target = Path.Combine(root, "resume-installed");
                Directory.CreateDirectory(target);
                var progress = new SyncProgress<UpdateDownloadProgress>(p => { if (p.PausedForGame) sawPausedProgress = true; });
                var stage = resumeService.DownloadAsync(resumableRelease, target, progress,
                    shouldPause: () => ++pauseChecks == 1, cancel: CancellationToken.None).GetAwaiter().GetResult();
                Check(attempts >= 2 && sawRange, "Resumable Range retry was not exercised after mid-stream interruption.");
                Check(sawPausedProgress, "Gameplay pause hook did not report PausedForGame.");
                Check(File.Exists(Path.Combine(stage, "hello.txt")), "Resumed download did not extract expected payload.");

                // Verify minimumWindowsBuild guard rejects incompatible OS build
                var badManifest = File.ReadAllText(Path.Combine(stage, "manifest.json")).Replace("22621", "999999");
                File.WriteAllText(Path.Combine(stage, "manifest.json"), badManifest);
                Reject(() => AppUpdates.VerifyPayload(stage, AppUpdates.Current));
            }

            // UpdatePreferences & UpdateInstallResult persistence + legacy migration
            var dataDir = Path.Combine(root, "appdata");
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(Path.Combine(dataDir, "updates-disabled"), "");
            var migrated = UpdatePreferences.Load(dataDir);
            Check(!migrated.CheckAutomatically, "Legacy updates-disabled marker was not migrated.");
            var updatedPrefs = migrated with
            {
                CheckAutomatically = true,
                AutoDownload = true,
                Channel = UpdateChannel.Stable,
                CachedEtag = "\"v1\""
            };
            updatedPrefs.Save(dataDir);
            var reloaded = UpdatePreferences.Load(dataDir);
            Check(reloaded.CheckAutomatically && reloaded.AutoDownload && reloaded.Channel == UpdateChannel.Stable && reloaded.CachedEtag == "\"v1\"" && !File.Exists(Path.Combine(dataDir, "updates-disabled")),
                "UpdatePreferences JSON round-trip failed.");

            File.WriteAllText(Path.Combine(dataDir, "update-result.json"),
                JsonSerializer.Serialize(new UpdateInstallResult("succeeded", "0.281.0", "Updated cleanly", DateTimeOffset.UtcNow)));
            var loadedResult = UpdateInstallResult.Load(dataDir);
            Check(loadedResult is { Status: "succeeded", Version: "0.281.0" }, "UpdateInstallResult JSON load failed.");
            UpdateInstallResult.Clear(dataDir);
            Check(!File.Exists(Path.Combine(dataDir, "update-result.json")), "UpdateInstallResult Clear failed.");

            // CleanupOldStagingAndRollbacks retains 1 recent rollback and deletes older ones
            var cleanupParent = Path.Combine(root, "cleanup");
            var cleanupInstall = Path.Combine(cleanupParent, "BreadClip-win-x64");
            Directory.CreateDirectory(cleanupInstall);
            var oldRollback = Path.Combine(cleanupParent, ".BreadClip-rollback-old");
            var newRollback = Path.Combine(cleanupParent, ".BreadClip-rollback-new");
            var staleStage = Path.Combine(cleanupParent, ".BreadClip-update-stale");
            Directory.CreateDirectory(oldRollback);
            Directory.CreateDirectory(newRollback);
            Directory.CreateDirectory(staleStage);
            Directory.SetLastWriteTimeUtc(oldRollback, DateTime.UtcNow.AddDays(-10));
            Directory.SetLastWriteTimeUtc(newRollback, DateTime.UtcNow.AddHours(-1));
            Directory.SetLastWriteTimeUtc(staleStage, DateTime.UtcNow.AddHours(-5));
            AppUpdates.CleanupOldStagingAndRollbacks(cleanupInstall);
            Check(!Directory.Exists(oldRollback) && Directory.Exists(newRollback) && !Directory.Exists(staleStage),
                "CleanupOldStagingAndRollbacks did not prune stale rollbacks/staging correctly.");

            // UpdateStatusCard renders all 8 states without error (isolated STA thread so BufferChecks' main MTA thread stays clean)
            Exception? uiError = null;
            var uiThread = new Thread(() =>
            {
                try
                {
                    using var card = new UpdateStatusCard { Width = 520 };
                    using var bmp = new Bitmap(520, 140);
                    foreach (UpdateUiState state in Enum.GetValues<UpdateUiState>())
                    {
                        card.SetState(state, $"Headline {state}", "Detail text", "PREVIEW", 0.45, "45% • 5.0 MB/s", state == UpdateUiState.Downloading);
                        card.DrawToBitmap(bmp, new Rectangle(0, 0, card.Width, Math.Min(card.Height, bmp.Height)));
                    }
                }
                catch (Exception ex) { uiError = ex; }
            });
            uiThread.SetApartmentState(ApartmentState.STA);
            uiThread.Start();
            uiThread.Join();
            if (uiError is not null) throw new InvalidDataException("UpdateStatusCard paint failed: " + uiError.Message, uiError);
        }
        finally{Directory.Delete(root,true);}
    }
    internal static async Task LiveAsync(string evidence)
    {
        Directory.CreateDirectory(evidence);using var http=new HttpClient();http.DefaultRequestHeaders.UserAgent.ParseAdd("BreadClip-release-validation/1.0");
        var json=await http.GetByteArrayAsync(AppUpdates.Feed);var release=AppUpdates.ReadRelease(json,new Version(0,0,0,0))??throw new IOException("No public update release found.");
        if(release.Version!=AppUpdates.Current)throw new IOException("Public release version does not match validated build.");
        var installation=Path.Combine(Path.GetFullPath(evidence),"installed");Directory.CreateDirectory(installation);
        using var service=new AppUpdates();var payload=await service.DownloadAsync(release,installation,null,CancellationToken.None);AppUpdates.VerifyPayload(payload,AppUpdates.Current);
        File.WriteAllText(Path.Combine(evidence,"live-update.txt"),$"PASS public feed, anonymous download, API SHA256, extraction and all payload checks for {release.Version}.\n{release.Download}");
        Console.WriteLine("PASS public GitHub release discovery and complete anonymous update download verification.");
    }
    internal static async Task PackageAsync(string zip,string evidence)
    {
        Directory.CreateDirectory(evidence);var installation=Path.Combine(Path.GetFullPath(evidence),"installed");Directory.CreateDirectory(installation);
        var data=await File.ReadAllBytesAsync(zip);var release=new AppRelease(AppUpdates.Current,new Uri("https://github.com/"+AppUpdates.Repository+"/releases/download/v0.136.0-preview/BreadClip-win-x64.zip"),data.Length,Convert.ToHexString(SHA256.HashData(data)));
        using var service=new AppUpdates(new Handler(data));var payload=await service.DownloadAsync(release,installation,null,CancellationToken.None);
        AppUpdates.VerifyPayload(payload,AppUpdates.Current);
        File.AppendAllText(Path.Combine(payload,"README.txt"),"tampered");Reject(()=>AppUpdates.VerifyPayload(payload,AppUpdates.Current));
        File.WriteAllText(Path.Combine(evidence,"package-check.txt"),"PASS full download/checksum/extraction/manifest/version verification and rejected tampered payload.");
        Console.WriteLine("PASS complete update download and package verification; tampered payload rejected.");
    }
    sealed class Handler(byte[] data):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=request,Content=new ByteArrayContent(data)});
    }
    sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
    sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }
    sealed class ResumableDropHandler(byte[] fullData, Action onAttempt, Action onRange) : HttpMessageHandler
    {
        private bool _droppedOnce;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onAttempt();
            var range = request.Headers.Range?.Ranges.FirstOrDefault();
            if (range is { From: long start } && start > 0)
            {
                onRange();
                var slice = fullData[(int)start..];
                var resp = new HttpResponseMessage(HttpStatusCode.PartialContent) { RequestMessage = request, Content = new ByteArrayContent(slice) };
                resp.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, fullData.Length - 1, fullData.Length);
                return Task.FromResult(resp);
            }
            if (!_droppedOnce)
            {
                _droppedOnce = true;
                var half = Math.Max(1, fullData.Length / 2);
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StreamContent(new TruncatingStream(fullData, half)) };
                resp.Content.Headers.ContentLength = fullData.Length;
                return Task.FromResult(resp);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(fullData) });
        }
    }
    sealed class TruncatingStream(byte[] data, int failAfter) : Stream
    {
        private int _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (_pos >= failAfter) throw new IOException("Simulated mid-stream network drop.");
            var toCopy = Math.Min(buffer.Length, failAfter - _pos);
            data.AsSpan(_pos, toCopy).CopyTo(buffer);
            _pos += toCopy;
            return toCopy;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
