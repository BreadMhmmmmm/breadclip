using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace InstantReplay.Tray;

// A single painted pill travels behind the existing native buttons. Each
// button paints the intersecting slice, retaining native keyboard/accessibility.
internal sealed class NavigationSidebar : GlassPanel
{
    protected override CreateParams CreateParams
    {get{var parameters=base.CreateParams;if(Segmented && Name != "RecordingPresetChoices" || Name == "Sidebar")parameters.ExStyle|=0x02000000;return parameters;}}
    private readonly UiMotion _motion = new();
    private double _drift;
    private readonly System.Windows.Forms.Timer _iconTimer = new() { Interval = 16 };
    private readonly Stopwatch _iconClock = new();
    private Form? _owner;
    private double _iconPhase;
    private RectangleF _pill;
    private Rectangle _selectionTarget;
    private Color _selectionColor;
    private readonly bool _horizontal;
    internal bool Horizontal => _horizontal;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Control, double>? SegmentWeight { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Segmented {get;set;}
    internal bool Cards=>Name=="CropAspectChoices";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool UnderlineSelection { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool HeaderButtons { get; set; }
    private void PresentSelection(RectangleF previous, RectangleF current)
    {
        // Keep the animation on the normal buffered paint path. Forcing an
        // immediate erase/redraw of every child on every frame made the pill
        // visibly hitch as the native controls repainted in sequence.
        if (Name == "Sidebar")
        {
            var dirty = Rectangle.Ceiling(RectangleF.Union(previous, current));
            dirty.Inflate(4, 4);
            Invalidate(dirty, invalidateChildren: true);
            return;
        }
        Invalidate(false);
        foreach (Control button in Controls)
            if (previous.IntersectsWith(button.Bounds) || current.IntersectsWith(button.Bounds))
                button.Invalidate(false);
    }
    internal Control? AnimatedItem => _iconTimer.Enabled ? _selected : null;
    internal NavigationSidebar(bool horizontal = false)
    {
        _horizontal = horizontal;
        _iconTimer.Tick += (_, _) =>
        {
            RefreshIconAnimation();
            if (!_iconTimer.Enabled) return;
            _iconPhase = _iconClock.Elapsed.TotalSeconds / 4 % 1;
            if(Name=="EditorToolTabs"){Invalidate();_selected?.Invalidate();}
            else _selected?.Invalidate(new Rectangle(0, 0, Math.Min(_selected.Width, UiScale.Px(42, 30)), _selected.Height));
        };
    }
    private bool CanAnimate => UiFrameClock.Foreground && Name != "CustomisationSections" && !IsDisposed && !Disposing && (Name=="EditorToolTabs"&&_selected is not null||_selected is RoundedButton { Glyph: "\uE80F" or "\uE8A5" or "\uE713" or "\uE790" }) &&
        Visible && IsHandleCreated && _owner is { Visible: true, WindowState: not FormWindowState.Minimized } && UiMotion.Enabled;
    private void RefreshIconAnimation()
    {
        if (CanAnimate)
        { if (!_iconTimer.Enabled) { _iconClock.Start(); _iconTimer.Start(); } }
        else if (_iconTimer.Enabled)
        { _iconTimer.Stop(); _iconClock.Stop(); }
    }
    private void OwnerMoved(object? sender,EventArgs e)
    {
        if(_horizontal||_owner is null||Name=="CustomisationSections")return;
        // LocationChanged runs inside Windows' move loop; queue one normal
        // buffered repaint so window dragging cannot synchronously block it.
        _drift=Math.Sin((_owner.Left*.7+_owner.Top*.5)/180d);
        Invalidate(true);
    }
    private void OwnerChanged(object? sender, EventArgs e) => RefreshIconAnimation();
    internal void PaintNavigationIcon(Graphics graphics, RoundedButton button, string? glyph, Rectangle bounds, Color color, bool animate = true)
    {
        if (!AppIcons.Draw(graphics, glyph, bounds, color, animate && AnimatedItem == button ? _iconPhase : null))
            WindowTheme.DrawText(graphics,glyph,button.Font,bounds,color,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e); _owner = FindForm();
        if (_owner is not null) { _owner.VisibleChanged += OwnerChanged; _owner.Resize += OwnerChanged;_owner.Activated+=OwnerChanged;_owner.Deactivate+=OwnerChanged;_owner.LocationChanged+=OwnerMoved; }
        if(_owner is not null)_drift=Math.Sin((_owner.Left*.7+_owner.Top*.5)/180d);
        RefreshIconAnimation();
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        _iconTimer.Stop(); _iconClock.Reset();
        if (_owner is not null) { _owner.VisibleChanged -= OwnerChanged; _owner.Resize -= OwnerChanged;_owner.Activated-=OwnerChanged;_owner.Deactivate-=OwnerChanged;_owner.LocationChanged-=OwnerMoved; _owner = null; }
        base.OnHandleDestroyed(e);
    }
    private Control? _selected;
    internal RectangleF IndicatorBounds => _pill;
    internal bool IsDestination(Control button)=>_selected==button;
    internal bool Moving => _motion.Running;
    internal double HighlightAmount(Control button)
    {
        var overlap = RectangleF.Intersect(_pill, button.Bounds);
        return button.Width <= 0 || button.Height <= 0 ? 0 : Math.Clamp(overlap.Width * overlap.Height / (button.Width * (double)button.Height), 0, 1);
    }
    internal void SetDragPillX(float centerX)
    {
        if (!Segmented || Controls.Count == 0) return;
        _motion.Stop();
        var w = _pill.Width > 4 ? _pill.Width : Math.Max(20f, Width / (float)Controls.Count - 4f);
        var h = _pill.Height > 4 ? _pill.Height : Math.Max(16f, Height - 4f);
        var x = Math.Clamp(centerX - w / 2f, 2f, Math.Max(2f, Width - w - 2f));
        _pill = new RectangleF(x, 2f, w, h);
        Invalidate(true);
    }

    internal float DragPillCenterX => _pill.Width > 4 ? _pill.Left + _pill.Width / 2f : Width / 2f;

    internal void SnapToSelected(Control target)
    {
        if (!Segmented || target is null) return;
        _selected = target;
        var start = _pill;
        var dest = target.Bounds;
        if (!Visible || !IsHandleCreated || !UiMotion.Enabled)
        {
            _pill = dest;
            Invalidate(true);
            return;
        }
        _motion.Start(190, t =>
        {
            _pill = new RectangleF(
                start.X + (dest.X - start.X) * (float)t,
                start.Y + (dest.Y - start.Y) * (float)t,
                start.Width + (dest.Width - start.Width) * (float)t,
                start.Height + (dest.Height - start.Height) * (float)t);
            Invalidate(true);
        }, easing: MotionTokens.InspectorEase, interactive: true, highRefresh: true);
    }

    internal void Select(Control selected)
    {
        if (_selected == selected) { RefreshIconAnimation(); return; }
        var previous = _selected; var first = previous is null; _selected = selected;
        _iconTimer.Stop(); _iconClock.Reset(); _iconPhase = 0;
        previous?.Invalidate(); selected.Invalidate(); RefreshIconAnimation();
        var target = selected.Bounds; var start = _pill;
        var targetColor=selected is RoundedButton {AccentTint:{} tint}?EditorTrackColors.OnSurface(tint):WindowTheme.Accent;
        var previousColor=previous is RoundedButton {AccentTint:{} previousTint}?EditorTrackColors.OnSurface(previousTint):targetColor;
        var startColor=_motion.Running&&!_selectionColor.IsEmpty?_selectionColor:previousColor;
        _selectionTarget = target;
        if (first || !Visible || !IsHandleCreated) { _pill = target;_selectionColor=targetColor; Invalidate(); return; }
        var duration = Name == "Sidebar" ? MotionTokens.PageGlideMs : Name == "RecordingPresetChoices" ? MotionTokens.TextGlideMs : MotionTokens.SelectionMs;
        Func<double, double> ease = Name is "Sidebar" or "RecordingPresetChoices" ? MotionTokens.PageGlideEase : MotionTokens.SelectionEase;
        _motion.Start(duration, t =>
        {
            var previous = _pill;
            _selectionColor=WindowTheme.Blend(startColor,targetColor,t);
            _pill = new RectangleF(start.X + (target.X - start.X) * (float)t, start.Y + (target.Y - start.Y) * (float)t,
                start.Width + (target.Width - start.Width) * (float)t, start.Height + (target.Height - start.Height) * (float)t);
            PresentSelection(previous, _pill);
        }, easing: ease, interactive: true,
            highRefresh: Name is "Sidebar" or "EditorToolTabs");
    }
    internal void ClearSelection()
    {
        if(_selected is null&&_pill.IsEmpty)return;
        _motion.Stop(); _selected = null; _pill = RectangleF.Empty;
        RefreshIconAnimation(); Invalidate(); foreach(Control button in Controls) button.Invalidate();
    }
    internal void SettleLayout(bool force=false)
    {
        if (!force && _motion.Running && _selected?.Bounds == _selectionTarget) return;
        _motion.Stop(); RefreshIconAnimation(); if (_selected is not null) _pill = _selected.Bounds;
        Invalidate(); foreach (Control button in Controls) button.Invalidate();
    }
    internal void PaintIndicator(Graphics graphics, Point offset)
    {
        if (_pill.Width <= 0 || _pill.Height <= 0) return;
        var bounds = _pill; bounds.Offset(-offset.X, -offset.Y); bounds.Width--; bounds.Height--;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (UnderlineSelection)
        {
            var accent=_selected is RoundedButton {AccentTint:{} selectedTint}?EditorTrackColors.OnSurface(selectedTint):WindowTheme.Accent;
            if(HeaderButtons&&_motion.Running&&!_selectionColor.IsEmpty)accent=_selectionColor;
            if(Name=="EditorToolTabs")
            {
                using var active=WindowTheme.Round(RectangleF.Inflate(bounds,HeaderButtons?-.5f:-4,HeaderButtons?-.5f:-5),HeaderButtons?7:11);
                using var tint=new SolidBrush(Color.FromArgb(HeaderButtons?48:22,accent));
                graphics.FillPath(tint,active);
                if(HeaderButtons){using var edge=new Pen(accent,1f);graphics.DrawPath(edge,active);if(!_motion.Running)AccentPerimeter.Paint(graphics,Rectangle.Round(bounds),active,DeviceDpi/96f,false,accent);return;}
            }
            using var underline = new Pen(accent, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(underline, bounds.Left + 12, bounds.Bottom - 1, bounds.Right - 12, bounds.Bottom - 1);
            return;
        }
        var segmentAccent=_selected is RoundedButton {AccentTint:{} tintColor}?EditorTrackColors.OnSurface(tintColor):WindowTheme.Accent;
        if(Segmented&&_motion.Running&&!_selectionColor.IsEmpty)segmentAccent=_selectionColor;
        var pillRadius = Name switch { "Sidebar" or "RecordingPresetChoices" => UiScale.Radius(8), "CropAspectChoices" => 13f*DeviceDpi/96f, _ => 8f };
        using var path = WindowTheme.Round(bounds, pillRadius); using var fill = new SolidBrush(Segmented?Cards?WindowTheme.Blend(WindowTheme.BorderHover,segmentAccent,.12):segmentAccent:WindowTheme.AccentSurface);
        if (Name == "RecordingPresetChoices" && !WindowTheme.Light && !SystemInformation.HighContrast)
            RecordingControlSurface.Paint(graphics, path, bounds, segmentAccent, WindowTheme.Blend(segmentAccent, WindowTheme.Input, .25));
        else graphics.FillPath(fill, path);
        var power = (Parent?.Parent?.Parent as RecordingToolbar)?.PowerLevel ?? 1;
        if (power > 0 && Name == "RecordingPresetChoices" && Enabled && _selected?.Enabled == true && UiMotion.Enabled && !SystemInformation.HighContrast)
        {
            // Keep the iridescent sweep inside the moving selection pill.
            var centre = UiFrameClock.DecorationSeconds / 2.6 % 1 * 1.8 - .4;
            var silver = Color.FromArgb((int)(105 * power), WindowTheme.Blend(segmentAccent, Color.White, .82));
            var violet = Color.FromArgb((int)(52 * power), WindowTheme.Blend(segmentAccent, Color.FromArgb(193, 177, 255), .55));
            var aqua = Color.FromArgb((int)(52 * power), WindowTheme.Blend(segmentAccent, Color.FromArgb(157, 244, 234), .55));
            var span = Math.Max(1, bounds.Width * .52f);
            var sweep = new RectangleF(bounds.Left + bounds.Width * (float)centre - span / 2, bounds.Top, span, bounds.Height);
            using var shimmer = new LinearGradientBrush(sweep, Color.Transparent, Color.Transparent, 0f);
            shimmer.InterpolationColors = new ColorBlend
            {
                Positions = [0, .3f, .52f, .7f, 1],
                Colors = [Color.FromArgb(0, violet), violet, silver, aqua, Color.FromArgb(0, aqua)]
            };
            var painted = graphics.Save();
            graphics.SetClip(sweep, CombineMode.Intersect);
            graphics.FillPath(shimmer, path);
            graphics.Restore(painted);
        }
    }
    internal static (Rectangle Icon,Rectangle Text) HeaderContent(Rectangle bounds,string text,Font font,int dpi)
    {
        var scale=dpi/96f;
        var icon=(int)Math.Round(20*scale);
        var gap=(int)Math.Round(6*scale);
        var textHeight=(int)Math.Ceiling(font.GetHeight())+2;
        if(bounds.Width<88*scale)
        {
            var top=bounds.Top+(bounds.Height-icon-2-textHeight)/2;
            return (new(bounds.Left+(bounds.Width-icon)/2,top,icon,icon),
                new(bounds.Left+2,top+icon+2,Math.Max(1,bounds.Width-4),textHeight));
        }
        var textWidth=Math.Min(Math.Max(1,bounds.Width-icon-gap-8),TextRenderer.MeasureText(text,font,Size.Empty,TextFormatFlags.NoPadding).Width);
        var left=bounds.Left+(bounds.Width-icon-gap-textWidth)/2;
        return (new(left,bounds.Top+(bounds.Height-icon)/2,icon,icon),
            new(left+icon+gap,bounds.Top,textWidth,bounds.Height));
    }
    internal void PaintSnapshot(Graphics graphics)
    {
        OnPaintBackground(new PaintEventArgs(graphics,ClientRectangle));
        OnPaint(new PaintEventArgs(graphics,ClientRectangle));
        foreach(var button in Controls.OfType<RoundedButton>())
        {
            var state=graphics.Save();graphics.TranslateTransform(button.Left,button.Top);
            button.PaintRotatingIcon(graphics,0);graphics.Restore(state);
        }
    }
    internal void PaintSegmentedSurface(Graphics graphics)
    {
        var canvas = Parent is CompressionChoices ? Parent.BackColor : WindowTheme.Surface;
        WindowTheme.PaintCanvas(graphics, this, canvas);
        if(Width<3||Height<3)return;
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var rect = new RectangleF(.5f, .5f, Width - 1, Height - 1);
        using var shape = WindowTheme.Round(rect, Name == "RecordingPresetChoices" ? UiScale.Radius(11) : 11);
        if (Name == "RecordingPresetChoices" && !SystemInformation.HighContrast)
        {
            RecordingControlSurface.PaintNeumorphicInset(graphics, shape, rect);
            return;
        }
        using var fill=new SolidBrush(WindowTheme.Input);graphics.FillPath(fill,shape);
        using var edge=new Pen(WindowTheme.BorderHover);graphics.DrawPath(edge,shape);
    }
    private Bitmap? _sidebarSurface;
    private (Size Size,int Palette,double Drift)? _sidebarSurfaceKey;
    internal void PaintSidebarSurface(Graphics g)=>PaintSidebarSurface(g,ClientRectangle);
    internal void PaintSidebarSurface(Graphics g,Rectangle bounds)
    {if(bounds.Width<1||bounds.Height<1)return;
        if(_horizontal&&UnderlineSelection)
        {
            WindowTheme.PaintCanvas(g,this,Parent?.BackColor??WindowTheme.Surface);
            if(HeaderButtons)
            {
                foreach(Control button in Controls)
                {
                    var tile=button.Bounds;tile.Width--;tile.Height--;
                    WindowTheme.DrawPanel(g,tile,radius:7);
                }
            }
            return;
        }
        if(_horizontal||Name=="CustomisationSections"){using var flat=new SolidBrush(WindowTheme.Background);g.FillRectangle(flat,bounds);return;}
        var palette=HashCode.Combine(WindowTheme.Shell,WindowTheme.Accent,WindowTheme.AccentHover,WindowTheme.Background);
        var key=(bounds.Size,palette,_drift);
        if(_sidebarSurface is null||_sidebarSurfaceKey!=key)
        {
            var surface=new Bitmap(bounds.Width,bounds.Height);
            try { using var painter=Graphics.FromImage(surface);PaintSidebarGradient(painter,new Rectangle(Point.Empty,bounds.Size)); }
            catch { surface.Dispose();throw; }
            _sidebarSurface?.Dispose();_sidebarSurface=surface;_sidebarSurfaceKey=key;
        }
        g.DrawImageUnscaled(_sidebarSurface,bounds.Location);
    }
    private void PaintSidebarGradient(Graphics g,Rectangle bounds)
    {
        using var surface=new SolidBrush(WindowTheme.Shell);g.FillRectangle(surface,bounds);
    }
    protected override void OnPaintBackground(PaintEventArgs args){if(Segmented)PaintSegmentedSurface(args.Graphics);else PaintSidebarSurface(args.Graphics);}
    protected override void OnPaint(PaintEventArgs args) { base.OnPaint(args); PaintIndicator(args.Graphics, Point.Empty); }
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        if (!_horizontal || Controls.Count == 0) return;
        if(HeaderButtons)
        {
            var gap=10*DeviceDpi/96;
            var available=Math.Max(Controls.Count,Width-gap*(Controls.Count-1));
            for(var i=0;i<Controls.Count;i++)
            {
                var left=i*available/Controls.Count+i*gap;
                var right=(i+1)*available/Controls.Count+i*gap;
                Controls[i].SetBounds(left,4,Math.Max(1,right-left),Math.Max(1,Height-8));
            }
        }
        else if (SegmentWeight is { } weight)
        {
            var total = Math.Max(1, Controls.Cast<Control>().Sum(weight));
            var edge = 0d;
            foreach (Control button in Controls)
            {
                var left = (int)Math.Round(edge * Width / total);
                edge += weight(button);
                var right = (int)Math.Round(edge * Width / total);
                var segmentWidth = Math.Max(0, right - left - 4);
                button.SetBounds(left + 2, 2, segmentWidth, Math.Max(1, Height - 4));
                button.Visible = segmentWidth > 4;
            }
        }
        else for (var i = 0; i < Controls.Count; i++) Controls[i].SetBounds(i * Width / Controls.Count + 2, Segmented?2:0,
            (i + 1) * Width / Controls.Count - i * Width / Controls.Count - 4, Math.Max(1, Height - (Segmented?4:12)));
        SettleLayout();
    }
    protected override void OnVisibleChanged(EventArgs args) { if (!Visible) _motion?.Stop(); base.OnVisibleChanged(args); if (_iconTimer is not null) RefreshIconAnimation(); }
    protected override void Dispose(bool disposing) { if (disposing) { _sidebarSurface?.Dispose();_sidebarSurface=null; _iconTimer.Stop(); _iconTimer.Dispose(); _motion.Dispose(); } base.Dispose(disposing); }
}
