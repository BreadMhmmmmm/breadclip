using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

// Test-only tool (no production code). Presents distinct frames with a flip-model swap chain
// and measures WGC delivery across: (a) current MinUpdateInterval vs TimeSpan.Zero,
// (b) pool depth 3 vs 5 when the consumer holds 3 frames (simulating _heldFrame + lookahead + encode).
internal static class HighRefreshProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string deviceName, int modeNum, ref DEVMODE devMode);

    private static uint GetRefreshHz(string deviceName)
    {
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        return EnumDisplaySettingsW(deviceName, -1, ref dm) ? dm.dmDisplayFrequency : 0;
    }

    internal static Task RunAsync(string directory, int cap, double seconds)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory)) throw new IOException("Choose a fresh evidence directory.");
        Directory.CreateDirectory(directory);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                var displays = Displays.Enumerate();
                foreach (var d in displays)
                    Console.WriteLine($"Display {d.Name} (primary={d.IsPrimary}): {d.Width}x{d.Height} @ {GetRefreshHz(d.Name)} Hz");
                // Pick the highest-refresh display (prefer non-primary if tied).
                var display = displays.OrderByDescending(d => GetRefreshHz(d.Name)).ThenBy(d => d.IsPrimary ? 1 : 0).First();
                // BREADCLIP_PROBE=primary or secondary, with "-full" to cover the whole screen.
                var choice = Environment.GetEnvironmentVariable("BREADCLIP_PROBE") ?? "";
                if (choice.StartsWith("primary")) display = displays.First(d => d.IsPrimary);
                if (choice.StartsWith("secondary")) display = displays.First(d => !d.IsPrimary);
                var screen = Screen.AllScreens.Single(s => s.DeviceName == display.Name);
                using var form = new Form
                {
                    Text = "Bread Clip high-refresh probe", FormBorderStyle = FormBorderStyle.None, TopMost = true,
                    StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                    Bounds = choice.EndsWith("-full") ? screen.Bounds : new Rectangle(screen.Bounds.X + 40, screen.Bounds.Y + 40, 640, 360)
                };
                form.Shown += async (_, _) =>
                {
                    try { await MeasureAsync(form, display, directory, cap, seconds); }
                    catch (Exception error) { failure = error; }
                    finally { form.Close(); }
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(60 + seconds * 8));
    }

    private static async Task MeasureAsync(Form form, Display display, string directory, int cap, double seconds)
    {
        var hz = GetRefreshHz(display.Name);
        using var presenter = new Presenter(form.Handle, form.ClientSize.Width, form.ClientSize.Height);
        presenter.Start();
        await Task.Delay(800);
        var b0 = presenter.Count; var bc = Stopwatch.StartNew();
        await Task.Delay(1500);
        var stimulusFps = (presenter.Count - b0) / bc.Elapsed.TotalSeconds;
        Console.WriteLine($"Target {display.Name} ({hz} Hz): stimulus presents {stimulusFps:F1}/s (cap {cap}).");

        var results = new List<object>();
        // Compare production default pool (now 5 at >60 FPS, 4 at <=60 FPS) vs legacy pool=3 at hold=3
        foreach (var (label, setZero, poolOverride, hold) in new[]
        {
            ("prod-default-hold0", false, 0, 0),
            ("no-interval-hold0", true, 0, 0),
            ("prod-default-hold3", false, 0, 3),
            ("legacy-pool3-hold3", false, 3, 3),
        })
        {
            using var device = new CaptureDevice();
            var stats = new RecorderStats();
            using var capture = new WgcDisplayCapture(device.Device, display, stats, new JsonLog(TextWriter.Null), cap);
            var session = (GraphicsCaptureSession)typeof(WgcDisplayCapture).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!;
            if (setZero) CaptureSessionInterop.SetUpdateInterval(session, TimeSpan.Zero);
            var effective = CaptureSessionInterop.GetUpdateInterval(session);
            var poolBuffers = poolOverride > 0 ? poolOverride : WgcDisplayCapture.FramePoolBufferCount(cap);
            if (poolOverride > 0)
            {
                var pool = (Direct3D11CaptureFramePool)typeof(WgcDisplayCapture).GetField("_pool", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!;
                pool.Recreate(device.Device, DirectXPixelFormat.B8G8R8A8UIntNormalized, poolOverride, new Windows.Graphics.SizeInt32(display.Width, display.Height));
            }
            var held = new Queue<CapturedFrame>();
            var admitted = 0;
            var presentsBefore = presenter.Count;
            var clock = Stopwatch.StartNew();
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            capture.Start();
            try
            {
                await foreach (var frame in capture.Frames.ReadAllAsync(stop.Token))
                {
                    admitted++;
                    held.Enqueue(frame);
                    while (held.Count > hold) held.Dequeue().Dispose();
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally
            {
                var elapsed = clock.Elapsed.TotalSeconds;
                capture.Stop();
                while (held.Count > 0) held.Dequeue().Dispose();
                var presents = presenter.Count - presentsBefore;
                var delivered = (long)typeof(RecorderStats).GetField("_captured", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stats)!;
                var rateDrops = (long)typeof(RecorderStats).GetField("_rateDrops", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stats)!;
                var queueDrops = (long)typeof(RecorderStats).GetField("_queueDrops", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stats)!;
                results.Add(new
                {
                    label, intervalMs = effective?.TotalMilliseconds, poolBuffers, hold,
                    presentedFps = presents / elapsed, wgcDeliveredFps = delivered / elapsed,
                    admittedFps = admitted / elapsed, rateDrops, queueDrops
                });
                Console.WriteLine($"{label,-18} int={effective?.TotalMilliseconds:F3}ms pool={poolBuffers} hold={hold}: pres={presents / elapsed:F1}/s, WGC={delivered / elapsed:F1}/s, adm={admitted / elapsed:F1}/s (rateDrop={rateDrops}, qDrop={queueDrops})");
            }
        }
        // The whole recorder against the same stimulus, for each quality. The clips are deleted.
        foreach (var quality in new[] { InstantReplay.Poc.Encoding.RecordingQuality.Balanced, InstantReplay.Poc.Encoding.RecordingQuality.High })
        {
            var clips = Directory.CreateDirectory(Path.Combine(directory, "recording-" + quality)).FullName;
            var stats = new RecorderStats();
            await using var recording = await InstantReplay.Poc.RollingSession.StartAsync(display, clips, new JsonLog(TextWriter.Null), stats, cap, quality: quality);
            await Task.Delay(7000);
            var saved = await recording.SaveAsync(TimeSpan.FromSeconds(30)); await recording.StopAsync();
            try { RecordingCadenceProbe.Run(saved.Path, clips); stats.Print(saved.Path, recording.EncoderDescription); }
            finally { File.Delete(saved.Path); }
        }
        presenter.Stop();
        File.WriteAllText(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(
            new { display = display.Name, hz, stimulusFps, cap, results }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class Presenter : IDisposable
    {
        private readonly ID3D11Device _device;
        private readonly ID3D11DeviceContext _context;
        private readonly IDXGISwapChain1 _swap;
        private readonly ID3D11RenderTargetView _view;
        private readonly Thread _thread;
        private volatile bool _stop;
        private long _count;
        internal long Count => Interlocked.Read(ref _count);

        internal Presenter(nint window, int width, int height)
        {
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null, out _device!, out _context!).CheckError();
            using var dxgi = _device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            _swap = factory.CreateSwapChainForHwnd(_device, window, new SwapChainDescription1
            {
                Width = (uint)width, Height = (uint)height, Format = Format.B8G8R8A8_UNorm, BufferCount = 3,
                BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0),
                SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore
            });
            using var buffer = _swap.GetBuffer<ID3D11Texture2D>(0);
            _view = _device.CreateRenderTargetView(buffer);
            _thread = new Thread(Loop) { IsBackground = true, Name = "HighRefreshProbe.Present" };
        }

        internal void Start() => _thread.Start();
        internal void Stop() { _stop = true; _thread.Join(); }

        private void Loop()
        {
            var phase = false;
            // Two nearly equal greys: every frame is distinct without a visible flicker.
            while (!_stop)
            {
                phase = !phase;
                _context.ClearRenderTargetView(_view, phase ? new Color4(0.20f, 0.20f, 0.22f, 1f) : new Color4(0.22f, 0.20f, 0.20f, 1f));
                _swap.Present(1, PresentFlags.None);
                Interlocked.Increment(ref _count);
            }
        }

        public void Dispose()
        {
            _stop = true;
            if (_thread.IsAlive) _thread.Join();
            _view.Dispose(); _swap.Dispose(); _context.Dispose(); _device.Dispose();
        }
    }
}
