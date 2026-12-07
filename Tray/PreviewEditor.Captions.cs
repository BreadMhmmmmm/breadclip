using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly ModernCheckBox _captionsOn = new() { Name = "EnableAiCaptions", Text = "AI captions on video", AutoSize = true };
    private readonly ModernCheckBox _speakerLabels = new() { Name = "CaptionSpeakerLabels", Text = "Show speaker labels", Checked = true, AutoSize = true };
    private readonly RoundedButton _captionDownload = new("Download AI captions…") { Name = "DownloadCaptions" };
    private readonly RoundedButton _captionRegenerate = new("Generate again") { Name = "RegenerateCaptions" };
    private readonly RoundedButton _captionReview = new("Review…") { AccessibleDescription = "Review and edit the captions.", Name = "ReviewCaptions" };
    private readonly RoundedButton _captionCancel = new("Cancel") { Name = "CancelCaptions", Visible = false };
    private readonly Label _captionStatus = Copy("");
    private IReadOnlyList<CaptionCue> _captionCues = [];
    private bool _syncingCaptions;
    private readonly CaptionTranscriptPreview _captionTranscript=new();
    internal bool CaptionsEnabled => _captionsOn.Checked && _captionCues.Count > 0;
    internal IReadOnlyList<CaptionCue> Captions => _captionCues;
    internal Task CaptionOperation => _operation;

    private void BuildCaptionControls()
    {
        _captionsOn.ToggleStyle=true;_captionsOn.AccentTint=StudioCaptions;_captionsOn.AutoSize=false;_captionsOn.Text="";_captionsOn.AccessibleName="Include AI captions";
        _speakerLabels.ToggleStyle=true;_speakerLabels.AccentTint=StudioCaptions;_speakerLabels.AutoSize=false;_speakerLabels.Text="";_speakerLabels.AccessibleName="Show speaker labels";
        _captionTools.Controls.Add(Heading("Local AI captions"));
        _captionTools.Controls.Add(StudioRow(StudioLabel("Include captions"),_captionsOn,48));
        _captionTools.Controls.Add(Copy("Processed on your PC."));
        _captionTools.Controls.Add(_captionDownload);_captionTools.Controls.Add(_captionStatus);_captionTools.Controls.Add(_captionCancel);
        _captionTools.Controls.Add(Heading("Transcript"));
        _captionTools.Controls.Add(_captionTranscript);
        _captionTools.Controls.Add(Pair(_captionReview,_captionRegenerate));
        _captionTools.Controls.Add(StudioRow(StudioLabel("Speaker labels"),_speakerLabels,48));
        _captionDownload.Click += (_, _) => { if (!Busy && ConfirmCaptionDownload()) _operation = GenerateCaptionsAsync(downloadOnly: true); };
        _captionsOn.CheckedChanged += (_, _) =>
        {
            if (_syncingCaptions) return;
            if (_captionsOn.Checked && _captionCues.Count == 0 && !Busy)
            {
                if (!_context.Captions.InstalledAlready && !ConfirmCaptionDownload()) { ClearCaptions(); return; }
                _operation = GenerateCaptionsAsync();
            }
            UpdateCaptionPreview();
        };
        _speakerLabels.CheckedChanged += (_, _) => UpdateCaptionPreview();
        _captionRegenerate.Click += (_, _) => { if (!Busy) _operation = GenerateCaptionsAsync(); };
        _captionCancel.Click += (_, _) => _cancellation?.Cancel();
        _captionReview.Click += (_, _) =>
        {
            if (Busy || _captionCues.Count == 0) return;
            _preview.Pause();
            using var dialog = new CaptionReviewDialog(_captionCues);
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) { _captionCues = dialog.Cues; UpdateCaptionPreview(); SyncCaptionControls(); RecordEdit(); }
        };
        SyncCaptionControls();
    }
    private bool ConfirmCaptionDownload() => MessageBox.Show(FindForm(),
        $"Download local AI captions?\n\nDownload: {_context.Captions.DownloadBytes / 1_000_000.0:0} MB; allow about 1 GB of disk space for installation.\n\nDownloads verified tools/models from Python.org, PyPI, Hugging Face and sherpa-onnx. Video/audio stays on this PC. Generation uses up to two CPU threads and extra RAM; nothing runs while idle. You can cancel the download.",
        "Optional AI captions", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    private void ClearCaptions()
    {
        _syncingCaptions = true;
        try { _captionCues = []; _captionsOn.Checked = false; }
        finally { _syncingCaptions = false; }
        UpdateCaptionPreview(); SyncCaptionControls();
    }
    private void UpdateCaptionPreview() => _preview.SetCaptions(CaptionsEnabled ? _captionCues : [], _speakerLabels.Checked);
    private void SyncCaptionControls()
    {
        _captionTranscript.SetCues(_captionCues);
        var loaded = _preview.LoadedPath is not null && _preview.Duration > TimeSpan.Zero;
        _captionDownload.Visible = !_context.Captions.InstalledAlready;
        _captionDownload.Enabled = !Busy;
        _captionsOn.Enabled = !Busy && loaded;
        _captionRegenerate.Enabled = !Busy && loaded && _context.Captions.InstalledAlready;
        _captionReview.Enabled = !Busy && _captionCues.Count > 0;
        _speakerLabels.Enabled = !Busy;
        if (!Busy) _captionStatus.Text = _captionCues.Count > 0 ? $"{_captionCues.Count} captions · {_captionCues.Select(c => c.Speaker).Distinct().Count()} detected speakers" :
            _context.Captions.InstalledAlready ? "Ready to generate captions." : "Caption tools not installed.";
    }
    private async Task GenerateCaptionsAsync(bool downloadOnly = false)
    {
        if (Busy || !downloadOnly && _preview.LoadedPath is null) return;
        var source = _preview.LoadedPath; var duration = _preview.Duration;
        var previous = _captionCues; var wanted = _captionsOn.Checked;
        Busy = true; BusyChanged?.Invoke(); _preview.Pause(); _preview.FramingEnabled = false; Timeline.Enabled = false;
        _tools.Enabled = _audioTools.Enabled = _rail.Enabled = _actions.Enabled = _fileActions.Enabled = false;
        _cancellation?.Dispose(); _cancellation = new CancellationTokenSource(); _captionCancel.Visible = true;
        SyncCaptionControls(); SyncMagnifier();
        var active = true;
        var progress = new Progress<string>(message => { if (active && !IsDisposed) _captionStatus.Text = message; });
        string? failure = null;
        try
        {
            await _context.Captions.InstallAsync(progress, _cancellation.Token);
            if (!downloadOnly)
            {
                _captionCues = await _context.Captions.GenerateAsync(source!, Timeline.TrackGains, (double)_clipVolume.Value / 100, duration, progress, _cancellation.Token);
                _syncingCaptions = true; try { _captionsOn.Checked = _captionCues.Count > 0; } finally { _syncingCaptions = false; }
            }
        }
        catch (OperationCanceledException) { failure = "Cancelled. Original video kept."; _captionCues = previous; }
        catch (Exception error) { failure = "Could not generate captions: " + error.Message; _context.ReportUiError("local_captions_failed", error); _captionCues = previous; }
        finally
        {
            active = false; Busy = false; _captionCancel.Visible = false;
            _tools.Enabled = _audioTools.Enabled = _rail.Enabled = _actions.Enabled = _fileActions.Enabled = true;
            _preview.FramingEnabled = Timeline.Enabled = true;
            if (failure is not null) { _syncingCaptions = true; try { _captionsOn.Checked = wanted && previous.Count > 0; } finally { _syncingCaptions = false; } }
            SyncCaptionControls(); SyncMagnifier(); UpdateCaptionPreview(); BusyChanged?.Invoke();
            RecordEdit();
            if (failure is null && _captionCues.Count > 0 && _toolGroups.TryGetValue("Transcript", out var transcript)) transcript.SetExpanded(true);
            if (failure is not null) _captionStatus.Text = failure;
            else if (!downloadOnly && _captionCues.Count == 0) _captionStatus.Text = "No speech detected. Captions remain off.";
        }
    }
    private async Task<VideoExportResult> RenderCaptionsAsync(VideoExportResult result, VideoEdit edit, CancellationToken token)
    {
        if (!CaptionsEnabled) return result;
        var rendered = result.Path + ".captions.partial.mp4";
        var active = true;
        try
        {
            var progress = new Progress<string>(message => { if (active && !IsDisposed) _status.Text = message; });
            var cues = LocalCaptionService.Retime(_captionCues, edit);
            await _context.Captions.BurnAsync(result.Path, rendered, cues, 0, _speakerLabels.Checked, progress, token);
            token.ThrowIfCancellationRequested();
            File.Move(rendered, result.Path, overwrite: true);
            return result with { Bytes = new FileInfo(result.Path).Length, Encoder = result.Encoder + " + local captions" };
        }
        catch { File.Delete(result.Path); throw; } // This operation owns this new, unpublished edit copy.
        finally { active = false; if (File.Exists(rendered)) File.Delete(rendered); }
    }
}
