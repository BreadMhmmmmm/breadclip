using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

// Shared by editor export and reels. Decoder-owned textures are borrowed only
// for this synchronous GPU operation; software NV12 gets one bounded upload.
internal sealed class DecodedVideoSurface : IDisposable
{
    internal readonly record struct Lease(ID3D11Texture2D Texture, uint Subresource) : IDisposable { public void Dispose() => Texture.Dispose(); }
    private readonly CaptureDevice _device;
    private readonly int _width, _height, _stride;
    private ID3D11Texture2D? _upload;
    internal DecodedVideoSurface(CaptureDevice device, IMFMediaType type)
    {
        _device = device; var size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize); _width = (int)(size >> 32); _height = (int)(uint)size; _stride = _width;
        try { _stride = checked((int)type.GetUInt32(MediaTypeAttributeKeys.DefaultStride)); }
        catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36E6)) { }
    }
    internal Lease Read(IMFSample sample)
    {
        using var buffer = sample.GetBufferByIndex(0); using var dxgi = buffer.QueryInterfaceOrNull<IMFDXGIBuffer>();
        if (dxgi is not null) return new(new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID)), dxgi.SubresourceIndex);
        _upload ??= _device.NativeDevice.CreateTexture2D(new Texture2DDescription { Width = (uint)_width, Height = (uint)_height, ArraySize = 1, MipLevels = 1,
            Format = Format.NV12, Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource, SampleDescription = new SampleDescription(1, 0) });
        using var contiguous = sample.ConvertToContiguousBuffer(); contiguous.Lock(out var pointer, out _, out var length);
        try
        {
            if (_stride < _width || length < checked((long)_stride * _height * 3 / 2)) throw new InvalidDataException("Invalid decoded NV12 layout.");
            _device.Context.UpdateSubresource(_upload, 0, null, pointer, (uint)_stride, 0);
        }
        finally { contiguous.Unlock(); }
        return new(_upload.QueryInterface<ID3D11Texture2D>(), 0);
    }
    public void Dispose() => _upload?.Dispose();
}
