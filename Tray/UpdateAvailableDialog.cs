using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using Imaging = System.Windows.Media.Imaging;

namespace InstantReplay.Tray;

internal sealed class UpdateAvailableDialog : Form
{
    private readonly UiMotion _entrance = new();
    private readonly Font _heading = new(UiFonts.Family, 18.5f, FontStyle.Bold);
    private readonly Font _metaFont = new(UiFonts.Family, 9.5f, FontStyle.Bold);
    private readonly Font _notesFont = new(UiFonts.Family, 10f);

    internal UpdateAvailableDialog(AppRelease release)
    {
        Name = "UpdateAvailableDialog";
        Text = "New update available";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(540, 488);
        Padding = new(24);
        BackColor = WindowTheme.Surface;
        DoubleBuffered = true;
        Opacity = UiMotion.Enabled ? 0 : 1;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        foreach (var height in new[] { 42, 34, 0, 32, 50 })
            layout.RowStyles.Add(new(height == 0 ? SizeType.Percent : SizeType.Absolute, height == 0 ? 100 : height));

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 36));
        header.Controls.Add(new GlassLabel { Text = "New update available", Font = _heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var close = new RoundedButton("Close update details") { Name = "CloseUpdatePopup", DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, MinimumSize = Size.Empty, Borderless = true, Margin = Padding.Empty }.WithIcon("\uE711", true);
        close.MinimumSize = Size.Empty;
        header.Controls.Add(close, 1, 0);
        layout.Controls.Add(header, 0, 0);

        var channelTag = release.Prerelease ? "Preview" : "Stable";
        var dateTag = release.PublishedAt is { } dt ? $" · {dt.LocalDateTime:dd MMM yyyy}" : "";
        layout.Controls.Add(new GlassLabel
        {
            Text = $"Bread Clip {release.Version.Major}.{release.Version.Minor}.{release.Version.Build} · {channelTag} · {release.Bytes / 1_000_000.0:F0} MB{dateTag}",
            Font = _metaFont,
            ForeColor = WindowTheme.AccentSelected,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 1);

        var notesHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 6, 0, 6), BackColor = WindowTheme.Input };
        var notes = new RichTextBox
        {
            Name = "UpdateReleaseNotes",
            Text = PlainNotes(release.Notes),
            ReadOnly = true,
            DetectUrls = false,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = _notesFont,
            BackColor = WindowTheme.Input,
            ForeColor = WindowTheme.Text,
            AccessibleName = "Features and bug fixes in this update"
        };
        notesHost.Controls.Add(notes);
        layout.Controls.Add(notesHost, 0, 2);

        layout.Controls.Add(new GlassLabel
        {
            Text = "Downloads in the background. You choose when to restart; saved clips and settings stay intact.",
            ForeColor = WindowTheme.Secondary,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 3);

        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0, 6, 0, 0) };
        actions.ColumnStyles.Add(new(SizeType.Percent, 38));
        actions.ColumnStyles.Add(new(SizeType.Percent, 62));
        var later = new RoundedButton("Later") { DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, AutoSize = false, MinimumSize = Size.Empty, Margin = new Padding(0, 0, 10, 0) };
        var update = new RoundedButton("Download & update", true) { Name = "UpdateFromPopup", DialogResult = DialogResult.Yes, Dock = DockStyle.Fill, AutoSize = false, MinimumSize = Size.Empty, RaisedSurface = true }.WithIcon("\uE896");
        actions.Controls.Add(later, 0, 0);
        actions.Controls.Add(update, 1, 0);
        layout.Controls.Add(actions, 0, 4);

        Controls.Add(layout);
        WindowTheme.Apply(this);
        notesHost.BackColor = WindowTheme.Input;
        notes.BackColor = WindowTheme.Input;
        notes.ForeColor = WindowTheme.Text;
        CancelButton = close;
        AcceptButton = update;
        ActiveControl = close;

        Shown += (_, _) =>
        {
            if (Owner is { } owner)
            {
                Size = new(Math.Min(Width, Math.Max(260, owner.Width - 32)), Math.Min(Height, Math.Max(240, owner.Height - 32)));
                Location = new(owner.Left + (owner.Width - Width) / 2, owner.Top + (owner.Height - Height) / 2);
            }
            var top = Top;
            if (UiMotion.Enabled)
            {
                Opacity = 0;
                _entrance.Start(MotionTokens.DisclosureMs, t => { if (IsDisposed) return; Opacity = t; Top = top + (int)Math.Round(8 * (1 - t)); },
                    () => { if (!IsDisposed) { Opacity = 1; Top = top; } }, interactive: true);
            }
        };
    }

    internal static string PlainNotes(string notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return "This update includes the latest Bread Clip improvements. Release notes were not provided.";
        // Release text is display-only: no HTML, navigation, images or executable markup.
        notes = Regex.Replace(notes, @"!\[[^\]]*\]\([^)]*\)", "");
        notes = Regex.Replace(notes, @"\[([^\]]+)\]\([^)]*\)", "$1");
        notes = Regex.Replace(notes, @"(?m)^\s*#{1,6}\s+", "");
        notes = Regex.Replace(notes, @"(?m)^\s*[-*]\s+", "• ");
        notes = notes.Replace("**", "").Replace("__", "").Replace("`", "");
        return notes.Trim();
    }

    internal static DialogResult ShowOver(Form owner, AppRelease release)
    {
        using var backdrop = new UpdateBackdrop(owner);
        backdrop.Show(owner);
        backdrop.Update();
        using var dialog = new UpdateAvailableDialog(release) { TopMost = owner.TopMost };
        return dialog.ShowDialog(backdrop);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 24 || Height < 24) return;
        using var shape = WindowTheme.Round(ClientRectangle, 16);
        var previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
        using var shape = WindowTheme.Round(rect, 15);
        using var edge = new Pen(WindowTheme.BorderHover, 1.2f);
        e.Graphics.DrawPath(edge, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _entrance.Dispose(); _heading.Dispose(); _metaFont.Dispose(); _notesFont.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class UpdateHistoryDialog : Form
{
    private readonly Font _heading = new(UiFonts.Family, 17f, FontStyle.Bold);
    private readonly Font _notesFont = new(UiFonts.Family, 9.75f);

    internal UpdateHistoryDialog(IReadOnlyList<AppRelease> history)
    {
        Name = "UpdateHistoryDialog";
        Text = "Release history";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(560, 480);
        Padding = new(24);
        BackColor = WindowTheme.Surface;
        DoubleBuffered = true;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.RowStyles.Add(new(SizeType.Absolute, 42));
        layout.RowStyles.Add(new(SizeType.Percent, 100));

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 36));
        header.Controls.Add(new GlassLabel { Text = "Release history", Font = _heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var close = new RoundedButton("Close") { DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, MinimumSize = Size.Empty, Borderless = true, Margin = Padding.Empty }.WithIcon("\uE711", true);
        header.Controls.Add(close, 1, 0);
        layout.Controls.Add(header, 0, 0);

        var text = history.Count == 0
            ? "No releases loaded yet. Click 'Check for updates' to fetch the latest release history from GitHub."
            : string.Join("\r\n\r\n────────────────────────────\r\n\r\n", history.Select(r =>
                $"Bread Clip {r.Version.Major}.{r.Version.Minor}.{r.Version.Build} ({(r.Prerelease ? "Preview" : "Stable")})" +
                (r.PublishedAt is { } dt ? $" · {dt.LocalDateTime:dd MMM yyyy}" : "") +
                $" · {r.Bytes / 1_000_000.0:F0} MB\r\n\r\n{UpdateAvailableDialog.PlainNotes(r.Notes)}"));

        var box = new RichTextBox
        {
            Text = text,
            ReadOnly = true,
            DetectUrls = false,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = _notesFont,
            BackColor = WindowTheme.Input,
            ForeColor = WindowTheme.Text
        };
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 8, 0, 0), BackColor = WindowTheme.Input };
        host.Controls.Add(box);
        layout.Controls.Add(host, 0, 1);

        Controls.Add(layout);
        WindowTheme.Apply(this);
        host.BackColor = WindowTheme.Input;
        box.BackColor = WindowTheme.Input;
        box.ForeColor = WindowTheme.Text;
        CancelButton = close;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 24 || Height < 24) return;
        using var shape = WindowTheme.Round(ClientRectangle, 16);
        var previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3)), 15);
        using var edge = new Pen(WindowTheme.BorderHover, 1.2f);
        e.Graphics.DrawPath(edge, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _heading.Dispose(); _notesFont.Dispose(); }
        base.Dispose(disposing);
    }
}

// An owned, app-sized snapshot keeps native video blurred too, without blurring
// the rest of the desktop or changing recording/rendering state underneath.
internal sealed class UpdateBackdrop : Form
{
    private readonly Form _owner;
    private readonly Bitmap _blurred;
    internal UpdateBackdrop(Form owner)
    {
        _owner = owner; Name = "UpdateAppBackdrop"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; TopMost = owner.TopMost; BackColor = WindowTheme.Background; DoubleBuffered = true;
        using var capture = TransitionSurface.CaptureVisible(owner) ?? UiTransition.Snapshot(owner) ?? throw new IOException("Could not capture the app background.");
        _blurred = Blur(capture.Image); Bounds = owner.RectangleToScreen(owner.ClientRectangle);
        owner.LocationChanged += FollowOwner; owner.SizeChanged += FollowOwner;
    }
    private void FollowOwner(object? sender, EventArgs e) { if (!IsDisposed) Bounds = _owner.RectangleToScreen(_owner.ClientRectangle); }
    internal static Bitmap Blur(Bitmap input, double radius = 5)
    {
        var width = Math.Max(1, input.Width / 3); var height = Math.Max(1, input.Height / 3);
        using var small = new Bitmap(width, height); using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(input, new Rectangle(0, 0, width, height)); }
        var visual = new System.Windows.Controls.Image { Source = UiTransition.Raster(small), Width = width, Height = height, Effect = new Media.Effects.BlurEffect { Radius = radius, RenderingBias = Media.Effects.RenderingBias.Performance } };
        visual.Measure(new Wpf.Size(width, height)); visual.Arrange(new Wpf.Rect(0, 0, width, height)); visual.UpdateLayout();
        var frame = new Imaging.RenderTargetBitmap(width, height, 96, 96, Media.PixelFormats.Pbgra32); frame.Render(visual);
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb); var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { frame.CopyPixels(Wpf.Int32Rect.Empty, data.Scan0, data.Stride * height, data.Stride); } finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear; e.Graphics.DrawImage(_blurred, ClientRectangle); using var dim = new SolidBrush(Color.FromArgb(65, Color.Black)); e.Graphics.FillRectangle(dim, ClientRectangle); }
    protected override void Dispose(bool disposing) { if (disposing) { _owner.LocationChanged -= FollowOwner; _owner.SizeChanged -= FollowOwner; _blurred.Dispose(); } base.Dispose(disposing); }
}
