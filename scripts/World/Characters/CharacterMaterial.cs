using System;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>Material dos personagens: uma cor por <see cref="BodyZone"/>, lida da cor do vértice.</summary>
public static class CharacterMaterial
{
    public static readonly int ZoneCount = Enum.GetValues<BodyZone>().Length;

    private static readonly Shader ZoneShader = new()
    {
        Code = $@"
shader_type spatial;

uniform vec3 zone_colors[{ZoneCount}];

void fragment() {{
    int zone = clamp(int(round(COLOR.r * 32.0)), 0, {ZoneCount - 1});
    ALBEDO = zone_colors[zone];
    ROUGHNESS = 0.9;
}}
",
    };

    /// <summary>Material novo com as cores (em sRGB, como num editor de imagem) de cada zona.</summary>
    public static ShaderMaterial Create(Color[] zoneColors)
    {
        var linear = new Vector3[ZoneCount];
        for (var i = 0; i < ZoneCount; i++)
        {
            var c = zoneColors[i].SrgbToLinear();
            linear[i] = new Vector3(c.R, c.G, c.B);
        }
        var material = new ShaderMaterial { Shader = ZoneShader };
        material.SetShaderParameter("zone_colors", linear);
        return material;
    }
}
