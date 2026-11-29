using System.Diagnostics;
using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal static class NvencReuseChecks
{
    internal static async Task LiveAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        foreach (var display in Displays.Enumerate())
        {
            var folder = Directory.CreateDirectory(Path.Combine(directory, new string(display.Name.Where(char.IsLetterOrDigit).ToArray()))).FullName;
            var logPath = Path.Combine(folder, "recorder.jsonl");
            using (var writer = new StreamWriter(logPath) { AutoFlush = true })
            {
                await using var session = await RollingSession.StartAsync(display, folder, new JsonLog(writer),
                    frameRate: 60, captureMicrophone: true, quality: RecordingQuality.Balanced);
                await Task.Delay(TimeSpan.FromSeconds(7));
                if (session.Failure.IsFaulted) await session.Failure;
                var saved = await session.SaveAsync(TimeSpan.FromSeconds(30));
                if (saved.Result.Duration < TimeSpan.FromSeconds(5)) throw new InvalidDataException("Live reused session lost recording history.");
                await session.StopAsync();
                Mp4Inspector.InspectVideoTiming(saved.Path);
            }
            var segments = File.ReadLines(logPath).Select(line => JsonDocument.Parse(line)).ToArray();
            try
            {
                var complete = segments.Where(entry => entry.RootElement.GetProperty("name").GetString() == "segment_written").ToArray();
                if (complete.Length < 3 || complete.Any(entry => entry.RootElement.GetProperty("data").GetProperty("nativeEncoderSessions").GetInt32() > 2))
                    throw new InvalidDataException("Live recording did not rotate within its native-session bound.");
                var warm = complete.Select(entry => entry.RootElement.GetProperty("data").GetProperty("encoderSetupStagesMs").GetProperty("directNvenc").GetDouble()).ToArray();
                File.WriteAllText(Path.Combine(folder, "setup.json"), JsonSerializer.Serialize(warm));
                Console.WriteLine($"PASS live {display.Name} 60 FPS Balanced with microphone, {complete.Length} segment handoffs, playable saved clip, native setup times {string.Join(", ", warm.Select(time => time.ToString("F3")))} ms, clean stop.");
            }
            finally { foreach (var entry in segments) entry.Dispose(); }
        }
    }

    internal static async Task RunAsync(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var runtime = new MediaFoundationRuntime();
        using var device = new CaptureDevice();
        if (!NvencH264Session.IsNvidia(device)) throw new NotSupportedException("NVIDIA hardware is required.");
        using var texture = device.NativeDevice.CreateTexture2D(new Texture2DDescription
        {
            Width = 1920, Height = 1080, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
        });
        using var view = device.NativeDevice.CreateRenderTargetView(texture);
        using var pool = new NvencSessionPool(device, 1920, 1080, 60, RecordingQuality.Compact);
        var setup = new List<double>();
        for (var segment = 0; segment < 6; segment++)
        {
            var start = Stopwatch.GetTimestamp();
            using var lease = pool.Rent();
            setup.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            using var type = lease.Session.CreateMediaType();
            using var attributes = MediaFactory.MFCreateAttributes(1);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters, 1u).CheckError();
            var output = Path.Combine(directory, $"{segment:D3}.mp4");
            using var writer = MediaFactory.MFCreateSinkWriterFromURL(output, null, attributes);
            var stream = writer.AddStream(type); writer.SetInputMediaType(stream, type, null); writer.BeginWriting();
            var colour = segment % 3;
            device.Context.ClearRenderTargetView(view, new Vortice.Mathematics.Color4(colour == 0 ? 1 : 0, colour == 1 ? 1 : 0, colour == 2 ? 1 : 0, 1));
            for (var frame = 0; frame < 60; frame++)
            {
                var time = frame * TimeSpan.TicksPerSecond / 60;
                var end = (frame + 1) * TimeSpan.TicksPerSecond / 60;
                using var sample = lease.Session.Encode(texture, 0, time, end - time);
                if (sample.SampleTime != time || sample.SampleDuration != end - time ||
                    frame == 0 && sample.GetUInt32(SampleAttributeKeys.CleanPoint) != 1)
                    throw new InvalidDataException("A reused session lost local timestamps or its segment-start IDR.");
                writer.WriteSample(stream, sample);
            }
            writer.Finalize(); writer.Dispose(); lease.Reusable = true;
            CheckDecoded(output, colour);
        }
        if (pool.SessionCreations != 1) throw new InvalidDataException("Sequential segments reopened the encoder.");
        await RemuxChecks.RunAsync(directory, Path.Combine(directory, "joined.mp4"));

        // Two overlapping segment leases are exclusive; failed leases are retired.
        var first = pool.Rent(); var second = pool.Rent();
        if (ReferenceEquals(first.Session, second.Session)) throw new InvalidDataException("Concurrent segments share a native session.");
        try { using var third = pool.Rent(); throw new InvalidDataException("Encoder overlap limit was ignored."); }
        catch (InvalidOperationException) { }
        var failed = first.Session; first.Dispose();
        try { failed.BeginSegment(); throw new InvalidDataException("Failed session was retained."); }
        catch (ObjectDisposedException) { }
        second.Reusable = true; second.Dispose();
        using var last = pool.Rent();
        if (!ReferenceEquals(last.Session, second.Session)) throw new InvalidDataException("Healthy session was not reused.");
        pool.Dispose(); last.Reusable = true; last.Dispose();
        try { last.Session.BeginSegment(); throw new InvalidDataException("Late lease return leaked its session."); }
        catch (ObjectDisposedException) { }
        try { using var late = pool.Rent(); throw new InvalidDataException("Disposed pool accepted a lease."); }
        catch (ObjectDisposedException) { }
        File.WriteAllText(Path.Combine(directory, "reuse.json"), JsonSerializer.Serialize(new
        {
            sequentialSegments = 6, nativeSessionsForSequentialSegments = 1, setupMs = setup,
            coldSetupMs = setup[0], warmSetupMeanMs = setup.Skip(1).Average(),
            proof = "Independent IDR-starting red/green/blue segments, exact sample/decoder timestamps, lossless joined payloads, bounded overlap, failure retirement and late-return cleanup. Not a gameplay FPS benchmark."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"PASS six independent segments on one NVENC session; setup {setup[0]:F3} ms cold, {setup.Skip(1).Average():F3} ms warm; overlap, failed-session and shutdown cleanup.");
    }

    private static void CheckDecoded(string path, int colour)
    {
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.NV12).CheckError();
        reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);
        var frames = 0;
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Independent segment decode failed.");
            if (sample is not null)
            {
                if (Math.Abs(sample.SampleTime - frames * TimeSpan.TicksPerSecond / 60) > 1000)
                    throw new InvalidDataException("Reused segment decoder timestamp was not local.");
                frames++;
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        if (frames != 60) throw new InvalidDataException($"Independent segment decoded {frames}/60 frames.");
        var thumbnail = ClipMediaAnalysis.Thumbnail(path, CancellationToken.None);
        var pixel = thumbnail.Bgra.AsSpan((thumbnail.Width * (thumbnail.Height / 2) + thumbnail.Width / 2) * 4, 4);
        var channel = 2 - colour;
        for (var i = 0; i < 3; i++)
            if (i == channel ? pixel[i] < 220 : pixel[i] > 30) throw new InvalidDataException("Reused segment has incorrect or stale colour.");
    }
}
