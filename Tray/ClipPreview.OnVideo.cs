using System.ComponentModel;
using WpfMedia = System.Windows.Media;
using WpfRect = System.Windows.Rect;

namespace InstantReplay.Tray;

// What the on-video tools need to know about the picture and its caption.
internal sealed partial class ClipPreview
{
    private OnVideoLayer? _onVideo; internal OnVideoLayer? OnVideo => _onVideo;
    private double _filterWipe, _captionPlace = 1;
    private bool _lensOpen;
    private readonly WpfMedia.TranslateTransform _captionOffset = new();
    internal event Action? PlayingChanged;
    internal bool IsFullscreen { get; private set; }
    internal bool CropDragging => _crop?.Selecting ?? false;
    internal System.Windows.Media.Visual? PictureVisual => _media;

    // Above the caption and below the playback controls.
    internal void AddOnVideo(OnVideoLayer layer)
    {
        EnsureWpfHost(); _onVideo = layer;
        _videoLayers!.Children.Insert(_videoLayers.Children.IndexOf(_captionBadge) + 1, layer);
    }

    internal WpfRect PictureArea => _viewClip is null || _videoPlane is null || _videoLayers is null || !_ready || _viewClip.Rect.IsEmpty || _videoLayers.ActualWidth <= 0
        ? WpfRect.Empty : _videoPlane.TransformToAncestor(_videoLayers).TransformBounds(_viewClip.Rect);

    // The lens shows the zoom, so the picture around it stays at its normal size.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool LensOpen { get => _lensOpen; set { if (_lensOpen == value) return; _lensOpen = value; ApplyFraming(true); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double FilterWipe { get => _filterWipe; set { if (_filterWipe == value) return; _filterWipe = value; if (_colourEffect is not null) _colourEffect.Wipe = value; } }

    // Show or leave the crop frame without moving keyboard focus.
    internal void ShowCropFrame(bool shown)
    {
        if (_crop is null || _crop.Editing == shown || shown && (!_ready || !FramingEnabled)) return;
        if (shown) _crop.BeginAdjust(false); else _crop.Editing = false;
        ApplyFraming(true);
    }

    internal double CaptionPlace => _captionPlace;
    private WpfRect CaptionFrame => PictureArea is { IsEmpty: false } picture ? picture : new(0, 0, _videoLayers?.ActualWidth ?? 0, _videoLayers?.ActualHeight ?? 0);
    private static double CaptionMargin(WpfRect frame) => Math.Max(12, frame.Height * .04) + 4;
    // How far the caption can move, from the top of the picture to the bottom.
    internal double CaptionTravel => _captionBadge is null ? 0 : Math.Max(0, CaptionFrame.Height - 2 * CaptionMargin(CaptionFrame) - _captionBadge.ActualHeight);
    internal WpfRect CaptionArea => _captionBadge is not { IsVisible: true, ActualHeight: > 0 } || _videoLayers is null ? WpfRect.Empty
        : new((_videoLayers.ActualWidth - _captionBadge.ActualWidth) / 2, _captionOffset.Y, _captionBadge.ActualWidth, _captionBadge.ActualHeight);
    internal void ShowCaptionAt(double place) { _captionPlace = place; PlaceCaption(); }
    // The same size and position that the exported captions use.
    private void PlaceCaption()
    {
        if (_captionText is null || _captionBadge is null || _videoLayers is not { ActualHeight: > 0 }) return;
        var frame = CaptionFrame; var size = Math.Max(14, frame.Height * .036);
        if (Math.Abs(_captionText.FontSize - size) > .01) _captionText.FontSize = size;
        var width = Math.Max(40, frame.Width * .86 + 24); if (Math.Abs(_captionBadge.MaxWidth - width) > .01) _captionBadge.MaxWidth = width;
        _captionOffset.Y = frame.Y + CaptionMargin(frame) + CaptionTravel * _captionPlace;
    }
}
