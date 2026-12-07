using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal static class Program
{
    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string title);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.SequenceEqual(new[] { "--check-system" }))
        { Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(SystemCompatibility.Probe())); return; }
        var startup = WindowsStartup.TryReadArguments(args,out var startupDirectory);
        if (args.Length != 0 && !startup) return;
        using var instance = new Mutex(true, @"Local\InstantReplay.Tray", out var firstInstance);
        if (!firstInstance)
        {
            if (startup) return;
            var window = MainWindowIdentity.Find();
            if(window==0)window=FindWindow(null, RecorderWindow.WindowTitle);
            if (window == 0) window = FindWindow(null, WelcomeDialog.WindowTitle);
            if (window == 0) window = FindWindow(null, ActivationWindow.Title);
            if (window == 0) window = FindWindow(null, "Instant Replay"); // Reopen the prior build during an update.
            if (window != 0)
            {
                GetWindowThreadProcessId(window, out var owner);
                AllowSetForegroundWindow(owner);
                PostMessage(window, RecorderWindow.ShowWindowMessage, 0, 0);
            }
            return;
        }
        TaskbarIdentity.InitializeProcess();
        ApplicationConfiguration.Initialize();
        var directory = startupDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstantReplay");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => RecordCrash(directory, e.ExceptionObject);
        try
        {
            if (CompatibilityReport.PlatformError is { } unsupported)
            { MessageBox.Show(unsupported, "Bread Clip compatibility", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Directory.CreateDirectory(directory); directory = WindowsStorage.ResolveDirectory(directory);
            var tour = false;
            if (FirstRunState.NeedsSetup(directory))
            {
                var firstLaunch = FirstRunState.Begin(directory);
                using var welcome = new WelcomeDialog(directory);
                if (firstLaunch && UiMotion.Enabled)
                {
                    using var splash = new LaunchSplash();
                    splash.ShowDialog();
                }
                if (welcome.ShowDialog() != DialogResult.OK) return;
                tour = welcome.WantsTour;
            }
            using var context = new TrayApplicationContext(appDirectory: directory, startRecording: FirstRunState.RecordOnLaunch(directory));
            using var activation = new ActivationWindow(() => context.ShowWindow());
            if (tour || !startup && FirstRunState.IsTourPending(directory)) context.ShowOnboardingTour();
            else if (!startup) context.ShowLaunchWindow();
            Application.Run(context);
        }
        catch (Exception error)
        {
            RecordCrash(directory, error);
            MessageBox.Show($"Bread Clip encountered an error: {error.Message}", "Bread Clip",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    private static void RecordCrash(string directory, object error)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "crash.log"), $"{DateTimeOffset.UtcNow:O}{Environment.NewLine}{error}{Environment.NewLine}");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
    }
}
