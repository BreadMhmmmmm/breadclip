using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace InstantReplay.Poc.Audio;

internal sealed record AudioInputDevice(string? Id, string Name)
{
    public override string ToString() => Name;
}
internal sealed record AudioDevicesSnapshot(string Playback, IReadOnlyList<AudioInputDevice> Inputs);

internal static class AudioDevices
{
    internal static void ValidateId(string? id)
    {
        if (id is not null && (id.Length is 0 or > 512 || id.Any(char.IsControl)))
            throw new ArgumentException("Invalid microphone endpoint ID.", nameof(id));
    }

    // Return only strings; all native endpoint objects stay on this worker and
    // are released before the result reaches the UI thread.
    internal static AudioDevicesSnapshot Enumerate()
    {
        using var enumerator = new MMDeviceEnumerator();
        var playback = "No Windows playback device";
        var defaultMic = "No default microphone";
        try { using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); playback = device.FriendlyName; }
        catch (System.Runtime.InteropServices.COMException) { }
        try { using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); defaultMic = device.FriendlyName; }
        catch (System.Runtime.InteropServices.COMException) { }
        var inputs = new List<AudioInputDevice> { new(null, $"Default · {defaultMic}") };
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (device) inputs.Add(new(device.ID, device.FriendlyName));
        return new(playback, inputs);
    }

    internal static async Task MonitorMicrophoneAsync(string? id, Action<float> reportLevel, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var enumerator = new MMDeviceEnumerator();
        using var device = id is null ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
            : enumerator.GetDevice(id);
        using var capture = new WasapiCapture(device);
        var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.RecordingStopped += (_, args) => stopped.TrySetResult(args.Exception);
        capture.StartRecording();
        try
        {
            while (!stopped.Task.IsCompleted)
            {
                cancellation.ThrowIfCancellationRequested();
                reportLevel(device.AudioMeterInformation.MasterPeakValue);
                await Task.Delay(65, cancellation).ConfigureAwait(false);
            }
            throw new IOException("The microphone stopped responding.", await stopped.Task.ConfigureAwait(false));
        }
        finally
        {
            capture.StopRecording();
            await stopped.Task.ConfigureAwait(false);
        }
    }

    internal static void ValidateCaptureAvailable(string? id)
    {
        if (id is not null) { ValidateAvailable(id); return; }
        using var enumerator = new MMDeviceEnumerator();
        try
        {
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            if (device.State == DeviceState.Active) return;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        throw new IOException("The Windows default microphone is unavailable. Select another input or turn the microphone off.");
    }

    internal static void ValidateAvailable(string? id)
    {
        ValidateId(id);
        if (id is null) return;
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(id);
        if (device.DataFlow != DataFlow.Capture || device.State != DeviceState.Active)
            throw new IOException("The selected microphone is disconnected or unavailable. Refresh inputs and choose another microphone.");
    }
}
