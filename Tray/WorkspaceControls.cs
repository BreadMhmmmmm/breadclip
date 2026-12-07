namespace InstantReplay.Tray;



// Shared grouped surface for settings/help; existing native controls retain input/accessibility ownership.

internal sealed class FormSection : GlassPanel
{
    private Font _heading = UiScale.Font(12f, FontStyle.Bold, minPt: 9f);
    private Control? _headingControl;
    private bool _settingRows;
    private readonly HashSet<Control> _notes = [];
    private bool _arranging;
    private int _measuredWidth = -1, _measuredHeight;
    private Bitmap? _surface;
    private (Size Size, Color Canvas, Color Surface, Color Raised, Color Border, bool Light)? _surfaceKey;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool BlendSurroundWithParent {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DrawSurface {get;set;} = true;
    private bool _compactColumns;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool CompactColumns
    {
        get => _compactColumns;
        set
        {
            if (_compactColumns == value) return;
            _compactColumns = value;
            if (Rows.ColumnStyles.Count >= 2)
            {
                Rows.ColumnStyles[0].Width = value ? 34 : 36;
                Rows.ColumnStyles[1].Width = value ? 66 : 64;
                _measuredWidth = -1;
                PerformLayout();
            }
        }
    }
    internal GlassLayout Rows { get; } = new() { Name="SectionBody", Margin=Padding.Empty, ColumnCount=2, Padding=new Padding(10,6,10,10) };
    internal FormSection(string title, string? glyph = null)
    {
        Margin=new Padding(0,0,0,16); Padding=new Padding(10);
        Rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,36)); Rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,64));
        Controls.Add(Rows);
        if (title.Length == 0) return;
        _headingControl = glyph is null ? new GlassLabel { Text=title,Font=_heading,AutoSize=true,Margin=new Padding(0,0,0,16) }
            : new SectionHeading(title,glyph,_heading);
        Full(_headingControl);
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
        {
            _surface?.Dispose();
            _surface = null;
            _surfaceKey = null;
        }
        base.OnVisibleChanged(e);
    }
    protected override void Dispose(bool disposing) { if(disposing){_surface?.Dispose(); _surface=null;} base.Dispose(disposing); }
    internal void Add(string caption, Control input, string? iconGlyph = null)
    {
        Watch(input); var row=Rows.RowCount++; Rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Control label = string.IsNullOrEmpty(iconGlyph)
            ? new GlassLabel{Text=caption,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,12,12,12)}
            : new SettingRowCaption(caption, iconGlyph){Margin=new Padding(0,10,12,10)};
        Rows.Controls.Add(label,0,row);
        input.Margin=new Padding(0,6,0,6); Rows.Controls.Add(input,1,row);
    }
    internal void Full(Control control)
    {
        Watch(control); var row=Rows.RowCount++; Rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Rows.Controls.Add(control,0,row); Rows.SetColumnSpan(control,2);
    }
    internal void Row(SettingRow row) { _settingRows = true; if (_headingControl is not null) _headingControl.Margin = Padding.Empty; row.Anchor = AnchorStyles.Left | AnchorStyles.Top; Full(row); }
    internal void Remeasure() { if (_arranging) return; _measuredWidth = -1; Parent?.PerformLayout(); Rows.PerformLayout(); }
    internal bool InViewport
    {
        get { var parent = Parent?.Parent; for (var depth = 0; depth < 2 && parent is not null; depth++, parent = parent.Parent) if (parent is PreferenceViewport) return true; return false; }
    }
    internal void Note(string text)
    {
        var note = new GlassLabel{Text=text,AutoSize=true,MaximumSize=new Size(760,0),ForeColor=WindowTheme.Secondary,Margin=new Padding(0,10,0,8)};
        _notes.Add(note);
        Full(note);
    }
    internal void ApplyUiScale()
    {
        Margin = new Padding(0, 0, 0, UiScale.Px(16, 10));
        Padding = new Padding(UiScale.Px(10, 6));
        Rows.Padding = new Padding(UiScale.Px(10, 6), UiScale.Px(6, 4), UiScale.Px(10, 6), UiScale.Px(10, 6));
        _heading = UiScale.Font(12f, FontStyle.Bold, minPt: 9f);
        if (_headingControl is SectionHeading heading) { heading.ApplyUiScale(_heading); if (_settingRows) heading.Margin = Padding.Empty; }
        else if (_headingControl is Label headingLabel)
        {
            headingLabel.Font = _heading;
            headingLabel.Margin = new Padding(0, 0, 0, UiScale.Px(16, 10));
        }

        var bodyFont = UiScale.Font(10f, minPt: 7.75f);
        var boldBodyFont = UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f);
        foreach (Control child in Rows.Controls)
        {
            if (ReferenceEquals(child, _headingControl)) continue;
            if (_notes.Contains(child))
            {
                child.Font = bodyFont;
                child.Margin = new Padding(0, UiScale.Px(10, 6), 0, UiScale.Px(8, 5));
                continue;
            }
            if (Rows.GetColumn(child) == 0 && Rows.GetColumnSpan(child) == 1 && child is SettingRowCaption rowCaption)
            {
                rowCaption.ApplyUiScale(bodyFont);
                rowCaption.Margin = new Padding(0, UiScale.Px(10, 6), UiScale.Px(12, 8), UiScale.Px(10, 6));
                continue;
            }
            if (Rows.GetColumn(child) == 0 && Rows.GetColumnSpan(child) == 1 && child is GlassLabel caption)
            {
                caption.Font = bodyFont;
                caption.Margin = new Padding(0, UiScale.Px(12, 7), UiScale.Px(12, 8), UiScale.Px(12, 7));
                continue;
            }
            if (Rows.GetColumn(child) == 1 && Rows.GetColumnSpan(child) == 1)
                child.Margin = new Padding(0, UiScale.Px(6, 3), 0, UiScale.Px(6, 3));
            ApplyControlScale(child, bodyFont, boldBodyFont);
        }

        _measuredWidth = -1;
        _surface?.Dispose();
        _surface = null;
        _surfaceKey = null;
        PerformLayout();
        Invalidate();
    }
    private static void ApplyControlScale(Control control, Font bodyFont, Font boldBodyFont)
    {
        if (control is ThemePresetPicker picker) { picker.ApplyUiScale(); return; }
        if (control is UpdateStatusCard) { control.Font = bodyFont; return; }
        if (control is SettingRow settingRow) { settingRow.ApplyUiScale(bodyFont); return; }
        if (control is HomeLayoutDiagram diagram) { diagram.Font = bodyFont; diagram.Invalidate(); return; }
        if (control is IndicatorPlacement placement)
        {
            placement.Font = bodyFont;
            placement.Height = UiScale.Px(240, 175);
            placement.Invalidate();
            return;
        }
        if (control is FlowLayoutPanel or TableLayoutPanel)
        {
            if (control is TableLayoutPanel { ColumnCount: 2, ColumnStyles.Count: 2 } displayRow && string.IsNullOrEmpty(displayRow.Name))
            {
                displayRow.Height = UiScale.Px(44, 34);
                displayRow.ColumnStyles[1].Width = UiScale.Px(44, 38);
                if (displayRow.RowStyles.Count == 0) displayRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                else displayRow.RowStyles[0] = new RowStyle(SizeType.Percent, 100f);
            }
            foreach (Control nested in control.Controls) ApplyControlScale(nested, bodyFont, boldBodyFont);
            control.PerformLayout();
            return;
        }
        if (control is Button or ComboBox or Label or CheckBox or NumericUpDown or TextBox)
        {
            control.Font = control.Font.Bold ? boldBodyFont : bodyFont;
            if (control is ModernComboBox combo) combo.PerformLayout();
            if (control is Button btn && !btn.AutoSize)
            {
                // Preserve explicit button aspect ratios for custom-drawn indicator/sound tiles while scaling fixed dimensions cleanly.
                if (btn is IndicatorPresetButton)
                    btn.Size = new Size(UiScale.Px(180, 132), UiScale.Px(86, 64));
                else if (btn is IndicatorColourButton)
                    btn.Size = new Size(UiScale.Px(160, 118), UiScale.Px(76, 56));
                else if (btn.Name.StartsWith("PreviewCue", StringComparison.Ordinal))
                    btn.Size = new Size(UiScale.Px(180, 132), UiScale.Px(52, 38));
                else if (btn.Name == "LaunchPreviewToastRise")
                    btn.Size = new Size(UiScale.Px(180, 132), UiScale.Px(48, 36));
                btn.Invalidate();
            }
        }
    }
    private void Watch(Control control)
    { control.TextChanged += (_,_) => { _measuredWidth=-1; Parent?.PerformLayout(); }; }
    public override Size GetPreferredSize(Size proposedSize)
    {
        var width=Math.Max(240,proposedSize.Width);
        if(_measuredWidth!=width)
        {
            _arranging=true;
            try
            {
                var contentWidth=Math.Max(1,width-Padding.Horizontal);
                Rows.Width=contentWidth;
                foreach(var label in Rows.Controls.OfType<Label>())
                    if(Rows.GetColumnSpan(label)==2)label.MaximumSize=new Size(Math.Max(1,contentWidth-Rows.Padding.Horizontal-label.Margin.Horizontal),0);
                var col1Pct = Rows.ColumnStyles.Count >= 2 ? Rows.ColumnStyles[1].Width / 100f : 0.64f;
                foreach(var value in Rows.Controls.OfType<Label>())
                    if(value.AutoSize&&Rows.GetColumn(value)==1&&Rows.GetColumnSpan(value)==1)
                        value.MaximumSize=new Size(Math.Max(1,(int)((contentWidth-Rows.Padding.Horizontal)*col1Pct)-value.Margin.Horizontal),0);
                foreach(Control child in Rows.Controls)
                {
                    if(Rows.GetColumnSpan(child)==2 && child is FlowLayoutPanel flow)
                    {
                        var flowWidth=Math.Max(1,contentWidth-Rows.Padding.Horizontal-flow.Margin.Horizontal);
                        flow.AutoSize=false;flow.Dock=DockStyle.None;flow.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;flow.Width=flowWidth;
                        flow.Height=flow.GetPreferredSize(new Size(flowWidth,0)).Height;
                    }
                    else if (child is SettingRow settingRow)
                    {
                        var rowWidth = Math.Max(80, contentWidth - Rows.Padding.Horizontal);
                        settingRow.Size = settingRow.GetPreferredSize(new Size(rowWidth, 0));
                    }
                }
                _measuredHeight=Rows.GetPreferredSize(new Size(contentWidth,0)).Height+Padding.Vertical;
                _measuredWidth=width;
            }
            finally{_arranging=false;}

        }
        return new Size(width,_measuredHeight);
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        if(_arranging || Rows is null)return;
        _arranging=true;
        try{Rows.SetBounds(Padding.Left,Padding.Top,Math.Max(1,Width-Padding.Horizontal),Math.Max(1,Height-Padding.Vertical));}
        finally{_arranging=false;}
        base.OnLayout(e);
    }
    internal void PaintSurface(Graphics graphics)
    {
        var canvas = BlendSurroundWithParent ? Parent?.BackColor ?? WindowTheme.Surface : WindowTheme.Background;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        var inViewport = InViewport;
        if (!inViewport || Width < 3 || Height < 3 || (long)Width * Height > 4_194_304)
        {
            WindowTheme.ClearCanvas(graphics, canvas);
            if (DrawSurface) WindowTheme.DrawPanel(graphics, bounds);
            return;
        }
        var key = (Size, canvas, WindowTheme.Surface, WindowTheme.Raised, WindowTheme.Border, WindowTheme.Light);
        if (_surface is null || _surfaceKey != key)
        {
            _surface?.Dispose();
            _surface = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var painter = Graphics.FromImage(_surface);
            painter.Clear(canvas);
            if (DrawSurface) WindowTheme.DrawPanel(painter, bounds);
            _surfaceKey = key;
        }
        var clip = Rectangle.Intersect(ClientRectangle, Rectangle.Ceiling(graphics.VisibleClipBounds));
        if (!clip.IsEmpty)
            graphics.DrawImage(_surface, clip, clip, GraphicsUnit.Pixel);
    }
    protected override void OnPaintBackground(PaintEventArgs e) => PaintSurface(e.Graphics);
}

internal sealed class RecordingStatePill : Control

{

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Recording { get; set; }

    internal RecordingStatePill(){Size=new Size(116,36);Margin=new Padding(18,0,0,0);AccessibleRole=AccessibleRole.StatusBar;TabStop=false;DoubleBuffered=true;}

    protected override void OnPaint(PaintEventArgs e)

    {

        WindowTheme.ClearCanvas(e.Graphics,WindowTheme.Background);

        var color=Recording?WindowTheme.Accent:WindowTheme.Secondary;

        using var dot=new SolidBrush(color);e.Graphics.FillEllipse(dot,12,Height/2-4,8,8);

        var caption=Recording?"Recording":"Standby";AccessibleName=caption;

        WindowTheme.DrawText(e.Graphics,caption,Font,new Rectangle(29,0,Width-34,Height),color,TextFormatFlags.VerticalCenter);

    }

}


// A measured vertical stack prevents nested AutoSize/TableLayout passes on every
// visibility change. Section measurements are cached until width/content changes.
internal sealed class SectionStack : GlassPanel
{
    private bool _arranging;
    internal SectionStack(){Dock=DockStyle.Top;Margin=Padding.Empty;Padding=new Padding(0,0,8,20);Name="SettingsLayout";}
    internal void ApplyUiScale()
    {
        Padding=new Padding(0,0,UiScale.Px(8,5),UiScale.Px(20,12));
        foreach(Control child in Controls)
        {
            if (child is FormSection section) section.ApplyUiScale();
            else if (child is SettingsBoard board) board.ApplyUiScale();
        }
        PerformLayout();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        if(_arranging)return;
        _arranging=true;
        try
        {
            var y=Padding.Top;
            foreach(Control section in Controls)
            {
                var size=section.GetPreferredSize(new Size(Math.Max(240,Width-Padding.Horizontal),0));
                section.SetBounds(Padding.Left,y,size.Width,size.Height);
                y+=size.Height+section.Margin.Bottom;
            }
            Height=y+Padding.Bottom;
        }
        finally{_arranging=false;}
        base.OnLayout(e);
    }
}


internal sealed class SectionHeading : Control
{
    private readonly string _glyph;
    internal SectionHeading(string title,string glyph,Font font)
    { Text=AccessibleName=title;AccessibleRole=AccessibleRole.StaticText;_glyph=glyph;Font=font;Height=36;Dock=DockStyle.Fill;Margin=new(0,0,0,12);TabStop=false;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true); }
    internal void ApplyUiScale(Font font)
    {
        Font=font;Height=UiScale.Px(36,26);Margin=new(0,0,0,UiScale.Px(12,8));Invalidate();
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.PaintCanvas(e.Graphics,this,WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs e)
    {
        var iconSize=UiScale.Px(28,20);var textX=UiScale.Px(36,26);
        AppIcons.Draw(e.Graphics,_glyph,new(0,0,iconSize,Height),WindowTheme.Accent);
        WindowTheme.DrawText(e.Graphics,Text,Font,new(textX,0,Math.Max(0,Width-textX),Height),WindowTheme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
}

internal sealed class SettingRowCaption : Control
{
    private readonly string _glyph;

    internal SettingRowCaption(string text, string glyph)
    {
        _glyph = glyph;
        Text = text;
        AccessibleName = text;
        AccessibleRole = AccessibleRole.StaticText;
        Anchor = AnchorStyles.Left;
        AutoSize = true;
        TabStop = false;
        Font = UiScale.Font(10f, minPt: 7.75f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    internal void ApplyUiScale(Font font)
    {
        Font = font;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var iconBox = UiScale.Px(24, 18);
        var gap = UiScale.Px(8, 6);
        var measured = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        return new Size(iconBox + gap + measured.Width + 2, Math.Max(iconBox, measured.Height) + UiScale.Px(4, 2));
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Surface);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var boxSize = UiScale.Px(24, 18);
        var badge = new Rectangle(0, (Height - boxSize) / 2, boxSize, boxSize);
        using (var path = WindowTheme.Round(badge, UiScale.Px(6, 5)))
        using (var fill = new SolidBrush(WindowTheme.AccentSurface))
        using (var edge = new Pen(WindowTheme.AccentBorder, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        AppIcons.Draw(g, _glyph, badge, WindowTheme.Accent);
        var textX = boxSize + UiScale.Px(8, 6);
        WindowTheme.DrawText(g, Text, Font, new Rectangle(textX, 0, Math.Max(0, Width - textX), Height),
            WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
