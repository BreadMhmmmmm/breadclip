namespace InstantReplay.Poc;

internal static class VideoFrameRate
{
    public const int Default = 30;
    public const int Maximum = 240;
    public static IReadOnlyList<int> Presets { get; } = Array.AsReadOnly(new[] { 30, 60, 120, 144, 240 });
    public static int ValidatePreset(int value) => Presets.Contains(value) ? value :
        throw new ArgumentOutOfRangeException(nameof(value), "Choose 30, 60, 120, 144 or 240 FPS.");

    public static int Validate(int value)
    {
        if (value is < 1 or > Maximum)
            throw new ArgumentOutOfRangeException(nameof(value), value, $"Recording frame rate must be between 1 and {Maximum} FPS.");
        return value;
    }
}
