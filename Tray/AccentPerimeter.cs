using System.Drawing.Drawing2D;
namespace InstantReplay.Tray;

// Shared perimeter language for recording controls and the primary clip actions.
internal static class AccentPerimeter
{
    [ThreadStatic]internal static bool SuppressDock;
    private static double _pausedOffset;
    private static double? _frozenAt;
    internal static void Pause()
    {
        if (_frozenAt is null) _frozenAt = UiFrameClock.DecorationSeconds - _pausedOffset;
    }
    internal static void Resume()
    {
        if (_frozenAt is { } frozen)
        {
            _pausedOffset = UiFrameClock.DecorationSeconds - frozen;
            _frozenAt = null;
        }
    }
    private static double EffectiveSeconds => _frozenAt ?? (UiFrameClock.DecorationSeconds - _pausedOffset);
    internal static void Paint(Graphics g,Rectangle bounds,GraphicsPath shape,float scale,bool prominent,Color? tint=null,bool containGlow=false,double intensity=1,float cornerRadius=0)
    {
        if(bounds.Width<2||bounds.Height<2||!UiMotion.Enabled)return;
        var period = prominent ? 7d : 9d;
        var phase = EffectiveSeconds % period / period;
        var angle = (float)((phase - .23 * Math.Sin(phase * Math.Tau) / Math.Tau) * 360);
        intensity *= .82;
        var warm=tint??WindowTheme.ToastLight;
        int Opacity(int alpha) => (int)Math.Round(alpha * intensity);
        if(WindowTheme.Light)
        {
            // An ink-colored traveling accent remains visible against paper.
            var ink=EditorTrackColors.OnSurface(warm);
            while(WindowTheme.Contrast(ink,WindowTheme.Surface)<3)ink=WindowTheme.Blend(ink,Color.Black,.15);
            using var lightSweep=new LinearGradientBrush(bounds,Color.Transparent,Color.Transparent,angle)
            {InterpolationColors=new ColorBlend{Colors=[Color.FromArgb(Opacity(25),ink),Color.FromArgb(Opacity(60),ink),Color.FromArgb(Opacity(245),ink),Color.FromArgb(Opacity(60),ink),Color.FromArgb(Opacity(25),ink)],Positions=[0,.36f,.5f,.64f,1]}};
            using var lightEdge=new Pen(lightSweep,2*scale);g.DrawPath(lightEdge,shape);return;
        }
        ColorBlend Blend(int strength)=>new()
        {
            Colors=[Color.FromArgb(Opacity(18),warm),Color.FromArgb(Opacity(strength/3),warm),Color.FromArgb(Opacity(strength),Color.White),Color.FromArgb(Opacity(strength/3),warm),Color.FromArgb(Opacity(18),warm)],
            Positions=[0,.32f,.5f,.68f,1]
        };
        using var halo=new LinearGradientBrush(bounds,Color.Transparent,Color.Transparent,angle){InterpolationColors=Blend(prominent?125:65)};
        if (containGlow && cornerRadius > 0)
        {
            // Fast inner-glow path: stroking a 3*scale pen inset by 1.5*scale covers the exact
            // same inner 3px perimeter as a 6*scale pen clipped to shape, without expensive
            // GDI+ anti-aliased path-clip region rasterization on every 30 Hz border tick.
            var inset = 1.5f * scale;
            var inner = new RectangleF(bounds.X + inset, bounds.Y + inset, Math.Max(1f, bounds.Width - inset * 2), Math.Max(1f, bounds.Height - inset * 2));
            using var innerShape = WindowTheme.Round(inner, Math.Max(1f, cornerRadius - inset));
            using var innerBloom = new Pen(halo, 3 * scale);
            g.DrawPath(innerBloom, innerShape);
        }
        else if (containGlow)
        {
            using var bloom=new Pen(halo,6*scale);
            var state = g.Save();
            g.SetClip(shape, CombineMode.Intersect);
            g.DrawPath(bloom, shape);
            g.Restore(state);
        }
        else { using var bloom=new Pen(halo,6*scale); g.DrawPath(bloom,shape); }
        using var sweep=new LinearGradientBrush(bounds,Color.Transparent,Color.Transparent,angle){InterpolationColors=Blend(235)};
        using var edge=new Pen(sweep,1.8f*scale);g.DrawPath(edge,shape);
    }
}
