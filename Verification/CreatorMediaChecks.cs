using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using NAudio.Wave;
using Vortice.MediaFoundation;

internal static class CreatorMediaChecks
{
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    internal static async Task RunAsync(string evidence)
    {
        Directory.CreateDirectory(evidence);
        var tone = Path.Combine(evidence, "tone.wav");
        using (var writer = new WaveFileWriter(tone, new WaveFormat(48000, 16, 2)))
        {
            var bytes = new byte[48000 * 4 * 4];
            for (var frame = 0; frame < 48000 * 4; frame++)
            {
                var value = (short)(10000 * Math.Sin(2 * Math.PI * 1000 * frame / 48000));
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(frame * 4), value); BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(frame * 4 + 2), (short)(value / 2));
            }
            writer.Write(bytes);
        }
        foreach (var rate in new[] { .25, .5, 2d })
        {
            using var audio = new EditedClipAudio(tone); audio.Speeds = [new(1, 3, rate)]; audio.Seek(TimeSpan.Zero);
            using var memory = new MemoryStream(); var watch = Stopwatch.StartNew();
            while (audio.ReadPacket() is { } packet) memory.Write(packet.Mixed);
            var bytes = memory.ToArray(); var expected = (long)Math.Round((2 + 2 / rate) * 48000);
            Require(bytes.Length / 4 == expected, "Time stretch has wrong duration");
            var at = (int)(48000 * 1.4); var crossings = 0; long difference = 0;
            for (var i = at; i < at + 48000; i++)
            {
                var a = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 4)); var b = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan((i + 1) * 4));
                if (a <= 0 && b > 0) crossings++;
                difference += Math.Abs(a / 2 - BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 4 + 2)));
            }
            Require(Math.Abs(crossings - 1000) < 15 && difference / 48000d < 2, $"Stretch changed pitch/stereo alignment: {crossings}Hz, difference {difference / 48000d}");
            Console.WriteLine($"PASS {rate}× pitch-preserving audio: {expected / 48000d:0.00}s, {crossings}Hz, {watch.Elapsed.TotalSeconds:0.00}s processing");
        }
        var source = Path.Combine(evidence, "source.mp4"); var silent = Path.Combine(evidence, "portrait-silent.mp4");
        FixtureVideo(source, 320, 180, true); FixtureVideo(silent, 180, 320, false);
        var original = SHA256.HashData(File.ReadAllBytes(source)); var silentHash = SHA256.HashData(File.ReadAllBytes(silent));
        using var logFile = File.CreateText(Path.Combine(evidence, "media.jsonl")); var log = new JsonLog(logFile);
        var edit = new VideoEdit(TimeSpan.FromSeconds(.5), TimeSpan.FromSeconds(3.5), new(),
            Zooms: [new(0,1), new(1,2, .75,.25), new(2,2,.75,.25), new(3,1)], Speeds: [new(1,2,.5)], Processing: new(true,.25,true));
        var output = Path.Combine(evidence, "timed-edit.mp4");
        await Mp4Transcoder.EditAsync(source, output, edit, log, null, CancellationToken.None);
        var data = ClipMediaAnalysis.Waveforms(output, CancellationToken.None);
        Require(Math.Abs(data.Metadata.Duration.TotalSeconds - 4) < .08 && data.Tracks.Count == 2, "Export lost slow motion timing or source tracks");
        Require(ClipAudioLayout.Read(output)?.Processing == edit.Processing, "Editable export lost processing preferences");
        using (var runtime = new MediaFoundationRuntime())
        {
            var frame = EditorSmoke.Frame(output, (long)(edit.OutputAt(1.5) * TimeSpan.TicksPerSecond), 320, 180);
            // At 2x, the upper-right quadrant fills the entire video.
            var expected = EditorSmoke.Frame(source, 15_000_000, 320, 180); long error = 0; var count = 0;
            for (var y = 18; y < 160; y += 13) for (var x = 18; x < 300; x += 13) for (var c = 0; c < 3; c++)
            { error += Math.Abs(frame[(y * 320 + x) * 4 + c] - expected[((y / 2) * 320 + 160 + x / 2) * 4 + c]); count++; }
            Require(error / (double)count < 18, $"Animated export crop missed selected quadrant: {error / (double)count}");
        }
        var reel = Path.Combine(evidence, "reel.mp4"); ReelPart[] parts = [new(source, TimeSpan.FromSeconds(.5), TimeSpan.FromSeconds(2.5)), new(silent, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2))];
        await HighlightReel.ExportAsync(parts, reel, log, null, CancellationToken.None);
        var reelData = ClipMediaAnalysis.Waveforms(reel, CancellationToken.None);
        Require(reelData.Metadata.Width == 1280 && reelData.Metadata.Height == 720 && Math.Abs(reelData.Metadata.Duration.TotalSeconds - 3) < .08 && reelData.Tracks.Count == 1, "Reel canvas, duration or mixed audio incorrect");
        using (var runtime = new MediaFoundationRuntime())
        {
            var frame = EditorSmoke.Frame(reel, 25_000_000, 1280, 720);
            Require(frame[(360 * 1280 + 20) * 4] < 24 && frame[(360 * 1280 + 1250) * 4] < 24, "Portrait reel part has incorrect letterbox bars");
        }
        using (var audio = new DecodedClipAudio(reel))
        {
            audio.Seek(TimeSpan.FromSeconds(2.2), TimeSpan.FromSeconds(2.8));
            while (audio.ReadPacket() is { } packet) Require(packet.Mixed.All(b => b == 0), "Silent reel part contains previous clip audio");
        }
        var cancelled = Path.Combine(evidence, "cancelled.mp4"); using var cancel = new CancellationTokenSource();
        try { await HighlightReel.ExportAsync(parts, cancelled, log, new CancelProgress(cancel), cancel.Token); throw new InvalidDataException("Reel ignored cancellation"); } catch (OperationCanceledException) { }
        Require(!File.Exists(cancelled) && !Directory.EnumerateFiles(evidence, "*.partial.mp4").Any(), "Reel cancellation left partial files");
        Require(SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(original) && SHA256.HashData(File.ReadAllBytes(silent)).SequenceEqual(silentHash), "Editing changed original files");
        Console.WriteLine("PASS animated GPU crop, slow-motion timing, retained audio/effects, 720p/30 reel joins, portrait letterboxing, silent part, cancellation and original preservation");
    }
    private sealed class CancelProgress(CancellationTokenSource cancel) : IProgress<int> { public void Report(int p) { if (p > 5) cancel.Cancel(); } }
    internal static void FixtureVideo(string path, int width, int height, bool audio, bool colour=false, bool timeRamp=false)
    {
        using var runtime = new MediaFoundationRuntime(); using var attributes = MediaFactory.MFCreateAttributes(2);
        attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 0u).CheckError(); attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
        using var input = Mp4Transcoder.Nv12Type(width, height, 30); using var output = Mp4Transcoder.Nv12Type(width, height, 30);
        output.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264).CheckError(); output.Set(MediaTypeAttributeKeys.AvgBitrate, 1_000_000u).CheckError();
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(path, null, attributes); var video = writer.AddStream(output); writer.SetInputMediaType(video, input, null);
        var streams = new List<int>();
        if (audio) for (var i = 0; i < 3; i++) { using var aac = Mp4Remuxer.CreateAacType(new(48000,2), i == 2 ? 192_000u : 128_000u); using var pcm = Mp4Remuxer.CreatePcmType(new(48000,2)); var stream = writer.AddStream(aac); writer.SetInputMediaType(stream, pcm, null); streams.Add(stream); }
        writer.BeginWriting();
        var pixels = new byte[width * height * 3 / 2];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) pixels[y * width + x] = (byte)(x < width / 2 ? y < height / 2 ? 70 : 110 : y < height / 2 ? 170 : 210);
        Array.Fill(pixels, (byte)128, width * height, width * height / 2);
        if(colour)for(var i=width*height;i<pixels.Length;i+=2){pixels[i]=90;pixels[i+1]=190;}
        for (var f = 0; f < 120; f++)
        {
            if(timeRamp)Array.Fill(pixels,(byte)(32+f*180/119),0,width*height);
            var time = f * TimeSpan.TicksPerSecond / 30; var duration = (f + 1) * TimeSpan.TicksPerSecond / 30 - time;
            using var sample = Mp4Transcoder.PcmSample(pixels, time, duration); writer.WriteSample(video, sample);
            if (!audio) continue;
            var game = new byte[6400]; var mic = new byte[6400]; var mixed = new byte[6400];
            for (var n = 0; n < 1600; n++) for (var c = 0; c < 2; c++)
            {
                var at = f * 1600 + n; var a = (short)(5000 * Math.Sin(2 * Math.PI * 440 * at / 48000)); var b = f is >= 30 and < 60 ? (short)(4000 * Math.Sin(2 * Math.PI * 880 * at / 48000)) : (short)0;
                BinaryPrimitives.WriteInt16LittleEndian(game.AsSpan(n * 4 + c * 2), a); BinaryPrimitives.WriteInt16LittleEndian(mic.AsSpan(n * 4 + c * 2), b); BinaryPrimitives.WriteInt16LittleEndian(mixed.AsSpan(n * 4 + c * 2), (short)(a+b));
            }
            foreach (var (stream,index) in streams.Select((s,i)=>(s,i))) { using var packet = Mp4Transcoder.PcmSample(index == 0 ? game : index == 1 ? mic : mixed, time, duration); writer.WriteSample(stream, packet); }
        }
        writer.Finalize(); writer.Dispose(); if (audio) ClipAudioLayout.AppendFromSink(path, streams[2], [new(streams[0],"Gameplay / apps"), new(streams[1],"Microphone")]);
    }
}
