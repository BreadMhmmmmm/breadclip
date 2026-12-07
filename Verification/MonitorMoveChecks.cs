using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Moves the real window between the connected monitors. Nothing here is simulated.
internal static class MonitorMoveChecks
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var failures = new List<string>();
        void Check(bool ok, string text) { Console.WriteLine((ok ? "PASS " : "FAIL ") + text); if (!ok) failures.Add(text); }
        void Shown(string name)
        {
            using var image = new Bitmap(window.Width, window.Height);
            using (var g = Graphics.FromImage(image)) { var dc = g.GetHdc(); try { Require(PrintWindow(window.Handle, dc, 2), "The window could not be captured."); } finally { g.ReleaseHdc(dc); } }
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        async Task Place(Rectangle to) { SetWindowPos(window.Handle, 0, to.X, to.Y, to.Width, to.Height, 0x14); await Task.Delay(700); }
        var screens = Screen.AllScreens.OrderByDescending(screen => screen.Primary).ToArray();
        Console.WriteLine($"{screens.Length} monitor(s): " + string.Join(", ", screens.Select(screen => screen.WorkingArea)));
        window.WindowState = FormWindowState.Normal; await Task.Delay(500);
        // Return to the first monitor at the end, when its full minimum applies again.
        foreach (var (screen, index) in screens.Append(screens[0]).Select((screen, index) => (screen, index)))
        {
            var work = screen.WorkingArea; var label = $"{index}-{work.Width}x{work.Height}";
            await Place(new(work.X + 20, work.Y + 20, Math.Min(1300, work.Width - 40), Math.Min(1000, work.Height - 40)));
            var expected = WindowDpiLayout.MinimumForArea(RecorderWindow.MinimumWindowSize, window.DeviceDpi, work.Size);
            // WinForms can store a value up to one frame smaller when the old size was too wide.
            Check(window.MinimumSize.Height == expected.Height && window.MinimumSize.Width <= expected.Width && window.MinimumSize.Width > expected.Width - 20, $"{label}: minimum {window.MinimumSize} fits {expected}");
            await Place(work with { Height = Math.Min(work.Height, 1000) });
            Check(window.Width <= work.Width, $"{label}: fills the width without leaving the screen ({window.Width} of {work.Width})"); Shown(label + "-normal");
            await Place(new(work.X, work.Y, work.Width / 2, work.Height));
            Check(window.Width == Math.Max(work.Width / 2, expected.Width), $"{label}: half of the screen gives {window.Width} wide"); Shown(label + "-half");
            var normal = window.Bounds;
            window.WindowState = FormWindowState.Maximized; await Task.Delay(800);
            Check(Screen.FromControl(window).DeviceName == screen.DeviceName && Math.Abs(window.ClientSize.Width - work.Width) <= 2, $"{label}: maximised client {window.ClientSize}"); Shown(label + "-maximised");
            var audio = All(window).OfType<AudioDevicesCard>().Single(card => card.HomeInline);
            Check(audio.Height <= audio.RequiredInlineHeight() * 1.3, $"{label}: Audio card is {audio.Height} tall, needs {audio.RequiredInlineHeight()}");
            window.WindowState = FormWindowState.Minimized; await Task.Delay(400); window.WindowState = FormWindowState.Maximized; await Task.Delay(600);
            Check(Math.Abs(window.ClientSize.Width - work.Width) <= 2, $"{label}: minimise and return keeps it maximised");
            window.WindowState = FormWindowState.Normal; await Task.Delay(700);
            Check(window.Bounds == normal, $"{label}: restores to {normal}, got {window.Bounds}");
        }
        Require(failures.Count == 0, $"{failures.Count} monitor checks failed.");
    }
}
