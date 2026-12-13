using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Vidro dos carros, como em pixel art: fumê escuro (não confunde com a lataria) cortado por
/// faixas diagonais de reflexo — uma larga e uma fina — que dizem "isto é vidro" mesmo num
/// carro de teto preto ou todo preto. As faixas seguem o carro (coordenadas do modelo).
/// O vidro virado para cima (para-brisa, vidro traseiro) fica um pouco mais claro que o lateral.
/// </summary>
public static class CarGlass
{
    private const string Code = @"
shader_type spatial;
render_mode unshaded, fog_disabled;

uniform vec3 base : source_color;     // fumê
uniform vec3 top : source_color;      // fumê das faces viradas para cima (reflete o céu)
uniform vec3 streak : source_color;   // faixas de reflexo
uniform float period = 1.7;           // metros entre um par de faixas e o próximo

varying vec3 local_pos;
varying float up;

void vertex() {
    local_pos = VERTEX;
    up = (MODEL_MATRIX * vec4(NORMAL, 0.0)).y;
}

void fragment() {
    vec3 color = mix(base, top, smoothstep(0.3, 0.9, up));
    float d = fract((local_pos.z + local_pos.x * 0.6 + local_pos.y * 0.9) / period);
    if (d < 0.11 || (d > 0.19 && d < 0.23))
        color = streak;
    ALBEDO = color;
}
";

    // Paleta "fumê frio": fumê, fumê de cima e reflexo.
    private static readonly Color Base = new("#232c3a");
    private static readonly Color Top = new("#2c3747");
    private static readonly Color Streak = new("#526175");

    private static ShaderMaterial _material;

    /// <summary>Material compartilhado por todos os vidros.</summary>
    private static ShaderMaterial Material
    {
        get
        {
            if (_material != null)
                return _material;
            _material = new ShaderMaterial { Shader = new Shader { Code = Code } };
            _material.SetShaderParameter("base", Base);
            _material.SetShaderParameter("top", Top);
            _material.SetShaderParameter("streak", Streak);
            return _material;
        }
    }

    /// <summary>Troca o material "Glass" do modelo importado pelo vidro do jogo.</summary>
    public static void Apply(Node model)
    {
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                if (mesh.Mesh.SurfaceGetMaterial(i)?.ResourceName == "Glass")
                    mesh.SetSurfaceOverrideMaterial(i, Material);
        }
    }
}
