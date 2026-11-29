using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class AudioDeviceChecks
{
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string preferencesPath)
    {
        var card = window.Controls.Find("DashboardAudioDevices", true).OfType<AudioDevicesCard>().Single();
        await card.RefreshDevicesAsync();
        var input = card.Controls.Find("MicrophoneDevice", true).OfType<ComboBox>().Single();
        var expected = context.MicrophoneStatus.StartsWith("Mic: ", StringComparison.Ordinal)
            ? context.MicrophoneStatus[5..] : throw new InvalidDataException("Device check requires the working microphone.");
        var device = input.Items.Cast<AudioInputDevice>().FirstOrDefault(choice => choice.Id is not null && choice.Name == expected)
            ?? throw new InvalidDataException("The active microphone is missing from the input picker.");
        input.SelectedItem = device;
        if (!card.Controls.Find("ApplyMicrophoneDevice", true).Single().Enabled)
            throw new InvalidDataException("Selecting another microphone did not enable Apply.");
        if (!await card.ApplySelectedAsync().WaitAsync(TimeSpan.FromSeconds(20)) || context.MicrophoneDeviceId != device.Id ||
            context.MicrophoneStatus != $"Mic: {device.Name}" || RecorderPreferences.LoadMicrophoneDevice(preferencesPath, new JsonLog(TextWriter.Null)) != device.Id)
            throw new InvalidDataException("The selected endpoint did not reach capture and persistent settings.");
        if (await context.ApplyMicrophoneDeviceAsync("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}") ||
            context.MicrophoneDeviceId != device.Id || context.MicrophoneStatus != $"Mic: {device.Name}")
            throw new InvalidDataException("An unavailable endpoint interrupted or replaced the current microphone.");
        Console.WriteLine("PASS enumerated active microphone, applied explicit endpoint through card, persisted selection, and rejected unavailable endpoint before stopping capture");
    }
}
