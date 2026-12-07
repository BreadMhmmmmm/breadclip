using System.Runtime.InteropServices;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using NAudio.Wave;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Muxing;

internal sealed record RemuxResult(TimeSpan Duration, TimeSpan VideoDuration, TimeSpan? AudioDuration,
    TimeSpan? SynthesizedAudioSilence, int Samples, int Segments, int AudioSamples, TimeSpan SourceStart = default);

internal static class Mp4Remuxer
{
    public static Task<RemuxResult> SaveAsync(IReadOnlyList<Segment> videoSegments,
        IReadOnlyList<AudioSegment>? audioSegments, AudioPcmFormat? audioFormat, string output) => Task.Run(() =>
        {
            if (audioSegments is { Count: > 0 } && audioFormat is null)
                throw new InvalidOperationException("Audio segments were selected without an audio format.");
            return Save(videoSegments, audioFormat is null ? [] : [new AudioInput(audioSegments ?? [], audioFormat)], output);
        });

    public static Task<RemuxResult> SaveAsync(IReadOnlyList<Segment> videoSegments,
        IReadOnlyList<AudioInput> audioInputs, string output) => Task.Run(() => Save(videoSegments, audioInputs, output));

    private static RemuxResult Save(IReadOnlyList<Segment> videoSegments,
        IReadOnlyList<AudioInput> audioInputs, string output)
    {
        if (videoSegments.Count == 0) throw new ArgumentException("No video segments were selected.", nameof(videoSegments));
        if (File.Exists(output)) throw new IOException($"Output already exists: {output}");
        foreach (var input in audioInputs) AudioMixSettings.ValidateGain(input.Gain);
        var preserveSources = audioInputs.Count > 0 && audioInputs.All(input => input.Name is not null);
        var directAudio = audioInputs.Count == 1 && audioInputs[0].Gain == 1;
        var audioFormat = audioInputs.Count == 0 ? null : directAudio ? audioInputs[0].Format : new AudioPcmFormat(48000, 2);

        // The Windows AAC encoder accepts 44.1/48 kHz. Keep capture PCM at its
        // native rate and let the sink writer resample only during replay export.
        var resampleAudio = audioFormat is not null && audioFormat.SampleRate is not (44100 or 48000) ||
            preserveSources && audioInputs.Any(input => input.Format.SampleRate is not (44100 or 48000));
        var aacFormat = resampleAudio ? audioFormat! with { SampleRate = 48000 } : audioFormat;
        var temporary = output + $".{Guid.NewGuid():N}.partial.mp4";
        MediaFactory.MFStartup().CheckError();
        try
        {
            using var firstReader = MediaFactory.MFCreateSourceReaderFromURL(videoSegments[0].Path, null);
            using var videoType = firstReader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
            if (videoType.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.H264)
                throw new InvalidDataException("A buffer segment is not H.264 video.");

            var sequenceHeader = videoType.GetBlob(MediaTypeAttributeKeys.MpegSequenceHeader);
            using var attributes = MediaFactory.MFCreateAttributes(1);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters, resampleAudio ? 0u : 1u).CheckError();
            using var writer = MediaFactory.MFCreateSinkWriterFromURL(temporary, null, attributes);
            var videoStream = writer.AddStream(videoType);
            writer.SetInputMediaType(videoStream, videoType, null);

            var audioStream = -1;
            var sourceStreams = new List<ClipAudioTrack>();
            // The full mix is the first audio track: browsers and Discord play only that one.
            if (audioFormat is not null)
            {
                using var audioInput = CreatePcmType(audioFormat);
                using var audioOutput = CreateAacType(aacFormat!);
                audioStream = writer.AddStream(audioOutput);
                writer.SetInputMediaType(audioStream, audioInput, null);
            }
            if (preserveSources)
            foreach (var input in audioInputs)
            {
                using var pcm = CreatePcmType(input.Format);
                using var aac = CreateAacType(input.Format with { SampleRate = input.Format.SampleRate is 44100 or 48000 ? input.Format.SampleRate : 48000 }, 128_000);
                var stream = writer.AddStream(aac); writer.SetInputMediaType(stream, pcm, null);
                sourceStreams.Add(new ClipAudioTrack(stream, input.Name!, input.Gain));
            }

            writer.BeginWriting();
            using var video = new VideoSampleReader(videoSegments, sequenceHeader);
            var videoEndTicks = (videoSegments[^1].End - videoSegments[0].Start).Ticks;
            using var audio = audioStream >= 0
                ? directAudio
                    ? new AudioSampleReader(audioInputs[0].Segments, audioFormat!, videoSegments[0].Start, videoEndTicks)
                    : new AudioSampleReader(audioInputs, videoSegments[0].Start, videoEndTicks)
                : null;
            IMFSample? videoSample = null;
            IMFSample? audioSample = null;
            var sources = new List<AudioSampleReader>();
            var sourceSamples = new List<IMFSample?>();
            var videoSamples = 0;
            var audioSamples = 0;

            try
            {
                videoSample = video.ReadNext();
                audioSample = audio?.ReadNext();
                foreach (var input in preserveSources ? audioInputs : [])
                {
                    var source = new AudioSampleReader(input.Segments, input.Format, videoSegments[0].Start, videoEndTicks);
                    sources.Add(source); sourceSamples.Add(source.ReadNext());
                }
                while (videoSample is not null || audioSample is not null || sourceSamples.Any(sample => sample is not null))
                {
                    var sourceIndex = -1; var sourceTime = long.MaxValue;
                    for (var i = 0; i < sourceSamples.Count; i++)
                        if (sourceSamples[i] is { } sample && sample.SampleTime < sourceTime) { sourceTime = sample.SampleTime; sourceIndex = i; }
                    if (sourceIndex >= 0 && sourceTime < (videoSample?.SampleTime ?? long.MaxValue) && sourceTime < (audioSample?.SampleTime ?? long.MaxValue))
                    {
                        writer.WriteSample(sourceStreams[sourceIndex].Stream, sourceSamples[sourceIndex]!);
                        sourceSamples[sourceIndex]!.Dispose(); sourceSamples[sourceIndex] = null;
                        sourceSamples[sourceIndex] = sources[sourceIndex].ReadNext();
                    }
                    else if (videoSample is not null && (audioSample is null || videoSample.SampleTime <= audioSample.SampleTime))
                    {
                        writer.WriteSample(videoStream, videoSample!);
                        videoSamples++;
                        videoSample!.Dispose();
                        videoSample = video.ReadNext();
                    }
                    else
                    {
                        writer.WriteSample(audioStream, audioSample!);
                        audioSamples++;
                        audioSample!.Dispose();
                        audioSample = audio!.ReadNext();
                    }
                }
            }
            finally
            {
                videoSample?.Dispose(); audioSample?.Dispose();
                foreach (var sample in sourceSamples) sample?.Dispose();
                foreach (var source in sources) source.Dispose();
            }

            writer.Finalize();
            writer.Dispose();
            if (sourceStreams.Count > 0) ClipAudioLayout.AppendFromSink(temporary, audioStream, sourceStreams);
            File.Move(temporary, output);
            var videoDuration = TimeSpan.FromTicks(video.EndTicks);
            TimeSpan? audioDuration = audio is null || audioSamples == 0 ? null : TimeSpan.FromTicks(audio.EndTicks);
            TimeSpan? synthesizedSilence = audio is null || audioSamples == 0
                ? null
                : TimeSpan.FromTicks(audio.SynthesizedSilenceTicks);
            var duration = audioDuration is null || audioDuration < videoDuration ? videoDuration : audioDuration.Value;
            return new RemuxResult(duration, videoDuration, audioDuration, synthesizedSilence,
                videoSamples, videoSegments.Count, audioSamples, videoSegments[0].Start);
        }
        catch (Exception original)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception cleanup)
            {
                throw new AggregateException("MP4 export failed and its incomplete file could not be removed.",
                    original, cleanup);
            }
            throw;
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    internal static IMFMediaType CreatePcmType(AudioPcmFormat format)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Pcm).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)format.Channels).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)format.SampleRate).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, (uint)AudioPcmFormat.BitsPerSample).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioBlockAlignment, (uint)format.BlockAlign).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)format.AverageBytesPerSecond).CheckError();
        return type;
    }

    internal static IMFMediaType CreateAacType(AudioPcmFormat format, uint bitrate = 192_000)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Aac).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)format.Channels).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)format.SampleRate).CheckError();
        type.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, bitrate / 8).CheckError();
        type.Set(MediaTypeAttributeKeys.AacAudioProfileLevelIndication, 0x29u).CheckError();
        type.Set(MediaTypeAttributeKeys.AacPayloadType, 0u).CheckError();
        return type;
    }

    private sealed class VideoSampleReader : IDisposable
    {
        private readonly IReadOnlyList<Segment> _segments;
        private readonly byte[] _sequenceHeader;
        private readonly TimeSpan _origin;
        private IMFSourceReader? _reader;
        private long _firstTime;
        private long _previousSampleTime;
        private long _segmentBase;
        private int _segmentIndex;
        private int _segmentSamples;
        private bool _firstSample;
        private bool _endOfStream;

        public long EndTicks { get; private set; }

        public VideoSampleReader(IReadOnlyList<Segment> segments, byte[] sequenceHeader)
        {
            _segments = segments;
            _sequenceHeader = sequenceHeader;
            _origin = segments[0].Start;
        }

        public IMFSample? ReadNext()
        {
            while (true)
            {
                if (_endOfStream)
                {
                    _reader!.Dispose();
                    _reader = null;
                    _endOfStream = false;
                    if (_segmentSamples == 0) throw new InvalidDataException("A buffer segment contains no video samples.");
                    _segmentIndex++;
                }
                if (_reader is null)
                {
                    if (_segmentIndex >= _segments.Count) return null;
                    var segment = _segments[_segmentIndex];
                    _reader = MediaFactory.MFCreateSourceReaderFromURL(segment.Path, null);
                    using var type = _reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
                    if (type.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.H264 ||
                        !type.GetBlob(MediaTypeAttributeKeys.MpegSequenceHeader).AsSpan().SequenceEqual(_sequenceHeader))
                        throw new InvalidDataException("Buffer segments use incompatible H.264 parameters.");
                    _segmentBase = (segment.Start - _origin).Ticks;
                    _segmentSamples = 0;
                    _firstSample = true;
                }

                var sample = _reader.ReadSample(SourceReaderIndex.FirstVideoStream,
                    SourceReaderControlFlag.None, out _, out var flags, out _);
                var accepted = AcceptReadResult(sample, flags);
                if (accepted is not null) return accepted;
            }
        }

        private IMFSample? AcceptReadResult(IMFSample? sample, SourceReaderFlag flags)
        {
            if ((flags & SourceReaderFlag.Error) != 0)
            {
                sample?.Dispose();
                throw new InvalidDataException($"Reading video segment '{_segments[_segmentIndex].Path}' failed.");
            }
            // Process any returned sample before advancing on the next read.
            _endOfStream = (flags & SourceReaderFlag.EndOfStream) != 0;
            if (sample is null) return null;
            try
            {
                if (sample.SampleDuration <= 0)
                    throw new InvalidDataException($"Video segment '{_segments[_segmentIndex].Path}' contains a sample with no positive duration.");
                if (!_firstSample && sample.SampleTime < _previousSampleTime)
                    throw new NotSupportedException("Replay export does not support H.264 segments with reordered frame timing.");
                var sourceTime = sample.SampleTime;
                if (_firstSample)
                {
                    if (sample.GetUInt32(SampleAttributeKeys.CleanPoint) == 0)
                        throw new InvalidDataException("A buffer segment does not start with a keyframe.");
                    _firstTime = sample.SampleTime;
                    _firstSample = false;
                }
                var offset = checked(_segmentBase - _firstTime);
                var decodeResult = sample.GetUInt64(SampleAttributeKeys.DecodeTimestamp, out var decodeTime);
                if (decodeResult != Vortice.MediaFoundation.ResultCode.Attributenotfound) decodeResult.CheckError();
                if (decodeResult.Success)
                {
                    // This exporter rebases the first presentation time to zero.
                    // Reordered pictures require decode pre-roll handling that this
                    // exporter does not implement. Reject before publishing data loss.
                    if (unchecked((long)decodeTime) != sample.SampleTime)
                        throw new NotSupportedException("Replay export does not support H.264 segments with reordered frame timing.");
                    var rebasedDecode = checked(unchecked((long)decodeTime) + offset);
                    sample.Set(SampleAttributeKeys.DecodeTimestamp, unchecked((ulong)rebasedDecode)).CheckError();
                }
                sample.SampleTime = checked(sample.SampleTime + offset);
                _previousSampleTime = sourceTime;
                EndTicks = Math.Max(EndTicks, sample.SampleTime + sample.SampleDuration);
                _segmentSamples++;
                return sample;
            }
            catch { sample.Dispose(); throw; }
        }

        public void Dispose() => _reader?.Dispose();
    }

    private sealed class AudioSampleReader : IDisposable
    {
        private const int FramesPerSample = 1024;
        internal sealed record PcmChunk(long StartFrame, int Frames, byte[]? Data);

        private readonly IReadOnlyList<AudioSegment> _segments;
        private readonly AudioPcmFormat _format;
        private readonly TimeSpan _origin;
        private readonly long _targetEndFrame;
        private FileStream? _stream;
        private int _segmentIndex;
        private long _remainingBytes;
        private long _framesRead;
        private long _outputFrame;
        private long _silenceFrames;
        private PcmChunk? _pending;
        private bool _sourceEnded;
        private readonly List<TimelineWaveProvider> _mixInputs = [];
        private readonly PcmAudioMixer? _mixer;

        public long EndTicks => FrameToTicks(_outputFrame);
        public long SynthesizedSilenceTicks => FrameToTicks(_silenceFrames);

        public AudioSampleReader(IReadOnlyList<AudioSegment> segments, AudioPcmFormat format,
            TimeSpan origin, long targetEndTicks)
        {
            _segments = segments;
            _format = format;
            _origin = origin;
            _targetEndFrame = ToFrameIndex(targetEndTicks);
        }

        public AudioSampleReader(IReadOnlyList<AudioInput> inputs, TimeSpan origin, long targetEndTicks)
            : this([], new AudioPcmFormat(48000, 2), origin, targetEndTicks)
        {
            try
            {
                foreach (var input in inputs)
                    _mixInputs.Add(new TimelineWaveProvider(new AudioSampleReader(input.Segments, input.Format, origin, targetEndTicks), input.Format));
                _mixer = new PcmAudioMixer(_mixInputs.Select((input, index) => ((IWaveProvider)input, inputs[index].Gain)));
                // Missing bytes within either input are filled on its own timeline.
                // Report silence only where neither source has recorded coverage.
                var coveredEnd = 0L;
                var covered = 0L;
                foreach (var segment in inputs.SelectMany(input => input.Segments).OrderBy(segment => segment.Start))
                {
                    var start = Math.Clamp(ToFrameIndex((segment.Start - origin).Ticks), 0, _targetEndFrame);
                    var end = Math.Clamp(ToFrameIndex((segment.End - origin).Ticks), 0, _targetEndFrame);
                    covered += Math.Max(0, end - Math.Max(start, coveredEnd));
                    coveredEnd = Math.Max(coveredEnd, end);
                }
                _silenceFrames = _targetEndFrame - covered;
            }
            catch { foreach (var input in _mixInputs) input.Dispose(); throw; }
        }

        public IMFSample? ReadNext()
        {
            if (_mixer is not null)
            {
                if (_outputFrame >= _targetEndFrame) return null;
                var frames = (int)Math.Min(FramesPerSample, _targetEndFrame - _outputFrame);
                var bytes = new byte[frames * _format.BlockAlign];
                var read = _mixer.Read(bytes, 0, bytes.Length);
                if (read < bytes.Length) Array.Clear(bytes, read, bytes.Length - read);
                var sample = CreateSample(_outputFrame, frames, bytes);
                _outputFrame += frames;
                return sample;
            }
            var chunk = ReadNextPcm();
            return chunk is null ? null : CreateSample(chunk.StartFrame, chunk.Frames, chunk.Data);
        }

        internal PcmChunk? ReadNextPcm()
        {
            if (_pending is null && !_sourceEnded)
            {
                _pending = ReadSourceChunk();
                _sourceEnded = _pending is null;
            }

            if (_pending is not null)
            {
                if (_pending.StartFrame > _outputFrame)
                {
                    var gap = Math.Min(FramesPerSample, _pending.StartFrame - _outputFrame);
                    return CreateSilence(gap);
                }

                var chunk = _pending;
                _pending = null;
                _outputFrame = chunk.StartFrame + chunk.Frames;
                return chunk;
            }

            if (_outputFrame < _targetEndFrame)
                return CreateSilence(Math.Min(FramesPerSample, _targetEndFrame - _outputFrame));

            return null;
        }

        private PcmChunk? ReadSourceChunk()
        {
            while (true)
            {
                if (_stream is null)
                {
                    if (_segmentIndex >= _segments.Count || _outputFrame >= _targetEndFrame) return null;
                    var segment = _segments[_segmentIndex];
                    _stream = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                        64 * 1024, FileOptions.SequentialScan);
                    // The audio barrier flushed this pinned prefix before export.
                    // Growth is allowed; missing recorded bytes indicate data loss.
                    var length = _stream.Length;
                    if (length < segment.ByteCount)
                        throw new EndOfStreamException($"Audio segment '{segment.Path}' is truncated: " +
                            $"expected at least {segment.ByteCount} bytes, found {length}.");
                    _remainingBytes = segment.ByteCount;
                    _framesRead = 0;
                }

                var alignedRemaining = _remainingBytes / _format.BlockAlign * _format.BlockAlign;
                if (alignedRemaining == 0)
                {
                    _stream.Dispose();
                    _stream = null;
                    _segmentIndex++;
                    continue;
                }

                var requested = (int)Math.Min(FramesPerSample * _format.BlockAlign, alignedRemaining);
                var bytes = new byte[requested];
                _stream.ReadExactly(bytes);
                _remainingBytes -= requested;
                var frames = requested / _format.BlockAlign;
                var segmentStartFrame = ToFrameIndex((_segments[_segmentIndex].Start - _origin).Ticks);
                var sourceStartFrame = segmentStartFrame + _framesRead;
                _framesRead += frames;
                var trimFrames = (int)Math.Min(frames, Math.Max(0, -sourceStartFrame));
                var startFrame = sourceStartFrame + trimFrames;
                var remainingFrames = frames - trimFrames;

                if (startFrame < _outputFrame)
                {
                    var overlap = (int)Math.Min(remainingFrames, _outputFrame - startFrame);
                    trimFrames += overlap;
                    startFrame += overlap;
                    remainingFrames -= overlap;
                }
                if (remainingFrames <= 0) continue;
                if (startFrame >= _targetEndFrame) return null;
                remainingFrames = (int)Math.Min(remainingFrames, _targetEndFrame - startFrame);
                var byteOffset = trimFrames * _format.BlockAlign;
                var byteCount = remainingFrames * _format.BlockAlign;
                return new PcmChunk(startFrame, remainingFrames, bytes.AsSpan(byteOffset, byteCount).ToArray());
            }
        }

        private PcmChunk CreateSilence(long frames)
        {
            var startFrame = _outputFrame;
            var sample = new PcmChunk(startFrame, checked((int)frames), null);
            _outputFrame += frames;
            _silenceFrames += frames;
            return sample;
        }

        private IMFSample CreateSample(long startFrame, int frames, byte[]? pcm)
        {
            var byteCount = checked(frames * _format.BlockAlign);
            using var buffer = MediaFactory.MFCreateMemoryBuffer(byteCount);
            buffer.Lock(out var destination, out _, out _);
            try
            {
                if (pcm is null) Marshal.Copy(new byte[byteCount], 0, destination, byteCount);
                else Marshal.Copy(pcm, 0, destination, byteCount);
            }
            finally { buffer.Unlock(); }
            buffer.CurrentLength = byteCount;
            var sample = MediaFactory.MFCreateSample();
            try
            {
                sample.AddBuffer(buffer);
                sample.SampleTime = FrameToTicks(startFrame);
                sample.SampleDuration = FrameToTicks(startFrame + frames) - sample.SampleTime;
                return sample;
            }
            catch { sample.Dispose(); throw; }
        }

        private long ToFrameIndex(long ticks) =>
            (long)Math.Round(ticks * (double)_format.SampleRate / TimeSpan.TicksPerSecond,
                MidpointRounding.AwayFromZero);

        private long FrameToTicks(long frames) =>
            checked(frames * TimeSpan.TicksPerSecond / _format.SampleRate);

        public void Dispose()
        {
            _stream?.Dispose();
            foreach (var input in _mixInputs) input.Dispose();
        }
    }

    private sealed class TimelineWaveProvider(AudioSampleReader reader, AudioPcmFormat format) : IWaveProvider, IDisposable
    {
        private AudioSampleReader.PcmChunk? _chunk;
        private int _offset;
        public WaveFormat WaveFormat { get; } = new(format.SampleRate, 16, format.Channels);

        public int Read(byte[] buffer, int offset, int count)
        {
            var written = 0;
            while (written < count)
            {
                if (_chunk is null)
                {
                    _chunk = reader.ReadNextPcm();
                    _offset = 0;
                    if (_chunk is null) break;
                }
                var length = _chunk.Frames * format.BlockAlign;
                var copy = Math.Min(count - written, length - _offset);
                if (_chunk.Data is null) Array.Clear(buffer, offset + written, copy);
                else _chunk.Data.AsSpan(_offset, copy).CopyTo(buffer.AsSpan(offset + written, copy));
                written += copy;
                _offset += copy;
                if (_offset == length) _chunk = null;
            }
            return written;
        }

        public void Dispose() => reader.Dispose();
    }
}
