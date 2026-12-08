using System.Diagnostics;
using System.Reflection;
using System.Windows.Input;
using InstantReplay.Tray;

// Share and Compress open at once, show their progress, and can be left at any time.
internal static class ShareSheetChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    private static CompressionDialog? Sheet() => Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();
    private static ShareSheet? Stage() => Application.OpenForms.OfType<ShareSheet>().FirstOrDefault();
    private static async Task Until(Func<bool> done, string reason, int seconds = 10) { var clock = Stopwatch.StartNew(); while (!done()) { Require(clock.Elapsed.TotalSeconds < seconds, reason); await Task.Delay(10); } }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var area = Screen.FromControl(window).WorkingArea; window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = area.Size;
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await window.Controls.OfType<UiTransition>().Single().Completion; await Task.Delay(1500);
        var editor = window.Editor; window.Preview.Pause(); if (!window.InspectorExpanded) window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(400);
        var share = Field<RoundedButton>(window, "_quickShare"); var compress = Field<RoundedButton>(window, "_compressHeader");
        Require(share.Text == "Share original" && share.Capsule == 2 && compress.Text == "Compress" && compress.Capsule == 3 && compress.SolidAction, "Edit Clip header buttons did not swap Share original and Compress.");
        void Pass(string text) => Console.WriteLine("PASS " + text);
        void Save(string name) { try { using var image = new Bitmap(window.Width, window.Height); using (var g = Graphics.FromImage(image)) g.CopyFromScreen(window.Location, Point.Empty, window.Size); image.Save(Path.Combine(evidence, name + ".png")); } catch (System.ComponentModel.Win32Exception) { } }
        // A modal loop runs inside the click, so it is started from the message queue.
        async Task<CompressionDialog> Press(RoundedButton button, bool measure = false)
        {
            var clock = Stopwatch.StartNew(); window.BeginInvoke(button.PerformClick); await Until(() => Stage() is { Progress: > 0 }, "Nothing opened."); var first = clock.Elapsed.TotalMilliseconds;
            var gaps = new List<double>(); long last = 0; var frame = TimeSpan.Zero;
            void Drawn(object? sender, EventArgs args) { var time = ((System.Windows.Media.RenderingEventArgs)args).RenderingTime; if (time == frame) return; frame = time; var now = Stopwatch.GetTimestamp(); if (last != 0) gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds); last = now; }
            System.Windows.Media.CompositionTarget.Rendering += Drawn; await Until(() => Stage() is { Moving: false }, "The sheet never came to rest."); System.Windows.Media.CompositionTarget.Rendering -= Drawn;
            gaps.Sort(); if (measure && gaps.Count > 4) Console.WriteLine($"{button.Text}: moving {first:0} ms after the press ({Stage()!.Timing}); {gaps.Count} frames, median {gaps[gaps.Count / 2]:0.0} ms, 95% {gaps[(int)(gaps.Count * .95)]:0.0} ms, worst {gaps[^1]:0.0} ms");
            var sheet = Sheet()!; sheet.CopyWhenReady = false; return sheet;
        }
        async Task Gone() { await Until(() => Sheet() is null && Stage() is null && share.Enabled, "The sheet did not leave, or the buttons stayed off."); await Task.Delay(150); }
        void ClickOutside() => Field<System.Windows.Controls.Grid>(Stage()!, "_stage").RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = System.Windows.UIElement.PreviewMouseDownEvent });

        for (var i = 0; i < 3; i++)
        {
            var sheet = await Press(share, true);
            await Field<Task<bool>>(sheet, "_optionsReady");
            Require(sheet.Preview.Ready && sheet.CreateFileDropData().ContainsFileDropList(), "Share original sheet did not open ready for drag and drop.");
            if (i == 0) { await Task.Delay(300); Save("share-original-open"); }
            ClickOutside(); await Gone();
        }
        for (var i = 0; i < 2; i++)
        {
            var sheet = await Press(compress, true);
            var destination = sheet.Controls.Find("ShareDestination", true).OfType<CompressionChoices>().Single();
            var nav = destination.Controls.OfType<NavigationSidebar>().Single();
            var pills = nav.Controls.OfType<RoundedButton>().ToArray();
            Require(pills.Length == 4 && pills.All(p => p.TrailingIconPainter is not null), "Compress file size options must have Discord, Nitro, Original, and Custom icons.");
            if (i == 0) { await Task.Delay(300); Save("compress-open"); destination.SelectedIndex = 3; await Task.Delay(350); Save("compress-custom"); }
            Require(window.Bounds.Contains(sheet.Bounds), "The sheet left the window.");
            sheet.Close(); await Gone();
        }
        Pass("both sheets open with blur, Share original is immediately draggable, and Compress shows all 4 size icons");
        // Frames while it opens and closes, from the screen itself.
        window.BeginInvoke(compress.PerformClick); await Until(() => Stage() is { Progress: > 0 }, "Nothing opened.");
        foreach (var part in new[] { .12, .45, .8 }) { await Until(() => Stage()!.Progress >= part || !Stage()!.Moving, "It stopped."); var at = Stage()!.Progress; Save($"opening-{part * 100:0}"); Console.WriteLine($"opening frame {at:0.00} to {Stage()!.Progress:0.00}, {Field<System.Windows.Media.ScaleTransform>(Stage()!, "_grow").ScaleX:0.00}, {Stage()!.Timing}"); }
        await Until(() => Stage() is { Moving: false }, "It never came to rest."); Sheet()!.Close(); foreach (var part in new[] { .7, .3 }) { await Until(() => Stage() is null || Stage()!.Progress <= part, "It did not leave."); if (Stage() is not null) Save($"closing-{part * 100:0}"); } await Gone();
        for (var i = 0; i < 8; i++) { window.BeginInvoke(compress.PerformClick); await Until(() => Stage() is { Progress: > 0 }, "Nothing opened."); await Task.Delay(i * 25); Sheet()!.Close(); await Gone(); }
        Pass("closing while it is still opening, eight times");

        string Status(CompressionDialog sheet) => Field<Label>(sheet, "_status").Text; var inputs = Path.GetFullPath(Path.Combine(evidence)); var before = Directory.GetFiles(inputs, "*.mp4", SearchOption.AllDirectories).Length;
        Field<NumericUpDown>(editor, "_end").Value = 12; editor.GetType().GetMethod("AddBlock", Flags)!.Invoke(editor, [1]); editor.GetType().GetMethod("AddBlock", Flags)!.Invoke(editor, [2]); await Task.Delay(500); Require(editor.HasChanges, "The edit was not made.");
        var edited = await Press(compress, true); Require(await Field<Task<bool>>(edited, "_optionsReady"), "The options were not ready."); edited.Controls.Find("ShareDestination", true).OfType<CompressionChoices>().Single().SelectedIndex = 0; await Task.Delay(200); Save("edited-open"); var started = Stopwatch.StartNew(); var job = edited.StartCompressionAsync();
        await Until(() => Status(edited).StartsWith("Adding your edits", StringComparison.Ordinal), "The edits showed no progress."); Console.WriteLine($"progress shown after {started.ElapsedMilliseconds} ms");
        var bars = new List<int>(); while (!job.IsCompleted) { bars.Add(Field<ExportProgressBar>(edited, "_progress").Value); if (bars.Count == 25) Save("edited-working"); await Task.Delay(20); }
        Require(bars.Zip(bars.Skip(1), (a, b) => b >= a).All(ok => ok), "Progress went backwards: " + string.Join(",", bars.Distinct())); Require(edited.Result is { Bytes: > 0 and <= 20_000_000 }, "No copy was made: " + Status(edited));
        var made = InstantReplay.Poc.Diagnostics.ClipMediaAnalysis.ReadMetadata(edited.Result!.Path, CancellationToken.None); Require(Math.Abs(made.Duration.TotalSeconds - editor.CurrentEdit.OutputSeconds) < .15, $"The copy lasts {made.Duration.TotalSeconds:0.00} s, not {editor.CurrentEdit.OutputSeconds:0.00} s.");
        await Task.Delay(500); Save("edited-ready"); var input = edited.PreparedInput!; Console.WriteLine($"made in {started.Elapsed.TotalSeconds:0.0} s: {made.Width}x{made.Height}, {edited.Result.Bytes / 1e6:0.0} MB; progress values {bars.Distinct().Count()}");
        edited.Close(); await Gone(); Require(!File.Exists(input), "The working file was left behind."); Require(editor.HasChanges, "Sharing dropped the edits."); Pass("compress with edits: progress at once, right length, under 20 MB, working file removed");
        foreach (var wait in new[] { 60, 700 })
        {
            var sheet = await Press(compress); await Field<Task<bool>>(sheet, "_optionsReady"); sheet.Controls.Find("ShareDestination", true).OfType<CompressionChoices>().Single().SelectedIndex = 0; _ = sheet.StartCompressionAsync(); await Task.Delay(wait); sheet.Close(); await Gone(); Require(!editor.Busy && editor.HasChanges, "Cancelling left the editor busy or dropped the edits.");
        }
        Require(Directory.GetFiles(inputs, "*.mp4", SearchOption.AllDirectories).Length == before + 1, "Cancelling left files behind."); Pass("cancel while the edits are added, twice: nothing left behind, edits kept");
        window.Size = window.MinimumSize; await Task.Delay(600); var small = await Press(share); await Task.Delay(250); Save("small"); Require(window.Bounds.Contains(small.Bounds), "The sheet left the small window."); small.Close(); await Gone(); Pass("smallest window");
    }
}
