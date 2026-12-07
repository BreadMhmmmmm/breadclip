using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace InstantReplay.Tray;

/// <summary>
/// Generates high-detail 8-bit 48x54 pixel-art football bread mascots (scaled 3x to 144x162)
/// with six distinct bread varieties and detailed Premier League kits:
/// Liverpool FC (Golden Sliced Loaf), Man City (Glazed Brioche Bun),
/// Chelsea (Artisan Sourdough Boule), Man United (Depressed Crying Wholemeal Loaf),
/// Spurs (French Baguette Loaf), and Arsenal (Flaky Butter Croissant).
/// </summary>
internal static class FootballBreadSpriteBuilder
{
    private const int CellWidth = 192, CellHeight = 208;
    private const int GridWidth = 48, GridHeight = 54, PixelScale = 3;

    private static readonly ConcurrentDictionary<string, Bitmap> CellCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Bitmap> TightCache = new(StringComparer.OrdinalIgnoreCase);

    internal static Bitmap GetNeutralCell(string petId) =>
        CellCache.GetOrAdd(petId, id => BuildSprite(id, paddedCell: true));

    internal static Bitmap GetNeutralSprite(string petId) =>
        TightCache.GetOrAdd(petId, id => BuildSprite(id, paddedCell: false));

    private enum BreadKind { GoldenToast, BriocheBun, SourdoughBoule, WholemealRye, FrenchBaguette, ButterCroissant }

    private sealed record KitPalette(
        BreadKind Bread,
        Color JerseyPrimary,
        Color JerseyShade,
        Color SleevePrimary,
        Color SleeveShade,
        Color Collar,
        Color Trim,
        Color CrestBg,
        Color CrestAccent,
        Color SponsorColor,
        Color Shorts,
        Color Socks,
        bool WhiteShouldersThreeStripes,
        bool DepressedCrying);

    private static KitPalette PaletteFor(string petId) => petId.ToLowerInvariant() switch
    {
        "liverpool" => new(
            BreadKind.GoldenToast,
            JerseyPrimary: Color.FromArgb(200, 16, 46),
            JerseyShade: Color.FromArgb(156, 10, 34),
            SleevePrimary: Color.FromArgb(200, 16, 46),
            SleeveShade: Color.FromArgb(156, 10, 34),
            Collar: Color.FromArgb(248, 248, 252),
            Trim: Color.FromArgb(244, 212, 92),
            CrestBg: Color.FromArgb(140, 10, 30),
            CrestAccent: Color.FromArgb(250, 224, 110),
            SponsorColor: Color.FromArgb(248, 250, 252),
            Shorts: Color.FromArgb(182, 14, 42),
            Socks: Color.FromArgb(200, 16, 46),
            WhiteShouldersThreeStripes: false,
            DepressedCrying: false),

        "mancity" => new(
            BreadKind.BriocheBun,
            JerseyPrimary: Color.FromArgb(108, 171, 221),
            JerseyShade: Color.FromArgb(74, 138, 194),
            SleevePrimary: Color.FromArgb(108, 171, 221),
            SleeveShade: Color.FromArgb(74, 138, 194),
            Collar: Color.FromArgb(246, 250, 255),
            Trim: Color.FromArgb(24, 42, 90),
            CrestBg: Color.FromArgb(28, 52, 114),
            CrestAccent: Color.FromArgb(248, 206, 86),
            SponsorColor: Color.FromArgb(20, 36, 82),
            Shorts: Color.FromArgb(244, 248, 252),
            Socks: Color.FromArgb(108, 171, 221),
            WhiteShouldersThreeStripes: false,
            DepressedCrying: false),

        "chelsea" => new(
            BreadKind.SourdoughBoule,
            JerseyPrimary: Color.FromArgb(3, 70, 148),
            JerseyShade: Color.FromArgb(2, 48, 108),
            SleevePrimary: Color.FromArgb(3, 70, 148),
            SleeveShade: Color.FromArgb(2, 48, 108),
            Collar: Color.FromArgb(246, 248, 252),
            Trim: Color.FromArgb(238, 198, 72),
            CrestBg: Color.FromArgb(246, 248, 255),
            CrestAccent: Color.FromArgb(3, 70, 148),
            SponsorColor: Color.FromArgb(246, 248, 255),
            Shorts: Color.FromArgb(3, 60, 132),
            Socks: Color.FromArgb(242, 246, 252),
            WhiteShouldersThreeStripes: false,
            DepressedCrying: false),

        "manunited" => new(
            BreadKind.WholemealRye,
            JerseyPrimary: Color.FromArgb(218, 41, 28),
            JerseyShade: Color.FromArgb(168, 24, 16),
            SleevePrimary: Color.FromArgb(218, 41, 28),
            SleeveShade: Color.FromArgb(168, 24, 16),
            Collar: Color.FromArgb(26, 26, 30),
            Trim: Color.FromArgb(246, 248, 252),
            CrestBg: Color.FromArgb(242, 196, 48),
            CrestAccent: Color.FromArgb(204, 24, 24),
            SponsorColor: Color.FromArgb(248, 250, 252),
            Shorts: Color.FromArgb(242, 244, 248),
            Socks: Color.FromArgb(30, 32, 36),
            WhiteShouldersThreeStripes: true,
            DepressedCrying: true),

        "spurs" => new(
            BreadKind.FrenchBaguette,
            JerseyPrimary: Color.FromArgb(244, 246, 250),
            JerseyShade: Color.FromArgb(216, 224, 236),
            SleevePrimary: Color.FromArgb(244, 246, 250),
            SleeveShade: Color.FromArgb(216, 224, 236),
            Collar: Color.FromArgb(19, 34, 87),
            Trim: Color.FromArgb(19, 34, 87),
            CrestBg: Color.FromArgb(236, 240, 248),
            CrestAccent: Color.FromArgb(19, 34, 87),
            SponsorColor: Color.FromArgb(19, 34, 87),
            Shorts: Color.FromArgb(19, 34, 87),
            Socks: Color.FromArgb(244, 246, 250),
            WhiteShouldersThreeStripes: false,
            DepressedCrying: false),

        _ => new( // Arsenal — red shirt, crisp white sleeves, flaky butter croissant crown
            BreadKind.ButterCroissant,
            JerseyPrimary: Color.FromArgb(239, 1, 7),
            JerseyShade: Color.FromArgb(186, 0, 6),
            SleevePrimary: Color.FromArgb(246, 248, 252),
            SleeveShade: Color.FromArgb(216, 222, 232),
            Collar: Color.FromArgb(246, 248, 252),
            Trim: Color.FromArgb(234, 194, 68),
            CrestBg: Color.FromArgb(239, 1, 7),
            CrestAccent: Color.FromArgb(244, 208, 78),
            SponsorColor: Color.FromArgb(248, 250, 252),
            Shorts: Color.FromArgb(244, 246, 250),
            Socks: Color.FromArgb(239, 1, 7),
            WhiteShouldersThreeStripes: false,
            DepressedCrying: false)
    };

    private static Bitmap BuildSprite(string petId, bool paddedCell)
    {
        var kit = PaletteFor(petId);
        using var grid = new Bitmap(GridWidth, GridHeight, PixelFormat.Format32bppArgb);

        var outline = Color.FromArgb(71, 31, 4);
        var darkInk = Color.FromArgb(28, 14, 6);
        var eyeGlint = Color.FromArgb(255, 255, 255);
        var tearLight = Color.FromArgb(128, 214, 255);
        var tearMid = Color.FromArgb(74, 168, 242);

        void Px(int x, int y, Color c)
        {
            if (x >= 0 && x < GridWidth && y >= 0 && y < GridHeight)
                grid.SetPixel(x, y, c);
        }

        void HLine(int x0, int x1, int y, Color c)
        {
            for (var x = x0; x <= x1; x++) Px(x, y, c);
        }

        void FillRect(int x0, int y0, int x1, int y1, Color c)
        {
            for (var y = y0; y <= y1; y++) HLine(x0, x1, y, c);
        }

        // 1. Paint each club's distinct baked bread crown & upper head (rows 0..24)
        var handSkin = kit.Bread switch
        {
            BreadKind.WholemealRye => Color.FromArgb(218, 174, 118),
            BreadKind.BriocheBun => Color.FromArgb(255, 214, 128),
            BreadKind.SourdoughBoule => Color.FromArgb(244, 202, 138),
            _ => Color.FromArgb(254, 198, 122)
        };
        var blush = kit.DepressedCrying ? Color.FromArgb(208, 142, 142) : Color.FromArgb(248, 136, 128);

        PaintDistinctBreadHead(kit.Bread, Px, HLine, outline);

        // 2. High-set expressive face (rows 10..21) leaving full room for the detailed football kit below
        // Eyes: left (x 15..17, y 13..16), right (x 30..32, y 13..16) -> 9x12 px with catchlight
        FillRect(15, 13, 17, 16, darkInk);
        FillRect(30, 13, 32, 16, darkInk);
        Px(15, 13, eyeGlint); Px(16, 13, eyeGlint); Px(15, 14, eyeGlint);
        Px(30, 13, eyeGlint); Px(31, 13, eyeGlint); Px(30, 14, eyeGlint);
        Px(17, 16, Color.FromArgb(180, 210, 240));
        Px(32, 16, Color.FromArgb(180, 210, 240));

        if (kit.DepressedCrying)
        {
            // Deeply sad drooping eyebrows & glassy pooled tears under eyes
            HLine(13, 15, 11, outline); HLine(16, 18, 10, outline);
            HLine(29, 31, 10, outline); HLine(32, 34, 11, outline);
            // Tear rims at lower lash
            HLine(15, 17, 17, tearLight);
            HLine(30, 32, 17, tearLight);
            // Streaming tear trails rolling down cheeks onto top of jersey collar
            Px(15, 18, tearMid); Px(14, 19, tearLight); Px(14, 20, tearMid); Px(13, 21, tearLight); Px(14, 22, tearMid);
            Px(32, 18, tearMid); Px(33, 19, tearLight); Px(33, 20, tearMid); Px(34, 21, tearLight); Px(33, 22, tearMid);
            // Quivering tired blush
            HLine(11, 13, 18, blush); HLine(34, 36, 18, blush);
            // Upturned trembling frown
            HLine(22, 25, 19, darkInk);
            Px(20, 20, darkInk); Px(21, 20, darkInk);
            Px(26, 20, darkInk); Px(27, 20, darkInk);
        }
        else
        {
            // Warm rosy kawaii cheeks
            FillRect(11, 17, 13, 18, blush);
            FillRect(34, 17, 36, 18, blush);
            // Cheerful 8-bit smile
            Px(20, 18, darkInk); Px(27, 18, darkInk);
            HLine(21, 26, 19, darkInk);
            HLine(22, 25, 20, Color.FromArgb(196, 78, 72));
        }

        // 3. Detailed Football Jersey (rows 23..42 across torso x 9..38, sleeves extending out to x 4..8 / 39..43)
        // Outer torso outline
        FillRect(8, 23, 39, 43, outline);
        // Subtle 2-tone ribbed torso fill + vertical woven match-kit shading
        for (var y = 24; y <= 41; y++)
        {
            HLine(9, 38, y, kit.JerseyPrimary);
            Px(9, y, kit.JerseyShade);
            Px(10, y, kit.JerseyShade);
            Px(37, y, kit.JerseyShade);
            Px(38, y, kit.JerseyShade);
        }
        // Hem bottom band & trim
        HLine(9, 38, 41, kit.JerseyShade);
        HLine(10, 37, 42, kit.Trim);

        // Tailored V-neck / Crew collar (rows 23..27)
        HLine(17, 30, 23, kit.Collar);
        HLine(18, 29, 24, kit.Collar);
        HLine(19, 28, 25, kit.Collar);
        HLine(21, 26, 26, kit.Collar);
        HLine(22, 25, 27, kit.Trim);
        // Inner neckline bread throat sliver cleanly tucked inside collar
        HLine(21, 26, 23, kit.JerseyShade);
        HLine(22, 25, 24, kit.Collar);

        // Left & Right sleeves + sleeve cuffs + golden/wheat hands peeking cleanly (cut neatly by ClearLimbs when running)
        for (var y = 24; y <= 33; y++)
        {
            var sxL = y == 24 ? 7 : y <= 26 ? 5 : 4;
            var sxR = GridWidth - 1 - sxL;
            Px(sxL - 1, y, outline);
            HLine(sxL, 8, y, kit.SleevePrimary);
            HLine(sxL, 8, y, y >= 31 ? kit.Collar : y <= 25 ? kit.SleevePrimary : kit.SleeveShade);
            Px(sxR + 1, y, outline);
            HLine(39, sxR, y, y >= 31 ? kit.Collar : kit.SleeveShade);
        }
        // Bottom sleeve cuff outline & hands (cols 4..7 and 40..43, rows 34..36)
        HLine(4, 8, 33, kit.Collar);
        HLine(39, 43, 33, kit.Collar);
        HLine(4, 8, 32, kit.Trim);
        HLine(39, 43, 32, kit.Trim);
        FillRect(4, 34, 7, 36, outline);
        FillRect(5, 34, 6, 35, handSkin);
        FillRect(40, 34, 43, 36, outline);
        FillRect(41, 34, 42, 35, handSkin);

        // Optional shoulder stripes (Man Utd 3-stripes / Spurs navy shoulder band / Liverpool gold piping)
        if (kit.WhiteShouldersThreeStripes)
        {
            HLine(9, 15, 24, kit.Trim); HLine(32, 38, 24, kit.Trim);
            HLine(7, 13, 25, outline); HLine(34, 40, 25, outline);
            HLine(6, 12, 26, kit.Trim); HLine(35, 41, 26, kit.Trim);
        }
        else
        {
            HLine(10, 16, 24, kit.Collar);
            HLine(31, 37, 24, kit.Collar);
        }

        // Stylized club crest (right chest cols 29..34, rows 27..33)
        FillRect(29, 27, 34, 32, kit.CrestBg);
        HLine(30, 33, 33, kit.CrestBg);
        // Crest inner emblem pattern customized per club
        Px(31, 28, kit.CrestAccent); Px(32, 28, kit.CrestAccent);
        HLine(30, 33, 29, kit.CrestAccent);
        Px(31, 30, kit.CrestAccent); Px(32, 30, kit.CrestBg);
        Px(30, 31, kit.CrestAccent); Px(33, 31, kit.CrestAccent);
        Px(31, 32, kit.CrestAccent); Px(32, 32, kit.CrestAccent);

        // Kit maker emblem on left chest (cols 13..16, rows 28..30)
        Px(13, 29, kit.Trim); Px(14, 30, kit.Trim); Px(15, 29, kit.Trim); Px(16, 28, kit.Trim);

        // Sharp, crisp chest sponsor wordmark block (rows 35..38, cols 14..33)
        HLine(14, 33, 35, kit.SponsorColor);
        // Stylized pixel letterforms in sponsor bar so it genuinely reads like a football kit!
        Px(14, 36, kit.SponsorColor); Px(16, 36, kit.SponsorColor); Px(18, 36, kit.SponsorColor); Px(20, 36, kit.SponsorColor);
        Px(23, 36, kit.SponsorColor); Px(25, 36, kit.SponsorColor); Px(28, 36, kit.SponsorColor); Px(30, 36, kit.SponsorColor); Px(33, 36, kit.SponsorColor);
        HLine(14, 21, 37, kit.SponsorColor); HLine(23, 33, 37, kit.SponsorColor);
        HLine(16, 31, 38, kit.Trim);

        // Extra Man Utd tear drop splash resting on jersey upper chest
        if (kit.DepressedCrying)
        {
            Px(15, 26, tearLight); Px(15, 27, tearMid);
            Px(32, 26, tearLight);
        }

        // 4. Crisp Football Shorts (rows 43..47)
        FillRect(9, 43, 38, 47, outline);
        FillRect(10, 43, 22, 46, kit.Shorts);
        FillRect(25, 43, 37, 46, kit.Shorts);
        // Inner shorts divider & side stripes
        FillRect(23, 45, 24, 47, outline);
        HLine(10, 11, 44, kit.Trim); HLine(10, 11, 45, kit.Trim);
        HLine(36, 37, 44, kit.Trim); HLine(36, 37, 45, kit.Trim);
        HLine(10, 37, 47, outline);

        // 5. Legs, Football Socks & Cleats (rows 48..53)
        // Static legs/boots at rest (ClearLimbs cleanly trims these bottom rows when building 3D running sprints)
        FillRect(12, 48, 18, 53, outline);
        FillRect(29, 48, 35, 53, outline);
        FillRect(13, 48, 17, 50, kit.Socks);
        HLine(13, 17, 49, kit.Trim);
        FillRect(30, 48, 34, 50, kit.Socks);
        HLine(30, 34, 49, kit.Trim);
        // Little bread-colored knee strip & dark football boots
        HLine(13, 17, 48, handSkin);
        HLine(30, 34, 48, handSkin);
        FillRect(13, 51, 17, 52, Color.FromArgb(42, 34, 36));
        FillRect(30, 51, 34, 52, Color.FromArgb(42, 34, 36));
        Px(14, 51, Color.FromArgb(140, 146, 158));
        Px(31, 51, Color.FromArgb(140, 146, 158));

        // 6. Upscale razor-sharp 3x via NearestNeighbor to 144x162 inside 192x208 cell
        var drawW = GridWidth * PixelScale;
        var drawH = GridHeight * PixelScale;
        var outWidth = paddedCell ? CellWidth : drawW;
        var outHeight = paddedCell ? CellHeight : drawH;
        var destX = paddedCell ? (CellWidth - drawW) / 2 : 0;
        var destY = paddedCell ? CellHeight - 16 - drawH : 0;

        var result = new Bitmap(outWidth, outHeight, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;
        g.DrawImage(grid, new Rectangle(destX, destY, drawW, drawH), new Rectangle(0, 0, GridWidth, GridHeight), GraphicsUnit.Pixel);
        return result;
    }

    private static void PaintDistinctBreadHead(BreadKind kind, Action<int, int, Color> px, Action<int, int, int, Color> hline, Color outline)
    {
        switch (kind)
        {
            case BreadKind.BriocheBun:
            {
                // Tall plump glossy glazed Brioche Bun with butter specular shine
                var crustDark = Color.FromArgb(204, 102, 24);
                var crustMid = Color.FromArgb(238, 142, 46);
                var glazeShine = Color.FromArgb(255, 242, 188);
                var crumb = Color.FromArgb(255, 232, 166);
                var crumbRim = Color.FromArgb(248, 206, 118);

                for (var y = 0; y <= 23; y++)
                {
                    var left = y switch { 0 => 15, 1 => 11, 2 => 8, 3 => 6, 4 => 5, <= 8 => 4, 9 => 5, 10 => 6, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y >= 1 && y <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 6)
                        {
                            hline(innerL, innerR, y, y <= 2 ? crustMid : crustDark);
                            if (y == 3) hline(innerL + 2, innerR - 2, y, crustMid);
                        }
                        else if (y <= 9)
                        {
                            hline(innerL, innerR, y, crumbRim);
                            hline(innerL, innerL + 1, y, crustMid);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                        else
                        {
                            hline(innerL, innerR, y, crumb);
                            hline(innerL, innerL + 1, y, crustMid);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                // Brioche glossy butter sheen arcs on the domed top
                hline(16, 22, 3, glazeShine);
                hline(27, 32, 3, glazeShine);
                hline(14, 18, 4, glazeShine);
                break;
            }

            case BreadKind.SourdoughBoule:
            {
                // Round rustic Artisan Sourdough Boule with diagonal crust score slashes & flour dusting
                var crust = Color.FromArgb(184, 98, 36);
                var crustDark = Color.FromArgb(142, 70, 22);
                var flour = Color.FromArgb(252, 244, 224);
                var scoreInner = Color.FromArgb(254, 228, 174);
                var crumb = Color.FromArgb(246, 218, 162);

                for (var y = 1; y <= 23; y++)
                {
                    var left = y switch { 1 => 14, 2 => 10, 3 => 7, 4 => 5, 5 => 4, <= 12 => 4, 13 => 5, 14 => 6, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y is >= 2 and <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 7)
                        {
                            hline(innerL, innerR, y, y <= 3 ? crustDark : crust);
                        }
                        else
                        {
                            hline(innerL, innerR, y, crumb);
                            hline(innerL, innerL + 1, y, crust);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                // Classic artisan diagonal baker's slashes revealing cream crumb + flour speckles
                for (var i = 0; i < 4; i++)
                {
                    hline(13 + i, 16 + i, 4 + i, scoreInner);
                    hline(22 + i, 25 + i, 3 + i, scoreInner);
                    hline(31 + i, 33 + i, 4 + i, scoreInner);
                }
                px(11, 5, flour); px(19, 3, flour); px(28, 5, flour); px(35, 6, flour);
                px(12, 8, flour); px(24, 7, flour); px(34, 8, flour);
                break;
            }

            case BreadKind.WholemealRye:
            {
                // Hearty dark-crust Wholemeal Rye loaf with visible toasted oats/seed flecks
                var crust = Color.FromArgb(124, 66, 28);
                var crustDark = Color.FromArgb(88, 44, 16);
                var crumb = Color.FromArgb(216, 172, 114);
                var seedDark = Color.FromArgb(106, 56, 22);
                var seedOat = Color.FromArgb(244, 218, 168);

                for (var y = 1; y <= 23; y++)
                {
                    var left = y switch { 1 => 10, 2 => 7, 3 => 5, <= 10 => 4, 11 => 6, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y is >= 2 and <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 6)
                        {
                            hline(innerL, innerR, y, y <= 3 ? crustDark : crust);
                        }
                        else
                        {
                            hline(innerL, innerR, y, crumb);
                            hline(innerL, innerL + 1, y, crust);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                // Toasted oats & rye flecks across top crust and cheeks
                px(12, 3, seedOat); px(18, 4, seedOat); px(25, 3, seedOat); px(33, 4, seedOat);
                px(15, 5, seedDark); px(29, 5, seedDark);
                px(10, 12, seedDark); px(37, 13, seedDark); px(11, 20, seedOat); px(36, 20, seedDark);
                break;
            }

            case BreadKind.FrenchBaguette:
            {
                // Tall crusty French Baguette dome with prominent diagonal crisp golden slashes
                var crust = Color.FromArgb(228, 146, 52);
                var crustDark = Color.FromArgb(182, 102, 24);
                var crustLight = Color.FromArgb(248, 188, 96);
                var slashCrumb = Color.FromArgb(255, 242, 204);
                var faceCrumb = Color.FromArgb(254, 234, 184);

                for (var y = 0; y <= 23; y++)
                {
                    var left = y switch { 0 => 17, 1 => 13, 2 => 10, 3 => 8, <= 7 => 7, 8 => 6, <= 12 => 7, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y is >= 1 and <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 8)
                        {
                            hline(innerL, innerR, y, y <= 2 ? crustLight : y <= 6 ? crust : crustDark);
                        }
                        else
                        {
                            hline(innerL, innerR, y, faceCrumb);
                            hline(innerL, innerL + 1, y, crust);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                // Crisp diagonal baguette ear slashes on the tall upper crown
                for (var i = 0; i < 5; i++)
                {
                    hline(14 + i, 19 + i, 3 + i, slashCrumb);
                    hline(13 + i, 18 + i, 3 + i, crustLight);
                    hline(26 + i, 31 + i, 3 + i, slashCrumb);
                    hline(25 + i, 30 + i, 3 + i, crustLight);
                }
                break;
            }

            case BreadKind.ButterCroissant:
            {
                // Layered crescent Butter Croissant bread crown with curved flaky horns & pastry ridges
                var crust = Color.FromArgb(244, 152, 48);
                var crustDark = Color.FromArgb(196, 98, 20);
                var butterShine = Color.FromArgb(255, 214, 108);
                var crumb = Color.FromArgb(254, 232, 168);

                for (var y = 0; y <= 23; y++)
                {
                    var left = y switch { 0 => 17, 1 => 13, 2 => 9, 3 => 6, 4 => 4, <= 8 => 2, 9 => 3, 10 => 5, 11 => 7, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y is >= 1 and <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 8)
                        {
                            hline(innerL, innerR, y, y <= 2 ? butterShine : crust);
                            hline(innerL, innerL + 2, y, crustDark);
                            hline(innerR - 2, innerR, y, crustDark);
                        }
                        else
                        {
                            hline(innerL, innerR, y, crumb);
                            hline(innerL, innerL + 1, y, crust);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                // Flaky crescent seam grooves dividing the 3 croissant pastry segments!
                for (var y = 2; y <= 9; y++)
                {
                    px(15 - y / 3, y, crustDark);
                    px(16 - y / 3, y, outline);
                    px(32 + y / 3, y, crustDark);
                    px(31 + y / 3, y, outline);
                }
                hline(19, 28, 3, butterShine);
                hline(8, 12, 6, butterShine);
                hline(35, 39, 6, butterShine);
                break;
            }

            default:
            {
                // Classic Golden Sliced Toast Loaf (Liverpool FC) — mushroom crust ears
                var crust = Color.FromArgb(250, 143, 60);
                var crustDark = Color.FromArgb(216, 108, 34);
                var crustLight = Color.FromArgb(255, 186, 104);
                var crumb = Color.FromArgb(254, 228, 171);
                var crumbShade = Color.FromArgb(244, 206, 140);

                for (var y = 1; y <= 23; y++)
                {
                    var left = y switch { 1 => 10, 2 => 6, 3 => 5, <= 10 => 4, 11 => 5, 12 => 7, _ => 8 };
                    var right = GridWidth - 1 - left;
                    hline(left, right, y, outline);
                    if (y is >= 2 and <= 22)
                    {
                        var innerL = left + 2;
                        var innerR = right - 2;
                        if (y <= 6)
                        {
                            hline(innerL, innerR, y, y == 2 ? crustLight : y <= 4 ? crust : crustDark);
                        }
                        else
                        {
                            hline(innerL, innerR, y, y == 7 ? crumbShade : crumb);
                            hline(innerL, innerL + 1, y, crust);
                            hline(innerR - 1, innerR, y, crustDark);
                        }
                    }
                }
                break;
            }
        }
    }
}
