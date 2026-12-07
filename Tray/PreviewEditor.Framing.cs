using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly ModernSlider _zoomAmount = new() { Name = "MagnifySlider", Minimum = 100, Maximum = 400, Value = 100, Width = 136, AccessibleName = "Video zoom percent" };
    private readonly NumericUpDown _zoomPercent = new ModernNumberBox { Name = "MagnifyPercent", Minimum = 100, Maximum = 400, Value = 100, Increment = 5, Width = 76, AccessibleName = "Zoom percent" };
    private readonly NumericUpDown _centerX = Coordinate("FrameCenterX", "Horizontal framing centre"), _centerY = Coordinate("FrameCenterY", "Vertical framing centre");
    private readonly ModernComboBox _cropAspect = new() { Name = "CropAspect", Width = 236, AccessibleName = "Crop aspect ratio" };
    private readonly Label _framingDetails = Copy("");
    private readonly FlowLayoutPanel _framingControls = Column();
    private readonly RoundedButton _resetEdits = new("Reset edits…") { Name = "ResetAllEdits", AutoSize = false, Dock = DockStyle.Fill, Height = 38, AccessibleDescription = "Reset trim, crop, magnification, audio and captions. Confirmation required." };
    private bool _syncingFraming;

    private static NumericUpDown Coordinate(string name, string description) => new ModernNumberBox
        { Name = name, Minimum = 0, Maximum = 100, Value = 50, DecimalPlaces = 1, Increment = 1, Width = 70, AccessibleName = description + " percent" };

    private void BuildFramingControls()
    {
        _framingControls.Controls.Add(Copy("Centre position (%)"));
        _framingControls.Controls.Add(Row(new GlassLabel { Text = "X", AutoSize = true }, _centerX, new GlassLabel { Text = "Y", AutoSize = true }, _centerY));
        var center = new RoundedButton("Centre frame") { Name = "CenterVideoFrame" };
        center.Click += (_, _) => SetFrameCenter(.5, .5);
        _framingControls.Controls.Add(center); _framingControls.Controls.Add(_framingDetails); _tools.Controls.Add(_framingControls);
        _zoomAmount.ValueChanged += (_, _) => { if (!_syncingFraming) _preview.SetMagnification(_zoomAmount.Value / 100.0); };
        _zoomPercent.ValueChanged += (_, _) => { if (!_syncingFraming) _preview.SetMagnification((double)_zoomPercent.Value / 100); };
        _centerX.ValueChanged += (_, _) => { if (!_syncingFraming) SetFrameCenter((double)_centerX.Value / 100, (double)_centerY.Value / 100); };
        _centerY.ValueChanged += (_, _) => { if (!_syncingFraming) SetFrameCenter((double)_centerX.Value / 100, (double)_centerY.Value / 100); };
        _resetEdits.WithIcon("\uE75C");
        _resetEdits.Click += (_, _) =>
        {
            if (Busy || _preview.LoadedPath is null) return;
            using var confirmation = new ResetEditsDialog { TopMost = FindForm()?.TopMost == true };
            if (confirmation.ShowDialog(FindForm()) == DialogResult.Yes) { FlushHistory(); Reset(); UpdateShareOptions(new SharingPreset("Discord free")); RecordEdit(); _frameHidden = false; SyncOnVideo(); }
        };
    }

    private void BuildCropPresets(FlowLayoutPanel fields)
    {
        _cropAspect.Items.AddRange(["Free crop", "Original ratio", "Landscape · 16:9", "Portrait · 9:16", "Square · 1:1", "Classic · 4:3"]); _cropAspect.SelectedIndex = 0;
        fields.Controls.Add(_cropAspect); fields.Controls.Add(Copy("Drag edges to crop; drag inside to move."));
        _cropAspect.SelectedIndexChanged += (_, _) => { if (!_syncingFraming) ApplyCropShape(); };
    }
    // Choosing the shape that is already chosen restores its full size.
    private void ChooseCropShape(int index) { if (_cropAspect.SelectedIndex == index) ApplyCropShape(); else _cropAspect.SelectedIndex = index; }
    private void ApplyCropShape()
    {
        var size = _preview.SourceSize; if (size.Width < 16 || size.Height < 16) return;
        double? ratio = _cropAspect.SelectedIndex switch { 1 => size.Width / (double)size.Height, 2 => 16d / 9, 3 => 9d / 16, 4 => 1, 5 => 4d / 3, _ => null };
        _preview.CropAspect = ratio;
        // Undo sets the shape first and then its own frame.
        if (ratio is { } value && !_applyingHistory) ApplyFrame(_cropAspect.SelectedIndex == 1 ? new VideoCrop() : VideoFraming.Largest(_preview.Crop, value, size.Width, size.Height));
    }
    private void SetFrameCenter(double x, double y) => ApplyFrame(VideoFraming.Center(_preview.Crop, x, y));
    private void ApplyFrame(VideoCrop crop)
    {
        if (_preview.LoadedPath is null || Busy) return;
        var size = _preview.SourceSize;
        try { crop.Pixels(size.Width, size.Height); _preview.SetCrop(crop); _status.Text = ""; }
        catch (ArgumentException error) { _status.Text = error.Message; SyncFramingControls(); }
    }
    private void ApplyCropFields()
    {
        var crop = new VideoCrop((double)_crop[0].Value / 100, (double)_crop[1].Value / 100, (double)_crop[2].Value / 100, (double)_crop[3].Value / 100);
        var size = _preview.SourceSize;
        try
        {
            crop.Pixels(size.Width, size.Height);
            if (_preview.CropAspect is { } ratio) crop = VideoFraming.Aspect(crop, ratio, size.Width, size.Height);
            _preview.SetCrop(crop); _drawCrop.Checked = true; _status.Text = "";
        }
        catch (ArgumentException error) { _status.Text = error.Message; }
    }
    private void SyncFramingControls()
    {
        _syncingFraming = true;
        try
        {
            var crop = _preview.Crop; var loaded = _preview.LoadedPath is not null && _preview.Duration > TimeSpan.Zero;
            _zoomAmount.Enabled = _zoomPercent.Enabled = _framingControls.Enabled = _drawCrop.Enabled = _cropAspect.Enabled = loaded && !Busy;
            _resetEdits.Enabled = loaded && !Busy;
            _zoomAmount.Maximum = (int)Math.Floor(_preview.MaximumMagnification * 100); _zoomPercent.Maximum = _zoomAmount.Maximum;
            _zoomAmount.Value = Math.Clamp((int)Math.Round(_preview.Magnification * 100), 100, _zoomAmount.Maximum);
            _zoomPercent.Value = _zoomAmount.Value;
            _centerX.Value = Math.Clamp((decimal)((crop.Left + crop.Right) * 50), 0, 100);
            _centerY.Value = Math.Clamp((decimal)((crop.Top + crop.Bottom) * 50), 0, 100);
            var size = _preview.SourceSize;
            _cropSize.Value = loaded && VideoFraming.Valid(crop) ? $"{(crop.Right - crop.Left) * size.Width:0} × {(crop.Bottom - crop.Top) * size.Height:0}" : "–";
            _framingDetails.Text = loaded && VideoFraming.Valid(crop) ? $"Framing: {(crop.Right - crop.Left) * size.Width:0} × {(crop.Bottom - crop.Top) * size.Height:0} px" : "Open a video to adjust its framing.";
        }
        finally { _syncingFraming = false; }
    }
}
