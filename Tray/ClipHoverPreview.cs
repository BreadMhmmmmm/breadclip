using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

namespace InstantReplay.Tray;

// One muted Media Foundation preview decoder per window. Uses the exact same
// IMFSourceReader + EnableAdvancedVideoProcessing -> RGB32 pipeline as
// ClipMediaAnalysis.Thumbnail so hover playback matches thumbnail colour,
// gamma and contrast identically (0.0000 shift) with zero WPF/EVR overhead.
internal sealed class ClipHoverPreview : IDisposable
{
    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Point point);
    internal static bool PointerOver(Control owner)
    {
        var target = Control.FromChildHandle(WindowFromPoint(Cursor.Position));
        return target == owner || target is not null && owner.Contains(target);
    }

    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 25 };
    private readonly Action<string, Exception> _log;
    private readonly object _frameLock = new();
    private Control? _owner;
    private SavedClip? _clip;
    private Func<bool>? _hovered;
    private Func<Rectangle>? _repaintBounds;
    private CancellationTokenSource? _decodeCts;
    private Task? _decodeTask;
    private byte[]? _stagingBytes;
    private int _stagingWidth, _stagingHeight;
    private long _stagingPositionTicks;
    private long _durationTicks;
    private long _pendingSeekTicks = -1;
    private bool _stagingReady;
    private Exception? _stagingError;
    private int _generation;
    private Bitmap? _frame;
    private long _requestedAt, _firstFrameAt, _currentPositionTicks;
    private bool _failedClip, _disposed;
    private Task _presentation = Task.CompletedTask;

    internal bool IsMuted => true;
    internal TimeSpan NaturalDuration => TimeSpan.FromTicks(Interlocked.Read(ref _durationTicks));
    internal void DeferUntil(Task presentation) { Stop(); _presentation = presentation; }

    internal ClipHoverPreview(Action<string, Exception> log)
    {
        _log = log;
        _clock.Tick += (_, _) => Tick();
    }

    internal bool IsFor(Control owner, SavedClip clip) => ReferenceEquals(_owner, owner) && _clip == clip;
    internal TimeSpan PositionFor(SavedClip clip) => _clip?.Path == clip.Path && _firstFrameAt != 0
        ? TimeSpan.FromTicks(Interlocked.Read(ref _currentPositionTicks)) : TimeSpan.Zero;
    internal Bitmap? CopyFrameFor(SavedClip clip) => _clip?.Path == clip.Path && _firstFrameAt != 0 && _frame is not null
        ? new Bitmap(_frame) : null;
    internal void SeekForTest(TimeSpan position) => Interlocked.Exchange(ref _pendingSeekTicks, Math.Max(0, position.Ticks));

    internal void Hover(Control owner, SavedClip clip, Func<bool> hovered, Func<Rectangle>? repaintBounds = null)
    {
        if (_disposed || IsFor(owner, clip)) return;
        Stop();
        if (!owner.Visible || !owner.Enabled) return;
        _owner = owner; _clip = clip; _hovered = hovered; _repaintBounds = repaintBounds;
        _requestedAt = Stopwatch.GetTimestamp();
        _clock.Start();
    }

    private bool StillHovered() => _owner is { IsDisposed: false, Visible: true, Enabled: true } &&
        _owner.FindForm() is { WindowState: not FormWindowState.Minimized } && _hovered?.Invoke() == true;

    private void Tick()
    {
        if (!StillHovered()) { Stop(); return; }
        if (_failedClip) return;
        if (!_presentation.IsCompleted) { _requestedAt = Stopwatch.GetTimestamp(); return; }
        try
        {
            if (_decodeCts is null)
            {
                // Avoid starting decoders while the pointer merely crosses cards.
                if (Stopwatch.GetElapsedTime(_requestedAt).TotalMilliseconds >= 200) StartDecode();
                return;
            }

            Exception? error = null;
            var hasFrame = false;
            int width = 0, height = 0;
            long posTicks = 0;
            lock (_frameLock)
            {
                if (_stagingError is not null) { error = _stagingError; _stagingError = null; }
                else if (_stagingReady && _stagingBytes is not null)
                {
                    width = _stagingWidth; height = _stagingHeight; posTicks = _stagingPositionTicks;
                    if (_frame is null || _frame.Width != width || _frame.Height != height)
                    {
                        _frame?.Dispose();
                        _frame = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                    }
                    var data = _frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                    try
                    {
                        var rowBytes = width * 4;
                        if (data.Stride == rowBytes) Marshal.Copy(_stagingBytes, 0, data.Scan0, _stagingBytes.Length);
                        else
                        {
                            for (var y = 0; y < height; y++)
                                Marshal.Copy(_stagingBytes, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
                        }
                    }
                    finally { _frame.UnlockBits(data); }
                    _stagingReady = false;
                    hasFrame = true;
                }
            }

            if (error is not null) { Fail(error); return; }
            if (hasFrame)
            {
                Interlocked.Exchange(ref _currentPositionTicks, posTicks);
                if (_firstFrameAt == 0) _firstFrameAt = Stopwatch.GetTimestamp();
                Repaint();
            }
        }
        catch (Exception error) { Fail(error); }
    }

    private void StartDecode()
    {
        var path = _clip!.Path;
        var targetWidth = Math.Clamp(_repaintBounds?.Invoke().Width ?? 360, 320, 640);
        var cts = new CancellationTokenSource();
        var gen = ++_generation;
        _decodeCts = cts;
        Interlocked.Exchange(ref _pendingSeekTicks, -1);
        _decodeTask = Task.Run(() => DecodeLoop(path, targetWidth, gen, cts.Token));
    }

    private void DecodeLoop(string path, int maxWidth, int generation, CancellationToken token)
    {
        try
        {
            using var runtime = new MediaFoundationRuntime();
            using var attributes = MediaFactory.MFCreateAttributes(1);
            attributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, 1u).CheckError();
            using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
            using var nativeType = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
            var size = nativeType.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            var natW = (int)(size >> 32);
            var natH = (int)(uint)size;
            if (natW is <= 0 or > 32768 || natH is <= 0 or > 32768)
                throw new InvalidDataException("The clip has no playable video.");
            var durationTicks = checked((long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
                new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a"))));
            Interlocked.Exchange(ref _durationTicks, Math.Max(0, durationTicks));

            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);

            var scale = Math.Min(1d, Math.Min(maxWidth / (double)natW, 640d / natH));
            var width = Math.Max(2, (int)(natW * scale) & ~1);
            var height = Math.Max(2, (int)(natH * scale) & ~1);
            using var output = MediaFactory.MFCreateMediaType();
            output.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            output.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
            MediaFactory.MFSetAttributeSize(output, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height).CheckError();
            reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, output);
            using var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
            var stride = width * 4;
            try { stride = unchecked((int)current.GetUInt32(MediaTypeAttributeKeys.DefaultStride)); }
            catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36E6)) { }

            var rowBytes = width * 4;
            var totalBytes = rowBytes * height;
            var localBuf = new byte[totalBytes];
            reader.SetCurrentPosition(0);

            long wallBase = 0;
            long ptsBase = 0;
            long lastPresentedWall = 0;
            long skipUntilPts = -1;

            while (!token.IsCancellationRequested)
            {
                var seekTo = Interlocked.Exchange(ref _pendingSeekTicks, -1);
                if (seekTo >= 0)
                {
                    reader.SetCurrentPosition(seekTo);
                    skipUntilPts = seekTo;
                    wallBase = 0;
                    lastPresentedWall = 0;
                }

                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out var sampleTime);
                if (token.IsCancellationRequested) break;
                if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("The hover preview could not decode the clip.");
                if ((flags & SourceReaderFlag.EndOfStream) != 0)
                {
                    reader.SetCurrentPosition(0);
                    skipUntilPts = -1;
                    wallBase = 0;
                    lastPresentedWall = 0;
                    continue;
                }
                if (sample is null) continue;
                if (skipUntilPts >= 0 && sampleTime < skipUntilPts) continue;
                skipUntilPts = -1;

                var now = Stopwatch.GetTimestamp();
                if (wallBase == 0) { wallBase = now; ptsBase = sampleTime; }
                else
                {
                    var targetMs = (sampleTime - ptsBase) / (double)TimeSpan.TicksPerMillisecond;
                    var elapsedMs = Stopwatch.GetElapsedTime(wallBase, now).TotalMilliseconds;
                    var waitMs = targetMs - elapsedMs;
                    if (waitMs > 2)
                    {
                        if (token.WaitHandle.WaitOne((int)Math.Min(waitMs, 250))) break;
                        now = Stopwatch.GetTimestamp();
                    }
                }

                // Cap staging copies to ~33 FPS while keeping 60/120/240 FPS clips at exact 1x real-time speed.
                if (lastPresentedWall != 0 && Stopwatch.GetElapsedTime(lastPresentedWall, now).TotalMilliseconds < 30)
                    continue;
                lastPresentedWall = now;

                using var buffer = sample.ConvertToContiguousBuffer();
                buffer.Lock(out var pointer, out _, out var length);
                try
                {
                    if (Math.Abs((long)stride) < rowBytes || Math.Abs((long)stride) * height > length)
                        throw new InvalidDataException("The hover preview frame has an invalid pixel layout.");
                    var absStride = Math.Abs(stride);
                    for (var y = 0; y < height; y++)
                        Marshal.Copy(pointer + (stride >= 0 ? y : height - 1 - y) * absStride, localBuf, y * rowBytes, rowBytes);
                }
                finally { buffer.Unlock(); }

                lock (_frameLock)
                {
                    if (generation != _generation || token.IsCancellationRequested) break;
                    if (_stagingBytes is null || _stagingBytes.Length != totalBytes) _stagingBytes = new byte[totalBytes];
                    Buffer.BlockCopy(localBuf, 0, _stagingBytes, 0, totalBytes);
                    _stagingWidth = width;
                    _stagingHeight = height;
                    _stagingPositionTicks = Math.Max(0, sampleTime);
                    _stagingReady = true;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (token.IsCancellationRequested) return;
            lock (_frameLock)
            {
                if (generation == _generation) _stagingError = error;
            }
        }
    }

    internal bool Draw(Graphics graphics, Control owner, SavedClip clip, Rectangle bounds, bool cover)
    {
        if (!IsFor(owner, clip) || _frame is null || _firstFrameAt == 0) return false;
        cover &= _frame.Width >= _frame.Height;
        var scale = cover ? Math.Max(bounds.Width / (double)_frame.Width, bounds.Height / (double)_frame.Height)
            : Math.Min(bounds.Width / (double)_frame.Width, bounds.Height / (double)_frame.Height);
        var width = Math.Max(1, (int)(_frame.Width * scale)); var height = Math.Max(1, (int)(_frame.Height * scale));
        var destination = new Rectangle(bounds.X + (bounds.Width - width) / 2,
            cover ? bounds.Y : bounds.Y + (bounds.Height - height) / 2, width, height);
        var paint = graphics.Save();
        graphics.InterpolationMode = InterpolationMode.Bilinear; graphics.PixelOffsetMode = PixelOffsetMode.Half;
        var opacity = UiMotion.Enabled ? Math.Min(1, Stopwatch.GetElapsedTime(_firstFrameAt).TotalMilliseconds / 120) : 1;
        if (opacity >= 1) graphics.DrawImage(_frame, destination);
        else
        {
            using var attributes = new ImageAttributes(); attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)opacity });
            graphics.DrawImage(_frame, destination, 0, 0, _frame.Width, _frame.Height, GraphicsUnit.Pixel, attributes);
        }
        graphics.Restore(paint);
        return true;
    }

    private void ClosePlayer()
    {
        _generation++;
        var cts = _decodeCts; _decodeCts = null;
        var task = _decodeTask; _decodeTask = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
            try { task?.Wait(400); } catch { }
            cts.Dispose();
        }
        lock (_frameLock)
        {
            _stagingBytes = null;
            _stagingReady = false;
            _stagingError = null;
            _stagingWidth = _stagingHeight = 0;
        }
        Interlocked.Exchange(ref _currentPositionTicks, 0);
        Interlocked.Exchange(ref _durationTicks, 0);
        _frame?.Dispose(); _frame = null; _firstFrameAt = 0;
    }

    private void Fail(Exception error)
    {
        _clock.Stop();
        try { ClosePlayer(); } finally { _failedClip = true; Repaint(); }
        _log("clip_hover_preview_failed", error);
    }

    internal void Stop(Control? owner = null)
    {
        if (_disposed) return;
        if (owner is not null && !ReferenceEquals(_owner, owner)) return;
        _clock.Stop();
        Repaint();
        _owner = null; _clip = null; _hovered = null; _repaintBounds = null; _failedClip = false;
        ClosePlayer();
    }

    private void Repaint()
    { if (_owner is { IsDisposed: false }) _owner.Invalidate(_repaintBounds?.Invoke() ?? _owner.ClientRectangle); }

    public void Dispose() { if (_disposed) return; Stop(); _clock.Dispose(); _disposed = true; }
}
