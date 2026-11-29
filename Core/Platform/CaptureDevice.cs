using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace InstantReplay.Poc.Platform;

internal sealed class CaptureDevice : IDisposable
{
    private const uint D3D11CreateDeviceBgraSupport = 0x20;
    private static readonly Guid DxgiDeviceId = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private readonly ID3D11DeviceContext _context;
    public IDirect3DDevice Device { get; }
    public ID3D11Device NativeDevice { get; }
    // Borrowed context. CaptureDevice alone owns/disposes this cached wrapper.
    internal ID3D11DeviceContext Context => _context;
    public uint AdapterVendorId { get; }
    public string AdapterName { get; }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags,
        nint featureLevels, uint featureLevelCount, uint sdkVersion, out nint device, out uint featureLevel, out nint context);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);

    public CaptureDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, D3D11CreateDeviceBgraSupport, 0, 0, 7,
            out var d3dDevice, out _, out var context));
        IDirect3DDevice? graphics = null;
        ID3D11Device? native = null;
        ID3D11DeviceContext? immediate = null;
        try
        {
            var iid = DxgiDeviceId;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3dDevice, in iid, out var dxgiDevice));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out var graphicsDevice));
                try { graphics = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(graphicsDevice); }
                finally { Marshal.Release(graphicsDevice); }
                Marshal.AddRef(d3dDevice);
                native = new ID3D11Device(d3dDevice);
                immediate = native.ImmediateContext;
                using var multithread = immediate.QueryInterface<ID3D11Multithread>();
                multithread.SetMultithreadProtected(true);
                using var dxgi = native.QueryInterface<IDXGIDevice>();
                using var adapter = dxgi.GetAdapter();
                AdapterVendorId = adapter.Description.VendorId;
                AdapterName = adapter.Description.Description;
                Device = graphics;
                NativeDevice = native;
                _context = immediate;
            }
            finally { Marshal.Release(dxgiDevice); }
        }
        catch
        {
            try { immediate?.Dispose(); }
            finally
            {
                try { native?.Dispose(); }
                finally { graphics?.Dispose(); }
            }
            throw;
        }
        finally
        {
            Marshal.Release(context);
            Marshal.Release(d3dDevice);
        }
    }

    public void CopyTexture(ID3D11Texture2D source, ID3D11Texture2D destination) =>
        _context.CopyResource(destination, source);

    public void CopyTexture(ID3D11Texture2D source, uint subresource, ID3D11Texture2D destination) =>
        _context.CopySubresourceRegion(destination, 0, 0, 0, 0, source, subresource);

    public void Dispose()
    {
        try { Device.Dispose(); }
        finally
        {
            try { _context.Dispose(); }
            finally { NativeDevice.Dispose(); }
        }
    }
}
