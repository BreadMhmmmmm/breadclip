using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using WpfControls = System.Windows.Controls;

namespace InstantReplay.Tray;

// The editing pane while it moves. The pane is one still picture, the video stays
// live, and both are drawn together by the graphics card. The real controls wait
// underneath and are laid out once, when nothing is moving.
internal sealed class PaneStage : Form
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    private readonly WpfControls.Canvas _stage = new() { ClipToBounds = true, SnapsToDevicePixels = true };
    private readonly Wpf.Shapes.Rectangle _card = new(), _cardInner = new(), _video = new(), _bar = new(), _edge = new();
    private readonly WpfControls.Canvas _pane = new(), _content = new();
    private readonly WpfControls.Image _tools = new() { Stretch = Media.Stretch.None }, _rail = new() { Stretch = Media.Stretch.None }, _face = new() { Stretch = Media.Stretch.None };
    private readonly Media.RectangleGeometry _paneShape = new() { RadiusX = WindowTheme.PanelRadius, RadiusY = WindowTheme.PanelRadius }, _contentShape = new();
    private readonly Media.TranslateTransform _drift = new();
    private readonly Media.VisualBrush _live = new() { ViewboxUnits = Media.BrushMappingMode.Absolute, Stretch = Media.Stretch.Fill };
    private readonly ElementHost _host;
    private bool _right, _presented; private int _open, _closed, _gap; private double _aspect = 16 / 9d;
    internal bool Up { get; private set; }
    internal double Shown { get; private set; }
    // The handle keeps the look it has on the real pane.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal (double Length, Color Color) Grip { get; set; } = (44, Color.Gray);
    private Color _barColor;

    internal PaneStage()
    {
        Name = "EditorPaneStage"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        BackColor = WindowTheme.TimelineBackground; _stage.Background = Paint(WindowTheme.TimelineBackground);
        Media.RenderOptions.SetBitmapScalingMode(_tools, Media.BitmapScalingMode.NearestNeighbor); Media.RenderOptions.SetBitmapScalingMode(_rail, Media.BitmapScalingMode.NearestNeighbor);
        _video.Fill = _live; _card.RadiusX = _card.RadiusY = _edge.RadiusX = _edge.RadiusY = WindowTheme.PanelRadius; _card.StrokeThickness = _edge.StrokeThickness = 1;
        _cardInner.RadiusX = _cardInner.RadiusY = Math.Max(1, WindowTheme.PanelRadius - 6); _cardInner.StrokeThickness = 0; _bar.RadiusX = _bar.RadiusY = 2;
        _tools.RenderTransform = _drift; _content.Children.Add(_tools); _content.Clip = _contentShape; _pane.Children.Add(_face); _pane.Children.Add(_content); _pane.Children.Add(_rail); _pane.Clip = _paneShape;
        foreach (var part in new Wpf.UIElement[] { _card, _cardInner, _video, _bar, _pane, _edge }) _stage.Children.Add(part);
        _host = new ElementHost { Dock = DockStyle.Fill, Child = _stage, TabStop = false, BackColor = WindowTheme.TimelineBackground };
        Controls.Add(_host);
    }
    // Presses go to the real controls underneath, so a moving pane can still be used.
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00080000 | 0x20 | 0x80; return p; } }
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Conceal(true); }
    protected override bool ShowWithoutActivation => true;
    protected override void OnPaintBackground(PaintEventArgs e) { }
    // Form.TopMost activates the window it is set on, which would take the keyboard from the editor.
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    private void Level(bool topMost) => SetWindowPos(Handle, topMost ? -1 : -2, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    // Fully clear as well as cloaked: revealing the window that owns this one also uncloaks it.
    private void Conceal(bool hidden) { SetLayeredWindowAttributes(Handle, 0, (byte)(hidden ? 0 : 255), 2); Cloak(hidden); }
    private void Cloak(bool hidden) { var value = hidden ? 1 : 0; _ = DwmSetWindowAttribute(Handle, 13, ref value, 4); }
    private static Media.SolidColorBrush Paint(Color color) { var brush = new Media.SolidColorBrush(Media.Color.FromRgb(color.R, color.G, color.B)); brush.Freeze(); return brush; }
    private static void Place(Wpf.FrameworkElement part, double x, double y, double width, double height)
    { WpfControls.Canvas.SetLeft(part, x); WpfControls.Canvas.SetTop(part, y); part.Width = Math.Max(0, width); part.Height = Math.Max(0, height); }

    // Built ahead of the first use, so the first opening is as quick as the rest.
    internal void Prepare(Form owner, Rectangle bounds) { if (Visible || owner.WindowState == FormWindowState.Minimized) return; BackColor = _host.BackColor = WindowTheme.TimelineBackground; _stage.Background = Paint(WindowTheme.TimelineBackground); Bounds = bounds; Show(owner); Draw(); }

    internal void Raise(Form owner, Rectangle bounds, ClipPreview? preview, Control tools, EditorToolRail rail, bool right, int open, int closed, int gap, double width)
    {
        _right = right; _open = open; _closed = closed; _gap = gap; var scale = 96d / DeviceDpi; _stage.LayoutTransform = scale == 1 ? null : new Media.ScaleTransform(scale, scale);
        BackColor = _host.BackColor = WindowTheme.TimelineBackground; _stage.Background = Paint(WindowTheme.TimelineBackground);
        var cardSurface = new Media.LinearGradientBrush(
            Media.Color.FromRgb(WindowTheme.SurfaceLight.R, WindowTheme.SurfaceLight.G, WindowTheme.SurfaceLight.B),
            Media.Color.FromRgb(WindowTheme.Surface.R, WindowTheme.Surface.G, WindowTheme.Surface.B), 105);
        cardSurface.Freeze();
        _card.Fill = cardSurface; _card.Stroke = Paint(WindowTheme.BorderHover); _cardInner.Fill = Paint(WindowTheme.Surface); _edge.Stroke = Paint(WindowTheme.Border);
        // The empty pane, for the settings to fade in over.
        using (var face = new Bitmap(Math.Max(1, open), Math.Max(1, bounds.Height), System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(face)) { g.Clear(WindowTheme.Surface); WindowTheme.DrawPanel(g, new Rectangle(-1, 0, open + 2, Math.Max(1, bounds.Height - 1))); }
            _face.Source = UiTransition.Raster(face); WpfControls.Canvas.SetLeft(_face, right ? bounds.Width - open : 0);
        }
        using (var still = TransitionSurface.CaptureVisible(tools) is { } seen && tools.Parent!.ClientRectangle.Contains(tools.Bounds) ? seen : UiTransition.NativeSnapshot(tools))
            if (still is not null) _tools.Source = UiTransition.Raster(still.Image);
        WpfControls.Canvas.SetLeft(_tools, right ? bounds.Width - open : 0); PictureRail(rail, tools); Watch(preview);
        if (Bounds != bounds) Bounds = bounds; if (!Visible) Show(owner); Level(owner.TopMost);
        Move(width); Draw(); DwmFlush(); if (!_presented) { DwmFlush(); _presented = true; } Conceal(false); Up = true;
    }
    // Another tool was chosen while the pane moves.
    internal void PictureTools(Control tools) { using var still = UiTransition.NativeSnapshot(tools); if (still is not null) _tools.Source = UiTransition.Raster(still.Image); }
    internal void PictureRail(EditorToolRail rail, Control tools)
    {
        rail.Settle(); using var still = UiTransition.NativeSnapshot(rail); if (still is null) return;
        _rail.Source = UiTransition.Raster(still.Image); WpfControls.Canvas.SetLeft(_rail, (_right ? Width - tools.Width : 0) + rail.Left); WpfControls.Canvas.SetTop(_rail, rail.Top);
    }
    internal void Watch(ClipPreview? preview)
    {
        Follow(preview);
        if (preview?.LivePicture is not { } picture) { _video.Visibility = Wpf.Visibility.Collapsed; return; }
        _video.Visibility = Wpf.Visibility.Visible; if (!ReferenceEquals(_live.Visual, picture.Visual)) _live.Visual = picture.Visual;
        Aim(picture.Area);
    }
    // The video is laid out and drawn on its own. Its new place is taken up inside that
    // layout, before the drawing, so the two are never a frame apart.
    private ClipPreview? _followed; private Wpf.FrameworkElement? _layers;
    private void Follow(ClipPreview? preview)
    {
        var layers = preview?.PictureLayers; if (ReferenceEquals(layers, _layers)) return;
        if (_layers is not null) _layers.LayoutUpdated -= PictureLaidOut;
        _followed = preview; _layers = layers; if (layers is not null) layers.LayoutUpdated += PictureLaidOut;
    }
    private void PictureLaidOut(object? sender, EventArgs e) { if (_followed?.PictureArea is { IsEmpty: false, Width: > 1, Height: > 1 } area) Aim(area); }
    private void Aim(Wpf.Rect area) { if (_live.Viewbox != area) _live.Viewbox = area; _aspect = area.Width / area.Height; KeepWords(); }
    private double _pictureWidth;
    private void KeepWords() { if (_followed?.OnVideo is { } layer && _live.Viewbox.Width > 1 && _pictureWidth > 1) layer.SetShownScale(_pictureWidth * 96 / DeviceDpi / _live.Viewbox.Width); }
    internal void SyncBounds(Rectangle bounds)
    {
        if (Bounds == bounds) return;
        Bounds = bounds;
        var scale = 96d / DeviceDpi; _stage.LayoutTransform = scale == 1 ? null : new Media.ScaleTransform(scale, scale);
        var paneX = _right ? Math.Max(0, bounds.Width - _open) : 0;
        WpfControls.Canvas.SetLeft(_face, paneX);
        WpfControls.Canvas.SetLeft(_tools, paneX);
    }
    internal new void Move(double width)
    {
        Shown = width; double w = Width, h = Height; var left = _right ? w - width : 0; var inset = 10d;
        var card = _right ? new Wpf.Rect(0, 0, Math.Max(1, w - width - _gap), h) : new Wpf.Rect(width + _gap, 0, Math.Max(1, w - width - _gap), h);
        Place(_card, card.X + .25, .25, Math.Max(1, card.Width - .5), Math.Max(1, h - .5));
        Place(_cardInner, card.X + 6, 6, Math.Max(1, card.Width - 12), Math.Max(1, h - 12));
        var roomWidth = Math.Max(1, card.Width - inset * 2); var roomHeight = Math.Max(1, h - inset * 2); var picture = Math.Min(roomWidth, roomHeight * _aspect);
        Place(_video, card.X + (card.Width - picture) / 2, (h - picture / _aspect) / 2, picture, picture / _aspect); _pictureWidth = picture; KeepWords();
        var bar = Math.Min(h, Grip.Length * DeviceDpi / 96d); if (_barColor != Grip.Color) { _barColor = Grip.Color; _bar.Fill = Paint(Grip.Color); } var thick = 4 * DeviceDpi / 96d;
        var barX = (_right ? left - _gap / 2d : width + _gap / 2d) - thick / 2;
        Place(_bar, barX, (h - bar) / 2, thick, bar);
        _paneShape.Rect = new(left, 0, Math.Max(0, width), h); Place(_edge, left, 0, width, h);
        // The settings arrive with the edge: they drift the last part of the way and come into focus.
        var open = _open <= _closed ? 1 : Math.Clamp((width - _closed) / (_open - _closed), 0, 1);
        _contentShape.Rect = _right ? new(left, 0, Math.Max(0, width - _closed), h) : new(_closed, 0, Math.Max(0, width - _closed), h);
        _drift.X = (_right ? 1 : -1) * (1 - open) * 56 * DeviceDpi / 96d; _content.Opacity = Math.Clamp(open * 1.6 - .1, 0, 1);
    }
    internal void SyncSettled(Rectangle bounds, Rectangle previewBounds, Rectangle? pictureBoundsInRow, Rectangle gripBounds, int paneWidth)
    {
        SyncBounds(bounds);
        Move(paneWidth);
        Place(_card, previewBounds.X + .25, previewBounds.Y + .25, Math.Max(1, previewBounds.Width - .5), Math.Max(1, previewBounds.Height - .5));
        Place(_cardInner, previewBounds.X + 6, previewBounds.Y + 6, Math.Max(1, previewBounds.Width - 12), Math.Max(1, previewBounds.Height - 12));
        if (pictureBoundsInRow is { Width: > 1, Height: > 1 } pic)
        {
            Place(_video, pic.X, pic.Y, pic.Width, pic.Height);
            _pictureWidth = pic.Width; KeepWords();
        }
        var scale = DeviceDpi / 96d;
        var barLength = Math.Min(gripBounds.Height, Grip.Length * scale);
        var thick = 4 * scale;
        var gap = Math.Min(gripBounds.Width, _gap);
        var barLeft = gripBounds.X + (_right ? gripBounds.Width - gap : 0) + gap / 2d - 2 * scale;
        Place(_bar, barLeft, gripBounds.Y + (gripBounds.Height - barLength) / 2d, thick, barLength);
        var edgeLeft = _right ? Width - paneWidth : 0;
        _paneShape.Rect = new(edgeLeft, 0, Math.Max(0, paneWidth), Height);
        Place(_edge, edgeLeft, 0, paneWidth, Height);
    }
    // The video's own surface needs a few frames to show its new size after a layout.
    // Until it has stopped changing, follow where its picture really is.
    internal async Task SettledAsync(Func<ClipPreview?> preview, Action? syncSettled = null)
    {
        var left = 4; var area = _live.Viewbox; var done = new TaskCompletionSource(); var seen = TimeSpan.MinValue;
        void Frame(object? sender, EventArgs e) { var time = ((Media.RenderingEventArgs)e).RenderingTime; if (time == seen) return; seen = time; if (!Up) { done.TrySetResult(); return; } Watch(preview()); if (syncSettled is not null) syncSettled(); else Move(Shown); if (_live.Viewbox != area) { area = _live.Viewbox; left = 4; } if (--left <= 0) done.TrySetResult(); }
        Media.CompositionTarget.Rendering += Frame;
        try { await Task.WhenAny(done.Task, Task.Delay(250)); }
        finally { Media.CompositionTarget.Rendering -= Frame; }
    }
    internal void Draw() => _stage.Dispatcher.Invoke(static () => { }, Wpf.Threading.DispatcherPriority.Loaded);
    internal void Lower()
    {
        if (!Up) return; Up = false; DwmFlush(); Conceal(true); _followed?.OnVideo?.SetShownScale(1); Follow(null); _live.Visual = null; _tools.Source = _rail.Source = _face.Source = null;
    }
}
