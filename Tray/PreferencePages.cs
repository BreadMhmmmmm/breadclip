namespace InstantReplay.Tray;

// Categories on the left, the chosen one in the middle, and a panel that stays put
// beside it, or above it when the page is narrow. Each category keeps its own scroll
// position, controls and focus.
internal sealed class PreferencePages : GlassPanel
{
    private readonly NavigationSidebar _navigation = new();
    private readonly GlassPanel _content = new();
    private readonly Control _aside, _foot;
    private readonly List<PreferenceViewport> _pages = [];
    private readonly List<RoundedButton> _tabs = [];
    private readonly UiTransition _motion = new();
    private int _selected, _requested;
    private bool _arranging;
    internal int Selected => _selected;
    internal bool AsideAbove { get; private set; }
    internal void CollectResizeRegions(Control shell, List<ResizeRegion> regions)
    {
        if (!Visible || !IsHandleCreated || !shell.IsHandleCreated) return;
        Rectangle MapControl(Control c) => shell.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        if (_navigation.Visible && _navigation.Width > 2 && _navigation.Height > 2)
            regions.Add(new ResizeRegion("custom-nav", MapControl(_navigation), 0, WindowTheme.Background, RegionContentMode.TopLeft, ZOrder: 1));
        if (_foot.Visible && _foot.Width > 2 && _foot.Height > 2)
            regions.Add(new ResizeRegion("custom-foot", MapControl(_foot), 8, WindowTheme.Surface, RegionContentMode.Centered, ZOrder: 1, DrawBorder: true));
        if (_aside.Visible && _aside.Width > 2 && _aside.Height > 2)
            regions.Add(new ResizeRegion("custom-aside", MapControl(_aside), UiScale.Radius(12), WindowTheme.Background, RegionContentMode.TopLeft, ZOrder: 1));
        if ((uint)_selected < (uint)_pages.Count)
            _pages[_selected].CollectCardRegions(shell, "custom-card", regions);
    }
    internal Task Transition => _motion.Completion;
    internal event Action<int>? SelectionChanged;
    internal void ResetPalette() => _motion.ResetPalette();
    internal void ApplyUiScale()
    {
        foreach (var tab in _tabs) tab.Font = UiScale.Font(10f, minPt: 7.75f);
        _foot.Font = UiScale.Font(10f, minPt: 7.75f);
        foreach (var page in _pages) page.ApplyUiScale();
        PerformLayout();
    }
    internal PreferencePages(string name, Control aside, Control foot)
    {
        Name = name; Dock = DockStyle.Fill; _navigation.Name = name + "Sections"; _navigation.AccessibleName = name + " categories"; _aside = aside; _foot = foot;
        _navigation.TabIndex = 0; _content.TabIndex = 1; _aside.TabIndex = 2; _foot.TabIndex = 3;
        Controls.AddRange([_navigation, _content, _aside, _foot, _motion]); _motion.BringToFront();
    }
    internal PreferenceViewport AddPage(string title, string glyph, params Control[] sections)
    {
        var index = _pages.Count;
        var page = new PreferenceViewport(useScrollFrame: true) { Name = Name + "Page" + index, Dock = DockStyle.Fill, Visible = index == 0 };
        page.SetSections(sections); page.ScrollStarting += () => { if (_motion.CoversNativeVideo) _motion.Cancel(); };
        var tab = new RoundedButton(title) { Name = Name + "Section" + index, AutoSize = false, MinimumSize = Size.Empty, NavigationStyle = true, AccessibleRole = AccessibleRole.PageTab }.WithIcon(glyph);
        tab.Click += async (_, _) => await ShowAsync(index);
        _pages.Add(page); _tabs.Add(tab); _content.Controls.Add(page); _navigation.Controls.Add(tab);
        if (index == 0) { tab.Emphasized = true; _navigation.Select(tab); }
        return page;
    }
    internal async Task ShowAsync(int index)
    {
        if (index < 0 || index >= _pages.Count || IsDisposed || index == _requested) return;
        _requested = index; _navigation.Select(_tabs[index]);
        for (var i = 0; i < _tabs.Count; i++) _tabs[i].Emphasized = i == index;
        var version = _motion.Prepare(_content, backwards: index < _selected);
        if (!await _motion.WaitForExitAsync(version) || IsDisposed) return;
        _selected = index; SelectionChanged?.Invoke(index);
        for (var i = 0; i < _pages.Count; i++) _pages[i].Visible = i == index;
        _pages[index].BringToFront(); _content.PerformLayout();
        await _motion.RevealAsync(_content, version);
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging || _foot is null || Width < 1 || Height < 1) return;
        _arranging = true;
        try
        {
            var gap = UiScale.Px(24, 14); var list = UiScale.Px(216, 152); var item = UiScale.Px(44, 34); var space = UiScale.Px(4, 2);
            var foot = UiScale.Px(40, 32); var bottom = UiScale.Px(20, 10);
            _foot.SetBounds(0, Math.Max(0, Height - foot - bottom), list, foot);
            _navigation.SetBounds(0, 0, list, Math.Max(1, _foot.Top - space));
            for (var i = 0; i < _tabs.Count; i++) _tabs[i].SetBounds(0, i * (item + space), list, item);
            _navigation.SettleLayout();
            var left = list + gap; var room = Math.Max(1, Width - left);
            AsideAbove = room < UiScale.Px(700, 560) || room < Height;
            if (AsideAbove)
            {
                var top = Math.Clamp(Height / 4, UiScale.Px(150, 120), UiScale.Px(260, 220));
                _aside.SetBounds(left, 0, room, top); _content.SetBounds(left, top + gap / 2, room, Math.Max(1, Height - top - gap / 2));
            }
            else
            {
                var rows = Math.Min(UiScale.Px(1060, 720), (int)(room * .6)); var aside = Math.Min(UiScale.Px(900, 640), room - rows - gap);
                _content.SetBounds(left, 0, rows, Height); _aside.SetBounds(left + rows + gap, 0, aside, Math.Max(1, Height - bottom));
            }
        }
        finally { _arranging = false; }
        base.OnLayout(e);
    }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) _motion.Cancel(); base.OnVisibleChanged(e); }
    protected override void Dispose(bool disposing) { if (disposing) _motion.Dispose(); base.Dispose(disposing); }
}

internal sealed class PreferenceViewport : SmoothPanel, IMessageFilter
{
    private readonly SectionStack _stack = new() { Dock=DockStyle.None };
    private bool _arranging;
    private ScrollFrame? _frame;
    private readonly bool _useScrollFrame;
    private Bitmap? _warmRaster;
    private int _warmGeneration;
    internal bool IsPresentingScrollFrame => _frame is not null;
    internal override int WheelOffset => _frame?.Offset ?? base.WheelOffset;
    internal event Action<int>? FramePainted;

    internal PreferenceViewport(bool useScrollFrame) : base(nativeScrollPaint: true)
    {
        _useScrollFrame = useScrollFrame;
        Controls.Add(_stack);
    }

    internal void CollectCardRegions(Control shell, string keyPrefix, List<ResizeRegion> regions)
    {
        if (!Visible || !IsHandleCreated || !shell.IsHandleCreated || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var viewportInShell = shell.RectangleToClient(RectangleToScreen(ClientRectangle));
        var idx = 0;
        void AddCard(Control c)
        {
            if (!c.Visible || !c.IsHandleCreated || c.Width < 2 || c.Height < 2) return;
            var mapped = shell.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
            var clipped = Rectangle.Intersect(viewportInShell, mapped);
            if (clipped.Width < 4 || clipped.Height < 4) return;
            regions.Add(new ResizeRegion($"{keyPrefix}-{idx++}", mapped, 14, WindowTheme.Surface, RegionContentMode.TopLeft, ZOrder: 1, DrawBorder: true));
        }
        foreach (Control child in _stack.Controls)
        {
            if (child is SettingsBoard board)
                foreach (var card in board.Cards) AddCard(card);
            else
                AddCard(child);
        }
    }

    protected override void ApplyWheelOffset(int position)
    {
        if (_frame is null)
        {
            var image = _warmRaster;
            _warmRaster = null;
            _warmGeneration++;
            // Capture synchronously once if raster wasn't pre-warmed yet so scrolling NEVER falls back mid-scroll to slow child-HWND repaints.
            image ??= CaptureRaster();
            if (image is null) { FloatingScrollSurface.UpdateScroll(this, () => base.ApplyWheelOffset(position)); return; }
            try
            {
                _frame = new ScrollFrame(this, image) { Bounds = ClientRectangle };
                Controls.Add(_frame);
                _frame.BringToFront();
                Application.AddMessageFilter(this);
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or ArgumentException)
            {
                if (_frame is { } failed) { _frame = null; failed.Dispose(); }
                else image.Dispose();
                base.ApplyWheelOffset(position);
                return;
            }
        }
        _frame.Offset = position;
        _frame.Invalidate();
        FloatingScrollSurface.Paint(Handle,this);
    }

    private Bitmap? CaptureRaster()
    {
        if (!_useScrollFrame || !UiMotion.Enabled || !Visible || ClientSize.Width < 1 || ClientSize.Height < 1 ||
            _stack.Height < 1 || (long)ClientSize.Width * (_stack.Height + Padding.Vertical) > 24_000_000)
            return null;
        Bitmap? image = null;
        try
        {
            image = new Bitmap(ClientSize.Width, _stack.Height + Padding.Vertical,
                System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            image.SetResolution(DeviceDpi, DeviceDpi);
            using (var g = Graphics.FromImage(image)) g.Clear(BackColor);
            _stack.DrawToBitmap(image, new Rectangle(Padding.Left, Padding.Top, _stack.Width, _stack.Height));
            return image;
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            image?.Dispose();
            return null;
        }
    }

    private long _lastWarmRequest;
    private void WatchRasterChanges(Control control)
    {
        if (!_useScrollFrame) return;
        control.Invalidated += (_, _) =>
        {
            // Throttle raster re-warming so continuously animated previews (like the Indicator tab) cannot starve or stall scroll capture.
            if (_frame is not null) return;
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_lastWarmRequest != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(_lastWarmRequest).TotalMilliseconds < 450) return;
            _lastWarmRequest = now;
            WarmRasterAfterLayout(220, refresh: true);
        };
        foreach (Control child in control.Controls) WatchRasterChanges(child);
    }

    private void DropWarmRaster()
    {
        _warmRaster?.Dispose();
        _warmRaster = null;
    }

    internal void ApplyUiScale()
    {
        WheelSettled();
        DropWarmRaster();
        _stack.ApplyUiScale();
        PerformLayout();
        WarmRasterAfterLayout(220, refresh: true);
    }

    private async void WarmRasterAfterLayout(int delay, bool refresh = false)
    {
        if (!_useScrollFrame || !Visible || !IsHandleCreated) return;
        var generation = ++_warmGeneration;
        await Task.Delay(delay);
        if (IsDisposed || !Visible || _frame is not null || generation != _warmGeneration) return;
        if (_warmRaster is null || refresh)
        {
            var raster = CaptureRaster();
            if (raster is not null) { DropWarmRaster(); _warmRaster = raster; }
        }
    }

    protected override void WheelSettled()
    {
        if (_frame is not { } frame) return;
        _frame = null;
        Application.RemoveMessageFilter(this);
        base.ApplyWheelOffset(frame.Offset);
        frame.Dispose();
        WarmRasterAfterLayout(130);
    }

    protected override void OnResize(EventArgs e)
    {
        WheelSettled();
        DropWarmRaster();
        base.OnResize(e);
        if (FindForm() is not RecorderWindow { IsDragResizing: true })
            WarmRasterAfterLayout(650);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
        {
            WheelSettled();
            DropWarmRaster();
        }
        base.OnVisibleChanged(e);
        if (Visible) WarmRasterAfterLayout(650);
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        if (_frame is null) return false;
        // Commit the native scroll position before keyboard or pointer actions.
        if (message.Msg is >= 0x100 and <= 0x109)
        {
            StopWheelMotion();
            WheelSettled();
            return false;
        }
        if (message.Msg is not (0x201 or 0x204 or 0x207 or 0x20B) ||
            !RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) return false;
        var pointer = Cursor.Position;
        StopWheelMotion();
        WheelSettled();
        var window = WindowFromPoint(pointer);
        if (window == 0 || !IsChild(Handle, window)) return false;
        ScreenToClient(window, ref pointer);
        SendMessage(window, message.Msg, message.WParam, (nint)((pointer.Y << 16) | (pointer.X & 0xffff)));
        return true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowScrollBar(nint window, int bar, bool show);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsChild(nint parent, nint child);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wparam, nint lparam);

    private sealed class ScrollFrame(PreferenceViewport owner, Bitmap image) : Control
    {
        internal int Offset;
        protected override void OnHandleCreated(EventArgs e)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            base.OnHandleCreated(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(image, 0, -Offset);
            owner.FramePainted?.Invoke(Offset);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            owner.ScrollWheel(e.Delta);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) image.Dispose();
            base.Dispose(disposing);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.RemoveMessageFilter(this);
            DropWarmRaster();
        }
        base.Dispose(disposing);
    }
    internal void SetSections(Control[] sections)
    {
        _stack.Controls.AddRange(sections);
        foreach (var section in sections) WatchRasterChanges(section);
        _stack.PerformLayout();
        PerformLayout();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        if(_arranging||_stack is null)return;_arranging=true;
        try
        {
            // Reserve one stable gutter before wrapping preset rows. A scrollbar
            // appearing/disappearing must not change their column count mid-scroll.
            // Control width is independent of scrollbar state, which can be stale mid-layout
            // and would leave a horizontal scrollbar behind.
            var width=Math.Max(240,Width-Padding.Horizontal-SystemInformation.VerticalScrollBarWidth);
            if (_stack.Width != width) _stack.Width = width;
            var offset = AutoScrollPosition;
            var position = new Point(offset.X + Padding.Left, offset.Y + Padding.Top);
            if (_stack.Location != position) _stack.Location = position;
            var extent=new Size(0,_stack.Height+Padding.Vertical);
            if(AutoScrollMinSize!=extent)AutoScrollMinSize=extent;
            // Native scroll ranges must be measured from the committed child
            // bounds, not the previous width retained across a page resize.
            base.OnLayout(e);
            _stack.Location=new(AutoScrollPosition.X+Padding.Left,AutoScrollPosition.Y+Padding.Top);
            // These pages only scroll vertically. A resize can leave the native horizontal
            // bar on the window after WinForms has already marked it hidden.
            if(IsHandleCreated&&!HScroll&&(GetWindowLong(Handle,-16)&0x100000)!=0)ShowScrollBar(Handle,0,false);
        }
        finally{_arranging=false;}
    }
}
