using System.Numerics;
using System.Drawing.Imaging;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace InstantReplay.Tray;

// Direct2D scales the two immutable frames on the GPU. Frame textures live for one motion;
// unsupported/lost devices fall back to the existing native snapshot painter.
internal sealed class ClipExpansionRenderer : IDisposable
{
    private ID2D1Factory? _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1Bitmap? _background, _editor, _sidebar, _inspector, _dockGlow;
    private ID2D1SolidColorBrush? _shade, _canvas, _surfaceCanvas, _sidebarCanvas, _mediaCanvas, _mediaFrame, _mediaHoverFrame;
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarPreviews = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarDurationOverlays = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarUnreadOverlays = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarSelectionOverlays = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarCards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ID2D1Bitmap> _sidebarFooters = new(StringComparer.OrdinalIgnoreCase);
    private ID2D1Layer? _layer;
    private ID2D1Bitmap? _tourOutgoing, _tourIncoming;
    private ID2D1SolidColorBrush? _tourOutline;
    private System.Drawing.Size _tourBlurSize;
    private RectangleF _full;
    internal bool HasFrames => _editor is not null && _background is not null;
    internal ClipExpansionRenderer(nint hwnd)
    {
        try
        {
            _factory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);
            var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Ignore);
            _target = _factory.CreateHwndRenderTarget(new RenderTargetProperties(RenderTargetType.Default,format,96,96,RenderTargetUsage.None,Vortice.Direct2D1.FeatureLevel.Default),
                new HwndRenderTargetProperties { Hwnd=hwnd, PixelSize=new(1,1), PresentOptions=PresentOptions.Immediately });
            _shade = _target.CreateSolidColorBrush(new Color4(0,0,0,40/255f));
            var c = WindowTheme.Background; _canvas = _target.CreateSolidColorBrush(new Color4(c.R/255f,c.G/255f,c.B/255f,1));
            var surface = WindowTheme.Surface; _surfaceCanvas = _target.CreateSolidColorBrush(new Color4(surface.R / 255f, surface.G / 255f, surface.B / 255f, 1));
            var shell = WindowTheme.Shell;
            _sidebarCanvas = _target.CreateSolidColorBrush(new Color4(shell.R / 255f, shell.G / 255f, shell.B / 255f, 1));
            var media = WindowTheme.MediaBackground;
            _mediaCanvas = _target.CreateSolidColorBrush(new Color4(media.R / 255f, media.G / 255f, media.B / 255f, 1));
            var frame = WindowTheme.Blend(WindowTheme.Border, WindowTheme.Blend(WindowTheme.BorderHover, WindowTheme.Secondary, .35), .65);
            _mediaFrame = _target.CreateSolidColorBrush(new Color4(frame.R / 255f, frame.G / 255f, frame.B / 255f, 1));
            var hoverFrame = WindowTheme.AccentHover;
            _mediaHoverFrame = _target.CreateSolidColorBrush(new Color4(hoverFrame.R / 255f, hoverFrame.G / 255f, hoverFrame.B / 255f, 1));
            _layer = _target.CreateLayer();
        }
        catch { Dispose(); throw; }
    }
    internal void SetFrames(TransitionSurface background, TransitionSurface editor)
    {
        ReleaseFrames(); _full=new(0,0,editor.Width,editor.Height);
        if(_target!.PixelSize.Width!=editor.Width||_target.PixelSize.Height!=editor.Height)
            _target.Resize(new(editor.Width,editor.Height));
        var format=new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Ignore);
        try
        {
            _background=_target.CreateBitmap(new(background.Width,background.Height),background.Bits,(uint)(background.Width*4),new BitmapProperties(format));
            _editor=_target.CreateBitmap(new(editor.Width,editor.Height),editor.Bits,(uint)(editor.Width*4),new BitmapProperties(format));
        }
        catch { ReleaseFrames(); throw; }
    }
    internal void SetSidebarPreviews(IReadOnlyList<SidebarClipCard>? cards)
    {
        if (cards is null) return;
        var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore);
        foreach (var card in cards)
        {
            if (card.PreviewImage is { } image && !_sidebarPreviews.ContainsKey(card.Key))
            {
                var bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                try
                {
                    _sidebarPreviews.Add(card.Key, _target!.CreateBitmap(new(image.Width, image.Height), bits.Scan0,
                        (uint)bits.Stride, new BitmapProperties(format)));
                }
                finally { image.UnlockBits(bits); }
            }
            if (card.DurationOverlay is { } duration && !_sidebarDurationOverlays.ContainsKey(card.Key))
                _sidebarDurationOverlays.Add(card.Key, UploadOverlay(duration));
            if (card.UnreadOverlay is { } unread && !_sidebarUnreadOverlays.ContainsKey(card.Key))
                _sidebarUnreadOverlays.Add(card.Key, UploadOverlay(unread));
            if (card.SelectionOverlay is { } selection && !_sidebarSelectionOverlays.ContainsKey(card.Key))
                _sidebarSelectionOverlays.Add(card.Key, UploadOverlay(selection));
            if (card.CardImage is { } cardImage && !_sidebarCards.ContainsKey(card.Key))
                _sidebarCards.Add(card.Key, UploadOverlay(cardImage));
            if (card.FooterImage is { } footerImage && !_sidebarFooters.ContainsKey(card.Key))
                _sidebarFooters.Add(card.Key, UploadOverlay(footerImage));
        }
    }
    private ID2D1Bitmap UploadOverlay(Bitmap image)
    {
        var bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            return _target!.CreateBitmap(new(image.Width, image.Height), bits.Scan0, (uint)bits.Stride,
                new BitmapProperties(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied)));
        }
        finally { image.UnlockBits(bits); }
    }
    internal void ReleaseFrames()
    {
        _trackCanvas?.Dispose(); _trackCanvas = null;
        foreach (var preview in _sidebarPreviews.Values) preview.Dispose();
        _sidebarPreviews.Clear();
        foreach (var overlay in _sidebarDurationOverlays.Values) overlay.Dispose();
        _sidebarDurationOverlays.Clear();
        foreach (var overlay in _sidebarUnreadOverlays.Values) overlay.Dispose();
        _sidebarUnreadOverlays.Clear();
        foreach (var overlay in _sidebarSelectionOverlays.Values) overlay.Dispose();
        _sidebarSelectionOverlays.Clear();
        foreach (var card in _sidebarCards.Values) card.Dispose();
        _sidebarCards.Clear();
        foreach (var footer in _sidebarFooters.Values) footer.Dispose();
        _sidebarFooters.Clear();
        _background?.Dispose(); _editor?.Dispose(); _sidebar?.Dispose(); _inspector?.Dispose(); _dockGlow?.Dispose(); _background=_editor=_sidebar=_inspector=_dockGlow=null;
    }
    internal void SetTourFrames(TransitionSurface blur, TransitionSurface sharp)
    {
        SetFrames(blur, sharp);
        _tourBlurSize = new System.Drawing.Size(blur.Width, blur.Height);
        var accent = WindowTheme.AccentHover;
        _tourOutline ??= _target!.CreateSolidColorBrush(new Color4(accent.R / 255f, accent.G / 255f, accent.B / 255f, 1));
    }

    internal void SetTourCards(TransitionSurface? outgoing, TransitionSurface? incoming)
    {
        _tourOutgoing?.Dispose(); _tourOutgoing = null;
        _tourIncoming?.Dispose(); _tourIncoming = null;
        var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
        ID2D1Bitmap Upload(TransitionSurface surface) => _target!.CreateBitmap(new(surface.Width, surface.Height),
            surface.Bits, (uint)(surface.Width * 4), new BitmapProperties(format));
        if (outgoing is not null) _tourOutgoing = Upload(outgoing);
        if (incoming is not null) _tourIncoming = Upload(incoming);
    }

    internal void UpdateTourFrames(TransitionSurface blur, TransitionSurface sharp)
    {
        _background!.CopyFromMemory(blur.Bits, (uint)(blur.Width * 4));
        _editor!.CopyFromMemory(sharp.Bits, (uint)(sharp.Width * 4));
    }

    internal bool DrawTour(RectangleF camera, RectangleF spot, RectangleF focus, RectangleF card, float progress, float blurAmount)
    {
        try
        {
            var target = _target!;
            if (!HasFrames) return false;
            static RawRectF Bounds(RectangleF rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);
            void RoundedLayer(RectangleF rect, ID2D1RoundedRectangleGeometry mask)
            {
                target.PushLayer(new LayerParameters { ContentBounds = rect, GeometricMask = mask,
                    MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, _layer!);
            }
            target.BeginDraw();
            var sx = _tourBlurSize.Width / _full.Width;
            var sy = _tourBlurSize.Height / _full.Height;
            var blurredSource = new RectangleF(camera.X * sx, camera.Y * sy, camera.Width * sx, camera.Height * sy);
            if (blurAmount < 1)
                target.DrawBitmap(_editor!, Bounds(_full), 1, BitmapInterpolationMode.Linear, Bounds(camera));
            target.DrawBitmap(_background!, Bounds(_full), blurAmount, BitmapInterpolationMode.Linear, Bounds(blurredSource));
            using (var outline = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(focus, 12, 12)))
            {
                RoundedLayer(focus, outline);
                target.DrawBitmap(_editor!, Bounds(focus), 1, BitmapInterpolationMode.Linear, Bounds(spot));
                target.PopLayer();
                _tourOutline!.Opacity = blurAmount;
                target.DrawGeometry(outline, _tourOutline, 1.5f);
            }
            var entering = progress >= .5f;
            if ((entering ? _tourIncoming : _tourOutgoing) is { } frame && !card.IsEmpty)
            {
                var opacity = entering ? 2 * progress - 1 : 1 - 2 * progress;
                using var mask = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(card, 12, 12));
                RoundedLayer(card, mask);
                target.DrawBitmap(frame, Bounds(card), opacity, BitmapInterpolationMode.Linear, null);
                target.PopLayer();
            }
            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }
    internal bool DrawSidebar(TransitionSurface sidebar,float width,PanelSlide slide,float progress,TransitionSurface? glow,Point glowOrigin)
    {
        try
        {
            var target=_target!;
            if(_sidebar is null)
                _sidebar=target.CreateBitmap(new(sidebar.Width,sidebar.Height),sidebar.Bits,(uint)(sidebar.Width*4),new BitmapProperties(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Ignore)));
            else _sidebar.CopyFromMemory(sidebar.Bits,(uint)(sidebar.Width*4));
            target.BeginDraw();
            if(Math.Abs(width-slide.From)<.5f)
            {
                target.DrawBitmap(_background!,1,BitmapInterpolationMode.Linear);
                return target.EndDraw().Success;
            }
            target.DrawBitmap(_editor!, 1, BitmapInterpolationMode.Linear);
            var destination = new RawRectF(width, 0, _full.Right, slide.Height);
            var source = new RawRectF(slide.To, 0, _full.Right, slide.Height);
            if (slide.FixedRight is { } anchor && anchor.X > Math.Max(width, slide.To) &&
                anchor.X < _full.Right && anchor.Y > 0 && anchor.Y < slide.Height)
            {
                target.DrawBitmap(_editor!, new RawRectF(width, 0, _full.Right, anchor.Y), 1,
                    BitmapInterpolationMode.Linear, new RawRectF(slide.To, 0, _full.Right, anchor.Y));
                target.DrawBitmap(_editor!, new RawRectF(width, anchor.Y, anchor.X, slide.Height), 1,
                    BitmapInterpolationMode.Linear, new RawRectF(slide.To, anchor.Y, anchor.X, slide.Height));
            }
            else target.DrawBitmap(_editor!, destination, 1, BitmapInterpolationMode.Linear, source);
            if (slide.ClipCards is { Count: > 0 } cards && slide.ClipViewport is { } viewport)
            {
                var clip = viewport.Interpolate(progress);
                target.PushAxisAlignedClip(new RawRectF(clip.Left, clip.Top, clip.Right, clip.Bottom), AntialiasMode.Aliased);
                foreach (var card in cards)
                {
                    var frame = card.At(progress);
                    var bounds = card.Interpolate(progress);
                    if (bounds.Width > 0 && bounds.Height > 0)
                    {
                        var radius = Math.Clamp(frame.CardRadius, 0, Math.Min(bounds.Width, bounds.Height) / 2);
                        using var cardMask = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(bounds, radius, radius));
                        target.PushLayer(new LayerParameters { ContentBounds = new RawRectF(bounds.Left - 1, bounds.Top - 1, bounds.Right + 1, bounds.Bottom + 1),
                            GeometricMask = cardMask, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, _layer!);
                        if (_sidebarCards.TryGetValue(card.Key, out var cardImage))
                            target.DrawBitmap(cardImage, new RawRectF(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), 1,
                                BitmapInterpolationMode.Linear, new RawRectF(0, 0, card.CardImage!.Width, card.CardImage.Height));
                        else
                            target.DrawBitmap(_editor!, new RawRectF(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), 1,
                                BitmapInterpolationMode.Linear, new RawRectF(card.After.Left, card.After.Top, card.After.Right, card.After.Bottom));
                        target.PopLayer();
                        var preview = card.PreviewLayout(progress);
                        var content = card.PreviewContent(progress);
                        if (preview.Width <= 0 || preview.Height <= 0 || content.Width <= 0 || content.Height <= 0) continue;
                        using var previewMask = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(preview, frame.PreviewRadius, frame.PreviewRadius));
                        target.PushLayer(new LayerParameters { ContentBounds = new RawRectF(preview.Left - 1, preview.Top - 1, preview.Right + 1, preview.Bottom + 1),
                            GeometricMask = previewMask, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, _layer!);
                        target.FillRoundedRectangle(new RoundedRectangle(preview, frame.PreviewRadius, frame.PreviewRadius), _mediaCanvas!);
                        if (_sidebarPreviews.TryGetValue(card.Key, out var previewImage))
                        {
                            var crop = card.PreviewSource(progress);
                            target.DrawBitmap(previewImage, new RawRectF(content.Left, content.Top, content.Right, content.Bottom), 1,
                                BitmapInterpolationMode.Linear, new RawRectF(crop.Left, crop.Top, crop.Right, crop.Bottom));
                        }
                        else
                            target.DrawBitmap(_editor!, new RawRectF(content.Left, content.Top, content.Right, content.Bottom), 1,
                                BitmapInterpolationMode.Linear, new RawRectF(card.PreviewAfter.Left, card.PreviewAfter.Top, card.PreviewAfter.Right, card.PreviewAfter.Bottom));
                        target.PopLayer();
                        if (_sidebarPreviews.ContainsKey(card.Key) && _sidebarSelectionOverlays.TryGetValue(card.Key, out var selectionOverlay))
                        {
                            var selectionBounds = card.SelectionLayout(progress);
                            target.DrawBitmap(selectionOverlay, new RawRectF(selectionBounds.Left, selectionBounds.Top,
                                selectionBounds.Right, selectionBounds.Bottom), 1, BitmapInterpolationMode.Linear, null);
                        }
                        var footer = card.FooterLayout(progress);
                        if (!card.FooterAfter.IsEmpty && footer.Width > 0 && footer.Height > 0)
                        {
                            if (_sidebarFooters.TryGetValue(card.Key, out var footerImage))
                                target.DrawBitmap(footerImage, new RawRectF(footer.Left, footer.Top, footer.Right, footer.Bottom), 1,
                                    BitmapInterpolationMode.Linear, new RawRectF(0, 0, card.FooterImage!.Width, card.FooterImage.Height));
                            else
                                target.DrawBitmap(_editor!, new RawRectF(footer.Left, footer.Top, footer.Right, footer.Bottom), 1,
                                    BitmapInterpolationMode.Linear, new RawRectF(card.FooterAfter.Left, card.FooterAfter.Top, card.FooterAfter.Right, card.FooterAfter.Bottom));
                        }
                        var durationBounds = frame.DurationBounds;
                        if (_sidebarDurationOverlays.TryGetValue(card.Key, out var durationOverlay) && durationBounds.Width > 0 && durationBounds.Height > 0)
                            target.DrawBitmap(durationOverlay, new RawRectF(durationBounds.Left, durationBounds.Top, durationBounds.Right, durationBounds.Bottom), 1,
                                BitmapInterpolationMode.Linear, null);
                        target.DrawRoundedRectangle(new RoundedRectangle(preview, frame.PreviewRadius, frame.PreviewRadius), _mediaFrame!, .85f);
                        if (frame.PreviewHover > 0)
                        {
                            _mediaHoverFrame!.Opacity = frame.PreviewHover;
                            target.DrawRoundedRectangle(new RoundedRectangle(preview, frame.PreviewRadius, frame.PreviewRadius), _mediaHoverFrame, 1f);
                            _mediaHoverFrame.Opacity = 1;
                        }
                        var unreadBounds = frame.UnreadBadgeBounds;
                        if (_sidebarUnreadOverlays.TryGetValue(card.Key, out var unreadOverlay) && unreadBounds.Width > 0 && unreadBounds.Height > 0)
                            target.DrawBitmap(unreadOverlay, new RawRectF(unreadBounds.Left, unreadBounds.Top, unreadBounds.Right, unreadBounds.Bottom), 1,
                                BitmapInterpolationMode.Linear, null);
                    }
                }
                target.PopAxisAlignedClip();
            }
            if(slide.DockStrips is {} strips)
                for (var index = 0; index < strips.Count; index++)
                {
                    var strip = strips[index];
                    var bounds = strip.PixelBounds(progress);
                    var region = new RawRectF(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
                    target.DrawBitmap(_editor!,region,1,
                        BitmapInterpolationMode.NearestNeighbor,new RawRectF(strip.After.Left,strip.After.Top,strip.After.Right,strip.After.Bottom));
                }
            if(glow is not null)
            {
                if(_dockGlow is null)
                    _dockGlow=target.CreateBitmap(new(glow.Width,glow.Height),glow.Bits,(uint)(glow.Width*4),
                        new BitmapProperties(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Premultiplied)));
                else _dockGlow.CopyFromMemory(glow.Bits,(uint)(glow.Width*4));
                target.DrawBitmap(_dockGlow,new RawRectF(glowOrigin.X,glowOrigin.Y,glowOrigin.X+glow.Width,glowOrigin.Y+glow.Height),
                    1,BitmapInterpolationMode.Linear,new RawRectF(0,0,glow.Width,glow.Height));
            }
            var panel=new RawRectF(0,0,width,slide.Height);
            target.DrawBitmap(_sidebar,panel,1,BitmapInterpolationMode.Linear,panel);
            return target.EndDraw().Success;
        }
        catch(SharpGen.Runtime.SharpGenException){return false;}
    }
    private TrackCanvas? _trackCanvas;
    internal bool DrawTimeline(PanelSlide slide, System.Drawing.Size size, double at, double page, CursorGeometry? cursor)
    {
        try { _trackCanvas ??= new(this, slide); _target!.BeginDraw(); TimelineScene.Draw(_trackCanvas, slide, size, at, page, cursor); return _target.EndDraw().Success; }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }
    private sealed class TrackCanvas : ITimelineCanvas, IDisposable
    {
        private readonly ClipExpansionRenderer _owner; private readonly ID2D1Bitmap? _empty; private readonly ID2D1SolidColorBrush _fill; private ID2D1Bitmap? _cursor; private float _cursorX;
        private ID2D1HwndRenderTarget Target => _owner._target!;
        internal TrackCanvas(ClipExpansionRenderer owner, PanelSlide slide)
        {
            _owner = owner; _fill = Target.CreateSolidColorBrush(new Color4(0, 0, 0, 1));
            if (slide.EmptyRow is not { } paint || slide.Tracks is not { Count: > 0 } rows) return;
            using var line = new Bitmap(Math.Max(1, rows[0].After.Width), 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(line)) paint(g, line.Width); _empty = owner.UploadOverlay(line);
        }
        private static RawRectF Raw(RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);
        public void Piece(bool after, Rectangle to, Rectangle from, float opacity = 1)
        { if (to.Width > 0 && to.Height > 0 && from.Width > 0 && from.Height > 0 && opacity > 0) Target.DrawBitmap(after ? _owner._editor! : _owner._background!, Raw(to), opacity, to.Size == from.Size ? BitmapInterpolationMode.NearestNeighbor : BitmapInterpolationMode.Linear, Raw(from)); }
        public void Empty(Rectangle to) { if (_empty is not null) Target.DrawBitmap(_empty, Raw(to), 1, BitmapInterpolationMode.NearestNeighbor, new RawRectF(0, 0, to.Width, 1)); }
        public void Fill(Rectangle area, System.Drawing.Color color) { _fill.Color = new Color4(color.R / 255f, color.G / 255f, color.B / 255f, 1); Target.FillRectangle(new RectangleF(area.X, area.Y, area.Width, area.Height), _fill); }
        public void Clip(Rectangle area) => Target.PushAxisAlignedClip(Raw(area), AntialiasMode.Aliased);
        public void Unclip() => Target.PopAxisAlignedClip();
        public void Video(Rectangle area, System.Drawing.Color surround, RectangleF to, Rectangle from)
        {
            using var shape = _owner._factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(area, 12, 12));
            Target.PushLayer(new LayerParameters { ContentBounds = _owner._full, GeometricMask = shape, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, _owner._layer!);
            Fill(area, surround); Target.DrawBitmap(_owner._background!, Raw(to), 1, BitmapInterpolationMode.Linear, Raw(from)); Target.PopLayer();
        }
        // The playhead is pictured once, longer than it can get, and cut to length.
        public void Cursor(CursorGeometry cursor, Rectangle area)
        {
            if (_cursor is null || _cursorX != cursor.X - MathF.Floor(cursor.X))
            {
                _cursor?.Dispose(); _cursorX = cursor.X - MathF.Floor(cursor.X); using var image = new Bitmap(40, (int)_owner._full.Height + 200, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(image)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; WaveformTimeline.PaintCursor(g, new(20 + _cursorX, 0, image.Height)); } _cursor = _owner.UploadOverlay(image);
            }
            var length = cursor.Bottom - cursor.Top; if (length <= 0) return; Clip(area);
            var to = new Rectangle((int)MathF.Floor(cursor.X) - 20, cursor.Top, 40, length); Target.DrawBitmap(_cursor, Raw(to), 1, BitmapInterpolationMode.NearestNeighbor, new RawRectF(0, 0, 40, length)); Unclip();
        }
        public void Dispose() { _empty?.Dispose(); _cursor?.Dispose(); _fill.Dispose(); }
    }
    internal bool DrawInspector(TransitionSurface surface,Rectangle video,Rectangle picture)
    {
        try
        {
            var target=_target!;
            if(_inspector is null)
                _inspector=target.CreateBitmap(new(surface.Width,surface.Height),surface.Bits,(uint)(surface.Width*4),new BitmapProperties(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Ignore)));
            else _inspector.CopyFromMemory(surface.Bits,(uint)(surface.Width*4));
            target.BeginDraw();target.DrawBitmap(_inspector,1,BitmapInterpolationMode.Linear);
            using var rounded=_factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(video,12,12));
            target.PushLayer(new LayerParameters{ContentBounds=_full,GeometricMask=rounded,MaskAntialiasMode=AntialiasMode.PerPrimitive,MaskTransform=Matrix3x2.Identity,Opacity=1},_layer!);
            var scale=Math.Min(video.Width/(float)Math.Max(1,picture.Width),video.Height/(float)Math.Max(1,picture.Height));
            var width=picture.Width*scale;var height=picture.Height*scale;
            var x=video.X+(video.Width-width)/2;var y=video.Y+(video.Height-height)/2;
            target.DrawBitmap(_background!,new RawRectF(x,y,x+width,y+height),1,BitmapInterpolationMode.Linear,new RawRectF(picture.Left,picture.Top,picture.Right,picture.Bottom));
            target.PopLayer();return target.EndDraw().Success;
        }
        catch(SharpGen.Runtime.SharpGenException){return false;}
    }
    internal bool DrawVerticalGlide(float outgoingY, float outgoingOpacity, float incomingY, float incomingOpacity, int headerHeight, System.Drawing.Color canvasColor)
    {
        try
        {
            var target = _target!;
            target.BeginDraw();
            target.Clear(new Color4(canvasColor.R / 255f, canvasColor.G / 255f, canvasColor.B / 255f, 1f));
            target.PushAxisAlignedClip(new RawRectF(0, headerHeight, _full.Right, _full.Bottom), AntialiasMode.Aliased);
            if (outgoingOpacity > 0.001f)
                target.DrawBitmap(_background!, new RawRectF(0, outgoingY, _full.Width, outgoingY + _full.Height), outgoingOpacity, BitmapInterpolationMode.Linear, null);
            if (incomingOpacity > 0.001f)
            {
                target.DrawBitmap(_editor!, new RawRectF(0, incomingY, _full.Right, incomingY + _full.Bottom),
                    incomingOpacity, BitmapInterpolationMode.Linear, null);
            }
            target.PopAxisAlignedClip();
            if (headerHeight > 0)
            {
                var header = new RawRectF(0, 0, _full.Right, headerHeight);
                target.DrawBitmap(_editor!, header, 1, BitmapInterpolationMode.Linear, header);
            }
            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }
    internal bool DrawPage(RectangleF bounds,float opacity,int headerHeight,bool reverse=false)
    {
        try
        {
            var target=_target!;target.BeginDraw();target.DrawBitmap(reverse?_editor!:_background!,1,BitmapInterpolationMode.Linear);
            target.PushAxisAlignedClip(new RawRectF(0,headerHeight,_full.Right,_full.Bottom),AntialiasMode.Aliased);
            target.DrawBitmap(reverse?_background!:_editor!,new RawRectF(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom),opacity,BitmapInterpolationMode.Linear,null);
            target.PopAxisAlignedClip();
            if(headerHeight>0){var header=new RawRectF(0,0,_full.Right,headerHeight);target.DrawBitmap(reverse?_background!:_editor!,header,1,BitmapInterpolationMode.Linear,header);}
            return target.EndDraw().Success;
        }
        catch(SharpGen.Runtime.SharpGenException){return false;}
    }
    internal bool DrawToolSlide(float outgoingX, float incomingX)
    {
        try
        {
            var target = _target!;
            target.BeginDraw();
            target.DrawBitmap(_background!, new RawRectF(outgoingX, 0, outgoingX + _full.Width, _full.Height),
                1, BitmapInterpolationMode.Linear, null);
            target.DrawBitmap(_editor!, new RawRectF(incomingX, 0, incomingX + _full.Width, _full.Height),
                1, BitmapInterpolationMode.Linear, null);
            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }
    internal bool Draw(RectangleF bounds,float expansion,float radius,Rectangle? viewport=null,Rectangle? returnCard=null,TransitionSurface? sidebar=null,float sidebarWidth=0,int sidebarHeight=0,PanelSlide? closingSidebar = null)
    {
        try
        {
            var target = _target!; target.BeginDraw();
            target.DrawBitmap(_background!,1,BitmapInterpolationMode.Linear);
            _shade!.Opacity=expansion; target.FillRectangle(new RectangleF(0,0,_full.Width,sidebar is not null || closingSidebar is not null ? sidebarHeight : _full.Height),_shade);
            if(sidebar is not null)
            {
                if(_sidebar is null)_sidebar=target.CreateBitmap(new(sidebar.Width,sidebar.Height),sidebar.Bits,(uint)(sidebar.Width*4),new BitmapProperties(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm,Vortice.DCommon.AlphaMode.Ignore)));
                else _sidebar.CopyFromMemory(sidebar.Bits,(uint)(sidebar.Width*4));
                var backdrop=new RawRectF(0,0,sidebar.Width,sidebarHeight);
                target.DrawBitmap(_sidebar,backdrop,1,BitmapInterpolationMode.Linear,backdrop);
            }
            if (closingSidebar is { } closing && sidebarWidth < closing.To)
                target.FillRectangle(new RectangleF(sidebarWidth, 0, closing.To - sidebarWidth, sidebarHeight), _sidebarCanvas!);
            using var rounded = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(bounds,radius,radius));
            target.PushLayer(new LayerParameters { ContentBounds=closingSidebar is null ? _full : bounds,GeometricMask=rounded,MaskAntialiasMode=AntialiasMode.PerPrimitive,
                MaskTransform=Matrix3x2.Identity,Opacity=1 },_layer!);
            _canvas!.Opacity=1;
            target.FillRectangle(bounds,_canvas);
            var source=viewport is{} view?new RectangleF(view.X,view.Y,view.Width,view.Height):_full;
            var scale = Math.Min(bounds.Width/source.Width,bounds.Height/source.Height);
            var width = source.Width*scale; var height = source.Height*scale;
            var x = bounds.X+(bounds.Width-width)/2; var y=bounds.Y+(bounds.Height-height)/2;
            target.DrawBitmap(_editor!,new RawRectF(x,y,x+width,y+height),1,BitmapInterpolationMode.Linear,new RawRectF(source.Left,source.Top,source.Right,source.Bottom));
            if(returnCard is{} card)
                target.DrawBitmap(_background!,new RawRectF(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom),1-expansion,BitmapInterpolationMode.Linear,new RawRectF(card.Left,card.Top,card.Right,card.Bottom));
            target.PopLayer();
            if (closingSidebar is { } route)
            {
                // The two route snapshots are already on the GPU. Reveal the
                // destination sidebar without a GDI repaint and upload per frame.
                var panel = new RawRectF(0, 0, sidebarWidth, sidebarHeight);
                target.DrawBitmap(_background!, panel, 1, BitmapInterpolationMode.Linear, panel);
                var oldWidth = Math.Min(route.From, sidebarWidth);
                var oldPanel = new RawRectF(0, 0, oldWidth, sidebarHeight);
                var oldOpacity = Math.Clamp(1 - (1 - expansion) * 3, 0, 1);
                if (oldOpacity > 0) target.DrawBitmap(_editor!, oldPanel, oldOpacity, BitmapInterpolationMode.Linear, oldPanel);
                var divider = new RawRectF(route.To - 1, 0, route.To, sidebarHeight);
                var movingDivider = new RawRectF(sidebarWidth - 1, 0, sidebarWidth, sidebarHeight);
                target.DrawBitmap(_background!, movingDivider, 1, BitmapInterpolationMode.Linear, divider);
            }
            else if(sidebar is not null)
            {
                var panel=new RawRectF(0,0,sidebarWidth,sidebarHeight);
                target.DrawBitmap(_sidebar!,panel,1,BitmapInterpolationMode.Linear,panel);
            }
            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }
    public void Dispose()
    { SetTourCards(null, null); _tourOutline?.Dispose(); _layer?.Dispose(); _shade?.Dispose(); _canvas?.Dispose(); _surfaceCanvas?.Dispose(); _sidebarCanvas?.Dispose(); _mediaCanvas?.Dispose(); _mediaFrame?.Dispose(); _mediaHoverFrame?.Dispose(); ReleaseFrames(); _target?.Dispose(); _factory?.Dispose(); }
}
