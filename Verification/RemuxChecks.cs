using System.Runtime.InteropServices;
using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Muxing;
using Vortice.MediaFoundation;

internal static class RemuxChecks
{
    private sealed record Packet(long Time, long Duration, byte[] Hash, long? DecodeTime);

    public static async Task CheckDurationRejectionAsync(string invalidPath, string validPath)
    {
        invalidPath = Path.GetFullPath(invalidPath);
        validPath = Path.GetFullPath(validPath);
        var invalidHash = HashFile(invalidPath);
        var validHash = HashFile(validPath);
        using var fixture = new Fixture();
        using var runtime = new InstantReplay.Poc.Platform.MediaFoundationRuntime();
        var invalidPackets = ReadPackets(invalidPath);
        var validPackets = ReadPackets(validPath);
        if (invalidPackets.Count == 0 || !invalidPackets.Any(packet => packet.Duration <= 0) ||
            validPackets.Count == 0 || validPackets.Any(packet => packet.Duration <= 0))
            throw new ArgumentException("Provide a video containing nonpositive durations and a valid positive-duration video.");

        Segment Select(string path, IReadOnlyList<Packet> packets) => new(path, TimeSpan.Zero,
            TimeSpan.FromTicks(packets.Max(packet => checked(packet.Time + packet.Duration)) - packets[0].Time));
        var output = Path.Combine(fixture.Root, "retry.mp4");
        var rejected = false;
        try { await Mp4Remuxer.SaveAsync([Select(invalidPath, invalidPackets)], null, null, output); }
        catch (InvalidDataException error) when (error.Message.Contains("no positive duration", StringComparison.Ordinal))
        {
            rejected = true;
        }
        // Inspect before fixture disposal could hide failed cleanup.
        if (!rejected || Directory.EnumerateFileSystemEntries(fixture.Root).Any())
            throw new InvalidDataException("Invalid-duration export was not rejected with complete output cleanup.");
        Console.WriteLine($"PASS real MP4 with {invalidPackets.Count(packet => packet.Duration <= 0)} nonpositive-duration " +
            $"packet(s) among {invalidPackets.Count} packets rejected; no final or partial output remains.");

        var retry = await Mp4Remuxer.SaveAsync([Select(validPath, validPackets)], null, null, output);
        var actual = ReadPackets(output);
        if (retry.Samples != validPackets.Count || actual.Count != validPackets.Count ||
            actual.Where((packet, index) => !packet.Hash.AsSpan().SequenceEqual(validPackets[index].Hash)).Any())
            throw new InvalidDataException("Valid retry lost or changed compressed video samples.");
        Mp4Inspector.Inspect(output, expectAudio: false);
        if (!HashFile(invalidPath).AsSpan().SequenceEqual(invalidHash) ||
            !HashFile(validPath).AsSpan().SequenceEqual(validHash))
            throw new IOException("Rejection or retry changed a source MP4.");
        Console.WriteLine("PASS same-destination retry preserves compressed payloads and decodes; both source hashes unchanged.");
    }

    public static async Task RunAsync(string sourceDirectory, string? outputCopy = null)
    {
        // Three existing encoded segments are sufficient to cross two boundaries.
        var paths = Directory.EnumerateFiles(Path.GetFullPath(sourceDirectory), "*.mp4")
            .OrderBy(path => path, StringComparer.Ordinal).Take(3).ToArray();
        if (paths.Length != 3) throw new ArgumentException("The offline check requires at least three existing H.264 segments.");
        using var fixture = new Fixture();
        var segments = new List<Segment>();
        var expected = new List<Packet>();
        var originals = paths.Select(HashFile).ToArray();
        var origin = TimeSpan.FromSeconds(10);
        var cursor = origin;
        MediaFactory.MFStartup().CheckError();
        try
        {
            CheckInvalidVideoDurations();
            foreach (var path in paths)
            {
                var packets = ReadPackets(path);
                if (packets.Count == 0) throw new InvalidDataException("A source segment is empty.");
                var first = packets[0].Time;
                var duration = packets.Max(packet => checked(packet.Time + packet.Duration)) - first;
                if (duration <= 0) throw new InvalidDataException("A source segment has no duration.");
                // Exercise a nonzero recording origin and a deliberate timeline gap.
                if (segments.Count == 1)
                {
                    var gap = TimeSpan.FromMilliseconds(125);
                    cursor += gap;
                    // MP4 sample durations span to the next presentation time.
                    // Holding the preceding frame through the intentional gap
                    // preserves later timestamps without adding/re-encoding frames.
                    expected[^1] = expected[^1] with { Duration = expected[^1].Duration + gap.Ticks };
                }
                var offset = (cursor - origin).Ticks;
                expected.AddRange(packets.Select(packet => packet with
                {
                    Time = checked(offset + packet.Time - first),
                    DecodeTime = packet.DecodeTime is { } decode ? checked(offset + decode - first) : null
                }));
                segments.Add(new Segment(path, cursor, cursor + TimeSpan.FromTicks(duration)));
                cursor += TimeSpan.FromTicks(duration);
            }
            var output = Path.Combine(fixture.Root, "remux.mp4");
            RemuxResult result;
            try { result = await Mp4Remuxer.SaveAsync(segments, null, null, output); }
            catch (Exception error)
            {
                // Check before Fixture disposal can hide a cleanup regression.
                if (File.Exists(output) || Directory.EnumerateFiles(fixture.Root, "*.partial.mp4").Any())
                    throw new IOException("Failed remux left a final or incomplete MP4.", error);
                throw;
            }
            if (outputCopy is not null) File.Copy(output, outputCopy);
            var actual = ReadPackets(output);
            if (actual.Count != expected.Count || result.Samples != expected.Count)
                throw new InvalidDataException($"Remuxing changed the compressed video sample count: " +
                    $"expected {expected.Count}, submitted {result.Samples}, output {actual.Count}.");
            long maximumTimeDifference = 0;
            long maximumDurationDifference = 0;
            long maximumDecodeTimeDifference = 0;
            for (var index = 0; index < expected.Count; index++)
            {
                if (!actual[index].Hash.AsSpan().SequenceEqual(expected[index].Hash))
                    throw new InvalidDataException($"Compressed video payload changed at sample {index}.");
                maximumTimeDifference = Math.Max(maximumTimeDifference, Math.Abs(actual[index].Time - expected[index].Time));
                maximumDurationDifference = Math.Max(maximumDurationDifference, Math.Abs(actual[index].Duration - expected[index].Duration));
                if (expected[index].DecodeTime is { } decode)
                {
                    var actualDecode = actual[index].DecodeTime ?? actual[index].Time;
                    maximumDecodeTimeDifference = Math.Max(maximumDecodeTimeDifference, Math.Abs(actualDecode - decode));
                }
            }
            Console.WriteLine($"Decode timestamps: {expected.Count(packet => packet.DecodeTime.HasValue)}/{expected.Count} source samples; " +
                $"maximum output difference {maximumDecodeTimeDifference / 10000.0:F4} ms.");
            if (maximumDecodeTimeDifference > TimeSpan.TicksPerMillisecond)
                throw new InvalidDataException("Remuxing shifted a decoding timestamp by more than 1 ms.");
            // Allow sub-millisecond MP4 time-base rounding, not frame-scale shifts.
            if (maximumTimeDifference > TimeSpan.TicksPerMillisecond || maximumDurationDifference > TimeSpan.TicksPerMillisecond)
            {
                Console.Error.WriteLine($"Maximum timestamp/duration differences: {maximumTimeDifference / 10000.0:F4}/{maximumDurationDifference / 10000.0:F4} ms.");
                foreach (var index in Enumerable.Range(0, expected.Count).Where(index =>
                    Math.Abs(actual[index].Time - expected[index].Time) > TimeSpan.TicksPerMillisecond ||
                    Math.Abs(actual[index].Duration - expected[index].Duration) > TimeSpan.TicksPerMillisecond).Take(8))
                    Console.Error.WriteLine($"Sample {index}: expected time/duration {expected[index].Time}/{expected[index].Duration}; actual {actual[index].Time}/{actual[index].Duration} ticks.");
                throw new InvalidDataException("Remuxing shifted a compressed timestamp/duration by more than 1 ms.");
            }
            for (var index = 0; index < paths.Length; index++)
                if (!HashFile(paths[index]).AsSpan().SequenceEqual(originals[index]))
                    throw new IOException("The source segment changed during offline verification.");
            Mp4Inspector.Inspect(output, expectAudio: false);
            Console.WriteLine($"PASS {actual.Count} H.264 sample payloads unchanged across three segments; " +
                $"maximum timestamp/duration differences {maximumTimeDifference / 10000.0:F4}/{maximumDurationDifference / 10000.0:F4} ms. " +
                "Nonzero origin and 125 ms gap preserved; source file hashes unchanged.");
            await CheckAudioIntegrityAsync(segments, fixture.Root);
            await CheckAudioSampleRatesAsync(segments, expected, fixture.Root);
            await CheckMicrophoneMixAsync(segments, expected, fixture.Root);
            await CheckDamagedVideoAsync(segments, fixture.Root);
            CheckVideoReadResults(segments);
            CheckExplicitDecodeTime(segments);
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    private static void CheckInvalidVideoDurations()
    {
        var type = typeof(Mp4Remuxer).GetNestedType("VideoSampleReader", BindingFlags.NonPublic)!;
        var accept = type.GetMethod("AcceptReadResult", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Segment[] segments = [new("unused.mp4", TimeSpan.Zero, TimeSpan.FromSeconds(1))];
        foreach (var duration in new long[] { 0, -1, -TimeSpan.TicksPerSecond })
        foreach (var flags in new[] { SourceReaderFlag.None, SourceReaderFlag.EndOfStream })
        {
            var reader = Activator.CreateInstance(type, [segments, Array.Empty<byte>()])!;
            using var owned = (IDisposable)reader;
            using var sample = MediaFactory.MFCreateSample();
            sample.SampleTime = 0;
            sample.SampleDuration = duration;
            sample.Set(SampleAttributeKeys.CleanPoint, 1u).CheckError();
            var rejected = false;
            try { accept.Invoke(reader, [sample, flags]); }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException) { rejected = true; }
            if (!rejected || sample.NativePointer != 0)
                throw new InvalidDataException($"Video duration {duration} with {flags} was not rejected with sample release.");
        }
        Console.WriteLine("PASS zero and negative video durations are rejected with sample release, including EOS samples");
    }

    private static void CheckExplicitDecodeTime(IReadOnlyList<Segment> segments)
    {
        var type = typeof(Mp4Remuxer).GetNestedType("VideoSampleReader", BindingFlags.NonPublic)!;
        using var source = MediaFactory.MFCreateSourceReaderFromURL(segments[1].Path, null);
        using var mediaType = source.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var reader = Activator.CreateInstance(type, [segments, mediaType.GetBlob(MediaTypeAttributeKeys.MpegSequenceHeader)])!;
        using var owned = (IDisposable)reader;
        var read = type.GetMethod("ReadNext")!;
        var accept = type.GetMethod("AcceptReadResult", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var first = (IMFSample)read.Invoke(reader, null)!;
        accept.Invoke(reader, [null, SourceReaderFlag.EndOfStream]);
        using var second = (IMFSample)read.Invoke(reader, null)!;
        var rawTime = ReadPackets(segments[1].Path)[0].Time + TimeSpan.TicksPerSecond;
        using var sample = MediaFactory.MFCreateSample();
        sample.SampleTime = rawTime;
        sample.SampleDuration = TimeSpan.TicksPerMillisecond;
        sample.Set(SampleAttributeKeys.DecodeTimestamp, checked((ulong)rawTime)).CheckError();
        accept.Invoke(reader, [sample, SourceReaderFlag.None]);
        var expected = (segments[1].Start - segments[0].Start).Ticks + TimeSpan.TicksPerSecond;
        if (sample.SampleTime != expected || sample.GetUInt64(SampleAttributeKeys.DecodeTimestamp) != checked((ulong)expected))
            throw new InvalidDataException("Explicit non-reordered decode/presentation times did not move together.");
        Console.WriteLine("PASS equal explicit decode/presentation timestamps rebase together across a segment boundary");
        using var backwards = MediaFactory.MFCreateSample();
        backwards.SampleTime = rawTime - TimeSpan.TicksPerMillisecond;
        backwards.SampleDuration = TimeSpan.TicksPerMillisecond;
        var rejected = false;
        try { accept.Invoke(reader, [backwards, SourceReaderFlag.None]); }
        catch (TargetInvocationException error) when (error.InnerException is NotSupportedException) { rejected = true; }
        if (!rejected || backwards.NativePointer != 0)
            throw new InvalidDataException("Backwards presentation time without DTS was not rejected with sample release.");
        Console.WriteLine("PASS backwards presentation time without decode metadata is rejected with sample release");
    }

    private static void CheckVideoReadResults(IReadOnlyList<Segment> segments)
    {
        var type = typeof(Mp4Remuxer).GetNestedType("VideoSampleReader", BindingFlags.NonPublic)!;
        using var source = MediaFactory.MFCreateSourceReaderFromURL(segments[0].Path, null);
        using var mediaType = source.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var header = mediaType.GetBlob(MediaTypeAttributeKeys.MpegSequenceHeader);
        var read = type.GetMethod("ReadNext")!;
        var accept = type.GetMethod("AcceptReadResult", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var failures = new List<string>();
        foreach (var flags in new[] { SourceReaderFlag.EndOfStream,
            SourceReaderFlag.Error, SourceReaderFlag.Error | SourceReaderFlag.EndOfStream })
        foreach (var withSample in new[] { true, false })
        {
            var reader = Activator.CreateInstance(type, [segments, header])!;
            using var ownedReader = (IDisposable)reader;
            using var first = (IMFSample)read.Invoke(reader, null)!;
            using var sample = withSample ? MediaFactory.MFCreateSample() : null;
            if (sample is not null)
            {
                sample.SampleTime = first.SampleTime + first.SampleDuration;
                sample.SampleDuration = TimeSpan.TicksPerMillisecond;
                sample.Set(SampleAttributeKeys.CleanPoint, 1u).CheckError();
            }
            IMFSample? accepted = null;
            Exception? error = null;
            try { accepted = (IMFSample?)accept.Invoke(reader, [sample, flags]); }
            catch (TargetInvocationException wrapped) { error = wrapped.InnerException; }
            if ((flags & SourceReaderFlag.Error) != 0)
            {
                if (error is not InvalidDataException || sample is not null && sample.NativePointer != 0)
                    failures.Add($"{flags}, sample={withSample}: read error was not rejected with sample release");
            }
            else
            {
                if (error is not null || !ReferenceEquals(accepted, sample) || sample is not null && sample.NativePointer == 0)
                    failures.Add("EndOfStream: final sample was discarded");
                using var next = (IMFSample?)read.Invoke(reader, null);
                if (next is null || Math.Abs(next.SampleTime - (segments[1].Start - segments[0].Start).Ticks) > TimeSpan.TicksPerMillisecond)
                    failures.Add("EndOfStream: next segment did not advance exactly once");
            }
        }
        if (failures.Count > 0) throw new InvalidDataException(string.Join("; ", failures));
        Console.WriteLine("PASS video read results retain a final sample with EOS, advance once, " +
            "and reject error flags with sample release even when EOS is also set");
    }

    private static async Task CheckAudioIntegrityAsync(IReadOnlyList<Segment> video, string directory)
    {
        var format = new AudioPcmFormat(48000, 2);
        var path = Path.Combine(directory, "audio.pcm");
        var declaredBytes = format.AverageBytesPerSecond / 4;
        var audio = new AudioSegment(path, video[0].Start,
            video[0].Start + TimeSpan.FromMilliseconds(250), declaredBytes);
        // A pinned file may grow while exporting. Read exactly the declared prefix.
        File.WriteAllBytes(path, new byte[declaredBytes * 2]);
        var prefixOutput = Path.Combine(directory, "audio-prefix.mp4");
        var prefix = await Mp4Remuxer.SaveAsync(video, [audio], format, prefixOutput);
        var expectedSilence = (video[^1].End - video[0].Start).TotalSeconds - 0.25;
        if (prefix.SynthesizedAudioSilence is not { } silence ||
            Math.Abs(silence.TotalSeconds - expectedSilence) > 1.0 / format.SampleRate)
            throw new InvalidDataException("Export read beyond the pinned PCM prefix or omitted recorded audio.");
        Mp4Inspector.Inspect(prefixOutput, expectAudio: true);
        var preservedHash = HashFile(prefixOutput);

        File.WriteAllBytes(path, new byte[declaredBytes / 2]);
        var sourceHash = HashFile(path);
        var output = Path.Combine(directory, "truncated-audio.mp4");
        var rejected = false;
        try
        {
            var result = await Mp4Remuxer.SaveAsync(video, [audio], format, output);
            Console.Error.WriteLine($"Truncated PCM was exported with {result.SynthesizedAudioSilence?.TotalSeconds:F3}s synthesized silence.");
        }
        catch (EndOfStreamException) { rejected = true; }
        if (!rejected)
            throw new InvalidOperationException("Export silently accepted PCM shorter than its pinned byte count.");
        if (File.Exists(output) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new IOException("Rejected truncated audio left a final or incomplete MP4.");
        if (!HashFile(path).AsSpan().SequenceEqual(sourceHash) ||
            !HashFile(prefixOutput).AsSpan().SequenceEqual(preservedHash))
            throw new IOException("Failed export changed its source audio or an earlier replay.");
        // Retry the same destination after repairing the owned test source.
        File.WriteAllBytes(path, new byte[declaredBytes]);
        await Mp4Remuxer.SaveAsync(video, [audio], format, output);
        Mp4Inspector.Inspect(output, expectAudio: true);
        Console.WriteLine("PASS growing PCM respects its pinned prefix; truncated PCM is rejected, " +
            "incomplete export removed, earlier replay preserved, and repaired retry decodes");
    }

    private static async Task CheckAudioSampleRatesAsync(IReadOnlyList<Segment> video,
        IReadOnlyList<Packet> expectedVideo, string directory)
    {
        foreach (var (rate, channels, expectedRate) in new[]
        {
            (96000, 2, 48000), (8000, 1, 48000), (44100, 1, 44100),
            (48000, 2, 48000), (88200, 2, 48000)
        })
        {
            var format = new AudioPcmFormat(rate, channels);
            var pcm = new byte[format.AverageBytesPerSecond];
            AudioLoopbackSmoke.CreateTone(350, format).CopyTo(pcm, format.AverageBytesPerSecond / 4);
            var path = Path.Combine(directory, $"audio-{rate}-{channels}.pcm");
            File.WriteAllBytes(path, pcm);
            var audio = new AudioSegment(path, video[0].Start, video[0].Start + TimeSpan.FromSeconds(1), pcm.Length);
            var output = Path.Combine(directory, $"audio-{rate}-{channels}.mp4");
            Console.WriteLine($"Checking {rate} Hz {channels}-channel PCM export.");
            await Mp4Remuxer.SaveAsync(video, [audio], format, output);
            using (var reader = MediaFactory.MFCreateSourceReaderFromURL(output, null))
            using (var type = reader.GetNativeMediaType(SourceReaderIndex.FirstAudioStream, 0))
                if (type.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond) != expectedRate ||
                    type.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels) != channels)
                    throw new InvalidDataException("AAC export used an unexpected sample rate or channel count.");
            var outputPackets = ReadPackets(output);
            if (outputPackets.Count != expectedVideo.Count || outputPackets.Where((packet, index) =>
                !packet.Hash.AsSpan().SequenceEqual(expectedVideo[index].Hash) ||
                Math.Abs(packet.Time - expectedVideo[index].Time) > TimeSpan.TicksPerMillisecond ||
                Math.Abs(packet.Duration - expectedVideo[index].Duration) > TimeSpan.TicksPerMillisecond).Any())
                throw new InvalidDataException("Audio conversion changed compressed video payloads or timing.");
            Mp4Inspector.InspectAudio(output, requireSignal: true);
            var onsets = AvMarkerInspector.FindOnsets(output, audio: true);
            if (onsets.Count != 1 || Math.Abs(onsets[0] - 0.25) > 0.05)
                throw new InvalidDataException("Audio sample-rate conversion shifted or lost the test tone.");
            Console.WriteLine($"PASS {rate} Hz {channels}-channel PCM to {expectedRate} Hz AAC; " +
                $"tone onset {onsets[0]:F4}s; compressed video unchanged; no playback.");
        }
    }

    private static async Task CheckMicrophoneMixAsync(IReadOnlyList<Segment> video, IReadOnlyList<Packet> expectedVideo, string directory)
    {
        var inputs = new List<AudioInput>();
        foreach (var (name, rate, channels, onset) in new[] { ("system", 44100, 2, .25), ("mic", 16000, 1, 1.25) })
        {
            var format = new AudioPcmFormat(rate, channels);
            var bytes = AudioLoopbackSmoke.CreateTone(300, format);
            var path = Path.Combine(directory, $"mixed-{name}.pcm");
            File.WriteAllBytes(path, bytes);
            var start = video[0].Start + TimeSpan.FromSeconds(onset);
            inputs.Add(new AudioInput([new AudioSegment(path, start, start + TimeSpan.FromMilliseconds(300), bytes.Length)], format));
        }
        var output = Path.Combine(directory, "mixed-audio.mp4");
        var result = await Mp4Remuxer.SaveAsync(video, inputs, output);
        var packets = ReadPackets(output);
        if (packets.Count != expectedVideo.Count || packets.Where((packet, index) => !packet.Hash.AsSpan().SequenceEqual(expectedVideo[index].Hash) ||
            Math.Abs(packet.Time - expectedVideo[index].Time) > TimeSpan.TicksPerMillisecond).Any())
            throw new InvalidDataException("Mixing microphone audio changed compressed video or its timestamps.");
        var onsets = AvMarkerInspector.FindOnsets(output, audio: true);
        if (onsets.Count != 2 || Math.Abs(onsets[0] - .25) > .05 || Math.Abs(onsets[1] - 1.25) > .05)
            throw new InvalidDataException($"The mixed replay lost or shifted an input: {string.Join(", ", onsets)}.");
        var expectedSilence = (video[^1].End - video[0].Start).TotalSeconds - .6;
        if (result.SynthesizedAudioSilence is not { } silence || Math.Abs(silence.TotalSeconds - expectedSilence) > 1.0 / 48000)
            throw new InvalidDataException("Mixed audio did not preserve gaps on the common capture timeline.");
        Mp4Inspector.Inspect(output, expectAudio: true);
        var microphone = inputs[1].Segments[0];
        File.WriteAllBytes(microphone.Path, new byte[16]);
        var bad = Path.Combine(directory, "mixed-truncated.mp4");
        var rejected = false;
        try { await Mp4Remuxer.SaveAsync(video, inputs, bad); }
        catch (EndOfStreamException) { rejected = true; }
        if (!rejected || File.Exists(bad) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new InvalidDataException("Truncated microphone PCM was not rejected with complete export cleanup.");
        Console.WriteLine("PASS 44.1 kHz stereo output plus 16 kHz mono microphone mix; both onsets preserved, H.264 unchanged, truncated mic rejected and partial export removed");
    }

    private static async Task CheckDamagedVideoAsync(IReadOnlyList<Segment> video, string directory)
    {
        var damaged = Path.Combine(directory, "damaged-source.mp4");
        File.WriteAllBytes(damaged, new byte[32]);
        var selected = video.ToArray();
        selected[1] = selected[1] with { Path = damaged };
        var output = Path.Combine(directory, "damaged-video.mp4");
        var rejected = false;
        try { await Mp4Remuxer.SaveAsync(selected, null, null, output); }
        catch (SharpGen.Runtime.SharpGenException) { rejected = true; }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new InvalidOperationException("Export accepted a damaged video segment.");
        if (File.Exists(output) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new IOException("Rejected damaged video left a final or incomplete MP4.");
        Console.WriteLine("PASS damaged second video segment is rejected and incomplete export removed");
    }

    private static byte[] HashFile(string path)
    {
        using var file = File.OpenRead(path);
        return SHA256.HashData(file);
    }

    private static List<Packet> ReadPackets(string path)
    {
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        if (type.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.H264)
            throw new InvalidDataException("The offline remux check requires H.264 source segments.");
        var packets = new List<Packet>();
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream,
                SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Compressed video reading failed.");
            if (sample is not null)
            {
                using var buffer = sample.ConvertToContiguousBuffer();
                buffer.Lock(out var pointer, out _, out var length);
                try
                {
                    var bytes = new byte[length];
                    Marshal.Copy(pointer, bytes, 0, bytes.Length);
                    var decodeResult = sample.GetUInt64(SampleAttributeKeys.DecodeTimestamp, out var decode);
                    if (decodeResult != Vortice.MediaFoundation.ResultCode.Attributenotfound) decodeResult.CheckError();
                    packets.Add(new Packet(sample.SampleTime, sample.SampleDuration, SHA256.HashData(bytes),
                        decodeResult.Success ? unchecked((long)decode) : null));
                }
                finally { buffer.Unlock(); }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        return packets;
    }
}
