using System;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Material dos personagens: uma cor por <see cref="BodyZone"/> (lida da cor do vértice) e as
/// tatuagens, projetadas sobre a pele à mostra. Também faz o material dos acessórios, com a
/// mesma luz em faixas.
/// </summary>
public static class CharacterMaterial
{
    public static readonly int ZoneCount = Enum.GetValues<BodyZone>().Length;

    // Cel shading: a luz do sol vira 3 faixas (luz, meio-tom, sombra), sem degradê, e a sombra
    // projetada conta como sombra. Sem brilho especular. A parte sem luz puxa para vermelho/roxo
    // em vez de só escurecer (como em pixel art).
    private const string Light = @"
uniform vec3 shadow_tint = vec3(0.30, 0.10, 0.22);

void light() {
    float ndl = dot(NORMAL, LIGHT);
    float band = ndl > 0.35 ? 1.0 : (ndl > -0.05 ? 0.55 : 0.0);
    float lit = min(band, ATTENUATION > 0.5 ? 1.0 : 0.0);
    DIFFUSE_LIGHT += LIGHT_COLOR / PI * lit + shadow_tint * (1.0 - lit);
}
";

    private static readonly Shader ZoneShader = new()
    {
        Code = $@"
shader_type spatial;

uniform vec3 zone_colors[{ZoneCount}];
uniform float zone_skin[{ZoneCount}];          // 1 = pele à mostra (recebe tatuagem)
{Tattoos.ShaderCode}
{Scalp.ShaderCode}
{Garments.ShaderCode}
uniform float hair_cut = 99.0;   // com chapéu: o penteado acima disto some (Garments.HatHairCut)
varying vec3 rest;      // posição de repouso (eixos do Blender: x direita, y frente, z cima)
varying vec3 mnormal;   // normal no espaço do modelo (x direita, y cima, z para trás)

void vertex() {{
    rest = vec3(UV.x, UV2.x, 1.0 - UV.y);
    mnormal = NORMAL;
}}

void fragment() {{
    int zone = clamp(int(round(COLOR.r * 32.0)), 0, {ZoneCount - 1});
    if (zone == {(int)BodyZone.HairStyle} && rest.z > hair_cut)
        discard;
    vec3 color = zone_colors[zone];
    vec4 gi = garment_ink(rest, zone, zone_skin[zone] > 0.5);
    color = mix(color, gi.rgb, gi.a);
    vec4 sc = scalp_ink(rest, zone);
    color = mix(color, sc.rgb, sc.a);
    vec3 n = normalize(mnormal);
    vec4 t = tattoo_ink(rest, vec3(n.x, -n.z, n.y), zone, vec2(0.0), zone_skin[zone] > 0.5);
    color = mix(color, t.rgb, t.a);
    ALBEDO = color;
    ROUGHNESS = 1.0;
}}
{Light}",
    };

    private static readonly Shader SolidShader = new()
    {
        Code = $@"
shader_type spatial;

uniform vec3 albedo : source_color;

void fragment() {{
    ALBEDO = albedo;
    ROUGHNESS = 1.0;
}}
{Light}",
    };

    /// <summary>Material novo com as cores (em sRGB, como num editor de imagem) e as tatuagens do visual.</summary>
    public static ShaderMaterial Create(Outfit outfit, bool female) => Update(new ShaderMaterial { Shader = ZoneShader }, outfit, female);

    /// <summary>Troca cores e tatuagens de um material já criado por <see cref="Create"/>.</summary>
    public static ShaderMaterial Update(ShaderMaterial material, Outfit outfit, bool female)
    {
        var colors = outfit.ZoneColors();
        var skin = outfit.SkinZones();
        var linear = new Vector3[ZoneCount];
        var skinMask = new float[ZoneCount];
        for (var i = 0; i < ZoneCount; i++)
        {
            var c = colors[i].SrgbToLinear();
            linear[i] = new Vector3(c.R, c.G, c.B);
            skinMask[i] = skin[i] ? 1f : 0f;
        }
        material.SetShaderParameter("zone_colors", linear);
        material.SetShaderParameter("zone_skin", skinMask);
        Tattoos.Apply(material, outfit, female);
        Scalp.Apply(material, outfit);
        Garments.Apply(material, outfit);
        return material;
    }

    /// <summary>Material de uma cor só (acessórios), com a mesma luz dos personagens.</summary>
    public static ShaderMaterial Solid(Color color)
    {
        var material = new ShaderMaterial { Shader = SolidShader };
        material.SetShaderParameter("albedo", color);
        return material;
    }
}
