using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal static class LaunchArtwork
{
    internal static readonly Size Size = new(640, 440);

    internal static void Preload()
    {
        _ = SignatureLogoVector.WordmarkPath.PointCount;
        _ = SignatureLogoVector.ClipPath.PointCount;
        try { using var d2d = Vortice.Direct2D1.D2D1.D2D1CreateFactory<Vortice.Direct2D1.ID2D1Factory>(Vortice.Direct2D1.FactoryType.SingleThreaded); }
        catch { }
    }

    internal static Color ResolveAccentColor()
    {
        var accent = WindowTheme.Accent;
        if (accent.A == 0 || accent.IsEmpty) return WindowTheme.Text;
        if (WindowTheme.Contrast(accent, WindowTheme.Background) >= 2.2) return accent;
        return WindowTheme.Contrast(WindowTheme.AccentSelected, WindowTheme.Background) >= 2.2
            ? WindowTheme.AccentSelected
            : WindowTheme.Text;
    }

    internal static void Draw(Graphics g, Rectangle area, double seconds)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(area, 24);
        using (var fill = new SolidBrush(WindowTheme.Background)) g.FillPath(fill, shape);
        DrawContent(g, area, seconds);
        g.Restore(state);
    }

    internal static void DrawContent(Graphics g, RectangleF area, double seconds)
    {
        if (area.Width < 2f || area.Height < 2f) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        var (scale, originX, originY) = IntroTransform(area);
        if (scale <= 0f) { g.Restore(state); return; }

        g.TranslateTransform(originX, originY);
        g.ScaleTransform(scale, scale);

        // Phase 2..4: Stationary wordmark progressively uncovered by a continuous vertical mask synchronized to the clip's position.
        // Once uncovered, the clip mask is disabled completely so final frames render pure unclipped vector outlines.
        if (seconds > SplashTimeline.IntroEnd)
        {
            var maskRight = SplashTimeline.RevealMaskRight(seconds);
            if (maskRight is not { } edge || edge > 0f)
            {
                using var ink = new SolidBrush(WindowTheme.Text);
                if (maskRight is { } activeEdge)
                {
                    var clipState = g.Save();
                    g.SetClip(new RectangleF(-4f, -8f, activeEdge + 4f, SignatureLogoVector.LogoHeight + 16f), CombineMode.Intersect);
                    g.FillPath(ink, SignatureLogoVector.ThreadWordmarkPath);
                    g.Restore(clipState);
                }
                else
                {
                    g.FillPath(ink, SignatureLogoVector.ThreadWordmarkPath);
                }
            }
        }

        // Phase 1..4: Bread clip symbol sliding horizontally on a diagonal lean, snapping upright at the 1.10s ding.
        var opacity = SplashTimeline.ClipOpacity(seconds);
        if (opacity > 0.005f)
        {
            var accent = ResolveAccentColor();
            var clipX = SplashTimeline.ClipX(seconds);
            var clipScale = SplashTimeline.ClipScale(seconds);
            var clipAngle = SplashTimeline.ClipAngle(seconds);
            var velocity = SplashTimeline.ClipVelocity(seconds);
            var baseAlpha = Math.Clamp((int)Math.Round(accent.A * opacity), 0, 255);

            if (velocity > 0.12f)
            {
                DrawClipAt(g, clipX - 3.6f * velocity, clipScale, Color.FromArgb(Math.Clamp((int)Math.Round(baseAlpha * 0.10f * velocity), 0, 255), accent), angleDegrees: clipAngle);
                DrawClipAt(g, clipX - 7.2f * velocity, clipScale, Color.FromArgb(Math.Clamp((int)Math.Round(baseAlpha * 0.04f * velocity), 0, 255), accent), angleDegrees: clipAngle);
            }
            DrawClipAt(g, clipX, clipScale, Color.FromArgb(baseAlpha, accent), angleDegrees: clipAngle);
        }

        g.Restore(state);
    }

    private static (float scale, float originX, float originY) IntroTransform(RectangleF area)
    {
        var maxW = area.Width * 0.62f;
        var maxH = area.Height * 0.36f;
        var scale = Math.Min(maxW / SignatureLogoVector.LogoWidth, maxH / SignatureLogoVector.LogoHeight);
        var drawW = SignatureLogoVector.LogoWidth * scale;
        var drawH = SignatureLogoVector.LogoHeight * scale;
        return (scale, area.X + (area.Width - drawW) / 2f, area.Y + (area.Height - drawH) / 2f);
    }

    private const float SidebarClipX = SignatureLogoVector.ClipEndX + 28f;
    private const float SidebarClipTop = SignatureLogoVector.ClipTop + 2f;
    private const float SidebarTotalWidth = SidebarClipX + SignatureLogoVector.ClipWidth;

    [ThreadStatic] private static Bitmap? _clipSprite;
    [ThreadStatic] private static int _clipSpriteArgb;

    private static Bitmap EnsureClipSprite(Color accent)
    {
        var opaque = Color.FromArgb(255, accent);
        var argb = opaque.ToArgb();
        if (_clipSprite is not null && _clipSpriteArgb == argb) return _clipSprite;
        const int w = 160, h = 142;
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform((w - 2f) / SignatureLogoVector.ClipWidth, (h - 2f) / SignatureLogoVector.ClipHeight);
            g.TranslateTransform(1f / ((w - 2f) / SignatureLogoVector.ClipWidth), 1f / ((h - 2f) / SignatureLogoVector.ClipHeight));
            using var brush = new SolidBrush(opaque);
            g.FillPath(brush, SignatureLogoVector.ThreadClipPath);
        }
        _clipSprite?.Dispose();
        _clipSprite = bmp;
        _clipSpriteArgb = argb;
        return bmp;
    }

    private static (float scale, float originX, float originY) LockupTransform(RectangleF area)
    {
        var scale = Math.Min(area.Width * 0.96f / SidebarTotalWidth, area.Height * 0.86f / SignatureLogoVector.LogoHeight);
        var drawH = SignatureLogoVector.LogoHeight * scale;
        return (scale, area.X + 2f, area.Y + (area.Height - drawH) / 2f);
    }

    internal static RectangleF IntroClipRect(RectangleF introArea)
    {
        var (scale, ox, oy) = IntroTransform(introArea);
        return new RectangleF(
            ox + SignatureLogoVector.ClipEndX * scale,
            oy + SignatureLogoVector.ClipTop * scale,
            SignatureLogoVector.ClipWidth * scale,
            SignatureLogoVector.ClipHeight * scale);
    }

    internal static RectangleF BrandLockupClipRect(RectangleF area)
    {
        var (scale, ox, oy) = LockupTransform(area);
        return new RectangleF(
            ox + SidebarClipX * scale,
            oy + SidebarClipTop * scale,
            SignatureLogoVector.ClipWidth * scale,
            SignatureLogoVector.ClipHeight * scale);
    }

    internal static Bitmap CreateWordmarkSprite(RectangleF introArea)
    {
        var width = Math.Max(2, (int)Math.Ceiling(introArea.Width));
        var height = Math.Max(2, (int)Math.Ceiling(introArea.Height));
        var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        DrawWordmarkAt(g, new RectangleF(0f, 0f, introArea.Width, introArea.Height), 1f);
        return bmp;
    }

    internal static Bitmap CreateClipSprite(int width = 320, int height = 286)
    {
        var accent = Color.FromArgb(255, ResolveAccentColor());
        var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var sx = (width - 2f) / SignatureLogoVector.ClipWidth;
        var sy = (height - 2f) / SignatureLogoVector.ClipHeight;
        g.TranslateTransform(1f, 1f);
        g.ScaleTransform(sx, sy);
        using var brush = new SolidBrush(accent);
        g.FillPath(brush, SignatureLogoVector.ThreadClipPath);
        return bmp;
    }

    internal static void DrawWordmarkAt(Graphics g, RectangleF introArea, float opacity)
    {
        if (opacity <= 0.005f || introArea.Width < 2f || introArea.Height < 2f) return;
        var (scale, ox, oy) = IntroTransform(introArea);
        if (scale <= 0f) return;
        var alpha = Math.Clamp((int)Math.Round(WindowTheme.Text.A * opacity), 0, 255);
        if (alpha == 0) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(ox, oy);
        g.ScaleTransform(scale, scale);
        using var ink = new SolidBrush(Color.FromArgb(alpha, WindowTheme.Text));
        g.FillPath(ink, SignatureLogoVector.ThreadWordmarkPath);
        g.Restore(state);
    }

    internal static void DrawBrandLockup(Graphics g, RectangleF area)
    {
        if (area.Width < 8f || area.Height < 8f) return;
        var (scale, ox, oy) = LockupTransform(area);
        if (scale <= 0f) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(ox, oy);
        g.ScaleTransform(scale, scale);
        using (var ink = new SolidBrush(WindowTheme.Text)) g.FillPath(ink, SignatureLogoVector.ThreadWordmarkPath);
        DrawClipAt(g, SidebarClipX, 1f, ResolveAccentColor(), SidebarClipTop);
        g.Restore(state);
    }

    internal static void DrawClipInBounds(Graphics g, RectangleF bounds, float opacity = 1f)
    {
        if (opacity <= 0.005f || bounds.Width < 1f || bounds.Height < 1f) return;
        var accent = ResolveAccentColor();
        if (accent.A == 0) return;
        var sprite = EnsureClipSprite(accent);
        var srcRect = new RectangleF(1f, 1f, sprite.Width - 2f, sprite.Height - 2f);
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (opacity >= 0.995f && accent.A == 255)
        {
            g.DrawImage(sprite, bounds, srcRect, GraphicsUnit.Pixel);
        }
        else
        {
            var effAlpha = Math.Clamp((accent.A / 255f) * opacity, 0f, 1f);
            using var ia = new System.Drawing.Imaging.ImageAttributes();
            var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = effAlpha };
            ia.SetColorMatrix(cm);
            var pts = new[]
            {
                new PointF(bounds.Left, bounds.Top),
                new PointF(bounds.Right, bounds.Top),
                new PointF(bounds.Left, bounds.Bottom)
            };
            g.DrawImage(sprite, pts, srcRect, GraphicsUnit.Pixel, ia);
        }
        g.Restore(state);
    }

    internal static void DrawSidebarBrandTransition(Graphics g, RectangleF expandedBrand, RectangleF collapsedClip, float panelWidth, double open)
    {
        if (expandedBrand.Width <= 8f || collapsedClip.Width <= 1f) return;
        var clipFrom = BrandLockupClipRect(expandedBrand);
        var t = (float)Math.Clamp(open, 0, 1);
        var wordAlpha = (float)Math.Pow(Math.Max(0.0, t * 2.0 - 1.0), 1.6);
        if (wordAlpha > 0.01f)
        {
            var (scale, ox, oy) = LockupTransform(expandedBrand);
            var alpha = Math.Clamp((int)Math.Round(WindowTheme.Text.A * wordAlpha), 0, 255);
            if (alpha > 0 && scale > 0f)
            {
                var state = g.Save();
                g.SetClip(new RectangleF(0, 0, Math.Max(1f, panelWidth - UiScale.Px(42, 30)), expandedBrand.Bottom + 8f), CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TranslateTransform(ox, oy);
                g.ScaleTransform(scale, scale);
                using var ink = new SolidBrush(Color.FromArgb(alpha, WindowTheme.Text));
                g.FillPath(ink, SignatureLogoVector.ThreadWordmarkPath);
                g.Restore(state);
            }
        }
        var currentClip = new RectangleF(
            collapsedClip.X + (clipFrom.X - collapsedClip.X) * t,
            collapsedClip.Y + (clipFrom.Y - collapsedClip.Y) * t,
            collapsedClip.Width + (clipFrom.Width - collapsedClip.Width) * t,
            collapsedClip.Height + (clipFrom.Height - collapsedClip.Height) * t);
        DrawClipInBounds(g, currentClip, 1f);
    }

    private static void DrawClipAt(Graphics g, float x, float scale, Color color, float top = SignatureLogoVector.ClipTop, float angleDegrees = 0f)
    {
        if (color.A == 0) return;
        var s = g.Save();
        if (Math.Abs(scale - 1f) > 0.0005f || Math.Abs(angleDegrees) > 0.01f)
        {
            var cx = x + SignatureLogoVector.ClipWidth * 0.5f;
            var cy = top + SignatureLogoVector.ClipHeight * 0.5f;
            g.TranslateTransform(cx, cy);
            if (Math.Abs(angleDegrees) > 0.01f) g.RotateTransform(angleDegrees);
            if (Math.Abs(scale - 1f) > 0.0005f) g.ScaleTransform(scale, scale);
            g.TranslateTransform(-SignatureLogoVector.ClipWidth * 0.5f, -SignatureLogoVector.ClipHeight * 0.5f);
        }
        else
        {
            g.TranslateTransform(x, top);
        }
        using var brush = new SolidBrush(color);
        g.FillPath(brush, SignatureLogoVector.ThreadClipPath);
        g.Restore(s);
    }
}
