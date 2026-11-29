using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace InstantReplay.Tray;

// Capture the current text composition when retargeting, so rapid changes stay continuous.
internal sealed class SlidingValueLabel : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Centered {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SlideDirection {get;set;}=1;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int TransitionDuration {get;set;}=MotionTokens.TextGlideMs;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int StaggerDelayMs {get;set;}
    internal bool UseHighRefresh = true;
    internal bool Animating => _motion.Running;
    private int _direction=1;
    private Font? _subtitleFont;
    private string _subtitle = "", _currentSubtitle = "";
    private int _subtitleHeight;
    private readonly ImageAttributes _alphaAttrs = new();
    private readonly ColorMatrix _alphaMatrix = new() { Matrix00 = 1, Matrix11 = 1, Matrix22 = 1, Matrix33 = 1, Matrix44 = 1 };

    internal void ConfigureSubtitle(Font font, int height)
    {
        _subtitleFont = font;
        _subtitleHeight = height;
        ResetRaster();
        Invalidate();
    }

    internal void SetValue(string value, string subtitle)
    {
        if (Text == value && _subtitle == subtitle) return;
        _subtitle = subtitle;
        if (Text != value) Text = value;
        else UpdateValue();
    }
    private readonly UiMotion _motion = new();
    private Bitmap? _previous,_currentRaster;
    private string _current = "";
    private string? _rasterStyle;
    private double _progress = 1;

    internal SlidingValueLabel()
    {
        AccessibleRole = AccessibleRole.StaticText;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor, true);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (_motion is not null) UpdateValue();
    }

    private void UpdateValue()
    {
        if (!Visible || !IsHandleCreated || Width < 1 || Height < 1 || _current.Length == 0)
        {
            _current = Text; _currentSubtitle = _subtitle; ResetRaster();
            Settle();
            return;
        }
        var previous = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        previous.SetResolution(DeviceDpi, DeviceDpi);
        using (var graphics = Graphics.FromImage(previous)) DrawValue(graphics);
        _previous?.Dispose();
        _previous = previous;
        _current = Text; _currentSubtitle = _subtitle; ResetRaster();
        _direction=SlideDirection<0?-1:1;
        var delay = Math.Max(0, StaggerDelayMs);
        var duration = Math.Max(1, TransitionDuration);
        var total = duration + delay;
        _progress = 0;
        _motion.Start(total, raw =>
        {
            var elapsedMs = raw * total;
            _progress = elapsedMs <= delay ? 0 : MotionTokens.TextGlideEase(Math.Clamp((elapsedMs - delay) / duration, 0, 1));
            Invalidate();
        }, Settle, easing: t => t, interactive: true, highRefresh: UseHighRefresh);
    }

    private void Settle()
    {
        _motion?.Stop();
        _progress = 1;
        _previous?.Dispose();
        _previous = null;
        Invalidate();
    }
    private void DrawAlpha(Graphics graphics, Bitmap bitmap, int y, float alpha)
    {
        if (alpha <= 0.004f) return;
        if (alpha >= 0.996f) { graphics.DrawImageUnscaled(bitmap, 0, y); return; }
        _alphaMatrix.Matrix33 = alpha;
        _alphaAttrs.SetColorMatrix(_alphaMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
        graphics.DrawImage(bitmap, new Rectangle(0, y, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, _alphaAttrs);
    }
    private void DrawValue(Graphics graphics)
    {
        var travel = Math.Clamp((int)Math.Round(Font.GetHeight() * 0.92f), 14, Math.Max(14, Height));
        var p = (float)_progress;
        if (_previous is not null)
            DrawAlpha(graphics, _previous, -_direction * (int)Math.Round(p * travel), Math.Clamp(1f - p * 1.15f, 0f, 1f));
        EnsureRaster();
        if (_currentRaster is not null)
            DrawAlpha(graphics, _currentRaster, _direction * (int)Math.Round((1f - p) * travel), _previous is null ? 1f : Math.Clamp(p * 1.12f, 0f, 1f));
    }
    private void ResetRaster(){_currentRaster?.Dispose();_currentRaster=null;}
    private void EnsureRaster()
    {
        if (_rasterStyle != UiFonts.StyleFamily) { ResetRaster(); _rasterStyle = UiFonts.StyleFamily; }
        if(_currentRaster is not null||Width<1||Height<1||_current.Length==0)return;
        // Rasterize through the same native font path once, then translate that
        // unchanged glyph image throughout the transition. This avoids GDI/GDI+
        // weight changes and keeps ClearType colors out of translucent sprites.
        using var mask=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);mask.SetResolution(DeviceDpi,DeviceDpi);
        using(var g=Graphics.FromImage(mask))
        {
            g.Clear(Color.Black);
            using var fitted=DockText.SmallerFont(g,_current,Font,Width);
            var hasSubtitle = _subtitleFont is not null && _currentSubtitle.Length > 0;
            var value = new Rectangle(0, 0, Width, hasSubtitle ? Math.Max(1, Height - _subtitleHeight) : Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (Centered ? TextFormatFlags.HorizontalCenter : 0);
            TextRenderer.DrawText(g, _current, fitted ?? Font, value, Color.White, Color.Black, flags);
            if (hasSubtitle)
                TextRenderer.DrawText(g, _currentSubtitle, _subtitleFont!, new Rectangle(0, value.Bottom, Width, _subtitleHeight), Color.White, Color.Black, flags);
        }
        var rectangle=new Rectangle(0,0,Width,Height);
        var pixels=mask.LockBits(rectangle,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var data=new byte[pixels.Stride*Height];Marshal.Copy(pixels.Scan0,data,0,data.Length);mask.UnlockBits(pixels);
        var ink=ForeColor;
        for(var offset=0;offset<data.Length;offset+=4)
        {
            var alpha=(data[offset]+data[offset+1]+data[offset+2])/3;
            data[offset]=(byte)(ink.B*alpha/255);data[offset+1]=(byte)(ink.G*alpha/255);data[offset+2]=(byte)(ink.R*alpha/255);data[offset+3]=(byte)alpha;
        }
        _currentRaster=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);_currentRaster.SetResolution(DeviceDpi,DeviceDpi);
        var target=_currentRaster.LockBits(rectangle,ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);Marshal.Copy(data,0,target.Scan0,data.Length);_currentRaster.UnlockBits(target);
    }
    internal void PaintSnapshot(Graphics graphics)
    {
        OnPaintBackground(new PaintEventArgs(graphics,ClientRectangle));
        DrawValue(graphics);
    }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics, this, BackColor);
    protected override void OnPaint(PaintEventArgs e) => DrawValue(e.Graphics);
    protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e);ResetRaster(); Settle(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e);ResetRaster(); Settle(); }
    protected override void OnFontChanged(EventArgs e){base.OnFontChanged(e);ResetRaster();Settle();}
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) Settle(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _motion.Dispose(); _alphaAttrs.Dispose(); _previous?.Dispose();ResetRaster(); }
        base.Dispose(disposing);
    }
}
