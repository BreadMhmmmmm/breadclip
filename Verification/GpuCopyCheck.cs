using System.Runtime.InteropServices;
using InstantReplay.Poc.Platform;
using InstantReplay.Poc.Encoding;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Vortice.MediaFoundation;

internal static class GpuCopyCheck
{
    public static void CheckPoolCapacity()
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            using var device = new CaptureDevice();
            using var manager = MediaFactory.MFCreateDXGIDeviceManager();
            manager.ResetDevice(device.NativeDevice).CheckError();
            using var mediaType = MediaFactory.MFCreateMediaType();
            mediaType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            mediaType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Argb32).CheckError();
            MediaFactory.MFSetAttributeSize(mediaType, MediaTypeAttributeKeys.FrameSize, 8, 8).CheckError();
            MediaFactory.MFSetAttributeRatio(mediaType, MediaTypeAttributeKeys.FrameRate, 30, 1).CheckError();
            mediaType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
            using var pool = new GpuVideoSamplePool(manager, mediaType);
            var held = new List<IMFSample>();
            try
            {
                for (var index = 0; index < GpuVideoSamplePool.Capacity; index++)
                    held.Add(pool.TryAllocate() ?? throw new InvalidOperationException("The pool exhausted below its capacity."));
                using var excess = pool.TryAllocate();
                if (excess is not null) throw new InvalidOperationException("The pool exceeded its GPU surface limit.");
                held[0].Dispose();
                held.RemoveAt(0);
                // The native allocator recycles released samples through its callback queue.
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                IMFSample? recycled = null;
                while (recycled is null && deadline.Elapsed < TimeSpan.FromSeconds(2))
                {
                    recycled = pool.TryAllocate();
                    if (recycled is null) Thread.Sleep(5);
                }
                if (recycled is null) throw new InvalidOperationException("The pool did not recycle a released sample.");
                held.Add(recycled);
                using var extraAfterReuse = pool.TryAllocate();
                if (extraAfterReuse is not null) throw new InvalidOperationException("Recycling bypassed the GPU surface limit.");
            }
            finally { foreach (var sample in held) sample.Dispose(); }
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    public static void Run()
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            using var device = new CaptureDevice();
            var context = device.NativeDevice.ImmediateContext;
            using var multithread = context.QueryInterface<ID3D11Multithread>();
            if (!multithread.GetMultithreadProtected())
                throw new InvalidOperationException("The shared D3D11 context is not protected.");

            var description = new Texture2DDescription
            {
                Width = 8, Height = 8, MipLevels = 1, ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget
            };
            using var source = device.NativeDevice.CreateTexture2D(description);
            using var view = device.NativeDevice.CreateRenderTargetView(source);
            context.ClearRenderTargetView(view, new Color4(1, 0, 0, 1));
            using var manager = MediaFactory.MFCreateDXGIDeviceManager();
            manager.ResetDevice(device.NativeDevice).CheckError();
            using var mediaType = MediaFactory.MFCreateMediaType();
            mediaType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            mediaType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Argb32).CheckError();
            MediaFactory.MFSetAttributeSize(mediaType, MediaTypeAttributeKeys.FrameSize, 8, 8).CheckError();
            MediaFactory.MFSetAttributeRatio(mediaType, MediaTypeAttributeKeys.FrameRate, 30, 1).CheckError();
            mediaType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
            using var pool = new GpuVideoSamplePool(manager, mediaType);
            using var sample = pool.TryAllocate() ?? throw new InvalidOperationException("The GPU allocator has no initial sample.");
            using var buffer = sample.GetBufferByIndex(0);
            using var dxgi = buffer.QueryInterface<IMFDXGIBuffer>();
            using var copy = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID));
            device.CopyTexture(source, copy);
            copy.Dispose();
            context.ClearRenderTargetView(view, new Color4(0, 0, 1, 1));

            // The media buffer must retain unchanged pixels after source reuse and wrapper disposal.
            using var retained = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID));
            description.Usage = ResourceUsage.Staging;
            description.BindFlags = BindFlags.None;
            description.CPUAccessFlags = CpuAccessFlags.Read;
            using var staging = device.NativeDevice.CreateTexture2D(description);
            context.CopyResource(staging, retained);
            var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                var pixel = new byte[4];
                Marshal.Copy(mapped.DataPointer, pixel, 0, pixel.Length);
                if (!pixel.AsSpan().SequenceEqual(new byte[] { 0, 0, 255, 255 }))
                    throw new InvalidOperationException("Source reuse changed the encoder-owned GPU texture.");
            }
            finally { context.Unmap(staging, 0); }
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }
}
