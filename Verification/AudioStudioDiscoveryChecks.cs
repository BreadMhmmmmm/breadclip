using InstantReplay.Poc.Audio;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

internal static class AudioStudioDiscoveryChecks
{
    internal static async Task RunAsync()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            await AudioStudioDiscovery.ReadAsync(cancelled.Token);
            throw new InvalidDataException("Cancelled discovery returned a snapshot.");
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }

        using var enumerator = new MMDeviceEnumerator();
        using var output = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        using var client = output.AudioClient;
        // Register our own session without starting playback or changing endpoint preferences.
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.None, 0, 0,
            client.MixFormat, Guid.NewGuid());
        var snapshot = await AudioStudioDiscovery.ReadAsync();
        var endpoint = snapshot.Endpoints.Single(item => item.Id == output.ID);
        if (!endpoint.DefaultRoles.Contains(Role.Multimedia) || endpoint.Flow != DataFlow.Render ||
            endpoint.SharedFormat is not { SampleRate: > 0, Channels: > 0, BitsPerSample: > 0 })
            throw new InvalidDataException("The default output or shared format is missing.");

        var ownSession = snapshot.Sessions.FirstOrDefault(item =>
            item.EndpointId == output.ID && item.ProcessId == Environment.ProcessId);
        if (ownSession is null || string.IsNullOrWhiteSpace(ownSession.InstanceId) ||
            string.IsNullOrWhiteSpace(ownSession.Name) || ownSession.Volume is < 0 or > 1 ||
            ownSession.State == AudioSessionState.AudioSessionStateExpired)
            throw new InvalidDataException("The live test session did not appear on its output.");

        using var after = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (after.ID != output.ID) throw new InvalidDataException("The default output changed during inspection.");
        Console.WriteLine($"PASS read-only Core Audio discovery: {snapshot.Endpoints.Count} endpoints, " +
            $"{snapshot.Sessions.Count} sessions, live test session, default role, shared format and cancellation.");
    }
}
