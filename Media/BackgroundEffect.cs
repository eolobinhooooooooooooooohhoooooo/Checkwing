using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace Checkwing;

internal sealed class BackgroundEffect : ShaderEffect
{
    private static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(BackgroundEffect), 0);
    private static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register("Accent", typeof(Point4D), typeof(BackgroundEffect),
            new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(0)));

    public BackgroundEffect(Color accent)
    {
        using var program = typeof(BackgroundEffect).Assembly.GetManifestResourceStream("Background.ps");
        var shader = new PixelShader();
        shader.SetStreamSource(program);
        shader.Freeze();
        PixelShader = shader;
        UpdateShaderValue(InputProperty);
        SetValue(AccentProperty, new Point4D(accent.R / 255d, accent.G / 255d, accent.B / 255d, 0.9));
    }
}
