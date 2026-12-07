using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// A small desktop that shows the choices together: the app in its theme with the
// chosen Home layout, the pet, and the recording indicator, which can be dragged here
// or moved with the arrow keys.
internal sealed class IndicatorPlacement : Control
{
    private AppearancePreferences _value = new();
    private AppearancePreferences _committed = new();
    private DesktopCompanionPreferences _pet = new();
    private bool _dragging, _petInFocus;
    private PointF _grabOffset;
    private Bitmap? _scene;
    private object? _sceneKey;
    private readonly System.Windows.Forms.Timer _pose = new() { Interval = 33 };
    private long _poseStart;
    private int _poseKind; // 0 still, 1 run, 2 kick
    private Bitmap[]? _runFrames;
    private string? _runKey;
    internal event Action<AppearancePreferences>? Preview, Commit;
    internal event Action? Cancel;
    internal bool Posing => _pose.Enabled;
    internal IndicatorPlacement()
    {
        Name = "IndicatorPlacement"; AccessibleName = "Preview. Recording indicator position; drag or use arrow keys"; AccessibleRole = AccessibleRole.Slider;
        TabStop = true; DoubleBuffered = true; Cursor = Cursors.SizeAll; SetStyle(ControlStyles.ResizeRedraw, true);
        _pose.Tick += (_, _) => { if (Elapsed >= (_poseKind == 1 ? 1800 : 1150)) StopPose(); else Invalidate(PetArea); };
    }
    internal void Set(AppearancePreferences value) { if (_dragging) return; _committed = _value = value; Describe(); Invalidate(); }
    internal void SetPet(DesktopCompanionPreferences pet) { if (pet.Pet != _pet.Pet) StopPose(); _pet = pet; Invalidate(); }
    // A pet that is turned off still shows while it is being chosen.
    internal void FocusPet(bool focus) { if (_petInFocus == focus) return; _petInFocus = focus; if (!focus) StopPose(); Invalidate(); }
    internal void PlayPose(bool kick) { _poseKind = kick ? 2 : 1; _poseStart = Environment.TickCount64; _pose.Start(); Invalidate(); }
    private long Elapsed => Environment.TickCount64 - _poseStart;
    private void StopPose() { _pose.Stop(); _poseKind = 0; Invalidate(); }
    private Rectangle DisplayArea => new(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
    private float MarkerScale => Math.Clamp(DisplayArea.Width / 560f, .5f, 1.3f) * _value.IndicatorScale / 100f;
    private SizeF MarkerSize => new(110 * MarkerScale, 28 * MarkerScale);
    private Rectangle PetArea { get { var area = DisplayArea; var side = area.Height / 2; return new(area.Right - side * 3 / 2, area.Bottom - side, side * 3 / 2, side); } }
    private RectangleF DragBounds
    {
        get
        {
            using var shape = IndicatorGeometry.Shape(new(PointF.Empty, MarkerSize), _value.IndicatorShape, _value.IndicatorVisual);
            using var transform = PreviewTransform(shape); shape.Transform(transform); return shape.GetBounds();
        }
    }
    private Matrix PreviewTransform(GraphicsPath shape)
    {
        var transform = IndicatorGeometry.AlignedTransform(shape, DisplayArea.Size, _value.IndicatorRotation, _value.IndicatorX, _value.IndicatorY, cropTopEdge: true);
        transform.Translate(DisplayArea.Left, DisplayArea.Top, MatrixOrder.Append); return transform;
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 24 || Height < 24) return;
        var g = e.Graphics; var area = DisplayArea; DrawScene(g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var frame = WindowTheme.Round(area, UiScale.Radius(12)); var state = g.Save(); g.SetClip(frame, CombineMode.Intersect);
        if (_pet.Enabled || _petInFocus) DrawPet(g, area);
        var marker = new Rectangle(0, 0, 110, 28);
        using var shape = IndicatorGeometry.Shape(new(PointF.Empty, MarkerSize), _value.IndicatorShape, _value.IndicatorVisual);
        using var transform = PreviewTransform(shape); g.MultiplyTransform(transform); g.ScaleTransform(MarkerScale, MarkerScale);
        if (_value.IndicatorVisible) IndicatorPreview.Draw(g, marker, _value);
        else
        {
            using var outline = IndicatorGeometry.Shape(marker, _value.IndicatorShape, _value.IndicatorVisual);
            using var dashes = new Pen(Color.FromArgb(190, Color.White), 1.2f) { DashStyle = DashStyle.Dash }; g.DrawPath(dashes, outline);
        }
        g.Restore(state);
        using var edge = new Pen(Focused ? WindowTheme.Accent : WindowTheme.BorderHover, Focused ? 2 : 1); g.DrawPath(edge, frame);
    }
    // Everything that only changes with the theme, size or Home layout.
    private void DrawScene(Graphics g)
    {
        var home = string.Join(",", _value.Home.Select(item => item.ToString()));
        object key = (Size, (WindowTheme.Background, WindowTheme.Shell, WindowTheme.Surface, WindowTheme.Accent, WindowTheme.Text, WindowTheme.Border), UiFonts.StyleFamily, home);
        if (_scene is null || !key.Equals(_sceneKey))
        {
            _scene?.Dispose(); _scene = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb); _scene.SetResolution(DeviceDpi, DeviceDpi); _sceneKey = key;
            using var painter = Graphics.FromImage(_scene); PaintScene(painter);
        }
        g.DrawImageUnscaled(_scene, Point.Empty);
    }
    private void PaintScene(Graphics g)
    {
        g.Clear(WindowTheme.Background); g.SmoothingMode = SmoothingMode.AntiAlias; var area = DisplayArea;
        using var frame = WindowTheme.Round(area, UiScale.Radius(12)); using var sky = new LinearGradientBrush(area, Color.FromArgb(62, 63, 104), Color.FromArgb(150, 103, 143), 90f);
        g.FillPath(sky, frame);
        var app = RectangleF.FromLTRB(area.Left + area.Width * .1f, area.Top + area.Height * .17f, area.Right - area.Width * .1f, area.Bottom - area.Height * .12f);
        var radius = Math.Clamp(area.Width / 60f, 4, 10);
        using (var shadow = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) { using var under = WindowTheme.Round(new RectangleF(app.X - 2, app.Y + 3, app.Width + 4, app.Height + 3), radius + 2); g.FillPath(shadow, under); }
        using var window = WindowTheme.Round(app, radius); using var canvas = new SolidBrush(WindowTheme.Background); g.FillPath(canvas, window);
        var state = g.Save(); g.SetClip(window, CombineMode.Intersect);
        var bar = app.Width * .07f; using (var shell = new SolidBrush(WindowTheme.Shell)) g.FillRectangle(shell, app.X, app.Y, bar, app.Height);
        var dot = bar * .34f;
        for (var i = 0; i < 4; i++)
        {
            using var ink = new SolidBrush(i == 0 ? WindowTheme.Accent : WindowTheme.Muted);
            using var mark = WindowTheme.Round(new RectangleF(app.X + (bar - dot) / 2, app.Y + bar * (.5f + i * .8f), dot, dot), dot / 4); g.FillPath(ink, mark);
        }
        var pad = app.Width * .025f; var heading = Math.Max(12, app.Height * .13f); var left = app.X + bar + pad;
        using (var font = new Font(UiFonts.Family, Math.Max(7, heading * .5f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var ink = new SolidBrush(WindowTheme.Text))
        using (var format = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center })
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString("Home", font, ink, new RectangleF(left - 2, app.Y + pad / 2, app.Width * .5f, heading), format);
        }
        var body = RectangleF.FromLTRB(left, app.Y + heading + pad / 2, app.Right - pad, app.Bottom - pad);
        const int width = 1440; var plan = HomeLayoutPlan.Build(_value.Home, width, 750); var tall = (float)Math.Max(1, plan.Height);
        using var surface = new SolidBrush(WindowTheme.Surface); using var border = new Pen(WindowTheme.Border);
        using var accent = new SolidBrush(WindowTheme.Accent); using var line = new SolidBrush(WindowTheme.Muted); using var well = new SolidBrush(WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Muted, .2));
        foreach (var (widget, card) in plan.Cards)
        {
            var box = new RectangleF(body.X + card.X * body.Width / width, body.Y + card.Y * body.Height / tall, card.Width * body.Width / width, card.Height * body.Height / tall);
            if (box.Width < 6 || box.Height < 4) continue;
            using var shape = WindowTheme.Round(box, Math.Min(radius * .7f, box.Height / 3)); g.FillPath(surface, shape); g.DrawPath(border, shape);
            var inset = Math.Min(box.Width, box.Height) * .1f; var stroke = Math.Max(2, body.Height * .018f);
            g.FillRectangle(widget == HomeWidget.Clips ? accent : line, box.X + inset, box.Y + inset, box.Width * .3f, stroke);
            if (widget != HomeWidget.Clips) continue;
            var columns = box.Width > box.Height * 1.8f ? 4 : 2; var space = inset * .5f; var cell = (box.Width - inset * 2 - space * (columns - 1)) / columns; var high = Math.Max(3, cell * .58f);
            for (var y = box.Y + inset * 2 + stroke; y + high <= box.Bottom - inset * .5f; y += high + space)
                for (var i = 0; i < columns; i++) g.FillRectangle(well, box.X + inset + i * (cell + space), y, cell, high);
        }
        g.Restore(state);
    }
    private void DrawPet(Graphics g, Rectangle area)
    {
        var side = area.Height * _pet.Size switch { 0 => .17f, 2 => .265f, _ => .208f }; var centre = area.Right - area.Height * .24f; var ground = area.Bottom - area.Height * .035f;
        if (_poseKind == 1 && RunFrames() is { Length: > 0 } frames)
        {
            var image = frames[(int)(Elapsed / 80 % frames.Length)]; var width = side * 1.15f; var height = width * image.Height / Math.Max(1, image.Width); var mode = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.DrawImage(image, new RectangleF(centre - width / 2, ground - height, width, height)); g.InterpolationMode = mode; return;
        }
        float tilt = 0, lift = 0;
        if (_poseKind == 1) { var phase = Elapsed / 1800f * MathF.PI * 10; lift = Math.Abs(MathF.Sin(phase)) * side * .1f; tilt = MathF.Cos(phase) * 7; }
        else if (_poseKind == 2)
        {
            var t = Math.Clamp(Elapsed / 1150f, 0, 1); var strike = t < .25f ? MathF.Sin(t / .25f * MathF.PI) : 0; tilt = strike * 10; lift = strike * side * .05f;
            // The pet stands at the right edge, so the ball goes across the screen.
            if (t > .14f)
            {
                var ball = (t - .14f) / .86f;
                PetSpritesheetBuilder.DrawPixelSoccerBall(g, centre - side * .4f - ball * area.Height * .28f, ground - side * .12f - MathF.Sin(ball * MathF.PI) * side * .5f, side * .12f, -ball * 520, ball > .72f ? (int)(255 * (1 - (ball - .72f) / .28f)) : 255);
            }
        }
        var state = g.Save(); g.TranslateTransform(centre, ground - side * .45f - lift); g.RotateTransform(tilt); var size = (int)side;
        AppBrand.DrawQualityBread(g, new Rectangle(-size / 2, (int)(-side * .55f), size, size), InstantReplay.Poc.Encoding.RecordingQuality.Qhd, DesktopPetCatalog.MascotPreviewName(_pet.Pet, _value)); g.Restore(state);
    }
    private Bitmap[]? RunFrames()
    {
        var pet = DesktopPetCatalog.Resolve(_pet.Pet, _value); if (_runKey == pet.Id) return _runFrames;
        ClearFrames(); _runKey = pet.Id;
        try
        {
            if (AppBrand.GetThemePetSprite(pet.Id) is { } sprite) return _runFrames = PetSpritesheetBuilder.BuildRow(sprite, pet, row: 1, length: 8);
            var assembly = typeof(IndicatorPlacement).Assembly;
            using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(name => name.EndsWith(".codex-pet-spritesheet-source.png", StringComparison.Ordinal)))!;
            using var sheet = new Bitmap(stream); var frames = new Bitmap[8];
            for (var i = 0; i < 8; i++) { frames[i] = sheet.Clone(new Rectangle(i * 192, 208, 192, 208), System.Drawing.Imaging.PixelFormat.Format32bppPArgb); DesktopPetCatalog.RemapSprite(frames[i], pet); }
            return _runFrames = frames;
        }
        // Without the sheet the pet hops instead.
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or System.Runtime.InteropServices.ExternalException) { return null; }
    }
    private void ClearFrames() { foreach (var frame in _runFrames ?? []) frame?.Dispose(); _runFrames = null; _runKey = null; }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) { StopPose(); ClearFrames(); _scene?.Dispose(); _scene = null; } base.OnVisibleChanged(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) { _pose.Dispose(); ClearFrames(); _scene?.Dispose(); _scene = null; } base.Dispose(disposing); }
    private void Describe() => AccessibleDescription = $"{_value.IndicatorX:P0} across, {_value.IndicatorY:P0} down. {(_value.IndicatorVisible ? "Visible" : "Invisible; preview remains available")}.";
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Focus(); var marker = DragBounds; _grabOffset = marker.Contains(e.Location) ? new(e.X - marker.Left, e.Y - marker.Top) : new(marker.Width / 2, marker.Height / 2); Capture = _dragging = true; MoveTo(e.Location); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_dragging) MoveTo(e.Location); }
    private void MoveTo(Point point)
    {
        var area = DisplayArea; var marker = DragBounds;
        _value = _value with { IndicatorX = Math.Clamp((point.X - area.X - _grabOffset.X) / Math.Max(1, area.Width - marker.Width), 0, 1),
            IndicatorY = Math.Clamp((point.Y - area.Y - _grabOffset.Y) / Math.Max(1, area.Height - marker.Height), 0, 1) };
        Invalidate(); Preview?.Invoke(_value);
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (!_dragging) return; _dragging = false; Capture = false; _committed = _value; Commit?.Invoke(_value); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (_dragging && !Capture) { _dragging = false; _value = _committed; Invalidate(); Cancel?.Invoke(); } }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); var delta = e.Shift ? .05 : .01;
        if (e.KeyCode == Keys.Escape && _dragging) { Capture = false; e.Handled = true; return; }
        if (e.KeyCode is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down)) return;
        _value = _value with { IndicatorX = Math.Clamp(_value.IndicatorX + (e.KeyCode == Keys.Left ? -delta : e.KeyCode == Keys.Right ? delta : 0), 0, 1),
            IndicatorY = Math.Clamp(_value.IndicatorY + (e.KeyCode == Keys.Up ? -delta : e.KeyCode == Keys.Down ? delta : 0), 0, 1) };
        _committed = _value; e.Handled = true; Invalidate(); Commit?.Invoke(_value);
    }
}

internal static class HomeWidgetDrag
{
    internal const string DragFormat = "BreadClip.HomeWidget";
    internal static HomeWidget? ReadDrag(IDataObject? data)
    {
        try { return data?.GetDataPresent(DragFormat, false) == true && data.GetData(DragFormat, false) is string { Length: <= 32 } name && Enum.TryParse<HomeWidget>(name, out var widget) && Enum.IsDefined(widget) && widget!=HomeWidget.Latest ? widget : null; }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or NotSupportedException or System.Runtime.Serialization.SerializationException or ArgumentException) { return null; }
    }
}
