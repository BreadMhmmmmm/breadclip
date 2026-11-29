namespace InstantReplay.Poc;

internal static class ReplayDuration
{
    internal const int DefaultSeconds = 30, MaximumSeconds = 24 * 60 * 60;
    internal static int Validate(int seconds) => seconds is >= 1 and <= MaximumSeconds ? seconds
        : throw new ArgumentOutOfRangeException(nameof(seconds), "Choose a duration from 1 second to 24 hours.");
    internal static TimeSpan Retention(int seconds) => TimeSpan.FromSeconds(Math.Max(300, Validate(seconds)));
    internal static string Label(int seconds) => seconds % 3600 == 0 ? $"{seconds / 3600} h" : seconds % 60 == 0 ? $"{seconds / 60} m" : $"{seconds} s";
    internal static string Clock(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
