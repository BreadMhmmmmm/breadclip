using InstantReplay.Poc;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;

var log = new JsonLog();
using var cancel = new CancellationTokenSource();
ConsoleShutdown? shutdown = null;

try
{
    var frameRate = FrameRateArgument.Parse(ref args);
    if (!GraphicsCaptureSession.IsSupported())
    {
        Console.Error.WriteLine("Windows Graphics Capture is unavailable on this system.");
        return 1;
    }

    var displays = Displays.Enumerate();
    if (displays.Count == 0)
    {
        Console.Error.WriteLine("No active displays were found.");
        return 1;
    }

    Console.WriteLine("Active displays:");
    for (var i = 0; i < displays.Count; i++)
        Console.WriteLine($"  {i + 1}: {displays[i].Name} ({displays[i].Width}x{displays[i].Height})");

    var rolling = args.Length > 0 && args[0].Equals("rolling", StringComparison.OrdinalIgnoreCase);
    var selectionArg = rolling ? 1 : 0;
    var number = 0;
    var hasDisplayArgument = args.Length > selectionArg && int.TryParse(args[selectionArg], out number);
    var pathArg = selectionArg + (hasDisplayArgument ? 1 : 0);
    int selected;
    if (hasDisplayArgument)
        selected = number - 1;
    else
    {
        Console.Write("Select display [1]: ");
        var input = Console.ReadLine();
        selected = string.IsNullOrWhiteSpace(input) ? 0 : int.TryParse(input, out number) ? number - 1 : -1;
    }

    if (selected < 0 || selected >= displays.Count)
    {
        Console.Error.WriteLine("Invalid display selection.");
        return 1;
    }

    var stats = new RecorderStats();
    shutdown = new ConsoleShutdown(cancel);
    var output = Path.GetFullPath(!rolling && args.Length > pathArg ? args[pathArg] : $"replay-test-{DateTime.Now:yyyyMMdd-HHmmss}.mp4");
    if (!rolling && File.Exists(output)) throw new IOException($"Output already exists: {output}");
    if (rolling)
    {
        var saveDirectory = Path.GetFullPath(args.Length > pathArg ? args[pathArg] : Environment.CurrentDirectory);
        await using var recorder = await RollingSession.StartAsync(displays[selected], saveDirectory, log, stats, frameRate);
        Console.WriteLine($"Rolling buffer started for {displays[selected].Name} at up to {frameRate} FPS. Saves: {saveDirectory}");
        Console.WriteLine(recorder.CapturesAudio
            ? "System audio: WASAPI loopback from the default playback device."
            : "System audio is unavailable; recording video only.");
        Console.WriteLine("Commands: save 30, save 60, save 120, save 180, save 240, save 300, quit");
        using var hotkeys = new GlobalHotkeys(log);
        var registeredHotkeys = hotkeys.RegisteredHotkeys;
        Console.WriteLine(registeredHotkeys.Count == 0
            ? "Global save hotkeys unavailable; use the console commands."
            : $"Global save hotkeys: {string.Join(", ", registeredHotkeys)}");
        var canceled = Task.Delay(Timeout.InfiniteTimeSpan, cancel.Token);
        Task<string?> consoleLine = Task.Run(Console.ReadLine);
        Task<HotkeyRequest?>? hotkeyRequest = hotkeys.ReadRequestAsync();

        async Task SaveReplayAsync(int seconds)
        {
            try
            {
                var saved = await recorder.SaveAsync(TimeSpan.FromSeconds(seconds));
                var result = saved.Result;
                var audioText = result.AudioSamples > 0
                    ? $" with AAC system audio (A/V span difference {Math.Abs((result.AudioDuration!.Value - result.VideoDuration).TotalMilliseconds):F1}ms" +
                      (result.SynthesizedAudioSilence is { } silence && silence > TimeSpan.FromMilliseconds(1)
                          ? $"; filled {silence.TotalSeconds:F2}s of silent gaps)"
                          : ")")
                    : " (video only)";
                Console.WriteLine($"Saved {result.Duration.TotalSeconds:F1}s from {result.Segments} segments{audioText}: {saved.Path}");
            }
            catch (Exception ex) { log.Error("save_failed", ex); Console.Error.WriteLine($"Save failed: {ex.Message}"); }
        }

        while (true)
        {
            var pending = new List<Task> { consoleLine, recorder.Failure, canceled };
            if (hotkeyRequest is not null) pending.Add(hotkeyRequest);
            var ready = await Task.WhenAny(pending);
            if (ready == canceled) break;
            if (ready == recorder.Failure) await recorder.Failure;

            if (hotkeyRequest is not null && ready == hotkeyRequest)
            {
                var request = await hotkeyRequest;
                hotkeyRequest = request is null ? null : hotkeys.ReadRequestAsync();
                if (request is { IsMarker: false } save) await SaveReplayAsync(save.Seconds);
                continue;
            }

            var command = (await consoleLine)?.Trim();
            if (command is null || command.Equals("quit", StringComparison.OrdinalIgnoreCase)) break;
            consoleLine = Task.Run(Console.ReadLine);
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Equals("save", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(parts[1], out var seconds) && seconds is 30 or 60 or 120 or 180 or 240 or 300)
            {
                await SaveReplayAsync(seconds);
            }
            else Console.WriteLine("Use save 30|60|120|180|240|300 or quit.");
        }
        await recorder.StopAsync();
        stats.Print(null, recorder.EncoderDescription);
        return 0;
    }

    using var device = new CaptureDevice();
    using ICaptureSource capture = new WgcDisplayCapture(device.Device, displays[selected], stats, log, frameRate);
    IVideoEncoder encoder = VideoEncoders.Create(device, stats, frameRate);
    var size = encoder.OutputSize(displays[selected].Width, displays[selected].Height);
    Console.WriteLine($"Recording {displays[selected].Name} at up to {frameRate} FPS, output {size.Width}x{size.Height}, for 30 seconds.");
    Console.WriteLine($"Output: {output}");
    Console.WriteLine("Press Ctrl+C to stop and finalize early.");

    capture.Start();
    var duration = Task.Delay(TimeSpan.FromSeconds(30), cancel.Token);
    var encode = encoder.EncodeAsync(capture, displays[selected], output);
    await Task.WhenAny(encode, duration);
    try { capture.Stop(); }
    finally { await encode; }

    stats.Print(output, encoder.Description);
    return 0;
}
catch (Exception ex)
{
    log.Error("recording_failed", ex);
    Console.Error.WriteLine($"Recording failed: {ex.Message}");
    return 1;
}
finally
{
    shutdown?.MarkComplete();
    shutdown?.Dispose();
}
