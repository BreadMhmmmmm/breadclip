using System.Security.Cryptography;
using System.Text;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

// Optional, bounded disk cache. Each entry is tied to the path, size and write
// time; cache failures/corruption fall back to decoding the actual clip.
internal sealed class ClipThumbnailCache
{
    private const int Magic = 0x42435433;
    private const int MaximumWidth = 1280;
    private const int MaximumHeight = 1280;
    private readonly string _directory;
    private int _writes;
    internal ClipThumbnailCache(string? directory = null) => _directory = Path.GetFullPath(directory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstantReplay", "Thumbnails"));

    private string Entry(SavedClip clip) => Path.Combine(_directory, Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{clip.Path.ToUpperInvariant()}|{clip.Bytes}|{clip.SavedAt.Ticks}"))) + ".bcthumb");
    private static bool Matches(SavedClip clip)
    {
        var file = new FileInfo(clip.Path);
        return file.Exists && file.Length == clip.Bytes && file.LastWriteTime == clip.SavedAt;
    }
    internal ClipThumbnail Load(SavedClip clip, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Matches(clip))
        {
            var cached = Read(Entry(clip));
            if (cached is not null) return cached;
        }
        var decoded = ClipMediaAnalysis.Thumbnail(clip.Path, token, maximumWidth: MaximumWidth, maximumHeight: MaximumHeight);
        token.ThrowIfCancellationRequested();
        if (Matches(clip)) Write(Entry(clip), decoded);
        return decoded;
    }
    private static ClipThumbnail? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaximumWidth * MaximumHeight * 4 + 40 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            using var file = File.OpenRead(path); using var reader = new BinaryReader(file);
            if (reader.ReadInt32() != Magic) return null;
            var sourceWidth = reader.ReadInt32(); var sourceHeight = reader.ReadInt32();
            var ticks = reader.ReadInt64(); var rate = reader.ReadDouble();
            var width = reader.ReadInt32(); var height = reader.ReadInt32(); var count = reader.ReadInt32();
            if (sourceWidth is <= 0 or > 32768 || sourceHeight is <= 0 or > 32768 || ticks <= 0 ||
                !double.IsFinite(rate) || rate is < 0 or > 1000 || width is < 2 or > MaximumWidth || height is < 2 or > MaximumHeight || count != width * height * 4) return null;
            var pixels = reader.ReadBytes(count);
            if (pixels.Length != count || file.Position != file.Length) return null;
            return new ClipThumbnail(new ClipMetadata(TimeSpan.FromTicks(ticks), sourceWidth, sourceHeight, rate), width, height, pixels);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    private void Write(string path, ClipThumbnail image)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_directory);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(file))
            {
                writer.Write(Magic); writer.Write(image.Metadata.Width); writer.Write(image.Metadata.Height);
                writer.Write(image.Metadata.Duration.Ticks); writer.Write(image.Metadata.FrameRate);
                writer.Write(image.Width); writer.Write(image.Height); writer.Write(image.Bgra.Length); writer.Write(image.Bgra);
            }
            File.Move(temporary, path, overwrite: true);
            if (Interlocked.Increment(ref _writes) % 32 == 0)
            {
                long retainedBytes=0;var retainedCount=0;
                foreach (var entry in new DirectoryInfo(_directory).EnumerateFiles("*.bcthumb")
                    .Where(item => item.Name.Length == 72 && item.Name[..64].All(Uri.IsHexDigit) && (item.Attributes & FileAttributes.ReparsePoint) == 0)
                    .OrderByDescending(item => item.LastWriteTimeUtc))
                {
                    retainedBytes+=entry.Length;retainedCount++;
                    if(retainedCount<=512&&retainedBytes<=512L*1024*1024)continue;
                    try { File.Delete(entry.FullName); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        finally { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
    internal void Remove(SavedClip clip)
    { try { File.Delete(Entry(clip)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
