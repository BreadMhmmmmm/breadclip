using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using InstantReplay.Poc.Platform;
using System.Diagnostics;

namespace InstantReplay.Poc.Audio;

internal sealed class WasapiPcmBuffer : IAsyncDisposable
{
    private sealed record Work(AudioPacket? Packet, TaskCompletionSource? Barrier);

    private readonly CaptureClock _clock;
    private readonly JsonLog _log;
    private readonly AudioSegmentBuffer _buffer;
    private readonly WaveFormat _inputFormat;
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private readonly Process? _process;
    private string _deviceName;
    private readonly string? _deviceId;
    private WaveFormat? _mixFormat;
    private readonly bool _microphone;
    private AudioPacketClock? _microphoneClock;
    // Null until a device that was missing at the start is connected.
    private AudioClient? _audioClient;
    private AudioCaptureClient? _audioCapture;
    private bool _clientLost;
    private bool _opened;
    // Follows the Windows default output. Null for microphones and process capture.
    private MMDeviceEnumerator? _outputWatch;
    private OutputWatcher? _outputWatcher;
    private int _outputChanged;
    private bool _convertedStream;
    private long _convertedPosition;
    private Exception? _interruption;
    private TaskCompletionSource _availabilityChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(2);
    private readonly EventWaitHandle _captureEvent;
    private readonly Channel<Work> _work = Channel.CreateBounded<Work>(new BoundedChannelOptions(128)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly TaskCompletionSource _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _writer;
    private Task? _captureTask;
    private bool _started;
    private int _stopRequested;
    private int _disposed;
    private long _droppedPackets;
    private long _timestampFallbacks;
    private float _peak;
    private long _peakAt;

    public AudioPcmFormat Format { get; }
    public string DeviceName => Volatile.Read(ref _deviceName);
    public Task Failure => _failure.Task;
    // A disconnected device is an interruption, not a failure: the stream
    // reopens in place so its earlier audio stays in the same replay buffer.
    internal Exception? Interruption => Volatile.Read(ref _interruption);
    // Completes at the next disconnect or reconnect. Read it before the state.
    internal Task AvailabilityChanged => Volatile.Read(ref _availabilityChanged).Task;
    // Verification only: a returned error replaces the next device call.
    internal Func<Exception?>? FaultInjection { get; set; }
    // False while the device has been missing since recording started.
    internal bool HasOpened => Volatile.Read(ref _opened);
    internal void SetRetention(TimeSpan retention) => _buffer.SetRetention(retention);
    public float Level => Environment.TickCount64 - Volatile.Read(ref _peakAt) < 250 ? Volatile.Read(ref _peak) : 0;

    public WasapiPcmBuffer(string directory, CaptureClock clock, JsonLog log, bool microphone = false, ProcessAudioTarget? process = null, string? deviceId = null, Func<Exception?>? fault = null)
    {
        FaultInjection = fault;
        AudioDevices.ValidateId(deviceId);
        if (deviceId is not null && !microphone) throw new ArgumentException("Endpoint selection is only supported for microphone capture.");
        _clock = clock;
        _log = log;
        _microphone = microphone;
        _deviceId = deviceId;

        // Process-loopback clients expose their services in the MTA. Keep native
        // initialization there even when the recorder is started by the STA UI.
        var initialized = process is null ? Initialize() : Task.Run(Initialize).GetAwaiter().GetResult();
        _enumerator = initialized.Enumerator;
        _device = initialized.Device;
        _deviceName = initialized.Name;
        _audioClient = initialized.Client;
        _audioCapture = initialized.Capture;
        _captureEvent = initialized.Event;
        _buffer = initialized.Buffer;
        _process = initialized.Process;
        _inputFormat = initialized.Input;
        Format = initialized.Format;
        _microphoneClock = microphone ? new AudioPacketClock(Format.SampleRate) : null;
        if (process is null && !microphone) WatchDefaultOutput();
        _opened = _audioClient is not null;
        if (!_opened)
        {
            _clientLost = true;
            _interruption = new IOException($"No {(microphone ? "microphone" : "playback device")} is connected. Video is recording, and Bread Clip will add its sound when you connect one.");
            _log.Info(microphone ? "microphone_waiting" : "playback_waiting", new { selected = deviceId is not null });
            return;
        }
        _log.Info("audio_capture_ready", new
        {
            source = microphone ? "WASAPI microphone" : process is null ? "WASAPI loopback" : "WASAPI process loopback",
            processId = process?.ProcessId,
            excludesProcessTree = process?.Exclude,
            device = _deviceName,
            inputFormat = _inputFormat.ToString(),
            outputSampleRate = Format.SampleRate,
            outputChannels = Format.Channels,
            outputEncoding = "PCM 16-bit",
            timestampSource = microphone ? "WASAPI device sample position (QPC anchored)" : "WASAPI QPC"
        });

        (MMDeviceEnumerator? Enumerator, MMDevice? Device, string Name, AudioClient? Client,
            AudioCaptureClient? Capture, EventWaitHandle Event, AudioSegmentBuffer Buffer, Process? Process,
            WaveFormat Input, AudioPcmFormat Format) Initialize()
        {
            MMDeviceEnumerator? enumerator = null;
            MMDevice? device = null;
            AudioClient? audioClient = null;
            AudioCaptureClient? audioCapture = null;
            EventWaitHandle? captureEvent = null;
            AudioSegmentBuffer? buffer = null;
            Process? processWatch = null;
            string deviceName;
            try
            {
                WaveFormat mixFormat;
                if (process is not null)
                {
                    if (microphone) throw new ArgumentException("Microphone and process loopback are separate audio sources.");
                    processWatch = Process.GetProcessById(process.ProcessId);
                    deviceName = process.Name;
                    audioClient = ProcessLoopback.Open(process);
                    mixFormat = new WaveFormat(48000, 16, 2);
                    processWatch.Exited += (_, _) =>
                    {
                        if (Volatile.Read(ref _stopRequested) == 0 && Volatile.Read(ref _disposed) == 0)
                            _failure.TrySetException(new IOException("Discord closed or restarted. Apply recording settings to reconnect its separate audio stream."));
                    };
                    processWatch.EnableRaisingEvents = true;
                }
                else
                {
                    if (FaultInjection?.Invoke() is { } injected) throw injected;
                    enumerator = new MMDeviceEnumerator();
                    device = deviceId is null ? enumerator.GetDefaultAudioEndpoint(microphone ? DataFlow.Capture : DataFlow.Render,
                        microphone ? Role.Communications : Role.Multimedia) : enumerator.GetDevice(deviceId);
                    if (deviceId is not null && device.DataFlow != DataFlow.Capture) throw new IOException("The selected microphone is not an input device.");
                    if (device.State != DeviceState.Active) throw new DeviceMissingException();
                    deviceName = device.FriendlyName;
                    audioClient = device.AudioClient;
                    mixFormat = audioClient.MixFormat;
                }
                (mixFormat, var inputFormat, _convertedStream) = CaptureFormat(mixFormat);
                _mixFormat = mixFormat;

                var format = new AudioPcmFormat(inputFormat.SampleRate, inputFormat.Channels);
                audioClient.Initialize(AudioClientShareMode.Shared,
                    (microphone ? AudioClientStreamFlags.None : AudioClientStreamFlags.Loopback) | AudioClientStreamFlags.EventCallback |
                    (process is null ? _convertedStream ? ConvertFlags : 0 : unchecked((AudioClientStreamFlags)0x80000000)),
                    process is null ? 1_000_000 : 0, 0, mixFormat, Guid.Empty);
                captureEvent = new EventWaitHandle(false, EventResetMode.AutoReset);
                audioClient.SetEventHandle(captureEvent.SafeWaitHandle.DangerousGetHandle());
                audioCapture = audioClient.AudioCaptureClient;
                buffer = new AudioSegmentBuffer(directory, format, log);
                return (enumerator, device, deviceName, audioClient, audioCapture, captureEvent, buffer, processWatch, inputFormat, format);
            }
            catch (Exception error)
            {
                buffer?.Dispose();
                audioCapture?.Dispose();
                captureEvent?.Dispose();
                audioClient?.Dispose();
                device?.Dispose();
                enumerator?.Dispose();
                processWatch?.Dispose();
                if (process is not null || !IsDeviceMissing(error)) throw;
            }
            // Nothing is connected yet. Keep one common format; Windows converts
            // whichever device arrives.
            var waiting = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
            _mixFormat = waiting;
            var waitingFormat = new AudioPcmFormat(waiting.SampleRate, waiting.Channels);
            return (null, null, microphone ? "Microphone" : "Playback device", null, null, new EventWaitHandle(false, EventResetMode.AutoReset),
                new AudioSegmentBuffer(directory, waitingFormat, log), null, waiting, waitingFormat);

        }
    }

    // AUTOCONVERTPCM | SRC_DEFAULT_QUALITY
    private const AudioClientStreamFlags ConvertFlags = unchecked((AudioClientStreamFlags)0x88000000);

    // Surround and high-rate devices are mixed down by Windows instead of refused.
    internal static (WaveFormat Requested, WaveFormat Input, bool Converted) CaptureFormat(WaveFormat mix)
    {
        var input = mix is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : mix;
        if (input.Channels is 1 or 2 && input.SampleRate is >= 8000 and <= 96000 &&
            (input.Encoding == WaveFormatEncoding.IeeeFloat && input.BitsPerSample == 32 ||
             input.Encoding == WaveFormatEncoding.Pcm && input.BitsPerSample is 16 or 24 or 32)) return (mix, input, false);
        var stereo = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        return (stereo, stereo, true);
    }

    private void WatchDefaultOutput()
    {
        try
        {
            _outputWatch = new MMDeviceEnumerator();
            _outputWatcher = new OutputWatcher(this);
            Marshal.ThrowExceptionForHR(_outputWatch.RegisterEndpointNotificationCallback(_outputWatcher));
        }
        catch (Exception error)
        {
            _outputWatcher = null;
            _log.Error("output_watch_unavailable", error);
        }
    }

    // Windows calls this on its own thread; the capture thread does the work.
    internal void NotifyOutputChanged()
    {
        Interlocked.Exchange(ref _outputChanged, 1);
        try { _captureEvent.Set(); } catch (ObjectDisposedException) { }
    }

    private sealed class OutputWatcher(WasapiPcmBuffer owner) : IMMNotificationClient
    {
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Render && role == Role.Multimedia) owner.NotifyOutputChanged();
        }
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
        public void OnDeviceAdded(string pwstrDeviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }

    public void Start()
    {
        RunNative(StartCore);
    }

    private void RunNative(Action action)
    {
        if (_process is not null && Thread.CurrentThread.GetApartmentState() != ApartmentState.MTA)
            Task.Run(action).GetAwaiter().GetResult();
        else action();
    }

    private void StartCore()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _writer = Task.Run(ProcessAsync);
        try
        {
            _audioClient?.Start();
            _started = true;
            _captureTask = Task.Factory.StartNew(CaptureLoop, CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        catch
        {
            if (_started)
            {
                try { _audioClient?.Stop(); } catch { }
                _started = false;
            }
            _work.Writer.TryComplete();
            _writer.GetAwaiter().GetResult();
            throw;
        }
    }

    private void CaptureLoop()
    {
        try
        {
            while (_audioClient is not null || WaitUntilOpened())
            {
                _captureEvent.WaitOne(TimeSpan.FromSeconds(1));
                try
                {
                    if (FaultInjection?.Invoke() is { } injected) throw injected;
                    ReadAvailablePackets();
                    if (Interlocked.Exchange(ref _outputChanged, 0) != 0 && Volatile.Read(ref _stopRequested) == 0 &&
                        !TryReopen() && !WaitForDevice(new IOException("The Windows default output changed."))) break;
                }
                catch (Exception error) when (_process is null && IsDeviceLoss(error))
                {
                    if (!WaitForDevice(error)) break;
                }
                if (Volatile.Read(ref _stopRequested) != 0) break;
            }
        }
        catch (Exception ex)
        {
            _failure.TrySetException(ExplainDeviceFailure(ex, _deviceName, _microphone));
            _log.Error("audio_capture_failed", ex);
        }
        finally
        {
            try { if (!_clientLost) _audioClient?.Stop(); }
            catch (Exception ex)
            {
                _failure.TrySetException(ex);
                _log.Error("audio_capture_stop_failed", ex);
            }
            _work.Writer.TryComplete();
        }
    }

    internal static bool IsDeviceLoss(Exception error) => error is COMException && unchecked((uint)error.HResult) is
        0x88890004 or  // AUDCLNT_E_DEVICE_INVALIDATED: unplugged, disabled or reformatted
        0x88890010 or  // AUDCLNT_E_SERVICE_NOT_RUNNING
        0x88890026;    // AUDCLNT_E_RESOURCES_INVALIDATED

    private sealed class DeviceMissingException() : IOException("The audio device is not connected.");

    // Access refusals and unsupported devices are not missing, so they still fail at once.
    internal static bool IsDeviceMissing(Exception error) => error is DeviceMissingException || IsDeviceLoss(error) ||
        unchecked((uint)error.HResult) == 0x80070490; // ERROR_NOT_FOUND: no such device, or no default one

    // Runs on the capture thread. Polling exists only while the device is missing.
    private bool WaitForDevice(Exception error)
    {
        _clientLost = true;
        // A replaced output is still healthy. Left running, it would signal the shared
        // event every few milliseconds and turn the retry interval into a busy loop.
        try { _audioClient?.Stop(); } catch (Exception stop) when (stop is not OutOfMemoryException) { }
        _log.Error(_microphone ? "microphone_interrupted" : "playback_interrupted", error);
        // Unplugging a headset normally moves playback to another output at once.
        if (!_microphone && Volatile.Read(ref _stopRequested) == 0 && TryReopen()) return true;
        SetInterruption(new IOException($"{(_microphone ? "Microphone" : "Playback device")} '{DeviceName}' disconnected. Video is still recording and Bread Clip will reconnect it automatically.", error));
        return WaitUntilOpened();
    }

    private bool WaitUntilOpened()
    {
        while (Volatile.Read(ref _stopRequested) == 0)
        {
            if (TryReopen())
            {
                SetInterruption(null);
                return true;
            }
            // StopAsync sets this event, so shutdown never waits for the interval.
            _captureEvent.WaitOne(ReconnectInterval);
        }
        return false;
    }

    private void SetInterruption(Exception? error)
    {
        Volatile.Write(ref _interruption, error);
        Interlocked.Exchange(ref _availabilityChanged, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }

    private bool TryReopen()
    {
        MMDeviceEnumerator? enumerator = null;
        MMDevice? device = null;
        AudioClient? client = null;
        AudioCaptureClient? capture = null;
        try
        {
            // Unplugging also reports a new default. Opening it now answers both;
            // a change after this point is kept and followed.
            Interlocked.Exchange(ref _outputChanged, 0);
            if (FaultInjection?.Invoke() is { } injected) throw injected;
            enumerator = new MMDeviceEnumerator();
            // Only the chosen input (or the Windows default, when that is the
            // setting) may reopen. Never record a microphone nobody selected.
            device = _deviceId is null ? enumerator.GetDefaultAudioEndpoint(_microphone ? DataFlow.Capture : DataFlow.Render,
                _microphone ? Role.Communications : Role.Multimedia) : enumerator.GetDevice(_deviceId);
            if (device.State != DeviceState.Active) throw new IOException("The audio device is not active yet.");
            var name = device.FriendlyName;
            client = device.AudioClient;
            var mix = client.MixFormat;
            var current = mix is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : mix;
            var converted = current.SampleRate != _inputFormat.SampleRate || current.Channels != _inputFormat.Channels ||
                current.BitsPerSample != _inputFormat.BitsPerSample || current.Encoding != _inputFormat.Encoding;
            // The buffer keeps one PCM format. Windows converts a device that
            // returns with another one.
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback |
                (_microphone ? AudioClientStreamFlags.None : AudioClientStreamFlags.Loopback) |
                (converted ? ConvertFlags : 0), 1_000_000, 0, _mixFormat!, Guid.Empty);
            client.SetEventHandle(_captureEvent.SafeWaitHandle.DangerousGetHandle());
            capture = client.AudioCaptureClient;
            client.Start();

            var (oldCapture, oldClient, oldDevice, oldEnumerator) = (_audioCapture, _audioClient, _device, _enumerator);
            (_audioCapture, _audioClient, _device, _enumerator) = (capture, client, device, enumerator);
            // A new stream restarts its sample counter, so it needs a new anchor.
            _microphoneClock = _microphone ? new AudioPacketClock(Format.SampleRate) : null;
            _convertedStream = converted;
            _convertedPosition = 0;
            _clientLost = false;
            Volatile.Write(ref _opened, true);
            Volatile.Write(ref _deviceName, name);
            foreach (var stale in new IDisposable?[] { oldCapture, oldClient, oldDevice, oldEnumerator })
                try { stale?.Dispose(); } catch (Exception error) { _log.Error("audio_release_failed", error); }
            _log.Info(_microphone ? "microphone_reconnected" : "playback_reconnected", new { device = name, converted });
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            foreach (var partial in new IDisposable?[] { capture, client, device, enumerator })
                try { partial?.Dispose(); } catch { }
            return false;
        }
    }

    internal static Exception ExplainDeviceFailure(Exception error, string deviceName, bool microphone = false) =>
        error is COMException && error.HResult == unchecked((int)0x88890004)
            ? new IOException($"{(microphone ? "Microphone" : "Playback audio device")} '{deviceName}' became unavailable. " +
                $"Reconnect it or select a working Windows audio {(microphone ? "input" : "output")}, then restart recording.", error)
            : error;

    private void ReadAvailablePackets()
    {
        while (_audioCapture!.GetNextPacketSize() > 0)
        {
            var frameCount = 0;
            var flags = AudioClientBufferFlags.None;
            var devicePosition = 0L;
            var qpcPosition = 0L;
            var pointer = _audioCapture.GetBuffer(out frameCount, out flags, out devicePosition, out qpcPosition);
            try
            {
                if (frameCount <= 0) continue;
                var byteCount = checked(frameCount * _inputFormat.BlockAlign);
                var input = (flags & AudioClientBufferFlags.Silent) != 0
                    ? new byte[byteCount]
                    : CopyBuffer(pointer, byteCount);
                var duration = TimeSpan.FromSeconds(frameCount / (double)Format.SampleRate);
                var start = (flags & AudioClientBufferFlags.TimestampError) != 0
                    ? CallbackTimestamp(duration)
                    : _clock.FromSystemRelativeTime(TimeSpan.FromTicks(qpcPosition));
                if (_convertedStream)
                {
                    // Device positions count unconverted frames; count delivered ones.
                    devicePosition = _convertedPosition;
                    _convertedPosition += frameCount;
                }
                if (_microphoneClock is not null)
                    start = _microphoneClock.Timestamp(devicePosition, frameCount, start,
                        (flags & AudioClientBufferFlags.DataDiscontinuity) != 0);
                var packet = new AudioPacket(start, ConvertToPcm16(input, byteCount, _inputFormat));
                Volatile.Write(ref _peak, PcmPeak(packet.Pcm16));
                Volatile.Write(ref _peakAt, Environment.TickCount64);
                if (!_work.Writer.TryWrite(new Work(packet, null))) Interlocked.Increment(ref _droppedPackets);
            }
            finally { _audioCapture.ReleaseBuffer(frameCount); }
        }
    }

    private static byte[] CopyBuffer(nint pointer, int byteCount)
    {
        if (pointer == 0) throw new IOException("WASAPI returned a null audio buffer.");
        var input = GC.AllocateUninitializedArray<byte>(byteCount);
        Marshal.Copy(pointer, input, 0, byteCount);
        return input;
    }

    internal static float PcmPeak(ReadOnlySpan<byte> pcm16)
    {
        if (pcm16.Length % sizeof(short) != 0) throw new ArgumentException("PCM samples must contain complete 16-bit values.", nameof(pcm16));
        var peak = 0;
        foreach (var sample in MemoryMarshal.Cast<byte, short>(pcm16)) peak = Math.Max(peak, Math.Abs((int)sample));
        return peak / 32768f;
    }

    private TimeSpan CallbackTimestamp(TimeSpan duration)
    {
        Interlocked.Increment(ref _timestampFallbacks);
        return _clock.Now - duration;
    }

    private static byte[] ConvertToPcm16(byte[] input, int byteCount, WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
            return input;

        var sampleBytes = format.BitsPerSample / 8;
        var samples = byteCount / sampleBytes;
        var output = new byte[samples * sizeof(short)];
        for (var index = 0; index < samples; index++)
        {
            short value;
            var offset = index * sampleBytes;
            if (format.Encoding == WaveFormatEncoding.IeeeFloat)
            {
                var floating = BitConverter.ToSingle(input, offset);
                if (float.IsNaN(floating)) floating = 0;
                floating = Math.Clamp(floating, -1.0f, 1.0f);
                value = (short)Math.Clamp((int)Math.Round(floating * 32767.0), short.MinValue, short.MaxValue);
            }
            else if (format.BitsPerSample == 24)
            {
                var sample = input[offset] | input[offset + 1] << 8 | input[offset + 2] << 16;
                if ((sample & 0x800000) != 0) sample |= unchecked((int)0xFF000000);
                value = (short)Math.Clamp(sample >> 8, short.MinValue, short.MaxValue);
            }
            else
            {
                var sample = BinaryPrimitives.ReadInt32LittleEndian(input.AsSpan(offset, sizeof(int)));
                value = (short)Math.Clamp(sample >> 16, short.MinValue, short.MaxValue);
            }
            BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(index * sizeof(short), sizeof(short)), value);
        }
        return output;
    }

    private async Task ProcessAsync()
    {
        try
        {
            await foreach (var item in _work.Reader.ReadAllAsync())
            {
                if (item.Packet is not null) _buffer.Append(item.Packet);
                if (item.Barrier is not null)
                {
                    _buffer.Flush();
                    item.Barrier.TrySetResult();
                }
            }
        }
        catch (Exception ex)
        {
            _failure.TrySetException(ex);
            _log.Error("audio_buffer_write_failed", ex);
            _work.Writer.TryComplete(ex);
        }
    }

    // Pin the written prefix immediately. A later SnapshotAsync flushes queued
    // packets and supplies updated lengths for files that are still growing.
    public AudioSegmentBuffer.Lease SnapshotAvailable(TimeSpan end, TimeSpan duration, bool allowFailed = false)
    {
        if (!allowFailed && _failure.Task.IsFaulted) _failure.Task.GetAwaiter().GetResult();
        return _buffer.PinAvailable(end, duration);
    }

    public async Task<AudioSegmentBuffer.Lease> SnapshotAsync(TimeSpan end, TimeSpan duration)
    {
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await _work.Writer.WriteAsync(new Work(null, barrier)); }
        catch (ChannelClosedException) when (_failure.Task.IsFaulted)
        {
            await _failure.Task;
            throw;
        }
        await Task.WhenAny(barrier.Task, _failure.Task);
        if (_failure.Task.IsFaulted) await _failure.Task;
        await barrier.Task;
        return _buffer.Snapshot(end, duration);
    }

    public async Task StopAsync()
    {
        if (_started)
        {
            Interlocked.Exchange(ref _stopRequested, 1);
            _captureEvent.Set();
            if (_captureTask is not null) await _captureTask;
            _started = false;
        }
        else _work.Writer.TryComplete();

        if (_writer is not null) await _writer;
        var dropped = Interlocked.Read(ref _droppedPackets);
        var timestampFallbacks = Interlocked.Read(ref _timestampFallbacks);
        if (dropped != 0 || timestampFallbacks != 0)
            _log.Info("audio_capture_counters", new { droppedPackets = dropped, timestampFallbacks });
        if (_failure.Task.IsFaulted) await _failure.Task;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        if (_outputWatcher is not null)
            try { _outputWatch!.UnregisterEndpointNotificationCallback(_outputWatcher); }
            catch (Exception error) { _log.Error("output_watch_release_failed", error); }
        _outputWatch?.Dispose();
        try { await StopAsync(); }
        finally
        {
            _captureEvent.Dispose();
            RunNative(() => { _audioCapture?.Dispose(); _audioClient?.Dispose(); });
            _device?.Dispose();
            _enumerator?.Dispose();
            _process?.Dispose();
            _buffer.Dispose();
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
