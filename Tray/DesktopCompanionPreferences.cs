using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace InstantReplay.Tray;

internal sealed record DesktopCompanionPreferences(bool Enabled = false, bool Animations = true,
    bool HideFullscreen = false, int Size = 0, int? X = null, int? Y = null, string Pet = "Follow theme")
{
    private static string PathFor(string directory) => Path.Combine(directory, "desktop-companion.json");

    internal static DesktopCompanionPreferences Load(string directory)
    {
        try
        {
            var path = PathFor(directory);
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return new();
            var value = JsonSerializer.Deserialize<DesktopCompanionPreferences>(File.ReadAllText(path)) ?? new();
            var pet = DesktopPetCatalog.NormalizeId(value.Pet);
            return value with { Size = Math.Clamp(value.Size, 0, 2), Pet = pet };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal void Save(string directory)
    {
        var path = PathFor(directory);
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

internal sealed record DesktopPetStyle(string Id, string Name, Color Crust, Color Crumb, Color Cheek, Color Outline);

internal static class DesktopPetCatalog
{
    internal const string FollowThemeId = "Follow theme";
    internal const string OriginalId = "Original";

    internal static readonly DesktopPetStyle Original = new(
        OriginalId, "Golden Bread",
        Color.FromArgb(250, 143, 60), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4));

    private static readonly DesktopPetStyle FollowThemeEntry = new(
        FollowThemeId, FollowThemeId, Original.Crust, Original.Crumb, Original.Cheek, Original.Outline);

    internal static readonly DesktopPetStyle[] ThemePets =
    [
        new("Night toast", "Night Toast", Color.FromArgb(196, 128, 68), Color.FromArgb(250, 222, 168), Color.FromArgb(236, 146, 120), Color.FromArgb(56, 28, 8)),
        new("Breadify", "Breadify", Color.FromArgb(88, 114, 128), Color.FromArgb(218, 226, 236), Color.FromArgb(148, 196, 182), Color.FromArgb(22, 28, 36)),
        new("OLED", "OLED", Color.FromArgb(74, 92, 122), Color.FromArgb(198, 210, 228), Color.FromArgb(132, 162, 206), Color.FromArgb(14, 18, 28)),
        new("Daylight", "Daylight", Color.FromArgb(116, 126, 140), Color.FromArgb(246, 248, 250), Color.FromArgb(228, 158, 164), Color.FromArgb(46, 52, 62)),
        new("Canvas", "Canvas", Color.FromArgb(172, 114, 62), Color.FromArgb(245, 236, 220), Color.FromArgb(226, 146, 122), Color.FromArgb(62, 36, 18)),
        new("Matcha", "Matcha", Color.FromArgb(84, 124, 94), Color.FromArgb(228, 238, 218), Color.FromArgb(218, 154, 152), Color.FromArgb(30, 50, 36)),
        new("Porcelain", "Porcelain", Color.FromArgb(92, 114, 178), Color.FromArgb(234, 240, 250), Color.FromArgb(226, 162, 178), Color.FromArgb(34, 44, 74)),
        new("Rose milk", "Rose Milk", Color.FromArgb(168, 96, 122), Color.FromArgb(248, 232, 238), Color.FromArgb(242, 148, 172), Color.FromArgb(66, 28, 44)),
        new("Espresso", "Espresso", Color.FromArgb(124, 76, 48), Color.FromArgb(232, 188, 138), Color.FromArgb(212, 128, 108), Color.FromArgb(44, 24, 14)),
        new("Tidal", "Tidal", Color.FromArgb(52, 146, 160), Color.FromArgb(204, 242, 246), Color.FromArgb(162, 220, 226), Color.FromArgb(16, 50, 62)),
        new("After hours", "After Hours", Color.FromArgb(130, 112, 204), Color.FromArgb(228, 220, 248), Color.FromArgb(216, 156, 218), Color.FromArgb(40, 32, 74)),
        new("Blurple", "Blurple", Color.FromArgb(88, 101, 242), Color.FromArgb(216, 222, 255), Color.FromArgb(168, 182, 255), Color.FromArgb(28, 34, 96)),
        new("Blurple Night", "Blurple Night", Color.FromArgb(72, 84, 208), Color.FromArgb(194, 204, 250), Color.FromArgb(144, 158, 248), Color.FromArgb(18, 22, 72)),
        new("Toaster", "Toaster", Color.FromArgb(132, 140, 156), Color.FromArgb(228, 232, 240), Color.FromArgb(212, 156, 156), Color.FromArgb(34, 38, 48))
    ];

    internal static readonly DesktopPetStyle[] FootballPets =
    [
        new("Liverpool", "Liverpool FC", Color.FromArgb(200, 16, 46), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4)),
        new("ManCity", "Man City", Color.FromArgb(108, 171, 221), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4)),
        new("Chelsea", "Chelsea", Color.FromArgb(3, 70, 148), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4)),
        new("ManUnited", "Man United", Color.FromArgb(218, 41, 28), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4)),
        new("Spurs", "Spurs", Color.FromArgb(19, 34, 87), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4)),
        new("Arsenal", "Arsenal", Color.FromArgb(239, 1, 7), Color.FromArgb(254, 228, 171), Color.FromArgb(248, 138, 128), Color.FromArgb(71, 31, 4))
    ];

    internal static readonly DesktopPetStyle[] All =
        [FollowThemeEntry, Original, .. ThemePets, .. FootballPets];

    internal static bool IsFootballPet(string? id) =>
        !string.IsNullOrWhiteSpace(id) && FootballPets.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    internal static string NormalizeId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && All.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            ? All.First(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)).Id
            : FollowThemeId;

    internal static string? MascotPreviewName(string? petId, AppearancePreferences appearance)
    {
        var normalized = NormalizeId(petId);
        if (normalized == FollowThemeId)
            return AppearancePresets.Themes.FirstOrDefault(t => t.Matches(appearance))?.Name;
        return normalized;
    }

    internal static DesktopPetStyle Resolve(string? petId, AppearancePreferences appearance)
    {
        var normalized = NormalizeId(petId);
        if (normalized == FollowThemeId)
        {
            var activeTheme = AppearancePresets.Themes.FirstOrDefault(t => t.Matches(appearance))?.Name;
            if (activeTheme is not null)
                return ThemePets.FirstOrDefault(p => string.Equals(p.Id, activeTheme, StringComparison.OrdinalIgnoreCase)) ?? Original;
            return Original;
        }
        if (normalized == OriginalId) return Original;
        return ThemePets.FirstOrDefault(p => string.Equals(p.Id, normalized, StringComparison.OrdinalIgnoreCase))
            ?? FootballPets.FirstOrDefault(p => string.Equals(p.Id, normalized, StringComparison.OrdinalIgnoreCase))
            ?? Original;
    }

    internal static void RemapSprite(Bitmap bitmap, DesktopPetStyle style)
    {
        if (style.Id == OriginalId) return;
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            var byteCount = Math.Abs(data.Stride) * bitmap.Height;
            var pixels = new byte[byteCount];
            Marshal.Copy(data.Scan0, pixels, 0, byteCount);

            for (var y = 0; y < bitmap.Height; y++)
            {
                var rowStart = y * data.Stride;
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var idx = rowStart + x * 4;
                    var a = pixels[idx + 3];
                    if (a == 0) continue;

                    // Unpremultiply from 32bppPArgb
                    var invA = 255f / a;
                    var b = Math.Min(255f, pixels[idx] * invA);
                    var g = Math.Min(255f, pixels[idx + 1] * invA);
                    var r = Math.Min(255f, pixels[idx + 2] * invA);

                    var max = Math.Max(r, Math.Max(g, b));
                    var min = Math.Min(r, Math.Min(g, b));
                    var lum = (max + min) / 510f;
                    var delta = max - min;
                    var sat = delta <= 0.01f ? 0f : delta / (lum > 0.5f ? Math.Max(1f, 510f - max - min) : Math.Max(1f, max + min));

                    float hue = 0f;
                    if (delta > 0.01f)
                    {
                        if (Math.Abs(max - r) < 0.01f) hue = ((g - b) / delta) % 6f;
                        else if (Math.Abs(max - g) < 0.01f) hue = (b - r) / delta + 2f;
                        else hue = (r - g) / delta + 4f;
                        hue *= 60f;
                        if (hue < 0) hue += 360f;
                    }

                    Color mapped;
                    if (lum > 0.90f && sat < 0.24f)
                    {
                        // White eye sparkle / specular highlight
                        mapped = Color.FromArgb(255, (int)Math.Round(r), (int)Math.Round(g), (int)Math.Round(b));
                    }
                    else if (lum < 0.28f)
                    {
                        // Dark outlines and pupils
                        var tone = Math.Clamp(lum / 0.28f, 0f, 1f);
                        mapped = LerpColor(Color.FromArgb(14, 12, 16), style.Outline, tone);
                    }
                    else if ((hue < 18f || hue > 332f) && sat > 0.34f && lum is >= 0.48f and <= 0.85f)
                    {
                        // Rosy blush cheeks
                        var shade = Math.Clamp((lum - 0.45f) / 0.35f, 0f, 1f);
                        mapped = ScaleBrightness(style.Cheek, 0.86f + 0.24f * shade);
                    }
                    else
                    {
                        // Blend smoothly between crust and crumb while preserving pixel-art shading variations
                        var crumbWeight = SmoothStep(0.56f, 0.78f, lum) * (1f - SmoothStep(0.62f, 0.96f, sat) * 0.42f);
                        var baseCol = LerpColor(style.Crust, style.Crumb, crumbWeight);
                        var shadeFactor = crumbWeight > 0.5f
                            ? 0.86f + 0.22f * Math.Clamp((lum - 0.65f) / 0.30f, 0f, 1f)
                            : 0.72f + 0.44f * Math.Clamp((lum - 0.28f) / 0.44f, 0f, 1f);
                        mapped = ScaleBrightness(baseCol, shadeFactor);
                    }

                    // Re-premultiply for 32bppPArgb
                    var alphaScale = a / 255f;
                    pixels[idx] = (byte)Math.Clamp((int)Math.Round(mapped.B * alphaScale), 0, a);
                    pixels[idx + 1] = (byte)Math.Clamp((int)Math.Round(mapped.G * alphaScale), 0, a);
                    pixels[idx + 2] = (byte)Math.Clamp((int)Math.Round(mapped.R * alphaScale), 0, a);
                }
            }

            Marshal.Copy(pixels, 0, data.Scan0, byteCount);
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static Color LerpColor(Color a, Color b, float t) => Color.FromArgb(
        255,
        Math.Clamp((int)Math.Round(a.R + (b.R - a.R) * t), 0, 255),
        Math.Clamp((int)Math.Round(a.G + (b.G - a.G) * t), 0, 255),
        Math.Clamp((int)Math.Round(a.B + (b.B - a.B) * t), 0, 255));

    private static Color ScaleBrightness(Color c, float factor) => Color.FromArgb(
        255,
        Math.Clamp((int)Math.Round(c.R * factor), 0, 255),
        Math.Clamp((int)Math.Round(c.G * factor), 0, 255),
        Math.Clamp((int)Math.Round(c.B * factor), 0, 255));
}
