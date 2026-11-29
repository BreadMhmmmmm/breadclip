using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using NAudio.CoreAudioApi;
using NAudio.Wave;

internal static class AvMarkerSmoke
{
    internal const int MarkerCount = 6;
    internal sealed record Marker(double PaintBeforeSeconds, double PaintAfterSeconds, double PlayBeforeSeconds);

    public static Task RunAsync(string directory, int frameRate)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory))
            throw new IOException("Use a new evidence directory for the marker check.");
        Directory.CreateDirectory(directory);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
                    ?? throw new InvalidOperationException("No primary display is available.");
                var screen = Screen.AllScreens.FirstOrDefault(item =>
                    item.DeviceName.Equals(display.Name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("The captured display could not be matched to a test-window screen.");
                using var cancel = new CancellationTokenSource();
                using var form = new Form
                {
                    Text = "InstantReplay timing check — close to cancel",
                    ClientSize = new Size(640, 360), BackColor = Color.Black,
                    StartPosition = FormStartPosition.Manual, Location = screen.Bounds.Location, TopMost = true,
                    FormBorderStyle = FormBorderStyle.FixedToolWindow
                };
                using var marker = new Panel { Bounds = new Rectangle(240, 100, 160, 160), BackColor = Color.Black };
                form.Controls.Add(marker);
                form.Load += (_, _) => form.Location = new Point(
                    screen.WorkingArea.Left + (screen.WorkingArea.Width - form.Width) / 2,
                    screen.WorkingArea.Top + (screen.WorkingArea.Height - form.Height) / 2);
                form.Controls.Add(new Label
                {
                    Text = "Six quiet beeps and green markers. Keep this window visible.\nClose to cancel.",
                    ForeColor = Color.LightGray, AutoSize = true, Location = new Point(20, 20)
                });
                var allowClose = false;
                Exception? failure = null;
                form.FormClosing += (_, args) =>
                {
                    if (allowClose) return;
                    args.Cancel = true;
                    cancel.Cancel();
                };
                form.Shown += async (_, _) =>
                {
                    try { await RecordAsync(directory, frameRate, display, marker, cancel.Token); }
                    catch (Exception error) { failure = error; }
                    finally { allowClose = true; form.Close(); }
                };
                Application.Run(form);
                if (failure is not null) throw failure;
                Console.WriteLine("Recording stopped; temporary rolling buffer removed.");
                // Decode after the marker window and recording resources have closed.
                AvMarkerInspector.Inspect(directory);
                finished.TrySetResult();
            }
            catch (Exception error) { finished.TrySetException(error); }
        }) { IsBackground = true, Name = "A/V marker check" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return finished.Task;
    }

    private static async Task RecordAsync(string directory, int frameRate, Display display, Panel marker, CancellationToken cancel)
    {
        using var endpoints = new MMDeviceEnumerator();
        using var endpoint = endpoints.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Console.WriteLine($"Playback endpoint: {endpoint.FriendlyName}; recording cap: {frameRate} FPS");
        if (endpoint.AudioEndpointVolume.Mute || endpoint.AudioEndpointVolume.MasterVolumeLevelScalar == 0)
            throw new InvalidOperationException("The playback endpoint is muted or at zero volume; volume settings were not changed.");
        if (!Screen.FromControl(marker).DeviceName.Equals(display.Name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The marker window is not on the captured display.");
        using var writer = new StreamWriter(Path.Combine(directory, "recorder.jsonl"));
        var log = new JsonLog(writer);
        var stats = new RecorderStats();
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, stats, log, frameRate);
        var recorder = new RollingRecorder(device, capture, display, log, stats, frameRate);
        var bufferDirectory = recorder.BufferDirectory;
        var events = new List<Marker>();
        var startedUtc = DateTimeOffset.UtcNow;
        try
        {
            if (!recorder.CapturesAudio) throw new InvalidOperationException("WASAPI loopback is required.");
            recorder.Start();
            for (var index = 0; index < MarkerCount; index++)
            {
                using var source = new RawSourceWaveStream(new MemoryStream(AudioLoopbackSmoke.CreateTone(350)),
                    new WaveFormat(48000, 16, 2));
                using var playback = new WasapiOut(endpoint, AudioClientShareMode.Shared, true, 50);
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                playback.PlaybackStopped += (_, args) =>
                {
                    if (args.Exception is { } error) stopped.TrySetException(error);
                    else stopped.TrySetResult();
                };
                playback.Init(source);
                var delay = TimeSpan.FromSeconds(2 + index * 2) - capture.Clock.Now;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, cancel);
                cancel.ThrowIfCancellationRequested();
                if (recorder.Failure.IsCompleted) await recorder.Failure;
                var paintBefore = capture.Clock.Now.TotalSeconds;
                marker.BackColor = Color.FromArgb(16, 160, 48);
                marker.Update();
                var paintAfter = capture.Clock.Now.TotalSeconds;
                var playBefore = capture.Clock.Now.TotalSeconds;
                playback.Play();
                events.Add(new Marker(paintBefore, paintAfter, playBefore));
                await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3), cancel);
                marker.BackColor = Color.Black;
                marker.Update();
            }
            await Task.Delay(TimeSpan.FromSeconds(1), cancel);
            await recorder.SaveAsync(TimeSpan.FromSeconds(30), Path.Combine(directory, "replay.mp4"))
                .WaitAsync(TimeSpan.FromSeconds(15));
            await recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(15));
            var sources = Directory.CreateDirectory(Path.Combine(directory, "sources")).FullName;
            foreach (var path in Directory.EnumerateFiles(bufferDirectory, "*.mp4"))
                File.Copy(path, Path.Combine(sources, Path.GetFileName(path)));
            File.WriteAllText(Path.Combine(directory, "markers.json"), JsonSerializer.Serialize(events));
            File.WriteAllText(Path.Combine(directory, "run.json"), JsonSerializer.Serialize(new
            {
                startedUtc, frameRate, display = display.Name,
                endpoint = endpoint.FriendlyName, bufferDirectory,
                markerScreen = Screen.FromControl(marker).DeviceName,
                markerBounds = marker.RectangleToScreen(marker.ClientRectangle),
                limits = "Paint submission and playback requests are measured, not physical display or acoustic output. Other audio or an obscured marker invalidates detection."
            }));
            stats.Print(null, recorder.EncoderDescription);
        }
        finally
        {
            await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            if (Directory.Exists(bufferDirectory)) throw new IOException("Marker check left its rolling buffer behind.");
        }
        if (log.WriteFailure is { } logError) throw new IOException("Marker diagnostics could not be written.", logError);
    }
}
