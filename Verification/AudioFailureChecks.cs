using System.Reflection;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class AudioFailureChecks
{
    public static void WriteFailure()
    {
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        using var events = new StringWriter();
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(events), new RecorderStats());
        var audio = (WasapiPcmBuffer?)Field(recorder, "_audio")
            ?? throw new InvalidOperationException("The test requires a playback endpoint.");
        var buffer = (AudioSegmentBuffer)Field(audio, "_buffer")!;
        buffer.Append(new AudioPacket(TimeSpan.Zero, new byte[audio.Format.BlockAlign * 480]));
        var original = (FileStream)Field(buffer, "_current")!;
        var path = original.Name;
        original.Dispose();
        var injected = new IOException("Injected disk-full audio write.", unchecked((int)0x80070070));
        var stream = new FailingFileStream(path, injected, failWrite: true, failClose: false);
        SetField(buffer, "_current", stream);
        var queued = EnqueuePacket(audio, new AudioPacket(TimeSpan.FromSeconds(480.0 / audio.Format.SampleRate),
            new byte[audio.Format.BlockAlign * 480]));
        if (!queued) throw new InvalidOperationException("The test packet was not queued.");
        // This barrier is behind the packet that will fail; both waiting and later saves must see its error.
        var waiting = audio.SnapshotAsync(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        try
        {
            recorder.Start();
            RequireOriginal(() => waiting.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
            RequireOriginal(() => audio.SnapshotAsync(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))
                .WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
            RequireOriginal(() => recorder.Failure.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
            RequireOriginal(() => audio.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
            try
            {
                recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
                throw new InvalidOperationException("Recorder shutdown ignored the audio write failure.");
            }
            catch (IOException error) when (ReferenceEquals(error.InnerException, injected)) { }
        }
        finally
        {
            try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch (IOException error) when (ReferenceEquals(error, injected) || ReferenceEquals(error.InnerException, injected)) { }
        }
        if (!stream.ObservedHandle.IsClosed || Directory.Exists(recorder.BufferDirectory))
            throw new InvalidOperationException("Audio write failure retained a file handle or buffer directory.");
        if (!events.ToString().Contains("\"name\":\"audio_buffer_write_failed\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The audio write failure was not logged.");
    }

    public static void CloseFailure()
    {
        using var fixture = new Fixture();
        var buffer = new AudioSegmentBuffer(fixture.Root, new AudioPcmFormat(48000, 2), new JsonLog());
        buffer.Append(new AudioPacket(TimeSpan.Zero, new byte[1920]));
        var original = (FileStream)Field(buffer, "_current")!;
        var path = original.Name;
        original.Dispose();
        var injected = new IOException("Injected disk-full audio flush.", unchecked((int)0x80070070));
        var stream = new FailingFileStream(path, injected, failWrite: false, failClose: true);
        SetField(buffer, "_current", stream);
        try
        {
            try { buffer.Dispose(); throw new InvalidOperationException("Audio flush unexpectedly succeeded."); }
            catch (AggregateException error) when (error.InnerExceptions.Count == 2 &&
                ReferenceEquals(error.InnerExceptions[0], injected) && ReferenceEquals(error.InnerExceptions[1], stream.CloseError)) { }
            if (!stream.ObservedHandle.IsClosed || Field(buffer, "_current") is not null || Field(buffer, "_currentEntry") is not null)
                throw new InvalidOperationException("Failed audio close retained the stream or current entry.");
            buffer.Dispose();
            using var reopened = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { buffer.Dispose(); }
    }

    private static bool EnqueuePacket(WasapiPcmBuffer audio, AudioPacket packet)
    {
        // Use the existing queue; keep fault injection out of the production API.
        var workType = typeof(WasapiPcmBuffer).GetNestedType("Work", BindingFlags.NonPublic)!;
        var work = Activator.CreateInstance(workType, new object?[] { packet, null });
        var channel = Field(audio, "_work")!;
        var writer = channel.GetType().GetProperty("Writer")!.GetValue(channel)!;
        return (bool)writer.GetType().GetMethod("TryWrite")!.Invoke(writer, [work])!;
    }

    private static object? Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner);

    private static void SetField(object owner, string name, object value) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner, value);

    private static void RequireOriginal(Action action, IOException expected)
    {
        try { action(); }
        catch (IOException error) when (ReferenceEquals(error, expected)) { return; }
        throw new InvalidOperationException("The operation did not preserve the original audio write failure.");
    }

    private sealed class FailingFileStream : FileStream
    {
        private readonly IOException _error;
        private readonly bool _failWrite;
        private readonly bool _failClose;
        public Microsoft.Win32.SafeHandles.SafeFileHandle ObservedHandle { get; }
        public IOException CloseError { get; }

        public FailingFileStream(string path, IOException error, bool failWrite, bool failClose)
            : base(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
        {
            ObservedHandle = SafeFileHandle;
            _error = error;
            CloseError = new IOException("Injected audio file close failure.", error.HResult);
            _failWrite = failWrite;
            _failClose = failClose;
            Position = Length;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_failWrite) throw _error;
            base.Write(buffer, offset, count);
        }

        public override void Flush(bool flushToDisk)
        {
            if (_failClose) throw _error;
            base.Flush(flushToDisk);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && _failClose) throw CloseError;
        }
    }
}
