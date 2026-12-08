namespace InstantReplay.Poc.Encoding;

internal enum CompressionQuality { Smaller, Balanced, HigherDetail, Ultra, Uhd }

internal static class CompressionQualities
{
    internal static (int Width, int Height, double Budget, uint MaximumBitrate) Profile(this CompressionQuality quality) => quality switch
    {
        CompressionQuality.Smaller => (854, 480, .65, 3_500_000),
        CompressionQuality.Balanced => (1280, 720, .82, 8_000_000),
        CompressionQuality.HigherDetail => (1920, 1080, .95, 16_000_000),
        CompressionQuality.Ultra => (2560, 1440, .95, 28_000_000),
        CompressionQuality.Uhd => (3840, 2160, .95, 50_000_000),
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
}
