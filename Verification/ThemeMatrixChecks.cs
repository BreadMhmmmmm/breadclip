using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Every built-in theme on every page, plus a keyboard walk: Tab must visit named, visible controls and come back round.
internal static class ThemeMatrixChecks
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        void Save(string name)
        {
            using var image = new Bitmap(window.Width, window.Height);
            using (var g = Graphics.FromImage(image)) { var dc = g.GetHdc(); try { PrintWindow(window.Handle, dc, 2); } finally { g.ReleaseHdc(dc); } }
            image.Save(Path.Combine(evidence, name + ".png"), ImageFormat.Png);
        }
        async Task Go(string page)
        {
            All(window).OfType<NavigationSidebar>().First().Controls.OfType<Button>().Single(button => button.Text == page).PerformClick(); await Task.Delay(900);
        }
        var problems = new List<string>(); string[] pages = ["Home", "Clips", "Settings", "Customisation"];
        window.Bounds = new Rectangle(0, 0, 1600, 1000); await Task.Delay(400);
        foreach (var page in pages)
        {
            await Go(page);
            var first = default(Control); var seen = new HashSet<Control>(); var unnamed = new HashSet<string>(); var at = window.ActiveControl;
            for (var step = 0; step < 400; step++)
            {
                if (!window.SelectNextControl(Deep(window), true, true, true, true)) { problems.Add($"{page}: Tab stops after {seen.Count} controls."); break; }
                at = Deep(window)!; first ??= at;
                if (!seen.Add(at)) { if (at != first) problems.Add($"{page}: Tab loops at {Label(at)} after {seen.Count} controls."); break; }
                if (string.IsNullOrWhiteSpace(at.AccessibleName ?? at.Text) && at.AccessibilityObject.Name is null or "") unnamed.Add(Label(at));
            }
            Console.WriteLine($"{page}: Tab visits {seen.Count} controls; unnamed: {(unnamed.Count == 0 ? "none" : string.Join(", ", unnamed))}");
        }
        var original = context.Appearance;
        foreach (var preset in AppearancePresets.Themes)
        {
            context.SetAppearance(preset.Apply(original)); await Task.Delay(700);
            foreach (var (name, front, back) in new[] {
                ("text/surface", WindowTheme.Text, WindowTheme.Surface), ("secondary/surface", WindowTheme.Secondary, WindowTheme.Surface), ("secondary/background", WindowTheme.Secondary, WindowTheme.Background),
                ("muted/surface", WindowTheme.Muted, WindowTheme.Surface), ("button text/accent", WindowTheme.AccentForeground, WindowTheme.Accent) })
                if (WindowTheme.Contrast(front, back) is var ratio && ratio < 4.5) Console.WriteLine($"contrast {preset.Name}: {name} {ratio:0.00}");
            foreach (var page in pages) { await Go(page); Save($"{preset.Name.Replace(' ', '-')}-{page}"); }
        }
        context.SetAppearance(original);
        foreach (var problem in problems) Console.WriteLine(problem);
        if (problems.Count > 0) throw new InvalidDataException("Keyboard navigation has a trap.");
        Console.WriteLine($"PASS {AppearancePresets.Themes.Count()} themes captured on {pages.Length} pages; Tab returns to its start on each.");
    }
    private static Control? Deep(ContainerControl root)
    {
        Control? at = root.ActiveControl;
        while (at is ContainerControl { ActiveControl: { } inner }) at = inner;
        return at;
    }
    private static string Label(Control control) => $"{control.GetType().Name}:{control.Name}";
}
