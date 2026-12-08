using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class CompressionChecks
{
    public static void Budget()
    {
        var bitrate = Mp4Transcoder.VideoBitrate(10_000_000, TimeSpan.FromSeconds(30), true);
        if (bitrate < 64_000 || (bitrate + 96_000) * 30.0 / 8 > 9_400_000)
            throw new InvalidDataException("Compression did not reserve budget for audio and MP4 overhead.");
        foreach (var (size, seconds) in new[] { (0L, 30.0), (500_000_001L, 30.0), (1_000_000L, 0.0), (1_000_000L, 300.0) })
        {
            try { Mp4Transcoder.VideoBitrate(size, TimeSpan.FromSeconds(seconds), true); }
            catch (Exception error) when (error is ArgumentException or InvalidDataException) { continue; }
            throw new InvalidDataException("Compression accepted an invalid or impossible size budget.");
        }
        if (ShareUploadLimit.DiscordFreeBytes != 20_000_000 || ShareUploadLimit.TargetBytes(20_000_000) != 19_500_000 ||
            ShareUploadLimit.TargetBytes(1_000_000) != 1_000_000 || ShareUploadLimit.TargetBytes(500_000_000) > 500_000_000)
            throw new InvalidDataException("Discord's advertised cap or the actual upload headroom changed.");
        var smaller = Mp4Transcoder.VideoBitrate(19_500_000, TimeSpan.FromSeconds(30), true, CompressionQuality.Smaller);
        if (smaller >= Mp4Transcoder.VideoBitrate(19_500_000, TimeSpan.FromSeconds(30), true) ||
            CompressionQuality.Smaller.Profile().Height != 480 || CompressionQuality.Balanced.Profile().Height != 720 ||
            CompressionQuality.HigherDetail.Profile().Height != 1080)
            throw new InvalidDataException("Compression choices do not have distinct size/detail limits.");
        var fps30Rate = Mp4Transcoder.VideoBitrate(19_500_000, TimeSpan.FromSeconds(60), true, CompressionQuality.HigherDetail, maximumFrameRate: 30);
        var fps60Rate = Mp4Transcoder.VideoBitrate(19_500_000, TimeSpan.FromSeconds(60), true, CompressionQuality.HigherDetail, maximumFrameRate: 60);
        if (fps30Rate != fps60Rate)
            throw new InvalidDataException($"30 FPS share should use full size budget ({fps30Rate} vs {fps60Rate}).");
        foreach(var seconds in new[]{1d,30d,120d})
        {
            var rates=Enum.GetValues<CompressionQuality>().Select(q=>Mp4Transcoder.VideoBitrate(19_500_000,TimeSpan.FromSeconds(seconds),true,q)).ToArray();
            if(!(rates[0]<rates[1] && rates[1]<rates[2])) throw new InvalidDataException("Size/detail presets share a bitrate at "+seconds+" seconds.");
        }
        try { ((CompressionQuality)99).Profile(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidDataException("Invalid compression quality was accepted.");
    }
}
