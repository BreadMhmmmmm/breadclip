using System.Reflection;
using InstantReplay.Tray;

// The editor is prepared in short steps after the window opens. Using it, hiding the
// window or exiting part-way must all be safe. Isolated profile, no recording.
internal static class EditorPrewarmChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T? Field<T>(object owner, string name) where T : class => (T?)owner.GetType().GetField(name, Private)!.GetValue(owner);
    internal static void Run()
    {
        var finished = Session(async (context, window) =>
        {
            await Until(() => Ready(window), "the editor was never prepared");
            return await SizesAsync(window);
        });
        var interrupted = Session(async (context, window) =>
        {
            await Until(() => Preparing(window), "preparation never started");
            if (Field<PreviewEditor>(window, "_editor") is not null) throw new InvalidOperationException("a half-built editor is visible to the window");
            _ = window.Editor;
            if (!Ready(window)) throw new InvalidOperationException("using the editor did not finish it");
            return await SizesAsync(window);
        });
        if (!finished.SequenceEqual(interrupted))
            throw new InvalidOperationException("finishing early gives a different layout: " + string.Join("; ", finished.Except(interrupted).Take(5)) + " / " + string.Join("; ", interrupted.Except(finished).Take(5)));
        Console.WriteLine($"PASS using the editor part-way finishes it with the same layout ({finished.Length} controls)");
        Session(async (context, window) =>
        {
            await Until(() => Preparing(window), "preparation never started");
            window.Hide(); await Task.Delay(1500);
            if (Ready(window)) throw new InvalidOperationException("preparation continued while hidden");
            context.ShowWindow(); await Until(() => Ready(window), "preparation did not continue on reopening");
            return await SizesAsync(window);
        });
        Console.WriteLine("PASS hiding the window pauses preparation and reopening continues it");
        Session(async (context, window) => { await Until(() => Preparing(window), "preparation never started"); return []; });
        Console.WriteLine("PASS exiting part-way is clean");
    }
    private static bool Preparing(RecorderWindow window) => Field<object>(window, "_editorSteps") is not null;
    private static bool Ready(RecorderWindow window) => Field<PreviewEditor>(window, "_editor") is not null && !Preparing(window);
    private static async Task Until(Func<bool> condition, string problem)
    {
        for (var i = 0; i < 2000; i++) { if (condition()) return; await Task.Delay(5); }
        throw new InvalidOperationException(problem);
    }
    private static async Task<string[]> SizesAsync(RecorderWindow window)
    {
        // Compare what is seen: the page shown, with anything loaded later in place.
        var page = Field<Control>(window, "_editorPage")!;
        var shown = (Task)typeof(RecorderWindow).GetMethod("Navigate", Private, [typeof(Control), typeof(bool), typeof(bool), typeof(Rectangle?)])!.Invoke(window, [page, false, false, null])!;
        await shown; await Task.Delay(1500);
        if (!window.EditorVisible) throw new InvalidOperationException("the editor page did not open");
        var count = typeof(Control).GetProperty("LayoutSuspendCount", Private) ?? throw new InvalidOperationException("suspend count not readable");
        var result = new List<string>();
        void Visit(Control control, string path)
        {
            if (Convert.ToInt32(count.GetValue(control)) != 0) throw new InvalidOperationException($"layout still suspended: {path}");
            result.Add($"{path} {control.Bounds}");
            for (var i = 0; i < control.Controls.Count; i++) Visit(control.Controls[i], $"{path}/{i}:{control.Controls[i].GetType().Name}");
        }
        Visit(page, "page");
        return [.. result];
    }
    private static string[] Session(Func<TrayApplicationContext, RecorderWindow, Task<string[]>> body)
    {
        Exception? failure = null; string[] result = [];
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                using var fixture = new Fixture();
                RecorderPreferences.Save(Path.Combine(fixture.Root, "settings.json"), 60, false, shortcut: new InstantReplay.Poc.Platform.ReplayShortcut((uint)Keys.F12, 7));
                using var context = new TrayApplicationContext(fixture.Root, enableEdgeTab: false, startRecording: false);
                var ready = Field<TaskCompletionSource>(context, "_startupReady")!;
                using var start = new System.Windows.Forms.Timer { Interval = 1 };
                start.Tick += async (_, _) =>
                {
                    start.Stop();
                    try { await ready.Task; context.ShowWindow(); result = await body(context, Application.OpenForms.OfType<RecorderWindow>().Single()); }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                };
                Application.ThreadException += (_, e) => failure ??= e.Exception;
                start.Start(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) throw new InvalidOperationException(failure.Message, failure);
        return result;
    }
}
