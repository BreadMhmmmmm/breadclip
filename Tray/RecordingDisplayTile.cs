using System.Text.RegularExpressions;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

// Visual interactive monitor selector tile; the hidden ComboBox remains the settings authority.
internal sealed class RecordingDisplayTile : GlassPanel
{
    private readonly ComboBox _choices;
    private readonly GlassPanel _map = new() { Name = "RecordingDisplayMap", Dock = DockStyle.None };
    private readonly GlassLabel _caption = new()
    {
        Name = "RecordingDisplayCaption", TextAlign = ContentAlignment.MiddleCenter,
        AutoEllipsis = true, ForeColor = WindowTheme.Secondary
    };
    private readonly Font _captionFont = new(UiFonts.Family, 8.5f);
    private readonly Font _buttonFont = new(UiFonts.Family, 8.5f, FontStyle.Bold);
    private readonly List<(Display Display, RoundedButton Button, Rectangle Bounds)> _monitors = [];
    private Display[] _lastDisplays = [];

    internal RecordingDisplayTile(ComboBox choices)
    {
        _choices = choices;
        Name = "RecordingDisplayTile";
        AccessibleName = "Recording display";
        _caption.Font = _captionFont;
        _map.Paint += PaintMapWell;
        choices.Visible = false;
        Controls.AddRange([choices, _map, _caption]);
        choices.SelectedIndexChanged += (_, _) => Sync();
        choices.EnabledChanged += (_, _) => Sync();
        Sync();
    }

    internal void PaintSurface(Graphics g)
    {
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface, Parent?.Parent);
        if (_map is null || _map.Width < 8 || _map.Height < 8) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        foreach (var (_, btn, _) in _monitors)
        {
            if (btn.Width < 12) continue;
            var standW = Math.Clamp(btn.Width / 3, UiScale.Px(14, 10), UiScale.Px(24, 16));
            var stand = new RectangleF(_map.Left + btn.Left + (btn.Width - standW) / 2f, _map.Top + btn.Bottom + UiScale.Pxf(3f, 2f), standW, UiScale.Pxf(2.5f, 1.8f));
            using var standPath = WindowTheme.Round(stand, UiScale.Pxf(1.25f, 0.9f));
            using var standFill = new SolidBrush(btn.Emphasized ? WindowTheme.Accent : WindowTheme.BorderHover);
            g.FillPath(standFill, standPath);
        }
    }

    private void PaintMapWell(object? sender, PaintEventArgs e) { }

    private void ToggleDisplay(Display display)
    {
        var displays = _choices.Items.OfType<Display>().ToArray();
        var current = RecorderWindow.ScreenTargets(_choices.SelectedItem).ToList();
        var existingIndex = current.FindIndex(d => string.Equals(d.Name, display.Name, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            if (current.Count <= 1) return; // Always keep at least one monitor selected.
            current.RemoveAt(existingIndex);
        }
        else
        {
            current.Add(display);
        }

        // Preserve display order from the system list.
        var next = displays.Where(d => current.Any(c => string.Equals(c.Name, d.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (next.Length == 1)
        {
            _choices.SelectedItem = next[0];
        }
        else if (next.Length == displays.Length)
        {
            var allItem = _choices.Items.OfType<RecordingScreenChoice>().FirstOrDefault(c => c.Label == "All screens");
            if (allItem is not null) _choices.SelectedItem = allItem;
        }
        else if (next.Length > 1)
        {
            var custom = new RecordingScreenChoice($"{next.Length} screens · selected", next);
            var existingCustom = _choices.Items.OfType<RecordingScreenChoice>().FirstOrDefault(c => c.Label.EndsWith("· selected"));
            if (existingCustom is not null) _choices.Items.Remove(existingCustom);
            var insertAt = Math.Max(0, _choices.Items.Count - 1);
            _choices.Items.Insert(insertAt, custom);
            _choices.SelectedItem = custom;
        }
    }

    internal void Sync()
    {
        var displays = _choices.Items.OfType<Display>().ToArray();
        var selectedNames = RecorderWindow.ScreenTargets(_choices.SelectedItem)
            .Select(d => d.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!_lastDisplays.SequenceEqual(displays))
        {
            _lastDisplays = displays;
            foreach (var (_, btn, _) in _monitors) { _map.Controls.Remove(btn); btn.Dispose(); }
            _monitors.Clear();
            foreach (var display in displays)
            {
                var d = display;
                var number = Regex.Match(d.Name, @"\d+$").Value;
                if (string.IsNullOrEmpty(number)) number = (_monitors.Count + 1).ToString();
                var screen = Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, d.Name, StringComparison.OrdinalIgnoreCase));
                var bounds = screen?.Bounds ?? new Rectangle(0, 0, d.Width, d.Height);
                var btn = new RoundedButton(number, emphasized: selectedNames.Contains(d.Name))
                {
                    Name = "TileMonitor" + number,
                    AccessibleName = $"Select display {number}",
                    AccessibleDescription = $"{d.Width} × {d.Height}",
                    AutoSize = false, MinimumSize = Size.Empty,
                    Outlined = true, CornerRadius = 9, Font = _buttonFont,
                    Cursor = Cursors.Hand
                };
                btn.WithIcon("\uE7F4", true).IconPainter = (graphics, rect, color) =>
                {
                    var innerMin = Math.Max(8, Math.Min(rect.Width, rect.Height) - 4);
                    var iconSize = Math.Min(innerMin, Math.Clamp(Math.Min(rect.Width, rect.Height) - 8, 12, 30));
                    var center = new Rectangle(rect.Left + (rect.Width - iconSize) / 2, rect.Top + (rect.Height - iconSize) / 2, iconSize, iconSize);
                    AppIcons.Draw(graphics, "\uE7F4", center, color);
                    if (btn.Emphasized)
                    {
                        var checkSize = Math.Min(Math.Max(6, iconSize / 2), Math.Clamp(iconSize / 2, 10, 15));
                        AppIcons.Draw(graphics, "\uE73E", new Rectangle(rect.Right - checkSize - 3, rect.Bottom - checkSize - 3, checkSize, checkSize), color);
                    }
                };
                btn.MinimumSize = Size.Empty;
                btn.Click += (_, _) =>
                {
                    if (!_choices.Enabled) return;
                    ToggleDisplay(d);
                };
                _monitors.Add((d, btn, bounds));
                _map.Controls.Add(btn);
            }
            LayoutMonitors();
        }

        foreach (var (display, btn, _) in _monitors)
        {
            var active = selectedNames.Contains(display.Name);
            btn.Emphasized = active;
            btn.Enabled = _choices.Enabled;
            btn.Cursor = _choices.Enabled ? Cursors.Hand : Cursors.Default;
            btn.Invalidate();
        }

        var selected = RecorderWindow.ScreenTargets(_choices.SelectedItem);
        _caption.Text = selected.Length switch
        {
            0 => "No display",
            1 => $"{(string.IsNullOrWhiteSpace(selected[0].FriendlyName) ? selected[0].Name.Replace(@"\\.\", "") : selected[0].FriendlyName)} · {selected[0].Width}×{selected[0].Height}",
            _ => $"{selected.Length} screens selected"
        };
        Invalidate();
    }

    private void LayoutMonitors()
    {
        if (_monitors.Count == 0 || _map.Width < 8 || _map.Height < 8) return;
        var union = _monitors.Select(m => m.Bounds).Aggregate(Rectangle.Empty, (a, b) => a.IsEmpty ? b : Rectangle.Union(a, b));
        if (union.Width <= 0 || union.Height <= 0) return;

        var pad = UiScale.Px(8, 5);
        var standReserve = UiScale.Px(8, 5);
        var availW = Math.Max(1, _map.Width - pad * 2);
        var availH = Math.Max(1, _map.Height - pad * 2 - standReserve);
        var scale = Math.Min(availW / (double)union.Width, availH / (double)union.Height);
        var btnInset = UiScale.Px(2, 1);
        var btnRadius = (int)Math.Round(UiScale.Radius(9));
        var btnFont = UiScale.Font(8.5f, FontStyle.Bold, minPt: 6.75f);

        var rects = new RectangleF[_monitors.Count];
        for (var i = 0; i < _monitors.Count; i++)
        {
            var r = _monitors[i].Bounds;
            var x = (r.X - union.X) * (float)scale + btnInset;
            var y = (r.Y - union.Y) * (float)scale + btnInset;
            var w = Math.Max(12f, r.Width * (float)scale - btnInset * 2);
            var h = Math.Max(12f, r.Height * (float)scale - btnInset * 2);
            rects[i] = new RectangleF(x, y, w, h);
        }

        var minX = rects.Min(r => r.Left);
        var minY = rects.Min(r => r.Top);
        var maxR = rects.Max(r => r.Right);
        var maxB = rects.Max(r => r.Bottom);
        var actualW = Math.Max(1f, maxR - minX);
        var actualH = Math.Max(1f, maxB - minY);
        var fit = Math.Min(1f, Math.Min(availW / actualW, availH / actualH));

        var finalW = actualW * fit;
        var finalH = actualH * fit;
        var ox = (_map.Width - finalW) / 2f;
        var oy = (_map.Height - standReserve - finalH) / 2f;
        var mapRightBound = Math.Max(2, _map.Width - 1);
        var mapBottomBound = Math.Max(2, _map.Height - standReserve - 1);

        for (var i = 0; i < _monitors.Count; i++)
        {
            var btn = _monitors[i].Button;
            var r = rects[i];
            btn.MinimumSize = Size.Empty;
            btn.CornerRadius = btnRadius;
            btn.Font = btnFont;
            var x = Math.Clamp((int)Math.Round(ox + (r.X - minX) * fit), 1, Math.Max(1, mapRightBound - 12));
            var y = Math.Clamp((int)Math.Round(oy + (r.Y - minY) * fit), 1, Math.Max(1, mapBottomBound - 12));
            var w = Math.Clamp((int)Math.Round(r.Width * fit), 12, Math.Max(12, mapRightBound - x));
            var h = Math.Clamp((int)Math.Round(r.Height * fit), 12, Math.Max(12, mapBottomBound - y));
            btn.SetBounds(x, y, w, h);
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_map is null) return;
        _choices.SetBounds(0, 0, 1, 1);
        _caption.Font = UiScale.Font(8.5f, minPt: 6.75f);
        var captionHeight = UiScale.Px(22, 16);
        var gap = UiScale.Px(6, 4);
        var mapHeight = Math.Max(UiScale.Px(48, 34), Height - captionHeight - gap - UiScale.Px(10, 6));
        var top = Math.Max(UiScale.Px(4, 2), (Height - (mapHeight + gap + captionHeight)) / 2);
        var sidePad = UiScale.Px(4, 2);
        _map.SetBounds(sidePad, top, Math.Max(1, Width - sidePad * 2), mapHeight);
        _caption.SetBounds(sidePad, _map.Bottom + gap, Math.Max(1, Width - sidePad * 2), captionHeight);
        LayoutMonitors();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _captionFont.Dispose(); _buttonFont.Dispose(); }
        base.Dispose(disposing);
    }
}
