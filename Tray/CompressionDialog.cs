using System.Collections.Specialized;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class CompressionDialog : Form
{
    private readonly TrayApplicationContext _context;
    private readonly string _source;
    private readonly long _sourceBytes;
    private readonly bool _automatic;
    private readonly bool _temporarySource;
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
    private readonly ExportProgressBar _progress = new() { Dock = DockStyle.Fill };
    private readonly CompressionPreview _preview = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 10) };
    private readonly Label _hint = new() { Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary };
    private readonly Label _status = new() { Text = "Ready to compress. Your original stays untouched.", Dock = DockStyle.Fill, AccessibleName = "Compression status" };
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
    private bool Native => !_automatic && _destination.SelectedIndex == 2;
    private long MaximumBytes => Native?long.MaxValue: _destination.SelectedIndex == 0 ? ShareUploadLimit.DiscordFreeBytes : (_automatic || _destination.SelectedIndex == 1) ? 100_000_000 : checked((long)_limit.Value * 1_000_000);
    private CompressionQuality SelectedQuality => (CompressionQuality)_quality.SelectedIndex;
    internal SharingPreset Options => new SharingPreset("Current",_quality.SelectedIndex,_destination.SelectedIndex==1?100:_limit.Value,_destination.SelectedIndex==0,Native:Native,FrameRate:SelectedFrameRate);

    internal CompressionDialog(TrayApplicationContext context, SavedClip clip,SharingPreset? initialOptions=null, bool automatic = false, bool temporarySource = false)
    {
        _automatic = automatic;
        _temporarySource = temporarySource;
        _context = context; _source = clip.Path; _sourceBytes = clip.Bytes; Icon = _brandIcon;
        Text = automatic ? "Compress Clip for Discord" : "Compress Clip"; ClientSize = new Size(760, 688); MinimumSize = new Size(736, 728);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false; AutoScaleMode = AutoScaleMode.Dpi;
        var layout = _layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 8 };
        var heights=new[]{42,104,44,0,18,42,0,52};
        for(var row=0;row<heights.Length;row++)
            layout.RowStyles.Add(new RowStyle(row==3?SizeType.Percent:SizeType.Absolute,row==3?100:heights[row]));
        layout.Controls.Add(new GlassLabel{Text=Text,Font=new Font(UiFonts.Family,18,FontStyle.Bold),Dock=DockStyle.Fill,Margin=Padding.Empty},0,0);
        var settings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38)); settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 24)); settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        settings.Controls.Add(new Label { Text = "Compression size", Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary }, 0, 0);
        settings.Controls.Add(new Label { Text = "Resolution", Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary }, 1, 0);
        settings.Controls.Add(new Label { Text = "Frame rate", Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary }, 2, 0);
        settings.Controls.Add(_frameRate, 2, 1);
        _frameRate.FormatItem=item=>$"{item} FPS";_frameRate.SetOptions([30,60]); _frameRate.SelectedItem=60;

        _limit.AccessibleName="Custom compression size in megabytes";
        _destination.Dock=DockStyle.Top;_destination.Height=40;_limit.Dock=DockStyle.Fill;
        _quality.Dock=_frameRate.Dock=DockStyle.Top;_quality.Height=_frameRate.Height=40;
        var customLimit=new GlassPanel{Dock=DockStyle.Bottom,Height=28,Visible=false};
        customLimit.Controls.Add(_limit);
        customLimit.Controls.Add(new GlassLabel{Text="MB",Dock=DockStyle.Right,Width=32,TextAlign=ContentAlignment.MiddleRight});
        var destinationHost=new GlassPanel{Dock=DockStyle.Fill,Margin=new Padding(0,0,6,0)};
        destinationHost.Controls.AddRange([_destination,customLimit]);
        _frameRate.Margin=new Padding(6,0,0,0);
        var qualityHost=new GlassPanel{Dock=DockStyle.Fill,Margin=new Padding(6,0,6,0)};qualityHost.Controls.Add(_quality);
        settings.Controls.Add(destinationHost, 0, 1); settings.Controls.Add(qualityHost, 1, 1);
        _limit.Visible = false; _destination.SetOptions(["20 MB", "100 MB", "Original", "Custom"]);
        _quality.SetOptions(["480p", "720p", "1080p", "1440p", "2160p"]);
        _destination.SelectedIndex = automatic ? 0 : 2; _quality.SelectedIndex = 4;
        var estimate=new GlassPanel{Dock=DockStyle.Fill,Margin=Padding.Empty};
        estimate.Controls.Add(_hint);estimate.Controls.Add(_sizeEstimate);
        if (automatic)
        {
            _destination.AccentTint = _quality.AccentTint = _frameRate.AccentTint = DiscordBrand.Blurple;
            _start.AccentTint = _close.AccentTint = _progress.AccentTint = _sizeEstimate.AccentTint = _preview.AccentTint = DiscordBrand.Blurple;
            layout.RowStyles[1].Height = 142;
            var limits = new GlassLayout { Dock = DockStyle.Top, Height = 136, RowCount = 4, ColumnCount = 2 };
            limits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            limits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            limits.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            limits.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            limits.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            limits.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            limits.Controls.Add(new GlassLabel { Text = "Discord upload limit", Dock = DockStyle.Fill }, 0, 0);
            _destination.Dock = DockStyle.Fill;
            limits.Controls.Add(_destination, 0, 1);
            limits.SetColumnSpan(_destination, 2);
            _destination.TrailingIcon = index => index == 0
                ? (graphics, bounds, color) => DiscordBrand.Draw(graphics, bounds, color)
                : DiscordBrand.DrawNitroBadge;
            _destination.SetOptions(["20 MB · Discord Free", "100 MB · Boosted Discord server"]);
            _destination.SelectedIndex = 0;
            limits.Controls.Add(new GlassLabel { Text = "Resolution", Dock = DockStyle.Fill }, 0, 2);
            limits.Controls.Add(new GlassLabel { Text = "Frame rate", Dock = DockStyle.Fill }, 1, 2);
            _quality.Dock = _frameRate.Dock = DockStyle.Fill;
            limits.Controls.Add(_quality, 0, 3);
            limits.Controls.Add(_frameRate, 1, 3);
            layout.Controls.Add(limits, 0, 1);
            settings.Dispose();
        }
        if (!automatic) layout.Controls.Add(settings, 0, 1);
        layout.Controls.Add(estimate, 0, 2);
        layout.Controls.Add(_preview, 0, 3); layout.Controls.Add(_progress, 0, 4); layout.Controls.Add(_status, 0, 5);
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        var folder = new RoundedButton("Open clips folder").WithIcon("\uE8B7", only: true);
        if (automatic) folder.AccentTint = DiscordBrand.Blurple;
        foreach (var button in new[] { _start, folder, _close }) { button.AutoSize = false; button.Dock = DockStyle.Fill; actions.Controls.Add(button); }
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
        Shown += (_, _) => WindowDpiLayout.Fit(this, Screen.FromControl(this).WorkingArea, new Size(736, 728));
        if(initialOptions is{} options)
        {
            options.Validate();
            _quality.SelectedIndex=options.Quality;if (!automatic) _limit.Value=options.LimitMb;_destination.SelectedIndex=automatic ? 0 : options.Native?2:options.Discord?0:options.LimitMb==100?1:3;
        }
        SettingsChanged(); InvalidateResult(); UpdateHint();
        _optionsReady=PrepareOptionsAsync(initialOptions?.FrameRate??240);
    }


    private long EncodeTarget()
    {
        return ShareUploadLimit.TargetBytes(MaximumBytes);
    }

    private bool UsesUploadPreset => _destination.SelectedIndex is 0 or 1;
    private bool FillUploadBudget => UsesUploadPreset && _quality.SelectedIndex == _quality.Items.Count - 1
        && Equals(_frameRate.SelectedItem, _frameRate.Items.FirstOrDefault());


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
            var bitrate=Mp4Transcoder.VideoBitrate(target,_metadata.Duration,true,SelectedQuality, fillBudget:FillUploadBudget, maximumFrameRate:SelectedFrameRate);
            var bytes=Math.Min(target,(long)((bitrate+96_000)*_metadata.Duration.TotalSeconds/8+64_000));
            _hint.Text=$"Target up to {MaximumBytes/1_000_000d:0.#} MB · encoder estimate {bytes/1_000_000d:0.00} MB";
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
            var metadata=await Task.Run(()=>ClipMediaAnalysis.ReadMetadata(_source,CancellationToken.None));
            if(IsDisposed||Disposing)return false;
            _metadata=metadata;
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
            _start.Enabled=true;UpdateHint();return true;
        }
        catch(Exception error){if(!IsDisposed){_context.ReportUiError("share_metadata_failed",error);_status.Text="Could not read this clip.";}return false;}
    }
    private void InvalidateResult()
    {
        _result = null; _start.Emphasized = true;
        _start.Text = "Compress";_start.WithIcon(AppIcons.ShareBox); _close.Text = "Done"; _preview.Reset(); _progress.Value = 0;
        _layout.RowStyles[4].Height=18*DeviceDpi/96f;_progress.Visible=true;
        _status.Text = $"Original: {_sourceBytes / 1_000_000.0:F2} MB. Your original stays untouched.";
        AcceptButton = _start;
    }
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
            var progress = new Progress<VideoExportProgress>(value =>
            {
                if (IsDisposed || !_compressing || version != _progressVersion) return;
                _progress.Value = Math.Min(99, value.Percent); _preview.SetProgress(value.Percent);
                _status.Text = $"{(Native?"Preparing native copy":"Compressing")} · {Math.Min(99, value.Percent)}%" + (value.Attempt > 1 ? $" · size adjustment {value.Attempt}/3" : "");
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
            _status.Text=outputProfile+" · "+_status.Text;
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
            _start.Text = _result is null ? "Compress" : "Copy file"; _close.Text = "Done";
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
        try { Clipboard.SetDataObject(CreateFileDropData(), copy: true); _status.Text = "File copied. Paste in Discord with Ctrl+V, then choose when to send."; }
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
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
    protected override void Dispose(bool disposing) { if (disposing) { _cancel?.Dispose(); _brandIcon.Dispose(); } base.Dispose(disposing); }
}
