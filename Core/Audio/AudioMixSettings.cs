namespace InstantReplay.Poc.Audio;

internal sealed record AudioMixSettings(double Gameplay = 1, double Microphone = 1, double Discord = 1)
{
    internal AudioMixSettings Validate()
    {
        ValidateGain(Gameplay); ValidateGain(Microphone); ValidateGain(Discord);
        return this;
    }

    internal const int MaximumPercent = 400;
    internal static double ValidateGain(double gain) => double.IsFinite(gain) && gain is >= 0 and <= 4
        ? gain : throw new ArgumentOutOfRangeException(nameof(gain), "Recording volume must be between 0 and 400%.");
}
