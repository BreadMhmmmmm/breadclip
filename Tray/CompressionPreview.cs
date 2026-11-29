using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// One bounded thumbnail; no player, background decoder, or timer when idle.
internal sealed class CompressionPreview : Control
{
    internal Color? AccentTint;

    private readonly UiMotion _browning = new(), _reveal = new(), _imageReveal = new(), _hoverMotion = new();
    private readonly System.Windows.Forms.Timer _heat = new() { Interval = 50 };
    private readonly Stopwatch _clock = new();
    private readonly Font _title = new(UiFonts.Family, 20, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _caption = new(UiFonts.Family, 40f / 3, FontStyle.Regular, GraphicsUnit.Pixel);
    private Bitmap? _thumbnail;
    private double _cooked, _readyOpacity = 1, _imageOpacity = 1, _hover;
    private bool _baking, _ready;
    private string _details = "";
    private Point? _dragOrigin;
    private ClipDragPreview? _dragPreview;
    private bool _dragging, _cancelDrag;
    private TaskCompletionSource? _transferCompletion;
    internal bool Dragging => _dragging;
    internal Task TransferCompletion => _transferCompletion?.Task ?? Task.CompletedTask;
    internal event Action? TransferEnded;
    internal void CancelTransfer() { _cancelDrag = true; _dragPreview?.Dispose(); _dragPreview = null; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<DataObject>? FileDrop { get; set; }
    internal event Action? CopyRequested;
    internal event Action<Exception>? TransferFailed;
    internal bool Ready => _ready;
    private bool CanAnimate => Visible && FindForm() is { Visible: true, WindowState: not FormWindowState.Minimized } && UiMotion.Enabled;
    internal bool AnimationRunning => _heat.Enabled || _browning.Running || _reveal.Running || _imageReveal.Running;

    internal CompressionPreview()
    {
        Name = "CompressionPreview"; AccessibleName = "Share preview"; AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _heat.Tick += (_, _) => { if (!UiMotion.Enabled) UpdateHeat(); Invalidate(); };
    }
    internal void Reset()
    {
        CancelTransfer();
        _baking = _ready = false; _cooked = 0; _details = ""; _readyOpacity = 1;
        _thumbnail?.Dispose(); _thumbnail = null; _browning.Stop(); _reveal.Stop(); _imageReveal.Stop(); _hoverMotion.Stop(); _imageOpacity = 1;
        _hover = 0; TabStop = false; Cursor = Cursors.Default; AccessibleName = "Share preview"; AccessibleDescription = "Preview appears when compression finishes.";
        UpdateHeat(); Invalidate();
    }
    internal void BeginBake() { Reset(); _baking = true; _clock.Restart(); UpdateHeat(); Invalidate(); }
    internal void SetProgress(int percent)
    {
        var from = _cooked; var to = Math.Clamp(percent / 100.0, 0, .99);
        if (!CanAnimate) { _cooked = to; return; }
        _browning.Start(160, t => { _cooked = from + (to - from) * t; Invalidate(); });
    }
    internal void StopBake() { _baking = false; _browning.Stop(); UpdateHeat(); Invalidate(); }
    internal void ShowResult(long bytes, string details)
    {
        StopBake(); _ready = true; _cooked = 1; _details = $"{bytes / 1_000_000.0:F2} MB · {details}";
        Cursor = Cursors.Hand; TabStop = true;
        AccessibleName = "Ready to share clip";
        AccessibleDescription = _details + ". Drag this file into Discord, or press Enter to copy it. Nothing is sent automatically.";
        if (CanAnimate) _reveal.Start(160, t => { _readyOpacity = t; Invalidate(); });
        else { _readyOpacity = 1; Invalidate(); }
    }
    internal void SetDetails(long bytes, string details)
    { _details = $"{bytes / 1_000_000.0:F2} MB · {details}"; AccessibleDescription = _details + ". Drag into Discord, or press Enter to copy."; Invalidate(); }
    internal void SetThumbnail(Bitmap image)
    {
        _thumbnail?.Dispose(); _thumbnail = image;
        if (!CanAnimate) { _imageOpacity = 1; Invalidate(); return; }
        _imageReveal.Start(160, t => { _imageOpacity = t; Invalidate(); });
    }
    private void UpdateHeat()
    {
        var form = FindForm();
        _heat.Enabled = _baking && Visible && form?.Visible == true && UiMotion.Enabled && form.WindowState != FormWindowState.Minimized;
        if (!_heat.Enabled) _clock.Stop(); else if (!_clock.IsRunning) _clock.Start();
    }
    internal void RefreshAnimationState()
    {
        UpdateHeat();
        if (FindForm() is not { Visible: true, WindowState: not FormWindowState.Minimized })
        { _browning.Stop(); _reveal.Stop(); _imageReveal.Stop(); _hoverMotion.Stop(); _readyOpacity = _imageOpacity = 1; }
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e); UpdateHeat();
        if (!Visible) { _browning.Stop(); _reveal.Stop(); _imageReveal.Stop(); _hoverMotion.Stop(); _readyOpacity = _imageOpacity = 1; }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hover(1); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(0); }
    private void Hover(double to)
    {
        if (!_ready) return;
        var from = _hover; _hoverMotion.Start(140, t => { _hover = from + (to - from) * t; Invalidate(); });
    }
    protected override void OnMouseDown(MouseEventArgs e)
    { base.OnMouseDown(e); if (_ready && e.Button == MouseButtons.Left) { Focus(); _dragOrigin = e.Location; } }
    protected override void OnMouseUp(MouseEventArgs e) { _dragOrigin = null; base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { _dragOrigin = null; base.OnMouseCaptureChanged(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_ready || _dragging || _dragOrigin is not { } origin || e.Button != MouseButtons.Left || FileDrop is null) return;
        var size = SystemInformation.DragSize;
        if (new Rectangle(origin.X - size.Width / 2, origin.Y - size.Height / 2, size.Width, size.Height).Contains(e.Location)) return;
        _dragOrigin = null;
        _dragging = true; _cancelDrag = false;
        _transferCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var data = FileDrop();
            using var dragImage = CreateDragThumbnail();
            try { _dragPreview=new ClipDragPreview(dragImage,FindForm()); }
            catch(System.ComponentModel.Win32Exception) { } // The file transfer remains usable if a visual cannot be created.
            DoDragDrop(data, DragDropEffects.Copy);
        }
        catch (Exception error) { TransferFailed?.Invoke(error); }
        finally
        {
            try { _dragPreview?.Dispose(); }
            finally
            {
                _dragPreview = null; _dragging = false;
                _transferCompletion?.TrySetResult();
                if (!IsDisposed) TransferEnded?.Invoke();
            }
        }
    }
    protected override void OnQueryContinueDrag(QueryContinueDragEventArgs e)
    {
        base.OnQueryContinueDrag(e);
        if (_cancelDrag || IsDisposed || !Visible) e.Action = DragAction.Cancel;
    }
    protected override void OnGiveFeedback(GiveFeedbackEventArgs e)
    {
        base.OnGiveFeedback(e);
        ClipDragPreview.UseArrow(e);
        _dragPreview?.FollowPointer();
    }
    internal Bitmap CreateDragThumbnail() => ClipDragPreview.CreateThumbnail(_thumbnail);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_ready && (e.KeyCode is Keys.Enter or Keys.Space || e.Control && e.KeyCode == Keys.C))
        { e.Handled = e.SuppressKeyPress = true; CopyRequested?.Invoke(); }
        base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        WindowTheme.PaintCanvas(g, this, Parent?.BackColor ?? WindowTheme.Background);
        var scale = DeviceDpi / 96f; g.ScaleTransform(scale, scale);
        var w = Width / scale; var h = Height / scale;
        var bounds = new Rectangle(0, 0, (int)w - 1, (int)h - 1);
        WindowTheme.DrawPanel(g, bounds, _hover, Focused && ShowFocusCues);
        if (_ready)
        {
            var sideWidth=Math.Clamp((int)(w*.28),180,220);
            var imageBounds=new Rectangle(16,16,Math.Max(1,(int)w-sideWidth-48),Math.Max(1,(int)h-32));
            using var shape = WindowTheme.Round(imageBounds, 8);
            var saved = g.Save(); g.SetClip(shape);
            using var black = new SolidBrush(WindowTheme.MediaBackground); g.FillPath(black, shape);
            if (_thumbnail is not null)
            {
                var ratio = Math.Min(imageBounds.Width / (double)_thumbnail.Width, imageBounds.Height / (double)_thumbnail.Height);
                var iw = (int)(_thumbnail.Width * ratio); var ih = (int)(_thumbnail.Height * ratio);
                using var attributes = new System.Drawing.Imaging.ImageAttributes();
                attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)_imageOpacity });
                g.DrawImage(_thumbnail, new Rectangle(imageBounds.X + (imageBounds.Width - iw) / 2, imageBounds.Y + (imageBounds.Height - ih) / 2, iw, ih),
                    0, 0, _thumbnail.Width, _thumbnail.Height, GraphicsUnit.Pixel, attributes);
            }
            else WindowTheme.DrawText(g, "MP4", _title, imageBounds, WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            g.Restore(saved);
            var x = imageBounds.Right + 24; var width = (int)w - x - 20;
            var top = Math.Max(16, ((int)h - 164) / 2);
            var alpha = (int)(_readyOpacity * 255);
            WindowTheme.DrawText(g, "Ready to share", _title, new Rectangle(x, top, width, 32), Color.FromArgb(alpha, WindowTheme.Text), TextFormatFlags.EndEllipsis);
            WindowTheme.DrawText(g, _details, _caption, new Rectangle(x, top + 39, width, 48), Color.FromArgb(alpha, WindowTheme.Secondary), TextFormatFlags.WordBreak);
            WindowTheme.DrawText(g, "Drag into Discord", _caption, new Rectangle(x, top + 95, width, 27), Color.FromArgb(alpha, AccentTint ?? WindowTheme.Accent), TextFormatFlags.EndEllipsis);
            WindowTheme.DrawText(g, "or use Copy file below", _caption, new Rectangle(x, top + 125, width, 24), Color.FromArgb(alpha, WindowTheme.Secondary), TextFormatFlags.EndEllipsis);
            return;
        }
        var offset = Math.Max(0, ((int)h - 190) / 2);
        var bread = new Rectangle((int)w / 2 - 40, offset + 16, 80, 80);
        AppBrand.DrawBakingBread(g, bread, _cooked);
        if (_baking)
        {
            var phase = _clock.Elapsed.TotalSeconds;
            using var heat = new Pen(Color.FromArgb(105, AccentTint ?? WindowTheme.Accent), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (var i = 0; i < 3; i++)
            {
                var x = (float)(w / 2 - 15 + i * 15 + Math.Sin(phase * 2 + i) * 2);
                g.DrawBezier(heat, x, offset + 20, x - 5, offset + 13, x + 5, offset + 9, x, offset + 2);
            }
        }
        WindowTheme.DrawText(g, _baking ? "Baking your clip…" : "Ready to compress", _title,
            new Rectangle(20, offset + 111, (int)w - 40, 32), WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        WindowTheme.DrawText(g, _baking ? "Raw dough → golden toast" : "Choose a quality, then create your share copy.", _caption,
            new Rectangle(20, offset + 151, (int)w - 40, 27), WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { CancelTransfer(); _heat.Dispose(); _browning.Dispose(); _reveal.Dispose(); _imageReveal.Dispose(); _hoverMotion.Dispose(); _thumbnail?.Dispose(); _title.Dispose(); _caption.Dispose(); }
        base.Dispose(disposing);
    }
}
