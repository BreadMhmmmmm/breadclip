using System.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed partial class TrayApplicationContext
{
    internal CreatorSettings Creator { get; private set; } = new();
    private readonly ForegroundGameTracker _gameTracker = new();
    private readonly GamingMode _gamingMode = new();
    private bool _gamingUiPaused;
    internal bool GamingModeActive => _gamingMode.Active;
    internal bool GamingUiPaused => _gamingUiPaused;
    internal void RefreshGamingFocus() => UpdateGamingMode();
    internal string DetectedGame=>_gameTracker.DisplayTarget?.Title ?? "";
    internal GameTarget? DetectedGameTarget=>_gameTracker.DisplayTarget;
    private void UpdateGameMetrics()
    {
        if (!_gamingUiPaused) _window?.UpdateDetectedGame();
    }
    private readonly Dictionary<Guid, List<ClipMarker>> _markers = [];
    internal bool MarkerShortcutAvailable => _hotkeys?.MarkerRegistered == true;
    internal void SetCreatorSettings(CreatorSettings value)
    {
        var changed = Creator.GamingMode != value.GamingMode || !Equals(Creator.GamingExclusions, value.GamingExclusions);
        value.Save(Path.GetDirectoryName(_preferencesPath)!);
        Creator = value;
        if (changed) UpdateGamingMode(resetGrace: true);
    }

    private void UpdateGamingMode(bool resetGrace = false)
    {
        var preference = Creator.GamingMode;
        if (_exiting || preference == GamingModePreference.Off && !_gamingMode.Active) return;
        var now = Stopwatch.GetElapsedTime(0);
        var wasActive = _gamingMode.Active;
        if (resetGrace) _gamingMode.Update(GamingModePreference.Off, false, now);
        _gamingMode.Update(preference, preference == GamingModePreference.Auto &&
            GamingMode.IsEligible(_gameTracker.CurrentTarget, Creator.GamingExclusions), now);
        var paused = _gamingMode.Active && !UiFrameClock.Foreground;
        if (wasActive != _gamingMode.Active)
            _log.Info("gaming_mode_changed", new { active = _gamingMode.Active, preference = preference.ToString(), recording = IsRecording });
        if (_gamingUiPaused != paused || wasActive != _gamingMode.Active || resetGrace)
        {
            _gamingUiPaused = paused;
            _window?.ApplyGamingMode();
        }
    }
    internal async Task<bool> ChangeMarkerShortcutAsync(ReplayShortcut binding)
    {
        if (_hotkeys is null || _exiting || !await _hotkeys.ChangeMarkerAsync(binding)) return false;
        try { SetCreatorSettings(Creator with { Marker = binding }); return true; }
        catch { await _hotkeys.ChangeMarkerAsync(Creator.MarkerBinding); throw; }
    }
    internal void MarkHighlight(long? pressedAt = null)
    {
        var sessions = RecordingSessions; if (sessions.Count == 0 || _exiting) return;
        var active = sessions.Select(s => s.SessionId).ToHashSet(); foreach (var key in _markers.Keys.Where(key => !active.Contains(key)).ToArray()) _markers.Remove(key);
        var elapsed = pressedAt is { } timestamp ? Stopwatch.GetElapsedTime(timestamp).TotalSeconds : 0;
        foreach (var session in sessions)
        {
            if (!_markers.TryGetValue(session.SessionId, out var values)) _markers[session.SessionId] = values = [];
            var seconds = Math.Max(0, session.CurrentTimestamp.TotalSeconds - elapsed);
            values.RemoveAll(mark => mark.Seconds < seconds - ReplaySeconds - 6);
            if (values.Count == 2048) values.RemoveAt(0);
            values.Add(new(seconds));
        }
        if (Appearance.SaveNotice) Notify("Highlight marked", $"Save a clip to keep this marker. {Creator.MarkerBinding.Name} marks another.", ToolTipIcon.Info);
    }
    private void SaveClipNotes(IReadOnlyList<InstantReplay.Poc.RollingSession> sessions, IReadOnlyList<InstantReplay.Poc.SavedReplay> saves,IReadOnlyList<ReplayActivity> activity)
    {
        for (var index = 0; index < Math.Min(sessions.Count, saves.Count); index++)
        {
            var save = saves[index]; var markers = _markers.GetValueOrDefault(sessions[index].SessionId) ?? [];
            var offset = save.Result.SourceStart.TotalSeconds;
            var length=save.Result.Duration.TotalSeconds;
            var title=sessions[index].GameWindow!=0 && _focusedGame is {} game?game.Title:activity[index].Label(offset,length);
            var executable=sessions[index].GameWindow!=0?_focusedGame?.ExecutablePath:activity[index].ExecutableFor(title,offset,length);
            try { new ClipNotes(title, markers.Where(m => m.Seconds >= offset && m.Seconds < offset + save.Result.Duration.TotalSeconds).Select(m => m with { Seconds = m.Seconds - offset }).ToArray(), Executable:executable).Write(save.Path); }
            catch (Exception error) { _log.Error("clip_notes_save_failed", error); } // The completed video remains usable.
        }
    }
    internal async Task<VideoExportResult> CreateReelAsync(IReadOnlyList<ReelPart> parts, IProgress<int>? progress, CancellationToken token)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        var library = new ClipLibrary(_clipsDirectory);
        var owned = parts.Select(p => p with { Path = library.ValidatePath(p.Path) }).ToArray();
        var destination = Path.Combine(_clipsDirectory, $"Reel-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        var result = await HighlightReel.ExportAsync(owned, destination, _log, progress, token);
        try
        {
            var markers = new List<ClipMarker>(); double offset = 0;
            var tags = owned.Select(p => ClipNotes.Read(p.Path).Game).Distinct().ToArray();
            foreach (var part in owned)
            {
                markers.AddRange((ClipNotes.Read(part.Path).Markers ?? []).Where(m => m.Seconds >= part.Start.TotalSeconds && m.Seconds < part.End.TotalSeconds)
                    .Select(m => m with { Seconds = m.Seconds - part.Start.TotalSeconds + offset }));
                offset += HighlightReel.Frames(part) / (double)HighlightReel.Fps;
            }
            new ClipNotes(tags.Length == 1 ? tags[0] : "Highlight reel", markers.Take(2048).ToArray()).Write(result.Path);
        }
        catch (Exception error) { _log.Error("reel_notes_failed", error); }
        return result;
    }
    internal void CopyClipNotes(string source, string output, VideoEdit? edit = null)
    {
        var notes = ClipNotes.Read(source);
        var markers = edit is null ? notes.Markers : notes.Markers?.Where(m => m.Seconds >= edit.Start.TotalSeconds && m.Seconds <= edit.End.TotalSeconds).Select(m => m with { Seconds = edit.OutputAt(m.Seconds) }).ToArray();
        try { (notes with { Markers = markers }).Write(output); }
        catch (Exception error) { _log.Error("clip_notes_copy_failed", error); }
    }
}
