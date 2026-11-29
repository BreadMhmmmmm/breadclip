using System.Runtime.InteropServices;
using System.Text.Json;
using Vortice.MediaFoundation;

internal static class AvMarkerInspector
{
    public static void Inspect(string directory)
    {
        var markers = JsonSerializer.Deserialize<AvMarkerSmoke.Marker[]>(
            File.ReadAllText(Path.Combine(directory, "markers.json")));
        ValidateMarkers(markers);
        var origin = 0.0;
        foreach (var line in File.ReadLines(Path.Combine(directory, "recorder.jsonl")))
        {
            using var entry = JsonDocument.Parse(line);
            if (entry.RootElement.GetProperty("level").GetString() == "error")
                throw new InvalidDataException("Recording logged an error; timing results are invalid.");
            if (entry.RootElement.GetProperty("name").GetString() == "segment_written")
            {
                var data = entry.RootElement.GetProperty("data");
                if (data.GetProperty("segment").GetInt32() == 0 && data.TryGetProperty("startSeconds", out var start))
                    origin = start.GetDouble();
            }
        }
        if (!double.IsFinite(origin) || origin < 0) throw new InvalidDataException("Invalid recording origin.");
        MediaFactory.MFStartup().CheckError();
        try
        {
            var path = Path.Combine(directory, "replay.mp4");
            var video = FindOnsets(path, audio: false);
            var audio = FindOnsets(path, audio: true);
            // Preserve detections even when the count check rejects this run.
            // Never silently discard extra audio or pair it with the requested tones.
            File.WriteAllText(Path.Combine(directory, "onsets.json"), JsonSerializer.Serialize(new
            {
                recordingOriginSeconds = origin, expectedMarkers = markers!.Length,
                videoSeconds = video, audioSeconds = audio
            }, new JsonSerializerOptions { WriteIndented = true }));
            if (video.Count != markers!.Length || audio.Count != markers.Length)
                throw new InvalidDataException($"Expected {markers.Length} markers; found {video.Count} visual and {audio.Count} audio onsets. Keep the marker visible and other audio paused.");
            var result = markers.Select((marker, index) => new
            {
                marker = index + 1,
                recordingOriginSeconds = origin,
                videoSeconds = video[index], audioSeconds = audio[index],
                videoFromPaintBeforeMs = (video[index] + origin - marker.PaintBeforeSeconds) * 1000,
                paintCallMs = (marker.PaintAfterSeconds - marker.PaintBeforeSeconds) * 1000,
                audioFromPlayRequestMs = (audio[index] + origin - marker.PlayBeforeSeconds) * 1000,
                audioMinusVideoMs = (audio[index] - video[index]) * 1000
            }).ToArray();
            File.WriteAllText(Path.Combine(directory, "timing.json"), JsonSerializer.Serialize(result,
                new JsonSerializerOptions { WriteIndented = true }));
            foreach (var row in result)
                Console.WriteLine($"Marker {row.marker}: video minus paint {row.videoFromPaintBeforeMs:F1} ms; audio minus play {row.audioFromPlayRequestMs:F1} ms; audio minus video {row.audioMinusVideoMs:F1} ms");
            Console.WriteLine("PASS all six visual/audio markers decoded. Offsets include source playback/compositor latency; this is not a calibrated physical A/V synchronization measurement.");
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    internal static List<double> FindOnsets(string path, bool audio)
    {
        var stream = audio ? SourceReaderIndex.FirstAudioStream : SourceReaderIndex.FirstVideoStream;
        using var attributes = MediaFactory.MFCreateAttributes(1);
        if (!audio) attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(stream, true);
        using var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, audio ? MediaTypeGuids.Audio : MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, audio ? AudioFormatGuids.Pcm : VideoFormatGuids.Rgb32).CheckError();
        if (audio) type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u).CheckError();
        reader.SetCurrentMediaType(stream, type);
        var channels = 0;
        var rate = 0;
        var width = 0;
        var height = 0;
        var stride = 0;
        void UpdateFormat()
        {
            using var current = reader.GetCurrentMediaType(stream);
            if (audio)
            {
                channels = (int)current.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels);
                rate = (int)current.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond);
            }
            else
            {
                var size = current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                width = checked((int)(size >> 32));
                height = checked((int)(size & uint.MaxValue));
                stride = current.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out var packedStride).Success
                    ? unchecked((int)packedStride) : checked(width * 4);
            }
        }
        UpdateFormat();
        var detector = new OnsetDetector();
        while (true)
        {
            using var sample = reader.ReadSample(stream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Media Foundation reported a decode error.");
            if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0) UpdateFormat();
            if (sample is not null)
            {
                using var buffer = sample.ConvertToContiguousBuffer();
                var seconds = sample.SampleTime / (double)TimeSpan.TicksPerSecond;
                if (!audio)
                {
                    detector.Video(seconds, ReadVideoCenter(buffer, width, height, stride));
                    if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
                    continue;
                }
                buffer.Lock(out var pointer, out _, out var length);
                try
                {
                    if (length % 2 != 0) throw new InvalidDataException("Decoded PCM16 format is invalid.");
                    var values = new short[length / 2];
                    Marshal.Copy(pointer, values, 0, values.Length);
                    detector.Audio(seconds, values, channels, rate);
                }
                finally { buffer.Unlock(); }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        return detector.Onsets;
    }

    private static bool ReadVideoCenter(IMFMediaBuffer buffer, int width, int height, int stride)
    {
        using var surface = buffer.QueryInterfaceOrNull<IMF2DBuffer2>();
        if (surface is not null)
        {
            surface.Lock2DSize(Buffer2DLockFlags.Read, out var scanline, out var pitch, out var start, out var length);
            try
            {
                var offset = CenterOffset(scanline.ToInt64() - start.ToInt64(), pitch, width, height, length);
                return IsGreen(start, offset);
            }
            finally { surface.Unlock2D(); }
        }
        buffer.Lock(out var pointer, out _, out var bytes);
        try
        {
            var scanline = stride < 0 ? checked(-(long)stride * (height - 1)) : 0;
            return IsGreen(pointer, CenterOffset(scanline, stride, width, height, bytes));
        }
        finally { buffer.Unlock(); }
    }

    private static bool IsGreen(nint pointer, int offset)
    {
        if (pointer == 0) throw new InvalidDataException("Decoded RGB32 buffer is null.");
        return Marshal.ReadByte(pointer, offset + 1) > 90 && Marshal.ReadByte(pointer, offset + 2) < 70 &&
            Marshal.ReadByte(pointer, offset) < 100;
    }

    internal static int CenterOffset(long scanline, int pitch, int width, int height, int bytes)
    {
        if (width <= 0 || height <= 0 || bytes <= 0 || Math.Abs((long)pitch) < width * 4L)
            throw new InvalidDataException("Decoded RGB32 dimensions or pitch are invalid.");
        var lastRow = checked(scanline + (height - 1L) * pitch);
        if (Math.Min(scanline, lastRow) < 0 || checked(Math.Max(scanline, lastRow) + width * 4L) > bytes)
            throw new InvalidDataException("Decoded RGB32 rows exceed the buffer bounds.");
        return checked((int)(scanline + (height / 2L) * pitch + (width / 2L) * 4));
    }

    internal static void ValidateMarkers(AvMarkerSmoke.Marker[]? markers)
    {
        if (markers is null || markers.Length != AvMarkerSmoke.MarkerCount)
            throw new InvalidDataException($"Expected exactly {AvMarkerSmoke.MarkerCount} recorded marker requests.");
        var previousPlay = double.NegativeInfinity;
        foreach (var marker in markers)
        {
            if (marker is null || !double.IsFinite(marker.PaintBeforeSeconds) ||
                !double.IsFinite(marker.PaintAfterSeconds) || !double.IsFinite(marker.PlayBeforeSeconds) ||
                marker.PaintBeforeSeconds < 0 || marker.PaintBeforeSeconds <= previousPlay ||
                marker.PaintAfterSeconds < marker.PaintBeforeSeconds || marker.PlayBeforeSeconds < marker.PaintAfterSeconds)
                throw new InvalidDataException("Marker request times must be finite, ordered paint/playback events.");
            previousPlay = marker.PlayBeforeSeconds;
        }
    }

    internal sealed class OnsetDetector
    {
        private bool _visible;
        private double _lastAudio = double.NegativeInfinity;
        public List<double> Onsets { get; } = [];

        public void Video(double seconds, bool visible)
        {
            if (visible && !_visible) Onsets.Add(seconds);
            _visible = visible;
        }

        public void Audio(double seconds, ReadOnlySpan<short> values, int channels, int sampleRate)
        {
            if (channels <= 0 || sampleRate <= 0 || values.Length % channels != 0)
                throw new InvalidDataException("Decoded PCM16 format is invalid.");
            for (var frame = 0; frame < values.Length / channels; frame++)
            {
                var signal = false;
                for (var channel = 0; channel < channels; channel++)
                    signal |= Math.Abs((int)values[frame * channels + channel]) > 100;
                if (!signal) continue;
                var time = seconds + frame / (double)sampleRate;
                if (time - _lastAudio > 0.5) Onsets.Add(time);
                _lastAudio = time;
            }
        }
    }
}
