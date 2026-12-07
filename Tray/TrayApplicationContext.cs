using System.Diagnostics;
using System.Drawing;
using System.Media;
using InstantReplay.Poc;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class TrayApplicationContext : ApplicationContext
{
    private static readonly (string Label, int Seconds)[] Durations =
    [
        ("30 seconds", 30), ("1 minute", 60), ("2 minutes", 120),
        ("3 minutes", 180), ("4 minutes", 240), ("5 minutes", 300)
    ];

    private string _clipsDirectory;
    private string? _storageStartupError;
    private readonly string _preferencesPath;
    private readonly RotatingLogWriter _logWriter;
    private readonly JsonLog _log;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _icon;
    private readonly Icon _trayBrand = AppBrand.CreateWindowIcon();
    private readonly ToolStripMenuItem _status;
    private readonly ToolStripMenuItem _lastSaved;
    private readonly ToolStripMenuItem _displays;
    private readonly ToolStripMenuItem _save;
    private readonly ToolStripMenuItem _frameRates;
    private readonly ToolStripMenuItem _exit;
    private RecorderWindow? _window;
    private RollingSession? _session;
    private GlobalHotkeys? _hotkeys;
    private Task? _hotkeyLoop;
    private Task? _failureTask;
    private Task? _exitTask;
    private TaskCompletionSource? _activeOperation;
    private CancellationTokenSource? _failureWatch;
    private bool _busy;
    private bool _stopping;
    private bool _exiting;
    private bool _initializing = true;
    private readonly TaskCompletionSource _startupReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _recordingRequested = true;
    private readonly System.Windows.Forms.Timer _recordingRetry = new() { Interval = 5000 };
    internal bool RecordingRequested => _recordingRequested;
    internal string? LastErrorMessage { get; private set; }
    internal string? LastErrorDetails { get; private set; }
    private Display? _selectedDisplay;
    private int _frameRate;
    private bool _captureMicrophone;
    private AudioMixSettings _audioMix;
    private string? _microphoneDeviceId;
    internal string? MicrophoneDeviceId => _microphoneDeviceId;
    internal LocalCaptionService Captions { get; }
    private RecordingQuality _quality;
    private readonly RecordingEdgeTab? _edgeTab;
    private readonly ConfirmationSounds _confirmationSounds;
    internal AppearancePreferences Appearance { get; private set; } = new();
    internal event Action? AppearanceChanged;
    private Task<bool>? _borderAccess;
    private bool _usingEdgeTab;
    private double _estimatedSaveMs = 580;
    internal ReplayShortcut Shortcut { get; private set; }

    public TrayApplicationContext(string? appDirectory = null, bool enableEdgeTab = true, bool startRecording = true)
    {
        _recordingRequested = startRecording;
        appDirectory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstantReplay");
        Directory.CreateDirectory(appDirectory);
        appDirectory = WindowsStorage.ResolveDirectory(appDirectory);
        Captions = new LocalCaptionService(appDirectory);
        _logWriter = new RotatingLogWriter(Path.Combine(appDirectory, "recorder.jsonl"));
        _log = new JsonLog(_logWriter);
        _preferencesPath = Path.Combine(appDirectory, "settings.json");
        _audioMixSave.Tick += (_, _) => CommitAudioMix();
        _replayLengthSave.Tick += (_, _) => { _replayLengthSave.Stop(); PersistFrameRate(); };
        _recordingRetry.Tick += async (_, _) => await RetryRecordingAsync();
        Creator = CreatorSettings.Load(appDirectory);
        CompanionPreferences = DesktopCompanionPreferences.Load(appDirectory);
        _gameTracker.Changed+=UpdateGameMetrics;
        _gameTracker.ForegroundSampled += () => UpdateGamingMode();
        _confirmationSounds = new ConfirmationSounds(appDirectory);
        Appearance = AppearancePreferences.Load(appDirectory, _log);
        UiMotion.AllowWindowsOverride = Appearance.EnableAnimationsWhenWindowsDisablesThem;
        WindowTheme.Configure(Appearance, refresh: false);
        var defaultClips = Path.Combine(appDirectory, "Clips");
        var selectedClips = RecorderPreferences.LoadClipsDirectory(_preferencesPath, _log);
        try { _clipsDirectory = ClipStorage.Prepare(selectedClips ?? defaultClips); }
        catch (Exception error) when (selectedClips is not null && error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            _log.Error("saved_clips_directory_unavailable", error);
            _storageStartupError = $"Your selected clips folder is unavailable. New clips will go to {defaultClips}. Choose a folder in Settings.";
            _clipsDirectory = ClipStorage.Prepare(defaultClips);
        }
        if (enableEdgeTab)
        {
            _edgeTab = new RecordingEdgeTab(() => _session?.MicrophoneLevel ?? 0,()=>_session?.DiscordLevel??0);
            _edgeTab.Configure(Appearance);
            _edgeTab.Unavailable += error =>
            {
                _log.Error("recording_indicator_unavailable", error);
                if (_usingEdgeTab)
                {
                    try { foreach (var session in RecordingSessions) session.RequireCaptureBorder(); }
                    catch (Exception restore) { _log.Error("capture_border_restore_failed", restore); }
                    _usingEdgeTab = false; EndIndicators();
                }
            };
        }
        Shortcut = RecorderPreferences.LoadShortcut(_preferencesPath, _log);
        _frameRate = RecorderPreferences.LoadFrameRate(_preferencesPath, _log);
        if (!VideoFrameRate.Presets.Contains(_frameRate)) _frameRate = VideoFrameRate.Default;
        _captureMicrophone = RecorderPreferences.LoadMicrophone(_preferencesPath, _log);
        _audioMix = RecorderPreferences.LoadAudioMix(_preferencesPath, _log);
        _microphoneDeviceId = RecorderPreferences.LoadMicrophoneDevice(_preferencesPath, _log);
        _quality = RecorderPreferences.LoadQuality(_preferencesPath, _log);
        _displayNames = RecorderPreferences.LoadDisplayNames(_preferencesPath, _log);
        ReplaySeconds = RecorderPreferences.LoadReplaySeconds(_preferencesPath, _log);
        _frameRate = Math.Min(_frameRate, _quality.MaximumFrameRate());

        _status = new ToolStripMenuItem("Starting…") { Enabled = false };
        _lastSaved = new ToolStripMenuItem("No clips saved this session") { Enabled = false };
        _displays = new ToolStripMenuItem("Display");
        _displays.DropDownOpening += (_, _) => RefreshDisplays();
        _frameRates = new ToolStripMenuItem();
        foreach (var rate in VideoFrameRate.Presets)
        {
            var item = new ToolStripMenuItem($"{rate} FPS") { Tag = rate };
            item.Click += async (_, _) => await SetFrameRateAsync(rate, ConfirmReplayHistoryReset);
            _frameRates.DropDownItems.Add(item);
        }
        UpdateFrameRateMenu();
        _save = new ToolStripMenuItem("Save previous") { Enabled = false };
        var configuredSave = new ToolStripMenuItem("Configured duration");
        configuredSave.Click += async (_, _) => await SaveAsync(ReplaySeconds);
        _save.DropDownOpening += (_, _) => configuredSave.Text = $"Configured duration · {ReplayDuration.Label(ReplaySeconds)}";
        _save.DropDownItems.Add(configuredSave); _save.DropDownItems.Add(new ToolStripSeparator());
        foreach (var (label, seconds) in Durations)
        {
            var item = new ToolStripMenuItem(label);
            item.Click += async (_, _) => await SaveAsync(seconds);
            _save.DropDownItems.Add(item);
        }

        var openClips = new ToolStripMenuItem("Open clips folder");
        openClips.Click += (_, _) => OpenClipsFolder();
        var openWindow = new ToolStripMenuItem("Open Bread Clip");
        openWindow.Click += (_, _) => ShowWindow();
        var hideWindow = new ToolStripMenuItem("Hide to tray");
        hideWindow.Click += (_, _) => _window?.Hide();
        var revealStatus = new ToolStripMenuItem("Show recording status");
        revealStatus.Click += (_, _) => _edgeTab?.Reveal();
        _exit = new ToolStripMenuItem("Exit");
        _exit.Click += async (_, _) => await ExitAsync();
        _menu = new ContextMenuStrip { Font=UiFonts.Default,Padding=new Padding(6),ShowImageMargin=false };
        _menu.Items.Add(new ToolStripMenuItem("Bread Clip"){Enabled=false,Tag="BreadBrand",Padding=new Padding(0,10,0,8),TextAlign=ContentAlignment.MiddleLeft});
        void StyleMenu(ToolStripDropDown menu)
        {
            menu.Padding=new Padding(6);MenuCorners.Apply(menu);
            foreach(ToolStripItem item in menu.Items)
            {
                if(item is ToolStripSeparator)continue;
                item.Padding=new Padding(12,7,12,7);
                if(item is ToolStripMenuItem nested){nested.DropDown.Font=UiFonts.Default;if(nested.DropDownItems.Count>0)StyleMenu(nested.DropDown);}
            }
        }
        _menu.Opening+=(_,_)=>StyleMenu(_menu);
        _menu.Opening += (_, _) => revealStatus.Enabled = _usingEdgeTab && IsRecording;
        _menu.Items.AddRange([openWindow, hideWindow, revealStatus, new ToolStripSeparator(), _status, _lastSaved, new ToolStripSeparator(), _displays, _frameRates, _save,
            openClips, new ToolStripSeparator(), _exit]);
        _icon = new NotifyIcon
        {
            Icon = _trayBrand,
            Text = "Bread Clip",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => ShowWindow();
        Application.Idle += StartOnIdle;
    }

    internal string ClipsDirectory => _clipsDirectory;
    internal string AppDirectory => Path.GetDirectoryName(_preferencesPath)!;
    internal bool RecordOnLaunch => FirstRunState.RecordOnLaunch(AppDirectory);
    internal void SetRecordOnLaunch(bool enabled) => FirstRunState.Complete(AppDirectory, enabled);
    internal void SetAppearance(AppearancePreferences preferences)
    {
        preferences=preferences.Validate();
        preferences.Save(AppDirectory); // Publish first; failures leave the current UI intact.
        var libraryViewOnly = preferences == Appearance with { GroupClipsByDate = preferences.GroupClipsByDate };
        var themeChanged = !libraryViewOnly && (Appearance.Theme != preferences.Theme || Appearance.Accent != preferences.Accent || Appearance.CustomBackground != preferences.CustomBackground || Appearance.Background != preferences.Background ||
            Appearance.Typeface != preferences.Typeface || Appearance.Mascot != preferences.Mascot);
        Appearance = preferences;
        UiMotion.AllowWindowsOverride = preferences.EnableAnimationsWhenWindowsDisablesThem;
        AppearanceChanged?.Invoke();
        if (libraryViewOnly) return;
        if (themeChanged) WindowTheme.Configure(preferences);
        UpdateCompanion();
        _edgeTab?.Configure(preferences);
        foreach (var indicator in _additionalIndicators) indicator.Configure(preferences);
    }
    internal void PreviewIndicator(AppearancePreferences preferences)
    { preferences.Validate(); _edgeTab?.Configure(preferences); foreach (var indicator in _additionalIndicators) indicator.Configure(preferences); }
    internal Task<ImportedCue> ImportConfirmationSoundAsync(string path, CancellationToken token) => _confirmationSounds.ImportAsync(path, token);
    internal void PreviewConfirmationSound() => _confirmationSounds.Play(Appearance);
    internal void StopConfirmationSound() => _confirmationSounds.Stop();
    internal bool CustomSoundAvailable => _confirmationSounds.CustomAvailable(Appearance);
    internal async Task<bool> ChangeClipsDirectoryAsync(string directory)
    {
        if (_busy || _initializing || _stopping || _exiting || _window?.CanChangeClipsDirectory == false) return false;
        _busy = true;
        var operation = _activeOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UpdateMenuState();
        try
        {
            var prepared = await Task.Run(() => ClipStorage.Prepare(directory));
            if (string.Equals(prepared, _clipsDirectory, StringComparison.OrdinalIgnoreCase)) return true;
            await Task.Run(() => RecorderPreferences.Save(_preferencesPath, _frameRate, _captureMicrophone, _audioMix,
                _quality, _microphoneDeviceId, updateMicrophoneDevice: true, shortcut: Shortcut, clipsDirectory: prepared));
            foreach (var session in RecordingSessions) session.SetSaveDirectory(prepared);
            var previous = _clipsDirectory; _clipsDirectory = prepared;
            _log.Info("clips_directory_changed", new { previous, directory = prepared });
            if (_window is not null) await _window.ReloadClipsDirectoryAsync();
            return true;
        }
        catch (Exception error)
        {
            _log.Error("clips_directory_change_failed", error);
            Notify("Could not change clips folder", error.Message, ToolTipIcon.Error);
            return false;
        }
        finally { _busy = false; UpdateMenuState(); operation.TrySetResult(); }
    }
    internal Display? ActiveDisplay => _session?.Display ?? _selectedDisplay;
    internal bool IsRecording => _session is not null;
    internal float MicrophoneLevel => _session?.MicrophoneLevel ?? 0;
    internal bool MicrophoneLive => _session?.CapturesMicrophone == true;
    internal async Task<bool> SetRecordingAsync(bool enabled)
    {
        if (_initializing || _busy || _stopping || _exiting) return false;
        if (enabled)
        {
            if (IsRecording) return true;
            _recordingRequested = true;
            try
            {
                var displays = AvailableDisplays();
                var target = displays.FirstOrDefault(display => display.Handle == _selectedDisplay?.Handle)
                    ?? displays.FirstOrDefault(display => display.IsPrimary) ?? displays.FirstOrDefault()
                    ?? throw new IOException("No display is available for recording.");
                return await ReconfigureAsync(target, _frameRate);
            }
            catch (Exception error)
            {
                _log.Error("tray_recording_start_failed", error); _status.Text = $"Capture failed: {error.Message}";
                CompanionReaction(5);
                Notify("Cannot start recording", error.Message, ToolTipIcon.Error); UpdateMenuState(); return false;
            }
        }
        _recordingRequested = false;
        _selectedDisplay = _session?.Display ?? _selectedDisplay;
        _busy = true;
        var operation = _activeOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _status.Text = "Stopping recording…"; UpdateMenuState();
        try
        {
            await StopSessionAsync(); _status.Text = "Recording off";
            _log.Info("tray_recording_stopped", new { reason = "user_switch" }); return true;
        }
        catch (Exception error)
        {
            _log.Error("tray_recording_stop_failed", error); _status.Text = "Stopped — cleanup failed";
            Notify("Recording stopped", error.Message, ToolTipIcon.Error); return false;
        }
        finally { _busy = false; UpdateMenuState(); operation.TrySetResult(); }
    }
    internal IReadOnlyList<Display> AvailableDisplays() => RollingSession.AvailableDisplays();
    internal void ReportUiError(string name, Exception error) => _log.Error(name, error);
    internal async Task<VideoExportResult> CompressAsync(string source, long maximumBytes, IProgress<VideoExportProgress>? progress, CancellationToken token,
        CompressionQuality quality = CompressionQuality.HigherDetail, int maximumFrameRate = 60, bool fillBudget = false)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = new ClipLibrary(_clipsDirectory).ValidatePath(source);
        return await CompressToShareAsync(source, maximumBytes, progress, token, quality, maximumFrameRate, fillBudget);
    }
    internal string CreateCompressionInputPath()
    {
        var directory = CompressionInputDirectory;
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The temporary compression directory cannot be a linked folder.");
        // A copy left by a closed or stopped app is removed the next day. Only files this method named are touched.
        foreach (var old in Directory.EnumerateFiles(directory, "Edit-*.mp4"))
            try { if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(old)[5..], "N", out _) && File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) DeleteCompressionInput(old); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return Path.Combine(directory, $"Edit-{Guid.NewGuid():N}.mp4");
    }
    private string CompressionInputDirectory => Path.Combine(Path.GetTempPath(), "InstantReplay.Poc", "Compression");
    private string ValidateCompressionInputPath(string source, bool requireExisting)
    {
        source = Path.GetFullPath(source);
        if (!string.Equals(Path.GetDirectoryName(source), Path.GetFullPath(CompressionInputDirectory), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(source).StartsWith("Edit-", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(source).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a temporary compression input created by Bread Clip.", nameof(source));
        if (requireExisting)
        {
            var attributes = File.GetAttributes(source);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 || new FileInfo(source).Length == 0)
                throw new ArgumentException("The temporary compression input is invalid.", nameof(source));
        }
        return source;
    }
    internal Task<VideoExportResult> EditForCompressionAsync(string source, string destination, VideoEdit edit,
        IProgress<VideoExportProgress>? progress, CancellationToken token)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = new ClipLibrary(_clipsDirectory).ValidatePath(source);
        destination = ValidateCompressionInputPath(destination, requireExisting: false);
        return Mp4Transcoder.EditAsync(source, destination, edit, _log, progress, token);
    }
    internal async Task<VideoExportResult> CompressTemporaryAsync(string source, long maximumBytes, IProgress<VideoExportProgress>? progress, CancellationToken token,
        CompressionQuality quality = CompressionQuality.HigherDetail, int maximumFrameRate = 60, bool fillBudget = false)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = ValidateCompressionInputPath(source, requireExisting: true);
        return await CompressToShareAsync(source, maximumBytes, progress, token, quality, maximumFrameRate, fillBudget);
    }
    private async Task<VideoExportResult> CompressToShareAsync(string source, long maximumBytes, IProgress<VideoExportProgress>? progress, CancellationToken token,
        CompressionQuality quality, int maximumFrameRate, bool fillBudget)
    {
        var destination = Path.Combine(_clipsDirectory, $"Share-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        var result = await Mp4Transcoder.CompressAsync(source, destination, maximumBytes, _log, progress, token, quality,maximumFrameRate,fillBudget);
        if (!string.Equals(result.Path, source, StringComparison.OrdinalIgnoreCase)) CopyClipNotes(source, result.Path);
        return result;
    }
    internal async Task<VideoExportResult> ShareNativeAsync(string source,IProgress<VideoExportProgress>? progress,CancellationToken token)
    {
        if(_exiting)throw new InvalidOperationException("The recorder is exiting.");
        source=new ClipLibrary(_clipsDirectory).ValidatePath(source);
        var destination=Path.Combine(_clipsDirectory,$"Share-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        var result=await Mp4Transcoder.ShareNativeAsync(source,destination,_log,progress,token);
        CopyClipNotes(source,result.Path);return result;
    }
    internal async Task<VideoExportResult> ShareNativeTemporaryAsync(string source, IProgress<VideoExportProgress>? progress, CancellationToken token)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = ValidateCompressionInputPath(source, requireExisting: true);
        var destination = Path.Combine(_clipsDirectory, $"Share-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        var result = await Mp4Transcoder.ShareNativeAsync(source, destination, _log, progress, token);
        CopyClipNotes(source, result.Path);
        return result;
    }
    internal void DeleteCompressionInput(string path)
    {
        path = ValidateCompressionInputPath(path, requireExisting: false);
        if (File.Exists(path))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The temporary compression input changed into a linked file.");
            File.Delete(path);
        }
        var notes = ClipNotes.PathFor(path);
        if (File.Exists(notes))
        {
            if ((File.GetAttributes(notes) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The temporary clip notes changed into a linked file.");
            File.Delete(notes);
        }
    }
    internal bool CaptureMicrophone => _captureMicrophone;
    internal Task<AudioExportResult> ExportAudioAsync(string source, string destination, VideoEdit edit, int? stream,
        int bitrate, IProgress<int>? progress, CancellationToken token)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = new ClipLibrary(_clipsDirectory).ValidatePath(source);
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(destination)), _clipsDirectory, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Audio exports belong in the clips folder.");
        return AudioClipExporter.ExportAsync(source, destination, edit, stream, bitrate, _log, progress, token);
    }
    internal AudioMixSettings AudioMix => _audioMix;
    internal RecordingQuality Quality => _quality;
    internal Task<VideoExportResult> EditAsync(string source, VideoEdit edit, IProgress<VideoExportProgress>? progress, CancellationToken token)
    {
        if (_exiting) throw new InvalidOperationException("The recorder is exiting.");
        source = new ClipLibrary(_clipsDirectory).ValidatePath(source);
        var destination = Path.Combine(_clipsDirectory, $"Edit-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        return Mp4Transcoder.EditAsync(source, destination, edit, _log, progress, token);
    }
    private readonly System.Windows.Forms.Timer _audioMixSave = new() { Interval = 180 };
    internal bool ApplyAudioMix(AudioMixSettings mix, bool deferSave = false)
    {
        if (_busy || _stopping || _exiting) return false;
        _audioMix = mix.Validate(); foreach (var session in RecordingSessions) session.SetAudioMix(_audioMix);
        _audioMixSave.Stop();
        if (deferSave) _audioMixSave.Start();
        else CommitAudioMix();
        return true;
    }
    private void CommitAudioMix()
    {
        _audioMixSave.Stop();
        PersistFrameRate(); _window?.ReloadSettings(); UpdateMenuState();
    }
    internal async Task<bool> ApplyMicrophoneDeviceAsync(string? id)
    {
        if (_busy || _stopping || _exiting) return false;
        try { await Task.Run(() => AudioDevices.ValidateAvailable(id)); }
        catch (Exception error) { _log.Error("microphone_selection_failed", error); Notify("Microphone unavailable", error.Message, ToolTipIcon.Warning); return false; }
        if (_busy || _stopping || _exiting) return false;
        if (ActiveDisplay is not { } display)
        {
            _microphoneDeviceId = id; PersistFrameRate(); UpdateMenuState(); return true;
        }
        return await ReconfigureAsync(display, _frameRate, microphoneDeviceId: id, updateMicrophoneDevice: true, confirmReplayReset: ConfirmReplayHistoryReset);
    }
    internal Task<bool> ApplyMicrophoneCaptureAsync(bool included)
    {
        if (_busy || _stopping || _exiting) return Task.FromResult(false);
        if (ActiveDisplay is { } display) return ReconfigureAsync(display, _frameRate, captureMicrophone: included, confirmReplayReset: ConfirmReplayHistoryReset);
        _captureMicrophone = included;
        PersistFrameRate(); _window?.ReloadSettings(); UpdateMenuState();
        return Task.FromResult(true);
    }
    internal bool DiscordConnected => _session?.CapturesDiscord == true;
    internal string DiscordStatus => DiscordConnected ? "Discord audio separated" : "Discord not connected — start Discord, then apply settings";
    internal string MicrophoneStatus => !_captureMicrophone ? "Microphone off" : _session is null
        ? "Microphone starts with recording" : _session.CapturesMicrophone
        ? $"Mic: {_session.MicrophoneDevice}" : $"Mic unavailable: {_session.MicrophoneError ?? "No input device"}";
    private GameTarget? _focusedGame;
    internal bool GameFocus => _focusedGame is not null;
    internal Task<bool> ApplySettingsAsync(Display display, int frameRate, bool? captureMicrophone = null, AudioMixSettings? audioMix = null,
        RecordingQuality? quality = null, IReadOnlyList<Display>? selectedDisplays = null, bool? gameFocus = null, Func<bool?>? confirmReplayReset = null)
    {
        VideoFrameRate.ValidatePreset(frameRate);
        return ReconfigureAsync(display, frameRate, captureMicrophone, audioMix, quality, selectedDisplays: selectedDisplays, gameFocus:gameFocus, confirmReplayReset: confirmReplayReset);
    }

    internal void ShowWindow(bool openRecentClip = false)
    {
        if (_exiting) return;
        if(_launchSplash is{IsDisposed:false} splash){splash.CompleteImmediately();return;}
        _window ??= new RecorderWindow(this);
        _window.ApplyGamingMode();
        if (!_window.Visible)
        {
            _window.Show();
            _window.ReloadSettings();
            if (!openRecentClip) _ = _window.RefreshClipsAsync();
        }
        _window.Reveal();
        _window.ScheduleEditorPrewarm();
        if (openRecentClip) _ = _window.OpenRecentClipAsync();
        UpdateMenuState();
    }

    private bool _startupStarted;
    private void StartOnIdle(object? sender, EventArgs args)
    {
        // The splash runs on its own UI thread. Initialize capture while it plays,
        // then reveal the home snapshot only after the recording state is settled.
        if (_startupStarted) { Application.Idle -= StartOnIdle; return; }
        if (sender is not null && _window?.IsTransitioning == true) return;
        _startupStarted = true;
        Application.Idle -= StartOnIdle;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var displays = RollingSession.AvailableDisplays();
            if (displays.Count == 0)
            {
                _status.Text = "No active display";
                Notify("No display", "Connect a display, then choose it from the tray menu.", ToolTipIcon.Warning);
            }
            else
            {
                var preferred = RecorderPreferences.LoadDisplayName(_preferencesPath, _log);
                await ReconfigureAsync(displays.FirstOrDefault(display => display.Name == preferred) ?? displays.FirstOrDefault(display => display.IsPrimary) ?? displays[0], _frameRate);
            }

            if (_exiting) return;

            if (_storageStartupError is { } storageError)
            { Notify("Clips folder unavailable", storageError, ToolTipIcon.Warning); _storageStartupError = null; }

            _hotkeys = new GlobalHotkeys(_log, Shortcut, Creator.MarkerBinding);
            await _hotkeys.Ready;
            if (_exiting) return;
            var registered = _hotkeys.RegisteredHotkeys;
            _log.Info("tray_hotkeys_ready", new { registered });
            _hotkeyLoop = RunHotkeysAsync(_hotkeys);
        }
        catch (Exception error)
        {
            RecordError(error);
            _log.Error("tray_start_failed", error);
            _status.Text = $"Stopped: {LastErrorMessage}";
            Notify("Recorder unavailable", error.Message, ToolTipIcon.Error);
        }
        finally
        {
            _initializing = false;
            try { UpdateMenuState(); }
            finally { _startupReady.TrySetResult(); }
        }
    }

    private void RefreshDisplays()
    {
        _displays.DropDownItems.Clear();
        try
        {
            var displays = RollingSession.AvailableDisplays();
            if (displays.Count == 0)
            {
                _displays.DropDownItems.Add(new ToolStripMenuItem("No active displays") { Enabled = false });
                return;
            }
            foreach (var display in displays)
            {
                var item = new ToolStripMenuItem(display.Label)
                {
                    Checked = SelectedDisplays.Count == 1 && SelectedDisplays.Any(selected => selected.Handle == display.Handle)
                };
                item.Click += async (_, _) => await SelectDisplayAsync(display);
                _displays.DropDownItems.Add(item);
            }
            _displays.DropDownItems.Add(new ToolStripSeparator());
            var all = new ToolStripMenuItem("All screens") { Checked = SelectedDisplays.Count == displays.Count };
            all.Click += async (_, _) => await SelectDisplaysAsync(displays);
            _displays.DropDownItems.Add(all);
            var choose = new ToolStripMenuItem("Custom screens…");
            choose.Click += async (_, _) =>
            {
                try { ShowWindow(); if(_window is not null)await _window.ChooseRecordingScreensAsync(); }
                catch(Exception error) { _log.Error("display_selection_failed",error); Notify("Could not select screens",error.Message,ToolTipIcon.Error); }
            };
            _displays.DropDownItems.Add(choose);
        }
        catch (Exception error)
        {
            _log.Error("display_enumeration_failed", error);
            _displays.DropDownItems.Add(new ToolStripMenuItem("Display scan failed") { Enabled = false });
            Notify("Display scan failed", error.Message, ToolTipIcon.Error);
        }
    }

    private Task SelectDisplayAsync(Display display) => ReconfigureAsync(display, _frameRate, selectedDisplays: [display], confirmReplayReset: ConfirmReplayHistoryReset);

    internal int FrameRate => _frameRate;
    internal string EncoderDescription => _session?.EncoderDescription ?? "Not recording";

    internal async Task<bool> SetFrameRateAsync(int frameRate, Func<bool?>? confirmReplayReset = null)
    {
        VideoFrameRate.ValidatePreset(frameRate);
        _quality.ValidateFrameRate(frameRate);
        if (_busy || _stopping || _exiting) return false;
        if (_frameRate == frameRate) return true;
        if (_session is not null) return await ReconfigureAsync(_session.Display, frameRate, confirmReplayReset: confirmReplayReset);
        _frameRate = frameRate;
        PersistFrameRate();
        UpdateFrameRateMenu();
        _window?.ReloadSettings();
        return true;
    }

    private async Task<bool> ReconfigureAsync(Display display, int frameRate, bool? captureMicrophone = null, AudioMixSettings? audioMix = null,
        RecordingQuality? quality = null, string? microphoneDeviceId = null, bool updateMicrophoneDevice = false, IReadOnlyList<Display>? selectedDisplays = null, bool? gameFocus = null, Func<bool?>? confirmReplayReset = null, bool retrying = false)
    {
        if (_busy || _stopping || _exiting) return false;
        var microphone = captureMicrophone ?? _captureMicrophone;
        var input = updateMicrophoneDevice ? microphoneDeviceId : _microphoneDeviceId;
        AudioDevices.ValidateId(input);
        var mix = (audioMix ?? _audioMix).Validate();
        var requestedPreset = quality ?? _quality;
        requestedPreset.ValidateFrameRate(frameRate);
        var targets = ResolveTargets(display, selectedDisplays);
        var choices = RecordingQualities.ForDisplays(targets);
        var preset = choices.LastOrDefault(choice => choice <= requestedPreset, choices[0]);
        var refresh = targets.Where(target => target.RefreshRate > 1).Select(target => target.RefreshRate).DefaultIfEmpty(int.MaxValue).Min();
        frameRate = VideoFrameRate.Presets.LastOrDefault(rate => rate <= frameRate && rate - 1 <= refresh, 30);
        var focused=gameFocus==false?null:gameFocus==true?(_focusedGame is {IsCaptureWindowAvailable:true}?_focusedGame:DetectedGameTarget):_focusedGame;
        if((gameFocus==true&&focused is null)||(focused is not null&&!focused.IsCaptureWindowAvailable))
        {
            if (!retrying) Notify("Game Only unavailable","Open a supported game window before applying Game Only.",ToolTipIcon.Warning);
            return false;
        }
        var window=focused?.WindowHandle??0;
        if (!_recordingRequested)
        {
            _selectedDisplay = display;
            _focusedGame=focused;
            _displayNames = targets.Select(target => target.Name).ToArray();
            _frameRate = frameRate; _captureMicrophone = microphone; _microphoneDeviceId = input;
            _audioMix = mix; _quality = preset;
            PersistFrameRate(); UpdateFrameRateMenu(); _status.Text = "Recording off";
            _window?.ReloadSettings(); UpdateMenuState(); return true;
        }
        int? discord;
        try { discord = ProcessLoopback.FindDiscord(); }
        catch (Exception error) { _log.Error("discord_process_lookup_failed", error); Notify("Cannot connect Discord audio", error.Message, ToolTipIcon.Error); return false; }
        if (_session?.Display == display && _session.GameWindow==window && _session.FrameRate == frameRate && _session.Quality == preset && _captureMicrophone == microphone && _microphoneDeviceId == input &&
            (!microphone || _session.CapturesMicrophone || _session.MicrophoneInterruption is not null) && _session.DiscordProcessId == discord && (window!=0 || RecordingSessions.Select(session => session.Display.Name).SequenceEqual(targets.Select(target => target.Name))))
        {
            _audioMix = mix;
            foreach (var session in RecordingSessions) session.SetAudioMix(mix);
            PersistFrameRate();
            _window?.ReloadSettings();
            UpdateMenuState();
            return true;
        }
        var savePreviousReplay = false;
        if (_session is { } current && confirmReplayReset is not null)
        {
            // Modal commands pump messages. Serialize reconfiguration and make
            // sure the same session is still active when the dialog closes.
            _busy = true;
            try
            {
                var decision = confirmReplayReset();
                if (decision is null || _exiting || _stopping || !ReferenceEquals(_session, current))
                    return false;
                savePreviousReplay = decision.Value;
            }
            finally { _busy = false; }
        }
        _busy = true;
        var operation = _activeOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _status.Text = savePreviousReplay ? "Saving replay before changing settings…" : "Starting recording…";
        UpdateMenuState();
        try
        {
            if (savePreviousReplay && await SaveReplayCoreAsync(ReplaySeconds) is null)
            {
                _status.Text = RecordingStatus();
                return false;
            }
            if (_exiting) return false;
            _status.Text = "Starting recording…";
            _selectedDisplay = display;
            await StopSessionAsync();
            if (_exiting) return false;
            var useEdgeTab = window==0 && _edgeTab is not null && await (_borderAccess ??= CaptureBorderAccess.RequestAsync(_log));
            if (_exiting) return false;
            if (useEdgeTab)
            {
                try { useEdgeTab = _edgeTab!.Prepare(display); }
                catch (Exception indicatorError) { _log.Error("recording_indicator_prepare_failed", indicatorError); useEdgeTab = false; }
            }
            if (!useEdgeTab) _edgeTab?.EndRecording();
            var session = await RollingSession.StartAsync(display, _clipsDirectory, _log, frameRate: frameRate,
                captureMicrophone: microphone, audioMix: mix, discordProcessId: discord, quality: preset, microphoneDeviceId: input,
                borderlessCapture: useEdgeTab, gameWindow:window,gameProcessId:focused?.Id, resumeCapture: true);
            _session = session;
            _focusedGame=focused;
            session.SetRetention(ReplayDuration.Retention(ReplaySeconds));
            if(window==0)await StartAdditionalDisplaysAsync(targets.Skip(1), frameRate, microphone, mix, discord, preset, input, useEdgeTab);
            _displayNames = targets.Select(target => target.Name).ToArray();
            _usingEdgeTab = useEdgeTab;
            if (useEdgeTab) _edgeTab!.ConfirmRecording(Shortcut.Name);
            if (_frameRate != frameRate || _captureMicrophone != microphone || _audioMix != mix || _quality != preset || _microphoneDeviceId != input ||
                RecorderPreferences.LoadDisplayName(_preferencesPath, _log) != display.Name || !RecorderPreferences.LoadDisplayNames(_preferencesPath, _log).SequenceEqual(_displayNames))
            {
                _frameRate = frameRate;
                _captureMicrophone = microphone;
                _audioMix = mix;
                _quality = preset;
                _microphoneDeviceId = input;
                PersistFrameRate();
            }
            UpdateFrameRateMenu();
            ClearError();
            _status.Text = RecordingStatus();
            _log.Info("tray_recording_started", new { display.Name, display.Width, display.Height,
                clips = _clipsDirectory, systemAudio = session.CapturesAudio, microphone = session.CapturesMicrophone,
                microphoneDevice = session.MicrophoneDevice, discord = session.CapturesDiscord, discordProcessId = discord, audioMix = mix, frameRate, quality = preset.ToString(), edgeTab = useEdgeTab });
            if (microphone && !session.CapturesMicrophone)
                Notify("Microphone not recording", session.MicrophoneError ?? "Check your Windows default input and microphone access, then turn recording off and on to retry.", ToolTipIcon.Warning);
            if (!session.CapturesAudio)
                Notify("Game sound not recording", session.PlaybackInterruption?.Message ?? "Video is recording without sound. Check your Windows output device, then turn recording off and on to retry.", ToolTipIcon.Warning);
            _failureWatch = new CancellationTokenSource();
            var failureToken = _failureWatch.Token;
            _failureTask = Task.WhenAll([WatchFailureAsync(session, failureToken), WatchMicrophoneAsync(session, failureToken), WatchPlaybackAsync(session, failureToken),
                .. RecordingSessions.Select(item => WatchDisplayAsync(item, failureToken))]);
            return true;
        }
        catch (Exception error)
        {
            try { await StopSessionAsync(); }
            catch (Exception cleanup) { _log.Error("tray_display_cleanup_failed", cleanup); }
            RecordError(error);
            _log.Error("tray_display_start_failed", error);
            _status.Text = $"Capture failed: {error.Message}";
            CompanionReaction(5);
            if (!retrying) Notify("Recording interrupted", error.Message, ToolTipIcon.Error);
            return false;
        }
        finally
        {
            _busy = false;
            _window?.ReloadSettings();
            UpdateMenuState();
            operation.TrySetResult();
        }
    }

    internal Task<bool> ApplySetupCaptureAsync(Display[] displays, int fps, RecordingQuality quality,
        bool microphone, string? input, Form owner)
    {
        if (fps == FrameRate && quality == Quality && microphone == CaptureMicrophone && input == MicrophoneDeviceId &&
            SelectedDisplays.Select(display => display.Name).ToHashSet(StringComparer.OrdinalIgnoreCase)
                .SetEquals(displays.Select(display => display.Name)))
            return Task.FromResult(true);

        return ReconfigureAsync(displays[0], fps, microphone, quality: quality, microphoneDeviceId: input,
            updateMicrophoneDevice: true, selectedDisplays: displays, confirmReplayReset: Confirm);
        bool? Confirm()
        {
            using var dialog = new ResetEditsDialog(replayHistory: true, replaySeconds: ReplaySeconds);
            return dialog.ShowDialog(owner) == DialogResult.Yes ? dialog.SaveReplay : null;
        }
    }

    internal bool? ConfirmReplayHistoryReset()
    {
        using var dialog = new ResetEditsDialog(replayHistory: true, replaySeconds: ReplaySeconds);
        if (_window is not { Visible: true }) dialog.StartPosition = FormStartPosition.CenterScreen;
        var result = _window is { Visible: true } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == DialogResult.Yes ? dialog.SaveReplay : null;
    }

    private void PersistFrameRate()
    {
          try { RecorderPreferences.Save(_preferencesPath, _frameRate, _captureMicrophone, _audioMix, _quality, _microphoneDeviceId, updateMicrophoneDevice: true, shortcut: Shortcut, displayName: _selectedDisplay?.Name, displayNames: _displayNames.Length > 0 ? _displayNames : null, replaySeconds: ReplaySeconds); }
        catch (Exception error)
        {
            _log.Error("frame_rate_preference_save_failed", error);
            Notify("Settings could not be saved", $"Recording settings apply for this session only. {error.Message}", ToolTipIcon.Warning);
        }
    }

    internal async Task<bool> ChangeShortcutAsync(ReplayShortcut binding)
    {
        binding.Validate();
        if (_initializing || _exiting || _hotkeys is null) return false;
        if (!await _hotkeys.ChangePrimaryAsync(binding) || _exiting) return false;
        Shortcut = binding; PersistFrameRate(); UpdateMenuState(); return true;
    }

    private void UpdateFrameRateMenu()
    {
        var refresh = RecordingSessions.Select(session => session.Display.RefreshRate)
            .Where(rate => rate > 1).DefaultIfEmpty(int.MaxValue).Min();
        _frameRates.Text = $"Frame rate cap: {_frameRate} FPS";
        foreach (var item in _frameRates.DropDownItems.OfType<ToolStripMenuItem>())
            if (item.Tag is int value) { item.Checked = value == _frameRate; item.Enabled = value <= _quality.MaximumFrameRate() && (value == 30 || value - 1 <= refresh); }
    }

    private string RecordingStatus() => _session is null
        ? (_recordingRequested
            ? (string.IsNullOrWhiteSpace(LastErrorMessage) ? "Recording interrupted — retrying" : $"Recording interrupted: {LastErrorMessage}")
            : "Recording off")
        : RecordingSessions.FirstOrDefault(session => session.DisplayInterruption is not null) is { } waiting
        ? $"Waiting for {waiting.Display.Name} · replay history kept"
        : $"Recording {(RecordingSessions.Count > 1 ? $"{RecordingSessions.Count} screens" : _focusedGame?.Title ?? _session.Display.Name)} · {_session.FrameRate} FPS · {_session.Quality}";

    private void RecordError(Exception error)
    {
        var baseMsg = error.GetBaseException().Message;
        LastErrorMessage = string.IsNullOrWhiteSpace(baseMsg) ? error.Message : baseMsg;
        LastErrorDetails = error.ToString();
    }

    private void ClearError()
    {
        LastErrorMessage = null;
        LastErrorDetails = null;
    }

    // A headset can drop as two devices. Keep the one that is still missing.
    private void ClearDeviceError(RollingSession session, Exception? returned)
    {
        if (returned is null || LastErrorDetails != returned.ToString()) return;
        ClearError();
        if ((session.MicrophoneInterruption ?? session.PlaybackInterruption) is { } missing) RecordError(missing);
    }

    internal string BuildDiagnosticReport()
    {
        var version = BugReportBuilder.CurrentVersion();
        var logPath = Path.Combine(AppDirectory, "recorder.jsonl");
        var display = _selectedDisplay?.Name ?? "none";
        var settingsSummary = $"Display={display}; FPS={_frameRate}; Quality={_quality}; GameOnly={GameFocus}; Mic={_captureMicrophone}; RecordingRequested={_recordingRequested}";
        return BugReportBuilder.BuildSummary(version, LastErrorMessage, LastErrorDetails, settingsSummary, logPath);
    }

    internal void OpenBugReport()
    {
        var version = BugReportBuilder.CurrentVersion();
        var summary = BuildDiagnosticReport();
        var url = BugReportBuilder.BuildGitHubIssueUrl(version, LastErrorMessage, summary);
        BugReportBuilder.OpenIssueInBrowser(url);
    }

    internal void OpenLogsFolder()
    {
        var logPath = Path.Combine(AppDirectory, "recorder.jsonl");
        ShellFolders.Open(AppDirectory, File.Exists(logPath) ? logPath : null);
    }

    private async Task WatchMicrophoneAsync(RollingSession session, CancellationToken cancel)
    {
        if (session.MicrophoneFailure is not { } failure) return;
        try
        {
            // Starting without a microphone has already been announced.
            var missingAtStart = session.MicrophoneMissingSinceStart;
            var reported = missingAtStart;
            while (session.MicrophoneAvailabilityChanged is { } changed)
            {
                var interruption = session.MicrophoneInterruption;
                if (!ReferenceEquals(interruption, reported))
                {
                    if (cancel.IsCancellationRequested || _exiting || !ReferenceEquals(_session, session)) return;
                    if (interruption is not null)
                    {
                        RecordError(interruption);
                        Notify("Microphone disconnected", "Video is still recording. Your microphone will reconnect automatically.", ToolTipIcon.Warning);
                    }
                    else
                    {
                        ClearDeviceError(session, reported);
                        if (ReferenceEquals(reported, missingAtStart)) Notify("Microphone connected", $"Now recording {session.MicrophoneDevice}.", ToolTipIcon.Info);
                        else Notify("Microphone reconnected", $"Recording {session.MicrophoneDevice} again.", ToolTipIcon.Info);
                    }
                    reported = interruption;
                    UpdateMenuState();
                }
                if (await Task.WhenAny(failure, changed).WaitAsync(cancel) == failure) await failure;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (cancel.IsCancellationRequested || _exiting || !ReferenceEquals(_session, session)) return;
            RecordError(error);
            _log.Error("tray_microphone_interrupted", error);
            UpdateMenuState();
            Notify("Microphone not recording", "Video is still recording. Check your microphone, then turn recording off and on to retry.", ToolTipIcon.Warning);
        }
    }
    private async Task WatchPlaybackAsync(RollingSession session, CancellationToken cancel)
    {
        try
        {
            var missingAtStart = session.PlaybackMissingSinceStart;
            var reported = missingAtStart;
            while (session.PlaybackAvailabilityChanged is { } changed)
            {
                var interruption = session.PlaybackInterruption;
                if (!ReferenceEquals(interruption, reported))
                {
                    if (cancel.IsCancellationRequested || _exiting || !ReferenceEquals(_session, session)) return;
                    if (interruption is not null)
                    {
                        RecordError(interruption);
                        Notify("Playback device disconnected", "Video is still recording. Game sound will return when an output is connected.", ToolTipIcon.Warning);
                    }
                    else
                    {
                        ClearDeviceError(session, reported);
                        if (ReferenceEquals(reported, missingAtStart)) Notify("Game sound connected", $"Now recording {session.PlaybackDevice}.", ToolTipIcon.Info);
                        else Notify("Game sound reconnected", $"Recording {session.PlaybackDevice} again.", ToolTipIcon.Info);
                    }
                    reported = interruption;
                    UpdateMenuState();
                }
                await changed.WaitAsync(cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }
    private async Task WatchFailureAsync(RollingSession session, CancellationToken cancel)
    {
        try { var failed = await Task.WhenAny(RecordingSessions.Select(item => item.Failure)).WaitAsync(cancel); await failed; }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return; }
        catch (Exception error)
        {
            if (_exiting || !ReferenceEquals(_session, session)) return;
            RecordError(error);
            _log.Error("tray_recording_failed", error);
            _status.Text = $"Capture failed: {error.Message}";
            CompanionReaction(5);
            Notify("Recording interrupted", "Bread Clip will retry automatically. " + error.Message, ToolTipIcon.Warning);
            _stopping = true;
            UpdateMenuState();
            try { await StopSessionAsync(); }
            catch (Exception cleanup) { _log.Error("tray_recording_cleanup_failed", cleanup); }
            finally
            {
                _stopping = false;
                UpdateMenuState();
            }
        }
    }

    private async Task<SavedReplay?> SaveReplayCoreAsync(int seconds)
    {
        try
        {
            CompanionBeginSaving();
            var saveClock = Stopwatch.StartNew();
            if (_usingEdgeTab) _edgeTab?.BeginSaving(_estimatedSaveMs);
            foreach (var indicator in _additionalIndicators) indicator.BeginSaving(_estimatedSaveMs);
            var saved = await SaveDisplaysAsync(seconds);
            ClearError();
            _estimatedSaveMs = Math.Clamp(_estimatedSaveMs * 0.65 + saveClock.Elapsed.TotalMilliseconds * 0.35, 360, 1200);
            CompanionSaved();
            _log.Info("tray_replay_saved", new { saved.Path, durationSeconds = saved.Result.Duration.TotalSeconds,
                saved.Result.Segments, saved.Result.AudioSamples });
            var savedAt = DateTime.Now;
            _lastSaved.Text = $"{(LastSavedReplays.Count>1 ? $"{LastSavedReplays.Count} screen clips" : "Last clip")} saved at {savedAt:T} · {saved.Result.Duration.TotalSeconds:F1}s";
            _icon.Text = $"Bread Clip — clip saved at {savedAt:T}";
            try { if (Appearance.SaveSound) _confirmationSounds.Play(Appearance); }
            catch (Exception soundError) { _log.Error("save_confirmation_sound_failed", soundError); }
            if (_usingEdgeTab) _edgeTab?.FinishSavingAndReveal(Appearance.SaveNotice);
            foreach (var indicator in _additionalIndicators) indicator.FinishSavingAndReveal(Appearance.SaveNotice);
            if (Appearance.SaveNotice && UsesSaveBalloon(Appearance, _usingEdgeTab && _edgeTab is not null, _additionalIndicators.Count))
                Notify("Clip saved", $"{saved.Result.Duration.TotalSeconds:F1}s saved to Clips.", ToolTipIcon.Info);
            if (_window?.Visible == true) _window.RefreshAfterReplaySave();
            return saved;
        }
        catch (Exception error)
        {
            if (_usingEdgeTab) _edgeTab?.EndSaving();
            foreach (var indicator in _additionalIndicators) indicator.EndSaving();
            RecordError(error);
            _log.Error("tray_save_failed", error);
            CompanionReaction(5);
            Notify("Save failed", error.Message, ToolTipIcon.Error);
            return null;
        }
    }

    internal async Task<SavedReplay?> SaveAsync(int seconds)
    {
        ReplayDuration.Validate(seconds);
        if (_busy || _stopping || _exiting || _session is null) return null;
        _busy = true;
        var operation = _activeOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _status.Text = $"Saving previous {seconds} seconds…";
        UpdateMenuState();
        try { return await SaveReplayCoreAsync(seconds); }
        finally
        {
            _status.Text = RecordingStatus();
            _busy = false;
            UpdateMenuState();
            operation.TrySetResult();
        }
    }

    private async Task RunHotkeysAsync(GlobalHotkeys hotkeys)
    {
        try
        {
            while (!_exiting && await hotkeys.ReadRequestAsync() is { } request)
                if (request.IsMarker) MarkHighlight(request.Timestamp);
                else await SaveAsync(request.Seconds == ReplayDuration.DefaultSeconds ? ReplaySeconds : request.Seconds);
        }
        catch (Exception error) { _log.Error("tray_hotkey_loop_failed", error); }
    }

    private async Task StopSessionAsync()
    {
        _failureWatch?.Cancel();
        _failureWatch?.Dispose();
        _failureWatch = null;
        var sessions = RecordingSessions.ToArray();
        _session = null;
        _additionalSessions.Clear();
        try
        {
            var failures = new List<Exception>();
            foreach (var session in sessions) { try { await session.DisposeAsync(); } catch (Exception error) { failures.Add(error); } }
            if (failures.Count > 0) throw new AggregateException("Could not finish every recording display.", failures);
        }
        finally { _usingEdgeTab = false; EndIndicators(); }
    }

    internal void OpenClipsFolder() => OpenClipsFolder(null);

    internal void OpenClipsFolder(string? clipPath)
    {
        try
        {
            var library = new ClipLibrary(_clipsDirectory);
            clipPath ??= library.Read().FirstOrDefault()?.Path;
            if (clipPath is not null) clipPath = library.ValidatePath(clipPath);
            var folder = ShellFolders.Open(_clipsDirectory, clipPath);
            _log.Info("clips_folder_opened", new { folder, clipPath });
        }
        catch (Exception error)
        {
            _log.Error("open_clips_failed", error);
            Notify("Cannot open Clips", error.Message, ToolTipIcon.Error);
            MessageBox.Show(_window, $"Could not open {_clipsDirectory}\r\n\r\n{error.Message}",
                "Cannot open clips folder", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal Task ExitAsync() => _exitTask ??= ExitCoreAsync();

    private async Task ExitCoreAsync()
    {
        if (_audioMixSave.Enabled || _replayLengthSave.Enabled)
        {
            _audioMixSave.Stop();
            _replayLengthSave.Stop();
            PersistFrameRate();
        }
        _exiting = true;
        _splashPresentation?.Cancel();
        Application.Idle -= StartOnIdle;
        _status.Text = "Finishing recording…";
        UpdateMenuState();
        try
        {
            if (_window is not null) { await _window.CancelCompressionAsync(); }
            if (_activeOperation is not null) await _activeOperation.Task;
            try
            {
                _hotkeys?.Dispose();
                if (_hotkeyLoop is not null) await _hotkeyLoop;
            }
            catch (Exception error) { _log.Error("tray_hotkey_stop_failed", error); }
            try { await StopSessionAsync(); }
            catch (Exception error) { _log.Error("tray_stop_failed", error); }
            if (_failureTask is not null) await _failureTask;
        }
        finally
        {
            try
            {
                try { _window?.CloseForExit(); }
                finally
                {
                    _icon.Visible = false;
                    _icon.Dispose();
                    _trayBrand.Dispose();
                    _menu.Dispose();
                    _edgeTab?.Dispose();
                    _gameTracker.Dispose();
                    _confirmationSounds.Dispose();
                    _audioMixSave.Dispose();
                    _replayLengthSave.Dispose();
                    _recordingRetry.Dispose();
                    _logWriter.Dispose();
                }
            }
            finally { ExitThread(); }
        }
    }

    private async Task RetryRecordingAsync()
    {
        if (_initializing || _busy || _stopping || _exiting || !_recordingRequested || IsRecording) return;
        try
        {
            var displays = AvailableDisplays();
            var preferred = _selectedDisplay?.Name ?? _displayNames.FirstOrDefault();
            var target = preferred is null
                ? displays.FirstOrDefault(display => display.IsPrimary) ?? displays.FirstOrDefault()
                : displays.FirstOrDefault(display => string.Equals(display.Name, preferred, StringComparison.OrdinalIgnoreCase));
            if (target is null) return;
            await ReconfigureAsync(target, _frameRate, retrying: true);
        }
        catch (Exception error) { _log.Error("tray_recording_retry_failed", error); }
    }

    private void UpdateMenuState()
    {
        _recordingRetry.Enabled = !_initializing && !_exiting && _recordingRequested && _session is null;
        if (_recordingRetry.Enabled && !_busy && !_stopping) _status.Text = RecordingStatus();
        _gameTracker.SetEnabled(!_exiting);
        UpdateGameMetrics();
        if (_session is null) _markers.Clear();
        _displays.Enabled = !_initializing && !_busy && !_stopping && !_exiting;
        _frameRates.Enabled = _displays.Enabled;
        _save.Enabled = _session is not null && !_busy && !_stopping && !_exiting;
        _exit.Enabled = !_exiting;
        if (_usingEdgeTab) _edgeTab?.UpdateShortcut(Shortcut.Name);
        foreach (var indicator in _additionalIndicators) indicator.UpdateShortcut(Shortcut.Name);
        _window?.UpdateRecorderState(_status.Text ?? "", _lastSaved.Text ?? "",
            _displays.Enabled, _save.Enabled);
        UpdateCompanion();
    }

    internal static bool UsesSaveBalloon(AppearancePreferences appearance, bool primaryIndicator, int additionalIndicators) =>
        appearance.SaveNotice && appearance.IndicatorVisible && !primaryIndicator && additionalIndicators == 0;
    private void Notify(string title, string message, ToolTipIcon kind)
    {
        if (_icon.Visible) _icon.ShowBalloonTip(3000, title, message, kind);
    }
}
