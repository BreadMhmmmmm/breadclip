using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

internal static class QualityDisplayChecks
{
    internal static void Run()
    {
        Display hd = new(1, "1080p", 1920, 1080);
        Display qhd = new(2, "1440p", 2560, 1440);
        Display portrait = new(3, "Portrait 4K", 2160, 3840);
        Display narrow = new(4, "Small", 1024, 768);

        Check([hd], RecordingQuality.Compact, RecordingQuality.Balanced, RecordingQuality.High);
        Check([qhd], RecordingQuality.Compact, RecordingQuality.Balanced, RecordingQuality.High, RecordingQuality.Qhd);
        Check([hd, qhd], RecordingQuality.Compact, RecordingQuality.Balanced, RecordingQuality.High);
        Check([portrait], Enum.GetValues<RecordingQuality>());
        Check([narrow], RecordingQuality.Compact);
        Check([], Enum.GetValues<RecordingQuality>());
    }

    private static void Check(Display[] displays, params RecordingQuality[] expected)
    {
        if (!RecordingQualities.ForDisplays(displays).SequenceEqual(expected))
            throw new InvalidDataException("Incorrect quality choices for " + string.Join(", ", displays.Select(display => display.Name)));
    }
}
