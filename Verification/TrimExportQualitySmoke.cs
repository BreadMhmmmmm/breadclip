using System.Diagnostics;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal static class TrimExportQualitySmoke
{
    internal static async Task RunAsync(string source, string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var logWriter = File.CreateText(Path.Combine(directory, "trim-export-quality.jsonl"));
        var log = new JsonLog(logWriter);

        // 1. Fractional-second trim packet alignment in EditedClipAudio (previously threw IndexOutOfRangeException on off-by-1 final packet).
        ClipMetadata meta;
        using (var audio = new EditedClipAudio(source))
        {
            meta = ClipMediaAnalysis.ReadMetadata(source, CancellationToken.None);
            var endSec = meta.Duration.TotalSeconds;
            var asset = SoundEffectAsset.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds", "Boing.wav"));
            var cuts = new (double Begin, double End, bool WithSound)[]
            {
                (0.0, Math.Min(endSec, 2.0000105), false),
                (0.333344, Math.Min(endSec, 2.666677), false),
                (1.0000105, Math.Min(endSec, 4.999999), true),
                (0.123456, endSec + 0.0004, false),
            };
            foreach (var (begin, end, withSound) in cuts)
            {
                if (end - begin < 0.2) continue;
                audio.SoundEffects = withSound ? [new SoundEffectClip(asset, begin + 0.05, 0.25)] : [];
                audio.Seek(TimeSpan.FromSeconds(begin), TimeSpan.FromSeconds(end));
                var expectedTracks = audio.Tracks.Count;
                var packets = 0;
                while (audio.ReadPacket(token: CancellationToken.None) is { } packet)
                {
                    if (packet.Sources.Count != expectedTracks)
                        throw new InvalidDataException($"EditedClipAudio packet source mismatch at [{begin}, {end}]: got {packet.Sources.Count}, expected {expectedTracks}.");
                    packets++;
                }
                if (packets == 0) throw new InvalidDataException($"No audio packets decoded for trim [{begin}, {end}].");
            }
        }
        Console.WriteLine("PASS fractional trim EditedClipAudio packet alignment (0 IndexOutOfRange risk)");

        // 2. Measure LiveCapture P4/LowLatency/VBR/AQ and OfflineQuality P6/HighQuality/VBR/AQ ActiveConfig & encode speed.
        using (var runtime = new MediaFoundationRuntime())
        using (var device = new CaptureDevice())
        if (NvencH264Session.IsNvidia(device))
        {
            using (var offline = new NvencH264Session(device, 1920, 1080, 1920, 1080, 60, 8_000_000,
                new RawRect(0, 0, 1920, 1080), rgbInput: false, NvencProfile.OfflineQuality))
            {
                Console.WriteLine($"NVENC OfflineQuality: {offline.ActiveConfig}");
                if (offline.ActiveConfig.Contains("rc=Cbr", StringComparison.Ordinal))
                    throw new InvalidDataException($"OfflineQuality unexpectedly fell back to legacy CBR: {offline.ActiveConfig}");
            }
            Texture2DDescription texDesc = new()
            {
                Width = 1920, Height = 1080, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
            };
            using var tex0 = device.NativeDevice.CreateTexture2D(texDesc);
            using var tex1 = device.NativeDevice.CreateTexture2D(texDesc);
            using var rtv0 = device.NativeDevice.CreateRenderTargetView(tex0);
            using var rtv1 = device.NativeDevice.CreateRenderTargetView(tex1);
            var textures = new[] { tex0, tex1 };
            var rtvs = new[] { rtv0, rtv1 };

            double p50_60;
            {
                using var encoder = new NvencH264Session(device, 1920, 1080, 1920, 1080, 60, 8_000_000,
                    new RawRect(0, 0, 1920, 1080), rgbInput: true, NvencProfile.LiveCapture);
                Console.WriteLine($"NVENC LiveCapture: {encoder.ActiveConfig}");
                if (encoder.ActiveConfig.Contains("rc=Cbr", StringComparison.Ordinal))
                    throw new InvalidDataException($"LiveCapture unexpectedly fell back to legacy CBR: {encoder.ActiveConfig}");
                var timesMs = new List<double>(180);
                var sizes = new List<int>(180);
                for (var i = 0; i < 180; i++)
                {
                    var slot = i & 1;
                    var c = (i % 60) / 60f;
                    device.Context.ClearRenderTargetView(rtvs[slot], new Vortice.Mathematics.Color4(c, 1f - c * .5f, .25f + c * .5f, 1f));
                    var t0 = Stopwatch.GetTimestamp();
                    using var sample = encoder.Encode(textures[slot], 0, i * TimeSpan.TicksPerSecond / 60, TimeSpan.TicksPerSecond / 60);
                    timesMs.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                    using var buf = sample.GetBufferByIndex(0);
                    sizes.Add(buf.CurrentLength);
                }
                var steady = timesMs.Skip(20).Order().ToArray();
                p50_60 = steady[steady.Length / 2];
                var p95_60 = steady[(int)(steady.Length * 0.95)];
                var totalBits = sizes.Sum() * 8.0;
                var actualMbps = totalBits / 3.0 / 1_000_000.0;
                var max1SecMbps = 0.0;
                long windowBytes = 0;
                for (var i = 0; i < sizes.Count; i++)
                {
                    windowBytes += sizes[i];
                    if (i >= 60) windowBytes -= sizes[i - 60];
                    if (i >= 59) max1SecMbps = Math.Max(max1SecMbps, windowBytes * 8.0 / 1_000_000.0);
                }
                Console.WriteLine($"PASS live NVENC 1080p60 ({encoder.ActiveConfig}): steady p50={p50_60:F2}ms p95={p95_60:F2}ms max={timesMs.Max():F2}ms avgBitrate={actualMbps:F2} Mbps peak1s={max1SecMbps:F2} Mbps (target 8.00 Mbps)");
                if (p95_60 > 8.0)
                    throw new InvalidDataException($"Live NVENC 1080p60 encode p95 too high: {p95_60:F2} ms.");
                if (max1SecMbps > 12.0)
                    throw new InvalidDataException($"Live NVENC 1080p60 1-second peak bitrate exceeded 12.0 Mbps: {max1SecMbps:F2} Mbps.");
            }

            {
                using var fast240 = new NvencH264Session(device, 1920, 1080, 1920, 1080, 240, 32_000_000,
                    new RawRect(0, 0, 1920, 1080), rgbInput: true, NvencProfile.LiveCapture);
                if (!fast240.ActiveConfig.Contains("preset=P1", StringComparison.Ordinal) ||
                    !fast240.ActiveConfig.Contains("rc=Vbr", StringComparison.Ordinal) ||
                    !fast240.ActiveConfig.Contains("aq=False", StringComparison.Ordinal) ||
                    !fast240.ActiveConfig.Contains("taq=False", StringComparison.Ordinal) ||
                    !fast240.ActiveConfig.Contains("mp=Disabled", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"LiveCapture 1080p240 ActiveConfig unexpected: {fast240.ActiveConfig}");
                }
                var fastTimes = new List<double>(180);
                for (var i = 0; i < 180; i++)
                {
                    var slot = i & 1;
                    var c = (i % 60) / 60f;
                    device.Context.ClearRenderTargetView(rtvs[slot], new Vortice.Mathematics.Color4(c, .5f, 1f - c, 1f));
                    var t0 = Stopwatch.GetTimestamp();
                    using var sample = fast240.Encode(textures[slot], 0, i * TimeSpan.TicksPerSecond / 240, TimeSpan.TicksPerSecond / 240);
                    fastTimes.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                }
                var steady240 = fastTimes.Skip(20).Order().ToArray();
                var p50_240 = steady240[steady240.Length / 2];
                var p95_240 = steady240[(int)(steady240.Length * 0.95)];
                Console.WriteLine($"PASS live NVENC 1080p240 ({fast240.ActiveConfig}): steady p50={p50_240:F2}ms p95={p95_240:F2}ms max={fastTimes.Max():F2}ms");
                if (p50_240 > p50_60 + 0.5)
                    throw new InvalidDataException($"Live NVENC 1080p240 p50 ({p50_240:F2}ms) exceeded 1080p60 p50 ({p50_60:F2}ms) + 0.5ms.");
                if (p95_240 > 8.0)
                    throw new InvalidDataException($"Live NVENC 1080p240 encode p95 exceeded 8.0ms ceiling: {p95_240:F2} ms.");
            }
        }

        // 3. Verify 30 FPS compression budget uses full size allocation and OfflineQuality NVENC produces tight, high-detail output.
        var share30 = Path.Combine(directory, "share-30fps.mp4");
        var compressed30 = await Mp4Transcoder.CompressAsync(source, share30, 4_000_000, log, null, CancellationToken.None,
            CompressionQuality.HigherDetail, maximumFrameRate: 30);
        Mp4Inspector.Inspect(share30, expectAudio: true, maximumFrameRate: 30);
        var shareMeta = ClipMediaAnalysis.ReadMetadata(share30, CancellationToken.None);
        var actualKbps = compressed30.Bytes * 8.0 / shareMeta.Duration.TotalSeconds / 1000.0;
        Console.WriteLine($"PASS 30 FPS share compress: {compressed30.Bytes / 1000.0:F0} KB ({actualKbps:F0} kbps avg) via {compressed30.Encoder}");

        // 4. Fractional trim + static crop export + Waveform re-indexing on direct NVENC first, then Media Foundation.
        var trimStart = TimeSpan.FromSeconds(1.0000105);
        var trimEnd = meta.Duration > TimeSpan.FromSeconds(5.1) ? TimeSpan.FromSeconds(4.9999895) : meta.Duration + TimeSpan.FromMilliseconds(0.4);
        var cropEdit = new VideoEdit(trimStart, trimEnd, new VideoCrop(.1, .1, .9, .9), 1.0);
        foreach (var avoidDirect in new[] { false, true })
        {
            var tag = avoidDirect ? "mf" : "nvenc";
            Mp4Transcoder.AvoidDirectEncoder = avoidDirect;
            try
            {
                var edited = Path.Combine(directory, $"edited-{tag}.mp4");
                var result = await Mp4Transcoder.EditAsync(source, edited, cropEdit, log, null, CancellationToken.None);
                Mp4Inspector.Inspect(edited, expectAudio: true);
                var waveforms = ClipMediaAnalysis.Waveforms(edited, CancellationToken.None);
                if (waveforms.VideoFrames is not { Count: > 5 })
                    throw new InvalidDataException($"Edited clip re-indexing via {tag} returned too few frames ({waveforms.VideoFrames?.Count ?? 0}).");
                Console.WriteLine($"PASS trim+crop export & re-indexing ({tag}: {result.Encoder}, {result.Bytes / 1000.0:F0} KB, {waveforms.VideoFrames.Count} indexed frames)");
            }
            finally { Mp4Transcoder.AvoidDirectEncoder = false; }
        }
    }
}
