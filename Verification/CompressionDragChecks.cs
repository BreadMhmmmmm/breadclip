using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

internal static class CompressionDragChecks
{
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? kind, string title);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, System.Text.StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint kind);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Corners box);
    private struct Corners { public int Left, Top, Right, Bottom; }
    private static string Describe(nint window) { var root = GetAncestor(window, 2); var text = new System.Text.StringBuilder(200); GetWindowText(root, text, 200); GetWindowRect(root, out var box); return $"'{text}' style {GetWindowLong(root, -20):X} at {box.Left},{box.Top},{box.Right},{box.Bottom}"; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    internal static async Task RunAsync(RecorderWindow window, string evidence, bool recording = false)
    {
        var context = (TrayApplicationContext)typeof(RecorderWindow).GetField("_context", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        if (recording)
        {
            var initializing = typeof(TrayApplicationContext).GetField("_initializing", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ready = Stopwatch.StartNew();
            while ((bool)initializing.GetValue(context)! && ready.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(50);
            var displays = Displays.Enumerate();
            context.SetReplaySeconds(300);
            if (!await context.ApplySettingsAsync(displays[0], 60, captureMicrophone: true, quality: RecordingQuality.Balanced, selectedDisplays: displays)
                || !await context.SetRecordingAsync(true)) throw new InvalidDataException("Stress capture did not start.");
        }
        var source = window.Gallery.Clips.First();
        window.OpenClip(source);
        await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(45));
        for (var iteration = 0; iteration < 3; iteration++)
        {
            Exception? failure = null;
            var handled = false;
            var driver = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var poll = new System.Windows.Forms.Timer { Interval = 20 };
            poll.Tick += async (_, _) =>
            {
                var dialog = Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();
                if (dialog is null || handled) return;
                handled = true; poll.Stop();
                try
                {
                    dialog.TopMost = true;
                    dialog.Controls.Find("ShareQuality", true).OfType<CompressionChoices>().Single().SelectedIndex = 2;
                    await dialog.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(60));
                    if (dialog.Result is null) throw new InvalidDataException("Compression failed before drag.");
                    await DropAsync(dialog, Path.Combine(evidence, "drop-" + iteration), closeDuringDrag: iteration == 2);
                    dialog.Close();
                }
                catch (Exception error) { failure = error; await dialog.CancelAndWaitAsync(); }
                finally { driver.TrySetResult(); }
            };
            poll.Start();
            await window.CompressSelectedAsync().WaitAsync(TimeSpan.FromSeconds(100));
            await driver.Task.WaitAsync(TimeSpan.FromSeconds(20));
            poll.Stop();
            if (failure is not null) throw failure;
            if (!handled) throw new InvalidDataException("Compression review did not open.");
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            await Task.Delay(16000);
            if (window.IsDisposed || !window.Visible || window.Preview.Duration <= TimeSpan.Zero)
            {
                File.WriteAllText(Path.Combine(evidence, "recovery-state.json"), JsonSerializer.Serialize(new
                { window.IsDisposed, window.Visible, window.WindowState, duration = window.Preview.Duration, loaded = window.Preview.LoadedPath, recording = context.IsRecording, iteration }));
                throw new InvalidDataException("Editor was lost after compressed drag and close.");
            }
            File.AppendAllText(Path.Combine(evidence, "drag-close.txt"), $"{iteration}: compressed OLE transfer, close, GC and 16-second idle passed{Environment.NewLine}");
        }
        if (recording && !context.IsRecording) throw new InvalidDataException("Share/drag stopped the live recorder.");
    }

    internal static async Task DropGalleryClipAsync(ClipGallery gallery, SavedClip clip, string evidence)
    {
        Directory.CreateDirectory(evidence);
        var executable=Environment.ProcessPath ?? throw new InvalidOperationException("Missing test executable.");
        var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true};
        if(Path.GetFileNameWithoutExtension(executable).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("file-drop-target");
        start.ArgumentList.Add(Path.GetFullPath(evidence));
        using var receiver=Process.Start(start)!;
        try
        {
            var ready=Path.Combine(evidence,"drop-ready.json");
            var watch=Stopwatch.StartNew();
            while(!File.Exists(ready)&&watch.ElapsedMilliseconds<8000)await Task.Delay(25);
            var target=FindWindow(null,"Bread Clip — local drop test");
            var screen=Screen.AllScreens.FirstOrDefault(item=>item.DeviceName!=Screen.FromControl(gallery).DeviceName)??Screen.FromControl(gallery);
            var work=screen.WorkingArea;
            var box=new Rectangle(work.Right-345,work.Top+90,280,230);
            if(target==0||!SetWindowPos(target,new nint(-1),box.X,box.Y,box.Width,box.Height,0x10))
                throw new InvalidOperationException("Cannot position the gallery drop receiver.");
            var card=gallery.VisibleClipBounds(clip)??throw new InvalidOperationException("Test clip is not visible.");
            var origin=new Point(card.Left+card.Width/2,card.Top+Math.Min(65,card.Height/3));
            var destination=new Point(box.Left+box.Width/2,box.Top+box.Height/2);
            gallery.FindForm()?.Activate();
            await Task.Delay(180);
            if(Control.FromChildHandle(WindowFromPoint(origin))!=gallery)
                throw new InvalidOperationException("Gallery preview is not the pointer target.");
            var previewObserved=false;
            await Task.Run(async () =>
            {
                var previous=Cursor.Position;
                try
                {
                    Cursor.Position=origin;
                    mouse_event(2,0,0,0,0);
                    await Task.Delay(100);
                    for(var step=1;step<=32;step++)
                    {
                        Cursor.Position=new(origin.X+(destination.X-origin.X)*step/32,origin.Y+(destination.Y-origin.Y)*step/32);
                        await Task.Delay(18);
                        previewObserved|=FindWindow(null,"Bread Clip drag preview")!=0;
                    }
                    mouse_event(4,0,0,0,0);
                }
                finally { mouse_event(4,0,0,0,0);Cursor.Position=previous; }
            });
            var result=Path.Combine(evidence,"drop-result.json");
            watch.Restart();
            while(!File.Exists(result)&&watch.ElapsedMilliseconds<5000)await Task.Delay(25);
            if(!previewObserved)throw new InvalidDataException("The floating preview was not visible during the drag.");
            using var report=JsonDocument.Parse(File.ReadAllText(result));
            var root=report.RootElement;
            if(!root.GetProperty("copy").GetBoolean() ||
                !string.Equals(root.GetProperty("files")[0].GetProperty("path").GetString(),clip.Path,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Gallery did not transfer the original video as a copy.");
        }
        finally { if(!receiver.HasExited){receiver.Kill();await receiver.WaitForExitAsync();} }
    }

    private static async Task DropAsync(CompressionDialog dialog, string evidence, bool closeDuringDrag)
    {
        Directory.CreateDirectory(evidence);
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing test executable.");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("file-drop-target"); start.ArgumentList.Add(Path.GetFullPath(evidence));
        using var receiver = Process.Start(start)!;
        try
        {
            var ready = Path.Combine(evidence, "drop-ready.json");
            var watch = Stopwatch.StartNew();
            while (!File.Exists(ready) && watch.ElapsedMilliseconds < 8000) await Task.Delay(25);
            if (!File.Exists(ready)) throw new TimeoutException("Local drop receiver did not open.");
            var screen = Screen.AllScreens.FirstOrDefault(screen => !screen.Bounds.Contains(dialog.Location)) ?? Screen.FromControl(dialog);
            // With one screen the receiver stands beside the app, not under it.
            var targetBounds = new Rectangle(screen.Bounds.Contains(dialog.Location) ? screen.WorkingArea.Right - 360 : screen.WorkingArea.Left + 80, screen.WorkingArea.Top + 80, 280, 230);
            var targetHandle = FindWindow(null, "Bread Clip — local drop test");
            if (targetHandle == 0 || !SetWindowPos(targetHandle, new nint(-1), targetBounds.X, targetBounds.Y, targetBounds.Width, targetBounds.Height, 0x10))
                throw new InvalidOperationException("Cannot position the local drop receiver.");
            var destination = new Point(targetBounds.Left + targetBounds.Width / 2, targetBounds.Top + targetBounds.Height / 2);
            dialog.Activate(); await Task.Delay(200);
            // Activating the app can bring it above the receiver again.
            SetWindowPos(targetHandle, new nint(-1), targetBounds.X, targetBounds.Y, targetBounds.Width, targetBounds.Height, 0x10); await Task.Delay(50);
            var origin = dialog.Preview.PointToScreen(new Point(dialog.Preview.Width / 5, dialog.Preview.Height / 2));
            var hit = Control.FromChildHandle(WindowFromPoint(origin));
            File.AppendAllText(Path.Combine(evidence, "pointer.txt"), $"preview {dialog.Preview.RectangleToScreen(dialog.Preview.ClientRectangle)}, enabled {dialog.Preview.Enabled}, hit {hit?.Name} ({hit?.GetType().Name}), dialog enabled {dialog.Enabled}\n");
            dialog.Preview.MouseDown += (_, _) => File.AppendAllText(Path.Combine(evidence, "pointer.txt"), "source down\n");
            dialog.Preview.MouseMove += (_, _) => File.AppendAllText(Path.Combine(evidence, "pointer.txt"), "source move\n");
            var previous = Cursor.Position;
            var closeRequested = false;
            using var closer = new System.Windows.Forms.Timer { Interval = 5 };
            closer.Tick += (_, _) =>
            {
                if (!dialog.Preview.Dragging || closeRequested) return;
                closeRequested = true; closer.Stop(); dialog.Close();
                if (!dialog.Visible || dialog.IsDisposed) throw new InvalidDataException("Dialog closed before its active drag unwound.");
            };
            if (closeDuringDrag) closer.Start();
            await Task.Run(async () =>
            {
                try
                {
                    Cursor.Position = origin;
                    var actual = Cursor.Position;
                    GetWindowThreadProcessId(WindowFromPoint(actual), out var pid);
                    File.AppendAllText(Path.Combine(evidence, "pointer.txt"), $"origin {origin}, actual {actual}, target PID {pid}, source {Environment.ProcessId}\n");
                    mouse_event(2, 0, 0, 0, 0); await Task.Delay(100);
                    for (var step = 1; step <= 36; step++)
                    {
                        Cursor.Position = new(origin.X + (destination.X - origin.X) * step / 36, origin.Y + (destination.Y - origin.Y) * step / 36);
                        await Task.Delay(20);
                    }
                    File.AppendAllText(Path.Combine(evidence, "pointer.txt"), $"before release {Describe(WindowFromPoint(Cursor.Position))}; receiver {Describe(targetHandle)}; dragging {dialog.Preview.Dragging}\n");
                    mouse_event(4, 0, 0, 0, 0);
                    GetWindowThreadProcessId(WindowFromPoint(Cursor.Position), out pid);
                    File.AppendAllText(Path.Combine(evidence, "pointer.txt"), $"destination {destination}, actual {Cursor.Position}, target PID {pid}, receiver {receiver.Id}\n");
                    await Task.Delay(200);
                }
                finally { mouse_event(4, 0, 0, 0, 0); Cursor.Position = previous; }
            });
            closer.Stop();
            if (closeDuringDrag)
            {
                if (!closeRequested) throw new InvalidDataException("Close-during-drag case was not exercised.");
                await dialog.Preview.TransferCompletion.WaitAsync(TimeSpan.FromSeconds(5));
                return;
            }
            var result = Path.Combine(evidence, "drop-result.json"); watch.Restart();
            while (!File.Exists(result) && watch.ElapsedMilliseconds < 5000) await Task.Delay(25);
            if (!File.Exists(result)) throw new InvalidDataException("Compressed file was not received.");
        }
        finally { if (!receiver.HasExited) { receiver.Kill(); await receiver.WaitForExitAsync(); } }
    }
}
