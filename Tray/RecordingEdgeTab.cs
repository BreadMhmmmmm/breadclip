using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

// Independent, non-activating window with a small pulse and audio-activity trace.
internal sealed class RecordingEdgeTab : Form
{
    private readonly UiMotion _motion = new();
    private readonly System.Windows.Forms.Timer _collapse = new() { Interval = 2200 };
    private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 50 };
    private readonly Stopwatch _pulseClock = new();
    private readonly Stopwatch _savePulseClock = new();
    private readonly Func<float> _readAudioLevel;
    private readonly Func<float> _readDiscordLevel;
    private readonly float[] _discordWave=new float[11];
    private float _discordEnvelope;
    private readonly float[] _wave = new float[11];
    private readonly PointF[] _wavePoints = new PointF[11];
    private long _waveAt;
    private float _waveEnvelope;
    private nint _surfaceDc, _surfaceBitmap, _previousBitmap;
    private Bitmap? _surface;
    private Graphics? _surfaceGraphics;
    private double _pulseLevel = 1;
    private AppearancePreferences _appearance = new();
    private readonly InvertedIndicatorBackdrop _inverted = new();
    private bool PixelStyle => _appearance.IndicatorVisual==IndicatorVisual.Pixel;
    private bool InvertedStyle => _appearance.IndicatorVisual==IndicatorVisual.Inverted;
    private Font TitleFont => PixelStyle?_pixelTitle:_title;
    private Font SavedFont => PixelStyle?_pixelSaved:_savedText;
    private Color StatusColour => InvertedStyle?WindowTheme.Readable(_inverted.Average):AppearancePreferences.Colour(_appearance.IndicatorStatus);
    private Color WaveColour => _appearance.Accent switch
    {
        0x5865F2 => Color.White,
        0xBEC6D2 when _appearance.Theme == AppTheme.Dark && !_appearance.CustomBackground => Color.FromArgb(72,209,122),
        _ => AppearancePreferences.Colour(_appearance.Accent)
    };
    private Color IndicatorText => WindowTheme.Readable(InvertedStyle?_inverted.Average:BackColor);
    private static readonly SizeF SavedNoticeSize = new(210.672f, 45.22f); // 20% wider than build 061; same height.
    private const int ExpandDuration = 440, ContractDuration = 360, HoldDuration = 2200;
    private readonly Font _pixelTitle = new("Consolas",11,FontStyle.Bold);
    private readonly Font _pixelSaved = new("Consolas",8.8f,FontStyle.Bold);
    private readonly Font _title = new(UiFonts.Family, 11, FontStyle.Bold);
    private readonly Font _savedText = new(UiFonts.Family, 8.8f, FontStyle.Bold);
    private readonly Font _detail = new(UiFonts.Family, 9.5f);
    private Rectangle _monitor;
    private double _expansion;
    private SizeF _visualSize = new(95, 28.8f);
    private bool _savedNotice;
    private double _saveBlend;
    private bool _recording;
    private bool _saving;
    private bool _finishingSave;
    private double _saveCycleMs = 580;
    private double _saveTargetFinishMs;
    private Action? _onSavePulseDone;
    private string _shortcut = "Alt+S";
    private RectangleF VisualBounds
    {
        get
        {
            var width = PixelsF(_visualSize.Width);
            return new RectangleF((CanvasWidth - width) / 2, 0, width, PixelsF(_visualSize.Height));
        }
    }
    internal Rectangle TabBounds => Rectangle.Round(VisualBounds);
    internal bool CaptureExcluded { get; private set; }
    internal bool Animating => _motion.Running;
    internal bool DetailsPending => _collapse.Enabled;
    internal bool Pulsing => _pulse.Enabled;
    internal event Action<Exception>? Unavailable;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte Operation, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int PixelsPerMeterX, PixelsPerMeterY;
        public uint ColoursUsed, ColoursImportant;
    }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(nint window, nint destinationDc, ref Point destination,
        ref Size size, nint sourceDc, ref Point source, uint key, ref BlendFunction blend, uint flags);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info,
        uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    internal byte SurfaceOpacity => SystemInformation.HighContrast ? (byte)255 : (byte)Math.Round(_appearance.IndicatorOpacity * 2.55);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    internal RecordingEdgeTab(Func<float> readAudioLevel,Func<float>? readDiscordLevel=null)
    {
        _readAudioLevel = readAudioLevel;_readDiscordLevel=readDiscordLevel??(()=>0);
        Name = "RecordingEdgeTab"; Text = "Bread Clip — recording status";
        AccessibleRole = AccessibleRole.StatusBar;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(8, 8, 8);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _collapse.Tick += (_, _) => { _collapse.Stop(); AnimateTo(0); };
        _pulse.Tick += (_, _) =>
        {
            if (!_recording || !Visible || (!_saving && !UiMotion.Enabled && !_appearance.IndicatorWaveform && !InvertedStyle)) { StopPulse(); Present(); return; }
            if (_saving && _finishingSave && _savePulseClock.Elapsed.TotalMilliseconds >= _saveTargetFinishMs)
            {
                var done = _onSavePulseDone;
                _finishingSave = false;
                _onSavePulseDone = null;
                done?.Invoke();
                return;
            }
            if (!_motion.Running || _saving) Present(); // Keep smooth presentation while pulsing save border.
        };
    }
    internal void Configure(AppearancePreferences appearance)
    {
        _appearance = appearance.Validate(); BackColor = AppearancePreferences.Colour(appearance.IndicatorBackground);
        if (!IsHandleCreated || !CaptureExcluded) return;
        if (!appearance.IndicatorVisible) { Hide(); StopPulse(); _collapse.Stop(); _motion.Stop(); ResetNotice(); return; }
        if (_recording) { Place(); Show(); if (!_saving && !appearance.IndicatorPulse && !appearance.IndicatorWaveform && !InvertedStyle) StopPulse(); else StartPulse(); Present(); }
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00080000; // NOACTIVATE, TOOLWINDOW, TRANSPARENT, LAYERED
            return parameters;
        }
    }
    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        CaptureExcluded = SetWindowDisplayAffinity(Handle, 0x11);
        if (!CaptureExcluded) Unavailable?.Invoke(new Win32Exception(Marshal.GetLastWin32Error(), "Could not exclude the recording indicator from capture."));
    }
    protected override void OnHandleDestroyed(EventArgs args)
    {
        var active = _recording && !Disposing;
        CaptureExcluded = false; base.OnHandleDestroyed(args);
        if (active) Unavailable?.Invoke(new IOException("Recording indicator window was lost."));
    }

    internal bool Prepare(Display display)
    {
        var screen = Screen.AllScreens.FirstOrDefault(candidate => candidate.DeviceName == display.Name);
        if (screen is null) return false;
        _monitor = screen.Bounds; _recording = false; ResetNotice();
        _ = Handle;
        if (!CaptureExcluded) return false;
        if (_appearance.IndicatorVisible) { Place(); Show(); Present(); }
        return CaptureExcluded;
    }
    internal void ConfirmRecording(string shortcut)
    {
        if (!CaptureExcluded) return;
        _recording = true; _shortcut = shortcut; UpdateAccessibility(); Present();
        StartPulse(); Reveal();
    }
    internal void UpdateShortcut(string shortcut)
    {
        if (_shortcut == shortcut) return;
        _shortcut = shortcut; UpdateAccessibility(); Present();
    }
    internal void Reveal(bool saved = false)
    {
        if (!_recording || !Visible) return;
        _savedNotice = saved;
        if (_expansion == 0) _saveBlend = saved ? 1 : 0;
        UpdateAccessibility(); _collapse.Stop(); AnimateTo(1);
        if (!_recording || !Visible || !CaptureExcluded) return;
        _collapse.Interval = HoldDuration + (UiMotion.Enabled ? ExpandDuration : 0);
        _collapse.Start();
    }
    internal void BeginSaving(double estimatedMs = 580)
    {
        if (!_recording || !Visible || !CaptureExcluded || !UiMotion.Enabled) return;
        _saveCycleMs = Math.Clamp(estimatedMs, 360, 1100);
        _finishingSave = false;
        _onSavePulseDone = null;
        _saving = true;
        _savePulseClock.Restart();
        _pulse.Interval = 16;
        if (!_pulse.Enabled)
        {
            _pulseClock.Restart();
            _pulse.Start();
        }
        Present();
    }

    internal void FinishSavingAndReveal(bool revealSaved)
    {
        if (!_saving || !UiMotion.Enabled || !_recording || !Visible || !CaptureExcluded)
        {
            EndSaving();
            if (revealSaved) Reveal(saved: true);
            return;
        }
        var elapsed = _savePulseClock.Elapsed.TotalMilliseconds;
        var remainder = (elapsed % _saveCycleMs) / _saveCycleMs;
        if (elapsed >= _saveCycleMs && remainder < 0.08)
        {
            EndSaving();
            if (revealSaved) Reveal(saved: true);
            return;
        }
        _saveTargetFinishMs = Math.Max(1.0, Math.Ceiling(elapsed / _saveCycleMs)) * _saveCycleMs;
        _finishingSave = true;
        _onSavePulseDone = () =>
        {
            EndSaving();
            if (revealSaved) Reveal(saved: true);
        };
        if (!_pulse.Enabled)
        {
            _pulse.Interval = 16;
            _pulse.Start();
        }
        Present();
    }

    internal void EndSaving()
    {
        _finishingSave = false;
        _onSavePulseDone = null;
        if (!_saving) return;
        _saving = false;
        _savePulseClock.Stop();
        _pulse.Interval = 50;
        if (!_appearance.IndicatorPulse && !_appearance.IndicatorWaveform && !InvertedStyle)
            StopPulse();
        Present();
    }

    internal void EndRecording()
    {
        _recording = false; _saving = false; _finishingSave = false; _onSavePulseDone = null; _savePulseClock.Stop(); _pulse.Interval = 50; _collapse.Stop(); _motion.Stop(); StopPulse(); ResetNotice(); Hide(); ReleaseSurface();_inverted.Dispose(); UpdateAccessibility();
    }
    private void ResetNotice()
    { _expansion = 0; _visualSize = new SizeF(95, 28.8f); _savedNotice = false; _saveBlend = 0; _saving = false; _finishingSave = false; _onSavePulseDone = null; _savePulseClock.Stop(); _pulse.Interval = 50; }
    private void UpdateAccessibility() => AccessibleName = _recording
        ? $"Bread Clip. {(_savedNotice ? "Clip saved" : "Recording")}. {_shortcut} saves a clip." : "Recording off";
    private double RenderScale
    {
        get
        {
            var extent = IndicatorGeometry.RotatedSize(405, 81.6f, _appearance.IndicatorRotation);
            return _monitor.Width <= 0 ? _appearance.IndicatorScale / 100d : Math.Min(_appearance.IndicatorScale / 100d,
                Math.Min(Math.Max(1, _monitor.Width - 2) * 96d / (extent.Width * DeviceDpi), Math.Max(1, _monitor.Height - 2) * 96d / (extent.Height * DeviceDpi)));
        }
    }
    private int CanvasWidth => Pixels(405);
    private int CanvasHeight => Pixels(81.6);
    private int Pixels(double value) => Math.Max(1, (int)Math.Round(value * DeviceDpi / 96.0 * RenderScale));
    private float PixelsF(float value) => (float)(value * DeviceDpi / 96f * RenderScale);
    private void StartPulse()
    {
        if (!_recording || !Visible || !CaptureExcluded || (!_saving && !UiMotion.Enabled && !_appearance.IndicatorWaveform && !InvertedStyle) || _pulse.Enabled || (!_saving && !_appearance.IndicatorPulse && !_appearance.IndicatorWaveform && !InvertedStyle)) return;
        _pulseLevel = 1; _pulseClock.Restart(); _pulse.Start();
    }
    private void StopPulse()
    { _pulse.Stop(); _pulseClock.Stop(); _pulseLevel = 1; Array.Clear(_wave);Array.Clear(_discordWave);_discordEnvelope=0; _waveEnvelope = 0; _waveAt = 0; }
    private RectangleF DotBounds()
    {
        var nameWidth = TextRenderer.MeasureText("Bread Clip", TitleFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        var compactX = CanvasWidth / 2f - PixelsF(_appearance.IndicatorWaveform?27:3.5f);
        var compactY = PixelsF(9 + (28.8f - 24) / 2);
        var expandedX = StatusTitleX(nameWidth) + nameWidth + PixelsF(9);
        var expandedY = PixelsF(18 + (81.6f - 68) / 2);
        var savedWidth = TextRenderer.MeasureText("Clip saved", SavedFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        var savedX = (CanvasWidth - savedWidth - PixelsF(16)) / 2;
        var savedY = (PixelsF(SavedNoticeSize.Height) - PixelsF(7)) / 2;
        expandedX += (savedX - expandedX) * (float)_saveBlend;
        expandedY += (savedY - expandedY) * (float)_saveBlend;
        return new RectangleF(compactX + (expandedX - compactX) * (float)_expansion,
            compactY + (expandedY - compactY) * (float)_expansion, PixelsF(7), PixelsF(7));
    }
    private float StatusTitleX(int nameWidth) => (CanvasWidth - nameWidth - PixelsF(24) -
        TextRenderer.MeasureText("Recording", TitleFont, Size.Empty, TextFormatFlags.NoPadding).Width) / 2f;
    private void DrawDot(Graphics graphics, int alpha = 255)
    {
        var bounds = DotBounds();
        if (_recording && !PixelStyle && _appearance.IndicatorVisual!=IndicatorVisual.Minimal)
        {
            var spread = PixelsF((float)(3 + 3 * _pulseLevel));
            var halo = RectangleF.Inflate(bounds, spread, spread);
            using var haloPath = new GraphicsPath(); haloPath.AddEllipse(halo);
            using var glow = new PathGradientBrush(haloPath)
            {
                CenterColor = Color.FromArgb(alpha * (60 + (int)(110 * _pulseLevel)) / 255, StatusColour),
                SurroundColors = [Color.FromArgb(0, StatusColour)]
            };
            graphics.FillPath(glow, haloPath);
        }
        var brightness = _recording ? 210 + (int)(45 * _pulseLevel) : 255;
        using var dot = new SolidBrush(Color.FromArgb(alpha * brightness / 255, _recording ? StatusColour : WindowTheme.Muted));
        if(PixelStyle)graphics.FillRectangle(dot,bounds);else graphics.FillEllipse(dot,bounds);
        if(InvertedStyle){using var rim=new Pen(IndicatorText==Color.White?Color.Black:Color.White,PixelsF(1));graphics.DrawEllipse(rim,bounds);}
    }
    private void AnimateTo(double target)
    {
        var from = _expansion;
        var sizeFrom = _visualSize;
        var sizeTo = target == 0 ? new SizeF(95, 28.8f) : _savedNotice ? SavedNoticeSize : new SizeF(405, 81.6f);
        var saveFrom = _saveBlend;
        var saveTo = _savedNotice ? 1 : 0;
        _motion.Start(target == 1 ? ExpandDuration : ContractDuration, progress =>
        {
            _expansion = from + (target - from) * progress;
            _visualSize = new SizeF((float)(sizeFrom.Width + (sizeTo.Width - sizeFrom.Width) * progress),
                (float)(sizeFrom.Height + (sizeTo.Height - sizeFrom.Height) * progress));
            _saveBlend = saveFrom + (saveTo - saveFrom) * progress;
            Present();
        }, () =>
        {
            if (target == 0) { ResetNotice(); UpdateAccessibility(); }
        });
    }
    private static double SmoothStep(double progress)
    { var t = Math.Clamp(progress, 0, 1); return t * t * (3 - 2 * t); }
    private void Place()
    {
        // Keep a single transparent canvas throughout the morph. Only its painted
        // silhouette changes; the HWND does not resize/reallocate between frames.
        var extent = IndicatorGeometry.RotatedSize(CanvasWidth, CanvasHeight, _appearance.IndicatorRotation);
        var width = _appearance.IndicatorRotation == 0 ? CanvasWidth : (int)Math.Ceiling(extent.Width) + 2;
        var height = _appearance.IndicatorRotation == 0 ? CanvasHeight : (int)Math.Ceiling(extent.Height) + 2;
        // NOACTIVATE avoids stealing focus during reveal, save and monitor changes.
        SetWindowPos(Handle, new nint(-1), _monitor.Left + (int)Math.Round(Math.Max(0, _monitor.Width - width) * _appearance.IndicatorX),
            _monitor.Top + (int)Math.Round(Math.Max(0, _monitor.Height - height) * _appearance.IndicatorY),
            width, height, 0x0010 | 0x0040); // SWP_NOACTIVATE | SWP_SHOWWINDOW
    }
    private GraphicsPath Shape(float inset = 0)
    {
        var bounds = VisualBounds; bounds.Inflate(-inset, -inset);
        return IndicatorGeometry.Shape(bounds, _appearance.IndicatorShape, _appearance.IndicatorVisual);
    }
    protected override void OnDpiChanged(DpiChangedEventArgs args) { base.OnDpiChanged(args); if (Visible) { Place(); Present(); } }
    protected override void OnVisibleChanged(EventArgs args)
    {
        base.OnVisibleChanged(args);
        if (_pulse is null || Disposing) return;
        if (Visible) { StartPulse(); Present(); } else StopPulse();
    }
    private void Present()
    {
        if (!Visible || !IsHandleCreated || !CaptureExcluded || Disposing) return;
        if (_recording)
        {
            _pulseLevel = _appearance.IndicatorPulse&&UiMotion.Enabled ? .5 + .5 * Math.Cos(_pulseClock.Elapsed.TotalSeconds * Math.PI * 2 / 2.2) : 1;
            SampleAudio();
        }
        try
        {
            EnsureSurface();
            DrawFrame(_surfaceGraphics!);
            _surfaceGraphics!.Flush(FlushIntention.Sync);
            var destination = Location; var size = ClientSize; var source = Point.Empty;
            var blend = new BlendFunction { Alpha = 255, Format = 1 }; // AC_SRC_OVER, AC_SRC_ALPHA
            if (!UpdateLayeredWindow(Handle, 0, ref destination, ref size, _surfaceDc, ref source, 0, ref blend, 2)) SurfaceFailed();
        }
        catch (Exception error) when (error is ExternalException or ArgumentException)
        { SurfaceFailed(error); }
    }
    private void EnsureSurface()
    {
        if (_surface?.Size == ClientSize) return;
        ReleaseSurface();
        try
        {
            _surfaceDc = CreateCompatibleDC(0);
            if (_surfaceDc == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            var info = new BitmapInfo { Size = (uint)Marshal.SizeOf<BitmapInfo>(), Width = ClientSize.Width,
                Height = -ClientSize.Height, Planes = 1, BitCount = 32 };
            _surfaceBitmap = CreateDIBSection(_surfaceDc, ref info, 0, out var bits, 0, 0);
            if (_surfaceBitmap == 0 || bits == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            _previousBitmap = SelectObject(_surfaceDc, _surfaceBitmap);
            if (_previousBitmap == 0 || _previousBitmap == new nint(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            _surface = new Bitmap(ClientSize.Width, ClientSize.Height, ClientSize.Width * 4, PixelFormat.Format32bppPArgb, bits);
            _surfaceGraphics = Graphics.FromImage(_surface);
        }
        catch { ReleaseSurface(); throw; }
    }
    private void ReleaseSurface()
    {
        _surfaceGraphics?.Dispose(); _surfaceGraphics = null;
        _surface?.Dispose(); _surface = null;
        if (_previousBitmap != 0 && _previousBitmap != new nint(-1)) SelectObject(_surfaceDc, _previousBitmap);
        if (_surfaceBitmap != 0) DeleteObject(_surfaceBitmap);
        if (_surfaceDc != 0) DeleteDC(_surfaceDc);
        _previousBitmap = _surfaceBitmap = _surfaceDc = 0;
    }
    private void SurfaceFailed(Exception? error = null)
    {
        error ??= new Win32Exception(Marshal.GetLastWin32Error(), "Could not present the recording indicator.");
        CaptureExcluded = false; StopPulse();
        Unavailable?.Invoke(error);
    }
    internal Bitmap RenderFrame()
    {
        // Background and symbols have independent alpha: reducing the tint must
        // not fade the recording dot, text or mascot along with it.
        var frame = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
        using var target = Graphics.FromImage(frame);
        DrawFrame(target);
        return frame;
    }
    private void DrawFrame(Graphics target)
    {
        target.ResetTransform(); target.ResetClip(); target.Clear(Color.Transparent);
        var state = target.Save();
        using var shape = Shape();
        using var transform = IndicatorGeometry.AlignedTransform(shape, ClientSize, _appearance.IndicatorRotation, _appearance.IndicatorX, _appearance.IndicatorY, cropTopEdge: true);
        target.Transform = transform;
        target.SmoothingMode = PixelStyle?SmoothingMode.None:SmoothingMode.AntiAlias;
        using(var surface = new SolidBrush(Color.FromArgb(SurfaceOpacity,BackColor)))target.FillPath(surface,shape);
        if(InvertedStyle&&!SystemInformation.HighContrast)
        {
            using var deviceShape=(GraphicsPath)shape.Clone();deviceShape.Transform(transform);
            var region=Rectangle.Ceiling(deviceShape.GetBounds());
            var image=_inverted.Sample(new Rectangle(Location,ClientSize),CaptureExcluded,region);
            if(image is not null){var drawing=target.Save();target.ResetTransform();target.SetClip(deviceShape,CombineMode.Intersect);target.DrawImageUnscaled(image,Point.Empty);target.Restore(drawing);}
        }
        DrawContent(target);
        target.Restore(state);
    }
    private void DrawIndicatorText(Graphics graphics,string text,Font font,Rectangle bounds,Color color,TextFormatFlags flags,bool transparentSurface=false)
    {
        if(InvertedStyle){var shadow=bounds;shadow.Offset(Pixels(1),Pixels(1));WindowTheme.DrawText(graphics,text,font,shadow,Color.FromArgb(color.A,color.R>128?Color.Black:Color.White),flags,transparentSurface:true);}
        WindowTheme.DrawText(graphics,text,font,bounds,color,flags,transparentSurface:true);
    }
    private void SampleAudio()
    {
        var now = Stopwatch.GetTimestamp();
        if (_waveAt != 0 && Stopwatch.GetElapsedTime(_waveAt, now).TotalMilliseconds < 25) return;
        var elapsed = _waveAt == 0 ? .05 : Math.Min(.25, Stopwatch.GetElapsedTime(_waveAt, now).TotalSeconds);
        Sample(_readAudioLevel(),_wave,ref _waveEnvelope);
        Sample(_readDiscordLevel(),_discordWave,ref _discordEnvelope);
        void Sample(float raw,float[] wave,ref float envelope)
        {
            var level=float.IsFinite(raw)?Math.Clamp(raw,0,1):0;
            var response=1-Math.Exp(-elapsed*(level>envelope?45:10));
            envelope+=(level-envelope)*(float)response;
            Array.Copy(wave,1,wave,0,wave.Length-1);wave[^1]=MathF.Sqrt(envelope);
        }
        _waveAt = now;
        AccessibleDescription=$"Microphone level {_waveEnvelope:P0}. Discord level {_discordEnvelope:P0}.";
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        using var frame = RenderFrame(); args.Graphics.DrawImageUnscaled(frame, Point.Empty);
    }
    private void DrawContent(Graphics graphics)
    {
        graphics.SmoothingMode = PixelStyle?SmoothingMode.None:SmoothingMode.AntiAlias;
        using var outline = Shape(.5f);
        using var edge = new Pen(Color.FromArgb(SystemInformation.HighContrast?255:_appearance.IndicatorOpacity==100?0:70,WindowTheme.BorderHover)); graphics.DrawPath(edge, outline);
        if (_saving && UiMotion.Enabled)
            DrawSaveBorderPulse(graphics);
        var state = graphics.Save();
        using var clip = Shape(2); graphics.SetClip(clip);
        var compactAlpha = (int)(255 * (1 - SmoothStep(_expansion / .45)));
        if (compactAlpha > 0 && _appearance.IndicatorWaveform)
        {
            DrawSource(_wave,WaveColour,14.9f);
            DrawSource(_discordWave,DiscordBrand.Blurple,14.9f);
            void DrawSource(float[] samples,Color colour,float y)
            {
                var center=CanvasWidth/2f;
                using var line=new Pen(Color.FromArgb(compactAlpha,colour),PixelsF(1.5f)){StartCap=LineCap.Round,EndCap=LineCap.Round};
                for(var index=0;index<samples.Length;index++)
                    _wavePoints[index]=new PointF(center+PixelsF(-10+index*3.4f),PixelsF(y)+PixelsF(7f)*samples[index]*(index%2==0?1:-1));
                if(InvertedStyle)
                {using var halo=new Pen(WindowTheme.Readable(colour),PixelsF(3));graphics.DrawCurve(halo,_wavePoints,.45f);}
                if(PixelStyle)
                {
                    var steps=new List<PointF>();
                    foreach(var point in _wavePoints)
                    {
                        var snapped=new PointF((float)Math.Round(point.X/2)*2,(float)Math.Round(point.Y/2)*2);
                        if(steps.Count>0)steps.Add(new(snapped.X,steps[^1].Y));steps.Add(snapped);
                    }
                    graphics.DrawLines(line,steps.ToArray());
                }
                else graphics.DrawCurve(line,_wavePoints,.45f);
            }
        }
        var details = SmoothStep((_expansion - .25) / .75);
        var alpha = (int)(255 * details * (1 - _saveBlend));
        if (alpha > 0)
        {
            var content = graphics.Save();
            // Fit the fading group inside the growing silhouette, so letters and
            // the mascot never emerge from a clipped left edge midway through.
            var scale = (float)TabBounds.Width / CanvasWidth;
            graphics.TranslateTransform((CanvasWidth - CanvasWidth * scale) / 2,
                (TabBounds.Height - CanvasHeight * scale) / 2 + (float)(4 * (1 - details) * DeviceDpi / 96.0));
            graphics.ScaleTransform(scale, scale);
            graphics.TranslateTransform(0, (Pixels(81.6) - Pixels(68)) / 2);
            var nameWidth = TextRenderer.MeasureText("Bread Clip", TitleFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            var titleX = (int)Math.Round(StatusTitleX(nameWidth));
            DrawIndicatorText(graphics, "Bread Clip", TitleFont,
                new Rectangle(titleX, Pixels(9), nameWidth, Pixels(25)), Color.FromArgb(alpha, IndicatorText), TextFormatFlags.VerticalCenter, transparentSurface: true);
            var statusX = titleX + nameWidth + Pixels(9);
            var messageBounds = new Rectangle(statusX + Pixels(15), Pixels(9), CanvasWidth - statusX - Pixels(28), Pixels(25));
            DrawIndicatorText(graphics, "Recording", TitleFont,
                messageBounds, Color.FromArgb(alpha, IndicatorText), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
            DrawIndicatorText(graphics, $"{_shortcut} · Save Clip", _detail,
                new Rectangle(Pixels(16), Pixels(36), CanvasWidth - Pixels(32), Pixels(22)), Color.FromArgb(alpha, IndicatorText), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter, transparentSurface: true);
            graphics.Restore(content);
        }
        var savedAlpha = (int)(255 * SmoothStep(_expansion) * _saveBlend);
        if (savedAlpha > 0)
        {
            var labelWidth = TextRenderer.MeasureText("Clip saved", SavedFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            var dot = DotBounds();
            var labelX = dot.Right + PixelsF(9);
            // Fade at a constant font size once the growing shape has room. Scaling
            // tiny glyphs every frame made the save text shimmer during expansion.
            savedAlpha = (int)(255 * SmoothStep((_expansion - .3) / .7) * _saveBlend);
            var label = graphics.Save();
            graphics.TranslateTransform(labelX, dot.Y + (dot.Height - PixelsF(34)) / 2);
            DrawIndicatorText(graphics, "Clip saved", SavedFont,
                new Rectangle(0, 0, labelWidth + Pixels(2), Pixels(34)), Color.FromArgb(savedAlpha, IndicatorText),
                TextFormatFlags.VerticalCenter, transparentSurface: true);
            graphics.Restore(label);
        }
        DrawDot(graphics);
        graphics.Restore(state);
    }

    internal void DrawSaveBorderPulse(Graphics graphics, double? progressOverride = null)
    {
        var themeColor = _appearance.Accent == 0xBEC6D2 && !_appearance.CustomBackground
            ? WindowTheme.Accent
            : AppearancePreferences.Colour(_appearance.Accent);
        var bounds = VisualBounds;
        bounds.Inflate(-PixelsF(0.75f), -PixelsF(0.75f));
        var (tracePath, closed) = IndicatorGeometry.BorderTracePath(bounds, _appearance.IndicatorShape, _appearance.IndicatorVisual);
        using var ownedTrace = tracePath;
        ownedTrace.Flatten(null, 0.35f);
        var pts = ownedTrace.PathPoints;
        if (pts.Length < 2) return;

        // Build cumulative segment lengths along the trace path (include closing segment for Pill)
        var segCount = closed ? pts.Length : pts.Length - 1;
        var lengths = new float[segCount];
        var total = 0f;
        for (var i = 0; i < segCount; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = MathF.Sqrt(dx * dx + dy * dy);
            lengths[i] = len;
            total += len;
        }
        if (total < 4f) return;

        var clipState = graphics.Save();
        using var outerClip = Shape();
        graphics.SetClip(outerClip, CombineMode.Intersect);
        graphics.SmoothingMode = PixelStyle ? SmoothingMode.None : SmoothingMode.AntiAlias;

        // Subtle base rim tint along the active sides while saving
        using (var baseRim = new Pen(Color.FromArgb(36, themeColor), PixelsF(1.4f))
               { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            graphics.DrawPath(baseRim, ownedTrace);
        }

        // Comet head sweeps smoothly along the border timed to the estimated save duration
        var phase = progressOverride ?? ((_savePulseClock.Elapsed.TotalMilliseconds / Math.Max(200.0, _saveCycleMs)) % 1.0);
        var trailLen = total * (closed ? 0.36f : 0.42f);
        var headDist = closed
            ? (float)(phase * total)
            : (float)(phase * (total + trailLen));

        const int slices = 24;
        var coreTint = Color.FromArgb(255,
            Math.Min(255, themeColor.R + (int)Math.Round((255 - themeColor.R) * 0.30f)),
            Math.Min(255, themeColor.G + (int)Math.Round((255 - themeColor.G) * 0.30f)),
            Math.Min(255, themeColor.B + (int)Math.Round((255 - themeColor.B) * 0.30f)));

        PointF SampleAt(float dist)
        {
            var d = Math.Clamp(dist, 0f, total);
            var acc = 0f;
            for (var i = 0; i < segCount; i++)
            {
                var l = lengths[i];
                if (acc + l >= d || i == segCount - 1)
                {
                    var t = l <= 1e-4f ? 0f : Math.Clamp((d - acc) / l, 0f, 1f);
                    var p0 = pts[i];
                    var p1 = pts[(i + 1) % pts.Length];
                    return new PointF(p0.X + (p1.X - p0.X) * t, p0.Y + (p1.Y - p0.Y) * t);
                }
                acc += l;
            }
            return pts[pts.Length - 1];
        }

        for (var s = 0; s < slices; s++)
        {
            var u0 = s / (float)slices;
            var u1 = (s + 1) / (float)slices;
            var uMid = (u0 + u1) * 0.5f; // 0 = tail end, 1 = leading head
            var d0 = headDist - (1f - u0) * trailLen;
            var d1 = headDist - (1f - u1) * trailLen;
            if (closed)
            {
                d0 = (d0 % total + total) % total;
                d1 = (d1 % total + total) % total;
                if (Math.Abs(d1 - d0) > total * 0.5f) continue;
            }
            else
            {
                if (d1 <= 0f || d0 >= total) continue;
                d0 = Math.Max(0f, d0);
                d1 = Math.Min(total, d1);
                if (d1 <= d0) continue;
            }

            var pA = SampleAt(d0);
            var pB = SampleAt(d1);
            var intensity = uMid * uMid;

            var glowA = Math.Clamp((int)Math.Round(135f * intensity), 0, 145);
            if (glowA > 4)
            {
                using var glowPen = new Pen(Color.FromArgb(glowA, themeColor), PixelsF(5.0f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                graphics.DrawLine(glowPen, pA, pB);
            }

            var mainA = Math.Clamp((int)Math.Round(245f * MathF.Pow(uMid, 1.35f)), 0, 250);
            if (mainA > 6)
            {
                using var mainPen = new Pen(Color.FromArgb(mainA, themeColor), PixelsF(2.4f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                graphics.DrawLine(mainPen, pA, pB);
            }

            if (uMid > 0.72f)
            {
                var tipA = Math.Clamp((int)Math.Round(225f * ((uMid - 0.72f) / 0.28f)), 0, 235);
                using var tipPen = new Pen(Color.FromArgb(tipA, coreTint), PixelsF(1.1f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                graphics.DrawLine(tipPen, pA, pB);
            }
        }

        graphics.Restore(clipState);
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = new nint(-1); return; } // HTTRANSPARENT
        if (message.Msg == 0x21) { message.Result = new nint(3); return; } // MA_NOACTIVATE
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _pulse.Stop(); _pulse.Dispose(); _pulseClock.Stop(); _collapse.Dispose(); _motion.Dispose(); ReleaseSurface(); _inverted.Dispose();_pixelTitle.Dispose();_pixelSaved.Dispose();_title.Dispose(); _savedText.Dispose(); _detail.Dispose(); }
        base.Dispose(disposing);
    }
}



