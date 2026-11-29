using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class HighlightReelDialog : Form
{
    private sealed record Entry(string Path, TimeSpan Start, TimeSpan End)
    { public override string ToString() => $"{System.IO.Path.GetFileNameWithoutExtension(Path)}  ·  {Start.TotalSeconds:0.0}–{End.TotalSeconds:0.0}s"; }
    private readonly TrayApplicationContext _context;
    private readonly Icon _brandIcon = AppBrand.CreateWindowIcon();
    private readonly ListBox _parts = new ClipToolList() { Dock = DockStyle.Fill, IntegralHeight = false, Name = "ReelClips", AccessibleName = "Ordered reel clips" };
    private readonly NumericUpDown _start = new ModernNumberBox { DecimalPlaces = 2, Increment = .1m, Maximum = 86400, Width = 90, AccessibleName = "Reel section start seconds" },
        _end = new ModernNumberBox { DecimalPlaces = 2, Increment = .1m, Maximum = 86400, Width = 90, AccessibleName = "Reel section end seconds" };
    private readonly RoundedButton _create = new("Create reel", true), _close = new("Close");
    private readonly FlowLayoutPanel _tools = new GlassFlow { AutoSize = false, WrapContents = true, Dock = DockStyle.Fill };
    private readonly Label _status = new GlassLabel { Text = "Reading selected clips…", Dock = DockStyle.Fill };
    private readonly ExportProgressBar _progress = new() { Dock = DockStyle.Fill };
    private readonly CancellationTokenSource _cancel = new();
    private Task _operation = Task.CompletedTask;
    private bool _busy = true, _closing;
    internal string? ResultPath { get; private set; }
    internal HighlightReelDialog(TrayApplicationContext context, IReadOnlyList<SavedClip> clips)
    {
        _context = context; Icon = _brandIcon; Text = "Create highlight reel"; Name = "HighlightReelDialog";
        StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi; ShowInTaskbar = false;
        ClientSize = new(690, 510); MinimumSize = new(620, 500);
        var layout = new GlassLayout { Dock = DockStyle.Fill, Padding = new(24), ColumnCount = 1, RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 58, 0, 100, 18, 46, 48 }) layout.RowStyles.Add(new(height == 0 ? SizeType.Percent : SizeType.Absolute, height == 0 ? 100 : height));
        layout.Controls.Add(new GlassLabel { Text = "Order your best moments\n720p · 30 FPS · mixed audio · originals kept", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(_parts, 0, 1);
        RoundedButton up = new("Move up"), down = new RoundedButton("Move down"), remove = new RoundedButton("Remove"), trim = new RoundedButton("Set range");
        _tools.Controls.AddRange([up, down, remove, new GlassLabel { Text = "In / Out (s)", AutoSize = true }, _start, _end, trim]);
        layout.Controls.Add(_tools, 0, 2); layout.Controls.Add(_progress, 0, 3); layout.Controls.Add(_status, 0, 4);
        var actions = new GlassFlow { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft }; actions.Controls.AddRange([_close, _create]); layout.Controls.Add(actions, 0, 5);
        Controls.Add(layout); WindowTheme.Apply(this); _parts.BackColor = WindowTheme.Input; _parts.ForeColor = WindowTheme.Text;
        AcceptButton = _create; CancelButton = _close; _create.Enabled = _tools.Enabled = false;
        void Move(int delta)
        { var at = _parts.SelectedIndex; var next = at + delta; if (at < 0 || next < 0 || next >= _parts.Items.Count) return; var item = _parts.Items[at]; _parts.Items.RemoveAt(at); _parts.Items.Insert(next, item); _parts.SelectedIndex = next; }
        up.Click += (_, _) => Move(-1); down.Click += (_, _) => Move(1);
        remove.Click += (_, _) => { if (_parts.SelectedIndex >= 0) _parts.Items.RemoveAt(_parts.SelectedIndex); _create.Enabled = _parts.Items.Count >= 2; };
        _parts.SelectedIndexChanged += (_, _) => { if (_parts.SelectedItem is Entry p) { _start.Value = (decimal)p.Start.TotalSeconds; _end.Value = (decimal)p.End.TotalSeconds; } };
        trim.Click += (_, _) =>
        {
            if (_parts.SelectedItem is not Entry p) return;
            if (_end.Value - _start.Value < .1m) { _status.Text = "Choose at least 0.1 seconds between In and Out."; return; }
            var at = _parts.SelectedIndex; _parts.Items[at] = p with { Start = TimeSpan.FromSeconds((double)_start.Value), End = TimeSpan.FromSeconds((double)_end.Value) }; _parts.SelectedIndex = at;
            _status.Text = "Range set. Source boundaries are checked before export.";
        };
        _create.Click += (_, _) => { if (!_busy) _operation = CreateAsync(); };
        _close.Click += (_, _) => { if (_busy) { _closing = true; _cancel.Cancel(); _status.Text = "Cancelling…"; } else Close(); };
        Shown += (_, _) => _operation = LoadAsync(clips);
    }
    private async Task LoadAsync(IReadOnlyList<SavedClip> clips)
    {
        try
        {
            var entries = await Task.Run(() => clips.Select(c => { _cancel.Token.ThrowIfCancellationRequested(); return new Entry(c.Path, TimeSpan.Zero, HighlightReel.Duration(c.Path)); }).ToArray(), _cancel.Token);
            _parts.Items.AddRange(entries); if (entries.Length > 0) _parts.SelectedIndex = 0;
            _status.Text = "Use Move up/down to order clips. Optionally set each clip’s In/Out range.";
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { _status.Text = error.Message; }
        finally { _busy = false; _tools.Enabled = true; _create.Enabled = _parts.Items.Count >= 2; if (_closing) Close(); }
    }
    private async Task CreateAsync()
    {
        if (_parts.Items.Count < 2) return; _busy = true; _tools.Enabled = _parts.Enabled = _create.Enabled = false; _close.Text = "Cancel";
        try
        {
            var parts = _parts.Items.Cast<Entry>().Select(p => new ReelPart(p.Path, p.Start, p.End)).ToArray();
            var active = true;
            try
            {
                var progress = new Progress<int>(p => { if (!IsDisposed && active) { _progress.Value = p; _status.Text = $"Creating reel · {p}%"; } });
                var result = await _context.CreateReelAsync(parts, progress, _cancel.Token); ResultPath = result.Path;
                _status.Text = $"Reel saved · {result.Bytes / 1_000_000d:0.0} MB. Open it in Clips to edit or share.";
            }
            finally { active = false; }
        }
        catch (OperationCanceledException) { _status.Text = "Cancelled. Originals kept."; }
        catch (Exception error) { _context.ReportUiError("highlight_reel_failed", error); _status.Text = error.Message; }
        finally { _busy = false; _tools.Enabled = _parts.Enabled = true; _create.Enabled = !_cancel.IsCancellationRequested; _close.Text = "Done"; if (_closing) Close(); }
    }
    internal async Task CancelAndWaitAsync() { _cancel.Cancel(); await _operation; if (!IsDisposed) Close(); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (_busy) { _closing = true; _cancel.Cancel(); e.Cancel = true; } base.OnFormClosing(e); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
    protected override void Dispose(bool disposing) { if (disposing) { _cancel.Dispose(); _brandIcon.Dispose(); } base.Dispose(disposing); }
}
