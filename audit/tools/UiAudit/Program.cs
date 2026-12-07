using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace QaAudit;

internal static class Program
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

    private static int Main(string[] args)
    {
        if (args.Length != 1 || Directory.Exists(args[0]) || !File.Exists("InstantReplay.sln"))
        { Console.Error.WriteLine("Usage, from the source root: UiAudit <new output directory>"); return 1; }
        var outDir = Path.GetFullPath(args[0]);
        var shotsDir = Path.Combine(outDir, "screenshots");
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(shotsDir);

        var tcs = new TaskCompletionSource<int>();
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                var syncForm = new Form { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(-32000, -32000, 1, 1) };
                syncForm.Shown += async (_, _) =>
                {
                    try
                    {
                        await RunAuditAsync(outDir, shotsDir);
                        tcs.TrySetResult(0);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(ex);
                        tcs.TrySetResult(1);
                    }
                    finally
                    {
                        syncForm.Close();
                        Application.ExitThread();
                    }
                };
                Application.Run(syncForm);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                tcs.TrySetResult(1);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task.GetAwaiter().GetResult();
    }

    private sealed record GeometryIssue(string Screen, string Kind, string ControlName, string ControlType, string Detail, string Bounds);
    private sealed record PageMetrics(string Screen, int ResolutionW, int ResolutionH, string Theme, double TransitionMs, int ControlCount, int OverflowCount, int OverlapCount, int MissingA11yCount, int SmallTargetCount, string ScreenshotFile);

    private static async Task RunAuditAsync(string outDir, string shotsDir)
    {
        var appDir = Path.Combine(outDir, "_qa_fixture");
        Directory.CreateDirectory(appDir);

        var trayAsm = Assembly.Load("InstantReplay.Tray");
        var ctxType = trayAsm.GetType("InstantReplay.Tray.TrayApplicationContext", true)!;
        var winType = trayAsm.GetType("InstantReplay.Tray.RecorderWindow", true)!;
        var uiScaleType = trayAsm.GetType("InstantReplay.Tray.UiScale", true)!;
        var appThemeType = trayAsm.GetType("InstantReplay.Tray.AppTheme", true)!;

        var swTotal = Stopwatch.StartNew();
        using var context = (ApplicationContext)Activator.CreateInstance(ctxType, Any, null, new object?[] { appDir, false, false }, null)!;
        var clipsDir = (string)ctxType.GetProperty("ClipsDirectory", Any)!.GetValue(context)!;
        Directory.CreateDirectory(clipsDir);
        var sample = Path.GetFullPath("Tray/Assets/tour-sample.mp4");
        if (File.Exists(sample))
            File.Copy(sample, Path.Combine(clipsDir, "QA-Audit-Sample.mp4"), overwrite: true);

        var swMethod = ctxType.GetMethod("ShowWindow", Any)!;
        var coldSw = Stopwatch.StartNew();
        swMethod.Invoke(context, swMethod.GetParameters().Select(p => p.DefaultValue).ToArray());
        var window = Application.OpenForms.Cast<Form>().Single(f => f.GetType() == winType);
        var defaultMinSize = window.MinimumSize;
        await Task.Delay(350);
        Application.DoEvents();
        coldSw.Stop();

        var proc = Process.GetCurrentProcess();
        var memStart = CaptureProcStats(proc, "cold_start");

        var homeNav = (Button)winType.GetField("_homeNav", Any)!.GetValue(window)!;
        var clipsNav = (Button)winType.GetField("_clipsNav", Any)!.GetValue(window)!;
        var settingsNav = (Button)winType.GetField("_settingsNav", Any)!.GetValue(window)!;
        var customNav = (Button)winType.GetField("_customisationNav", Any)!.GetValue(window)!;
        var helpNav = (Button)winType.GetField("_helpNav", Any)!.GetValue(window)!;
        var transition = winType.GetField("_transition", Any)!.GetValue(window)!;
        var transitionCompProp = transition.GetType().GetProperty("Completion", Any)!;
        var customPageField = winType.GetField("_customisationPage", Any)!;
        var setAppearance = ctxType.GetMethod("SetAppearance", Any)!;
        var defaultAppearance = ctxType.GetProperty("Appearance", Any)!.GetValue(context)!;
        var appThemeProp = defaultAppearance.GetType().GetProperty("Theme", Any)!;
        var layoutShell = winType.GetMethod("LayoutShell", Any)!;

        object CloneWithTheme(string themeName)
        {
            var cur = ctxType.GetProperty("Appearance", Any)!.GetValue(context)!;
            var enumVal = Enum.Parse(appThemeType, themeName);
            var cloneMethod = cur.GetType().GetMethod("<Clone>$", Any)!;
            var cloned = cloneMethod.Invoke(cur, null)!;
            appThemeProp.SetValue(cloned, enumVal);
            return cloned;
        }

        // DoEvents never returns while a control keeps repainting itself; name it and stop.
        var guard = new BusyGuard(); Application.AddMessageFilter(guard);
        async Task SettleAsync()
        {
            // Some motion runs only in the foreground. This takes focus, so it is opt-in.
            if (Environment.GetEnvironmentVariable("UIAUDIT_ACTIVATE") == "1") TakeForeground(window);
            guard.Restart();
            Application.DoEvents();
            await Task.Delay(120);
            var compTask = (Task)transitionCompProp.GetValue(transition)!;
            await compTask.WaitAsync(TimeSpan.FromSeconds(5));
            Application.DoEvents();
            guard.Stop();
        }

        var issues = new List<GeometryIssue>();
        var pages = new List<PageMetrics>();

        async Task CaptureAndAuditPageAsync(string tag, int w, int h, string themeLabel, Button? navBtn, Func<Task>? extraAction = null)
        {
            var tSw = Stopwatch.StartNew();
            if (navBtn is not null)
            {
                navBtn.PerformClick();
                await SettleAsync();
            }
            if (extraAction is not null)
            {
                await extraAction();
                await SettleAsync();
            }
            tSw.Stop();

            var fileName = $"{tag}_{w}x{h}_{themeLabel}.png";
            var fullPath = Path.Combine(shotsDir, fileName);
            using (var bmp = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppRgb))
            {
                window.DrawToBitmap(bmp, new Rectangle(Point.Empty, window.Size));
                bmp.Save(fullPath, ImageFormat.Png);
            }

            var pageIssues = ScanGeometry(tag, window);
            issues.AddRange(pageIssues);
            pages.Add(new PageMetrics(
                tag, w, h, themeLabel, Math.Round(tSw.Elapsed.TotalMilliseconds, 1),
                pageIssues.Count(i => i.Kind == "INFO_COUNT"),
                pageIssues.Count(i => i.Kind is "OVERFLOW_X" or "OVERFLOW_Y"),
                pageIssues.Count(i => i.Kind == "OVERLAP"),
                pageIssues.Count(i => i.Kind == "MISSING_ACCESSIBLE_NAME"),
                pageIssues.Count(i => i.Kind == "SMALL_CLICK_TARGET"),
                fileName
            ));
        }

        async Task ResizeToAsync(int w, int h)
        {
            window.WindowState = FormWindowState.Normal;
            window.FormBorderStyle = FormBorderStyle.None;
            window.MinimumSize = Size.Empty;
            window.MaximumSize = Size.Empty;
            window.SetBounds(0, 0, w, h);
            window.PerformLayout();
            layoutShell.Invoke(window, [false]);
            window.PerformLayout();
            Application.DoEvents();
            await Task.Delay(180);
            Application.DoEvents();
        }

        // Simulated client sizes at the monitor's real DPI. These are not Windows scaling tests.
        var resolutions = new (string Label, int W, int H, string[] Themes)[]
        {
            ("1440p", 2560, 1392, ["Dark", "Light"]),
            ("1080p", 1920, 1032, ["Dark", "Light"]),
            ("1080p_125", 1536, 816, ["Dark"]),
            ("768p", 1366, 720, ["Dark"]),
            ("720p", 1280, 672, ["Dark"]),
            ("snap_half_1440p", 1280, 1392, ["Dark"]),
            ("snap_half_1080p", 960, 1032, ["Dark"]),
            ("minimum", 1094, 939, ["Dark"])
        };

        var customPageType = trayAsm.GetType("InstantReplay.Tray.CustomisationPage", true)!;
        var showCustomSec = customPageType.GetMethod("ShowSectionAsync", Any)!;

        foreach (var (resLabel, w, h, themes) in resolutions)
        {
            await ResizeToAsync(w, h);
            foreach (var theme in themes)
            {
                setAppearance.Invoke(context, [CloneWithTheme(theme)]);
                await SettleAsync();

                await CaptureAndAuditPageAsync("home", w, h, theme, homeNav);
                await CaptureAndAuditPageAsync("clips", w, h, theme, clipsNav);

                await CaptureAndAuditPageAsync("settings", w, h, theme, settingsNav);
                for (var i = 0; i < 6; i++)
                {
                    var index = i;
                    await CaptureAndAuditPageAsync("customisation_" + index, w, h, theme, index == 0 ? customNav : null, async () => await (Task)showCustomSec.Invoke(customPageField.GetValue(window)!, [index])!);
                }
                await CaptureAndAuditPageAsync("help", w, h, theme, helpNav);
            }
        }

        setAppearance.Invoke(context, [CloneWithTheme("Dark")]);
        await ResizeToAsync(1920, 1032);
        clipsNav.PerformClick();
        await SettleAsync();
        var allClips = (System.Collections.IList)winType.GetField("_allClips", Any)!.GetValue(window)!;
        if (allClips.Count == 0) throw new InvalidDataException("The fixture clip was not listed.");
        winType.GetMethod("OpenClip", Any)!.Invoke(window, [allClips[0]!, null]);
        await SettleAsync();
        await Task.Delay(1500);
        foreach (var (w, h, theme) in new[] { (1920, 1032, "Dark"), (2560, 1392, "Dark"), (1366, 720, "Dark"), (1094, 939, "Dark"), (1920, 1032, "Light"), (2560, 1392, "Light") })
        {
            await ResizeToAsync(w, h); setAppearance.Invoke(context, [CloneWithTheme(theme)]); await SettleAsync();
            foreach (var name in new[] { "Crop", "Trim", "Zoom", "Speed", "Filters", "Highlights", "Audio", "Sounds", "Captions" })
            {
                var tab = Find(window, c => c is Button && c.Name == "EditorTool" + name) as Button
                    ?? throw new InvalidDataException("Editor tool not found: " + name);
                // Pressing the open tool would hide the pane.
                if (tab.AccessibilityObject.State.HasFlag(AccessibleStates.Selected) is false) tab.PerformClick();
                await Task.Delay(700);
                await CaptureAndAuditPageAsync("editor_" + name.ToLowerInvariant(), w, h, theme, null);
            }
        }

        var memMid = CaptureProcStats(proc, "post_full_audit");

        // Rapid Navigation Stress Test (30 back-and-forth clicks)
        var stressSw = Stopwatch.StartNew();
        Button[] navCycle = [homeNav, clipsNav, settingsNav, customNav, helpNav];
        for (var i = 0; i < 30; i++)
        {
            navCycle[i % navCycle.Length].PerformClick();
            Application.DoEvents();
            await Task.Delay(18);
        }
        await SettleAsync();
        stressSw.Stop();

        var memEnd = CaptureProcStats(proc, "post_nav_stress");

        var summary = new
        {
            DefaultMinimumSize = $"{defaultMinSize.Width}x{defaultMinSize.Height}",
            ColdLaunchMs = Math.Round(coldSw.Elapsed.TotalMilliseconds, 1),
            TotalAuditMs = Math.Round(swTotal.Elapsed.TotalMilliseconds, 1),
            RapidNav30Ms = Math.Round(stressSw.Elapsed.TotalMilliseconds, 1),
            MemoryCold = memStart,
            MemoryMid = memMid,
            MemoryEnd = memEnd,
            PagesAudited = pages,
            Issues = issues.Where(i => i.Kind != "INFO_COUNT").ToArray()
        };

        File.WriteAllText(Path.Combine(outDir, "qa-geometry-metrics.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));

        Console.WriteLine($"QA_AUDIT_DONE | Pages={pages.Count} | ColdMs={summary.ColdLaunchMs} | Nav30Ms={summary.RapidNav30Ms} | Overflows={pages.Sum(p => p.OverflowCount)} | Overlaps={pages.Sum(p => p.OverlapCount)} | MissingA11y={pages.Sum(p => p.MissingA11yCount)} | SmallTargets={pages.Sum(p => p.SmallTargetCount)}");
        Console.WriteLine($"Mem Cold={memStart.WorkingSetMb:F1}MB/{memStart.GdiObjects}GDI -> Mid={memMid.WorkingSetMb:F1}MB/{memMid.GdiObjects}GDI -> End={memEnd.WorkingSetMb:F1}MB/{memEnd.GdiObjects}GDI");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private static void TakeForeground(Form window)
    {
        var front = GetForegroundWindow(); if (front == window.Handle) return;
        var other = GetWindowThreadProcessId(front, out _); var own = GetCurrentThreadId();
        var attached = other != own && AttachThreadInput(own, other, true);
        try { SetForegroundWindow(window.Handle); } finally { if (attached) AttachThreadInput(own, other, false); }
    }

    private sealed class BusyGuard : IMessageFilter
    {
        private readonly Dictionary<(nint Window, int Message), int> Counts = [];
        private long _started = long.MaxValue;
        internal void Restart() { Counts.Clear(); _cost.Clear(); _lastAt = 0; _started = Environment.TickCount64; }
        internal void Stop() => _started = long.MaxValue;
        private readonly Dictionary<(nint Window, int Message), double> _cost = [];
        private (nint Window, int Message) _last; private long _lastAt;
        public bool PreFilterMessage(ref Message message)
        {
            // The time until the next message belongs to the one before it.
            var now = Stopwatch.GetTimestamp();
            if (_lastAt != 0) _cost[_last] = _cost.GetValueOrDefault(_last) + Stopwatch.GetElapsedTime(_lastAt, now).TotalMilliseconds;
            var key = (message.HWnd, message.Msg); _last = key; _lastAt = now; Counts[key] = Counts.GetValueOrDefault(key) + 1;
            if (_started == long.MaxValue || Environment.TickCount64 - _started < 10000) return false;
            foreach (var entry in _cost.OrderByDescending(entry => entry.Value).Take(14))
            {
                var path = new List<string>(); for (var control = Control.FromHandle(entry.Key.Window); control is not null; control = control.Parent) path.Add($"{control.GetType().Name}:{control.Name}:{control.Text}{control.Bounds}");
                Console.WriteLine($"NEVER_IDLE {entry.Value:F0} ms, {Counts.GetValueOrDefault(entry.Key)} x 0x{entry.Key.Message:X} {string.Join(" < ", path.Take(4))}");
            }
            Environment.Exit(3); return true;
        }
    }

    private static Control? Find(Control root, Func<Control, bool> match)
    {
        foreach (Control child in root.Controls)
        {
            if (match(child)) return child;
            if (Find(child, match) is { } found) return found;
        }
        return null;
    }

    private static dynamic CaptureProcStats(Process p, string stage)
    {
        p.Refresh();
        return new
        {
            Stage = stage,
            WorkingSetMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1),
            PrivateMb = Math.Round(p.PrivateMemorySize64 / (1024.0 * 1024.0), 1),
            GdiObjects = GetGuiResources(p.Handle, 0),
            UserObjects = GetGuiResources(p.Handle, 1)
        };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    private static List<GeometryIssue> ScanGeometry(string screen, Control root)
    {
        var results = new List<GeometryIssue>();
        var totalControls = 0;

        void Walk(Control parent)
        {
            var visibleChildren = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible) continue;
                totalControls++;
                if (c.Width <= 0 || c.Height <= 0) continue;
                if (c is ScrollableControl { AutoScroll: true } scroll && (GetWindowLong(c.Handle, -16) & 0x100000) != 0)
                    results.Add(new(screen, "STRAY_HSCROLL", c.Name, c.GetType().Name,
                        $"client={scroll.ClientSize} size={scroll.Size} display={scroll.DisplayRectangle} max={scroll.HorizontalScroll.Maximum} min={scroll.AutoScrollMinSize} children={string.Join(";", scroll.Controls.Cast<Control>().Select(x => x.GetType().Name + x.Bounds))}", c.Bounds.ToString()));

                // Overflow checks for non-scrolling / non-docked containers
                var isScrollableHost = parent is ScrollableControl sc && (sc.AutoScroll || sc.VerticalScroll.Visible || sc.HorizontalScroll.Visible);
                if (!isScrollableHost && parent.ClientSize.Width > 8 && parent.ClientSize.Height > 8)
                {
                    if (c.Right > parent.ClientSize.Width + 2)
                        results.Add(new(screen, "OVERFLOW_X", c.Name, c.GetType().Name, $"Right={c.Right} > ParentW={parent.ClientSize.Width}", c.Bounds.ToString()));
                    if (c.Bottom > parent.ClientSize.Height + 2)
                        results.Add(new(screen, "OVERFLOW_Y", c.Name, c.GetType().Name, $"Bottom={c.Bottom} > ParentH={parent.ClientSize.Height}", c.Bounds.ToString()));
                }

                // Accessibility & Click-target checks on interactive leaf controls
                var isInteractive = c is Button or CheckBox or ComboBox or NumericUpDown or TrackBar || c.GetType().Name is "ModernCheckBox" or "ModernSlider" or "SegmentedControl" or "RoundedButton";
                if (isInteractive && c.Enabled)
                {
                    if (string.IsNullOrWhiteSpace(c.AccessibleName) && string.IsNullOrWhiteSpace(c.Text))
                        results.Add(new(screen, "MISSING_ACCESSIBLE_NAME", c.Name, c.GetType().Name, "No AccessibleName or Text", c.Bounds.ToString()));
                    if (c.Width < 24 || c.Height < 20)
                        results.Add(new(screen, "SMALL_CLICK_TARGET", c.Name, c.GetType().Name, $"{c.Width}x{c.Height}", c.Bounds.ToString()));
                }

                // Sibling overlap check (exclude intentional overlays like UiTransition/Toast)
                var typeName = c.GetType().Name;
                if (typeName is not ("UiTransition" or "ScrollFrame" or "ControlFace"))
                {
                    foreach (var other in visibleChildren)
                    {
                        var inter = Rectangle.Intersect(c.Bounds, other.Bounds);
                        if (inter.Width > 3 && inter.Height > 3)
                            results.Add(new(screen, "OVERLAP", $"{c.Name}/{other.Name}", $"{typeName}/{other.GetType().Name}", $"Intersect={inter}", c.Bounds.ToString()));
                    }
                    visibleChildren.Add(c);
                }

                if (c.HasChildren) Walk(c);
            }
        }

        Walk(root);
        results.Add(new(screen, "INFO_COUNT", "root", "Form", totalControls.ToString(), ""));
        return results;
    }
}
