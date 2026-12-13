using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Contorno de 1 pixel, à moda da pixel art desenhada à mão ("selout"): um retângulo colado
/// na câmera lê a profundidade da cena (na resolução baixa) e acha o pixel na borda de um
/// objeto que está na frente de outro. Esse pixel vira um tom mais escuro da própria cor —
/// e só no lado da figura oposto ao sol (o lado da sombra). No lado iluminado não há contorno,
/// para a figura não ficar "presa" numa linha pesada.
/// </summary>
public static class OutlinePass
{
    private const string Code = @"
shader_type spatial;
render_mode unshaded, fog_disabled, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
uniform float threshold = 0.05;     // metros além do esperado para virar borda
uniform vec3 toward_sun = vec3(0.0, 1.0, 0.0);   // direção do sol (mundo)
uniform float shade = 0.42;          // cor da borda = cor do pixel x isto (linear) e puxada para o roxo
uniform float lit_side = 0.15;       // bordas viradas para o sol além disto ficam sem contorno
uniform vec3 outline_color = vec3(0.012, 0.008, 0.03);   // mesma borda preta dos personagens
uniform float needs_black = 0.15;    // diferença de cor abaixo da qual a borda vira preta

void vertex() {
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

float view_depth(vec2 uv, mat4 inv_proj) {
    float d = texture(depth_tex, uv).r;
    vec4 v = inv_proj * vec4(uv * 2.0 - 1.0, d, 1.0);
    return -v.z / v.w;
}

void fragment() {
    vec2 px = 1.0 / VIEWPORT_SIZE;
    float c = view_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
    float l = view_depth(SCREEN_UV - vec2(px.x, 0.0), INV_PROJECTION_MATRIX);
    float r = view_depth(SCREEN_UV + vec2(px.x, 0.0), INV_PROJECTION_MATRIX);
    float u = view_depth(SCREEN_UV - vec2(0.0, px.y), INV_PROJECTION_MATRIX);
    float d = view_depth(SCREEN_UV + vec2(0.0, px.y), INV_PROJECTION_MATRIX);
    // Segunda derivada: superfícies planas (chão, parede) dão zero na câmera ortográfica;
    // fica positiva só no pixel que está na frente dos vizinhos (borda do objeto da frente).
    float eh = l + r - 2.0 * c;
    float ev = u + d - 2.0 * c;
    if (max(eh, ev) < threshold)
        discard;
    // Para onde a borda aponta (para fora da figura), em coordenadas da tela (x direita, y cima).
    vec2 outward = vec2(0.0);
    if (eh >= threshold) outward.x = l > r ? -1.0 : 1.0;
    if (ev >= threshold) outward.y = u > d ? 1.0 : -1.0;
    vec2 sun = (VIEW_MATRIX * vec4(toward_sun, 0.0)).xy;
    if (dot(normalize(outward), normalize(sun)) > lit_side)
        discard;
    // Tom escuro da própria cor; preto só onde o objeto e o que está atrás dele (o pixel do lado de
    // fora) têm cor parecida e a forma se perderia sem a linha (ex.: pneu no asfalto).
    vec3 own = texture(screen_tex, SCREEN_UV).rgb;
    vec3 behind = texture(screen_tex, SCREEN_UV + vec2(outward.x, -outward.y) * px).rgb;
    ALBEDO = distance(own, behind) < needs_black ? outline_color : own * shade * vec3(0.95, 0.85, 1.1);
}
";

    /// <param name="towardSun">Direção do sol no mundo (o contorno fica do lado oposto).</param>
    public static MeshInstance3D Create(Vector3 towardSun)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = Code } };
        material.SetShaderParameter("toward_sun", towardSun.Normalized());
        return new MeshInstance3D
        {
            Name = "Outline",
            Mesh = new QuadMesh { Size = new Vector2(2, 2) },
            MaterialOverride = material,
            ExtraCullMargin = 16384f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}