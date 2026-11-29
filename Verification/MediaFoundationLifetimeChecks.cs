using System.Runtime.InteropServices;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class MediaFoundationLifetimeChecks
{
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFAllocateWorkQueue(out int queue);
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFUnlockWorkQueue(int queue);

    public static void RecordingScope()
    {
        if (CanAllocateQueue()) throw new InvalidOperationException("Lifetime fixture requires an initially stopped MF platform.");
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(TextWriter.Null), new RecorderStats());
        try
        {
            recorder.Start();
            if (!CanAllocateQueue())
                throw new InvalidOperationException("Recording has no MF platform reference before its first encoder starts.");
            recorder.StopAsync().GetAwaiter().GetResult();
            if (!CanAllocateQueue())
                throw new InvalidOperationException("MF platform shut down before stopped-recording resources were disposed.");
        }
        finally { recorder.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        // Repeated disposal must not release another component's platform reference.
        Vortice.MediaFoundation.MediaFactory.MFStartup().CheckError();
        try
        {
            recorder.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (!CanAllocateQueue()) throw new InvalidOperationException("Repeated disposal released an unrelated MF reference.");
        }
        finally { Vortice.MediaFoundation.MediaFactory.MFShutdown().CheckError(); }
        if (CanAllocateQueue()) throw new InvalidOperationException("Recorder disposal leaked an MF platform reference.");
        if (Directory.Exists(recorder.BufferDirectory)) throw new IOException("Lifetime fixture left its buffer behind.");
    }

    private static bool CanAllocateQueue()
    {
        var result = MFAllocateWorkQueue(out var queue);
        if (result < 0) return false;
        Marshal.ThrowExceptionForHR(MFUnlockWorkQueue(queue));
        return true;
    }
}
