using System.Globalization;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Linha do cabelo pintada na cabeça (pixel a pixel, como a barba): com um penteado, tudo o que fica
/// acima dela é cabelo curto colado na pele. Ela contorna a orelha (costeleta na frente, arco por
/// cima, descendo atrás) e termina na nuca, antes do pescoço. A malha do penteado faz o volume
/// por cima; nos cortes com as laterais curtas, a faixa pintada é o degradê (mais clara embaixo).
/// </summary>
public static class Scalp
{
    // Cabeça do modelo (make_character.py): queixo em 1,575 m e 0,225 m × HEAD_SCALE de altura.
    private const float HeadBottom = 1.575f, HeadHeight = 0.225f * Accessories.HeadScale;

    /// <summary>
    /// Linha do cabelo no lado direito da cabeça: (ângulo em graus, altura relativa 0 = queixo,
    /// 1 = topo). Ângulo -90 = nuca, 0 = em cima da orelha, 90 = meio da testa (o lado esquerdo é o espelho).
    /// A orelha fica entre ~0,3 e ~0,62 de altura, logo atrás do meio da cabeça.
    /// </summary>
    private static readonly Vector2[] Line =
    {
        new(-90, 0.16f), new(-60, 0.19f), new(-38, 0.28f),   // nuca, terminando antes do pescoço
        new(-24, 0.46f), new(-14, 0.62f),                     // atrás da orelha, subindo
        new(0, 0.68f), new(10, 0.64f),                        // arco por cima da orelha
        new(16, 0.36f), new(28, 0.38f),                       // costeleta, na frente da orelha
        new(34, 0.62f), new(52, 0.70f), new(90, 0.74f),       // têmpora e testa
    };

    private static string N(float v) => v.ToString("0.0###", CultureInfo.InvariantCulture);

    public static readonly string ShaderCode = $@"
uniform int scalp_on = 0;
uniform vec3 scalp_low;    // faixa logo acima da linha (no degradê, a mais clara)
uniform vec3 scalp_high;   // o resto
const vec2 HAIRLINE[{Line.Length}] = vec2[]({string.Join(", ", System.Array.ConvertAll(Line, p => $"vec2({N(p.X)}, {N(p.Y)})"))});

// Cabelo curto pintado na cabeça (zonas cabeça e couro cabeludo) acima da linha do cabelo; alfa 0 fora.
vec4 scalp_ink(vec3 p, int zone) {{
    if (scalp_on == 0 || zone > 1)
        return vec4(0.0);
    float t = (p.z - {N(HeadBottom)}) / {N(HeadHeight)};
    float a = degrees(atan(p.y - 0.01, p.x));
    a = a > 90.0 ? 180.0 - a : (a < -90.0 ? -180.0 - a : a);
    float line = HAIRLINE[0].y;
    for (int i = 1; i < {Line.Length}; i++) {{
        if (a <= HAIRLINE[i].x) {{
            vec2 l = HAIRLINE[i - 1], h = HAIRLINE[i];
            line = mix(l.y, h.y, (a - l.x) / (h.x - l.x));
            break;
        }}
    }}
    if (t < line)
        return vec4(0.0);
    return vec4(t < line + 0.11 ? scalp_low : scalp_high, 1.0);
}}
";

    public static void Apply(ShaderMaterial material, Outfit outfit)
    {
        var on = outfit.Hair is { } && outfit.HairStyle != HairStyle.None;
        material.SetShaderParameter("scalp_on", on ? 1 : 0);
        if (!on)
            return;
        var (low, high) = Colors(outfit);
        material.SetShaderParameter("scalp_low", Linear(low));
        material.SetShaderParameter("scalp_high", Linear(high));
    }

    /// <summary>
    /// Cores da faixa pintada: cabelo cheio = a cor do cabelo; degradê = pele com um pouco do cabelo,
    /// mais clara embaixo; navalhado (degradê e cacheado alto) = quase a pele.
    /// </summary>
    public static (Color Low, Color High) Colors(Outfit outfit)
    {
        var hair = outfit.Hair ?? outfit.Skin;
        return outfit.HairStyle switch
        {
            HairStyle.Fade or HairStyle.Curly => (outfit.Skin.Lerp(hair, 0.3f), outfit.Skin.Lerp(hair, 0.5f)),
            HairStyle.Crop or HairStyle.Quiff or HairStyle.SidePart => (outfit.Skin.Lerp(hair, 0.5f), outfit.Skin.Lerp(hair, 0.75f)),
            _ => (hair, hair),
        };
    }

    private static Vector3 Linear(Color c)
    {
        var l = c.SrgbToLinear();
        return new Vector3(l.R, l.G, l.B);
    }
}
