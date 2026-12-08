using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal sealed record AudioExportResult(string Path, long Bytes, int Bitrate);

internal static class AudioClipExporter
{
    internal static Task<AudioExportResult> ExportAsync(string source, string destination, VideoEdit edit,
        int? sourceStream, int bitrate, JsonLog log, IProgress<int>? progress, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        if (bitrate is not (96000 or 128000 or 192000)) throw new ArgumentOutOfRangeException(nameof(bitrate));
        source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(destination).Equals(".m4a", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a new M4A file; the original clip is kept.");
        if ((File.GetAttributes(source) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new ArgumentException("Choose a regular saved clip.");
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("The destination already exists.");
        var temporary = destination + $".{Guid.NewGuid():N}.partial.mp4";
        try
        {
            using (var runtime = new MediaFoundationRuntime())
            using (var audio = new EditedClipAudio(source))
            {
                if (audio.Tracks.Count == 0) throw new InvalidDataException("This clip contains no audio.");
                if (edit.Start < TimeSpan.Zero || edit.End > audio.Duration + TimeSpan.FromMilliseconds(1) || edit.End - edit.Start < TimeSpan.FromMilliseconds(100))
                    throw new ArgumentException("Choose at least 0.1 seconds within the clip.");
                if (sourceStream is { } stream && !audio.Tracks.Any(track => track.Stream == stream))
                    throw new ArgumentException("This clip does not contain that audio source.");
                audio.MasterGain = edit.Volume;
                audio.Processing = edit.Processing ?? audio.Processing; audio.Speeds = edit.Speeds ?? [];
                foreach (var track in audio.Tracks)
                    audio.SetGain(track.Stream, sourceStream is { } selected && selected != track.Stream ? 0 :
                        edit.TrackGains?.GetValueOrDefault(track.Stream, track.Gain) ?? track.Gain);
                audio.Seek(edit.Start, edit.End > audio.Duration ? audio.Duration : edit.End);
                using var writer = MediaFactory.MFCreateSinkWriterFromURL(temporary, null, null);
                using var pcm = Mp4Remuxer.CreatePcmType(new AudioPcmFormat(48000, 2));
                using var aac = Mp4Remuxer.CreateAacType(new AudioPcmFormat(48000, 2), (uint)bitrate);
                var output = writer.AddStream(aac); writer.SetInputMediaType(output, pcm, null); writer.BeginWriting();
                var percent = -1;
                while (audio.ReadPacket(token: token) is { } packet)
                {
                    using var sample = Mp4Transcoder.PcmSample(packet.Mixed, packet.Time, packet.Duration);
                    writer.WriteSample(output, sample);
                    var next = Math.Clamp((int)((audio.Position - edit.Start).TotalSeconds / (edit.End - edit.Start).TotalSeconds * 99), 0, 99);
                    if (next != percent) { percent = next; progress?.Report(next); }
                }
                token.ThrowIfCancellationRequested(); writer.Finalize();
            }
            token.ThrowIfCancellationRequested();
            var bytes = new FileInfo(temporary).Length; File.Move(temporary, destination);
            log.Info("voice_exported", new { destination, bytes, bitrate, sourceStream, edit.Start, edit.End });
            progress?.Report(100); return new AudioExportResult(destination, bytes, bitrate);
        }
        catch (Exception error)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception cleanup) { throw new AggregateException("Audio export failed and its partial file could not be removed.", error, cleanup); }
            throw;
        }
    }, token);
}
