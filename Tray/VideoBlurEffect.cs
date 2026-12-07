using System.Windows;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace InstantReplay.Tray;

// Turns a live part of the video into a few large cells of colour.
internal sealed class VideoBlurEffect : ShaderEffect
{
    // Without a capable graphics card the area is covered instead.
    internal static bool Supported => System.Windows.Media.RenderCapability.IsPixelShaderVersionSupported(3, 0);
    private static readonly PixelShader Shader = Load();
    private static PixelShader Load()
    {
        using var stream = typeof(VideoBlurEffect).Assembly.GetManifestResourceStream("InstantReplay.Tray.Effects.Blur.ps")!;
        var shader = new PixelShader(); shader.SetStreamSource(stream); shader.Freeze(); return shader;
    }
    private static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(VideoBlurEffect), 0);
    private static readonly DependencyProperty GridProperty = DependencyProperty.Register("Grid", typeof(Point4D), typeof(VideoBlurEffect), new UIPropertyMetadata(new Point4D(1, 1, 1, 0), PixelShaderConstantCallback(0)));
    internal VideoBlurEffect() { PixelShader = Shader; UpdateShaderValue(InputProperty); UpdateShaderValue(GridProperty); }
    internal void Set(int across, int down, bool soft) { var grid = new Point4D(across, down, soft ? 1 : 0, 0); if ((Point4D)GetValue(GridProperty) != grid) SetValue(GridProperty, grid); }
}
