namespace InstantReplay.Tray;

internal enum GamingModePreference { Off, Auto, On }

internal sealed class GamingMode
{
    private static readonly TimeSpan FocusGrace = TimeSpan.FromSeconds(3);
    private TimeSpan? _lastGameFocus;
    internal bool Active { get; private set; }

    internal bool Update(GamingModePreference preference, bool gameInFocus, TimeSpan now)
    {
        if (preference != GamingModePreference.Auto) _lastGameFocus = null;
        else if (gameInFocus) _lastGameFocus = now;
        var active = preference == GamingModePreference.On ||
            (preference == GamingModePreference.Auto && _lastGameFocus is { } focus && now - focus < FocusGrace);
        if (Active == active) return false;
        Active = active;
        return true;
    }

    internal static bool IsEligible(GameTarget? target, IReadOnlyList<string>? exclusions)
    {
        if (target is null) return false;
        if (exclusions is not { Count: > 0 }) return true;
        var executable = Path.GetFileNameWithoutExtension(target.ExecutablePath);
        return !exclusions.Any(entry =>
            entry.Equals(executable, StringComparison.OrdinalIgnoreCase) ||
            entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && entry[..^4].Equals(executable, StringComparison.OrdinalIgnoreCase) ||
            entry.Equals(target.Title, StringComparison.OrdinalIgnoreCase));
    }
}
