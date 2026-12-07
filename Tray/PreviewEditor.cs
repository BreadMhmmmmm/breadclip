using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

// Inspector and timeline are separate from the video viewport.
internal sealed partial class PreviewEditor : GlassUserControl
{
    private readonly TrayApplicationContext _context;
    private readonly ClipPreview _preview;
    private readonly NumericUpDown _start = Seconds("Trim start in seconds");
    private readonly NumericUpDown _end = Seconds("Trim end in seconds");
    private readonly NumericUpDown _clipVolume = Percent("Edited clip audio volume");
    private readonly ModernSlider _masterVolume = new() { Name = "EditedMasterVolume", Minimum = 0, Maximum = InstantReplay.Poc.Audio.AudioMixSettings.MaximumPercent, Value = 100, SmallChange = 5, LargeChange = 10, Width = 152, AccessibleName = "Edited clip master volume" };
    private readonly NumericUpDown[] _crop = [Percent("Crop left percent"), Percent("Crop top percent"), Percent("Crop right percent"), Percent("Crop bottom percent")];
    private readonly RoundedButton _export = new RoundedButton("Export editable copy").WithIcon("\uE74E");
    private readonly RoundedButton _cancel = new RoundedButton("Cancel export") { Visible = false }.WithIcon("\uE711", true);
    private readonly RoundedButton _voice = new RoundedButton("Export voice") { Enabled = false, Dock = DockStyle.Fill, AutoSize = false }.WithIcon("\uE1D6");
    private AudioExportDialog? _audioDialog;
    private readonly CheckBox _drawCrop = new ModernCheckBox() { Text = "Crop video", AutoSize = true };
    private readonly ModernComboBox _magnify = new() { Name = "VideoMagnification", AccessibleName = "Video magnification for preview and export",
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, FormattingEnabled = true, Enabled = false };
    private readonly RoundedButton _fitVideo = new RoundedButton("Fit") { AccessibleName = "Fit full video" }.WithIcon("\uE740");
    private bool _syncingMagnify;
    private double _magnifyLimit = -1;
    private readonly Label _status = Copy("");
    private readonly Label _audioInfo = Copy("Open a clip to inspect its audio.");
    private readonly FlowLayoutPanel _tools = Column();
    private readonly TableLayoutPanel _actions = new GlassLayout() { Name = "EditorActions", Dock = DockStyle.Top, Height = 84, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
    private readonly FlowLayoutPanel _fileActions = Row();
    private CancellationTokenSource? _cancellation;
    private Task _operation = Task.CompletedTask;
    private bool _syncing;
    private bool _syncingMaster;
    private ClipWaveforms? _waveforms;
    private double _sourceMasterGain = 1;
    private IReadOnlyList<ClipAudioTrack> SourceAudioTracks => _waveforms?.Tracks.Select(t=>new ClipAudioTrack(t.Stream,t.Name,t.DefaultGain)).ToArray() ?? _preview.AudioTracks;
    internal void AudioReady() { _voice.Enabled = !Busy && SourceAudioTracks.Count > 0; RefreshShareSummary(); }
    internal bool Busy { get; private set; }
    internal string? LastExportPath { get; private set; }
    internal string? LastExportError { get; private set; }
    // Highlights are notes beside the clip, not part of the exported edit.
    internal bool HasChanges => EditorToolRail.Tools.Any(entry => entry.Tool != EditorTool.Highlights && ToolEdited(entry.Tool));
    internal event Action? CompressRequested;
    internal event Action? BusyChanged;
    internal event Action? ChangesStateChanged;
    internal event Action? Edited;
    internal WaveformTimeline Timeline { get; } = new();
    internal HScrollBar TimelineScroll { get; } = new() { Dock = DockStyle.Bottom, Minimum = 0, Maximum = 1099, LargeChange = 100, SmallChange = 20, Visible = false };
    internal ComboBox ZoomControl { get; } = new ModernComboBox() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, AccessibleName = "Timeline zoom" };

    internal PreviewEditor(TrayApplicationContext context, ClipPreview preview)
    {
        _context = context; _preview = preview;
    }
    // Run every step before using the editor. The caller may pause between them.
    internal IEnumerable<bool> BuildSteps()
    {
        // Hundreds of controls are added below. Lay them out once, at the end.
        Control[] building = [this, _sectionContent, .. _sections, _tools, _exportTools, _audioTools, _captionTools];
        foreach (var control in building) control.SuspendLayout();
        using var steps = Build(_context, _preview).GetEnumerator();
        bool Next()
        {
            EditorToolGroup.DeferLayout = true;
            try { return steps.MoveNext(); }
            finally { EditorToolGroup.DeferLayout = false; }
        }
        while (Next()) yield return true;
        LayOutGroups(this);
        foreach (var control in building.Reverse()) control.ResumeLayout(control == this);
    }
    private static void LayOutGroups(Control parent)
    {
        foreach (Control child in parent.Controls) LayOutGroups(child);
        if (parent is EditorToolGroup) parent.PerformLayout();
    }
    private IEnumerable<bool> Build(TrayApplicationContext context, ClipPreview preview)
    {
        _status.Visible = false; _status.TextChanged += (_, _) => _status.Visible = !string.IsNullOrWhiteSpace(_status.Text);
        Dock = DockStyle.Fill; Padding = Padding.Empty;
        var layout = _inspectorLayout = new GlassLayout { ColumnCount = 1, RowCount = 7, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        _actions.RowStyles.Add(new RowStyle(SizeType.Percent,50));_actions.RowStyles.Add(new RowStyle(SizeType.Percent,50));
        var exportRow = new GlassLayout { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        exportRow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        exportRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); exportRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _export.Text = "Save video copy";_export.Name="ExportVideoCopy";_voice.Text="Export audio";_voice.Name="ExportAudio"; _export.AutoSize = false; _export.Dock = DockStyle.Fill;
        exportRow.Controls.Add(_export, 0, 0); exportRow.Controls.Add(_cancel, 1, 0); exportRow.Margin=Padding.Empty;_export.Margin=_voice.Margin=new Padding(0,3,0,3);
        _actions.Controls.Add(exportRow,0,0);_actions.Controls.Add(_voice,0,1);
        var viewport = _sections[(int)ClipToolSection.Video];
        var content = Column();
        content.Controls.Add(_tools);
        _tools.Controls.Add(Heading("Magnify"));
        _tools.Controls.Add(Row(_magnify, _fitVideo));
        _tools.Controls.Add(Copy("Ctrl+wheel to zoom; drag to pan."));
        BuildFramingControls();
        _magnify.Format += (_, args) => args.Value = args.ListItem is double zoom ? $"{zoom * 100:0}%" : args.ListItem;
        _magnify.SelectedIndexChanged += (_, _) =>
        { if (!_syncingMagnify && _magnify.SelectedItem is double zoom) { preview.PickFocus=false; preview.SetMagnification(zoom); } };
        _fitVideo.Enabled = false; _fitVideo.Click += (_, _) => preview.SetMagnification(1);
        _tools.Controls.Add(Heading("Trim"));
        _tools.Controls.Add(Row(_start, new GlassLabel { Text = "to", AutoSize = true }, _end));
        var markIn = new RoundedButton("Start here"); var markOut = new RoundedButton("End here");
        markIn.AccessibleName = "Set trim start at playhead"; markOut.AccessibleName = "Set trim end at playhead";
        markIn.Click += (_, _) => _start.Value = Math.Clamp((decimal)preview.Position.TotalSeconds, 0, _start.Maximum);
        markOut.Click += (_, _) => _end.Value = Math.Clamp((decimal)preview.Position.TotalSeconds, 0, _end.Maximum);
        _tools.Controls.Add(Pair(markIn, markOut));
        _tools.Controls.Add(Heading("Crop")); _tools.Controls.Add(_drawCrop);
        var cropFields = Column();
        BuildCropPresets(cropFields);
        for (var i = 0; i < _crop.Length; i++) { _crop[i].Maximum = 100; _crop[i].DecimalPlaces = 1; }
        var edgeNames = new[] { "Left %", "Top %", "Right %", "Bottom %" };
        for (var i = 0; i < _crop.Length; i++)
            cropFields.Controls.Add(Row(new GlassLabel { Text = edgeNames[i], Width = 95 }, _crop[i]));
        _tools.Controls.Add(cropFields);
        foreach (var number in _crop) number.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            ApplyCropFields();
        };
        yield return true;
        _audioTools.Controls.Add(Heading("Master volume (%)"));
        _audioTools.Controls.Add(StudioMasterVolume());
        _masterVolume.ValueChanged += (_, _) => { if (!_syncingMaster && _clipVolume.Value != _masterVolume.Value) _clipVolume.Value = _masterVolume.Value; };
        _audioTools.Controls.Add(_audioInfo);
        _audioTools.Controls.Add(Heading("Source levels"));
        _audioTools.Controls.Add(_trackTools);
        _clipVolume.ValueChanged += (_, _) =>
        {
            _syncingMaster = true;
            try { _masterVolume.Value = (int)Math.Round(_clipVolume.Value); }
            finally { _syncingMaster = false; }
            if (_syncing) return;
            preview.SetEditVolume((double)_clipVolume.Value / 100);
            Timeline.Gain = (double)_clipVolume.Value / 100; Timeline.Invalidate();
        };
        viewport.Controls.Add(content);
        yield return true;
        BuildCreatorTools(); yield return true;
        BuildCaptionControls(); yield return true;
        BuildSections(layout); yield return true;
        BuildSharingControls(); yield return true;
        GroupTools(_tools); yield return true;
        GroupTools(_audioTools); GroupTools(_captionTools); yield return true;
        Controls.Add(layout); WindowTheme.Apply(this); yield return true;
        void RaiseActions(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is RoundedButton button && !button.NavigationStyle && !button.Borderless && !button.LinkStyle) button.RaisedSurface = true;
                RaiseActions(child);
            }
        }
        RaiseActions(this);
        _drawCrop.CheckedChanged += (_, _) =>
        {
            void Change() { if (_syncing) return; preview.Pause(); if (_drawCrop.Checked) { FlushHistory(); preview.BeginCropAdjust(); } else preview.CancelCropDraw(); }
            // The inspector already scrolls. Keep crop edits live instead of
            // snapshotting the whole editor on every drag or numeric change.
            Change();
        };
        preview.MediaLoaded += () => { Reset(); LoadCreatorClip(); SyncMagnifier(); };
        preview.MediaReleased += () => { ClearCaptions(); _waveforms = null; _voice.Enabled = _export.Enabled = false; _drawCrop.Checked = false; Timeline.Clear(); ClearTrackTools(); SyncMagnifier(); };
        preview.PositionChanged += position => Timeline.Position = position;
        preview.CropChanged += crop =>
        {
            var syncing = _syncing; _syncing = true;
            try
            {
                _crop[0].Value = (decimal)crop.Left * 100; _crop[1].Value = (decimal)crop.Top * 100; _crop[2].Value = (decimal)crop.Right * 100; _crop[3].Value = (decimal)crop.Bottom * 100;
                _drawCrop.Checked = preview.CropMode; SyncMagnifier();
            }
            finally { _syncing = syncing; }
        };
        _start.ValueChanged += (_, _) => UpdateTrim(); _end.ValueChanged += (_, _) => UpdateTrim();
        Timeline.SeekRequested += position => { if(preview.IsPlaying)preview.Pause(); preview.Seek(position); };
        Timeline.TrackGainChanged += preview.SetTrackGain;
        Timeline.TrackGainChanged += (_, _) => SyncTrackTools();
        Timeline.TrimDragFinished += CommitPendingTrim;
        Timeline.TrimChanged += (start, end) =>
        {
            if (preview.IsPlaying) preview.Pause();
            _pendingTrim = (start, end); FollowTrim(start, end);
            preview.SetTrimRange(start, end);
        };
        foreach (var zoom in WaveformTimeline.ZoomLevels) ZoomControl.Items.Add(zoom);
        ZoomControl.Format += (_, args) => args.Value = $"{args.ListItem}×";
        ZoomControl.FormattingEnabled = true; ZoomControl.SelectedIndex = 0;
        ZoomControl.SelectedIndexChanged += (_, _) => { if (!_syncing && ZoomControl.SelectedItem is int zoom) Timeline.Zoom = zoom; };
        TimelineScroll.ValueChanged += (_, _) => { if (!_syncing) Timeline.ViewFraction = TimelineScroll.Value / 1000.0; };
        Timeline.ViewChanged += () =>
        {
            var syncing = _syncing; _syncing = true;
            try { TimelineScroll.Visible = TimelineScroll.Enabled = Timeline.Zoom > 1; TimelineScroll.Value = (int)Math.Round(Timeline.ViewFraction * 1000); ZoomControl.SelectedItem = Timeline.Zoom; }
            finally { _syncing = syncing; }
        };
        _export.Click += (_, _) => _ = SaveAsync();
        _cancel.Click += (_, _) => _cancellation?.Cancel();
        _voice.Click += async (_, _) => await ExportVoiceAsync();
        BuildSoundEffects(); yield return true;
        ApplyStudioPalette(); yield return true;
        Reset(); BuildHistory(); BuildOnVideo();
    }

    internal void ConfigureActions(Button share, Button rename, Button delete, Label details)
    {
        share.Font=_sectionFont;
        share.Text = "Compress clip"; share.AutoSize = false; share.Dock = DockStyle.Fill;
        share.MinimumSize=new(120,44);share.Margin=Padding.Empty;
        share.AccessibleDescription="Compress this clip, then copy or drag the finished file to share it.";
        if (share is RoundedButton primary) { primary.RaisedSurface = true; primary.AnimatedBorder = true; primary.HoverShimmer = true;primary.WithIcon(AppIcons.ShareBox); }
        _shareButton=share;_shareAction.Controls.Add(share);
        _fileActions.Controls.AddRange([rename, delete]);
        var fileDetails=new EditorToolGroup("File details","\uE946",[details,_fileActions],false);
        fileDetails.AnimateWith(expanded=>AnimateToolGroupAsync(_exportTools,fileDetails,expanded));
        _toolGroups["File details"]=fileDetails;
        BuildShareDock();
        SizeToolColumn(_exportTools, ToolColumnWidth(_sections[0]));
    }

    internal void LoadingWaveform() { _audioInfo.Text = "Analyzing audio…";_audioInfo.Visible=true; }
    private void SyncMagnifier()
    {
        _syncingMagnify = true;
        try
        {
            if (_magnifyLimit != _preview.MaximumMagnification)
            {
                _magnifyLimit = _preview.MaximumMagnification;
                _magnify.Items.Clear();
                foreach (var zoom in new[] { 1d, 1.25, 1.5, 2, 3, 4 })
                    if (zoom <= _magnifyLimit) _magnify.Items.Add(zoom);
            }
            var crop = _preview.Crop;
            var selected = _magnify.Items.OfType<double>().FirstOrDefault(zoom =>
                Math.Abs(zoom - _preview.Magnification) < .0001 && Math.Abs(crop.Right - crop.Left - crop.Bottom + crop.Top) < .0001);
            if (selected > 0) { _magnify.Items.Remove("Custom crop"); _magnify.SelectedItem = selected; }
            else { if (!_magnify.Items.Contains("Custom crop")) _magnify.Items.Add("Custom crop"); _magnify.SelectedItem = "Custom crop"; }
            _magnify.Enabled = !Busy && _preview.LoadedPath is not null && _preview.Duration > TimeSpan.Zero && _preview.MaximumMagnification > 1;
            _fitVideo.Enabled = !Busy && _preview.LoadedPath is not null && crop != new VideoCrop();
            SyncFramingControls();
        }
        finally { _syncingMagnify = false; }
    }
    internal void SetWaveforms(ClipWaveforms data)
    {
        _waveforms = data;
        _voice.Enabled = data.Tracks.Count > 0;
        var untouched = _history.Count <= 1 && !_historyTimer.Enabled;
        var syncing = _syncing; _syncing = true;
        try { if (untouched) _clipVolume.Value = (decimal)(data.DefaultMasterGain * 100); Timeline.SetData(data); _preview.PreviewFrameRate=data.Metadata.FrameRate; BuildTrackTools(data); }
        finally { _syncing = syncing; }
        _preview.SetEditVolume((double)_clipVolume.Value / 100); Timeline.Gain = (double)_clipVolume.Value / 100;
        UpdateTrim(); if (untouched) ResetHistory();
        _duckAudio.Enabled = data.Tracks.Any(t => t.Name is "Microphone" or "Discord") && data.Tracks.Any(t => t.Name is "Gameplay / apps" or "Gameplay / other apps" or "System audio");
        _effectHint.Text = _duckAudio.Enabled ? "Voice detection uses the Mic and Discord tracks." : "Auto-duck needs separate voice tracks.";
        _audioInfo.Text = data.Tracks.Count == 0 ? "No audio in this file." : data.Tracks.Count == 1 && data.Tracks[0].Name == "Mixed audio"
            ? "Separate levels need a multi-track recording."
            : "";
        _audioInfo.Visible=_audioInfo.Text.Length>0;
    }
    private (TimeSpan Start, TimeSpan End)? _pendingTrim;

    private void CommitPendingTrim()
    {
        if (_pendingTrim is not { } trim) return;
        _pendingTrim = null;
        _syncing = true;
        try
        {
            _start.Value = Math.Clamp((decimal)trim.Start.TotalSeconds, 0, _start.Maximum);
            _end.Value = Math.Clamp((decimal)trim.End.TotalSeconds, 0, _end.Maximum);
        }
        finally { _syncing = false; }
        UpdateTrim();
    }

    private void UpdateTrim()
    {
        if (_syncing) return;
        var start = TimeSpan.FromSeconds((double)_start.Value); var end = TimeSpan.FromSeconds((double)_end.Value);
        Timeline.SetTrim(start, end); _preview.SetTrimRange(start, end);
        _trimLength.Value = ClipTimeInput.Format(Math.Max(0, (end - start).TotalSeconds));
        RefreshCompactVideoDetails();
        if (end - start < TimeSpan.FromMilliseconds(100)) _status.Text = "Choose at least 0.1 seconds between In and Out.";
        else if (_status.Text == "Choose at least 0.1 seconds between In and Out.") _status.Text = "";
    }
    private void Reset()
    {
        if (Busy) return; _pendingTrim = null; _syncing = true;
        try
        {
            _start.Maximum = _end.Maximum = Math.Max(0, (decimal)_preview.Duration.TotalSeconds);
            _start.Value = 0; _end.Value = _end.Maximum;
            var gain = _waveforms?.DefaultMasterGain ?? _sourceMasterGain;
            _clipVolume.Value = (decimal)(gain * 100); _preview.SetEditVolume(gain);
            if (_waveforms is not null) foreach (var track in _waveforms.Tracks) _preview.SetTrackGain(track.Stream, track.DefaultGain);
            _preview.ResetCrop(); _drawCrop.Checked = false; Timeline.Gain = gain;
            _preview.CropAspect = null; _cropAspect.SelectedIndex = 0;
            ClearCaptions(); ResetCreatorTools();
            _status.Text = "";
            _export.Enabled = _preview.Duration > TimeSpan.Zero;
        }
        finally { _syncing = false; }
        if(_waveforms is null)Timeline.Loading(_preview.Duration);else Timeline.SetData(_waveforms); SyncTrackTools(); UpdateTrim();
        RefreshShareSummary();
    }
    internal Task SaveAsync() => Busy ? _operation : _operation = ExportAsync();
    internal void CancelExport() => _cancellation?.Cancel();
    // The share sheet renders the edits when the copy is made, so it can open at once.
    internal ShareEdits? PendingEdits()
    {
        if (!HasChanges) return null;
        CommitPendingTrim(); var edit = CurrentEdit; var seconds = edit.OutputSeconds; var whole = _preview.Duration.TotalSeconds;
        return new(seconds, whole > 0 ? Math.Clamp(seconds / whole, 0, 8) : 1, Math.Clamp(_preview.Crop.Bottom - _preview.Crop.Top, .01, 1), async (progress, token) =>
        {
            using var cancel = token.Register(CancelExport);
            var path = await PrepareCompressionInputAsync(progress); token.ThrowIfCancellationRequested();
            return path ?? throw new IOException(LastExportError ?? "The edits could not be added. Try again.");
        });
    }
    internal Task<string?> PrepareCompressionInputAsync(IProgress<int>? report = null)
    {
        if (Busy) return Task.FromResult<string?>(null);
        var operation = ExportAsync(temporary: true, report);
        _operation = operation;
        return operation;
    }
    private async Task<string?> ExportAsync(bool temporary = false, IProgress<int>? report = null)
    {
        if (!temporary) LastExportPath = null;
        LastExportError = null;
        if (_preview.LoadedPath is not { } source)
        {
            LastExportError = "The clip is still opening. Wait for the preview, then try again.";
            return null;
        }
        
        CommitPendingTrim();
        var edit = CurrentEdit;
        string? temporaryPath = null;
        Busy = true; _savingCopy = !temporary; BusyChanged?.Invoke(); _preview.Pause(); _drawCrop.Checked = false;
        _preview.FramingEnabled = false;
        Timeline.Enabled = false;
        _cancellation?.Dispose(); _cancellation = new CancellationTokenSource();
        _tools.Enabled = _audioTools.Enabled = _captionTools.Enabled = _rail.Enabled = false; _voice.Enabled = false; SyncMagnifier();
        _cancel.Parent!.Enabled = true; _export.Enabled = false; _cancel.Visible = true;
        var active = true;
        try
        {
            if (temporary) temporaryPath = _context.CreateCompressionInputPath();
            var progress = new Progress<VideoExportProgress>(value => { if (!active || IsDisposed) return; report?.Report(value.Percent); _status.Text = $"{(temporary ? "Preparing compression input" : "Saving edited copy")} · {value.Percent}%"; });
            var result = temporary
                ? await _context.EditForCompressionAsync(source, temporaryPath!, edit, progress, _cancellation.Token)
                : await _context.EditAsync(source, edit, progress, _cancellation.Token);
            result = await RenderCaptionsAsync(result, edit, _cancellation.Token);
            _context.CopyClipNotes(source, result.Path, edit);
            if (temporary)
            {
                _status.Text = "Prepared for compression. No edited copy was saved.";
                return result.Path;
            }
            LastExportPath = result.Path;
            _status.Text = $"Saved · {result.Bytes / 1_000_000.0:F2} MB. Original kept."; Edited?.Invoke();
            return result.Path;
        }
        catch (OperationCanceledException)
        {
            if (temporaryPath is not null) DiscardTemporaryCompressionInput(temporaryPath);
            _status.Text = temporary ? "Compression preparation cancelled. Original kept." : "Export cancelled. Original kept.";
            return null;
        }
        catch (Exception error)
        {
            if (temporaryPath is not null) DiscardTemporaryCompressionInput(temporaryPath);
            _context.ReportUiError("clip_edit_failed", error); LastExportError = error.Message; _status.Text = $"Could not export: {error.Message}";
            return null;
        }
        finally
        {
            active = false; Busy = _savingCopy = false;
            _tools.Enabled = _audioTools.Enabled = _captionTools.Enabled = _rail.Enabled = true; AudioReady();
            _cancel.Visible = false; _export.Enabled = _preview.LoadedPath is not null; BusyChanged?.Invoke();
            Timeline.Enabled = true;
            _preview.FramingEnabled = true; SyncMagnifier();
        }
    }
    private void DiscardTemporaryCompressionInput(string path)
    {
        try { _context.DeleteCompressionInput(path); }
        catch (Exception error) { _context.ReportUiError("compression_input_cleanup_failed", error); }
    }
    private async Task ExportVoiceAsync()
    {
        if (Busy || _preview.LoadedPath is not { } source || SourceAudioTracks.Count == 0) return;
        var edit = CurrentEdit;
        _preview.Pause(); Busy = true; BusyChanged?.Invoke();
        try
        {
            using var dialog = new AudioExportDialog(_context, source, edit,
                SourceAudioTracks.ToArray());
            _audioDialog = dialog; dialog.ShowDialog(FindForm());
        }
        finally { _audioDialog = null; Busy = false; BusyChanged?.Invoke(); }
        await Task.CompletedTask;
    }
    internal async Task CancelAndWaitAsync()
    { _cancellation?.Cancel(); if (_audioDialog is not null) await _audioDialog.CancelAndWaitAsync(); await _operation; }
    private static NumericUpDown Seconds(string name) => new ModernNumberBox() { DecimalPlaces = 2, Increment = .1m, Width = 88, Maximum = 86400, AccessibleName = name, Name = name };
    private static NumericUpDown Percent(string name) => new ModernNumberBox() { Minimum = 0, Maximum = InstantReplay.Poc.Audio.AudioMixSettings.MaximumPercent, Value = 100, Width = 62, AccessibleName = name, Name = name };
    private static Label Copy(string text) => new GlassLabel() { Text = text, AutoSize = true, MaximumSize = new Size(260, 0), Margin = new Padding(3, 8, 3, 6) };
    private static Label Heading(string text) => new GlassLabel() { Text = text, AutoSize = true, Font = new Font(UiFonts.Family, 10, FontStyle.Bold), Margin = new Padding(3, 12, 3, 8) };
    private static FlowLayoutPanel Column() => new GlassFlow() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private static FlowLayoutPanel Row(params Control[] controls) { var row = new GlassFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 3, 0, 6) }; foreach (var label in controls.OfType<Label>()) label.Anchor = AnchorStyles.Left; row.Controls.AddRange(controls); return row; }
    // Two equal actions on one line, whatever the pane width.
    private static GlassLayout Pair(RoundedButton first, RoundedButton second)
    {
        var row = new GlassLayout { ColumnCount = 2, RowCount = 1, Width = 340, Height = 46, Margin = new(0, 3, 0, 6) };
        row.ColumnStyles.Add(new(SizeType.Percent, 50)); row.ColumnStyles.Add(new(SizeType.Percent, 50)); row.RowStyles.Add(new(SizeType.Percent, 100));
        foreach (var button in new[] { first, second }) { button.AutoSize = false; button.MinimumSize = Size.Empty; button.Dock = DockStyle.Fill; button.PaneAction = true; button.Margin = button == first ? new(0, 2, 5, 2) : new(5, 2, 0, 2); row.Controls.Add(button); }
        return row;
    }
    // The name and value are drawn inside the bar. A small control can sit beside it.
    private static GlassLayout SliderRow(string name, ModernSlider slider, Control? beside = null, int besideWidth = 0)
    {
        var row = new GlassLayout { ColumnCount = 2, RowCount = 1, Width = 340, Height = 54, Margin = new(0, 3, 0, 6) };
        row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.ColumnStyles.Add(new(SizeType.Absolute, beside is null ? 0 : besideWidth)); row.RowStyles.Add(new(SizeType.Percent, 100));
        slider.Fader = true; slider.FaderLabel = name; slider.Dock = DockStyle.Fill; slider.Margin = new(0, 2, beside is null ? 0 : 10, 2);
        row.Controls.Add(slider, 0, 0); if (beside is not null) row.Controls.Add(beside, 1, 0);
        return row;
    }
    private static GlassLayout ToggleRow(string text, ModernCheckBox toggle)
    {
        toggle.ToggleStyle = true; toggle.AutoSize = false; toggle.AccessibleName = text; toggle.Text = "";
        return StudioRow(StudioLabel(text), toggle, 48, 40);
    }
    private static RoundedButton Wide(RoundedButton button) { button.PaneAction = true; button.AutoSize = false; button.MinimumSize = Size.Empty; button.Size = new(340, 42); return button; }
    protected override void OnPaintBackground(PaintEventArgs args)
    {
        WindowTheme.ClearCanvas(args.Graphics, Parent?.BackColor ?? WindowTheme.Background);
        WindowTheme.DrawPanel(args.Graphics, new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1)));
    }
    protected override void Dispose(bool disposing) { if (disposing) { _soundTestRequest++; StopSoundTest(); _carriedSound?.Dispose(); _soundLibrary.Dispose(); _speedRate.Dispose(); _onVideo?.Dispose(); _studioValueFont.Dispose();_compactBodyFont.Dispose();_compactBoldFont.Dispose();_sectionFont.Dispose();_toolTitleFont.Dispose();ZoomControl.Dispose(); _shareTitleFont.Dispose();_historyTimer.Dispose(); _sectionMotion.Dispose(); _cancellation?.Dispose(); _filterThumbnailCancel?.Cancel(); _filterThumbnailCancel?.Dispose(); _filterThumbnailCancel = null; } base.Dispose(disposing); }
}
