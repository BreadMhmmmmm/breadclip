using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Platform;

// A recording owns a platform reference beyond its individual encoder/export
// operations so their handoffs cannot tear down the shared MF work queues.
internal sealed class MediaFoundationRuntime : IDisposable
{
    private int _disposed;

    public MediaFoundationRuntime() => MediaFactory.MFStartup().CheckError();

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            MediaFactory.MFShutdown().CheckError();
    }
}
