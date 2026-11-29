using System.Collections.Specialized;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class AudioExportDialog : Form
{
    private sealed record Source(int? Stream, string Name) { public override string ToString() => Name; }
    private sealed record Quality(int Bitrate, string Name) { public override string ToString() => Name; }
    private readonly ComboBox _source = new ModernComboBox { Dock = DockStyle.Fill, AccessibleName = "Audio source" };
    private readonly ComboBox _quality = new ModernComboBox { Dock = DockStyle.Fill, AccessibleName = "Voice compression quality" };
    private readonly Button _export = new RoundedButton("Export voice", true).WithIcon("\uE74E");
    private readonly Button _copy = new RoundedButton("Copy file") { Enabled = false }.WithIcon("\uE8C8");
    private readonly Button _close = new RoundedButton("Close");
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(480, 0) };
    private readonly ExportProgressBar _progress = new() { Dock = DockStyle.Fill };
    private readonly CancellationTokenSource _cancel = new();
    private Task _operation = Task.CompletedTask;
    private bool _closing;
    private bool _running;
    private AudioExportResult? _result;

    internal AudioExportDialog(TrayApplicationContext context, string path, VideoEdit edit, IReadOnlyList<ClipAudioTrack> tracks)
    {
        Text = "Export voice"; ClientSize = new Size(550, 440); MinimumSize = new Size(550, 480);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
        _source.Items.AddRange(tracks.Select(track => new Source(track.Stream, track.Name)).ToArray());
        _source.Items.Add(new Source(null, "Final mix"));
        _source.SelectedIndex = Math.Max(0, tracks.ToList().FindIndex(track => track.Name == "Microphone"));
        _quality.Items.AddRange([new Quality(96000, "Small · 96 kb/s AAC"), new Quality(128000, "Balanced · 128 kb/s AAC"), new Quality(192000, "High · 192 kb/s AAC")]);
        _quality.SelectedIndex = 1;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 2, RowCount = 7 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 48, 48, 48, 38, 56, 32, 56 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(new Label { Text = "Voice only", AutoSize = true, Font = new Font(UiFonts.Family,10,FontStyle.Bold) }, 0, 0); layout.SetColumnSpan(layout.GetControlFromPosition(0, 0)!, 2);
        layout.Controls.Add(new Label { Text = "Source", AutoSize = true, Margin = new Padding(3, 12, 3, 0) }, 0, 1); layout.Controls.Add(_source, 1, 1);
        layout.Controls.Add(new Label { Text = "Compression", AutoSize = true, Margin = new Padding(3, 12, 3, 0) }, 0, 2); layout.Controls.Add(_quality, 1, 2);
        var estimate = new Label { AutoSize = true }; layout.Controls.Add(estimate, 0, 3); layout.SetColumnSpan(estimate, 2);
        void Estimate() => estimate.Text = $"{(edit.End - edit.Start):m\\:ss} · approximately {(edit.End - edit.Start).TotalSeconds * ((Quality)_quality.SelectedItem!).Bitrate / 8 / 1_000_000:F2} MB";
        Estimate(); _quality.SelectedIndexChanged += (_, _) => Estimate();
        _status.Text = "M4A audio only. Uses the current trim and volume. Original kept.";
        layout.Controls.Add(_status, 0, 4); layout.SetColumnSpan(_status, 2);
        layout.Controls.Add(_progress, 0, 5); layout.SetColumnSpan(_progress, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        actions.Controls.AddRange([_export, _copy, _close]); layout.Controls.Add(actions, 0, 6); layout.SetColumnSpan(actions, 2);
        Controls.Add(layout); WindowTheme.Apply(this); CancelButton = _close;
        _export.Click += (_, _) => { if (_operation.IsCompleted) _operation = RunAsync(); };
        _close.Click += (_, _) => { if (_operation.IsCompleted) Close(); else _cancel.Cancel(); };
        _copy.Click += (_, _) =>
        {
            try
            {
                if (_result is null || !File.Exists(_result.Path) || (File.GetAttributes(_result.Path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Export the voice file again.");
                var file = WindowsStorage.ResolveFile(_result.Path);
                if (_result.Bytes <= 0 || new FileInfo(file).Length != _result.Bytes) throw new IOException("The voice file changed. Export it again.");
                Clipboard.SetFileDropList(new StringCollection { file }); _status.Text = "File copied. Paste into your chosen chat.";
            }
            catch (Exception error) { _status.Text = error.Message; }
        };
        async Task RunAsync()
        {
            _running = true; _export.Enabled = _copy.Enabled = _source.Enabled = _quality.Enabled = false; _close.Text = "Cancel";
            _result = null;
            try
            {
                var destination = Path.Combine(context.ClipsDirectory, $"Voice-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.m4a");
                var progress = new Progress<int>(value => { if (!IsDisposed && _running) { _progress.Value = value; _status.Text = $"Exporting voice · {value}%"; } });
                _result = await context.ExportAudioAsync(path, destination, edit, ((Source)_source.SelectedItem!).Stream, ((Quality)_quality.SelectedItem!).Bitrate, progress, _cancel.Token);
                _status.Text = $"Saved {_result.Bytes / 1_000_000.0:F2} MB in your clips folder."; _copy.Enabled = true;
            }
            catch (OperationCanceledException) { _status.Text = "Export cancelled. Original kept."; }
            catch (Exception error) { context.ReportUiError("voice_export_failed", error); _status.Text = error.Message; }
            finally { _running = false; _export.Enabled = _source.Enabled = _quality.Enabled = !_cancel.IsCancellationRequested; _close.Text = "Close"; if (_closing) Close(); }
        }
    }
    internal async Task CancelAndWaitAsync() { _cancel.Cancel(); await _operation; if (!IsDisposed) Close(); }
    protected override void OnFormClosing(FormClosingEventArgs args)
    { if (_running) { args.Cancel = true; _closing = true; _cancel.Cancel(); } base.OnFormClosing(args); }
    protected override void OnHandleCreated(EventArgs args) { base.OnHandleCreated(args); WindowTheme.DarkTitleBar(this); }
    protected override void Dispose(bool disposing) { if (disposing) _cancel.Dispose(); base.Dispose(disposing); }
}
