using System.Diagnostics;
using System.Runtime.ExceptionServices;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Poc.Buffer;

internal sealed class RollingRecorder : IAsyncDisposable
{
    private static readonly TimeSpan SegmentLength = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MaximumDeferredSegmentLength = TimeSpan.FromSeconds(15);
    private readonly CaptureDevice _device;
    private readonly ICaptureSource _capture;
    private readonly Display _display;
    private readonly JsonLog _log;
    private readonly RecorderStats _stats;
    internal long CaptureBacklogDrops => _stats.CaptureBacklogDrops;
    private readonly int _frameRate;
    private readonly RecordingQuality _quality;
    private readonly NvencSessionPool? _nvencSessions;
    private readonly SegmentBuffer _buffer;
    private WasapiPcmBuffer? _audio;
    private WasapiPcmBuffer? _microphone;
    private WasapiPcmBuffer? _discord;
    private readonly int? _discordProcessId;
    private AudioMixSettings _mix;
    private MediaFoundationRuntime? _mediaFoundation;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _lifecycleGate = new();
    private readonly List<Task> _saves = [];
    private readonly CancellationTokenSource _stopTimer = new();
    private readonly TaskCompletionSource _firstFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Task<Segment>> _encodes = [];
    private SegmentFrameSource? _current;
    private Task<Segment>? _currentEncode;
    private CapturedFrame? _heldFrame;
    private Task? _forward;
    private Task? _timer;
    private int _nextSegment;
    private int _reportedEncoder;
    private Task? _stopTask;
    private Task? _disposeTask;
    private bool _started;
    private bool _stopped;

    public RollingRecorder(CaptureDevice device, ICaptureSource capture, Display display, JsonLog log, RecorderStats stats,
        int frameRate = VideoFrameRate.Default, bool captureMicrophone = false, AudioMixSettings? audioMix = null, int? discordProcessId = null,
        RecordingQuality quality = RecordingQuality.Balanced, string? microphoneDeviceId = null, int? gameProcessId = null)
    {
        _frameRate = quality.ValidateFrameRate(frameRate);
        _ = quality.Profile(); _quality = quality;
        _mix = (audioMix ?? new AudioMixSettings()).Validate();
        _discordProcessId = discordProcessId;
        _device = device;
        _capture = capture;
        _display = display;
        if (NvencH264Session.IsNvidia(device))
            _nvencSessions = new NvencSessionPool(device, display.Width, display.Height, _frameRate, quality);
        _log = log;
        _stats = stats;
        var root = Path.Combine(Path.GetTempPath(), "InstantReplay.Poc");
        Directory.CreateDirectory(root);
        var abandoned = SegmentBuffer.CleanupAbandoned(root, TimeSpan.FromHours(1));
        if (abandoned > 0) _log.Info("abandoned_buffers_removed", new { count = abandoned });
        var directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _buffer = new SegmentBuffer(directory);
        try { _audio = new WasapiPcmBuffer(directory, _capture.Clock, _log, process: gameProcessId is int gameId ? new ProcessAudioTarget(gameId,false,"Game audio") : discordProcessId is int otherId ? new ProcessAudioTarget(otherId, true, "Gameplay / other apps") : null); }
        catch (Exception ex) { _log.Error("audio_capture_unavailable", ex); }
        if (discordProcessId is int discordId)
        {
            try
            {
                var discordDirectory = Path.Combine(directory, "discord");
                Directory.CreateDirectory(discordDirectory);
                _discord = new WasapiPcmBuffer(discordDirectory, _capture.Clock, _log, process: new ProcessAudioTarget(discordId, false, "Discord"));
            }
            catch (Exception error) { DiscordError = error.Message; _log.Error("discord_capture_unavailable", error); }
        }
        if (captureMicrophone)
        {
            try
            {
                var microphoneDirectory = Path.Combine(directory, "microphone");
                Directory.CreateDirectory(microphoneDirectory);
                _microphone = new WasapiPcmBuffer(microphoneDirectory, _capture.Clock, _log, microphone: true, deviceId: microphoneDeviceId);
            }
            catch (Exception error) { _microphoneStartError = error.Message; _log.Error("microphone_capture_unavailable", error); }
        }
    }

    public Task Failure => _failure.Task;
    public string BufferDirectory => _buffer.DirectoryPath;
    public string EncoderDescription { get; private set; } = "Media Foundation H.264";
    public bool CapturesAudio => _audio?.HasOpened == true;
    internal Task? MicrophoneFailure => _microphone?.Failure;
    internal Task? MicrophoneAvailabilityChanged => _microphone?.AvailabilityChanged;
    internal Exception? MicrophoneInterruption => _microphone?.Interruption;
    internal Exception? MicrophoneMissingSinceStart => _microphone is { HasOpened: false } ? _microphone.Interruption : null;
    internal Exception? PlaybackMissingSinceStart => _audio is { HasOpened: false } ? _audio.Interruption : null;
    public bool CapturesMicrophone => _microphone is { Failure.IsFaulted: false, Interruption: null };
    public string? MicrophoneDevice => _microphone?.DeviceName;
    internal Task? PlaybackAvailabilityChanged => _audio?.AvailabilityChanged;
    internal Exception? PlaybackInterruption => _audio?.Interruption;
    internal string? PlaybackDevice => _audio?.DeviceName;
    private string? _microphoneStartError;
    public string? MicrophoneError => _microphone?.Failure.Exception?.InnerException?.Message ?? _microphone?.Interruption?.Message ?? _microphoneStartError;
    public bool CapturesDiscord => _discord is not null;
    public string? DiscordError { get; private set; }
    public void SetAudioMix(AudioMixSettings mix) => Volatile.Write(ref _mix, mix.Validate());
    internal void SetRetention(TimeSpan retention)
    {
        _buffer.SetRetention(retention);
        foreach (var source in new[] { _audio, _microphone, _discord }.OfType<WasapiPcmBuffer>()) source.SetRetention(retention);
    }
    public float DiscordLevel => (float)Math.Clamp((_discord?.Level??0)*Volatile.Read(ref _mix).Discord,0,1);
    public float MicrophoneLevel => (float)Math.Clamp((_microphone?.Level ?? 0) * Volatile.Read(ref _mix).Microphone, 0, 1);
    public float AudioLevel
    {
        get
        {
            var mix = Volatile.Read(ref _mix);
            return (float)Math.Clamp((_audio?.Level ?? 0) * mix.Gameplay + (_microphone?.Level ?? 0) * mix.Microphone +
                (_discord?.Level ?? 0) * mix.Discord, 0, 1);
        }
    }

    public void Start()
    {
        lock (_lifecycleGate)
        {
            if (_started || _stopped) throw new InvalidOperationException("The recorder cannot be started again.");
            _started = true;
            StartCore();
        }
    }

    private void StartCore()
    {
        if (_discordProcessId is not null && (_audio is null || _discord is null))
            throw new IOException($"Could not separate Discord audio. {DiscordError ?? "The other-apps capture stream could not be opened."}");
        _mediaFoundation = new MediaFoundationRuntime();
        _capture.Start();
        foreach (var source in new[] { _audio, _microphone, _discord }.OfType<WasapiPcmBuffer>())
        {
            try
            {
                source.Start();
                source.Failure.ContinueWith(completed =>
                {
                    var error = completed.Exception!.InnerException!;
                    if (ReferenceEquals(source, _microphone))
                        _log.Error("microphone_lost_video_continues", error);
                    else Fault(error);
                }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                var microphone = ReferenceEquals(source, _microphone);
                if (_discordProcessId is not null && !microphone)
                    throw new IOException("Could not start separate Discord/gameplay audio. Recording stopped to avoid an incorrect mix.", ex);
                _log.Error(microphone ? "microphone_capture_start_failed" : "audio_capture_start_failed", ex);
                try { source.Dispose(); }
                catch (Exception cleanup) { _log.Error("audio_start_cleanup_failed", cleanup); }
                if (microphone) { _microphone = null; _microphoneStartError = ex.Message; }
                else _audio = null;
            }
        }
        _forward = Task.Run(ForwardFramesAsync);
        _timer = Task.Run(RotateTimerAsync);
    }

    private async Task ForwardFramesAsync()
    {
        try
        {
            await foreach (var frame in _capture.Frames.ReadAllAsync())
            {
                var transferred = false;
                try
                {
                    await _gate.WaitAsync();
                    try
                    {
                        if (_failure.Task.IsFaulted) _failure.Task.GetAwaiter().GetResult();
                        // MP4 rebases its first sample to zero. Keep the recording
                        // origin at that sample so audio uses the same offset.
                        if (_current is null) BeginSegment(frame.Timestamp, null);
                        _heldFrame?.Dispose();
                        _heldFrame = frame.DuplicateAt(frame.Timestamp);
                        if (frame.Timestamp < _current!.StartTimestamp)
                        {
                            _stats.DroppedForSegmentBoundary();
                            continue;
                        }
                        transferred = _current.TryWrite(frame);
                        if (!transferred) _stats.DroppedForBackpressure();
                        _firstFrame.TrySetResult();
                    }
                    finally { _gate.Release(); }
                }
                finally { if (!transferred) frame.Dispose(); }
            }
        }
        catch (Exception ex)
        {
            Fault(ex);
            throw;
        }
    }

    private async Task RotateTimerAsync()
    {
        try
        {
            await _firstFrame.Task.WaitAsync(_stopTimer.Token);
            var next = SegmentLength;
            while (true)
            {
                var now = _capture.CurrentTimestamp;
                if (now - next > SegmentLength) next = now;
                var delay = next - now;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, _stopTimer.Token);
                _stopTimer.Token.ThrowIfCancellationRequested();
                await RotateAsync(next, deferIfBusy: true);
                next += SegmentLength;
            }
        }
        catch (OperationCanceledException) when (_stopTimer.IsCancellationRequested) { }
        catch (Exception ex) { Fault(ex); }
    }

    private void BeginSegment(TimeSpan start, CapturedFrame? seed)
    {
        _encodes.RemoveAll(encode => encode.IsCompleted);
        if (_encodes.Count >= 2)
        {
            seed?.Dispose();
            throw new IOException("The encoder is not keeping up. Recording stopped.");
        }
        var source = new SegmentFrameSource(start);
        _current = source;
        var segmentNumber = _nextSegment++;
        var path = Path.Combine(_buffer.DirectoryPath, $"{segmentNumber:D6}.mp4");
        var encoder = VideoEncoders.Create(_device, _stats, _frameRate, _quality, _nvencSessions);
        var task = Task.Run(async () =>
        {
            var sessionStart = Stopwatch.GetTimestamp();
            try
            {
                if(segmentNumber==0)_log.Info("encoder_starting",new{adapter=_device.AdapterName,vendorId=_device.AdapterVendorId,path=encoder.GetType().Name,frameRate=_frameRate});
                await encoder.EncodeAsync(source, _display, path);
                EncoderDescription = encoder.Description;
                if (Interlocked.Exchange(ref _reportedEncoder, 1) == 0)
                    _log.Info("encoder_selected", new { encoder.Description });
                var segment = new Segment(path, source.StartTimestamp, source.EndTimestamp);
                var fileBytes = new FileInfo(path).Length;
                _buffer.Add(segment);
                _log.Info("segment_written", new
                {
                    segment = segmentNumber,
                    frameRate = _frameRate,
                    startSeconds = segment.Start.TotalSeconds,
                    endSeconds = segment.End.TotalSeconds,
                    mediaSeconds = (segment.End - segment.Start).TotalSeconds,
                    sessionSeconds = Stopwatch.GetElapsedTime(sessionStart).TotalSeconds,
                    encoderSetupMs = encoder.SetupTime.TotalMilliseconds,
                    encoderSetupStagesMs = encoder.SetupStagesMs,
                    nativeEncoderSessions = _nvencSessions?.SessionCreations,
                    encoderFinalizationMs = encoder.FinalizationTime.TotalMilliseconds,
                    encoderWriterReleaseMs = encoder.WriterReleaseTime.TotalMilliseconds,
                    maximumGpuCopyMs = encoder.MaximumGpuCopyTime.TotalMilliseconds,
                    maximumSinkSubmissionMs = encoder.MaximumSubmissionTime.TotalMilliseconds,
                    fileBytes
                });
                return segment;
            }
            catch (Exception ex) { Fault(ex); throw; }
            finally { source.Dispose(); }
        });
        _currentEncode = task;
        _ = task.ContinueWith(static completed => { _ = completed.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        _encodes.Add(task);
        if (seed is not null && !source.TryWrite(seed))
        {
            seed.Dispose();
            _stats.DroppedForBackpressure();
        }
    }

    private async Task<Task<Segment>?> RotateAsync(TimeSpan boundary, bool startNext = true, bool deferIfBusy = false)
    {
        Stopwatch? admissionWait = null;
        try
        {
            while (true)
            {
                Task<Segment>[] closedEncodes;
                await _gate.WaitAsync();
                try
                {
                    if (startNext && _failure.Task.IsFaulted) _failure.Task.GetAwaiter().GetResult();
                    if (_current is null) return null;
                    // A timer or another save may have closed this boundary while
                    // we awaited capacity. Do not rotate the newer source again.
                    if (startNext && boundary <= _current.StartTimestamp) return null;
                    if (_heldFrame is { } held && held.Timestamp > boundary)
                    {
                        var delay = held.Timestamp - boundary;
                        if (delay > TimeSpan.FromMilliseconds(50))
                            _log.Info("segment_boundary_delayed", new { requestedSeconds = boundary.TotalSeconds,
                                actualSeconds = held.Timestamp.TotalSeconds, delayMs = delay.TotalMilliseconds });
                        boundary = held.Timestamp;
                    }
                    if (boundary <= _current.StartTimestamp)
                    {
                        if (startNext) return null;
                        boundary = _current.StartTimestamp + TimeSpan.FromTicks(1);
                    }
                    if (startNext && _encodes.Count(encode => !encode.IsCompleted) >= 2)
                    {
                        if (deferIfBusy)
                        {
                            if (boundary - _current.StartTimestamp >= MaximumDeferredSegmentLength)
                                throw new IOException("The previous segment encoder has not finished; recording stopped after prolonged segment rotation delay.");
                            _log.Info("segment_rotation_deferred", new
                            {
                                requestedSeconds = boundary.TotalSeconds,
                                activeStartSeconds = _current.StartTimestamp.TotalSeconds
                            });
                            return null;
                        }
                        closedEncodes = _encodes.Where(encode => !ReferenceEquals(encode, _currentEncode)).ToArray();
                        admissionWait ??= Stopwatch.StartNew();
                    }
                    else
                    {
                        var completed = _currentEncode;
                        _log.Info("segment_closing", new { segment = _nextSegment - 1,
                            startSeconds = _current.StartTimestamp.TotalSeconds, endSeconds = boundary.TotalSeconds });
                        _current.Complete(boundary);
                        if (startNext)
                            BeginSegment(boundary, _heldFrame?.DuplicateAt(boundary));
                        else
                            _current = null;
                        return completed;
                    }
                }
                finally { _gate.Release(); }

                // Keep capture forwarding while a closed MP4 drains. Reacquire
                // and recheck all rotation state before admitting another encoder.
                // One deadline covers retries if competing rotations take the slot.
                var remaining = TimeSpan.FromSeconds(2) - admissionWait!.Elapsed;
                try { await Task.WhenAll(closedEncodes).WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero); }
                catch (TimeoutException error)
                {
                    if (closedEncodes.All(encode => encode.IsCompleted))
                        await Task.WhenAll(closedEncodes);
                    else
                        throw new IOException("The encoder is not keeping up. Recording stopped.", error);
                }
            }
        }
        catch (Exception error)
        {
            // A save-triggered rotation has the same failure policy as the timer.
            Fault(error);
            throw;
        }
    }

    private async Task<Task<Segment>[]> GetClosedEncodesAsync()
    {
        await _gate.WaitAsync();
        try { return _encodes.Where(encode => !ReferenceEquals(encode, _currentEncode)).ToArray(); }
        finally { _gate.Release(); }
    }

    public Task<RemuxResult> SaveAsync(TimeSpan duration, string output)
    {
        lock (_lifecycleGate)
        {
            if (_failure.Task.IsFaulted) _failure.Task.GetAwaiter().GetResult();
            if (_stopped) throw new InvalidOperationException("The recorder is stopping or stopped.");
            _saves.RemoveAll(save => save.IsCompleted);
            var save = SaveCoreAsync(duration, output);
            _saves.Add(save);
            return save;
        }
    }

    private async Task<RemuxResult> SaveCoreAsync(TimeSpan duration, string output)
    {
        SegmentBuffer.Lease? retainedVideo = null, lease = null;
        // A device that was never connected adds no empty track to the clip.
        var sources = new[] { _audio, _microphone, _discord }.OfType<WasapiPcmBuffer>().Where(source => source.HasOpened).ToArray();
        var mix = Volatile.Read(ref _mix);
        var retainedAudio = new Dictionary<WasapiPcmBuffer, AudioSegmentBuffer.Lease>();
        var audioLeases = new List<AudioSegmentBuffer.Lease>();
        Exception? failure = null;
        try
        {
            var end = _capture.CurrentTimestamp;
            // Retention continues while an encoder drains. Preserve the requested
            // history before the first wait, including whole-segment audio coverage.
            retainedVideo = _buffer.TrySnapshot(end, duration);
            var audioStart = end - duration;
            if (retainedVideo is not null && retainedVideo.Segments[0].Start < audioStart)
                audioStart = retainedVideo.Segments[0].Start;
            foreach (var source in sources) retainedAudio.Add(source, source.SnapshotAvailable(end, end - audioStart, allowFailed: ReferenceEquals(source, _microphone)));
            var closed = await RotateAsync(end);
            if (closed is not null) await closed;
            var pendingEncodes = await GetClosedEncodesAsync();
            await Task.WhenAll(pendingEncodes);
            lease = _buffer.TrySnapshot(end, duration);
            var segments = (lease?.Segments ?? []).Concat(retainedVideo?.Segments ?? [])
                .DistinctBy(segment => segment.Path).OrderBy(segment => segment.Start).ToArray();
            if (segments.Length == 0) throw new InvalidOperationException("The rolling buffer has no completed video yet.");
            // Whole video segments can extend beyond the requested interval,
            // particularly when rotation waits while capture continues forwarding.
            var videoEnd = segments[^1].End;
            var videoDuration = videoEnd - segments[0].Start;
            var audioInputs = new List<AudioInput>();
            foreach (var source in sources)
            {
                IReadOnlyList<AudioSegment> flushed = [];
                try
                {
                    var audioLease = await source.SnapshotAsync(videoEnd, videoDuration);
                    audioLeases.Add(audioLease);
                    flushed = audioLease.Segments;
                }
                catch (Exception error) when (IsMicrophoneFailure(source, error))
                {
                    // The retained lease still contains microphone audio from before the interruption.
                }
                // Prefer the later byte count for a PCM file that grew while we waited.
                var audioSegments = flushed.Concat(retainedAudio[source].RefreshSegments())
                    .GroupBy(segment => segment.Path).Select(group => group.MaxBy(segment => segment.ByteCount)!)
                    .OrderBy(segment => segment.Start).ToArray();
                var gain = ReferenceEquals(source, _microphone) ? mix.Microphone : ReferenceEquals(source, _discord) ? mix.Discord : mix.Gameplay;
                var name = ReferenceEquals(source, _microphone) ? "Microphone" : ReferenceEquals(source, _discord) ? "Discord" : "Gameplay / apps";
                audioInputs.Add(new AudioInput(audioSegments, source.Format, gain, name));
            }
            return await Mp4Remuxer.SaveAsync(segments, audioInputs, output);
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            // Pruning can fail during lease release. Release every pin without
            // allowing cleanup errors to replace the original save failure.
            var errors = new List<Exception>();
            void Release(IDisposable? owned)
            {
                try { owned?.Dispose(); }
                catch (Exception error) { errors.Add(error); }
            }
            foreach (var audioLease in audioLeases) Release(audioLease);
            Release(lease);
            foreach (var audioLease in retainedAudio.Values) Release(audioLease);
            Release(retainedVideo);
            if (errors.Count > 0)
            {
                if (failure is not null) errors.Insert(0, failure);
                if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
                throw new AggregateException("Replay save and lease cleanup failed.", errors);
            }
        }
    }

    private void Fault(Exception ex)
    {
        if (!_failure.TrySetException(ex)) return;
        _log.Error("rolling_failed", ex);
        try { _stopTimer.Cancel(); }
        catch (Exception timerError) { _log.Error("rotation_stop_failed", timerError); }
        try { _capture.Stop(); }
        catch (Exception stopError) { _log.Error("capture_stop_failed", stopError); }
    }

    public Task StopAsync()
    {
        lock (_lifecycleGate)
        {
            if (_stopTask is not null) return _stopTask;
            _stopped = true;
            return _stopTask = StopCoreAsync(_saves.ToArray());
        }
    }

    private bool IsMicrophoneFailure(WasapiPcmBuffer source, Exception error) =>
        ReferenceEquals(source, _microphone) && ReferenceEquals(source.Failure.Exception?.InnerException, error);

    private async Task StopCoreAsync(Task[] saves)
    {
        try { await Task.WhenAll(saves); }
        catch { /* A failed export must not skip capture and resource cleanup. */ }
        _saves.Clear();
        Exception? failure = null;
        foreach (var source in new[] { _audio, _microphone, _discord }.OfType<WasapiPcmBuffer>())
        {
            try { await source.StopAsync(); }
            catch (Exception ex) when (!IsMicrophoneFailure(source, ex)) { failure ??= ex; }
            catch (Exception) { }
        }
        try { _capture.Stop(); }
        catch (Exception ex) { failure ??= ex; }
        try { _stopTimer.Cancel(); }
        catch (Exception ex) { failure ??= ex; }
        try { if (_forward is not null) await _forward; }
        catch (Exception ex) { failure ??= ex; }
        try { if (_timer is not null) await _timer; }
        catch (Exception ex) { failure ??= ex; }
        Task<Segment>? final = null;
        try { final = await RotateAsync(_capture.EndTimestamp, false); }
        catch (Exception ex) { failure ??= ex; }
        if (final is not null)
        {
            try { await final; }
            catch (Exception ex) { failure ??= ex; }
        }
        try { await Task.WhenAll(_encodes); }
        catch (Exception ex) { failure ??= ex; }
        finally
        {
            _heldFrame?.Dispose();
            _heldFrame = null;
        }
        if (_failure.Task.IsFaulted) failure = _failure.Task.Exception!.InnerException;
        if (failure is not null) throw new IOException($"Rolling recording stopped: {failure.Message}", failure);
    }

    public ValueTask DisposeAsync()
    {
        lock (_lifecycleGate) return new ValueTask(_disposeTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        var errors = new List<Exception>();
        try { await StopAsync(); }
        catch (Exception error) { errors.Add(error); }
        foreach (var source in new[] { _audio, _microphone, _discord }.OfType<WasapiPcmBuffer>())
        {
            try { await source.DisposeAsync(); }
            catch (Exception error)
            {
                // Audio stop and disposal can report the same already-preserved failure.
                if (!IsMicrophoneFailure(source, error) && !errors.Any(existing => ReferenceEquals(existing, error) || ReferenceEquals(existing.InnerException, error)))
                    errors.Add(error);
            }
        }
        _audio = _microphone = _discord = null;
        // StopAsync has drained accepted exports and every encoder before the
        // recording's final platform reference is released, including failures.
        try { _nvencSessions?.Dispose(); }
        catch (Exception error) { errors.Add(error); }
        try { _mediaFoundation?.Dispose(); }
        catch (Exception error) { errors.Add(error); }
        finally { _mediaFoundation = null; }
        try { _buffer.Dispose(); }
        catch (Exception error) { errors.Add(error); }
        finally
        {
            try { _gate.Dispose(); }
            finally { _stopTimer.Dispose(); }
        }
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException("Recording shutdown and cleanup failed.", errors);
    }
}
