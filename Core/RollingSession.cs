using System.Runtime.ExceptionServices;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Poc;

internal sealed record SavedReplay(string Path, RemuxResult Result);

internal sealed class RollingSession : IAsyncDisposable
{
    private readonly CaptureDevice _device;
    private readonly ICaptureSource _capture;
    private readonly RollingRecorder _recorder;
    private string _saveDirectory;
    private readonly object _lifecycleGate = new();
    private Task? _disposeTask;

    private RollingSession(CaptureDevice device, ICaptureSource capture, RollingRecorder recorder,
        string saveDirectory, Display display, int frameRate, int? discordProcessId)
    {
        _device = device;
        _capture = capture;
        _recorder = recorder;
        _saveDirectory = saveDirectory;
        _display = display;
        FrameRate = frameRate;
        DiscordProcessId = discordProcessId;
    }

    private readonly Display _display;
    private WgcDisplayCapture? Source => _capture as WgcDisplayCapture;
    public Display Display => Source?.CurrentDisplay ?? _display;
    internal Exception? DisplayInterruption => Source?.Interruption;
    internal Task? DisplayInterruptionChanged => Source?.InterruptionChanged;
    internal nint GameWindow {get;private init;}
    internal Guid SessionId { get; } = Guid.NewGuid();
    internal TimeSpan CurrentTimestamp => _capture.CurrentTimestamp;
    public int FrameRate { get; }
    public RecordingQuality Quality { get; private init; }
    public string SaveDirectory => Volatile.Read(ref _saveDirectory);
    public void SetSaveDirectory(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new ArgumentException("A full save-folder path is required.", nameof(directory));
        Volatile.Write(ref _saveDirectory, Path.GetFullPath(directory));
    }
    public string EncoderDescription => _recorder.EncoderDescription;
    public bool CapturesAudio => _recorder.CapturesAudio;
    internal Task? MicrophoneFailure => _recorder.MicrophoneFailure;
    internal Task? MicrophoneAvailabilityChanged => _recorder.MicrophoneAvailabilityChanged;
    internal Exception? MicrophoneInterruption => _recorder.MicrophoneInterruption;
    internal Exception? MicrophoneMissingSinceStart => _recorder.MicrophoneMissingSinceStart;
    internal Exception? PlaybackMissingSinceStart => _recorder.PlaybackMissingSinceStart;
    internal Task? PlaybackAvailabilityChanged => _recorder.PlaybackAvailabilityChanged;
    internal Exception? PlaybackInterruption => _recorder.PlaybackInterruption;
    internal string? PlaybackDevice => _recorder.PlaybackDevice;
    public bool CapturesMicrophone => _recorder.CapturesMicrophone;
    public string? MicrophoneDevice => _recorder.MicrophoneDevice;
    public string? MicrophoneError => _recorder.MicrophoneError;
    public bool CapturesDiscord => _recorder.CapturesDiscord;
    public int? DiscordProcessId { get; }
    public void SetAudioMix(AudioMixSettings settings) => _recorder.SetAudioMix(settings);
    public float AudioLevel => _recorder.AudioLevel;
    public float DiscordLevel => _recorder.DiscordLevel;
    public float MicrophoneLevel => _recorder.MicrophoneLevel;
    public Task Failure => _recorder.Failure;
    internal long CaptureBacklogDrops => _recorder.CaptureBacklogDrops;

    public static IReadOnlyList<Display> AvailableDisplays() => Displays.Enumerate();

    public static async Task<RollingSession> StartAsync(Display display, string saveDirectory,
        JsonLog log, RecorderStats? stats = null, int frameRate = VideoFrameRate.Default, bool captureMicrophone = false,
        AudioMixSettings? audioMix = null, int? discordProcessId = null, RecordingQuality quality = RecordingQuality.Balanced, string? microphoneDeviceId = null,
        bool borderlessCapture = false, nint gameWindow = default,int? gameProcessId = null, bool resumeCapture = false)
    {
        quality.ValidateFrameRate(frameRate);
        if (!GraphicsCaptureSession.IsSupported())
            throw new NotSupportedException("Windows Graphics Capture is unavailable on this system.");
        saveDirectory = Path.GetFullPath(saveDirectory);
        Directory.CreateDirectory(saveDirectory);
        stats ??= new RecorderStats();

        CaptureDevice? device = null;
        ICaptureSource? capture = null;
        RollingRecorder? recorder = null;
        try
        {
            device = new CaptureDevice();
            var source=new WgcDisplayCapture(device.Device,display,stats,log,frameRate,borderlessCapture,gameWindow,resumeCapture);
            capture=source;
            recorder = new RollingRecorder(device, capture, display with { Width=source.Width,Height=source.Height }, log, stats, frameRate, captureMicrophone, audioMix, discordProcessId, quality, microphoneDeviceId,gameProcessId);
            recorder.Start();
            return new RollingSession(device, capture, recorder, saveDirectory, display, frameRate, discordProcessId) { Quality = quality, GameWindow=gameWindow };
        }
        catch (Exception startError)
        {
            var cleanupErrors = new List<Exception>();
            if (recorder is not null)
            {
                try { await recorder.DisposeAsync(); }
                catch (Exception error) { cleanupErrors.Add(error); }
            }
            if (capture is not null)
            {
                try { capture.Dispose(); }
                catch (Exception error) { cleanupErrors.Add(error); }
            }
            if (device is not null)
            {
                try { device.Dispose(); }
                catch (Exception error) { cleanupErrors.Add(error); }
            }
            if (cleanupErrors.Count != 0)
                throw new AggregateException("Recording startup and cleanup both failed.",
                    new[] { startError }.Concat(cleanupErrors));
            throw;
        }
    }

    public async Task<SavedReplay> SaveAsync(TimeSpan duration, bool includeDisplayName = false)
    {
        var display = includeDisplayName ? new string(Display.Name.Where(char.IsLetterOrDigit).Take(64).ToArray()) + "-" : "";
        var name = $"Replay-{display}{DateTime.Now:yyyyMMdd-HHmmss-fff}-{(int)duration.TotalSeconds}s-{Guid.NewGuid():N}.mp4";
        var path = Path.Combine(SaveDirectory, name);
        var result = await _recorder.SaveAsync(duration, path);
        return new SavedReplay(path, result);
    }

    public Task StopAsync() => _recorder.StopAsync();
    public void SetRetention(TimeSpan retention) { _recorder.SetRetention(retention); Source?.SetMaximumInterruption(retention); }

    public void RequireCaptureBorder() { if (_capture is WgcDisplayCapture capture) capture.RequireBorder(); }

    public ValueTask DisposeAsync()
    {
        lock (_lifecycleGate) return new ValueTask(_disposeTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        var errors = new List<Exception>();
        try { await _recorder.DisposeAsync(); }
        catch (Exception error) { errors.Add(error); }
        try { _capture.Dispose(); }
        catch (Exception error) { errors.Add(error); }
        try { _device.Dispose(); }
        catch (Exception error) { errors.Add(error); }
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException("Recording cleanup failed.", errors);
    }
}
