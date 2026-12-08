using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using WpfControls = System.Windows.Controls;

namespace InstantReplay.Tray;

// Covers TimelineWorkspace on the GPU while dragging TimelineResizeGrip so resizing
// never runs WinForms/WPF layout or synchronous track repaints per mouse move.
internal sealed class TimelineSplitStage : Form
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    private readonly WpfControls.Canvas _stage = new() { ClipToBounds = true, SnapsToDevicePixels = true };
    private readonly Wpf.Shapes.Rectangle _card = new(), _cardInner = new(), _video = new(), _bar = new(), _grip = new(), _inspectorEdge = new();
    private readonly WpfControls.Canvas _inspectorClip = new(), _deckClip = new();
    private readonly WpfControls.Image _inspectorImage = new() { Stretch = Media.Stretch.None }, _deckImage = new() { Stretch = Media.Stretch.None };
    private readonly Media.RectangleGeometry _inspectorShape = new() { RadiusX = WindowTheme.PanelRadius, RadiusY = WindowTheme.PanelRadius };
    private readonly Media.RectangleGeometry _deckShape = new();
    private readonly Media.VisualBrush _live = new() { ViewboxUnits = Media.BrushMappingMode.Absolute, Stretch = Media.Stretch.Fill };
    private readonly ElementHost _host;

    private int _paneWidth, _gap, _gripHeight, _workspaceWidth, _workspaceHeight;
    private bool _hasInspector, _right, _presented;
    private double _aspect = 16 / 9d, _paneGripLength = 44, _pictureWidth;
    private ClipPreview? _followed;
    private Wpf.FrameworkElement? _layers;

    internal bool Up { get; private set; }

    internal TimelineSplitStage()
    {
        Name = "TimelineSplitStage";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = WindowTheme.TimelineBackground;
        _stage.Background = FillBrush(WindowTheme.TimelineBackground);
        Media.RenderOptions.SetBitmapScalingMode(_inspectorImage, Media.BitmapScalingMode.NearestNeighbor);
        Media.RenderOptions.SetBitmapScalingMode(_deckImage, Media.BitmapScalingMode.NearestNeighbor);
        _video.Fill = _live;
        _card.RadiusX = _card.RadiusY = WindowTheme.PanelRadius;
        _card.StrokeThickness = 1;
        _cardInner.RadiusX = _cardInner.RadiusY = Math.Max(1, WindowTheme.PanelRadius - 6);
        _cardInner.StrokeThickness = 0;
        _inspectorEdge.RadiusX = _inspectorEdge.RadiusY = WindowTheme.PanelRadius;
        _inspectorEdge.StrokeThickness = 1;
        _bar.RadiusX = _bar.RadiusY = 2;
        _grip.RadiusX = _grip.RadiusY = 1;
        _inspectorClip.Children.Add(_inspectorImage);
        _inspectorClip.Clip = _inspectorShape;
        _deckClip.Children.Add(_deckImage);
        _deckClip.Clip = _deckShape;
        foreach (var part in new Wpf.UIElement[] { _card, _cardInner, _video, _bar, _inspectorClip, _inspectorEdge, _grip, _deckClip })
            _stage.Children.Add(part);
        _host = new ElementHost { Dock = DockStyle.Fill, Child = _stage, TabStop = false, BackColor = WindowTheme.TimelineBackground };
        Controls.Add(_host);
    }

    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00080000 | 0x20 | 0x80; return p; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Conceal(true); }
    protected override bool ShowWithoutActivation => true;
    protected override void OnPaintBackground(PaintEventArgs e) { }

    private void Level(bool topMost) => SetWindowPos(Handle, topMost ? -1 : -2, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    private void Conceal(bool hidden) { SetLayeredWindowAttributes(Handle, 0, (byte)(hidden ? 0 : 255), 2); Cloak(hidden); }
    private void Cloak(bool hidden) { var value = hidden ? 1 : 0; _ = DwmSetWindowAttribute(Handle, 13, ref value, 4); }
    private static Media.SolidColorBrush FillBrush(Color color) { var b = new Media.SolidColorBrush(Media.Color.FromRgb(color.R, color.G, color.B)); b.Freeze(); return b; }
    private static void Place(Wpf.FrameworkElement part, double x, double y, double width, double height)
    { WpfControls.Canvas.SetLeft(part, x); WpfControls.Canvas.SetTop(part, y); part.Width = Math.Max(0, width); part.Height = Math.Max(0, height); }

    internal void Raise(Form owner, Rectangle bounds, ClipPreview? preview, Control? inspector, Control deck, bool right, int paneWidth, int gap, int gripHeight, (double Length, Color Color) paneGripBar, int timelineHeight)
    {
        _right = right;
        _paneWidth = paneWidth;
        _gap = gap;
        _gripHeight = gripHeight;
        _workspaceWidth = bounds.Width;
        _workspaceHeight = bounds.Height;
        _hasInspector = inspector is { Visible: true };
        _paneGripLength = paneGripBar.Length;

        var scale = 96d / DeviceDpi;
        _stage.LayoutTransform = scale == 1 ? null : new Media.ScaleTransform(scale, scale);
        BackColor = _host.BackColor = WindowTheme.TimelineBackground;
        _stage.Background = FillBrush(WindowTheme.TimelineBackground);

        var cardSurface = new Media.LinearGradientBrush(
            Media.Color.FromRgb(WindowTheme.SurfaceLight.R, WindowTheme.SurfaceLight.G, WindowTheme.SurfaceLight.B),
            Media.Color.FromRgb(WindowTheme.Surface.R, WindowTheme.Surface.G, WindowTheme.Surface.B), 105);
        cardSurface.Freeze();
        _card.Fill = cardSurface;
        _card.Stroke = FillBrush(WindowTheme.BorderHover);
        _cardInner.Fill = FillBrush(WindowTheme.Surface);
        _bar.Fill = FillBrush(paneGripBar.Color);
        _grip.Fill = FillBrush(WindowTheme.TimelineAccent);
        _inspectorEdge.Stroke = FillBrush(WindowTheme.Border);

        if (_hasInspector && inspector is not null)
        {
            using var still = TransitionSurface.CaptureVisible(inspector) ?? UiTransition.NativeSnapshot(inspector);
            _inspectorImage.Source = still is not null ? UiTransition.Raster(still.Image) : null;
            _inspectorClip.Visibility = _inspectorEdge.Visibility = Wpf.Visibility.Visible;
            _bar.Visibility = Wpf.Visibility.Visible;
        }
        else
        {
            _inspectorImage.Source = null;
            _inspectorClip.Visibility = _inspectorEdge.Visibility = Wpf.Visibility.Collapsed;
            _bar.Visibility = Wpf.Visibility.Collapsed;
        }

        using (var deckStill = TransitionSurface.CaptureVisible(deck) ?? UiTransition.NativeSnapshot(deck))
            _deckImage.Source = deckStill is not null ? UiTransition.Raster(deckStill.Image) : null;

        Watch(preview);
        if (Bounds != bounds) Bounds = bounds;
        if (!Visible) Show(owner);
        Level(owner.TopMost);
        Move(timelineHeight);
        _stage.Dispatcher.Invoke(static () => { }, Wpf.Threading.DispatcherPriority.Loaded);
        DwmFlush();
        if (!_presented) { DwmFlush(); _presented = true; }
        Conceal(false);
        Up = true;
    }

    internal new void Move(int timelineHeight)
    {
        var w = Math.Max(1, _workspaceWidth);
        var h = Math.Max(1, _workspaceHeight);
        var bottom = Math.Max(0, timelineHeight);
        var top = Math.Max(0, h - _gripHeight - bottom);
        var dpr = DeviceDpi / 96d;

        var previewWidth = _hasInspector ? Math.Max(1, w - _paneWidth - _gap) : w;
        var previewX = _hasInspector && !_right ? w - previewWidth : 0;
        var paneX = _right ? w - _paneWidth : 0;

        Place(_card, previewX + .25, .25, Math.Max(1, previewWidth - .5), Math.Max(1, top - .5));
        Place(_cardInner, previewX + 6, 6, Math.Max(1, previewWidth - 12), Math.Max(1, top - 12));

        var inset = 10d;
        var roomW = Math.Max(1, previewWidth - inset * 2);
        var roomH = Math.Max(1, top - inset * 2);
        var picture = Math.Min(roomW, roomH * _aspect);
        Place(_video, previewX + (previewWidth - picture) / 2, (top - picture / _aspect) / 2, picture, picture / _aspect);
        _pictureWidth = picture;
        KeepWords();

        if (_hasInspector)
        {
            Place(_inspectorClip, paneX, 0, _paneWidth, top);
            _inspectorShape.Rect = new(0, 0, Math.Max(0, _paneWidth), top);
            Place(_inspectorEdge, paneX + .25, .25, Math.Max(1, _paneWidth - .5), Math.Max(1, top - .5));

            var barH = Math.Min(top, _paneGripLength * dpr);
            var barW = 4 * dpr;
            var barX = (_right ? paneX - _gap / 2d : _paneWidth + _gap / 2d) - barW / 2d;
            Place(_bar, barX, (top - barH) / 2d, barW, barH);
        }

        var gripW = 40 * dpr;
        var gripH = Math.Max(2, 2 * dpr);
        Place(_grip, (w - gripW) / 2d, top + (_gripHeight - gripH) / 2d, gripW, gripH);

        Place(_deckClip, 0, top + _gripHeight, w, bottom);
        _deckShape.Rect = new(0, 0, w, bottom);
    }

    internal void Lower()
    {
        if (!Up) return;
        Up = false;
        Conceal(true);
        _followed?.OnVideo?.SetShownScale(1);
        Follow(null);
        _live.Visual = null;
        _inspectorImage.Source = _deckImage.Source = null;
    }

    private void Watch(ClipPreview? preview)
    {
        Follow(preview);
        if (preview?.LivePicture is not { } picture) { _video.Visibility = Wpf.Visibility.Collapsed; return; }
        _video.Visibility = Wpf.Visibility.Visible;
        if (!ReferenceEquals(_live.Visual, picture.Visual)) _live.Visual = picture.Visual;
        Aim(picture.Area);
    }

    private void Follow(ClipPreview? preview)
    {
        var layers = preview?.PictureLayers;
        if (ReferenceEquals(layers, _layers)) return;
        if (_layers is not null) _layers.LayoutUpdated -= PictureLaidOut;
        _followed = preview;
        _layers = layers;
        if (layers is not null) layers.LayoutUpdated += PictureLaidOut;
    }

    private void PictureLaidOut(object? sender, EventArgs e)
    {
        if (_followed?.PictureArea is { IsEmpty: false, Width: > 1, Height: > 1 } area) Aim(area);
    }

    private void Aim(Wpf.Rect area)
    {
        if (_live.Viewbox != area) _live.Viewbox = area;
        _aspect = area.Width / area.Height;
        KeepWords();
    }

    private void KeepWords()
    {
        if (_followed?.OnVideo is { } layer && _live.Viewbox.Width > 1 && _pictureWidth > 1)
            layer.SetShownScale(_pictureWidth * 96 / DeviceDpi / _live.Viewbox.Width);
    }
}
