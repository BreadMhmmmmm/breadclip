using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal enum UiDensityMode { Automatic, Compact, Comfortable, Custom }

/// <summary>
/// Single source of truth for resolution-independent UI scaling across Bread Clip.
/// Computes logical viewport density relative to the 2560x1440 (100% DPI) master reference
/// while converting cleanly to physical pixels for PerMonitorV2 Windows DPI (zero double-scaling).
/// </summary>
internal static class UiScale
{
    internal const float ReferenceWidth = 2560f;
    internal const float ReferenceHeight = 1400f; // 2560x1440 maximized usable client area at 100% DPI

    internal static float Scale { get; private set; } = 1.0f;
    internal static float FontScale { get; private set; } = 1.0f;
    internal static float DpiScale { get; private set; } = 1.0f;
    internal static float LayoutScale => Scale * DpiScale;
    internal static Size LogicalViewport { get; private set; } = new(2560, 1400);
    internal static int ActiveDpi { get; private set; } = 96;
    internal static UiDensityMode Mode { get; private set; } = UiDensityMode.Automatic;
    internal static float CustomFactor { get; private set; } = 1.0f;

    private static readonly ConcurrentDictionary<(string Family, int QuarterPx, FontStyle Style), Font> FontCache = new();

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);

    // Density changes are rare compared with painting. Validate native font
    // creation before assigning a cached Font to a WinForms control, which
    // otherwise throws from Control.FontHandleWrapper during layout.
    internal static bool IsFontRenderable(Font font)
    {
        nint handle = 0;
        try
        {
            handle = font.ToHfont();
            return handle != 0;
        }
        catch (ArgumentException) { return false; }
        finally { if (handle != 0) DeleteObject(handle); }
    }

    internal static event Action? Changed;

    /// <summary>
    /// Computes the target UI scale for a given physical client size and monitor DPI
    /// without mutating global state (used by both runtime updates and multi-resolution tests).
    /// </summary>
    internal static (float Scale, float FontScale, Size Logical) Compute(Size clientSize, int deviceDpi, UiDensityMode mode = UiDensityMode.Automatic, float customFactor = 1.0f)
    {
        var dpi = Math.Max(96, deviceDpi);
        var dpiFactor = 96f / dpi;
        var logicalW = Math.Max(640f, clientSize.Width * dpiFactor);
        var logicalH = Math.Max(480f, clientSize.Height * dpiFactor);

        // Proportional density relative to the 2560x1400 master reference.
        // Using Min(wRatio, hRatio) preserves proportions on 16:9 and prevents vertical overflow on ultrawides.
        var raw = Math.Min(logicalW / ReferenceWidth, logicalH / ReferenceHeight);
        var boosted = raw < 0.985f && logicalW >= 1500f && logicalH >= 900f
            ? Math.Min(0.95f, raw * 1.25f)
            : raw;
        var autoScale = Math.Clamp(boosted, 0.68f, 1.35f);
        // Snap within 1.5% of 1.00f so the 2560x1440 master reference stays pixel-identical.
        if (Math.Abs(autoScale - 1.0f) < 0.015f) autoScale = 1.0f;

        var finalScale = mode switch
        {
            UiDensityMode.Compact => Math.Clamp(autoScale * 0.90f, 0.65f, 1.25f),
            UiDensityMode.Comfortable => Math.Clamp(autoScale * 1.10f, 0.75f, 1.40f),
            UiDensityMode.Custom => Math.Clamp(customFactor, 0.65f, 1.40f),
            _ => autoScale
        };

        // Keep typography closely aligned with container scaling so text never overwhelms smaller containers,
        // while applying a gentle accessibility floor and keeping 1440p exact (1.00).
        var fontScale = Math.Clamp(1.0f + (finalScale - 1.0f) * 0.82f, 0.74f, 1.28f);
        if (mode == UiDensityMode.Automatic && logicalW >= 1500f && logicalH is >= 900f and < 1200f)
            fontScale = Math.Max(fontScale, Math.Min(0.98f, finalScale * 1.04f));
        else if (mode == UiDensityMode.Automatic && clientSize.Height is >= 960 and < 1200 && clientSize.Width >= clientSize.Height * 1.5f)
            fontScale = Math.Max(fontScale, 0.85f / (dpi / 96f));
        if (Math.Abs(finalScale - 1.0f) < 0.005f) fontScale = 1.0f;

        return (finalScale, fontScale, new Size((int)Math.Round(logicalW), (int)Math.Round(logicalH)));
    }

    internal static bool Update(Size clientSize, int deviceDpi)
    {
        if (clientSize.Width < 320 || clientSize.Height < 240) return false;
        var dpi = Math.Max(96, deviceDpi);
        var (nextScale, nextFont, logical) = Compute(clientSize, dpi, Mode, CustomFactor);
        var dpiChanged = dpi != ActiveDpi;
        ActiveDpi = dpi;
        DpiScale = dpi / 96f;
        LogicalViewport = logical;
        if (!dpiChanged && Math.Abs(nextScale - Scale) < 0.01f && Math.Abs(nextFont - FontScale) < 0.01f)
            return false;
        Scale = nextScale;
        FontScale = nextFont;
        Changed?.Invoke();
        return true;
    }

    internal static void SetPreference(UiDensityMode mode, float customFactor = 1.0f)
    {
        Mode = mode;
        CustomFactor = Math.Clamp(customFactor, 0.65f, 1.40f);
        var phys = new Size((int)Math.Round(LogicalViewport.Width * DpiScale), (int)Math.Round(LogicalViewport.Height * DpiScale));
        Update(phys, ActiveDpi);
    }

    // Centralised scalable design tokens (all spatial tokens return physical pixels scaled by LayoutScale = Scale * DpiScale)
    internal static int Px(int referencePx, int minPx = 1) => Math.Max((int)Math.Round(minPx * DpiScale), (int)Math.Round(referencePx * LayoutScale));
    internal static float Pxf(float referencePx, float minPx = 1f) => Math.Max(minPx * DpiScale, referencePx * LayoutScale);
    internal static int DevPx(int reference96Px) => (int)Math.Round(reference96Px * DpiScale);
    internal static float Pt(float referencePt, float minPt = 7.25f) => Math.Max(minPt, (float)Math.Round(referencePt * FontScale * 2f) / 2f);
    internal static float Radius(float referenceRadius) => Math.Max(3f * DpiScale, referenceRadius * LayoutScale);

    /// <summary>
    /// Shared cached pixel font scaled by UiScale (FontScale * DpiScale) so GDI/GDI+/WinForms controls
    /// match container proportions across every resolution and Windows DPI with zero per-frame allocations.
    /// Callers must NOT dispose returned instances.
    /// </summary>
    internal static Font Font(float referencePt, FontStyle style = FontStyle.Regular, float minPt = 7.25f, string? familyOverride = null)
    {
        var px = UiFonts.PixelsAt100Percent(Math.Max(minPt, referencePt * FontScale)) * DpiScale;
        return PixelFont(px, style, familyOverride);
    }

    /// <summary>
    /// Shared cached pixel font scaled directly by an explicit layout density multiplier (for cards whose P() operates in physical pixels).
    /// Callers must NOT dispose returned instances.
    /// </summary>
    internal static Font DensityFont(float referencePt, float density, FontStyle style = FontStyle.Regular, float minPt = 6.75f, string? familyOverride = null)
    {
        var effectivePt = Math.Max(minPt * Math.Max(1f, density > 1.15f ? DpiScale : 1f), referencePt * density);
        var px = UiFonts.PixelsAt100Percent(effectivePt);
        return PixelFont(px, style, familyOverride);
    }

    internal static Font PixelFont(float pixels, FontStyle style = FontStyle.Regular, string? familyOverride = null)
    {
        var px = Math.Max(8f, (float)Math.Round(pixels * 4f) / 4f);
        var family = string.IsNullOrEmpty(familyOverride) ? UiFonts.StyleFamily : familyOverride;
        var key = (family, (int)Math.Round(px * 4f), style);
        return FontCache.GetOrAdd(key, static k =>
            k.Family == "Inter"
                ? new Font(UiFonts.Family, k.QuarterPx / 4f, k.Style, GraphicsUnit.Pixel)
                : new Font(k.Family, k.QuarterPx / 4f, k.Style, GraphicsUnit.Pixel));
    }

    // Master-reference shell & dock tokens (exact original values at 2560x1440 100% DPI -> Scale = 1.0, DpiScale = 1.0)
    internal static int SidebarExpandedWidth => Px(188, 154);
    internal static int SidebarCollapsedWidth => Px(68, 54);
    internal static int DockTileHeight => Px(236, 172);
    internal static int DockHeaderHeight => Px(40, 28);
    internal static int DockEstPillHeight => Px(42, 30);
    internal static int DockInset => Px(18, 12);
    internal static int DockGap => Px(12, 8);
    internal static int DockTotalHeight => Px(8, 5) + DockHeaderHeight + DockGap + DockTileHeight + DockGap + DockEstPillHeight + Px(34, 22);
}
