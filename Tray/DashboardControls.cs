using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal static class DashboardWidgetSurface
{
    internal static bool Toaster => WindowTheme.ActivePresetName == "Toaster" && !SystemInformation.HighContrast;
    internal static Color ChassisInk => Toaster ? Color.FromArgb(17, 18, 22) : WindowTheme.Text;

    internal static void PaintChassis(Graphics g, GraphicsPath path, RectangleF bounds, float scale)
    {
        using var silver = new LinearGradientBrush(bounds, Color.White, Color.Gray, 145f)
        {
            InterpolationColors = new ColorBlend
            {
                Positions = [0, .25f, .65f, 1],
                Colors = [Color.FromArgb(212,216,226), Color.FromArgb(184,188,200),
                    Color.FromArgb(157,162,175), Color.FromArgb(136,141,154)]
            }
        };
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.FillPath(silver, path);
        using var bevel = new LinearGradientBrush(bounds, Color.FromArgb(235, 238, 244), Color.FromArgb(184, 189, 200), 90f);
        using var edge = new Pen(bevel, Math.Clamp(1.15f * scale, 1f, 2f));
        g.DrawPath(edge, path);
        g.Restore(state);
    }

    internal static void PaintMachinedWell(Graphics g, GraphicsPath path, RectangleF bounds, double hover = 0)
    {
        using var face = new LinearGradientBrush(bounds, Color.FromArgb(18,19,24),
            WindowTheme.Blend(Color.FromArgb(22,24,31), WindowTheme.Text, hover * .07), 90f);
        using var lip = new LinearGradientBrush(bounds, Color.FromArgb(35, 37, 43), Color.FromArgb(39, 41, 48), 90f);
        using var edge = new Pen(lip);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.FillPath(face, path);
        g.DrawPath(edge, path);
        g.Restore(state);
    }
    internal static Color PanelColor => SystemInformation.HighContrast ? WindowTheme.Surface
        : WindowTheme.Blend(WindowTheme.Background, WindowTheme.DeckTop, .55);
    internal static Color WellColor => SystemInformation.HighContrast ? WindowTheme.Surface
        : WindowTheme.Blend(WindowTheme.Background, WindowTheme.Input, .72);
    internal static Color Signal => !WindowTheme.Light && !Toaster && !SystemInformation.HighContrast
        ? Color.FromArgb(52, 211, 153) : WindowTheme.Accent;
    internal static Color DataAccent => SystemInformation.HighContrast ? WindowTheme.Text : WindowTheme.AccentSelected;
    internal static Color CpuAccent => Toaster ? Color.FromArgb(164,177,194) : MetricAccent(Color.FromArgb(96, 165, 250));
    internal static Color GpuAccent => Toaster ? DataAccent : MetricAccent(Color.FromArgb(52, 211, 153));
    internal static Color MemoryAccent => Toaster ? Color.FromArgb(139,150,171) : MetricAccent(Color.FromArgb(164, 88, 78));
    internal static Color BoardAccent => Toaster ? Color.FromArgb(176,175,184) : MetricAccent(Color.FromArgb(251, 191, 36));

    private static Color MetricAccent(Color basis) => SystemInformation.HighContrast
        ? WindowTheme.Text
        : WindowTheme.Blend(basis, DataAccent, .22);

    internal static void PaintBadge(Graphics g, RectangleF bounds, float radius, Color tint)
    {
        using var path = WindowTheme.Round(bounds, radius);
        using var fill = new SolidBrush(WindowTheme.Blend(WellColor, tint, .08));
        using var border = new Pen(WindowTheme.Blend(WellColor, tint, .28));
        g.FillPath(fill, path);
        g.DrawPath(border, path);
    }

    internal static void PaintShell(Graphics g, int width, int height, float scale)
    {
        var bounds = new RectangleF(2, 2, width - 5, height - 6);
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        using var shape = WindowTheme.Round(bounds, 15 * scale);
        if (SystemInformation.HighContrast)
        {
            WindowTheme.DrawPanel(g, Rectangle.Round(bounds));
            return;
        }
        if (Toaster)
        {
            PaintChassis(g, shape, bounds, scale);
            return;
        }
        using var fill = new SolidBrush(PanelColor);
        using var rim = new LinearGradientBrush(bounds,
            WindowTheme.Blend(PanelColor, WindowTheme.Text, .10), WindowTheme.Blend(PanelColor, WindowTheme.Text, .04), 90f);
        using var edge = new Pen(rim, Math.Max(1f, 1.5f * scale));
        using (var shadow = new SolidBrush(Color.FromArgb(85, Color.Black)))
        {
            var state = g.Save();
            g.TranslateTransform(0, 3 * scale);
            g.FillPath(shadow, shape);
            g.Restore(state);
        }
        g.FillPath(fill, shape);
        g.DrawPath(edge, shape);
    }

    internal static void PaintWidgetRule(Graphics g, int left, int right, int y)
    {
        if (right <= left) return;
        using var rule = new Pen(WindowTheme.Blend(WellColor, WindowTheme.Text, SystemInformation.HighContrast ? 1 : .09));
        g.DrawLine(rule, left, y, right, y);
    }

    internal static void PaintWell(Graphics g, RectangleF bounds, float radius, float scale = 1f)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        using var shape = WindowTheme.Round(bounds, radius);
        if (Toaster)
        {
            PaintMachinedWell(g, shape, bounds);
            return;
        }
        using var fill = new SolidBrush(WellColor);
        g.FillPath(fill, shape);
        if (SystemInformation.HighContrast)
        {
            using var border = new Pen(WindowTheme.Border);
            g.DrawPath(border, shape);
            return;
        }
        using var rim = new LinearGradientBrush(bounds, Color.FromArgb(WindowTheme.Light ? 85 : 190, Color.Black),
            Color.FromArgb(WindowTheme.Light ? 125 : 18, Color.White), 90f);
        using var edge = new Pen(rim, Math.Max(1, 2 * scale)) { Alignment = PenAlignment.Inset };
        g.DrawPath(edge, shape);
    }
}

internal static class RecordingControlSurface
{
    private static void DrawSmoothBorder(Graphics graphics, GraphicsPath shape, RectangleF bounds, Color topColor, Color baseColor, float width = 1f)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        using var brush = new LinearGradientBrush(bounds, topColor, baseColor, 90f);
        var blend = new ColorBlend(3)
        {
            Colors = [topColor, baseColor, baseColor],
            Positions = [0f, 0.38f, 1f]
        };
        brush.InterpolationColors = blend;
        using var pen = new Pen(brush, width) { Alignment = PenAlignment.Center };
        graphics.DrawPath(pen, shape);
    }

    internal static Color NeumorphicSlabColor => WindowTheme.Light
        ? WindowTheme.Blend(WindowTheme.Background, Color.White, 0.22)
        : WindowTheme.Blend(WindowTheme.Background, WindowTheme.DeckTop, 0.44);

    internal static void PaintNeumorphicCard(Graphics graphics, GraphicsPath shape, RectangleF bounds, double hover = 0, double press = 0, float densityScale = 1f)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        var toaster = DashboardWidgetSurface.Toaster;
        var prevSmooth = graphics.SmoothingMode;
        var prevOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            var s = Math.Clamp(densityScale, 0.6f, 1.8f);
            var light = WindowTheme.Light;
            // 1A Seamless Molded Slate: soft dual-directional shadows scaled with component density, ZERO harsh outer bezel!
            var s1 = graphics.Save();
            graphics.TranslateTransform((toaster ? 4f : 6f) * s, (toaster ? 5f : 7f) * s);
            using (var deep = new SolidBrush(Color.FromArgb(toaster ? 48 : light ? 42 : 88, Color.Black)))
                graphics.FillPath(deep, shape);
            graphics.Restore(s1);

            var s2 = graphics.Save();
            graphics.TranslateTransform((toaster ? 2f : 3f) * s, (toaster ? 2.5f : 3.5f) * s);
            using (var mid = new SolidBrush(Color.FromArgb(toaster ? 57 : light ? 28 : 68, Color.Black)))
                graphics.FillPath(mid, shape);
            graphics.Restore(s2);

            var s3 = graphics.Save();
            var highlightOffset = (toaster ? -2f : -3.5f) * s;
            graphics.TranslateTransform(highlightOffset, highlightOffset);
            using (var hi = new SolidBrush(Color.FromArgb(toaster ? 120 : light ? 220 : 15, Color.White)))
                graphics.FillPath(hi, shape);
            graphics.Restore(s3);

            if (toaster)
            {
                DashboardWidgetSurface.PaintMachinedWell(graphics, shape, bounds, hover);
                return;
            }

            // Seamless matte surface molded from the exact second-tone slab
            var baseTone = NeumorphicSlabColor;
            if (hover > 0.001) baseTone = WindowTheme.Blend(baseTone, WindowTheme.HoverSurface, hover * 0.24);
            if (press > 0.001) baseTone = WindowTheme.Blend(baseTone, WindowTheme.Input, press * 0.20);
            using var fill = new SolidBrush(baseTone);
            graphics.FillPath(fill, shape);
        }
        finally
        {
            graphics.SmoothingMode = prevSmooth;
            graphics.PixelOffsetMode = prevOffset;
        }
    }

    internal static void PaintNeumorphicInset(Graphics graphics, GraphicsPath shape, RectangleF bounds, float densityScale = 1f)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        var prevSmooth = graphics.SmoothingMode;
        var prevOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            var s = Math.Clamp(densityScale, 0.6f, 1.8f);
            var light = WindowTheme.Light;
            var well = WindowTheme.Blend(NeumorphicSlabColor, light ? Color.FromArgb(180, 190, 210) : Color.Black, light ? 0.34 : 0.32);
            using (var fill = new SolidBrush(well))
                graphics.FillPath(fill, shape);

            var clip = graphics.Save();
            graphics.SetClip(shape, CombineMode.Intersect);
            var s1 = graphics.Save();
            graphics.TranslateTransform(2.5f * s, 2.5f * s);
            using (var innerDark = new Pen(Color.FromArgb(light ? 65 : 115, Color.Black), Math.Max(1.2f, 2.5f * s)))
                graphics.DrawPath(innerDark, shape);
            graphics.Restore(s1);
            var s2 = graphics.Save();
            graphics.TranslateTransform(-1.5f * s, -1.5f * s);
            using (var innerLight = new Pen(Color.FromArgb(light ? 190 : 16, Color.White), Math.Max(0.9f, 1.5f * s)))
                graphics.DrawPath(innerLight, shape);
            graphics.Restore(s2);
            graphics.Restore(clip);
        }
        finally
        {
            graphics.SmoothingMode = prevSmooth;
            graphics.PixelOffsetMode = prevOffset;
        }
    }

    internal static void PaintDeck(Graphics graphics, GraphicsPath shape, RectangleF bounds,
        double hover = 0, double press = 0, double emphasis = 0, Color? selectedAccent = null, float densityScale = 1f)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        var prevSmooth = graphics.SmoothingMode;
        var prevOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            var s = Math.Clamp(densityScale, 0.6f, 1.8f);
            // Soft ambient drop shadow for floating Apple glass depth.
            var shadowState = graphics.Save();
            graphics.TranslateTransform(0, (WindowTheme.Light ? 2f : 2.5f) * s);
            using (var drop = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 14 : 42, Color.Black)))
                graphics.FillPath(drop, shape);
            graphics.Restore(shadowState);

            var surface = WindowTheme.DeckTop;
            surface = WindowTheme.Blend(surface, WindowTheme.HoverSurface, hover * .22);
            surface = WindowTheme.Blend(surface, WindowTheme.Input, press * .16);
            var accent = WindowTheme.Accent;
            var top = WindowTheme.Blend(WindowTheme.Blend(surface, WindowTheme.Light ? Color.White : WindowTheme.Text, WindowTheme.Light ? .22 : .03), accent, .04);
            var bottom = WindowTheme.Blend(WindowTheme.DeckBottom, WindowTheme.Background, WindowTheme.Light ? .30 : .86);
            if (emphasis > 0)
            {
                var selected = selectedAccent ?? accent;
                top = WindowTheme.Blend(top, selected, emphasis);
                bottom = WindowTheme.Blend(bottom, selected, emphasis * .88);
            }
            using var fill = new LinearGradientBrush(bounds, top, bottom, 72f);
            graphics.FillPath(fill, shape);

            // Single smooth gradient stroke (no double-stroke corner choppiness).
            var baseEdge = WindowTheme.Blend(WindowTheme.Border, WindowTheme.BorderHover, .48);
            var topEdge = WindowTheme.Light
                ? Color.FromArgb(200, Color.White)
                : WindowTheme.Blend(baseEdge, Color.White, .14);
            DrawSmoothBorder(graphics, shape, bounds, topEdge, baseEdge, Math.Max(0.9f, 1.1f * s));
        }
        finally
        {
            graphics.SmoothingMode = prevSmooth;
            graphics.PixelOffsetMode = prevOffset;
        }
    }

    internal static void PaintGlassIsland(Graphics graphics, GraphicsPath shape, RectangleF bounds, bool recessed = false)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        var prevSmooth = graphics.SmoothingMode;
        var prevOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            if (!recessed)
            {
                var state = graphics.Save();
                graphics.TranslateTransform(0, WindowTheme.Light ? 1.8f : 2.2f);
                using (var shadow = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 12 : 38, Color.Black)))
                    graphics.FillPath(shadow, shape);
                graphics.Restore(state);
            }

            var top = recessed
                ? WindowTheme.Blend(WindowTheme.Background, WindowTheme.Input, .52)
                : WindowTheme.Blend(WindowTheme.DeckTop, WindowTheme.Light ? Color.White : WindowTheme.Text, WindowTheme.Light ? .20 : .025);
            var bottom = recessed
                ? WindowTheme.Blend(WindowTheme.Background, WindowTheme.Surface, .42)
                : WindowTheme.Blend(WindowTheme.DeckBottom, WindowTheme.Background, WindowTheme.Light ? .28 : .86);
            using var fill = new LinearGradientBrush(bounds, top, bottom, 90f);
            graphics.FillPath(fill, shape);

            var baseEdge = recessed
                ? Color.FromArgb(WindowTheme.Light ? 26 : 24, WindowTheme.Text)
                : WindowTheme.Blend(WindowTheme.Border, WindowTheme.BorderHover, .48);
            var topEdge = recessed
                ? baseEdge
                : WindowTheme.Light ? Color.FromArgb(190, Color.White) : WindowTheme.Blend(baseEdge, Color.White, .13);
            DrawSmoothBorder(graphics, shape, bounds, topEdge, baseEdge, 1.1f);
        }
        finally
        {
            graphics.SmoothingMode = prevSmooth;
            graphics.PixelOffsetMode = prevOffset;
        }
    }

    // Style 3 (iOS Control Center): softly lifted inner glass pill closely harmonized with the parent card (no harsh black cutout).
    internal static Color LiftedGlassFace => WindowTheme.Light
        ? WindowTheme.Blend(WindowTheme.Surface, Color.White, .55)
        : WindowTheme.Blend(WindowTheme.DeckTop, WindowTheme.Text, .048);

    internal static void PaintLiftedGlass(Graphics graphics, GraphicsPath shape, RectangleF bounds)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2) return;
        var prevSmooth = graphics.SmoothingMode;
        var prevOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            var top = WindowTheme.Light
                ? WindowTheme.Blend(WindowTheme.Surface, Color.White, .72)
                : WindowTheme.Blend(WindowTheme.DeckTop, WindowTheme.Text, .062);
            var bottom = WindowTheme.Light
                ? WindowTheme.Blend(WindowTheme.DeckBottom, Color.White, .42)
                : WindowTheme.Blend(WindowTheme.DeckTop, WindowTheme.DeckBottom, .42);
            using var fill = new LinearGradientBrush(bounds, top, bottom, 90f);
            graphics.FillPath(fill, shape);

            var baseEdge = Color.FromArgb(WindowTheme.Light ? 22 : 24, WindowTheme.Text);
            var topEdge = WindowTheme.Light
                ? Color.FromArgb(190, Color.White)
                : Color.FromArgb(44, Color.White);
            DrawSmoothBorder(graphics, shape, bounds, topEdge, baseEdge, 1.05f);
        }
        finally
        {
            graphics.SmoothingMode = prevSmooth;
            graphics.PixelOffsetMode = prevOffset;
        }
    }

    internal static void PaintKnob(Graphics graphics, RectangleF bounds, Color accent, double pressure, float? angle = null)
    {
        if (bounds.Width < 4 || bounds.Height < 4) return;
        pressure = Math.Clamp(pressure, 0, 1);
        var state = graphics.Save();
        try
        {
            if (angle is { } tilt)
            {
                graphics.TranslateTransform(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                graphics.RotateTransform(tilt);
                bounds = new RectangleF(-bounds.Width * .68f, -bounds.Height * .46f, bounds.Width * 1.36f, bounds.Height * .92f);
            }
            var material = WindowTheme.Blend(WindowTheme.Raised, accent, .24);
            var light = WindowTheme.Blend(material, Color.White, WindowTheme.Light ? .82 : .42);
            var dark = WindowTheme.Blend(material, Color.Black, WindowTheme.Light ? .27 : .60);
            var drop = (float)(1 - pressure);
            var shadowBounds = bounds;
            shadowBounds.Offset(bounds.Width * .06f, bounds.Height * .13f * drop);
            using var shadow = new SolidBrush(Color.FromArgb((int)(72 * drop), Color.Black));
            Fill(shadow, shadowBounds);
            using var bevel = new LinearGradientBrush(bounds, light, dark, 55f);
            Fill(bevel, bounds);
            var face = RectangleF.Inflate(bounds, -bounds.Width * .15f, -bounds.Height * .16f);
            face.Offset(0, (float)pressure * bounds.Height * .045f);
            using var cap = new LinearGradientBrush(face, WindowTheme.Blend(material, light, .53),
                WindowTheme.Blend(material, dark, .19), 75f);
            Fill(cap, face);
        }
        finally { graphics.Restore(state); }

        void Fill(Brush brush, RectangleF rect)
        {
            if (angle is null) graphics.FillEllipse(brush, rect);
            else
            {
                using var shape = WindowTheme.Round(rect, rect.Height * .29f);
                graphics.FillPath(brush, shape);
            }
        }
    }

    internal static void Paint(Graphics graphics, GraphicsPath shape, RectangleF bounds, Color fill, Color edge, double press = 0)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var state = graphics.Save();
        using var shadow = new SolidBrush(Color.FromArgb((int)(34 * (1 - press)), Color.Black));
        graphics.TranslateTransform(0, 1.25f);
        graphics.FillPath(shadow, shape);
        graphics.Restore(state);

        using var face = new LinearGradientBrush(bounds, WindowTheme.Blend(fill, Color.White, .045 * (1 - press)),
            WindowTheme.Blend(fill, Color.Black, .065), 90f);
        graphics.FillPath(face, shape);
        using var rim = new LinearGradientBrush(bounds, WindowTheme.Blend(edge, WindowTheme.Text, .12 * (1 - press)),
            WindowTheme.Blend(edge, fill, .12), 90f);
        using var outline = new Pen(rim);
        graphics.DrawPath(outline, shape);
    }
}

internal static class ReplaySelectionFlow
{
    internal static Color Colour(Color accent, double position, double? cycle = null)
    {
        var phase = (position - (cycle ?? UiFrameClock.DecorationSeconds * .414)) * Math.Tau;
        var crest = Math.Pow(.5 + .5 * Math.Cos(phase), 3);
        var trail = Math.Pow(.5 + .5 * Math.Cos(phase + 1.05), 2);
        var baseTone = WindowTheme.Blend(accent, WindowTheme.Input, .20 * (1 - trail));
        return WindowTheme.Blend(baseTone, WindowTheme.Light ? WindowTheme.Readable(accent) : Color.White,
            crest * .43 + trail * .10);
    }
}

internal sealed class RecordingToolbar : GlassPanel
{
    // Children inside RecordingToolbar are already individually double-buffered
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x02000000; // WS_CLIPCHILDREN: prevent parent paint from overwriting double-buffered child controls
            return cp;
        }
    }
    private TransitionSurface? _deckCache;
    private int _deckCacheKey;
    private readonly Control _saveActions;
    private readonly RecordingField _record, _target, _gameFocus, _shortcut;
    private readonly RecordingField[] _settings;
    private readonly Button _apply;
    private readonly Control[] _headerControls;
    internal const int DeckHeight = 352;
    private Font _smallControlTitle = UiScale.Font(15f, FontStyle.Bold, minPt: 11f);
    private Font _largeActionFont = UiScale.Font(14f, FontStyle.Bold, minPt: 10.5f);
    private Font _compactActionFont = UiScale.Font(11.5f, FontStyle.Bold, minPt: 9f);
    private Font _controlTitle = UiScale.Font(17f, FontStyle.Bold, minPt: 12.5f);
    private string _appliedUiKey = "";
    private const int ActionGap = 16;
    private const int CompactDockHeight = 478;
    private readonly System.Windows.Forms.Timer _selectionClock = new() { Interval = 32 };
    private bool _gamingPaused;
    internal void SetGamingPaused(bool paused)
    {
        if (_gamingPaused == paused) return;
        _gamingPaused = paused;
        _selectionClock.Enabled = Visible && !paused;
        foreach (var button in _saveActions.Controls.OfType<RoundedButton>()) button.SetGamingPaused(paused);
        if (!paused) InvalidateDecorations();
    }
    private long _lastDecorationTick;
    private UiFrameClock? _qualityClock;
    private void UpdateQualityClock()
    {
        // Quality shimmer now rides on _selectionClock (~30 Hz) instead of a separate 240 Hz
        // UiFrameClock subscription that forced full WS_EX_COMPOSITED toolbar repaints 240x/sec.
        if (_qualityClock is { } clock)
        {
            clock.Unsubscribe(PaintQualityShimmer);
            _qualityClock = null;
        }
    }
    private void PaintQualityShimmer()
    {
        if (FindForm()?.WindowState == FormWindowState.Minimized || PowerLevel <= 0) return;
        foreach (var tile in _settings[1].Controls.OfType<RecordingQualityTile>())
            tile.InvalidateSelectionGlow();
    }
    private readonly UiMotion _powerMotion = new();
    private bool _recording;
    internal double PowerLevel { get; private set; }
    internal bool Recording=>_recording;
    internal void SetRecording(bool recording, bool animate = true)
    {
        if (_recording == recording) return;
        _recording = recording;
        UpdateQualityClock();
        var start = PowerLevel;
        var target = recording ? 1d : 0d;
        if (!animate)
        {
            _powerMotion.Stop();
            PowerLevel = target;
            InvalidateDecorations();
            return;
        }
        _powerMotion.Start(recording ? 420 : 480, progress =>
        {
            PowerLevel = start + (target - start) * progress;
            InvalidateDecorations();
        }, interactive: true);
    }

    internal void PaintPoweredEdge(Graphics graphics, Rectangle bounds, GraphicsPath shape, float scale, float cornerRadius = 0)
    {
        if (DisableDockShimmerPreview) return;
        if (PowerLevel > 0 && !SystemInformation.HighContrast)
            AccentPerimeter.Paint(graphics, bounds, shape, scale, false, WindowTheme.Accent,
                containGlow: true, intensity: .48 * PowerLevel, cornerRadius: cornerRadius);
    }

    private void InvalidateIslandRing(Rectangle rect)
    {
        if (rect.Width < 4 || rect.Height < 4) return;
        var inset = (int)Math.Ceiling(8 * DeviceDpi / 96d);
        var inner = Rectangle.Inflate(rect, -inset, -inset);
        if (inner.Width <= 0 || inner.Height <= 0) { Invalidate(rect); return; }
        using var ring = new Region(rect);
        ring.Exclude(inner);
        Invalidate(ring);
    }

    private void InvalidateDecorations()
    {
        if (!Visible) return;
        if (_powerMotion.Running)
        {
            foreach (var header in _headerControls)
            {
                if (header is RecordingField field) field.InvalidateValueFace();
                else header.Invalidate();
            }
        }
        InvalidateIslandRing(_focusIsland);
        InvalidateIslandRing(_shortcutIsland);
        InvalidateIslandRing(_estimatePill);
        foreach (var tile in _settings.Take(4))
        {
            tile.InvalidateBorderRing();
            foreach (Control control in tile.Controls)
                switch (control)
                {
                    case RecordingChoiceSlider slider: slider.InvalidateFlow(); break;
                    case RecordingDurationDial dial: dial.InvalidateFlow(); break;
                }
        }
    }
    private bool _compact;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Compact { get => _compact; set { if (_compact == value) return; _compact = value; PerformLayout(); Invalidate(true); } }
    private bool Dense=>(FindForm()?.ClientSize.Width??Width)<1600;
    private int SidebarAllowance => FindForm() is RecorderWindow owner
        ? Math.Max(0, UiScale.SidebarExpandedWidth - Math.Max(UiScale.SidebarCollapsedWidth, owner.SidebarLayoutWidth)) : 0;
    private bool StackSave(int width)
    {
        if (Compact) return true;
        if (width <= 1 || FindForm()?.WindowState == FormWindowState.Minimized) return false;
        return width - Padding.Right - SidebarAllowance < UiScale.Px(660, 560);
    }
    // Six columns do not fit a narrow window, so the actions move below the four
    // cards. The sidebar allowance keeps one layout while the sidebar moves.
    private bool TwoRows(int width) => !StackSave(width) && width > 1 && FindForm()?.WindowState != FormWindowState.Minimized &&
        width - Padding.Right - UiScale.DockInset * 2 - SidebarAllowance < UiScale.Px(1500, TallWindow ? 1100 : 900);
    private bool TallWindow => (FindForm()?.ClientSize.Height ?? 0) >= UiScale.Px(1150, 900);
    private static int ActionRowHeight => UiScale.Px(68, 54);
    // A short window gives up the cards' spare height to make room for the second row.
    private int TwoRowTileHeight => TallWindow ? UiScale.DockTileHeight : UiScale.Px(196, 160);
    internal Rectangle SettingsBounds => new(0,0,
        Math.Max(1,StackSave(Width)||TwoRows(Width)?Width-Padding.Right:_saveActions.Left-UiScale.Px(ActionGap, 10)),
        StackSave(Width)?CompactDockHeight:TwoRows(Width)?_settings[0].Bottom:UiScale.DockTotalHeight);
    internal void AlignRightInset(int rightInset)
    {
        rightInset=Math.Max(0,rightInset);
        if(Padding.Right==rightInset)return;
        Padding=new Padding(0,0,rightInset,12);PerformLayout();
    }
    internal RecordingToolbar(Control saveActions, RecordingField record, RecordingField target, RecordingField gameFocus, RecordingField shortcut,
        RecordingField quality, RecordingField frameRate, RecordingField duration, RecordingEstimate estimate, Button apply)
    {
        _record = record; _target = target; _gameFocus=gameFocus; _shortcut = shortcut; _apply = apply;
        _headerControls = [record, gameFocus, shortcut, apply];
        _settings = [target, quality, frameRate, duration, estimate];
        var titles=new[]{"Display","Quality","Frame rate","Replay length"};var glyphs=new[]{"\uE7F4","\uE714",AppIcons.RecordingFilm,AppIcons.RecordingHistory};
        for(var i=0;i<4;i++){_settings[i].TileStyle=true;_settings[i].TileTitle=titles[i];_settings[i].TileGlyph=glyphs[i];}
        _saveActions = saveActions; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = Padding.Empty; BackColor = WindowTheme.Background;
        Controls.AddRange([record, target, quality, frameRate, duration, gameFocus, shortcut, estimate, apply, saveActions]);
        estimate.FrameChanged += PaintEstimateFrame;
        _apply.VisibleChanged += (_, _) => { if (!IsDisposed && !_arranging) PerformLayout(); };
        estimate.ValueChanged += (_, _) =>
        {
            if (IsDisposed || _arranging || _estimatePill.IsEmpty || StackSave(ClientSize.Width)) return;
            var fullWidth = Math.Max(UiScale.Px(420, 320), ClientSize.Width - Padding.Right - UiScale.DockInset * 2);
            RetargetEstimateWidth(EstimateWidth(estimate, fullWidth), _estimatePill.Top, _estimatePill.Height, _estimatePill.Left, newValue: true);
        };
        ConfigureStackControls();
        _selectionClock.Tick += (_, _) => TickDecorations(fromPassive: false);
        UiFrameClock.PassiveTick += OnPassiveFrameTick;
    }
    private void OnPassiveFrameTick() => TickDecorations(fromPassive: true);
    private void TickDecorations(bool fromPassive)
    {
        if (IsDisposed || !Visible || _gamingPaused) return;
        var foreground = UiFrameClock.Foreground;
        var interval = foreground ? 33 : 50;
        if (!fromPassive) _selectionClock.Interval = interval;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_lastDecorationTick != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(_lastDecorationTick, now).TotalMilliseconds < interval - 2) return;
        if (FindForm()?.WindowState == FormWindowState.Minimized || !UiMotion.Enabled) return;
        if (_powerMotion.Running) return;
        _lastDecorationTick = now;
        if (PowerLevel <= 0) { _record.InvalidateValueFace(); return; }
        InvalidateDecorations();
        PaintQualityShimmer();
    }
    internal Rectangle[] SidebarBorders(Control shell)
    {
        if(!Visible||FindForm()!=shell.FindForm())return [];
        var save=_saveActions.Controls.OfType<RoundedButton>().FirstOrDefault();
        return [Rectangle.Empty,
            save is {Enabled:true,AnimatedBorder:true}
                ?shell.RectangleToClient(save.RectangleToScreen(save.ClientRectangle)):Rectangle.Empty];
    }

    internal Rectangle[] SidebarStrips(Control shell,int sidebarWidth)
    {
        if(!Visible||FindForm()!=shell.FindForm()||StackSave(Width)||TwoRows(Width))return [];
        Rectangle BoundsInShell(Control control) => shell.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        var deck=BoundsInShell(this);
        var save=BoundsInShell(_saveActions);
        var cards=_settings.Take(4).Select(BoundsInShell).ToArray();
        var estimate=BoundsInShell(_settings[4]);
        var strips=new List<Rectangle>();
        void AddBand(int top,int bottom,int[] edges)
        {
            if(bottom<=top)return;
            var ordered=edges.Distinct().Order().ToArray();
            for(var i=1;i<ordered.Length;i++)
                if(ordered[i]>ordered[i-1])strips.Add(Rectangle.FromLTRB(ordered[i-1],top,ordered[i],bottom));
        }
        var outside=new[]{sidebarWidth,deck.Left,save.Left,save.Right,shell.Width};
        var title = deck.Left + _record.Right + UiScale.Px(10, 6);
        var titleEnd = title + TextRenderer.MeasureText("Replay controls", _controlTitle).Width + UiScale.Px(8, 5);
        var header=new[]{sidebarWidth,deck.Left,title,titleEnd,BoundsInShell(_gameFocus).Left,BoundsInShell(_shortcut).Left,
            BoundsInShell(_apply).Left,save.Left,save.Right,shell.Width};
        var record = BoundsInShell(_record);
        var rowTop = (record.Bottom + cards[0].Top) / 2;
        AddBand(deck.Top, rowTop, header);

        // The replay tiles and their shared shadows move together at native size.
        // Let the Save Clip surround absorb the resize while its lettering moves at native size.
        var saveFace = SidebarSaveFace(shell);
        AddBand(rowTop, estimate.Top, saveFace.IsEmpty ? outside : [.. outside, saveFace.Left, saveFace.Right]);
        AddBand(estimate.Top, Math.Max(estimate.Bottom, deck.Bottom), outside.Concat([estimate.Left, estimate.Right]).ToArray());
        return strips.ToArray();
    }

    internal Rectangle SidebarSaveFace(Control shell)
    {
        var bounds = shell.RectangleToClient(_saveActions.RectangleToScreen(_saveActions.ClientRectangle));
        var width = UiScale.Px(132, 102);
        return bounds.Width <= width + 2 ? Rectangle.Empty :
            new Rectangle(bounds.Left + (bounds.Width - width) / 2, bounds.Top, width, bounds.Height);
    }

    private Font _stackMiniFont = UiScale.Font(8f, FontStyle.Bold, minPt: 6.5f);
    private Font _stackKeyFont = UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.25f);
    private Font _stackApplyFont = UiScale.Font(10.5f, FontStyle.Bold, minPt: 8f);

    private void SyncScaledResources()
    {
        var key = $"{UiScale.LayoutScale:F3}|{UiScale.FontScale:F3}|{UiScale.DpiScale:F3}|{UiFonts.StyleFamily}";
        if (_appliedUiKey == key) return;
        _appliedUiKey = key;
        _smallControlTitle = UiScale.Font(15f, FontStyle.Bold, minPt: 11f);
        _largeActionFont = UiScale.Font(14f, FontStyle.Bold, minPt: 10.5f);
        _compactActionFont = UiScale.Font(11.5f, FontStyle.Bold, minPt: 9f);
        _controlTitle = UiScale.Font(17f, FontStyle.Bold, minPt: 12.5f);
        _stackMiniFont = UiScale.Font(8f, FontStyle.Bold, minPt: 6.5f);
        _stackKeyFont = UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.25f);
        _stackApplyFont = UiScale.Font(10.5f, FontStyle.Bold, minPt: 8f);
        if (_apply is RoundedButton applyBtn) applyBtn.CornerRadius = (int)Math.Round(UiScale.Radius(15));
        foreach (RoundedButton saveBtn in _saveActions.Controls.OfType<RoundedButton>())
            saveBtn.CornerRadius = (int)Math.Round(UiScale.Radius(22));
    }

    private void ConfigureStackControls()
    {
        // Box 1 (Concept A): Game Only with micro-header + lifted inner glass pill + smooth hover.
        _gameFocus.StackGameOnly = true;
        _gameFocus.Cursor = Cursors.Hand;

        // Box 2 (Concept B): Shortcut rendered as sculpted Apple glass keycaps + smooth hover.
        if (_shortcut.Controls.OfType<RoundedButton>().FirstOrDefault() is { } shortcutBtn)
        {
            shortcutBtn.Borderless = true;
            shortcutBtn.HoverGrow = true;
            shortcutBtn.Cursor = Cursors.Hand;
            shortcutBtn.WithIcon("\uE765", true).IconPainter = (g, rect, color) =>
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var labelH = UiScale.Px(14, 10);
                var labelTop = rect.Top + UiScale.Px(4, 2);
                var labelRect = new Rectangle(rect.Left + 2, labelTop, Math.Max(1, rect.Width - 4), labelH);
                WindowTheme.DrawText(g, "CLIP SHORTCUT", _stackMiniFont, labelRect, WindowTheme.Secondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                var raw = string.IsNullOrWhiteSpace(shortcutBtn.Text) ? "Alt+S" : shortcutBtn.Text;
                var parts = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 0) parts = [raw];

                var padX = UiScale.Px(8, 5);
                var capH = Math.Min(Math.Max(UiScale.Px(18, 16), rect.Height - labelH - UiScale.Px(10, 6)), rect.Height < UiScale.Px(58, 44) ? UiScale.Px(22, 18) : UiScale.Px(26, 20));
                var plusW = UiScale.Px(12, 8);
                var minCapW = UiScale.Px(26, 18);
                var widths = parts.Select(p => Math.Max(minCapW, TextRenderer.MeasureText(p, _stackKeyFont, Size.Empty, TextFormatFlags.NoPadding).Width + padX * 2)).ToArray();
                var totalW = widths.Sum() + Math.Max(0, parts.Length - 1) * plusW;
                var maxTotalW = Math.Max(12f, rect.Width - UiScale.Px(8, 5));
                var scale = totalW > maxTotalW ? maxTotalW / totalW : 1f;
                var curX = rect.Left + (rect.Width - totalW * scale) / 2f;
                var capAreaTop = labelRect.Bottom + UiScale.Px(2, 1);
                var capY = capAreaTop + Math.Max(0f, (rect.Bottom - UiScale.Px(4, 2) - capAreaTop - capH) / 2f);
                var hover = shortcutBtn.HoverAmount;
                var capRadius = UiScale.Radius(7);

                for (var i = 0; i < parts.Length; i++)
                {
                    var w = widths[i] * scale;
                    var capRect = new RectangleF(curX, capY, w, capH);
                    // Subtle keycap base shadow for tactile Apple key depth.
                    var sh = capRect; sh.Offset(0, UiScale.Pxf(1.5f, 1f));
                    using (var shPath = WindowTheme.Round(sh, capRadius))
                    using (var shBrush = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 24 : 72, Color.Black)))
                        g.FillPath(shBrush, shPath);

                    using (var capPath = WindowTheme.Round(capRect, capRadius))
                    {
                        RecordingControlSurface.PaintNeumorphicInset(g, capPath, capRect, densityScale: UiScale.LayoutScale);
                        if (hover > 0.01)
                        {
                            using var hi = new SolidBrush(Color.FromArgb((int)(28 * hover), WindowTheme.Accent));
                            g.FillPath(hi, capPath);
                        }
                    }
                    WindowTheme.DrawText(g, parts[i], _stackKeyFont, Rectangle.Round(capRect),
                        shortcutBtn.Enabled ? WindowTheme.Text : WindowTheme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    curX += w;
                    if (i < parts.Length - 1)
                    {
                        var plusRect = new Rectangle((int)Math.Round(curX), (int)capY, Math.Max(4, (int)Math.Round(plusW * scale)), capH);
                        WindowTheme.DrawText(g, "+", _stackMiniFont, plusRect, WindowTheme.Secondary,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        curX += plusW * scale;
                    }
                }
            };
        }

        // Box 3 (Concept B): Full-card "Apply  ✓" confirmation button with Save Clip's light-bulb EnabledReveal bloom + hover shimmer.
        if (_apply is RoundedButton applyBtn)
        {
            applyBtn.EnabledReveal = true;
            applyBtn.AnimatedBorder = true;
            applyBtn.HoverShimmer = true;
            applyBtn.HoverGrow = true;
            applyBtn.CornerRadius = (int)Math.Round(UiScale.Radius(15));
            applyBtn.Cursor = Cursors.Hand;
            applyBtn.WithIcon("\uE73E", true).IconPainter = (g, rect, color) =>
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var iconSize = UiScale.Px(15, 11);
                var gap = UiScale.Px(7, 4);
                var textW = TextRenderer.MeasureText("Apply", _stackApplyFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                var total = textW + gap + iconSize;
                var startX = rect.Left + (rect.Width - total) / 2;
                var textRect = new Rectangle(startX, rect.Top, textW + 2, rect.Height);
                WindowTheme.DrawText(g, "Apply", _stackApplyFont, textRect, color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var iconRect = new Rectangle(startX + textW + gap, rect.Top + (rect.Height - iconSize) / 2, iconSize, iconSize);
                AppIcons.Draw(g, "\uE73E", iconRect, color);
            };
        }
    }

    private Rectangle _focusIsland, _shortcutIsland, _applyIsland, _estimatePill;
    private double _estStartWidth;
    private double _estDisplayWidth;
    private int _estTargetWidth;
    private bool _arranging;
    private int _lastArrangeMode = -1;

    internal Rectangle SlabBounds
    {
        get
        {
            if (_saveActions is null || _saveActions.Right <= 40) return Rectangle.Empty;
            var pad = UiScale.Pxf(5f, 4f);
            var slabBottom = _estimatePill.Bottom > 40 ? Math.Min(Height - pad * 2f, _estimatePill.Bottom + UiScale.Pxf(14f, 9f)) : Math.Max(10f, Height - UiScale.Pxf(10f, 6f));
            var slab = new RectangleF(pad, pad, Math.Min(Width - pad * 2f, _saveActions.Right + UiScale.Pxf(16f, 10f)), Math.Max(10f, slabBottom - pad));
            if (_compact) slab = new RectangleF(pad, pad, Width - pad * 2, Height - pad * 2);
            return Rectangle.Round(slab);
        }
    }

    internal void CollectResizeRegions(Control shell, List<ResizeRegion> regions)
    {
        if (!Visible || !IsHandleCreated || !shell.IsHandleCreated || Width < 2 || Height < 2) return;
        Rectangle MapRect(Control owner, Rectangle local)
        {
            var r = shell.RectangleToClient(owner.RectangleToScreen(local));
            return new Rectangle(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height));
        }
        Rectangle MapControl(Control c) => MapRect(c, c.ClientRectangle);

        var slab = SlabBounds;
        if (slab.Width > 2 && slab.Height > 2)
        {
            regions.Add(new ResizeRegion(
                "dock-slab",
                MapRect(this, slab),
                UiScale.Radius(24),
                DashboardWidgetSurface.Toaster ? WindowTheme.DeckTop : WindowTheme.Surface,
                RegionContentMode.Stretch,
                ZOrder: 0,
                DrawBorder: true));
        }

        if (_record.Visible && _record.Width > 1 && _record.Height > 1)
        {
            var recBounds = MapControl(_record);
            regions.Add(new ResizeRegion("dock-record", recBounds, UiScale.Radius(14), WindowTheme.DeckTop, RegionContentMode.Centered, ZOrder: 2));

            var titleLeft = _record.Right + UiScale.Px(10, 6);
            var titleRight = Compact ? _saveActions.Left - UiScale.Px(8, 5) : Width - Padding.Right - UiScale.Px(12, 8);
            var titleW = Math.Max(1, titleRight - titleLeft);
            if (titleW > 4)
            {
                var titleLocal = new Rectangle(titleLeft, _record.Top, Math.Min(titleW, UiScale.Px(180, 130)), _record.Height);
                regions.Add(new ResizeRegion("dock-title", MapRect(this, titleLocal), 0, WindowTheme.DeckTop, RegionContentMode.TopLeft, ZOrder: 2));
            }
        }

        var tileRadius = UiScale.Radius(22);
        for (var i = 0; i < 4; i++)
        {
            var tile = _settings[i];
            if (!tile.Visible || tile.Width < 2 || tile.Height < 2) continue;
            regions.Add(new ResizeRegion($"dock-tile-{i}", MapControl(tile), tileRadius, WindowTheme.Surface, RegionContentMode.TopLeft, ZOrder: 2, DrawBorder: true));
        }

        var stackRadius = UiScale.Radius(16);
        if (_focusIsland.Width > 2 && _focusIsland.Height > 2 && _gameFocus.Visible)
            regions.Add(new ResizeRegion("dock-focus", MapRect(this, _focusIsland), stackRadius, WindowTheme.Surface, RegionContentMode.Centered, ZOrder: 2, DrawBorder: true));
        if (_shortcutIsland.Width > 2 && _shortcutIsland.Height > 2 && _shortcut.Visible)
            regions.Add(new ResizeRegion("dock-shortcut", MapRect(this, _shortcutIsland), stackRadius, WindowTheme.Surface, RegionContentMode.Centered, ZOrder: 2, DrawBorder: true));
        if (_apply.Visible && _applyIsland.Width > 2 && _applyIsland.Height > 2)
            regions.Add(new ResizeRegion("dock-apply", MapRect(this, _applyIsland), UiScale.Radius(15), WindowTheme.Surface, RegionContentMode.Centered, ZOrder: 2, DrawBorder: true, SampleInteriorColor: true));

        if (_saveActions.Visible && _saveActions.Width > 2 && _saveActions.Height > 2)
            regions.Add(new ResizeRegion("dock-save", MapControl(_saveActions), tileRadius, WindowTheme.Accent, RegionContentMode.Centered, ZOrder: 3, DrawBorder: true, SampleInteriorColor: true));

        if (_estimatePill.Width > 2 && _estimatePill.Height > 2 && _settings[4].Visible)
            regions.Add(new ResizeRegion("dock-estimate", MapRect(this, _estimatePill), UiScale.Radius(9), WindowTheme.Surface, RegionContentMode.TopLeft, ZOrder: 2, DrawBorder: true));
    }

    private static int EstimateWidth(RecordingEstimate estimate, int fullWidth) =>
        Math.Clamp(estimate.PreferredPillWidth(false), UiScale.Px(220, 160), fullWidth);

    private void RetargetEstimateWidth(int targetWidth, int pillTop, int pillHeight, int inset, bool newValue = false)
    {
        var estimate = (RecordingEstimate)_settings[4];
        var geometryChanged = _estimatePill.Location != new Point(inset, pillTop) || _estimatePill.Height != pillHeight;
        if (targetWidth == _estTargetWidth && !geometryChanged && !newValue) return;

        var animate = !geometryChanged && _estDisplayWidth > 0 && estimate.Revolving;
        _estTargetWidth = targetWidth;
        _estStartWidth = _estDisplayWidth;
        if (!animate)
        {
            _estStartWidth = _estDisplayWidth = targetWidth;
            _estimatePill = new Rectangle(inset, pillTop, targetWidth, pillHeight);
        }
        PlaceEstimateText(animate ? Math.Max((int)Math.Ceiling(_estStartWidth), targetWidth) : targetWidth);
        PaintEstimateFrame(animate ? 0 : 1);
    }

    private void PlaceEstimateText(int width)
    {
        var wasArranging = _arranging;
        _arranging = true;
        try { _settings[4].SetBounds(_estimatePill.Left, _estimatePill.Top, width + 4, _estimatePill.Height + 2); }
        finally { _arranging = wasArranging; }
    }

    private void PaintEstimateFrame(double progress)
    {
        if (_estTargetWidth == 0 || IsDisposed || Disposing) return;
        var estimate = (RecordingEstimate)_settings[4];
        _estDisplayWidth = _estStartWidth + (_estTargetWidth - _estStartWidth) * progress;
        _estimatePill.Width = (int)Math.Round(_estDisplayWidth);
        estimate.TextViewportWidth = _estimatePill.Width;
        // The estimate's buffered window paints both the pill and its text.
        // Keep it at the larger endpoint until the entire animation has finished.
        if (progress == 1 && estimate.Width != _estTargetWidth + 4)
        {
            var dirty = estimate.Bounds;
            PlaceEstimateText(_estTargetWidth);
            Invalidate(dirty);
        }
        estimate.Invalidate();
    }
    private Size Arrange(int width, bool place)
    {
        SyncScaledResources();
        var compact=StackSave(width);
        var available=Math.Max(1,width-Padding.Right);
        var inset = UiScale.DockInset;
        var gap = UiScale.DockGap;
        var fullWidth = Math.Max(UiScale.Px(420, 320), available - inset * 2);
        var layoutWidth = Math.Max(UiScale.Px(420, 320), fullWidth - SidebarAllowance);
        var saveWidth = Math.Max(UiScale.Px(150, 114), (int)Math.Round((layoutWidth - gap * 4) * .20));
        var stackWidth = Math.Clamp((int)Math.Round(layoutWidth * .095), UiScale.Px(116, 94), UiScale.Px(196, 132));
        var leftSpace = Math.Max(1, layoutWidth - saveWidth - stackWidth - gap * 5);
        var displayWidth = (int)Math.Round(leftSpace * .245);
        var qualityWidth = (int)Math.Round(leftSpace * .295);
        var fpsWidth = (int)Math.Round(leftSpace * .245);
        var durationWidth = Math.Max(UiScale.Px(150, 118), leftSpace - displayWidth - qualityWidth - fpsWidth);
        var twoRows = TwoRows(width);
        if(place)
        {
            var headerY = UiScale.Px(8, 5);

            if(compact)
            {
                // Concept C — Vertical Side-Rail HUD layout
                const int railGap = 10;
                var railW = Math.Max(320, available);
                const int topY = 2;
                const int topH = 40;
                _record.SetBounds(0, topY + 1, 104, 38);
                var saveBtnW = Math.Clamp((int)Math.Round(railW * .42), 146, 178);
                _saveActions.SetBounds(railW - saveBtnW, topY, saveBtnW, topH);

                var half = (railW - railGap) / 2;
                const int rowH = 148;
                var row1Top = topY + topH + railGap;
                _settings[0].SetBounds(0, row1Top, half, rowH);
                _settings[1].SetBounds(half + railGap, row1Top, railW - railGap - half, rowH);
                var row2Top = row1Top + rowH + railGap;
                _settings[2].SetBounds(0, row2Top, half, rowH);
                _settings[3].SetBounds(half + railGap, row2Top, railW - railGap - half, rowH);

                var utilTop = row2Top + rowH + railGap;
                const int utilH = 60;
                var utilW = (railW - railGap * 2) / 3;
                var lastUtilW = railW - utilW * 2 - railGap * 2;
                _focusIsland = new Rectangle(0, utilTop, utilW, utilH);
                _shortcutIsland = new Rectangle(utilW + railGap, utilTop, utilW, utilH);
                _applyIsland = new Rectangle((utilW + railGap) * 2, utilTop, lastUtilW, utilH);
                _gameFocus.SetBounds(_focusIsland.Left + 2, _focusIsland.Top + 2, Math.Max(1, _focusIsland.Width - 4), Math.Max(1, _focusIsland.Height - 4));
                _shortcut.SetBounds(_shortcutIsland.Left + 3, _shortcutIsland.Top + 3, Math.Max(1, _shortcutIsland.Width - 6), Math.Max(1, _shortcutIsland.Height - 6));
                _apply.SetBounds(_applyIsland.Left, _applyIsland.Top, Math.Max(1, _applyIsland.Width), Math.Max(1, _applyIsland.Height));

                var estTop = utilTop + utilH + railGap;
                _estDisplayWidth = _estTargetWidth = 0;
                ((RecordingEstimate)_settings[4]).TextViewportWidth = null;
                _estimatePill = new Rectangle(0, estTop, railW, 34);
                _settings[4].Bounds = _estimatePill;
            }
            else if (twoRows)
            {
                var headerH = UiScale.DockHeaderHeight;
                _record.SetBounds(inset, headerY, UiScale.Px(104, 78), headerH);
                var top = headerY + headerH + gap;
                var tileHeight = TwoRowTileHeight;
                var tiles = fullWidth - gap * 3;
                var x = inset;
                foreach (var (tile, share) in _settings.Take(4).Zip(new[] { .24, .27, .245, .245 }))
                {
                    var tileWidth = ReferenceEquals(tile, _settings[3]) ? inset + fullWidth - x : (int)Math.Round(tiles * share);
                    tile.SetBounds(x, top, tileWidth, tileHeight); x += tileWidth + gap;
                }
                // Line the actions up with the cards above; Save Clip takes the last two columns.
                var actionTop = top + tileHeight + gap;
                var actionHeight = ActionRowHeight;
                var actions = _settings[2].Left - gap - inset - gap * 2;
                var small = (int)(actions * .31); // The shortcut can hold four keys.
                _focusIsland = new Rectangle(inset, actionTop, small, actionHeight);
                _shortcutIsland = new Rectangle(inset + small + gap, actionTop, actions - small * 2, actionHeight);
                _applyIsland = Rectangle.FromLTRB(_shortcutIsland.Right + gap, actionTop, _settings[1].Right, actionTop + actionHeight);
                var cardPad = UiScale.Px(2, 1); var scPad = UiScale.Px(4, 2);
                _gameFocus.Bounds = Rectangle.Inflate(_focusIsland, -cardPad, -cardPad);
                _shortcut.Bounds = Rectangle.Inflate(_shortcutIsland, -scPad, -scPad);
                _apply.Bounds = _applyIsland;
                _saveActions.Bounds = Rectangle.FromLTRB(_settings[2].Left, actionTop, inset + fullWidth, actionTop + actionHeight);
                RetargetEstimateWidth(EstimateWidth((RecordingEstimate)_settings[4], fullWidth), actionTop + actionHeight + gap, UiScale.DockEstPillHeight, inset);
            }
            else
            {
                var headerH = UiScale.DockHeaderHeight;
                var rowGap = UiScale.DockGap;
                _record.SetBounds(inset, headerY, UiScale.Px(104, 78), headerH);

                // Middle row: Display | Quality | Frame rate | Replay length | 3-Stack | Save Clip
                var tileTop = headerY + headerH + rowGap;
                var tileHeight = UiScale.DockTileHeight;
                var x = inset;
                _settings[0].SetBounds(x, tileTop, displayWidth, tileHeight); x += displayWidth + gap;
                _settings[1].SetBounds(x, tileTop, qualityWidth, tileHeight); x += qualityWidth + gap;
                _settings[2].SetBounds(x, tileTop, fpsWidth, tileHeight); x += fpsWidth + gap;
                _settings[3].SetBounds(x, tileTop, durationWidth, tileHeight); x += durationWidth + gap;

                // Compact 3-stack utility column (3 separate stacked cards matching tileHeight).
                var stackGap = UiScale.Px(10, 6);
                var boxH = (tileHeight - stackGap * 2) / 3;
                var lastBoxH = tileHeight - boxH * 2 - stackGap * 2;
                _focusIsland = new Rectangle(x, tileTop, stackWidth, boxH);
                _shortcutIsland = new Rectangle(x, tileTop + boxH + stackGap, stackWidth, boxH);
                _applyIsland = new Rectangle(x, tileTop + (boxH + stackGap) * 2, stackWidth, lastBoxH);

                var cardPad = UiScale.Px(2, 1);
                var scPad = UiScale.Px(4, 2);
                _gameFocus.SetBounds(_focusIsland.Left + cardPad, _focusIsland.Top + cardPad, Math.Max(1, _focusIsland.Width - cardPad * 2), Math.Max(1, _focusIsland.Height - cardPad * 2));
                _shortcut.SetBounds(_shortcutIsland.Left + scPad, _shortcutIsland.Top + scPad, Math.Max(1, _shortcutIsland.Width - scPad * 2), Math.Max(1, _shortcutIsland.Height - scPad * 2));
                _apply.SetBounds(_applyIsland.Left, _applyIsland.Top, Math.Max(1, _applyIsland.Width), Math.Max(1, _applyIsland.Height));

                x += stackWidth + gap;
                _saveActions.SetBounds(x, tileTop, Math.Max(UiScale.Px(150, 114), inset + fullWidth - x), tileHeight);

                // Content-hugging bottom Estimated pill with smooth animated width grow/shrink.
                var pillTop = tileTop + tileHeight + rowGap;
                RetargetEstimateWidth(EstimateWidth((RecordingEstimate)_settings[4], fullWidth), pillTop, UiScale.DockEstPillHeight, inset);
            }
            foreach(Control action in _saveActions.Controls)action.Font=compact?_compactActionFont:_largeActionFont;
        }
        return new Size(width, compact ? CompactDockHeight : twoRows
            ? UiScale.DockTotalHeight - UiScale.DockTileHeight + TwoRowTileHeight + gap + ActionRowHeight : UiScale.DockTotalHeight);
    }
    public override Size GetPreferredSize(Size proposedSize)
    {
        var hostWidth = Parent?.ClientSize.Width ?? Width;
        if (Parent?.Parent is TableLayoutPanel table && table.ClientSize.Width > hostWidth)
            hostWidth = Math.Max(hostWidth, table.ClientSize.Width - Parent.Margin.Horizontal);
        var width = Math.Max(Padding.Horizontal + 1, hostWidth);
        if (proposedSize.Width > Padding.Horizontal && proposedSize.Width > 1)
            width = Math.Min(width, proposedSize.Width);
        return Arrange(width, false);
    }
    private bool _hostCheckQueued;
    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        // Changing between one and two rows changes the height while the page is being laid out,
        // and the page can keep the old row height. Check once that layout has finished.
        if (_hostCheckQueued || !IsHandleCreated || Compact) return;
        _hostCheckQueued = true;
        BeginInvoke(() =>
        {
            _hostCheckQueued = false;
            if (IsDisposed || Parent is not { } host || host.ClientSize.Height >= Bottom) return;
            host.PerformLayout(this, nameof(PreferredSize)); host.Parent?.PerformLayout(host, nameof(PreferredSize));
        });
    }
    internal Rectangle DeckBounds()
    {
        if (_saveActions is null) return ClientRectangle;
        var bounds = _record.Bounds;
        foreach (var setting in _settings)
            if (setting.Visible && setting.Width > 0 && setting.Height > 0)
                bounds = Rectangle.Union(bounds, setting.Bounds);
        if (_saveActions.Width > 0 && _saveActions.Height > 0)
            bounds = Rectangle.Union(bounds, _saveActions.Bounds);
        if (_estimatePill.Width > 0 && _estimatePill.Height > 0)
            bounds = Rectangle.Union(bounds, _estimatePill);
        bounds.Inflate(6, 6);
        return Rectangle.Intersect(ClientRectangle, bounds);
    }

    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        if (_saveActions is null || _arranging) return;
        _arranging = true;
        try
        {
            var mode = StackSave(ClientSize.Width) ? 2 : TwoRows(ClientSize.Width) ? 1 : 0;
            Arrange(ClientSize.Width, true);
            if (FindForm() is RecorderWindow { IsDragResizing: true } && mode == _lastArrangeMode)
                Invalidate();
            else
                Invalidate(true);
            _lastArrangeMode = mode;
        }
        finally { _arranging = false; }
    }
    private int ComputeDeckCacheKey()
    {
        var hc = new HashCode();
        hc.Add(Width); hc.Add(Height); hc.Add(_compact); hc.Add(Dense); hc.Add(UiScale.LayoutScale);
        hc.Add(DashboardWidgetSurface.Toaster);
        hc.Add(WindowTheme.Background); hc.Add(WindowTheme.DeckTop); hc.Add(WindowTheme.DeckBottom);
        hc.Add(WindowTheme.Border); hc.Add(WindowTheme.Accent); hc.Add(SystemInformation.HighContrast);
        hc.Add(_focusIsland); hc.Add(_shortcutIsland); hc.Add(_applyIsland); hc.Add(_saveActions?.Bounds);
        hc.Add((int)Math.Round(_gameFocus.HoverProgress * 20));
        hc.Add((int)Math.Round(_shortcut.HoverProgress * 20));
        foreach (var tile in _settings.Take(4)) hc.Add(tile.Bounds);
        return hc.ToHashCode();
    }

    private const bool DisableDockShimmerPreview = true;

    private void RenderDeckGeometry(Graphics graphics)
    {
        graphics.Clear(WindowTheme.Background);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var highContrast = SystemInformation.HighContrast;
        var s = UiScale.LayoutScale;

        // Second-tone molded background slab wrapping the entire Replay Controls dock with subtle outer border
        if (_saveActions is not null && _saveActions.Right > 40)
        {
            var pad = UiScale.Pxf(5f, 4f);
            var slabBottom = _estimatePill.Bottom > 40 ? Math.Min(Height - pad * 2f, _estimatePill.Bottom + UiScale.Pxf(14f, 9f)) : Math.Max(10f, Height - UiScale.Pxf(10f, 6f));
            var slab = new RectangleF(pad, pad, Math.Min(Width - pad * 2f, _saveActions.Right + UiScale.Pxf(16f, 10f)), Math.Max(10f, slabBottom - pad));
            if (_compact) slab = new RectangleF(pad, pad, Width - pad * 2, Height - pad * 2);
            using var slabPath = WindowTheme.Round(slab, UiScale.Radius(24));
            if (DashboardWidgetSurface.Toaster)
                DashboardWidgetSurface.PaintChassis(graphics, slabPath, slab, s);
            else if (!highContrast)
                RecordingControlSurface.PaintNeumorphicCard(graphics, slabPath, slab, densityScale: s * .65f);
            else
            {
                using var slabBrush = new SolidBrush(WindowTheme.Surface);
                graphics.FillPath(slabBrush, slabPath);
                using var slabEdge = new Pen(WindowTheme.Border, Math.Max(0.9f, 1f * s));
                graphics.DrawPath(slabEdge, slabPath);
            }
        }
        var stackRadius = UiScale.Radius(16);
        void PaintStackCard(Rectangle rect, float radius, double hover = 0)
        {
            if (rect.Width <= 2 || rect.Height <= 2) return;
            var r = new RectangleF(rect.X + 1f, rect.Y + 1f, rect.Width - 2f, rect.Height - 2f);
            using var path = WindowTheme.Round(r, radius);
            if (highContrast)
            {
                using var fill = new SolidBrush(WindowTheme.Surface);
                using var edge = new Pen(WindowTheme.Border);
                graphics.FillPath(fill, path);
                graphics.DrawPath(edge, path);
            }
            else RecordingControlSurface.PaintNeumorphicCard(graphics, path, r, hover: hover, densityScale: s);
        }
        PaintStackCard(_focusIsland, stackRadius, _gameFocus.HoverProgress);
        PaintStackCard(_shortcutIsland, stackRadius, _shortcut.HoverProgress);
        var tileRadius = UiScale.Radius(22);
        if (DashboardWidgetSurface.Toaster)
        {
            PaintStackCard(_applyIsland, UiScale.Radius(15));
            if (_saveActions is not null) PaintStackCard(_saveActions.Bounds, tileRadius);
        }
        foreach (var tile in _settings.Take(4))
        {
            if (tile.Width < 2 || tile.Height < 2) continue;
            var cardRect = new RectangleF(tile.Left + 1f, tile.Top + 1f, tile.Width - 2f, tile.Height - 2f);
            using var card = WindowTheme.Round(cardRect, tileRadius);
            if (highContrast)
            {
                using var fill = new SolidBrush(WindowTheme.Surface);
                using var edge = new Pen(WindowTheme.Border);
                graphics.FillPath(fill, card);
                graphics.DrawPath(edge, card);
            }
            else RecordingControlSurface.PaintNeumorphicCard(graphics, card, cardRect, densityScale: s);
        }
    }

    private void PaintEstimatePill(Graphics graphics)
    {
        if (_estimatePill.Width <= 2 || _estimatePill.Height <= 2) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var pillRect = new RectangleF(_estimatePill.X + 1f, _estimatePill.Y + 1f, _estimatePill.Width - 2f, _estimatePill.Height - 2f);
        using var pill = WindowTheme.Round(pillRect, UiScale.Radius(9));
        if (SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(WindowTheme.Border);
            graphics.FillPath(fill, pill);
            graphics.DrawPath(edge, pill);
        }
        else RecordingControlSurface.PaintNeumorphicInset(graphics, pill, pillRect, densityScale: UiScale.LayoutScale);
    }

    internal void PaintSurface(Graphics graphics, bool paintChrome = true)
    {
        if(Width<2||Height<13)return;
        var key = ComputeDeckCacheKey();
        if (_deckCache is null || _deckCache.Width != Width || _deckCache.Height != Height || _deckCacheKey != key)
        {
            if (_deckCache is null || _deckCache.Width != Width || _deckCache.Height != Height)
            {
                _deckCache?.Dispose();
                _deckCache = new TransitionSurface(Width, Height);
            }
            using (var cg = Graphics.FromImage(_deckCache.Image)) RenderDeckGeometry(cg);
            _deckCacheKey = key;
        }
        var src = Rectangle.Intersect(new Rectangle(0, 0, Width, Height), Rectangle.Ceiling(graphics.VisibleClipBounds));
        if (src.Width > 0 && src.Height > 0)
        {
            using var matrix = graphics.Transform;
            var e = matrix.Elements;
            if (Math.Abs(e[0] - 1f) < 0.001f && Math.Abs(e[1]) < 0.001f && Math.Abs(e[2]) < 0.001f && Math.Abs(e[3] - 1f) < 0.001f)
            {
                var dst = new Rectangle(src.X + (int)Math.Round(e[4]), src.Y + (int)Math.Round(e[5]), src.Width, src.Height);
                _deckCache.BlitPreserveClip(graphics, dst, src);
            }
            else
            {
                var prevMode = graphics.CompositingMode;
                var prevInterp = graphics.InterpolationMode;
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.DrawImage(_deckCache.Image, src, src, GraphicsUnit.Pixel);
                graphics.InterpolationMode = prevInterp;
                graphics.CompositingMode = prevMode;
            }
        }
        if (src.IntersectsWith(_estimatePill)) PaintEstimatePill(graphics);
        if (paintChrome)
        {
            var titleLeft = _record.Right + UiScale.Px(10, 6);
            var titleRight = Compact ? _saveActions.Left - UiScale.Px(8, 5) : Width - Padding.Right - UiScale.Px(12, 8);
            var titleWidth = Math.Max(1, titleRight - titleLeft);
            var titleText = Compact ? "Replay" : "Replay controls";
            DockText.Draw(graphics, titleText, Compact ? _smallControlTitle : _controlTitle, new(titleLeft, _record.Top, titleWidth, _record.Height), DashboardWidgetSurface.ChassisInk, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        PaintSurface(args.Graphics);
        if (!DisableDockShimmerPreview && PowerLevel > 0 && !SystemInformation.HighContrast && !AccentPerimeter.SuppressDock)
        {
            var g = args.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            void PaintIslandEdge(Rectangle rect, float radius)
            {
                if (rect.Width <= 2 || rect.Height <= 2) return;
                var r = new RectangleF(rect.X + 1f, rect.Y + 1f, rect.Width - 2f, rect.Height - 2f);
                using var path = WindowTheme.Round(r, radius);
                PaintPoweredEdge(g, rect, path, scale, cornerRadius: radius);
            }
            PaintIslandEdge(_focusIsland, UiScale.Radius(16));
            PaintIslandEdge(_shortcutIsland, UiScale.Radius(16));
            PaintIslandEdge(_estimatePill, UiScale.Radius(9));
        }
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _selectionClock.Enabled = Visible && !_gamingPaused;
        UpdateQualityClock();
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_selectionClock is not null) { _selectionClock.Enabled = Visible && !_gamingPaused; UpdateQualityClock(); }
    }
    protected override void Dispose(bool disposing)
    {if(disposing){UiFrameClock.PassiveTick-=OnPassiveFrameTick;_deckCache?.Dispose();_deckCache=null;_qualityClock?.Unsubscribe(PaintQualityShimmer);_qualityClock=null;_selectionClock.Dispose();_powerMotion.Dispose();}base.Dispose(disposing);}

}

internal sealed class RecordingSwitch : CheckBox
{
    private readonly ControlFace _face;
    private readonly UiMotion _motion = new();
    private readonly UiMotion _hoverMotion = new();
    private readonly UiMotion _pressMotion = new();
    private readonly Font _smallSwitchFont = new(UiFonts.Family, 8f, FontStyle.Bold);
    private double _position, _hoverAmount, _pressAmount;
    private bool _dragging, _didDrag;
    private int _dragStartX;
    private double _dragStartPos;
    private readonly bool _compact;
    internal bool Compact => _compact;
    internal RecordingSwitch(bool compact=false)
    {
        _compact=compact;
        Name = "RecordingSwitch"; AccessibleName = "Recording on or off";
        AutoCheck = compact; TabStop = true;
        if(compact){Name="GameFocusToggle";AccessibleName="Game Only";}
        _face = new ControlFace(DrawFace) { Cursor = Cursors.Hand };
        Controls.Add(_face);
        _face.MouseEnter += (_, _) => AnimateHover(1);
        _face.MouseLeave += (_, _) => { if (!_dragging) AnimateHover(0); };
        _face.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            _dragging = true;
            _didDrag = false;
            _dragStartX = e.X;
            _dragStartPos = _position;
            _face.Capture = true;
            _motion.Stop();
            AnimatePress(1);
        };
        _face.MouseMove += (_, e) =>
        {
            if (!_dragging || !Enabled) return;
            var dx = e.X - _dragStartX;
            if (Math.Abs(dx) > 4) _didDrag = true;
            var s = Math.Clamp(Height / (_compact ? 30f : 40f), 0.65f, 1.45f);
            var pad = (_compact ? 3f : 4f) * s;
            var thumbW = _compact ? Math.Max(12f * s, Math.Min(26f * s, Height - 4f)) : Math.Min(28f * s, (Width - pad * 2f) * 0.45f);
            var maxW = _compact ? Math.Max(34f * s, Width - 6f * s) : Math.Min(94f * s, Width - 4f);
            var travel = Math.Max(14f, maxW - pad * 2f - thumbW);
            _position = Math.Clamp(_dragStartPos + dx / travel, 0d, 1d);
            _face.Invalidate();
        };
        _face.MouseUp += (_, e) =>
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            _face.Capture = false;
            AnimatePress(0);
            if (!_face.ClientRectangle.Contains(e.Location)) AnimateHover(0);
            var targetOn = _didDrag ? _position >= 0.5 : !Checked;
            if (targetOn != Checked)
            {
                OnClick(EventArgs.Empty);
                // Ensure smooth snap even when AutoCheck is false and listener defers Checked update.
                AnimatePosition(Checked ? 1d : 0d);
            }
            else
            {
                AnimatePosition(Checked ? 1d : 0d);
            }
        };
        _face.MouseCaptureChanged += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            AnimatePress(0);
            AnimatePosition(Checked ? 1d : 0d);
        };
    }
    private void AnimatePosition(double target)
    {
        var start = _position;
        if (!Visible || !IsHandleCreated || !UiMotion.Enabled) { _position = target; _face?.Invalidate(); return; }
        _motion.Start(250, t =>
        {
            _position = start + (target - start) * t;
            _face?.Invalidate();
        }, easing: MotionTokens.InspectorEase, interactive: true);
    }
    private void AnimateHover(double target)
    {
        var start = _hoverAmount;
        if (!Visible || !IsHandleCreated || !UiMotion.Enabled) { _hoverAmount = target; _face?.Invalidate(); return; }
        _hoverMotion.Start(160, t => { _hoverAmount = start + (target - start) * t; _face?.Invalidate(); }, interactive: true);
    }
    private void AnimatePress(double target)
    {
        var start = _pressAmount;
        if (!Visible || !IsHandleCreated || !UiMotion.Enabled) { _pressAmount = target; _face?.Invalidate(); return; }
        _pressMotion.Start(130, t => { _pressAmount = start + (target - start) * t; _face?.Invalidate(); }, interactive: true);
    }
    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        if (!_dragging) AnimatePosition(Checked ? 1d : 0d);
    }
    internal void SetCheckedImmediately(bool value)
    {
        if (Checked != value) Checked = value;
        _motion.Stop();
        _position = Checked ? 1d : 0d;
        _face.Invalidate();
    }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); _face?.Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); _face?.Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); _face?.Invalidate(); }
    protected override void OnVisibleChanged(EventArgs e)
    { if (!Visible) { _motion?.Stop(); _hoverMotion?.Stop(); _pressMotion?.Stop(); _hoverAmount = 0; _pressAmount = 0; _position = Checked ? 1 : 0; } base.OnVisibleChanged(e); }
    protected override void WndProc(ref Message message)
    {
        if (_face is not null && NativeControlPainting.Handle(ref message, ClientRectangle, g => DrawFace(g, ClientRectangle))) return;
        base.WndProc(ref message);
    }
    private void DrawFace(Graphics g, Rectangle bounds)
    {
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var s = Math.Clamp(Height / (_compact ? 30f : 40f), 0.65f, 1.45f);
        var swell = (float)(_hoverAmount * 1.4 * s);
        var maxTrackH = _compact ? (Height >= 28 ? 26f : 22f) * Math.Min(1f, s) : 34f * s;
        var trackHeight = Math.Max(1f, Math.Min(maxTrackH, Height - Math.Max(2f, 4f * s)) + swell * 0.7f);
        var maxTrackW = _compact ? Math.Max(34f * s, Width - 6f * s) : Math.Max(56f * s, Math.Min(94f * s, Width - 4f));
        var trackW = Math.Max(1f, Math.Min(maxTrackW, Width - Math.Max(2f, 4f * s)) + swell);
        var track = new RectangleF((Width - trackW) / 2f, (Height - trackHeight) / 2f, trackW, trackHeight);
        // Apple concentric rounded-rectangle geometry scaled cleanly with container height
        var tight = _compact || trackHeight <= 28f * s;
        var trackRadius = Math.Max(4f, (tight ? 7f : 10f) * s);
        using var path = WindowTheme.Round(track, trackRadius);
        using var fill = new SolidBrush(WindowTheme.Blend(WindowTheme.Input, WindowTheme.Accent, _position * (Enabled ? .28 : .10)));
        if (DashboardWidgetSurface.Toaster)
        {
            using var black = new SolidBrush(Color.FromArgb(10, 11, 14));
            using var edge = new Pen(Color.FromArgb(47, 49, 56));
            g.FillPath(black, path);
            g.DrawPath(edge, path);
        }
        else if (!SystemInformation.HighContrast)
        {
            RecordingControlSurface.PaintNeumorphicInset(g, path, track, densityScale: s);
            if (_position > 0.01)
            {
                var insetPad = Math.Max(1.2f, 2f * s);
                var inner = RectangleF.Inflate(track, -insetPad, -insetPad);
                using var innerPath = WindowTheme.Round(inner, Math.Max(3f, trackRadius - insetPad));
                using var onTint = new SolidBrush(Color.FromArgb((int)(185 * _position * (Enabled ? 1 : .45)), WindowTheme.RecordingActive));
                g.FillPath(onTint, innerPath);
                // Preserve debossed inner top-left shadow over the accent fill so On stays 3D neumorphic!
                var clip = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                g.TranslateTransform(2f * s, 2f * s);
                using var innerDark = new Pen(Color.FromArgb(WindowTheme.Light ? 50 : 105, Color.Black), Math.Max(1.2f, 2.2f * s));
                g.DrawPath(innerDark, path);
                g.Restore(clip);
            }
            if (_hoverAmount > 0.01 && Enabled)
            {
                using var hoverRim = new Pen(Color.FromArgb((int)(70 * _hoverAmount), WindowTheme.Light ? WindowTheme.Accent : Color.White), Math.Max(0.9f, 1.1f * s));
                g.DrawPath(hoverRim, path);
            }
            if (!_compact && Parent?.Parent is RecordingToolbar toolbar && toolbar.PowerLevel < 0.99)
                AccentPerimeter.Paint(g, Rectangle.Ceiling(track), path, DeviceDpi / 96f, prominent: true,
                    tint: WindowTheme.Accent, containGlow: true, intensity: .72 * (1 - toolbar.PowerLevel), cornerRadius: trackRadius);
        }
        else
        {
            g.FillPath(fill, path);
            using var edge = new Pen(Enabled ? WindowTheme.Blend(WindowTheme.BorderHover, WindowTheme.Secondary, .3) : WindowTheme.Border);
            g.DrawPath(edge, path);
        }
        var narrow = !_compact && track.Width < 72f * s;
        var thumbPad = (_compact || narrow ? 3f : 4f) * s;
        var thumbHeight = Math.Max(6f, track.Height - thumbPad * 2f);
        // Apple iOS/macOS springy thumb squish when pressed/dragged + subtle hover swell.
        var baseThumbW = _compact ? Math.Max(12f * s, thumbHeight + (trackW > 46f * s ? 4f * s : 0f)) : (narrow ? 18f : 28f) * s;
        var stretch = (float)(_pressAmount * (_compact || narrow ? 4.0 : 6.0) * s + _hoverAmount * 1.2 * s);
        var thumbWidth = Math.Min(track.Width - thumbPad * 2f, baseThumbW + stretch);
        var thumbRadius = Math.Max(3f, (tight ? 4.5f : 6.5f) * s);
        var thumb = new RectangleF(track.Left + thumbPad + (float)((track.Width - thumbWidth - thumbPad * 2f) * _position), track.Top + thumbPad, thumbWidth, thumbHeight);
        using var thumbPath = WindowTheme.Round(thumb, thumbRadius);
        using var thumbShadow = new SolidBrush(Color.FromArgb(44, Color.Black));
        var sh = thumb; sh.Offset(0, Math.Max(0.75f, 1f * s));
        using (var shPath = WindowTheme.Round(sh, thumbRadius)) g.FillPath(thumbShadow, shPath);
        using var thumbFill = new LinearGradientBrush(thumb,
            WindowTheme.Light ? Color.White : Color.FromArgb(248, 250, 255),
            WindowTheme.Light ? Color.FromArgb(236, 238, 244) : Color.FromArgb(215, 222, 235), 90f);
        g.FillPath(thumbFill, thumbPath);
        if(_compact)return;
        var showOn = _position >= .5;
        var label = narrow
            ? (showOn ? new RectangleF(track.Left + 3f * s, track.Top, track.Width - thumbWidth - 6f * s, track.Height)
                : new RectangleF(track.Left + thumbWidth + 3f * s, track.Top, track.Width - thumbWidth - 6f * s, track.Height))
            : (showOn ? new RectangleF(track.Left + 5f * s, track.Top, track.Width - thumbWidth - 11f * s, track.Height)
                : new RectangleF(track.Left + thumbWidth + 6f * s, track.Top, track.Width - thumbWidth - 11f * s, track.Height));
        var labelOpacity = Math.Clamp((Math.Abs(_position - .5) - .16) / .24, 0, 1);
        var labelColor = Color.FromArgb((int)(255 * labelOpacity), Enabled ? WindowTheme.Text : WindowTheme.Muted);
        var labelFont = UiScale.DensityFont(narrow ? 8f : 10f, s, narrow ? FontStyle.Bold : FontStyle.Regular, minPt: 6.75f);
        WindowTheme.DrawText(g, showOn ? "On" : "Off", labelFont, Rectangle.Round(label), labelColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) { using var pen = new Pen(WindowTheme.Accent); g.DrawPath(pen, path); }
    }
    protected override void Dispose(bool disposing) { if (disposing) { _motion.Dispose(); _hoverMotion.Dispose(); _pressMotion.Dispose(); _smallSwitchFont.Dispose(); } base.Dispose(disposing); }
}

// Shared caption/value geometry for editable selectors and the read-only estimate.
internal class RecordingField : GlassPanel
{
    private readonly Control _value;
    private readonly string _caption, _glyph;
    private readonly Font _icon = new("Segoe Fluent Icons", 18);
    private readonly Font _label = new(UiFonts.Family, 9);
    private readonly Font _tileLabel=new(UiFonts.Family,11,FontStyle.Bold);
    private readonly UiMotion _hoverMotion = new();
    private double _hover;
    internal double HoverProgress => _hover;
    internal int PreferredWidth { get; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool TileStyle {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool StackGameOnly {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? TileTitle {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? TileGlyph {get;set;}
    private readonly Font _stackHeaderFont = new(UiFonts.Family, 8f, FontStyle.Bold);
    private readonly Font _stackStateFont = new(UiFonts.Family, 9.5f, FontStyle.Bold);
    internal RectangleF StackWellBounds
    {
        get
        {
            var top = Height < UiScale.Px(64, 48) ? UiScale.Pxf(20f, 15f) : UiScale.Pxf(25f, 18f);
            var bottomPad = UiScale.Pxf(6f, 4f);
            var padX = UiScale.Pxf(7f, 5f);
            return new(padX, top, Math.Max(20f, Width - padX * 2f), Math.Max(18f, Height - top - bottomPad));
        }
    }
    internal void PaintStackGameOnlySurface(Graphics g)
    {
        // Clean open surface directly on the Game Only card (no inner box within a box).
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface, Parent);
    }
    protected virtual string DisplayCaption => _caption;
    protected virtual Color? Indicator => null;
    private bool ShowIcon => Indicator is null && _glyph.Length > 0 && Width >= 300;
    private int CaptionLeft => _value is RecordingSwitch{Compact:true}?4:Indicator is not null ? 30 : ShowIcon ? 40 : 12;
    internal Rectangle CaptionBounds => new(CaptionLeft, 0, DisplayCaption.Length == 0 ? 0 : TextRenderer.MeasureText(DisplayCaption, _label,
        Size.Empty, TextFormatFlags.NoPadding).Width + 8, Height);
    private bool CompactTile => TileStyle && Parent is RecordingToolbar { Compact: true };
    internal Rectangle ValueBounds
    {
        get
        {
            if (CompactTile) return new Rectangle(10, 24, Math.Max(1, Width - 20), Math.Max(1, Height - 30));
            if (TileStyle)
            {
                var top = UiScale.Px(36, 25);
                var padX = UiScale.Px(14, 9);
                var padB = UiScale.Px(10, 6);
                return new Rectangle(padX, top, Math.Max(1, Width - padX * 2), Math.Max(1, Height - top - padB));
            }
            if(StackGameOnly && _value is RecordingSwitch)
            {
                var well = StackWellBounds;
                var labelReserve = UiScale.Px(32, 24);
                var swW = Math.Clamp((int)Math.Round(well.Width - labelReserve), UiScale.Px(46, 36), UiScale.Px(74, 58));
                var swH = Math.Min((int)Math.Floor(well.Height), Math.Max(UiScale.Px(22, 18), Math.Min(UiScale.Px(30, 22), (int)Math.Round(well.Height * 0.88f))));
                return new Rectangle((int)Math.Round(well.Right - swW - UiScale.Px(2, 1)), (int)Math.Round(well.Top + (well.Height - swH) / 2f), swW, swH);
            }
            if (_value is RecordingSwitch { Compact: false }) return new Rectangle(0, 0, Width, Height);
            if (_value is RoundedButton && DisplayCaption.Length == 0 && Height > UiScale.Px(48, 36))
                return new Rectangle(0, 0, Width, Height);
            var left = DisplayCaption.Length == 0 ? (ShowIcon ? 36 : 0) : CaptionBounds.Right;
            var height=_value is RecordingChoiceSlider?72:Math.Min(40,Height);
            return new Rectangle(left, (Height - height) / 2, Math.Max(1, Width - left - 8), height);
        }
    }
    internal RecordingField(string caption, string glyph, Control value, int width)
    {
        PreferredWidth = width; _caption = caption; _glyph = glyph; _value = value;
        Size = new Size(width, 44); Margin = Padding.Empty; BackColor = WindowTheme.Background;
        value.Margin = Padding.Empty; Controls.Add(value);
        if (value is ModernComboBox combo) combo.CoverNativeFrame(this);
        void Track(Control child)
        {
            child.MouseEnter += (_, _) => Hover(1);
            child.MouseLeave += (_, _) => Hover(ClientRectangle.Contains(PointToClient(Cursor.Position)) ? 1 : 0);
            foreach (Control nested in child.Controls) Track(nested);
        }
        Track(this);
        if (value is RecordingSwitch sw)
        {
            Click += (_, _) => { if (StackGameOnly && sw.Enabled) sw.Checked = !sw.Checked; };
            sw.CheckedChanged += (_, _) => { if (StackGameOnly) Invalidate(); };
        }
        value.GotFocus += (_, _) => Invalidate(); value.LostFocus += (_, _) => Invalidate();
        if (value is ComboBox selector)
        { selector.DropDown += (_, _) => Invalidate(); selector.DropDownClosed += (_, _) => Invalidate(); }
    }
    internal void InvalidateValueFace()
    {
        foreach (Control child in _value.Controls)
            if (child is ControlFace face) face.Invalidate();
        if (_value is not (RecordingSwitch or ModernComboBox)) _value.Invalidate();
    }
    internal void InvalidateBorderRing()
    {
        if (!Visible || Width < 4 || Height < 4) return;
        var inset = (int)Math.Ceiling(10 * DeviceDpi / 96d);
        var inner = Rectangle.Inflate(ClientRectangle, -inset, -inset);
        if (inner.Width <= 0 || inner.Height <= 0) { Invalidate(); return; }
        using var ring = new Region(ClientRectangle);
        ring.Exclude(inner);
        Invalidate(ring);
    }
    protected override void OnLayout(LayoutEventArgs args)
    { base.OnLayout(args); if (_value is not null) _value.Bounds = ValueBounds; }
    private void Hover(double target)
    {
        if(TileStyle)return;
        var from = _hover;
        _hoverMotion.Start(WindowTheme.FeedbackDuration, t => { _hover = from + (target - from) * t; Parent?.Invalidate(Bounds, true); });
    }
    internal void PaintHover(Graphics g)
    {
        if (_hover <= 0) return;
        using var path = WindowTheme.Round(Rectangle.Inflate(Bounds, -2, -3), 8);
        using var fill = new SolidBrush(Color.FromArgb((int)(90 * _hover), WindowTheme.BorderHover));
        g.FillPath(fill, path);
        using var border = new Pen(Color.FromArgb((int)(255 * _hover), WindowTheme.BorderHover)); g.DrawPath(border, path);
    }
    protected override void OnVisibleChanged(EventArgs e)
    { if (!Visible) { _hoverMotion?.Stop(); _hover = 0; } base.OnVisibleChanged(e); }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); var g = args.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);
        if(_value is RecordingSwitch{Compact:false}&&Width>150)WindowTheme.DrawText(g,"Recording",_tileLabel,new(110,0,Width-110,Height),WindowTheme.Text,TextFormatFlags.VerticalCenter);
        if (StackGameOnly)
        {
            PaintStackGameOnlySurface(g);
            var headerY = Height < UiScale.Px(64, 48) ? UiScale.Px(4, 2) : UiScale.Px(6, 4);
            var headerPad = UiScale.Px(10, 7);
            WindowTheme.DrawText(g, "Game Only", UiScale.Font(8f, FontStyle.Bold, minPt: 6.5f),
                new Rectangle(headerPad, headerY, Math.Max(1, Width - headerPad * 2), UiScale.Px(15, 11)), WindowTheme.Secondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            var well = StackWellBounds;
            var on = _value is CheckBox cb && cb.Checked;
            var stateRect = new Rectangle((int)well.Left + UiScale.Px(4, 2), (int)well.Top,
                Math.Max(1, _value.Left - (int)well.Left - UiScale.Px(6, 3)), (int)well.Height);
            WindowTheme.DrawText(g, on ? "On" : "Off", UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.25f), stateRect,
                on ? WindowTheme.Text : WindowTheme.Secondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return;
        }
        if(TileStyle)
        {
            if (Parent is RecordingToolbar { PowerLevel: > 0 } toolbar && Width > 2 && Height > 2)
            {
                var tileR = UiScale.Radius(22);
                using var edge = WindowTheme.Round(RectangleF.Inflate(ClientRectangle, -.5f, -.5f), tileR);
                toolbar.PaintPoweredEdge(g, ClientRectangle, edge, DeviceDpi / 96f, cornerRadius: tileR);
            }
            if (CompactTile)
            {
                DockText.Draw(g, TileTitle ?? DisplayCaption, UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.5f), new(12, 5, Math.Max(1, Width - 24), 18), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            var titlePadX = UiScale.Px(16, 10);
            DockText.Draw(g, TileTitle ?? DisplayCaption, UiScale.Font(11f, FontStyle.Bold, minPt: 8f),
                new(titlePadX, UiScale.Px(6, 4), Math.Max(1, Width - titlePadX * 2), UiScale.Px(26, 18)), WindowTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }
        if ((Parent is not RecordingToolbar || SystemInformation.HighContrast) &&
            (_value is ComboBox { DroppedDown: true } || _value is not RecordingSwitch{Compact:true} && ContainsFocus && ShowFocusCues))
        { using var shape = WindowTheme.Round(new Rectangle(0,0,Width-1,Height-1),10); using var border = new Pen(WindowTheme.Accent); g.DrawPath(border,shape); }
        if (Indicator is { } color) { using var brush = new SolidBrush(color); g.FillEllipse(brush, 12, Height / 2 - 4, 8, 8); }
        else if (ShowIcon)
        {
            if (Height <= 34) AppIcons.Draw(g, _glyph, new Rectangle(6, (Height - 16) / 2, 16, 16), WindowTheme.Accent);
            else WindowTheme.DrawText(g, _glyph, _icon, new Rectangle(8,0,24,Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter);
        }
        WindowTheme.DrawText(g, DisplayCaption, _label, CaptionBounds, WindowTheme.Secondary, TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing)
    { if (disposing) { _hoverMotion.Dispose(); _icon.Dispose(); _label.Dispose(); _tileLabel.Dispose(); _stackHeaderFont.Dispose(); _stackStateFont.Dispose(); } base.Dispose(disposing); }
}

internal sealed class RecordingSelector(string caption, string glyph, ComboBox selector, int width)
    : RecordingField(caption, glyph, selector, width) { }

internal sealed class RecordingTargetSelector(ComboBox selector) : RecordingField("Recording", "", selector, 280)
{
    private bool _recording;
    protected override string DisplayCaption => "";
    protected override Color? Indicator => null;
    internal void UpdateState(bool recording)
    {
        if (_recording == recording) return;
        _recording = recording; PerformLayout(); Invalidate();
    }
}

internal sealed class RecordingEstimate : RecordingField
{
    private readonly Control _source;
    private readonly Font _boldFont = new(UiFonts.Family, 9.5f, FontStyle.Bold);
    private readonly Font _regularFont = new(UiFonts.Family, 9.5f, FontStyle.Regular);
    private readonly Font _compactBoldFont = new(UiFonts.Family, 8.5f, FontStyle.Bold);
    private readonly Font _compactRegularFont = new(UiFonts.Family, 8.5f, FontStyle.Regular);
    private readonly UiMotion _revolve = new();
    private string[] _currentSegs = [], _prevSegs = [];
    private bool[] _changedSegs = [];
    private int[] _segDirs = [];
    private double _revolveProgress = 1;
    private long _lastPaintRequest;
    internal event EventHandler? ValueChanged;
    internal event Action<double>? FrameChanged;
    internal bool Revolving => _revolveProgress < 1;
    internal int? TextViewportWidth;

    private static double? LeadingNumber(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"[0-9]+(?:\.[0-9]+)?");
        return m.Success && double.TryParse(m.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static string[] SplitSegments(string text) =>
        string.IsNullOrEmpty(text) ? [] : text.Split(["  ·  "], StringSplitOptions.None);

    internal RecordingEstimate(Control value) : base("", "\uE968", value, 220)
    {
        _source = value;
        _currentSegs = SplitSegments(value.Text ?? "");
        Name = "ReplayEstimateField";
        value.AutoSize = false;
        value.Visible = false;
        value.TextChanged += (_, _) =>
        {
            var next = SplitSegments(value.Text ?? "");
            if (next.SequenceEqual(_currentSegs)) return;
            var prev = _revolveProgress < .5 && _prevSegs.Length == next.Length ? _prevSegs : _currentSegs;
            _prevSegs = prev;
            _currentSegs = next;
            _changedSegs = new bool[next.Length];
            _segDirs = new int[next.Length];
            var anyChanged = false;
            for (var i = 0; i < next.Length; i++)
            {
                var changed = i >= prev.Length || !string.Equals(prev[i], next[i], StringComparison.Ordinal);
                _changedSegs[i] = changed;
                var dir = 1;
                if (changed && i < prev.Length && LeadingNumber(prev[i]) is { } a && LeadingNumber(next[i]) is { } b && b < a) dir = -1;
                _segDirs[i] = dir;
                if (changed) anyChanged = true;
            }
            var animate = anyChanged && prev.Length > 0 && Visible && IsHandleCreated && UiMotion.Enabled;
            _revolveProgress = animate ? 0 : 1;
            ValueChanged?.Invoke(this, EventArgs.Empty);
            if (animate)
                _revolve.Start(MotionTokens.TextGlideMs, progress =>
                {
                    var now = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (progress is > 0 and < 1 && _lastPaintRequest != 0 &&
                        System.Diagnostics.Stopwatch.GetElapsedTime(_lastPaintRequest, now).TotalMilliseconds < 8)
                        return;
                    _lastPaintRequest = now;
                    _revolveProgress = progress;
                    FrameChanged?.Invoke(progress);
                    Invalidate();
                    // The first quality change queues multiple native layouts and paints.
                    // Present this small buffered surface before those posted messages
                    // can hold the estimate on a stale frame until the transition ends.
                    if (progress > 0) Update();
                }, easing: MotionTokens.InspectorEase, interactive: true);
            else
            {
                _revolve.Stop();
                FrameChanged?.Invoke(1);
                Invalidate();
            }
        };
        if (value is Label label) { label.AutoEllipsis = true; label.TextAlign = ContentAlignment.MiddleLeft; }
    }

    private static string CompactSegment(string segment)
    {
        var s = segment;
        var slash = s.IndexOf(" / ", StringComparison.Ordinal);
        if (slash > 0) s = s[..slash];
        return s.Replace(" minutes", " mins").Replace(" minute", " min").Replace(" seconds", " sec");
    }

    internal int PreferredPillWidth(bool compact)
    {
        var boldFont = compact ? UiScale.Font(8.5f, FontStyle.Bold, minPt: 6.75f) : UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.25f);
        var regularFont = compact ? UiScale.Font(8.5f, minPt: 6.75f) : UiScale.Font(9.5f, minPt: 7.25f);
        var sep = compact ? " · " : "  ·  ";
        if (_currentSegs.Length == 0)
        {
            var raw = _source.Text ?? "";
            if (raw.Length == 0) return UiScale.Px(260, 190);
            return TextRenderer.MeasureText(raw, regularFont, Size.Empty, TextFormatFlags.NoPadding).Width + UiScale.Px(56, 38);
        }
        var sepW = TextRenderer.MeasureText(sep, regularFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        var w = UiScale.Px(28, 20) + UiScale.Px(28, 18); // icon/left + right padding inside pill
        for (var i = 0; i < _currentSegs.Length; i++)
        {
            if (i > 0) w += sepW;
            var font = i == 0 ? boldFont : regularFont;
            var seg = compact ? CompactSegment(_currentSegs[i]) : _currentSegs[i];
            w += TextRenderer.MeasureText(seg, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        }
        return w;
    }

    // OnPaint draws the dock backing for screen and native snapshot paints.
    protected override void OnPaintBackground(PaintEventArgs args) { }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);
        var compact = Parent is RecordingToolbar { Compact: true };
        var hPad = compact ? 10 : UiScale.Px(12, 8);
        var vPad = compact ? 3 : UiScale.Px(4, 2);
        var textWidth = Math.Max(1, Math.Min(Width, TextViewportWidth ?? Width) - hPad * 2);
        var textHeight = Math.Max(1, Height - vPad * 2 - (compact ? 0 : 2));
        g.TranslateTransform(hPad, vPad);
        g.SetClip(new Rectangle(0, 0, textWidth, textHeight), CombineMode.Intersect);
        var iconSide = UiScale.Px(16, 12);
        AppIcons.Draw(g, "\uE968", new Rectangle(UiScale.Px(4, 2), (textHeight - iconSide) / 2, iconSide, iconSide), WindowTheme.Accent);
        if (_currentSegs.Length == 0) return;
        var boldFont = compact ? UiScale.Font(8.5f, FontStyle.Bold, minPt: 6.75f) : UiScale.Font(9.5f, FontStyle.Bold, minPt: 7.25f);
        var regularFont = compact ? UiScale.Font(8.5f, minPt: 6.75f) : UiScale.Font(9.5f, minPt: 7.25f);
        var sep = compact ? " · " : "  ·  ";

        var x = compact ? UiScale.Px(24, 18) : UiScale.Px(28, 20);
        var sepWidth = TextRenderer.MeasureText(g, sep, regularFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        var travel = Math.Max(10, textHeight / 2);

        for (var i = 0; i < _currentSegs.Length && x < textWidth; i++)
        {
            if (i > 0)
            {
                WindowTheme.DrawText(g, sep, regularFont, new Rectangle(x, 0, sepWidth + 2, textHeight),
                    WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
                x += sepWidth;
                if (x >= textWidth) break;
            }

            var font = i == 0 ? boldFont : regularFont;
            var baseColor = i == 0 ? WindowTheme.Text : WindowTheme.Secondary;
            var curr = compact ? CompactSegment(_currentSegs[i]) : _currentSegs[i];
            var currW = TextRenderer.MeasureText(g, curr, font, Size.Empty, TextFormatFlags.NoPadding).Width;
            var changed = i < _changedSegs.Length && _changedSegs[i] && _revolveProgress < 1;

            if (changed)
            {
                var prev = i < _prevSegs.Length ? (compact ? CompactSegment(_prevSegs[i]) : _prevSegs[i]) : "";
                var prevW = prev.Length > 0 ? TextRenderer.MeasureText(g, prev, font, Size.Empty, TextFormatFlags.NoPadding).Width : currW;
                var slotW = (int)Math.Round(prevW + (currW - prevW) * _revolveProgress);
                var drawW = Math.Max(prevW, currW) + 2;
                var clip = new Rectangle(x, 0, drawW, textHeight);
                var state = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                var dir = i < _segDirs.Length ? _segDirs[i] : 1;
                if (prev.Length > 0)
                {
                    var outAlpha = (int)Math.Round(255 * Math.Clamp(1 - _revolveProgress * 1.15, 0, 1));
                    if (outAlpha > 1)
                        WindowTheme.DrawText(g, prev, font, new Rectangle(x, -dir * (int)Math.Round(travel * _revolveProgress), drawW, textHeight),
                            Color.FromArgb(outAlpha, baseColor), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
                }
                var inAlpha = (int)Math.Round(255 * Math.Clamp(_revolveProgress * 1.12, 0, 1));
                if (inAlpha > 1)
                    WindowTheme.DrawText(g, curr, font, new Rectangle(x, dir * (int)Math.Round(travel * (1 - _revolveProgress)), drawW, textHeight),
                        Color.FromArgb(inAlpha, baseColor), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
                g.Restore(state);
                x += slotW;
            }
            else
            {
                WindowTheme.DrawText(g, curr, font, new Rectangle(x, 0, currW + 2, textHeight),
                    baseColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis, transparentSurface: true);
                x += currW;
            }
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) { _revolve?.Stop(); _revolveProgress = 1; FrameChanged?.Invoke(1); }
        base.OnVisibleChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _revolve.Dispose(); _boldFont.Dispose(); _regularFont.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class RecorderStatusBar : GlassPanel
{
    private readonly RoundedButton _settings = new RoundedButton("Recording settings");
    private string _state = "Starting…", _previousState = "Starting…", _detail = "", _profile = "";
    private readonly UiMotion _statusMotion = new();
    private double _statusProgress = 1;
    private bool _recording;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string ShortcutName { get; set; } = "Alt+S";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string DetectedGame { get; set; } = "";
    internal string ShortcutHint => $"{ShortcutName} saves replay";
    internal event Action? SettingsRequested;
    internal event Action? DiagnosticsRequested;
    internal Rectangle SettingsButtonBounds => _settings.Bounds;
    private bool HasError => _state.StartsWith("Capture failed:", StringComparison.Ordinal) || _state.StartsWith("Recording interrupted", StringComparison.Ordinal);
    internal RecorderStatusBar()
    {
        Name = "RecorderStatusBar"; Dock = DockStyle.Fill; Margin = Padding.Empty;
        AccessibleRole = AccessibleRole.StatusBar;
        _settings.WithIcon("\uE713", true);
        _settings.AutoSize = false;
        _settings.MinimumSize = Size.Empty;
        Controls.Add(_settings); _settings.Click += (_, _) => SettingsRequested?.Invoke();
        Click += (_, _) => { if (HasError) DiagnosticsRequested?.Invoke(); };
    }
    internal void UpdateState(string status, string lastSaved, bool recording, string profile)
    {
        _recording = recording;
        var next = recording ? "Recording" : status;
        if (_state != next)
        {
            _previousState = _statusProgress < .5 ? _previousState : _state;
            _state = next;
            if (Visible && IsHandleCreated)
                _statusMotion.Start(290, progress => { _statusProgress = progress; Invalidate(new Rectangle(38, 0, 175, Height)); },
                    easing: MotionTokens.InspectorEase);
        }
        Cursor = HasError ? Cursors.Hand : Cursors.Default;
        _detail = status + "\n" + lastSaved; _profile = profile;
        AccessibleName = $"{_state}. {status}. {lastSaved}. {profile}. {ShortcutHint}. Recordings stay on this PC.";
        AccessibleDescription = _detail; Invalidate();
    }
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        var btnW = UiScale.Px(40, 36);
        var inset = UiScale.Px(4, 3);
        var btnH = Math.Min(Math.Max(1, Height - inset * 2), UiScale.Px(36, 30));
        var top = Math.Max(0, (Height - btnH) / 2);
        _settings?.SetBounds(Math.Max(0, Width - btnW - UiScale.Px(10, 6)), top, Math.Min(btnW, Width), btnH);
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); var g = args.Graphics;
        using var border = new Pen(WindowTheme.StatusBorder); g.DrawLine(border, 0, 0, Width, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var dotX = UiScale.Px(20, 12);
        var dotSide = UiScale.Px(8, 6);
        using var status = new SolidBrush(_recording ? WindowTheme.Accent : WindowTheme.Muted);
        g.FillEllipse(status, dotX, (Height - dotSide) / 2, dotSide, dotSide);
        var stateLeft = dotX + dotSide + UiScale.Px(10, 8);
        var stateWidth = UiScale.Px(170, 126);
        if(HasError)
        {
            WindowTheme.DrawText(g,$"{_state} · Click to report",Font,new Rectangle(stateLeft,0,Math.Max(1,Width-stateLeft-UiScale.Px(58, 48)),Height),WindowTheme.Accent,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis, transparentSurface: true);return;
        }
        var state = g.Save();
        var statusBounds = new Rectangle(stateLeft, 0, stateWidth, Height);
        g.SetClip(statusBounds, CombineMode.Intersect);
        if (_statusProgress < 1)
        {
            var outgoing = statusBounds;
            outgoing.Offset(0, -(int)Math.Round(5 * _statusProgress));
            WindowTheme.DrawText(g, _previousState, Font, outgoing,
                Color.FromArgb((int)(255 * (1 - _statusProgress)), WindowTheme.Text),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        statusBounds.Offset(0, (int)Math.Round(5 * (1 - _statusProgress)));
        WindowTheme.DrawText(g, _state, Font, statusBounds, Color.FromArgb((int)(255 * _statusProgress), WindowTheme.Text),
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
        g.Restore(state);
        var divX = UiScale.Px(220, 158);
        var divPad = UiScale.Px(14, 9);
        g.DrawLine(border, divX, divPad, divX, Math.Max(divPad + 1, Height - divPad));
        var hintLeft = UiScale.Px(238, 172);
        var hintWidth = UiScale.Px(230, 155);
        WindowTheme.DrawText(g, ShortcutHint, Font, new Rectangle(hintLeft, 0, hintWidth, Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        var midLeft = UiScale.Px(490, 342);
        var rightReserve = UiScale.Px(290, 215);
        if (Width > UiScale.Px(1000, 740)) WindowTheme.DrawText(g,DetectedGame.Length>0?"Game · "+DetectedGame:"Recordings stay on this PC", Font, new Rectangle(midLeft, 0, Math.Max(120,Width-midLeft-rightReserve), Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        var profileW = UiScale.Px(205, 150);
        var profileRightPad = UiScale.Px(60, 44);
        WindowTheme.DrawText(g, _profile, Font, new Rectangle(Math.Max(midLeft, Width - profileW - profileRightPad), 0, profileW, Height), WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _statusMotion.Dispose();
        base.Dispose(disposing);
    }
    
}
