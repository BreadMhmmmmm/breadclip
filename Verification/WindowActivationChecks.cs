using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class WindowActivationChecks
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidDataException(message); }

    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window)
    {
        using var other = new Form { Text = "Bread Clip activation check", StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) };
        other.Show(); other.Activate(); await Task.Delay(80);
        context.ShowWindow(); await Task.Delay(100);
        Require(GetForegroundWindow() == window.Handle, "Alt+Tab return did not put Bread Clip at the foreground/MRU position.");

        window.WindowState = FormWindowState.Minimized; await Task.Delay(80);
        context.ShowWindow(); await Task.Delay(100);
        Require(window.WindowState != FormWindowState.Minimized && GetForegroundWindow() == window.Handle,
            "Opening Bread Clip from minimized state did not restore it to the foreground.");

        window.Hide(); other.Activate(); await Task.Delay(80);
        context.ShowWindow(); await Task.Delay(100);
        Require(window.Visible && GetForegroundWindow() == window.Handle,
            "Opening Bread Clip from hidden state did not restore it to the foreground.");

        window.WindowState = FormWindowState.Maximized; other.Activate(); await Task.Delay(80);
        context.ShowWindow(); await Task.Delay(100);
        Require(window.WindowState == FormWindowState.Maximized && GetForegroundWindow() == window.Handle,
            "Foreground activation lost the maximized window state.");
        Console.WriteLine("PASS foreground and Alt+Tab MRU return after another window, minimize/restore, hide/show, and maximized activation.");
    }
}
