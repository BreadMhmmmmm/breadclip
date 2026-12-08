using System.Runtime.InteropServices;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Diagnostics;

internal sealed record ClipMetadata(TimeSpan Duration, int Width, int Height, double FrameRate);
internal sealed record ClipThumbnail(ClipMetadata Metadata, int Width, int Height, byte[] Bgra);
internal sealed record AudioWaveform(string Name, int Stream, float[] Peaks, bool HasSignal, double DefaultGain = 1);
internal sealed record ClipWaveforms(ClipMetadata Metadata, IReadOnlyList<AudioWaveform> Tracks, double DefaultMasterGain = 1, IReadOnlyList<long>? VideoFrames = null);

// Offline library analysis only. Recording never reads video pixels on the CPU.
internal static class ClipMediaAnalysis
{
    internal static ClipMetadata ReadMetadata(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var runtime = new MediaFoundationRuntime();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        return Metadata(reader);
    }

    private static ClipMetadata Metadata(IMFSourceReader reader)
    {
        using var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        var rate = type.GetUInt64(MediaTypeAttributeKeys.FrameRate);
        var ticks = checked((long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
            new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a"))));
        var width = (int)(size >> 32); var height = (int)(uint)size;
        if (width is <= 0 or > 32768 || height is <= 0 or > 32768 || ticks <= 0)
            throw new InvalidDataException("The clip has invalid dimensions or duration.");
        return new ClipMetadata(TimeSpan.FromTicks(ticks), width, height, (uint)rate == 0 ? 0 : (rate >> 32) / (double)(uint)rate);
    }

    internal static ClipThumbnail Thumbnail(string path, CancellationToken token, int maximumWidth = 320, double? seconds=null, int? maximumHeight=null)
    {
        if (maximumWidth is < 160 or > 1280) throw new ArgumentOutOfRangeException(nameof(maximumWidth));
        if (maximumHeight is < 2 or > 1280) throw new ArgumentOutOfRangeException(nameof(maximumHeight));
        token.ThrowIfCancellationRequested();
        using var runtime = new MediaFoundationRuntime();
        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        var metadata = Metadata(reader);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        var heightLimit = maximumHeight ?? maximumWidth * 9.0 / 16;
        var scale = Math.Min(1, Math.Min(maximumWidth / (double)metadata.Width, heightLimit / metadata.Height));
        var width = Math.Max(2, (int)(metadata.Width * scale) & ~1);
        var height = Math.Max(2, (int)(metadata.Height * scale) & ~1);
        using var output = MediaFactory.MFCreateMediaType();
        output.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        output.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
        MediaFactory.MFSetAttributeSize(output, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height).CheckError();
        reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, output);
        reader.SetCurrentPosition(seconds is {} position ? (long)(Math.Clamp(position,0,Math.Max(0,metadata.Duration.TotalSeconds-.05))*TimeSpan.TicksPerSecond) : Math.Min(TimeSpan.TicksPerSecond,metadata.Duration.Ticks/4));
        while (true)
        {
            token.ThrowIfCancellationRequested();
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("The video thumbnail could not be decoded.");
            if (sample is not null)
            {
                using var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
                var size = current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                if ((int)(size >> 32) != width || (int)(uint)size != height) throw new InvalidDataException("The thumbnail decoder did not honor the bounded output size.");
                // RGB32 is DWORD aligned. Some video processors omit this optional attribute.
                var stride = width * 4;
                try { stride = unchecked((int)current.GetUInt32(MediaTypeAttributeKeys.DefaultStride)); }
                catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36E6)) { }
                using var buffer = sample.ConvertToContiguousBuffer();
                buffer.Lock(out var pointer, out _, out var length);
                try
                {
                    if (Math.Abs((long)stride) < width * 4 || Math.Abs((long)stride) * height > length)
                        throw new InvalidDataException("The thumbnail has an invalid pixel layout.");
                    var pixels = new byte[width * height * 4];
                    for (var y = 0; y < height; y++)
                        Marshal.Copy(pointer + (stride >= 0 ? y : height - 1 - y) * Math.Abs(stride), pixels, y * width * 4, width * 4);
                    token.ThrowIfCancellationRequested();
                    return new ClipThumbnail(metadata, width, height, pixels);
                }
                finally { buffer.Unlock(); }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) throw new InvalidDataException("The clip contains no thumbnail frame.");
        }
    }

    internal static unsafe ClipWaveforms Waveforms(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var runtime = new MediaFoundationRuntime();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        var metadata = Metadata(reader);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        var bins = (int)Math.Clamp(Math.Ceiling(metadata.Duration.TotalSeconds * 100), 1024, 60000);
        var tracks = new List<AudioWaveform>();
        foreach (var track in ClipAudioLayout.Resolve(path, reader))
        {
            token.ThrowIfCancellationRequested();
                var stream = track.Stream;
                if (tracks.Count == 8) throw new NotSupportedException("Waveform preview supports up to eight audio tracks.");
                reader.SetStreamSelection((SourceReaderIndex)stream, true);
                using var pcm = MediaFactory.MFCreateMediaType();
                pcm.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio).CheckError();
                pcm.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Pcm).CheckError();
                pcm.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u).CheckError();
                reader.SetCurrentMediaType((SourceReaderIndex)stream, pcm);
                using var actual = reader.GetCurrentMediaType((SourceReaderIndex)stream);
                var rate = (int)actual.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond);
                var channels = (int)actual.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels);
                if (rate is < 8000 or > 192000 || channels is < 1 or > 8) throw new NotSupportedException("The decoded audio format is unsupported.");
                var peaks = new float[bins]; var signal = false;
                reader.SetCurrentPosition(0);
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    using var sample = reader.ReadSample((SourceReaderIndex)stream, SourceReaderControlFlag.None, out _, out var flags, out _);
                    if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Audio waveform decoding failed.");
                    if (sample is not null)
                    {
                        using var buffer = sample.ConvertToContiguousBuffer();
                        buffer.Lock(out var pointer, out _, out var length);
                        try
                        {
                            if (length % (2 * channels) != 0) throw new InvalidDataException("Decoded audio is not aligned to whole PCM frames.");
                            var values = new ReadOnlySpan<short>((void*)pointer, length / 2);
                            for (var frame = 0; frame < values.Length / channels; frame++)
                            {
                                var at = sample.SampleTime / (double)TimeSpan.TicksPerSecond + frame / (double)rate;
                                if (at < 0 || at >= metadata.Duration.TotalSeconds) continue;
                                var bin = Math.Clamp((int)(at / metadata.Duration.TotalSeconds * bins), 0, bins - 1);
                                for (var channel = 0; channel < channels; channel++)
                                {
                                    var peak = Math.Abs((int)values[frame * channels + channel]) / 32768f;
                                    peaks[bin] = Math.Max(peaks[bin], peak); signal |= peak > .0001;
                                }
                            }
                        }
                        finally { buffer.Unlock(); }
                    }
                    if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
                }
                tracks.Add(new AudioWaveform(track.Name, stream, peaks, signal, track.Gain));
                reader.SetStreamSelection((SourceReaderIndex)stream, false);
        }
        using var videoReader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        videoReader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        videoReader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true); videoReader.SetCurrentPosition(0);
        var frames = new List<long>();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            using var sample = videoReader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Video frame indexing failed.");
            if (sample is not null && sample.SampleTime >= 0 && sample.SampleTime < metadata.Duration.Ticks)
            {
                if (frames.Count == 1_000_000) throw new NotSupportedException("This clip exceeds the editor's one-million-frame limit.");
                frames.Add(sample.SampleTime);
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        return new ClipWaveforms(metadata, tracks, ClipAudioLayout.Read(path)?.MasterGain ?? 1, frames.Distinct().Order().ToArray());
    }
}
