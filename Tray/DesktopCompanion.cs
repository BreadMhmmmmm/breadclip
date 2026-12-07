using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc;

namespace InstantReplay.Tray;

internal sealed class DesktopCompanion : Form
{
    private const int CellWidth = 192, CellHeight = 208;
    private static readonly (int Row, int Length)[] FrameRows =
        [(0, 6), (1, 8), (2, 8), (3, 4), (4, 5), (5, 8), (6, 6), (7, 6), (8, 6), (9, 8), (10, 8),
         (11, 8), (12, 8), (13, 6), (14, 8), (15, 6), (16, 6), (17, 8), (18, 8), (19, 6)];
    private static readonly (int Row, int[] Frames)[] HoverSequences =
    [
        (3, [0, 1, 2, 3]), (3, [0, 1, 2, 3, 2, 1]),
        (4, [0, 1, 2, 3, 4]), (4, [0, 1, 2, 3, 4, 3, 2, 1]),
        (7, [0, 1, 2, 3, 4, 5]), (7, [0, 1, 2, 3, 4, 5, 4, 3, 2, 1]),
        (8, [0, 1, 2, 3, 4, 5]), (9, [0, 1, 2, 3, 4, 5, 6, 7]),
        (10, [0, 1, 2, 3, 4, 5, 6, 7]), (11, [0, 1, 2, 3, 4, 5, 6, 7]),
        (12, [0, 1, 2, 3, 4, 5, 6, 7]), (13, [0, 1, 2, 3, 4, 5]),
        (14, [0, 1, 2, 3, 4, 5, 6, 7]), (15, [0, 1, 2, 3, 4, 5]),
        (16, [0, 1, 2, 3, 4, 5]), (17, [0, 1, 2, 3, 4, 5, 6, 7]),
        (18, [0, 1, 2, 3, 4, 5, 6, 7])
    ];
    private static readonly int[] IdleGestures = [3, 4, 7, 8, 9, 11, 12, 13, 15, 16, 18, 19];
    private static readonly int[] TickleRows = [3, 4, 7, 9, 11, 12, 14, 17, 18];

    private readonly struct ThanosParticle(float x, float y, float size, Color color, float delay, float vx, float vy)
    {
        public readonly float X = x, Y = y, Size = size, Delay = delay, Vx = vx, Vy = vy;
        public readonly Color Color = color;
    }

    private readonly struct TickleSparkle(float x, float y, float vx, float vy, float size, bool accent)
    {
        public readonly float X = x, Y = y, Vx = vx, Vy = vy, Size = size;
        public readonly bool Accent = accent;
    }

    private readonly TrayApplicationContext _context;
    private readonly Dictionary<int, Bitmap[]> _frames = [];
    private Bitmap? _thumbsUpBodyFrame;
    private readonly System.Windows.Forms.Timer _animation = new();
    private readonly System.Windows.Forms.Timer _dismiss = new() { Interval = 35 };
    private readonly System.Windows.Forms.Timer _panelShimmerTimer = new() { Interval = 33 };
    private readonly UiMotion _motion = new(), _switchMotion = new(), _durationMotion = new(),
        _tickleMotion = new(), _thumbsUpMotion = new(), _spawnMotion = new(), _dissolveMotion = new(), _saveShimmerMotion = new();
    private readonly Rectangle[] _buttons = new Rectangle[4];
    private readonly List<ThanosParticle> _dissolveParticles = [];
    private readonly List<TickleSparkle> _tickleSparkles = [];
    private DesktopCompanionPreferences _preferences = new();
    private (DesktopCompanionPreferences, bool, bool, bool, bool, bool, int, AppearancePreferences, int, int, int, int)? _lastRefresh;
    private Bitmap? _surface;
    private nint _dc, _bitmap, _previous;
    private Point _position, _dragStart, _dragOrigin;
    private Rectangle _sprite, _panel, _actionGroup, _closeButton;
    private int _row, _frame, _count, _hover = -1, _pressed = -1, _lastDragX, _switchDragStartX;
    private int _durationFrom = -1, _durationTo = -1;
    private int[]? _playback;
    private long _nextBlinkAt, _blinkUntil, _nextIdleGestureAt, _saveArrowHoverAt;
    private bool _recording, _ready, _saveReady, _still, _hidden, _panelAbove, _error, _saving, _thumbsUp, _kickingBall, _dragging, _spritePressed;
    private bool _spriteHovered, _closeHovered, _closePressed, _switchDragging, _switchDragMoved, _tickling, _spawning, _dissolving, _warmedPanel;
    private double _openness, _to, _switchPosition, _switchTo, _saveSheen = -1, _tickleProgress, _thumbsUpProgress, _spawnProgress = 1, _dissolveProgress;
    private double _durationProgress = 1;
    private float _scale = 1;
    private DesktopPetStyle _petStyle = DesktopPetCatalog.Original;

    internal DesktopCompanion(TrayApplicationContext context)
    {
        _context = context;
        _petStyle = DesktopPetCatalog.Resolve(context.CompanionPreferences.Pet, context.Appearance);
        PreloadAllFrames();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Text = "Bread Clip Desktop Companion";
        AccessibleName = Text;
        _animation.Tick += (_, _) => Advance();
        _nextBlinkAt = Environment.TickCount64 + Random.Shared.Next(3200, 6200);
        _nextIdleGestureAt = Environment.TickCount64 + Random.Shared.Next(14000, 24000);
        _dismiss.Tick += (_, _) => { _dismiss.Stop(); SetPill(false); };
        _panelShimmerTimer.Tick += (_, _) =>
        {
            if (_openness >= 0.99 && _to == 1 && !_motion.Running && !_still && !_dissolving && !_hidden && Visible) Present();
            else _panelShimmerTimer.Stop();
        };
    }

    protected override bool ShowWithoutActivation => true;
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style = unchecked((int)0x80000000); // Pure WS_POPUP with zero Win32 border or caption frame.
            parameters.ExStyle |= 0x08080088; // No activate, layered, tool window, topmost.
            return parameters;
        }
    }

    internal void EnsureTopMost()
    {
        if (IsHandleCreated && !IsDisposed && Visible && !_hidden)
            SetWindowPos(Handle, (nint)(-1), 0, 0, 0, 0, 0x0013); // SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21) { message.Result = 3; return; } // MA_NOACTIVATE
        if (message.Msg == 0x02E0 && _dragging) { message.Result = 0; return; } // Defer WM_DPICHANGED until drag completes.
        base.WndProc(ref message);
        if (message.Msg == 0x7E && Visible && !IsDisposed && !_dragging) // WM_DISPLAYCHANGE
            BeginInvoke(() => { if (Visible && !IsDisposed && !_dragging) Place(_position); });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!SetWindowDisplayAffinity(Handle, 0x11))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        StripDwmChrome();
    }

    private void StripDwmChrome()
    {
        if (!IsHandleCreated || IsDisposed) return;
        var noNc = 1; // DWMNCRP_DISABLED — prevent Windows 11 DWM from drawing any border/shadow around the layered form.
        var noRound = 1; // DWMWCP_DONOTROUND
        var noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        var noBackdrop = 1; // DWMSBT_NONE
        _ = DwmSetWindowAttribute(Handle, 2, ref noNc, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 33, ref noRound, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 34, ref noBorder, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 38, ref noBackdrop, sizeof(int));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (Visible && !_dragging) BeginInvoke(() => { if (Visible && !IsDisposed && !_dragging) Place(_position); });
    }

    internal void Refresh(DesktopCompanionPreferences preferences, bool recording, bool ready, bool saveReady, bool gaming, bool hide)
    {
        if (_dissolving) return;
        var still = gaming || !preferences.Animations || !UiMotion.Enabled;
        var next = (preferences, recording, ready, saveReady, still, hide, _context.ReplaySeconds, _context.Appearance,
            WindowTheme.Background.ToArgb(), WindowTheme.Surface.ToArgb(), WindowTheme.Accent.ToArgb(), WindowTheme.Text.ToArgb());
        if (_lastRefresh == next) return;
        var previousReplaySeconds = _lastRefresh?.Item7;
        var firstRefresh = _lastRefresh is null;
        var recordingChanged = _recording != recording;
        var moved = _lastRefresh is null || preferences.Size != _preferences.Size || preferences.X != _preferences.X || preferences.Y != _preferences.Y;
        var stopped = _recording && !recording;
        var started = !_recording && recording;
        _lastRefresh = next;
        _preferences = preferences;
        _recording = recording;
        _ready = ready;
        _saveReady = saveReady;
        _still = still;
        _hidden = hide;
        var nextPet = DesktopPetCatalog.Resolve(preferences.Pet, _context.Appearance);
        if (nextPet != _petStyle)
        {
            _petStyle = nextPet;
            ReleaseAllFrames();
            if (!hide) PreloadAllFrames();
            StripDwmChrome();
        }
        if (moved && !_dragging) _position = SavedPosition();
        if (hide)
        {
            _animation.Stop(); _dismiss.Stop(); _panelShimmerTimer.Stop();
            _motion.Stop(); _switchMotion.Stop(); _durationMotion.Stop(); _tickleMotion.Stop(); _thumbsUpMotion.Stop(); _spawnMotion.Stop(); _saveShimmerMotion.Stop();
            _openness = _to = 0;
            _switchPosition = _switchTo = recording ? 1 : 0;
            _durationFrom = _durationTo = -1;
            _durationProgress = 1;
            _saveSheen = -1;
            _saveArrowHoverAt = 0;
            _tickling = _thumbsUp = _kickingBall = _spawning = _saving = _error = false;
            _tickleProgress = _thumbsUpProgress = 0;
            _spawnProgress = 1;
            _tickleSparkles.Clear();
            _row = _frame = _count = 0;
            _playback = null;
            ReleaseAnimationFrames();
            Capture = _dragging = _spritePressed = _closePressed = _switchDragging = _switchDragMoved = false;
            _spriteHovered = _closeHovered = false;
            _hover = _pressed = -1;
            Hide();
            return;
        }
        if (_still)
        {
            _motion.Stop();
            _switchMotion.Stop();
            _durationMotion.Stop();
            _tickleMotion.Stop();
            _thumbsUpMotion.Stop();
            _spawnMotion.Stop();
            _saveShimmerMotion.Stop();
            _panelShimmerTimer.Stop();
            _durationFrom = _durationTo = -1;
            _durationProgress = 1;
            _saveSheen = -1;
            _saveArrowHoverAt = 0;
            _tickling = _thumbsUp = _kickingBall = _spawning = false;
            _tickleProgress = _thumbsUpProgress = 0;
            _spawnProgress = 1;
            _tickleSparkles.Clear();
            _openness = _to;
            _switchPosition = _switchTo = recording ? 1 : 0;
            if (_row != 5) Rest();
        }
        else if (firstRefresh)
        {
            _switchPosition = _switchTo = recording ? 1 : 0;
        }
        else if (recordingChanged && !_switchDragging)
        {
            AnimateSwitch(recording ? 1 : 0);
        }
        if (!Visible)
        {
            _ = Handle;
            Place(_position);
            Show();
            EnsureTopMost();
            WarmHoverPanel();
            if (!_still) StartSpawnAnimation();
        }
        if (moved && !_dragging) Place(_position);
        else Present();
        EnsureTopMost();
        if (!firstRefresh && previousReplaySeconds is int previous && previous != _context.ReplaySeconds)
            AnimateReplayDuration(previous, _context.ReplaySeconds);
        if (stopped && !_error) React(6);
        else if (!firstRefresh && started && DesktopPetCatalog.IsFootballPet(_petStyle.Id)) PlayFootballKickReaction();
        if (_row == 0 && !_still && !_animation.Enabled) Arm(80);
    }

    internal void React(int row)
    {
        if (_hidden || _dissolving || IsDisposed) return;
        if (_still && row != 5) return;
        PreloadFrames(row);
        _saving = false;
        _thumbsUp = false;
        _kickingBall = false;
        _thumbsUpMotion.Stop();
        _playback = null;
        _error = row == 5;
        _row = row;
        _frame = 0;
        _count = _still ? 1 : _frames[row].Length;
        Present();
        Arm(_still ? 1200 : 105);
    }

    internal void BeginSaving()
    {
        if (_hidden || _dissolving || IsDisposed || _still) return;
        _animation.Stop();
        _saving = true;
        _thumbsUp = false;
        _kickingBall = false;
        _thumbsUpMotion.Stop();
        _error = false;
        _playback = null;
        _row = 0;
        _frame = 0;
        _count = 0;
        Present();
    }

    internal void PlaySavedReaction()
    {
        if (_hidden || _dissolving || IsDisposed || _still) return;
        if (DesktopPetCatalog.IsFootballPet(_petStyle.Id))
        {
            PlayFootballKickReaction();
            return;
        }
        if (string.Equals(_petStyle.Id, "Toaster", StringComparison.OrdinalIgnoreCase))
        {
            React(17);
            return;
        }
        PreloadFrames(0);
        EnsureThumbsUpBodyFrame();
        _animation.Stop();
        _tickleMotion.Stop();
        _tickling = false;
        _tickleSparkles.Clear();
        _saving = false;
        _error = false;
        _playback = null;
        _row = _frame = 0;
        _kickingBall = false;
        _thumbsUp = true;
        _thumbsUpProgress = 0;
        _thumbsUpMotion.Start(860,
            progress => { _thumbsUpProgress = progress; Present(); },
            () => { _thumbsUp = false; _thumbsUpProgress = 0; Rest(); },
            easing: t => t, interactive: true, highRefresh: true);
    }

    internal void PlayFootballKickReaction()
    {
        if (_hidden || _dissolving || IsDisposed || _still) return;
        PreloadFrames(0, 10);
        _animation.Stop();
        _tickleMotion.Stop();
        _tickling = false;
        _tickleSparkles.Clear();
        _saving = false;
        _error = false;
        _playback = null;
        _row = _frame = 0;
        _thumbsUp = false;
        _kickingBall = true;
        _thumbsUpProgress = 0;
        _thumbsUpMotion.Start(940,
            progress => { _thumbsUpProgress = progress; Present(); },
            () => { _kickingBall = false; _thumbsUpProgress = 0; Rest(); },
            easing: t => t, interactive: true, highRefresh: true);
    }

    private void Advance()
    {
        _animation.Stop();
        if (_hidden || _dissolving || IsDisposed) return;
        if (_saving || _thumbsUp || _kickingBall) return;
        if (_row == 0) { AdvanceIdle(); return; }
        if (_dragging && !_still)
        {
            _frame = (_frame + 1) % _frames[_row].Length;
            Present();
            Arm(90);
            return;
        }
        if (_count == 0) { React(0); return; }
        if (++_frame < _count) { Present(); Arm(105); return; }
        Rest();
    }

    private void Rest()
    {
        var changed = _row != 0 || _frame != 0 || _error || _thumbsUp || _kickingBall;
        _row = _frame = _count = 0;
        _playback = null;
        _saving = false;
        _thumbsUp = false;
        _kickingBall = false;
        _thumbsUpProgress = 0;
        _error = false;
        if (changed) Present();
        _nextIdleGestureAt = Environment.TickCount64 + Random.Shared.Next(14000, 24000);
        if (!_still && !_hidden && !_dissolving) Arm(80);
    }

    private void AdvanceIdle()
    {
        var now = Environment.TickCount64;
        if (!_recording && now >= _nextIdleGestureAt)
        {
            _nextIdleGestureAt = now + Random.Shared.Next(14000, 28000);
            if (Random.Shared.Next(5) == 0) { React(IdleGestures[Random.Shared.Next(IdleGestures.Length)]); return; }
        }
        if (_blinkUntil != 0 && now >= _blinkUntil)
        {
            _blinkUntil = 0;
            _frame = 0;
            Present();
        }
        if (now >= _nextBlinkAt)
        {
            _blinkUntil = now + 120;
            _nextBlinkAt = now + Random.Shared.Next(3200, 6200);
            _frame = 2;
            Present();
            if (!_still && !_hidden) Arm(120);
            return;
        }
        if (_frame != 0) { _frame = 0; Present(); }
        var nextWake = _recording ? _nextBlinkAt : Math.Min(_nextBlinkAt, _nextIdleGestureAt);
        var delay = (int)Math.Clamp(nextWake - now, 1, int.MaxValue);
        if (!_still && !_hidden) Arm(delay);
    }

    private void Arm(int ms) { _animation.Stop(); _animation.Interval = ms; _animation.Start(); }

    private void PreloadAllFrames() =>
        PreloadFrames(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19);

    private void PreloadFrames(params int[] rows)
    {
        var missing = rows.Where(r => !_frames.ContainsKey(r)).Distinct().ToArray();
        if (missing.Length == 0) return;
        try
        {
            if (AppBrand.GetThemePetSprite(_petStyle.Id) is { } customSource)
            {
                foreach (var row in missing)
                {
                    var length = FrameRows.Single(item => item.Row == row).Length;
                    _frames[row] = PetSpritesheetBuilder.BuildRow(customSource, _petStyle, row, length);
                }
                return;
            }
            var sheetRows = missing.Where(r => r <= 10).ToArray();
            var extraRows = missing.Where(r => r > 10).ToArray();
            if (extraRows.Length > 0 && !_frames.ContainsKey(0) && !sheetRows.Contains(0))
                sheetRows = [0, .. sheetRows];
            if (sheetRows.Length > 0)
            {
                var assembly = typeof(DesktopCompanion).Assembly;
                using var stream = assembly.GetManifestResourceStream(
                    assembly.GetManifestResourceNames().Single(name => name.EndsWith(".codex-pet-spritesheet-source.png", StringComparison.Ordinal)))!;
                using var sheet = new Bitmap(stream);
                foreach (var row in sheetRows)
                {
                    var length = FrameRows.Single(item => item.Row == row).Length;
                    var frames = _frames[row] = new Bitmap[length];
                    for (var column = 0; column < length; column++)
                    {
                        var cell = sheet.Clone(new Rectangle(column * CellWidth, row * CellHeight, CellWidth, CellHeight), PixelFormat.Format32bppPArgb);
                        DesktopPetCatalog.RemapSprite(cell, _petStyle);
                        frames[column] = cell;
                    }
                }
            }
            if (extraRows.Length > 0)
            {
                var baseSprite = _frames[0][0];
                foreach (var row in extraRows)
                {
                    var length = FrameRows.Single(item => item.Row == row).Length;
                    _frames[row] = PetSpritesheetBuilder.BuildRow(baseSprite, _petStyle, row, length);
                }
            }
        }
        catch
        {
            foreach (var row in missing)
            {
                if (_frames.TryGetValue(row, out var arr))
                {
                    foreach (var f in arr) f?.Dispose();
                    _frames.Remove(row);
                }
            }
            throw;
        }
    }

    private void EnsureThumbsUpBodyFrame()
    {
        if (_thumbsUpBodyFrame is not null) return;
        PreloadFrames(0);
        var body = new Bitmap(_frames[0][2]);
        if (AppBrand.GetThemePetSprite(_petStyle.Id) is not null)
        {
            _thumbsUpBodyFrame = body;
            return;
        }
        // Clone happy ^ ^ eyes frame (Row 0, Frame 2) and cleanly remove the static drooping right arm
        // so our animated thumbs-up arm connects cleanly to the right crust outline.
        for (var y = 114; y <= 158; y++)
            for (var x = 164; x < CellWidth; x++)
                body.SetPixel(x, y, Color.Transparent);
        // Keep the right crust dark outline continuous behind the shoulder joint.
        var outline = Color.FromArgb(255, _petStyle.Outline);
        var crust = Color.FromArgb(255, _petStyle.Crust);
        for (var y = 118; y <= 150; y++)
        {
            for (var x = 158; x <= 163; x++)
            {
                var px = body.GetPixel(x, y);
                if (px.A < 200 || (x >= 161 && px.R > 210 && px.G > 190))
                    body.SetPixel(x, y, x >= 162 ? outline : crust);
            }
        }
        _thumbsUpBodyFrame = body;
    }

    private void ReleaseAllFrames()
    {
        foreach (var row in _frames.Keys.ToArray())
        {
            foreach (var frame in _frames[row]) frame?.Dispose();
            _frames.Remove(row);
        }
        _thumbsUpBodyFrame?.Dispose();
        _thumbsUpBodyFrame = null;
    }

    private void ReleaseAnimationFrames()
    {
        foreach (var row in _frames.Keys.Where(row => row != 0).ToArray())
        {
            foreach (var frame in _frames[row]) frame?.Dispose();
            _frames.Remove(row);
        }
    }

    private void SetPill(bool show)
    {
        if (_dissolving) return;
        var target = show ? 1d : 0d;
        if (_to == target) return;
        if (!show) { _hover = _pressed = -1; _saveShimmerMotion.Stop(); _saveSheen = -1; _saveArrowHoverAt = 0; _panelShimmerTimer.Interval = 33; }
        _to = target;
        if (_still)
        {
            _motion.Stop();
            _panelShimmerTimer.Stop();
            _openness = target;
            Present();
            return;
        }
        StartMotion();
    }

    private void StartSpawnAnimation()
    {
        if (_still || _dissolving || IsDisposed) return;
        _spawning = true;
        _spawnProgress = 0;
        _spawnMotion.Start(360,
            t => { _spawnProgress = t; Present(); },
            () => { _spawning = false; _spawnProgress = 1; Present(); },
            easing: t => t, interactive: true, highRefresh: true);
    }

    private void StartMotion()
    {
        var from = _openness;
        var opening = _to > from;
        var duration = opening ? 210 : 175;
        _panelShimmerTimer.Stop();
        _motion.Start(duration,
            t =>
            {
                var eased = opening
                    ? 1d - Math.Pow(1d - t, 3)
                    : 1d - Math.Pow(1d - t, 2.5);
                _openness = from + (_to - from) * eased;
                Present();
            },
            () =>
            {
                _openness = _to;
                if (_openness >= 0.99 && _to == 1 && !_still && !_dissolving) _panelShimmerTimer.Start();
                else _panelShimmerTimer.Stop();
                Present();
            },
            easing: t => t, interactive: true, highRefresh: true);
    }

    private void AnimateSwitch(double target)
    {
        if (_switchTo == target && (_switchMotion.Running || Math.Abs(_switchPosition - target) < 0.001)) return;
        _switchTo = target;
        if (_still)
        {
            _switchMotion.Stop();
            _switchPosition = target;
            Present();
            return;
        }
        var from = _switchPosition;
        _switchMotion.Start(180,
            progress =>
            {
                _switchPosition = from + (_switchTo - from) * progress;
                Present();
            },
            () => { _switchPosition = _switchTo; Present(); },
            interactive: true, highRefresh: true);
    }

    private void AnimateReplayDuration(int fromSeconds, int toSeconds)
    {
        _durationMotion.Stop();
        _durationProgress = 1;
        _durationFrom = _durationTo = -1;
        if (_still || _hidden || _to == 0 || fromSeconds == toSeconds) { Present(); return; }
        _durationFrom = fromSeconds;
        _durationTo = toSeconds;
        _durationProgress = 0;
        _durationMotion.Start(MotionTokens.TextGlideMs,
            progress => { _durationProgress = MotionTokens.TextGlideEase(progress); Present(); },
            () => { _durationFrom = _durationTo = -1; _durationProgress = 1; Present(); },
            easing: t => t, interactive: true, highRefresh: true);
    }

    internal void TriggerTickle()
    {
        if (_hidden || _dissolving || IsDisposed) return;
        _tickleSparkles.Clear();
        var topY = _sprite.Top + _sprite.Height * 0.25f;
        var cx = _sprite.Left + _sprite.Width * 0.5f;
        for (var i = 0; i < 6; i++)
        {
            var angle = -Math.PI * 0.85 + Math.PI * 0.70 * (i / 5.0) + (Random.Shared.NextDouble() - 0.5) * 0.25;
            var speed = Px(16) + (float)Random.Shared.NextDouble() * Px(12);
            _tickleSparkles.Add(new TickleSparkle(
                cx + (float)(Random.Shared.NextDouble() - 0.5) * _sprite.Width * 0.45f,
                topY + (float)(Random.Shared.NextDouble() - 0.5) * Px(10),
                (float)Math.Cos(angle) * speed * 0.65f,
                (float)Math.Sin(angle) * speed - Px(8),
                Math.Max(2f, Px(3) + (i % 2) * Px(1)),
                i % 2 == 0));
        }

        if (_still) { Present(); return; }

        var row = TickleRows[Random.Shared.Next(TickleRows.Length)];
        React(row);
        _tickling = true;
        _tickleProgress = 0;
        _tickleMotion.Start(540,
            progress => { _tickleProgress = progress; Present(); },
            () => { _tickling = false; _tickleProgress = 0; _tickleSparkles.Clear(); Present(); },
            easing: t => t, interactive: true, highRefresh: true);
    }

    internal void StartThanosSnap()
    {
        if (_dissolving || IsDisposed) return;
        _dissolving = true;
        _animation.Stop();
        _dismiss.Stop();
        _panelShimmerTimer.Stop();
        _motion.Stop();
        _switchMotion.Stop();
        _durationMotion.Stop();
        _tickleMotion.Stop();
        _thumbsUpMotion.Stop();
        _spawnMotion.Stop();
        _saveShimmerMotion.Stop();
        _openness = _to = 0;
        _saveArrowHoverAt = 0;
        _panelShimmerTimer.Interval = 33;
        _spriteHovered = _closeHovered = _closePressed = _spritePressed = _dragging = _tickling = _thumbsUp = _kickingBall = _spawning = false;
        _spawnProgress = 1;
        _hover = _pressed = -1;
        Capture = false;
        Cursor = Cursors.Default;

        BuildThanosParticles();
        if (_still || _dissolveParticles.Count == 0)
        {
            FinishThanosSnap();
            return;
        }

        _dissolveProgress = 0;
        _dissolveMotion.Start(900,
            progress => { _dissolveProgress = progress; Present(); },
            FinishThanosSnap,
            easing: t => t, interactive: true, highRefresh: true);
    }

    private void FinishThanosSnap()
    {
        _dissolving = false;
        _dissolveProgress = 0;
        _dissolveParticles.Clear();
        if (!IsDisposed)
            _context.SetCompanionPreferences(_preferences with { Enabled = false });
    }

    private void BuildThanosParticles()
    {
        _dissolveParticles.Clear();
        if (_sprite.Width <= 0 || _sprite.Height <= 0) return;
        var row = _frames.ContainsKey(_row) ? _row : 0;
        var frameIdx = Math.Clamp((_thumbsUp || _kickingBall) ? 0 : _playback is null ? _frame : _playback[_frame], 0, _frames[row].Length - 1);
        using var scaled = new Bitmap(_sprite.Width, _sprite.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_frames[row][frameIdx], new Rectangle(0, 0, _sprite.Width, _sprite.Height),
                new Rectangle(0, 0, CellWidth, CellHeight), GraphicsUnit.Pixel);
        }

        var step = Math.Max(2, Px(3));
        var bits = scaled.LockBits(new Rectangle(0, 0, scaled.Width, scaled.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var data = new byte[Math.Abs(bits.Stride) * scaled.Height];
            Marshal.Copy(bits.Scan0, data, 0, data.Length);
            for (var y = 0; y < scaled.Height; y += step)
            {
                var sy = Math.Min(scaled.Height - 1, y + step / 2);
                var rowOff = sy * bits.Stride;
                for (var x = 0; x < scaled.Width; x += step)
                {
                    var sx = Math.Min(scaled.Width - 1, x + step / 2);
                    var idx = rowOff + sx * 4;
                    var a = data[idx + 3];
                    if (a < 28) continue;
                    var color = Color.FromArgb(a, data[idx + 2], data[idx + 1], data[idx]);
                    var nx = x / (float)Math.Max(1, scaled.Width);
                    var ny = y / (float)Math.Max(1, scaled.Height);
                    var wave = (1f - nx) * 0.52f + ny * 0.24f + Random.Shared.NextSingle() * 0.24f;
                    var delay = Math.Clamp(wave * 0.56f, 0f, 0.62f);
                    var vx = (0.45f + Random.Shared.NextSingle() * 0.95f) * Px(36);
                    var vy = -(0.45f + Random.Shared.NextSingle() * 0.85f) * Px(32);
                    _dissolveParticles.Add(new ThanosParticle(_sprite.Left + x, _sprite.Top + y, step, color, delay, vx, vy));
                }
            }
        }
        finally
        {
            scaled.UnlockBits(bits);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dissolving) return;

        if (_switchDragging)
        {
            if (!_switchDragMoved && Math.Abs(e.X - _switchDragStartX) >= 3) _switchDragMoved = true;
            if (_switchDragMoved)
            {
                var (track, knobSize, travel) = SwitchGeometry(_buttons[0]);
                _switchPosition = Math.Clamp((e.X - track.Left - Px(2) - knobSize / 2.0) / travel, 0, 1);
                _switchTo = _switchPosition;
                Present();
            }
            return;
        }

        if (_spritePressed)
        {
            var cursor = Cursor.Position;
            var offset = (Size)cursor - (Size)_dragStart;
            if (!_dragging && Math.Abs(offset.Width) + Math.Abs(offset.Height) < 3) return;
            if (!_dragging)
            {
                // Cancel click-tickle smoothly the moment the user starts dragging.
                _tickling = false;
                _tickleProgress = 0;
                _tickleMotion.Stop();
                _tickleSparkles.Clear();
            }
            _dragging = true;
            _spriteHovered = _closeHovered = false;
            SetPill(false);
            var cursorX = cursor.X;
            var deltaX = cursorX - _lastDragX;
            _lastDragX = cursorX;
            if (!_still && (deltaX != 0 || _row is not (1 or 2))) SetRunDirection(deltaX < 0 ? 2 : 1);
            PlaceAt(_dragOrigin + offset, dragging: true);
            return;
        }

        _dismiss.Stop();
        var overSprite = _sprite.Contains(e.Location) || _closeButton.Contains(e.Location);
        var overClose = overSprite && _closeButton.Contains(e.Location);
        var overPanel = _panel.Contains(e.Location);
        var spriteHoverChanged = overSprite != _spriteHovered || overClose != _closeHovered;
        _spriteHovered = overSprite;
        _closeHovered = overClose;

        if ((overSprite || overPanel) && _to == 0)
        {
            SetPill(true);
            if (_row == 0 && !_tickling && !_thumbsUp && !_kickingBall && !_spawning) PlayHoverReaction();
        }

        var hover = overClose ? -1 : HitButton(e.Location);
        Cursor = overClose || hover >= 0 ? Cursors.Hand : Cursors.Default;
        if (hover != _hover)
        {
            _hover = hover;
            if (hover == 3 && _saveReady && !_still)
            {
                _saveArrowHoverAt = Stopwatch.GetTimestamp();
                _panelShimmerTimer.Interval = 16;
                if (_openness >= 0.99 && !_motion.Running && !_panelShimmerTimer.Enabled) _panelShimmerTimer.Start();
                _saveSheen = 0;
                _saveShimmerMotion.Start(720,
                    p => { _saveSheen = p; Present(); },
                    () => { _saveSheen = -1; Present(); },
                    interactive: true, highRefresh: true);
            }
            else
            {
                if (_saveArrowHoverAt != 0) _saveArrowHoverAt = 0;
                _panelShimmerTimer.Interval = 33;
                if (_saveSheen >= 0)
                {
                    _saveShimmerMotion.Stop();
                    _saveSheen = -1;
                }
            }
            Present();
            return;
        }
        if (spriteHoverChanged) Present();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dissolving) return;
        var changed = _hover != -1 || _spriteHovered || _closeHovered || _saveArrowHoverAt != 0;
        _hover = -1;
        _spriteHovered = _closeHovered = false;
        _saveArrowHoverAt = 0;
        _panelShimmerTimer.Interval = 33;
        Cursor = Cursors.Default;
        if (changed) Present();
        if (!_spritePressed && !_switchDragging) _dismiss.Start();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _dissolving) return;

        if ((_spriteHovered || _sprite.Contains(e.Location)) && _closeButton.Contains(e.Location))
        {
            _closePressed = true;
            Capture = true;
            Present();
            return;
        }

        var hit = HitButton(e.Location);
        if (hit == 0 && _ready)
        {
            _switchDragging = true;
            _switchDragMoved = false;
            _switchDragStartX = e.X;
            _switchMotion.Stop();
            Capture = true;
            Present();
            return;
        }

        _pressed = hit;
        if (_pressed >= 0) { Capture = true; Present(); return; }

        if (!_sprite.Contains(e.Location)) return;
        _spritePressed = true;
        _dragStart = Cursor.Position;
        _lastDragX = _dragStart.X;
        _dragOrigin = _position;
        Capture = true;
        // Fire tickle immediately on mouse down so there is zero click delay.
        TriggerTickle();
    }

    protected override async void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || _dissolving) return;

        if (_closePressed)
        {
            var snap = _closeButton.Contains(e.Location);
            _closePressed = false;
            Capture = false;
            if (snap) { StartThanosSnap(); return; }
            Present();
            return;
        }

        if (_switchDragging)
        {
            var dragged = _switchDragMoved;
            var insideSwitch = _buttons[0].Contains(e.Location);
            _switchDragging = _switchDragMoved = false;
            Capture = false;
            var targetOn = dragged ? _switchPosition >= 0.5 : (insideSwitch ? !_recording : _recording);
            AnimateSwitch(targetOn ? 1d : 0d);
            try
            {
                if (_ready && targetOn != _recording) await _context.SetRecordingAsync(targetOn);
            }
            catch (Exception error) { _context.ReportUiError("desktop_companion_action_failed", error); React(5); }
            if (!Bounds.Contains(Cursor.Position)) _dismiss.Start();
            return;
        }

        var action = _pressed == HitButton(e.Location) ? _pressed : -1;
        var moved = _dragging;
        _pressed = -1;
        _dragging = _spritePressed = Capture = false;
        if (moved) Rest();

        if (!Bounds.Contains(Cursor.Position))
        {
            _spriteHovered = _closeHovered = false;
            _dismiss.Start();
        }
        else if (moved)
        {
            _spriteHovered = _sprite.Contains(PointToClient(Cursor.Position));
        }

        try
        {
            if (moved)
            {
                PlaceAt(_position, dragging: false);
                _context.SetCompanionPreferences(_preferences with { X = _position.X, Y = _position.Y });
            }
            else if (action == 1 && _ready) { _context.SetReplaySeconds(NextReplaySeconds()); Present(); }
            else if (action == 2) _context.OpenRecentClip();
            else if (action == 3 && _saveReady) await _context.SaveAsync(_context.ReplaySeconds);
        }
        catch (Exception error) { _context.ReportUiError("desktop_companion_action_failed", error); React(5); }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            var wasDragging = _dragging;
            var wasSwitchDragging = _switchDragging;
            _spritePressed = _dragging = _closePressed = _switchDragging = _switchDragMoved = false;
            _pressed = -1;
            if (wasDragging) { PlaceAt(_position, dragging: false); Rest(); }
            if (wasSwitchDragging) AnimateSwitch(_recording ? 1d : 0d);
        }
    }

    private void SetRunDirection(int row, bool present = true)
    {
        if (_row == row) return;
        PreloadFrames(row);
        _row = row;
        _frame = 0;
        _count = 0;
        _playback = null;
        _saving = _error = _thumbsUp = _kickingBall = false;
        if (present) Present();
        Arm(90);
    }

    private int HitButton(Point point) => _to == 1 && _openness > .8 ? Array.FindIndex(_buttons, bounds => bounds.Contains(point)) : -1;
    private int NextReplaySeconds()
    {
        foreach (var duration in RecorderWindow.Durations)
            if (duration.Seconds > _context.ReplaySeconds) return duration.Seconds;
        return RecorderWindow.Durations[0].Seconds;
    }

    private void PlayHoverReaction()
    {
        if (_still) return;
        var (row, frames) = HoverSequences[Random.Shared.Next(HoverSequences.Length)];
        PreloadFrames(row);
        _saving = false;
        _error = false;
        _row = row;
        _frame = 0;
        _count = frames.Length;
        _playback = frames;
        Present();
        Arm(105);
    }

    private Point SavedPosition()
    {
        if (_preferences.X is int x && _preferences.Y is int y) return new(x, y);
        var area = Screen.PrimaryScreen!.WorkingArea;
        return new(area.Right - 170, area.Bottom - 175);
    }

    private void Place(Point point) => PlaceAt(point, false);

    private void PlaceAt(Point point, bool dragging)
    {
        var previousScale = _scale;
        var previousAbove = _panelAbove;
        var previousSize = Size;
        var previousLocation = Location;
        if (!dragging) _scale = DeviceDpi / 96f;

        var width = Px(326);
        var spriteWidth = Px(_preferences.Size switch { 0 => 81, 2 => 126, _ => 99 });
        var spriteHeight = (int)Math.Round(spriteWidth * CellHeight / (double)CellWidth);
        var pillHeight = Px(82);

        int x, y;
        bool above;
        if (dragging)
        {
            var virt = SystemInformation.VirtualScreen;
            x = Math.Clamp(point.X, virt.Left - (width - spriteWidth) / 2, Math.Max(virt.Left, virt.Right - width + (width - spriteWidth) / 2));
            y = Math.Clamp(point.Y, virt.Top, Math.Max(virt.Top, virt.Bottom - spriteHeight));
            above = _panelAbove;
        }
        else
        {
            var centerProbe = new Point(point.X + width / 2, point.Y + spriteHeight / 2);
            var area = Screen.FromPoint(centerProbe).WorkingArea;
            x = Math.Clamp(point.X, area.Left, Math.Max(area.Left, area.Right - width));
            y = Math.Clamp(point.Y, area.Top, Math.Max(area.Top, area.Bottom - spriteHeight));
            above = y + spriteHeight + pillHeight > area.Bottom && y - pillHeight >= area.Top;
            if (!above) y = Math.Min(y, Math.Max(area.Top, area.Bottom - spriteHeight - pillHeight));
        }

        _panelAbove = above;
        _position = new(x, y);
        var location = new Point(x, y - (above ? pillHeight : 0));
        var size = new Size(width, spriteHeight + pillHeight);
        _sprite = new((width - spriteWidth) / 2, above ? pillHeight : 0, spriteWidth, spriteHeight);
        var closeSize = Math.Max(14, Px(16));
        _closeButton = new(_sprite.Right - closeSize - Px(2), _sprite.Top + Px(3), closeSize, closeSize);
        _panel = new(Px(2), above ? 0 : spriteHeight, width - Px(4), pillHeight);
        var inset = Px(6);
        var recordWidth = Px(74);
        var saveWidth = Px(76);
        var saveGap = Px(11);
        _buttons[0] = new(_panel.Left + inset, _panel.Top + inset, recordWidth, _panel.Height - inset * 2);
        var groupLeft = _buttons[0].Right + Px(8);
        var groupRight = _panel.Right - inset - saveWidth - saveGap;
        _actionGroup = new(groupLeft, _panel.Top + inset, Math.Max(40, groupRight - groupLeft), _panel.Height - inset * 2);
        var innerActionWidth = (_actionGroup.Width - Px(8)) / 2;
        _buttons[1] = new(_actionGroup.Left + Px(3), _actionGroup.Top + Px(2), innerActionWidth, _actionGroup.Height - Px(4));
        _buttons[2] = new(_buttons[1].Right + Px(2), _actionGroup.Top + Px(2), innerActionWidth, _actionGroup.Height - Px(4));
        _buttons[3] = new(_panel.Right - inset - saveWidth, _panel.Top + inset, saveWidth, _panel.Height - inset * 2);
        if (previousLocation != location || previousSize != size) SetBounds(location.X, location.Y, size.Width, size.Height);
        if (previousSize != size || previousAbove != above || Math.Abs(previousScale - _scale) > .001f)
            Present();
    }

    private int Px(int value) => (int)Math.Round(value * _scale);

    private void WarmHoverPanel()
    {
        if (_warmedPanel || !IsHandleCreated || IsDisposed || _hidden || ClientSize.IsEmpty) return;
        _warmedPanel = true;
        EnsureSurface();
        var prevOpenness = _openness;
        var prevTo = _to;
        _openness = 1;
        _to = 1;
        using (var g = Graphics.FromImage(_surface!)) RenderSurface(g);
        _openness = prevOpenness;
        _to = prevTo;
    }

    private void Present()
    {
        if (!IsHandleCreated || IsDisposed || _hidden || ClientSize.IsEmpty) return;
        EnsureSurface();
        using (var g = Graphics.FromImage(_surface!)) RenderSurface(g);
        var at = Location;
        var size = ClientSize;
        var source = Point.Empty;
        var blend = new Blend { Alpha = 255, Format = 1 };
        if (!UpdateLayeredWindow(Handle, 0, ref at, ref size, _dc, ref source, 0, ref blend, 2))
            _context.ReportUiError("desktop_companion_present_failed", new Win32Exception(Marshal.GetLastWin32Error()));
    }

    private void RenderSurface(Graphics g)
    {
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (_dissolving)
        {
            DrawThanosDissolve(g);
            return;
        }

        DrawPlatform(g);
        // Invisible alpha=1 diagonal hit-test bridge between the bread mascot and the full width of the
        // expanded bar so moving diagonally toward Record or Save Clip never triggers WM_MOUSELEAVE.
        if (_openness > 0.05)
        {
            var bridge = _panelAbove
                ? new PointF[]
                {
                    new(_panel.Left, _panel.Bottom - Px(8)),
                    new(_panel.Right, _panel.Bottom - Px(8)),
                    new(_sprite.Right + Px(6), _sprite.Bottom - _sprite.Height / 2f),
                    new(_sprite.Left - Px(6), _sprite.Bottom - _sprite.Height / 2f)
                }
                : new PointF[]
                {
                    new(_sprite.Left - Px(6), _sprite.Top + _sprite.Height / 2f),
                    new(_sprite.Right + Px(6), _sprite.Top + _sprite.Height / 2f),
                    new(_panel.Right, _panel.Top + Px(8)),
                    new(_panel.Left, _panel.Top + Px(8))
                };
            using var deadzone = new SolidBrush(Color.FromArgb(1, 0, 0, 0));
            g.FillPolygon(deadzone, bridge);
        }

        var spriteState = g.Save();
        if (_spawning && !_still)
        {
            var p = (float)Math.Clamp(_spawnProgress, 0, 1);
            var ease = 1f - (1f - p) * (1f - p) * (1f - p);
            var pop = 0.85f + 0.15f * ease + 0.05f * (float)Math.Sin(p * Math.PI);
            var cx = _sprite.Left + _sprite.Width / 2f;
            var bottom = _sprite.Bottom;
            // Ensure frame 0 still renders the sprite center so layered hit-testing succeeds immediately on spawn.
            var clipH = _sprite.Height * (0.58f + 0.42f * ease) + Px(4);
            g.SetClip(new RectangleF(_sprite.Left - Px(12), bottom - clipH, _sprite.Width + Px(24), clipH + Px(4)), CombineMode.Intersect);
            g.TranslateTransform(cx, bottom);
            g.ScaleTransform(pop, pop);
            g.TranslateTransform(-cx, -bottom);
        }
        if (_tickling && !_still)
        {
            var t = (float)_tickleProgress;
            var damp = 1f - t;
            var osc = (float)Math.Sin(t * Math.PI * 5f);
            var sx = 1f + 0.11f * osc * damp;
            var sy = 1f - 0.09f * osc * damp;
            var rot = 6f * osc * damp;
            var hop = (float)Math.Abs(Math.Sin(t * Math.PI * 2f)) * -Px(6) * damp;
            var cx = _sprite.Left + _sprite.Width / 2f;
            var bottom = _sprite.Bottom;
            g.TranslateTransform(cx, bottom + hop);
            g.RotateTransform(rot);
            g.ScaleTransform(sx, sy);
            g.TranslateTransform(-cx, -bottom);
        }
        else if (_thumbsUp && !_still)
        {
            var p = (float)_thumbsUpProgress;
            // Quick cheerful bounce + slight confident lean left as he raises his right thumbs-up!
            var raise = p < 0.22f ? (float)Math.Sin((p / 0.22f) * Math.PI * 0.5)
                : p > 0.80f ? (float)Math.Sin(((1f - p) / 0.20f) * Math.PI * 0.5)
                : 1f;
            var bounce = p < 0.30f ? -(float)Math.Sin((p / 0.30f) * Math.PI) * Px(5) : 0f;
            var cx = _sprite.Left + _sprite.Width / 2f;
            var bottom = _sprite.Bottom;
            g.TranslateTransform(cx, bottom + bounce);
            g.RotateTransform(-4.5f * raise);
            g.TranslateTransform(-cx, -bottom);
        }
        else if (_kickingBall && !_still)
        {
            var p = (float)_thumbsUpProgress;
            // Football wind-up back -> snappy kick follow-through -> smooth settle
            float tilt, shiftX, liftY;
            if (p < 0.22f)
            {
                var u = (float)Math.Sin(p / 0.22f * Math.PI * 0.5f);
                tilt = -11f * u;
                shiftX = -Px(4) * u;
                liftY = -Px(2) * u;
            }
            else if (p < 0.42f)
            {
                var u = (float)Math.Sin((p - 0.22f) / 0.20f * Math.PI * 0.5f);
                tilt = -11f + 23f * u;
                shiftX = -Px(4) + Px(11) * u;
                liftY = -Px(5) * u;
            }
            else
            {
                var u = 1f - Math.Clamp((p - 0.42f) / 0.36f, 0f, 1f);
                tilt = 12f * u;
                shiftX = Px(7) * u;
                liftY = -Px(3) * u;
            }
            var cx = _sprite.Left + _sprite.Width / 2f;
            var bottom = _sprite.Bottom;
            g.TranslateTransform(cx + shiftX, bottom + liftY);
            g.RotateTransform(tilt);
            g.TranslateTransform(-cx, -bottom);
        }

        if (_thumbsUp && !_still)
        {
            EnsureThumbsUpBodyFrame();
            var p = _thumbsUpProgress;
            var happyBody = p is >= 0.12 and <= 0.86 ? _thumbsUpBodyFrame! : _frames[0][0];
            g.DrawImage(happyBody, _sprite, new Rectangle(0, 0, CellWidth, CellHeight), GraphicsUnit.Pixel);
            if (p is >= 0.12 and <= 0.86) DrawAnimatedThumbsUpArm(g, (float)p);
        }
        else
        {
            var frame = _playback is null ? _frame : _playback[_frame];
            var kickRow = _kickingBall && !_still && _frames.ContainsKey(12) && pInKickFollowThrough(_thumbsUpProgress) ? 1 : 0;
            if (kickRow == 1 && !_petStyle.Id.Equals("ManUnited", StringComparison.OrdinalIgnoreCase))
                g.DrawImage(_frames[_frames.ContainsKey(10) ? 10 : 0][2], _sprite, new Rectangle(0, 0, CellWidth, CellHeight), GraphicsUnit.Pixel);
            else
                g.DrawImage(_frames[_still ? 0 : _row][_still ? 0 : frame], _sprite,
                    new Rectangle(0, 0, CellWidth, CellHeight), GraphicsUnit.Pixel);
            static bool pInKickFollowThrough(double progress) => progress is >= 0.22 and <= 0.52;
        }
        g.Restore(spriteState);

        if (_kickingBall && !_still) DrawFootballKickEffect(g, (float)_thumbsUpProgress);
        if (_tickleSparkles.Count > 0) DrawTickleSparkles(g);
        if ((_spriteHovered || _closeHovered) && !_dragging) DrawCloseButton(g);
        if (_openness > 0) DrawControlPanel(g);
    }

    private void DrawFootballKickEffect(Graphics g, float progress)
    {
        var p = Math.Clamp(progress, 0f, 1f);
        var radius = Math.Max(7.5f, _sprite.Width * 0.115f);
        var startX = _sprite.Right - Px(14);
        var startY = _sprite.Bottom - radius - Px(4);

        // Impact kick star burst right at ball contact (0.20..0.44)
        if (p is >= 0.20f and <= 0.44f)
        {
            var u = (p - 0.20f) / 0.24f;
            var impactAlpha = Math.Clamp((int)Math.Round(240f * (1f - u)), 0, 240);
            var spread = Px(4) + u * Px(12);
            var block = Math.Max(2f, Px(3));
            using var puff = new SolidBrush(Color.FromArgb(impactAlpha, 255, 240, 150));
            using var white = new SolidBrush(Color.FromArgb(impactAlpha, 255, 255, 255));
            g.SmoothingMode = SmoothingMode.None;
            g.FillRectangle(white, startX + spread * 0.4f, startY - spread * 0.5f, block, block);
            g.FillRectangle(puff, startX + spread * 0.7f, startY - spread * 0.1f, block, block);
            g.FillRectangle(puff, startX + spread * 0.2f, startY + spread * 0.35f, block, block);
        }

        float bx, by, spin;
        int alpha = 255;
        if (p < 0.24f)
        {
            // Resting & slight pre-kick tee wobble near foot
            var setup = p / 0.24f;
            bx = startX;
            by = startY - (float)Math.Sin(setup * Math.PI) * Px(2);
            spin = -setup * 18f;
            alpha = Math.Clamp((int)Math.Round(Math.Min(1f, p / 0.08f) * 255f), 0, 255);
        }
        else
        {
            // Booted outward & skyward off the right edge of the companion canvas!
            var flight = (p - 0.24f) / 0.76f;
            var easeX = 1f - (1f - flight) * (1f - flight);
            var targetX = ClientSize.Width + radius + Px(12);
            bx = startX + (targetX - startX) * easeX;
            by = startY - flight * Px(62) - (float)Math.Sin(flight * Math.PI) * Px(22);
            spin = flight * 900f;
            // Cleanly dissolve out as the ball exits off-screen toward canvas edge
            var edgeFade = flight > 0.68f ? 1f - (flight - 0.68f) / 0.32f : 1f;
            alpha = Math.Clamp((int)Math.Round(255f * edgeFade), 0, 255);

            // Crisp 8-bit speed streak dashes trailing the kicked ball
            if (alpha > 20)
            {
                g.SmoothingMode = SmoothingMode.None;
                for (var i = 1; i <= 3; i++)
                {
                    var ta = Math.Clamp(alpha * (4 - i) / 5, 0, 190);
                    using var trail = new SolidBrush(Color.FromArgb(ta, 245, 248, 255));
                    var dashW = Math.Max(3f, Px(7 - i));
                    var dashH = Math.Max(2f, Px(3));
                    g.FillRectangle(trail, bx - i * Px(10), by + i * Px(6), dashW, dashH);
                }
            }
        }

        PetSpritesheetBuilder.DrawPixelSoccerBall(g, bx, by, radius, spin, alpha);
    }

    private void DrawTickleSparkles(Graphics g)
    {
        var t = (float)Math.Clamp(_tickleProgress, 0, 1);
        var fade = (float)Math.Sin(t * Math.PI);
        if (fade <= 0.02f) return;
        var alpha = Math.Clamp((int)Math.Round(240 * fade), 0, 255);
        foreach (var s in _tickleSparkles)
        {
            var x = s.X + s.Vx * t;
            var y = s.Y + s.Vy * t;
            var color = Color.FromArgb(alpha, s.Accent ? WindowTheme.Accent : WindowTheme.ToastLight);
            using var brush = new SolidBrush(color);
            var r = s.Size * (0.7f + 0.4f * fade);
            g.FillEllipse(brush, x - r / 2f, y - r / 2f, r, r);
        }
    }

    private void DrawCloseButton(Graphics g)
    {
        var rect = _closeButton;
        var fillColor = _closePressed
            ? Color.FromArgb(245, 198, 52, 52)
            : _closeHovered
                ? Color.FromArgb(235, 224, 72, 72)
                : Color.FromArgb(185, WindowTheme.Surface);
        var borderColor = _closeHovered ? Color.FromArgb(245, 255, 175, 175) : Color.FromArgb(180, WindowTheme.BorderHover);
        using (var fill = new SolidBrush(fillColor)) g.FillEllipse(fill, rect);
        using (var border = new Pen(borderColor, Math.Max(1f, 1f * _scale))) g.DrawEllipse(border, rect);
        var pad = rect.Width * 0.30f;
        var ink = _closeHovered ? Color.White : WindowTheme.Text;
        using var xPen = new Pen(ink, Math.Max(1.4f, 1.5f * _scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(xPen, rect.Left + pad, rect.Top + pad, rect.Right - pad, rect.Bottom - pad);
        g.DrawLine(xPen, rect.Right - pad, rect.Top + pad, rect.Left + pad, rect.Bottom - pad);
    }

    private void DrawThanosDissolve(Graphics g)
    {
        var p = (float)Math.Clamp(_dissolveProgress, 0, 1);
        g.SmoothingMode = SmoothingMode.None;
        foreach (var particle in _dissolveParticles)
        {
            if (p < particle.Delay)
            {
                using var solid = new SolidBrush(particle.Color);
                g.FillRectangle(solid, particle.X, particle.Y, particle.Size, particle.Size);
                continue;
            }
            var local = Math.Clamp((p - particle.Delay) / Math.Max(0.15f, 1f - particle.Delay), 0f, 1f);
            if (local >= 0.99f) continue;
            var ease = local * local;
            var alpha = Math.Clamp((int)Math.Round(particle.Color.A * (1f - local)), 0, 255);
            if (alpha <= 2) continue;
            var sz = Math.Max(1f, particle.Size * (1f - 0.55f * local));
            var dx = particle.X + particle.Vx * ease;
            var dy = particle.Y + particle.Vy * ease;
            var r = (byte)Math.Clamp((int)(particle.Color.R + (175 - particle.Color.R) * local * 0.45f), 0, 255);
            var gr = (byte)Math.Clamp((int)(particle.Color.G + (165 - particle.Color.G) * local * 0.45f), 0, 255);
            var b = (byte)Math.Clamp((int)(particle.Color.B + (155 - particle.Color.B) * local * 0.45f), 0, 255);
            using var dust = new SolidBrush(Color.FromArgb(alpha, r, gr, b));
            g.FillRectangle(dust, dx, dy, sz, sz);
        }
    }

    private void DrawAnimatedThumbsUpArm(Graphics g, float progress)
    {
        // Normalize raise within [0.12..0.86] with snappy overshoot up and smooth ease back down.
        var t = Math.Clamp((progress - 0.12f) / 0.74f, 0f, 1f);
        float raise;
        if (t < 0.25f)
        {
            var u = t / 0.25f;
            raise = 1.12f * (float)Math.Sin(u * Math.PI * 0.5);
        }
        else if (t < 0.40f)
        {
            var u = (t - 0.25f) / 0.15f;
            raise = 1.12f - 0.12f * u;
        }
        else if (t <= 0.78f)
        {
            // Subtle proud pump while holding thumbs-up
            var u = (t - 0.40f) / 0.38f;
            raise = 1.0f + 0.06f * (float)Math.Sin(u * Math.PI * 2f);
        }
        else
        {
            var u = (t - 0.78f) / 0.22f;
            raise = 1f - u * u;
        }

        var state = g.Save();
        g.TranslateTransform(_sprite.Left, _sprite.Top);
        g.ScaleTransform(_sprite.Width / (float)CellWidth, _sprite.Height / (float)CellHeight);
        g.SmoothingMode = SmoothingMode.None;

        // Pivot seamlessly from the toast's right shoulder (x=159, y=130 in 192x208 sprite coordinates).
        g.TranslateTransform(159f, 130f);
        var angle = 58f - 76f * raise; // swings from +58° lowered up to -18° high thumbs-up!
        g.RotateTransform(angle);
        var popScale = 0.88f + 0.16f * Math.Clamp(raise, 0f, 1.12f);
        g.ScaleTransform(popScale, popScale);

        using var outline = new SolidBrush(_petStyle.Outline);
        using var crust = new SolidBrush(_petStyle.Crust);
        using var crumb = new SolidBrush(_petStyle.Crumb);
        using var highlight = new SolidBrush(Color.FromArgb(255,
            Math.Min(255, _petStyle.Crumb.R + 18),
            Math.Min(255, _petStyle.Crumb.G + 18),
            Math.Min(255, _petStyle.Crumb.B + 18)));

        // Pixel-art bread arm reaching out right (+X) with upright thumb (+Y negative = up).
        // Coordinates are local to shoulder (0,0) in 4px pixel-grid style matching codex-pet-spritesheet-source.png.
        // Outer outline silhouette
        g.FillRectangle(outline, -4, -6, 20, 14);   // Arm + wrist
        g.FillRectangle(outline, 12, -14, 16, 22);  // Clenched bread fist
        g.FillRectangle(outline, 12, -28, 10, 16);  // Upright thumb!

        // Golden crust shading along outer arm & lower fist
        g.FillRectangle(crust, -2, -2, 16, 6);
        g.FillRectangle(crust, 15, -10, 10, 14);
        g.FillRectangle(crust, 15, -24, 5, 14);

        // Warm bright crumb center of hand, knuckles & thumb highlight
        g.FillRectangle(crumb, 0, -2, 14, 4);
        g.FillRectangle(crumb, 15, -10, 8, 10);
        g.FillRectangle(crumb, 15, -23, 4, 11);
        g.FillRectangle(highlight, 16, -21, 2, 5);

        // Celebratory little pixel sparkles near thumb tip during peak hold
        if (t is >= 0.20f and <= 0.76f)
        {
            var pulse = (float)Math.Sin(((t - 0.20f) / 0.56f) * Math.PI);
            var a = Math.Clamp((int)Math.Round(240 * pulse), 0, 255);
            using var gold = new SolidBrush(Color.FromArgb(a, WindowTheme.Accent));
            var spread = (t - 0.20f) * 14f;
            g.FillRectangle(gold, 26f + spread * 0.4f, -32f - spread * 0.6f, 4, 4);
            g.FillRectangle(gold, 6f - spread * 0.3f, -30f - spread * 0.5f, 3, 3);
            g.FillRectangle(gold, 29f + spread * 0.5f, -14f - spread * 0.2f, 3, 3);
        }

        g.Restore(state);
    }

    private void EnsureSurface()
    {
        if (_surface?.Size == ClientSize) return;
        ReleaseSurface();
        try
        {
            _dc = CreateCompatibleDC(0);
            if (_dc == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            var info = new BitmapInfo { Size = 40, Width = ClientSize.Width, Height = -ClientSize.Height, Planes = 1, BitCount = 32 };
            _bitmap = CreateDIBSection(_dc, ref info, 0, out var pixels, 0, 0);
            if (_bitmap == 0 || pixels == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            _previous = SelectObject(_dc, _bitmap);
            if (_previous == 0 || _previous == -1) throw new Win32Exception(Marshal.GetLastWin32Error());
            _surface = new Bitmap(ClientSize.Width, ClientSize.Height, ClientSize.Width * 4, PixelFormat.Format32bppPArgb, pixels);
        }
        catch { ReleaseSurface(); throw; }
    }

    private void ReleaseSurface()
    {
        _surface?.Dispose();
        _surface = null;
        if (_previous != 0 && _previous != -1) SelectObject(_dc, _previous);
        if (_bitmap != 0) DeleteObject(_bitmap);
        if (_dc != 0) DeleteDC(_dc);
        _previous = _bitmap = _dc = 0;
    }

    private void DrawPlatform(Graphics g)
    {
        var start = new Rectangle(_panel.Left + (_panel.Width - Px(54)) / 2,
            _panelAbove ? _sprite.Top : _sprite.Bottom - Px(6), Px(54), Px(9));
        if (_openness <= 0)
        {
            using var groundShadow = WindowTheme.Round(new Rectangle(start.X, start.Y + Px(2), start.Width, start.Height), Math.Max(1, start.Height / 2));
            using var groundShadowBrush = new SolidBrush(Color.FromArgb(65, WindowTheme.Shell));
            g.FillPath(groundShadowBrush, groundShadow);
            using var ground = WindowTheme.Round(start, Math.Max(1, start.Height / 2));
            using var groundBrush = new SolidBrush(Color.FromArgb(118, WindowTheme.Surface));
            using var groundSheen = new Pen(Color.FromArgb(46, Color.White), 1f);
            using var groundRim = new Pen(Color.FromArgb(74, WindowTheme.Border), 1f);
            g.FillPath(groundBrush, ground);
            g.DrawLine(groundSheen, start.Left + Px(5), start.Top + Px(1), start.Right - Px(5), start.Top + Px(1));
            g.DrawPath(groundRim, ground);
            return;
        }

        var t = (float)Math.Clamp(_openness, 0, 1);
        var bounds = new Rectangle(
            Lerp(start.Left, _panel.Left, t), Lerp(start.Top, _panel.Top, t),
            Lerp(start.Width, _panel.Width, t), Lerp(start.Height, _panel.Height, t));
        var radius = Lerp(Px(4), Px(12), t);
        using var shadow = WindowTheme.Round(new Rectangle(bounds.X, bounds.Y + Px(2), bounds.Width, bounds.Height), radius);
        using var shadowBrush = new SolidBrush(Color.FromArgb((int)(70 * t), WindowTheme.Shell));
        using var shape = WindowTheme.Round(bounds, radius);
        var surfaceOpacity = SystemInformation.HighContrast ? 255 : 210;
        var surface = Color.FromArgb(surfaceOpacity, WindowTheme.Surface);
        using var fill = new SolidBrush(InterpolateColor(Color.FromArgb(118, WindowTheme.Surface), surface, t));
        using var border = new Pen(Color.FromArgb((int)(WindowTheme.Border.A * t), WindowTheme.Border), Math.Max(1, Px(1)));
        g.FillPath(shadowBrush, shadow);
        g.FillPath(fill, shape);
        g.DrawPath(border, shape);
    }

    private void DrawControlPanel(Graphics g)
    {
        var state = g.Save();
        var t = Math.Clamp(_openness, 0, 1);
        var scale = (float)(.94 + .06 * t);
        var center = new PointF(_panel.Left + _panel.Width / 2f, _panel.Top + _panel.Height / 2f);
        g.TranslateTransform(center.X, center.Y);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-center.X, -center.Y);
        Color Fade(Color color) => Color.FromArgb((int)(color.A * t), color);
        Color Frost(Color color, double opacity) => Color.FromArgb(
            (int)(color.A * t * (SystemInformation.HighContrast ? 1 : opacity)), color);
        using var group = WindowTheme.Round(_actionGroup, Px(12));
        using var groupFill = new SolidBrush(Frost(WindowTheme.Raised, .62));
        using var groupBorder = new Pen(Fade(WindowTheme.Border));
        g.FillPath(groupFill, group);
        g.DrawPath(groupBorder, group);
        for (var i = 0; i < _buttons.Length; i++)
        {
            var enabled = i switch { 0 or 1 => _ready, 3 => _saveReady, _ => true };
            var button = _buttons[i];
            if (i == 3)
            {
                var saveBounds = Rectangle.Inflate(button, -Px(1), -Px(1));
                var cornerRadius = Px(9);
                using var saveShape = WindowTheme.Round(saveBounds, cornerRadius);
                var baseFill = enabled
                    ? (_hover == 3 ? WindowTheme.Blend(WindowTheme.Accent, WindowTheme.AccentHover, .42) : WindowTheme.Accent)
                    : (_hover == 3 ? WindowTheme.HoverSurface : WindowTheme.Raised);
                using var saveFill = new SolidBrush(enabled ? Fade(baseFill) : Frost(baseFill, .82));
                g.FillPath(saveFill, saveShape);

                if (_saveSheen is >= 0 and < 1 && enabled)
                {
                    var sheenState = g.Save();
                    g.SetClip(saveShape, CombineMode.Intersect);
                    var band = Math.Max(Px(24), saveBounds.Width * .42f);
                    g.TranslateTransform(saveBounds.Left - band + (float)_saveSheen * (saveBounds.Width + 2 * band), saveBounds.Top + saveBounds.Height / 2f);
                    g.RotateTransform(18);
                    var area = new RectangleF(-band / 2f, -saveBounds.Height * 2f, band, saveBounds.Height * 4f);
                    using var sheen = new LinearGradientBrush(area, Color.Transparent, Color.Transparent, 0f)
                    {
                        InterpolationColors = new ColorBlend
                        {
                            Colors = [Color.Transparent, Color.FromArgb((int)(90 * t), WindowTheme.Light ? WindowTheme.AccentPressed : Color.White), Color.Transparent],
                            Positions = [0f, .5f, 1f]
                        }
                    };
                    g.FillRectangle(sheen, area);
                    g.Restore(sheenState);
                }

                var edgeColor = enabled ? WindowTheme.AccentHover : WindowTheme.BorderHover;
                using var saveEdge = new Pen(Fade(edgeColor), Math.Max(1.2f, 1.35f * _scale));
                g.DrawPath(saveEdge, saveShape);

                if (UiMotion.Enabled && !SystemInformation.HighContrast && t > 0.2)
                {
                    AccentPerimeter.Paint(g, saveBounds, saveShape, _scale, prominent: enabled,
                        tint: enabled ? WindowTheme.AccentHover : WindowTheme.RecordingBorder,
                        containGlow: true,
                        intensity: t * (enabled ? (_hover == 3 ? 1.0 : .86) : (_hover == 3 ? .85 : .68)),
                        cornerRadius: cornerRadius);
                }
            }
            else if (i != 0 && (i == _hover || i == _pressed))
            {
                using var background = new SolidBrush(Frost(WindowTheme.HoverSurface, .7));
                using var hit = WindowTheme.Round(Rectangle.Inflate(button, -Px(1), -Px(1)), Px(9));
                g.FillPath(background, hit);
            }
            var ink = Fade(i == 3 ? (enabled ? WindowTheme.AccentForeground : WindowTheme.Secondary) : enabled ? WindowTheme.Text : WindowTheme.Muted);
            if (i == 0)
            {
                DrawRecordingSwitch(g, button, ink);
                continue;
            }

            if (i == 3)
            {
                var iconSize = Px(24);
                var labelH = Px(15);
                var stackGap = Px(3);
                var stackTop = button.Top + (button.Height - (iconSize + stackGap + labelH)) / 2;
                var icon = new Rectangle(button.Left + (button.Width - iconSize) / 2, stackTop, iconSize, iconSize);
                var arrowPhase = _hover == 3 && enabled && UiMotion.Enabled && _saveArrowHoverAt != 0
                    ? (1 - Math.Cos(2 * Math.PI * Stopwatch.GetElapsedTime(_saveArrowHoverAt).TotalSeconds / 1.35)) / 2
                    : 0d;
                if (!AppIcons.Draw(g, AppIcons.SaveReplay, icon, ink, arrowPhase))
                {
                    using var font = new Font("Segoe Fluent Icons", iconSize, GraphicsUnit.Pixel);
                    WindowTheme.DrawText(g, AppIcons.SaveReplay, font, icon, ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter, transparentSurface: true);
                }
                var labelBounds = new Rectangle(button.Left + Px(2), icon.Bottom + stackGap, button.Width - Px(4), labelH);
                var labelFont = UiScale.PixelFont(Px(10));
                WindowTheme.DrawText(g, "Save Clip", labelFont, labelBounds, ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis,
                    transparentSurface: true);
            }
            else
            {
                var iconSize = Px(23);
                var icon = new Rectangle(button.Left + (button.Width - iconSize) / 2,
                    button.Top + Px(7), iconSize, iconSize);
                if (i == 1) DrawClockIcon(g, icon, ink);
                else DrawRecentClipIcon(g, icon, ink, Frost(WindowTheme.Raised, .62));

                var labelBounds = new Rectangle(button.Left + Px(2), button.Bottom - Px(22), button.Width - Px(4), Px(17));
                var labelFont = UiScale.PixelFont(Px(10));
                if (i == 1) DrawReplayDuration(g, labelFont, labelBounds, ink);
                else WindowTheme.DrawText(g, "Recent Clip", labelFont, labelBounds, ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis,
                        transparentSurface: true);
            }
        }
        g.Restore(state);
    }

    private (Rectangle Track, int KnobSize, int Travel) SwitchGeometry(Rectangle bounds)
    {
        var trackWidth = Math.Max(Px(44), bounds.Width - Px(8));
        var trackHeight = Px(28);
        var track = new Rectangle(bounds.Left + (bounds.Width - trackWidth) / 2,
            bounds.Top + Px(8), trackWidth, trackHeight);
        var knobSize = trackHeight - Px(6);
        var travel = Math.Max(1, track.Width - knobSize - Px(6));
        return (track, knobSize, travel);
    }

    private void DrawRecordingSwitch(Graphics g, Rectangle bounds, Color ink)
    {
        var openness = Math.Clamp(_openness, 0, 1);
        Color Fade(Color color) => Color.FromArgb((int)(color.A * openness), color);
        var (track, knobSize, travel) = SwitchGeometry(bounds);
        var radius = Px(8);
        using var trackShape = WindowTheme.Round(track, radius);
        var switchVal = Math.Clamp(_switchPosition, 0, 1);

        using (var baseFill = new SolidBrush(Fade(WindowTheme.Input)))
            g.FillPath(baseFill, trackShape);
        if (switchVal > 0.01)
        {
            using var activeFill = new SolidBrush(Color.FromArgb((int)(205 * switchVal * openness), WindowTheme.RecordingActive));
            g.FillPath(activeFill, trackShape);
        }

        var clip = g.Save();
        g.SetClip(trackShape, CombineMode.Intersect);
        g.TranslateTransform(1.5f * _scale, 1.5f * _scale);
        using (var innerShadow = new Pen(Color.FromArgb((int)((WindowTheme.Light ? 45 : 95) * openness), Color.Black), Math.Max(1f, 1.8f * _scale)))
            g.DrawPath(innerShadow, trackShape);
        g.Restore(clip);

        var hovered = _hover == 0 || _switchDragging;
        using var trackBorder = new Pen(Fade(hovered ? WindowTheme.Accent : WindowTheme.BorderHover), Math.Max(1, Px(1)));
        g.DrawPath(trackBorder, trackShape);

        var thumbPad = Px(3);
        var stretch = _switchDragging ? Px(3) : hovered ? Px(1) : 0;
        var knobWidth = Math.Min(track.Width - thumbPad * 2, knobSize + Px(4) + stretch);
        var effectiveTravel = Math.Max(0, track.Width - knobWidth - thumbPad * 2);
        var knob = new RectangleF(track.Left + thumbPad + (float)(effectiveTravel * switchVal), track.Top + thumbPad, knobWidth, knobSize);
        var knobRadius = Math.Max(3f, Px(5));
        using var knobShape = WindowTheme.Round(knob, knobRadius);

        var shadowRect = knob; shadowRect.Offset(0, Math.Max(0.75f, 1f * _scale));
        using (var shadowPath = WindowTheme.Round(shadowRect, knobRadius))
        using (var shadowBrush = new SolidBrush(Color.FromArgb((int)(48 * openness), Color.Black)))
            g.FillPath(shadowBrush, shadowPath);

        using var knobFill = new LinearGradientBrush(knob,
            Color.FromArgb((int)(255 * openness), WindowTheme.Light ? Color.White : Color.FromArgb(248, 250, 255)),
            Color.FromArgb((int)(255 * openness), WindowTheme.Light ? Color.FromArgb(236, 238, 244) : Color.FromArgb(215, 222, 235)), 90f);
        g.FillPath(knobFill, knobShape);

        var showOn = switchVal >= .5;
        var labelOpacity = Math.Clamp((Math.Abs(switchVal - .5) - .10) / .24, 0, 1);
        var stateBounds = showOn
            ? Rectangle.FromLTRB(track.Left + Px(3), track.Top, (int)Math.Round(knob.Left) - Px(1), track.Bottom)
            : Rectangle.FromLTRB((int)Math.Round(knob.Right) + Px(1), track.Top, track.Right - Px(3), track.Bottom);
        var stateFont = UiScale.PixelFont(Px(8), FontStyle.Bold);
        WindowTheme.DrawText(g, RecordingStateLabel(switchVal), stateFont, stateBounds,
            Color.FromArgb((int)(255 * openness * labelOpacity), WindowTheme.Text),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);

        var label = new Rectangle(bounds.Left + Px(2), track.Bottom + Px(4), bounds.Width - Px(4),
            Math.Max(Px(12), bounds.Bottom - track.Bottom - Px(4)));
        var font = UiScale.PixelFont(Px(10));
        WindowTheme.DrawText(g, "Record", font, label, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter, transparentSurface: true);
    }

    private void DrawReplayDuration(Graphics g, Font font, Rectangle bounds, Color ink)
    {
        if (_durationFrom < 0 || _durationTo < 0 || _durationProgress >= 1)
        {
            WindowTheme.DrawText(g, ReplayDurationText(_context.ReplaySeconds), font, bounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis,
                transparentSurface: true);
            return;
        }

        var state = g.Save();
        g.SetClip(bounds);
        var offset = (int)Math.Round(bounds.Height * _durationProgress);
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        WindowTheme.DrawText(g, ReplayDurationText(_durationFrom), font,
            new Rectangle(bounds.X, bounds.Y - offset, bounds.Width, bounds.Height), ink, flags, transparentSurface: true);
        WindowTheme.DrawText(g, ReplayDurationText(_durationTo), font,
            new Rectangle(bounds.X, bounds.Y + bounds.Height - offset, bounds.Width, bounds.Height), ink, flags, transparentSurface: true);
        g.Restore(state);
    }

    private static string ReplayDurationText(int seconds) => seconds % 3600 == 0
        ? $"{seconds / 3600} {(seconds == 3600 ? "hour" : "hours")}"
        : seconds % 60 == 0
            ? $"{seconds / 60} {(seconds == 60 ? "minute" : "minutes")}"
            : $"{seconds} {(seconds == 1 ? "second" : "seconds")}";

    private static string RecordingStateLabel(double position) => position >= .5 ? "ON" : "OFF";

    private void DrawClockIcon(Graphics g, Rectangle bounds, Color color)
    {
        var size = Math.Min(bounds.Width, bounds.Height) - Px(2);
        var x = bounds.Left + (bounds.Width - size) / 2f;
        var y = bounds.Top + (bounds.Height - size) / 2f;
        var centerX = x + size / 2f;
        var centerY = y + size / 2f;
        using var pen = new Pen(color, Math.Max(1f, 1.5f * _scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(pen, x + Px(1), y + Px(1), size - Px(2), size - Px(2));
        g.DrawLine(pen, centerX, centerY, centerX, y + size * .28f);
        g.DrawLine(pen, centerX, centerY, x + size * .72f, centerY + size * .15f);
    }

    private void DrawRecentClipIcon(Graphics g, Rectangle bounds, Color color, Color badgeBackground)
    {
        _ = AppIcons.Draw(g, AppIcons.ClipsVideo, bounds, color);
    }

    private static int Lerp(int from, int to, float amount) => (int)Math.Round(from + (to - from) * amount);
    private static Color InterpolateColor(Color from, Color to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(from.A + (to.A - from.A) * t),
            (int)Math.Round(from.R + (to.R - from.R) * t),
            (int)Math.Round(from.G + (to.G - from.G) * t),
            (int)Math.Round(from.B + (to.B - from.B) * t));
    }

    internal static bool IsForegroundFullscreen(nint window)
    {
        if (window == 0 || window != GetForegroundWindow() || !GetWindowRect(window, out var rect)) return false;
        var monitor = Screen.FromHandle(window).Bounds;
        return rect.Left <= monitor.Left + 2 && rect.Top <= monitor.Top + 2 &&
            rect.Right >= monitor.Right - 2 && rect.Bottom >= monitor.Bottom - 2;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Dispose(); _dismiss.Dispose(); _panelShimmerTimer.Dispose();
            _motion.Dispose(); _switchMotion.Dispose(); _durationMotion.Dispose();
            _tickleMotion.Dispose(); _thumbsUpMotion.Dispose(); _spawnMotion.Dispose(); _dissolveMotion.Dispose(); _saveShimmerMotion.Dispose();
            ReleaseSurface();
            _thumbsUpBodyFrame?.Dispose();
            _thumbsUpBodyFrame = null;
            foreach (var frames in _frames.Values)
                foreach (var frame in frames) frame?.Dispose();
            _frames.Clear();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Blend { public byte Operation, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(nint window, nint destinationDc,
        ref Point destination, ref Size size, nint sourceDc, ref Point source, uint key, ref Blend blend, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
