using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;
using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Microsoft.Win32;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow : Form
{
	internal static readonly Size MinimumWindowSize = new(1094, 939);

	internal const string WindowTitle = "Bread Clip";


	private const string HomeTitle = "Home";


	internal const int ShowWindowMessage = 32842;


	private readonly TrayApplicationContext _context;


	private ClipLibrary _library;


	private readonly TextBox _clipsFolderPath = new TextBox
	{
		ReadOnly = true,
		Multiline = true,
		WordWrap = true,
		Height = 56,
		Dock = DockStyle.Fill,
		AccessibleName = "Saved clips folder path",
		Name = "ClipsFolderPath"
	};


	private readonly RoundedButton _changeClipsFolder = new RoundedButton("Change folder").WithIcon("\ue8b7");


	private readonly ClipGallery _gallery;


	private readonly ClipHoverPreview _hoverPreview;


	private readonly ClipThumbnailCache _thumbnailCache;


	private readonly ClipPreview _preview = new ClipPreview();


	private PreviewEditor? _editor;
	private bool EditorBusy => _editor?.Busy == true;
	private bool EditorHasChanges => _editor?.HasChanges == true;


	private readonly Panel _libraryPage = new GlassPanel
	{
		Dock = DockStyle.Fill
	};


	private readonly Panel _editorPage = new GlassPanel
	{
		Dock = DockStyle.Fill,
		Visible = false
	};


	private readonly Panel _settingsPage = new SmoothPanel
	{
		Dock = DockStyle.Fill,
		Visible = false,
		Name = "SettingsPage"
	};


	private readonly Label _microphoneState = new GlassLabel
	{
		AutoSize = true,
		MaximumSize = new Size(360, 0)
	};


	private readonly Label _libraryStatus = new GlassLabel
	{
		AutoSize = true,
		Margin = new Padding(8, 12, 3, 3)
	};


	private readonly Label _clipDetails = new GlassLabel
	{
		AutoSize = true,
		MaximumSize = new Size(254, 0),
		Margin = new Padding(3, 8, 3, 14)
	};


	private readonly GlassLabel _pageTitle = new GlassLabel
	{
		Text = "Bread Clip",
		TextTransitionMs = 320,
		EntranceTextTransition = true,
		AutoSize = true,
		Anchor = AnchorStyles.Left,
		Margin = new Padding(10, 8, 12, 0)
	};


	private readonly RoundedButton _back = new RoundedButton("Clips")
	{
		Borderless = true
	}.WithIcon("\ue72b");


	private readonly Panel _captureBar = new GlassPanel
	{
		Dock = DockStyle.Fill,
		AutoSize = true,
		AutoSizeMode = AutoSizeMode.GrowAndShrink,
		Margin = Padding.Empty
	};

	private bool _syncingCaptureBarHeight;


	private readonly TableLayoutPanel _root;


	private readonly SearchField _search = new SearchField
	{
		Width = 260,
		Margin = new Padding(3),
		AccessibleName = "Search clips"
	};


	private readonly SlidingValueLabel _saveEstimate = new()
	{
		Name = "ReplaySizeEstimate",
		AutoSize = true,
		Margin = new Padding(10, 4, 10, 4),
        TransitionDuration = 220
	};


	private readonly ComboBox _sort = new ModernComboBox
	{
		Width = 160,
		DropDownStyle = ComboBoxStyle.DropDownList,
		AccessibleName = "Clip sort order",
		Name = "ClipSort",
		HoverGrow = true
	};


	private readonly ComboBox _display = new ModernComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Dock = DockStyle.Fill,
		FormattingEnabled = true,
		AccessibleName = "Capture display"
	};


	private readonly CheckBox _microphone = new ModernCheckBox
	{
		Text = "Include microphone in clips",
		SettingRowStyle = true,
		IconGlyph = "\ue720",
		Description = "Capture your voice alongside system and game audio.",
		AutoSize = false,
		Width = 340,
		Height = 64,
		Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
		Margin = new Padding(0, 4, 0, 8),
		AccessibleName = "Record microphone",
		Name = "MicrophoneEnabled"
	};


	private readonly NumericUpDown _gameVolume = VolumeControl("Gameplay / other apps recording volume");


	private readonly NumericUpDown _micVolume = VolumeControl("My microphone recording volume");


	private readonly NumericUpDown _discordVolume = VolumeControl("Discord recording volume");


	private readonly Label _discordState = new GlassLabel
	{
		AutoSize = true,
		MaximumSize = new Size(680, 0)
	};


	private readonly ComboBox _fps = FpsControl("FrameRateCap");


	private readonly ComboBox _quickFps = FpsControl("QuickFrameRate");


	private readonly ComboBox _quality = QualityControl();

	private TactileTileGroup? _qualityTiles;

	private TactileTileGroup? _fpsTiles;

	private GlassLabel? _captureProfileSummary;


	private readonly ComboBox _quickQuality = QualityControl();


	private readonly Button _apply = new RoundedButton("Apply recording settings", emphasized: true);


	private readonly Button _rescan = new RoundedButton("Refresh displays");


	private readonly Button _quickApply = new RoundedButton("Apply recording")
	{
		StableDisabledAppearance = true,
		AutoSize = false,
		MinimumSize = Size.Empty,
		ScaleOnPress = false,
		ReplayControlSurface = true
	}.WithIcon("\ue73e", only: true);


	private readonly Button _save = new RoundedButton("Save Clip", emphasized: true)
	{
		Name = "SaveReplayClip",
		ScaleOnPress = true,
		EnabledReveal = true,
		CornerRadius = 22,
		HoverShimmer = true,
		AnimatedBorder = true
	}.WithIcon("\uf107");


	private readonly ComboBox _duration = new ModernComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Width = 140,
		AccessibleName = "Replay duration to save"
	};


	private readonly RoundedButton _settingsNav = new RoundedButton("Settings").WithIcon("\ue713");


	private readonly Button _refresh = new RoundedButton("Refresh clips") { HoverGrow = true }.WithIcon("\ue72c", only: true);


	private readonly Button _compress = new RoundedButton("Share", emphasized: true)
	{
		HoverShimmer = true,
		AnimatedBorder = true
	}.WithIcon("\ue72d");


	private readonly Button _rename = new RoundedButton("Rename clip").WithIcon("\ue70f", only: true);


	private readonly Button _delete = new RoundedButton("Delete clip…").WithIcon("\ue74d", only: true);


	private readonly Button _previous = new RoundedButton("Previous")
	{
		Name = "PreviousClip",
		AccessibleDescription = "Open the previous clip in library order."
	}.WithIcon("\ue892");


	private readonly Button _next = new RoundedButton("Next")
	{
		Name = "NextClip",
		AccessibleDescription = "Open the next clip in library order."
	}.WithIcon("\ue893");


	private readonly GlassFlow _clipNavigation = new GlassFlow
	{
		Name = "ClipNavigation",
		AutoSize = true,
		WrapContents = false,
		Margin = new Padding(20, 0, 12, 0),
		Anchor = AnchorStyles.Left,
		Visible = false
	};


	private readonly GlassLabel _clipPosition = new GlassLabel
	{
		AutoSize = false, Height = 22, Width = 86, TextAlign = ContentAlignment.MiddleCenter,
		ForeColor = WindowTheme.Secondary,
		Anchor = AnchorStyles.Left,
		Margin = new Padding(8, 0, 8, 0)
	};


	private readonly Font _headingFont = new Font(UiFonts.Family, 14f, FontStyle.Bold);


	private readonly Font _dashboardHeadingFont = new Font(UiFonts.Family, 20f, FontStyle.Bold);


	private readonly Font _landingHeadingFont = new Font(UiFonts.Family, 24f, FontStyle.Bold);


	private readonly Font _primaryButtonFont = new Font(UiFonts.Family, 12f, FontStyle.Bold);


	private readonly Font _bodyFont = new Font(UiFonts.Family, 10f);


	private readonly Icon _brandIcon = AppBrand.CreateWindowIcon();


	private readonly List<Task> _analysisJobs = new List<Task>();


	private CancellationTokenSource? _analysis;


	private IReadOnlyList<SavedClip> _allClips = Array.Empty<SavedClip>();


	private SavedClip? _selectedClip;


	private bool _canConfigure;


	private bool _allowClose;


	private int _refreshVersion;


	private int _previewVersion;


	private CompressionDialog? _compressionDialog;


	internal static readonly (string Name, int Seconds)[] Durations = new (string, int)[6]
	{
		("30 seconds", 30),
		("1 minute", 60),
		("2 minutes", 120),
		("3 minutes", 180),
		("4 minutes", 240),
		("5 minutes", 300)
	};


	private RecordingQuality? _loadedQuality;


	private int? _loadedFrameRate;


	private bool _reloadSettingsPending;


	internal bool CanChangeClipsDirectory
	{
		get
		{
			if (!EditorBusy && !EditorHasChanges && !_deletingClips && _compressionDialog == null)
			{
				return _reelDialog == null;
			}
			return false;
		}
	}


	internal Task PreviewLoad { get; private set; } = Task.CompletedTask;


	internal ClipPreview Preview => _preview;


	internal PreviewEditor Editor => EnsureEditor();

	private PreviewEditor EnsureEditor()
	{
		if (_editor is not null) return _editor;
		var editor = _editor = new PreviewEditor(_context, _preview);
		_preview.UseEditorLayout();
		editor.BusyChanged += UpdateClipActions;
		editor.Edited += async () =>
		{
			await RefreshClipsAsync();
		};
		editor.ChangesStateChanged += UpdateSaveEditedGlow;
		if (_titleRow is not null)
		{
			_titleRow.Controls.Add(editor.CompactVideoDetails);
			_titleRow.Controls.SetChildIndex(editor.CompactVideoDetails, 3);
		}
		BuildEditor();
		WindowTheme.Apply(_editorPage);
		editor.ApplyStudioPalette();
		ApplyPageUiScale();
		return editor;
	}


	internal ClipGallery Gallery => _gallery;


	internal bool EditorVisible => _editorPage.Visible;


	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint window);


	[DllImport("user32.dll", EntryPoint = "ShowWindow")]
	private static extern bool NativeShowWindow(nint window, int command);
	[DllImport("user32.dll")]
	private static extern bool BringWindowToTop(nint window);
	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint window);
	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();
	[DllImport("user32.dll")]
	private static extern bool FlashWindow(nint window, bool invert);


	internal void Reveal()
	{
		var handle = Handle;
		if (WindowState == FormWindowState.Minimized)
			NativeShowWindow(handle, 9); // SW_RESTORE also activates minimized windows.
		else if (!IsWindowVisible(handle))
			NativeShowWindow(handle, WindowState == FormWindowState.Maximized ? 3 : 5);
		if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
		BringWindowToTop(handle);
		SetForegroundWindow(handle);
		Activate();
		if (GetForegroundWindow() != handle) FlashWindow(handle, true);
	}


	internal RecorderWindow(TrayApplicationContext context)
	{
		RecorderWindow recorderWindow = this;
		Stopwatch startupClock = Stopwatch.StartNew();
		_context = context;
		_library = new ClipLibrary(context.ClipsDirectory);
		_thumbnailCache = new ClipThumbnailCache(Path.Combine(context.AppDirectory, "Thumbnails"));
		StartupStage("customisation");
		_hoverPreview = new ClipHoverPreview(context.ReportUiError);
		_dashboard = new DashboardView(context.ReportUiError, _hoverPreview, _thumbnailCache);
		_dashboard.ConfigureMicrophoneMeter(() => context.MicrophoneLevel, () => context.MicrophoneLive);
		StartupStage("dashboard view");
		_gallery = new ClipGallery(context.ReportUiError, _hoverPreview, _thumbnailCache);
		StartupStage("gallery view");
		StartupStage("editor tools");
		_gallery.ClipOpened += (SavedClip clip) =>
		{
			recorderWindow.OpenClip(clip, recorderWindow._gallery.VisibleClipBounds(clip));
		};
		_preview.PlaybackFailed += (Exception error) =>
		{
			context.ReportUiError("clip_preview_failed", error);
		};
		Text = "Bread Clip";
		AccessibleName = "Bread Clip";
		ShowIcon = false;
		Icon = _brandIcon;
		StartPosition = FormStartPosition.CenterScreen;
		AutoScaleMode = AutoScaleMode.Dpi;
		ClientSize = new Size(1360, 920);
		MinimumSize = MinimumWindowSize;
		Font = _bodyFont;
		KeyPreview = true;
		InitialiseWindowPreferences();
		ControlBox = true;
		MinimizeBox = (MaximizeBox = true);
		TableLayoutPanel shell = (_shell = new GlassLayout
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 2,
			Margin = Padding.Empty
		});
		shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172f));
		shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
		shell.Controls.Add(_sidebar, 0, 0);
		shell.Controls.Add(_shellStatus, 0, 1);
		shell.SetColumnSpan(_shellStatus, 2);
		int navIndex = 0;
		RoundedButton[] array = new RoundedButton[5] { _homeNav, _clipsNav, _settingsNav, _customisationNav, _helpNav };
		foreach (RoundedButton button in array)
		{
			button.NavigationStyle = true;
			button.AutoSize = false;
			button.MinimumSize = Size.Empty;
			button.Size = new Size(144, 48);
			button.Location = new Point(14, 54 + navIndex++ * 58);
			_sidebar.Controls.Add(button);
		}
		_sidebar.Controls.Add(_sidebarToggle);
		_sidebarToggle.Click += async (object? _, EventArgs _) =>
		{
			await recorderWindow.ToggleSidebarAsync();
		};
		_sidebar.Resize += (object? _, EventArgs _) =>
		{
			recorderWindow.LayoutShell();
		};
		_sidebar.Paint += (object? _, PaintEventArgs args) =>
		{
			int num2 = (int)Math.Ceiling((double)(18 * recorderWindow._sidebar.DeviceDpi) / 96.0);
			WindowTheme.DrawFadingDivider(args.Graphics, recorderWindow._sidebar.Width - 1, num2, Math.Max(0, recorderWindow._sidebar.Height - num2), recorderWindow._sidebar.DeviceDpi);
			if (recorderWindow._homeNav.CompactNavigation)
				LaunchArtwork.DrawClipInBounds(args.Graphics, recorderWindow.CollapsedBrandClipBounds());
			else if (recorderWindow.SidebarBrandBounds() is { Width: > 8f } brandRect)
				LaunchArtwork.DrawBrandLockup(args.Graphics, brandRect);
		};
		TableLayoutPanel root = (_root = new ContentSurfaceLayout
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(24, 20, 24, 18),
			ColumnCount = 1,
			RowCount = 2,
			Margin = Padding.Empty
		});
		root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		GlassLayout header = _headerLayout = new GlassLayout
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			ColumnCount = 3,
			RowCount = 2,
			Margin = Padding.Empty,
			Padding = new Padding(0, 0, 0, 6)
		};
		header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		_pageTitle.Font = _headingFont;
		_back.Name = "BackToLibrary";
		_back.Visible = false;
		GlassFlow heading = new GlassFlow
		{
			FlowDirection = FlowDirection.TopDown,
			WrapContents = false,
			AutoSize = true,
			Margin = Padding.Empty
		};
        FlowLayoutPanel titleRow = (_titleRow = Row(_back, _pageTitle, _clipNavigation, _recordingPill));
		titleRow.MinimumSize = new Size(0, 44);
		heading.Controls.Add(titleRow);
		heading.Controls.Add(_pageSubtitle);
		header.Controls.Add(heading, 0, 0);
		_previous.AccessibleName = "Previous clip";
		_next.AccessibleName = "Next clip";
		_clipNavigation.Controls.AddRange(_previous, _clipPosition, _next);
		Button[] array2 = new Button[2] { _previous, _next };
		foreach (Button obj in array2)
		{
			if (obj is RoundedButton rounded)
			{
				rounded.WithIcon(rounded.Glyph, only: true);
				rounded.Borderless = true;
			}
			obj.AutoSize = false;
			obj.MinimumSize = Size.Empty;
			obj.Size = new Size(28, 30);
			obj.Margin = new Padding(2, 5, 2, 0);
		}
		_clipPosition.Margin = new Padding(4, 8, 4, 0);
		FlowLayoutPanel editorActions = (_editorActionRow = Row(_saveEditedHeader, _compressHeader, _quickShare));
		header.Controls.Add(editorActions, 1, 0);
        _saveEditedHeader.IconPainter = PaintEditedSaveIcon;
        _saveEditedHeader.Click += async (_, _) => await SaveEditedWithFeedbackAsync();
        _compressHeader.Click += async (_, _) => await CompressSelectedAsync();
		_quickShare.Click += async (object? _, EventArgs _) =>
		{
			await recorderWindow.CompressSelectedAsync(quick: true);
		};
		header.Layout += (object? _, LayoutEventArgs _) =>
		{
            var available = header.GetColumnWidths().FirstOrDefault();
            recorderWindow._pageSubtitle.MaximumSize = new Size(Math.Clamp(available - 8, 180, 740), 0);
            if (recorderWindow._editor?.CompactVideoDetails.Visible != true) return;
            var details = recorderWindow._editor.CompactVideoDetails;
            var requiredWidth = _back.Width + _back.Margin.Horizontal + _pageTitle.Width + _pageTitle.Margin.Horizontal
                + _clipNavigation.Width + _clipNavigation.Margin.Horizontal + details.Width + details.Margin.Horizontal;
            var host = available >= requiredWidth ? (Control)titleRow : heading;
            if (details.Parent != host) host.Controls.Add(details);
		};
		_arrangeHome.AutoSize = false;
		_arrangeHome.MinimumSize = Size.Empty;
		_arrangeHome.Size = new Size(UiScale.Px(34, 28), UiScale.Px(34, 28));
		_arrangeHome.Margin = new Padding(0, 2, 6, 0);
		header.Controls.Add(Row(_arrangeHome, _capturePopoutButton), 2, 0);
		root.Controls.Add(header, 0, 0);
		ReloadDuration();
		_quickQuality.Name = "QuickQuality";
		_quickQuality.Format += (object? _, ListControlConvertEventArgs args) =>
		{
			if (args.ListItem is RecordingQuality quality)
			{
				args.Value = quality.Label();
			}
		};
		((ModernComboBox)_quickQuality).CompactText = (object item) =>
		{
			string text;
			if (!(item is RecordingQuality recordingQuality) || recorderWindow._quickQuality.Width >= 180)
			{
				text = recorderWindow._quickQuality.GetItemText(item);
				if (text == null)
				{
					return "";
				}
			}
			else
			{
				if (recordingQuality != RecordingQuality.Compact)
				{
					return $"{recordingQuality.Profile().Height}p · {recordingQuality.Profile().Bitrate / 1000000} Mb/s";
				}
				text = "720p";
			}
			return text;
		};
		((ModernComboBox)_duration).CompactText = (object item) => (recorderWindow._duration.Parent.Width >= 180) ? item.ToString() : item.ToString().Replace(" seconds", " s").Replace(" minutes", " m")
			.Replace(" minute", " m");
		((ModernComboBox)_quickFps).CompactText = (object item) => item.ToString();
		((ModernComboBox)_quickTarget).CompactText = (object item) =>
		{
			string text;
			if (!(item is Display display))
			{
				text = recorderWindow._quickTarget.GetItemText(item);
				if (text == null)
				{
					return "";
				}
			}
			else
			{
				text = DisplayLabel(display);
			}
			return text;
		};
		_quickTarget.Format += (object? _, ListControlConvertEventArgs args) =>
		{
			if (args.ListItem is Display display)
			{
				args.Value = DisplayLabel(display);
			}
		};
		GlassPanel saveActions = new GlassPanel
		{
			Size = new Size(164, 300),
			Margin = Padding.Empty
		};
		saveActions.Controls.Add(_save);
		RecordingToolbar capture = (_recordingToolbar = new RecordingToolbar(saveActions, new RecordingField("", "", _recordingSwitch, 104), new RecordingField("Display", "\ue7f4", new RecordingDisplayTile(_quickTarget), 200), new RecordingField("Game Only", "", _gameFocus, 124), new RecordingField("", "", _shortcutButton, 190), new RecordingField("Quality", "\ue7f4", new RecordingQualityTile(_quickQuality), 300), new RecordingField("", "", new RecordingChoiceSlider(_quickFps), 210), new RecordingField("", "", new RecordingDurationDial(_duration, Durations, () => context.ReplaySeconds), 280), new RecordingEstimate(_saveEstimate), _quickApply));
		((ModernComboBox)_quickTarget).Embedded = false;
		((ModernComboBox)_quickTarget).LeadingIcon = "\ue7f4";
		capture.Name = "CaptureToolbar";
		capture.Dock = DockStyle.Top;
		capture.Padding = new Padding(0, 0, 0, 12);
		_save.AutoSize = false;
		_save.Dock = DockStyle.Fill;
		_save.Margin = Padding.Empty;
		capture.Layout += (object? _, LayoutEventArgs _) =>
		{
			AlignCaptureAction();
		};
		capture.SizeChanged += (_, _) => recorderWindow.SyncCaptureBarHeight();
		_captureBar.SizeChanged += (_, _) => recorderWindow.SyncCaptureBarHeight();
		_dashboard.Layout += (object? _, LayoutEventArgs _) =>
		{
			AlignCaptureAction();
		};
		_save.Font = _primaryButtonFont;
		_quickApply.Margin = new Padding(0, 13, 8, 0);
		_saveEstimate.Margin = Padding.Empty;
		ToolTip tip = new ToolTip();
		_gameFocus.AccessibleDescription = "Capture only the detected game window. Apply restarts recording and clears unsaved replay history.";
		_quickQuality.AccessibleDescription = "Balanced 1080p uses 8 Mb/s at 60 FPS for smaller files. Balanced Plus 1080p uses 20 Mb/s for more detail in motion. Both use the same resolution. Video bitrate scales with FPS: 30 FPS uses half, 120 FPS twice and 240 FPS four times the 60 FPS bitrate.";
		_quickApply.AccessibleDescription = "Changing a recording source, quality or FPS restarts capture and clears unsaved replay history. Saved clips are kept.";
		_recordingSwitch.AccessibleDescription = "Turn replay recording on or off. Turning off clears unsaved replay history; saved clips stay intact.";
		_recordingSwitch.AccessibleDescription = "Turning off clears unsaved replay history. Saved clips stay intact.";
		_shortcutButton.AccessibleDescription = "Change the save shortcut. It uses your selected duration; recording keeps running.";
		_shortcutButton.TextChanged += (object? _, EventArgs _) =>
		{
			recorderWindow._shortcutButton.AccessibleName = "Change replay shortcut, current " + recorderWindow._shortcutButton.Text;
			recorderWindow._shortcutButton.AccessibleDescription = recorderWindow._shortcutButton.Text + " saves your selected replay duration. Click to change; recording keeps running.";
		};
		_shortcutButton.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.ShowShortcutDropdown();
		};
		_saveEstimate.AccessibleDescription = "Estimate for the selected recording settings, including mixed and separate source audio. Apply changes to use them. Lower FPS uses a lower target bitrate below 60 FPS. Actual size varies with content and available history.";
		Disposed += (object? _, EventArgs _) =>
		{
			tip.Dispose();
		};
		_captureBar.Controls.Add(capture);
		_capturePopoutButton.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.ShowCaptureControls();
		};
		_contentLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		_contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		_contentLayout.Controls.Add(_captureBar, 0, 0);
		_contentLayout.Controls.Add(_pages, 0, 1);
		_contentHost.Controls.Add(_contentLayout);
		root.Controls.Add(_contentHost, 0, 1);
		_pages.Controls.AddRange(_dashboard, _libraryPage, _editorPage, _settingsPage, _storagePage, _helpPage);
		BuildGallery();
		StartupStage("gallery");
		StartupStage("editor layout");
		BuildSettings(_settingsPage);
		StartupStage("settings");
		BuildDashboard();
		StartupStage("dashboard");
		StartupStage("help");
		_dashboard.Configure(context.Appearance);
		_dashboard.LayoutChanged += ApplyHomeLayout;
		_mainSurface.Controls.Add(root);
		BuildHomeEditor();
		_customisationNav.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.Navigate(recorderWindow.EnsureCustomisationPage());
		};
		_arrangeHome.Click += async (object? _, EventArgs _) =>
		{
			await recorderWindow.ArrangeHomeAsync();
		};
		_context.AppearanceChanged += AppearanceChanged;
		SystemEvents.UserPreferenceChanged += WindowsAppearanceChanged;
		shell.Controls.Add(_mainSurface, 1, 0);
		Controls.Add(shell);
		StartupStage("shell");
		WindowTheme.Apply(this);
		StartupStage("theme");
		Controls.Add(_transition);
		_transition.Dock = DockStyle.None;
		_transition.BringToFront();
		_pageSubtitle.ForeColor = WindowTheme.Secondary;
		_libraryStatus.ForeColor = (_microphoneState.ForeColor = WindowTheme.Secondary);
		_pageSubtitle.Click += (object? _, EventArgs _) =>
		{
			if (recorderWindow._editorPage.Visible && recorderWindow._editor is { } activeEditor)
			{
				activeEditor.ChangeGameTag();
				recorderWindow._pageSubtitle.Text = recorderWindow.EditorGameCaption();
			}
		};
		_back.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.Navigate(recorderWindow._editorPage.Visible ? (recorderWindow._clipReturnPage ?? recorderWindow._libraryPage) : recorderWindow._dashboard);
		};
		_settingsNav.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.ShowPage(settings: true);
		};
		_homeNav.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.Navigate(recorderWindow._dashboard);
		};
		_clipsNav.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.ShowPage(settings: false);
		};
		_shellStatus.SettingsRequested += () =>
		{
			recorderWindow.ShowPage(settings: true);
		};
		_shellStatus.DiagnosticsRequested += () =>
		{
			recorderWindow.EnsureHelpBuilt();
			recorderWindow.Navigate(recorderWindow._helpPage);
		};
		_helpNav.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.EnsureHelpBuilt();
			recorderWindow.Navigate(recorderWindow._helpPage);
		};
		_inspectorToggle.Click += (object? _, EventArgs _) =>
		{
			recorderWindow.ToggleInspector();
		};
		_preview.FullscreenRequested += ToggleVideoFullscreen;
		_quality.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			UpdateFpsChoices(recorderWindow._quality, recorderWindow._fps);
			recorderWindow._qualityTiles?.RefreshFromSource();
			recorderWindow._fpsTiles?.RefreshFromSource();
			recorderWindow.UpdateLiveProfileSummary();
		};
		_fps.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			recorderWindow._fpsTiles?.RefreshFromSource();
			recorderWindow.UpdateLiveProfileSummary();
		};
		_quickQuality.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			if (recorderWindow._updatingDisplayEstimate) return;
			UpdateFpsChoices(recorderWindow._quickQuality, recorderWindow._quickFps);
			recorderWindow.UpdateQuickApply();
			recorderWindow.UpdateSaveEstimate();
		};
		_quickFps.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			if (recorderWindow._updatingDisplayEstimate) return;
			recorderWindow.UpdateQuickApply();
			recorderWindow.UpdateSaveEstimate();
		};
		_quickTarget.SelectedIndexChanged += async (object? _, EventArgs _) =>
		{
			await recorderWindow.RecordingScreenChangedAsync(recorderWindow._quickTarget);
		};
		_duration.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			recorderWindow.DurationChanged();
		};
		UpdateSaveEstimate();
		Navigate(_dashboard, animate: false);
		_save.Click += async (object? _, EventArgs _) =>
		{
			await recorderWindow.SaveFromButtonAsync();
		};
		_recordingSwitch.Click += async (object? _, EventArgs _) =>
		{
            if (_togglingRecording) return;
            var requested = !context.RecordingRequested;
            _togglingRecording = true;
            _recordingSwitch.Checked = requested;
            try { await context.SetRecordingAsync(requested); }
            finally
            {
                _togglingRecording = false;
                if (!IsDisposed) _recordingSwitch.Checked = context.RecordingRequested;
            }
		};
		_gameFocus.CheckedChanged += (object? _, EventArgs _) =>
		{
			recorderWindow.UpdateQuickApply();
			recorderWindow.UpdateSaveEstimate();
		};
		_quickApply.Click += async (object? _, EventArgs _) =>
		{
			Display[] targets = ScreenTargets(recorderWindow._quickTarget.SelectedItem);
			Display display = targets.FirstOrDefault();
			if ((object)display != null && recorderWindow._quickQuality.SelectedItem is RecordingQuality quality && recorderWindow._quickFps.SelectedItem is int fps)
			{
				TrayApplicationContext trayApplicationContext = context;
				RecordingQuality? quality2 = quality;
				IReadOnlyList<Display> selectedDisplays = targets;
				bool? gameFocus = recorderWindow._gameFocus.Checked;
				Func<bool?> confirmReplayReset = recorderWindow.ConfirmCaptureChange;
				await trayApplicationContext.ApplySettingsAsync(display, fps, null, null, quality2, selectedDisplays, gameFocus, confirmReplayReset);
			}
		};
		shell.SizeChanged += (object? _, EventArgs _) =>
		{
			recorderWindow.LayoutShell();
		};
		LayoutShell();
		KeyDown += (object? _, KeyEventArgs args) =>
		{
			if (recorderWindow._editorPage.Visible && args.KeyCode == Keys.F11)
			{
				recorderWindow.ToggleVideoFullscreen();
				bool handled = (args.SuppressKeyPress = true);
				args.Handled = handled;
			}
			else if (recorderWindow._editorPage.Visible && args.KeyCode == Keys.Escape && recorderWindow._preview.CropMode)
			{
				recorderWindow._preview.CancelCropDraw();
				bool handled = (args.SuppressKeyPress = true);
				args.Handled = handled;
			}
			else
			{
				Control control = recorderWindow;
				while (true)
				{
					Control control2 = control.Controls.Cast<Control>().FirstOrDefault((Control control3) => control3.ContainsFocus);
					if (control2 == null)
					{
						break;
					}
					control = control2;
				}
				bool handled = !recorderWindow._editorPage.Visible;
				if (!handled)
				{
					bool flag4 = ((control is TextBoxBase || control is NumericUpDown || control is ComboBox || control is ButtonBase) ? true : false);
					handled = flag4;
				}
				if (!handled)
				{
					if (args.KeyCode == Keys.Space)
					{
						if (recorderWindow._preview.IsPlaying)
						{
							recorderWindow._preview.Pause();
						}
						else
						{
							recorderWindow._preview.Play();
						}
						handled = (args.SuppressKeyPress = true);
						args.Handled = handled;
					}
					else if (args.KeyCode == Keys.Escape && !recorderWindow.EditorBusy && (recorderWindow._editor is null || !recorderWindow._editor.Timeline.Focused || !recorderWindow._editor.Timeline.HasMotionSelection))
					{
						_ = recorderWindow.Navigate(recorderWindow._clipReturnPage ?? recorderWindow._libraryPage);
						handled = (args.SuppressKeyPress = true);
						args.Handled = handled;
					}
				}
			}
		};
		void AlignCaptureAction()
		{
			int inset = (recorderWindow._dashboard.Visible ? Math.Max(0, recorderWindow._dashboard.Width - recorderWindow._dashboard.ClientSize.Width) : capture.Padding.Right);
			capture.AlignRightInset(inset);
		}
		void StartupStage(string name)
		{
			Trace.WriteLine($"Bread startup {name}: {startupClock.Elapsed.TotalMilliseconds:F1} ms");
		}
	}


	private GlassLayout? _libraryToolbar;
	private RoundedButton? _openClipsFolder;
	private GlassFlow? _libraryViewRow;
	private PreferencePages? _settingsPages;
	private GlassPanel? _settingsApplyBar;
	private GlassLabel? _settingsApplyNote;
	private TimelineControlsBar? _editorControlsBar;

	private void BuildGallery()
	{
		GlassLayout layout = new GlassLayout
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 2,
			Margin = Padding.Empty
		};
		layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		_sort.Items.AddRange("Newest first", "Oldest first", "Edited first", "Largest first", "Smallest first");
		_sort.SelectedIndex = 0;
		RoundedButton folder = (_openClipsFolder = new RoundedButton("Open folder") { HoverGrow = true }.WithIcon("\ue8b7"));
		folder.Click += (object? _, EventArgs _) =>
		{
			_context.OpenClipsFolder((_gallery.SelectedClip ?? _gallery.Clips.FirstOrDefault())?.Path);
		};
		GlassLayout tools = (_libraryToolbar = new GlassLayout
		{
			Name = "LibraryToolbar",
			Dock = DockStyle.Fill,
			AutoSize = true,
			ColumnCount = 4,
			RowCount = 3,
			Margin = Padding.Empty
		});
		tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190f));
		tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48f));
		tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
		tools.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		tools.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		tools.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		SearchField search = _search;
		DockStyle dock = (_sort.Dock = DockStyle.Fill);
		search.Dock = dock;
		_search.Margin = new Padding(0, 0, 12, 0);
		_sort.Margin = new Padding(0, 0, 8, 0);
		Button refresh = _refresh;
		Padding margin = (folder.Margin = Padding.Empty);
		refresh.Margin = margin;
		tools.Controls.Add(_search, 0, 0);
		tools.Controls.Add(HostLibraryFilter((ModernComboBox)_sort), 1, 0);
		tools.Controls.Add(_refresh, 2, 0);
		tools.Controls.Add(folder, 3, 0);
		_selectClips.Dock = DockStyle.Fill;
		_selectClips.AutoSize = false;
		_selectClips.MinimumSize = Size.Empty;
		_selectClips.Margin = new Padding(8, 0, 0, 0);
		GlassFlow viewRow = (_libraryViewRow = new GlassFlow
		{
			AutoSize = true,
			WrapContents = false,
			Margin = new Padding(0, 6, 0, 8),
			Dock = DockStyle.Fill
		});
		viewRow.Controls.Add(_libraryStatus);
        _libraryStatus.Margin = new Padding(0, 8, 2, 0);
        _libraryStatus.Font = _libraryMarkSeen.Font = Font;
        viewRow.Controls.Add(_libraryMarkSeen);
		BuildLibraryViews(viewRow);
		tools.Controls.Add(viewRow, 0, 1);
        tools.SetColumnSpan(viewRow, 2);
        _refresh.Margin = new Padding(0, 0, 8, 0);
        _refresh.MinimumSize = Size.Empty;
        _refresh.Dock = folder.Dock = DockStyle.Fill;
        _selectClips.Dock = DockStyle.None;
        _selectClips.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        _selectClips.Margin = new Padding(0, 7, 8, 10);
        _selectClips.Height = _refresh.Height;
        _gameFilter.Dock = DockStyle.Fill;
        _gameFilter.Margin = new Padding(0, 7, 0, 10);
        _gameFilter.Height = folder.Height;
        tools.Controls.Add(_selectClips, 2, 1);
		tools.Controls.Add(HostLibraryFilter(_gameFilter), 3, 1);
		_gameFilter.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			if (!_syncingGames)
			{
				FilterGallery(animateGameView: true);
			}
		};
		BuildSelectionActions();
		tools.Controls.Add(_selectionActions, 0, 2);
		tools.SetColumnSpan(_selectionActions, 4);
		_gallery.Margin = Padding.Empty;
		layout.Controls.Add(tools, 0, 0);
		layout.Controls.Add(_gallery, 0, 1);
		_libraryPage.Controls.Add(layout);
		_search.TextChanged += (object? _, EventArgs _) =>
		{
			FilterGallery();
		};
		_sort.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			FilterGallery();
		};
		_refresh.Click += async (object? _, EventArgs _) =>
		{
			await RefreshClipsAsync();
		};
	}


	private void BuildEditor()
	{
		GlassLayout glassLayout = new GlassLayout
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 1,
			Margin = Padding.Empty
		};
		TableLayoutPanel tableLayoutPanel = glassLayout;
		_editorBody = glassLayout;
		var editor = _editor!;
		TableLayoutPanel body = tableLayoutPanel;
		body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320f));
		body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		TimelineControlsBar controls = (_editorControlsBar = new TimelineControlsBar(editor.TimelineOptions()));
		GlassPanel timeline = new GlassPanel
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(0, 0, 0, 2)
		};
		TimelineViewport lanes = new TimelineViewport
		{
			Dock = DockStyle.Fill
		};
		editor.Timeline.Dock = DockStyle.Top;
		editor.Timeline.Height = editor.Timeline.ContentHeight;
		editor.Timeline.VerticalScrollRequested += lanes.ScrollWheel;
		lanes.Controls.Add(editor.Timeline);
		timeline.Controls.Add(lanes);
		timeline.Controls.Add(editor.TimelineScroll);
		GlassPanel deck = new GlassPanel();
		deck.Controls.Add(timeline);
		deck.Controls.Add(controls);
		TimelineWorkspace timelineWorkspace = new TimelineWorkspace(_previewHost, deck, editor.Timeline)
		{
			Margin = new Padding(14, 0, 0, 0)
		};
		TimelineWorkspace timelineWorkspace2 = timelineWorkspace;
		_editorWorkspace = timelineWorkspace;
		TimelineWorkspace workspace = timelineWorkspace2;
		_previewHost.Controls.Add(_preview);
		bool sizingTimeline = false;
		lanes.ClientSizeChanged += (object? _, EventArgs _) =>
		{
			RefreshTimelineSize();
		};
		controls.SizeChanged += (object? _, EventArgs _) =>
		{
			RefreshTimelineSize();
		};
		editor.Timeline.TracksChanging += workspace.PrepareTrackChange;
		editor.Timeline.TracksChanged += () =>
		{
			RefreshTimelineSize();
			workspace.FinishTrackChange();
		};
		editor.Timeline.ViewChanged += RefreshTimelineSize;
		RefreshTimelineSize();
		editor.ConfigureActions(_compress, _rename, _delete, _clipDetails);
		_compress.Font = _primaryButtonFont;
		editor.UseCompactPane();
		editor.ConfigurePaneToggle(_inspectorToggle, async (Action? prepare) =>
		{
			if (!_inspectorExpanded)
			{
				await ToggleInspectorAsync(prepare);
			}
		}, () => MoveInspectorAsync());
		editor.Dock = DockStyle.None;
		editor.Width = 320;
		editor.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
		_inspectorHost.Margin = Padding.Empty;
		_inspectorHost.Controls.Add(editor);
		_inspectorHost.Resize += (object? _, EventArgs _) =>
		{
			editor.SetBounds(0, 0, _inspectorHost.Width, _inspectorHost.Height);
		};
		body.Controls.Add(workspace, 0, 0);
		body.SetColumnSpan(workspace, 2);
		workspace.Margin = Padding.Empty;
		_editorPage.Controls.Add(body);
		SettleInspector();
		_previous.Click += (object? _, EventArgs _) =>
		{
			MoveClip(-1);
		};
		_next.Click += (object? _, EventArgs _) =>
		{
			MoveClip(1);
		};
		_rename.Click += (object? _, EventArgs _) =>
		{
			RenameSelected();
		};
		_delete.Click += (object? _, EventArgs _) =>
		{
			DeleteSelected();
		};
		editor.CompressRequested += async () => await CompressSelectedAsync();
		_compress.Click += async (object? _, EventArgs _) =>
		{
			await CompressSelectedAsync();
		};
		UpdateClipActions();
		void RefreshTimelineSize()
		{
			if (sizingTimeline)
			{
				return;
			}
			sizingTimeline = true;
			try
			{
				workspace.SetAutomaticHeight(controls.Height + Math.Min(220, editor.Timeline.PreferredHeight + (editor.TimelineScroll.Visible ? editor.TimelineScroll.Height : 0) + 8));
				editor.Timeline.Height = Math.Max(editor.Timeline.ContentHeight, lanes.ClientSize.Height);
				lanes.AutoScrollMinSize = new Size(0, editor.Timeline.Height);
			}
			finally
			{
				sizingTimeline = false;
			}
		}
	}


	private void BuildSettings(Control parent)
	{
		PreferencePages layout = (_settingsPages = new PreferencePages("Settings"));
		FormSection recording = new FormSection("Capture setup", "\ue714");
		FormSection launch = new FormSection("Windows startup", "\ue7f4");
		FormSection shortcuts = new FormSection("Replay & highlights", "\ue765");
		GlassLabel startupFeedback = new GlassLabel
		{
			AutoSize = true,
			ForeColor = WindowTheme.Secondary,
			MaximumSize = new Size(760, 0)
		};
		ModernCheckBox windowsStartup = new ModernCheckBox
		{
			Text = "Start Bread Clip when I sign in",
			SettingRowStyle = true,
			IconGlyph = "\ue7f4",
			Description = "Launch quietly in the system tray when Windows starts.",
			AutoSize = false,
			Width = 340,
			Height = 64,
			Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
			Margin = new Padding(0, 4, 0, 8),
			Name = "StartWithWindows"
		};
		bool syncingWindowsStartup = false;
		try
		{
			windowsStartup.Checked = WindowsStartup.IsEnabled(_context.AppDirectory);
		}
		catch (Exception ex)
		{
			windowsStartup.Enabled = false;
			_context.ReportUiError("windows_startup_check_failed", ex);
			startupFeedback.Text = "Windows startup could not be checked. Restart Bread Clip to try again.";
		}
		windowsStartup.CheckedChanged += (object? _, EventArgs _) =>
		{
			if (syncingWindowsStartup)
			{
				return;
			}
			try
			{
				WindowsStartup.SetEnabled(windowsStartup.Checked, _context.AppDirectory);
				startupFeedback.Text = (windowsStartup.Checked ? "Starts quietly in the system tray." : "Windows startup is off.");
			}
			catch (Exception ex2)
			{
				syncingWindowsStartup = true;
				try
				{
					windowsStartup.Checked = !windowsStartup.Checked;
				}
				finally
				{
					syncingWindowsStartup = false;
				}
				startupFeedback.Text = "Could not change Windows startup: " + ex2.Message;
			}
		};
		launch.Full(windowsStartup);
		launch.Full(startupFeedback);
		ModernCheckBox startup = new ModernCheckBox
		{
			Text = "Start recording when I open Bread Clip",
			SettingRowStyle = true,
			IconGlyph = "\ue714",
			Description = "Begin buffering instant replay automatically on launch.",
			AutoSize = false,
			Width = 340,
			Height = 64,
			Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
			Margin = new Padding(0, 6, 0, 8),
			Checked = _context.RecordOnLaunch,
			Name = "RecordOnLaunch"
		};
		bool updatingStartup = false;
		startup.CheckedChanged += (object? _, EventArgs _) =>
		{
			if (updatingStartup)
			{
				return;
			}
			try
			{
				_context.SetRecordOnLaunch(startup.Checked);
			}
			catch (Exception ex2)
			{
				updatingStartup = true;
				try
				{
					startup.Checked = _context.RecordOnLaunch;
				}
				finally
				{
					updatingStartup = false;
				}
				MessageBox.Show(this, ex2.Message, "Could not save startup preference", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		};
		launch.Full(startup);
		launch.Note("Windows startup opens the tray app. Recording on launch is a separate choice.");
		GlassLayout displayRow = new GlassLayout
		{
			Dock = DockStyle.Fill,
			Height = 44,
			ColumnCount = 2,
			RowCount = 1,
			Margin = Padding.Empty
		};
		displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44f));
		displayRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		_display.Dock = DockStyle.Fill;
		_rescan.Dock = DockStyle.Fill;
		_rescan.AutoSize = false;
		if (_rescan is RoundedButton refreshDisplay)
		{
			refreshDisplay.WithIcon("\ue72c", only: true);
		}
		_rescan.MinimumSize = Size.Empty;
		_rescan.Margin = new Padding(UiScale.Px(6, 4), 0, 0, 0);
		displayRow.Controls.Add(_display, 0, 0);
		displayRow.Controls.Add(_rescan, 1, 0);
		recording.Add("Primary display", displayRow, "\ue7f4");
		RoundedButton screens = new RoundedButton("Choose recording screens…")
		{
			Name = "SelectRecordingScreens",
			RaisedSurface = true
		}.WithIcon("\ue7fc");
		screens.Click += async (object? _, EventArgs _) =>
		{
			await ChooseRecordingScreensAsync();
		};
		recording.Add("Multiple screens", screens, "\ue7fc");
		_quality.Visible = false;
		_qualityTiles = new TactileTileGroup("QualityTiles", "Recording quality")
		{
			PreferredMaxColumns = 2,
			TileHeight = 52
		};
		_qualityTiles.Controls.Add(_quality);
		_qualityTiles.BindToComboBox(_quality, DescribeQualityTile);
		recording.Add("Quality", _qualityTiles, "\uf105");
		_fps.Visible = false;
		_fpsTiles = new TactileTileGroup("FpsTiles", "Frame rate")
		{
			PreferredMaxColumns = 3,
			TileHeight = 48
		};
		_fpsTiles.Controls.Add(_fps);
		_fpsTiles.BindToComboBox(_fps, DescribeFpsTile);
		recording.Add("Frame rate", _fpsTiles, "\ue945");
		recording.Note("Ultra · 1440p supports up to 144 FPS. Max Quality · 4K supports up to 60 FPS.");

		FormSection captureProfile = new FormSection("Capture profile & live status", "\ue9d2");
		_captureProfileSummary = new GlassLabel
		{
			Name = "CaptureProfileSummary",
			AutoSize = true,
			MaximumSize = new Size(900, 0),
			ForeColor = WindowTheme.Text,
			Margin = new Padding(0, 4, 0, 6)
		};
		captureProfile.Full(_captureProfileSummary);
		UpdateLiveProfileSummary();

		FormSection audio = new FormSection("Sources & levels", "\ue767");
		audio.Full(_microphone);
		audio.Add("Game and apps", Level(_gameVolume), "\ue767");
		audio.Add("My microphone", Level(_micVolume), "\ue720");
		audio.Add("Discord", Level(_discordVolume), "\ue95e");
		audio.Add("Discord connection", _discordState, "\ue95e");
		audio.Note("Levels apply to new saves. Adjust individual Discord voices in Discord.");
		FormSection storage = new FormSection("Clip storage", "\ue8b7");
		_clipsFolderPath.Text = _context.ClipsDirectory;
		storage.Add("Clips folder", _clipsFolderPath, "\ue8b7");
		RoundedButton openFolder = new RoundedButton("Open clips folder") { RaisedSurface = true }.WithIcon("\ue8b7");
		openFolder.Click += (object? _, EventArgs _) =>
		{
			_context.OpenClipsFolder();
		};
		_changeClipsFolder.Name = "ChangeClipsFolder";
		if (_changeClipsFolder is RoundedButton changeFolderBtn)
		{
			changeFolderBtn.RaisedSurface = true;
			changeFolderBtn.WithIcon("\ue70f");
		}
		_changeClipsFolder.Click += async (object? _, EventArgs _) =>
		{
			await ChangeClipsFolderAsync();
		};
		storage.Add("", Row(_changeClipsFolder, openFolder));
		storage.Note("New clips go here. Existing clips and replay history stay put.");
		shortcuts.Add("Save replay", _shortcutNote, "\ue765");
		RoundedButton changeShortcut = new RoundedButton("Change save shortcut") { RaisedSurface = true }.WithIcon("\ue70f");
		changeShortcut.Click += (object? _, EventArgs _) =>
		{
			using ShortcutDialog shortcutDialog = new ShortcutDialog(_context);
			shortcutDialog.ShowDialog(this);
		};
		shortcuts.Add("", changeShortcut);
		BuildHighlightSettings(shortcuts);
		shortcuts.Note("The save shortcut uses your selected duration. Ctrl+Alt+F2–F6 saves 1–5 minutes.");
		layout.AddPage("Recording", "\ue714", new SectionPair("RecordingTopPair", recording, BuildGamingModeSettings()), captureProfile);
		var audioRouting = new FormSection("Separate microphone and game audio", "\ue767");
		audioRouting.Note("With SteelSeries Sonar, set your game to Sonar Gaming and choose Sonar Microphone as the Bread Clip input. Route mic monitoring to a playback device outside the captured mix, or turn off monitoring in Sonar. Game Only records audio from the selected game instead of the playback mix.");
		layout.AddPage("Audio", "\ue767", new SectionPair("AudioTopPair", audio, audioRouting));
		layout.AddPage("Storage", "\ue8b7", storage);
		layout.AddPage("App & keys", "\ue713", new SectionPair("AppKeysTopPair", launch, shortcuts), BuildUpdates());
		GlassPanel applyBar = (_settingsApplyBar = new GlassPanel
		{
			Name = "SettingsApplyBar",
			Dock = DockStyle.Bottom,
			Height = 76,
			Padding = new Padding(0, 12, 8, 4)
		});
		GlassLabel note = (_settingsApplyNote = new GlassLabel
		{
			Text = "Apply capture changes when ready. Display, quality, FPS or microphone changes clear unsaved replay history.",
			Dock = DockStyle.Fill,
			ForeColor = WindowTheme.Secondary,
			TextAlign = ContentAlignment.MiddleLeft,
			Padding = new Padding(8, 0, 18, 0)
		});
		_apply.Text = "Apply changes";
		_apply.AccessibleName = "Apply recording settings";
		_apply.Dock = DockStyle.Right;
		_apply.AutoSize = false;
		_apply.Width = 184;
		_apply.MinimumSize = Size.Empty;
		if (_apply is RoundedButton applyAction)
		{
			applyAction.WithIcon("\ue73e");
		}
		applyBar.Controls.Add(note);
		applyBar.Controls.Add(_apply);
		layout.SelectionChanged += (int index) =>
		{
			_apply.Visible = index < 2;
			note.Text = ((index < 2) ? "Apply capture changes when ready. Display, quality, FPS or microphone changes clear unsaved replay history." : "Changes in this section save automatically.");
		};
		if (parent is ScrollableControl scroller)
		{
			scroller.AutoScroll = false;
			scroller.AutoScrollMinSize = Size.Empty;
		}
		parent.Controls.Add(layout);
		parent.Controls.Add(applyBar);
		((ModernComboBox)_duration).PickerRequested = ShowDurationDropdown;
		((ModernComboBox)_display).PickerRequested = async () =>
		{
			await ChooseRecordingScreensAsync();
		};
		((ModernComboBox)_quickTarget).PickerRequested = async () =>
		{
			await ChooseRecordingScreensAsync();
		};
		_display.Format += (object? _, ListControlConvertEventArgs args) =>
		{
			if (args.ListItem is Display display)
			{
				args.Value = display.Label;
			}
		};
		_display.SelectedIndexChanged += async (object? _, EventArgs _) =>
		{
			await RecordingScreenChangedAsync(_display);
		};
		_rescan.Click += (object? _, EventArgs _) =>
		{
			ReloadSettings();
		};
		_apply.Click += async (object? _, EventArgs _) =>
		{
			Display[] targets = ScreenTargets(_display.SelectedItem);
			Display display = targets.FirstOrDefault();
			if ((object)display != null)
			{
				TrayApplicationContext context = _context;
				int frameRate = (int)_fps.SelectedItem;
				bool? captureMicrophone = _microphone.Checked;
				AudioMixSettings audioMix = new AudioMixSettings((double)_gameVolume.Value / 100.0, (double)_micVolume.Value / 100.0, (double)_discordVolume.Value / 100.0);
				RecordingQuality? quality = _quality.SelectedItem as RecordingQuality?;
				Func<bool?> confirmReplayReset = ConfirmCaptureChange;
				await context.ApplySettingsAsync(display, frameRate, captureMicrophone, audioMix, quality, targets, null, confirmReplayReset);
			}
		};
		static Control Level(NumericUpDown number)
		{
			ModernSlider slider = new ModernSlider
			{
				Minimum = 0,
				Maximum = 400,
				Value = (int)number.Value,
				Width = UiScale.Px(220, 160),
				AccessibleName = number.AccessibleName
			};
			bool syncing = false;
			slider.ValueChanged += (object? _, EventArgs _) =>
			{
				if (!syncing)
				{
					number.Value = slider.Value;
				}
			};
			slider.Enabled = number.Enabled;
			number.EnabledChanged += (object? _, EventArgs _) =>
			{
				slider.Enabled = number.Enabled;
			};
			number.ValueChanged += (object? _, EventArgs _) =>
			{
				syncing = true;
				try
				{
					slider.Value = (int)number.Value;
				}
				finally
				{
					syncing = false;
				}
			};
			// The slider absorbs narrow columns so the value is never cut off.
			GlassLayout row = new GlassLayout
			{
				Name = "AudioLevelRow",
				ColumnCount = 3,
				RowCount = 1,
				AutoSize = true,
				AutoSizeMode = AutoSizeMode.GrowAndShrink,
				Anchor = AnchorStyles.Left | AnchorStyles.Right,
				Margin = Padding.Empty
			};
			row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			slider.MinimumSize = new Size(60, 0);
			slider.Anchor = AnchorStyles.Left | AnchorStyles.Right;
			number.Anchor = AnchorStyles.None;
			row.Controls.Add(slider, 0, 0);
			row.Controls.Add(number, 1, 0);
			row.Controls.Add(new GlassLabel { Text = "%", AutoSize = true, Anchor = AnchorStyles.None, Margin = new Padding(4, 0, 0, 0) }, 2, 0);
			return row;
		}
	}


	private static FlowLayoutPanel Row(params Control[] controls)
	{
		GlassFlow glassFlow = new GlassFlow();
		glassFlow.AutoSize = true;
		glassFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		glassFlow.WrapContents = false;
		glassFlow.Margin = Padding.Empty;
		glassFlow.Controls.AddRange(controls);
		return glassFlow;
	}


	private static NumericUpDown VolumeControl(string name)
	{
		return new ModernNumberBox
		{
			Minimum = 0m,
			Maximum = 400m,
			Value = 100m,
			Width = 100,
			AccessibleName = name,
			Margin = new Padding(3, 5, 3, 5)
		};
	}


	private static ComboBox FpsControl(string name)
	{
		ModernComboBox combo = new ModernComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 92,
			Name = name,
			AccessibleName = "Recording FPS preset",
			FormattingEnabled = true,
			Margin = new Padding(3)
		};
		foreach (int fps in VideoFrameRate.Presets)
		{
			combo.Items.Add(fps);
		}
		combo.Format += (object? _, ListControlConvertEventArgs args) =>
		{
			args.Value = $"{args.ListItem} FPS";
		};
		return combo;
	}


	private static void UpdateFpsChoices(ComboBox quality, ComboBox fps, int? preferred = null)
	{
        var displays = quality.FindForm() is RecorderWindow form
            ? ScreenTargets(ReferenceEquals(quality, form._quickQuality) ? form._quickTarget.SelectedItem : form._display.SelectedItem)
            : [];
		object selectedItem = quality.SelectedItem;
		if (!(selectedItem is RecordingQuality))
		{
			return;
		}
		RecordingQuality preset = (RecordingQuality)selectedItem;
		int requested = preferred ?? ((fps.SelectedItem is int current) ? current : 30);
		var refresh = displays.Where(target => target.RefreshRate > 1).Select(target => target.RefreshRate).DefaultIfEmpty(int.MaxValue).Min();
        int[] choices = VideoFrameRate.Presets.Where(rate => rate <= preset.MaximumFrameRate() && (rate == 30 || rate - 1 <= refresh)).ToArray();
		int selected = choices.LastOrDefault((int num2) => num2 <= requested, choices[0]);
		if (fps.Items.Cast<object>().SequenceEqual(choices.Cast<object>()))
		{
			fps.SelectedItem = selected;
			return;
		}
		fps.BeginUpdate();
		fps.Items.Clear();
		int[] array = choices;
		foreach (int rate in array)
		{
			fps.Items.Add(rate);
		}
		fps.SelectedItem = choices.LastOrDefault((int num2) => num2 <= requested, choices[0]);
		fps.EndUpdate();
	}


	private static ComboBox QualityControl()
	{
		ModernComboBox combo = new ModernComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 236,
			AccessibleName = "Recording quality preset",
			FormattingEnabled = true,
			Margin = new Padding(3)
		};
		RecordingQuality[] values = Enum.GetValues<RecordingQuality>();
		foreach (RecordingQuality quality in values)
		{
			combo.Items.Add(quality);
		}
		combo.Format += (object? _, ListControlConvertEventArgs args) =>
		{
			if (args.ListItem is RecordingQuality quality2)
			{
				args.Value = quality2.Label();
			}
		};
		return combo;
	}

	private static (string Title, string Subtitle, string Glyph) DescribeQualityTile(object item)
	{
		if (item is not RecordingQuality quality) return (item?.ToString() ?? "", "", "\uf105");
		var profile = quality.Profile();
		var labelParts = quality.Label().Split('·');
		var title = labelParts[0].Trim();
		var subtitle = $"{profile.Height}p · {profile.Bitrate / 1_000_000} Mb/s";
		var glyph = quality switch
		{
			RecordingQuality.Compact => "\ue714",
			RecordingQuality.Balanced => "\uf105",
			RecordingQuality.Qhd => "\ue945",
			_ => "\ue9d2"
		};
		return (title, subtitle, glyph);
	}

	private static (string Title, string Subtitle, string Glyph) DescribeFpsTile(object item)
	{
		if (item is not int fps) return (item?.ToString() ?? "", "", "\ue945");
		var subtitle = fps <= 30 ? "Light CPU" : fps <= 60 ? "Balanced" : "High refresh";
		var glyph = fps <= 30 ? "\ue917" : fps <= 60 ? "\ue945" : "\ue9d2";
		return ($"{fps} FPS", subtitle, glyph);
	}

	internal void UpdateLiveProfileSummary()
	{
		if (_captureProfileSummary is null || IsDisposed) return;
		var screens = ScreenTargets(_display.SelectedItem).Length;
		var screenText = screens > 1 ? $"{screens} displays" : "Primary display";
		var quality = _quality.SelectedItem is RecordingQuality selectedQ ? selectedQ.Label() : _context.Quality.Label();
		var fps = _fps.SelectedItem is int selectedFps ? selectedFps : _context.FrameRate;
		var gaming = _context.Creator.GamingMode switch
		{
			GamingModePreference.Off => "Gaming Mode Off",
			GamingModePreference.On => "Gaming Mode On",
			_ => _context.GamingModeActive ? "Gaming Mode Active" : "Gaming Mode Auto"
		};
		_captureProfileSummary.Text = $"{screenText}  ·  {quality}  ·  {fps} FPS  ·  {gaming}";
	}


    private bool _togglingRecording;
    internal void UpdateRecorderState(string status, string lastSaved, bool canConfigure, bool canSave)
    {
        // The recorder's busy phase is transient during an explicit switch click.
        // Avoid disabling and re-enabling every native UI surface mid-transition.
        if (_togglingRecording) canConfigure = _canConfigure;
		UpdateHighlightState();
		_microphoneState.Text = _context.MicrophoneStatus;
		_canConfigure = canConfigure;
		_changeClipsFolder.Enabled = canConfigure && CanChangeClipsDirectory;
		ComboBox display = _display;
		ComboBox fps = _fps;
		Button rescan = _rescan;
		CheckBox microphone = _microphone;
		NumericUpDown gameVolume = _gameVolume;
		bool flag = (_micVolume.Enabled = canConfigure);
		bool flag3 = (gameVolume.Enabled = flag);
		bool flag5 = (microphone.Enabled = flag3);
		bool flag7 = (rescan.Enabled = flag5);
		bool enabled = (fps.Enabled = flag7);
		display.Enabled = enabled;
		_discordVolume.Enabled = canConfigure && _context.DiscordConnected;
		_discordState.Text = _context.DiscordStatus;
		_apply.Enabled = canConfigure && ScreenTargets(_display.SelectedItem).Length != 0;
		_save.Enabled = canSave;
		_duration.Enabled = canConfigure;
		ComboBox quickQuality = _quickQuality;
		ComboBox quickFps = _quickFps;
		Button quickApply = _quickApply;
		flag5 = (_quality.Enabled = canConfigure);
		flag7 = (quickApply.Enabled = flag5);
		enabled = (quickFps.Enabled = flag7);
		quickQuality.Enabled = enabled;
		_quickTarget.Enabled = canConfigure;
		_gameFocus.Enabled = canConfigure;
		_dashboard.UpdateAudioState(canConfigure, _context.MicrophoneDeviceId, _context.CaptureMicrophone, _context.MicrophoneStatus);
		_dashboard.UpdateMicrophoneGain(_context.AudioMix.Microphone);
		_recordingToolbar?.SetRecording(_context.IsRecording, animate: _context.StartupReady);
		if (_context.StartupReady) _recordingSwitch.Checked = _context.RecordingRequested;
		else _recordingSwitch.SetCheckedImmediately(_context.RecordingRequested);
		_recordingSwitch.Enabled = canConfigure;
		if (_quickTarget.Parent is RecordingTargetSelector targetSelector) targetSelector.UpdateState(_context.IsRecording); else if (_quickTarget.Parent is RecordingDisplayTile displayTile) displayTile.Sync();
		_recordingPill.Recording = _context.IsRecording;
		_recordingPill.Invalidate();
		_shortcutButton.Text = _context.Shortcut.Name;
		_shortcutButton.Enabled = canConfigure;
		_shortcutHelp.Text = _context.Shortcut.Name;
		_shortcutNote.Text = _context.Shortcut.Name + " saves replay";
		_shellStatus.ShortcutName = _context.Shortcut.Name;
		UpdateDetectedGame();
		_shellStatus.UpdateState(status, lastSaved, _context.IsRecording, $"{_context.FrameRate} FPS · {_context.Quality}");
		UpdateDiagnosticsLabel();
		UpdateQuickApply();
		UpdateSaveEstimate();
	}


	internal static long EstimatedReplayBytes(RecordingQuality quality, int fps, int seconds, int audioSources)
	{
		quality.ValidateFrameRate(fps);
		bool flag = seconds <= 0;
		if (!flag)
		{
			bool flag2 = ((audioSources < 0 || audioSources > 3) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentOutOfRangeException("seconds");
		}
		int audioBits = ((audioSources != 0) ? (192000 + audioSources * 128000) : 0);
		return checked((long)Math.Ceiling((double)(quality.BitrateFor(fps) + audioBits) / 8.0 * (double)seconds * 1.01));
	}


    private (long Bytes, int Screens, int Fps, RecordingQuality Quality) ReplayEstimate(int seconds)
    {
        var sources = 1 + (_context.CaptureMicrophone ? 1 : 0) + (_context.DiscordConnected ? 1 : 0);
        var quality = _quickQuality.SelectedItem is RecordingQuality selected ? selected : _context.Quality;
        var fps = Math.Min(_quickFps.SelectedItem is int rate ? rate : _context.FrameRate, quality.MaximumFrameRate());
        var chosen = ScreenTargets(_quickTarget.SelectedItem).Length;
        var screens = _gameFocus.Checked ? 1 : Math.Max(1, chosen > 0 ? chosen : _context.SelectedDisplays.Count);
        return (EstimatedReplayBytes(quality, fps, seconds, sources) * screens, screens, fps, quality);
    }

	private void UpdateSaveEstimate()
	{
		if (_updatingDisplayEstimate || _duration.SelectedIndex < 0)
		{
			return;
		}
        var (bytes, screens, fps, quality) = ReplayEstimate(_context.ReplaySeconds);
		if (_save is RoundedButton saveTile)
		{
			saveTile.ActionShortcut = _context.Shortcut.Name;
			saveTile.ActionDetail = "Last " + (Array.Find(Durations, ((string Name, int Seconds) item) => item.Seconds == _context.ReplaySeconds).Name ?? ReplayDuration.Label(_context.ReplaySeconds));
		}
		var durationLabel = Array.Find(Durations, ((string Name, int Seconds) item) => item.Seconds == _context.ReplaySeconds).Name ?? ReplayDuration.Label(_context.ReplaySeconds);
		var targetLabel = _gameFocus.Checked ? "Game Only" : screens > 1 ? $"{screens} displays" : "1 display";
		var mb = (double)bytes / 1000000.0;
		var sizeText = mb >= 1000 ? $"{mb / 1000.0:F2} GB" : $"{mb:F0} MB";
		_saveEstimate.Text = $"Est. ~{sizeText}  ·  {targetLabel}  ·  {quality.Label()}  ·  {fps} FPS  ·  {durationLabel}";
		_saveEstimate.AccessibleName = $"Estimated total replay size for {targetLabel}, {sizeText} at {fps} FPS, {quality.Label()}, {durationLabel}";
		_syncPopout?.Invoke();
	}


	private async Task ReloadAfterMotionAsync()
	{
		try
		{
			while (!IsDisposed && !_disposingResources && _transition.CoversNativeVideo)
			{
				await _transition.Completion;
			}
			if (!IsDisposed && !_disposingResources)
			{
				ReloadSettings();
			}
		}
		catch (Exception error)
		{
			if (!IsDisposed && !_disposingResources)
			{
				_context.ReportUiError("settings_refresh_failed", error);
			}
		}
		finally
		{
			_reloadSettingsPending = false;
		}
	}


	private bool? ConfirmCaptureChange()
	{
		var decision = _context.ConfirmReplayHistoryReset();
        if (decision.HasValue) return decision;
		_gameFocus.Checked = _context.GameFocus;
		_loadedQuality = null;
		_loadedFrameRate = null;
		ReloadSettings();
		return null;
	}


	internal void ReloadSettings()
	{
		if (_transition.CoversNativeVideo)
		{
			if (!_reloadSettingsPending)
			{
				_reloadSettingsPending = true;
				ReloadAfterMotionAsync();
			}
		}
		else
		{
			if (IsDisposed)
			{
				return;
			}
			try
			{
				IReadOnlyList<Display> displays = _context.AvailableDisplays();
				_syncScreens = true;
				try
				{
					IReadOnlyList<Display> selected = _context.SelectedDisplays;
					ReloadScreenChoices(_display, displays, selected);
					ReloadScreenChoices(_quickTarget, displays, selected);
				}
				finally
				{
					_syncScreens = false;
				}
				ReloadDuration();
				object settingsQuality = ((_loadedQuality == _context.Quality) ? _quality.SelectedItem : null);
				object quickQuality = ((_loadedQuality == _context.Quality) ? _quickQuality.SelectedItem : null);
				int? settingsFps = ((_loadedFrameRate == _context.FrameRate) ? (_fps.SelectedItem as int?) : ((int?)null));
				int? quickFps = ((_loadedFrameRate == _context.FrameRate) ? (_quickFps.SelectedItem as int?) : ((int?)null));
				UpdateQualityChoices(_quality, ScreenTargets(_display.SelectedItem), settingsQuality as RecordingQuality? ?? _context.Quality);
				UpdateQualityChoices(_quickQuality, ScreenTargets(_quickTarget.SelectedItem), quickQuality as RecordingQuality? ?? _context.Quality);
				UpdateFpsChoices(_quality, _fps, settingsFps ?? _context.FrameRate);
				UpdateFpsChoices(_quickQuality, _quickFps, quickFps ?? _context.FrameRate);
				_qualityTiles?.RefreshFromSource();
				_fpsTiles?.RefreshFromSource();
				UpdateLiveProfileSummary();
				_loadedQuality = _context.Quality;
				_loadedFrameRate = _context.FrameRate;
				_microphone.Checked = _context.CaptureMicrophone;
				_gameVolume.Value = (decimal)(_context.AudioMix.Gameplay * 100.0);
				_micVolume.Value = (decimal)(_context.AudioMix.Microphone * 100.0);
				_discordVolume.Value = (decimal)(_context.AudioMix.Discord * 100.0);
				_discordState.Text = _context.DiscordStatus;
				_apply.Enabled = _canConfigure && _display.SelectedItem is Display;
				UpdateSaveEstimate();
				UpdateQuickApply();
			}
			catch (Exception error)
			{
				ReportError("display_enumeration_failed", error);
			}
		}
	}


	internal async Task RefreshClipsAsync()
	{
		int version = ++_refreshVersion;
		_refresh.Enabled = false;
		try
		{
			IReadOnlyList<SavedClip> clips = await Task.Run((Func<IReadOnlyList<SavedClip>>)_library.Read);
			if (!IsDisposed && version == _refreshVersion)
			{
				_allClips = clips;
				FilterGallery();
				_dashboard.UpdateClips(clips);
				RefreshStorageAsync();
				SavedClip selected = _selectedClip;
				if (selected is not null && !ReferenceEquals(selected, _tourSample) && !clips.Any(clip => clip.Path == selected.Path))
				{
					_selectedClip = null;
					ShowPage(settings: false);
				}
				UpdateClipActions();
			}
		}
		catch (Exception error)
		{
			if (!IsDisposed && version == _refreshVersion)
			{
				_context.ReportUiError("clip_library_load_failed", error);
				_libraryStatus.Text = "Could not load clips";
			}
		}
		finally
		{
			if (!IsDisposed && version == _refreshVersion)
			{
				_refresh.Enabled = !_deletingClips;
			}
		}
	}


	internal async Task ReloadClipsDirectoryAsync()
	{
		_refreshVersion++;
		_previewVersion++;
		CancelAnalysis();
		_preview.Release();
		_library = new ClipLibrary(_context.ClipsDirectory);
		_latestWindow?.SetDirectory(_context.ClipsDirectory);
		_captureWindow?.SetDirectory(_context.ClipsDirectory);
		_selectedClip = null;
		_allClips = Array.Empty<SavedClip>();
		_gallery.SetClips(_allClips);
		_dashboard.UpdateClips(_allClips);
		_clipsFolderPath.Text = _context.ClipsDirectory;
		_lastStorage = null;
		_storageReadAt = DateTime.MinValue;
		UpdateClipActions();
		await RefreshClipsAsync();
		await _storageJob;
		if (_storageReadAt == DateTime.MinValue)
		{
			await RefreshStorageAsync();
		}
	}


	private void FilterGallery(bool animateGameView = false, bool? groupByDate = null, bool? listMode = null)
	{
		SyncGameFilter();
		string query = _search.Text.Trim();
		IEnumerable<SavedClip> clips = _allClips.Where((SavedClip clip) => query.Length == 0 || clip.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || clip.Game.Contains(query, StringComparison.OrdinalIgnoreCase) || clip.SavedAt.ToString("dd MMM yyyy HH:mm").Contains(query, StringComparison.OrdinalIgnoreCase));
		GameChoice game = _gameFilter.SelectedItem as GameChoice;
		if ((object)game != null && game.GamesOnly) { clips = clips.Where((SavedClip c) => c.Game.Length > 0 && !IsLikelyApplication(c)); } else if ((object)game != null && game.ApplicationsOnly) { clips = clips.Where((SavedClip c) => IsLikelyApplication(c)); } else if ((object)game != null && game.Untagged)
		{
			clips = clips.Where((SavedClip c) => c.Game.Length == 0);
		}
		else
		{
			string tag = game?.Tag;
			if (tag != null)
			{
				clips = clips.Where(c => string.Equals(c.Game, tag, StringComparison.OrdinalIgnoreCase));
			}
		}
		if (_sort.SelectedIndex == 1)
		{
			clips = clips.Reverse();
		}
		else if (_sort.SelectedIndex == 2)
		{
			clips = (_gallery.GroupByDate ? (from clip in clips
				orderby clip.SavedAt.Date descending, clip.IsEdited descending, clip.SavedAt descending
				select clip) : (from clip in clips
				orderby clip.IsEdited descending, clip.SavedAt descending
				select clip));
		}
		int selectedIndex = _sort.SelectedIndex;
		if ((uint)(selectedIndex - 3) <= 1u)
		{
			if (_gallery.GroupByDate)
			{
				clips = ((_sort.SelectedIndex == 3) ? (from c in clips
					orderby c.SavedAt.Date descending, c.Bytes descending, c.SavedAt descending
					select c) : (from c in clips
					orderby c.SavedAt.Date descending, c.Bytes, c.SavedAt descending
					select c));
			}
			else
			{
				clips = ((_sort.SelectedIndex == 3) ? (from c in clips
					orderby c.Bytes descending, c.SavedAt descending
					select c) : (from c in clips
					orderby c.Bytes, c.SavedAt descending
					select c));
			}
		}
		ComboBox sort = _sort;
		selectedIndex = _sort.SelectedIndex;
		bool flag = (uint)(selectedIndex - 3) <= 1u;
		sort.AccessibleDescription = ((flag && _gallery.GroupByDate) ? "Sorts size within each date. Choose continuous grid for the whole library." : "Sort saved clips");
        if (_sortLibraryByGame)
            clips = clips.OrderBy(c => string.IsNullOrWhiteSpace(c.Game))
                .ThenBy(c => c.Game, StringComparer.CurrentCultureIgnoreCase);
		SavedClip[] filtered = _tourSample is { } sample ? [sample] : clips.ToArray();
		_gallery.SetClips(filtered, animateGameView || _gallery.GroupByGame != _sortLibraryByGame || listMode is not null
            ? groupByDate ?? (_context.Appearance.GroupClipsByDate && !_sortLibraryByGame && !_listLibraryView) : null, _sortLibraryByGame, listMode);
		UpdateLibrarySelection();
	}


	internal void OpenClip(SavedClip clip, Rectangle? origin = null)
	{
		if (!EditorBusy)
		{
			var editor = EnsureEditor();
			TimeSpan hoverPosition = _hoverPreview.PositionFor(clip);
			Bitmap hoverFrame = _hoverPreview.CopyFrameFor(clip);
			if (!ReferenceEquals(clip, _tourSample)) MarkClipOpened(clip);
			if (_activePage != _editorPage)
			{
				_inspectorExpanded = false;
				SettleInspector();
				_clipReturnPage = ((_activePage == _dashboard) ? _dashboard : _libraryPage);
				ref Control? clipSource = ref _clipSource;
				Control? control;
				if (origin.HasValue)
				{
					control = ((_clipReturnPage == _dashboard) ? _dashboard.OpeningSource : _gallery);
				}
				else
				{
					control = null;
				}
				clipSource = control;
				_clipOriginClip = clip;
			}
			_gallery.SelectPath(clip.Path, open: false, ensureVisible: false);
			int expectedAudio = 3;
			try
			{
				expectedAudio = ClipAudioLayout.Read(TourPreviewPath(clip))?.Tracks.Count ?? (ReferenceEquals(clip, _tourSample) ? 0 : 3);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
			editor.Timeline.ReserveAudioRows(expectedAudio, exact: ReferenceEquals(clip, _tourSample));
			ExitVideoFullscreen();
			_selectedClip = clip;
			editor.SettleSection((int)ClipToolSection.Video);
			PreviewLoad = OpenClipAsync(origin, hoverPosition, hoverFrame);
		}
	}


	private async Task OpenClipAsync(Rectangle? origin, TimeSpan hoverPosition, Bitmap? hoverFrame)
	{
		object obj = hoverFrame;
		if (obj == null)
		{
			SavedClip selected = _selectedClip;
			if ((object)selected == null)
			{
				obj = null;
			}
			else
			{
				obj = ((_clipReturnPage == _dashboard) ? _dashboard.CopyPoster(selected) : _gallery.CopyPoster(selected));
			}
		}
		using Bitmap poster = (Bitmap)obj;
        UpdateClipActions();
		int transition = await Navigate(_editorPage, animate: true, loading: true, origin);
		if (transition >= 0 && !IsDisposed)
		{
			UpdateNavigation();
			UpdateClipActions();
			await PreviewSelectedAsync(autoPlay: !ReferenceEquals(_selectedClip, _tourSample), transition, poster, hoverPosition);
		}
	}


	private void MoveClip(int direction)
	{
		if (!EditorBusy && (object)_selectedClip != null)
		{
			int index = _allClips.ToList().FindIndex((SavedClip clip) => clip.Path == _selectedClip.Path) + direction;
			if (index >= 0 && index < _allClips.Count)
			{
				OpenClip(_allClips[index]);
			}
		}
	}


	private void UpdateClipActions()
	{
		bool enabled = (object)_selectedClip != null && !EditorBusy;
		Button compress = _compress;
		Button rename = _rename;
		bool flag = (_delete.Enabled = enabled);
		bool enabled2 = (rename.Enabled = flag);
		compress.Enabled = enabled2;
		_quickShare.Enabled = _compressHeader.Enabled = _saveEditedHeader.Enabled = enabled && _compressionDialog == null;
        if (_activePage == _editorPage && EditorBusy)
            _pageSubtitle.Text = "Preparing edited clip…";
        else if (_activePage == _editorPage && _pageSubtitle.Text == "Preparing edited clip…")
            _pageSubtitle.Text = EditorGameCaption();
		int index = (((object)_selectedClip == null) ? (-1) : _allClips.ToList().FindIndex((SavedClip clip) => clip.Path == _selectedClip.Path));
		_previous.Enabled = enabled && index > 0;
		_next.Enabled = enabled && index >= 0 && index < _allClips.Count - 1;
		_clipPosition.Text = ((index < 0) ? "No clip" : $"{index + 1} of {_allClips.Count}");
        _clipPosition.Width = Math.Max(64 * DeviceDpi / 96, TextRenderer.MeasureText(_clipPosition.Text, UiFonts.Present(_clipPosition.Font)).Width + 12);
		_clipPosition.AccessibleName = ((index < 0) ? "No clip selected" : $"Clip {index + 1} of {_allClips.Count}");
		_gallery.Enabled = !EditorBusy && !_deletingClips;
		_changeClipsFolder.Enabled = _canConfigure && CanChangeClipsDirectory;
		RoundedButton back = _back;
		RoundedButton helpNav = _helpNav;
		RoundedButton settingsNav = _settingsNav;
		RoundedButton customisationNav = _customisationNav;
		RoundedButton arrangeHome = _arrangeHome;
		RoundedButton capturePopoutButton = _capturePopoutButton;
		RoundedButton homeNav = _homeNav;
		RoundedButton clipsNav = _clipsNav;
		bool flag4 = (_inspectorToggle.Enabled = !EditorBusy && !_deletingClips);
		bool flag6 = (clipsNav.Enabled = flag4);
		bool flag8 = (homeNav.Enabled = flag6);
		bool flag10 = (capturePopoutButton.Enabled = flag8);
		bool flag12 = (arrangeHome.Enabled = flag10);
		bool flag14 = (customisationNav.Enabled = flag12);
		flag = (settingsNav.Enabled = flag14);
		enabled2 = (helpNav.Enabled = flag);
		back.Enabled = enabled2;
	}


	internal async Task PreviewSelectedAsync(bool autoPlay = true, int transition = 0, Bitmap? poster = null, TimeSpan initialPosition = default(TimeSpan))
	{
		SavedClip clip = _selectedClip;
		if ((object)clip == null)
		{
			return;
		}
		int version = ++_previewVersion;
		CancelAnalysis();
		_analysis = new CancellationTokenSource();
		CancellationToken token = _analysis.Token;
		try
		{
			_ = 5;
			try
			{
				if (!token.IsCancellationRequested && !IsDisposed && _activePage == _editorPage && _pendingPage == _editorPage)
				{
					if (await _transition.WaitForExitAsync(transition))
					{
						goto IL_01a3;
					}
					if (!_transition.CoversNativeVideo)
					{
						transition = 0;
						goto IL_01a3;
					}
				}
				goto end_IL_00c6;
				IL_01a3:
				string source = TourPreviewPath(clip);
				Task task = _preview.OpenAsync(source, autoPlay: false, poster, _transition.Completion, token, initialPosition, deferPresentation: true);
				Task reveal = _transition.RevealAsync(_routeSurface ?? _root, transition, _routeSidebar, NavigationHeaderHeight, null, settleNativeVideo: false, null, _routeClipViewport);
				await task.WaitAsync(TimeSpan.FromSeconds(15L), token);
				await reveal;
				if (IsDisposed || token.IsCancellationRequested || version != _previewVersion)
				{
					return;
				}
				_pageSubtitle.Text = EditorGameCaption();
				_clipDetails.Text = clip.Name + " · analyzing audio…";
				EnsureEditor().LoadingWaveform();
				_preview.CompleteOpenPresentation();
				if (autoPlay)
				{
					_preview.Play();
				}
				Task<ClipWaveforms> analysis = Task.Run(() => ClipMediaAnalysis.Waveforms(source, token), token);
				Task audio = ReadyAudio();
				_analysisJobs.RemoveAll((Task task2) => task2.IsCompleted);
				_analysisJobs.Add(analysis);
				_analysisJobs.Add(audio);
				await _transition.RevealAsync(_routeSurface ?? _root, transition, _routeSidebar, NavigationHeaderHeight, null, settleNativeVideo: false, null, _routeClipViewport);
				try
				{
					ClipWaveforms data = await analysis;
					await audio;
					if (IsDisposed || token.IsCancellationRequested || version != _previewVersion)
					{
						goto end_IL_04d3;
					}
					EnsureEditor().SetWaveforms(data);
					_clipDetails.Text = $"{data.Metadata.Width} × {data.Metadata.Height} · {data.Metadata.FrameRate:F1} FPS\r\n{data.Metadata.Duration:m\\:ss} · {(double)clip.Bytes / 1000000.0:F1} MB";
					goto end_IL_00a3;
					end_IL_04d3:;
				}
				catch (OperationCanceledException)
				{
					goto end_IL_00a3;
				}
				catch (Exception error)
				{
					if (!IsDisposed && !token.IsCancellationRequested && version == _previewVersion)
					{
						_context.ReportUiError("clip_waveform_failed", error);
						EnsureEditor().Timeline.Message("Waveform unavailable. Video playback is still available.");
						_clipDetails.Text = clip.Name + " · waveform unavailable";
					}
					goto end_IL_00a3;
				}
				end_IL_00c6:;
			}
			catch (OperationCanceledException)
			{
				goto end_IL_00a3;
			}
			catch (Exception error2)
			{
				if (!IsDisposed && !token.IsCancellationRequested && version == _previewVersion)
				{
					_preview.Release();
					ReportError("clip_preview_failed", error2);
				}
				goto end_IL_00a3;
			}
			end_IL_00a3:;
		}
		finally
		{
			if (!IsDisposed && !token.IsCancellationRequested && version == _previewVersion)
			{
				await _transition.RevealAsync(_routeSurface ?? _root, transition, _routeSidebar, NavigationHeaderHeight, null, settleNativeVideo: false, null, _routeClipViewport);
			}
		}
		async Task ReadyAudio()
		{
			await _preview.ConfigureAudioAsync(token);
			if (!IsDisposed && !token.IsCancellationRequested && version == _previewVersion)
			{
				EnsureEditor().AudioReady();
				_preview.CompleteOpenPresentation();
			}
		}
	}


	private void CancelAnalysis()
	{
		_analysis?.Cancel();
		_analysis?.Dispose();
		_analysis = null;
	}


	internal async Task CompressSelectedAsync(bool quick = false)
	{
		SavedClip clip = _selectedClip;
		if ((object)clip == null || _compressionDialog != null || EditorBusy)
		{
			return;
		}
		var editor = EnsureEditor();
		string? temporarySource = null;
		try
		{
			if (editor.HasChanges)
			{
				temporarySource = await editor.PrepareCompressionInputAsync();
                if (!IsDisposed && editor.LastExportError is { } exportError)
                    ShowEditedSaveError(quick ? "Could not prepare the clip for Discord" : "Could not prepare the clip for compression", exportError);
				if (temporarySource is null || IsDisposed) return;
				var file = new FileInfo(temporarySource);
				clip = new SavedClip(temporarySource, file.Name, file.LastWriteTime, file.Length, clip.Game, clip.Executable);
			}
			editor.SettleSection();
			await _transition.Completion;
			if (temporarySource is null) _library.ValidatePath(clip.Path);
			_preview.Pause();
			var dialog = new CompressionDialog(_context, clip, quick ? editor.ShareOptions with
			{
				Native = false,
                LimitMb = 20,
				Discord = true
			} : null, automatic: quick, temporarySource: temporarySource is not null)
			{
				CopyWhenReady = quick
			};
			try
			{
				_compressionDialog = dialog;
				dialog.ShowDialog(this);
				if (!quick) editor.UpdateShareOptions(dialog.Options);
				if (!IsDisposed) await RefreshClipsAsync();
			}
			finally { dialog.Dispose(); }
		}
		catch (Exception error)
		{
			if (!IsDisposed) ReportError("clip_compression_dialog_failed", error);
		}
		finally
		{
			_compressionDialog = null;
			if (temporarySource is not null)
			{
				try { _context.DeleteCompressionInput(temporarySource); }
				catch (Exception error) { _context.ReportUiError("compression_input_cleanup_failed", error); }
			}
			try
			{
				if (!IsDisposed && _activePage == _editorPage)
				{
					SavedClip selected = _selectedClip;
					if ((object)selected != null)
					{
						if (!string.Equals(_preview.LoadedPath, selected.Path, StringComparison.OrdinalIgnoreCase))
						{
							Task task = (PreviewLoad = PreviewSelectedAsync(autoPlay: false));
							await task;
						}
						editor.SettleSection();
						UpdateClipActions();
						_editorPage.PerformLayout();
						_editorPage.Invalidate(invalidateChildren: true);
						_editorPage.Update();
					}
				}
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is ExternalException) ? true : false)
			{
				_context.ReportUiError("clip_compression_recovery_failed", ex);
			}
		}
	}


	internal async Task CancelCompressionAsync()
	{
		if (_reelDialog != null)
		{
			await _reelDialog.CancelAndWaitAsync();
		}
		CancelAnalysis();
		if (_editor is not null) await _editor.CancelAndWaitAsync();
		if (_compressionDialog != null)
		{
			await _compressionDialog.CancelAndWaitAsync();
		}
		await _gallery.CancelAndWaitAsync();
		_statsWindow?.Close();
		_metricsTimer.Stop();
		await _dashboard.CancelAndWaitAsync();
		await _storageJob;
		try
		{
			await Task.WhenAll(_analysisJobs);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception error)
		{
			_context.ReportUiError("analysis_shutdown_failed", error);
		}
	}


	private void ShowPage(bool settings)
	{
		Navigate(settings ? _settingsPage : _libraryPage);
	}


	private void UpdateNavigation(bool highlight = true)
	{
		bool editing = _activePage == _editorPage;
		bool storage = _activePage == _storagePage;
		bool home = _activePage == _dashboard;
		_arrangeHome.Visible = home;
		_capturePopoutButton.Visible = home || _activePage == _libraryPage;
		_recordingPill.Visible = false;
		_pageSubtitle.Visible = false;
		_pageSubtitle.Text = (editing ? EditorGameCaption() : "");
		_pageTitle.Font = UiScale.Font(24f, FontStyle.Bold, minPt: 17f);
		_pageTitle.Margin = Padding.Empty;
		_back.Visible = editing | storage;
		_back.Text = ((editing && _clipReturnPage != _dashboard) ? "Clips" : "Home");
		_back.AccessibleName = ((editing && _clipReturnPage != _dashboard) ? "Back to Clips library" : "Back to Home");
		_inspectorToggle.Visible = editing;
		_clipNavigation.Visible = editing;
        if (editing) EnsureEditor().CompactVideoDetails.Visible = true;
        else if (_editor is not null) _editor.CompactVideoDetails.Visible = false;
		_quickShare.Visible = _compressHeader.Visible = _saveEditedHeader.Visible = editing;
		_quickShare.Enabled = _compressHeader.Enabled = _saveEditedHeader.Enabled = editing && !EditorBusy && _compressionDialog == null;
		UpdateSaveEditedGlow();
        _pageTitle.Text = NavigationTitle(_activePage);
		bool capture = (home || _activePage == _libraryPage && _tourSample is null) && _captureWindow == null;
		_captureBar.Visible = capture;
		if (highlight)
		{
			HighlightNavigation(_activePage);
		}
		UpdateResponsiveEditorHeader();
	}


	private async void RenameSelected(SavedClip? target = null)
	{
		SavedClip clip = target ?? _selectedClip;
		if ((object)clip == null || EditorBusy)
		{
			return;
		}
		using RenameClipDialog dialog = new RenameClipDialog(Path.GetFileNameWithoutExtension(clip.Name));
		if (dialog.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			using (_latestWindow?.PauseFiles(new[] { clip.Path }))
			{
				using (_captureWindow?.PauseFiles(new[] { clip.Path }))
				{
					CancelAnalysis();
					_preview.Release();
					string path = _library.Rename(clip.Path, dialog.ClipName);
					FileInfo file = new FileInfo(path);
					_selectedClip = new SavedClip(path, file.Name, file.LastWriteTime, file.Length);
					await RefreshClipsAsync();
					if (_editorPage.Visible)
					{
						PreviewLoad = PreviewSelectedAsync(autoPlay: false);
					}
				}
			}
		}
		catch (Exception error)
		{
			ReportError("clip_rename_failed", error);
		}
	}


	private async void DeleteSelected(SavedClip? target = null)
	{
		SavedClip clip = target ?? _selectedClip;
		if ((object)clip == null || EditorBusy)
		{
			return;
		}
		try
		{
			using (_latestWindow?.PauseFiles(new[] { clip.Path }))
			{
				using (_captureWindow?.PauseFiles(new[] { clip.Path }))
				{
					CancelAnalysis();
					_preview.Release();
					_library.Recycle(clip.Path);
					_selectedClip = null;
					ShowPage(settings: false);
					await RefreshClipsAsync();
				}
			}
		}
		catch (OperationCanceledException)
		{
			if (_editorPage.Visible)
			{
				PreviewLoad = PreviewSelectedAsync(autoPlay: false);
			}
		}
		catch (Exception error)
		{
			ReportError("clip_delete_failed", error);
		}
	}


	private void ReportError(string name, Exception error)
	{
		_context.ReportUiError(name, error);
		MessageBox.Show(this, error.Message, "Bread Clip", MessageBoxButtons.OK, MessageBoxIcon.Hand);
	}


	internal void CloseForExit()
	{
		_allowClose = true;
		Close();
		Dispose();
	}


	[DllImport("kernel32.dll")]
	private static extern bool SetProcessWorkingSetSize(nint hProcess, nint dwMinimumWorkingSetSize, nint dwMaximumWorkingSetSize);

	private int _trayTrimGeneration;

	private bool _launchWarmed;
	private bool _editorPrewarmScheduled;

	internal Task WarmBeforeSplashRevealAsync()
	{
		if (_launchWarmed || IsDisposed || _disposingResources) return Task.CompletedTask;
		_launchWarmed = true;
		Warm(_dashboard);
		_transition.WarmUp();
		return Task.CompletedTask;
	}

	internal async void ScheduleEditorPrewarm()
	{
		if (_editorPrewarmScheduled || _editor is not null || IsDisposed || _disposingResources) return;
		_editorPrewarmScheduled = true;
		try
		{
			await Task.Delay(350);
			if (IsDisposed || _disposingResources || !Visible || WindowState == FormWindowState.Minimized || _context.GamingUiPaused || _editor is not null) return;
			_preview.WarmLayout();
			await Task.Yield();
			if (IsDisposed || _disposingResources || !Visible || WindowState == FormWindowState.Minimized || _context.GamingUiPaused || _editor is not null) return;
			EnsureEditor();
			await Task.Yield();
			if (!IsDisposed && !_disposingResources && _editorPage is { IsDisposed: false }) Warm(_editorPage);
		}
		catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException) { }
	}

	protected override void OnShown(EventArgs args)
	{
		FitDisplayWorkArea();
		base.OnShown(args);
		// Let the initial painted frame present cleanly before creating child handles if not already warmed by splash.
		if (!_launchWarmed)
		{
			BeginInvoke(() =>
			{
				if (IsDisposed || _disposingResources) return;
				Warm(_dashboard);
				_transition.WarmUp();
			});
		}
	}

	private static void Warm(Control control)
	{
		_ = control.Handle;
		foreach (Control child in control.Controls)
		{
			Warm(child);
		}
	}


	protected override void OnHandleCreated(EventArgs args)
	{
		base.OnHandleCreated(args);
		MainWindowIdentity.Register(Handle);
		WindowTheme.DarkTitleBar(this);
	}


	protected override void OnHandleDestroyed(EventArgs e)
	{
		MainWindowIdentity.Unregister(Handle);
		base.OnHandleDestroyed(e);
	}


    private void FitDisplayWorkArea()
    {
        var area = Screen.FromControl(this).WorkingArea;
        WindowDpiLayout.Fit(this, area, MinimumWindowSize);
    }
	protected override void OnDpiChanged(DpiChangedEventArgs args)
	{
		base.OnDpiChanged(args);
        // WinForms applies the suggested monitor bounds after raising DpiChanged.
        BeginInvoke(() =>
        {
            if (IsDisposed) return;
            FitDisplayWorkArea();
            LayoutShell();
        });
	}


	protected override void OnVisibleChanged(EventArgs args)
	{
		var trimGen = ++_trayTrimGeneration;
		if (!Visible && !_preview.IsDisposed)
		{
			ExitVideoFullscreen();
			CancelAnalysis();
			_preview.Release();
			_gallery.ReleaseThumbnails();
			_dashboard.SavedClipsGallery.ReleaseThumbnails();
			_dashboard.ReleasePoster();
			_ = TrimTrayWorkingSetAsync(trimGen);
		}
		base.OnVisibleChanged(args);
		UpdateMetricsTimer();
	}

	private async Task TrimTrayWorkingSetAsync(int generation)
	{
		await Task.Delay(1200);
		if (IsDisposed || _disposingResources || Visible || generation != _trayTrimGeneration) return;
		await Task.Run(() =>
		{
			try
			{
				GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
				SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
			}
			catch { }
		});
	}


	private void SyncCaptureBarHeight()
	{
		if (_syncingCaptureBarHeight || IsDisposed || _disposingResources || WindowState == FormWindowState.Minimized) return;
		if (!_captureBar.Visible || _recordingToolbar is not { Visible: true } toolbar) return;
		if (_captureBar.Height == toolbar.Height) return;
		_syncingCaptureBarHeight = true;
		try
		{
			_contentLayout.PerformLayout();
			PositionWidgetEditButton();
		}
		finally { _syncingCaptureBarHeight = false; }
	}

	protected override void OnResize(EventArgs args)
	{
		if (WindowState == FormWindowState.Minimized && !_preview.IsDisposed)
		{
			_hoverPreview?.Stop();
			ExitVideoFullscreen();
			CancelAnalysis();
			_preview.Release();
		}
		base.OnResize(args);
		if (WindowState != FormWindowState.Minimized) SyncCaptureBarHeight();
		UpdateMetricsTimer();
	}


	private const int WmSetRedraw = 0x000B, WmSysCommand = 0x0112, WmNcLButtonDblClk = 0x00A3, ScMaximize = 0xF030, ScRestore = 0xF120;
	private const uint RdwInvalidate = 0x0001, RdwErase = 0x0004, RdwUpdateNow = 0x0100, RdwAllChildren = 0x0080, RdwFrame = 0x0400;

	[DllImport("user32.dll")]
	private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool RedrawWindow(nint hWnd, nint lprcUpdate, nint hrgnUpdate, uint flags);

	protected override void WndProc(ref Message message)
	{
		if (message.Msg == 32842)
		{
			_context.ShowWindow();
			return;
		}
		if (message.Msg == 127)
		{
			message.Result = _brandIcon.Handle;
			return;
		}
		var sysCmd = message.Msg == WmSysCommand ? (int)message.WParam & 0xFFF0 : 0;
		if (IsHandleCreated && Visible && (sysCmd is ScMaximize or ScRestore || message.Msg == WmNcLButtonDblClk))
		{
			SendMessage(Handle, WmSetRedraw, 0, 0);
			SuspendLayout();
			try
			{
				base.WndProc(ref message);
				LayoutShell(defer: false);
				if (WindowState != FormWindowState.Minimized) SyncCaptureBarHeight();
			}
			finally
			{
				ResumeLayout(true);
				if (IsHandleCreated)
				{
					SendMessage(Handle, WmSetRedraw, 1, 0);
					RedrawWindow(Handle, 0, 0, RdwInvalidate | RdwErase | RdwAllChildren | RdwUpdateNow | RdwFrame);
				}
			}
			return;
		}
		base.WndProc(ref message);
	}


	protected override void OnFormClosing(FormClosingEventArgs args)
	{
		if (!_allowClose && args.CloseReason == CloseReason.UserClosing)
		{
			args.Cancel = true;
			Hide();
		}
		SaveWindowPreferences();
		base.OnFormClosing(args);
	}


	protected override void Dispose(bool disposing)
	{
        if (disposing)
        {
            DisposeTour();
            _saveEditedFeedback.Dispose();
            foreach (var icon in _gameFilterIcons.Values) icon?.Dispose();
            _gameFilterIcons.Clear();
        }
		if (disposing)
		{
			_disposingResources = true;
			_captureWindow?.Close();
			_captureDropdown?.Dispose();
			SystemEvents.UserPreferenceChanged -= WindowsAppearanceChanged;
			_context.AppearanceChanged -= AppearanceChanged;
			_latestWindow?.Close();
			_hoverPreview.Dispose();
			_statsWindow?.Close();
			ExitVideoFullscreen();
			CancelAnalysis();
			_metricsTimer.Dispose();

			_transition.Cancel("Dispose");
		}
		base.Dispose(disposing);
		if (disposing)
		{
			_headingFont.Dispose();
			_dashboardHeadingFont.Dispose();
			_landingHeadingFont.Dispose();
			_primaryButtonFont.Dispose();
			_bodyFont.Dispose();
			_brandIcon.Dispose();
		}
	}
}

internal sealed class RenameClipDialog : Form
{
	private readonly TextBox _name = new TextBox
	{
		Dock = DockStyle.Fill,
		AccessibleName = "Clip name"
	};

	internal string ClipName => _name.Text;

	internal RenameClipDialog(string name)
	{
		Text = "Rename clip";
		ClientSize = new Size(480, 135);
		AutoScaleMode = AutoScaleMode.Dpi;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = (MaximizeBox = false);
		ShowInTaskbar = false;
		GlassLayout layout = new GlassLayout
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(12),
			RowCount = 3,
			ColumnCount = 1
		};
		layout.Controls.Add(new GlassLabel
		{
			Text = "Clip name (.mp4 is kept automatically)",
			AutoSize = true
		}, 0, 0);
		_name.Text = name;
		layout.Controls.Add(_name, 0, 1);
		GlassFlow buttons = new GlassFlow
		{
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Fill,
			FlowDirection = FlowDirection.RightToLeft
		};
		RoundedButton ok = new RoundedButton("Rename", emphasized: true)
		{
			DialogResult = DialogResult.OK
		};
		RoundedButton cancel = new RoundedButton("Cancel")
		{
			DialogResult = DialogResult.Cancel
		};
		buttons.Controls.AddRange(cancel, ok);
		layout.Controls.Add(buttons, 0, 2);
		AcceptButton = ok;
		CancelButton = cancel;
		Controls.Add(layout);
		WindowTheme.Apply(this);
		Shown += (object? _, EventArgs _) =>
		{
			_name.Focus();
			_name.SelectAll();
		};
	}

	protected override void OnHandleCreated(EventArgs args)
	{
		base.OnHandleCreated(args);
		WindowTheme.DarkTitleBar(this);
	}
}
