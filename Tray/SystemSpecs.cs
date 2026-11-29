using System.Runtime.InteropServices;
using Microsoft.Win32;
using SharpGen.Runtime;
using Vortice.DXGI;

namespace InstantReplay.Tray;

internal sealed record SystemSpecs(string Cpu, string Gpu, string Ram)
{
    internal string Motherboard { get; init; } = "Detecting…";
    internal string PowerSupply { get; init; } = "";
    internal string Monitors { get; init; } = "Detecting…";
    private static readonly Lazy<Task<SystemSpecs>> Cached = new(() => Task.Run(Read));
    internal static Task<SystemSpecs> Current => Cached.Value;
    internal static SystemSpecs Loading { get; } = new("Detecting…", "Detecting…", "Detecting…");
    internal string Description => $"CPU: {Cpu}\nGPU: {Gpu}\nInstalled RAM: {Ram}\nMotherboard: {Motherboard}{(PowerSupply.Length > 0 ? $"\nPower supply: {PowerSupply}" : "")}\nDisplays: {Monitors}";

    private static SystemSpecs Read()
    {
        var bytes = PhysicalMemory.InstalledBytes;
        var details = HardwareDetails.Read();
        return new(ReadCpu(), ReadGpus(), (bytes == 0 ? "Unavailable" : $"{bytes / (double)(1L << 30):0.#} GB") + " · " + details.RamType)
        { Motherboard = details.Board, PowerSupply = details.Power, Monitors = details.Monitors };
    }

    private static string ReadCpu()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = key?.GetValue("ProcessorNameString") as string;
            return string.IsNullOrWhiteSpace(name) ? "Unavailable" : string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return "Unavailable";
        }
    }

    private static string ReadGpus()
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            var names = new List<string>();
            for (uint index = 0; factory.EnumAdapters1(index, out var adapter).Success; index++)
            {
                using (adapter)
                {
                    var description = adapter.Description1;
                    if ((description.Flags & AdapterFlags.Software) == 0 && !string.IsNullOrWhiteSpace(description.Description))
                        names.Add(description.Description.Trim());
                }
            }
            return names.Count == 0 ? "Unavailable" : string.Join(" + ", names.Distinct(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is SharpGenException or ExternalException)
        {
            return "Unavailable";
        }
    }
}
