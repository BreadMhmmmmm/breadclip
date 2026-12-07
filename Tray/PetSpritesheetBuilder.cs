using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

/// <summary>
/// Generates a rich 20-row desktop companion spritesheet (192x208 cells) tailored
/// to each theme character: drag running left/right, signature theme personality
/// animations, distinct moods/emotions, and an inanimate mechanical Toaster.
/// </summary>
internal static class PetSpritesheetBuilder
{
    private const int CellWidth = 192, CellHeight = 208;

    private enum EyeExpression { Normal, Blink, HalfBlink, Happy, Shocked }

    internal static Bitmap[] BuildRow(Bitmap source, DesktopPetStyle style, int row, int length)
    {
        using var neutral = RenderNeutralCell(source, out var bodyRect);
        if (string.Equals(style.Id, "Toaster", StringComparison.OrdinalIgnoreCase))
            return BuildToasterRow(neutral, bodyRect, style, row, length);

        var eyes = DetectEyes(neutral, bodyRect);
        if (row is 1 or 2)
            return BuildRunningRow(neutral, bodyRect, eyes, style, dir: row == 1 ? 1 : -1, length);

        var isManUtd = string.Equals(style.Id, "ManUnited", StringComparison.OrdinalIgnoreCase);
        var frames = new Bitmap[length];
        for (var col = 0; col < length; col++)
        {
            var pose = PoseFor(style.Id, row, col, length);
            var expr = isManUtd && pose.Expression == EyeExpression.Happy ? EyeExpression.HalfBlink : pose.Expression;
            var cell = new Bitmap(CellWidth, CellHeight, PixelFormat.Format32bppPArgb);
            using var basePose = new Bitmap(neutral);
            ApplyEyeExpression(basePose, eyes, expr, style.Outline);

            using (var g = Graphics.FromImage(cell))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;

                var state = g.Save();
                var cx = bodyRect.Left + bodyRect.Width / 2f;
                var bottom = (float)bodyRect.Bottom;
                g.TranslateTransform(cx + pose.OffsetX, bottom + pose.OffsetY);
                g.RotateTransform(pose.TiltDeg);
                g.ScaleTransform(pose.ScaleX, pose.ScaleY);
                g.TranslateTransform(-cx, -bottom);
                g.DrawImageUnscaled(basePose, Point.Empty);
                g.Restore(state);

                DrawCharacterProps(g, bodyRect, style, row, col, length, pose);
            }
            frames[col] = cell;
        }
        return frames;
    }

    private static Bitmap RenderNeutralCell(Bitmap source, out Rectangle dest)
    {
        var canvas = new Bitmap(CellWidth, CellHeight, PixelFormat.Format32bppPArgb);
        if (source.Width == CellWidth && source.Height == CellHeight)
        {
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.DrawImageUnscaled(source, Point.Empty);
            }
            dest = VisibleBoundsOf(canvas);
        }
        else
        {
            const int maxWidth = 156;
            const int maxHeight = 164;
            var scale = Math.Min(maxWidth / (double)source.Width, maxHeight / (double)source.Height);
            var drawW = Math.Max(1, (int)Math.Round(source.Width * scale));
            var drawH = Math.Max(1, (int)Math.Round(source.Height * scale));
            dest = new Rectangle((CellWidth - drawW) / 2, CellHeight - 16 - drawH, drawW, drawH);

            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, dest);
            }
        }

        // Strip faint translucent anti-alias matte (< 72 alpha) so layered sprites never show a rectangular box around the pet.
        var bits = canvas.LockBits(new Rectangle(0, 0, CellWidth, CellHeight), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            var data = new byte[Math.Abs(bits.Stride) * CellHeight];
            Marshal.Copy(bits.Scan0, data, 0, data.Length);
            for (var i = 0; i < data.Length; i += 4)
            {
                if (data[i + 3] < 72)
                    data[i] = data[i + 1] = data[i + 2] = data[i + 3] = 0;
            }
            Marshal.Copy(data, 0, bits.Scan0, data.Length);
        }
        finally { canvas.UnlockBits(bits); }

        return canvas;
    }

    private static Rectangle VisibleBoundsOf(Bitmap bmp)
    {
        int l = bmp.Width, t = bmp.Height, r = -1, b = -1;
        var bits = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var data = new byte[Math.Abs(bits.Stride) * bmp.Height];
            Marshal.Copy(bits.Scan0, data, 0, data.Length);
            for (var y = 0; y < bmp.Height; y++)
            {
                var row = y * bits.Stride;
                for (var x = 0; x < bmp.Width; x++)
                    if (data[row + x * 4 + 3] >= 20)
                    { l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x); b = Math.Max(b, y); }
            }
        }
        finally { bmp.UnlockBits(bits); }
        return r >= l ? Rectangle.FromLTRB(l, t, r + 1, b + 1) : new Rectangle(24, 24, 144, 168);
    }

    private static Bitmap[] BuildRunningRow(Bitmap neutral, Rectangle bodyRect, EyeBounds? eyes, DesktopPetStyle style, int dir, int length)
    {
        var isFootball = DesktopPetCatalog.IsFootballPet(style.Id);
        var isManUtd = string.Equals(style.Id, "ManUnited", StringComparison.OrdinalIgnoreCase);
        var limbs = isFootball
            ? isManUtd
                ? new LimbColors(
                    FootFill: Color.FromArgb(46, 48, 54),
                    HandFill: Color.FromArgb(218, 174, 118),
                    Crust: Color.FromArgb(124, 66, 28),
                    Outline: Color.FromArgb(71, 31, 4),
                    CrumbTint: Color.FromArgb(216, 172, 114))
                : new LimbColors(
                    FootFill: style.Id.ToLowerInvariant() switch
                    {
                        "mancity" => Color.FromArgb(108, 171, 221),
                        "chelsea" => Color.FromArgb(228, 236, 248),
                        "spurs" => Color.FromArgb(236, 240, 248),
                        "arsenal" => Color.FromArgb(239, 1, 7),
                        _ => Color.FromArgb(200, 16, 46)
                    },
                    HandFill: Color.FromArgb(254, 198, 122),
                    Crust: style.Id.ToLowerInvariant() switch
                    {
                        "chelsea" => Color.FromArgb(184, 98, 36),
                        "mancity" => Color.FromArgb(238, 142, 46),
                        "spurs" => Color.FromArgb(228, 146, 52),
                        "arsenal" => Color.FromArgb(244, 152, 48),
                        _ => Color.FromArgb(250, 143, 60)
                    },
                    Outline: Color.FromArgb(71, 31, 4),
                    CrumbTint: Color.FromArgb(254, 228, 171))
            : SampleLimbColors(neutral, bodyRect, style);
        // Trim static standing feet AND protruding side hands so animated 3D running legs & swaying arms extend seamlessly from the body.
        var feetCutoffY = bodyRect.Bottom - Math.Max(12, (int)Math.Round(bodyRect.Height * (isFootball ? 0.115f : 0.14f)));
        var armTopY = bodyRect.Top + (int)Math.Round(bodyRect.Height * (isFootball ? 0.56f : 0.44f));
        var armTrimX = Math.Max(10, (int)Math.Round(bodyRect.Width * (isFootball ? 0.11f : 0.12f)));
        using var torsoNormal = new Bitmap(neutral);
        ClearLimbs(torsoNormal, bodyRect, feetCutoffY, armTopY, armTrimX, limbs.Outline);
        using var torsoHappy = new Bitmap(torsoNormal);
        ApplyEyeExpression(torsoHappy, eyes, isManUtd ? EyeExpression.HalfBlink : EyeExpression.Happy, limbs.Outline);
        using var depthSilhouette = BuildExtrusionDepth(torsoNormal, limbs.Crust);

        var backLegFill = ShadeColor(limbs.FootFill, 0.72f);
        var frontLegFill = limbs.FootFill;
        var shoeHighlight = ShadeColor(limbs.FootFill, 1.18f);
        var backHandFill = ShadeColor(limbs.HandFill, 0.74f);
        var frontHandFill = limbs.HandFill;
        var outline = limbs.Outline;

        var cx = bodyRect.Left + bodyRect.Width / 2f;
        var hipY = feetCutoffY - 6f;
        var shoulderY = bodyRect.Top + bodyRect.Height * 0.56f;
        var frames = new Bitmap[length];

        for (var col = 0; col < length; col++)
        {
            var phase = col / (float)length * (float)(Math.PI * 2.0);
            var swingFront = (float)Math.Sin(phase);
            var swingBack = (float)Math.Sin(phase + Math.PI);
            var bob = -Math.Abs((float)Math.Sin(phase)) * 11f;
            var tilt = dir * (12f + 2.5f * (float)Math.Cos(phase * 2f));
            var sy = 0.96f + 0.04f * (float)Math.Sin(phase * 2f);
            var showHappy = !isManUtd && col % 4 is 1 or 2;

            var cell = new Bitmap(CellWidth, CellHeight, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(cell))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;

                // 1. Trailing pixel dust puffs behind feet (and flying teardrops for Man United)
                DrawDragStreaks(g, bodyRect, dir, col, Color.FromArgb(185, limbs.CrumbTint));
                if (isManUtd)
                    DrawManUtdRainAndTears(g, bodyRect, col, running: true, runDir: dir);

                var bodyCenterX = cx + dir * 2f;
                var bodyBottomY = hipY + 12f + bob;

                // 2. Back leg + back arm in shaded matching body color behind the extruded torso
                DrawRunningLeg(g, bodyCenterX - dir * 10f, hipY + bob, swingBack, dir, outline, backLegFill, null);
                DrawRunningArm(g, bodyCenterX + dir * (bodyRect.Width * 0.28f), shoulderY + bob, swingFront, dir, outline, backHandFill);

                // 3. 3D 3/4 foreshortened torso with trailing side-depth crust extrusion
                void DrawTorsoLayer(Bitmap layer, float ox, float oy)
                {
                    var state = g.Save();
                    g.TranslateTransform(bodyCenterX + ox, bodyBottomY + oy);
                    g.RotateTransform(tilt);
                    g.ScaleTransform(0.84f, sy);
                    g.TranslateTransform(-cx, -bodyRect.Bottom);
                    g.DrawImageUnscaled(layer, Point.Empty);
                    g.Restore(state);
                }

                DrawTorsoLayer(depthSilhouette, -dir * 7f, 1.5f);
                DrawTorsoLayer(showHappy ? torsoHappy : torsoNormal, 0f, 0f);

                // 4. Front leg + front arm pumping dynamically in the foreground in exact pet colors
                DrawRunningLeg(g, bodyCenterX + dir * 9f, hipY + bob, swingFront, dir, outline, frontLegFill, shoeHighlight);
                DrawRunningArm(g, bodyCenterX - dir * (bodyRect.Width * 0.24f), shoulderY + bob, swingBack, dir, outline, frontHandFill);

                // 5. Dribble a rolling 8-bit soccer ball ahead of the pet scaled to its body width!
                if (isFootball)
                {
                    var ballRadius = Math.Max(9.5f, bodyRect.Width * 0.105f);
                    var tap = Math.Abs((float)Math.Sin(phase * 2f));
                    var dribbleX = Math.Clamp(bodyCenterX + dir * (bodyRect.Width * 0.42f + Math.Max(0f, swingFront) * 10f), ballRadius + 3f, CellWidth - ballRadius - 3f);
                    var dribbleY = Math.Clamp(bodyRect.Bottom - ballRadius - tap * 5f, ballRadius + 4f, CellHeight - ballRadius - 3f);
                    DrawPixelSoccerBall(g, dribbleX, dribbleY, radius: ballRadius, rotationDeg: dir * col * 45f);
                }
            }
            frames[col] = cell;
        }
        return frames;
    }

    private readonly record struct LimbColors(Color FootFill, Color HandFill, Color Crust, Color Outline, Color CrumbTint);

    private static LimbColors SampleLimbColors(Bitmap bmp, Rectangle body, DesktopPetStyle fallback)
    {
        Color AverageBand(int x0, int x1, int y0, int y1, Func<Color, bool> match, Color defaultColor)
        {
            long sr = 0, sg = 0, sb = 0;
            var n = 0;
            for (var y = Math.Max(0, y0); y < Math.Min(bmp.Height, y1); y++)
                for (var x = Math.Max(0, x0); x < Math.Min(bmp.Width, x1); x++)
                {
                    var p = bmp.GetPixel(x, y);
                    if (p.A < 200 || !match(p)) continue;
                    sr += p.R; sg += p.G; sb += p.B; n++;
                }
            return n == 0 ? defaultColor : Color.FromArgb(255, (int)(sr / n), (int)(sg / n), (int)(sb / n));
        }

        var footY0 = body.Bottom - Math.Max(14, (int)(body.Height * 0.16f));
        var footFill = AverageBand(body.Left, body.Right, footY0, body.Bottom,
            c => (c.R + c.G + c.B) / 3 >= 70, fallback.Crust);

        var handY0 = body.Top + (int)(body.Height * 0.46f);
        var handY1 = footY0;
        var handSpan = Math.Max(14, (int)(body.Width * 0.18f));
        var handFill = AverageBand(body.Left, body.Left + handSpan, handY0, handY1,
            c => (c.R + c.G + c.B) / 3 >= 70, footFill);
        if (handFill == footFill)
        {
            handFill = AverageBand(body.Right - handSpan, body.Right, handY0, handY1,
                c => (c.R + c.G + c.B) / 3 >= 70, footFill);
        }

        var outline = AverageBand(body.Left, body.Right, footY0, body.Bottom,
            c => (c.R + c.G + c.B) / 3 < 68, fallback.Outline);
        var crust = AverageBand(body.Left, body.Right, body.Top + (int)(body.Height * 0.25f), body.Bottom - 8,
            c => (c.R + c.G + c.B) / 3 is >= 70 and <= 205, footFill);

        return new LimbColors(footFill, handFill, crust, outline, ShadeColor(footFill, 1.25f));
    }

    private static Color ShadeColor(Color c, float factor) => Color.FromArgb(
        255,
        Math.Clamp((int)Math.Round(c.R * factor), 0, 255),
        Math.Clamp((int)Math.Round(c.G * factor), 0, 255),
        Math.Clamp((int)Math.Round(c.B * factor), 0, 255));

    private static void ClearLimbs(Bitmap bmp, Rectangle body, int cutoffY, int armTopY, int armTrimX, Color outline)
    {
        for (var y = Math.Max(0, cutoffY); y < bmp.Height; y++)
            for (var x = 0; x < bmp.Width; x++)
                bmp.SetPixel(x, y, Color.Transparent);

        // Trim protruding outer arms in the mid-lower torso band so running arms replace static side arms cleanly
        for (var y = Math.Max(0, armTopY); y < Math.Min(bmp.Height, cutoffY); y++)
        {
            for (var x = Math.Max(0, body.Left); x < Math.Min(bmp.Width, body.Left + armTrimX); x++)
                bmp.SetPixel(x, y, Color.Transparent);
            for (var x = Math.Max(0, body.Right - armTrimX); x < Math.Min(bmp.Width, body.Right); x++)
                bmp.SetPixel(x, y, Color.Transparent);
        }

        // Close bottom crust edge cleanly with 2px outline where feet were trimmed
        var yLine = Math.Clamp(cutoffY - 1, 1, bmp.Height - 1);
        for (var x = 4; x < bmp.Width - 4; x++)
        {
            if (bmp.GetPixel(x, yLine).A > 180 && bmp.GetPixel(x, yLine - 1).A > 180)
            {
                bmp.SetPixel(x, yLine, outline);
                bmp.SetPixel(x, yLine - 1, outline);
            }
        }
    }

    private static Bitmap BuildExtrusionDepth(Bitmap source, Color crustColor)
    {
        var depth = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
        var rect = new Rectangle(0, 0, source.Width, source.Height);
        var srcBits = source.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var dstBits = depth.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var bytes = new byte[Math.Abs(srcBits.Stride) * source.Height];
            Marshal.Copy(srcBits.Scan0, bytes, 0, bytes.Length);
            var sideR = (byte)Math.Clamp((int)(crustColor.R * 0.78f), 0, 255);
            var sideG = (byte)Math.Clamp((int)(crustColor.G * 0.78f), 0, 255);
            var sideB = (byte)Math.Clamp((int)(crustColor.B * 0.78f), 0, 255);
            for (var i = 0; i < bytes.Length; i += 4)
            {
                var a = bytes[i + 3];
                if (a == 0) continue;
                var scale = a / 255f;
                bytes[i] = (byte)(sideB * scale);
                bytes[i + 1] = (byte)(sideG * scale);
                bytes[i + 2] = (byte)(sideR * scale);
            }
            Marshal.Copy(bytes, 0, dstBits.Scan0, bytes.Length);
        }
        finally
        {
            source.UnlockBits(srcBits);
            depth.UnlockBits(dstBits);
        }
        return depth;
    }

    private static void DrawRunningLeg(Graphics g, float x, float y, float swing, int dir, Color outline, Color fill, Color? shoeHighlight)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(swing * 40f); // Extended running stride arc
        using var bOut = new SolidBrush(outline);
        using var bFill = new SolidBrush(fill);
        g.FillRectangle(bOut, -6, -4, 12, 22);
        g.FillRectangle(bOut, dir > 0 ? -5 : -13, 14, 18, 10);
        g.FillRectangle(bFill, -4, -2, 8, 18);
        g.FillRectangle(bFill, dir > 0 ? -3 : -11, 16, 14, 6);
        if (shoeHighlight is { } hi)
        {
            using var bHi = new SolidBrush(hi);
            g.FillRectangle(bHi, dir > 0 ? 1 : -8, 17, 7, 3);
        }
        g.Restore(state);
    }

    private static void DrawRunningArm(Graphics g, float x, float y, float swing, int dir, Color outline, Color fill)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(swing * 48f - dir * 18f);
        using var bOut = new SolidBrush(outline);
        using var bFill = new SolidBrush(fill);
        g.FillRectangle(bOut, -5, -4, 11, 18);
        g.FillRectangle(bOut, dir > 0 ? -3 : -6, 10, 10, 9);
        g.FillRectangle(bFill, -3, -2, 7, 14);
        g.FillRectangle(bFill, dir > 0 ? -1 : -4, 12, 6, 5);
        g.Restore(state);
    }

    private readonly record struct Pose(
        float OffsetX, float OffsetY, float ScaleX, float ScaleY,
        float TiltDeg, EyeExpression Expression, bool Sparkles, bool ExtraBlush = false);

    private static Pose PoseFor(string petId, int row, int col, int length)
    {
        var u = length > 1 ? col / (float)(length - 1) : 0f;
        var arc = (float)Math.Sin(u * Math.PI);
        var wave = (float)Math.Sin(u * Math.PI * 2f);
        var bounce2 = (float)Math.Abs(Math.Sin(u * Math.PI * 2f));
        if (DesktopPetCatalog.IsFootballPet(petId))
            return PoseForFootball(petId, row, col, length, u, arc, wave, bounce2);
        var isCalm = petId is "Matcha" or "Porcelain" or "After hours" or "Canvas";
        var isHype = petId is "Espresso" or "Blurple" or "Blurple Night" or "Breadify";

        return row switch
        {
            // Row 0: Idle & Blinks
            0 => col switch
            {
                1 => new(0, 0, 1.02f, 0.98f, 0, EyeExpression.Normal, false),
                2 => new(0, -3, 1.03f, 0.97f, 0, EyeExpression.Happy, false),
                3 => new(0, 0, 1.00f, 1.00f, 0, EyeExpression.HalfBlink, false),
                4 => new(0, 1, 1.01f, 0.99f, 0, EyeExpression.Blink, false),
                _ => new(0, 0, 1f, 1f, 0, EyeExpression.Normal, false)
            },
            // Row 1: Run Right (when dragging cursor right!)
            1 => new(
                bounce2 * 3f,
                -bounce2 * 12f + (col % 2 == 0 ? 2f : 0f),
                col % 2 == 0 ? 1.05f : 0.95f,
                col % 2 == 0 ? 0.94f : 1.06f,
                9f + wave * 3f,
                col % 3 == 0 ? EyeExpression.Happy : EyeExpression.Normal,
                false),
            // Row 2: Run Left (when dragging cursor left!)
            2 => new(
                -bounce2 * 3f,
                -bounce2 * 12f + (col % 2 == 0 ? 2f : 0f),
                col % 2 == 0 ? 1.05f : 0.95f,
                col % 2 == 0 ? 0.94f : 1.06f,
                -9f + wave * 3f,
                col % 3 == 0 ? EyeExpression.Happy : EyeExpression.Normal,
                false),
            // Row 3: Hover Greet
            3 => new(wave * 3f, -arc * 10f, 1f + 0.05f * arc, 1f - 0.04f * arc, wave * 5f,
                col is >= 1 and <= 2 ? EyeExpression.Happy : EyeExpression.Normal, false),
            // Row 4: Playful Shimmy
            4 => new(wave * 5f, -Math.Abs(wave) * 7f, 1f + 0.06f * Math.Abs(wave), 1f - 0.05f * Math.Abs(wave),
                wave * 8f, EyeExpression.Happy, col == 2),
            // Row 5: Error / Shocked
            5 => new((float)Math.Sin(u * Math.PI * 5f) * 6f, col % 2 == 0 ? -3f : 1f,
                col % 2 == 0 ? 0.96f : 1.04f, col % 2 == 0 ? 1.04f : 0.95f,
                (float)Math.Sin(u * Math.PI * 4f) * 5f,
                col < length - 1 ? EyeExpression.Shocked : EyeExpression.Normal, false),
            // Row 6: Stopped / Sleepy Rest
            6 => new(0, arc * 4f, 1f + 0.05f * arc, 1f - 0.06f * arc, -3f * arc,
                col is >= 1 and <= 4 ? EyeExpression.Blink : EyeExpression.HalfBlink, false),
            // Row 7: Excited Hop
            7 => new(0, -bounce2 * 16f,
                1f + 0.06f * (float)Math.Cos(u * Math.PI * 4f), 1f - 0.06f * (float)Math.Cos(u * Math.PI * 4f),
                wave * 4f, EyeExpression.Happy, col is 1 or 4),
            // Row 8: Curious Peek
            8 => new(wave * 6f, -arc * 6f, 1.01f, 0.99f, wave * 9f,
                col is 2 or 3 ? EyeExpression.HalfBlink : EyeExpression.Normal, false),
            // Row 9: Happy Dance
            9 => new(wave * 7f, -Math.Abs(wave) * 14f,
                1f + 0.07f * (1f - Math.Abs(wave)), 1f - 0.06f * (1f - Math.Abs(wave)),
                wave * 9f, EyeExpression.Happy, col % 2 == 1),
            // Row 10: Proud Cheer
            10 => new(wave * 4f, -arc * 18f,
                1f - 0.04f * arc, 1f + 0.06f * arc,
                wave * 5f, EyeExpression.Happy, col is >= 2 and <= 5),
            // Row 11: Unique Signature Personality A (per-character rhythm & motion!)
            11 => isCalm
                ? new(wave * 3f, -arc * 10f, 1f + 0.03f * arc, 1f - 0.02f * arc, wave * 4f, EyeExpression.Happy, true)
                : isHype
                    ? new(wave * 5f, -bounce2 * 15f, col % 2 == 0 ? 1.07f : 0.94f, col % 2 == 0 ? 0.93f : 1.07f, wave * 8f, EyeExpression.Happy, true)
                    : new(wave * 4f, -arc * 14f, 1f + 0.05f * arc, 1f - 0.04f * arc, wave * 7f, EyeExpression.Happy, true),
            // Row 12: Unique Signature Personality B
            12 => petId is "Espresso"
                ? new((col % 2 == 0 ? -2f : 2f), -bounce2 * 10f, 1.04f, 0.96f, wave * 6f, EyeExpression.Shocked, true)
                : petId is "Rose milk" or "Porcelain"
                    ? new(wave * 4f, -arc * 8f, 1.02f, 0.98f, wave * 10f, EyeExpression.Happy, true, ExtraBlush: true)
                    : new(-wave * 5f, -bounce2 * 13f, 1f + 0.04f * bounce2, 1f - 0.04f * bounce2, -wave * 6f, EyeExpression.Happy, true),
            // Row 13: Mood — Cozy / Content
            13 => new(wave * 2f, arc * 2f, 1f + 0.04f * arc, 1f - 0.04f * arc, wave * 3f,
                col is >= 1 and <= 4 ? EyeExpression.Happy : EyeExpression.Normal, false, ExtraBlush: true),
            // Row 14: Mood — Hyped / Overjoyed
            14 => new(wave * 6f, -(float)Math.Abs(Math.Sin(u * Math.PI * 3f)) * 18f,
                col % 2 == 0 ? 0.93f : 1.08f, col % 2 == 0 ? 1.07f : 0.92f,
                wave * 8f, EyeExpression.Happy, true),
            // Row 15: Mood — Shy / Flustered
            15 => new(arc * 4f, arc * 2f, 1f + 0.03f * arc, 1f - 0.03f * arc, -6f * arc,
                col is >= 2 and <= 4 ? EyeExpression.HalfBlink : EyeExpression.Normal, false, ExtraBlush: true),
            // Row 16: Mood — Curious / Thinking
            16 => new(arc * -4f, -arc * 4f, 1f, 1f, -10f * arc + wave * 3f,
                col is >= 2 and <= 4 ? EyeExpression.HalfBlink : EyeExpression.Normal, false),
            // Row 17: Victory / Clip Saved Celebration
            17 => new(wave * 3f, -bounce2 * 18f, 1f + 0.06f * (1f - bounce2), 1f + 0.04f * bounce2,
                wave * 6f, EyeExpression.Happy, true),
            // Row 18: Playful Boogie
            18 => new(wave * 8f, -bounce2 * 11f,
                1f + 0.06f * Math.Abs(wave), 1f - 0.06f * Math.Abs(wave),
                wave * 11f, col % 2 == 0 ? EyeExpression.Happy : EyeExpression.Normal, col % 2 == 0),
            // Row 19: Chill / Daydreaming
            _ => new(wave * 3f, -arc * 3f, 1.02f, 0.98f, wave * 4f,
                col is >= 1 and <= 4 ? EyeExpression.Blink : EyeExpression.HalfBlink, false)
        };
    }

    private static Pose PoseForFootball(string petId, int row, int col, int length, float u, float arc, float wave, float bounce2)
    {
        if (string.Equals(petId, "ManUnited", StringComparison.OrdinalIgnoreCase))
        {
            var sobShake = (col % 2 == 0 ? -2.2f : 2.2f) * Math.Max(0.35f, arc);
            return row switch
            {
                0 => col switch
                {
                    1 => new(0, 2, 1.02f, 0.97f, -2f, EyeExpression.HalfBlink, false),
                    2 => new(0, 3, 1.03f, 0.96f, -3f, EyeExpression.Blink, false),
                    3 or 4 => new(0, 2, 1.01f, 0.98f, -1f, EyeExpression.HalfBlink, false),
                    _ => new(0, 1, 1f, 0.99f, -1.5f, EyeExpression.Normal, false)
                },
                5 or 11 or 14 => new(sobShake * 1.4f, 4f + bounce2 * 2f, 1.04f, 0.94f, wave * 4f - 3f, EyeExpression.HalfBlink, false),
                6 or 15 or 19 => new(wave * 1.5f, 4f + arc * 3f, 1.03f, 0.95f, -5f * arc - 2f, EyeExpression.Blink, false),
                _ => new(sobShake, 3f + arc * 3f, 1.03f, 0.95f, -3f + wave * 3f,
                    col % 3 == 1 ? EyeExpression.Blink : EyeExpression.HalfBlink, false)
            };
        }

        // Reactive, emotional Premier League fans (Liverpool, ManCity, Chelsea): passionate cheers, anger at the ref, nervous tension, and keepie-uppies!
        return row switch
        {
            0 => col switch
            {
                1 => new(0, -1, 1.02f, 0.98f, 0, EyeExpression.Normal, false),
                2 => new(0, -4, 1.03f, 0.97f, 2f, EyeExpression.Happy, false),
                3 => new(0, 0, 1f, 1f, 0, EyeExpression.HalfBlink, false),
                4 => new(0, 1, 1.01f, 0.99f, 0, EyeExpression.Blink, false),
                _ => new(0, 0, 1f, 1f, 0, EyeExpression.Normal, false)
            },
            // Hover greet: energetic matchday jump
            3 => new(wave * 4f, -arc * 12f, 1f + 0.05f * arc, 1f - 0.04f * arc, wave * 6f, EyeExpression.Happy, false),
            // Chanting sway
            4 => new(wave * 6f, -bounce2 * 9f, 1.05f, 0.95f, wave * 9f, EyeExpression.Happy, col == 2),
            // Error OR Signature Row 11: FUMING ANGRY REF / VAR RAGE! Rapid stomp & fiery shake
            5 or 11 => new((float)Math.Sin(u * Math.PI * 6f) * 6.5f, col % 2 == 0 ? -5f : 2f,
                col % 2 == 0 ? 0.95f : 1.07f, col % 2 == 0 ? 1.05f : 0.92f,
                (float)Math.Sin(u * Math.PI * 5f) * 7f,
                col < length - 1 ? EyeExpression.Shocked : EyeExpression.Normal, false),
            // Half-time breather
            6 or 19 => new(wave * 2f, arc * 4f, 1.04f, 0.96f, -3f * arc,
                col is >= 1 and <= 4 ? EyeExpression.HalfBlink : EyeExpression.Normal, false),
            // Big Goal Celebrations!
            7 or 9 or 10 or 14 or 17 => new(wave * 5f, -bounce2 * 19f,
                col % 2 == 0 ? 0.94f : 1.07f, col % 2 == 0 ? 1.07f : 0.93f,
                wave * 8f, EyeExpression.Happy, true),
            // Matchday Keepie-Uppy Ball Juggling! (Row 12 & 18)
            12 or 18 => new(wave * 5f, -bounce2 * 12f, 1.03f, 0.97f, wave * 7f, EyeExpression.Happy, col % 2 == 0),
            // Nervous Edge-of-Seat VAR Tension (Rows 8, 13, 15, 16)
            _ => new((col % 2 == 0 ? -2.5f : 2.5f), -arc * 4f, 1.02f, 0.98f, -6f * arc + wave * 4f,
                col is >= 2 and <= 4 ? EyeExpression.HalfBlink : EyeExpression.Normal, false)
        };
    }

    private static Bitmap[] BuildToasterRow(Bitmap neutral, Rectangle bodyRect, DesktopPetStyle style, int row, int length)
    {
        // Locate top slot band, lever region on left side, and casing center cleanly on Toaster
        var slotTop = bodyRect.Top + (int)(bodyRect.Height * 0.12);
        var slotMidX = bodyRect.Left + bodyRect.Width / 2;
        var slotWidth = (int)(bodyRect.Width * 0.56);
        var slotRect = new Rectangle(slotMidX - slotWidth / 2, slotTop, slotWidth, 16);

        var frames = new Bitmap[length];
        for (var col = 0; col < length; col++)
        {
            var u = length > 1 ? col / (float)(length - 1) : 0f;
            var arc = (float)Math.Sin(u * Math.PI);
            var wave = (float)Math.Sin(u * Math.PI * 2f);
            var bounce2 = (float)Math.Abs(Math.Sin(u * Math.PI * 2f));

            float dx = 0, dy = 0, sx = 1f, sy = 1f, tilt = 0f;
            float toastPop = 0f, heatGlow = 0f, chromeGlint = -1f, smoke = 0f, coolSteam = 0f;
            var leverDown = false;
            var overheat = false;
            var sparkles = false;
            var runDir = 0;

            switch (row)
            {
                case 0: // Idle steel + periodic subtle chrome glint & preheat ember
                    chromeGlint = col is >= 2 and <= 4 ? (col - 2) / 2f : -1f;
                    heatGlow = col == 2 ? 0.25f : 0f;
                    break;
                case 1: // Run Right (inanimate inertia slide + trailing chrome streaks)
                    dx = 4f; dy = -bounce2 * 3f; tilt = 5.5f; sx = 1.03f; sy = 0.97f; runDir = 1; chromeGlint = u;
                    break;
                case 2: // Run Left
                    dx = -4f; dy = -bounce2 * 3f; tilt = -5.5f; sx = 1.03f; sy = 0.97f; runDir = -1; chromeGlint = 1f - u;
                    break;
                case 3: // Hover: warm coil glow + quick toast peek!
                    heatGlow = arc * 0.7f;
                    toastPop = arc * 0.45f;
                    chromeGlint = u;
                    break;
                case 4: // Playful mechanical lever click & coil flash
                    leverDown = col is 1 or 2;
                    dy = leverDown ? 3f : 0f;
                    sy = leverDown ? 0.95f : 1f;
                    sx = leverDown ? 1.03f : 1f;
                    heatGlow = col >= 2 ? 0.65f : 0.2f;
                    break;
                case 5: // Error: Overheat rattle + glowing red slots + smoke!
                    dx = (float)Math.Sin(u * Math.PI * 5f) * 6f;
                    dy = col % 2 == 0 ? -2f : 1f;
                    tilt = wave * 4f;
                    overheat = true;
                    heatGlow = 1f;
                    smoke = col < length - 1 ? 0.4f + 0.6f * u : 0f;
                    break;
                case 6: // Stop / Cooldown: fading amber slot + cooling steam wisp
                    heatGlow = (1f - u) * 0.45f;
                    coolSteam = arc;
                    break;
                case 7: // Toast Pop! (squash click -> golden slice pops up!)
                    dy = col == 0 ? 3f : col == 3 ? -3f : 0f;
                    sy = col == 0 ? 0.93f : 1f;
                    sx = col == 0 ? 1.05f : 1f;
                    toastPop = col == 0 ? 0f : arc * 0.95f;
                    heatGlow = col == 0 ? 0.9f : 0.4f * (1f - u);
                    sparkles = col is >= 2 and <= 4;
                    break;
                case 8: // Standby Preheat Pulse
                    heatGlow = arc * 0.85f;
                    chromeGlint = u;
                    break;
                case 9: // Double Toast Eject + Steam
                    toastPop = bounce2 * 1.0f;
                    heatGlow = 0.6f;
                    dy = col is 1 or 5 ? -4f : col % 2 == 0 ? 2f : 0f;
                    sy = col % 2 == 0 ? 0.95f : 1.03f;
                    coolSteam = 0.6f * arc;
                    sparkles = col % 2 == 1;
                    break;
                case 10: // Proud Ding!
                case 17: // Clip Saved Celebration! (Lever snaps -> big crisp toast pop -> sparkles!)
                    leverDown = col <= 1;
                    dy = leverDown ? 4f : col == 3 ? -4f : 0f;
                    sy = leverDown ? 0.92f : col == 3 ? 1.05f : 1f;
                    sx = leverDown ? 1.05f : 1f;
                    toastPop = col <= 1 ? 0.08f : (float)Math.Sin(Math.Clamp((u - 0.15f) / 0.85f, 0f, 1f) * Math.PI) * 1.15f;
                    heatGlow = leverDown ? 1f : 0.4f;
                    coolSteam = col >= 2 ? 0.7f * arc : 0f;
                    sparkles = col is >= 2 and <= 6;
                    break;
                case 11: // Signature A: Crisp Buttered Toast Pop
                    leverDown = col == 0;
                    toastPop = col == 0 ? 0f : arc * 1.10f;
                    heatGlow = col <= 2 ? 0.85f : 0.2f;
                    coolSteam = arc * 0.8f;
                    sparkles = col is >= 3 and <= 5;
                    break;
                case 12: // Signature B: Chrome Preheat Cycle
                    leverDown = col is >= 1 and <= 4;
                    dy = leverDown ? 3f : 0f;
                    sy = leverDown ? 0.95f : 1f;
                    heatGlow = arc;
                    chromeGlint = u;
                    break;
                case 13: // Cozy Keep-Warm Glow
                    heatGlow = 0.35f + 0.35f * arc;
                    coolSteam = 0.35f * arc;
                    break;
                case 14: // Heavy Rumble Pop-Pop!
                    dx = wave * 3f;
                    dy = -bounce2 * 6f;
                    tilt = wave * 4f;
                    toastPop = bounce2 * 0.9f;
                    heatGlow = 0.8f;
                    sparkles = true;
                    break;
                case 15: // Quiet Warm Ember
                    heatGlow = 0.55f * arc;
                    chromeGlint = arc;
                    break;
                case 16: // Diagnostic Click-Test (lever cycle + chrome sweep)
                    leverDown = col % 3 == 1;
                    chromeGlint = u;
                    heatGlow = leverDown ? 0.8f : 0.15f;
                    break;
                case 18: // Mechanical Groove (rhythmic rumble tilt)
                    dx = wave * 4f; dy = -bounce2 * 5f; tilt = wave * 5f;
                    toastPop = 0.35f * bounce2; chromeGlint = u; sparkles = col % 2 == 0;
                    break;
                default: // 19: Standby Cooling Idle
                    chromeGlint = u;
                    coolSteam = 0.4f * arc;
                    break;
            }

            var cell = new Bitmap(CellWidth, CellHeight, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(cell))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;

                var state = g.Save();
                var cx = bodyRect.Left + bodyRect.Width / 2f;
                var bottom = (float)bodyRect.Bottom;
                g.TranslateTransform(cx + dx, bottom + dy);
                g.RotateTransform(tilt);
                g.ScaleTransform(sx, sy);
                g.TranslateTransform(-cx, -bottom);

                // Measure both Toaster bread slits so toast pops directly FROM inside the 2 slits cleanly!
                var slitX = bodyRect.Left + (int)Math.Round(bodyRect.Width * 0.27f);
                var slitW = (int)Math.Round(bodyRect.Width * 0.50f);
                var backLipY = bodyRect.Top + (int)Math.Round(bodyRect.Height * 0.132f);
                var frontLipY = bodyRect.Top + (int)Math.Round(bodyRect.Height * 0.272f);

                // 1. Back top rim of toaster (above back slit)
                var layerClip = g.Save();
                g.SetClip(new RectangleF(0, 0, CellWidth, backLipY), CombineMode.Intersect);
                g.DrawImageUnscaled(neutral, Point.Empty);
                g.Restore(layerClip);

                // 2. Back slit heating glow + back toast slice emerging directly out of Slot 1!
                if (heatGlow > 0.05f)
                {
                    var alpha = Math.Clamp((int)Math.Round(175 * heatGlow), 0, 220);
                    var glowColor = overheat ? Color.FromArgb(alpha, 255, 64, 48) : Color.FromArgb(alpha, 255, 146, 52);
                    using var glowBrush = new SolidBrush(glowColor);
                    g.FillRectangle(glowBrush, slitX + 4, backLipY - 9, slitW - 8, 8);
                }
                if (toastPop > 0.04f)
                {
                    layerClip = g.Save();
                    g.SetClip(new RectangleF(0, 0, CellWidth, backLipY), CombineMode.Intersect);
                    DrawPoppingToast(g, new Rectangle(slitX, backLipY - 6, slitW, 10), toastPop * 0.90f, backSlice: true);
                    g.Restore(layerClip);
                }

                // 3. Chrome bridge between Slot 1 & Slot 2 (naturally occludes base of back slice)
                layerClip = g.Save();
                g.SetClip(new RectangleF(0, backLipY, CellWidth, Math.Max(1, frontLipY - backLipY)), CombineMode.Intersect);
                g.DrawImageUnscaled(neutral, Point.Empty);
                g.Restore(layerClip);

                // 4. Front slit heating glow + front buttered toast slice emerging directly out of Slot 2!
                if (heatGlow > 0.05f)
                {
                    var alpha = Math.Clamp((int)Math.Round(185 * heatGlow), 0, 225);
                    var glowColor = overheat ? Color.FromArgb(alpha, 255, 64, 48) : Color.FromArgb(alpha, 255, 146, 52);
                    using var glowBrush = new SolidBrush(glowColor);
                    g.FillRectangle(glowBrush, slitX + 3, frontLipY - 10, slitW - 6, 9);
                }
                if (toastPop > 0.04f)
                {
                    layerClip = g.Save();
                    g.SetClip(new RectangleF(0, 0, CellWidth, frontLipY), CombineMode.Intersect);
                    DrawPoppingToast(g, new Rectangle(slitX, frontLipY - 6, slitW, 10), toastPop, backSlice: false);
                    g.Restore(layerClip);
                }

                // 5. Front chrome casing below Slot 2 (naturally occludes base of front slice inside Slot 2)
                layerClip = g.Save();
                g.SetClip(new RectangleF(0, frontLipY, CellWidth, CellHeight - frontLipY), CombineMode.Intersect);
                g.DrawImageUnscaled(neutral, Point.Empty);
                g.Restore(layerClip);

                // Depress side lever notch visually when pressed down
                if (leverDown)
                {
                    using var leverInk = new SolidBrush(Color.FromArgb(240, 34, 38, 48));
                    using var leverSilver = new SolidBrush(Color.FromArgb(230, 198, 206, 218));
                    var lx = Math.Max(4, bodyRect.Left + 2);
                    var ly = bodyRect.Top + (int)(bodyRect.Height * 0.56);
                    g.FillRectangle(leverInk, lx - 3, ly, 10, 12);
                    g.FillRectangle(leverSilver, lx - 1, ly + 2, 6, 8);
                }

                // Sleek metallic chrome glint sweep strictly clipped to the front casing
                if (chromeGlint >= 0f)
                {
                    var casingRect = new Rectangle(
                        bodyRect.Left + (int)(bodyRect.Width * 0.16f),
                        bodyRect.Top + (int)(bodyRect.Height * 0.34f),
                        Math.Max(16, (int)(bodyRect.Width * 0.68f)),
                        Math.Max(12, (int)(bodyRect.Height * 0.44f)));
                    var gx = casingRect.Left + (int)(chromeGlint * Math.Max(4, casingRect.Width - 12));
                    var glintState = g.Save();
                    g.SetClip(casingRect, CombineMode.Intersect);
                    using var glint = new SolidBrush(Color.FromArgb(85, 255, 255, 255));
                    g.FillRectangle(glint, gx, casingRect.Top, 12, casingRect.Height);
                    g.Restore(glintState);
                }

                g.Restore(state);

                // Drag inertia streaks
                if (runDir != 0)
                    DrawDragStreaks(g, bodyRect, runDir, col, Color.FromArgb(165, 210, 220, 235));

                // Rising steam / overheat smoke / ding sparkles
                if (coolSteam > 0.05f) DrawSteamWisps(g, slotRect, u, coolSteam, smoky: false);
                if (smoke > 0.05f) DrawSteamWisps(g, slotRect, u, smoke, smoky: true);
                if (overheat) DrawAlertBadge(g, bodyRect, col);
                if (sparkles) DrawAccentSparkles(g, bodyRect, col, style);
            }
            frames[col] = cell;
        }
        return frames;
    }

    private static void DrawPoppingToast(Graphics g, Rectangle slotRect, float popAmount, bool backSlice)
    {
        var toastW = Math.Max(34, (int)(slotRect.Width * (backSlice ? 0.72f : 0.78f)));
        var toastH = (int)((backSlice ? 44 : 50) * Math.Clamp(popAmount, 0f, 1.25f));
        if (toastH < 4) return;
        var tx = slotRect.Left + (slotRect.Width - toastW) / 2 + (backSlice ? -2 : 2);
        var ty = slotRect.Bottom - toastH;

        using var outline = new SolidBrush(Color.FromArgb(71, 31, 4));
        using var crust = new SolidBrush(backSlice ? Color.FromArgb(206, 118, 44) : Color.FromArgb(236, 142, 56));
        using var crumb = new SolidBrush(backSlice ? Color.FromArgb(240, 210, 152) : Color.FromArgb(254, 228, 171));
        using var butter = new SolidBrush(Color.FromArgb(255, 236, 98));

        // Mushroom toast silhouette with rounded crust ears emerging straight from the slot
        g.FillRectangle(outline, tx - 2, ty - 2, toastW + 4, toastH + 6);
        g.FillRectangle(outline, tx - 5, ty + 2, toastW + 10, Math.Min(18, toastH));
        g.FillRectangle(crust, tx, ty, toastW, toastH + 4);
        g.FillRectangle(crust, tx - 3, ty + 4, toastW + 6, Math.Min(14, toastH));
        if (toastW > 12 && toastH > 10)
            g.FillRectangle(crumb, tx + 4, ty + 5, toastW - 8, Math.Max(4, toastH - 6));
        if (!backSlice && toastH > 20)
        {
            var bx = tx + toastW / 2 - 5;
            var by = ty + Math.Min(toastH / 2 - 2, 16);
            g.FillRectangle(outline, bx - 1, by - 1, 12, 8);
            g.FillRectangle(butter, bx, by, 10, 6);
        }
    }

    private static void DrawSteamWisps(Graphics g, Rectangle slotRect, float phase, float alphaScale, bool smoky)
    {
        var baseA = Math.Clamp((int)Math.Round((smoky ? 170 : 140) * alphaScale), 0, 220);
        using var brush = new SolidBrush(smoky ? Color.FromArgb(baseA, 128, 134, 146) : Color.FromArgb(baseA, 240, 246, 255));
        for (var i = 0; i < 3; i++)
        {
            var sx = slotRect.Left + (int)(slotRect.Width * (0.25 + i * 0.25)) + (int)(Math.Sin((phase + i * 0.3f) * Math.PI * 2f) * 5f);
            var sy = Math.Max(4, slotRect.Top - 10 - (int)(phase * 28f) - i * 8);
            var size = smoky ? 8 : 5;
            g.FillRectangle(brush, sx, sy, size, size);
        }
    }

    private static void DrawDragStreaks(Graphics g, Rectangle body, int runDir, int col, Color dustColor)
    {
        using var dust = new SolidBrush(dustColor);
        var puffShift = (col % 3) * 5;
        // Trail behind movement direction (runDir > 0 = moving right -> dust on left; runDir < 0 -> dust on right)
        var baseX = runDir > 0 ? Math.Max(4, body.Left - 8 - puffShift) : Math.Min(CellWidth - 12, body.Right + 2 + puffShift);
        var by = body.Bottom - 16;
        g.FillRectangle(dust, baseX, by, 7, 5);
        g.FillRectangle(dust, runDir > 0 ? baseX - 7 : baseX + 8, by + 4, 5, 4);
        g.FillRectangle(dust, runDir > 0 ? baseX - 3 : baseX + 4, by - 9, 4, 4);
    }

    private static void DrawAlertBadge(Graphics g, Rectangle body, int col)
    {
        using var accent = new SolidBrush(Color.FromArgb(245, 255, 112, 92));
        var sx = Math.Min(CellWidth - 12, body.Right + 4);
        var sy = Math.Max(6, body.Top + 4 - (col % 2) * 3);
        g.FillRectangle(accent, sx, sy, 5, 14);
        g.FillRectangle(accent, sx, sy + 18, 5, 5);
    }

    private static void DrawAccentSparkles(Graphics g, Rectangle body, int col, DesktopPetStyle style)
    {
        using var spark1 = new SolidBrush(Color.FromArgb(235, WindowTheme.Accent));
        using var spark2 = new SolidBrush(Color.FromArgb(220, style.Crumb));
        var phase = col % 2 == 0 ? 0 : 3;
        g.FillRectangle(spark1, Math.Max(4, body.Left - 8), Math.Max(8, body.Top + 12 - phase), 5, 5);
        g.FillRectangle(spark2, Math.Min(CellWidth - 9, body.Right + 4), Math.Max(8, body.Top + 20 + phase), 5, 5);
        g.FillRectangle(spark1, body.Left + body.Width / 2 - 2, Math.Max(4, body.Top - 10 - phase), 4, 4);
    }

    private static void DrawCharacterProps(Graphics g, Rectangle body, DesktopPetStyle style, int row, int col, int length, Pose pose)
    {
        if (DesktopPetCatalog.IsFootballPet(style.Id))
        {
            DrawFootballCharacterProps(g, body, style, row, col, length, pose);
            return;
        }
        // 1. Running drag dust puffs (Rows 1 & 2)
        if (row is 1 or 2)
        {
            DrawDragStreaks(g, body, row == 1 ? 1 : -1, col, Color.FromArgb(175, style.Crumb));
        }
        // 2. Shocked '!' badge (Row 5)
        else if (row == 5 && col < length - 1)
        {
            DrawAlertBadge(g, body, col);
        }
        // 3. Sleepy / Daydream 'z' (Rows 6 & 19)
        else if (row is 6 or 19 && col is >= 2 and <= 4)
        {
            using var zBrush = new SolidBrush(Color.FromArgb(215, style.Crumb));
            var zx = Math.Min(CellWidth - 16, body.Right + 2);
            var zy = Math.Max(8, body.Top + 8 - (col - 2) * 5);
            g.FillRectangle(zBrush, zx, zy, 9, 2);
            g.FillRectangle(zBrush, zx + 4, zy + 2, 3, 2);
            g.FillRectangle(zBrush, zx + 2, zy + 4, 3, 2);
            g.FillRectangle(zBrush, zx, zy + 6, 9, 2);
        }
        // 4. Curious '?' dots (Row 16)
        else if (row == 16 && col is >= 1 and <= 4)
        {
            using var qBrush = new SolidBrush(Color.FromArgb(225, WindowTheme.Accent));
            var qx = Math.Min(CellWidth - 18, body.Right);
            var qy = Math.Max(6, body.Top + 14 - col * 3);
            g.FillRectangle(qBrush, qx, qy + 8, 4, 4);
            g.FillRectangle(qBrush, qx + 5, qy + 3, 4, 4);
            g.FillRectangle(qBrush, qx + 10, qy - 2, 5, 5);
        }
        // 5. Shy / Cozy rosy heart puff (Rows 13 & 15, or signature Rose milk / Porcelain)
        if (pose.ExtraBlush && col is >= 1 and <= 4)
        {
            using var heart = new SolidBrush(Color.FromArgb(225, style.Cheek));
            var hx = Math.Max(6, body.Left - 2);
            var hy = Math.Max(6, body.Top + 12 - col * 3);
            g.FillRectangle(heart, hx, hy, 4, 4);
            g.FillRectangle(heart, hx + 6, hy, 4, 4);
            g.FillRectangle(heart, hx + 1, hy + 3, 8, 4);
            g.FillRectangle(heart, hx + 3, hy + 6, 4, 3);
        }

        // 6. Theme signature pixel personality props on Rows 11 & 12
        if (row is 11 or 12)
        {
            var floatUp = col * 3;
            switch (style.Id)
            {
                case "Matcha" or "Breadify":
                    using (var leaf = new SolidBrush(Color.FromArgb(225, 134, 212, 118)))
                    {
                        g.FillRectangle(leaf, Math.Max(6, body.Left - 6), Math.Max(8, body.Top + 18 - floatUp), 6, 4);
                        g.FillRectangle(leaf, Math.Min(CellWidth - 12, body.Right + 2), Math.Max(8, body.Top + 26 - floatUp), 6, 4);
                    }
                    break;
                case "Blurple" or "Blurple Night":
                    // Floating pixel music note ♪
                    using (var note = new SolidBrush(Color.FromArgb(235, 128, 144, 255)))
                    {
                        var nx = Math.Min(CellWidth - 16, body.Right);
                        var ny = Math.Max(6, body.Top + 18 - floatUp);
                        g.FillRectangle(note, nx, ny + 6, 5, 5);
                        g.FillRectangle(note, nx + 3, ny, 3, 9);
                        g.FillRectangle(note, nx + 3, ny, 7, 3);
                    }
                    break;
                case "Espresso":
                    // Rising warm coffee steam
                    using (var steam = new SolidBrush(Color.FromArgb(190, 238, 204, 168)))
                    {
                        g.FillRectangle(steam, body.Left + body.Width / 2 - 14 + (col % 2) * 3, Math.Max(4, body.Top - 8 - floatUp), 4, 7);
                        g.FillRectangle(steam, body.Left + body.Width / 2 + 8 - (col % 2) * 3, Math.Max(4, body.Top - 12 - floatUp), 4, 7);
                    }
                    break;
                case "Tidal":
                    // Floating sea glass bubbles
                    using (var bubble = new SolidBrush(Color.FromArgb(200, 142, 236, 244)))
                    {
                        g.FillRectangle(bubble, Math.Max(6, body.Left - 4), Math.Max(6, body.Top + 24 - floatUp), 6, 6);
                        g.FillRectangle(bubble, Math.Min(CellWidth - 10, body.Right), Math.Max(6, body.Top + 14 - floatUp), 4, 4);
                    }
                    break;
                case "Daylight":
                    // Warm golden sun rays above
                    using (var sun = new SolidBrush(Color.FromArgb(225, 255, 214, 96)))
                    {
                        g.FillRectangle(sun, body.Left + body.Width / 2 - 2, Math.Max(2, body.Top - 16), 4, 8);
                        g.FillRectangle(sun, body.Left + body.Width / 2 - 18, Math.Max(4, body.Top - 12), 5, 5);
                        g.FillRectangle(sun, body.Left + body.Width / 2 + 13, Math.Max(4, body.Top - 12), 5, 5);
                    }
                    break;
            }
        }

        if (pose.Sparkles) DrawAccentSparkles(g, body, col, style);
    }

    private static void DrawFootballCharacterProps(Graphics g, Rectangle body, DesktopPetStyle style, int row, int col, int length, Pose pose)
    {
        if (string.Equals(style.Id, "ManUnited", StringComparison.OrdinalIgnoreCase))
        {
            DrawManUtdRainAndTears(g, body, col, running: false, runDir: 0, showCloud: row >= 3, showPuddle: row is >= 5 and <= 19);
            return;
        }

        // Matchday emotions for Liverpool, ManCity, Chelsea
        if (row is 5 or 11 && col < length - 1)
        {
            // Angry cross-vein & rising steam puffs
            var vx = Math.Min(CellWidth - 18, body.Right - 14);
            var vy = Math.Max(6, body.Top + 14 - (col % 2) * 3);
            using var anger = new SolidBrush(Color.FromArgb(245, 255, 62, 54));
            g.FillRectangle(anger, vx, vy, 5, 5);
            g.FillRectangle(anger, vx + 8, vy, 5, 5);
            g.FillRectangle(anger, vx + 3, vy + 4, 7, 3);
            g.FillRectangle(anger, vx, vy + 8, 5, 5);
            g.FillRectangle(anger, vx + 8, vy + 8, 5, 5);

            var puffY = Math.Max(4, body.Top - 8 - col * 3);
            using var steam = new SolidBrush(Color.FromArgb(215, 255, 118, 92));
            g.FillRectangle(steam, body.Left + body.Width / 2 - 18, puffY, 6, 6);
            g.FillRectangle(steam, body.Left + body.Width / 2 + 12, puffY + 3, 6, 6);
        }
        else if (row is 12 or 18)
        {
            // Keepie-uppy pixel soccer ball juggling near right foot (scaled cleanly to mascot size)
            var ballRadius = Math.Max(9f, body.Width * 0.10f);
            var phase = col / (float)Math.Max(1, length - 1);
            var arc = (float)Math.Abs(Math.Sin(phase * Math.PI * 2f));
            var bx = Math.Min(CellWidth - ballRadius - 4f, body.Right + 4);
            var by = body.Bottom - 16f - arc * 26f;
            DrawPixelSoccerBall(g, bx, by, radius: ballRadius, rotationDeg: col * 36f);
        }
        else if (row is 8 or 13 or 15 or 16 && col is >= 1 and <= 5)
        {
            // Nervous matchday sweat drop sliding down forehead/cheek
            using var sweat = new SolidBrush(Color.FromArgb(220, 122, 212, 255));
            using var hi = new SolidBrush(Color.FromArgb(245, 224, 248, 255));
            var sx = Math.Min(CellWidth - 14, body.Right - 8);
            var sy = body.Top + 20 + col * 4;
            g.FillRectangle(sweat, sx + 2, sy - 4, 4, 4);
            g.FillRectangle(sweat, sx, sy, 8, 8);
            g.FillRectangle(hi, sx + 2, sy + 2, 2, 3);
        }

        if (pose.Sparkles)
        {
            // Club-colored stadium confetti!
            var phase = col % 2 == 0 ? 0 : 4;
            using var primary = new SolidBrush(Color.FromArgb(240, style.Crust));
            using var white = new SolidBrush(Color.FromArgb(235, 248, 250, 255));
            using var gold = new SolidBrush(Color.FromArgb(235, 255, 218, 82));
            g.FillRectangle(primary, Math.Max(4, body.Left - 8), Math.Max(8, body.Top + 12 - phase), 6, 6);
            g.FillRectangle(white, Math.Min(CellWidth - 10, body.Right + 2), Math.Max(8, body.Top + 18 + phase), 6, 6);
            g.FillRectangle(gold, body.Left + body.Width / 2 - 3, Math.Max(4, body.Top - 12 - phase), 6, 6);
        }
    }

    private static void DrawManUtdRainAndTears(Graphics g, Rectangle body, int col, bool running, int runDir, bool showCloud = false, bool showPuddle = false)
    {
        var phase = col % 4;
        using var tear1 = new SolidBrush(Color.FromArgb(230, 108, 200, 255));
        using var tear2 = new SolidBrush(Color.FromArgb(215, 72, 164, 240));
        using var highlight = new SolidBrush(Color.FromArgb(240, 215, 245, 255));

        if (running)
        {
            // Streaming wind-swept tears flying behind while running!
            var tailDir = runDir > 0 ? -1 : 1;
            var tx = body.Left + body.Width / 2 + tailDir * (22 + phase * 6);
            var ty = body.Top + 42;
            g.FillRectangle(tear1, Math.Clamp(tx, 4, CellWidth - 10), ty, 6, 4);
            g.FillRectangle(tear2, Math.Clamp(tx + tailDir * 9, 4, CellWidth - 10), ty + 4, 5, 4);
            return;
        }

        // Dropping crystal pixel tears from left & right eye columns
        var eyeY = body.Top + (int)(body.Height * 0.34f);
        var lx = body.Left + (int)(body.Width * 0.31f);
        var rx = body.Left + (int)(body.Width * 0.67f);
        var dropY1 = eyeY + (phase * 7) % 24;
        var dropY2 = eyeY + ((phase + 2) * 7) % 24;
        g.FillRectangle(tear1, lx - 3, dropY1, 5, 7);
        g.FillRectangle(highlight, lx - 2, dropY1 + 1, 2, 2);
        g.FillRectangle(tear2, rx - 2, dropY2, 5, 7);
        g.FillRectangle(highlight, rx - 1, dropY2 + 1, 2, 2);

        if (showCloud)
        {
            var cx = body.Left + body.Width / 2 - 20;
            var cy = Math.Max(2, body.Top - 18);
            using var cloudDark = new SolidBrush(Color.FromArgb(210, 96, 106, 122));
            using var cloudLight = new SolidBrush(Color.FromArgb(220, 134, 146, 166));
            g.FillRectangle(cloudDark, cx + 4, cy + 4, 34, 10);
            g.FillRectangle(cloudLight, cx + 10, cy, 20, 8);
            // Pixel raindrops falling from cloud
            var dropShift = (col % 3) * 4;
            g.FillRectangle(tear2, cx + 8, cy + 16 + dropShift, 3, 5);
            g.FillRectangle(tear1, cx + 20, cy + 14 + ((dropShift + 4) % 8), 3, 5);
            g.FillRectangle(tear2, cx + 30, cy + 16 + ((dropShift + 2) % 8), 3, 5);
        }

        if (showPuddle)
        {
            using var puddle = new SolidBrush(Color.FromArgb(170, 82, 168, 240));
            using var shimmer = new SolidBrush(Color.FromArgb(210, 178, 228, 255));
            var pw = 56 + (col % 2) * 6;
            var px = body.Left + (body.Width - pw) / 2;
            var py = body.Bottom - 5;
            g.FillRectangle(puddle, px, py, pw, 5);
            g.FillRectangle(shimmer, px + 10 + (col % 3) * 5, py + 1, 10, 2);
        }
    }

    private static readonly Lazy<Bitmap> PixelSoccerBallSprite = new(CreatePixelSoccerBallSprite);

    private static Bitmap CreatePixelSoccerBallSprite()
    {
        // High-craft 32x32 16-bit shaded classic Telstar soccer ball with crisp dark outline, spherical shading & pentagon seam lines
        const int sz = 32;
        var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
        const float half = (sz - 1) / 2f;
        const float outerR = 14.6f;
        const float innerR = 12.8f;

        // 6 pentagon centers on unit sphere projection (1 center + 5 surrounding around rim)
        PointF[] centers =
        [
            new(0f, 0.04f),
            new(0f, -0.78f),
            new(0.76f, -0.24f),
            new(0.48f, 0.70f),
            new(-0.48f, 0.70f),
            new(-0.76f, -0.24f)
        ];

        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var nx = (x - half) / innerR;
                var ny = (y - half) / innerR;
                var distPx = MathF.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                if (distPx > outerR) continue;

                // Crisp 1.8px dark outer outline
                if (distPx > innerR)
                {
                    bmp.SetPixel(x, y, Color.FromArgb(255, 22, 24, 30));
                    continue;
                }

                // Spherical lighting (top-left specular light -> cool grey-blue lower-right rim shadow)
                var nz = MathF.Sqrt(Math.Max(0f, 1f - nx * nx - ny * ny));
                var light = Math.Clamp(0.42f * (-nx) + 0.48f * (-ny) + 0.76f * nz, 0f, 1.15f);

                // Closest & second-closest pentagon Voronoi distance for authentic black pentagon panels + crisp panel seams!
                var dMin = 99f;
                var dSecond = 99f;
                var bestIdx = 0;
                for (var i = 0; i < centers.Length; i++)
                {
                    var dx = nx - centers[i].X;
                    var dy = ny - centers[i].Y;
                    // Foreshorten panels slightly toward rim
                    var d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < dMin) { dSecond = dMin; dMin = d; bestIdx = i; }
                    else if (d < dSecond) { dSecond = d; }
                }

                var panelRadius = bestIdx == 0 ? 0.34f : 0.31f;
                if (dMin < panelRadius)
                {
                    // Charcoal-black pentagon leather with subtle specular glint on top face
                    var tone = light > 0.85f ? 52 : light > 0.55f ? 34 : 20;
                    bmp.SetPixel(x, y, Color.FromArgb(255, tone, tone + 2, tone + 6));
                }
                else if (dSecond - dMin < 0.085f)
                {
                    // Crisscross grey panel seam groove
                    var seam = light > 0.7f ? 158 : 112;
                    bmp.SetPixel(x, y, Color.FromArgb(255, seam, seam + 4, seam + 12));
                }
                else
                {
                    // Multi-tone leather white shading
                    var r = Math.Clamp((int)Math.Round(178 + light * 74), 170, 255);
                    var gr = Math.Clamp((int)Math.Round(184 + light * 70), 176, 255);
                    var b = Math.Clamp((int)Math.Round(196 + light * 59), 188, 255);
                    // Highlight gloss pixel cluster top-left
                    if (nx is >= -0.58f and <= -0.25f && ny is >= -0.58f and <= -0.25f)
                        r = gr = b = 255;
                    bmp.SetPixel(x, y, Color.FromArgb(255, r, gr, b));
                }
            }
        }
        return bmp;
    }

    internal static void DrawPixelSoccerBall(Graphics g, float cx, float cy, float radius, float rotationDeg, int alpha = 255)
    {
        if (alpha <= 4 || radius < 3f) return;
        var ball = PixelSoccerBallSprite.Value;
        var size = radius * 2f;
        var state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(rotationDeg);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;

        var dest = new RectangleF(-radius, -radius, size, size);
        if (alpha >= 250)
        {
            g.DrawImage(ball, dest, new RectangleF(0, 0, ball.Width, ball.Height), GraphicsUnit.Pixel);
        }
        else
        {
            var cm = new ColorMatrix { Matrix33 = Math.Clamp(alpha / 255f, 0f, 1f) };
            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            var pts = new PointF[]
            {
                new(-radius, -radius),
                new(radius, -radius),
                new(-radius, radius)
            };
            g.DrawImage(ball, pts, new RectangleF(0, 0, ball.Width, ball.Height), GraphicsUnit.Pixel, attrs);
        }

        g.Restore(state);
    }

    private sealed record EyeBounds(Rectangle Left, Rectangle Right, Color LeftFill, Color RightFill);

    private static EyeBounds? DetectEyes(Bitmap bmp, Rectangle body)
    {
        if (body.Width < 40 || body.Height < 40) return null;
        var midX = body.Left + body.Width / 2;
        var topY = body.Top + (int)(body.Height * 0.18);
        var botY = body.Top + (int)(body.Height * 0.72);
        var minX = body.Left + (int)(body.Width * 0.18);
        var maxX = body.Right - (int)(body.Width * 0.18);

        Rectangle? FindEye(int x0, int x1)
        {
            var pts = new List<Point>();
            for (var y = topY; y <= botY; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    var p = bmp.GetPixel(x, y);
                    if (p.A > 200 && p.R < 52 && p.G < 52 && p.B < 52)
                        pts.Add(new Point(x, y));
                }
            }
            if (pts.Count < 14) return null;

            var avgX = pts.Average(p => p.X);
            var avgY = pts.Average(p => p.Y);
            var cluster = pts.Where(p => Math.Abs(p.X - avgX) <= 14 && Math.Abs(p.Y - avgY) <= 14).ToList();
            if (cluster.Count < 14) return null;

            var l = cluster.Min(p => p.X);
            var t = cluster.Min(p => p.Y);
            var r = cluster.Max(p => p.X);
            var b = cluster.Max(p => p.Y);
            var w = r - l + 1;
            var h = b - t + 1;
            if (w is < 5 or > 26 || h is < 5 or > 28) return null;

            var bright = 0;
            for (var y = t; y <= b; y++)
                for (var x = l; x <= r; x++)
                {
                    var p = bmp.GetPixel(x, y);
                    if (p.A > 200 && p.R > 180 && p.G > 180 && p.B > 180) bright++;
                }
            if (bright == 0 && w * h < 36) return null;

            return new Rectangle(Math.Max(0, l - 1), Math.Max(0, t - 1), Math.Min(bmp.Width - l + 1, w + 2), Math.Min(bmp.Height - t + 1, h + 2));
        }

        var left = FindEye(minX, midX - 5);
        var right = FindEye(midX + 5, maxX);
        if (left is not { } le || right is not { } re) return null;

        var leftCenterX = le.Left + le.Width / 2f;
        var rightCenterX = re.Left + re.Width / 2f;
        var leftCenterY = le.Top + le.Height / 2f;
        var rightCenterY = re.Top + re.Height / 2f;
        if (Math.Abs(leftCenterY - rightCenterY) > 10) return null;
        if (Math.Abs((midX - leftCenterX) - (rightCenterX - midX)) > 14) return null;

        Color SampleRing(Rectangle eye)
        {
            long sumR = 0, sumG = 0, sumB = 0;
            var count = 0;
            for (var y = Math.Max(0, eye.Top - 3); y < Math.Min(bmp.Height, eye.Bottom + 3); y++)
            {
                for (var x = Math.Max(0, eye.Left - 3); x < Math.Min(bmp.Width, eye.Right + 3); x++)
                {
                    if (eye.Contains(x, y)) continue;
                    var p = bmp.GetPixel(x, y);
                    if (p.A < 220 || (p.R < 70 && p.G < 70 && p.B < 70)) continue;
                    sumR += p.R; sumG += p.G; sumB += p.B; count++;
                }
            }
            if (count == 0) return Color.FromArgb(245, 224, 178);
            return Color.FromArgb(255, (int)(sumR / count), (int)(sumG / count), (int)(sumB / count));
        }

        return new EyeBounds(le, re, SampleRing(le), SampleRing(re));
    }

    private static void ApplyEyeExpression(Bitmap bmp, EyeBounds? eyes, EyeExpression expr, Color outline)
    {
        if (eyes is null || expr == EyeExpression.Normal) return;

        static bool IsEyePixel(Color c)
        {
            if (c.A < 32) return false;
            var brightness = (c.R + c.G + c.B) / 3;
            var chroma = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
            return brightness < 105 || (brightness > 205 && chroma < 38);
        }

        void InpaintEye(Rectangle rect, int maxY, Color fallback)
        {
            for (var y = Math.Max(0, rect.Top); y < Math.Min(bmp.Height, maxY); y++)
            {
                var leftSample = fallback;
                for (var lx = Math.Max(0, rect.Left - 1); lx >= Math.Max(0, rect.Left - 4); lx--)
                {
                    var p = bmp.GetPixel(lx, y);
                    if (p.A > 200 && !IsEyePixel(p)) { leftSample = Color.FromArgb(255, p); break; }
                }
                var rightSample = leftSample;
                for (var rx = Math.Min(bmp.Width - 1, rect.Right); rx <= Math.Min(bmp.Width - 1, rect.Right + 4); rx++)
                {
                    var p = bmp.GetPixel(rx, y);
                    if (p.A > 200 && !IsEyePixel(p)) { rightSample = Color.FromArgb(255, p); break; }
                }

                var span = Math.Max(1, rect.Width + 1);
                for (var x = Math.Max(0, rect.Left); x < Math.Min(bmp.Width, rect.Right); x++)
                {
                    var cur = bmp.GetPixel(x, y);
                    if (!IsEyePixel(cur)) continue;
                    var t = (x - rect.Left + 1) / (float)span;
                    bmp.SetPixel(x, y, Color.FromArgb(255,
                        Math.Clamp((int)Math.Round(leftSample.R + (rightSample.R - leftSample.R) * t), 0, 255),
                        Math.Clamp((int)Math.Round(leftSample.G + (rightSample.G - leftSample.G) * t), 0, 255),
                        Math.Clamp((int)Math.Round(leftSample.B + (rightSample.B - leftSample.B) * t), 0, 255)));
                }
            }
        }

        void DrawEye(Rectangle rect, Color fallbackFill, bool isLeft)
        {
            var eraseBottom = expr == EyeExpression.HalfBlink
                ? rect.Top + Math.Max(3, rect.Height / 2 + 1)
                : rect.Bottom;
            InpaintEye(rect, eraseBottom, fallbackFill);

            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var pen = new Pen(outline, 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

            var cy = rect.Top + rect.Height / 2f;
            if (expr == EyeExpression.HalfBlink)
            {
                g.DrawLine(pen, rect.Left + 2, eraseBottom, rect.Right - 2, eraseBottom);
            }
            else if (expr == EyeExpression.Blink)
            {
                g.DrawLine(pen, rect.Left + 2, cy, rect.Right - 2, cy);
            }
            else if (expr == EyeExpression.Happy)
            {
                var mx = rect.Left + rect.Width / 2f;
                var topY = rect.Top + Math.Max(2, rect.Height * 0.28f);
                var botY = rect.Bottom - Math.Max(2, rect.Height * 0.24f);
                g.DrawLines(pen, [new PointF(rect.Left + 2, botY), new PointF(mx, topY), new PointF(rect.Right - 2, botY)]);
            }
            else if (expr == EyeExpression.Shocked)
            {
                var topY = rect.Top + Math.Max(2, rect.Height * 0.22f);
                var botY = rect.Bottom - Math.Max(2, rect.Height * 0.22f);
                if (isLeft)
                    g.DrawLines(pen, [new PointF(rect.Left + 2, topY), new PointF(rect.Right - 2, cy), new PointF(rect.Left + 2, botY)]);
                else
                    g.DrawLines(pen, [new PointF(rect.Right - 2, topY), new PointF(rect.Left + 2, cy), new PointF(rect.Right - 2, botY)]);
            }
        }

        DrawEye(eyes.Left, eyes.LeftFill, true);
        DrawEye(eyes.Right, eyes.RightFill, false);
    }
}
