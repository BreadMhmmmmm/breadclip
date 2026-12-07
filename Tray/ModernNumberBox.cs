using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Native edit/spin semantics remain intact; only their surfaces are painted.
internal sealed class ModernNumberBox : NumericUpDown
{
    private SpinnerPaint? _spinner;
    internal ModernNumberBox()
    {
        AutoSize = false; MinimumSize = Size.Empty; BorderStyle = BorderStyle.None;
        BackColor = WindowTheme.Input; ForeColor = WindowTheme.Text;
        Margin = new Padding(3); SetStyle(ControlStyles.FixedHeight, false);
        Height = Math.Max(26, PreferredHeight);
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }
    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        SetStyle(ControlStyles.FixedHeight, false);
        Height = Math.Max(26, PreferredHeight);
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        var spinner = Controls.Cast<Control>().FirstOrDefault(control => control is not TextBox);
        if (spinner is not null) { _spinner?.Dispose(); _spinner = new SpinnerPaint(spinner.Handle); }
        PerformLayout();
    }
    internal void ApplyThemePalette()
    {
        ForeColor=WindowTheme.Text;BackColor=WindowTheme.Input;
        foreach(Control control in Controls)if(control is TextBox edit){edit.ForeColor=WindowTheme.Text;edit.BackColor=WindowTheme.Input;edit.Invalidate();}
        Invalidate();
    }
    // NumericUpDown forces its height to the font height and discards a minimum height set from outside.
    public override Size MinimumSize { get => new(base.MinimumSize.Width, 26); set => base.MinimumSize = value; }
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (Height < 26) Height = Math.Max(26, PreferredHeight);
    }
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        => base.SetBoundsCore(x, y, width, Math.Max(26, height), specified);
    public override Size GetPreferredSize(Size proposedSize) => new(Width, Math.Max(26, PreferredHeight));
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        foreach (Control control in Controls)
            if (control is TextBox edit) { edit.BorderStyle = BorderStyle.None; edit.AutoSize = false; var editHeight=Math.Min(Font.Height,Math.Max(8,ClientSize.Height-6));edit.SetBounds(8,Math.Max(0,(ClientSize.Height-editHeight)/2-1),Math.Max(12,ClientSize.Width-32),editHeight); }
            else control.SetBounds(Math.Max(0, ClientSize.Width - 22), 3, 19, Math.Max(8, ClientSize.Height - 6));
    }
    protected override void OnTextBoxResize(object? source, EventArgs args) { }
    protected override void WndProc(ref Message message)
    {
        if(message.Msg==0x20A){message.Result=0;return;}
        base.WndProc(ref message);
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);if(Width<2||Height<2)return;
        using var shape=WindowTheme.Round(ClientRectangle,7*DeviceDpi/96);
        var old=Region;Region=new Region(shape);old?.Dispose();
    }
    protected override void OnPaintBackground(PaintEventArgs args)=>WindowTheme.PaintCanvas(args.Graphics,this,Parent?.BackColor??WindowTheme.Background);
    protected override void OnPaint(PaintEventArgs args)
    {
        WindowTheme.PaintCanvas(args.Graphics, this, Parent?.BackColor ?? WindowTheme.Background);
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = WindowTheme.Round(new RectangleF(.5f, .5f, ClientSize.Width - 1, ClientSize.Height - 1), 7);
        using var fill = new SolidBrush(WindowTheme.Input); args.Graphics.FillPath(fill, path);
        using var pen = new Pen(ContainsFocus ? WindowTheme.Accent : WindowTheme.InputBorder); args.Graphics.DrawPath(pen, path);
    }
    internal void PaintSnapshot(Graphics graphics)
    {
        OnPaint(new PaintEventArgs(graphics,ClientRectangle));
        foreach(Control child in Controls)
        {
            if(child is TextBox text)
            {
                using var fill=new SolidBrush(WindowTheme.Input);graphics.FillRectangle(fill,text.Bounds);
                WindowTheme.DrawText(graphics,text.Text,Font,text.Bounds,Enabled?WindowTheme.Text:WindowTheme.Muted,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
            }
            else
            {
                var state=graphics.Save();graphics.TranslateTransform(child.Left,child.Top);
                PaintSpinner(graphics,child.ClientSize);graphics.Restore(state);
            }
        }
    }
    private static void PaintSpinner(Graphics graphics,Size size)
    {
        using var fill=new SolidBrush(WindowTheme.Raised);graphics.FillRectangle(fill,new Rectangle(Point.Empty,size));
        var height=size.Height/2;var center=size.Width/2;
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var pen=new Pen(WindowTheme.Muted,1.3f);
        graphics.DrawLines(pen,new Point[]{new(center-3,height/2+1),new(center,height/2-2),new(center+3,height/2+1)});
        graphics.DrawLines(pen,new Point[]{new(center-3,height+height/2-1),new(center,height+height/2+2),new(center+3,height+height/2-1)});
    }
    protected override void Dispose(bool disposing) { if (disposing) _spinner?.Dispose(); base.Dispose(disposing); }
    private sealed class SpinnerPaint : NativeWindow, IDisposable
    {
        internal SpinnerPaint(nint window) => AssignHandle(window);
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            // Scroll and transition snapshots print the control instead of painting it.
            if (message.Msg is 0x317 or 0x318 && message.WParam != 0 && Control.FromHandle(Handle) is { } printed)
            {
                using var print = Graphics.FromHdc(message.WParam);
                PaintSpinner(print, printed.ClientSize);
                return;
            }
            if (message.Msg != 0xF || Handle == 0) return;
            var owner = Control.FromHandle(Handle); if (owner is null) return;
            using var bitmap = new Bitmap(Math.Max(1, owner.Width), Math.Max(1, owner.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var graphics=Graphics.FromImage(bitmap);
            PaintSpinner(graphics,owner.ClientSize);
            using var target = Graphics.FromHwnd(Handle); target.DrawImageUnscaled(bitmap, 0, 0);
        }
        public void Dispose() => ReleaseHandle();
    }
}
