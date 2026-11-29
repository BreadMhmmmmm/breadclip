using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace InstantReplay.Poc.Audio;

// Inventory is a read-only snapshot. Live session identifiers must not be used as saved routing rules.
internal sealed record StudioAudioEndpoint(string Id, string Name, DataFlow Flow, DeviceState State,
    IReadOnlyList<Role> DefaultRoles, StudioSharedFormat? SharedFormat, int? FormatError, int? SessionError);

internal sealed record StudioSharedFormat(int SampleRate, int Channels, int BitsPerSample);
internal sealed record StudioAudioSession(string EndpointId, string InstanceId, uint ProcessId,
    string Name, AudioSessionState State, float Volume, bool Muted);

internal sealed record StudioAudioSnapshot(IReadOnlyList<StudioAudioEndpoint> Endpoints,
    IReadOnlyList<StudioAudioSession> Sessions);

internal static class AudioStudioDiscovery
{
    internal static Task<StudioAudioSnapshot> ReadAsync(CancellationToken cancellation = default) =>
        Task.Run(() => Read(cancellation), cancellation);

    private static StudioAudioSnapshot Read(CancellationToken cancellation)
    {
        using var enumerator = new MMDeviceEnumerator();
        var endpoints = new List<StudioAudioEndpoint>();
        var sessions = new List<StudioAudioSession>();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        {
            var defaults = new Dictionary<Role, string>();
            foreach (var role in Enum.GetValues<Role>())
            {
                try
                {
                    using var device = enumerator.GetDefaultAudioEndpoint(flow, role);
                    defaults.Add(role, device.ID);
                }
                catch (COMException error) when (error.HResult == unchecked((int)0x80070490))
                {
                    // This flow/role has no default endpoint.
                }
            }

            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.All))
            {
                using (device)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var id = device.ID;
                    var state = device.State;
                    StudioSharedFormat? sharedFormat = null;
                    int? formatError = null, sessionError = null;
                    if (state == DeviceState.Active)
                    {
                        try
                        {
                            using var client = device.AudioClient;
                            var format = client.MixFormat;
                            sharedFormat = new(format.SampleRate, format.Channels, format.BitsPerSample);
                        }
                        catch (COMException error) { formatError = error.HResult; }
                        try { ReadSessions(device, id, sessions, cancellation); }
                        catch (COMException error) { sessionError = error.HResult; }
                    }

                    endpoints.Add(new(id, device.FriendlyName, flow, state,
                        defaults.Where(pair => StringComparer.OrdinalIgnoreCase.Equals(pair.Value, id))
                            .Select(pair => pair.Key).ToArray(),
                        sharedFormat, formatError, sessionError));
                }
            }
        }

        cancellation.ThrowIfCancellationRequested();
        return new(endpoints.ToArray(), sessions.ToArray());
    }

    private static void ReadSessions(MMDevice device, string endpointId, List<StudioAudioSession> result,
        CancellationToken cancellation)
    {
        var sessions = device.AudioSessionManager.Sessions;
        var count = sessions.Count;
        for (var index = 0; index < count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            using var session = sessions[index];
            var state = session.State;
            if (state == AudioSessionState.AudioSessionStateExpired) continue;
            var processId = session.GetProcessID;
            var name = session.IsSystemSoundsSession ? "System sounds" : session.DisplayName;
            var volume = session.SimpleAudioVolume;
            result.Add(new(endpointId, session.GetSessionInstanceIdentifier, processId,
                string.IsNullOrWhiteSpace(name) ? ProcessName(processId) : name,
                state, volume.Volume, volume.Mute));
        }
    }

    private static string ProcessName(uint processId)
    {
        if (processId > 0 && processId <= int.MaxValue)
        {
            try
            {
                using var process = Process.GetProcessById((int)processId);
                return process.ProcessName;
            }
            catch (ArgumentException) { } // The app may already have exited.
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { } // Protected process.
        }
        return "Unknown application";
    }
}
