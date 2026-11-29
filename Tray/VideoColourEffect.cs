using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Effects;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class VideoColourEffect:ShaderEffect
{
    private static readonly PixelShader Shader=Load();
    private static PixelShader Load()
    {
        using var stream=typeof(VideoColourEffect).Assembly.GetManifestResourceStream("InstantReplay.Tray.Effects.Colour.ps")!;
        var shader=new PixelShader();shader.SetStreamSource(stream);shader.Freeze();return shader;
    }
    private static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty("Input",typeof(VideoColourEffect),0);
    private static readonly DependencyProperty ToneProperty=DependencyProperty.Register("Tone",typeof(Point4D),typeof(VideoColourEffect),new UIPropertyMetadata(new Point4D(1,0,1,0),PixelShaderConstantCallback(0)));
    private static readonly DependencyProperty TintProperty=DependencyProperty.Register("Tint",typeof(Point4D),typeof(VideoColourEffect),new UIPropertyMetadata(new Point4D(),PixelShaderConstantCallback(1)));
    internal VideoColourEffect(){PixelShader=Shader;UpdateShaderValue(InputProperty);UpdateShaderValue(ToneProperty);UpdateShaderValue(TintProperty);}
    internal void Set(FilterColour colour){SetValue(ToneProperty,new Point4D(colour.Contrast,colour.Brightness,colour.Saturation,colour.U));SetValue(TintProperty,new Point4D(colour.V,0,0,0));}
    private System.Windows.Media.Brush? Input{get=>(System.Windows.Media.Brush?)GetValue(InputProperty);set=>SetValue(InputProperty,value);}
}
