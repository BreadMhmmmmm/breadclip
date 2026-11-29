namespace InstantReplay.Poc.Encoding;

internal enum CompressionQuality { Smaller, Balanced, HigherDetail, Ultra, Uhd }

internal static class CompressionQualities
{
    internal static (int Width, int Height, double Budget, uint MaximumBitrate) Profile(this CompressionQuality quality) => quality switch
    {
        CompressionQuality.Smaller => (854, 480, .65, 2_500_000),
        CompressionQuality.Balanced => (1280, 720, .80, 5_000_000),
        CompressionQuality.HigherDetail => (1920, 1080, .94, 8_000_000),
        CompressionQuality.Ultra => (2560, 1440, .94, 16_000_000),
        CompressionQuality.Uhd => (3840, 2160, .94, 50_000_000),
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
}
