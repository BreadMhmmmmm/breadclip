using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal sealed class GpuVideoSamplePool : IDisposable
{
    public const int Capacity = 8;
    private readonly IMFVideoSampleAllocatorEx _allocator;

    public GpuVideoSamplePool(IMFDXGIDeviceManager manager, IMFMediaType mediaType)
    {
        _allocator = new IMFVideoSampleAllocatorEx(
            MediaFactory.MFCreateVideoSampleAllocatorEx(typeof(IMFVideoSampleAllocatorEx).GUID));
        try
        {
            _allocator.SetDirectXManager(manager);
            using var attributes = MediaFactory.MFCreateAttributes(2);
            attributes.Set(TransformAttributeKeys.D3D11Usage, (uint)ResourceUsage.Default).CheckError();
            attributes.Set(TransformAttributeKeys.D3D11Bindflags,
                (uint)(BindFlags.ShaderResource | BindFlags.RenderTarget)).CheckError();
            _allocator.InitializeSampleAllocatorEx(2, Capacity, attributes, mediaType);
        }
        catch { _allocator.Dispose(); throw; }
    }

    public IMFSample? TryAllocate()
    {
        try { return _allocator.AllocateSample(); }
        catch (SharpGenException error) when (error.ResultCode == Vortice.MediaFoundation.ResultCode.SampleallocatorEmpty) { return null; }
    }

    public void Dispose()
    {
        try { _allocator.UninitializeSampleAllocator(); }
        finally { _allocator.Dispose(); }
    }
}
