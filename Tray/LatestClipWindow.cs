using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Independent playback and a single debounced watcher. No polling of thumbnails,
// no recording session, and no dependency on the main window staying visible.
internal sealed class LatestClipView : UserControl
{
    private readonly ClipPreview _preview = new() { Dock = DockStyle.Fill, FramingEnabled = false };
    private readonly EditorPreviewFrame _previewHost = new() { Dock = DockStyle.Fill };
    private VideoFullscreen? _fullscreen;
    private readonly GlassLabel _status = new() { Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(4, 4, 4, 0), AutoEllipsis = true, Text = "Waiting for a saved clip…", TextAlign = ContentAlignment.MiddleLeft };
    private readonly RoundedButton _open = new("Edit clip") { Enabled = false, AutoSize=false, MinimumSize=Size.Empty, Width=82, Height=28, RaisedSurface=true, CornerRadius=9, HoverGrow=true };
    private readonly Font _heading = new(UiFonts.Family, 11.5f, FontStyle.Bold);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DeckSurface { get; set; }
    private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 450 };
    
    private readonly Action<string, Exception> _log;
    private readonly CancellationTokenSource _closed = new();
    private FileSystemWatcher? _watcher;
    private string _directory = "", _key = "";
    private SavedClip? _latest;
    private bool _loading, _again;
    private int _mutations;
    private bool _disposed;
    internal event Action<SavedClip>? EditRequested;
    internal string? LatestPath => _latest?.Path;
    internal string? PreviewPath => _preview.LoadedPath;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    internal LatestClipView(string directory, Action<string, Exception> log)
    {
        _log = log; Name = "LatestClipView"; Dock=DockStyle.Fill;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _preview.ConfigureCompactControls();

        AutoScaleMode = AutoScaleMode.Inherit;
        var header = new GlassPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(2, 0, 2, 6) };
        var title = new GlassLabel { Text = "Latest clip", Font = _heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        var refresh = new RoundedButton("Refresh latest clip") { AutoSize = false, MinimumSize = Size.Empty, Size = new(30, 28), CornerRadius = 9, Borderless = true, HoverGrow = true, Dock = DockStyle.Right }.WithIcon("\uE72C", true);
        var gap = new GlassPanel { Dock = DockStyle.Right, Width = 6 };
        _open.Dock = DockStyle.Right;
        header.Controls.AddRange([title, _open, gap, refresh]);
        _previewHost.Controls.Add(_preview); Controls.Add(_previewHost); Controls.Add(_status); Controls.Add(header);
        _preview.FullscreenRequested += () =>
        {
            if (_fullscreen is not null) { _fullscreen.Close(); return; }
            if (_preview.LoadedPath is null) return;
            var fullscreen = _fullscreen = new VideoFullscreen(_preview, _previewHost) { TopMost = FindForm()?.TopMost??false };
            _ = fullscreen.Handle; SetWindowDisplayAffinity(fullscreen.Handle, 0x11);
            fullscreen.FormClosed += (_, _) => _fullscreen = null; fullscreen.Show(FindForm());
        };
        _preview.SetEditVolume(1);
        _open.Click += (_, _) => { if (_latest is not null) { _preview.Pause(); EditRequested?.Invoke(_latest); } };
        refresh.Click += (_, _) => QueueRefresh(); _refresh.Tick += async (_, _) => { _refresh.Stop(); await RefreshLatestAsync(); };
        _preview.PlaybackFailed += error => { if (IsDisposed || _closed.IsCancellationRequested) return; _log("latest_clip_playback_failed", error); _status.Text = "Preview unavailable. Refresh to retry, or open the clip in the editor."; _key = ""; };
        WindowTheme.Apply(this); _ = Handle; SetDirectory(directory);
        VisibleChanged += (_, _) => {if(Visible)QueueRefresh();else _preview.Pause();};
    }
    internal ClipPreview Preview => _preview;
    internal void PaintDeckSurface(Graphics graphics)
    {
        if (!DeckSurface) return;
        using var bg = new SolidBrush(Parent?.BackColor ?? WindowTheme.Background);
        graphics.FillRectangle(bg, ClientRectangle);
        var r = new RectangleF(1f, 1f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
        using var shape = WindowTheme.Round(r, 18);
        if (SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(WindowTheme.Border);
            graphics.FillPath(fill, shape);
            graphics.DrawPath(edge, shape);
        }
        else RecordingControlSurface.PaintDeck(graphics, shape, r);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (DeckSurface) PaintDeckSurface(e.Graphics);
        else base.OnPaintBackground(e);
    }
    internal void Stop()
    { _closed.Cancel(); _refresh.Stop(); _watcher?.Dispose(); _watcher=null; _fullscreen?.Close(); _preview.Release(); }
    internal void SetDirectory(string directory)
    {
        _watcher?.Dispose(); _watcher = null; _directory = Path.GetFullPath(directory); _key = ""; _latest = null; _preview.Release();
        try
        {
            _watcher = new FileSystemWatcher(_directory, "*.mp4") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size, SynchronizingObject = this };
            _watcher.Created += (_, _) => QueueRefresh(); _watcher.Changed += (_, _) => QueueRefresh();
            _watcher.Deleted += (_, _) => QueueRefresh(); _watcher.Renamed += (_, _) => QueueRefresh();
            _watcher.Error += (_, args) => { if (IsDisposed || _closed.IsCancellationRequested) return; _log("latest_clip_watcher_failed", args.GetException()); _status.Text = "Live updates interrupted. Use Refresh to check the latest clip."; };
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) { _log("latest_clip_watch_failed", error); _status.Text = "Folder unavailable. Use Refresh after reconnecting it."; }
        QueueRefresh();
    }
    private void QueueRefresh() { if (IsDisposed || _closed.IsCancellationRequested) return; if (_mutations > 0) { _again = true; return; } _refresh.Stop(); _refresh.Start(); }
    internal IDisposable? PauseFiles(IEnumerable<string> paths)
    {
        if (_latest is null || !paths.Contains(_latest.Path, StringComparer.OrdinalIgnoreCase)) return null;
        _mutations++; _refresh.Stop(); _preview.Release(); _key = ""; _open.Enabled = false;
        return new FilePause(() => { if (_mutations > 0) _mutations--; if (!IsDisposed && _mutations == 0) QueueRefresh(); });
    }
    private sealed class FilePause(Action release) : IDisposable
    { private Action? _release = release; public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(); }
    internal async Task RefreshLatestAsync()
    {
        if (_closed.IsCancellationRequested || IsDisposed) return;
        if (_mutations > 0) { _again = true; return; }
        if (_loading) { _again = true; return; }
        _loading = true; var directory = _directory; var token = _closed.Token;
        try
        {
            var latest = await Task.Run(() => new ClipLibrary(directory).Read().FirstOrDefault(clip => clip.Bytes > 0 && clip.Name.StartsWith("Replay-", StringComparison.OrdinalIgnoreCase)), token);
            if (token.IsCancellationRequested || IsDisposed || directory != _directory || _mutations > 0) return;
            var key = latest is null ? "empty" : $"{latest.Path}|{latest.Bytes}|{latest.SavedAt.Ticks}";
            if (_key == key) return;
            _latest = latest; _key = key; _open.Enabled = latest is not null;
            if (latest is null) { _preview.Release(); _status.Text = "Waiting for your next saved clip…"; return; }
            _status.Text = $"{DashboardView.SizeLabel(latest.Bytes)} · {latest.SavedAt:g}";
            await _preview.OpenAsync(latest.Path, autoPlay: false).WaitAsync(TimeSpan.FromSeconds(15), token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!IsDisposed && !token.IsCancellationRequested && directory == _directory)
            { _key = ""; _status.Text = "Could not preview the latest clip. Use Refresh to retry."; _log("latest_clip_refresh_failed", error); }
        }
        finally { _loading = false; if (_again && !IsDisposed) { _again = false; QueueRefresh(); } }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!_disposed)
        { _disposed=true;Stop();_refresh.Dispose();_closed.Dispose(); }
        base.Dispose(disposing);
    }
}

// Window-only behaviour stays here. Both pop-outs share the same watcher/player control.
internal sealed class LatestClipWindow : Form
{
    private readonly LatestClipView _view;
    private readonly Icon _brand=AppBrand.CreateWindowIcon();
    [DllImport("user32.dll",SetLastError=true)] private static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    internal event Action<SavedClip>? EditRequested;
    internal string? LatestPath=>_view.LatestPath;
    internal string? PreviewPath=>_view.PreviewPath;
    internal ClipPreview Preview=>_view.Preview;
    internal bool CaptureExcluded{get;private set;}
    internal LatestClipWindow(string directory,Action<string,Exception> log)
    {
        Name="LatestClipWindow";Text="Bread Clip — latest clip";Icon=_brand;
        ClientSize=new(680,480);MinimumSize=new(520,380);StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;TopMost=true;
        _view=new(directory,log);_view.EditRequested+=clip=>EditRequested?.Invoke(clip);Controls.Add(_view);
        Resize+=(_,_)=>{if(WindowState==FormWindowState.Minimized)_view.Preview.Pause();};
        FormClosing+=(_,_)=>_view.Stop();WindowTheme.Apply(this);
    }
    internal void SetDirectory(string directory)=>_view.SetDirectory(directory);
    internal Task RefreshLatestAsync()=>_view.RefreshLatestAsync();
    internal IDisposable? PauseFiles(IEnumerable<string> paths)=>_view.PauseFiles(paths);
    protected override void OnHandleCreated(EventArgs args)
    {base.OnHandleCreated(args);WindowTheme.DarkTitleBar(this);CaptureExcluded=SetWindowDisplayAffinity(Handle,0x11);if(!CaptureExcluded)Text="Bread Clip — latest clip (visible in recordings)";}
    protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing)_brand.Dispose();}
}
