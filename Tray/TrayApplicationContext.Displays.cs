using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed partial class TrayApplicationContext
{
    private readonly List<RollingSession> _additionalSessions = [];
    private readonly List<RecordingEdgeTab> _additionalIndicators = [];
    private string[] _displayNames = [];
    internal int ReplaySeconds { get; private set; } = 60;
    internal IReadOnlyList<RollingSession> RecordingSessions => _session is null ? [] : new[] { _session }.Concat(_additionalSessions).ToArray();
    internal IReadOnlyList<Display> SelectedDisplays
    {
        get
        {
            var available=AvailableDisplays(); var selected=available.Where(display=>_displayNames.Contains(display.Name,StringComparer.OrdinalIgnoreCase)).ToArray();
            return selected.Length>0 ? selected : available.Take(1).ToArray();
        }
    }
    internal IReadOnlyList<SavedReplay> LastSavedReplays { get; private set; } = [];
    private Display[] ResolveTargets(Display primary, IReadOnlyList<Display>? chosen = null)
    {
        var available = AvailableDisplays();
        var names = chosen is not null ? chosen.Select(display => display.Name).ToArray()
            : _displayNames.Contains(primary.Name, StringComparer.OrdinalIgnoreCase) ? new[] { primary.Name }.Concat(_displayNames.Where(name => !string.Equals(name, primary.Name, StringComparison.OrdinalIgnoreCase))).ToArray() : [primary.Name];
        if (names.Length is < 1 or > 16 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length) throw new ArgumentException("Select 1 to 16 distinct screens.");
        return names.Select(name => available.FirstOrDefault(display => string.Equals(display.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new IOException($"Selected screen {name} is unavailable. Choose connected screens before starting recording.")).ToArray();
    }
    internal Task<bool> SelectDisplaysAsync(IReadOnlyList<Display> displays)
    {
        if (displays.Count == 0) throw new ArgumentException("Select at least one screen.");
        return ReconfigureAsync(displays[0], _frameRate, selectedDisplays: displays, confirmReplayReset: ConfirmReplayHistoryReset);
    }
    private readonly System.Windows.Forms.Timer _replayLengthSave = new() { Interval = 240 };

    internal void SetReplaySeconds(int seconds, bool deferSave = false)
    {
        ReplayDuration.Validate(seconds);
        if (_busy || _stopping || _exiting) throw new InvalidOperationException("Finish the current operation before changing duration.");
        _replayLengthSave.Stop();
        if (!deferSave) RecorderPreferences.Save(_preferencesPath, _frameRate, replaySeconds: seconds);
        foreach (var session in RecordingSessions) session.SetRetention(ReplayDuration.Retention(seconds));
        ReplaySeconds = seconds;
        UpdateCompanion();
        if (deferSave) _replayLengthSave.Start();
        else _window?.ReloadSettings();
    }
    private async Task StartAdditionalDisplaysAsync(IEnumerable<Display> displays, int frameRate, bool microphone, AudioMixSettings mix,
        int? discord, RecordingQuality quality, string? input, bool borderless)
    {
        foreach (var display in displays)
        {
            var useIndicator = false;
            RecordingEdgeTab? indicator = null;
            if (borderless)
            {
                indicator = new RecordingEdgeTab(() => _session?.MicrophoneLevel ?? 0,()=>_session?.DiscordLevel??0); _additionalIndicators.Add(indicator); indicator.Configure(Appearance);
                indicator.Unavailable += error =>
                {
                    _log.Error("recording_indicator_unavailable", error);
                    try { foreach (var session in RecordingSessions) session.RequireCaptureBorder(); }
                    catch (Exception restore) { _log.Error("capture_border_restore_failed", restore); }
                    indicator.EndRecording();
                };
                useIndicator = indicator.Prepare(display);
            }
            var recording = await RollingSession.StartAsync(display, _clipsDirectory, _log, frameRate: frameRate,
                captureMicrophone: microphone, audioMix: mix, discordProcessId: discord, quality: quality, microphoneDeviceId: input, borderlessCapture: useIndicator, resumeCapture: true);
            _additionalSessions.Add(recording); recording.SetRetention(ReplayDuration.Retention(ReplaySeconds));
            if (useIndicator) indicator!.ConfirmRecording(Shortcut.Name);
        }
    }
    private async Task WatchDisplayAsync(RollingSession session, CancellationToken cancel)
    {
        try
        {
            Exception? interrupted = null;
            var notified = false;
            while (session.DisplayInterruptionChanged is { } changed)
            {
                var interruption = session.DisplayInterruption;
                if (cancel.IsCancellationRequested || _exiting || !RecordingSessions.Contains(session)) return;
                if (interruption is null && interrupted is not null)
                {
                    RestoreIndicator(session);
                    ClearDeviceError(session, interrupted);
                    if (notified) Notify("Screen recording resumed", $"Recording {session.Display.Name} again. Your replay history was kept.", ToolTipIcon.Info);
                    notified = false;
                }
                if (!ReferenceEquals(interruption, interrupted))
                {
                    interrupted = interruption;
                    if (!_busy && !_stopping) _status.Text = RecordingStatus();
                    UpdateMenuState();
                }
                // Most changes settle in a second or two and need no message.
                if (interruption is not null && !notified && await Task.WhenAny(changed, Task.Delay(3000, cancel)) != changed)
                {
                    if (cancel.IsCancellationRequested || _exiting || !RecordingSessions.Contains(session)) return;
                    notified = true;
                    RecordError(interruption);
                    UpdateMenuState();
                    Notify("Screen unavailable", "Your replay history is kept. Recording will continue when the screen returns.", ToolTipIcon.Warning);
                }
                await changed.WaitAsync(cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }
    // The screen may have come back with a new size or position.
    private void RestoreIndicator(RollingSession session)
    {
        if (!_usingEdgeTab) return;
        var index = _additionalSessions.IndexOf(session);
        var indicator = index < 0 ? _edgeTab : index < _additionalIndicators.Count ? _additionalIndicators[index] : null;
        if (indicator is null) return;
        try
        {
            if (indicator.Prepare(session.Display)) { indicator.ConfirmRecording(Shortcut.Name); return; }
        }
        catch (Exception error) { _log.Error("recording_indicator_prepare_failed", error); }
        indicator.EndRecording();
        try { session.RequireCaptureBorder(); }
        catch (Exception error) { _log.Error("capture_border_restore_failed", error); }
    }
    private void EndIndicators()
    {
        _edgeTab?.EndRecording();
        foreach (var indicator in _additionalIndicators) { indicator.EndRecording(); indicator.Dispose(); }
        _additionalIndicators.Clear();
    }
    private async Task<SavedReplay> SaveDisplaysAsync(int seconds)
    {
        // Start every snapshot before awaiting remuxing so all screens cover the same save gesture.
        var sessions = RecordingSessions;
        var activity=sessions.Select(session=>_gameTracker.CaptureActivity(session.Display.Handle,session.CurrentTimestamp)).ToArray();
        var saves = sessions.Select(session => session.SaveAsync(TimeSpan.FromSeconds(seconds), includeDisplayName: sessions.Count > 1)).ToArray();
        try { LastSavedReplays = await Task.WhenAll(saves); }
        catch
        {
            LastSavedReplays = saves.Where(save => save.IsCompletedSuccessfully).Select(save => save.Result).ToArray();
            for (var index = 0; index < saves.Length; index++)
                if (saves[index].IsCompletedSuccessfully) SaveClipNotes([sessions[index]], [saves[index].Result],[activity[index]]);
            if (LastSavedReplays.Count > 0) { _ = _window?.RefreshClipsAsync(); throw new IOException($"Saved {LastSavedReplays.Count} of {saves.Length} screens. Completed clips are in your library; another screen failed to save."); }
            throw;
        }
        SaveClipNotes(sessions, LastSavedReplays,activity);
        return LastSavedReplays[0];
    }
}
