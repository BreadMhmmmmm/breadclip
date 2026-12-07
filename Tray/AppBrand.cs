using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace InstantReplay.Tray;

internal static class AppBrand
{
    private static Stream Resource(string name) => typeof(AppBrand).Assembly.GetManifestResourceStream($"InstantReplay.Tray.Assets.{name}")
        ?? throw new InvalidOperationException($"Missing application branding resource: {name}");
    private static readonly Bitmap Bread = LoadBitmap("bread-mascot.png");
    private static readonly Bitmap Toast = LoadBitmap("quality-toast.png");
    private static readonly Bitmap QualityMascot = LoadBitmap("quality-codex-mascot.png");
    private static readonly Bitmap BalancedBread = new(QualityMascot, 44, 44);
    private static readonly Bitmap SoftBread = new(QualityMascot, 21, 21);
    private static readonly Lazy<Dictionary<string, (Bitmap Full, Bitmap Balanced, Bitmap Compact)>> ThemeBread =
        new(LoadThemeBread);
    private static readonly Lazy<Dictionary<string, (Bitmap Full, Bitmap Balanced, Bitmap Compact)>> FootballBread =
        new(LoadFootballBread);
    private static Bitmap FitMax(Bitmap source, int maxSide = 256)
    {
        if (source.Width <= maxSide && source.Height <= maxSide) return source;
        var scale = maxSide / (double)Math.Max(source.Width, source.Height);
        var w = Math.Max(1, (int)Math.Round(source.Width * scale));
        var h = Math.Max(1, (int)Math.Round(source.Height * scale));
        var resized = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(resized))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, w, h));
        }
        source.Dispose();
        return resized;
    }

    private static readonly Lazy<Dictionary<string, Bitmap>> UhdBread = new(() =>
    {
        using var atlas=LoadBitmap("theme-breads-uhd.png");
        string[] names=["Breadify","OLED","Blurple","Blurple Night","Matcha","Rose milk","Tidal","Espresso",
            "Daylight","Canvas","After hours","Porcelain","Night toast","Original"];
        var images=new Dictionary<string,Bitmap>(StringComparer.Ordinal);
        for(var i=0;i<names.Length;i++)
        {
            var x=i%4;var y=i/4;
            using var cell=atlas.Clone(Rectangle.FromLTRB(atlas.Width*x/4,atlas.Height*y/4,atlas.Width*(x+1)/4,atlas.Height*(y+1)/4),PixelFormat.Format32bppArgb);
            images.Add(names[i], FitMax(cell.Clone(VisibleBounds(cell), PixelFormat.Format32bppArgb)));
        }
        return images;
    });
    private static readonly Lazy<Bitmap> ToasterPet = new(() =>
    {
        using var sheet = LoadBitmap("pixel-toaster-reference.png");
        return FitMax(sheet.Clone(VisibleBounds(sheet), PixelFormat.Format32bppArgb));
    });

    internal static Bitmap? GetThemePetSprite(string? petId)
    {
        if (string.IsNullOrWhiteSpace(petId) ||
            string.Equals(petId, "Original", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(petId, "Night toast", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(petId, "Toaster", StringComparison.OrdinalIgnoreCase))
            return ToasterPet.Value;
        if (FootballBread.Value.TryGetValue(petId, out var club))
            return club.Full;
        return ThemeBread.Value.TryGetValue(petId, out var sprite) ? sprite.Full : null;
    }

    private static Dictionary<string, (Bitmap Full, Bitmap Balanced, Bitmap Compact)> LoadFootballBread()
    {
        using var atlas = LoadBitmap("football-mascots.png");
        string[] clubs = ["Liverpool", "ManCity", "Chelsea", "ManUnited", "Spurs", "Arsenal"];
        var sprites = new Dictionary<string, (Bitmap, Bitmap, Bitmap)>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < clubs.Length; index++)
        {
            var x = index % 3;
            var y = index / 3;
            var cellBounds = Rectangle.FromLTRB(atlas.Width * x / 3, atlas.Height * y / 2,
                atlas.Width * (x + 1) / 3, atlas.Height * (y + 1) / 2);
            using var cell = atlas.Clone(cellBounds, PixelFormat.Format32bppArgb);
            var full = FitMax(cell.Clone(VisibleBounds(cell), PixelFormat.Format32bppArgb));
            Bitmap Scale(int size)
            {
                var factor = size / (double)Math.Max(full.Width, full.Height);
                return new Bitmap(full, Math.Max(1, (int)Math.Round(full.Width * factor)),
                    Math.Max(1, (int)Math.Round(full.Height * factor)));
            }
            sprites.Add(clubs[index], (full, Scale(44), Scale(21)));
        }
        return sprites;
    }

    private static Dictionary<string, (Bitmap Full, Bitmap Balanced, Bitmap Compact)> LoadThemeBread()
    {
        using var atlas = LoadBitmap("theme-mascots.png");
        using var blurple = LoadBitmap("blurple-mascots.png");
        string[] themes = ["Breadify", "OLED", "Blurple", "Blurple Night",
            "Matcha", "Rose milk", "Tidal", "Espresso",
            "Daylight", "Canvas", "After hours", "Porcelain", "Night toast"];
        var sprites = new Dictionary<string, (Bitmap, Bitmap, Bitmap)>(StringComparer.Ordinal);
        for (var index = 0; index < themes.Length; index++)
        {
            var x = index % 4;
            var y = index / 4;
            var cellBounds = Rectangle.FromLTRB(atlas.Width * x / 4, atlas.Height * y / 4,
                atlas.Width * (x + 1) / 4, atlas.Height * (y + 1) / 4);
            using var cell = index is 2 or 3
                ? blurple.Clone(new Rectangle((index - 2) * (blurple.Width / 2), 0, blurple.Width / 2, blurple.Height), PixelFormat.Format32bppArgb)
                : index == 12 ? new Bitmap(QualityMascot) : atlas.Clone(cellBounds, PixelFormat.Format32bppArgb);
            var full = FitMax(cell.Clone(VisibleBounds(cell), PixelFormat.Format32bppArgb));
            Bitmap Scale(int size)
            {
                var factor = size / (double)Math.Max(full.Width, full.Height);
                return new Bitmap(full, Math.Max(1, (int)Math.Round(full.Width * factor)),
                    Math.Max(1, (int)Math.Round(full.Height * factor)));
            }
            sprites.Add(themes[index], (full, Scale(44), Scale(21)));
        }
        return sprites;
    }

    internal static void DrawQualityBread(Graphics graphics, Rectangle bounds, InstantReplay.Poc.Encoding.RecordingQuality quality, string? previewMascot = null)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var image = quality switch
        {
            InstantReplay.Poc.Encoding.RecordingQuality.Uhd => Toast,
            InstantReplay.Poc.Encoding.RecordingQuality.Compact => SoftBread,
            InstantReplay.Poc.Encoding.RecordingQuality.Balanced or InstantReplay.Poc.Encoding.RecordingQuality.High => BalancedBread,
            _ => QualityMascot
        };
        if ((previewMascot ?? WindowTheme.ActiveMascotName) is { } preset && ThemeBread.Value.TryGetValue(preset, out var sprite))
        {
            image = quality switch
            {
                InstantReplay.Poc.Encoding.RecordingQuality.Compact => sprite.Compact,
                InstantReplay.Poc.Encoding.RecordingQuality.Balanced or InstantReplay.Poc.Encoding.RecordingQuality.High => sprite.Balanced,
                _ => sprite.Full
            };
        }
        else if (string.Equals(previewMascot ?? WindowTheme.ActiveMascotName, "Toaster", StringComparison.OrdinalIgnoreCase))
        {
            image = ToasterPet.Value;
        }
        else if ((previewMascot ?? WindowTheme.ActiveMascotName) is { } clubName && FootballBread.Value.TryGetValue(clubName, out var clubSprite))
        {
            image = quality switch
            {
                InstantReplay.Poc.Encoding.RecordingQuality.Compact => clubSprite.Compact,
                InstantReplay.Poc.Encoding.RecordingQuality.Balanced or InstantReplay.Poc.Encoding.RecordingQuality.High => clubSprite.Balanced,
                _ => clubSprite.Full
            };
        }
        if ((previewMascot ?? WindowTheme.ActiveMascotName) == "Original") image = quality switch
        {
            InstantReplay.Poc.Encoding.RecordingQuality.Compact => SoftBread,
            InstantReplay.Poc.Encoding.RecordingQuality.Balanced or InstantReplay.Poc.Encoding.RecordingQuality.High => BalancedBread,
            _ => QualityMascot
        };
        if (quality == InstantReplay.Poc.Encoding.RecordingQuality.Uhd && UhdBread.Value.TryGetValue(previewMascot ?? WindowTheme.ActiveMascotName ?? "Original", out var uhdImage))
            image = uhdImage;
        if (TryDrawQualityImage(graphics, bounds, image, quality)) return;

        // GDI+ can reject an otherwise valid image/surface during a resize or
        // device-resource transition. Retry with the small built-in mascot and
        // contain native drawing errors so an optional decoration never crashes
        // the WinForms paint loop.
        if (!ReferenceEquals(image, QualityMascot))
            _ = TryDrawQualityImage(graphics, bounds, QualityMascot, quality);
    }

    private static bool TryDrawQualityImage(Graphics graphics, Rectangle bounds, Image image,
        InstantReplay.Poc.Encoding.RecordingQuality quality)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || image.Width <= 0 || image.Height <= 0) return false;
        var scale = Math.Min(bounds.Width / (double)image.Width, bounds.Height / (double)image.Height);
        if (!double.IsFinite(scale) || scale <= 0) return false;
        var width = Math.Clamp((int)Math.Round(image.Width * scale), 1, bounds.Width);
        var height = Math.Clamp((int)Math.Round(image.Height * scale), 1, bounds.Height);
        var destination = new Rectangle(bounds.X + (bounds.Width - width) / 2,
            bounds.Y + (bounds.Height - height) / 2, width, height);

        GraphicsState? state = null;
        try
        {
            state = graphics.Save();
            graphics.InterpolationMode = quality switch
            {
                InstantReplay.Poc.Encoding.RecordingQuality.Compact => InterpolationMode.Bilinear,
                InstantReplay.Poc.Encoding.RecordingQuality.Qhd => InterpolationMode.NearestNeighbor,
                _ => InterpolationMode.HighQualityBicubic
            };
            graphics.DrawImage(image, destination);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
        catch (ArgumentException) { return false; }
        catch (ObjectDisposedException) { return false; }
        finally
        {
            if (state is not null)
            {
                try { graphics.Restore(state); }
                catch (System.Runtime.InteropServices.ExternalException) { }
                catch (ArgumentException) { }
                catch (ObjectDisposedException) { }
            }
        }
    }
    private static readonly Bitmap Clip = LoadBitmap("bread-clip-reference.png");
    private static readonly Rectangle ClipBounds = VisibleBounds(Clip);
    private static Bitmap LoadBitmap(string name) { using var stream = Resource(name); using var image = new Bitmap(stream); return new Bitmap(image); }
    private static Rectangle VisibleBounds(Bitmap image)
    {
        var left = image.Width; var top = image.Height; var right = -1; var bottom = -1;
        var bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new byte[Math.Abs(bits.Stride) * image.Height];
            System.Runtime.InteropServices.Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++)
                if (pixels[y * bits.Stride + x * 4 + 3] > 16)
                { left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y); }
        }
        finally { image.UnlockBits(bits); }
        if (right < left || bottom < top) throw new InvalidDataException("The Clips icon is empty.");
        return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }
    internal static void DrawClip(Graphics graphics, Rectangle bounds, Color tint)
    {
        using var attributes = new ImageAttributes();
        var alpha = tint.A / 255f;
        var matrix = new ColorMatrix(new[]
        {
            new[] { 0f, 0, 0, 0, 0 }, new[] { 0f, 0, 0, 0, 0 }, new[] { 0f, 0, 0, 0, 0 },
            new[] { 0f, 0, 0, alpha, 0 }, new[] { tint.R / 255f, tint.G / 255f, tint.B / 255f, 0, 1 }
        });
        attributes.SetColorMatrix(matrix);
        var state = graphics.Save(); graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var scale = Math.Min(bounds.Width / (float)ClipBounds.Width, bounds.Height / (float)ClipBounds.Height);
        var size = new Size((int)Math.Round(ClipBounds.Width * scale), (int)Math.Round(ClipBounds.Height * scale));
        graphics.DrawImage(Clip, new Rectangle(bounds.X + (bounds.Width - size.Width) / 2, bounds.Y + (bounds.Height - size.Height) / 2, size.Width, size.Height),
            ClipBounds.X, ClipBounds.Y, ClipBounds.Width, ClipBounds.Height, GraphicsUnit.Pixel, attributes);
        graphics.Restore(state);
    }
    internal static Icon CreateWindowIcon() { using var stream = Resource("bread-clip.ico"); using var icon = new Icon(stream); return (Icon)icon.Clone(); }
    internal static void DrawBread(Graphics graphics, Rectangle bounds, float opacity = 1)
    {
        if (opacity <= 0) return;
        var saved = graphics.Save();
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor; graphics.PixelOffsetMode = PixelOffsetMode.Half;
        if (opacity >= 1) graphics.DrawImage(Bread, bounds);
        else
        {
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            graphics.DrawImage(Bread, bounds, 0, 0, Bread.Width, Bread.Height, GraphicsUnit.Pixel, attributes);
        }
        graphics.Restore(saved);
    }
    internal static void DrawBakingBread(Graphics graphics, Rectangle bounds, double cooked, int mouth = 0)
    {
        var image = WindowTheme.ActiveMascotName is { } name && ThemeBread.Value.TryGetValue(name, out var sprite)
            ? sprite.Full : QualityMascot;
        var scale = Math.Min(bounds.Width / (double)image.Width, bounds.Height / (double)image.Height);
        var width = Math.Max(1, (int)Math.Round(image.Width * scale));
        var height = Math.Max(1, (int)Math.Round(image.Height * scale));
        bounds = new Rectangle(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
        var raw = (float)(1 - Math.Clamp(cooked, 0, 1));
        using var attributes = new ImageAttributes();
        // Pale dough gradually returns to the mascot's original golden colours.
        attributes.SetColorMatrix(new ColorMatrix(new[]
        {
            new[] { 1 - .79f * raw, .21f * raw, .21f * raw, 0, 0 },
            new[] { .413f * raw, 1 - .587f * raw, .413f * raw, 0, 0 },
            new[] { .077f * raw, .077f * raw, 1 - .923f * raw, 0, 0 },
            new[] { 0f, 0, 0, 1, 0 }, new[] { .30f * raw, .28f * raw, .20f * raw, 0, 1 }
        }));
        var saved = graphics.Save();
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor; graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
        if (mouth > 0)
        {
            var (x, y) = WindowTheme.ActiveMascotName switch
            {
                "Breadify" => (.50, .68), "OLED" => (.50, .65), "Blurple" => (.52, .64),
                "Blurple Night" => (.49, .65), "Matcha" => (.53, .61), "Rose milk" => (.53, .61),
                "Tidal" => (.50, .73), "Espresso" => (.49, .63), "Daylight" => (.50, .65),
                "Canvas" => (.51, .62), "After hours" => (.49, .63), "Porcelain" => (.50, .68),
                _ => (.50, .56)
            };
            var size = Math.Max(3f, bounds.Width * .13f);
            var mouthHeight = Math.Max(3f, size * (mouth == 1 ? .7f : 1.15f));
            using var ink = new SolidBrush(Color.FromArgb(41, 18, 32));
            graphics.FillEllipse(ink, (float)(bounds.X + bounds.Width * x) - size / 2,
                (float)(bounds.Y + bounds.Height * y) - mouthHeight / 2, size, mouthHeight);
            if (mouth == 2)
            {
                using var tongue = new SolidBrush(Color.FromArgb(224, 105, 127));
                graphics.FillEllipse(tongue, (float)(bounds.X + bounds.Width * x) - size * .22f,
                    (float)(bounds.Y + bounds.Height * y) + mouthHeight * .12f, size * .44f, mouthHeight * .23f);
            }
        }
        graphics.Restore(saved);
    }
}

// The editor Share signature and Save replay action reuse the actual mascot. Branding in the
// native caption uses the same asset through Form.Icon, retaining Windows chrome.
internal sealed class BreadMark : Control
{
    internal BreadMark()
    {
        Name = "ShareMascot"; Size = new Size(32, 32); Anchor = AnchorStyles.None;
        TabStop = false; AccessibleRole = AccessibleRole.Graphic; AccessibleName = "Bread Clip bread mascot";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.ClearCanvas(args.Graphics, Parent?.BackColor ?? WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs args)
    {
        var size = Math.Min(Width, Height);
        AppBrand.DrawBread(args.Graphics, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size));
    }
}
