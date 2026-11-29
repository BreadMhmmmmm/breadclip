using System.Runtime.InteropServices;
using Vortice.MediaFoundation;

internal static class Mp4Inspector
{
    public static void Inspect(string path, bool expectAudio, int? maximumFrameRate = null, int segmentBoundarySamples = 0)
    {
        if (maximumFrameRate is int rate) InstantReplay.Poc.VideoFrameRate.Validate(rate);
        ArgumentOutOfRangeException.ThrowIfNegative(segmentBoundarySamples);
        MediaFactory.MFStartup().CheckError();
        try
        {
            var compressed = Read(path, SourceReaderIndex.FirstVideoStream,
                MediaTypeGuids.Video, VideoFormatGuids.H264);
            if (compressed.Samples <= segmentBoundarySamples)
                throw new InvalidDataException("The MP4 has no captured video frames beyond its segment boundary samples.");
            using (var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null))
            using (var nativeType = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0))
            {
                var packed = nativeType.GetUInt64(MediaTypeAttributeKeys.FrameRate);
                var numerator = (uint)(packed >> 32);
                var denominator = (uint)packed;
                // Replay segments carry the previous image at each new boundary.
                // Account only for the supplied, known boundaries and one endpoint
                // sample, rather than weakening the capture-rate tolerance globally.
                var seconds = (compressed.Duration - compressed.FirstTimestamp).TotalSeconds;
                var boundaryRate = (segmentBoundarySamples + 1) / seconds;
                if (numerator == 0 || denominator == 0 || seconds <= 0 || maximumFrameRate is int maximum &&
                    (numerator / (double)denominator > maximum * 1.01 + boundaryRate ||
                     compressed.Samples / seconds > maximum * 1.01 + boundaryRate))
                    throw new InvalidDataException($"Expected positive video rate at or below {maximumFrameRate} FPS; the MP4 declares {numerator}/{denominator}.");
                Console.WriteLine($"Declared video frame rate: {numerator}/{denominator} FPS");
            }
            if (compressed.ZeroDurationSamples != 0)
                throw new InvalidDataException("Compressed video contains zero-duration samples; decoder endpoint estimates may be invalid.");
            var video = Decode(path, SourceReaderIndex.FirstVideoStream,
                MediaTypeGuids.Video, VideoFormatGuids.Rgb32);
            if (compressed.Samples == 0 || video.Samples == 0)
                throw new InvalidDataException("The MP4 has no usable video frames.");
            Console.WriteLine($"Compressed video: {compressed.Samples} samples, {compressed.Duration.TotalSeconds:F3}s");
            Console.WriteLine($"Decoded video: {video.Samples} frames, {video.Duration.TotalSeconds:F3}s, " +
                              $"{video.Samples / video.Duration.TotalSeconds:F1} FPS");

            if (expectAudio)
            {
                PrintAudio(Decode(path, SourceReaderIndex.FirstAudioStream,
                    MediaTypeGuids.Audio, AudioFormatGuids.Pcm));
            }
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    public static void InspectAudio(string path, bool requireSignal = false, bool requireSilence = false)
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            var audio = Decode(path, SourceReaderIndex.FirstAudioStream, MediaTypeGuids.Audio, AudioFormatGuids.Pcm);
            PrintAudio(audio);
            if (requireSignal && audio.Peak == 0)
                throw new InvalidDataException("The replay audio is silent despite the test playback.");
            if (requireSilence && audio.Peak > 2) throw new InvalidDataException("Muted edited audio still contains a signal.");
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    public static void InspectVideoTiming(string path)
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            var compressed = Read(path, SourceReaderIndex.FirstVideoStream, MediaTypeGuids.Video, VideoFormatGuids.H264);
            // NV12 avoids the diagnostic RGB conversion; no pixels are copied to CPU memory.
            var decoded = Decode(path, SourceReaderIndex.FirstVideoStream, MediaTypeGuids.Video, VideoFormatGuids.NV12);
            foreach (var (name, track) in new[] { ("Compressed H.264", compressed), ("Decoded NV12", decoded) })
                Console.WriteLine($"{name}: {track.Samples} samples; end {track.Duration.TotalSeconds:F7}s; " +
                    $"first/last timestamps {track.FirstTimestamp.TotalSeconds:F7}/{track.LastTimestamp.TotalSeconds:F7}s; " +
                    $"maximum-end sample time/duration {track.EndSampleTimestamp.TotalSeconds:F7}/{track.EndSampleDuration.TotalSeconds:F7}s; zero-duration samples {track.ZeroDurationSamples}");
            if (compressed.ZeroDurationSamples != 0)
                throw new InvalidDataException("Compressed video contains zero-duration samples; decoder endpoint estimates may be invalid.");
            if (compressed.Samples != decoded.Samples ||
                Math.Abs((compressed.FirstTimestamp - decoded.FirstTimestamp).TotalMilliseconds) > 1 ||
                Math.Abs((compressed.LastTimestamp - decoded.LastTimestamp).TotalMilliseconds) > 1)
                throw new InvalidDataException("Decoded video count or endpoint timestamps differ from the compressed track.");
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    private readonly record struct TrackInfo(int Samples, TimeSpan Duration, long AudioValues, double SumSquares, int Peak)
    {
        public TimeSpan FirstTimestamp { get; init; }
        public TimeSpan LastTimestamp { get; init; }
        public TimeSpan EndSampleTimestamp { get; init; }
        public TimeSpan EndSampleDuration { get; init; }
        public int ZeroDurationSamples { get; init; }
    }

    private static void PrintAudio(TrackInfo audio)
    {
        if (audio.Samples == 0 || audio.AudioValues == 0)
            throw new InvalidDataException("The MP4 decoded no audio data.");
        var peakDb = 20 * Math.Log10(audio.Peak / 32768.0);
        var rmsDb = 20 * Math.Log10(Math.Sqrt(audio.SumSquares / audio.AudioValues) / 32768.0);
        Console.WriteLine($"Decoded audio: {audio.Samples} buffers, {audio.Duration.TotalSeconds:F3}s");
        Console.WriteLine($"Audio signal: peak {peakDb:F1} dBFS, RMS {rmsDb:F1} dBFS" +
                          (audio.Peak == 0 ? " (silent)" : ""));
    }

    private static TrackInfo Read(string path, SourceReaderIndex stream,
        Guid majorType, Guid subtype) => InspectTrack(path, stream, majorType, subtype, false);

    private static TrackInfo Decode(string path, SourceReaderIndex stream,
        Guid majorType, Guid subtype) => InspectTrack(path, stream, majorType, subtype, true);

    private static TrackInfo InspectTrack(string path, SourceReaderIndex stream,
        Guid majorType, Guid subtype, bool decode)
    {
        using var attributes = MediaFactory.MFCreateAttributes(1);
        if (decode && stream == SourceReaderIndex.FirstVideoStream)
            attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(stream, true);
        using var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, majorType).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, subtype).CheckError();
        var measureAudio = decode && majorType == MediaTypeGuids.Audio;
        if (measureAudio) type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u).CheckError();
        reader.SetCurrentMediaType(stream, type);

        var samples = 0;
        var endTicks = 0L;
        var audioValues = 0L;
        var sumSquares = 0.0;
        var peak = 0;
        var firstTicks = 0L;
        var lastTicks = 0L;
        var endSampleTicks = 0L;
        var endSampleDuration = 0L;
        var zeroDurationSamples = 0;
        while (true)
        {
            using var sample = reader.ReadSample(stream, SourceReaderControlFlag.None,
                out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Media Foundation reported a track read/decode error.");
            if (sample is not null)
            {
                if (samples == 0) firstTicks = sample.SampleTime;
                lastTicks = sample.SampleTime;
                if (sample.SampleDuration == 0) zeroDurationSamples++;
                samples++;
                var end = checked(sample.SampleTime + sample.SampleDuration);
                if (end > endTicks)
                {
                    endTicks = end;
                    endSampleTicks = sample.SampleTime;
                    endSampleDuration = sample.SampleDuration;
                }
                if (measureAudio)
                {
                    using var buffer = sample.ConvertToContiguousBuffer();
                    buffer.Lock(out var pointer, out _, out var length);
                    try
                    {
                        if (length % sizeof(short) != 0) throw new InvalidDataException("Decoded PCM16 data is misaligned.");
                        var values = new short[length / sizeof(short)];
                        Marshal.Copy(pointer, values, 0, values.Length);
                        foreach (var value in values)
                        {
                            peak = Math.Max(peak, Math.Abs((int)value));
                            sumSquares += (double)value * value;
                        }
                        audioValues += values.Length;
                    }
                    finally { buffer.Unlock(); }
                }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        if (endTicks <= 0) throw new InvalidDataException("A decoded media track has no duration.");
        return new TrackInfo(samples, TimeSpan.FromTicks(endTicks), audioValues, sumSquares, peak)
        {
            FirstTimestamp = TimeSpan.FromTicks(firstTicks), LastTimestamp = TimeSpan.FromTicks(lastTicks),
            EndSampleTimestamp = TimeSpan.FromTicks(endSampleTicks), EndSampleDuration = TimeSpan.FromTicks(endSampleDuration),
            ZeroDurationSamples = zeroDurationSamples
        };
    }
}
