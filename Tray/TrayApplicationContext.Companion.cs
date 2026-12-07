namespace InstantReplay.Tray;

internal sealed partial class TrayApplicationContext
{
    internal DesktopCompanionPreferences CompanionPreferences { get; private set; } = new();
    internal event Action? CompanionPreferencesChanged;
    private DesktopCompanion? _companion;
    private bool _companionUnavailable;

    internal void SetCompanionPreferences(DesktopCompanionPreferences preferences)
    {
        preferences.Save(AppDirectory);
        CompanionPreferences = preferences;
        _companionUnavailable = false;
        UpdateCompanion();
        CompanionPreferencesChanged?.Invoke();
    }

    private void UpdateCompanion()
    {
        if (_exiting || !CompanionPreferences.Enabled)
        {
            if (_companion is not null)
            {
                _gameTracker.ForegroundSampled -= UpdateCompanion;
                AppearanceChanged -= UpdateCompanion;
            }
            _companion?.Dispose();
            _companion = null;
            return;
        }
        if (_companionUnavailable || _initializing) return;
        try
        {
            if (_companion is null)
            {
                _companion = new DesktopCompanion(this);
                _gameTracker.ForegroundSampled += UpdateCompanion;
                AppearanceChanged += UpdateCompanion;
            }
            _companion.Refresh(CompanionPreferences, IsRecording, _displays.Enabled, _save.Enabled,
                GamingModeActive && !UiFrameClock.Foreground,
                CompanionPreferences.HideFullscreen && _gameTracker.CurrentTarget is { WindowHandle: var game }
                    && DesktopCompanion.IsForegroundFullscreen(game));
            _companion.EnsureTopMost();
        }
        catch (Exception error)
        {
            _gameTracker.ForegroundSampled -= UpdateCompanion;
            AppearanceChanged -= UpdateCompanion;
            _companionUnavailable = true;
            _companion?.Dispose();
            _companion = null;
            _log.Error("desktop_companion_unavailable", error);
        }
    }

    private void CompanionReaction(int row)
    {
        try { _companion?.React(row); }
        catch (Exception error) { _log.Error("desktop_companion_reaction_failed", error); }
    }

    private void CompanionBeginSaving()
    {
        try { _companion?.BeginSaving(); }
        catch (Exception error) { _log.Error("desktop_companion_save_animation_failed", error); }
    }

    private void CompanionSaved()
    {
        try { _companion?.PlaySavedReaction(); }
        catch (Exception error) { _log.Error("desktop_companion_save_animation_failed", error); }
    }

    internal void OpenRecentClip() => ShowWindow(openRecentClip: true);
}
