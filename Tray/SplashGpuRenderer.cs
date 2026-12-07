using System.Drawing.Imaging;
using System.Numerics;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace InstantReplay.Tray;

// Hardware-accelerated Direct2D compositor for the full-screen Clip-Led Stagger reveal.
// Uploads immutable frame bitmaps once and composites at high refresh with PresentOptions.Immediately.
internal sealed class SplashGpuRenderer : IDisposable
{
    private ID2D1Factory? _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1Bitmap? _rawDesktop;
    private ID2D1Bitmap? _frostedBackdrop;
    private ID2D1Bitmap? _app;
    private ID2D1Bitmap? _wordmark;
    private ID2D1Bitmap? _clip;
    private ID2D1SolidColorBrush? _canvasBrush;
    private ID2D1SolidColorBrush? _shellBrush;
    private ID2D1SolidColorBrush? _settleBrush;
    private ID2D1SolidColorBrush? _rimBrush;
    private ID2D1Layer? _layer;
    private readonly int _width;
    private readonly int _height;
    private readonly Color4 _canvasColor;
    private readonly RawRectF _clipSrc;
    private readonly float _accentAlpha;

    internal SplashGpuRenderer(
        nint hwnd,
        int width,
        int height,
        Bitmap? rawDesktop,
        Bitmap? frostedBackdrop,
        TransitionSurface app,
        Bitmap wordmarkSprite,
        Bitmap clipSprite)
    {
        _width = width;
        _height = height;
        try
        {
            _factory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);
            var ignoreFormat = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore);
            var premulFormat = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
            _target = _factory.CreateHwndRenderTarget(
                new RenderTargetProperties(RenderTargetType.Default, ignoreFormat, 96, 96, RenderTargetUsage.None, Vortice.Direct2D1.FeatureLevel.Default),
                new HwndRenderTargetProperties { Hwnd = hwnd, PixelSize = new(width, height), PresentOptions = PresentOptions.Immediately });

            var bg = WindowTheme.Background;
            var shell = WindowTheme.Shell;
            _canvasColor = new Color4(bg.R / 255f, bg.G / 255f, bg.B / 255f, 1f);
            _canvasBrush = _target.CreateSolidColorBrush(_canvasColor);
            _settleBrush = _target.CreateSolidColorBrush(_canvasColor);
            _shellBrush = _target.CreateSolidColorBrush(new Color4(shell.R / 255f, shell.G / 255f, shell.B / 255f, 1f));
            _rimBrush = _target.CreateSolidColorBrush(new Color4(1f, 1f, 1f, (WindowTheme.Light ? 52 : 36) / 255f));
            _layer = _target.CreateLayer();

            _app = _target.CreateBitmap(new(app.Width, app.Height), app.Bits, (uint)(app.Width * 4), new BitmapProperties(ignoreFormat));
            if (rawDesktop is not null)
                _rawDesktop = UploadBitmap(rawDesktop, ignoreFormat, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            if (frostedBackdrop is not null)
                _frostedBackdrop = UploadBitmap(frostedBackdrop, premulFormat, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);

            _wordmark = UploadBitmap(wordmarkSprite, premulFormat, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _clip = UploadBitmap(clipSprite, premulFormat, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _clipSrc = new RawRectF(1f, 1f, clipSprite.Width - 1f, clipSprite.Height - 1f);
            _accentAlpha = LaunchArtwork.ResolveAccentColor().A / 255f;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private ID2D1Bitmap UploadBitmap(Bitmap bitmap, Vortice.DCommon.PixelFormat d2dFormat, System.Drawing.Imaging.PixelFormat lockFormat)
    {
        var bits = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, lockFormat);
        try
        {
            return _target!.CreateBitmap(new(bitmap.Width, bitmap.Height), bits.Scan0, (uint)bits.Stride, new BitmapProperties(d2dFormat));
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
    }

    internal bool Render(
        RectangleF box,
        RectangleF intro,
        Rectangle appSource,
        LaunchRevealRegions? regions,
        double growth,
        double transitionTime,
        float dpiScale)
    {
        var target = _target;
        var factory = _factory;
        if (target is null || factory is null) return false;
        try
        {
            target.BeginDraw();
            var settleWindow = SplashTimeline.FrostedSettleDuration;
            var fullSolid = transitionTime >= settleWindow && growth >= 0.985;
            var radius = (float)(24.0 * (1.0 - growth) + 8.0 * growth);
            var fullDest = new RawRectF(0f, 0f, _width, _height);
            var boxRect = new RawRectF(box.Left, box.Top, box.Right, box.Bottom);

            if (fullSolid)
            {
                target.Clear(_canvasColor);
            }
            else
            {
                if (_rawDesktop is not null)
                    target.DrawBitmap(_rawDesktop, fullDest, 1f, BitmapInterpolationMode.Linear, null);
                else
                    target.Clear(_canvasColor);
            }

            ID2D1RoundedRectangleGeometry? shape = null;
            if (!fullSolid)
            {
                shape = factory.CreateRoundedRectangleGeometry(new RoundedRectangle(box, radius, radius));
                target.PushLayer(new LayerParameters
                {
                    ContentBounds = new RawRectF(box.Left - 1f, box.Top - 1f, box.Right + 1f, box.Bottom + 1f),
                    GeometricMask = shape,
                    MaskAntialiasMode = AntialiasMode.PerPrimitive,
                    MaskTransform = Matrix3x2.Identity,
                    Opacity = 1f
                }, _layer!);

                if (_frostedBackdrop is not null && transitionTime < settleWindow)
                {
                    target.DrawBitmap(_frostedBackdrop, fullDest, 1f, BitmapInterpolationMode.Linear, null);
                    if (transitionTime >= SplashTimeline.RevealStart)
                    {
                        var settle = (float)MotionTokens.PageGlideEase(Math.Clamp((transitionTime - SplashTimeline.RevealStart) / settleWindow, 0.0, 1.0));
                        _settleBrush!.Opacity = settle;
                        target.FillRectangle(boxRect, _settleBrush);
                    }
                }
                else
                {
                    target.FillRectangle(boxRect, _canvasBrush!);
                }
            }

            var u = Math.Clamp(transitionTime / SplashTimeline.RevealDuration, 0.0, 1.0);
            var wordFade = 1f - (float)(1.0 - Math.Pow(1.0 - Math.Clamp(u / 0.25, 0.0, 1.0), 3.0));
            if (wordFade > 0.005f && _wordmark is not null)
            {
                target.DrawBitmap(_wordmark, new RawRectF(intro.Left, intro.Top, intro.Right, intro.Bottom), wordFade, BitmapInterpolationMode.Linear, null);
            }

            if (_app is not null && transitionTime >= SplashTimeline.RevealStart)
            {
                if (transitionTime >= SplashTimeline.RevealDuration - 0.001)
                {
                    target.DrawBitmap(_app, fullDest, 1f, BitmapInterpolationMode.NearestNeighbor,
                        new RawRectF(appSource.X, appSource.Y, appSource.X + _width, appSource.Y + _height));
                }
                else if (regions is { } r)
                {
                    var scale = SplashTimeline.RegionTimeScale;
                    void DrawRegion(Rectangle region, double startSec, double durationSec, float glidePx)
                    {
                        if (region.Width <= 0 || region.Height <= 0) return;
                        var local = (transitionTime - startSec * scale) / (durationSec * scale);
                        if (local <= 0) return;
                        var eased = (float)MotionTokens.PageGlideEase(Math.Min(1.0, local));
                        var alpha = Math.Clamp(eased, 0f, 1f);
                        var dy = glidePx * (1f - eased);
                        target.PushAxisAlignedClip(new RawRectF(region.Left, region.Top, region.Right, region.Bottom), AntialiasMode.Aliased);
                        var dest = new RawRectF(region.Left, region.Top + dy, region.Right, region.Bottom + dy);
                        var src = new RawRectF(appSource.X + region.Left, appSource.Y + region.Top, appSource.X + region.Right, appSource.Y + region.Bottom);
                        target.DrawBitmap(_app, dest, alpha, BitmapInterpolationMode.Linear, src);
                        target.PopAxisAlignedClip();
                    }

                    DrawRegion(r.TitleBar, 0.06, 0.36, 12f * dpiScale);
                    DrawRegion(r.Sidebar, 0.14, 0.42, 14f * dpiScale);
                    if (r.BrandClipTarget.Width > 4f && u < 0.78)
                    {
                        var hide = RectangleF.Inflate(r.BrandClipTarget, 2f, 6f);
                        target.FillRectangle(new RawRectF(hide.Left, hide.Top, hide.Right, hide.Bottom), _shellBrush!);
                    }
                    DrawRegion(r.ReplayControls, 0.26, 0.44, 16f * dpiScale);
                    DrawRegion(r.SavedClips, 0.36, 0.46, 18f * dpiScale);
                    DrawRegion(r.Widgets, 0.44, 0.48, 18f * dpiScale);
                    DrawRegion(r.StatusBar, 0.44, 0.36, 10f * dpiScale);
                }
                else
                {
                    var scale = SplashTimeline.RegionTimeScale;
                    var local = (transitionTime - 0.06 * scale) / (0.45 * scale);
                    if (local > 0)
                    {
                        var eased = (float)MotionTokens.PageGlideEase(Math.Min(1.0, local));
                        var dy = (14f * dpiScale) * (1f - eased);
                        target.DrawBitmap(_app, new RawRectF(0f, dy, _width, _height + dy), Math.Clamp(eased, 0f, 1f),
                            BitmapInterpolationMode.Linear, new RawRectF(appSource.X, appSource.Y, appSource.X + _width, appSource.Y + _height));
                    }
                }
            }

            if (!fullSolid)
            {
                target.PopLayer();
                if (transitionTime < SplashTimeline.RevealStart + 0.12)
                    target.DrawRoundedRectangle(new RoundedRectangle(box, radius, radius), _rimBrush!, 1.1f);
                shape?.Dispose();
            }

            if (_clip is not null && _accentAlpha > 0.005f)
            {
                if (regions is { BrandClipTarget.Width: > 4f } brandRegions)
                {
                    if (u < 0.90)
                    {
                        var p = Math.Clamp(u / 0.78, 0.0, 1.0);
                        var heroP = (float)(p < 0.5 ? 8.0 * p * p * p * p : 1.0 - Math.Pow(-2.0 * p + 2.0, 4.0) / 2.0);
                        var srcClip = LaunchArtwork.IntroClipRect(intro);
                        var dstClip = brandRegions.BrandClipTarget;
                        var clipRect = new RectangleF(
                            srcClip.X + (dstClip.X - srcClip.X) * heroP,
                            srcClip.Y + (dstClip.Y - srcClip.Y) * heroP,
                            srcClip.Width + (dstClip.Width - srcClip.Width) * heroP,
                            srcClip.Height + (dstClip.Height - srcClip.Height) * heroP);
                        var clipAlpha = (u >= 0.78 ? (float)(1.0 - Math.Clamp((u - 0.78) / 0.12, 0.0, 1.0)) : 1f) * _accentAlpha;
                        if (clipAlpha > 0.005f)
                            target.DrawBitmap(_clip, new RawRectF(clipRect.Left, clipRect.Top, clipRect.Right, clipRect.Bottom),
                                clipAlpha, BitmapInterpolationMode.Linear, _clipSrc);
                    }
                }
                else if (wordFade > 0.005f)
                {
                    var srcClip = LaunchArtwork.IntroClipRect(intro);
                    target.DrawBitmap(_clip, new RawRectF(srcClip.Left, srcClip.Top, srcClip.Right, srcClip.Bottom),
                        wordFade * _accentAlpha, BitmapInterpolationMode.Linear, _clipSrc);
                }
            }

            return target.EndDraw().Success;
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _clip?.Dispose(); _clip = null;
        _wordmark?.Dispose(); _wordmark = null;
        _app?.Dispose(); _app = null;
        _frostedBackdrop?.Dispose(); _frostedBackdrop = null;
        _rawDesktop?.Dispose(); _rawDesktop = null;
        _rimBrush?.Dispose(); _rimBrush = null;
        _shellBrush?.Dispose(); _shellBrush = null;
        _settleBrush?.Dispose(); _settleBrush = null;
        _canvasBrush?.Dispose(); _canvasBrush = null;
        _layer?.Dispose(); _layer = null;
        _target?.Dispose(); _target = null;
        _factory?.Dispose(); _factory = null;
    }
}
