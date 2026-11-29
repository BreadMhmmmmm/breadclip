using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace InstantReplay.Poc.Platform;

internal sealed record ProcessAudioTarget(int ProcessId, bool Exclude, string Name);

internal static class ProcessLoopback
{
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct BlobVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public uint Size;
        [FieldOffset(16)] public nint Data;
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object audioClient);
    }

    [ComVisible(true), Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompletion
    {
        [PreserveSig] int ActivateCompleted(IActivation operation);
    }

    [ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ActivateAudioInterfaceAsync(string device, in Guid iid, in BlobVariant parameters,
        ICompletion completion, out IActivation operation);
    [DllImport("ole32.dll")]
    private static extern int CoCreateFreeThreadedMarshaler(nint outer, out nint marshaler);

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Completion : ICompletion, IAgileObject, ICustomQueryInterface
    {
        private nint _marshaler;
        private readonly object _marshalGate = new();
        internal readonly TaskCompletionSource<AudioClient> Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal nint Parameters;
        internal void FreeParameters()
        {
            var owned = Interlocked.Exchange(ref Parameters, 0);
            if (owned != 0) Marshal.FreeCoTaskMem(owned);
            lock (_marshalGate)
            {
                if (_marshaler != 0) { Marshal.Release(_marshaler); _marshaler = 0; }
            }
        }
        public CustomQueryInterfaceResult GetInterface(ref Guid iid, out nint pointer)
        {
            pointer = 0;
            if (iid == typeof(IAgileObject).GUID)
            {
                pointer = Marshal.GetIUnknownForObject(this);
                return CustomQueryInterfaceResult.Handled;
            }
            if (iid != new Guid("00000003-0000-0000-C000-000000000046")) return CustomQueryInterfaceResult.NotHandled;
            lock (_marshalGate)
            {
                if (_marshaler == 0)
                {
                    var outer = Marshal.GetIUnknownForObject(this);
                    try { Marshal.ThrowExceptionForHR(CoCreateFreeThreadedMarshaler(outer, out _marshaler)); }
                    finally { Marshal.Release(outer); }
                }
                return Marshal.QueryInterface(_marshaler, in iid, out pointer) == 0
                    ? CustomQueryInterfaceResult.Handled : CustomQueryInterfaceResult.Failed;
            }
        }
        public int ActivateCompleted(IActivation operation)
        {
            AudioClient? client = null;
            try
            {
                Marshal.ThrowExceptionForHR(operation.GetActivateResult(out var result, out var activated));
                Marshal.ThrowExceptionForHR(result);
                client = new AudioClient((IAudioClient)activated);
                FreeParameters();
                if (!Finished.TrySetResult(client)) client.Dispose();
            }
            catch (Exception error) { client?.Dispose(); FreeParameters(); Finished.TrySetException(error); }
            return 0;
        }
    }

    internal static AudioClient Open(ProcessAudioTarget target) => Task.Run(async () =>
    {
        if (target.ProcessId <= 0) throw new ArgumentOutOfRangeException(nameof(target));
        var callback = new Completion { Parameters = Marshal.AllocCoTaskMem(12) };
        Marshal.WriteInt32(callback.Parameters, 0, 1); // PROCESS_LOOPBACK activation.
        Marshal.WriteInt32(callback.Parameters, 4, target.ProcessId);
        Marshal.WriteInt32(callback.Parameters, 8, target.Exclude ? 1 : 0);
        var parameters = new BlobVariant { Type = 65, Size = 12, Data = callback.Parameters }; // VT_BLOB.
        IActivation? operation = null;
        try
        {
            var iid = typeof(IAudioClient).GUID;
            var result = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", iid, parameters, callback, out operation);
            if (result < 0) { callback.FreeParameters(); Marshal.ThrowExceptionForHR(result); }
            try { return await callback.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (TimeoutException)
            {
                // The native API has no cancellation. A late callback releases its
                // parameters and any returned client rather than leaking a stream.
                callback.Finished.TrySetCanceled();
                throw;
            }
        }
        finally { if (operation is not null) Marshal.ReleaseComObject(operation); GC.KeepAlive(callback); }
    }).GetAwaiter().GetResult();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public nuint Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);

    internal static int? FindDiscord()
    {
        using var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), File = "" };
        var processes = new List<(uint Id, uint Parent)>();
        if (!Process32FirstW(snapshot, ref entry)) throw new Win32Exception(Marshal.GetLastWin32Error());
        do
        {
            if (entry.File.Equals("Discord.exe", StringComparison.OrdinalIgnoreCase)) processes.Add((entry.Id, entry.Parent));
        } while (Process32NextW(snapshot, ref entry));
        var error = Marshal.GetLastWin32Error();
        if (error != 18) throw new Win32Exception(error); // ERROR_NO_MORE_FILES.
        var roots = processes.Where(process => !processes.Any(parent => parent.Id == process.Parent)).ToArray();
        if (roots.Length > 1) throw new InvalidOperationException("More than one Discord process tree is running. Keep one Discord instance open, then apply recording settings.");
        return roots.Length == 0 ? null : checked((int)roots[0].Id);
    }
}
