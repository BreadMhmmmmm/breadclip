using InstantReplay.Poc.Platform;

namespace InstantReplay.Poc.Encoding;

internal enum RecordingQuality { Compact, Balanced, High, Qhd, Uhd }

internal static class RecordingQualities
{
    internal static RecordingQuality[] ForDisplays(IReadOnlyList<Display> displays)
    {
        var choices = Enum.GetValues<RecordingQuality>().Where(preset =>
        {
            var profile = preset.Profile();
            return displays.All(display => Math.Max(display.Width, display.Height) >= profile.Width &&
                Math.Min(display.Width, display.Height) >= profile.Height);
        }).ToArray();
        // Keep the lowest capture profile available even on displays below 720p.
        return choices.Length == 0 ? [RecordingQuality.Compact] : choices;
    }

    internal static int MaximumFrameRate(this RecordingQuality quality)
    { _ = quality.Profile(); return quality switch { RecordingQuality.Uhd => 60, RecordingQuality.Qhd => 144, _ => VideoFrameRate.Maximum }; }
    internal static int ValidateFrameRate(this RecordingQuality quality, int frameRate)
    {
        VideoFrameRate.Validate(frameRate);
        if (frameRate > quality.MaximumFrameRate()) throw new ArgumentOutOfRangeException(nameof(frameRate), $"{quality.Profile().Height}p H.264 supports up to {quality.MaximumFrameRate()} FPS. Choose that rate or lower.");
        return frameRate;
    }
    internal static (int Width, int Height, uint Bitrate) Profile(this RecordingQuality quality) => quality switch
    {
        RecordingQuality.Compact => (1280, 720, 4_000_000),
        RecordingQuality.Balanced => (1920, 1080, 8_000_000),
        RecordingQuality.High => (1920, 1080, 20_000_000),
        RecordingQuality.Qhd => (2560, 1440, 28_000_000),
        RecordingQuality.Uhd => (3840, 2160, 50_000_000),
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
    internal static uint BitrateFor(this RecordingQuality quality,int frameRate)
    { quality.ValidateFrameRate(frameRate);return (uint)Math.Round(quality.Profile().Bitrate*(frameRate/60d)); }
    internal static string Label(this RecordingQuality quality) => quality switch
    {
        RecordingQuality.Compact => "Compact · 720p",
        RecordingQuality.Balanced => "Balanced · 1080p / 8 Mb/s",
        RecordingQuality.High => "Balanced Plus · 1080p / 20 Mb/s",
        RecordingQuality.Qhd => "High · 1440p",
        RecordingQuality.Uhd => "Max Quality · 4K",
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
}
