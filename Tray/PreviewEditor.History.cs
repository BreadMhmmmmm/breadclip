using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private sealed record EditState(decimal Start, decimal End, VideoCrop Crop, int Aspect, decimal Volume,
        Dictionary<int, double> Gains, ZoomSection[] Zoom, SpeedSection[] Speed, FilterSection[] Filters, AudioProcessing Processing,
        IReadOnlyList<CaptionCue> Captions, bool CaptionsOn, bool Speakers, SharingPreset Sharing,SoundEffectClip[] Sounds,double CaptionPlace,TextSection[] Texts,BlurSection[] Blurs);
    private readonly List<EditState> _history = [];
    private int _historyAt;
    private bool _applyingHistory, _historyReady;
    private readonly System.Windows.Forms.Timer _historyTimer = new() { Interval = 180 };
    private readonly RoundedButton _undo = new("Undo · Ctrl+Z") { Name = "UndoEdit", Borderless = true },
        _redo = new("Redo · Ctrl+Y") { Name = "RedoEdit", Borderless = true };
    private EditState CaptureEdit() => new(_start.Value, _end.Value, _preview.Crop, _cropAspect.SelectedIndex,
        _clipVolume.Value, new(Timeline.TrackGains), _zoomRegions, _speedSections, _filters, AudioOptions, _captionCues, _captionsOn.Checked, _speakerLabels.Checked,ShareOptions,_soundEffects,_captionPlace,_texts,_blurs);
    private static bool SameEdit(EditState a, EditState b) => a.Start == b.Start && a.End == b.End && a.Crop == b.Crop && a.Aspect == b.Aspect && a.Volume == b.Volume &&
        a.Texts.SequenceEqual(b.Texts)&&a.Blurs.SequenceEqual(b.Blurs)&&a.CaptionPlace==b.CaptionPlace&&a.Sounds.SequenceEqual(b.Sounds)&&a.Sharing==b.Sharing && a.Processing == b.Processing && a.CaptionsOn == b.CaptionsOn && a.Speakers == b.Speakers && a.Zoom.SequenceEqual(b.Zoom) && a.Speed.SequenceEqual(b.Speed) && a.Filters.SequenceEqual(b.Filters) &&
        a.Gains.Count == b.Gains.Count && a.Gains.All(g => b.Gains.TryGetValue(g.Key, out var v) && v == g.Value) && a.Captions.SequenceEqual(b.Captions);
    private void BuildHistory()
    {
        _undo.WithIcon("\uE7A7", true); _redo.WithIcon("\uE7A6", true);
        foreach (var button in new[] { _undo, _redo }) { button.AutoSize = false; button.MinimumSize = Size.Empty; button.Margin=Padding.Empty; button.Size = new(28, 28); }
        _undo.Click += (_, _) => NavigateHistory(-1); _redo.Click += (_, _) => NavigateHistory(1);
        _historyTimer.Tick += (_, _) => FlushHistory();
        foreach (var field in new[] { _start, _end, _clipVolume }.Concat(_crop)) field.ValueChanged += (_, _) => RecordEdit();
        _preview.CropChanged += _ => RecordEdit(); Timeline.TrackGainChanged += (_, _) => RecordEdit();
        _cropAspect.SelectedIndexChanged += (_, _) => RecordEdit();
        _captionsOn.CheckedChanged += (_, _) => RecordEdit(); _speakerLabels.CheckedChanged += (_, _) => RecordEdit();
        BusyChanged += SyncHistory; _preview.MediaReleased += ResetHistory;
        _historyReady = true; ResetHistory();
    }
    private void RecordEdit()
    {
        // One gesture is one step to undo, however long it takes.
        if(_preview.CropDragging||_gesture)return;
        RefreshShareSummary();
        if (!_historyReady || _syncing || _syncingCaptions || _applyingHistory || _preview.LoadedPath is null) return;
        _historyTimer.Stop(); _historyTimer.Start();
    }
    private void ResetHistory()
    {
        _historyTimer.Stop(); _history.Clear(); _history.Add(CaptureEdit()); _historyAt = 0; SyncHistory();
    }
    private void FlushHistory()
    {
        if(_gesture)return;
        _historyTimer.Stop(); if (!_historyReady || _applyingHistory || _preview.LoadedPath is null) return;
        var next = CaptureEdit(); if (_history.Count > 0 && SameEdit(_history[_historyAt], next)) return;
        if (_historyAt + 1 < _history.Count) _history.RemoveRange(_historyAt + 1, _history.Count - _historyAt - 1);
        _history.Add(next); if (_history.Count > 100) _history.RemoveAt(0); _historyAt = _history.Count - 1; SyncHistory();
    }
    private void SyncHistory() { _undo.Enabled = !Busy && _historyAt > 0; _redo.Enabled = !Busy && _historyAt + 1 < _history.Count; ChangesStateChanged?.Invoke(); }
    private void NavigateHistory(int direction)
    {
        if (Busy) return; FlushHistory(); var at = _historyAt + direction; if (at < 0 || at >= _history.Count) return;
        var state = _history[at]; _applyingHistory = _syncing = _syncingCaptions = true; _preview.Pause();
        try
        {
            _start.Value = state.Start; _end.Value = state.End; _clipVolume.Value = state.Volume;
            _cropAspect.SelectedIndex = state.Aspect; _preview.SetCrop(state.Crop); _drawCrop.Checked = false;
            _zoomRegions = state.Zoom; _speedSections = state.Speed; _filters=state.Filters;_texts=state.Texts;_blurs=state.Blurs;ShowOverlays();
            _duckAudio.Checked = state.Processing.DuckGame; _duckLevel.Value = (decimal)state.Processing.DuckLevel * 100; _limitAudio.Checked = state.Processing.Limiter;
            foreach (var track in _waveforms?.Tracks ?? []) Timeline.SetTrackGain(track.Stream, state.Gains.GetValueOrDefault(track.Stream, track.DefaultGain));
            _preview.SetEditVolume((double)state.Volume / 100); Timeline.Gain = (double)state.Volume / 100;
            _captionCues = state.Captions; _captionsOn.Checked = state.CaptionsOn; _speakerLabels.Checked = state.Speakers; _captionPlace = state.CaptionPlace;
            SetSounds(state.Sounds);UpdateShareOptions(state.Sharing);
            _historyAt = at;
        }
        finally { _applyingHistory = _syncing = _syncingCaptions = false; }
        SyncMotionLists(); ApplyCreatorPreview(); SyncMagnifier(); UpdateTrim(); SyncTrackTools(); UpdateCaptionPreview(); SyncCaptionControls(); SyncHistory(); SyncOnVideo();
        RefreshShareSummary();
    }
}
