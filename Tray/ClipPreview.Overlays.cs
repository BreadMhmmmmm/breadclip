using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Media;
using InstantReplay.Poc.Encoding;
using Canvas = System.Windows.Controls.Canvas;
using Rectangle = System.Windows.Shapes.Rectangle;
using WpfRect = System.Windows.Rect;

namespace InstantReplay.Tray;

// Words and hidden areas, shown as they will be saved.
internal sealed partial class ClipPreview
{
    private sealed class Words(ClipPreview owner) : System.Windows.FrameworkElement
    {
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing); var frame = owner.TextFrame; if (frame.IsEmpty) return;
            drawing.PushClip(new RectangleGeometry(frame)); foreach (var (text, opacity) in owner._shownTexts) TextPainter.Draw(drawing, text, frame, opacity); drawing.Pop();
        }
    }
    private Words? _words;
    private Canvas? _covers;
    private IReadOnlyList<TextSection> _texts = [];
    private IReadOnlyList<BlurSection> _blurs = [];
    private (TextSection Text, double Opacity)[] _shownTexts = [];
    private WpfRect _shownFrame = WpfRect.Empty;
    private bool _writing;
    // While words are being edited they are fully visible, also at the start and end of a fade.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Writing { get => _writing; set { if (_writing == value) return; _writing = value; UpdateOverlays(); } }
    internal IReadOnlyList<TextSection> ShownTexts => _shownTexts.Select(shown => shown.Text).ToArray();

    // The finished picture. While the crop frame is open that is the part inside it.
    internal WpfRect TextFrame
    {
        get
        {
            var picture = PictureArea; if (picture.IsEmpty || !CropMode) return picture; var crop = Crop;
            return new(picture.X + picture.Width * crop.Left, picture.Y + picture.Height * crop.Top, picture.Width * (crop.Right - crop.Left), picture.Height * (crop.Bottom - crop.Top));
        }
    }
    internal void SetOverlays(IReadOnlyList<TextSection> texts, IReadOnlyList<BlurSection> blurs)
    {
        _texts = texts; _blurs = blurs; if (texts.Count + blurs.Count > 0) EnsureWpfHost(); UpdateOverlays();
    }
    private void UpdateOverlays()
    {
        if (_videoLayers is null || _videoPlane is null || _media is null || _crop is null) return;
        var at = Position.TotalSeconds;
        if (_texts.Count > 0 && _words is null) { _words = new(this) { IsHitTestVisible = false }; _videoLayers.Children.Insert(_videoLayers.Children.IndexOf(_captionBadge), _words); }
        if (_words is not null)
        {
            var still = _writing && !_playing;
            var shown = !_ready ? [] : _texts.Select(text => (text, still && at >= text.Start - .001 && at <= text.End + .001 ? 1 : text.OpacityAt(at))).Where(text => text.Item2 > 0).ToArray(); var frame = TextFrame;
            if (frame != _shownFrame || !shown.SequenceEqual(_shownTexts)) { _shownTexts = shown; _shownFrame = frame; _words.InvalidateVisual(); }
        }
        if (_blurs.Count > 0 && _covers is null) { _covers = new() { IsHitTestVisible = false }; _videoPlane.Children.Add(_covers); }
        if (_covers is null) return;
        var video = VideoFraming.Fit(_videoLayers.ActualWidth, _videoLayers.ActualHeight, _crop.VideoWidth, _crop.VideoHeight);
        while (_covers.Children.Count < _blurs.Count) _covers.Children.Add(new Rectangle());
        for (var i = 0; i < _covers.Children.Count; i++)
        {
            var cover = (Rectangle)_covers.Children[i]; var blur = i < _blurs.Count && _ready && !video.IsEmpty && _blurs[i].Covers(at) ? _blurs[i] : null;
            if (blur is null) { if (cover.Visibility != System.Windows.Visibility.Collapsed) { cover.Visibility = System.Windows.Visibility.Collapsed; cover.Fill = null; cover.Effect = null; cover.Tag = null; } continue; }
            var key = (blur.Area, blur.Look, video); if (cover.Tag is ValueTuple<VideoCrop, BlurLook, WpfRect> was && was == key) continue; cover.Tag = key;
            int pixelsWide = (int)_crop.VideoWidth, pixelsHigh = (int)_crop.VideoHeight; var (left, top, right, bottom) = Nv12Overlay.Pixels(blur.Area, pixelsWide, pixelsHigh);
            var part = new WpfRect(left / (double)pixelsWide, top / (double)pixelsHigh, (right - left) / (double)pixelsWide, (bottom - top) / (double)pixelsHigh);
            Canvas.SetLeft(cover, video.X + video.Width * part.X); Canvas.SetTop(cover, video.Y + video.Height * part.Y); cover.Width = video.Width * part.Width; cover.Height = video.Height * part.Height;
            if (blur.Look == BlurLook.Solid || !VideoBlurEffect.Supported) { cover.Effect = null; cover.Fill = Solid; }
            else
            {
                if (cover.Fill is VisualBrush live) live.Viewbox = part; else cover.Fill = new VisualBrush(_media) { Viewbox = part, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
                var effect = cover.Effect as VideoBlurEffect; if (effect is null) cover.Effect = effect = new(); var (across, down) = BlurSection.Cells(right - left, bottom - top, pixelsHigh); effect.Set(across, down, blur.Look == BlurLook.Blur);
            }
            cover.Visibility = System.Windows.Visibility.Visible;
        }
    }
    private static readonly System.Windows.Media.Brush Solid = OnVideoLayer.Fill(System.Windows.Media.Color.FromRgb(5, 5, 5));
}
