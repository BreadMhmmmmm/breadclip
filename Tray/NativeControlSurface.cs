using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Native GDI controls don't write alpha. Keep their native editing, selection and
// accessibility, and make only their small painted UI surface opaque for DWM.
internal sealed class NativeControlSurface : NativeWindow, IDisposable
{
    private readonly Control _control;
    private Bitmap? _surface;
    private byte[] _pixels = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, NativeControlSurface> Surfaces = new();
    internal static void Attach(Control control) => Surfaces.GetValue(control, item => new NativeControlSurface(item));
    private NativeControlSurface(Control control)
    {
        _control = control;
        control.HandleCreated += Created; control.HandleDestroyed += Destroyed; control.Disposed += Disposed;
        if (control.IsHandleCreated) AssignHandle(control.Handle);
    }
    private void Created(object? sender, EventArgs args) => AssignHandle(_control.Handle);
    private void Destroyed(object? sender, EventArgs args) { ReleaseHandle(); _surface?.Dispose(); _surface = null; _pixels = []; }
    private void Disposed(object? sender, EventArgs args) => Dispose();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg != 0xF || Handle == 0 || _control.ClientSize.Width <= 0 || _control.ClientSize.Height <= 0) return;
        if (_surface?.Size != _control.ClientSize)
        {
            _surface?.Dispose(); _surface = new Bitmap(_control.ClientSize.Width, _control.ClientSize.Height, PixelFormat.Format32bppArgb);
            _pixels = new byte[_surface.Width * _surface.Height * 4];
        }
        using (var graphics = Graphics.FromImage(_surface))
        {
            graphics.Clear(_control.BackColor);
            var dc = graphics.GetHdc();
            try { SendMessageW(Handle, 0x318, dc, 0xC); } // WM_PRINTCLIENT: client and background.
            finally { graphics.ReleaseHdc(dc); }
            if (_control is TextBox { Parent: SearchField, Text.Length: 0, Focused: false })
                graphics.Clear(_control.BackColor);
        }
        var bits = _surface.LockBits(new Rectangle(Point.Empty, _surface.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(bits.Scan0, _pixels, 0, _pixels.Length);
            for (var index = 3; index < _pixels.Length; index += 4) _pixels[index] = 255;
            Marshal.Copy(_pixels, 0, bits.Scan0, _pixels.Length);
        }
        finally { _surface.UnlockBits(bits); }
        if (_control is TextBox { Text.Length: 0, Focused: false, PlaceholderText.Length: > 0 } edit)
        {
            using var graphics = Graphics.FromImage(_surface);
            WindowTheme.DrawText(graphics, edit.PlaceholderText, edit.Font, new Rectangle(3, 0, Math.Max(1, edit.ClientSize.Width - 6), edit.ClientSize.Height), WindowTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        using var target = Graphics.FromHwnd(Handle); target.DrawImageUnscaled(_surface, 0, 0);
    }
    public void Dispose()
    {
        _control.HandleCreated -= Created; _control.HandleDestroyed -= Destroyed; _control.Disposed -= Disposed;
        ReleaseHandle(); _surface?.Dispose(); _surface = null; _pixels = [];
    }
}
