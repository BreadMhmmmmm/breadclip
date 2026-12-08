using System.Drawing.Drawing2D;



using System.Drawing.Imaging;



using System.Runtime.InteropServices;



using System.Diagnostics;



using InstantReplay.Poc.Diagnostics;







namespace InstantReplay.Tray;







internal sealed record StorageSnapshot(long ClipBytes, long FreeBytes, long TotalBytes, int Files, string? Error = null)



{



    // Space available to the library: its existing files plus what it could add.



    internal double ClipShare => ClipBytes / Math.Max(1.0, (double)ClipBytes + FreeBytes);



}







internal sealed partial class DashboardView : SmoothPanel



{





    // Strip WS_EX_COMPOSITED inherited from SmoothPanel so scrolling Saved Clips
    // does not force Windows to synchronously re-composite the entire Home dashboard every frame.
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle &= ~0x02000000; return p; }
    }

    private readonly DashboardTile _clips = new("Recent clips", "\uE8A5", DashboardTile.Kind.Clips) { Name = "DashboardClips" };



    private readonly DashboardTile _cpu = new("Breadclip stats", "\uE9D9", DashboardTile.Kind.Health) { Name = "DashboardPerformance", CompactHealth = true };



    private readonly DashboardUtilityBand _utility = new() { Name = "DashboardUtilityBand" };

    private readonly RoundedButton _markSeen=new("Mark all as seen"){Name="MarkAllClipsSeen",HoverGrow=true,AutoSize=false,MinimumSize=Size.Empty,Borderless=true,AccessibleDescription="Mark every saved clip as seen."};
    private readonly RoundedButton _showAll=new("Show all"){Name="ShowAllSavedClips",HoverGrow=true,AutoSize=false,MinimumSize=Size.Empty,Borderless=true,AccessibleDescription="Show all saved clips."};
    internal event Action? MarkAllSeenRequested;
    internal void RefreshSeenState(IEnumerable<SavedClip> clips)
    {
        _savedClips.Invalidate();
    }
    private readonly RoundedButton _performancePopout=new RoundedButton("Pop out live stats"){Name="PopOutPerformance",HoverGrow=true,Borderless=true,AutoSize=false,MinimumSize=Size.Empty}.WithIcon("\uE8A0",true);
    private readonly SystemSpecsCard _specs = new();
    private readonly DashboardWidgetColumn _widgetColumn = new() { Visible = false };



    private readonly RoundedButton _storage = new("Storage details") { Name = "DashboardStorage", HoverGrow = true, AutoSize = false, MinimumSize = Size.Empty, Outlined = true };
    private readonly RoundedButton _changeFolder = new RoundedButton("Change clip location")
        { Name = "DashboardChangeClipsFolder", HoverGrow = true, AutoSize = false, MinimumSize = Size.Empty, Borderless = true }.WithIcon("\uE8B7", true);



    private readonly AudioDevicesCard _devices;



    private readonly ClipGallery _savedClips;



    private readonly ClipHoverPreview _hoverPreview;



    private readonly GlassPanel _grid = new() { Dock = DockStyle.None, Margin = Padding.Empty };




















    private IReadOnlyList<SavedClip> _recentClips = [];



    private int _savedClipCount;



    private bool _stopping, _layingOut;

    private Task? _systemSpecsJob;





    internal event Func<string?, Task<bool>>? InputApplyRequested;
    internal event Func<bool, Task<bool>>? MicrophoneApplyRequested;
    internal event Func<int, bool>? MicrophoneGainApplyRequested;



    internal event Action? ClipsRequested;



    internal event Action? PerformanceRequested;



    








    internal void UpdateDetectedGame(string title,string executable) { if(_stopping)return;_cpu.SetDetectedGame(title,executable);_cpu.Invalidate(); }



    internal event Action? StorageRequested;
    internal event Action? ChangeClipsFolderRequested;







    internal event Action<SavedClip>? RecentRequested;
    internal event Action<SavedClip, Point>? ClipMenuRequested;
    internal event Action<SavedClip>? SelectionRequested;



    internal Rectangle? OpeningBounds { get; private set; }



    internal Control? OpeningSource { get; private set; }



    private void RequestRecent(SavedClip clip, Rectangle? bounds, Control source)



    {



        OpeningBounds = bounds; OpeningSource = source;



        try { RecentRequested?.Invoke(clip); }



        finally { OpeningBounds = null; OpeningSource = null; }



    }



    internal Bitmap? CopyPoster(SavedClip clip) => _savedClips.CopyPoster(clip);
    internal ClipGallery SavedClipsGallery => _savedClips;
    internal SystemSpecs CurrentSpecifications => _cpu.Specifications;





    internal void AnimateSeen(IEnumerable<SavedClip> clips)=>_savedClips.AnimateSeen(clips);
    internal void SetUnreadLookup(Func<SavedClip,bool> lookup){_savedClips.IsUnread=lookup;_savedClips.Invalidate();}

    internal Rectangle MetricsBounds => _cpu.Bounds;





    internal int ActionColumnWidth(int width,int scrollInset)



    {



        if(width+scrollInset<1100)return 164;



        var cards=HomeLayoutPlan.Build(_appearance.Home,width,ClientSize.Height).Cards.Values.ToArray();



        var firstRow=cards.Select(card=>card.Top).DefaultIfEmpty().Min();



        var right=cards.Where(card=>card.Top==firstRow&&card.Left>0).OrderByDescending(card=>card.Right).FirstOrDefault();



        return right.Width>0?right.Width:164;



    }







    internal DashboardView(Action<string, Exception> log, ClipHoverPreview hoverPreview, ClipThumbnailCache thumbnailCache)



    {



        _devices = new AudioDevicesCard(log) { Compact = true };
        _homeWidgetControls.Add(HomeWidget.Clips, _clips); _homeWidgetControls.Add(HomeWidget.System, _cpu);
        _homeWidgetControls.Add(HomeWidget.Audio, _devices); _homeWidgetControls.Add(HomeWidget.Specs, _specs);



        _hoverPreview = hoverPreview;



        _savedClips = new ClipGallery(log, hoverPreview, thumbnailCache, compact: true) { Name = "DashboardSavedClips", Dock = DockStyle.None };



        _clips.Controls.Add(_savedClips);_clips.Controls.Add(_markSeen);_clips.Controls.Add(_showAll);
        _showAll.Click+=(_,_)=>ClipsRequested?.Invoke();
        // Home Saved Clips shows 2 static rows; the header already has "Show all".
        _markSeen.WithIcon("\uE73E");_markSeen.IconPainter=RecorderWindow.PaintSeenTick;_markSeen.MinimumSize=Size.Empty;_markSeen.Click+=(_,_)=>MarkAllSeenRequested?.Invoke();



        _savedClips.ClipOpened += clip => RequestRecent(clip, _savedClips.VisibleClipBounds(clip), _savedClips);
        _savedClips.ClipMenuRequested += (clip, point) => ClipMenuRequested?.Invoke(clip, point);
        _savedClips.SelectionRequested += clip => SelectionRequested?.Invoke(clip);



        _devices.InputApplyRequested += id => InputApplyRequested?.Invoke(id) ?? Task.FromResult(false);
        _devices.MicrophoneApplyRequested += included => MicrophoneApplyRequested?.Invoke(included) ?? Task.FromResult(false);
        _devices.MicrophoneGainApplyRequested += percent => MicrophoneGainApplyRequested?.Invoke(percent) ?? false;



        Dock = DockStyle.Fill; Name = "Dashboard";



        _grid.Controls.AddRange([_clips, _utility, _widgetColumn]);



        _storage.Borderless=true;_storage.WithIcon("\uE946",true);_storage.MinimumSize=Size.Empty;



        _utility.Controls.AddRange([_devices, _cpu, _storage]);



        Controls.Add(_grid);







        _storage.BringToFront();

        _storage.SurfaceOwner = _cpu; _storage.Borderless=true; _storage.Outlined=false;



        _clips.TabStop=false;_clips.Cursor=Cursors.Default;_clips.AccessibleRole=AccessibleRole.Grouping; _cpu.TabStop=false;_cpu.Cursor=Cursors.Default;_cpu.AccessibleRole=AccessibleRole.Grouping;_cpu.Controls.Add(_performancePopout);_performancePopout.MinimumSize=Size.Empty;_performancePopout.SurfaceOwner=_cpu;_performancePopout.Click+=(_,_)=>PerformanceRequested?.Invoke();



        _performancePopout.AccessibleDescription = "Open live stats in a picture-in-picture window.";
        



        _storage.Click += (_, _) => StorageRequested?.Invoke();
        _cpu.Controls.Add(_changeFolder);
        _changeFolder.MinimumSize = Size.Empty;
        _changeFolder.SurfaceOwner = _cpu;
        _changeFolder.IconPainter = (graphics, bounds, color) =>
        {
            AppIcons.Draw(graphics, "\uE8B7", Rectangle.Inflate(bounds, -3, -3), color);
            // Icons8 "change" style: two opposing curved arrows in the lower-right corner.
            var scale = DeviceDpi / 96f;
            var s = 11f * scale;
            var cx = bounds.Right - s * .54f;
            var cy = bounds.Bottom - s * .50f;
            var r = s * .42f;
            var state = graphics.Save();
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var halo = new SolidBrush(WindowTheme.Blend(WindowTheme.Surface, WindowTheme.HoverSurface, _changeFolder.HoverAmount * .6)))
                graphics.FillEllipse(halo, cx - r - 1.6f * scale, cy - r - 1.6f * scale, (r + 1.6f * scale) * 2, (r + 1.6f * scale) * 2);
            using var pen = new Pen(color, Math.Max(1.25f, 1.35f * scale)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            var arcRect = new RectangleF(cx - r, cy - r, r * 2, r * 2);
            // Upper clockwise arc (-150° to -25°) with arrowhead at right
            graphics.DrawArc(pen, arcRect, -150, 125);
            var a1 = -25.0 * Math.PI / 180.0;
            var tip1 = new PointF(cx + (float)Math.Cos(a1) * r, cy + (float)Math.Sin(a1) * r);
            var h = 2.6f * scale;
            graphics.DrawLine(pen, tip1, new PointF(tip1.X - h * .95f, tip1.Y - h * .25f));
            graphics.DrawLine(pen, tip1, new PointF(tip1.X + h * .15f, tip1.Y - h * .95f));
            // Lower clockwise arc (30° to 155°) with arrowhead at left
            graphics.DrawArc(pen, arcRect, 30, 125);
            var a2 = 155.0 * Math.PI / 180.0;
            var tip2 = new PointF(cx + (float)Math.Cos(a2) * r, cy + (float)Math.Sin(a2) * r);
            graphics.DrawLine(pen, tip2, new PointF(tip2.X + h * .95f, tip2.Y + h * .25f));
            graphics.DrawLine(pen, tip2, new PointF(tip2.X - h * .15f, tip2.Y + h * .95f));
            graphics.Restore(state);
        };
        _changeFolder.Click += (_, _) => ChangeClipsFolderRequested?.Invoke();
        _changeFolder.AccessibleDescription = "Change clips folder";











        BuildCustomisation();



    }



    private void LayoutRecentActions()

    {

        var inset = StudioHome ? 0 : UiScale.Px(20, 14);



        var actionWidth = UiScale.Px(132, 98);
        _clips.Font = _markSeen.Font = _showAll.Font = UiScale.Font(10f, minPt: 7.5f); _markSeen.CanvasColor = _showAll.CanvasColor = _clips.FlatSurface ? WindowTheme.Background : WindowTheme.Surface;
        _showAll.Text = "Show all";
        _showAll.Borderless = true;
        _showAll.RaisedSurface = false;
        _showAll.Cursor = Cursors.Hand;
        var footerHeight = UiScale.Px(30, 22);
        var clipsTop = UiScale.Px(StudioHome ? 64 : 60, 46);
        var markW = UiScale.Px(188, 144);
        _savedClips.SetBounds(inset,clipsTop,Math.Max(1,_clips.Width-inset*2),Math.Max(1,_clips.Height-clipsTop-footerHeight));



        _savedClips.SetClips(_recentClips);
        var (previewLeft, previewRight) = _savedClips.PreviewRowEdges;
        _clips.HeadingInset = inset + previewLeft;
        var right = Math.Min(_clips.Width, inset + previewRight);
        _markSeen.Cursor = Cursors.Hand;
        _markSeen.SetBounds(Math.Max(inset, right - markW), UiScale.Px(36, 26), Math.Min(markW, Math.Max(1, right - inset)), UiScale.Px(30, 22));
        _showAll.SetBounds(Math.Max(inset, right - actionWidth), Math.Max(clipsTop, _clips.Height - footerHeight + 1), Math.Min(actionWidth, Math.Max(1, right - inset)), UiScale.Px(28, 20));
        _showAll.BringToFront();



        var d=_cpu.SummaryDensity;int P(int value)=>(int)Math.Round(value*d);
        var btnW = Math.Max(24, P(30));
        var btnH = Math.Max(24, P(28));
        var btnY = P(18);
        var gap = Math.Max(6, P(12));
        var rightEdge = _cpu.Width - P(10);
        _performancePopout.SetBounds(rightEdge - btnW, btnY, btnW, btnH);
        _storage.SetBounds(_performancePopout.Left - gap - btnW, btnY, btnW, btnH);
        _changeFolder.SetBounds(_storage.Left - gap - btnW, btnY, btnW, btnH);
        _changeFolder.BringToFront();







        LayoutCustomActions();



    }

    internal void CollectHomeClipsRegions(Control shell, List<ResizeRegion> regions)
    {
        if (!_clips.Visible || !_clips.IsHandleCreated || !shell.IsHandleCreated || _clips.Width < 2 || _clips.Height < 2) return;
        Rectangle MapControl(Control c) => shell.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        Rectangle MapRect(Control owner, Rectangle r) => shell.RectangleToClient(owner.RectangleToScreen(r));
        var surface = _clips.FlatSurface ? WindowTheme.Background : WindowTheme.Surface;
        regions.Add(new ResizeRegion(
            "home-clips-card",
            MapControl(_clips),
            _clips.FlatSurface ? 0 : 14,
            surface,
            RegionContentMode.Stretch,
            ZOrder: 0,
            DrawBorder: !_clips.FlatSurface));

        var headingLeft = Math.Max(0, _clips.HeadingInset);
        var headingRight = _markSeen.Visible ? Math.Max(headingLeft + 40, _markSeen.Left - 8) : Math.Max(headingLeft + 40, _clips.Width - 16);
        var headingRect = new Rectangle(headingLeft, 0, Math.Min(260, headingRight - headingLeft), UiScale.Px(60, 44));
        if (headingRect.Width > 8 && headingRect.Height > 8)
            regions.Add(new ResizeRegion("home-clips-heading", MapRect(_clips, headingRect), 0, surface, RegionContentMode.TopLeft, ZOrder: 2));

        if (_markSeen.Visible && _markSeen.Width > 2 && _markSeen.Height > 2)
            regions.Add(new ResizeRegion("home-clips-markseen", MapControl(_markSeen), 7, surface, RegionContentMode.Centered, ZOrder: 2));
        if (_showAll.Visible && _showAll.Width > 2 && _showAll.Height > 2)
            regions.Add(new ResizeRegion("home-clips-showall", MapControl(_showAll), 7, surface, RegionContentMode.Centered, ZOrder: 2));

        _savedClips.CollectVisibleCardRegions(shell, "home-clip", surface, regions);
    }

    internal Rectangle[] SidebarActionStrips(Control shell, int sidebarWidth)
    {
        if (!_clips.Visible) return [];
        var right = _widgetColumn.Visible
            ? shell.PointToClient(_widgetColumn.PointToScreen(Point.Empty)).X
            : shell.Width;
        var strips = new List<Rectangle>();
        Rectangle InShell(Control control) => shell.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        var tile = InShell(_clips);
        var mark = InShell(_markSeen);
        var show = InShell(_showAll);
        var headingLeft = tile.Left + _clips.HeadingInset;
        var headingWidth = Math.Min(mark.Left - headingLeft - 1, Math.Max(
            TextRenderer.MeasureText(_clips.ClipSummaryText, _clips.Font).Width + 8,
            UiScale.Px(170, 130)));
        var headerBottom = Math.Max(mark.Bottom, tile.Top + UiScale.Px(64, 48));
        if (headingLeft <= sidebarWidth || headingWidth <= 0 || mark.Right >= right ||
            show.Left <= sidebarWidth || show.Right >= right || show.Height <= 0) return [];

        AddBand(tile.Top, headerBottom, sidebarWidth, headingLeft, headingLeft + headingWidth, mark.Left, mark.Right, right);
        AddBand(show.Top, show.Bottom, sidebarWidth, show.Left, show.Right, right);
        return strips.ToArray();

        void AddBand(int top, int bottom, params int[] edges)
        {
            for (var i = 1; i < edges.Length; i++)
                strips.Add(Rectangle.FromLTRB(edges[i - 1], top, edges[i], bottom));
        }
    }

    protected override void OnLayout(LayoutEventArgs args)



    {



        if(_grid is null||_devices is null||_layingOut)return;



        LayoutCustomHome(args);



    }



    protected override void OnResize(EventArgs args) { base.OnResize(args); }



    internal Task RefreshAudioDevicesAsync()=>_devices.Visible?_devices.RefreshDevicesAsync():Task.CompletedTask;



    internal void ConfigureMicrophoneMeter(Func<float> level,Func<bool> active)=>_devices.ConfigureMicrophoneMeter(level,active);

    internal void UpdateAudioState(bool enabled,string? input,bool microphoneEnabled,string status)=>_devices.UpdateState(enabled,input,microphoneEnabled,status);
    internal void UpdateMicrophoneGain(double gain) => _devices.UpdateMicrophoneGain(gain);



    internal void UpdateUsage(double cpu, long ram, long privateBytes)



    {



        if (!_cpu.Visible) return;
        _cpu.AddUsage(cpu, ram); _cpu.TotalRam = PhysicalMemory.TotalBytes;



        _cpu.AccessibleDescription = $"Recorder CPU {cpu:F1}% of total CPU capacity. Recorder RAM {SizeLabel(ram)} working set, {SizeLabel(privateBytes)} private memory. Open details. {(_cpu.Specifications == SystemSpecs.Loading ? "" : _cpu.Specifications.Description)}";



        _cpu.Invalidate();



    }



    internal void UpdateStorage(StorageSnapshot storage)



    {



        _cpu.Storage = storage;



        _storage.AccessibleDescription = storage.Error ?? $"Clips use {SizeLabel(storage.ClipBytes)}. {SizeLabel(storage.FreeBytes)} free of {SizeLabel(storage.TotalBytes)} drive capacity. {storage.Files} saved files. Open details. {(_cpu.Specifications == SystemSpecs.Loading ? "" : _cpu.Specifications.Description)}";



        _cpu.Invalidate();



    }



    internal void UpdateClips(IReadOnlyList<SavedClip> clips)



    {



        RefreshSeenState(clips);_savedClipCount=clips.Count;_savedClips.SetDashboardLayout(clips.Count<=6&&!StudioHome);



        _recentClips = clips.OrderByDescending(clip => clip.SavedAt).Take(6).ToArray();



        _savedClips.SetClips(_recentClips);



        _clips.Value = clips.Count.ToString("N0"); _clips.Detail = $"Saved videos\n{SizeLabel(clips.Sum(clip => clip.Bytes))} total"; LayoutRecentActions(); _clips.Invalidate();



    }



    internal void ReleasePoster() => _savedClips.ReleaseThumbnails();



    private async Task LoadSystemSpecsAsync()

    {

        var specs = await SystemSpecs.Current;

        if (_stopping || IsDisposed) return;

        _cpu.Specifications = specs;

        _specs.UpdateSpecs(specs);

        PerformLayout();

        _cpu.AccessibleDescription = "Open live stats in a picture-in-picture window.\n\n" + specs.Description;

        _cpu.Invalidate();

    }



    internal async Task PrepareVisibleAsync(bool waitForCompletion = false)



    {



        if (_stopping || IsDisposed || !Visible) return;

        _systemSpecsJob ??= LoadSystemSpecsAsync();

        if (waitForCompletion)

        {

            await Task.WhenAll(_systemSpecsJob, RefreshAudioDevicesAsync(), _cpu.PrepareGameIconAsync(),
                _savedClips.PrepareVisibleThumbnailsAsync(waitForCompletion: true));

            if (_stopping || IsDisposed) return;

            Update();

            return;

        }







        try { await _savedClips.PrepareVisibleThumbnailsAsync().WaitAsync(TimeSpan.FromSeconds(1)); }



        catch (TimeoutException) { } // Keep navigation usable when a saved file is slow.



    }



    internal async Task CancelAndWaitAsync()

    {

        _stopping = true;

        await Task.WhenAll(_cpu.StopGameIconAsync(),_savedClips.CancelAndWaitAsync());

    }



    internal static string SizeLabel(long bytes) => bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):F2} TB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):F1} GB" : $"{bytes / 1_000_000.0:F1} MB";



    protected override void Dispose(bool disposing)



    { if (disposing) { } base.Dispose(disposing); }



}







internal sealed class DashboardTile : Button



{

    internal const int SummaryHeight = 344;



    internal enum Kind { Recent, Clips, Health }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]internal bool FlatSurface{get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]internal int HeadingInset{get;set;}



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]internal bool SummaryOnly{get;set;}



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal SystemSpecs Specifications { get; set; } = SystemSpecs.Loading;



    private readonly Kind _kind;



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal string Value { get; set; } = "—";



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal string Detail { get; set; } = "";



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal Bitmap? Poster { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal ClipHoverPreview? HoverPreview { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal SavedClip? PreviewClip { get; set; }



    private int PreviewInset => (int)Math.Ceiling(12 * DeviceDpi / 96d);

    internal Rectangle PreviewBounds => FlatSurface&&!HorizontalPreview?new Rectangle(PreviewInset,64,Math.Max(1,Width-2*PreviewInset),Math.Max(80,Math.Min((int)Math.Round((Width-2*PreviewInset)*9/16d),Height-140))):HorizontalPreview ? new Rectangle(16, 12, 140, Height - 24)



        : new Rectangle(22, 66, Width - 44, Math.Max(80, Height - 170));



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal ClipMetadata? Metadata { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal long ClipBytes { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal double Cpu { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal long Ram { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal ulong TotalRam { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal StorageSnapshot? Storage { get; set; }



    private string _detectedGame = "";
    internal void SetDetectedGame(string title,string executable)
    {
        if (_detectedGame == title && _gameIconPath == executable) return;
        _detectedGame = title;
        UpdateGameIcon(title, executable);
    }

    private Bitmap? _gameIcon;

    private string _gameIconPath="";

    private int _gameIconVersion;

    private Task _gameIconJob=Task.CompletedTask;

    private void UpdateGameIcon(string title, string path)

    {

        _gameIconPath=path;var version=++_gameIconVersion;_gameIcon?.Dispose();_gameIcon=null;

        if(title.Length==0)return;

        _gameIconJob=LoadGameIconAsync(_gameIconJob,title,path,version);

    }

    internal async Task StopGameIconAsync(){_gameIconVersion++;await _gameIconJob;}

    internal Task PrepareGameIconAsync() => _gameIconJob;

    private async Task LoadGameIconAsync(Task previous,string title,string path,int version)

    {

        Bitmap? image=null;

        try

        {

            await previous;

            if(IsDisposed||version!=_gameIconVersion)return;

            image = await Task.Run(() => ClipApplicationIcon.Load(title, path));

            if(IsDisposed||version!=_gameIconVersion)return;

            _gameIcon=image;image=null;Invalidate();

        }

        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException or NotSupportedException or System.Security.SecurityException){}

        finally{image?.Dispose();}

    }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal bool ShowDetails { get; set; } = true;



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal bool CompactHealth { get; set; }



    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]



    internal bool HorizontalPreview { get; set; }



    private readonly record struct Usage(long At, double Cpu, long Ram);



    private readonly Queue<Usage> _history = new();



    internal void AddUsage(double cpu, long ram)



    {



        Cpu = cpu; Ram = ram;



        var now = Stopwatch.GetTimestamp(); _history.Enqueue(new Usage(now, cpu, ram));



        while (_history.Count > 61 || _history.TryPeek(out var point) && Stopwatch.GetElapsedTime(point.At, now).TotalSeconds > 60)



            _history.Dequeue();



    }



    private readonly string _icon;



    private readonly Font _glyph = new("Segoe Fluent Icons", 18);



    private readonly Font _smallIcon = new("Segoe Fluent Icons", 12);



    private readonly Font _number = new(UiFonts.Family, 32, FontStyle.Bold);



    private readonly Font _sectionHeading=new(UiFonts.Family,12,FontStyle.Bold);



    private readonly Font _caption = new(UiFonts.Family, 12, FontStyle.Bold);



    private readonly Font _metric = new(UiFonts.Family, 17, FontStyle.Bold);



    private readonly Font _storageNumber = new(UiFonts.Family, 24, FontStyle.Bold);



    private readonly Font _small = new(UiFonts.Family, 10);



    private readonly UiMotion _motion = new();



    private readonly PressMotion _pressMotion;



    private double _hover;



    internal DashboardTile(string name, string icon, Kind kind)



    {



        _pressMotion = new PressMotion(this);



        Text = AccessibleName = name; AccessibleDescription = "Open details"; _icon = icon; _kind = kind;



        Margin = Padding.Empty; Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;



        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);



    }



    protected override void OnMouseEnter(EventArgs args) { var from = _hover; _motion.Start(WindowTheme.FeedbackDuration, t => { _hover = from + (1 - from) * t; Invalidate(true); }); UpdateHoverPreview(); base.OnMouseEnter(args); }



    protected override void OnMouseLeave(EventArgs args) { HoverPreview?.Stop(this); var from = _hover; _motion.Start(WindowTheme.FeedbackDuration, t => { _hover = from * (1 - t); Invalidate(true); }); base.OnMouseLeave(args); }



    protected override void OnMouseMove(MouseEventArgs args) { base.OnMouseMove(args); UpdateHoverPreview(); }



    private void UpdateHoverPreview()



    {



        if (_kind == Kind.Recent && PreviewClip is { } clip && PreviewBounds.Contains(PointToClient(Cursor.Position)))



            HoverPreview?.Hover(this, clip, () => PreviewClip == clip && MouseButtons == MouseButtons.None && ClipHoverPreview.PointerOver(this) && PreviewBounds.Contains(PointToClient(Cursor.Position)), () => PreviewBounds);



        else HoverPreview?.Stop(this);



    }



    protected override void OnPaint(PaintEventArgs args)



    {



        var g = args.Graphics;



        if (CompactHealth && Parent is DashboardUtilityBand) WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);



        else WindowTheme.ClearCanvas(g, WindowTheme.Background);



        g.SmoothingMode = SmoothingMode.AntiAlias;



        if(!SummaryOnly&&_kind!=Kind.Clips)_pressMotion.Apply(g);



        var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));



        if(SummaryOnly){DrawSummary(g);return;}



        if (!FlatSurface&&(!CompactHealth || Parent is not DashboardUtilityBand)) WindowTheme.DrawPanel(g, bounds, focused: Focused && ShowFocusCues);



        if (_kind == Kind.Recent && HorizontalPreview) { DrawRecent(g); return; }



        var hdrLeft = _kind == Kind.Clips ? HeadingInset : FlatSurface ? 0 : UiScale.Px(20, 14);
        var hdrTop = CompactHealth ? 5 : UiScale.Px(14, 9);
        var hdrIconW = FlatSurface ? UiScale.Px(26, 19) : 26;
        var hdrH = FlatSurface ? UiScale.Px(34, 24) : 34;
        var hdrTextLeft = _kind == Kind.Clips ? hdrLeft + hdrIconW + UiScale.Px(10, 6) : FlatSurface ? UiScale.Px(36, 26) : 56;
        Icon(g, _icon, new Rectangle(hdrLeft, hdrTop, hdrIconW, hdrH), _glyph, _kind is Kind.Clips or Kind.Recent ? WindowTheme.Accent : WindowTheme.Secondary);



        var headerRightInset = _kind == Kind.Recent ? 110 : _kind == Kind.Clips ? UiScale.Px(220, 160) : CompactHealth ? 230 : 80;
        TextAt(g, Text, FlatSurface ? UiScale.Font(14f, FontStyle.Bold, minPt: 10.5f) : _caption, new Rectangle(hdrTextLeft, hdrTop, Math.Max(1, Width - hdrTextLeft - headerRightInset), hdrH), WindowTheme.Text);



        if (_kind == Kind.Recent) DrawRecent(g);



        else



        {



            if (_kind != Kind.Clips && ShowDetails) Icon(g, CompactHealth ? "\uE8A0" : "\uE76C", new Rectangle(Width - 38, CompactHealth ? 10 : 20, 26, 28), _smallIcon, WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Accent, _hover));



            if (_kind == Kind.Clips) DrawClips(g);



            else if (CompactHealth) DrawCompactHealth(g); else DrawHealth(g);



        }



    }



    private void DrawRecent(Graphics g)



    {



        var box = PreviewBounds;

        var mediaState=g.Save();

        if(UiMotion.Enabled){var scale=1+(float)_hover*.012f;g.TranslateTransform(box.X+box.Width/2f,box.Y+box.Height/2f-(float)_hover*3);g.ScaleTransform(scale,scale);g.TranslateTransform(-box.X-box.Width/2f,-box.Y-box.Height/2f);}





        var previewing = false;



        var well = Rectangle.Inflate(box, 4, 4);



        if(!FlatSurface)using (var rim = WindowTheme.Round(well, 14))



        {



            using var recess = new SolidBrush(Color.FromArgb(8, 9, 11)); g.FillPath(recess, rim);



            using var lip = new Pen(WindowTheme.BorderHover); g.DrawPath(lip, rim);



        }



        using (var path = WindowTheme.Round(box, 11))



        {



            var previous = g.Save(); g.SetClip(path);



            using var black = new SolidBrush(WindowTheme.MediaBackground); g.FillRectangle(black, box);



            if (Poster is not null)



            {



                var scale = FlatSurface?Math.Min(box.Width/(double)Poster.Width,box.Height/(double)Poster.Height):Math.Max(box.Width / (double)Poster.Width, box.Height / (double)Poster.Height);



                var width = (int)(Poster.Width * scale); var height = (int)(Poster.Height * scale);



                g.DrawImage(Poster, new Rectangle(box.X + (box.Width - width) / 2, box.Y + (box.Height - height) / 2, width, height));



            }



            if (PreviewClip is { } clip) previewing = HoverPreview?.Draw(g, this, clip, box, !FlatSurface) == true;



            g.Restore(previous);



        }



        WindowTheme.DrawVideoGlassFrame(g,box,11);



        if (Enabled)



        {



            if (!previewing)



            {



                var size = HorizontalPreview ? 36 : 56;



                var play = new Rectangle(box.X + box.Width / 2 - size / 2, box.Y + box.Height / 2 - size / 2, size, size);



                using var fill = new SolidBrush(Color.FromArgb(190, WindowTheme.Background)); g.FillEllipse(fill, play);



                using var edge = new Pen(_hover > 0 || Focused && ShowFocusCues ? WindowTheme.AccentBorder : WindowTheme.BorderHover); g.DrawEllipse(edge, play);



                Icon(g, "\uE768", play, _glyph, WindowTheme.Text);



            }



            if (!HorizontalPreview && Metadata is { } metadata)



            {



                var badge = new Rectangle(box.Right - 65, box.Bottom - 38, 53, 26);



                using var background = new SolidBrush(Color.FromArgb(220, WindowTheme.Background)); using var path = WindowTheme.Round(badge, 6); g.FillPath(background, path);



                TextAt(g, $"{(int)metadata.Duration.TotalMinutes}:{metadata.Duration.Seconds:00}", _small, badge, WindowTheme.Text, TextFormatFlags.HorizontalCenter);



            }



        }



        else TextAt(g, Detail, Font, Rectangle.Inflate(box, -28, -30), WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);



        g.Restore(mediaState);

        if (HorizontalPreview)



        {



            TextAt(g, Value, _caption, new Rectangle(176, 24, Math.Max(1, Width - 388), 26), WindowTheme.Text);



            TextAt(g, $"{DashboardView.SizeLabel(ClipBytes)} · {Metadata?.Duration.TotalSeconds:F0} s", _small,



                new Rectangle(176, 52, Math.Max(1, Width - 388), 24), WindowTheme.Secondary);



            return;



        }



        if(FlatSurface)



        {



            TextAt(g,Value,_caption,new(0,box.Bottom+16,Math.Max(1,Width-44),26),WindowTheme.Text);



            TextAt(g,PreviewClip is{} saved?$"{ClipGallery.DateLabel(saved.SavedAt.Date,DateTime.Today)} · {DashboardView.SizeLabel(ClipBytes)}":Detail,_small,new(0,box.Bottom+42,Math.Max(1,Width-44),24),WindowTheme.Secondary);



            return;



        }



        TextAt(g, Value, _caption, new Rectangle(22, box.Bottom + 12, Width - 44, 26), WindowTheme.Text);



        var y = box.Bottom + 42;



        if (Enabled)



        {



            MetadataPart(g, "\uE8A5", DashboardView.SizeLabel(ClipBytes), 22, y, 108);



            if (Metadata is { } meta)



            {



                if (Width > 600) MetadataPart(g, "\uE917", $"{meta.Duration.TotalSeconds:F0} seconds", 140, y, 130);



            }



        }



    }



    private void MetadataPart(Graphics g, string glyph, string text, int x, int y, int width)



    {



        Icon(g, glyph, new Rectangle(x, y, 22, 24), _smallIcon, WindowTheme.Secondary);



        TextAt(g, text, _small, new Rectangle(x + 30, y, width - 30, 24), WindowTheme.Secondary);



    }



    internal string ClipSummaryText=>$"{Value} {(Value == "1" ? "clip" : "clips")} · {Detail.Split('\n').Last()}";
    private void DrawClips(Graphics g)



    {



        TextAt(g, ClipSummaryText, Font,



            new Rectangle(HeadingInset, FlatSurface ? UiScale.Px(40, 28) : 40, Math.Max(1, (Controls.Find("ShowAllSavedClips", false).FirstOrDefault()?.Left ?? Width - 16) - HeadingInset - 8), UiScale.Px(22, 16)), WindowTheme.Secondary);



    }



    internal void PaintSurface(Graphics g)

    {

        if(SummaryOnly){WindowTheme.ClearCanvas(g,WindowTheme.Background);DrawSummarySurface(g);}

        else if(CompactHealth&&Parent is DashboardUtilityBand band){var state=g.Save();g.TranslateTransform(-Left,-Top);band.PaintSurface(g);g.Restore(state);}

        else WindowTheme.DrawPanel(g,new(0,0,Width-1,Height-1),focused:Focused&&ShowFocusCues);

    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float SummaryDensity {get;set;}=1;
    private int SummaryWidth=>(int)Math.Round(Width/SummaryDensity);
    private int SummaryHeightLogical=>(int)Math.Round(Height/SummaryDensity);

    private readonly Font _summaryTitle = new(UiFonts.Family, 12, FontStyle.Bold);

    private readonly Font _summaryLabel = new(UiFonts.Family, 9);

    private readonly Font _summaryFooter = new(UiFonts.Family, 9.5f);



    private void DrawSummarySurface(Graphics g)
    {
        DashboardWidgetSurface.PaintShell(g, Width, Height, SummaryDensity);
    }

    private void DrawSummary(Graphics g)
    {
        DrawSummarySurface(g);
        var state=g.Save();g.ScaleTransform(SummaryDensity,SummaryDensity);
        PaintSummary(g);g.Restore(state);
    }
    private void PaintSummary(Graphics g)
    {
        TextAt(g, DashboardWidgetSurface.Toaster ? Text.ToUpperInvariant() : Text, _sectionHeading,
            new(16, 14, Math.Max(1, SummaryWidth - 100), 33), DashboardWidgetSurface.ChassisInk);

        var cardW = Math.Max(3, SummaryWidth - 24);
        var storageBounds = new Rectangle(12, 214, cardW, Math.Max(94, SummaryHeightLogical - 226));

        DashboardWidgetSurface.PaintWell(g, new Rectangle(12, 57, cardW, Math.Max(1, SummaryHeightLogical - 69)), 12);
        DashboardWidgetSurface.PaintWidgetRule(g, 24, SummaryWidth - 24, 103);
        DashboardWidgetSurface.PaintWidgetRule(g, 24, SummaryWidth - 24, 206);

        var idle = _detectedGame.Length == 0;
        var statusColor = idle ? WindowTheme.Secondary : DashboardWidgetSurface.Signal;
        if (!idle && _gameIcon is { } image)
        {
            var icon = new Rectangle(19, 64, 22, 22);
            var state = g.Save();
            using var shape = WindowTheme.Round(icon, 5);
            g.SetClip(shape, CombineMode.Intersect);
            g.DrawImage(image, icon);
            g.Restore(state);
        }
        else
        {
            using var pip = new SolidBrush(statusColor);
            g.FillEllipse(pip, 24, 72, 8, 8);
        }
        var status = idle ? "IDLE" : "Now playing";
        var badgeWidth = idle ? 42 : TextRenderer.MeasureText(status, _summaryLabel).Width + 12;
        var gameBadge = new Rectangle(12 + cardW - 10 - badgeWidth, 66, badgeWidth, 20);
        DashboardWidgetSurface.PaintBadge(g, gameBadge, 4, statusColor);
        TextAt(g, status, _summaryLabel, gameBadge, statusColor, TextFormatFlags.HorizontalCenter);
        TextAt(g, idle ? "No game detected" : _detectedGame, idle ? _summaryLabel : _summaryTitle,
            new(45, 61, Math.Max(1, gameBadge.Left - 51), 30), idle ? WindowTheme.Secondary : WindowTheme.Text);

        const int wellGap = 8;
        var wellW = Math.Max(1, (cardW - wellGap) / 2);
        var cpuWell = new Rectangle(12, 115, wellW, 81);
        var ramWell = new Rectangle(cpuWell.Right + wellGap, 115, Math.Max(1, cardW - wellGap - wellW), 81);


        DashboardWidgetSurface.PaintWell(g, new Rectangle(22, cpuWell.Top, cardW - 20, cpuWell.Height), 10);
        using (var divider = new Pen(WindowTheme.Blend(DashboardWidgetSurface.WellColor, WindowTheme.Text, .12)))
            g.DrawLine(divider, cpuWell.Right + wellGap / 2, cpuWell.Top + 10, cpuWell.Right + wellGap / 2, cpuWell.Bottom - 10);

        var cpuTint = SystemInformation.HighContrast ? WindowTheme.Text : WindowTheme.Accent;
        var ramTint = DashboardWidgetSurface.MemoryAccent;
        using (var pip = new SolidBrush(cpuTint))
            g.FillEllipse(pip, cpuWell.Left + 18, cpuWell.Top + 12, 6, 6);
        TextAt(g, "CPU", _summaryLabel, new(cpuWell.Left + 33, cpuWell.Top + 6, Math.Max(1, cpuWell.Width - 36), 18), WindowTheme.Secondary);
        TextAt(g, $"{Cpu:F1}%", _caption, new(cpuWell.Left + 17, cpuWell.Top + 24, Math.Max(1, cpuWell.Width - 20), 22), WindowTheme.Text);
        var history = _history.ToArray();
        DrawHistory(g, new(cpuWell.Left + 17, cpuWell.Bottom - 23, Math.Max(1, cpuWell.Width - 32), 16), history, point => point.Cpu,
            Math.Max(15, history.Select(point => point.Cpu).DefaultIfEmpty(0).Max() * 1.6), cpuTint, "", showLabels: false, sparkline: true);

        using (var pip = new SolidBrush(ramTint))
            g.FillEllipse(pip, ramWell.Left + 11, ramWell.Top + 12, 6, 6);
        TextAt(g, "Memory", _summaryLabel, new(ramWell.Left + 28, ramWell.Top + 6, Math.Max(1, ramWell.Width - 36), 18), WindowTheme.Secondary);
        var totalRam = (long)PhysicalMemory.InstalledBytes;
        var ramLabel = DashboardView.SizeLabel(Ram) + (totalRam > 0 ? $" / {DashboardView.SizeLabel(totalRam)}" : "");
        DockText.Draw(g, ramLabel, _caption, new(ramWell.Left + 10, ramWell.Top + 24, Math.Max(1, ramWell.Width - 20), 22), WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        var ramBar = new Rectangle(ramWell.Left + 10, ramWell.Bottom - 17, Math.Max(1, ramWell.Width - 30), 7);
        using (var shape = WindowTheme.Round(ramBar, 3.5f))
        using (var track = new SolidBrush(WindowTheme.Blend(DashboardWidgetSurface.WellColor, WindowTheme.Text, .14)))
        {
            g.FillPath(track, shape);
            if (totalRam > 0 && Ram > 0)
            {
                var state = g.Save();
                g.SetClip(shape, CombineMode.Intersect);
                using var fill = new SolidBrush(ramTint);
                var usedWidth = Math.Max(3f, (float)(ramBar.Width * Math.Clamp(Ram / (double)totalRam, 0, 1)));
                g.FillRectangle(fill, ramBar.Left, ramBar.Top, usedWidth, ramBar.Height);
                g.Restore(state);
            }
        }

        var storage = Storage;
        var available = storage is { Error: null };
        var left = storageBounds.Left + 14;
        var right = storageBounds.Right - 14;
        var titleY = storageBounds.Top + 10;
        var storageAccent = DashboardWidgetSurface.DataAccent;
        Icon(g, "\uF10A", new Rectangle(left, titleY, 21, 24), _smallIcon, WindowTheme.Secondary);
        var halfW = Math.Max(1, (right - left) / 2);
        var freeText = available ? $"{DashboardView.SizeLabel(storage!.FreeBytes)} free" : "—";
        var freeBadgeWidth = Math.Max(1, Math.Min(halfW, TextRenderer.MeasureText(freeText, _summaryLabel).Width + 12));
        var freeBadge = new Rectangle(right - freeBadgeWidth, titleY, freeBadgeWidth, 24);
        var textLeft = left + 29;
        TextAt(g, available ? "Clips storage" : "Storage unavailable", _summaryTitle,
            new(textLeft, titleY, Math.Max(1, freeBadge.Left - textLeft - 8), 24), WindowTheme.Text);
        TextAt(g, freeText, _summaryLabel,
            freeBadge, storageAccent, TextFormatFlags.HorizontalCenter);

        var bar = new Rectangle(left, storageBounds.Top + 42, Math.Max(1, right - left), 7);
        using (var shape = WindowTheme.Round(bar, 3.5f))
        using (var track = new SolidBrush(WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Text, WindowTheme.Light ? .12 : .11)))
        {
            g.FillPath(track, shape);
            if (storage is { Error: null, TotalBytes: > 0 })
            {
                var state = g.Save(); g.SetClip(shape, CombineMode.Intersect);
                var usedShare = Math.Clamp((storage.TotalBytes - storage.FreeBytes) / (double)storage.TotalBytes, 0, 1);
                var clipShare = Math.Clamp(storage.ClipBytes / (double)storage.TotalBytes, 0, usedShare);
                var usedWidth = Math.Clamp((float)(bar.Width * usedShare), 0, bar.Width);
                var clipWidth = Math.Min(usedWidth, Math.Max(Math.Min(7f, usedWidth), (float)(bar.Width * clipShare)));
                using var otherUsed = new SolidBrush(WindowTheme.Blend(track.Color, WindowTheme.Text, .16));
                using var clips = new SolidBrush(storageAccent);
                g.FillRectangle(otherUsed, bar.Left, bar.Top, usedWidth, bar.Height);
                g.FillRectangle(clips, bar.Left, bar.Top, clipWidth, bar.Height);
                g.Restore(state);
            }
        }

        var footY = storageBounds.Top + 57;
        TextAt(g, available ? $"{storage!.Files} {(storage.Files == 1 ? "clip" : "clips")} · {DashboardView.SizeLabel(storage.ClipBytes)}" : "—", _summaryFooter,
            new(left, footY, halfW, 22), WindowTheme.Text);
        var drivePct = available && storage!.TotalBytes > 0
            ? $"{Math.Round((storage.TotalBytes - storage.FreeBytes) * 100.0 / storage.TotalBytes):F0}% disk used"
            : "";
        TextAt(g, drivePct, _summaryLabel,
            new(left + halfW, footY, Math.Max(1, right - left - halfW), 22), WindowTheme.Secondary, TextFormatFlags.Right);
    }

    private void DrawHealth(Graphics g)



    {



        var half = (Width - 44) / 2;



        var divider = Math.Max(150, Height / 2);



        const int y = 54;



        TextAt(g, "CPU · recorder", Font, new Rectangle(22, y, half, 22), WindowTheme.Secondary);



        TextAt(g, "RAM · working set", Font, new Rectangle(22 + half, y, half, 22), WindowTheme.Secondary);



        TextAt(g, $"{Cpu:F1}%", Width >= 480 ? _number : _metric, new Rectangle(22, y + 22, half, 44), WindowTheme.Text);



        TextAt(g, DashboardView.SizeLabel(Ram), Width >= 480 ? _storageNumber : _metric, new Rectangle(22 + half, y + 22, half, 44), WindowTheme.Text);



        var history = _history.ToArray();



        var chartHeight = Math.Max(14, divider - 158);



        var cpuScale = Math.Max(5, Math.Ceiling(history.Select(point => point.Cpu).DefaultIfEmpty(0).Max() / 5) * 5);



        var ramScale = Math.Max(100_000_000, Math.Ceiling(history.Select(point => (double)point.Ram).DefaultIfEmpty(0).Max() / 100_000_000) * 100_000_000);



        DrawHistory(g, new Rectangle(22, 126, half - 14, chartHeight), history, point => point.Cpu, cpuScale, WindowTheme.Accent, $"0–{cpuScale:F0}%");



        DrawHistory(g, new Rectangle(22 + half, 126, half - 14, chartHeight), history, point => point.Ram, ramScale, WindowTheme.Secondary, $"0–{DashboardView.SizeLabel((long)ramScale)}");



        using var rule = new Pen(WindowTheme.BorderHover); g.DrawLine(rule, 22, divider, Width - 22, divider);



        var storageY = divider + 16 + Math.Max(0, (Height - divider - 170) / 2);



        var storage = Storage;



        TextAt(g, "Clips on disk", Font, new Rectangle(22, storageY, half, 22), WindowTheme.Secondary);



        TextAt(g, "Free space", Font, new Rectangle(22 + half, storageY, half, 22), WindowTheme.Secondary);



        TextAt(g, storage is { Error: null } ? DashboardView.SizeLabel(storage.ClipBytes) : "—", Width >= 480 ? _storageNumber : _metric,



            new Rectangle(22, storageY + 22, half, 40), WindowTheme.Text);



        TextAt(g, storage is { Error: null } ? DashboardView.SizeLabel(storage.FreeBytes) : "—", Width >= 480 ? _storageNumber : _metric,



            new Rectangle(22 + half, storageY + 22, half, 40), WindowTheme.Text);



        var bar = new Rectangle(22, storageY + 64, Width - 44, 10);



        using (var shape = WindowTheme.Round(bar, 5))



        {



            using var track = new SolidBrush(WindowTheme.ProgressTrack); g.FillPath(track, shape);



            if (storage is { Error: null, TotalBytes: > 0 })



            {



                var clips = Math.Clamp(storage.ClipShare, 0, 1);



                var state = g.Save(); g.SetClip(shape);



                using var own = new SolidBrush(WindowTheme.Accent);



                g.FillRectangle(own, bar.Left, bar.Top, (float)(bar.Width * clips), bar.Height); g.Restore(state);



                TextAt(g, storage.ClipBytes == 0 && storage.FreeBytes == 0 ? "No free space available" : $"Clips {clips:P1} · remaining {(1 - clips):P1}", _small,



                    new Rectangle(22, bar.Bottom + 4, Width - 44, 20), WindowTheme.Secondary);



            }



        }



        TextAt(g, storage?.Error ?? (storage is null ? "Reading storage…" : $"{storage.Files} files · clips + free space"), _small,



            new Rectangle(22, Height - 38, Math.Max(1, Width - (ShowDetails ? 198 : 44)), 26), WindowTheme.Secondary);



    }



    private void DrawCompactHealth(Graphics g)



    {



        var column = (Width - 40) / 4;



        var labels = new[] { "CPU · recorder", "RAM", "Clips on disk", "Free space" };



        var values = new[] { $"{Cpu:F1}%", DashboardView.SizeLabel(Ram),



            Storage is { Error: null } storage ? DashboardView.SizeLabel(storage.ClipBytes) : "—",



            Storage is { Error: null } disk ? DashboardView.SizeLabel(disk.FreeBytes) : "—" };



        for (var index = 0; index < 4; index++)



        {



            var x = 20 + column * index;



            TextAt(g, labels[index], _small, new Rectangle(x, 52, column - 8, 20), WindowTheme.Secondary);



            TextAt(g, values[index], _metric, new Rectangle(x, 78, column - 8, 36), WindowTheme.Text);



        }



        var bar = new Rectangle(20 + 2 * column, 122, 2 * column - 8, 8);



        using var shape = WindowTheme.Round(bar, 2);



        using var track = new SolidBrush(WindowTheme.ProgressTrack); g.FillPath(track, shape);



        if (Storage is { Error: null } snapshot)



        {



            var state = g.Save(); g.SetClip(shape); using var fill = new SolidBrush(WindowTheme.Accent);



            g.FillRectangle(fill, bar.Left, bar.Top, (float)(bar.Width * Math.Clamp(snapshot.ClipShare, 0, 1)), bar.Height); g.Restore(state);



            TextAt(g, $"{snapshot.ClipShare:P1} of clips + free space", _small,



                new Rectangle(bar.Left, 148, bar.Width, 20), WindowTheme.Muted);



        }



    }



    private void DrawHistory(Graphics g, Rectangle bounds, Usage[] history, Func<Usage, double> value, double scale, Color color, string range,bool showLabels=true,bool sparkline=false)



    {



        if (bounds.Width < 2 || bounds.Height < 2) return;



        var plot = showLabels && bounds.Height > 38 ? new Rectangle(bounds.Left, bounds.Top + 20, bounds.Width, Math.Max(4, bounds.Height - 20)) : bounds;



        using var grid = new Pen(WindowTheme.BorderHover);



        if (!sparkline) g.DrawLine(grid, plot.Left, plot.Bottom, plot.Right, plot.Bottom);



        if (!sparkline && plot.Height > 50) g.DrawLine(grid, plot.Left, plot.Top + plot.Height / 2, plot.Right, plot.Top + plot.Height / 2);



        if (history.Length > 0)



        {



            var points = new List<PointF>(); var now = history[^1].At;



            using var line = new Pen(color, 1.6f) { LineJoin = LineJoin.Round };



            void Segment()



            {



                if (points.Count > 1)



                {



                    using var curve = new GraphicsPath();

                    if (sparkline) curve.AddCurve(points.ToArray(), .25f); else curve.AddLines(points.ToArray());

                    using var area = (GraphicsPath)curve.Clone();



                    area.AddLine(points[^1].X, plot.Bottom, points[0].X, plot.Bottom); area.CloseFigure();



                    using var fill = new LinearGradientBrush(plot, Color.FromArgb(45, color), Color.FromArgb(0, color), 90f);



                    g.FillPath(fill, area); g.DrawPath(line, curve);



                }



                else if (points.Count == 1) { using var dot = new SolidBrush(color); g.FillEllipse(dot, points[0].X - 2, points[0].Y - 2, 4, 4); }



                points.Clear();



            }



            long? previous = null;



            foreach (var point in history)



            {



                if (previous is { } last && Stopwatch.GetElapsedTime(last, point.At).TotalSeconds > 3) Segment();



                points.Add(new PointF(plot.Right - (float)(Stopwatch.GetElapsedTime(point.At, now).TotalSeconds / 60 * plot.Width),



                    plot.Bottom - (float)Math.Clamp(value(point) / scale, 0, 1) * plot.Height)); previous = point.At;



            }



            Segment();



        }



        if (showLabels && bounds.Height > 38)



        {



            TextAt(g, range, _small, new Rectangle(bounds.Left, bounds.Top, bounds.Width, 20), WindowTheme.Muted, TextFormatFlags.Right);



            TextAt(g, "Last minute", _small, new Rectangle(bounds.Left, plot.Bottom + 7, bounds.Width, 20), WindowTheme.Muted);



        }



    }



    private static void TextAt(Graphics g, string text, Font font, Rectangle box, Color color, TextFormatFlags extra = TextFormatFlags.Default) =>



        WindowTheme.DrawText(g, text, font, box, color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | extra);



    private void Icon(Graphics g, string glyph, Rectangle box, Font font, Color? color = null)



    { if (!AppIcons.Draw(g, glyph, box, color ?? WindowTheme.Accent)) TextAt(g, glyph, font, box, color ?? WindowTheme.Accent, TextFormatFlags.HorizontalCenter); }



    protected override void OnVisibleChanged(EventArgs args) { if (!Visible) { HoverPreview?.Stop(this); _motion.Stop(); } base.OnVisibleChanged(args); }



    protected override void Dispose(bool disposing) { if (disposing) { _gameIconVersion++;_gameIcon?.Dispose();_gameIcon=null;HoverPreview?.Stop(this); _motion.Dispose(); _pressMotion.Dispose(); _glyph.Dispose(); _smallIcon.Dispose(); _number.Dispose(); _sectionHeading.Dispose(); _caption.Dispose(); _metric.Dispose(); _storageNumber.Dispose(); _small.Dispose(); _summaryTitle.Dispose(); _summaryLabel.Dispose(); _summaryFooter.Dispose(); } base.Dispose(disposing); }



}







internal sealed class DashboardUtilityBand : GlassPanel



{



    internal void PaintSurface(Graphics graphics)



    {



        WindowTheme.ClearCanvas(graphics, WindowTheme.Background);



        foreach (Control group in Controls)



            if (group is AudioDevicesCard or DashboardTile)



                WindowTheme.DrawPanel(graphics, new Rectangle(group.Left, group.Top, group.Width - 1, group.Height - 1));



    }



    protected override void OnPaintBackground(PaintEventArgs e)



    { WindowTheme.ClearCanvas(e.Graphics, WindowTheme.Background); PaintSurface(e.Graphics); }



}



internal static class PhysicalMemory



{



    [StructLayout(LayoutKind.Sequential)]



    private struct MemoryStatus { public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual; }



    [DllImport("kernel32.dll", SetLastError = true)]



    [return: MarshalAs(UnmanagedType.Bool)]



    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);



    internal static ulong TotalBytes { get; } = ReadTotal();



    [DllImport("kernel32.dll", SetLastError = true)]

    [return: MarshalAs(UnmanagedType.Bool)]

    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);



    internal static ulong InstalledBytes { get; } = GetPhysicallyInstalledSystemMemory(out var kilobytes) ? kilobytes * 1024 : TotalBytes;



    private static ulong ReadTotal() { var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() }; return GlobalMemoryStatusEx(ref status) ? status.TotalPhysical : 0; }



}



