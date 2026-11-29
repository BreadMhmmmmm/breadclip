namespace InstantReplay.Tray;



// Shared grouped surface for settings/help; existing native controls retain input/accessibility ownership.

internal sealed class FormSection : GlassPanel
{
    private readonly Font _heading = new(UiFonts.Family,12,FontStyle.Bold);
    private bool _arranging;
    private int _measuredWidth = -1, _measuredHeight;
    private Bitmap? _surface;
    private (Size Size, Color Canvas, Color Surface, Color Raised, Color Border, bool Light)? _surfaceKey;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool BlendSurroundWithParent {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DrawSurface {get;set;} = true;
    internal GlassLayout Rows { get; } = new() { Name="SectionBody", Margin=Padding.Empty, ColumnCount=2, Padding=new Padding(10,6,10,10) };
    internal FormSection(string title, string? glyph = null)
    {
        Margin=new Padding(0,0,0,16); Padding=new Padding(10);
        Rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42)); Rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,58));
        Controls.Add(Rows);
        if (title.Length == 0) return;
        Control heading = glyph is null ? new GlassLabel { Text=title,Font=_heading,AutoSize=true,Margin=new Padding(0,0,0,16) }
            : new SectionHeading(title,glyph,_heading);
        Full(heading);
    }
    protected override void Dispose(bool disposing) { if(disposing){_heading.Dispose();_surface?.Dispose();} base.Dispose(disposing); }
    internal void Add(string caption, Control input)
    {
        Watch(input); var row=Rows.RowCount++; Rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Rows.Controls.Add(new GlassLabel{Text=caption,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,12,16,12)},0,row);
        input.Margin=new Padding(0,6,0,6); Rows.Controls.Add(input,1,row);
    }
    internal void Full(Control control)
    {
        Watch(control); var row=Rows.RowCount++; Rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Rows.Controls.Add(control,0,row); Rows.SetColumnSpan(control,2);
    }
    internal void Note(string text) => Full(new GlassLabel{Text=text,AutoSize=true,MaximumSize=new Size(760,0),ForeColor=WindowTheme.Secondary,Margin=new Padding(0,10,0,8)});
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
                foreach(Control child in Rows.Controls)
                    if(Rows.GetColumnSpan(child)==2 && child is FlowLayoutPanel flow)
                    {
                        var flowWidth=Math.Max(1,contentWidth-Rows.Padding.Horizontal-flow.Margin.Horizontal);
                        flow.AutoSize=false;flow.Dock=DockStyle.None;flow.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;flow.Width=flowWidth;
                        flow.Height=flow.GetPreferredSize(new Size(flowWidth,0)).Height;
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
        if (Parent?.Parent is not PreferenceViewport || Width < 3 || Height < 3 || (long)Width * Height > 4_194_304)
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
    protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.PaintCanvas(e.Graphics,this,WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs e)
    { AppIcons.Draw(e.Graphics,_glyph,new(0,0,28,Height),WindowTheme.Accent);WindowTheme.DrawText(e.Graphics,Text,Font,new(36,0,Math.Max(0,Width-36),Height),WindowTheme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis); }
}
