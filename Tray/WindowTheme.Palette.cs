using Microsoft.Win32;

namespace InstantReplay.Tray;

internal static partial class WindowTheme
{
    internal static bool Light { get; private set; }
    internal static bool NeutralDark {get;private set;}
    internal static bool NeutralLight {get;private set;}
    private static bool WindowsLight()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is int value && value != 0; }
        catch { return false; }
    }
    internal static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double V(byte channel) { var s = channel / 255d; return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }
            return .2126 * V(c.R) + .7152 * V(c.G) + .0722 * V(c.B);
        }
        var x = L(a); var y = L(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    internal static Color Readable(Color background) => Contrast(background, Color.White) >= Contrast(background, Color.FromArgb(10, 10, 11)) ? Color.White : Color.FromArgb(10, 10, 11);
    private static Color[] Palette() => [Background, Shell, Surface, SurfaceLight, EdgeLight, Raised, DeckTop, DeckBottom, Input, HoverSurface, Border, BorderHover, InputBorder,
        Text, Secondary, Muted, Accent, ToastLight, ToastCrust, AccentHover, AccentPressed, AccentSelected, AccentForeground, AccentSurface, AccentBorder, ChartSecondary, ProgressTrack, StatusBackground, StatusBorder, Success,
        Danger, Information, ToastForeground, TimelineBackground, TimelineSurface, TimelineText, TimelineSecondary, TimelineMuted, TimelineBorder, TimelineAccent, TimelinePlayhead];

    internal static string? ActiveMascotName { get; private set; }
    internal static string? ActivePresetName { get; private set; }

    internal static void Configure(AppearancePreferences preferences, bool refresh = true)
    {
        var before = Palette();
        ActivePresetName = AppearancePresets.Themes.FirstOrDefault(preset => preset.Matches(preferences))?.Name;
        ActiveMascotName = preferences.Mascot == "Follow theme" ? ActivePresetName : preferences.Mascot;
        UiFonts.StyleFamily = preferences.Typeface != "Theme default" ? preferences.Typeface : ActivePresetName switch
        {
            "Blurple" or "Blurple Night" => "Segoe UI",
            "Breadify" => "Bahnschrift",
            _ => "Inter"
        };
        Light = preferences.Theme == AppTheme.Light || preferences.Theme == AppTheme.System && WindowsLight();
        var background = preferences.CustomBackground ? AppearancePreferences.Colour(preferences.Background) : Light ? Color.FromArgb(247, 246, 243) : Color.FromArgb(13, 14, 16);
        if (SystemInformation.HighContrast) background = SystemColors.Window;
        if (preferences.CustomBackground) Light = Readable(background) != Color.White;
        NeutralDark=!Light&&!preferences.CustomBackground&&preferences.Accent==0xBEC6D2&&!SystemInformation.HighContrast;
        if(NeutralDark)background=Color.FromArgb(11,13,16);
        NeutralLight=Light&&!preferences.CustomBackground&&preferences.Accent==0x59616D&&!SystemInformation.HighContrast;
        var designedLight = Light && !preferences.CustomBackground && !SystemInformation.HighContrast;
        var lift = Readable(background) == Color.White ? Color.White : Color.Black;
        Color Layer(double amount)
        { var colour = Blend(background, lift, amount); for (var i = 0; i < 12 && Contrast(colour, Text) < 4.5; i++) { amount /= 2; colour = Blend(background, lift, amount); } return colour; }
        if (designedLight)
        {
            Background = Color.FromArgb(247, 246, 243);
            Shell = Color.FromArgb(240, 237, 232);
            Surface = SurfaceLight = Raised = DeckTop = Color.White;
            DeckBottom = Color.FromArgb(248, 246, 242);
            Input = Color.FromArgb(255, 255, 255);
            HoverSurface = Color.FromArgb(240, 236, 229);
            Text = Color.FromArgb(37, 35, 32);
            Secondary = Color.FromArgb(98, 95, 90);
            Muted = Color.FromArgb(112, 108, 102);
            Border = Color.FromArgb(228, 224, 217);
            BorderHover = Color.FromArgb(205, 199, 190);
            InputBorder = Color.FromArgb(194, 187, 177);
            EdgeLight = Color.White;
        }
        else
        {
            Background = background; Text = SystemInformation.HighContrast ? SystemColors.WindowText : Readable(background);
            if (Light && !SystemInformation.HighContrast && Contrast(Color.FromArgb(47, 42, 35), background) >= 4.5) Text = Color.FromArgb(47, 42, 35);
            Shell = Layer(.015); Surface = Layer(.04); SurfaceLight = Layer(.075); Raised = Layer(.06);
            DeckTop = Layer(.10); DeckBottom = Layer(.055); Input = Layer(.05); HoverSurface = Layer(.09);
            if (Light)
            {
                var paper = Color.FromArgb(255, 254, 251);
                Shell = Blend(background, Color.FromArgb(92, 76, 54), .055); Surface = Blend(background, paper, .9); SurfaceLight = Color.White; Raised = Surface;
                DeckTop = paper; DeckBottom = Blend(paper, background, .45); Input = Blend(background, paper, .3); HoverSurface = Blend(background, Text, .055);
            }
            Border = Blend(background, lift, .18); BorderHover = Blend(background, lift, .30); InputBorder = Border; EdgeLight = Blend(background, lift, .35);
            if (Light) { Border = Blend(background, Text, .12); BorderHover = Blend(background, Text, .25); InputBorder = Blend(background, Text, .17); EdgeLight = Color.White; }
            Secondary = Blend(background, Text, .76); if (Contrast(Secondary, background) < 4.5) Secondary = Text;
            Muted = Blend(background, Text, .66); if (Contrast(Muted, background) < 4.5) Muted = Secondary;
        }
        if(NeutralDark)
        {
            Background=Color.FromArgb(11,13,16);Shell=Color.FromArgb(15,17,21);
            Surface=Color.FromArgb(22,25,30);SurfaceLight=Color.FromArgb(29,33,39);
            Raised=Color.FromArgb(28,32,38);DeckTop=Color.FromArgb(29,33,39);DeckBottom=Color.FromArgb(21,24,29);
            Input=Color.FromArgb(17,20,25);HoverSurface=Color.FromArgb(36,41,49);
            Border=Color.FromArgb(52,59,69);BorderHover=Color.FromArgb(79,89,103);InputBorder=Border;
            EdgeLight=Color.FromArgb(88,98,111);Text=Color.FromArgb(242,245,248);
            Secondary=Color.FromArgb(175,185,198);Muted=Color.FromArgb(143,154,169);
        }
        if(NeutralLight)
        {
            Background=Surface=SurfaceLight=Raised=DeckTop=DeckBottom=Input=Color.White;
            Shell=Color.FromArgb(246,247,249);HoverSurface=Color.FromArgb(237,240,244);
            Text=Color.FromArgb(25,29,35);Secondary=Color.FromArgb(73,81,93);Muted=Color.FromArgb(96,105,117);
            Border=Color.FromArgb(215,220,227);BorderHover=Color.FromArgb(167,177,189);InputBorder=BorderHover;
        }
        Accent = NeutralDark ? Color.FromArgb(72,209,122) : AppearancePreferences.Colour(preferences.Accent);
        if (Light && preferences.Accent == 0xE2B36F) Accent = Color.FromArgb(154, 99, 54);
        if (Light) for (var i = 0; i < 12 && Contrast(Accent, Surface) < 3; i++) Accent = Blend(Accent, Text, .1);
        AccentForeground = Readable(Accent);
        Color Tone(Color target, double amount)
        { var colour = Blend(Accent, target, amount); for (var i = 0; i < 12 && Contrast(colour, AccentForeground) < 4.5; i++) { amount /= 2; colour = Blend(Accent, target, amount); } return colour; }
        AccentHover = Tone(AccentForeground, .10); AccentPressed = Tone(AccentForeground, .20);
        ToastLight = Tone(Color.White, .25);
        ToastCrust = Tone(Color.Black, .14);
        if(NeutralLight){ToastLight=Color.FromArgb(120,130,144);ToastCrust=Accent;}
        ToastForeground = Readable(ToastCrust);
        AccentSelected = Accent;
        for (var i = 0; i < 10 && Contrast(AccentSelected, Shell) < 4.5; i++) AccentSelected = Blend(AccentSelected, Text, .22);
        AccentSurface = Color.FromArgb(designedLight ? 36 : 30, Accent); AccentBorder = Color.FromArgb(designedLight ? 92 : 90, Accent);
        ChartSecondary = Blend(Accent, Text, .3);
        ProgressTrack = designedLight ? Color.FromArgb(231, 227, 220) : Layer(.12); StatusBackground = Shell; StatusBorder = Border;
        if(NeutralLight){ProgressTrack=Color.FromArgb(215,220,227);ChartSecondary=Secondary;}
        Success = DashboardWidgetSurface.Toaster ? AccentSelected : Light ? Color.FromArgb(20, 117, 58) : Color.FromArgb(72, 209, 122);
        Danger = Light ? Color.FromArgb(180, 71, 69) : Color.FromArgb(239, 112, 110);
        Information = Light ? Color.FromArgb(53, 113, 168) : Color.FromArgb(121, 169, 245);
        TimelineBackground = Background;
        TimelineSurface = Surface;
        TimelineText = Text;
        TimelineSecondary = Secondary;
        TimelineMuted = Muted;
        TimelineBorder = BorderHover;
        TimelineAccent = Accent;
        TimelinePlayhead = ToastLight;
        if (SystemInformation.HighContrast)
        {
            Background = Shell = Surface = SurfaceLight = Raised = DeckTop = DeckBottom = Input = HoverSurface = StatusBackground = SystemColors.Window;
            Text = Secondary = Muted = Border = BorderHover = InputBorder = EdgeLight = StatusBorder = SystemColors.WindowText;
            Accent = AccentHover = AccentPressed = ToastLight = ToastCrust = SystemColors.Highlight; AccentForeground = SystemColors.HighlightText; AccentSelected = SystemColors.WindowText;
            Danger = Information = TimelineBackground = TimelineSurface = TimelineBorder = TimelineAccent = TimelinePlayhead = SystemColors.Highlight;
            TimelineText = TimelineSecondary = TimelineMuted = SystemColors.WindowText; ToastForeground = SystemColors.HighlightText;
        }
        ToolStripManager.Renderer = new PaletteMenuRenderer();
        if (!refresh) return;
        var after = Palette(); var replacements = new Dictionary<int, Color>();
        for (var i = 0; i < before.Length; i++) replacements.TryAdd(before[i].ToArgb(), after[i]);
        void Recolour(Control control)
        {
            if (control is RecordingEdgeTab or DesktopCompanion || control.Name is "VideoSurface" or "MediaMessage") return;
            if (replacements.TryGetValue(control.BackColor.ToArgb(), out var back)) control.BackColor = back;
            if (replacements.TryGetValue(control.ForeColor.ToArgb(), out var fore)) control.ForeColor = fore;
            if (control is RoundedButton button && button.CanvasColor is { } canvas && replacements.TryGetValue(canvas.ToArgb(), out var mapped)) button.CanvasColor = mapped;
            foreach (Control child in control.Controls) Recolour(child);
            if(control is TextBoxBase)control.ForeColor=Text;
            if(control is ModernNumberBox number)number.ApplyThemePalette();
            if (control is AudioDevicesCard audio)
            {
                audio.ApplyMaterialPalette();
                audio.PerformLayout();
            }
            if(control is SystemSpecsCard specifications)specifications.RefreshMaterialTypography();
            if(control is DashboardWidgetColumn widgets)widgets.RefreshTheme();
            else if(control is EditorScrollFade edge)edge.RefreshContent();
            else if(control is WaveformTimeline timeline)timeline.ApplyThemePalette();
            else if(control is ClipPreview preview)preview.ApplyThemePalette();
            else if(control is PreviewEditor editor)editor.ApplyStudioPalette();
            else if(control is TimelineWorkspace workspace)workspace.BackColor=TimelineBackground;
            else if(control is TimelineViewport viewport)viewport.BackColor=TimelineBackground;
            else if(control is TimelineControlsBar timelineControls)timelineControls.BackColor=TimelineSurface;
            if (control is ScrollableControl scroll && (scroll.AutoScroll||scroll is ClipGallery) && control.IsHandleCreated) DarkScrollbars(control);
            control.Invalidate();
        }
        foreach (var form in Application.OpenForms.Cast<Form>().ToArray())
        { Recolour(form); if (form.IsHandleCreated && form is not RecordingEdgeTab and not DesktopCompanion) DarkTitleBar(form); if (form is RecorderWindow window) window.RefreshScaledThemeLayout(); }
        ToolStripManager.Renderer = new PaletteMenuRenderer();
    }
    private sealed class PaletteMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {using var brush=new System.Drawing.Drawing2D.LinearGradientBrush(e.AffectedBounds,Blend(Surface,Accent,.045),Surface,90f);e.Graphics.FillRectangle(brush,e.AffectedBounds);}
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using var outline=Round(new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),10);using var edge=new Pen(Border);e.Graphics.DrawPath(edge,outline);}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {if(e.Item.Selected&&e.Item.Enabled){using var shape=Round(new Rectangle(4,1,e.Item.Width-8,e.Item.Height-2),7);using var brush=new SolidBrush(Blend(Surface,Accent,.14));e.Graphics.FillPath(brush,shape);}}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {using var edge=new Pen(Border);e.Graphics.DrawLine(edge,12,e.Item.Height/2,e.Item.Width-12,e.Item.Height/2);}
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=e.Item?.Enabled==true?Accent:Muted;base.OnRenderArrow(e);}
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {AppIcons.Draw(e.Graphics,"\uE73E",e.ImageRectangle,Accent);}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // One text column and vertical midpoint for label and menu rows.
            var left=e.ToolStrip is ToolStripDropDownMenu{ShowCheckMargin:true} or ToolStripDropDownMenu{ShowImageMargin:true}?38:12;
            e.TextRectangle=new Rectangle(left,0,Math.Max(1,e.Item.Width-left-24),e.Item.Height);
            e.TextFormat=(e.TextFormat&~(TextFormatFlags.Top|TextFormatFlags.Bottom))|TextFormatFlags.VerticalCenter|TextFormatFlags.Left;
            e.TextColor=e.Item.Tag as string=="BreadBrand"?Accent:e.Item.Enabled?(e.Item.Selected?Accent:Text):Muted;
            if(e.Item.Tag as string=="BreadBrand"){using var brand=new Font(e.TextFont??UiFonts.Default,FontStyle.Bold);e.TextFont=brand;var titleBounds=e.TextRectangle;titleBounds.Offset(3,0);WindowTheme.DrawText(e.Graphics,e.Text,brand,titleBounds,Accent,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);}else base.OnRenderItemText(e);
        }
    }
}
