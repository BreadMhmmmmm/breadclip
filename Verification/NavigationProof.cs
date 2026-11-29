using System.Reflection;
using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

// Record the actual displayed app, including native/compositor handoffs.
// This is separate from render-callback pacing; neither claims game FPS impact.
internal static class NavigationProof
{
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var root = (Control)typeof(RecorderWindow).GetField("_root", flags)!.GetValue(window)!;
        var transition = window.Controls.OfType<UiTransition>().Single();
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        Button Nav(string name) => sidebar.Controls.OfType<Button>().Single(button => button.Text == name);
        var source = window.Gallery.Clips.First();
        var wasTopmost = window.TopMost;
        var startup=System.Diagnostics.Stopwatch.StartNew();
        while ((bool)typeof(TrayApplicationContext).GetField("_initializing",flags)!.GetValue(context)! || (bool)typeof(TrayApplicationContext).GetField("_busy",flags)!.GetValue(context)!)
        { if(startup.Elapsed>TimeSpan.FromSeconds(20))throw new TimeoutException("Recorder startup did not settle for the display proof.");await Task.Delay(20); }
        try
        {
            var screen=Screen.AllScreens.OrderByDescending(s=>s.WorkingArea.Width).First();
            var work=screen.WorkingArea;window.WindowState=FormWindowState.Normal;
            window.Bounds=new Rectangle(work.Left+12,work.Top+12,Math.Min(1560,work.Width-24),Math.Min(950,work.Height-24));
            window.TopMost = true; window.Activate();
            Nav("Home").PerformClick(); await transition.Completion;
            await context.ApplySettingsAsync(Displays.Enumerate().Single(display => display.Name==screen.DeviceName), 120, false,
                new AudioMixSettings(0, 0, 0), RecordingQuality.Balanced);
            var session = (RollingSession)typeof(TrayApplicationContext).GetField("_session", flags)!.GetValue(context)!;
            var capture = (ICaptureSource)typeof(RollingSession).GetField("_capture", flags)!.GetValue(session)!;
            var bounds = window.RectangleToScreen(window.ClientRectangle);
            var display = screen.Bounds;
            var framing = new VideoCrop((bounds.Left - display.Left) / (double)display.Width, (bounds.Top - display.Top) / (double)display.Height,
                (bounds.Right - display.Left) / (double)display.Width, (bounds.Bottom - display.Top) / (double)display.Height);
            var events = new List<object>();
            var proofStart = capture.CurrentTimestamp;
            await Task.Delay(1000);
            foreach (var route in new[] { "Clips", "Settings", "Home", "Open clip", "Back", "Clips", "Home" })
            {
                events.Add(new { route, seconds = capture.CurrentTimestamp.TotalSeconds });
                if (route == "Open clip")
                {
                    var cards=window.DashboardVisible ? window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single() : window.Gallery;
                    cards.SelectPath(source.Path,open:true); await window.PreviewLoad;
                }
                else if (route == "Back") { window.Controls.Find("BackToLibrary", true).OfType<Button>().Single().PerformClick(); await transition.Completion; }
                else { Nav(route).PerformClick(); await transition.Completion; }
                await Task.Delay(400);
            }
            var end = capture.CurrentTimestamp;
            var saved = await session.SaveAsync(TimeSpan.FromSeconds(30));
            var savedMetadata = await Task.Run(() => ClipMediaAnalysis.Waveforms(saved.Path, CancellationToken.None).Metadata);
            if (end > savedMetadata.Duration) end = savedMetadata.Duration;
            using var logFile = File.CreateText(Path.Combine(evidence, "proof-export.jsonl"));
            var proof = Path.Combine(evidence, "navigation-proof.mp4");
            await Mp4Transcoder.EditAsync(saved.Path, proof, new VideoEdit(proofStart, end, framing, 0), new JsonLog(logFile), null, CancellationToken.None);
            var metadata = await Task.Run(() => ClipMediaAnalysis.Waveforms(proof, CancellationToken.None).Metadata);
            using (var runtime = new MediaFoundationRuntime())
            {
                var bytes = EditorSmoke.Frame(proof, TimeSpan.TicksPerSecond / 2, metadata.Width, metadata.Height);
                using var bitmap = new Bitmap(metadata.Width, metadata.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                var locked = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat);
                try { for (var y = 0; y < bitmap.Height; y++) System.Runtime.InteropServices.Marshal.Copy(bytes, y * bitmap.Width * 4, locked.Scan0 + y * locked.Stride, bitmap.Width * 4); }
                finally { bitmap.UnlockBits(locked); }
                bitmap.Save(Path.Combine(evidence, "proof-first-frame.png"));
            }
            File.WriteAllText(Path.Combine(evidence, "proof-events.json"), JsonSerializer.Serialize(new { proofStart = proofStart.TotalSeconds,
                end = end.TotalSeconds, metadata, framing, events }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Actual display recording: {proof}; {metadata.Width}x{metadata.Height}, {metadata.FrameRate:F1} FPS, {metadata.Duration.TotalSeconds:F2}s. App content only; audio muted.");
        }
        finally { window.TopMost = wasTopmost; }
    }
}
