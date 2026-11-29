using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace InstantReplay.Verification;

// Developer diagnostic for PresentMon startup failures. This is not used by the recorder.
public static class TraceStartupProbe
{
    public sealed class Result
    {
        public string Stage { get; set; } = "";
        public uint Code { get; set; }
        public string Message { get; set; } = "";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WnodeHeader
    {
        public uint BufferSize, ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize;
        public uint LogFileMode, FlushTimer, EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten;
        public uint LogBuffersLost, RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset, LoggerNameOffset;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint StartTraceW(out ulong handle, string name, IntPtr properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint ControlTraceW(ulong handle, string name, IntPtr properties, uint code);
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint EnableTraceEx2(ulong handle, in Guid provider, uint code,
        byte level, ulong anyKeyword, ulong allKeyword, uint timeout, IntPtr parameters);

    public static Result[] Run()
    {
        if (IntPtr.Size != 8) throw new PlatformNotSupportedException("Use x64 PowerShell.");
        var results = new List<Result>();
        var size = Marshal.SizeOf<TraceProperties>();
        if (size != 120) throw new InvalidOperationException("Unexpected EVENT_TRACE_PROPERTIES layout.");
        var allocationSize = size + 1024;
        var memory = Marshal.AllocHGlobal(allocationSize);
        ulong handle = 0;
        bool started = false;
        try
        {
            Marshal.Copy(new byte[allocationSize], 0, memory, allocationSize);
            var properties = new TraceProperties
            {
                Wnode = new WnodeHeader { BufferSize = (uint)allocationSize, ClientContext = 1, Flags = 0x20000 },
                BufferSize = 64, MinimumBuffers = 256, MaximumBuffers = 1024,
                LogFileMode = 0x100, LoggerNameOffset = (uint)size
            };
            Marshal.StructureToPtr(properties, memory, false);
            var code = StartTraceW(out handle, "InstantReplay-probe-" + Guid.NewGuid().ToString("N"), memory);
            Add(results, "StartTraceW", code);
            started = code == 0;
            if (started)
            {
                // Provider IDs and keyword masks from PresentMon v2.6.0/PresentData/ETW.
                // This isolates basic enable permissions. It omits PresentMon event-ID filters
                // and OpenTrace; successful results do not prove full observer startup works.
                Probe(results, handle, "Kernel-Process (denial tolerated by PresentMon)",
                    "22fb2cd6-0e7b-422b-a0c7-2fad1fd0e716", 4, 0x8000000000000010);
                // Match PresentMon's exclusion of the DxgKrnl Performance keyword.
                Probe(results, handle, "DxgKrnl", "802ec45a-1e99-4b83-9920-87c98277ba9d", 0, 0x8000001);
                Probe(results, handle, "DxgKrnl-Win7", "65cd4c8a-0848-4583-92a0-31c0fbaf00c0", 4, 0);
                Probe(results, handle, "DXGI", "ca11c036-0102-4a2d-a6ad-f03cfed5d3c9", 0, 0x8000000000000002);
                Probe(results, handle, "D3D9", "783aca0a-790e-4d7f-8451-aa850511c6b9", 0, 0x8000000000000002);
                Probe(results, handle, "NvidiaDisplayDriver", "ae4f8626-8265-40d1-a70b-11b64240e8e9", 4, 0x1000000000000000);
            }
        }
        finally
        {
            try
            {
                // Stop only the session created here, including after a provider failure.
                if (started) Add(results, "ControlTraceW stop", ControlTraceW(handle, null!, memory, 1));
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
        return results.ToArray();
    }

    private static void Probe(List<Result> results, ulong handle, string name, string id, byte level, ulong keyword)
    {
        var provider = new Guid(id);
        Add(results, "EnableTraceEx2 " + name,
            EnableTraceEx2(handle, in provider, 1, level, keyword, keyword, 1000, IntPtr.Zero));
    }

    private static void Add(List<Result> results, string stage, uint code) => results.Add(new Result
    {
        Stage = stage, Code = code, Message = code == 0 ? "Success" : new Win32Exception((int)code).Message
    });
}
