using System.Buffers.Binary;
using System.Text.Json;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Audio;

internal sealed record ClipAudioTrack(int Stream, string Name, double Gain = 1);

// A small ISO BMFF UUID box keeps source names and default mix gains in the MP4.
// Unknown boxes are ignored by ordinary players, which use the first mixed AAC track.
internal sealed record ClipAudioLayout(int Version, int MixStream, IReadOnlyList<ClipAudioTrack> Tracks, double MasterGain = 1, AudioProcessing? Processing = null)
{
    private static readonly byte[] Id = new Guid("a63a619d-0520-4ff4-91b9-998bab153428").ToByteArray();
    private static ReadOnlySpan<byte> Marker => "IRAudio1"u8;
    private const int MaximumJson = 4096;

    internal void Validate()
    {
        if (Version != 1 || MixStream is < 0 or >= 64 || Tracks is null || Tracks.Count is < 1 or > 16 ||
            Tracks.Any(t => t is null || t.Stream is < 0 or >= 64 || t.Stream == MixStream ||
                string.IsNullOrWhiteSpace(t.Name) || t.Name.Length > 60) || Tracks.Select(t => t.Stream).Distinct().Count() != Tracks.Count)
            throw new InvalidDataException("The clip has invalid source-audio metadata.");
        foreach (var track in Tracks) AudioMixSettings.ValidateGain(track.Gain);
        AudioMixSettings.ValidateGain(MasterGain);
        Processing?.Validate();
    }

    internal void Append(string path)
    {
        Validate(); var json = JsonSerializer.SerializeToUtf8Bytes(this);
        if (json.Length > MaximumJson) throw new InvalidDataException("Audio metadata exceeds its size limit.");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        file.Seek(0, SeekOrigin.End);
        Span<byte> header = stackalloc byte[24];
        BinaryPrimitives.WriteInt32BigEndian(header, 24 + json.Length + 12);
        "uuid"u8.CopyTo(header[4..]); Id.CopyTo(header[8..]);
        file.Write(header); file.Write(json); file.Write(Marker);
        Span<byte> length = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(length, json.Length);
        file.Write(length); file.Flush(true);
    }

    internal static ClipAudioLayout? Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length < 36) return null;
        file.Seek(-12, SeekOrigin.End); Span<byte> footer = stackalloc byte[12]; file.ReadExactly(footer);
        if (!footer[..8].SequenceEqual(Marker)) return null;
        var length = BinaryPrimitives.ReadInt32BigEndian(footer[8..]);
        if (length is < 1 or > MaximumJson || file.Length < 36 + length) throw new InvalidDataException("Invalid source-audio metadata size.");
        file.Seek(-36 - length, SeekOrigin.End); Span<byte> header = stackalloc byte[24]; file.ReadExactly(header);
        if (BinaryPrimitives.ReadInt32BigEndian(header) != 36 + length || !header[4..8].SequenceEqual("uuid"u8) || !header[8..].SequenceEqual(Id))
            throw new InvalidDataException("Invalid source-audio metadata box.");
        var json = new byte[length]; file.ReadExactly(json);
        ClipAudioLayout layout;
        try { layout = JsonSerializer.Deserialize<ClipAudioLayout>(json) ?? throw new InvalidDataException("Missing audio metadata."); }
        catch (JsonException error) { throw new InvalidDataException("Invalid source-audio metadata.", error); }
        layout.Validate(); return layout;
    }

    internal static IReadOnlyList<ClipAudioTrack> Resolve(string path, IMFSourceReader reader)
    {
        var layout = Read(path);
        var actual = new List<int>();
        for (var stream = 0; stream < 64; stream++)
        {
            IMFMediaType type;
            try { type = reader.GetNativeMediaType((SourceReaderIndex)stream, 0); }
            catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36B3)) { break; }
            using (type) if (type.GetGUID(MediaTypeAttributeKeys.MajorType) == MediaTypeGuids.Audio) actual.Add(stream);
        }
        if (actual.Count > 16 + 1) throw new NotSupportedException("The clip has too many audio tracks.");
        if (layout is not null)
        {
            if (!actual.Contains(layout.MixStream) || layout.Tracks.Any(t => !actual.Contains(t.Stream)))
                throw new InvalidDataException("Source-audio metadata does not match the MP4 streams.");
            return layout.Tracks;
        }
        return actual.Select((stream, index) => new ClipAudioTrack(stream,
            actual.Count == 1 ? "Mixed audio" : $"Audio track {index + 1}", index == 0 ? 1 : 0)).ToArray();
    }

    internal static void AppendFromSink(string path, int mix, IReadOnlyList<ClipAudioTrack> sources, double master = 1, AudioProcessing? processing = null)
    {
        // Windows' MP4 sink enumerates tracks in reverse creation order. Record
        // source-reader indices, not sink-writer indices, and verify the contract
        // before publishing a file with potentially mislabeled audio.
        var count = sources.Count + 2; // One video, one compatibility mix.
        var layout = new ClipAudioLayout(1, count - mix - 1,
            sources.Select(track => track with { Stream = count - track.Stream - 1 }).ToArray(), master, processing);
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null))
        {
            if (layout.MixStream != 0) throw new NotSupportedException("The MP4 sink did not expose the compatibility mix first.");
            foreach (var stream in layout.Tracks.Select(track => track.Stream).Append(layout.MixStream))
            {
                using var type = reader.GetNativeMediaType((SourceReaderIndex)stream, 0);
                if (type.GetGUID(MediaTypeAttributeKeys.MajorType) != MediaTypeGuids.Audio)
                    throw new NotSupportedException("The MP4 sink changed its source-audio stream ordering.");
            }
            using var video = reader.GetNativeMediaType((SourceReaderIndex)(count - 1), 0);
            if (video.GetGUID(MediaTypeAttributeKeys.MajorType) != MediaTypeGuids.Video)
                throw new NotSupportedException("The MP4 sink changed its video stream ordering.");
        }
        layout.Append(path);
    }
}
