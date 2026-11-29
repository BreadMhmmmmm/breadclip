using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace InstantReplay.Poc.Encoding;

// Export-only readback, reused for every affected frame. Recording has no filter
// allocation or processing cost. Identity/outside-range frames bypass this path.
internal sealed class Nv12ColourFilter(CaptureDevice device) : IDisposable
{
    private ID3D11Texture2D? _staging,_output;
    private byte[] _pixels=[];
    internal unsafe (ID3D11Texture2D Texture,uint Subresource) Apply(ID3D11Texture2D source,uint subresource,FilterSection? region)
    {
        if(region is null||region.Filter==VideoFilter.Original||region.Strength==0)return(source,subresource);
        var desc=source.Description; var width=checked((int)desc.Width); var height=checked((int)desc.Height);
        if(desc.Format!=Format.NV12)throw new InvalidDataException("Filters require NV12 video.");
        if(_staging is null || _staging.Description.Width!=desc.Width || _staging.Description.Height!=desc.Height)
        {
            _staging?.Dispose();_output?.Dispose();
            desc.ArraySize=desc.MipLevels=1;desc.Usage=ResourceUsage.Staging;desc.BindFlags=BindFlags.None;desc.CPUAccessFlags=CpuAccessFlags.Read;desc.MiscFlags=ResourceOptionFlags.None;
            _staging=device.NativeDevice.CreateTexture2D(desc);
            desc.Usage=ResourceUsage.Default;desc.CPUAccessFlags=CpuAccessFlags.None;desc.BindFlags=BindFlags.ShaderResource|BindFlags.RenderTarget;
            _output=device.NativeDevice.CreateTexture2D(desc);_pixels=new byte[checked(width*height*3/2)];
        }
        device.Context.CopySubresourceRegion(_staging,0,0,0,0,source,subresource);
        var mapped=device.Context.Map(_staging,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None);
        try
        {
            for(var y=0;y<height*3/2;y++) new ReadOnlySpan<byte>((byte*)mapped.DataPointer+y*mapped.RowPitch,width).CopyTo(_pixels.AsSpan(y*width,width));
        }
        finally { device.Context.Unmap(_staging,0); }
        Transform(_pixels,width,height,FilterColour.For(region.Filter,region.Strength));
        fixed(byte* pointer=_pixels)device.Context.UpdateSubresource(_output!,0,null,(nint)pointer,(uint)width,0);
        return(_output!,0);
    }
    internal static void Transform(Span<byte> pixels,int width,int height,FilterColour colour)
    {
        static byte Byte(double value)=> (byte)Math.Clamp((int)Math.Round(value),0,255);
        var luma=checked(width*height);
        if(width<2||height<2||width%2!=0||height%2!=0||pixels.Length<checked(luma*3/2))throw new ArgumentException("Invalid NV12 pixels.");
        for(var i=0;i<luma;i++)pixels[i]=Byte(16+219*((((pixels[i]-16)/219d)-.5)*colour.Contrast+.5+colour.Brightness));
        for(var i=luma;i<luma*3/2;i+=2)
        {pixels[i]=Byte(128+(pixels[i]-128)*colour.Saturation+224*colour.U);pixels[i+1]=Byte(128+(pixels[i+1]-128)*colour.Saturation+224*colour.V);}
    }
    public void Dispose(){_staging?.Dispose();_output?.Dispose();_staging=_output=null;}
}
