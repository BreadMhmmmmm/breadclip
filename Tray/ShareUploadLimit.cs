namespace InstantReplay.Tray;

internal static class ShareUploadLimit
{
    // Discord File Attachments FAQ, checked 30 October 2026. No network check is
    // performed by the app. Custom size remains available for account variations.
    internal const long DiscordFreeBytes = 20_000_000;
    internal const string Source = "https://support.discord.com/hc/en-us/articles/25444343291031-File-Attachments-FAQ";
    internal static long TargetBytes(long maximum)
    {
        if (maximum is < 1_000_000 or > 500_000_000) throw new ArgumentOutOfRangeException(nameof(maximum));
        return Math.Max(1_000_000, maximum * 975 / 1000);
    }
}
