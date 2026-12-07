using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using WpfControls = System.Windows.Controls;

namespace InstantReplay.Tray;

// Share opens as a sheet that grows out of its button. The app behind it steps
// back, dims and blurs. One still picture of the app is moved by the graphics
// card, so nothing underneath is laid out or painted while it moves.
internal sealed class ShareSheet : Form
{
    private const double Corner = 8, Recede = .035, Smallest = .18;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool EnableWindow(nint window, bool enabled);
    private readonly Form _owner;
    private readonly Rectangle _origin;
    private readonly WpfControls.Grid _stage = new() { ClipToBounds = true };
    private readonly WpfControls.Viewbox _soft = new() { Stretch = Media.Stretch.Fill, Opacity = 0 };
    private readonly WpfControls.Canvas _layer = new() { IsHitTestVisible = false };
    private readonly WpfControls.Border _card = new() { CornerRadius = new(Corner), Opacity = 0 }, _shadow = new() { CornerRadius = new(Corner), Opacity = 0 };
    private readonly Wpf.Shapes.Rectangle _dim = new() { Fill = Media.Brushes.Black, Opacity = 0 };
    private readonly Media.ScaleTransform _back = new(1, 1), _grow = new(1, 1);
    private readonly UiSpring _open;
    private Form? _sheet;
    private TaskCompletionSource? _left;
    private bool _leaving;
    internal double Progress => _open.Value;
    internal bool Moving => _open.Running;
    internal string Timing { get; private set; } = "";
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private void Mark(string name) => Timing += $"{name} {_clock.Elapsed.TotalMilliseconds:0} ";

    private ShareSheet(Form owner, Rectangle origin)
    {
        _owner = owner; _origin = origin;
        Name = "ShareSheetBackdrop"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        TopMost = owner.TopMost; BackColor = WindowTheme.Background; Bounds = owner.RectangleToScreen(owner.ClientRectangle);
        Mark("form"); var direct = TransitionSurface.CaptureVisible(owner); Mark(direct is null ? "direct-failed" : "direct");
        using (var picture = direct ?? UiTransition.Snapshot(owner))
            if (picture is not null)
            {
                Mark("captured");
                var sharp = new WpfControls.Image { Source = UiTransition.Raster(picture.Image), Stretch = Media.Stretch.Fill };
                // A quarter-size copy, blurred once by the graphics card and then kept.
                using (var small = new Bitmap(Math.Max(1, picture.Image.Width / 4), Math.Max(1, picture.Image.Height / 4), System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var draw = Graphics.FromImage(small)) { draw.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear; draw.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; draw.DrawImage(picture.Image, new Rectangle(Point.Empty, small.Size)); }
                    var blurred = new WpfControls.Image { Source = UiTransition.Raster(small), Width = small.Width, Height = small.Height, Effect = new Media.Effects.BlurEffect { Radius = 5, RenderingBias = Media.Effects.RenderingBias.Performance } };
                    blurred.CacheMode = new Media.BitmapCache(); _soft.Child = blurred;
                }
                var app = new WpfControls.Grid { RenderTransform = _back }; app.Children.Add(sharp); app.Children.Add(_soft); _stage.Children.Add(app);
            }
        var background = WindowTheme.Background; _stage.Background = new Media.SolidColorBrush(Media.Color.FromRgb(background.R, background.G, background.B));
        _shadow.Background = Media.Brushes.Black; _shadow.Effect = new Media.Effects.DropShadowEffect { BlurRadius = 60, ShadowDepth = 22, Direction = 270, Opacity = .62, RenderingBias = Media.Effects.RenderingBias.Performance };
        _shadow.CacheMode = new Media.BitmapCache(); _shadow.RenderTransform = _card.RenderTransform = _grow;
        _layer.Children.Add(_shadow); _layer.Children.Add(_card); _stage.Children.Add(_dim); _stage.Children.Add(_layer);
        _stage.PreviewMouseDown += (_, args) => { args.Handled = true; if (_sheet is CompressionDialog { Busy: false } sheet && !_leaving && _open.Target == 1) sheet.Close(); };
        Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = _stage, TabStop = false });
        _open = new(0, Show, Rested, rest: .0008);
        owner.LocationChanged += Follow; owner.SizeChanged += Follow; Mark("built");
    }

    // Returns when the sheet has closed and the app is back in place.
    internal static async Task ShowAsync(Form owner, CompressionDialog sheet, Rectangle origin)
    {
        using var stage = new ShareSheet(owner, origin); stage._sheet = sheet;
        stage.Cloak(stage, true); stage.Show(owner); stage.Mark("shown");
        // The window can be recreated as it opens, so it is hidden each time.
        sheet.HandleCreated += (_, _) => { if (stage._open.Value < 1) stage.Cloak(sheet, true); }; if (sheet.IsHandleCreated) stage.Cloak(sheet, true);
        sheet.TopMost = owner.TopMost; sheet.StartPosition = FormStartPosition.Manual;
        sheet.Shown += (_, _) => stage.Enter();
        sheet.FormClosing += (_, args) => { if (!args.Cancel) stage.Hold(); };
        
        // Not owned by the backdrop: Windows shows an owned window together with its owner.
        sheet.ShowDialog(owner);
        await stage.LeaveAsync();
    }

    private void Cloak(Form form, bool hidden) { var value = hidden ? 1 : 0; _ = DwmSetWindowAttribute(form.Handle, 13, ref value, 4); }
    private static void Drawn(Wpf.Threading.DispatcherObject visual) => visual.Dispatcher.Invoke(static () => { }, Wpf.Threading.DispatcherPriority.Loaded);

    private void Enter()
    {
        if (IsDisposed || _sheet is not { } sheet) return; Mark("sheet");
        // Below the button, sharing its right edge, and always inside the app.
        var gap = 10 * DeviceDpi / 96; var room = Rectangle.Intersect(Bounds, Screen.FromControl(_owner).WorkingArea); room.Inflate(-gap, -gap);
        sheet.Size = new(Math.Min(sheet.Width, room.Width), Math.Min(sheet.Height, room.Height));
        sheet.Location = new(Math.Clamp(_origin.Right - sheet.Width, room.Left, Math.Max(room.Left, room.Right - sheet.Width)), Math.Clamp(_origin.Bottom + gap, room.Top, Math.Max(room.Top, room.Bottom - sheet.Height)));
        (sheet as CompressionDialog)?.Settle(); sheet.Update(); Mark("painted"); Picture(); EnableWindow(Handle, true); Mark("pictured"); Show(0); Drawn(_stage); DwmFlush(); Cloak(this, false); Mark("ready");
        if (UiMotion.Enabled) _open.To(1, response: .42, damping: .92); else _open.Set(1);
        if (!_open.Running) Rested();
    }

    private void Picture()
    {
        if (_sheet is not { } sheet) return;
        using var still = UiTransition.Snapshot(sheet, includeVideo: false) ?? UiTransition.NativeSnapshot(sheet); if (still is null) return;
        var scale = 96d / DeviceDpi; double left = (sheet.Left - Left) * scale, top = (sheet.Top - Top) * scale;
        _card.Background = new Media.ImageBrush(UiTransition.Raster(still.Image)) { Stretch = Media.Stretch.Fill };
        foreach (var part in new[] { _card, _shadow }) { part.Width = sheet.Width * scale; part.Height = sheet.Height * scale; WpfControls.Canvas.SetLeft(part, left); WpfControls.Canvas.SetTop(part, top); }
        // Everything grows from, and steps back towards, the middle of the button.
        double x = (_origin.X + _origin.Width / 2d - Left) * scale, y = (_origin.Y + _origin.Height / 2d - Top) * scale;
        _grow.CenterX = x - left; _grow.CenterY = y - top; _back.CenterX = x; _back.CenterY = y;
    }

    private void Show(double open)
    {
        var shown = Math.Clamp(open, 0, 1); var still = !UiMotion.Enabled;
        _soft.Opacity = Math.Min(1, shown * 1.25); _dim.Opacity = shown * .5; _back.ScaleX = _back.ScaleY = still ? 1 : 1 - Recede * open;
        _grow.ScaleX = _grow.ScaleY = still ? 1 : Smallest + (1 - Smallest) * open; _card.Opacity = Math.Min(1, shown * 3.2); _shadow.Opacity = shown * shown;
    }

    // The real sheet takes over from its picture only when nothing is moving.
    private void Rested()
    {
        if (IsDisposed) return;
        if (_leaving) { _left?.TrySetResult(); return; }
        if (_open.Target == 1 && _sheet is { IsDisposed: false, IsHandleCreated: true } sheet) { sheet.Refresh(); Cloak(sheet, false); }
    }

    private void Hold()
    {
        if (_leaving || IsDisposed) return; _leaving = true;
        Picture(); Drawn(_stage); DwmFlush();
    }

    private async Task LeaveAsync()
    {
        if (IsDisposed) return; _leaving = true; _left = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (UiMotion.Enabled && _open.Value > 0) { _open.To(0, response: .3); await Task.WhenAny(_left.Task, Task.Delay(1200)); }
        _owner.Activate();
    }

    private void Follow(object? sender, EventArgs e) { if (!IsDisposed) Bounds = _owner.RectangleToScreen(_owner.ClientRectangle); }
    protected override bool ShowWithoutActivation => true;
    protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = 3; return; } base.WndProc(ref m); }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _owner.LocationChanged -= Follow; _owner.SizeChanged -= Follow; _open.Dispose(); }
        base.Dispose(disposing);
    }
}
