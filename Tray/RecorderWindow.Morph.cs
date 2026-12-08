using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Maximise, restore, snap, and pulling a snapped window free. Windows says where the
// window is going before it goes: the moving picture takes over at that moment, the real
// window is laid out once out of sight, and it comes back when the picture has arrived.
internal sealed partial class RecorderWindow
{
    private WindowMorph? _morph; private int _morphRun; private bool _morphing, _titleMove, _inMoveLoop, _morphHeld, _arrivalQueued, _dragMorphing;
    private Rectangle _dragBeforeSeen; private ResizeRegion[] _dragBeforeRegions = [];
    private readonly Dictionary<(Control Page, Size Client), ResizeRegion[]> _knownLayouts = [];
    internal bool Morphing => _morphing;
    // For the checks: when each step of the motion happens.
    internal static Action<string>? MoveTrace;
    internal string MorphMetrics => _morph?.LastMetrics ?? "idle";
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowArranged(nint window);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sx, int sy, uint operation);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    // Almost clear rather than hidden, so the pointer still finds it.
    private void Veil(bool on)
    {
        var style = GetWindowLongPtrW(Handle, -20); if ((style & 0x80000) == 0) { if (!on) return; SetWindowLongPtrW(Handle, -20, style | 0x80000); }
        SetLayeredWindowAttributes(Handle, 0, on ? (byte)1 : (byte)255, 2); var still = on ? 1 : 0; _ = DwmSetWindowAttribute(Handle, 3, ref still, 4);
        // The window goes back to exactly what it was, while the picture still covers it.
        if (!on) { SetWindowLongPtrW(Handle, -20, GetWindowLongPtrW(Handle, -20) & ~(nint)0x80000); RedrawWindow(Handle, 0, 0, RdwInvalidate | RdwAllChildren | RdwUpdateNow | RdwFrame); }
    }
    // The part of a window that can be seen: without the clear border it is resized by.
    private Rectangle Seen(Rectangle window)
    {
        var area = Screen.FromRectangle(window).WorkingArea; if (window.Contains(area)) return area;
        var edge = GetSystemMetricsForDpi(32, (uint)DeviceDpi) + GetSystemMetricsForDpi(92, (uint)DeviceDpi) - 1;
        return Rectangle.FromLTRB(window.Left + edge, window.Top, window.Right - edge, window.Bottom - edge);
    }
    private int SeenRadius(Rectangle window) => IsWindowArranged(Handle) || window.Contains(Screen.FromRectangle(window).WorkingArea) || Seen(window).Height >= Screen.FromRectangle(window).WorkingArea.Height ? 0 : 8 * DeviceDpi / 96;

    private ResizeRegion[] MorphRegions(Rectangle seen)
    {
        var origin = PointToScreen(Point.Empty); var shift = new Size(origin.X - seen.X, origin.Y - seen.Y); var regions = CaptureResizeRegions(); var names = new HashSet<string>(StringComparer.Ordinal);
        // A card can run on below the list that holds it; only the part in view belongs in the picture.
        Rectangle Part(Control part) => RectangleToClient(part.RectangleToScreen(part.ClientRectangle));
        var view = Part(_pages); var list = _activePage == _libraryPage ? Rectangle.Intersect(view, Part(_gallery)) : view;
        regions = [.. regions.Select(r => r.Key.StartsWith("lib-clip", StringComparison.Ordinal) ? r with { Bounds = Rectangle.Intersect(r.Bounds, list) } : r.Key.StartsWith("home-", StringComparison.Ordinal) || r.Key.StartsWith("settings-card", StringComparison.Ordinal) ? r with { Bounds = Rectangle.Intersect(r.Bounds, view) } : r).Where(r => r.Bounds.Width > 1 && r.Bounds.Height > 1)];
        for (var i = 0; i < regions.Length; i++)
        {
            var r = regions[i]; var key = r.Key; for (var n = 2; !names.Add(key); n++) key = r.Key + "#" + n;
            regions[i] = r with { Key = key, Bounds = new(r.Bounds.Location + shift, r.Bounds.Size), MediaSubRect = r.Key == "editor-preview" && r.MediaSubRect is { } m ? new Rectangle(m.Location + shift, m.Size) : null, Mode = r.Key == "status" ? RegionContentMode.Split : r.Key == "editor-deck" ? RegionContentMode.Timeline : r.Key.StartsWith("dock-tile", StringComparison.Ordinal) ? RegionContentMode.Tile : r.Mode };
        }
        return shift.Height < 4 ? regions : [new("caption", new(0, 0, seen.Width, shift.Height), 0, WindowTheme.Background, RegionContentMode.Split, 3), .. regions];
    }
    private WindowMorph.Scene? PictureWindow(Rectangle window)
    {
        _capturingBeforeSnapshot = true;
        try
        {
            var seen = Seen(window);
            // Already on screen with nothing over it: copied, which is several times quicker than drawing it again.
            if (!_morphing && TransitionSurface.CaptureVisible(this, seen) is { } shown) return new(shown, MorphRegions(seen), SeenRadius(window));
            using var whole = UiTransition.Snapshot(this, includeWindowFrame: true); if (whole is null) return null;
            var part = new TransitionSurface(seen.Width, seen.Height); BitBlt(part.Dc, 0, 0, seen.Width, seen.Height, whole.Dc, seen.X - window.X, seen.Y - window.Y, 0x00CC0020);
            return new(part, MorphRegions(seen), SeenRadius(window));
        }
        finally { _capturingBeforeSnapshot = false; }
    }
    // Where everything will probably be, until the real layout is known: as it was the last
    // time the window had this size, or else in proportion.
    private ResizeRegion[] ExpectedRegions(ResizeRegion[] now, Size from, Size to, bool allowKnown = true)
    {
        if (allowKnown && _activePage is not null && _knownLayouts.TryGetValue((_activePage, to), out var known)) return known;
        var side = now.FirstOrDefault(r => r.Key == "sidebar-bg").Bounds.Right; var scale = (to.Width - side) / (double)Math.Max(1, from.Width - side); var down = to.Height - from.Height; var across = to.Width - from.Width;
        var slab = now.FirstOrDefault(r => r.Key == "dock-slab").Bounds;
        var dockScale = slab.Width > 0 ? Math.Max(1, slab.Width + across) / (double)slab.Width : scale;
        return [.. now.Select(r =>
        {
            var b = r.Bounds;
            if (r.Key is "caption" or "dock-slab") b.Width += across;
            else if (r.Key == "status") b = new(b.X, b.Y + down, b.Width + across, b.Height);
            else if (r.Key is "dock-record" or "dock-title") { }
            else if (r.Key.StartsWith("dock-", StringComparison.Ordinal)) b = Rectangle.FromLTRB((int)Math.Round(slab.Left + (b.Left - slab.Left) * dockScale), b.Top, (int)Math.Round(slab.Left + (b.Right - slab.Left) * dockScale), b.Bottom);
            else if (r.Key == "editor-inspector") { if (_inspectorRight) b.X += across; b.Height = Math.Max(1, b.Height + down); }
            else if (r.Key is "sidebar-bg" or "home-clips-card" or "custom-nav" or "custom-aside") b.Height = Math.Max(1, b.Height + down);
            else if (r.Key is "custom-foot" || (r.Key.StartsWith("nav-", StringComparison.Ordinal) && b.Y > from.Height / 2)) b.Y += down;
            else if (r.Key == "editor-preview") b = new(b.X, b.Y, Math.Max(1, b.Width + across), Math.Max(1, b.Height + down));
            else if (r.Key == "editor-deck") b = new(b.X, b.Y + down, Math.Max(1, b.Width + across), b.Height);
            else if (r.Key is "header-arrange" or "header-popout" || r.Key.StartsWith("header-ed-", StringComparison.Ordinal) || (r.Key.StartsWith("header-", StringComparison.Ordinal) && b.X > from.Width / 2)) b.X += across;
            else if (b.X >= side && !r.Key.StartsWith("header-", StringComparison.Ordinal)) b = Rectangle.FromLTRB((int)(side + (b.Left - side) * scale), b.Top, (int)(side + (b.Right - side) * scale), b.Bottom);
            return r with { Bounds = b };
        })];
    }

    private void BeginMorph(WindowPos going)
    {
        var from = Bounds; var to = new Rectangle(going.x, going.y, going.cx, going.cy); if ((going.flags & 2) != 0) to.Location = from.Location;
        MoveTrace?.Invoke("morph: begin"); var before = _morphing ? null : PictureWindow(from); if (before is null && !_morphing) return; MoveTrace?.Invoke("morph: pictured");
        _morph ??= new WindowMorph(run => { if (IsHandleCreated && !IsDisposed) try { BeginInvoke(() => LandMorph(run)); } catch (InvalidOperationException) { } });
        var held = _inMoveLoop && ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0; var seen = Seen(to); var was = Seen(from);
        var stage = Rectangle.Union(Screen.FromRectangle(from).Bounds, Screen.FromRectangle(to).Bounds); var regions = before?.Regions ?? MorphRegions(was);
        if (!_morph.Begin(++_morphRun, stage, was, seen, before, ExpectedRegions(regions, was.Size, seen.Size), SeenRadius(to), held ? Cursor.Position : null, DeviceDpi / 96f)) { EndMorph(); return; }
        _morphing = true; _morphHeld = held; Veil(true); MoveTrace?.Invoke("morph: on screen");
        if (_arrivalQueued) return; _arrivalQueued = true; BeginInvoke(ArriveMorph);
    }
    private void ArriveMorph()
    {
        _arrivalQueued = false; if (!_morphing || IsDisposed || _morph is null) return; MoveTrace?.Invoke("morph: laying out");
        UpdateMinimumForScreen(); LayoutShell(defer: false); _shell?.PerformLayout(); _root?.PerformLayout(); SyncCaptureBarHeight(); _preview.RefreshRegion(); MoveTrace?.Invoke("morph: laid out");
        if (PictureWindow(Bounds) is not { } after) { EndMorph(); return; }
        if (_activePage is not null) { if (_knownLayouts.Count > 24) _knownLayouts.Clear(); _knownLayouts[(_activePage, Seen(Bounds).Size)] = after.Regions; }
        _morph.Arrive(_morphRun, after); if (!_morphHeld) _morph.Settle(Seen(Bounds)); MoveTrace?.Invoke("morph: arrived");
    }
    private void LandMorph(int run)
    {
        if (!_morphing || run != _morphRun) return; MoveTrace?.Invoke("morph: landed");
        EndMorph(); UpdateMinimumForScreen(); // It may have come to another screen.
        _settledClientSize = ClientSize;
    }
    private bool BeginDragMorph()
    {
        if (!UiMotion.Enabled || !IsHandleCreated || !Visible || IsIconic(Handle) || _transition.CoversNativeVideo || _fullscreenWindow is not null || _activePage is null || _morphing)
            return false;
        var from = Bounds;
        var before = PictureWindow(from);
        if (before is null) return false;
        _morph ??= new WindowMorph(run => { if (IsHandleCreated && !IsDisposed) try { BeginInvoke(() => LandMorph(run)); } catch (InvalidOperationException) { } });
        var was = Seen(from);
        var stage = Screen.AllScreens.Select(s => s.Bounds).Aggregate(from, Rectangle.Union);
        if (!_morph.Begin(++_morphRun, stage, was, was, before, before.Regions, SeenRadius(from), held: null, DeviceDpi / 96f, drag: true))
        {
            EndMorph();
            return false;
        }
        _morphing = true;
        _dragMorphing = true;
        _dragBeforeSeen = was;
        _dragBeforeRegions = before.Regions;
        Veil(true);
        SuspendLayout();
        _shell?.SuspendLayout();
        return true;
    }

    private void TrackDragMorph(Rectangle going)
    {
        if (!_dragMorphing || _morph is null) return;
        var seen = Seen(going);
        _morph.Track(_morphRun, seen, ExpectedRegions(_dragBeforeRegions, _dragBeforeSeen.Size, seen.Size, allowKnown: false));
    }

    private void FinishDragMorph()
    {
        if (!_dragMorphing) return;
        _dragMorphing = false;
        var beforeSeen = _dragBeforeSeen;
        _dragBeforeRegions = [];
        _shell?.ResumeLayout(true);
        ResumeLayout(true);
        var endSeen = Seen(Bounds);
        if (endSeen == beforeSeen || _morph is null)
        {
            EndMorph();
            return;
        }
        _morph.Settle(endSeen);
        ArriveMorph();
    }

    private void EndMorph()
    {
        if (_dragMorphing)
        {
            _dragMorphing = false;
            _dragBeforeRegions = [];
            _shell?.ResumeLayout(true);
            ResumeLayout(true);
        }
        if (!_morphing && _morph is null) return; _morphing = _morphHeld = false;
        if (IsHandleCreated) { Veil(false); _ = DwmFlush(); _ = DwmFlush(); } _morph?.Hide(_morphRun); MoveTrace?.Invoke("morph: ended");
    }
    // Called around every position message; true when the window is about to jump in size.
    private bool WillJump(in WindowPos going) =>
        (going.flags & 1) == 0 && UiMotion.Enabled && !_capturingBeforeSnapshot && !_isDragResizing && _activePage is not null && Visible && !IsIconic(Handle) && !_transition.CoversNativeVideo && _fullscreenWindow is null &&
        going.x > -30000 && going.cx > 100 && going.cy > 100 && (Math.Abs(going.cx - Width) >= 40 || Math.Abs(going.cy - Height) >= 40);
}
