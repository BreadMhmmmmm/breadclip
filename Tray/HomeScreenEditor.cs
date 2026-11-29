using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// The edit surface owns pointer input inside the dock. Live widgets stay mounted
// underneath, including their child HWNDs and audio controls.
internal sealed class HomeScreenEditor : Control, IMessageFilter
{
    private const int RemoveSize = 24, RemoveGap = 8;
    private const uint RedrawExposedChildren = 0x0185; // Invalidate, erase, and update child windows now.

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        internal int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(nint window, in NativeRect rectangle, nint region, uint flags);
    private readonly Control _host;
    private readonly DashboardView _dashboard;
    private readonly DashboardWidgetColumn _column;
    private readonly Func<AppearancePreferences> _read;
    private readonly Action<AppearancePreferences> _preview;
    private readonly Func<AppearancePreferences, bool> _save;
    private readonly UiMotion _motion = new(), _liftMotion = new(), _pickerMotion = new();
    private readonly List<RoundedButton> _actions = [];
    private readonly List<Frame> _frames = [];
    private readonly Dictionary<HomeWidget, RoundedButton> _remove = [];
    private readonly Dictionary<HomeWidget, RoundedButton> _available = [];
    private readonly Dictionary<HomeWidget, Frame> _hiddenPreviews = [];
    private bool _pickerOpen;
    private bool _pickerTargetOpen, _pickerSnapshotActive;
    private double _pickerProgress;
    private readonly WidgetGalleryPanel _gallery;
    private readonly List<(Bitmap Image, Rectangle Bounds)> _pickerContent = [];
    private readonly ImageAttributes _pickerContentAttributes = new();
    private readonly ColorMatrix _pickerContentMatrix = new();
    private Bitmap? _frost;
    private readonly UiMotion _removeReveal = new();
    private readonly UiMotion _editReveal = new();
    private double _editIconProgress = 1;
    private bool _exiting;
    private HomeWidget? _revealingRemove;
    private double _removeOpacity = 1;

    private DragPreview? _dragPreview;
    private Rectangle _pickerBounds, _pickerFullBounds;
    private Rectangle _editButtonBounds;
    private readonly RoundedButton _plus = new RoundedButton("Add widgets")
        { Name = "HomeAddwidgets", Borderless = true }.WithIcon("\uE710", true);

    private readonly Stopwatch _clock = new();
    private UiFrameClock? _framesClock;
    private HomeLayoutSession? _session;
    private AppearancePreferences? _beforeDrag;
    private Frame? _drag;
    private Frame? _pressed;
    private Point _down, _pointer;
    private PointF _grab;
    private RectangleF _ghost;
    private double _scrollCarry, _lastTick;
    private double _wiggleSeconds;
    private bool _settling, _changing;
    private int _lastCrossing;
    private int _direction;
    private Rectangle _dock;
    internal bool PickerContains(Point screenPoint) => _pickerOpen && RectangleToScreen(_pickerBounds).Contains(screenPoint);
    internal bool Editing => _session is not null;
    internal bool Animating => _motion.Running || _liftMotion.Running || _pickerMotion.Running || _editReveal.Running;
    internal AppearancePreferences Draft => _session?.Draft ?? _read();
    internal event Action? EditingChanged;

    private sealed class Frame(HomeWidget id, Control control, TransitionSurface surface, Rectangle bounds) : IDisposable
    {
        internal readonly HomeWidget Id = id;
        internal readonly Control Control = control;
        internal TransitionSurface Surface = surface;
        internal RectangleF From = bounds, To = bounds, Current = bounds;
        public void Dispose() => Surface.Dispose();
    }

    private sealed class WidgetGalleryPanel : GlassPanel
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Action<Graphics, Rectangle>? PaintBackdrop { get; set; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (PaintBackdrop is { } paint) paint(e.Graphics, Bounds);
            else base.OnPaintBackground(e);
        }
    }

    internal HomeScreenEditor(Control host, DashboardView dashboard, Func<AppearancePreferences> read,
        Action<AppearancePreferences> preview, Func<AppearancePreferences, bool> save)
    {
        _host = host; _dashboard = dashboard; _column = (DashboardWidgetColumn)dashboard.HomeWidgets;
        _read = read; _preview = preview; _save = save;
        Name = "HomeScreenEditor"; AccessibleName = "Edit widgets"; Dock = DockStyle.Fill;
        DoubleBuffered = true;
        _plus.MinimumSize = Size.Empty;
        _plus.PaintBackdrop = (graphics, _) => WindowTheme.ClearCanvas(graphics, WindowTheme.Background);
        _plus.ScaleOnPress = false;
        _gallery = new WidgetGalleryPanel { Name = "HomeWidgetGallery", BackColor = WindowTheme.Raised };
        _gallery.PaintBackdrop = PaintGalleryBackdrop;
        _plus.IconPainter = (graphics, bounds, color) =>
        {
            var grid = Math.Max(1, Math.Min(24 * graphics.DpiY / 96f, Math.Min(bounds.Width, bounds.Height) - 12));
            var size = grid * 17 / 24;
            var x = bounds.Width / 2f;
            var y = bounds.Height / 2f + (float)((1 - _editIconProgress) * 3);
            using var pen = new Pen(Color.FromArgb((int)(color.A * _editIconProgress), color), grid * 1.7f / 24) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(pen, x - size / 2f, y, x + size / 2f, y);
            graphics.DrawLine(pen, x, y - size / 2f, x, y + size / 2f);
        };
        _plus.Click += (_, _) => { if (Editing) TogglePicker(); };
        Controls.Add(_plus);
        Controls.Add(_gallery);
        foreach (var definition in HomeWidgetRegistry.All)
        {
            var id = definition.Id;
            var remove = new RoundedButton("Hide " + definition.Name) { Name = "HideHome" + id, Borderless = true }.WithIcon("\uE711", true);
            remove.MinimumSize = Size.Empty;
            remove.HoverGrow = true;
            remove.ScaleOnPress = false;
            remove.AccessibleDescription = "Use Shift + Up or Down to move this widget.";
            remove.PreviewKeyDown += (_, e) =>
            {
                if (e.Shift && e.KeyCode is Keys.Up or Keys.Down) e.IsInputKey = true;
            };
            remove.KeyDown += (_, e) =>
            {
                if (!e.Shift || e.KeyCode is not (Keys.Up or Keys.Down) || _session is null || _drag is not null) return;
                var order = Draft.Home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)).Select(item => item.Widget).ToArray();
                var after = e.KeyCode == Keys.Down;
                var target = Array.IndexOf(order, id) + (after ? 1 : -1);
                if (target >= 0 && target < order.Length)
                {
                    _session.MoveWidget(id, order[target], after);
                    PreviewOrder();
                }
                e.Handled = true;
            };
            remove.PaintBackdrop = PaintRemoveBackdrop;
            remove.IconPainter = (graphics, box, _) =>
            {
                var opacity = _editIconProgress * (_revealingRemove == id ? _removeOpacity : 1);
                using var pen = new Pen(Color.FromArgb((int)(255 * opacity), WindowTheme.Danger), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float x = box.Left + box.Width / 2f, y = box.Top + box.Height / 2f + (float)((1 - _editIconProgress) * 3);
                graphics.DrawLine(pen, x - 4, y - 4, x + 4, y + 4);
                graphics.DrawLine(pen, x + 4, y - 4, x - 4, y + 4);
            };
            remove.Click += (_, _) => { if (Editing) Change(HomeWidgetRegistry.Change(Draft, id, visible: false)); };
            _remove.Add(id, remove); Controls.Add(remove);
            var add = new RoundedButton("Add " + definition.Name)
            {
                Name = "AddHome" + id, AccessibleDescription = definition.Description,
                AutoSize = false, MinimumSize = Size.Empty, Borderless = true, ScaleOnPress = false,
                Margin = new Padding(0, 0, 0, 8)
            };
            add.PaintBackdrop = PaintWidgetCardBackdrop;
            add.IconPainter = (graphics, bounds, color) => PaintWidgetPreview(graphics, bounds, definition, add.Enabled, color);
            add.Click += (_, _) => AddWidget(id);
            add.MouseWheel += GalleryMouseWheel;
            _available.Add(id, add);
            _gallery.Controls.Add(add);
        }
        AddAction("Cancel", () => Finish(true));
        AddAction("Done", () => Finish(false));
        host.Controls.Add(this); BringToFront(); Visible = false;
        host.SizeChanged += HostChanged;
        host.VisibleChanged += HostVisibilityChanged;
        dashboard.ScrollPositionChanged += ViewportChanged;
        _column.ViewportChanged += ViewportChanged;
        _column.PickerContains = PickerContains;
    }

    private void AddAction(string label, Action action)
    {
        var button = new RoundedButton(label)
        {
            Name = "Home" + label.Replace(" ", ""), AutoSize = false, MinimumSize = Size.Empty,
            Visible = false, Borderless = true, PaintBackdrop = PaintGalleryBackdrop
        };
        button.MouseWheel += GalleryMouseWheel;
        button.Click += (_, _) => action(); _actions.Add(button); Controls.Add(button);
    }

    private void TogglePicker()
    {
        if (_pickerTargetOpen) ClosePicker(); else OpenPicker();
    }

    private void OpenPicker()
    {
        if (_pickerTargetOpen) return;
        _pickerMotion.Stop();
        _pickerTargetOpen = true;
        if (!_pickerOpen)
        {
            _pickerOpen = true; _pickerProgress = 0;
            LayoutSurface();
            CaptureFrost();
        }
        if (UiMotion.Enabled && !_pickerSnapshotActive) CapturePickerContent();
        var from = _pickerProgress;
        _pickerMotion.Start(Math.Max(1, (int)Math.Round(MotionTokens.PopupOpenMs * (1 - from))),
            t => RevealPicker(from + (1 - from) * t), () =>
            {
                _pickerSnapshotActive = false;
                DisposePickerContent();
                RevealPicker(1);
            }, easing: MotionTokens.PopupEase, interactive: true, highRefresh: true);
    }

    private void ClosePicker()
    {
        if (!_pickerOpen || !_pickerTargetOpen) return;
        _pickerMotion.Stop();
        _pickerTargetOpen = false;
        if (UiMotion.Enabled && !_pickerSnapshotActive) CapturePickerContent();
        var from = _pickerProgress;
        _pickerMotion.Start(Math.Max(1, (int)Math.Round(MotionTokens.PopupCloseMs * from)), t => RevealPicker(from * (1 - t)), () =>
        {
            _pickerProgress = 0; _pickerOpen = false; _pickerTargetOpen = false;
            _pickerSnapshotActive = false;
            DisposePickerContent();
            _frost?.Dispose(); _frost = null;
            RevealPicker(0);
            if (_exiting) CompleteEditExit();
            else LayoutSurface();
        }, easing: t => 1 - MotionTokens.PopupEase(1 - t), interactive: true, highRefresh: true);
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        if (message.Msg is not (0x201 or 0x204 or 0x207) || !Editing || _pressed is not null || _drag is not null) return false;
        var point = PointToClient(Cursor.Position);
        if (_plus.Bounds.Contains(point) || _editButtonBounds.Contains(point) || (_pickerOpen && _pickerBounds.Contains(point))) return false;
        if (_dock.Contains(point) || _remove.Values.Any(button => button.Visible && button.Bounds.Contains(point)))
            ClosePicker();
        else
            Finish(false);
        return false;
    }

    private void GalleryMouseWheel(object? sender, MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        // Consume wheel input over the picker so the dock stays still.
    }

    internal void Begin()
    {
        if (Editing || !_dashboard.Visible) return;
        if (_exiting)
        {
            ResetPicker();
            HideEditor();
        }
        _session = new(_read());
        Application.AddMessageFilter(this);
        _wiggleSeconds = 0;
        _editIconProgress = UiMotion.Enabled ? 0 : 1;
        _dashboard.SetArranging(true);
        if (!HomeLayoutPlan.IsStudio(Draft.Home) && !Draft.HomeScreen.Interactive)
            _session.Update(Draft with { HomeScreen = Draft.HomeScreen with { Interactive = true } });
        _preview(_session.Merge(_read()));
        CaptureWidgets();
        Visible = true; BringToFront();
        _host.PerformLayout();
        LayoutSurface();
        _editReveal.Start(220, PaintEditIcons, easing: MotionTokens.PopupEase, interactive: true);
        UpdateClock(); EditingChanged?.Invoke(); _plus.Focus();
    }

    internal void Finish(bool cancel)
    {
        if (_session is null) return;
        var final = _session.Merge(_read(), cancel);
        if (!cancel && !_save(final)) return;
        _session = null;
        Application.RemoveMessageFilter(this);
        _removeReveal.Stop(); _revealingRemove = null;
        ResetPointer(); UpdateClock();
        _exiting = UiMotion.Enabled && _host.Visible && _dashboard.Visible &&
            FindForm() is { WindowState: not FormWindowState.Minimized };
        if (_exiting)
        {
            var from = _editIconProgress;
            SetPaintRegion();
            ClosePicker();
            _editReveal.Start(180, progress => PaintEditIcons(from * (1 - progress)), () =>
            {
                PaintEditIcons(0);
                CompleteEditExit();
            },
                easing: MotionTokens.PopupEase, interactive: true);
        }
        else
        {
            ResetPicker();
            HideEditor();
        }
        _preview(final); _dashboard.SetArranging(false);
        EditingChanged?.Invoke();
    }

    private void PaintEditIcons(double progress)
    {
        _editIconProgress = progress;
        _plus.Invalidate();
        foreach (var button in _remove.Values)
            if (button.Visible) button.Invalidate();
    }

    private void CompleteEditExit()
    {
        if (_exiting && !_pickerOpen && _editIconProgress <= 0) HideEditor();
    }

    private void ResetPicker()
    {
        _pickerMotion.Stop();
        _pickerOpen = _pickerTargetOpen = false;
        DisposePickerContent();
        _frost?.Dispose(); _frost = null;
        RevealPicker(0);
    }

    private void HideEditor()
    {
        _exiting = false;
        _editReveal.Stop();
        Visible = false;
        ClearFrames();
    }

    internal bool HandleKey(Keys keys)
    {
        if (!Editing || keys != Keys.Escape) return false;
        Finish(true); return true;
    }

    internal void Change(AppearancePreferences value)
    {
        if (_session is null) return;
        _session.Update(value with { HomeScreen = value.HomeScreen with { Interactive = true } });
        PreviewOrder();
    }

    private Rectangle Box(Control control) => RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
    private Rectangle DockBox()
    {
        var box = _column.Visible ? Box(_column) : Box(_dashboard);
        // The surrounding dashboard and its scrollbar remain live.
        if (_column.Visible) box.Width = Math.Min(box.Width, _column.ContentWidth);
        else if (!Draft.Home.Any(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)))
        {
            var width = Math.Max(1, box.Width / 3);
            box.X = box.Right - width;
            box.Width = width;
        }
        return Rectangle.Intersect(box, ClientRectangle);
    }

    private void CaptureWidgets()
    {
        ClearFrames();
        foreach (var item in Draft.Home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)))
        {
            var widget = _dashboard.HomeWidgetControl(item.Widget);
            if (widget.Visible && UiTransition.NativeSnapshot(widget) is { } surface)
                _frames.Add(new Frame(item.Widget, widget, surface, Box(widget)));
        }
    }

    private void PreviewOrder()
    {
        if (_session is null) return;
        _changing = true;
        try { _preview(_session.Merge(_read())); _dashboard.PerformLayout(); }
        finally { _changing = false; }
        foreach (var item in Draft.Home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget) && !_frames.Any(frame => frame.Id == item.Widget)))
        {
            var widget = _dashboard.HomeWidgetControl(item.Widget);
            if (UiTransition.NativeSnapshot(widget) is not { } surface) continue;
            var bounds = Box(widget);
            var frame = new Frame(item.Widget, widget, surface, bounds);
            frame.Current.Y += 18;
            _frames.Add(frame);
        }
        Retarget();
    }

    private void Retarget()
    {
        foreach (var frame in _frames.Where(frame => !frame.Control.Visible).ToArray())
        {
            _frames.Remove(frame);
            if (_hiddenPreviews.Remove(frame.Id, out var previous)) previous.Dispose();
            _hiddenPreviews.Add(frame.Id, frame);
        }
        foreach (var frame in _frames)
        {
            frame.From = frame.Current;
            frame.To = Box(frame.Control);
        }
        LayoutSurface();
        _motion.Start(280, t =>
        {
            foreach (var frame in _frames) frame.Current = Mix(frame.From, frame.To, t);
            PositionRemoveButtons(); InvalidateDock();
        }, easing: Spring, interactive: true, highRefresh: true);
    }

    private static RectangleF Mix(RectangleF from, RectangleF to, double t)
    {
        var n = (float)t;
        return new(from.X + (to.X - from.X) * n, from.Y + (to.Y - from.Y) * n,
            from.Width + (to.Width - from.Width) * n, from.Height + (to.Height - from.Height) * n);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Editing || e.Button != MouseButtons.Left || _pickerBounds.Contains(e.Location) || !_dock.Contains(e.Location)) return;
        var frame = _settling && _ghost.Contains(e.Location) ? _drag :
            _frames.FirstOrDefault(card => card != _drag && card.Current.Contains(e.Location));
        if (frame is null) return;
        if (_settling && frame == _drag) frame.Current = _ghost;
        _liftMotion.Stop(); _dragPreview?.Dispose(); _dragPreview = null;
        _settling = false; _drag = null;
        _pressed = frame; _down = _pointer = e.Location;
        _grab = new(e.X - frame.Current.X, e.Y - frame.Current.Y);
        _beforeDrag = Draft; _direction = 0;
        Capture = true;
        Invalidate(_dock);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressed is null || !Capture) return;
        _pointer = e.Location;
        if (_drag is null)
        {
            if (Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) < SystemInformation.DragSize.Width) return;
            _drag = _pressed;
            _ghost = _drag.Current;
            _dragPreview?.Dispose();
            _dragPreview = new DragPreview(_drag.Surface);
        }
        MoveDrag();
        UpdateClock();
    }

    private void MoveDrag()
    {
        if (_drag is null) return;
        _ghost.Location = new(_pointer.X - _grab.X, _pointer.Y - _grab.Y);
        if (_dock.Contains(_pointer))
        {
            var order = Draft.Home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)).Select(item => item.Widget).ToArray();
            var sourceIndex = Array.IndexOf(order, _drag.Id);
            var target = _frames.Where(frame => frame != _drag && order.Contains(frame.Id)
                    && RectangleF.Inflate(frame.To, 0, 12).Contains(_pointer))
                .Select(frame => (Frame: frame, Overlap: RectangleF.Intersect(_ghost, RectangleF.Intersect(frame.To, _dock))))
                .Where(candidate => candidate.Overlap.Width > 0 && candidate.Overlap.Height >=
                    Math.Min(_ghost.Height, RectangleF.Intersect(candidate.Frame.To, _dock).Height) * .36f)
                .OrderByDescending(candidate => candidate.Overlap.Width * candidate.Overlap.Height)
                .Select(candidate => candidate.Frame).FirstOrDefault();
            if (target is not null)
            {
                var direction = Math.Sign(Array.IndexOf(order, target.Id) - sourceIndex);
                var reversed = _direction != 0 && direction != _direction;
                if (!reversed || direction * (_pointer.Y - _lastCrossing) >= 24)
                {
                    _session!.MoveWidget(_drag.Id, target.Id, after: direction > 0);
                    _lastCrossing = _pointer.Y; _direction = direction;
                    PreviewOrder();
                }
            }
        }
        PositionDragPreview();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || _pressed is null) return;
        _pointer = e.Location;
        Settle(!_dock.Contains(e.Location));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_pickerOpen && _pickerBounds.Contains(PointToClient(Cursor.Position))) GalleryMouseWheel(this, e);
        else if (Editing && !_column.Visible) _dashboard.ScrollWheel(e.Delta);
        else base.OnMouseWheel(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _pressed is not null) Settle(true);
    }

    private void Settle(bool cancel)
    {
        _pressed = null; Capture = false; _scrollCarry = 0;
        if (_drag is null) { _beforeDrag = null; Invalidate(_dock); return; }
        if (cancel && _beforeDrag is { } original) Change(original);
        _beforeDrag = null;
        _settling = true;
        var from = _ghost;
        var to = Box(_drag.Control);
        _liftMotion.Start(320, t =>
        {
            _ghost = Mix(from, to, t); PositionDragPreview();
        }, () =>
        {
            if (_drag is { } dropped && _dragPreview is { } preview)
            {
                var previous = dropped.Surface;
                dropped.Surface = preview.TakeSurface();
                previous.Dispose();
            }
            var floating = _dragPreview;
            _dragPreview = null;
            _removeReveal.Stop();
            _revealingRemove = _drag?.Id;
            _removeOpacity = 0;
            if (_drag is { } frame) frame.Current = frame.From = frame.To = to;
            _drag = null; _settling = false; UpdateClock(); LayoutSurface();
            // Present the dock frame before taking away the floating window.
            if (floating is not null)
            {
                try { Update(); }
                finally { floating.Dispose(); }
            }
            if (_revealingRemove is { } id)
                _removeReveal.Start(160, t => { _removeOpacity = t; _remove[id].Invalidate(); },
                    () => _revealingRemove = null, interactive: true);
        }, easing: Spring, interactive: true, highRefresh: true);
    }

    // Critically damped response with a normalized end point.
    private static double Spring(double t) => (1 - (1 + 8 * t) * Math.Exp(-8 * t)) / (1 - 9 * Math.Exp(-8));

    private void AddWidget(HomeWidget id)
    {
        if (!Editing || _drag is not null || Draft.Home.Any(item => item.Widget == id && item.Visible)) return;
        var last = Draft.Home.LastOrDefault(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget));
        _session!.Update(HomeWidgetRegistry.Change(Draft, id, visible: true));
        if (last is not null) _session.MoveWidget(id, last.Widget, after: true);
        PreviewOrder();
    }

    private void PaintWidgetPreview(Graphics graphics, Rectangle bounds, HomeWidgetDefinition definition, bool available, Color color)
    {
        var image = new Rectangle(bounds.Left + 8, bounds.Top + 8, bounds.Width - 16, bounds.Height - 42);
        using var shape = WindowTheme.Round(image, 8);
        using var fill = new SolidBrush(WindowTheme.Surface);
        using var border = new Pen(WindowTheme.Border);
        graphics.FillPath(fill, shape);
        if ((_frames.Find(frame => frame.Id == definition.Id) ?? _hiddenPreviews.GetValueOrDefault(definition.Id)) is { } frame)
        {
            var scale = Math.Min(image.Width / (float)frame.Surface.Width, image.Height / (float)frame.Surface.Height);
            var size = new Size((int)(frame.Surface.Width * scale), (int)(frame.Surface.Height * scale));
            var target = new Rectangle(image.X + (image.Width - size.Width) / 2, image.Y, size.Width, size.Height);
            graphics.DrawImage(frame.Surface.Image, target);
        }
        else
        {
            var rows = definition.Id switch
            {
                HomeWidget.System => new[] { "CPU and memory", "Clips storage" },
                HomeWidget.Audio => new[] { "Playback and microphone", "Mic volume" },
                _ => new[] { "CPU and GPU", "Memory and displays" }
            };
            for (var i = 0; i < rows.Length; i++)
            {
                var row = new Rectangle(image.X + 12, image.Y + 12 + i * 38, image.Width - 24, 30);
                using var inset = WindowTheme.Round(row, 6);
                graphics.DrawPath(border, inset);
                TextRenderer.DrawText(graphics, rows[i], Font, Rectangle.Inflate(row, -8, 0), WindowTheme.Secondary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
        TextRenderer.DrawText(graphics, available ? definition.Name : definition.Name + "  ·  Added",
            Font, new Rectangle(image.Left, image.Bottom, image.Width, 34), available ? WindowTheme.Text : WindowTheme.Secondary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
    private void PositionRemoveButtons()
    {
        foreach (var (id, button) in _remove)
        {
            var frame = _frames.Find(item => item.Id == id);
            var left = frame is null ? 0 : (int)frame.Current.Left;
            if (_column.Visible) left = Math.Min(left, _dock.Left);
            var top = frame is null ? 0 : Math.Max((int)frame.Current.Top + 4, _dock.Top + 3);
            var bounds = frame is null ? Rectangle.Empty : new Rectangle(Math.Max(0, left - RemoveSize - RemoveGap), top, RemoveSize, RemoveSize);
            var visible = (Editing || _exiting) && frame is not null && frame != _drag && frame.Current.Bottom > _dock.Top && frame.Current.Top < _dock.Bottom
                && bounds.Bottom <= _dock.Bottom
                && !_pickerBounds.IntersectsWith(bounds)
                && (_drag is null || !_ghost.IntersectsWith(bounds));
            if (visible) button.Bounds = bounds;
            button.Visible = visible;
        }
    }

    private void PositionDragPreview()
    {
        if (_dragPreview is { } preview && FindForm() is { } owner)
            preview.MoveAbove(owner, PointToScreen(Point.Round(_ghost.Location)));
        Invalidate(_dock);
    }

    internal void PositionAddButton(Rectangle editButton)
    {
        _editButtonBounds = editButton;
        _plus.Bounds = new Rectangle(editButton.Left - editButton.Width - 5, editButton.Top, editButton.Width, editButton.Height);
        if (Editing && !_changing) LayoutSurface();
    }

    private void LayoutSurface()
    {
        _dock = DockBox();
        const int padding = 12, gap = 8;
        var width = Math.Max(1, Math.Min(Width - 8, (int)(690 * DeviceDpi / 96f)));
        var left = Math.Clamp(_plus.Right - width, 4, Math.Max(4, Width - width - 4));
        var height = Math.Min(Height - 8, (int)(250 * DeviceDpi / 96f));
        var top = Math.Clamp(_plus.Bottom + 6, 4, Math.Max(4, Height - height - 4));
        var full = new Rectangle(left, top, width, Math.Max(1, height));
        var geometryChanged = full != _pickerFullBounds;
        _pickerFullBounds = full;

        _gallery.SetBounds(left + padding, top + 40, Math.Max(1, width - 2 * padding), Math.Max(1, height - 88));
        var cardWidth = Math.Max(1, (_gallery.Width - 2 * gap) / 3);
        var index = 0;
        foreach (var (id, add) in _available)
        {
            add.SetBounds(index++ * (cardWidth + gap), 0, cardWidth, _gallery.Height);
            if (Editing) add.Enabled = !Draft.Home.Single(item => item.Widget == id).Visible;
        }

        var actionWidth = Math.Max(1, Math.Min(84, (width - 2 * padding - gap) / 2));
        for (var i = 0; i < _actions.Count; i++)
            _actions[i].SetBounds(full.Right - padding - (2 - i) * (actionWidth + gap) + gap, full.Bottom - 38, actionWidth, 28);

        _plus.BringToFront();
        _gallery.BringToFront();
        foreach (var action in _actions) action.BringToFront();
        if (_pickerOpen && geometryChanged)
        {
            if (_frost is not null) CaptureFrost();
            if (_pickerSnapshotActive) CapturePickerContent();
        }
        RevealPicker(_pickerProgress);
    }

    private void RevealPicker(double progress)
    {
        _pickerProgress = progress;
        var full = _pickerFullBounds;
        progress = Math.Clamp(progress, 0, 1);
        var width = progress > 0 ? Math.Clamp((int)Math.Ceiling(full.Width * progress), 1, full.Width) : 0;
        var height = progress > 0 ? Math.Clamp((int)Math.Ceiling(full.Height * progress), 1, full.Height) : 0;
        var dirty = _pickerBounds;
        _pickerBounds = _pickerOpen && width > 0 && height > 0
            ? new Rectangle(full.Right - width, full.Top, width, height) : Rectangle.Empty;
        SetRevealRegion(_gallery);
        foreach (var action in _actions) SetRevealRegion(action);
        PositionRemoveButtons();
        SetPaintRegion();
        if (!dirty.IsEmpty && !_pickerBounds.Contains(dirty) && _host.IsHandleCreated)
        {
            // Commit the newly exposed strips before presenting the smaller popup.
            // Queued invalidation leaves pixels from the previous frame on sibling HWNDs.
            var overlap = Rectangle.Intersect(dirty, _pickerBounds);
            if (overlap.IsEmpty) RedrawExposed(dirty);
            else
            {
                RedrawExposed(Rectangle.FromLTRB(dirty.Left, dirty.Top, overlap.Left, dirty.Bottom));
                RedrawExposed(Rectangle.FromLTRB(overlap.Right, dirty.Top, dirty.Right, dirty.Bottom));
                RedrawExposed(Rectangle.FromLTRB(overlap.Left, dirty.Top, overlap.Right, overlap.Top));
                RedrawExposed(Rectangle.FromLTRB(overlap.Left, overlap.Bottom, overlap.Right, dirty.Bottom));
            }
        }
        if (!_pickerBounds.IsEmpty) Invalidate(_pickerBounds, true);
        InvalidateDock();
    }

    private void RedrawExposed(Rectangle area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        area.Offset(Left, Top);
        var native = new NativeRect { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom };
        RedrawWindow(_host.Handle, in native, 0, RedrawExposedChildren);
    }

    private void SetRevealRegion(Control control)
    {
        var visible = Rectangle.Intersect(control.Bounds, _pickerBounds);
        visible.Offset(-control.Left, -control.Top);
        var previous = control.Region;
        control.Region = visible == control.ClientRectangle ? null : new Region(visible.Width > 0 ? visible : Rectangle.Empty);
        previous?.Dispose();
        control.Visible = _pickerOpen && !_pickerSnapshotActive && !_pickerBounds.IsEmpty;
    }

    private void CapturePickerContent()
    {
        DisposePickerContent();
        if (!UiMotion.Enabled) { RevealPicker(_pickerProgress); return; }
        var controls = new Control[] { _gallery }.Concat(_actions).ToArray();
        try
        {
            foreach (var control in controls)
            {
                if (control.Width < 1 || control.Height < 1) throw new InvalidOperationException("Picker content has no renderable bounds.");
                var previousRegion = control.Region;
                control.Region = null;
                control.Visible = true;
                try
                {
                    var image = new Bitmap(control.Width, control.Height, PixelFormat.Format32bppPArgb);
                    control.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    _pickerContent.Add((image, control.Bounds));
                }
                finally
                {
                    control.Visible = false;
                    previousRegion?.Dispose();
                }
            }
            _pickerSnapshotActive = _pickerContent.Count == controls.Length;
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException)
        {
            DisposePickerContent();
        }
        RevealPicker(_pickerProgress);
    }

    private void DisposePickerContent()
    {
        foreach (var (image, _) in _pickerContent) image.Dispose();
        _pickerContent.Clear();
        _pickerSnapshotActive = false;
    }

    private void SetPaintRegion()
    {
        using var region = new Region();
        region.MakeEmpty();
        if (Editing && (_column.Visible || _frames.Count == 0))
            region.Union(Rectangle.FromLTRB(Math.Max(0, _dock.Left - RemoveSize - RemoveGap), _dock.Top, _dock.Right, _dock.Bottom));
        else if (Editing)
        {
            foreach (var frame in _frames)
            {
                var area = Rectangle.Union(Rectangle.Ceiling(frame.Current), Rectangle.Ceiling(frame.To));
                area.Inflate(6, 6);
                region.Union(Rectangle.Intersect(_dock, area));
            }
        }


        region.Union(_plus.Bounds);
        if (!_pickerBounds.IsEmpty) region.Union(_pickerBounds);
        foreach (var remove in _remove.Values) if (remove.Visible) region.Union(remove.Bounds);
        var previous = Region; Region = region.Clone(); previous?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) => PaintSurface(e.Graphics, e.ClipRectangle);

    private void InvalidateDock()
    {
        Invalidate(_dock);
        if (!_column.Visible)
            foreach (var button in _remove.Values)
                if (button.Visible) button.Invalidate();

    }

    private void PaintIconBackdrop(Graphics graphics, Rectangle bounds)
    {
        // Use the same card pixels beneath the icon as on the editor surface.
        var state = graphics.Save();
        graphics.TranslateTransform(-bounds.X, -bounds.Y);
        PaintSurface(graphics, bounds);
        graphics.Restore(state);
    }

    private void CaptureFrost()
    {
        _frost?.Dispose();
        _frost = null;
        if (SystemInformation.HighContrast) return;
        var full = _pickerFullBounds;
        using var scene = new Bitmap(full.Width, full.Height);
        using (var graphics = Graphics.FromImage(scene))
        {
            graphics.TranslateTransform(-full.Left, -full.Top);
            PaintSurface(graphics, full, drawPicker: false);
        }
        _frost = new Bitmap(Math.Max(1, full.Width / 12), Math.Max(1, full.Height / 12));
        using var blur = Graphics.FromImage(_frost);
        blur.InterpolationMode = InterpolationMode.HighQualityBicubic;
        blur.DrawImage(scene, new Rectangle(Point.Empty, _frost.Size));
    }

    private void PaintFrost(Graphics graphics)
    {
        if (_frost is { } frost)
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            graphics.DrawImage(frost, _pickerFullBounds);
        }
        using var tint = new SolidBrush(Color.FromArgb(_frost is null ? 255 : 209, WindowTheme.Raised));
        graphics.FillRectangle(tint, _pickerFullBounds);
    }

    private void PaintGalleryBackdrop(Graphics graphics, Rectangle bounds)
    {
        var state = graphics.Save();
        graphics.TranslateTransform(-bounds.X, -bounds.Y);
        PaintFrost(graphics);
        graphics.Restore(state);
    }

    private void PaintWidgetCardBackdrop(Graphics graphics, Rectangle bounds)
    {
        bounds.Offset(_gallery.Location);
        PaintGalleryBackdrop(graphics, bounds);
    }

    private void PaintRemoveBackdrop(Graphics graphics, Rectangle bounds)
    {
        if (_column.Visible && bounds.Right <= _dock.Left && !bounds.IntersectsWith(_pickerBounds))
            WindowTheme.ClearCanvas(graphics, WindowTheme.Background);
        else
            PaintIconBackdrop(graphics, bounds);
    }

    private void PaintSurface(Graphics g, Rectangle clip, bool drawPicker = true)
    {
        using var background = new SolidBrush(WindowTheme.Background);
        g.FillRectangle(background, clip);
        var state = g.Save();
        g.SetClip(_dock, CombineMode.Intersect);
        for (var i = 0; i < _frames.Count; i++)
        {
            var frame = _frames[i];
            if (frame == _drag || !RectangleF.Inflate(frame.Current, 6, 6).IntersectsWith(clip)) continue;
            var angle = !UiMotion.Enabled || _framesClock is null || frame == _pressed ? 0 :
                (float)(Math.Sin(_wiggleSeconds * 11 + i * 1.9) * .65 * Math.Min(1, _wiggleSeconds / .15)
                    * (_revealingRemove == frame.Id ? _removeOpacity : 1));
            DrawCard(g, frame.Surface, frame.Current, angle);
        }
        if (_drag is not null)
        {
            if (!_settling && _dock.Contains(_pointer))
            {
                var slot = RectangleF.Inflate(_drag.To, -4, -4);
                if (slot.Width > 0 && slot.Height > 0)
                {
                    using var outline = new Pen(WindowTheme.Accent, 1) { DashStyle = DashStyle.Dash };
                    using var shape = WindowTheme.Round(slot, 14); g.DrawPath(outline, shape);
                }
            }

        }
        g.Restore(state);
        if (drawPicker && _pickerBounds.IntersectsWith(clip)) DrawPicker(g);
    }

    private void DrawPicker(Graphics graphics)
    {
        var state = graphics.Save();
        var bounds = _pickerBounds;
        if (bounds.Width > 2 && bounds.Height > 2) bounds.Inflate(-1, -1);
        using var shape = WindowTheme.Round(bounds, Math.Min(10, Math.Min(bounds.Width, bounds.Height) / 2f));
        graphics.SetClip(shape, CombineMode.Intersect);
        PaintFrost(graphics);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var border = new Pen(WindowTheme.Border);
        graphics.DrawPath(border, shape);
        WindowTheme.DrawText(graphics, "Add widgets", Font,
            new Rectangle(_pickerFullBounds.Left + 12, _pickerFullBounds.Top + 11, Math.Max(1, _pickerFullBounds.Width - 24), 24),
            WindowTheme.Text, TextFormatFlags.NoPadding, transparentSurface: true);
        if (_pickerSnapshotActive && _pickerProgress > 0)
        {
            _pickerContentMatrix.Matrix33 = (float)_pickerProgress;
            _pickerContentAttributes.SetColorMatrix(_pickerContentMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            var x = (int)Math.Round(6 * (1 - _pickerProgress));
            var y = -(int)Math.Round(4 * (1 - _pickerProgress));
            foreach (var (image, contentBounds) in _pickerContent)
            {
                var destination = contentBounds;
                destination.Offset(x, y);
                graphics.DrawImage(image, destination, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, _pickerContentAttributes);
            }
        }
        graphics.Restore(state);
    }

    private sealed class DragPreview : Form
    {
        private TransitionSurface? _pixels;
        private TransitionSurface Pixels => _pixels ?? throw new ObjectDisposedException(nameof(DragPreview));
        private bool _presented;
        internal DragPreview(TransitionSurface source)
        {
            ShowInTaskbar = false; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            _pixels = new TransitionSurface(source.Width, source.Height, premultipliedAlpha: true);
            using (var graphics = Graphics.FromImage(Pixels.Image)) graphics.DrawImageUnscaled(source.Image, 0, 0);
            Pixels.MakeOpaqueAlpha();
            using var clip = WindowTheme.Round(new Rectangle(Point.Empty, Pixels.Image.Size), 14);
            Region = new Region(clip);
        }
        internal TransitionSurface TakeSurface() => Interlocked.Exchange(ref _pixels, null)
            ?? throw new ObjectDisposedException(nameof(DragPreview));
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var parameters = base.CreateParams; parameters.ExStyle |= 0x080800A0; return parameters; }
        }
        internal void MoveAbove(Form owner, Point point)
        {
            if (!_presented)
            {
                Bounds = new Rectangle(point, new Size(Pixels.Width, Pixels.Height));
                Show(owner);
                Pixels.PresentLayered(Handle, point);
                _presented = true;
            }
            else if (Location != point) Location = point;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Interlocked.Exchange(ref _pixels, null)?.Dispose();
            base.Dispose(disposing);
        }
    }

    private static void DrawCard(Graphics graphics, TransitionSurface surface, RectangleF bounds, float angle)
    {
        if (angle == 0)
        {
            graphics.DrawImage(surface.Image, Rectangle.Round(bounds));
            return;
        }
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        graphics.RotateTransform(angle);
        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.DrawImage(surface.Image, new RectangleF(-bounds.Width / 2, -bounds.Height / 2, bounds.Width, bounds.Height));
        graphics.Restore(state);
    }

    private void UpdateClock()
    {
        var active = Editing && Visible && FindForm() is { Visible: true, WindowState: not FormWindowState.Minimized }
            && (UiMotion.Enabled || _drag is not null && !_settling);
        if (active && _framesClock is null)
        {
            _clock.Restart(); _lastTick = 0;
            _framesClock = UiFrameClock.Current; _framesClock.Subscribe(Tick);
        }
        else if (!active && _framesClock is not null) { _framesClock.Unsubscribe(Tick); _framesClock = null; }
    }

    private void Tick()
    {
        var now = _clock.Elapsed.TotalSeconds;
        _wiggleSeconds = now;
        var dt = Math.Min(.05, now - _lastTick); _lastTick = now;
        if (UiMotion.Enabled && !_motion.Running) InvalidateDock();
        if (_drag is null)
        {
            return;
        }
        if (_settling || !_column.Visible || !_dock.Contains(_pointer)) return;
        const int edge = 32;
        var pressure = Math.Clamp((_pointer.Y - (_dock.Bottom - edge)) / (double)edge, 0, 1)
            - Math.Clamp((_dock.Top + edge - _pointer.Y) / (double)edge, 0, 1);
        if (pressure == 0) { _scrollCarry = 0; return; }
        _scrollCarry += 340 * pressure * dt;
        var pixels = (int)_scrollCarry;
        if (pixels == 0) return;
        _scrollCarry -= pixels;
        var before = _column.ScrollOffset;
        var next = Math.Clamp(before + pixels, 0, _column.MaximumScrollOffset);
        if (next == before) return;
        _column.ScrollTo(next);
        if (before != _column.ScrollOffset) MoveDrag();
    }

    private void ViewportChanged()
    {
        if (!Editing || _changing) return;
        foreach (var frame in _frames)
        {
            var next = Box(frame.Control);
            var shift = next.Y - frame.To.Y;
            frame.Current.Y += shift;
            frame.From.Y += shift;
            frame.To = next;
        }
        LayoutSurface();
    }

    private void HostChanged(object? sender, EventArgs e)
    {
        if (!Editing || _changing) return;
        if (_pressed is not null && _beforeDrag is { } original) Change(original);
        ResetPointer(); CaptureWidgets(); LayoutSurface();
    }

    private void HostVisibilityChanged(object? sender, EventArgs e)
    { if (!_host.Visible && Editing) Finish(true); }

    internal void RefreshVisibility()
    {
        if (Editing && FindForm() is { WindowState: FormWindowState.Minimized }) Finish(true);
        UpdateClock();
    }

    private void ResetPointer()
    {
        _dragPreview?.Dispose(); _dragPreview = null;
        _pressed = null; _drag = null; _beforeDrag = null;
        _settling = false; _scrollCarry = 0;
        Capture = false; _liftMotion.Stop();
    }

    private void ClearFrames()
    {
        _motion.Stop();
        foreach (var frame in _frames) frame.Dispose();
        _frames.Clear();
        foreach (var frame in _hiddenPreviews.Values) frame.Dispose();
        _hiddenPreviews.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _host.SizeChanged -= HostChanged; _host.VisibleChanged -= HostVisibilityChanged;
            _dashboard.ScrollPositionChanged -= ViewportChanged; _column.ViewportChanged -= ViewportChanged;
            _column.PickerContains = null;
            if (Editing) Application.RemoveMessageFilter(this);
            _framesClock?.Unsubscribe(Tick);
            _dragPreview?.Dispose();
            ClearFrames(); _motion.Dispose(); _liftMotion.Dispose(); _pickerMotion.Dispose();
            _editReveal.Dispose(); _removeReveal.Dispose(); _frost?.Dispose(); DisposePickerContent(); _pickerContentAttributes.Dispose();
        }
        base.Dispose(disposing);
    }
}
