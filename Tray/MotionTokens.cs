namespace InstantReplay.Tray;

internal enum NavigationMotion { Page, OpenClip, CloseClip, Layout, Sidebar, Inspector, ToolPage, Disclosure, Timeline, Inline }
internal readonly record struct SlideToggle(Rectangle From, Rectangle To, double FromAngle, double ToAngle,RoundedButton? Button=null,string? Glyph=null);
// A settings page that changes within a track movement.
internal sealed record PageTurn(Rectangle Before,Rectangle After,int Direction);
internal readonly record struct PanelSlide(int From, int To, int Height, bool FromRight = false, SlideToggle? Toggle = null, IReadOnlyList<ToolDisclosureItem>? Tracks = null, Rectangle? TrackViewport = null, TimelinePreview? Preview=null,TimelineCursor? Cursor=null,InspectorResize? Inspector=null,Point? FixedRight=null,IReadOnlyList<SidebarStrip>? DockStrips=null,IReadOnlyList<SidebarStrip>? DockBorders=null,IReadOnlyList<SidebarClipCard>? ClipCards=null,SidebarStrip? ClipViewport=null,RectangleF BrandClipFrom=default,RectangleF BrandClipTo=default,RectangleF BrandWordmarkBounds=default,PageTurn? Page=null,Action<Graphics,int>? EmptyRow=null)
{
    internal RectangleF SidebarSnapshotBounds(Rectangle bounds, float edge, int width)
    {
        var right = FixedRight is { } anchor && anchor.X > Math.Max(edge, To) &&
            anchor.X < width && anchor.Y > 0 && bounds.Top >= anchor.Y && anchor.Y < Height ? anchor.X : width;
        if (bounds.IsEmpty || right <= To) return RectangleF.Empty;
        var scale = (right - edge) / (right - To);
        return new RectangleF(edge + (bounds.Left - To) * scale, bounds.Top, bounds.Width * scale, bounds.Height);
    }

    internal RectangleF SidebarSnapshotCard(Rectangle bounds, float edge, int width)
    {
        if (ClipViewport is not { } viewport) return RectangleF.Empty;
        bounds = Rectangle.Intersect(bounds, viewport.After);
        return SidebarSnapshotBounds(bounds, edge, width);
    }
}
internal readonly record struct SidebarStrip(Rectangle Before,Rectangle After,bool SnapshotBefore=false)
{
    internal Rectangle PixelBounds(double progress)
    {
        int Edge(int from, int to) => (int)Math.Round(from + (to - from) * progress);
        return Rectangle.FromLTRB(Edge(Before.Left, After.Left), Edge(Before.Top, After.Top),
            Edge(Before.Right, After.Right), Edge(Before.Bottom, After.Bottom));
    }
    internal RectangleF Interpolate(double progress) => new(
        (float)(Before.X + (After.X - Before.X) * progress),
        (float)(Before.Y + (After.Y - Before.Y) * progress),
        (float)(Before.Width + (After.Width - Before.Width) * progress),
        (float)(Before.Height + (After.Height - Before.Height) * progress));
}
internal readonly record struct SidebarClipCardFrame(string Key, Rectangle Bounds, Rectangle PreviewBounds, RectangleF PreviewContentBounds, RectangleF PreviewSourceBounds, Size PreviewSourceSize, float PreviewRadius, Rectangle FooterBounds = default, Color PreviewUnderlay = default,
    float CardRadius = 0, float PreviewHover = 0, RectangleF DurationBounds = default, RectangleF UnreadBadgeBounds = default);
internal readonly record struct SidebarClipCard(string Key, Rectangle Before, Rectangle After, Rectangle PreviewBefore, Rectangle PreviewAfter, float PreviewRadius, Bitmap? PreviewImage = null, Rectangle FooterAfter = default, Color PreviewUnderlay = default,
    float PreviewRadiusBefore = 0, float CardRadiusBefore = 0, float CardRadiusAfter = 0, float PreviewHoverBefore = 0, float PreviewHoverAfter = 0,
    Bitmap? DurationOverlay = null, Bitmap? UnreadOverlay = null, Bitmap? CardImage = null, Bitmap? FooterImage = null,
    Bitmap? SelectionOverlay = null)
{
    internal RectangleF Interpolate(double progress) => new SidebarStrip(Before, After).Interpolate(progress);
    internal RectangleF PreviewLayout(double progress) => new SidebarStrip(PreviewBefore, PreviewAfter).Interpolate(progress);
    internal RectangleF MapAfterBounds(RectangleF source, double progress)
    {
        var current = Interpolate(progress);
        var scaleX = current.Width / Math.Max(1, After.Width);
        var scaleY = current.Height / Math.Max(1, After.Height);
        return new(current.Left + (source.Left - After.Left) * scaleX,
            current.Top + (source.Top - After.Top) * scaleY, source.Width * scaleX, source.Height * scaleY);
    }
    internal RectangleF FooterLayout(double progress)
    {
        if (FooterAfter.IsEmpty) return RectangleF.Empty;
        var card = Interpolate(progress);
        var preview = PreviewLayout(progress);
        return new(preview.Left, preview.Bottom, preview.Width, Math.Max(0, card.Bottom - preview.Bottom - 1));
    }
    internal RectangleF DurationLayout(double progress)
    {
        if (DurationOverlay is not { } overlay) return RectangleF.Empty;
        var preview = PreviewLayout(progress);
        return new(preview.Right - overlay.Width - 7, preview.Bottom - 29, overlay.Width, overlay.Height);
    }
    internal RectangleF UnreadLayout(double progress)
    {
        if (UnreadOverlay is not { } overlay) return RectangleF.Empty;
        var preview = PreviewLayout(progress);
        return new(preview.Right - overlay.Width * .75f, preview.Top - overlay.Height * .5f, overlay.Width, overlay.Height);
    }
    internal RectangleF SelectionLayout(double progress)
    {
        if (SelectionOverlay is not { } overlay) return RectangleF.Empty;
        var preview = PreviewLayout(progress);
        return new(preview.Left + 9, preview.Top + 9, overlay.Width, overlay.Height);
    }
    internal RectangleF PreviewContent(double progress)
    {
        var box = PreviewLayout(progress);
        if (PreviewImage is { } image && image.Width >= image.Height) return box;
        var aspect = PreviewImage is { } portrait ? portrait.Width / (double)portrait.Height :
            PreviewAfter.Width / (double)Math.Max(1, PreviewAfter.Height);
        if (box.Width <= 0 || box.Height <= 0 || !double.IsFinite(aspect) || aspect <= 0) return RectangleF.Empty;
        var width = (float)Math.Min(box.Width, box.Height * aspect);
        var height = (float)(width / aspect);
        return new RectangleF(box.Left + (box.Width - width) / 2, box.Top + (box.Height - height) / 2, width, height);
    }
    internal RectangleF PreviewSource(double progress)
    {
        if (PreviewImage is null) return PreviewAfter;
        if (PreviewImage.Width < PreviewImage.Height) return new Rectangle(Point.Empty, PreviewImage.Size);
        var box = PreviewLayout(progress);
        if (box.Width <= 0 || box.Height <= 0) return RectangleF.Empty;
        var width = (float)PreviewImage.Width;
        var height = (float)PreviewImage.Height;
        var sourceAspect = width / height;
        var targetAspect = box.Width / box.Height;
        if (sourceAspect > targetAspect)
        {
            var cropWidth = height * targetAspect;
            return new RectangleF((width - cropWidth) / 2, 0, cropWidth, height);
        }
        var cropHeight = width / targetAspect;
        return new RectangleF(0, 0, width, cropHeight);
    }
    internal SidebarClipCardFrame At(double progress)
    {
        var preview = PreviewLayout(progress);
        var radius = PreviewRadiusBefore > 0 ? (float)(PreviewRadiusBefore + (PreviewRadius - PreviewRadiusBefore) * progress) : PreviewRadius;
        var cardRadius = CardRadiusBefore > 0 ? (float)(CardRadiusBefore + (CardRadiusAfter - CardRadiusBefore) * progress) : CardRadiusAfter;
        return new(Key, Rectangle.Round(Interpolate(progress)), Rectangle.Round(preview), PreviewContent(progress), PreviewSource(progress),
            PreviewImage?.Size ?? Size.Empty, radius, Rectangle.Round(FooterLayout(progress)), PreviewUnderlay, cardRadius,
            (float)(PreviewHoverBefore + (PreviewHoverAfter - PreviewHoverBefore) * progress), DurationLayout(progress), UnreadLayout(progress));
    }
}

internal sealed record InspectorResize(Rectangle BeforeFrame,Rectangle AfterFrame,TimelinePreview Video,Rectangle Rail,InspectorTimeline Timeline,InspectorShare Share);
internal sealed record InspectorTimeline(Rectangle Before,Rectangle After,Rectangle BeforeViewport,Rectangle AfterViewport,WaveformTimeline Painter,TimelineCursor Cursor,Rectangle BeforeTools,Rectangle AfterTools);
internal sealed record InspectorShare(Rectangle Before,Rectangle After,RoundedButton Button);

internal readonly record struct CursorGeometry(float X,int Top,int Bottom,int Left=0,int Right=int.MaxValue);
internal sealed record TimelineCursor(CursorGeometry Before,CursorGeometry After);

internal sealed record TimelinePreview(Rectangle Picture,Rectangle BeforeVideo,Rectangle AfterVideo,Rectangle BeforeControls,Rectangle AfterControls,Rectangle Grip,IReadOnlyList<TransportMotion>? Transport=null,Color? Canvas=null,Rectangle? BeforeFrame=null,Rectangle? AfterFrame=null);
internal sealed record TransportMotion(Control Target,Rectangle Before,Rectangle After);

internal sealed record ToolDisclosureItem(string Key,Rectangle Before,Rectangle After,int HeaderHeight,int Radius=12,bool BackgroundOnly=false,bool TranslateSnapshot=false, SnapshotIconTurn? IconTurn=null, SnapshotIconTurn? SecondaryIconTurn=null,bool Fade=false,EditorToolGroup? Card=null,string? ParentKey=null,NavigationSidebar? Navigation=null,DockPaneSwap? DockSwap=null);
internal sealed record DockPaneSwap(Rectangle RailBefore,Rectangle RailAfter,Rectangle BodyBefore,Rectangle BodyAfter);
internal sealed record SnapshotIconTurn(RoundedButton Button,Rectangle Bounds,double From,double To);

internal static class MotionTokens
{
    internal const int RouteMs = 550, DepthMs = 440, SelectionMs = 260;
    internal const int PageGlideMs = 280;
    internal const int TextGlideMs = 220;
    internal const float PageIncomingDisplacement = 36f;
    internal const float PageOutgoingDisplacement = 28f;
    internal static double PageGlideEase(double progress) => SelectionEase(progress);
    internal static double TextGlideEase(double progress) => SelectionEase(progress);
    internal const int ClipOpenMs = 520, ClipCloseMs = 560;
    // Clip routes retain their shared non-bouncing ease-out.
    internal static double ClipEase(double t) => Ease(t);
    internal const int InspectorMs = 210;
    // Large resizes build speed gradually instead of taking their largest step
    // in the first frame. Position, cursor and icon rotation share this curve.
    internal static double InspectorEase(double progress)
    {
        var t=Math.Clamp(progress,0,1);return t*t*(3-2*t);
    }
    internal const int SidebarMs = 370;
    internal static double SidebarEase(double progress)
    {
        return InspectorEase(progress);
    }
    internal const int FeedbackMs = 160, PressMs = 90, LoadingHintMs = 400;
    internal const int PopupOpenMs = 360, PopupCloseMs = 270;
    internal const int DisclosureMs = 300, HoverMs = 220;
    internal const double PressScale = .985;

    // Cubic-bezier(.2, .8, .2, 1): a responsive, gentle ease-out without bounce, shared by native controls and WPF clocks.
    internal static double Ease(double progress)
    {
        if (progress <= 0 || progress >= 1) return Math.Clamp(progress, 0, 1);
        double low = 0, high = 1;
        for (var i = 0; i < 18; i++)
        {
            var t = (low + high) / 2; var u = 1 - t;
            var x = 3 * u * u * t * .2 + 3 * u * t * t * .2 + t * t * t;
            if (x < progress) low = t; else high = t;
        }
        var v = (low + high) / 2; var w = 1 - v;
        return 3 * w * w * v * .8 + 3 * w * v * v + v * v * v;
    }

    // Sidebar selection follows a decisive ease-out with a soft landing.
    internal static double PopupEase(double progress) => CubicBezier(progress, .22, .65, .3, 1);
    internal static double SelectionEase(double progress) => CubicBezier(progress, .22, 1, .36, 1);

    private static double CubicBezier(double progress, double x1, double y1, double x2, double y2)
    {
        var x = Math.Clamp(progress, 0, 1);
        double low = 0, high = 1;
        for (var i = 0; i < 18; i++)
        {
            var t = (low + high) / 2; var u = 1 - t;
            var curveX = 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t;
            if (curveX < x) low = t; else high = t;
        }
        var tValue = (low + high) / 2; var remaining = 1 - tValue;
        return 3 * remaining * remaining * tValue * y1 + 3 * remaining * tValue * tValue * y2 + tValue * tValue * tValue;
    }
}
