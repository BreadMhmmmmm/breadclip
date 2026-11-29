using System.Runtime.InteropServices;
using Windows.Graphics.Capture;

namespace InstantReplay.Poc.Platform;

// The optional newer interface keeps the application's Windows 11 SDK baseline intact.
internal static class CaptureSessionInterop
{
    private static readonly Guid Session5Id = new("67C0EA62-1F85-5061-925A-239BE0AC09CB");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetInterval(nint self, out long ticks);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetInterval(nint self, long ticks);

    public static TimeSpan? GetUpdateInterval(GraphicsCaptureSession session) => Access(session, null);

    public static TimeSpan? SetUpdateInterval(GraphicsCaptureSession session, TimeSpan interval)
    {
        if (interval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
        return Access(session, interval);
    }

    private static TimeSpan? Access(GraphicsCaptureSession session, TimeSpan? interval)
    {
        var abi = WinRT.MarshalInspectable<GraphicsCaptureSession>.FromManaged(session);
        try
        {
            var id = Session5Id;
            var result = Marshal.QueryInterface(abi, in id, out var native);
            if (result == unchecked((int)0x80004002)) return null; // Older Windows: E_NOINTERFACE.
            Marshal.ThrowExceptionForHR(result);
            try
            {
                var table = Marshal.ReadIntPtr(native);
                // IInspectable has six slots; property getter/setter follow it.
                if (interval is { } value)
                {
                    var set = Marshal.GetDelegateForFunctionPointer<SetInterval>(Marshal.ReadIntPtr(table, 7 * nint.Size));
                    Marshal.ThrowExceptionForHR(set(native, value.Ticks));
                }
                var get = Marshal.GetDelegateForFunctionPointer<GetInterval>(Marshal.ReadIntPtr(table, 6 * nint.Size));
                Marshal.ThrowExceptionForHR(get(native, out var ticks));
                return TimeSpan.FromTicks(ticks);
            }
            finally { Marshal.Release(native); }
        }
        finally { WinRT.MarshalInspectable<GraphicsCaptureSession>.DisposeAbi(abi); }
    }
}
