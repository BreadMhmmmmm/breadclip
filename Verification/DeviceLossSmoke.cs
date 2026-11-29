using System.Reflection;
using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;

internal static class DeviceLossSmoke
{
    public static async Task<int> RunAsync(string directory, bool interactive = false)
    {
        if (interactive)
        {
            if (Console.IsInputRedirected) throw new InvalidOperationException("Interactive device-loss testing requires a visible terminal with keyboard input.");
            Console.WriteLine("Save work and close games first. The graphics recovery shortcut can briefly blank displays and affect GPU applications.");
            Console.WriteLine("Press Enter to start the observer, or type cancel and press Enter to stop.");
            if (Console.ReadLine() is not "")
            {
                Console.WriteLine("Cancelled before capture started.");
                return 2;
            }
        }
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var events = new StreamWriter(Path.Combine(directory, "recorder.jsonl")) { AutoFlush = true };
        var log = new JsonLog(events);
        try { return await ObserveAsync(directory, log, interactive); }
        catch (Exception error)
        {
            Write(directory, "result.json", new { state = "Failed", error = error.ToString() });
            throw;
        }
    }

    private static async Task<int> ObserveAsync(string directory, JsonLog log, bool interactive)
    {
        var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
            ?? throw new InvalidOperationException("No primary display is available.");
        var baseline = Path.Combine(directory, "before-device-loss.mp4");
        var finish = Path.Combine(directory, "finish.signal");
        Exception? recordingFailure = null;
        var removalSignalled = false;
        var reason = 0;
        DateTimeOffset? consoleConfirmedUtc = null;
        string bufferDirectory;
        using (var device = new CaptureDevice())
        using (var native = device.NativeDevice.QueryInterface<ID3D11Device4>())
        using (var removed = new EventWaitHandle(false, EventResetMode.ManualReset))
        {
            var cookie = native.RegisterDeviceRemovedEvent(removed.SafeWaitHandle.DangerousGetHandle());
            try
            {
                using var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), log);
                var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats());
                bufferDirectory = recorder.BufferDirectory;
                try
                {
                    // Keep a headset/display audio change from masking the video-device result.
                    var audio = typeof(RollingRecorder).GetField("_audio", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    if (audio.GetValue(recorder) is WasapiPcmBuffer loopback) await loopback.DisposeAsync();
                    audio.SetValue(recorder, null);
                    if (native.DeviceRemovedReason.Code != 0) throw new IOException("The new test device is already unavailable.");
                    recorder.Start();
                    await Task.Delay(TimeSpan.FromSeconds(4));
                    await recorder.SaveAsync(TimeSpan.FromSeconds(30), baseline).WaitAsync(TimeSpan.FromSeconds(20));
                    var readyUtc = DateTimeOffset.UtcNow;
                    Write(directory, "ready.json", new
                    {
                        state = "Recording", startedUtc = readyUtc, endsUtc = readyUtc.AddMinutes(10), display.Name, display.Width, display.Height,
                        audio = false, timeoutSeconds = 600, nativeRemovalObserver = true, finishSignal = finish, interactive
                    });
                    Console.WriteLine("READY device-loss observer. Recording video only for up to ten minutes; no GPU reset is performed by this diagnostic.");
                    Task<string?>? consoleInput = null;
                    if (interactive)
                    {
                        Console.WriteLine($"Observation ends at {readyUtc.AddMinutes(10).ToLocalTime():HH:mm:ss}.");
                        Console.WriteLine("Now press Win+Ctrl+Shift+B once. When the desktop returns, return here and press Enter immediately.");
                        Console.WriteLine("Type cancel and press Enter to stop without confirming an action. Do not wait for a chat reply.");
                        consoleInput = Task.Run(Console.ReadLine);
                    }
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    TimeSpan? lossAt = null;
                    TimeSpan? failureAt = null;
                    var lastReason = 0;
                    while (clock.Elapsed < TimeSpan.FromMinutes(10))
                    {
                        if (consoleInput?.IsCompleted == true)
                        {
                            var confirmed = await consoleInput == "";
                            if (confirmed) consoleConfirmedUtc = DateTimeOffset.UtcNow;
                            log.Info("device_loss_console_input", new { confirmed, consoleConfirmedUtc });
                            File.WriteAllText(finish, confirmed ? "Console confirmation received while observation was active." : "Console cancelled or input closed.");
                            consoleInput = null;
                        }
                        removalSignalled |= removed.WaitOne(0);
                        reason = native.DeviceRemovedReason.Code;
                        if (reason != lastReason)
                        {
                            log.Info("native_device_removal_reason", new { hresult = $"0x{reason:X8}", removalSignalled });
                            lastReason = reason;
                        }
                        if (IsDeviceLoss(reason)) lossAt ??= clock.Elapsed;
                        if (recorder.Failure.IsCompleted)
                        {
                            failureAt ??= clock.Elapsed;
                            if (recordingFailure is null)
                            {
                                try { await recorder.Failure; }
                                catch (Exception error) { recordingFailure = error; }
                            }
                            // Give the native observer time to report a concurrently arriving removal.
                            if (lossAt.HasValue || clock.Elapsed - failureAt.Value >= TimeSpan.FromSeconds(2)) break;
                        }
                        if (lossAt.HasValue && clock.Elapsed - lossAt.Value >= TimeSpan.FromSeconds(10)) break;
                        if (File.Exists(finish) && !lossAt.HasValue) break;
                        await Task.Delay(200);
                    }
                    log.Info("device_loss_observation", new
                    {
                        reason = $"0x{reason:X8}", removalSignalled,
                        recorderFailed = recordingFailure is not null, finishRequested = File.Exists(finish),
                        observedSeconds = clock.Elapsed.TotalSeconds, interactive, consoleConfirmedUtc
                    });
                }
                finally
                {
                    try { await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(25)); }
                    catch (Exception error) when (recordingFailure is not null && Contains(error, recordingFailure)) { }
                }
            }
            finally { native.UnregisterDeviceRemoved(cookie); }
        }
        if (Directory.Exists(bufferDirectory)) throw new IOException("Device-loss test retained its rolling buffer.");
        Mp4Inspector.Inspect(baseline, expectAudio: false);
        var state = Classify(reason, recordingFailure is not null);
        if (state == "DeviceLossHandled")
        {
            // A fresh session refreshes both the display enumeration and the D3D device.
            var current = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
                ?? throw new InvalidOperationException("No display returned after device loss.");
            var session = await RollingSession.StartAsync(current, directory, log);
            SavedReplay saved;
            var expectAudio = session.CapturesAudio;
            var restartBuffer = ((RollingRecorder)ExportFailureSmoke.Field(session, "_recorder")).BufferDirectory;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(4));
                saved = await session.SaveAsync(TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(20));
            }
            finally { await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(25)); }
            if (Directory.Exists(restartBuffer)) throw new IOException("Fresh-session restart retained its buffer.");
            Mp4Inspector.Inspect(saved.Path, expectAudio);
        }
        if (log.WriteFailure is not null) throw new IOException("Device-loss diagnostics could not be written.", log.WriteFailure);
        Write(directory, "result.json", new
        {
            state, nativeReason = $"0x{reason:X8}", removalSignalled, recordingFailure = recordingFailure?.ToString(),
            resourcesDisposed = true, bufferRemoved = true, baselineDecoded = true,
            freshSessionVerified = state == "DeviceLossHandled",
            interactive, consoleConfirmedUtc,
            limits = "Screen flashes, a recovery shortcut, or an event alone do not prove native D3D device loss. Automatic restart is not implemented."
        });
        Console.WriteLine(state == "DeviceLossHandled"
            ? "PASS native D3D device loss reported, recording stopped, cleanup and fresh-session save/decode passed."
            : state == "DeviceLossNotReported"
                ? "FAIL native D3D device loss was observed but recording did not report failure within ten seconds."
                : "INCONCLUSIVE native device-loss test: GetDeviceRemovedReason did not report removal; recording stopped and resources were released.");
        return state == "DeviceLossHandled" ? 0 : state == "DeviceLossNotReported" ? 1 : 2;
    }

    private static bool Contains(Exception error, Exception expected) => ReferenceEquals(error, expected) ||
        (error is AggregateException aggregate ? aggregate.InnerExceptions.Any(inner => Contains(inner, expected)) :
            error.InnerException is not null && Contains(error.InnerException, expected));

    private static bool IsDeviceLoss(int code) => code is unchecked((int)0x887A0005) or unchecked((int)0x887A0006)
        or unchecked((int)0x887A0007) or unchecked((int)0x887A0020);

    internal static string Classify(int reason, bool recorderFailed) => IsDeviceLoss(reason)
        ? recorderFailed ? "DeviceLossHandled" : "DeviceLossNotReported"
        : "NoNativeDeviceLossObserved";

    public static void ClassificationChecks()
    {
        foreach (var code in new uint[] { 0x887A0005, 0x887A0006, 0x887A0007, 0x887A0020 })
            if (Classify(unchecked((int)code), true) != "DeviceLossHandled" ||
                Classify(unchecked((int)code), false) != "DeviceLossNotReported")
                throw new InvalidOperationException("Native device loss classification ignored recorder failure.");
        foreach (var code in new uint[] { 0, 1, 0x80004005, 0x88890004 })
            if (Classify(unchecked((int)code), true) != "NoNativeDeviceLossObserved" ||
                Classify(unchecked((int)code), false) != "NoNativeDeviceLossObserved")
                throw new InvalidOperationException("A healthy device or unrelated error falsely certified GPU reset.");
    }

    private static void Write(string directory, string name, object value) => File.WriteAllText(Path.Combine(directory, name),
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
}
