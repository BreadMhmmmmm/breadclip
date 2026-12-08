using System.Diagnostics;
using System.Runtime.InteropServices;

using InstantReplay.Poc.Encoding;

using InstantReplay.Poc.Platform;



namespace InstantReplay.Tray;



internal sealed partial class RecorderWindow

{

    private readonly DashboardView _dashboard;
    private readonly RecordingStatePill _recordingPill = new() { Visible = false };
    private readonly RecordingSwitch _recordingSwitch = new();
    private readonly RecordingSwitch _gameFocus=new(compact:true);
    private readonly RoundedButton _shortcutButton = new("Alt+S") { Name = "ChangeReplayShortcut", AutoSize = false, MinimumSize = Size.Empty, ReplayControlSurface = true };
    private readonly RoundedButton _sidebarToggle = new RoundedButton("Collapse sidebar") { Name = "ToggleSidebar", AutoSize = false, MinimumSize = Size.Empty, Borderless = true }.WithIcon("\uE76B", true);
    private bool? _sidebarCollapsed;
    private bool _editorSidebarExpanded;
    private Control? _routeSurface;
    private PanelSlide? _routeSidebar;
    private Rectangle? _routeClipViewport;
    private bool? _pendingSidebarCollapsed;
    private int _sidebarRequest;
    private RecorderStatsWindow? _statsWindow;
    private StorageSnapshot? _lastStorage;
    private readonly GlassLabel _shortcutHelp = new() { AutoSize = true };
    private readonly GlassLabel _shortcutNote = new() { AutoSize = true };

    private readonly Panel _pages = new GlassPanel() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly SmoothPanel _helpPage = new() { Dock = DockStyle.Fill, Visible = false, Name = "HelpPage" };


    private readonly SmoothPanel _storagePage = new() { Dock = DockStyle.Fill, Visible = false, Name = "StorageDetails" };

    private readonly RoundedButton _homeNav = new RoundedButton("Home").WithIcon("\uE80F");

    private readonly RoundedButton _clipsNav = new RoundedButton("Clips").WithIcon(AppIcons.ClipsVideo);

    private readonly RoundedButton _helpNav = new RoundedButton("Help").WithIcon("\uE897");

    private readonly NavigationSidebar _sidebar = new() { Name = "Sidebar", Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly GlassLabel _pageSubtitle = new() { Text = "", AutoSize = true, ForeColor = WindowTheme.Secondary, Margin = new Padding(0, 4, 0, 0), MaximumSize = new Size(740, 0) };

    private Label? _helpErrorLabel;
    private readonly RecorderStatusBar _shellStatus = new();

    private readonly ComboBox _quickTarget = new ModernComboBox { Name = "QuickTarget", AccessibleName = "Recording display target", FormattingEnabled = true };

    private TableLayoutPanel? _shell;

    private readonly RoundedButton _inspectorToggle = new RoundedButton("Hide editing tools") { Name = "ToggleInspector", Borderless = true, AutoSize = false, MinimumSize = Size.Empty }.WithIcon("\uE76C", true);

    private readonly Panel _previewHost = new EditorPreviewFrame() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly Panel _inspectorHost = new GlassPanel() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private TableLayoutPanel? _editorBody;
    private TimelineWorkspace? _editorWorkspace;
    private bool _inspectorRight = false, _dockingInspector;
    internal bool InspectorOnRight => _inspectorRight;

    private readonly UiTransition _transition = new();
    private readonly WindowResizeAnimator _resizeAnimator = new();
    internal WindowResizeAnimator ResizeAnimator => _resizeAnimator;
    private Size _settledClientSize;
    private ResizeRegion[]? _settledRegions;
    private ResizeRegion[]? _pendingSnapBeforeRegions;
    private TransitionSurface? _pendingSnapBeforeSurface;
    private ResizeRegion[]? _dragPrevRegions;
    private bool _inSystemResize, _capturingBeforeSnapshot;

    private readonly GlassPanel _mainSurface = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly GlassPanel _contentHost = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly GlassLayout _contentLayout = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2 };
    private GlassLayout? _headerLayout;
    private FlowLayoutPanel? _titleRow;
    private FlowLayoutPanel? _editorActionRow;
    private int _headerFit = -1;
    private bool _editorHeader;
    private string _appliedUiScaleKey = "";

    private bool _inspectorExpanded = false;

    private VideoFullscreen? _fullscreenWindow;

    private Control? _clipReturnPage, _clipSource;
    private SavedClip? _clipOriginClip;
    private Control? _activePage;
    private Control? _pendingPage;
    private bool _disposingResources;


    private readonly Label _storageValue = new GlassLabel() { AutoSize = true, MaximumSize = new Size(800, 0), Margin = new Padding(0, 20, 0, 20) };

    private readonly System.Windows.Forms.Timer _metricsTimer = new() { Interval = 1000 };



    private TimeSpan _lastCpu;

    private long _lastCpuTime;

    private Task _storageJob = Task.CompletedTask;

    private DateTime _storageReadAt = DateTime.MinValue;
    private DateTime _audioReadAt = DateTime.MinValue;

    internal bool IsTransitioning => _transition.CoversNativeVideo;
    private ResizeRegion[] CaptureResizeRegions()
    {
        if (!IsHandleCreated || ClientSize.Width < 2 || ClientSize.Height < 2) return [];
        var list = new List<ResizeRegion>(36);
        void Add(string key, Control? control, float radius, Color surface, RegionContentMode mode = RegionContentMode.TopLeft, int zOrder = 1, bool drawBorder = false, Rectangle? mediaSubRect = null, bool sampleInterior = false)
        {
            if (control is null || control.IsDisposed || !control.Visible || !control.IsHandleCreated || control.Width < 2 || control.Height < 2) return;
            list.Add(new ResizeRegion(key, RectangleToClient(control.RectangleToScreen(control.ClientRectangle)), radius, surface, mode, zOrder, drawBorder, mediaSubRect, sampleInterior));
        }
        void AddBounds(string key, Control owner, Rectangle localRect, float radius, Color surface, RegionContentMode mode, int zOrder)
        {
            if (owner.IsDisposed || !owner.Visible || !owner.IsHandleCreated || localRect.Width < 2 || localRect.Height < 2) return;
            list.Add(new ResizeRegion(key, RectangleToClient(owner.RectangleToScreen(localRect)), radius, surface, mode, zOrder));
        }

        Add("sidebar-bg", _sidebar, 0, WindowTheme.Shell, RegionContentMode.Stretch, zOrder: 0);
        if (_sidebar.Visible && _sidebar.IsHandleCreated)
        {
            var brandH = Math.Min(_sidebar.Height, UiScale.Px(50, 38));
            if (brandH > 4)
                AddBounds("sidebar-brand", _sidebar, new Rectangle(0, 0, _sidebar.Width, brandH), 0, WindowTheme.Shell, RegionContentMode.TopLeft, zOrder: 2);
            var navIdx = 0;
            foreach (Control item in _sidebar.Controls)
            {
                if (!item.Visible || !item.IsHandleCreated || item.Width < 2 || item.Height < 2) continue;
                var itemKey = !string.IsNullOrEmpty(item.Name) ? $"nav-{item.Name}" : !string.IsNullOrEmpty(item.Text) ? $"nav-{item.Text}" : $"nav-{navIdx}";
                navIdx++;
                Add(itemKey, item, 8, WindowTheme.Shell, RegionContentMode.TopLeft, zOrder: 2);
            }
        }
        Add("status", _shellStatus, 0, WindowTheme.Shell, RegionContentMode.TopLeft, zOrder: 2);
        Add("header-title", _titleRow, 0, WindowTheme.Background, RegionContentMode.TopLeft, zOrder: 2);
        Add("header-arrange", _arrangeHome, 8, WindowTheme.Background, RegionContentMode.Centered, zOrder: 2);
        Add("header-popout", _capturePopoutButton, 8, WindowTheme.Background, RegionContentMode.Centered, zOrder: 2);
        if (_editorActionRow is { Visible: true })
        {
            foreach (Control btn in _editorActionRow.Controls)
                Add($"header-ed-{btn.Name}", btn, 8, WindowTheme.Background, RegionContentMode.Centered, zOrder: 2);
        }

        _recordingToolbar?.CollectResizeRegions(this, list);

        if (_activePage == _dashboard)
        {
            _dashboard.CollectHomeClipsRegions(this, list);
            foreach (var widget in new[] { HomeWidget.System, HomeWidget.Specs, HomeWidget.Audio })
                Add("home-" + widget, _dashboard.HomeWidgetControl(widget), 14, WindowTheme.Surface, RegionContentMode.TopLeft, zOrder: 1, drawBorder: true);
        }
        else if (_activePage == _libraryPage)
        {
            Add("clips-toolbar", _libraryToolbar, 0, WindowTheme.Background, RegionContentMode.Stretch, zOrder: 0);
            if (_libraryToolbar is { Visible: true })
            {
                var tIdx = 0;
                foreach (Control tool in _libraryToolbar.Controls)
                    Add($"clips-tool-{tIdx++}", tool, 8, WindowTheme.Background, RegionContentMode.TopLeft, zOrder: 2);
            }
            _gallery.CollectVisibleCardRegions(this, "lib-clip", WindowTheme.Background, list);
        }
        else if (_activePage == _editorPage)
        {
            Add("editor-preview", _preview, WindowTheme.PanelRadius, WindowTheme.Surface, RegionContentMode.AspectFit, zOrder: 1, drawBorder: true, mediaSubRect: CaptureEditorVideoRect());
            Add("editor-inspector", _inspectorHost, WindowTheme.PanelRadius, WindowTheme.Surface, RegionContentMode.TopLeft, zOrder: 1, drawBorder: true);
            Add("editor-deck", _editorWorkspace?.DeckHost, 0, WindowTheme.TimelineBackground, RegionContentMode.TopLeft, zOrder: 1);
        }
        else if (_activePage == _settingsPage)
        {
            _settingsView?.CollectCardRegions(this, "settings-card", list);
            Add("settings-apply", _settingsApplyBar, 0, WindowTheme.Background, RegionContentMode.TopLeft, zOrder: 2);
        }
        else if (_activePage == _customisationPage)
        {
            _customisationPage?.CollectResizeRegions(this, list);
        }
        else
        {
            Add("pages", _pages, 0, WindowTheme.Background, RegionContentMode.TopLeft, zOrder: 1);
        }
        return list.ToArray();
    }

    private Rectangle? CaptureEditorVideoRect()
    {
        if (_activePage != _editorPage || !IsHandleCreated) return null;
        var surface = _preview.Controls.Find("VideoSurface", true).FirstOrDefault();
        if (surface is null || !surface.Visible || surface.Width < 2 || surface.Height < 2) return null;
        var rect = RectangleToClient(surface.RectangleToScreen(surface.ClientRectangle));
        var pic = _preview.DisplayedPictureBounds;
        if (pic.Width > 1 && pic.Height > 1)
        {
            pic.Offset(rect.Location);
            var intersected = Rectangle.Intersect(rect, pic);
            if (intersected.Width > 1 && intersected.Height > 1) return intersected;
        }
        return rect;
    }

    private static bool HasBreakpointJump(IReadOnlyList<ResizeRegion> before, IReadOnlyList<ResizeRegion> after)
    {
        var map = new Dictionary<string, Rectangle>(before.Count, StringComparer.Ordinal);
        foreach (var r in before) map[r.Key] = r.Bounds;
        foreach (var r in after)
        {
            if (r.Key is "sidebar-bg" or "dock-slab" or "home-clips-card" or "status") continue;
            if (!map.TryGetValue(r.Key, out var b)) continue;
            if (Math.Abs(b.X - r.Bounds.X) > 55 || Math.Abs(b.Y - r.Bounds.Y) > 40)
                return true;
        }
        return false;
    }

    private TransitionSurface? CaptureBeforeSnapshot(Control source)
    {
        _capturingBeforeSnapshot = true;
        try
        {
            return TransitionSurface.CaptureVisible(source) ?? UiTransition.Snapshot(source, includeVideo: true) ?? UiTransition.NativeSnapshot(source);
        }
        finally
        {
            _capturingBeforeSnapshot = false;
        }
    }

    private TransitionSurface? CaptureLiveAfterSnapshot()
    {
        var wasVisible = _resizeAnimator.Visible;
        if (wasVisible) _resizeAnimator.Visible = false;
        _capturingBeforeSnapshot = true;
        try
        {
            return UiTransition.Snapshot(this, includeVideo: true) ?? UiTransition.NativeSnapshot(this);
        }
        finally
        {
            _capturingBeforeSnapshot = false;
        }
    }

    private static bool HasMeaningfulResize(IReadOnlyList<ResizeRegion> before, IReadOnlyList<ResizeRegion> after)
    {
        var map = new Dictionary<string, Rectangle>(before.Count, StringComparer.Ordinal);
        foreach (var r in before) map[r.Key] = r.Bounds;
        foreach (var r in after)
        {
            if (!map.TryGetValue(r.Key, out var b)) continue;
            if (Math.Abs(b.X - r.Bounds.X) >= 12 || Math.Abs(b.Y - r.Bounds.Y) >= 12 ||
                Math.Abs(b.Width - r.Bounds.Width) >= 12 || Math.Abs(b.Height - r.Bounds.Height) >= 12)
                return true;
        }
        return false;
    }
    internal bool DashboardVisible => _dashboard.Visible;

    internal bool VideoIsFullscreen => _fullscreenWindow is not null;

    internal bool InspectorExpanded => _inspectorExpanded;



    private void BuildDashboard()

    {

        _dashboard.InputApplyRequested += _context.ApplyMicrophoneDeviceAsync;
        _dashboard.MicrophoneApplyRequested += _context.ApplyMicrophoneCaptureAsync;
        _dashboard.MicrophoneGainApplyRequested += percent => _context.ApplyAudioMix(
            _context.AudioMix with { Microphone = percent / 100d }, deferSave: true);
        _dashboard.ClipsRequested += () => ShowPage(false);

        _dashboard.RecentRequested += clip => OpenClip(clip, _dashboard.OpeningBounds);
        _dashboard.ClipMenuRequested += ShowClipMenu;
        _gallery.ClipMenuRequested += ShowClipMenu;
        _dashboard.SelectionRequested += clip => _ = SelectCardAsync(clip);
        _gallery.SelectionRequested += clip => _ = SelectCardAsync(clip);

        _dashboard.PerformanceRequested += ShowStatsWindow;


        _dashboard.StorageRequested += () => _ = Navigate(_storagePage);
        _dashboard.ChangeClipsFolderRequested += async () => await ChangeClipsFolderAsync();



        BuildDetails(_storagePage, "Your local storage", _storageValue,

            "Clips storage includes completed video and voice exports in your clips folder. Free space is available capacity on that drive. Storage refreshes after library changes and every 30 seconds while this window is open.");

        var open = new RoundedButton("Open clips folder").WithIcon("\uE8B7"); open.Click += (_, _) => _context.OpenClipsFolder();

        ((FlowLayoutPanel)_storagePage.Controls[0]).Controls.Add(open);

        _metricsTimer.Tick += (_, _) =>

        {
            // Let interactive frames finish before refreshing native process and
            // device metadata; recording and pop-out sampling are independent.
            if (_transition.CoversNativeVideo || !_context.LaunchPresentation.IsCompleted) return;
            var foreground=UiFrameClock.Foreground;
            _metricsTimer.Interval=foreground?1000:2500;
            SampleMetrics();
            if (!_gamingUiPaused && _dashboard.Visible && (DateTime.UtcNow - _audioReadAt).TotalSeconds >= (foreground?10:30))
            {
                _audioReadAt = DateTime.UtcNow; _ = _dashboard.RefreshAudioDevicesAsync();
            }

            if (!_gamingUiPaused && (DateTime.UtcNow - _storageReadAt).TotalSeconds >= 30) _ = RefreshStorageAsync();

        };

    }

    private SectionStack? _helpStack;

    private bool _helpBuilt;

    private void EnsureHelpBuilt()
    {
        if (_helpBuilt) return;
        _helpBuilt = true;
        BuildHelp();
        WindowTheme.Apply(_helpPage);
        ApplyPageUiScale();
    }

    private void BuildHelp()

    {

        var layout = (_helpStack = new SectionStack { Name="HelpLayout" });
        var start = new FormSection("Capture, edit and share");
        var tour = new RoundedButton("Take a tour") { Name = "WelcomeTour" };
        tour.Click += async (_, _) => await StartOnboardingTourAsync();
        var setup = new RoundedButton("Review setup") { Name = "ReviewSetup" };
        setup.Click += (_, _) => { using var welcome = new WelcomeDialog(_context.AppDirectory, _context); welcome.ShowDialog(this); };
        start.Add("Setup guide", setup);
        start.Add("Getting started", tour);

        start.Note("1. Save a moment — use your shortcut or Save Clip to save your selected duration. Choose Custom for longer clips.");

        start.Note("2. Make it yours — Open a clip to trim, crop and tune its separate audio sources. The original is kept.");

        start.Note("3. Share a copy — Choose Share to compress for your upload limit, then copy the file to Discord.");
        start.Note("Customisation: choose Light mode or custom colours, position/hide the recording indicator, and arrange Home widgets. Home's latest-clip PiP button opens a live, initially muted preview that keeps updating while the main window is hidden.");

        var keys = new FormSection("Keyboard shortcuts");

        keys.Add("Save 30 seconds", _shortcutHelp);

        for(var i=1;i<=5;i++)keys.Add($"Save {i} minute{(i==1?"":"s")}",new GlassLabel{Text=$"Ctrl + Alt + F{i+1}",AutoSize=true});

        keys.Note("Editor: Ctrl+Z undo · Ctrl+Y / Ctrl+Shift+Z redo · Ctrl+S export · Ctrl+Shift+S share · Ctrl+C copy original file. I / O set trim in/out. Space plays/pauses; F11 opens fullscreen. Timeline arrows or wheel step frames; Shift+arrow steps one second. Ctrl+Tab changes tools.");

        var local = new FormSection("Good to know");

        local.Note("Closing the window keeps recording in the tray. Choose Exit from the tray menu to stop.\n\nRecordings stay on this PC. No accounts or automatic uploads.\n\nUltra · 1440p supports up to 144 FPS. Max Quality · 4K supports up to 60 FPS. Other profiles support up to 240 FPS.");

        var folder = new RoundedButton("Open clips folder").WithIcon("\uE8B7");folder.Click+=(_,_)=>_context.OpenClipsFolder();local.Add("Saved files",folder);

        var diagnostics = new FormSection("Diagnostics & bug report", "\uE7BA");
        _helpErrorLabel = new GlassLabel { Name = "HelpLastError", AutoSize = true, ForeColor = WindowTheme.Secondary };
        UpdateDiagnosticsLabel();
        diagnostics.Add("Latest status", _helpErrorLabel);

        var reportBtn = new RoundedButton("Report a bug").WithIcon("\uE946");
        reportBtn.Name = "ReportBugButton";
        reportBtn.Click += (_, _) => _context.OpenBugReport();
        diagnostics.Add("Submit to GitHub", reportBtn);

        var copyDiagBtn = new RoundedButton("Copy diagnostics").WithIcon("\uE8C8");
        copyDiagBtn.Name = "CopyDiagnosticsButton";
        copyDiagBtn.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(_context.BuildDiagnosticReport());
                copyDiagBtn.Text = "Copied";
                var reset = new System.Windows.Forms.Timer { Interval = 1800 };
                reset.Tick += (_, _) => { reset.Stop(); reset.Dispose(); if (!IsDisposed && !copyDiagBtn.IsDisposed) copyDiagBtn.Text = "Copy diagnostics"; };
                reset.Start();
            }
            catch { }
        };
        diagnostics.Add("System & error summary", copyDiagBtn);

        var logsBtn = new RoundedButton("Open log folder").WithIcon("\uE8B7");
        logsBtn.Name = "OpenLogsButton";
        logsBtn.Click += (_, _) => _context.OpenLogsFolder();
        diagnostics.Add("Recorder log", logsBtn);
        diagnostics.Note("Report a bug opens GitHub Issues pre-filled with your app version, OS, settings, and sanitized error details — nothing is uploaded automatically.");

        foreach(var section in new[]{start,keys,local,diagnostics}){layout.Controls.Add(section);}

        _helpPage.Controls.Add(layout);

    }

    private void UpdateDiagnosticsLabel()
    {
        if (_helpErrorLabel is null || _helpErrorLabel.IsDisposed) return;
        if (string.IsNullOrWhiteSpace(_context.LastErrorMessage))
        {
            _helpErrorLabel.Text = "No recent errors recorded.";
            _helpErrorLabel.ForeColor = WindowTheme.Secondary;
        }
        else
        {
            _helpErrorLabel.Text = _context.LastErrorMessage;
            _helpErrorLabel.ForeColor = WindowTheme.Accent;
        }
    }

    internal int SidebarLayoutWidth => _sidebar.Width;

    private bool? _sizingSidebarCompact;
    private bool _isDragResizing;
    internal bool IsDragResizing => _isDragResizing;
    private string? _clipsScaleKey, _settingsScaleKey, _customisationScaleKey, _helpScaleKey, _storageScaleKey, _editorScaleKey;
    protected override void OnResizeBegin(EventArgs e)
    {
        _resizeAnimator.Cancel();
        _pendingSnapBeforeSurface?.Dispose();
        _pendingSnapBeforeSurface = null;
        _pendingSnapBeforeRegions = null;
        _isDragResizing = true;
        _dragPrevRegions = CaptureResizeRegions();
        _sizingSidebarCompact = _sidebar.Width < 100;
        _hoverPreview.Stop();
        base.OnResizeBegin(e);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        _isDragResizing = false;
        _dragPrevRegions = null;
        UpdateMinimumForScreen();
        var automatic = _shell is not null && _activePage != _editorPage && _sidebarCollapsed is null;
        var compact = automatic && _shell!.ClientSize.Width < LogicalToDeviceUnits(1180);
        if (automatic && _sizingSidebarCompact != compact)
            _ = ToggleSidebarAsync(compact);
        else
        {
            _sizingSidebarCompact = null;
            LayoutShell(defer: false);
        }
        _preview.RefreshRegion();
        if (_activePage == _editorPage) _editor?.Timeline?.Invalidate();
        _settledClientSize = ClientSize;
        if (!_resizeAnimator.Running)
            _settledRegions = CaptureResizeRegions();
        base.OnResizeEnd(e);
    }

    internal void RefreshScaledThemeLayout()
    {
        if (!IsDisposed && IsHandleCreated) LayoutShell(defer: false);
    }

    private void LayoutShell(bool defer = true)

    {

        if (_shell is null) return;
        if (!_isDragResizing)
        {
            var workSize = IsHandleCreated ? Screen.FromControl(this).WorkingArea.Size : ClientSize;
            var scaleSize = ClientSize.Width >= 1020 && ClientSize.Height >= 680 ? workSize : ClientSize;
            UiScale.Update(scaleSize, DeviceDpi);
            UpdateResponsiveEditorHeader();

            var scaleKey = $"{UiScale.LayoutScale:F3}|{UiScale.FontScale:F3}|{UiScale.DpiScale:F3}|{UiFonts.StyleFamily}|{WindowTheme.Light}";
            if (_appliedUiScaleKey != scaleKey)
            {
                _appliedUiScaleKey = scaleKey;
                _shell.SuspendLayout();
                _root?.SuspendLayout();
                try
                {
                    var statusH = UiScale.Px(46, 36);
                    if (_shell.RowStyles.Count > 1 && Math.Abs(_shell.RowStyles[1].Height - statusH) > 0.5f)
                        _shell.RowStyles[1].Height = statusH;
                    _shellStatus.Font = UiScale.Font(10f, minPt: 7.5f);
                    _shellStatus.Invalidate();
                    _root?.Padding = RootPadding;
                    _headerLayout?.Padding = new Padding(0, 0, 0, UiScale.Px(6, 3));
                    _titleRow?.MinimumSize = TitleRowSize;
                    _pageTitle.Font = UiScale.Font(24f, FontStyle.Bold, minPt: 17f);
                    ApplyActivePageUiScale(scaleKey);
                    _recordingToolbar?.PerformLayout();
                }
                finally
                {
                    _root?.ResumeLayout(true);
                    _shell.ResumeLayout(true);
                }
            }
        }

        if (!defer && IsHandleCreated)
            _shell.PerformLayout();

        var compact = _activePage==_editorPage ? !_editorSidebarExpanded : _sidebarCollapsed ?? _sizingSidebarCompact ?? _shell.ClientSize.Width < UiScale.DevPx(1180);

        var width = compact ? UiScale.SidebarCollapsedWidth : UiScale.SidebarExpandedWidth;

        if (Math.Abs(_shell.ColumnStyles[0].Width - width) > 0.5f)

        {

            _shell.ColumnStyles[0].Width = width;

            // SizeChanged can arrive inside TableLayout's current pass. Reflow

            // after that pass, otherwise its old column bounds can win.

            if (!defer && IsHandleCreated) _shell.PerformLayout();
            else if (defer && IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) _shell.PerformLayout(); });

        }

        var padX = compact ? UiScale.Px(10, 7) : UiScale.Px(14, 10);
        var btnW = Math.Max(1, width - padX * 2);
        var btnH = UiScale.Px(48, 36);
        var navTop = compact ? UiScale.Px(82, 60) : UiScale.Px(54, 40);
        var navStep = UiScale.Px(58, 44);
        var toggleSize = UiScale.Px(32, 24);
        var toggleY = compact ? UiScale.Px(44, 32) : UiScale.Px(10, 7);
        var toggleLeft = compact ? (width - toggleSize) / 2 : Math.Max(padX, width - toggleSize - UiScale.Px(18, 12));
        var navFont = UiScale.Font(10f, minPt: 7.5f);
        var helpTop = Math.Max(navTop + 4 * navStep + UiScale.Px(10, 8), _sidebar.Height - UiScale.Px(66, 48));

        if (_homeNav.CompactNavigation == compact && _homeNav.Width == btnW && _homeNav.Height == btnH &&
            _homeNav.Left == padX && _homeNav.Top == navTop && _sidebarToggle.Left == toggleLeft && _sidebarToggle.Top == toggleY &&
            _sidebarToggle.Width == toggleSize && ReferenceEquals(_homeNav.Font, navFont))
        {
            _helpNav.Top = helpTop;
            return;
        }

        var primaryNav = new[] { _homeNav, _clipsNav, _settingsNav, _customisationNav };
        for (var i = 0; i < primaryNav.Length; i++)
        {
            var button = primaryNav[i];
            button.CompactNavigation = compact;
            button.Font = navFont;
            button.SetBounds(padX, navTop + i * navStep, btnW, btnH);
            button.Invalidate();
        }
        _helpNav.CompactNavigation = compact;
        _helpNav.Font = navFont;
        _helpNav.SetBounds(padX, helpTop, btnW, btnH);
        _helpNav.Invalidate();

        _sidebarToggle.Text = compact ? "Expand sidebar" : "Collapse sidebar";
        _sidebarToggle.WithIcon(compact ? "\uE76C" : "\uE76B", true);
        _sidebarToggle.IconPainter=(g,b,c)=>AppIcons.DrawPaneToggle(g,b,c,_sidebarToggle.Glyph??"\uE76B");
        _sidebarToggle.MinimumSize = Size.Empty;
        _sidebarToggle.SetBounds(toggleLeft, toggleY, toggleSize, toggleSize);
        _sidebar.Invalidate();

        _sidebar.SettleLayout();

    }

    private void ApplyActivePageUiScale(string scaleKey)
    {
        if (_activePage == _libraryPage) ApplyClipsUiScale(scaleKey);
        else if (_activePage == _settingsPage) ApplySettingsUiScale(scaleKey);
        else if (_activePage == _customisationPage) ApplyCustomisationUiScale(scaleKey);
        else if (_activePage == _helpPage) ApplyHelpUiScale(scaleKey);
        else if (_activePage == _storagePage) ApplyStorageUiScale(scaleKey);
        else if (_activePage == _editorPage) ApplyEditorUiScale(scaleKey);
    }

    private void ApplyPageUiScale()
    {
        var key = _appliedUiScaleKey;
        _clipsScaleKey = _settingsScaleKey = _customisationScaleKey = _helpScaleKey = _storageScaleKey = _editorScaleKey = null;
        ApplyClipsUiScale(key);
        ApplySettingsUiScale(key);
        ApplyCustomisationUiScale(key);
        ApplyHelpUiScale(key);
        ApplyStorageUiScale(key);
        ApplyEditorUiScale(key);
    }

    private void ApplyClipsUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _clipsScaleKey == scaleKey) return;
        _clipsScaleKey = scaleKey;
        var bodyFont = UiScale.Font(10f, minPt: 7.75f);
        if (_libraryToolbar is not null)
        {
            var colSort = UiScale.Px(190, 144);
            var colRefresh = UiScale.Px(48, 42);
            var colGame = UiScale.Px(150, 114);
            if (_libraryToolbar.ColumnStyles.Count >= 4)
            {
                _libraryToolbar.ColumnStyles[1].Width = colSort;
                _libraryToolbar.ColumnStyles[2].Width = colRefresh;
                _libraryToolbar.ColumnStyles[3].Width = colGame;
            }
            _search.Font = bodyFont;
            _search.ApplyUiScale();
            _search.Margin = new Padding(0, 0, UiScale.Px(12, 8), 0);

            _sort.Font = bodyFont;
            _sort.PerformLayout();
            if (_sort.Parent is { } sortHost && sortHost != _libraryToolbar)
                sortHost.Margin = new Padding(0, 0, UiScale.Px(8, 5), 0);

            _refresh.Font = bodyFont;
            _refresh.MinimumSize = Size.Empty;
            _refresh.Margin = new Padding(0, 0, UiScale.Px(8, 5), 0);
            _openClipsFolder?.Font = bodyFont;

            if (_libraryViewRow is not null)
            {
                _libraryViewRow.Margin = new Padding(0, UiScale.Px(6, 4), 0, UiScale.Px(8, 5));
                _libraryStatus.Font = _libraryMarkSeen.Font = bodyFont;
                _libraryStatus.Margin = new Padding(0, UiScale.Px(8, 5), UiScale.Px(2, 1), 0);
                _libraryMarkSeen.Size = new Size(UiScale.Px(188, 138), UiScale.Px(30, 24));
                var viewBtnSize = new Size(UiScale.Px(36, 28), UiScale.Px(32, 25));
                var viewBtnMargin = new Padding(0, 0, UiScale.Px(4, 3), 0);
                foreach (var button in new[] { _dateView, _gridView, _gameView, _listView })
                {
                    button.Size = viewBtnSize;
                    button.Margin = viewBtnMargin;
                    button.Invalidate();
                }
            }

            var row2Margin = new Padding(0, UiScale.Px(7, 4), UiScale.Px(8, 5), UiScale.Px(10, 6));
            _selectClips.Font = bodyFont;
            _selectClips.Size = new Size(UiScale.Px(36, 28), UiScale.Px(32, 25));
            _selectClips.Margin = row2Margin;

            _gameFilter.Font = bodyFont;
            _gameFilter.DropDownWidth = UiScale.Px(284, 210);
            _gameFilter.PerformLayout();
            if (_gameFilter.Parent is { } gfHost && gfHost != _libraryToolbar)
                gfHost.Margin = new Padding(0, UiScale.Px(7, 4), 0, UiScale.Px(10, 6));

            _libraryToolbar.PerformLayout();
        }
    }

    private void ApplySettingsUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _settingsScaleKey == scaleKey) return;
        _settingsScaleKey = scaleKey;
        var bodyFont = UiScale.Font(10f, minPt: 7.75f);
        if (_settingsView is not null) { _settingsView.Padding = new(0, UiScale.Px(14, 8), 0, 0); _settingsView.ApplyUiScale(); }
        if (_settingsApplyBar is not null)
        {
            _settingsApplyBar.Height = UiScale.Px(76, 56);
            _settingsApplyBar.Padding = new Padding(0, UiScale.Px(12, 8), UiScale.Px(8, 5), UiScale.Px(4, 3));
        }
        if (_settingsApplyNote is not null)
        {
            _settingsApplyNote.Font = bodyFont;
            _settingsApplyNote.Padding = new Padding(UiScale.Px(8, 5), 0, UiScale.Px(18, 12), 0);
        }
        _apply.Width = UiScale.Px(184, 142);
        _apply.Font = _discard.Font = bodyFont; _discard.Width = UiScale.Px(120, 96);
    }

    private void ApplyCustomisationUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _customisationScaleKey == scaleKey) return;
        _customisationScaleKey = scaleKey;
        _customisationPage?.ApplyUiScale();
    }

    private void ApplyHelpUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _helpScaleKey == scaleKey) return;
        _helpScaleKey = scaleKey;
        _helpStack?.ApplyUiScale();
    }

    private void ApplyStorageUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _storageScaleKey == scaleKey) return;
        _storageScaleKey = scaleKey;
        var bodyFont = UiScale.Font(10f, minPt: 7.75f);
        if (_storagePage.Controls.Count > 0 && _storagePage.Controls[0] is FlowLayoutPanel storageFlow)
        {
            storageFlow.Padding = new Padding(UiScale.Px(28, 18));
            for (var i = 0; i < storageFlow.Controls.Count; i++)
            {
                var ctrl = storageFlow.Controls[i];
                if (i == 0 && ctrl is Label)
                    ctrl.Font = UiScale.Font(14f, FontStyle.Bold, minPt: 10.5f);
                else
                    ctrl.Font = bodyFont;
            }
            storageFlow.PerformLayout();
        }
    }

    private void ApplyEditorUiScale(string? scaleKey)
    {
        if (scaleKey is not null && _editorScaleKey == scaleKey) return;
        _editorScaleKey = scaleKey;
        var bodyFont = UiScale.Font(10f, minPt: 7.75f);
        var boldBodyFont = UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f);
        _back.Font = bodyFont;
        _clipPosition.Font = bodyFont;
        _clipPosition.Size = new Size(UiScale.Px(86, 64), UiScale.Px(22, 18));
        var navBtnSize = new Size(UiScale.Px(28, 22), UiScale.Px(30, 24));
        _previous.Size = _next.Size = navBtnSize;

        foreach (var button in new[] { _saveEditedHeader, _compressHeader, _quickShare })
        {
            button.Font = boldBodyFont;
            button.Height = UiScale.Px(34, 30);
        }
        _headerFit = -1; UpdateResponsiveEditorHeader();
        _editorControlsBar?.ApplyUiScale();
    }

    // The editor gives its height to the video: its one toolbar row sits close under the title bar.
    private Padding RootPadding => new(UiScale.Px(24, 14), _editorHeader ? UiScale.Px(6, 4) : UiScale.Px(20, 12), UiScale.Px(24, 14), UiScale.Px(18, 10));
    private Size TitleRowSize => new(0, _editorHeader ? UiScale.Px(38, 32) : UiScale.Px(44, 32));

    // Everything stays on one row. As space runs out the video details go first (Export also
    // lists them), then Save and Compress shorten to their icons, then Share.
    private void UpdateResponsiveEditorHeader()
    {
        if (_headerLayout is null || _titleRow is null || _editorActionRow is null) return;
        var editing = _activePage == _editorPage;
        if (_editorHeader != editing) { _editorHeader = editing; _headerFit = -1; _titleRow.MinimumSize = TitleRowSize; _root?.Padding = RootPadding; }
        if (!editing) return;
        static int Across(Control control) => control.GetPreferredSize(Size.Empty).Width + control.Margin.Horizontal;
        var room = _headerLayout.ClientSize.Width - _headerLayout.Padding.Horizontal - UiScale.Px(16, 10); if (room < 100) return;
        var title = Across(_back) + Across(_pageTitle) + _clipNavigation.Width + _clipNavigation.Margin.Horizontal;
        var details = _editor?.CompactVideoDetails; var about = details is null ? 0 : Across(details);
        RoundedButton[] quiet = [_saveEditedHeader, _compressHeader]; int Width(bool shortQuiet, bool shortShare) => quiet.Sum(b => b.FinalActionWidth(shortQuiet)) + _quickShare.FinalActionWidth(shortShare) + _quickShare.Margin.Horizontal;
        var fit = title + about + Width(false, false) <= room ? 0 : title + Width(false, false) <= room ? 1 : title + Width(true, false) <= room ? 2 : 3;
        if (details is not null && details.Visible != (fit == 0)) details.Visible = fit == 0;
        if (_headerFit == fit) return; _headerFit = fit;
        _editorActionRow.SuspendLayout();
        foreach (var button in quiet) { button.Short = fit >= 2; button.Width = button.FinalActionWidth(fit >= 2); }
        _quickShare.Short = fit >= 3; _quickShare.Width = _quickShare.FinalActionWidth(fit >= 3);
        _editorActionRow.ResumeLayout(true);
    }
    private Rectangle[] PreferenceSidebarStrips(Control page, int sidebarWidth)
    {
        var pageBounds = _shell.RectangleToClient(page.RectangleToScreen(page.ClientRectangle));
        var bodyRight = pageBounds.Right;
        var title = _shell.RectangleToClient(_pageTitle.RectangleToScreen(_pageTitle.ClientRectangle));
        var titleRight = title.Right + UiScale.Px(8, 5);
        if (pageBounds.Height <= 0 || bodyRight <= sidebarWidth || bodyRight >= _shell.Width ||
            title.Height <= 0 || title.Bottom > pageBounds.Top || titleRight <= sidebarWidth || titleRight >= _shell.Width)
            return [];
        return
        [
            Rectangle.FromLTRB(sidebarWidth, title.Top, titleRight, title.Bottom),
            Rectangle.FromLTRB(titleRight, title.Top, _shell.Width, title.Bottom),
            Rectangle.FromLTRB(sidebarWidth, pageBounds.Top, bodyRight, pageBounds.Bottom),
            Rectangle.FromLTRB(bodyRight, pageBounds.Top, _shell.Width, pageBounds.Bottom)
        ];
    }

    private async Task ToggleSidebarAsync(bool? routeCompact=null)
    {
        if (_shell is null || _disposingResources) return;
        var clipPreviewImages = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        var clipDurationOverlays = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        var clipUnreadOverlays = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        var clipSelectionOverlays = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        var request = ++_sidebarRequest;
        var collapsed = routeCompact ?? !(_pendingSidebarCollapsed ?? _homeNav.CompactNavigation);
        _pendingSidebarCollapsed = collapsed;
        try
        {
            if (_transition.CoversNativeVideo && _transition.Kind != NavigationMotion.Sidebar)
                await _transition.Completion;
            if (IsDisposed || request != _sidebarRequest) return;
            var clipGallery = _activePage == _dashboard ? _dashboard.SavedClipsGallery : _activePage == _libraryPage ? _gallery : null;
            var from = (int)Math.Round(_transition.SidebarEdge ?? _sidebar.Width);
            Rectangle[] ReplayStrips(int width) => _recordingToolbar?.SidebarStrips(_shell, width) ?? [];
            Rectangle[] ActionStrips(int width) => _activePage == _dashboard ? _dashboard.SidebarActionStrips(_shell, width) :
                _activePage == _libraryPage ? LibrarySidebarStrips(width) :
                _activePage == _settingsPage ? PreferenceSidebarStrips(_settingsPage, width) :
                _customisationPage is not null && _activePage == _customisationPage ? PreferenceSidebarStrips(_customisationPage, width) : [];
            var dockBefore = ReplayStrips(_sidebar.Width);
            var actionsBefore = ActionStrips(_sidebar.Width);
            var interruptedStrips = _transition.SidebarDockStripBounds;
            if (interruptedStrips?.Count == dockBefore.Length + actionsBefore.Length)
            {
                dockBefore = interruptedStrips.Take(dockBefore.Length).Select(Rectangle.Round).ToArray();
                actionsBefore = interruptedStrips.Skip(dockBefore.Length).Select(Rectangle.Round).ToArray();
            }
            var currentClipCards = _transition.SidebarClipCards;
            var clipCardsBefore = currentClipCards is { Count: > 0 }
                ? currentClipCards.ToDictionary(card => card.Key, StringComparer.OrdinalIgnoreCase)
                : _transition.CoversNativeVideo ? null : clipGallery?.SidebarCards(_shell);
            if (clipGallery is not null && clipCardsBefore is { Count: > 0 })
                foreach (var key in clipCardsBefore.Keys)
                {
                    if (clipGallery.CopySidebarSelectionOverlay(key) is { } selection) clipSelectionOverlays[key] = selection;
                    // The badge overhangs the card, so it needs its own layer with or without a thumbnail.
                    if (clipGallery.CopySidebarUnreadOverlay(key) is { } unread) clipUnreadOverlays[key] = unread;
                    if (clipGallery.CopySidebarPreview(key) is not { } image) continue;
                    clipPreviewImages[key] = image;
                    if (clipGallery.CopySidebarDurationOverlay(key) is { } duration) clipDurationOverlays[key] = duration;
                }
            Rectangle? clipViewportBefore = _transition.SidebarClipViewportBounds is { } currentViewport
                ? Rectangle.Round(currentViewport)
                : clipCardsBefore is null ? null : clipGallery!.SidebarViewport(_shell);
            var bordersBefore=_recordingToolbar?.SidebarBorders(_shell);
            var toggleFrom = _sidebarToggle.Bounds;
            toggleFrom.X = (int)Math.Round(_transition.ToggleLeft ?? toggleFrom.X);
            toggleFrom.Y = (int)Math.Round(_transition.ToggleTop ?? toggleFrom.Y);
            var toggleAngle = _transition.ToggleAngle ?? (_homeNav.CompactNavigation ? 180 : 0);
            // Cover the shell, including the sidebar, before changing native bounds.
            // Only the compositor moves per frame; native layout commits once.
            var version = _transition.Prepare(_shell, kind: NavigationMotion.Sidebar);
            if (!await _transition.WaitForExitAsync(version) || IsDisposed) return;
            if(routeCompact is null){if(_activePage==_editorPage)_editorSidebarExpanded=!collapsed;else _sidebarCollapsed = collapsed;}
            else _sizingSidebarCompact = null;
            LayoutShell(); _shell.PerformLayout(); _root.PerformLayout();
            await Task.Yield();
            if (IsDisposed || request != _sidebarRequest) return;
            _shell.PerformLayout(); _root.PerformLayout();
            Point? fixedRight=null;
            if(_activePage==_dashboard && _dashboard.Controls.Find("DashboardWidgetColumn",true).FirstOrDefault() is {Visible:true} widgets)
                fixedRight=_shell.PointToClient(widgets.PointToScreen(Point.Empty));
            static IEnumerable<SidebarStrip> PairStrips(Rectangle[] before, Rectangle[] after, bool snapshotBefore = false) =>
                before.Length == after.Length && before.Zip(after).All(pair => pair.First.Top == pair.Second.Top && pair.First.Height == pair.Second.Height)
                    ? before.Zip(after, (start, end) => new SidebarStrip(start, end, snapshotBefore)) : [];
            var replayStrips = PairStrips(dockBefore, ReplayStrips(_sidebar.Width)).ToArray();
            var preferencePage = _activePage == _settingsPage || _activePage == _customisationPage;
            var strips = replayStrips.Concat(PairStrips(actionsBefore, ActionStrips(_sidebar.Width), preferencePage)).ToArray();
            var bordersAfter=_recordingToolbar?.SidebarBorders(_shell);
            var borders=bordersBefore is {Length:2}&&bordersAfter is {Length:2}
                ?bordersBefore.Zip(bordersAfter,(before,after)=>new SidebarStrip(before,after)).ToArray():null;
            var clipCardsAfter = clipGallery?.SidebarCards(_shell);
            var clipCards = clipCardsBefore is { Count: > 0 } && clipCardsAfter is { Count: > 0 }
                ? clipCardsBefore.Where(pair => clipCardsAfter.ContainsKey(pair.Key))
                    .Select(pair => new SidebarClipCard(pair.Key, pair.Value.Bounds, clipCardsAfter[pair.Key].Bounds,
                        pair.Value.PreviewBounds, clipCardsAfter[pair.Key].PreviewBounds, clipCardsAfter[pair.Key].PreviewRadius,
                        clipPreviewImages.GetValueOrDefault(pair.Key), clipCardsAfter[pair.Key].FooterBounds,
                        clipCardsAfter[pair.Key].PreviewUnderlay, pair.Value.PreviewRadius, pair.Value.CardRadius,
                        clipCardsAfter[pair.Key].CardRadius, pair.Value.PreviewHover, clipCardsAfter[pair.Key].PreviewHover,
                        clipDurationOverlays.GetValueOrDefault(pair.Key), clipUnreadOverlays.GetValueOrDefault(pair.Key),
                        SelectionOverlay: clipSelectionOverlays.GetValueOrDefault(pair.Key))).ToArray() : null;
            SidebarStrip? clipViewport = clipCards is { Length: > 0 } && clipViewportBefore is { } beforeViewport
                ? new SidebarStrip(beforeViewport, clipGallery!.SidebarViewport(_shell)) : null;
            await _transition.RevealAsync(_shell, version, new PanelSlide(from, _sidebar.Width, _sidebar.Height, FixedRight:fixedRight,DockStrips:strips,DockBorders:borders,ClipCards:clipCards,ClipViewport:clipViewport,
                Toggle: new SlideToggle(toggleFrom, _sidebarToggle.Bounds, toggleAngle, collapsed ? 180 : 0)));
        }
        catch (Exception error) { _transition.Cancel(); if (!IsDisposed) ReportError("sidebar_transition_failed", error); }
        finally
        {
            foreach (var image in clipPreviewImages.Values) image.Dispose();
            foreach (var image in clipDurationOverlays.Values) image.Dispose();
            foreach (var image in clipUnreadOverlays.Values) image.Dispose();
            foreach (var image in clipSelectionOverlays.Values) image.Dispose();
            if (request == _sidebarRequest)
            {
                _pendingSidebarCollapsed = null;
                if (routeCompact is not null && _sizingSidebarCompact is not null)
                {
                    _sizingSidebarCompact = null;
                    if (!IsDisposed) LayoutShell();
                }
            }
        }
    }

    private void UpdateQuickApply()

    {

        if (_context is null) return;

        var pending = _gameFocus.Checked!=_context.GameFocus || _quickQuality.SelectedItem is RecordingQuality quality && quality != _context.Quality ||

            _quickFps.SelectedItem is int fps && fps != _context.FrameRate ||

            !ScreenTargets(_quickTarget.SelectedItem).Select(display => display.Name).ToHashSet(StringComparer.OrdinalIgnoreCase)
                .SetEquals(_context.SelectedDisplays.Select(display => display.Name));

        _quickApply.Visible = true; _quickApply.Enabled = _canConfigure && pending;
        ((RoundedButton)_quickApply).Emphasized=pending;
        _syncPopout?.Invoke();

    }

    private void BuildDetails(Control page, string title, Label value, string help)

    {

        var layout = new GlassFlow { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(28) };

        layout.Controls.Add(new GlassLabel { Text = title, Font = _headingFont, AutoSize = true });

        layout.Controls.Add(value);

        layout.Controls.Add(new GlassLabel { Text = help, AutoSize = true, MaximumSize = new Size(800, 0), Margin = new Padding(0, 12, 0, 24) });

        page.Controls.Add(layout);

    }

    private int NavigationHeaderHeight => _root.Padding.Top + _root.GetRowHeights().FirstOrDefault();
    private async Task<int> Navigate(Control page, bool animate = true, bool loading = false, Rectangle? origin = null)

    {


        if (EditorBusy) return 0;
        _editor?.SettleSection();
        if (page == _editorPage) EnsureEditor();
        else if (page == _helpPage) EnsureHelpBuilt();
        if (_transition.Kind is NavigationMotion.Sidebar or NavigationMotion.Inspector && _transition.CoversNativeVideo)
            await _transition.Completion;
        if (IsDisposed || _disposingResources) return -1;

        if (_activePage == page && !loading && (_pendingPage == page || !_transition.CoversNativeVideo)) return 0;

        ExitVideoFullscreen();

        var leavingEditor = _activePage == _editorPage && page != _editorPage;

        var kind = loading ? NavigationMotion.OpenClip : leavingEditor ? NavigationMotion.CloseClip : NavigationMotion.Page;

        int FallbackRank(Control? candidate) => candidate == _helpPage ? 4 : (_customisationPage is not null && candidate == _customisationPage) ? 3 : candidate == _settingsPage ? 2 : candidate == _libraryPage || candidate == _editorPage ? 1 : 0;
        var fromNav = SidebarButtonFor(_activePage);
        var toNav = SidebarButtonFor(page);
        var backwards = leavingEditor || (fromNav != toNav && fromNav.Top != toNav.Top
            ? toNav.Top < fromNav.Top
            : FallbackRank(page) < FallbackRank(_activePage));

        _pendingPage = page;
        var clipRoute=kind is NavigationMotion.OpenClip or NavigationMotion.CloseClip;
        // The highlight answers the press. It moves on its own while the page is built.
        HighlightNavigation(page);
        if (leavingEditor && animate) _sidebar.HoldHighlight();
        if (animate && !clipRoute) _pageTitle.Text = NavigationTitle(page);
        var sidebarFrom=_sidebar.Width;var toggleFrom=_sidebarToggle.Bounds;
        var editorViewport=_shell!.RectangleToClient(_root.RectangleToScreen(_root.ClientRectangle));
        var homeLibraryRoute = _tourSample is null && ((_activePage == _dashboard && page == _libraryPage) ||
            (_activePage == _libraryPage && page == _dashboard));
        // The root viewport stays fixed when its auto-sized heading changes the
        // content row; keep the existing shared dock viewport for Home ↔ Clips.
        var surface = _routeSurface = clipRoute ? _shell : homeLibraryRoute ? _pages : _root;
        var pageHeaderHeight = kind == NavigationMotion.Page && surface == _root ? NavigationHeaderHeight : 0;
        _routeSidebar=null;_routeClipViewport=null;
        var transition = animate ? _transition.Prepare(surface, loading, backwards, kind: kind,
            headerHeight: pageHeaderHeight, origin: origin is { } bounds ? surface.RectangleToClient(bounds) : null) : 0;

        if (!animate) _transition.Cancel();

        // Present the outgoing cover before changing any native HWND/layout.
        if (!await _transition.WaitForExitAsync(transition) && (_pendingPage != page || _transition.CoversNativeVideo)) return -1;
        if (!_transition.CoversNativeVideo) transition = 0;

        var presentation = _transition.Completion;
        _hoverPreview.DeferUntil(presentation);
        var destinationGallery = page == _dashboard ? _dashboard.SavedClipsGallery : page == _libraryPage ? _gallery : null;
        if (leavingEditor && transition != 0 && destinationGallery is not null)
            _ = destinationGallery.DeferThumbnailLoadingAsync(presentation);

        SettleInspector();

        var releasedPath = leavingEditor ? _preview.LoadedPath : null;
        if(leavingEditor)Gallery.ClearSelection();
        if(leavingEditor)foreach(var gallery in Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>())gallery.ClearSelection();
        if (page != _editorPage) { _editor?.ClearTransientFeedback();CancelAnalysis(); if (_preview.LoadedPath is not null) _preview.Pause(); }

        // Header, capture toolbar and page visibility form one layout change.

        // Reflowing after each property makes Settings navigation noticeably stall.

        _shell!.SuspendLayout();_root.SuspendLayout(); _contentLayout.SuspendLayout(); _pages.SuspendLayout();

        try

        {

            if(page==_editorPage&&_activePage!=page)_editorSidebarExpanded=false;
            _activePage = page;
            if (!string.IsNullOrEmpty(_appliedUiScaleKey)) ApplyActivePageUiScale(_appliedUiScaleKey);

            foreach (Control candidate in _pages.Controls) candidate.Visible = candidate == page;

            page.BringToFront(); UpdateNavigation(highlight: false);
            if(clipRoute)LayoutShell(defer:false);
            if (loading && page == _editorPage && _tourSample is not null && ReferenceEquals(_selectedClip, _tourSample))
            {
                _inspectorExpanded = true;
                SettleInspector();
            }

        }

        finally

        {

            _pages.ResumeLayout(false); _contentLayout.ResumeLayout(false); _root.ResumeLayout(true);_shell.ResumeLayout(true);

        }

        // Visibility changed while docking was suspended. Commit the active
        // page's fill bounds even when the host itself did not change size.
        _contentLayout.PerformLayout(); _pages.PerformLayout(); _contentLayout.Invalidate(true);

        if(clipRoute)
        {
            _shell.PerformLayout();_root.PerformLayout();_pages.PerformLayout();
            _routeClipViewport=leavingEditor?editorViewport:_shell.RectangleToClient(_root.RectangleToScreen(_root.ClientRectangle));
            _routeSidebar=new(sidebarFrom,_sidebar.Width,_sidebar.Height,
                Toggle:new(toggleFrom,_sidebarToggle.Bounds,sidebarFrom<100?180:0,_sidebar.Width<100?180:0));
        }
        if (leavingEditor && page == _libraryPage) _gallery.Focus();
        if (leavingEditor)
        {
            // Use the actual destination even when returning to Home from Clips.
            var originControl = page == _clipReturnPage ? _clipSource : null;
            var destination = originControl is { Visible: true, IsDisposed: false } source && source is not ClipGallery
                ? source.RectangleToScreen(source.ClientRectangle)
                : _clipOriginClip is { } clip ? destinationGallery?.VisibleClipBounds(clip) : null;
            _transition.SetClipOrigin(transition, destination is {} targetBounds ? surface.RectangleToClient(targetBounds) : null);
        }

        // Cached posters appear immediately; slow decoding must not delay a click.
        if (page == _libraryPage && _tourSample is { } sample)
        {
            _gallery.SelectPath(sample.Path, open: false, ensureVisible: true);
            await _gallery.PrepareVisibleThumbnailsAsync();
            if (IsDisposed || _pendingPage != page) return -1;
        }
        else if (page == _libraryPage)
        {
            var prep = _gallery.PrepareVisibleThumbnailsAsync();
            if (transition != 0 && (homeLibraryRoute || clipRoute))
            {
                await Task.WhenAny(prep, Task.Delay(120));
                if (IsDisposed || _pendingPage != page) return -1;
            }
        }
        else if (page == _dashboard) _ = _dashboard.PrepareVisibleAsync();

        // Leaving the editor also opens the menu. The highlight arrives first.
        if (leavingEditor) { await _sidebar.ReleaseHighlight(); if (IsDisposed || _pendingPage != page) return -1; }
        if (!loading)
        {
            var reveal = _transition.RevealAsync(surface, transition, _routeSidebar, headerHeight:pageHeaderHeight, clipViewport:_routeClipViewport);
            if (releasedPath is not null) _ = ReleaseHiddenPreviewAsync(reveal,releasedPath);
            if (animate && !clipRoute) await reveal;
            if(leavingEditor){await reveal;if(!IsDisposed&&_activePage==page){page.Invalidate(true);page.Update();}}
        }

        UpdateMetricsTimer();
        _settledClientSize = ClientSize;
        _settledRegions = CaptureResizeRegions();

        // Responsive layout may resize the snapshot's host during this commit.
        // Losing that visual cover must not cancel the user's clip-open request.
        if (_activePage != page || _pendingPage != page) return -1;
        return _transition.CoversNativeVideo ? transition : 0;

    }

    private async Task ReleaseHiddenPreviewAsync(Task presentation,string path)
    {
        try
        {
            await presentation;
            while (!IsDisposed && !_disposingResources && _activePage != _editorPage && _transition.CoversNativeVideo) await _transition.Completion;
            if (!IsDisposed && !_disposingResources && _activePage != _editorPage && _preview.LoadedPath == path) _preview.Release();
        }
        catch (Exception error) { if (!IsDisposed && !_disposingResources) _context.ReportUiError("preview_release_failed",error); }
    }

    private void AnimateLayoutChange(Action change)

        => _ = AnimateLayoutChangeAsync(change);

    private async Task AnimateLayoutChangeAsync(Action change)

    {

        if (_transition.Kind is NavigationMotion.Sidebar or NavigationMotion.Inspector && _transition.CoversNativeVideo)
            await _transition.Completion;
        if (IsDisposed || _disposingResources) return;
        _editor?.SettleSection();
        var version = _transition.Prepare(_root, layoutOnly: true);
        if (!await _transition.WaitForExitAsync(version)) return;
        change(); _root.PerformLayout();

        _ = _transition.RevealAsync(_root, version);

    }

    private void UpdateMetricsTimer()

    {

        if (_dashboard is null || IsDisposed || _disposingResources) return;

        var active = !_gamingUiPaused && Visible && WindowState != FormWindowState.Minimized ||
            _statsWindow is { Visible: true, WindowState: not FormWindowState.Minimized };

        if (active && !_metricsTimer.Enabled)

        {

            _lastCpu = ReadSelfProcessStats().Cpu; _lastCpuTime = Stopwatch.GetTimestamp();

            _metricsTimer.Start();
            if (!_gamingUiPaused) _ = RefreshStorageAsync();

        }

        else if (!active) _metricsTimer.Stop();
        if (!Visible || WindowState == FormWindowState.Minimized) { _transition.Cancel(); SettleInspector(); }

    }

    internal async Task PrepareLaunchAsync()
    {
        await Task.WhenAny(Task.WhenAll(RefreshClipsAsync(), RefreshStorageAsync()), Task.Delay(1800));
        if (IsDisposed) return;
        UpdateDetectedGame();
        await Task.WhenAny(_dashboard.PrepareVisibleAsync(waitForCompletion: true), Task.Delay(2200));
        if (!IsDisposed) { SampleMetrics(); Update(); }
    }

    internal LaunchRevealRegions CaptureLaunchRevealRegions(Rectangle visibleBounds)
    {
        if (_sidebarToggle.Left == 0 && _sidebar.IsHandleCreated) LayoutShell(defer: false);
        var w = Math.Max(1, visibleBounds.Width);
        var h = Math.Max(1, visibleBounds.Height);
        int RelX(Control c) => Math.Clamp(c.PointToScreen(Point.Empty).X - visibleBounds.Left, 0, w);
        int RelY(Control c) => Math.Clamp(c.PointToScreen(Point.Empty).Y - visibleBounds.Top, 0, h);
        var sidebarW = _sidebar.Visible && _sidebar.IsHandleCreated
            ? Math.Clamp(RelX(_sidebar) + _sidebar.Width, 0, w)
            : 0;
        var statusTop = _shellStatus.Visible && _shellStatus.IsHandleCreated
            ? Math.Clamp(RelY(_shellStatus), 0, h)
            : h;
        var contentTop = _contentHost.IsHandleCreated ? Math.Clamp(RelY(_contentHost), 0, statusTop) : 0;
        var pagesTop = _pages.IsHandleCreated ? Math.Clamp(RelY(_pages), contentTop, statusTop) : contentTop;

        var splitX = w;
        if (_dashboard.Visible && _dashboard.IsHandleCreated)
        {
            var rightWidget = _dashboard.Controls.Find("DashboardPerformance", true).FirstOrDefault()
                ?? _dashboard.Controls.Find("DashboardSpecifications", true).FirstOrDefault();
            if (rightWidget is { Visible: true, IsHandleCreated: true })
            {
                var rx = RelX(rightWidget);
                if (rx > sidebarW + 40 && rx < w - 40) splitX = rx;
            }
        }

        var titleBar = new Rectangle(sidebarW, 0, Math.Max(0, w - sidebarW), contentTop);
        var sidebar = new Rectangle(0, 0, sidebarW, statusTop);
        var replay = new Rectangle(sidebarW, contentTop, Math.Max(0, w - sidebarW), Math.Max(0, pagesTop - contentTop));
        var clips = new Rectangle(sidebarW, pagesTop, Math.Max(0, splitX - sidebarW), Math.Max(0, statusTop - pagesTop));
        var widgets = new Rectangle(splitX, pagesTop, Math.Max(0, w - splitX), Math.Max(0, statusTop - pagesTop));
        var status = new Rectangle(0, statusTop, w, Math.Max(0, h - statusTop));
        var brandClipTarget = RectangleF.Empty;
        if (_sidebar.Visible && _sidebar.IsHandleCreated && !_homeNav.CompactNavigation && SidebarBrandBounds() is { Width: > 8f } brandRect)
        {
            var localClip = LaunchArtwork.BrandLockupClipRect(brandRect);
            brandClipTarget = new RectangleF(RelX(_sidebar) + localClip.X, RelY(_sidebar) + localClip.Y, localClip.Width, localClip.Height);
        }
        return new(titleBar, sidebar, replay, clips, widgets, status, brandClipTarget);
    }

    internal RectangleF SidebarBrandBounds(bool forceExpanded = false)
    {
        if (!forceExpanded && _homeNav.CompactNavigation) return RectangleF.Empty;
        var padX = (float)UiScale.Px(14, 10);
        var expToggleSize = UiScale.Px(32, 24);
        var expToggleY = UiScale.Px(10, 7);
        var expToggleLeft = Math.Max(padX, UiScale.SidebarExpandedWidth - expToggleSize - UiScale.Px(18, 12));
        var width = Math.Max(0f, expToggleLeft - UiScale.Px(8, 6) - padX);
        return new RectangleF(padX, expToggleY, width, expToggleSize);
    }

    internal RectangleF CollapsedBrandClipBounds()
    {
        var collapsedW = UiScale.SidebarCollapsedWidth;
        var clipW = (float)UiScale.Px(26, 20);
        var clipH = clipW * SignatureLogoVector.ClipHeight / SignatureLogoVector.ClipWidth;
        return new RectangleF((collapsedW - clipW) / 2f, UiScale.Px(10, 7), clipW, clipH);
    }

    private void SampleMetrics()

    {
        if (IsDisposed || _disposingResources) return;

        var self = ReadSelfProcessStats();

        var now = Stopwatch.GetTimestamp(); var cpu = self.Cpu;

        var seconds = Stopwatch.GetElapsedTime(_lastCpuTime, now).TotalSeconds;

        var usage = seconds <= 0 ? 0 : Math.Clamp((cpu - _lastCpu).TotalSeconds / seconds / Environment.ProcessorCount * 100, 0, 100);

        _lastCpu = cpu; _lastCpuTime = now; _dashboard.UpdateUsage(usage, self.WorkingSet, self.PrivateBytes);

        if (_statsWindow is not null)
        {
            var profile = _context.Quality.Profile();
            var estBytes = (long)(profile.Bitrate / 8.0 * Math.Max(1, _context.ReplaySeconds));
            var targetDesc = _gameFocus.Checked ? "Game Only" : (_quickTarget.SelectedItem is InstantReplay.Poc.Platform.Display d ? DisplayLabel(d) : _quickTarget.Text);
            _statsWindow.UpdateTelemetry(new TelemetrySnapshot(
                usage,
                self.WorkingSet,
                self.PrivateBytes,
                estBytes,
                _context.IsRecording,
                _context.FrameRate,
                $"{profile.Height}p",
                (int)(profile.Bitrate / 1_000_000),
                _context.EncoderDescription,
                _context.CaptureMicrophone,
                _context.ReplaySeconds,
                string.IsNullOrWhiteSpace(targetDesc) ? "Display" : targetDesc,
                _context.Shortcut.Name,
                _context.ClipsDirectory,
                _dashboard.CurrentSpecifications.Cpu,
                _dashboard.CurrentSpecifications.Gpu,
                _context.DetectedGame,
                _context.GamingModeActive,
                _context.RecordingSessions.Sum(session => session.CaptureBacklogDrops)));
        }

    }

    private Task RefreshStorageAsync()

    {

        if (!_storageJob.IsCompleted || IsDisposed) return _storageJob;

        return _storageJob = ReadStorageAsync();

    }

    private async Task ReadStorageAsync()

    {

        var folder = _context.ClipsDirectory;

        var snapshot = await Task.Run(() =>

        {

            try

            {

                long bytes = 0; var count = 0;

                foreach (var file in new DirectoryInfo(folder).EnumerateFiles())

                {

                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Name.Contains(".partial.", StringComparison.OrdinalIgnoreCase)) continue;

                    if (!file.Extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) && !file.Extension.Equals(".m4a", StringComparison.OrdinalIgnoreCase)) continue;

                    try { bytes += file.Length; count++; } catch (FileNotFoundException) { }

                }

                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!);

                return new StorageSnapshot(bytes, drive.AvailableFreeSpace, drive.TotalSize, count);

            }

            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)

            { return new StorageSnapshot(0, 0, 0, 0, "Storage unavailable. Check that the clips folder and drive are accessible."); }

        });

        if (IsDisposed || !string.Equals(folder, _context.ClipsDirectory, StringComparison.OrdinalIgnoreCase)) return;

        _storageReadAt = DateTime.UtcNow; _lastStorage = snapshot; _dashboard.UpdateStorage(snapshot); _statsWindow?.UpdateStorage(snapshot);

        _storageValue.Text = snapshot.Error ?? $"{DashboardView.SizeLabel(snapshot.ClipBytes)} in {snapshot.Files} saved files\r\n{DashboardView.SizeLabel(snapshot.FreeBytes)} free of {DashboardView.SizeLabel(snapshot.TotalBytes)} drive capacity\r\n\r\n{folder}";

    }

    internal void ShowStatsWindow()
    {
        if (_statsWindow is not null) { if (_statsWindow.WindowState == FormWindowState.Minimized) _statsWindow.WindowState = FormWindowState.Normal; _statsWindow.Activate(); return; }
        var window = _statsWindow = new RecorderStatsWindow();
        if (_lastStorage is not null) window.UpdateStorage(_lastStorage);
        window.FormClosed += (_, _) => { _statsWindow = null; UpdateMetricsTimer(); };
        window.VisibleChanged += (_, _) => UpdateMetricsTimer(); window.Resize += (_, _) => UpdateMetricsTimer();
        window.Show(); UpdateMetricsTimer(); SampleMetrics();
    }

    internal bool EditorLayoutCovered=>_transition.CoversNativeVideo;
    internal Task TimelineTransition=>_editorWorkspace?.TrackTransition??Task.CompletedTask;
    internal void ToggleInspector()=>_ = ToggleInspectorAsync();
    internal Task InspectorMotion=>_editorWorkspace?.PaneMotion??Task.CompletedTask;
    private Task ToggleInspectorAsync(Action? prepareExpanded=null)=>SetInspectorAsync(!_inspectorExpanded,null,prepareExpanded);
    // A new request changes where the moving pane is heading. Nothing waits for it to finish.
    private async Task SetInspectorAsync(bool expanded,double? velocity,Action? prepareExpanded=null)
    {
        if (_editorBody is null || _editorWorkspace is not { } workspace || _editor is not { } editor) return;
        if (EditorBusy || _dockingInspector || !_editorPage.Visible)
        {
            // A drag that cannot finish returns to the state it started from.
            if (velocity is not null) { _inspectorToggle.Text = _inspectorExpanded ? "Hide editing tools" : "Show editing tools"; SettleInspector(); }
            return;
        }
        try
        {
            editor.SettleSection();
            _inspectorExpanded = expanded;
            _inspectorToggle.Text = expanded ? "Hide editing tools" : "Show editing tools";
            if (expanded)
            {
                editor.SetPaneExpanded(true); PlaceInspectorContent();
                prepareExpanded?.Invoke(); editor.PerformLayout();
            }
            else editor.BeginPaneClose();
            await workspace.SpringInspector(expanded, velocity, prepareExpanded is not null);
        }
        catch (Exception error) { if (!IsDisposed) { SettleInspector(); ReportError("inspector_transition_failed", error); } }
    }
    private void BeginInspectorDrag()
    {
        if (_editor is not { } editor) return;
        editor.SettleSection(); editor.ShowPaneContent(true); PlaceInspectorContent(); _editorWorkspace?.RaiseStage();
    }
    // The settings keep their open width while the edge moves across them.
    private void PlaceInspectorContent()
    {
        if (_editor is not { } editor) return;
        if (_editorWorkspace is { OpenPaneWidth: > 0 } sized) editor.OpenWidth = sized.OpenPaneWidth;
        var width = editor.PaneContentVisible && _editorWorkspace is { } workspace ? Math.Max(workspace.OpenPaneWidth, 1) : _inspectorHost.Width;
        editor.SetBounds(_inspectorRight ? _inspectorHost.Width - width : 0, 0, width, _inspectorHost.Height);
    }

    private async Task MoveInspectorAsync()
    {
        if (EditorBusy || _dockingInspector || _editorWorkspace?.PaneMoving == true || _editorBody is null || _editorWorkspace is null || !_editorPage.Visible || _editor is not { } editor) return;
        _dockingInspector = true; var resumeVideo=false; string? movingClip=null;
        try
        {
            if (_transition.CoversNativeVideo) await _transition.Completion;
            if (IsDisposed || !_editorPage.Visible) return;
            _editor?.SettleSection();
            resumeVideo=_preview.IsPlaying; movingClip=_preview.LoadedPath; if(resumeVideo)_preview.Pause();
            Rectangle Bounds(Control c) => _editorBody.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
            var paneBefore = Bounds(_inspectorHost); var videoBefore = Bounds(_previewHost);
            var timelineBounds=Bounds(_editorWorkspace.Deck);
            var version = _transition.Prepare(_editorBody, kind: NavigationMotion.Layout, freezePainting: true);
            var targetRight=!_inspectorRight;var width=paneBefore.Width;var total=_editorBody.ClientSize.Width;
            var paneAfter=new Rectangle(targetRight?total-width:0,0,width,paneBefore.Height);
            var videoAfter=new Rectangle(targetRight?0:total-videoBefore.Width,0,videoBefore.Width,videoBefore.Height);
            var move=editor.Controls.Find("MoveEditorTools",true).OfType<RoundedButton>().Single();
            var iconBounds=_editorBody.RectangleToClient(move.RectangleToScreen(move.ClientRectangle));
            var items=new List<ToolDisclosureItem>
            {
                new("DockTimeline",timelineBounds,timelineBounds,0,0,TranslateSnapshot:true),
                new("DockVideo",videoBefore,videoAfter,videoAfter.Height,0,TranslateSnapshot:true)
            };
            // The rail changes edge, so it crosses the pane instead of jumping at the end.
            var railWidth=Math.Min(width,editor.Rail.Width+1);var bodyWidth=width-railWidth;
            Rectangle Part(Rectangle pane,bool right,bool rail)=>new(pane.X+(rail?right?bodyWidth:0:right?0:railWidth),pane.Y,rail?railWidth:bodyWidth,pane.Height);
            if(!_inspectorExpanded)items.Add(new("DockTools",paneBefore,paneAfter,paneAfter.Height,12,TranslateSnapshot:true));
            else
            {
            items.Add(new("DockTools",Part(paneBefore,_inspectorRight,false),Part(paneAfter,targetRight,false),paneAfter.Height,12,TranslateSnapshot:true,
                IconTurn:new(move,iconBounds,0,180),SecondaryIconTurn:new(_inspectorToggle,_editorBody.RectangleToClient(_inspectorToggle.RectangleToScreen(_inspectorToggle.ClientRectangle)),0,180)));
            items.Add(new("DockRail",Part(paneBefore,_inspectorRight,true),Part(paneAfter,targetRight,true),paneAfter.Height,12,TranslateSnapshot:true));
            }
            await _transition.RevealAsync(_editorBody,version,tools:items,
                settleNativeVideo:true,commitAfterMotion:()=>{_inspectorRight=targetRight;SettleInspector();_editorBody.PerformLayout();});
            SaveWindowPreferences();
        }
        catch (Exception error) { _transition.Cancel(); if (!IsDisposed) { SettleInspector(); ReportError("editor_docking_failed", error); } }
        finally { if(resumeVideo&&!IsDisposed&&_editorPage.Visible&&movingClip is not null&&_preview.LoadedPath==movingClip)_preview.Play(); _dockingInspector = false; }
    }

    private void SettleInspector()

    {

        if (_editorBody is null || _editor is not { } editor) return;

        _inspectorToggle.Text = _inspectorExpanded ? "Hide editing tools" : "Show editing tools";
        if(!_inspectorExpanded)editor.SetPaneExpanded(false);
        _editorWorkspace?.ConfigureInspector(_inspectorHost,_inspectorExpanded,_inspectorRight);
        _inspectorHost.Visible = true;
        editor.SetPaneExpanded(_inspectorExpanded); editor.SetDockSide(_inspectorRight); PlaceInspectorContent();

    }

    internal void ToggleVideoFullscreen()

    {

        if (_fullscreenWindow is not null) { ExitVideoFullscreen(); return; }

        if (!_editorPage.Visible || _preview.LoadedPath is null) return;

        _fullscreenWindow = new VideoFullscreen(_preview, _previewHost);

        _fullscreenWindow.FormClosed += (_, _) => _fullscreenWindow = null;

        _fullscreenWindow.Show(this);

    }

    private void ExitVideoFullscreen() => _fullscreenWindow?.Close();

    private static (TimeSpan Cpu, long WorkingSet, long PrivateBytes) ReadSelfProcessStats()
    {
        var handle = GetCurrentProcess();
        var cpu = GetProcessTimes(handle, out _, out _, out var kernel, out var user)
            ? TimeSpan.FromTicks(kernel + user)
            : TimeSpan.Zero;
        var mem = new ProcessMemoryCountersEx { cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx>() };
        return K32GetProcessMemoryInfo(handle, ref mem, mem.cb)
            ? (cpu, (long)mem.WorkingSetSize, (long)mem.PrivateUsage)
            : (cpu, 0, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx
    {
        public uint cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(nint hProcess, out long lpCreationTime, out long lpExitTime, out long lpKernelTime, out long lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool K32GetProcessMemoryInfo(nint hProcess, ref ProcessMemoryCountersEx ppsmemCounters, uint cb);

}



internal sealed class VideoFullscreen : Form

{

    private readonly ClipPreview _preview;

    private readonly Control _home;

    internal VideoFullscreen(ClipPreview preview, Control home)

    {

        _preview = preview; _home = home;

        Text = "Bread Clip — fullscreen video"; Name = "FullscreenVideo";

        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;

        Bounds = Screen.FromControl(home).Bounds; BackColor = Color.Black; KeyPreview = true; ShowInTaskbar = false;

        Controls.Add(preview); preview.SetFullscreen(true);

        KeyDown += (_, args) => { if (args.KeyCode is Keys.Escape or Keys.F11) { Close(); args.Handled = args.SuppressKeyPress = true; } };

    }

    protected override void OnFormClosing(FormClosingEventArgs args)

    {

        _home.Controls.Add(_preview); _preview.Dock = DockStyle.Fill; _preview.SetFullscreen(false);

        base.OnFormClosing(args);

    }

}


