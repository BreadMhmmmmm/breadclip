using System.Collections.Specialized;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

// What the editor adds to a shared copy: how long it lasts, how much of the picture is kept, and how to render it.
internal sealed record ShareEdits(double Seconds, double Share, double PictureHeight, Func<IProgress<int>, CancellationToken, Task<string>> Render);

internal sealed class CompressionDialog : Form
{
    private readonly TrayApplicationContext _context;
    private string _source;
    private readonly long _sourceBytes;
    private readonly bool _automatic;
    private readonly bool _shareOriginal;
    private bool _temporarySource;
    // Edits are rendered when the copy is made, inside the sheet, with their own progress.
    private readonly ShareEdits? _edits;
    internal string? PreparedInput { get; private set; }
    private readonly Icon _brandIcon = AppBrand.CreateWindowIcon();
    private readonly CompressionChoices _frameRate = new() { Name = "CompressionFrameRate", Dock = DockStyle.Fill, AccessibleName = "Compression frame rate" };
    private readonly ExportProgressBar _sizeEstimate = new() { Dock = DockStyle.Bottom, Height = 12, AccentTint=Color.FromArgb(166,194,146), AccessibleName = "Estimated file size relative to limit" };
    private ClipMetadata? _metadata;
    private Task<bool> _optionsReady = Task.FromResult(false);
    private int SelectedFrameRate => _frameRate.SelectedItem is int rate ? rate : 60;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool CopyWhenReady { get; set; }
    private readonly CompressionChoices _destination = new() { Name = "ShareDestination", Dock = DockStyle.Fill, AccessibleName = "Upload destination" };
    private readonly CompressionChoices _quality = new() { Name = "ShareQuality", Dock = DockStyle.Fill, AccessibleName = "Compression quality" };
    private readonly NumericUpDown _limit = new ModernNumberBox { Name = "ShareCustomLimit", Minimum = 1, Maximum = 500, Value = 20, Dock = DockStyle.Fill, AccessibleName = "Custom maximum file size in megabytes" };
    private readonly ExportProgressBar _progress = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly CompressionPreview _preview = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 12) };
    private readonly Label _hint = new GlassLabel() { Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _status = new GlassLabel() { Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft, Text = "Ready to compress. Your original stays untouched.", Dock = DockStyle.Fill, AccessibleName = "Compression status" };
    private readonly RoundedButton _start = new RoundedButton("Compress", true){RaisedSurface=true,AnimatedBorder=true,HoverShimmer=true}.WithIcon(AppIcons.ShareBox);
    private readonly RoundedButton _close = new("Done");
    private readonly TableLayoutPanel _layout;
    private CancellationTokenSource? _cancel;
    private Task _operation = Task.CompletedTask;
    private bool _closeWhenDone, _allowClose, _compressing;
    private int _progressVersion;
    private long _resultMaximum;
    private VideoExportResult? _result;
    internal VideoExportResult? Result => _result;
    internal CompressionPreview Preview => _preview;
    internal bool Busy => !_operation.IsCompleted;
    private bool Native => _shareOriginal || (!_automatic && _destination.SelectedIndex == 2);
    private long MaximumBytes => Native?long.MaxValue: _destination.SelectedIndex == 0 ? ShareUploadLimit.DiscordFreeBytes : (_automatic || _destination.SelectedIndex == 1) ? 100_000_000 : checked((long)_limit.Value * 1_000_000);
    private CompressionQuality SelectedQuality => (CompressionQuality)_quality.SelectedIndex;
    internal SharingPreset Options => new SharingPreset("Current",_quality.SelectedIndex,_destination.SelectedIndex==1?100:_limit.Value,_destination.SelectedIndex==0,Native:Native,FrameRate:SelectedFrameRate);

    // A picture of the sheet opens first, so it must match the sheet that replaces it.
    internal void Settle() => _sizeEstimate.Settle();
    internal CompressionDialog(TrayApplicationContext context, SavedClip clip,SharingPreset? initialOptions=null, bool automatic = false, bool temporarySource = false, ShareEdits? edits = null, bool shareOriginal = false)
    {
        _edits = edits;
        _automatic = automatic;
        _shareOriginal = shareOriginal;
        _temporarySource = temporarySource;
        _context = context; _source = clip.Path; _sourceBytes = edits is null ? clip.Bytes : (long)(clip.Bytes * edits.Share); Icon = _brandIcon;
        Text = shareOriginal ? "Share original" : automatic ? "Share to Discord" : "Compress clip"; FormBorderStyle = FormBorderStyle.None; ClientSize = shareOriginal ? new Size(560, 480) : new Size(600, 664); MinimumSize = shareOriginal ? new Size(440, 380) : new Size(460, 480);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false; AutoScaleMode = AutoScaleMode.Dpi;
        var layout = _layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 8 };
        var heights = shareOriginal ? new[] { 46, 0, 0, 0, 20, 44, 0, 52 } : new[] { 46, 146, 50, 0, 20, 44, 0, 52 };
        for(var row=0;row<heights.Length;row++)
            layout.RowStyles.Add(new RowStyle(row==3?SizeType.Percent:SizeType.Absolute,row==3?100:heights[row]));
        layout.Controls.Add(new GlassLabel{Text=Text,Font=new Font(UiFonts.Family,18,FontStyle.Bold),Dock=DockStyle.Fill,Margin=Padding.Empty},0,0);
        _frameRate.FormatItem=item=>$"{item} FPS";_frameRate.SetOptions([30,60]); _frameRate.SelectedItem=60;
        _limit.AccessibleName="Custom compression size in megabytes";
        if (automatic)
        {
            _destination.AccentTint = _quality.AccentTint = _frameRate.AccentTint = DiscordBrand.Blurple;
            _start.AccentTint = _close.AccentTint = _progress.AccentTint = _sizeEstimate.AccentTint = _preview.AccentTint = DiscordBrand.Blurple;
            _destination.TrailingIcon = index => index == 0
                ? (graphics, bounds, color) => DiscordBrand.Draw(graphics, bounds, color)
                : DiscordBrand.DrawNitroBadge;
        }
        else
        {
            _destination.TrailingIcon = index => index switch
            {
                0 => (graphics, bounds, color) => DiscordBrand.Draw(graphics, bounds, color),
                1 => DiscordBrand.DrawNitroBadge,
                2 => AppIcons.DrawOriginalIcon,
                _ => AppIcons.DrawCustomIcon
            };
        }
        _destination.SetOptions(automatic ? ["20 MB · Discord Free", "100 MB · Boosted server"] : ["20 MB", "100 MB", "Original", "Custom"]);
        _quality.SetOptions(["480p", "720p", "1080p", "1440p", "2160p"]);
        _destination.SelectedIndex = automatic ? 0 : 2; _quality.SelectedIndex = 4;
        // A custom size sits beside its name, so choosing it moves nothing.
        var customLimit = new GlassPanel { Dock = DockStyle.Right, Width = 132, Visible = false, Margin = Padding.Empty };
        _limit.Dock = DockStyle.Fill; _limit.Visible = false; customLimit.Controls.Add(_limit);
        customLimit.Controls.Add(new GlassLabel { Text = "MB", Dock = DockStyle.Right, Width = 32, TextAlign = ContentAlignment.MiddleRight });
        var settings = new GlassLayout { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 2, Margin = Padding.Empty, Visible = !shareOriginal };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60)); settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        foreach (var height in new[] { 26, 46, 26, 42 }) settings.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        _destination.Dock = _quality.Dock = _frameRate.Dock = DockStyle.Fill; _destination.Margin = new Padding(0, 0, 0, 6); _quality.Margin = new Padding(0, 0, 6, 0); _frameRate.Margin = new Padding(6, 0, 0, 0);
        settings.Controls.Add(new GlassLabel { Text = automatic ? "Discord upload limit" : "File size", Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0); settings.Controls.Add(customLimit, 1, 0);
        settings.Controls.Add(_destination, 0, 1); settings.SetColumnSpan(_destination, 2);
        settings.Controls.Add(new GlassLabel { Text = "Resolution", Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 2); settings.Controls.Add(new GlassLabel { Text = "Frame rate", Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0) }, 1, 2);
        settings.Controls.Add(_quality, 0, 3); settings.Controls.Add(_frameRate, 1, 3); layout.Controls.Add(settings, 0, 1);
        var estimate = new GlassPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 4), Visible = !shareOriginal };
        estimate.Controls.Add(_hint);estimate.Controls.Add(_sizeEstimate);
        layout.Controls.Add(estimate, 0, 2);
        layout.Controls.Add(_preview, 0, 3); layout.Controls.Add(_progress, 0, 4); layout.Controls.Add(_status, 0, 5);
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        var folder = new RoundedButton("Open clips folder").WithIcon("\uE8B7", only: true);
        if (automatic) folder.AccentTint = DiscordBrand.Blurple;
        foreach (var button in new[] { _start, folder, _close }) { button.AutoSize = false; button.Margin = new Padding(button == _start ? 0 : 6, 4, 0, 2); button.Dock = DockStyle.Fill; actions.Controls.Add(button); }
        layout.Controls.Add(actions, 0, 7); Controls.Add(layout); WindowTheme.Apply(this);
        AcceptButton = _start; CancelButton = _close;
        void SettingsChanged()
        {
            var custom = !_automatic && _destination.SelectedIndex == 3;
            _quality.KeepSelectedReadable = _frameRate.KeepSelectedReadable = Native;
            if (!_automatic) customLimit.Visible = _limit.Visible = custom;
            _quality.Enabled=!Native&&!_compressing;
            _frameRate.Enabled=!Native&&!_compressing;
            InvalidateResult(); UpdateHint();
        }
        _destination.SelectedIndexChanged += (_, _) =>
        {
            if (UsesUploadPreset && _metadata is not null) SelectSourceMaximum();
            if (Native && _metadata is not null)
            {
                _quality.SelectedIndex=_quality.Items.Count-1;
                _frameRate.SelectedItem=_frameRate.Items.Cast<int>().Max();
            }
            SettingsChanged();
        };
        _destination.SelectionCommitted += (_, _) =>
        {
            if (UsesUploadPreset && _metadata is not null) SelectSourceMaximum();
        };
        _quality.SelectedIndexChanged += (_, _) => SettingsChanged();
        if (!automatic) _limit.ValueChanged += (_, _) => SettingsChanged();
        _frameRate.SelectedIndexChanged += (_, _) => SettingsChanged();
        _start.Click += (_, _) => {if(_result is not null)CopyResult();else _=StartCompressionAsync();}; folder.Click += (_, _) => _context.OpenClipsFolder();
        _close.Click += (_, _) => { if (!_operation.IsCompleted) RequestCancel(); else Close(); };
        _preview.CopyRequested += CopyResult; _preview.FileDrop = CreateFileDropData;
        _preview.TransferFailed += error => TransferError(error);
        _preview.TransferEnded += () =>
        {
            if (_closeWhenDone && _operation.IsCompleted && !IsDisposed && IsHandleCreated)
                BeginInvoke(() => { if (!IsDisposed) Close(); });
        };
        Resize += (_, _) => _preview.RefreshAnimationState();
        VisibleChanged += (_, _) => _preview.RefreshAnimationState();
        Shown += (_, _) => WindowDpiLayout.Fit(this, Screen.FromControl(this).WorkingArea, MinimumSize);
        if(initialOptions is{} options)
        {
            options.Validate();
            _quality.SelectedIndex=options.Quality;if (!automatic) _limit.Value=options.LimitMb;_destination.SelectedIndex=automatic ? 0 : options.Native?2:options.Discord?0:options.LimitMb==100?1:3;
        }
        if (shareOriginal && _edits is null)
        {
            _result = new VideoExportResult(_source, _sourceBytes, Reencoded: false, Encoder: "Original");
            _resultMaximum = long.MaxValue;
            _preview.ShowResult(_sourceBytes, "Original quality");
            _start.Text = "Copy file";
            _start.WithIcon("\uE8C8");
            _start.Emphasized = true;
            _start.Enabled = true;
            _status.Text = $"Ready · {_sourceBytes / 1_000_000d:F2} MB · original quality. Drag the preview or copy the file.";
            _layout.RowStyles[4].Height = 0;
            _progress.Visible = false;
            AcceptButton = _start;
        }
        else
        {
            SettingsChanged(); InvalidateResult(); UpdateHint();
        }
        _optionsReady=PrepareOptionsAsync(initialOptions?.FrameRate??240);
    }


    private long EncodeTarget()
    {
        return ShareUploadLimit.TargetBytes(MaximumBytes);
    }

    private bool UsesUploadPreset => _destination.SelectedIndex is 0 or 1;
    private bool FillUploadBudget => UsesUploadPreset && _quality.SelectedIndex == _quality.Items.Count - 1
        && Equals(_frameRate.SelectedItem, _frameRate.Items.FirstOrDefault());


    private int _audioTracks;
    private void SelectSourceMaximum()
    {
        _quality.SelectedIndex = _quality.Items.Count - 1;
        _frameRate.SelectedItem = _frameRate.Items.Cast<int>().Max();
    }

    private void UpdateHint()
    {
        if(Native){_hint.Text=$"Original · {_sourceBytes/1_000_000d:0.#} MB";_sizeEstimate.Value=100;_sizeEstimate.AccessibleDescription=_hint.Text;return;}
        if(_metadata is null || _quality.SelectedIndex < 0){_hint.Text="Reading clip…";return;}
        try
        {
            var target=EncodeTarget();
            var tracks=Mp4Transcoder.SharedTracks(target,_metadata.Duration,_audioTracks);
            var bitrate=Mp4Transcoder.VideoBitrate(target,_metadata.Duration,true,SelectedQuality, tracks, fillBudget:FillUploadBudget, maximumFrameRate:SelectedFrameRate);
            var bytes=Math.Min(target,(long)((bitrate+Mp4Transcoder.AudioBits(tracks))*_metadata.Duration.TotalSeconds/8+64_000));
            _hint.Text=$"About {bytes/1_000_000d:0.00} MB of the {MaximumBytes/1_000_000d:0.#} MB limit";
            _sizeEstimate.Value=(int)Math.Clamp(bytes*100d/MaximumBytes,0,100);
            _sizeEstimate.AccessibleDescription=_hint.Text;
        }
        catch(ArgumentException){_hint.Text="Trim the clip or choose a larger size limit.";_sizeEstimate.Value=0;}
    }
    private async Task<bool> PrepareOptionsAsync(int preferredRate)
    {
        _start.Enabled=false;
        try
        {
            var (metadata,tracks)=await Task.Run(()=>(ClipMediaAnalysis.ReadMetadata(_source,CancellationToken.None),ClipAudioLayout.Read(_source)?.Tracks.Count??0));
            if(IsDisposed||Disposing)return false;
            if (_edits is { } edits) metadata = metadata with { Duration = TimeSpan.FromSeconds(edits.Seconds), Height = (int)Math.Round(metadata.Height * edits.PictureHeight) };
            _metadata=metadata;_audioTracks=tracks;
            var requestedQuality=_quality.SelectedIndex;
            var maximumQuality=metadata.Height>=2160?4:metadata.Height>=1440?3:metadata.Height>=1080?2:metadata.Height>=720?1:0;
            _quality.SetOptions(new[]{"480p","720p","1080p","1440p","2160p"}.Take(maximumQuality+1));
            if (Native) requestedQuality=maximumQuality;
            _quality.SelectedIndex=Math.Clamp(requestedQuality,0,_quality.Items.Count-1);

            var sourceRate=(int)Math.Clamp(Math.Round(metadata.FrameRate),1,240);
            var choices=new[]{sourceRate,60,55,30}.Where(rate=>rate<=sourceRate).Distinct().OrderDescending().Cast<object>().ToArray();
            _frameRate.SetOptions(choices);
            _frameRate.SelectedItem=choices.Cast<int>().Where(rate=>rate<=preferredRate).DefaultIfEmpty(sourceRate).Max();
            if (UsesUploadPreset || Native) SelectSourceMaximum();
            if (_shareOriginal)
            {
                _start.Enabled = true;
                if (_edits is null)
                {
                    _preview.SetDetails(_sourceBytes, $"{metadata.Width} × {metadata.Height} · {metadata.FrameRate:0.##} FPS");
                    await LoadThumbnailAsync(_source, CancellationToken.None);
                }
                else
                {
                    _ = StartCompressionAsync();
                }
                return true;
            }
            _start.Enabled=true;UpdateHint();return true;
        }
        catch(Exception error){if(!IsDisposed){_context.ReportUiError("share_metadata_failed",error);_status.Text="Could not read this clip.";}return false;}
    }
    private void InvalidateResult()
    {
        if (_shareOriginal && _edits is null) return;
        _result = null; _start.Emphasized = true;
        _start.Text = StartText;_start.WithIcon(AppIcons.ShareBox); _close.Text = "Done"; _preview.Reset(); _progress.Value = 0;
        _layout.RowStyles[4].Height=18*DeviceDpi/96f;_progress.Visible=true;
        _status.Text = _edits is not null ? "Your edits are included. Your original stays untouched." : $"Original: {_sourceBytes / 1_000_000.0:F2} MB. Your original stays untouched.";
        AcceptButton = _start;
    }
    private string StartText => CopyWhenReady || _automatic ? "Compress and copy" : "Compress";
    internal Task StartCompressionAsync()
    {
        if (_operation.IsCompleted && _result is null) _operation = RunAsync();
        return _operation;
    }
    private void RequestCancel()
    { _cancel?.Cancel(); _status.Text = "Cancelling… Your original is kept."; _close.Enabled = false; }
    private async Task RunAsync()
    {
        if(!await _optionsReady||IsDisposed)return;
        var version = ++_progressVersion; _compressing = true;
        _cancel?.Dispose(); _cancel = new CancellationTokenSource();
        InvalidateResult(); _preview.BeginBake();
        _progress.Visible=true;_layout.RowStyles[4].Height=18*DeviceDpi/96f;
        _start.Enabled = _quality.Enabled = _destination.Enabled = _frameRate.Enabled = false;
        if (!_automatic) _limit.Enabled = false;
        _close.Text = "Cancel"; _status.Text = "Preparing your share copy…";
        var maximum = MaximumBytes; var target = Native ? long.MaxValue : EncodeTarget(); var quality = SelectedQuality;
        try
        {
            var first = 0;
            if (_edits is { } edits)
            {
                first = 45;
                if (PreparedInput is null)
                {
                    _status.Text = "Adding your edits…";
                    var preparing = new Progress<int>(percent =>
                    {
                        if (IsDisposed || !_compressing || version != _progressVersion || PreparedInput is not null) return;
                        var overall = Math.Clamp(percent, 0, 100) * first / 100; _progress.Value = overall; _preview.SetProgress(overall); _status.Text = $"Adding your edits · {overall}%";
                    });
                    PreparedInput = await edits.Render(preparing, _cancel.Token); _cancel.Token.ThrowIfCancellationRequested();
                    _source = PreparedInput; _temporarySource = true;
                }
            }
            var progress = new Progress<VideoExportProgress>(value =>
            {
                if (IsDisposed || !_compressing || version != _progressVersion) return;
                var overall = Math.Min(99, first + value.Percent * (100 - first) / 100); _progress.Value = overall; _preview.SetProgress(overall);
                _status.Text = $"{(Native?"Preparing native copy":"Compressing")} · {overall}%" + (value.Attempt > 1 ? $" · size adjustment {value.Attempt}/3" : "");
            });
            _result = Native
                ? await (_temporarySource ? _context.ShareNativeTemporaryAsync(_source, progress, _cancel.Token) : _context.ShareNativeAsync(_source, progress, _cancel.Token))
                : await (_temporarySource
                    ? _context.CompressTemporaryAsync(_source, target, progress, _cancel.Token, quality, SelectedFrameRate, fillBudget: FillUploadBudget)
                    : _context.CompressAsync(_source, target, progress, _cancel.Token, quality, SelectedFrameRate, fillBudget: FillUploadBudget));
            // Stop queued progress before the ready state or thumbnail await.
            _compressing = false; _resultMaximum = target; _progress.Value = 100;
            var output=await Task.Run(()=>ClipMediaAnalysis.ReadMetadata(_result.Path,_cancel.Token),_cancel.Token);
            var outputProfile=$"{output.Width} × {output.Height} · {output.FrameRate:0.##} FPS";
            _preview.ShowResult(_result.Bytes, outputProfile);
            _status.Text = Native?$"Ready · {_result.Bytes/1_000_000d:F2} MB · original quality. Drag the preview or copy the file.":$"{(_result.Reencoded ? "Ready" : "Already fits")} · {_result.Bytes / 1_000_000.0:F2} MB of {maximum / 1_000_000m:0.##} MB. Drag the preview or copy the file.";
            _start.Text="Copy file";_start.WithIcon("\uE8C8");_start.Emphasized=true;
            await LoadThumbnailAsync(_result.Path, _cancel.Token);
            if(CopyWhenReady&&!_closeWhenDone)CopyResult();
        }
        catch (OperationCanceledException) { _status.Text = "Compression cancelled. Original kept."; }
        catch (Exception error) { _context.ReportUiError("clip_compression_failed", error);

            _status.Text = $"Could not compress: {error.Message}"; }
        finally
        {
            _compressing = false; _preview.StopBake();
            _start.Enabled = _quality.Enabled = _destination.Enabled = _frameRate.Enabled = _close.Enabled = true;
            if (!_automatic) _limit.Enabled = true;
            _quality.Enabled=!Native;
            _frameRate.Enabled=!Native;
            _start.Text = _result is null ? StartText : "Copy file"; _close.Text = "Done";
            AcceptButton = _start;
            if (_closeWhenDone) { _allowClose = true; Close(); }
        }
    }
    private async Task LoadThumbnailAsync(string path, CancellationToken token)
    {
        Bitmap? bitmap = null;
        try
        {
            var thumbnail = await Task.Run(() => ClipMediaAnalysis.Thumbnail(path, token, maximumWidth: 1280), token);
            token.ThrowIfCancellationRequested();
            bitmap = new Bitmap(thumbnail.Width, thumbnail.Height, PixelFormat.Format32bppRgb);
            var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { for (var row = 0; row < bitmap.Height; row++) Marshal.Copy(thumbnail.Bgra, row * bitmap.Width * 4, bits.Scan0 + row * bits.Stride, bitmap.Width * 4); }
            finally { bitmap.UnlockBits(bits); }
            _preview.SetThumbnail(bitmap); bitmap = null;
            _preview.SetDetails(_result!.Bytes, $"{thumbnail.Metadata.Width} × {thumbnail.Metadata.Height}");
        }
        catch (OperationCanceledException) { } // Completed files remain shareable without a thumbnail.
        catch (Exception error) { _context.ReportUiError("share_thumbnail_failed", error); }
        finally { bitmap?.Dispose(); }
    }
    internal DataObject CreateFileDropData()
    {
        if (_result is null) throw new InvalidOperationException("Create a share copy first.");
        var path = new ClipLibrary(_context.ClipsDirectory).ValidatePath(_result.Path);
        path = WindowsStorage.ResolveFile(path);
        var bytes = new FileInfo(path).Length;
        if (bytes <= 0 || bytes != _result.Bytes || bytes > _resultMaximum) throw new IOException("The file changed since compression. Create a new share copy.");
        var data = new DataObject(); data.SetFileDropList(new StringCollection { path });
        data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        return data;
    }
    private void CopyResult()
    {
        try { Clipboard.SetDataObject(CreateFileDropData(), copy: true); _status.Text = _shareOriginal ? "File copied. Paste anywhere with Ctrl+V." : "File copied. Paste in Discord with Ctrl+V, then choose when to send."; }
        catch (Exception error) { TransferError(error); }
    }
    private void TransferError(Exception error)
    { _context.ReportUiError("share_clip_failed", error); _status.Text = error.Message; }
    internal async Task CancelAndWaitAsync()
    {
        _cancel?.Cancel(); _preview.CancelTransfer();
        await Task.WhenAll(_operation, _preview.TransferCompletion);
        if (!IsDisposed) Close();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_preview.Dragging)
        {
            e.Cancel = true; _closeWhenDone = true; _preview.CancelTransfer();
        }
        if (!_allowClose && !_operation.IsCompleted) { e.Cancel = true; _closeWhenDone = true; RequestCancel(); }
        base.OnFormClosing(e);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); WindowTheme.SheetFrame(this); }
    protected override void Dispose(bool disposing) { if (disposing) { _cancel?.Dispose(); _brandIcon.Dispose(); } base.Dispose(disposing); }
}
