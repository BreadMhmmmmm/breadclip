using System.Security.Cryptography;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class RecordingSwitchChecks
{
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string saved)
    {
        var control = window.Controls.Find("RecordingSwitch", true).OfType<CheckBox>().Single();
        var display = context.ActiveDisplay ?? throw new InvalidDataException("No initial recording display.");
        var fps = context.FrameRate; var quality = context.Quality;
        var original = SHA256.HashData(File.ReadAllBytes(saved));
        if (!context.IsRecording || !control.Checked) throw new InvalidDataException("Recording switch does not reflect capture.");
        var stopping = context.SetRecordingAsync(false);
        if (!stopping.IsCompleted && await context.SetRecordingAsync(true)) throw new InvalidDataException("A second switch operation entered while stopping.");
        if (!await stopping || context.IsRecording || control.Checked || !control.Enabled || await context.SaveAsync(30) is not null)
            throw new InvalidDataException("Turning off did not stop capture and disable saving while retaining the app.");
        if (!await context.ApplySettingsAsync(display, fps, quality: RecordingQuality.Compact) || context.IsRecording || control.Checked)
            throw new InvalidDataException("Changing recording settings while off unexpectedly started capture.");
        if (!await context.ApplySettingsAsync(display, fps, quality: quality) || context.IsRecording)
            throw new InvalidDataException("Restoring settings while off started capture.");
        if (!await context.SetRecordingAsync(true) || !context.IsRecording || !control.Checked || context.ActiveDisplay?.Handle != display.Handle)
            throw new InvalidDataException("Recording did not restart on the selected display.");
        if (!SHA256.HashData(File.ReadAllBytes(saved)).AsSpan().SequenceEqual(original))
            throw new InvalidDataException("Recording switch changed a saved clip.");
        Console.WriteLine("PASS recording off/on, concurrent-operation guard, save refusal while off, off-state settings, selected-display restart, switch binding and saved-clip preservation");
    }
}
