using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace InstantReplay.Tray;

internal enum ResizeMotionKind { Spring, Snap }

internal enum RegionContentMode { TopLeft, Centered, AspectFit, Stretch, Split, Tile, Timeline }

internal readonly record struct ResizeRegion(
    string Key,
    Rectangle Bounds,
    float Radius,
    System.Drawing.Color Surface,
    RegionContentMode Mode = RegionContentMode.TopLeft,
    int ZOrder = 0,
    bool DrawBorder = false,
    Rectangle? MediaSubRect = null,
    bool SampleInteriorColor = false);

// GPU-accelerated shared-element FLIP overlay for window resize state changes.
// Captures BOTH Before and After snapshots + individual per-widget bounds and drives
// every element along an independent continuous trajectory using near-critically
// damped Apple spring physics (stiffness = 380, damping = 39, mass = 1).
internal sealed class WindowResizeAnimator : Control
{
    private readonly record struct AnimatedPair(
        ResizeRegion BeforeAnim,
        ResizeRegion BeforeSrc,
        ResizeRegion After,
        System.Drawing.Color ResolvedSurface,
        bool IsEntering,
        bool IsLeaving);

    private ID2D1Factory? _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1Bitmap? _beforeBitmap, _afterBitmap;
    private ID2D1Layer? _layer;
    private ID2D1SolidColorBrush? _surfaceBrush, _borderBrush;
    private bool _d2dFailed;

    private TransitionSurface? _beforeSurface, _afterSurface;
    private AnimatedPair[] _pairs = [];
    private double _pos, _vel, _stiffness = 380.0, _damping = 39.0;
    private const double Mass = 1.0, MaxSubstepSeconds = 0.002;
    private UiFrameClock? _frames;
    private long _startedTicks, _lastTick;
    private int _frameIndex;
    private TaskCompletionSource? _done;
    private ResizeMotionKind _kind;
    private readonly List<double> _frameGaps = [];

    internal bool Running => _frames is not null;
    internal Task Completion => _done?.Task ?? Task.CompletedTask;
    internal string LastMetricsSummary { get; private set; } = "idle";
    internal Action<int, double, ResizeRegion[], Bitmap>? DebugFrameCaptured;

    internal WindowResizeAnimator()
    {
        Name = "WindowResizeOverlay";
        TabStop = false;
        Visible = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    internal bool Start(
        ResizeMotionKind kind,
        IReadOnlyList<ResizeRegion> before,
        IReadOnlyList<ResizeRegion> after,
        TransitionSurface? beforeSurface,
        TransitionSurface afterSurface,
        bool allowVelocityCarry = true)
    {
        if (!UiMotion.Enabled || Parent is not { ClientSize: { Width: >= 2, Height: >= 2 } parentSize })
        {
            beforeSurface?.Dispose();
            afterSurface.Dispose();
            return false;
        }
        Bounds = new Rectangle(Point.Empty, parentSize);
        if (!IsHandleCreated) CreateControl();

        var beforeMaxRight = 0;
        var beforeMaxBottom = 0;
        var sidebarBeforeRight = 0;
        var dockBeforeBottom = 96;
        foreach (var r in before)
        {
            beforeMaxRight = Math.Max(beforeMaxRight, r.Bounds.Right);
            beforeMaxBottom = Math.Max(beforeMaxBottom, r.Bounds.Bottom);
            if (r.Key == "sidebar-bg") sidebarBeforeRight = r.Bounds.Right;
            if (r.Key.StartsWith("dock-", StringComparison.Ordinal)) dockBeforeBottom = Math.Max(dockBeforeBottom, r.Bounds.Bottom);
        }
        var sidebarAfterRight = sidebarBeforeRight;
        foreach (var r in after)
        {
            if (r.Key == "sidebar-bg") sidebarAfterRight = r.Bounds.Right;
        }

        ResizeRegion MapBeforeToViewport(ResizeRegion b)
        {
            var bounds = b.Bounds;
            var isSidebar = b.Key == "sidebar-bg" || b.Key == "sidebar-brand" || b.Key.StartsWith("nav-", StringComparison.Ordinal);
            var isFixedLeftLabel = b.Key is "header-title" or "dock-title" or "home-clips-heading" or "dock-record" or "dock-estimate";
            if (!isSidebar && !isFixedLeftLabel && b.Key != "status" && beforeMaxRight > parentSize.Width && bounds.X >= Math.Max(32, sidebarBeforeRight - 8))
            {
                // Compress content excess into [sidebarBeforeRight .. parentSize.Width - 10] so
                // expanding/shrinking widgets never start behind sidebar-brand or off the right edge.
                var originX = Math.Min(sidebarBeforeRight, Math.Max(sidebarAfterRight, parentSize.Width / 4));
                var availBefore = Math.Max(1, beforeMaxRight - sidebarBeforeRight);
                var availAfter = Math.Max(1, parentSize.Width - originX - 10);
                var sx = availAfter / (double)availBefore;
                var x = originX + (int)Math.Round((bounds.X - sidebarBeforeRight) * sx);
                var w = Math.Max(Math.Min(bounds.Width, 32), (int)Math.Round(bounds.Width * sx));
                if (x + w > parentSize.Width - 6) w = Math.Max(20, parentSize.Width - 6 - x);
                bounds = new Rectangle(x, bounds.Y, w, bounds.Height);
            }
            if (beforeMaxBottom > parentSize.Height && bounds.Y >= Math.Max(96, dockBeforeBottom - 12) &&
                !b.Key.StartsWith("dock-", StringComparison.Ordinal) && b.Key != "sidebar-bg" && b.Key != "status")
            {
                var floorY = Math.Min(dockBeforeBottom + 6, Math.Max(96, parentSize.Height / 2));
                var availBeforeY = Math.Max(1, beforeMaxBottom - floorY);
                var availAfterY = Math.Max(1, parentSize.Height - floorY - 10);
                var sy = availAfterY / (double)availBeforeY;
                var y = floorY + (int)Math.Round((bounds.Y - floorY) * sy);
                var h = Math.Max(Math.Min(bounds.Height, 24), (int)Math.Round(bounds.Height * sy));
                if (y + h > parentSize.Height - 4) h = Math.Max(18, parentSize.Height - 4 - y);
                bounds = new Rectangle(bounds.X, y, bounds.Width, h);
            }
            else if (b.Key == "status" && bounds.Bottom > parentSize.Height)
            {
                bounds = new Rectangle(bounds.X, Math.Max(0, parentSize.Height - bounds.Height), Math.Min(bounds.Width, parentSize.Width), bounds.Height);
            }
            else if (b.Key == "sidebar-bg")
            {
                bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Min(bounds.Height, parentSize.Height));
            }
            return b with { Bounds = bounds };
        }

        var beforeMap = new Dictionary<string, ResizeRegion>(before.Count, StringComparer.Ordinal);
        foreach (var region in before) beforeMap[region.Key] = region;

        var seenKeys = new HashSet<string>(after.Count, StringComparer.Ordinal);
        var list = new List<AnimatedPair>(after.Count + 8);
        foreach (var dest in after)
        {
            seenKeys.Add(dest.Key);
            var hadBefore = beforeMap.TryGetValue(dest.Key, out var src);
            if (!hadBefore) src = dest;
            var srcAnim = hadBefore ? MapBeforeToViewport(src) : dest;
            var fill = ResolveSurfaceColor(dest, afterSurface, src, beforeSurface);
            list.Add(new AnimatedPair(srcAnim, src, dest, fill, IsEntering: !hadBefore, IsLeaving: false));
        }

        // Smoothly fade out items that existed in Before (such as clip cards scrolled out of a smaller viewport)
        if (beforeSurface is not null)
        {
            foreach (var old in before)
            {
                if (seenKeys.Contains(old.Key)) continue;
                var oldAnim = MapBeforeToViewport(old);
                var fill = ResolveSurfaceColor(old, beforeSurface, old, null);
                list.Add(new AnimatedPair(oldAnim, old, oldAnim with { ZOrder = old.ZOrder - 1 }, fill, IsEntering: false, IsLeaving: true));
            }
        }

        if (list.Count == 0)
        {
            beforeSurface?.Dispose();
            afterSurface.Dispose();
            return false;
        }

        list.Sort(static (a, b) => a.After.ZOrder.CompareTo(b.After.ZOrder));

        var wasRunning = Running;
        var carryVel = allowVelocityCarry && wasRunning ? Math.Clamp(_vel * 0.20, 0.0, 1.5) : 0.0;

        StopClock();
        ReleaseSurfaces();
        _beforeSurface = beforeSurface;
        _afterSurface = afterSurface;
        _pairs = list.ToArray();
        _kind = kind;
        (_stiffness, _damping) = kind == ResizeMotionKind.Spring ? (380.0, 39.0) : (460.0, 43.0);
        _pos = 0.0;
        _vel = carryVel;
        _frameIndex = 0;
        _frameGaps.Clear();
        _startedTicks = Stopwatch.GetTimestamp();
        _lastTick = _startedTicks;
        _done ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_d2dFailed) EnsureD2D();
        if (!_d2dFailed && _target is not null)
        {
            try
            {
                if (_target.PixelSize.Width != parentSize.Width || _target.PixelSize.Height != parentSize.Height)
                    _target.Resize(new(parentSize.Width, parentSize.Height));
                var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore);
                var props = new BitmapProperties(format);
                _afterBitmap = _target.CreateBitmap(new(afterSurface.Width, afterSurface.Height), afterSurface.Bits, (uint)(afterSurface.Width * 4), props);
                if (beforeSurface is not null)
                    _beforeBitmap = _target.CreateBitmap(new(beforeSurface.Width, beforeSurface.Height), beforeSurface.Bits, (uint)(beforeSurface.Width * 4), props);
            }
            catch (SharpGen.Runtime.SharpGenException)
            {
                DisposeD2D();
                _d2dFailed = true;
            }
        }

        _frames = UiFrameClock.Current;
        _frames.Subscribe(OnClockTick, interactive: true, highRefresh: true);
        return true;
    }

    internal void UpdateTargets(IReadOnlyList<ResizeRegion> after, TransitionSurface afterSurface, ResizeMotionKind kind = ResizeMotionKind.Snap)
    {
        var current = CurrentRegions();
        TransitionSurface? currentShot = null;
        if (Visible && IsHandleCreated)
            currentShot = UiTransition.Snapshot(this, includeVideo: true);
        Start(kind, current, after, currentShot ?? _beforeSurface, afterSurface, allowVelocityCarry: true);
        if (!Visible && Running) ShowNow();
    }

    private static System.Drawing.Color ResolveSurfaceColor(ResizeRegion primary, TransitionSurface? primarySurface, ResizeRegion fallback, TransitionSurface? fallbackSurface)
    {
        if (primary.SampleInteriorColor && primarySurface is not null)
        {
            var sx = Math.Clamp(primary.Bounds.X + primary.Bounds.Width / 2, 0, primarySurface.Width - 1);
            var sy = Math.Clamp(primary.Bounds.Y + Math.Min(10, Math.Max(2, primary.Bounds.Height / 6)), 0, primarySurface.Height - 1);
            var bgra = Marshal.ReadInt32(primarySurface.Bits, (sy * primarySurface.Width + sx) * 4);
            return System.Drawing.Color.FromArgb(255, (bgra >> 16) & 0xFF, (bgra >> 8) & 0xFF, bgra & 0xFF);
        }
        if (fallback.SampleInteriorColor && fallbackSurface is not null)
        {
            var sx = Math.Clamp(fallback.Bounds.X + fallback.Bounds.Width / 2, 0, fallbackSurface.Width - 1);
            var sy = Math.Clamp(fallback.Bounds.Y + Math.Min(10, Math.Max(2, fallback.Bounds.Height / 6)), 0, fallbackSurface.Height - 1);
            var bgra = Marshal.ReadInt32(fallbackSurface.Bits, (sy * fallbackSurface.Width + sx) * 4);
            return System.Drawing.Color.FromArgb(255, (bgra >> 16) & 0xFF, (bgra >> 8) & 0xFF, bgra & 0xFF);
        }
        return primary.Surface;
    }

    internal void ShowNow()
    {
        if (!Visible) Visible = true;
        BringToFront();
        RenderFrame();
    }

    internal ResizeRegion[] CurrentRegions()
    {
        var t = Math.Clamp(_pos, 0.0, 1.0);
        var active = _pairs.Where(static p => !p.IsLeaving).ToArray();
        var result = new ResizeRegion[active.Length];
        for (var i = 0; i < active.Length; i++)
        {
            var pair = active[i];
            var cur = Interpolate(pair.BeforeAnim.Bounds, pair.After.Bounds, t);
            var rad = (float)(pair.BeforeAnim.Radius + (pair.After.Radius - pair.BeforeAnim.Radius) * t);
            result[i] = pair.After with { Bounds = cur, Radius = rad };
        }
        return result;
    }

    internal void Cancel()
    {
        StopClock();
        _pos = 0;
        _vel = 0;
        FinishOverlay();
    }

    private void OnClockTick()
    {
        var now = Stopwatch.GetTimestamp();
        var rawDt = _lastTick == 0 ? 0.008 : (now - _lastTick) / (double)Stopwatch.Frequency;
        if (_lastTick != 0) _frameGaps.Add(rawDt * 1000.0);
        _lastTick = now;

        var dt = Math.Clamp(rawDt, 0.001, 0.034);
        var substeps = Math.Max(1, (int)Math.Ceiling(dt / MaxSubstepSeconds));
        var h = dt / substeps;
        for (var i = 0; i < substeps; i++)
        {
            var accel = (-_stiffness * (_pos - 1.0) - _damping * _vel) / Mass;
            _vel += accel * h;
            _pos += _vel * h;
        }

        if (Math.Abs(1.0 - _pos) < 0.008 && Math.Abs(_vel) < 0.06)
        {
            _pos = 1.0;
            _vel = 0.0;
            StopClock();
            RecordMetrics();
            FinishOverlay();
            return;
        }

        if (Visible) RenderFrame();
    }

    private void FinishOverlay()
    {
        if (Visible) Visible = false;
        ReleaseSurfaces();
        _pairs = [];
        var done = _done;
        _done = null;
        done?.TrySetResult();
    }

    private void RecordMetrics()
    {
        var totalMs = (_lastTick - _startedTicks) * 1000.0 / Stopwatch.Frequency;
        if (_frameGaps.Count == 0)
        {
            LastMetricsSummary = $"{_kind}: 0f {totalMs:0.0}ms";
            return;
        }
        var sorted = _frameGaps.Order().ToArray();
        var median = sorted[sorted.Length / 2];
        var p95 = sorted[(int)(sorted.Length * 0.95)];
        var max = sorted[^1];
        LastMetricsSummary = $"{_kind}: {sorted.Length}f med={median:0.0}ms p95={p95:0.0}ms max={max:0.0}ms tot={totalMs:0.0}ms";
    }

    private static Rectangle Interpolate(Rectangle a, Rectangle b, double t)
    {
        static int Lerp(int x, int y, double k) => (int)Math.Round(x + (y - x) * k);
        return new Rectangle(
            Lerp(a.X, b.X, t),
            Lerp(a.Y, b.Y, t),
            Math.Max(1, Lerp(a.Width, b.Width, t)),
            Math.Max(1, Lerp(a.Height, b.Height, t)));
    }

    private static float SmoothFadeOut(double t, double start, double end)
    {
        if (t <= start) return 1f;
        if (t >= end) return 0f;
        var u = (float)((t - start) / (end - start));
        return 1f - u * u * (3f - 2f * u);
    }

    private static float SmoothFadeIn(double t, double start, double end)
    {
        if (t <= start) return 0f;
        if (t >= end) return 1f;
        var u = (float)((t - start) / (end - start));
        return u * u * (3f - 2f * u);
    }

    private void RenderFrame()
    {
        var rendered = false;
        if (!_d2dFailed && _target is not null && _afterBitmap is not null)
            rendered = DrawD2D();

        if (!rendered)
        {
            Invalidate();
            Update();
        }

        if (DebugFrameCaptured is { } hook && ClientSize.Width >= 2 && ClientSize.Height >= 2 && _afterSurface is not null)
        {
            using var frameBmp = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(frameBmp)) PaintGdi(g);
            var elapsedMs = (_lastTick - _startedTicks) * 1000.0 / Stopwatch.Frequency;
            hook(_frameIndex++, elapsedMs, CurrentRegions(), frameBmp);
        }
    }

    private void EnsureD2D()
    {
        if (_target is not null || !IsHandleCreated) return;
        try
        {
            _factory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);
            var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore);
            _target = _factory.CreateHwndRenderTarget(
                new RenderTargetProperties(RenderTargetType.Default, format, 96, 96, RenderTargetUsage.None, FeatureLevel.Default),
                new HwndRenderTargetProperties { Hwnd = Handle, PixelSize = new(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)), PresentOptions = PresentOptions.Immediately });
            _surfaceBrush = _target.CreateSolidColorBrush(new Color4(0, 0, 0, 1));
            var border = WindowTheme.Border;
            _borderBrush = _target.CreateSolidColorBrush(new Color4(border.R / 255f, border.G / 255f, border.B / 255f, 1));
            _layer = _target.CreateLayer();
        }
        catch
        {
            DisposeD2D();
            _d2dFailed = true;
        }
    }

    private static RawRectF Raw(RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);
    private static Color4 ToColor4(System.Drawing.Color c, float alpha = 1f) => new(c.R / 255f, c.G / 255f, c.B / 255f, alpha);

    private bool DrawD2D()
    {
        try
        {
            var target = _target!;
            var afterBmp = _afterBitmap!;
            var beforeBmp = _beforeBitmap;
            if (ClientSize.Width < 1 || ClientSize.Height < 1) return true;
            if (target.PixelSize.Width != ClientSize.Width || target.PixelSize.Height != ClientSize.Height)
                target.Resize(new(ClientSize.Width, ClientSize.Height));

            var border = WindowTheme.Border;
            var t = Math.Clamp(_pos, 0.0, 1.0);

            target.BeginDraw();
            target.Clear(ToColor4(WindowTheme.Background));

            for (var i = 0; i < _pairs.Length; i++)
            {
                var pair = _pairs[i];
                var before = pair.BeforeAnim;
                var beforeSrc = pair.BeforeSrc;
                var after = pair.After;
                var pairAlpha = pair.IsLeaving
                    ? SmoothFadeOut(t, 0.0, 0.28)
                    : pair.IsEntering
                        ? SmoothFadeIn(t, 0.25, 0.65)
                        : 1f;
                if (pairAlpha <= 0.01f) continue;

                var cur = pair.IsLeaving ? before.Bounds : pair.IsEntering ? after.Bounds : Interpolate(before.Bounds, after.Bounds, t);
                var radius = (float)(before.Radius + (after.Radius - before.Radius) * t);

                if (radius > 0.5f || pairAlpha < 0.999f)
                {
                    var rf = new RectangleF(cur.X, cur.Y, cur.Width, cur.Height);
                    if (radius > 0.5f)
                    {
                        using var mask = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(rf, radius, radius));
                        target.PushLayer(new LayerParameters
                        {
                            ContentBounds = Raw(rf),
                            GeometricMask = mask,
                            MaskAntialiasMode = AntialiasMode.PerPrimitive,
                            MaskTransform = Matrix3x2.Identity,
                            Opacity = pairAlpha
                        }, _layer!);
                    }
                    else
                    {
                        target.PushLayer(new LayerParameters
                        {
                            ContentBounds = Raw(rf),
                            GeometricMask = null,
                            MaskTransform = Matrix3x2.Identity,
                            Opacity = pairAlpha
                        }, _layer!);
                    }
                }
                else
                {
                    target.PushAxisAlignedClip(Raw(cur), AntialiasMode.Aliased);
                }

                _surfaceBrush!.Color = ToColor4(pair.ResolvedSurface);
                target.FillRectangle(new RectangleF(cur.X, cur.Y, cur.Width, cur.Height), _surfaceBrush);

                if (pair.IsLeaving)
                {
                    if (beforeBmp is not null)
                        DrawTopLeftD2D(target, beforeBmp, beforeSrc.Bounds, cur, 1f, before.DrawBorder ? 3 : 0);
                }
                else if (pair.IsEntering)
                {
                    DrawTopLeftD2D(target, afterBmp, after.Bounds, cur, 1f, after.DrawBorder ? 3 : 0);
                }
                else
                {
                    switch (after.Mode)
                    {
                        case RegionContentMode.Stretch:
                            break;
                        case RegionContentMode.Centered:
                            DrawCenteredPairD2D(target, beforeBmp, afterBmp, beforeSrc, after, cur, t, radius);
                            break;
                        case RegionContentMode.AspectFit:
                            DrawAspectFitPairD2D(target, beforeBmp, afterBmp, beforeSrc, after, cur, t);
                            break;
                        default:
                            DrawTopLeftPairD2D(target, beforeBmp, afterBmp, beforeSrc, after, cur, t);
                            break;
                    }
                }

                if (radius > 0.5f || pairAlpha < 0.999f)
                    target.PopLayer();
                else
                    target.PopAxisAlignedClip();

                if (after.DrawBorder && radius > 0.5f)
                {
                    _borderBrush!.Color = ToColor4(border, pairAlpha);
                    var edge = new RectangleF(cur.X + 0.5f, cur.Y + 0.5f, Math.Max(1, cur.Width - 1), Math.Max(1, cur.Height - 1));
                    target.DrawRoundedRectangle(new RoundedRectangle(edge, radius, radius), _borderBrush, 1f);
                }
            }

            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            DisposeD2D();
            return false;
        }
    }

    private static void DrawTopLeftPairD2D(ID2D1HwndRenderTarget target, ID2D1Bitmap? beforeBmp, ID2D1Bitmap afterBmp, ResizeRegion before, ResizeRegion after, Rectangle cur, double t)
    {
        var pad = after.DrawBorder ? 3 : 0;
        var sameShape = Math.Abs(before.Bounds.Width - after.Bounds.Width) <= 24 && Math.Abs(before.Bounds.Height - after.Bounds.Height) <= 24;
        if (sameShape || beforeBmp is null || t >= 0.14)
            DrawTopLeftD2D(target, afterBmp, after.Bounds, cur, 1f, pad);
        else
            DrawTopLeftD2D(target, beforeBmp, before.Bounds, cur, 1f, before.DrawBorder ? 3 : 0);
    }

    private static void DrawTopLeftD2D(ID2D1HwndRenderTarget target, ID2D1Bitmap bitmap, Rectangle srcBounds, Rectangle cur, float alpha, int pad)
    {
        var sx = srcBounds.X + pad;
        var sy = srcBounds.Y + pad;
        var maxW = Math.Min(srcBounds.Width - pad * 2, cur.Width - pad);
        var maxH = Math.Min(srcBounds.Height - pad * 2, cur.Height - pad);
        var w = Math.Min(maxW, bitmap.PixelSize.Width - sx);
        var h = Math.Min(maxH, bitmap.PixelSize.Height - sy);
        if (w <= 0 || h <= 0) return;
        target.DrawBitmap(bitmap, Raw(new RectangleF(cur.X + pad, cur.Y + pad, w, h)), alpha, BitmapInterpolationMode.NearestNeighbor, Raw(new RectangleF(sx, sy, w, h)));
    }

    private static void DrawCenteredPairD2D(ID2D1HwndRenderTarget target, ID2D1Bitmap? beforeBmp, ID2D1Bitmap afterBmp, ResizeRegion before, ResizeRegion after, Rectangle cur, double t, float radius)
    {
        var pad = (after.DrawBorder || radius >= 10f) ? 4 : 0;
        if (beforeBmp is null || (cur.Width >= 60 && cur.Height >= 28) || t >= 0.14)
            DrawCenteredD2D(target, afterBmp, after.Bounds, cur, 1f, pad);
        else
            DrawCenteredD2D(target, beforeBmp, before.Bounds, cur, 1f, (before.DrawBorder || before.Radius >= 10f) ? 4 : 0);
    }

    private static void DrawCenteredD2D(ID2D1HwndRenderTarget target, ID2D1Bitmap bitmap, Rectangle srcBounds, Rectangle cur, float alpha, int pad)
    {
        var innerW = Math.Max(1, srcBounds.Width - pad * 2);
        var innerH = Math.Max(1, srcBounds.Height - pad * 2);
        var cropW = Math.Min(innerW, Math.Max(1, cur.Width - pad * 2));
        var cropH = Math.Min(innerH, Math.Max(1, cur.Height - pad * 2));
        var sx = Math.Clamp(srcBounds.X + (srcBounds.Width - cropW) / 2, 0, Math.Max(0, bitmap.PixelSize.Width - cropW));
        var sy = Math.Clamp(srcBounds.Y + (srcBounds.Height - cropH) / 2, 0, Math.Max(0, bitmap.PixelSize.Height - cropH));
        var dx = cur.X + (cur.Width - cropW) / 2f;
        var dy = cur.Y + (cur.Height - cropH) / 2f;
        target.DrawBitmap(bitmap, Raw(new RectangleF(dx, dy, cropW, cropH)), alpha, BitmapInterpolationMode.NearestNeighbor, Raw(new RectangleF(sx, sy, cropW, cropH)));
    }

    private static void DrawAspectFitPairD2D(ID2D1HwndRenderTarget target, ID2D1Bitmap? beforeBmp, ID2D1Bitmap afterBmp, ResizeRegion before, ResizeRegion after, Rectangle cur, double t)
    {
        if (after.MediaSubRect is not { Width: > 1, Height: > 1 } vid)
        {
            DrawTopLeftPairD2D(target, beforeBmp, afterBmp, before, after, cur, t);
            return;
        }
        var previewAfter = after.Bounds;
        var topChrome = Math.Max(0, vid.Top - previewAfter.Top);
        var bottomChrome = Math.Max(0, previewAfter.Bottom - vid.Bottom);
        var sidePad = Math.Max(0, vid.Left - previewAfter.Left);

        if (topChrome > 0)
        {
            var w = Math.Min(previewAfter.Width, afterBmp.PixelSize.Width - previewAfter.X);
            if (w > 0)
                target.DrawBitmap(afterBmp, Raw(new RectangleF(cur.X, cur.Y, w, topChrome)), 1f, BitmapInterpolationMode.NearestNeighbor, Raw(new RectangleF(previewAfter.X, previewAfter.Y, w, topChrome)));
        }
        if (bottomChrome > 0)
        {
            var srcY = previewAfter.Bottom - bottomChrome;
            var w = Math.Min(previewAfter.Width, cur.Width);
            var h = Math.Min(bottomChrome, afterBmp.PixelSize.Height - srcY);
            if (w > 0 && h > 0)
                target.DrawBitmap(afterBmp, Raw(new RectangleF(cur.X, cur.Bottom - bottomChrome, w, h)), 1f, BitmapInterpolationMode.NearestNeighbor, Raw(new RectangleF(previewAfter.X, srcY, w, h)));
        }

        var roomW = Math.Max(1, cur.Width - sidePad * 2);
        var roomH = Math.Max(1, cur.Height - topChrome - bottomChrome);
        var scale = Math.Min(roomW / (float)vid.Width, roomH / (float)vid.Height);
        var drawW = vid.Width * scale;
        var drawH = vid.Height * scale;
        var drawX = cur.X + (cur.Width - drawW) / 2f;
        var drawY = cur.Y + topChrome + (roomH - drawH) / 2f;
        target.DrawBitmap(afterBmp, Raw(new RectangleF(drawX, drawY, drawW, drawH)), 1f, BitmapInterpolationMode.Linear, Raw(vid));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (!_d2dFailed && _target is not null && _afterBitmap is not null) return;
        WindowTheme.ClearCanvas(e.Graphics, WindowTheme.Background);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!_d2dFailed && _target is not null && _afterBitmap is not null && DrawD2D()) return;
        PaintGdi(e.Graphics);
    }

    private void PaintGdi(Graphics g)
    {
        if (_afterSurface is null) return;
        g.Clear(WindowTheme.Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = Math.Clamp(_pos, 0.0, 1.0);
        for (var i = 0; i < _pairs.Length; i++)
        {
            var pair = _pairs[i];
            var before = pair.BeforeAnim;
            var beforeSrc = pair.BeforeSrc;
            var after = pair.After;
            var pairAlpha = pair.IsLeaving
                ? SmoothFadeOut(t, 0.0, 0.28)
                : pair.IsEntering
                    ? SmoothFadeIn(t, 0.25, 0.65)
                    : 1f;
            if (pairAlpha <= 0.01f) continue;

            var cur = pair.IsLeaving ? before.Bounds : pair.IsEntering ? after.Bounds : Interpolate(before.Bounds, after.Bounds, t);
            var radius = (float)(before.Radius + (after.Radius - before.Radius) * t);

            var state = g.Save();
            if (radius > 0.5f)
            {
                using var path = WindowTheme.Round(cur, radius);
                g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
            }
            else
            {
                g.SetClip(cur, System.Drawing.Drawing2D.CombineMode.Intersect);
            }

            using (var fill = new SolidBrush(System.Drawing.Color.FromArgb((int)Math.Round(255 * pairAlpha), pair.ResolvedSurface)))
                g.FillRectangle(fill, cur);

            if (pair.IsLeaving)
            {
                if (_beforeSurface is not null)
                    DrawTopLeftGdi(g, _beforeSurface.Image, beforeSrc.Bounds, cur, pairAlpha, before.DrawBorder ? 3 : 0);
            }
            else if (pair.IsEntering)
            {
                DrawTopLeftGdi(g, _afterSurface.Image, after.Bounds, cur, pairAlpha, after.DrawBorder ? 3 : 0);
            }
            else
            {
                switch (after.Mode)
                {
                    case RegionContentMode.Stretch:
                        break;
                    case RegionContentMode.Centered:
                    {
                        var pad = (after.DrawBorder || radius >= 10f) ? 4 : 0;
                        if (_beforeSurface is null || (cur.Width >= 60 && cur.Height >= 28) || t >= 0.14)
                            DrawCenteredGdi(g, _afterSurface.Image, after.Bounds, cur, pairAlpha, pad);
                        else
                            DrawCenteredGdi(g, _beforeSurface.Image, beforeSrc.Bounds, cur, pairAlpha, (beforeSrc.DrawBorder || beforeSrc.Radius >= 10f) ? 4 : 0);
                        break;
                    }
                    case RegionContentMode.AspectFit:
                    {
                        if (after.MediaSubRect is { Width: > 1, Height: > 1 } vid)
                            DrawAspectFitGdi(g, _afterSurface.Image, after.Bounds, vid, cur);
                        else
                            DrawTopLeftGdi(g, _afterSurface.Image, after.Bounds, cur, 1f, after.DrawBorder ? 3 : 0);
                        break;
                    }
                    default:
                    {
                        var pad = after.DrawBorder ? 3 : 0;
                        var sameShape = Math.Abs(beforeSrc.Bounds.Width - after.Bounds.Width) <= 24 && Math.Abs(beforeSrc.Bounds.Height - after.Bounds.Height) <= 24;
                        if (sameShape || _beforeSurface is null || t >= 0.14)
                            DrawTopLeftGdi(g, _afterSurface.Image, after.Bounds, cur, 1f, pad);
                        else
                            DrawTopLeftGdi(g, _beforeSurface.Image, beforeSrc.Bounds, cur, 1f, beforeSrc.DrawBorder ? 3 : 0);
                        break;
                    }
                }
            }

            g.Restore(state);

            if (after.DrawBorder && radius > 0.5f)
            {
                var edge = new RectangleF(cur.X + 0.5f, cur.Y + 0.5f, Math.Max(1, cur.Width - 1), Math.Max(1, cur.Height - 1));
                using var outline = WindowTheme.Round(edge, radius);
                using var pen = new Pen(System.Drawing.Color.FromArgb((int)Math.Round(255 * pairAlpha), WindowTheme.Border), 1f);
                g.DrawPath(pen, outline);
            }
        }
    }

    private static void DrawImageAlphaGdi(Graphics g, Image image, RectangleF dest, RectangleF src, float alpha)
    {
        if (alpha >= 0.99f)
        {
            g.DrawImage(image, dest, src, GraphicsUnit.Pixel);
            return;
        }
        using var attrs = new System.Drawing.Imaging.ImageAttributes();
        attrs.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha });
        g.DrawImage(image, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
    }

    private static void DrawTopLeftGdi(Graphics g, Image image, Rectangle srcBounds, Rectangle cur, float alpha, int pad)
    {
        var sx = srcBounds.X + pad;
        var sy = srcBounds.Y + pad;
        var w = Math.Min(Math.Min(srcBounds.Width - pad * 2, cur.Width - pad), image.Width - sx);
        var h = Math.Min(Math.Min(srcBounds.Height - pad * 2, cur.Height - pad), image.Height - sy);
        if (w <= 0 || h <= 0) return;
        DrawImageAlphaGdi(g, image, new RectangleF(cur.X + pad, cur.Y + pad, w, h), new RectangleF(sx, sy, w, h), alpha);
    }

    private static void DrawCenteredGdi(Graphics g, Image image, Rectangle srcBounds, Rectangle cur, float alpha, int pad)
    {
        var innerW = Math.Max(1, srcBounds.Width - pad * 2);
        var innerH = Math.Max(1, srcBounds.Height - pad * 2);
        var cropW = Math.Min(innerW, Math.Max(1, cur.Width - pad * 2));
        var cropH = Math.Min(innerH, Math.Max(1, cur.Height - pad * 2));
        var sx = Math.Clamp(srcBounds.X + (srcBounds.Width - cropW) / 2, 0, Math.Max(0, image.Width - cropW));
        var sy = Math.Clamp(srcBounds.Y + (srcBounds.Height - cropH) / 2, 0, Math.Max(0, image.Height - cropH));
        var dx = cur.X + (cur.Width - cropW) / 2f;
        var dy = cur.Y + (cur.Height - cropH) / 2f;
        DrawImageAlphaGdi(g, image, new RectangleF(dx, dy, cropW, cropH), new RectangleF(sx, sy, cropW, cropH), alpha);
    }

    private static void DrawAspectFitGdi(Graphics g, Image image, Rectangle previewAfter, Rectangle vid, Rectangle cur)
    {
        var topChrome = Math.Max(0, vid.Top - previewAfter.Top);
        var bottomChrome = Math.Max(0, previewAfter.Bottom - vid.Bottom);
        var sidePad = Math.Max(0, vid.Left - previewAfter.Left);
        if (topChrome > 0)
            g.DrawImage(image, new RectangleF(cur.X, cur.Y, previewAfter.Width, topChrome), new RectangleF(previewAfter.X, previewAfter.Y, previewAfter.Width, topChrome), GraphicsUnit.Pixel);
        if (bottomChrome > 0)
            g.DrawImage(image, new RectangleF(cur.X, cur.Bottom - bottomChrome, Math.Min(previewAfter.Width, cur.Width), bottomChrome), new RectangleF(previewAfter.X, previewAfter.Bottom - bottomChrome, Math.Min(previewAfter.Width, cur.Width), bottomChrome), GraphicsUnit.Pixel);

        var roomW = Math.Max(1, cur.Width - sidePad * 2);
        var roomH = Math.Max(1, cur.Height - topChrome - bottomChrome);
        var scale = Math.Min(roomW / (float)vid.Width, roomH / (float)vid.Height);
        var drawW = vid.Width * scale;
        var drawH = vid.Height * scale;
        var drawX = cur.X + (cur.Width - drawW) / 2f;
        var drawY = cur.Y + topChrome + (roomH - drawH) / 2f;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
        g.DrawImage(image, new RectangleF(drawX, drawY, drawW, drawH), vid, GraphicsUnit.Pixel);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_target is not null && ClientSize.Width > 0 && ClientSize.Height > 0)
        {
            try { _target.Resize(new(ClientSize.Width, ClientSize.Height)); }
            catch (SharpGen.Runtime.SharpGenException) { DisposeD2D(); }
        }
    }

    private void StopClock()
    {
        var frames = _frames;
        _frames = null;
        frames?.Unsubscribe(OnClockTick);
    }

    private void ReleaseSurfaces()
    {
        _beforeBitmap?.Dispose(); _beforeBitmap = null;
        _afterBitmap?.Dispose(); _afterBitmap = null;
        _beforeSurface?.Dispose(); _beforeSurface = null;
        _afterSurface?.Dispose(); _afterSurface = null;
    }

    private void DisposeD2D()
    {
        _beforeBitmap?.Dispose(); _beforeBitmap = null;
        _afterBitmap?.Dispose(); _afterBitmap = null;
        _layer?.Dispose(); _layer = null;
        _surfaceBrush?.Dispose(); _surfaceBrush = null;
        _borderBrush?.Dispose(); _borderBrush = null;
        _target?.Dispose(); _target = null;
        _factory?.Dispose(); _factory = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopClock();
            ReleaseSurfaces();
            DisposeD2D();
        }
        base.Dispose(disposing);
    }
}
