using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Windows.Graphics.DirectX.Direct3D11;

namespace InstantReplay.Poc.Platform;

internal static class D3DTextureInterop
{
    private static readonly Guid AccessId = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetInterface(nint self, ref Guid iid, out nint result);

    public static ID3D11Texture2D GetTexture(IDirect3DSurface surface)
    {
        var surfaceAbi = WinRT.MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        try
        {
            var accessId = AccessId;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(surfaceAbi, in accessId, out var access));
            try
            {
                var method = Marshal.GetDelegateForFunctionPointer<GetInterface>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(access), 3 * nint.Size));
                var textureId = typeof(ID3D11Texture2D).GUID;
                Marshal.ThrowExceptionForHR(method(access, ref textureId, out var texture));
                return new ID3D11Texture2D(texture);
            }
            finally { Marshal.Release(access); }
        }
        finally { WinRT.MarshalInterface<IDirect3DSurface>.DisposeAbi(surfaceAbi); }
    }
}
