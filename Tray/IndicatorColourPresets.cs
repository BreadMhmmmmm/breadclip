using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed record IndicatorColourPreset(string Name, int Background, int Wave, int Dot, bool Inverted = false)
{
    internal AppearancePreferences Apply(AppearancePreferences current) => current with { IndicatorBackground=Background,IndicatorAccent=Wave,IndicatorStatus=Dot,IndicatorVisual=Inverted?IndicatorVisual.Inverted:current.IndicatorVisual==IndicatorVisual.Inverted?IndicatorVisual.Classic:current.IndicatorVisual,IndicatorOpacity=Inverted?100:current.IndicatorOpacity };
    internal bool Matches(AppearancePreferences current) => Inverted?current.IndicatorVisual==IndicatorVisual.Inverted:current.IndicatorVisual!=IndicatorVisual.Inverted&&current.IndicatorBackground==Background && current.IndicatorAccent==Wave && current.IndicatorStatus==Dot;
    internal static readonly IndicatorColourPreset[] All =
    [new("Toast",0x080808,0xE2B36F,0x48D17A),new("Frost",0x111820,0xE9F0F7,0x93D9FF),
     new("Mint",0x091A16,0x9BE5C4,0x55DCA2),new("Ocean",0x091725,0x77C8FF,0x6FE6DB),
     new("Lavender",0x181324,0xCBB7FF,0xDCA4EA),new("Cherry",0x211116,0xFFB0BC,0xFF738E),
     new("Sunset",0x21180F,0xFFC17B,0xFFA080),new("Mono",0x101112,0xE9E9E9,0xFFFFFF),
     new("Inverted",0xF7F7F7,0x101010,0x101010,true),
     new("Emerald",0x0A1611,0x5BE59D,0x32C478),new("Amber",0x1D1408,0xFFD166,0xFF9F1C),
     new("Cobalt",0x0A1326,0x7BA7FF,0x4CC9F0),new("Rose",0x22101A,0xFF9EBB,0xFF5C8A),
     new("Neon Lime",0x0D1408,0xC7FF5E,0x7BF1A8),new("Cyber Violet",0x140B29,0xD896FF,0x6BF0FF),
     new("Slate",0x161920,0xC3CCD9,0x8FA3BF),new("Warm Paper",0xF4EFE6,0x3D352E,0xD95D39),
     new("Crimson",0x1F0B0E,0xFF8A8A,0xFF4D4D)];
}

internal sealed class IndicatorColourButton(IndicatorColourPreset preset) : IndicatorPresetButton(preset.Name,preset.Apply,preset.Matches)
{
    internal IndicatorColourPreset Preset => preset;
    private bool _selected, _hovered;
    private Bitmap? _swatchRaster;
    private (Size Size, int Dpi, Color Surface, Color Border, Color Text, bool Selected, bool Hovered, bool Focused, bool FocusCues) _swatchKey;

    internal new void Set(AppearancePreferences value)
    {
        _selected = preset.Matches(value);
        base.Set(value);
        _swatchRaster?.Dispose();
        _swatchRaster = null;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; _swatchRaster?.Dispose(); _swatchRaster = null; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _swatchRaster?.Dispose(); _swatchRaster = null; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 4 || Height < 4) return;
        var key = (Size, DeviceDpi, WindowTheme.Surface, WindowTheme.Border, WindowTheme.Text, _selected, _hovered, Focused, ShowFocusCues);
        if (_swatchRaster is null || _swatchKey != key)
        {
            _swatchRaster?.Dispose();
            _swatchRaster = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            _swatchRaster.SetResolution(DeviceDpi, DeviceDpi);
            using var g = Graphics.FromImage(_swatchRaster);
            PaintSwatchCard(g);
            _swatchKey = key;
        }
        e.Graphics.DrawImageUnscaled(_swatchRaster, Point.Empty);
    }

    private void PaintSwatchCard(Graphics g)
    {
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(1, 1, Width - 3, Height - 3);
        using var card = WindowTheme.Round(rect, 10);
        var bg = _selected ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.14) : (_hovered ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.06) : WindowTheme.Surface);
        using var fill = new SolidBrush(bg);
        using var edge = new Pen(_selected || Focused ? WindowTheme.AccentSelected : (_hovered ? WindowTheme.BorderHover : WindowTheme.Border), _selected ? 2f : 1f);
        g.FillPath(fill, card);
        g.DrawPath(edge, card);

        var bgCol = AppearancePreferences.Colour(preset.Background);
        var waveCol = AppearancePreferences.Colour(preset.Wave);
        var dotCol = AppearancePreferences.Colour(preset.Dot);
        var circleD = Math.Max(16, Math.Min(24, Height / 3));
        var gap = -Math.Max(4, circleD / 4);
        var groupW = circleD * 3 + gap * 2;
        var sx = (Width - groupW) / 2;
        var sy = Math.Max(10, (Height - 28 - circleD) / 2 + 4);
        Color[] swatches = [bgCol, waveCol, dotCol];
        using var ring = new Pen(Color.FromArgb(170, WindowTheme.BorderHover), 1.2f);
        for (var i = 0; i < swatches.Length; i++)
        {
            var r = new Rectangle(sx + i * (circleD + gap), sy, circleD, circleD);
            using var b = new SolidBrush(swatches[i]);
            g.FillEllipse(b, r);
            g.DrawEllipse(ring, r);
        }

        WindowTheme.DrawText(g, preset.Name, UiScale.Font(8.8f, _selected ? FontStyle.Bold : FontStyle.Regular, minPt: 7f),
            new Rectangle(6, sy + circleD + 4, Width - 12, Math.Max(18, Height - (sy + circleD + 8))),
            _selected ? WindowTheme.Text : WindowTheme.Secondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -5));
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) { _swatchRaster?.Dispose(); _swatchRaster = null; }
        base.OnVisibleChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _swatchRaster?.Dispose();
        base.Dispose(disposing);
    }
}
