using System.Drawing.Drawing2D;

using System.Runtime.InteropServices;



namespace InstantReplay.Tray;



internal static partial class WindowTheme

{

    internal static Color Background { get; private set; } = Color.FromArgb(13, 14, 16);

    internal static Color Shell { get; private set; } = Color.FromArgb(16, 17, 19);

    internal static Color Surface { get; private set; } = Color.FromArgb(22, 23, 26);

    internal static Color SurfaceLight { get; private set; } = Color.FromArgb(35, 38, 43);

    internal static Color EdgeLight { get; private set; } = Color.FromArgb(71, 74, 79);

    internal static Color Raised { get; private set; } = Color.FromArgb(30, 31, 35);

    internal static Color DeckTop { get; private set; } = Color.FromArgb(43, 44, 49);

    internal static Color DeckBottom { get; private set; } = Color.FromArgb(27, 28, 32);

    internal static Color Input { get; private set; } = Color.FromArgb(26, 27, 31);

    internal static Color HoverSurface { get; private set; } = Color.FromArgb(29, 30, 34);

    internal static Color Border { get; private set; } = Color.FromArgb(40, 40, 44);

    internal static Color BorderHover { get; private set; } = Color.FromArgb(52, 52, 58);

    internal static Color InputBorder { get; private set; } = Color.FromArgb(42, 42, 47);

    internal static Color Text { get; private set; } = Color.FromArgb(247, 247, 248);

    internal static Color Secondary { get; private set; } = Color.FromArgb(167, 167, 176);

    internal static Color Muted { get; private set; } = Color.FromArgb(115, 115, 125);

    internal static Color Accent { get; private set; } = Color.FromArgb(226, 179, 111);

    internal static Color ToastLight { get; private set; } = Color.FromArgb(248, 212, 153);

    internal static Color ToastCrust { get; private set; } = Color.FromArgb(207, 151, 78);

    internal static Color AccentHover { get; private set; } = Color.FromArgb(241, 201, 139);

    internal static Color AccentPressed { get; private set; } = Color.FromArgb(197, 146, 79);

    internal static Color AccentSelected { get; private set; } = Color.FromArgb(239, 198, 141);

    internal static Color AccentForeground { get; private set; } = Color.FromArgb(10, 10, 11);

    internal static Color AccentSurface { get; private set; } = Color.FromArgb(31, Accent);

    internal static Color AccentBorder { get; private set; } = Color.FromArgb(71, Accent);

    internal static Color ChartSecondary { get; private set; } = Color.FromArgb(165, 122, 70);

    internal static Color ProgressTrack { get; private set; } = Color.FromArgb(36, 36, 42);

    internal static Color StatusBackground { get; private set; } = Color.FromArgb(8, 8, 9);

    internal static Color StatusBorder { get; private set; } = Color.FromArgb(29, 29, 33);

    internal static Color Success { get; private set; } = Color.FromArgb(72, 209, 122);

    internal static Color Danger { get; private set; } = Color.FromArgb(239, 112, 110);

    internal static Color Information { get; private set; } = Color.FromArgb(121, 169, 245);

    internal static Color ToastForeground { get; private set; } = Color.FromArgb(37, 32, 24);

    internal static Color TimelineBackground { get; private set; } = Color.FromArgb(13, 14, 16);

    internal static Color TimelineSurface { get; private set; } = Color.FromArgb(22, 23, 26);

    internal static Color TimelineText { get; private set; } = Color.FromArgb(247, 247, 248);

    internal static Color TimelineSecondary { get; private set; } = Color.FromArgb(167, 167, 176);

    internal static Color TimelineMuted { get; private set; } = Color.FromArgb(150, 150, 157);

    internal static Color TimelineBorder { get; private set; } = Color.FromArgb(58, 60, 65);

    internal static Color TimelineAccent { get; private set; } = Color.FromArgb(226, 179, 111);

    internal static Color TimelinePlayhead { get; private set; } = Color.FromArgb(248, 212, 153);

    internal static Color MediaBackground { get; private set; } = Color.Black;

    internal const int FeedbackDuration = MotionTokens.FeedbackMs;

    internal const int NavigationDuration = MotionTokens.RouteMs;

    internal const int PressDuration = MotionTokens.PressMs;

    internal const int PanelRadius = 12;

    internal static Color RecordingBorder=>Blend(Accent, AccentPressed, .35);

    internal static Color RecordingActive=>Accent;

    internal static void DrawPanel(Graphics graphics, Rectangle bounds, double hover = 0, bool focused = false, int radius = PanelRadius,double opacity=1)

    {

        if (bounds.Width < 2 || bounds.Height < 2 || opacity<=0) return;

        Color Fade(Color color)=>Color.FromArgb((int)Math.Round(color.A*Math.Clamp(opacity,0,1)),color);

        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        if (Light && !SystemInformation.HighContrast)

        {

            var card = new RectangleF(bounds.X + .5f, bounds.Y + .5f, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 2.5f));

            var shadow = card; shadow.Offset(0, 1.5f);

            using var shadowShape = Round(shadow, radius); using var shade = new SolidBrush(Fade(Color.FromArgb(6, 20, 25, 32))); graphics.FillPath(shade, shadowShape);

            using var paperShape = Round(card, radius); using var paper = new LinearGradientBrush(card, Fade(SurfaceLight), Fade(Blend(Surface, HoverSurface, hover * .3)), 90f);

            graphics.FillPath(paper, paperShape); using var rule = new Pen(Fade(focused ? AccentSelected : Blend(Border, BorderHover, hover))); graphics.DrawPath(rule, paperShape); return;

        }

        using var shape = Round(bounds, radius);

        using var fill = new LinearGradientBrush(bounds, Fade(Blend(SurfaceLight, BorderHover, hover * .35)), Fade(Blend(Surface, HoverSurface, hover)), 105f);

        graphics.FillPath(fill, shape);

        using var edge = new Pen(Fade(focused ? AccentSelected : Blend(Border, BorderHover, hover))); graphics.DrawPath(edge, shape);

        if (!focused)

        {

            using var light = new LinearGradientBrush(bounds, Fade(Blend(EdgeLight, Secondary, hover * .15)), Color.FromArgb(0, EdgeLight), 90f);

            using var highlight = new Pen(light); graphics.DrawPath(highlight, shape);

        }

    }



    // Child HWNDs sample the same owner-relative surface, including WM_PRINT.

    // No offscreen bitmaps or flat rectangular patches within the capture toolbar.

    internal static void PaintCanvas(Graphics graphics, Control control, Color fallback, Control? owner = null, bool sampleOwner = true)

    {

        // A transparent child must preserve the pixels beneath its HWND. SourceCopy
        // with an alpha-zero brush is treated as black by some native paint paths;
        // let the owning surface paint through instead of clearing it first.
        if (fallback.A == byte.MaxValue) ClearCanvas(graphics, fallback);

        if (sampleOwner && owner is null)

            for (var parent = control.Parent; parent is not null; parent = parent.Parent)

                if (parent is LatestClipView { DeckSurface: true } or EditorToolGroup or RecordingDurationDial or RecordingChoiceSlider or RecordingDisplayTile or RecordingQualityTile or RecordingField { StackGameOnly: true } or RecordingToolbar or FormSection or PreviewEditor or DashboardUtilityBand or NavigationSidebar || parent is AudioDevicesCard card && (!card.Compact || card.Parent is not DashboardUtilityBand)) { owner = parent; break; }

        if (owner is FormSection { DrawSurface: false } flatSection)

        {

            ClearCanvas(graphics, flatSection.Parent?.BackColor ?? WindowTheme.Surface);

            return;

        }

        if (owner is null || owner.Width < 2 || owner.Height < 2) return;

        var offset = Point.Empty;

        if (control.Parent == owner.Parent) offset = new Point(control.Left - owner.Left, control.Top - owner.Top);

        else for (var node = control; node is not null && node != owner; node = node.Parent) offset.Offset(node.Left, node.Top);

        if (owner is RecordingToolbar && !SystemInformation.HighContrast)
        {
            // RecordingToolbar.PaintSurface blits opaque pixels from its cached DIB over the full clip rect.
        }
        else if (owner is RecordingToolbar) ClearCanvas(graphics, Background);

        var state = graphics.Save();

        graphics.TranslateTransform(-offset.X, -offset.Y);

        if (owner is LatestClipView latest && latest.DeckSurface) latest.PaintDeckSurface(graphics);
        else if (owner is WaveformTimeline timeline) timeline.PaintAudioRailSurface(graphics);

        else if (owner is NavigationSidebar sidebar){if(sidebar.Segmented)sidebar.PaintSegmentedSurface(graphics);else sidebar.PaintSidebarSurface(graphics);}

        else if (owner is EditorToolGroup toolGroup) toolGroup.PaintSurface(graphics);

        else if (owner is RecordingToolbar toolbar) toolbar.PaintSurface(graphics, paintChrome: false);

        else if(owner is RecordingDurationDial dial) dial.PaintSurface(graphics,animated:false);

        else if(owner is RecordingChoiceSlider sliderTile) sliderTile.PaintSurface(graphics);

        else if(owner is RecordingDisplayTile displayTile) displayTile.PaintSurface(graphics);

        else if(owner is RecordingQualityTile qualityTile) qualityTile.PaintSurface(graphics);

        else if(owner is RecordingField { StackGameOnly: true } stackField) stackField.PaintStackGameOnlySurface(graphics);

        else if (owner is DashboardTile tile) tile.PaintSurface(graphics);
        else if (owner is SystemSpecsCard specs) specs.PaintSurface(graphics);

        else if (owner is DashboardUtilityBand band) band.PaintSurface(graphics);

        else if(owner is AudioDevicesCard audio)audio.PaintSurface(graphics);

        else if (owner is FormSection { InViewport: true } section) section.PaintSurface(graphics);
        else DrawPanel(graphics, new Rectangle(0, 0, owner.Width - 1, owner.Height - 1));

        graphics.Restore(state);

    }



    internal static Color Blend(Color from, Color to, double progress)

    {

        progress = Math.Clamp(progress, 0, 1);

        return Color.FromArgb(from.A + (int)((to.A - from.A) * progress), from.R + (int)((to.R - from.R) * progress), from.G + (int)((to.G - from.G) * progress), from.B + (int)((to.B - from.B) * progress));

    }



    internal static GraphicsPath Round(Rectangle bounds, int radius)

        => Round((RectangleF)bounds, radius);



    internal static GraphicsPath Round(RectangleF bounds, float radius)

    {

        var path = new GraphicsPath(); var diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));

        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);

        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);

        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);

        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); return path;

    }



    [DllImport("dwmapi.dll")]

    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int bytes);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]

    private static extern int SetWindowTheme(nint window, string? subApplication, string? subIdList);

    internal static void DarkScrollbars(Control control)

    { FloatingScrollSurface.Attach(control); }

    internal static void ClearCanvas(Graphics graphics, Color background)

    {

        var mode = graphics.CompositingMode; graphics.CompositingMode = CompositingMode.SourceCopy;

        var smoothing = graphics.SmoothingMode; graphics.SmoothingMode = SmoothingMode.None;

        using var brush = new SolidBrush(background);

        graphics.FillRectangle(brush, graphics.VisibleClipBounds);

        graphics.SmoothingMode = smoothing;

        graphics.CompositingMode = mode;

    }

    internal static void DrawText(Graphics graphics, string? text, Font? font, Rectangle bounds, Color color, TextFormatFlags flags, bool transparentSurface = false)

    {

        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        font = UiFonts.Present(font);
        if (font?.Name == "Segoe Fluent Icons" && AppIcons.Draw(graphics, text, bounds, color)) return;

        // Use the native, pixel-aligned text path for settled UI. Keep GDI+

        // for opacity/transform animation and transparent surfaces, which GDI

        // cannot composite correctly.

        using var transform = graphics.Transform;

        var matrix = transform.Elements;

        if (!Light && !transparentSurface && color.A == 255 && Math.Abs(matrix[0] - 1) < .0001 && Math.Abs(matrix[3] - 1) < .0001 &&

            Math.Abs(matrix[1]) < .0001 && Math.Abs(matrix[2]) < .0001)

        {

            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            TextRenderer.DrawText(graphics, text, font ?? SystemFonts.DefaultFont, bounds, color,

                flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |

                TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);

            return;

        }

        using var format = new StringFormat(StringFormat.GenericTypographic)

        {

            Alignment = flags.HasFlag(TextFormatFlags.HorizontalCenter) ? StringAlignment.Center : flags.HasFlag(TextFormatFlags.Right) ? StringAlignment.Far : StringAlignment.Near,

            LineAlignment = flags.HasFlag(TextFormatFlags.VerticalCenter) ? StringAlignment.Center : StringAlignment.Near,

            Trimming = flags.HasFlag(TextFormatFlags.EndEllipsis) ? StringTrimming.EllipsisCharacter : StringTrimming.None

        };

        if (!flags.HasFlag(TextFormatFlags.WordBreak)) format.FormatFlags |= StringFormatFlags.NoWrap;

        using var brush = new SolidBrush(color);

        var isScaled = Math.Abs(matrix[0] - 1) > .0001 || Math.Abs(matrix[3] - 1) > .0001;
        if (transparentSurface && !flags.HasFlag(TextFormatFlags.WordBreak) && font is not null)
        {
            // True vector outline rendering (GraphicsPath.AddString) gives continuous sub-pixel
            // scaling on HoverGrow buttons instead of GDI+ DrawString's integer pixel-size snapping.
            using var textPath = new GraphicsPath();
            var emSize = font.SizeInPoints * graphics.DpiY / 72f;
            textPath.AddString(text ?? "", font.FontFamily, (int)font.Style, emSize, bounds, format);
            var prevSmooth = graphics.SmoothingMode;
            var prevOffset = graphics.PixelOffsetMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.FillPath(brush, textPath);
            graphics.PixelOffsetMode = prevOffset;
            graphics.SmoothingMode = prevSmooth;
            return;
        }
        graphics.TextRenderingHint = isScaled
            ? System.Drawing.Text.TextRenderingHint.AntiAlias
            : !Light && color.A == 255
                ? System.Drawing.Text.TextRenderingHint.ClearTypeGridFit
                : System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        graphics.DrawString(text, font ?? SystemFonts.DefaultFont, brush, bounds, format);

    }

    // A borderless sheet keeps the smooth corners and edge Windows gives its own windows.
    internal static void SheetFrame(Form form)
    {
        var corner = 2; _ = DwmSetWindowAttribute(form.Handle, 33, ref corner, sizeof(int));
        var edge = BorderHover.R | BorderHover.G << 8 | BorderHover.B << 16; _ = DwmSetWindowAttribute(form.Handle, 34, ref edge, sizeof(int));
    }
    internal static void DarkTitleBar(Form form)

    {

        if (form is RecordingEdgeTab or DesktopCompanion) return;

        TaskbarIdentity.Apply(form);

        var enabled = Readable(Shell) == Color.White ? 1 : 0;

        _ = DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int));

        var titleSurface=Shell;

        var caption = titleSurface.R | titleSurface.G << 8 | titleSurface.B << 16;

        _ = DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));

        var captionText = form is RecorderWindow ? caption : Text.R | Text.G << 8 | Text.B << 16;

        _ = DwmSetWindowAttribute(form.Handle, 36, ref captionText, sizeof(int));

        var backdrop = 1; // Solid application surfaces; no Mica or acrylic backdrop.

        _ = DwmSetWindowAttribute(form.Handle, 38, ref backdrop, sizeof(int));

        var corner = 2;

        _ = DwmSetWindowAttribute(form.Handle, 33, ref corner, sizeof(int));

    }



    internal static void Apply(Control root)

    {

        if (root is ClipPreview preview) { preview.ApplyThemePalette(); return; }

        if (root.Name is "VideoSurface" or "MediaMessage") return;

        if(root is Form && root is not RecorderWindow)root.Font=UiFonts.Default;

        root.BackColor = root.Name == "Sidebar" ? Shell : root is RecorderStatusBar ? StatusBackground : root is PreviewEditor or RecordingSelector || root.Name == "SectionBody" || root.Parent?.BackColor == Surface ? Surface : Background;

        root.ForeColor = Text;

        if(root is ScrollableControl{AutoScroll:true} or ClipGallery or ScrollBar or ListBox or TextBox{Multiline:true})FloatingScrollSurface.Attach(root);

        foreach (Control child in root.Controls) Apply(child);

        switch (root)

        {

            case Button button:

                button.FlatStyle = FlatStyle.Flat;

                button.FlatAppearance.BorderSize = 0;

                button.BackColor = Raised;

                button.UseVisualStyleBackColor = false;

                button.Padding = new Padding(10, 5, 10, 5);

                button.Cursor = button.AccessibleRole == AccessibleRole.Grouping ? Cursors.Default : Cursors.Hand;

                break;

            case ComboBox combo:

                combo.FlatStyle = FlatStyle.Flat;

                combo.BackColor = Input;

                break;

            case TextBox text:

                text.BackColor = Input;

                text.BorderStyle = text.Parent is ControlFace && (text is ShortcutInput || text.Name == "SetupFolder") || text.Parent is ModernNumberBox or SearchField or ClipTimeInput or FramedTextBox ? BorderStyle.None : BorderStyle.FixedSingle;

                NativeControlSurface.Attach(text);

                break;

            case NumericUpDown number:

                number.BackColor = Input;

                number.BorderStyle = number is ModernNumberBox ? BorderStyle.None : BorderStyle.FixedSingle;

                break;

            case ListView list:

                list.BackColor = Surface;

                list.BorderStyle = BorderStyle.None;

                break;

            case TrackBar track:

                track.BackColor = Surface;

                if (track is not ModernSlider) NativeControlSurface.Attach(track);

                break;

            case CheckBox check:

                if (check is not (ModernCheckBox or RecordingSwitch)) NativeControlSurface.Attach(check);

                break;

            case Label label:

                label.UseCompatibleTextRendering = false;

                break;

        }

        if (root is EditorScrollFade edge) edge.RefreshContent();

        else if (root is WaveformTimeline timeline) timeline.ApplyThemePalette();

        else if (root is TimelineWorkspace or TimelineViewport) root.BackColor = TimelineBackground;

        else if (root is TimelineControlsBar) root.BackColor = TimelineSurface;

    }

}



// Keep Button keyboard, focus and accessibility behavior; only paint its surface.

internal sealed class RoundedButton : Button

{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PaneAction { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Danger { get; set; }
    // A quiet switch above the timeline: lit in its tool's colour while its track shows.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool TrackChip { get; set; }
    // The last step of an edit, in the window's toolbar: a slim capsule that shortens to its icon when space is tight.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FinalAction { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool SolidAction { get; set; }
    private bool _short; private string _status = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Short { get => _short; set { if (_short == value) return; _short = value; Invalidate(); } }
    // Shown in place of the name for a moment, such as "Saved".
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Status { get => _status; set { if (_status == value) return; _status = value; Invalidate(); } }
    internal int FinalActionWidth(bool shortened)
    {
        var scale = DeviceDpi / 96f; if (shortened) return (int)Math.Ceiling((Capsule == 3 ? 44 : 40) * scale);
        return (int)Math.Ceiling(TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width + 50 * scale);
    }
    private void PaintFinalAction(Graphics g)
    {
        var scale = DeviceDpi / 96f; var tint = AccentTint is { } chosen ? SolidAction ? chosen : EditorTrackColors.OnSurface(chosen) : WindowTheme.Accent;
        var solidInk = WindowTheme.Readable(tint); var quiet = WindowTheme.Blend(WindowTheme.Raised, WindowTheme.BorderHover, .38); var press = _pressMotion.Progress;
        var fill = !SolidAction ? quiet : !Enabled ? WindowTheme.Blend(quiet, tint, .25) : WindowTheme.Blend(WindowTheme.Blend(tint, solidInk, .10 * _hover), Color.Black, .14 * press);
        var radius = Height / 2f - .5f; var start = Capsule == 2 ? -radius * 2 : .5f; var end = Capsule == 1 ? Width + radius * 2 : Width - .5f;
        using (var shape = WindowTheme.Round(new RectangleF(start, .5f, end - start, Math.Max(1, Height - 1.5f)), radius)) using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
        var inner = new RectangleF(2.5f * scale, 2.5f * scale, Width - 5 * scale, Height - 5.5f * scale); using var spot = WindowTheme.Round(inner, inner.Height / 2 - .5f);
        if (!SolidAction && Enabled && _hover + press > 0) { using var glow = new SolidBrush(WindowTheme.Blend(quiet, WindowTheme.Text, .10 * _hover + .08 * press)); g.FillPath(glow, spot); }
        if (Capsule == 1) { using var line = new Pen(WindowTheme.Blend(quiet, WindowTheme.Text, .14)); g.DrawLine(line, Width - 1, 9 * scale, Width - 1, Height - 10 * scale); }
        var ink = !Enabled ? WindowTheme.Muted : SolidAction ? solidInk : WindowTheme.Blend(WindowTheme.Text, tint, _emphasis);
        var size = (int)Math.Round(20 * scale); var box = new Rectangle(_short ? (Width - size) / 2 : (int)(14 * scale), (Height - size) / 2, size, size);
        if (IconPainter is { } paint) paint(g, box, ink); else AppIcons.Draw(g, _glyph, box, ink, _glyph == AppIcons.ShareBox ? _hover : null);
        if (!_short) WindowTheme.DrawText(g, _status.Length > 0 ? _status : Text, Font, new Rectangle(box.Right + (int)(7 * scale), (int)Math.Round(scale), Math.Max(1, Width - box.Right - (int)(9 * scale)), Height), ink,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter, transparentSurface: true);
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.Text, 1.6f * scale); g.DrawPath(focus, spot); }
    }
    // Header buttons that belong together share one capsule: 1 is its left end, 2 its right end, 3 stands alone.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Capsule { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string CapsuleLabel { get; set; } = "";
    private void PaintCapsule(Graphics g)
    {
        var scale = DeviceDpi / 96f; var rest = WindowTheme.Blend(WindowTheme.Raised, WindowTheme.BorderHover, .38); var radius = Height / 2f - .5f;
        var left = Capsule == 2 ? -radius * 2 : .5f; var right = Capsule == 1 ? Width + radius * 2 : Width - .5f;
        using (var shape = WindowTheme.Round(new RectangleF(left, .5f, right - left, Math.Max(1, Height - 1.5f)), radius))
        using (var brush = new SolidBrush(rest)) g.FillPath(brush, shape);
        var lit = Enabled ? .6 * _hover + .4 * _pressMotion.Progress : 0;
        var inner = new RectangleF(2.5f * scale, 2.5f * scale, Width - 5 * scale, Height - 5.5f * scale);
        using var spot = WindowTheme.Round(inner, inner.Height / 2 - .5f);
        if (lit > 0) { using var glow = new SolidBrush(WindowTheme.Blend(rest, WindowTheme.Text, .16 * lit)); g.FillPath(glow, spot); }
        if (Capsule == 1) { using var line = new Pen(WindowTheme.Blend(rest, WindowTheme.Text, .14)); g.DrawLine(line, Width - 1, 8 * scale, Width - 1, Height - 9 * scale); }
        var color = Enabled ? WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Text, .35 + .65 * _hover) : WindowTheme.Blend(rest, WindowTheme.Muted, .6);
        var size = (int)(20 * scale); var labelled = CapsuleLabel.Length > 0 && Width > 46 * scale;
        var box = new Rectangle(labelled ? (int)(10 * scale) : (Width - size) / 2, (Height - size) / 2, size, size);
        var iconState = g.Save();
        if (_iconAngle != 0)
        {
            var cx = box.Left + box.Width / 2f;
            var cy = box.Top + box.Height / 2f;
            g.TranslateTransform(cx, cy);
            g.RotateTransform((float)_iconAngle);
            g.TranslateTransform(-cx, -cy);
        }
        if (IconPainter is { } paint) paint(g, box, color); else AppIcons.Draw(g, _glyph, Rectangle.Inflate(box, (int)(3 * scale), (int)(3 * scale)), color);
        g.Restore(iconState);
        if (labelled) WindowTheme.DrawText(g, CapsuleLabel, Font, new Rectangle(box.Right + (int)(5 * scale), 0, Math.Max(1, Width - box.Right - (int)(8 * scale)), Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.Text, 1.6f * scale); g.DrawPath(focus, spot); }
    }
    private void PaintTrackChip(Graphics g)
    {
        var scale = DeviceDpi / 96f; var back = WindowTheme.TimelineSurface; var tint = AccentTint is { } chosen ? EditorTrackColors.OnSurface(chosen) : WindowTheme.TimelineText; var on = _emphasis;
        using var shape = WindowTheme.Round(new RectangleF(.5f, .5f, Math.Max(1, Width - 1.5f), Math.Max(1, Height - 1.5f)), 9 * scale);
        var fill = WindowTheme.Blend(WindowTheme.Blend(back, WindowTheme.TimelineText, (Enabled ? .09 * _hover : 0) + .05 * _pressMotion.Progress), WindowTheme.Blend(back, tint, .2 + .08 * _hover), on);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
        var quiet = Enabled ? WindowTheme.Blend(WindowTheme.TimelineSecondary, WindowTheme.TimelineText, _hover) : WindowTheme.Blend(back, WindowTheme.TimelineMuted, .55);
        var iconColour = WindowTheme.Blend(quiet, tint, on); var iconOnly = AccentTint is null; var size = (int)(18 * scale);
        var box = iconOnly ? new Rectangle((Width - size) / 2, (Height - size) / 2, size, size) : new Rectangle((int)(9 * scale), (Height - size) / 2, size, size);
        if (!AppIcons.Draw(g, _glyph, box, iconColour)) WindowTheme.DrawText(g, _glyph ?? "", _iconFont, box, iconColour, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
        if (!iconOnly) WindowTheme.DrawText(g, Text, Font, new Rectangle(box.Right + (int)(6 * scale), 0, Math.Max(1, Width - box.Right - (int)(8 * scale)), Height), WindowTheme.Blend(quiet, WindowTheme.TimelineText, on), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding, transparentSurface: true);
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.TimelineText, 1.6f * scale); g.DrawPath(focus, shape); }
    }
    private void PaintPaneAction(Graphics g)
    {
        var tint = AccentTint is { } chosen ? EditorTrackColors.OnSurface(chosen) : WindowTheme.Accent; var scale = DeviceDpi / 96f;
        var rest = WindowTheme.Blend(WindowTheme.Raised, WindowTheme.BorderHover, .55 + .45 * _hover);
        var primary = Enabled ? _emphasis : 0; var ink = WindowTheme.Readable(tint);
        var fill = WindowTheme.Blend(rest, WindowTheme.Blend(tint, ink, .06 * _hover + .08 * _pressMotion.Progress), primary);
        using var shape = WindowTheme.Round(new RectangleF(.5f, .5f, Math.Max(1, Width - 1.5f), Math.Max(1, Height - 1.5f)), Math.Min(Height / 2f - 1, 21 * scale));
        using (var brush = new SolidBrush(Enabled ? fill : WindowTheme.Blend(WindowTheme.Raised, WindowTheme.BorderHover, .25))) g.FillPath(brush, shape);
        var color = Enabled ? Danger ? WindowTheme.Light ? Color.FromArgb(190, 38, 44) : Color.FromArgb(255, 128, 128) : WindowTheme.Blend(WindowTheme.Text, ink, primary) : WindowTheme.Muted;
        var icon = _glyph is null && IconPainter is null ? 0 : (int)(26 * scale); var width = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width + 4;
        var left = Math.Max((int)(8 * scale), (Width - width - icon) / 2);
        if (icon > 0) { var box = new Rectangle(left - (int)(2 * scale), 0, (int)(22 * scale), Height); if (IconPainter is { } paint) paint(g, box, color); else if (!AppIcons.Draw(g, _glyph, box, color)) WindowTheme.DrawText(g, _glyph, _iconFont, box, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
        WindowTheme.DrawText(g, Text, Font, new Rectangle(left + icon, 0, Math.Max(1, Width - left - icon - (int)(6 * scale)), Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.Text, 2 * scale); g.DrawPath(focus, shape); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal Action<Graphics, Rectangle, Color>? TrailingIconPainter { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics, Rectangle, Color>? IconPainter { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FlipIconOnHover { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool NavigationStyle { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool StackedIcon { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool StrongLabel { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal Color? AccentTint { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal Color? HoverAccentTint {get;set;}

    private readonly UiMotion _iconSpinMotion=new();

    private TaskCompletionSource? _iconSpinCompletion;

    internal bool IconSpinning=>_iconSpinMotion.Running;

    internal Task SpinIconAsync()

    {

        if(_iconSpinCompletion is{Task.IsCompleted:false})return _iconSpinCompletion.Task;

        var completion=_iconSpinCompletion=new(TaskCreationOptions.RunContinuationsAsynchronously);

        _iconSpinMotion.Start(560,t=>{_iconAngle=t*360;Invalidate();},()=>{_iconAngle=0;Invalidate();completion.TrySetResult();},MotionTokens.InspectorEase);

        return completion.Task;

    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool CompactNavigation { get; set; }





    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool LinkStyle { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool Borderless { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool Outlined { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool HoverShimmer { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool AnimatedBorder { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool RaisedSurface { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool ReplayControlSurface { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool AccentOnHover { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool CaptureAction {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool ScaleOnPress {get;set;}=true;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool EnabledReveal {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal int CornerRadius {get;set;}=10;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool StableDisabledAppearance {get;set;}

    private double _enabledAmount=1;

    private readonly UiMotion _enabledMotion=new();

    private Font? _captureTitle,_captureMeta;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal string ActionShortcut {get;set;}="Alt+S";

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal string ActionDetail {get;set;}="";

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool HoverLift { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool HoverGrow { get; set; }

    private System.Windows.Forms.Timer? _borderTimer;
    private long _lastBorderTick;
    private bool _borderPassiveHooked;
    private void OnBorderPassiveTick()
    {
        if (IsDisposed || !Visible || _borderTimer is not { Enabled: true }) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_lastBorderTick != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(_lastBorderTick, now).TotalMilliseconds < 23) return;
        _lastBorderTick = now;
        Invalidate();
    }

    private Form? _borderForm;
    private bool _gamingPaused;
    internal void SetGamingPaused(bool paused)
    {
        _gamingPaused = paused;
        UpdateBorderAnimation();
    }

    private void UpdateBorderAnimation()

    {

        var form = FindForm();

        if (_borderForm != form)

        {

            if (_borderForm is not null) { _borderForm.Resize -= BorderWindowChanged;_borderForm.Activated-=BorderWindowChanged;_borderForm.Deactivate-=BorderWindowChanged; }

            _borderForm = form;

            if (form is not null) { form.Resize += BorderWindowChanged;form.Activated+=BorderWindowChanged;form.Deactivate+=BorderWindowChanged; }

        }

        var animate = !_gamingPaused && AnimatedBorder && IsHandleCreated && Visible && Enabled &&
            (!EnabledReveal || !_enabledMotion.Running) &&

            form is { Visible: true, WindowState: not FormWindowState.Minimized } && UiMotion.Enabled;

        if (!animate) { _borderTimer?.Stop(); if (_borderPassiveHooked) { UiFrameClock.PassiveTick -= OnBorderPassiveTick; _borderPassiveHooked = false; } return; }

        if (_borderTimer is null)

        {

            _borderTimer = new() { Interval = 16 };

            _borderTimer.Tick += (_, _) => { UpdateBorderAnimation(); if (_borderTimer.Enabled) { _borderTimer.Interval = _saveArrowHoverAt != 0 && UiFrameClock.Foreground ? 16 : 25; Invalidate(); } };

        }

        _borderTimer.Start();
        if (!_borderPassiveHooked) { UiFrameClock.PassiveTick += OnBorderPassiveTick; _borderPassiveHooked = true; }

    }

    private void BorderWindowChanged(object? sender, EventArgs e) => UpdateBorderAnimation();

    private UiMotion? _shimmerMotion;

    private double _shimmer = -1;

    internal bool ShimmerRunning => _shimmerMotion?.Running == true;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal Color? CanvasColor { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics, Rectangle>? PaintBackdrop { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal Control? SurfaceOwner { get; set; }

    private double _iconAngle;

    internal void PaintRotatingIcon(Graphics graphics,double angle,string? glyph=null)

    {

        var previous=_iconAngle;var oldGlyph=_glyph;var state=graphics.Save();

        _iconAngle=angle;if(glyph is not null)_glyph=glyph;

        try{graphics.SetClip(ClientRectangle,CombineMode.Intersect);OnPaint(new PaintEventArgs(graphics,ClientRectangle));}

        finally{graphics.Restore(state);_iconAngle=previous;_glyph=oldGlyph;}

    }

    private bool _skipCanvas;

    // Called only on an unparented transition painter; live controls never reflow.

    internal void PaintMorphingAction(Graphics graphics,Size size,double labelAmount)

    {

        Size=size;var state=graphics.Save();var glyph=_glyph;var only=_iconOnly;

        try

        {

            graphics.SetClip(ClientRectangle,CombineMode.Intersect);_skipCanvas=true;_glyph=null;_iconOnly=true;

            OnPaint(new PaintEventArgs(graphics,ClientRectangle));

            var labelWidth=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding).Width;

            var fullLeft=Math.Max(10,(Width-labelWidth-40)/2d);

            var iconWidth=21+(32-21)*labelAmount;

            var iconCenter=(Width-1)/2d*(1-labelAmount)+(fullLeft+16)*labelAmount;

            var foreground=AccentTint is{} tint?WindowTheme.Readable(EditorTrackColors.OnSurface(tint)):WindowTheme.AccentForeground;

            AppIcons.Draw(graphics,glyph,new Rectangle((int)Math.Round(iconCenter-iconWidth/2),(int)Math.Round((Height-iconWidth)/2),(int)Math.Round(iconWidth),(int)Math.Round(iconWidth)),foreground);

            if(labelAmount>0)WindowTheme.DrawText(graphics,Text,Font,new Rectangle((int)Math.Round(fullLeft)+40,0,Math.Max(1,Width-(int)Math.Round(fullLeft)-46),Height),Color.FromArgb((int)(255*Math.Pow(Math.Max(0,labelAmount*2-1),2)),foreground),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);



        }

        finally{_glyph=glyph;_iconOnly=only;_skipCanvas=false;graphics.Restore(state);}

    }

    private string? _glyph;

    internal string? Glyph => _glyph;

    private readonly UiMotion _contentMotion=new();

    private double _contentVisibility=1;

    private int _contentOffset;

    internal void TransitionContent(string text,string glyph)

    {

        var swapped=false;

        _contentMotion.Start(280,t=>

        {

            if(t>=.5&&!swapped){swapped=true;Text=text;_glyph=glyph;}

            _contentVisibility=Math.Abs(2*t-1);

            _contentOffset=(int)Math.Round((1-_contentVisibility)*(t<.5?-5:5));Invalidate();

        },()=>{Text=text;_glyph=glyph;_contentVisibility=1;_contentOffset=0;Invalidate();});

    }



    private bool _iconOnly;


    private Font? _iconFont;

    private bool _emphasized;

    private double _emphasis;

    private readonly UiMotion _stateMotion = new();

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool Emphasized

    {

        get => _emphasized;

        set

        {

            if (_emphasized == value) return;

            _emphasized = value;

            if (NavigationStyle && Parent is NavigationSidebar)

            { _stateMotion.Stop(); _emphasis = value ? 1 : 0; Invalidate(); return; }

            var start = _emphasis;

            _stateMotion.Start(WindowTheme.FeedbackDuration, t => { _emphasis = start + ((value ? 1 : 0) - start) * t; Invalidate(); });

        }

    }

    internal void FinishStateTransition() { _stateMotion.Stop(); _emphasis = _emphasized ? 1 : 0; }

    private double _hover;
    internal double HoverAmount => Enabled ? _hover : 0;

    private long _saveArrowHoverAt;

    private double SaveArrowDip => _saveArrowHoverAt == 0 || !Enabled ? 0 :

        (1 - Math.Cos(2 * Math.PI * System.Diagnostics.Stopwatch.GetElapsedTime(_saveArrowHoverAt).TotalSeconds / 1.35)) / 2;

    private readonly PressMotion _pressMotion;

    private readonly UiMotion _motion = new();



    internal RoundedButton(string text, bool emphasized = false)

    {

        _pressMotion = new PressMotion(this);

        Text = text;

        _emphasized = emphasized; _emphasis = emphasized ? 1 : 0;

        AutoSize = true;

        MinimumSize = new Size(90, 38);

        FlatStyle = FlatStyle.Flat;

        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

    }



    internal RoundedButton WithIcon(string glyph, bool only = false)

    {

        _glyph = glyph; _iconOnly = only;

        _iconFont ??= new Font("Segoe Fluent Icons", 13);

        if (only) { MinimumSize = new Size(40, 38); AutoSize = false; Size = MinimumSize; }

        AccessibleName = Text;

        Invalidate(); return this;

    }

    protected override void OnTextChanged(EventArgs args)

    { base.OnTextChanged(args); AccessibleName = Text; }



    internal void UpdateIcon(string glyph) { _glyph=glyph;Invalidate(); }

    private void Hover(double end)
    {
        var start = _hover;
        if (Math.Abs(end - start) < 0.001) return;
        var calmAction = Name is "ShowAllSavedClips" or "ShowAllSavedClipsFooter" or "MarkAllClipsSeen";
        var baseMs = calmAction ? MotionTokens.HoverMs : _glyph == AppIcons.ShareBox && end == 1 ? 520 : HoverGrow ? 240 : WindowTheme.FeedbackDuration;
        var duration = HoverGrow ? Math.Max(150, (int)Math.Round(baseMs * Math.Sqrt(Math.Abs(end - start)))) : baseMs;
        // UiFrameClock.PassiveTick keeps animated borders moving smoothly even during highRefresh HoverGrow.
        _motion.Start(duration,
            t => { _hover = start + (end - start) * t; Invalidate(); },
            easing: calmAction ? MotionTokens.InspectorEase : HoverGrow ? static t => 1 - Math.Pow(1 - t, 3) : MotionTokens.InspectorEase,
            interactive: true,
            highRefresh: HoverGrow);
    }

    protected override void OnMouseEnter(EventArgs e)

    {

        Hover(1);

        if (FlipIconOnHover && Enabled) _ = SpinIconAsync();

        if (_glyph == AppIcons.SaveReplay && Enabled && UiMotion.Enabled) _saveArrowHoverAt = System.Diagnostics.Stopwatch.GetTimestamp();

        if (HoverShimmer && Enabled && Visible && UiMotion.Enabled)

            (_shimmerMotion ??= new UiMotion()).Start(720, t =>

            {

                if (!Visible || !Enabled || FindForm()?.WindowState == FormWindowState.Minimized) { StopShimmer(); return; }

                _shimmer = t; Invalidate();

            }, StopShimmer);

        base.OnMouseEnter(e);

    }

    private void StopShimmer() { _shimmerMotion?.Stop(); _shimmer = -1; Invalidate(); }

    internal void ClearHover()
    {
        _saveArrowHoverAt = 0;
        _shimmerMotion?.Stop();
        _shimmer = -1;
        _motion.Stop();
        if (_hover != 0)
        {
            _hover = 0;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) { _saveArrowHoverAt = 0; StopShimmer(); Hover(0); base.OnMouseLeave(e); }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && IsHandleCreated && !ClientRectangle.Contains(PointToClient(Cursor.Position)))
            Hover(0);
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _saveArrowHoverAt = 0; _shimmerMotion?.Stop(); _motion.Stop(); _hover = 0; } _shimmer = -1; base.OnEnabledChanged(e);

        if (EnabledReveal)
        {
            var start = _enabledAmount;
            var target = Enabled ? 1d : 0d;
            _enabledMotion.Start(570, progress =>
            {
                _enabledAmount = start + (target - start) * progress;
                Invalidate();
            }, UpdateBorderAnimation, easing: MotionTokens.InspectorEase, interactive: true);
        }
        UpdateBorderAnimation();

    }

    protected override void OnVisibleChanged(EventArgs e)

    {


        if (!Visible) { _saveArrowHoverAt = 0; _motion?.Stop(); _shimmerMotion?.Stop(); _shimmer = -1; _hover = 0; }

        base.OnVisibleChanged(e);

        UpdateBorderAnimation();

    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (PaintBackdrop is null)
            WindowTheme.PaintCanvas(e.Graphics, this, CanvasColor ?? Parent?.BackColor ?? WindowTheme.Background, SurfaceOwner);
    }

    protected override void WndProc(ref Message message)

    {

        if (_pressMotion is not null && NativeControlPainting.Handle(ref message, ClientRectangle, graphics => OnPaint(new PaintEventArgs(graphics, ClientRectangle)))) return;

        base.WndProc(ref message);

    }

    protected override void OnPaint(PaintEventArgs e)

    {

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        if (!_skipCanvas)
        {
            if (PaintBackdrop is { } backdrop) backdrop(e.Graphics, Bounds);
            else WindowTheme.PaintCanvas(e.Graphics, this, CanvasColor ?? Parent?.BackColor ?? WindowTheme.Background, SurfaceOwner);
        }

        var timelineSurface=SurfaceOwner is WaveformTimeline||Parent is WaveformTimeline;

        var primaryText=timelineSurface?WindowTheme.TimelineText:WindowTheme.Text;

        var secondaryText=timelineSurface?WindowTheme.TimelineSecondary:WindowTheme.Secondary;

        var mutedText=timelineSurface?WindowTheme.TimelineMuted:WindowTheme.Muted;

        var focusColor=timelineSurface?WindowTheme.TimelineAccent:WindowTheme.Accent;

        if (!NavigationStyle&&ScaleOnPress) _pressMotion.Apply(e.Graphics);

        if(HoverLift)e.Graphics.TranslateTransform(0,(float)(-2*_hover));
        if (TrackChip) { PaintTrackChip(e.Graphics); return; }
        if (PaneAction) { PaintPaneAction(e.Graphics); return; }
        if (FinalAction) { PaintFinalAction(e.Graphics); return; }
        if (Capsule > 0) { PaintCapsule(e.Graphics); return; }

        if (Borderless)

        {

            var tint=Emphasized && Name is ("ClipsDateView" or "ClipsGridView" or "ClipsGameView" or "ClipsListView") ? WindowTheme.AccentSelected : AccentTint is{} customTint?EditorTrackColors.OnSurface(customTint):StrongLabel?primaryText:secondaryText;

            var hoverTint=HoverAccentTint??(AccentTint is{} customHoverTint?EditorTrackColors.OnSurface(customHoverTint):WindowTheme.AccentHover);

            var calmAction = Name is "ShowAllSavedClips" or "ShowAllSavedClipsFooter" or "MarkAllClipsSeen";

            var color = IconSpinning ? WindowTheme.Accent : Enabled || StableDisabledAppearance ? WindowTheme.Blend(tint, calmAction ? WindowTheme.AccentHover : hoverTint, Enabled ? _hover : 0) : mutedText;

            var contentState = e.Graphics.Save();

            if (HoverGrow && Enabled && _hover > 0 && Name != "ShowAllSavedClips")

            {

                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

                var center = Name == "MarkAllClipsSeen" ? Width - 2f : Width / 2f;

                var growth = calmAction ? .10f : .09f;

                var scale = 1 + (float)_hover * growth;

                e.Graphics.TranslateTransform(center, Height / 2f);

                e.Graphics.ScaleTransform(scale, scale);

                e.Graphics.TranslateTransform(-center, -Height / 2f);

            }

            if (Name == "ShowAllSavedClips")
            {
                var textSize = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
                const float shaftLen = 11f;
                var gap = 8f;
                var startX = Math.Max(0f, Width - textSize.Width - gap - shaftLen - 2f);
                var textRect = new Rectangle((int)Math.Round(startX), 0, textSize.Width, Height);
                var textState = e.Graphics.Save();
                if (HoverGrow && Enabled && _hover > 0)
                {
                    var centerX = textRect.Left + textRect.Width / 2f;
                    e.Graphics.TranslateTransform(centerX, Height / 2f);
                    e.Graphics.ScaleTransform(1 + (float)_hover * .10f, 1 + (float)_hover * .10f);
                    e.Graphics.TranslateTransform(-centerX, -Height / 2f);
                }
                WindowTheme.DrawText(e.Graphics, Text, Font, textRect, color, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
                e.Graphics.Restore(textState);
                var arrowStartX = startX + textSize.Width + gap;
                var arrowEndX = Math.Min(Width - 2f, arrowStartX + shaftLen);
                var midY = Height / 2f + 0.5f;
                var head = 4.6f;
                using var arrowPen = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                e.Graphics.DrawLine(arrowPen, arrowStartX, midY, arrowEndX, midY);
                e.Graphics.DrawLines(arrowPen, [new PointF(arrowEndX - head, midY - head), new PointF(arrowEndX, midY), new PointF(arrowEndX - head, midY + head)]);
            }
            else
            {
                var markTextWidth = Name == "MarkAllClipsSeen" ? Math.Min(Math.Max(1, Width - 34), TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width + 2) : 0;
                var icon = !_iconOnly && _glyph is not null ? new Rectangle(markTextWidth > 0 ? Math.Max(0, Width - markTextWidth - 32) : 6, 0, 26, Height) : ClientRectangle;

                var iconState=e.Graphics.Save();

                if (DashboardWidgetSurface.Toaster && Name is ("CopySystemSpecifications" or "RefreshAudioDevices"
                    or "PopOutPerformance" or "DashboardStorage" or "DashboardChangeClipsFolder"))
                {
                    var cx = icon.Left + icon.Width / 2f;
                    var cy = icon.Top + icon.Height / 2f;
                    e.Graphics.TranslateTransform(cx, cy);
                    e.Graphics.ScaleTransform(.8f, .8f);
                    e.Graphics.TranslateTransform(-cx, -cy);
                }

                if(_iconAngle!=0){e.Graphics.TranslateTransform(icon.Left+icon.Width/2f,icon.Top+icon.Height/2f);e.Graphics.RotateTransform((float)_iconAngle);e.Graphics.TranslateTransform(-icon.Left-icon.Width/2f,-icon.Top-icon.Height/2f);}

                if (IconPainter is not null) IconPainter(e.Graphics, icon, color);

                else if (!AppIcons.Draw(e.Graphics, _glyph, icon, color)) WindowTheme.DrawText(e.Graphics, _glyph ?? Text, _glyph is null ? Font : _iconFont,

                    icon, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter, transparentSurface: HoverGrow);

                e.Graphics.Restore(iconState);

                if (!_iconOnly && _glyph is not null) WindowTheme.DrawText(e.Graphics, Text, Font,

                    markTextWidth > 0 ? new Rectangle(Width - markTextWidth - 2, 0, markTextWidth, Height) :
                    new Rectangle(38, 0, Math.Max(1, Width - 44), Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (markTextWidth > 0 ? TextFormatFlags.NoPadding : 0),transparentSurface: timelineSurface || HoverGrow);
            }

            e.Graphics.Restore(contentState);

            if (Focused && ShowFocusCues && Name is not ("ToggleSidebar" or "ToggleInspector"))

            {

                using var focus = new Pen(focusColor, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };

                e.Graphics.DrawLine(focus, Width / 2f - 5, Height - 4, Width / 2f + 5, Height - 4);

            }

            return;

        }

        if (LinkStyle)

        {

            var area = new Rectangle(0, 0, Width - 1, Height - 1);

            using var path = WindowTheme.Round(area, 7);

            using var surface = new SolidBrush(Color.FromArgb((int)(180 * _hover), WindowTheme.Raised)); e.Graphics.FillPath(surface, path);

            var linkAccent=AccentTint is {} linkTint?EditorTrackColors.OnSurface(linkTint):WindowTheme.Accent;

            var linkHover=AccentTint is not null?linkAccent:WindowTheme.AccentHover;

            var color = Enabled ? WindowTheme.Blend(WindowTheme.Blend(StrongLabel?WindowTheme.Text:linkAccent, linkHover, _hover), linkHover, _pressMotion.Progress) : WindowTheme.Muted;

            WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(8, 0, Width - 40, Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            var icon=new Rectangle(Width-30,0,24,Height);

            if(!AppIcons.Draw(e.Graphics,_glyph,icon,Enabled&&AccentTint is not null?linkAccent:color))WindowTheme.DrawText(e.Graphics, _glyph, _iconFont, icon, color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            if (Focused && ShowFocusCues) { using var focusBorder = new Pen(WindowTheme.Accent); e.Graphics.DrawPath(focusBorder, path); }

            return;

        }

        if (NavigationStyle)

        {

            var area = new Rectangle(0, 0, Width - 1, Height - 1);

            var isMainSidebar = Parent is NavigationSidebar { Name: "Sidebar" };

            var cornerR = isMainSidebar ? UiScale.Radius(8) : 8f;

            using var path = WindowTheme.Round(area, cornerR);

            var accent=AccentTint is{} tint?EditorTrackColors.OnSurface(tint):WindowTheme.Accent;

            if (Parent is NavigationSidebar sidebar)

            {

                if (_hover > 0 && IsHandleCreated && Visible && !Capture &&
                    !ClientRectangle.Contains(PointToClient(Cursor.Position)))
                {
                    _motion.Stop();
                    _hover = 0;
                }

                var hover = sidebar.Moving || sidebar.IsDestination(this)?0:_hover * (1 - sidebar.HighlightAmount(this));

                using var surface = new SolidBrush(Color.FromArgb((int)(180 * hover), WindowTheme.HoverSurface));

                e.Graphics.FillPath(surface, path);

                sidebar.PaintIndicator(e.Graphics, Location);

            }

            else

            {

                using var selected = new SolidBrush(Color.FromArgb((int)(WindowTheme.AccentSurface.A * _emphasis), accent));

                e.Graphics.FillPath(selected, path);

            }

            var amount = Parent is NavigationSidebar owner ? owner.HighlightAmount(this) : _emphasis;

            var selectedColor=Parent is NavigationSidebar{Segmented:true,Cards:false}?WindowTheme.Readable(accent):AccentTint is not null?accent:WindowTheme.AccentSelected;

            var baseColor=Parent?.Name=="EditorToolTabs"&&AccentTint is not null?accent:WindowTheme.Secondary;

            var color = Enabled || StableDisabledAppearance ? WindowTheme.Blend(baseColor, selectedColor, amount) : WindowTheme.Muted;

            if (Parent is NavigationSidebar { Horizontal: true })

            {

                if (Parent is NavigationSidebar {HeaderButtons:true})

                {

                    var content=NavigationSidebar.HeaderContent(ClientRectangle,Text,Font,DeviceDpi);

                    if(!AppIcons.Draw(e.Graphics,_glyph,content.Icon,color))WindowTheme.DrawText(e.Graphics,_glyph,_iconFont,content.Icon,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);

                    WindowTheme.DrawText(e.Graphics,Text,Font,content.Text,color,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);

                }

                else if (Parent.Name=="RecordingPresetChoices")

                    DockText.Draw(e.Graphics,Text,Font,Rectangle.Inflate(ClientRectangle,-3,0),color,

                        TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter,transparentSurface:true);

                else if (StackedIcon)

                {

                    var compact=Parent?.Name is "CropAspectChoices" or "TextLookChoices";

                    var iconSize=compact&&IconPainter is not null?(int)(44*DeviceDpi/96f):UiScale.Px(compact?18:28,compact?14:20);

                    // The font does not shrink with the layout; a shorter box would hide the label.
                    var gap=UiScale.Px(4,2);var labelH=Math.Max(UiScale.Px(compact?18:22,compact?14:16),Font.Height);
                    var stackH=Math.Max(UiScale.Px(compact?42:54,compact?32:40),iconSize+gap+labelH);

                    var iconTop=Math.Max(0,(Height-stackH)/2);

                    var iconBox = new Rectangle((Width-iconSize)/2, iconTop, iconSize, iconSize);

                    if(compact&&IconPainter is {} shapePainter)shapePainter(e.Graphics,iconBox,color);
                    else if(!AppIcons.Draw(e.Graphics, _glyph, iconBox, color))WindowTheme.DrawText(e.Graphics,_glyph,_iconFont,iconBox,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);

                    WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(0, iconTop+iconSize+gap, Width, labelH), color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis,transparentSurface:true);

                }

                else if(_glyph is not null)

                {

                    var textWidth=TextRenderer.MeasureText(Text,Font).Width;
                    if(WindowTheme.Light)
                    {
                        using var fmt=new StringFormat(StringFormat.GenericTypographic){FormatFlags=StringFormatFlags.NoWrap};
                        var gdiPlusW=(int)Math.Ceiling(e.Graphics.MeasureString(Text,UiFonts.Present(Font),PointF.Empty,fmt).Width)+2;
                        textWidth=Math.Max(textWidth,gdiPlusW);
                    }
                    var contentWidth=Math.Min(Width-8,textWidth+28);

                    var left=(Width-contentWidth)/2;

                    var iconBounds=new Rectangle(left,0,24,Height);

                    if(IconPainter is {} paintIcon)paintIcon(e.Graphics,iconBounds,color);else AppIcons.Draw(e.Graphics,_glyph,iconBounds,color);

                    WindowTheme.DrawText(e.Graphics,Text,Font,new Rectangle(left+28,0,Math.Max(1,contentWidth-28),Height),color,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);

                }

                else if (TrailingIconPainter is { } paintTrailing)
                {
                    var textWidth = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (WindowTheme.Light)
                    {
                        using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };
                        var gdiPlusW = (int)Math.Ceiling(e.Graphics.MeasureString(Text, UiFonts.Present(Font), PointF.Empty, fmt).Width) + 2;
                        textWidth = Math.Max(textWidth, gdiPlusW);
                    }
                    var gap = 6 * DeviceDpi / 96;
                    var side = 16 * DeviceDpi / 96;
                    var total = Math.Min(Width - 10, textWidth + gap + side);
                    var left = Math.Max(4, (Width - total) / 2);
                    var textArea = new Rectangle(left, 0, Math.Max(1, total - gap - side), Height);
                    WindowTheme.DrawText(e.Graphics, Text, Font, textArea, color,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    paintTrailing(e.Graphics, new Rectangle(left + total - side, (Height - side) / 2, side, side), color);
                }
                else WindowTheme.DrawText(e.Graphics, Text, Font, ClientRectangle, color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);

                if (Focused && ShowFocusCues)

                {

                    if (Parent?.Name == "RecordingPresetChoices")

                    {

                        if (Parent is NavigationSidebar presets && !presets.IsDestination(this))

                            {

                                using var focus = new Pen(WindowTheme.AccentBorder);

                                using var ring = WindowTheme.Round(RectangleF.Inflate(ClientRectangle, -4, -3), 5);

                                e.Graphics.DrawPath(focus, ring);

                            }

                    }

                    else { using var focusMark = new Pen(color,2); e.Graphics.DrawLine(focusMark,Width/2f-5,Height-5,Width/2f+5,Height-5); }

                }

                return;

            }

            var scaledIcon = isMainSidebar || Parent?.Name == "CustomisationSections";
            var iconW = scaledIcon ? UiScale.Px(28, 20) : 28;

            var iconPad = scaledIcon ? UiScale.Px(10, 7) : 10;

            var iconGap = scaledIcon ? UiScale.Px(10, 5) : 10;

            var iconX = isMainSidebar ? (UiScale.SidebarCollapsedWidth - iconW) / 2 - Left
                : CompactNavigation || _iconOnly ? (Width - iconW) / 2 : iconPad;

            var navigationIcon = new Rectangle(iconX, 0, iconW, Height);

            if (Parent is NavigationSidebar navigation) navigation.PaintNavigationIcon(e.Graphics, this, _glyph, navigationIcon, color);

            else if (!AppIcons.Draw(e.Graphics, _glyph, navigationIcon, color)) WindowTheme.DrawText(e.Graphics, _glyph, _iconFont, navigationIcon, color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            var textLeft = iconPad + iconW + iconGap;

            var rightPad = isMainSidebar ? UiScale.Px(6, 4) : 6;

            if (!CompactNavigation) WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(textLeft, 0, Math.Max(1, Width - textLeft - rightPad), Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);

            if (Focused && ShowFocusCues && Parent is not NavigationSidebar { Name: "Sidebar" }) { using var focusBorder = new Pen(WindowTheme.Accent); e.Graphics.DrawPath(focusBorder, path); }

            return;

        }

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);

        var animatedBorder=AnimatedBorder;
        var saveClip = Name == "SaveReplayClip";

        var replayHeader = ReplayControlSurface && (Parent is RecordingToolbar || Parent?.Parent is RecordingToolbar) && !SystemInformation.HighContrast;
        var inset = (RaisedSurface ? animatedBorder ? 3f : 1f : ReplayControlSurface ? .5f : 0f)
            + (HoverGrow && Enabled ? (float)(1 - _hover) * 2 * DeviceDpi / 96f : 0f)
            + (HoverLift ? 2f : 0f);
        if (saveClip) inset = Math.Max(inset, 2f * DeviceDpi / 96f);

        using var shape = WindowTheme.Round(new RectangleF(inset+.5f,inset+.5f,Math.Max(1,Width-1-2*inset),Math.Max(1,Height-1-2*inset)),CornerRadius);

        var fill = WindowTheme.Blend(WindowTheme.Raised, WindowTheme.HoverSurface, Enabled ? _hover : 0);

        if (AccentOnHover && Enabled) fill = WindowTheme.Blend(fill, WindowTheme.AccentSurface, _hover);

        var emphasis = EnabledReveal ? _emphasis*_enabledAmount : Enabled||StableDisabledAppearance ? _emphasis : 0;

        var buttonAccent = AccentTint is {} customAccent ? timelineSurface||EnabledReveal?customAccent:EditorTrackColors.OnSurface(customAccent) : WindowTheme.Accent;

        var toastPrimary=!EnabledReveal&&AccentTint is null&&WindowTheme.Light&&!WindowTheme.NeutralLight;

        var buttonForeground = AccentTint is not null ? WindowTheme.Readable(buttonAccent) : toastPrimary ? WindowTheme.ToastForeground : WindowTheme.AccentForeground;

        var buttonHover = AccentTint is not null ? WindowTheme.Blend(buttonAccent, buttonForeground, .1) : toastPrimary ? WindowTheme.Blend(WindowTheme.ToastCrust,Color.White,.12) : WindowTheme.AccentHover;

        var buttonPressed = AccentTint is not null ? WindowTheme.Blend(buttonAccent, buttonForeground, .2) : toastPrimary ? WindowTheme.Blend(WindowTheme.ToastCrust,Color.Black,.10) : WindowTheme.AccentPressed;

        var primary = toastPrimary ? WindowTheme.ToastCrust : WindowTheme.Blend(WindowTheme.Blend(buttonAccent, buttonHover, _hover), buttonPressed, _pressMotion.Progress);

        fill = WindowTheme.Blend(WindowTheme.Blend(fill, WindowTheme.Input, _pressMotion.Progress), primary, emphasis);

        using var brush = new LinearGradientBrush(bounds,

            WindowTheme.Blend(WindowTheme.Blend(fill, WindowTheme.BorderHover, .25), WindowTheme.Blend(AccentTint is not null ? buttonHover : WindowTheme.ToastLight, buttonHover, _hover), emphasis),

            WindowTheme.Blend(fill, WindowTheme.Blend(AccentTint is not null ? buttonPressed : WindowTheme.ToastCrust, buttonPressed, _pressMotion.Progress), emphasis), 65f);

        if (RaisedSurface && animatedBorder && Enabled)

        {

            using var glow = new Pen(Color.FromArgb(82, AccentTint??WindowTheme.AccentHover), 7);

            e.Graphics.DrawPath(glow, shape);

        }

        if(EnabledReveal)

        {

            var machined = DashboardWidgetSurface.Toaster;
            if (machined) DashboardWidgetSurface.PaintMachinedWell(e.Graphics, shape, bounds, _hover);
            else
            {
                using var quiet = new SolidBrush(WindowTheme.Blend(WindowTheme.Raised, WindowTheme.HoverSurface, _hover));
                e.Graphics.FillPath(quiet, shape);
            }

            if (_enabledAmount > 0 && !machined)

            {

                var reveal=e.Graphics.Save();e.Graphics.SetClip(shape,CombineMode.Intersect);

                var radius = Math.Max(1f, (float)(Math.Sqrt(Width * (double)Width + Height * (double)Height) * .69 * _enabledAmount));
                var opacity = Math.Clamp(_enabledAmount * 5, 0, 1);

                using var bloom=new GraphicsPath();bloom.AddEllipse(Width/2f-radius,Height/2f-radius,radius*2,radius*2);

                var ink=WindowTheme.Blend(primary,buttonHover,.12);

                using var emission=new PathGradientBrush(bloom)

                {

                    CenterPoint=new(Width/2f,Height/2f),

                    InterpolationColors=new ColorBlend

                    {

                        Colors = [Color.FromArgb(0, ink), Color.FromArgb((int)(225 * opacity), ink), Color.FromArgb((int)(255 * opacity), ink)],

                        Positions=[0,.26f,1]

                    }

                };

                e.Graphics.FillPath(emission,bloom);e.Graphics.Restore(reveal);

                using var sheen=new LinearGradientBrush(bounds,Color.FromArgb((int)(35*_enabledAmount),Color.White),Color.Transparent,65f);

                e.Graphics.FillPath(sheen,shape);

            }

        }

        else if (replayHeader)
        {
            RecordingControlSurface.PaintDeck(e.Graphics, shape, shape.GetBounds(), _hover, _pressMotion.Progress, emphasis, primary);
            if ((Parent as RecordingToolbar ?? Parent?.Parent as RecordingToolbar) is { } toolbar)
                toolbar.PaintPoweredEdge(e.Graphics, bounds, shape, DeviceDpi / 96f);
        }
        else if (ReplayControlSurface && !WindowTheme.Light && !SystemInformation.HighContrast)

            RecordingControlSurface.Paint(e.Graphics, shape, shape.GetBounds(), fill, WindowTheme.BorderHover, _pressMotion.Progress);

        else e.Graphics.FillPath(brush, shape);

        if (RaisedSurface && Enabled)

        {

            var state = e.Graphics.Save(); e.Graphics.SetClip(shape, CombineMode.Intersect);

            var pressed = _pressMotion.Progress;

            using var top = new Pen(Color.FromArgb((int)(52 * (1 - pressed)), Color.White), 1);

            using var bottom = new Pen(Color.FromArgb((int)((WindowTheme.Light?12:65) * (1 - pressed)), Color.Black), WindowTheme.Light?1:2);

            e.Graphics.DrawLine(top, inset+8, inset+1.5f, Width-inset-8, inset+1.5f);

            e.Graphics.DrawLine(bottom, inset+7, Height-inset-2.5f, Width-inset-7, Height-inset-2.5f);

            e.Graphics.Restore(state);

        }

        if (_shimmer is >= 0 and < 1)

        {

            var state = e.Graphics.Save(); e.Graphics.SetClip(shape, CombineMode.Intersect);

            var band = Math.Max(32, Width * .32f);

            e.Graphics.TranslateTransform(-band + (float)_shimmer * (Width + 2 * band), Height / 2f);

            e.Graphics.RotateTransform(18);

            var area = new RectangleF(-band / 2, -Height * 2, band, Height * 4);

            using var sheen = new LinearGradientBrush(area, Color.Transparent, Color.Transparent, 0f)

            { InterpolationColors = new ColorBlend { Colors = [Color.Transparent, Color.FromArgb(WindowTheme.Light ? 55 : 85, WindowTheme.Light ? WindowTheme.AccentPressed : Color.White), Color.Transparent], Positions = [0, .5f, 1] } };

            e.Graphics.FillRectangle(sheen, area); e.Graphics.Restore(state);

        }

        var hoverEdge = AccentOnHover ? WindowTheme.AccentHover : WindowTheme.BorderHover;

        var showFocus = Focused && ShowFocusCues && (!ReplayControlSurface || SystemInformation.HighContrast);
        using var outline = new Pen(showFocus ? WindowTheme.Accent : WindowTheme.Blend(WindowTheme.Blend(Outlined ? WindowTheme.BorderHover : WindowTheme.Border, hoverEdge, _hover), fill, emphasis)); if (!ReplayControlSurface || WindowTheme.Light && !replayHeader || SystemInformation.HighContrast || showFocus)

            e.Graphics.DrawPath(outline, shape);

        if (RaisedSurface && animatedBorder && Enabled)

        {

            using var rim = new Pen(AccentTint??WindowTheme.AccentHover, 1.2f); e.Graphics.DrawPath(rim, shape);

        }

        if (EnabledReveal && animatedBorder && _enabledAmount > 0)

        {

            using var activeEdge = new Pen(Color.FromArgb((int)(255 * _enabledAmount), saveClip ? WindowTheme.AccentHover : WindowTheme.RecordingBorder), saveClip ? 2f : 1.2f);

            e.Graphics.DrawPath(activeEdge, shape);

        }

        if (animatedBorder && (EnabledReveal ? _enabledAmount >= 1 && !_enabledMotion.Running : Enabled) && UiMotion.Enabled && !(EnabledReveal&&AccentPerimeter.SuppressDock))

        {

            UpdateBorderAnimation();

            AccentPerimeter.Paint(e.Graphics, bounds, shape, DeviceDpi / 96f, RaisedSurface,AccentTint ?? (EnabledReveal?WindowTheme.RecordingBorder:null), containGlow: saveClip, intensity: EnabledReveal ? _enabledAmount : 1);



        }

        var text = !Enabled&&!StableDisabledAppearance ? WindowTheme.Muted
            : EnabledReveal && DashboardWidgetSurface.Toaster ? WindowTheme.Text
            : WindowTheme.Blend(WindowTheme.Text, buttonForeground, emphasis);

        text=WindowTheme.Blend(fill,text,_contentVisibility);

        if(CaptureAction)

        {

            var captureTitle = UiScale.Font(20f, FontStyle.Bold, minPt: 14f);

            var captureMeta = UiScale.Font(11f, minPt: 8f);

            var center = Height / 2; var foreground = Enabled ? WindowTheme.Text : WindowTheme.Muted;

            if (Height < UiScale.Px(150, 118))

            {

                var compactIcon = UiScale.Px(40, 28);

                var compactX = UiScale.Px(20, 12);

                var textX = compactX + compactIcon + UiScale.Px(16, 10);

                var textW = Math.Max(1, Width - textX - UiScale.Px(16, 10));

                var rowH = UiScale.Px(28, 20);

                var rowGap = UiScale.Px(6, 4);

                var topY = Math.Max(4, (Height - (rowH + rowGap + UiScale.Px(24, 18))) / 2);

                AppIcons.Draw(e.Graphics, _glyph, new Rectangle(compactX, center - compactIcon / 2, compactIcon, compactIcon), foreground, SaveArrowDip);

                WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(textX, topY, textW, rowH), foreground, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                WindowTheme.DrawText(e.Graphics, ActionShortcut + " · " + ActionDetail, UiScale.Font(9f, minPt: 7.25f), new Rectangle(textX, topY + rowH + rowGap, textW, UiScale.Px(24, 18)), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                return;

            }

            var iconSide = UiScale.Px(56, 38);

            var titleH = UiScale.Px(40, 28);

            var badgeH = UiScale.Px(30, 22);

            var metaH = UiScale.Px(24, 18);

            AppIcons.Draw(e.Graphics, _glyph, new Rectangle((Width - iconSide) / 2, center - UiScale.Px(83, 58), iconSide, iconSide), foreground, SaveArrowDip);

            WindowTheme.DrawText(e.Graphics, Text, Width > UiScale.Px(250, 180) ? captureTitle : Font, new Rectangle(UiScale.Px(10, 6), center - UiScale.Px(24, 16), Math.Max(1, Width - UiScale.Px(20, 12)), titleH), foreground, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            var keyPad = UiScale.Px(22, 14);

            var keyMinW = UiScale.Px(68, 50);

            var keyWidth = Math.Min(Math.Max(1, Width - UiScale.Px(24, 16)), Math.Max(keyMinW, TextRenderer.MeasureText(ActionShortcut, captureMeta).Width + keyPad));

            var key = new Rectangle((Width - keyWidth) / 2, center + UiScale.Px(25, 16), keyWidth, badgeH);

            using var keyShape = WindowTheme.Round(key, UiScale.Radius(7));

            using var keyFill = new SolidBrush(WindowTheme.Input);

            using var keyEdge = new Pen(WindowTheme.BorderHover);

            e.Graphics.FillPath(keyFill, keyShape);

            e.Graphics.DrawPath(keyEdge, keyShape);

            WindowTheme.DrawText(e.Graphics, ActionShortcut, captureMeta, key, foreground, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            WindowTheme.DrawText(e.Graphics, ActionDetail, captureMeta, new Rectangle(UiScale.Px(10, 6), center + UiScale.Px(65, 48), Math.Max(1, Width - UiScale.Px(20, 12)), metaH), WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            return;

        }

        var textBounds = bounds; textBounds.Offset(0,_contentOffset);

        if (_glyph is not null)

        {

            var labelWidth=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding).Width;

            var left=TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.TopLeft or ContentAlignment.BottomLeft?10:Math.Max(10,(Width-labelWidth-32)/2);

            var compress=_glyph==AppIcons.ShareBox;

            var icon = _iconOnly ? bounds : new Rectangle(left, _contentOffset+(Height-24)/2, 24, 24);

            var iconState=e.Graphics.Save();

            if(_iconAngle!=0)
            {
                e.Graphics.TranslateTransform(icon.X+icon.Width/2f,icon.Y+icon.Height/2f);
                if(FlipIconOnHover){var flip=(float)Math.Cos(_iconAngle*Math.PI/180);e.Graphics.ScaleTransform(Math.Abs(flip)<.001f?.001f:flip,1);}
                else e.Graphics.RotateTransform((float)_iconAngle);
                e.Graphics.TranslateTransform(-icon.X-icon.Width/2f,-icon.Y-icon.Height/2f);
            }

            var iconColor=_glyph==AppIcons.ShareBox?text:Enabled&&AccentTint is not null?WindowTheme.Blend(buttonAccent,buttonForeground,emphasis):text;

            if(_iconOnly&&_glyph==AppIcons.ShareBox){var iconInset=(int)Math.Round(Math.Min(icon.Width,icon.Height)*.2);icon.Inflate(-iconInset,-iconInset);}

            if(IconPainter is not null)IconPainter(e.Graphics,icon,iconColor);

            else if(!AppIcons.Draw(e.Graphics,_glyph,icon,iconColor,_glyph == AppIcons.ShareBox ? _hover : _glyph == AppIcons.SaveReplay ? SaveArrowDip : null))WindowTheme.DrawText(e.Graphics, _glyph, _iconFont, icon, iconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            e.Graphics.Restore(iconState);

            var gap=32;

            textBounds = new Rectangle(left+gap, _contentOffset, Math.Max(1, Width-left-gap-6), Height);

        }

        if (!_iconOnly && (Name is "ChangeReplayShortcut" || EnabledReveal))

            DockText.Draw(e.Graphics,Text,Font,textBounds,text,

                (_glyph is null?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left)|TextFormatFlags.VerticalCenter);

        else if (!_iconOnly) WindowTheme.DrawText(e.Graphics, Text, Font, textBounds, text,

            (_glyph is null?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (showFocus) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -5, -5), text, fill);

    }

    public override Size GetPreferredSize(Size proposedSize)

    {

        if (_iconOnly) return new Size(40, 38);

        if (_glyph is null) return base.GetPreferredSize(proposedSize);

        var present = UiFonts.Present(Font) ?? Font;
        var text = TextRenderer.MeasureText(Text, present, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        var extraW = WindowTheme.Light ? Math.Max(text.Width, (int)Math.Ceiling(text.Width * 1.06f) + 6) : text.Width;

        return new Size(Math.Max(MinimumSize.Width, extraW + 52), Math.Max(MinimumSize.Height, text.Height + 16));

    }

    protected override void Dispose(bool disposing)

    { if (disposing) { if (_borderPassiveHooked) { UiFrameClock.PassiveTick -= OnBorderPassiveTick; _borderPassiveHooked = false; } if (_borderForm is not null) { _borderForm.Resize -= BorderWindowChanged;_borderForm.Activated-=BorderWindowChanged;_borderForm.Deactivate-=BorderWindowChanged; } _borderTimer?.Dispose(); _iconSpinMotion.Dispose();_iconSpinCompletion?.TrySetResult(); _shimmerMotion?.Dispose(); _motion.Dispose(); _pressMotion.Dispose();_captureTitle?.Dispose();_captureMeta?.Dispose(); _stateMotion.Dispose(); _enabledMotion.Dispose(); _contentMotion.Dispose(); _iconFont?.Dispose(); } base.Dispose(disposing); }

}



// GDI+ writes the alpha channel needed for legible text on the DWM backdrop.

internal sealed class GlassLabel : Label

{

    private (string Text, Font Font, int Width, int Dpi, Size Padding, bool Light)? _measureKey;

    private Size _measuredSize;

    private readonly UiMotion _textMotion = new();

    private string _lastText = "", _previousText = "";

    private double _textProgress = 1;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]

    internal bool AnimateChanges { get; set; } = false;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int TextTransitionMs { get; init; } = WindowTheme.FeedbackDuration;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool EntranceTextTransition { get; init; }

    internal void FinishTextTransition() { _textMotion.Stop(); _textProgress = 1; }

    internal GlassLabel() { UseCompatibleTextRendering = false; UseMnemonic = false; SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); }

    protected override void OnTextChanged(EventArgs args)

    {

        var previous = _lastText; _lastText = Text; base.OnTextChanged(args);

        if (_textMotion is null) return;

        if (!AnimateChanges || !Visible || !IsHandleCreated || previous.Length == 0) { FinishTextTransition(); return; }

        _previousText = previous;

        _textMotion.Start(TextTransitionMs, t => { _textProgress = t; Invalidate(); });

    }

    public override Size GetPreferredSize(Size proposedSize)

    {

        var width = MaximumSize.Width > 0 ? MaximumSize.Width : proposedSize.Width > 1 ? proposedSize.Width : 10000;

        width = Math.Max(1, width - Padding.Horizontal);

        var layoutFont = UiFonts.Present(Font) ?? Font;
        var key = (Text, layoutFont, width, DeviceDpi, Padding.Size, WindowTheme.Light);

        if (_measureKey == key) return _measuredSize;

        using var bitmap = new Bitmap(1, 1); bitmap.SetResolution(DeviceDpi, DeviceDpi);

        using var graphics = Graphics.FromImage(bitmap);

        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var size = TextRenderer.MeasureText(graphics, Text, layoutFont, new Size(width, 100000),

            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);

        if (WindowTheme.Light)
        {
            using var format = new StringFormat(StringFormat.GenericTypographic);
            var plus = Size.Ceiling(graphics.MeasureString(Text, layoutFont, width, format));
            size = new Size(Math.Min(width, Math.Max(size.Width, plus.Width + 4)), Math.Max(size.Height, plus.Height));
        }

        _measureKey = key;

        return _measuredSize = new Size(size.Width + Padding.Horizontal + 2, size.Height + Padding.Vertical + 2);

    }

    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);

    protected override void OnPaint(PaintEventArgs args)

    {

        var flags = TextFormatFlags.WordBreak;

        if (TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.MiddleCenter or ContentAlignment.MiddleRight) flags |= TextFormatFlags.VerticalCenter;

        if (TextAlign is ContentAlignment.TopCenter or ContentAlignment.MiddleCenter or ContentAlignment.BottomCenter) flags |= TextFormatFlags.HorizontalCenter;

        if (TextAlign is ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight) flags |= TextFormatFlags.Right;

        if (AutoEllipsis) flags |= TextFormatFlags.EndEllipsis;

        var bounds = new Rectangle(Padding.Left, Padding.Top, Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - Padding.Vertical));

        if (EntranceTextTransition && _textProgress < 1)
        {
            bounds.Offset(0, (int)Math.Round(3 * (1 - _textProgress)));
            WindowTheme.DrawText(args.Graphics, Text, Font, bounds, WindowTheme.Blend(BackColor, ForeColor, _textProgress), flags);
            return;
        }
        if (_textProgress < 1)
        {
            if (_textProgress < .5) WindowTheme.DrawText(args.Graphics, _previousText, Font, bounds, WindowTheme.Blend(BackColor, ForeColor, 1 - _textProgress * 2), flags);
            else WindowTheme.DrawText(args.Graphics, Text, Font, bounds, WindowTheme.Blend(BackColor, ForeColor, (_textProgress - .5) * 2), flags);
            return;
        }
        WindowTheme.DrawText(args.Graphics, Text, Font, bounds, ForeColor, flags);

    }

    protected override void OnVisibleChanged(EventArgs args) { if (!Visible && _textMotion is not null) FinishTextTransition(); base.OnVisibleChanged(args); }

    protected override void Dispose(bool disposing) { if (disposing) _textMotion.Dispose(); base.Dispose(disposing); }

}



internal sealed class ModernCheckBox : CheckBox

{

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool ToggleStyle {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool SettingRowStyle {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? IconGlyph {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? Description {get;set;}

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color? AccentTint {get;set;}

    private readonly ControlFace _face;

    private readonly UiMotion _motion = new();

    private double _checked;
    private bool _hovered;

    internal ModernCheckBox()

    {

        _face = new ControlFace(DrawFace) { Cursor = Cursors.Hand };

        Controls.Add(_face); _face.BringToFront();

        _face.Click += (_, _) => { Focus(); OnClick(EventArgs.Empty); };
        _face.MouseEnter += (_, _) => { _hovered = true; _face.Invalidate(); };
        _face.MouseLeave += (_, _) => { _hovered = false; _face.Invalidate(); };

    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (SettingRowStyle)
        {
            var h = UiScale.Px(string.IsNullOrWhiteSpace(Description) ? 48 : 62, 42);
            return new Size(Math.Max(UiScale.Px(260, 200), proposedSize.Width), h);
        }
        return base.GetPreferredSize(proposedSize);
    }

    protected override void OnCheckedChanged(EventArgs args)

    {

        base.OnCheckedChanged(args);

        var start = _checked;

        _motion.Start(WindowTheme.FeedbackDuration, t => { _checked = start + ((Checked ? 1 : 0) - start) * t; _face?.Invalidate(); });

    }

    protected override void OnTextChanged(EventArgs args) { base.OnTextChanged(args); _face?.Invalidate(); }

    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); _face?.Invalidate(); }

    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); _face?.Invalidate(); }

    private void DrawFace(Graphics g, Rectangle bounds)

    {

        WindowTheme.PaintCanvas(g, this, BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;

        if(SettingRowStyle)
        {
            var cardRect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using var cardPath = WindowTheme.Round(cardRect, UiScale.Radius(11));
            var tintAmount = Checked ? (_hovered ? 0.11 : 0.07) : (_hovered ? 0.05 : 0.0);
            var cardColor = WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, tintAmount);
            using var cardBrush = new SolidBrush(cardColor);
            var edgeColor = Focused && ShowFocusCues ? WindowTheme.Accent
                : Checked ? WindowTheme.Blend(WindowTheme.Border, WindowTheme.Accent, 0.42)
                : _hovered ? WindowTheme.BorderHover : WindowTheme.Border;
            using var cardPen = new Pen(edgeColor, Focused && ShowFocusCues ? 1.6f : 1f);
            g.FillPath(cardBrush, cardPath);
            g.DrawPath(cardPen, cardPath);

            var pad = UiScale.Px(12, 8);
            var textLeft = cardRect.Left + pad;
            if (!string.IsNullOrEmpty(IconGlyph))
            {
                var badgeSide = UiScale.Px(34, 26);
                var badge = new Rectangle(textLeft, cardRect.Top + (cardRect.Height - badgeSide) / 2, badgeSide, badgeSide);
                using var badgePath = WindowTheme.Round(badge, UiScale.Radius(9));
                using var badgeFill = new SolidBrush(WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, Checked ? 0.20 : 0.08));
                g.FillPath(badgeFill, badgePath);
                var glyphRect = Rectangle.Inflate(badge, -UiScale.Px(7, 5), -UiScale.Px(7, 5));
                AppIcons.Draw(g, IconGlyph, glyphRect, Checked ? WindowTheme.Accent : WindowTheme.Text);
                textLeft = badge.Right + UiScale.Px(12, 8);
            }

            var trackW = UiScale.Px(44, 34);
            var trackH = UiScale.Px(24, 18);
            var track = new RectangleF(cardRect.Right - pad - trackW, cardRect.Top + (cardRect.Height - trackH) / 2f, trackW, trackH);
            using var trackPath = WindowTheme.Round(track, trackH / 2f);
            using var trackBg = new SolidBrush(Enabled ? WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, _checked) : WindowTheme.Surface);
            using var trackBorder = new Pen(Checked ? WindowTheme.Blend(WindowTheme.Accent, Color.White, 0.15) : WindowTheme.BorderHover, 1f);
            g.FillPath(trackBg, trackPath);
            g.DrawPath(trackBorder, trackPath);

            var knobSize = trackH - 6;
            var knobX = track.Left + 3 + (track.Width - knobSize - 6) * (float)_checked;
            using var knobBrush = new SolidBrush(Enabled ? Color.White : WindowTheme.Muted);
            g.FillEllipse(knobBrush, knobX, track.Top + 3, knobSize, knobSize);

            var textWidth = Math.Max(40, (int)track.Left - textLeft - UiScale.Px(12, 8));
            var titleFont = UiScale.Font(9.8f, FontStyle.Bold, minPt: 7.75f);
            var titleColor = Enabled ? ForeColor : WindowTheme.Muted;
            if (!string.IsNullOrWhiteSpace(Description))
            {
                var topPad = UiScale.Px(8, 5);
                var titleH = UiScale.Px(20, 15);
                WindowTheme.DrawText(g, Text, titleFont, new Rectangle(textLeft, cardRect.Top + topPad, textWidth, titleH),
                    titleColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                var descFont = UiScale.Font(8.6f, minPt: 7f);
                WindowTheme.DrawText(g, Description, descFont,
                    new Rectangle(textLeft, cardRect.Top + topPad + titleH + 1, textWidth, Math.Max(14, cardRect.Height - topPad * 2 - titleH)),
                    WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else
            {
                WindowTheme.DrawText(g, Text, titleFont, new Rectangle(textLeft, cardRect.Top, textWidth, cardRect.Height),
                    titleColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            return;
        }

        if(ToggleStyle)

        {

            var trackH=Math.Min(24f,Math.Max(14f,Height-4f));

            var track=new RectangleF(1f,(Height-trackH)/2f,Math.Max(trackH+8f,Width-3f),trackH);

            using var outline=WindowTheme.Round(track,trackH/2f);

            using var background=new SolidBrush(WindowTheme.Blend(WindowTheme.Raised,AccentTint is {} tint?EditorTrackColors.OnSurface(tint):WindowTheme.Accent,_checked));g.FillPath(background,outline);

            using var border=new Pen(Focused&&ShowFocusCues?WindowTheme.Text:WindowTheme.BorderHover,Focused&&ShowFocusCues?2:1);g.DrawPath(border,outline);

            var onTint=AccentTint is{} thumbTint?EditorTrackColors.OnSurface(thumbTint):WindowTheme.Accent;

            using var thumb=new SolidBrush(Enabled?WindowTheme.Blend(WindowTheme.Text,WindowTheme.Readable(onTint),_checked):WindowTheme.Muted);

            var thumbD=Math.Max(8f,trackH-6f);

            g.FillEllipse(thumb,track.Left+3f+(track.Width-thumbD-6f)*(float)_checked,track.Top+3f,thumbD,thumbD);return;

        }

        var box = new Rectangle(1, Math.Max(1, (Height - 16) / 2), 16, 16);

        var low = WindowTheme.Raised; var high = WindowTheme.Accent;

        using var path = WindowTheme.Round(box, 4); using var fill = new SolidBrush(Color.FromArgb(low.R + (int)((high.R - low.R) * _checked), low.G + (int)((high.G - low.G) * _checked), low.B + (int)((high.B - low.B) * _checked)));

        using var edge = new Pen(ContainsFocus ? WindowTheme.Accent : WindowTheme.Border);

        g.FillPath(fill, path); g.DrawPath(edge, path);

        if (_checked > 0)

        {

            using var tick = new Pen(Color.FromArgb((int)(255 * _checked), WindowTheme.Surface), 1.8f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};

            g.DrawLines(tick, new Point[] { new(box.X + 3, box.Y + 8), new(box.X + 7, box.Y + 12), new(box.X + 13, box.Y + 4) });

        }

        WindowTheme.DrawText(g, Text, Font, new Rectangle(23, 0, Math.Max(0, Width - 23), Height), Enabled ? ForeColor : WindowTheme.Muted,

            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(22, 1, Math.Max(0, Width - 24), Height - 2));

    }

    protected override void Dispose(bool disposing) { if (disposing) _motion.Dispose(); base.Dispose(disposing); }

}





