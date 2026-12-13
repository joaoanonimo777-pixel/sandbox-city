using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Pessoa desenhada como sprite 2D (teste): um retângulo virado para a câmera que mostra o quadro
/// da folha gerada pelo <see cref="SpriteBaker"/>, escolhido pela direção para onde a pessoa olha
/// e pelo passo do ciclo de andar. Corpo, roupa e velocidade vêm do <see cref="HumanModel"/> dono
/// (filho dele); a roupa é pintada pela paleta (zonas, como no 3D), a luz em faixas vem da folha,
/// e a sombra no chão é a do próprio 3D, que fica invisível e só projeta sombra.
///
/// Cada cor da roupa tem 4 tons: luz, base, sombra e a borda escura (o 4º, mais escuro que a
/// sombra). A borda pode ser preta em volta da figura toda ou, com
/// <see cref="HumanModel.Edge"/>, só no lado contrário ao sol: no 4º tom da cor vizinha ou preta.
/// </summary>
public partial class SpritePerson : Node3D
{
    public HumanModel Person { get; init; }

    /// <summary>Índices (em Accessories.All) na ordem de desenho: o último fica por cima.</summary>
    private static string Num(float v) => v.ToString("0.0#####", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly Vector3 CameraUp = Basis.FromEuler(new Vector3(Mathf.DegToRad(-40f), Mathf.DegToRad(45f), 0)).Y;

    private static readonly string AccessoryOrder = string.Join(", ", System.Array.ConvertAll(new[]
    {
        Accessory.Chain, Accessory.Choker, Accessory.CrossChain, Accessory.Bracelet, Accessory.Watch,
        Accessory.Earrings, Accessory.EyePatch, Accessory.Sunglasses, Accessory.Cigarette,
    }, a => System.Array.IndexOf(Accessories.All, a)));

    private static readonly string Code = $@"
shader_type spatial;
render_mode world_vertex_coords, cull_disabled, shadows_disabled;

uniform sampler2D sheet : filter_nearest;
uniform vec3 zone_colors[{CharacterMaterial.ZoneCount}];
uniform vec3 shadow_tint = vec3(0.30, 0.10, 0.22);
uniform vec3 outline_color = vec3(0.012, 0.008, 0.03);
uniform float edge_shade = 0.5;    // 4º tom: a sombra da cor vizinha escurecida mais um tanto
uniform int edge_mode = 0;         // 0 preta inteira, 1 4º tom no lado da sombra, 2 preta no lado da sombra
uniform vec3 toward_sun;
uniform float facing_yaw = 0.0;   // para onde a direção desenhada olha (radianos), para virar a normal
uniform bool runtime_light = true;   // teste --baked-light: usa a faixa gerada na folha
uniform float texel = 0.0294;      // metros por pixel do sprite
uniform float render_texel = 0.0294;  // metros por pixel da imagem onde ele é desenhado
uniform float snap_scale = 1.0;       // pixels dessa imagem por pixel do cenário (grade do encaixe)
uniform vec2 snap_half = vec2(0.0);   // metade da imagem do cenário, em pixels dela (0: esta imagem)
uniform int frame = 0;             // coluna da folha
uniform int direction = 0;         // linha da folha
uniform vec2 cell = vec2(48.0, 96.0);
uniform vec2 grid = vec2(12.0, 8.0);
uniform float feet_row = 80.0;
uniform float depth_feet = 0.9;     // metros à frente da pessoa (para a câmera) na altura do pé
uniform float depth_slope = 0.5;    // quanto isso diminui por metro de altura

// Extras: acessórios e lugares de tatuagem, em camadas (veja SpriteBaker).
uniform sampler2D extras : filter_nearest;
uniform float extra_layers = 11.0;
uniform int accessories = 0;       // bits na ordem de Accessories.All
uniform vec3 accessory_colors[{Accessories.All.Length}];
uniform vec3 silver = vec3(0.686, 0.708, 0.745);
uniform vec3 ember = vec3(1.0, 0.144, 0.023);
uniform float zone_skin[{CharacterMaterial.ZoneCount}];
const int CIGARETTE = 6;           // camada do cigarro (ordem de Accessories.All)
const int ACCESSORY_LAYERS = {SpriteBaker.AccessoryLayers};
// Ordem de desenho (o último fica por cima): correntes, pulso, brincos, rosto e, por cima de tudo, o cigarro.
const int ACC_ORDER[{Accessories.All.Length}] = int[]({AccessoryOrder});
const int SURFACE_LAYER = {SpriteBaker.SurfaceLayer};
// Para cima da câmera dos sprites (mesmos ângulos do gerador), no mundo.
const vec3 CAMERA_UP = vec3({Num(CameraUp.X)}, {Num(CameraUp.Y)}, {Num(CameraUp.Z)});
// Acessórios que ganham uma linha preta embaixo (relevo): correntes, óculos, pulseira, relógio.
const int RAISED = (1 << 0) | (1 << 3) | (1 << 4) | (1 << 5) | (1 << 7) | (1 << 8);

// Penteado (folha *_hair.png, veja SpriteBaker): RGB = normal, A = há cabelo. 0 = sem penteado.
uniform sampler2D hair_sheet : filter_nearest;
uniform int hair_style = 0;
uniform float hair_styles = 10.0;
uniform int hair_texture = 0;      // 0 lisa, 1 cachos, 2 tranças, 3 ondas
const int HAIR_ZONE = {(int)BodyZone.HairStyle};
// Acessórios que o cabelo cobre: correntes no pescoço e brincos.
const int UNDER_HAIR = (1 << 0) | (1 << 1) | (1 << 7) | (1 << 8);

varying float band;
varying vec2 sun_screen;

void vertex() {{
    // Retângulo virado para a câmera, com o pé (origem do nó) na linha feet_row do quadro, e
    // encaixado na grade de pixels da tela: cada pixel do sprite cai num pixel da tela.
    vec3 right = INV_VIEW_MATRIX[0].xyz;
    vec3 up = INV_VIEW_MATRIX[1].xyz;
    vec3 origin = MODEL_MATRIX[3].xyz;
    vec4 clip = PROJECTION_MATRIX * VIEW_MATRIX * vec4(origin, 1.0);
    vec2 screen = (clip.xy / clip.w * 0.5 + 0.5) * VIEWPORT_SIZE;
    // Encaixe na grade de pixels do cenário (na camada própria das pessoas, cada pixel do cenário
    // são snap_scale pixels dela, a partir do centro).
    vec2 half_world = snap_half.x > 0.0 ? snap_half : VIEWPORT_SIZE * 0.5;
    vec2 world_px = (screen - VIEWPORT_SIZE * 0.5) / snap_scale + half_world;
    vec2 snapped = (round(world_px) - half_world) * snap_scale + VIEWPORT_SIZE * 0.5;
    vec2 shift = (snapped - screen) * render_texel;
    vec2 px = vec2((UV.x - 0.5) * cell.x, (feet_row - UV.y * cell.y));
    vec3 p = origin + right * (px.x * texel + shift.x) + up * (px.y * texel + shift.y);
    // Profundidade: a câmera é ortográfica, então deslizar o ponto ao longo da visão não muda onde
    // ele aparece. Leva o retângulo para um plano quase em pé, com a base bem à frente da pessoa
    // (o pé que dá a passada para a câmera não afunda no asfalto) e o topo perto dela (a cabeça
    // não entra na parede atrás).
    float offset = depth_feet - depth_slope * px.y * texel;
    vec3 forward = -INV_VIEW_MATRIX[2].xyz;
    vec3 flat_dir = normalize(vec3(forward.x, 0.0, forward.z));
    float t = (-offset - dot(p - origin, flat_dir)) / dot(forward, flat_dir);
    VERTEX = p + forward * t;
    NORMAL = INV_VIEW_MATRIX[2].xyz;
    // Para onde fica o sol na tela (x para a direita, y para cima).
    sun_screen = normalize((VIEW_MATRIX * vec4(toward_sun, 0.0)).xy);
}}

// Mesmo quadro (frame, direção) numa camada da folha de extras.
vec4 extra(int layer, vec2 quad_uv) {{
    vec2 g = vec2(grid.x, grid.y * extra_layers);
    return texture(extras, (vec2(float(frame), float(direction) + float(layer) * grid.y) + quad_uv) / g);
}}

// Cabelo do penteado no mesmo quadro (alfa 0 fora dele ou sem penteado).
vec4 hair_at(vec2 quad_uv) {{
    if (hair_style <= 0 || quad_uv.x < 0.0 || quad_uv.y < 0.0 || quad_uv.x >= 1.0 || quad_uv.y >= 1.0)
        return vec4(0.0);
    vec2 g = vec2(grid.x, grid.y * hair_styles);
    return texture(hair_sheet, (vec2(float(frame), float(direction) + float(hair_style - 1) * grid.y) + quad_uv) / g);
}}

// Posição de repouso do pixel que fica rows linhas acima (alfa 0 fora do corpo): a tatuagem conta as linhas
// a partir da borda de cima do desenho.
#define TATTOO_ROWS
vec4 tattoo_rest_above(vec2 quad_uv, int rows) {{
    vec2 uv = quad_uv - vec2(0.0, float(rows) / cell.y);
    if (uv.y < 0.0)
        return vec4(0.0);
    vec4 pos = extra(SURFACE_LAYER, uv);
    return vec4(vec3(-0.8, -0.4, 0.0) + pos.rgb * vec3(1.6, 0.8, 2.0), pos.a);   // SpriteBaker.SurfaceMin/Range
}}
// Linha da tela (em pixels, para baixo) de um ponto do corpo em repouso, na direção desenhada.
float tattoo_screen_row(vec3 b) {{
    vec3 l = vec3(-b.x, b.z, b.y);
    float c = cos(facing_yaw), s = sin(facing_yaw);
    vec3 w = vec3(l.x * c + l.z * s, l.y, -l.x * s + l.z * c);
    return -dot(w, CAMERA_UP) * {Num(SpriteBaker.PixelsPerMeter * HumanModel.Scale)};
}}
{Tattoos.ShaderCode}
{Scalp.ShaderCode}

// Normal do corpo (eixos do Blender, no modelo) virada para o mundo e comparada com o sol: 3 faixas,
// com os mesmos limites usados ao gerar as folhas.
int light_band(vec3 nb) {{
    vec3 l = vec3(-nb.x, nb.z, nb.y);
    float c = cos(facing_yaw), s = sin(facing_yaw);
    vec3 w = vec3(l.x * c + l.z * s, l.y, -l.x * s + l.z * c);
    float ndl = dot(normalize(w), toward_sun);
    return ndl > 0.5 ? 2 : (ndl > 0.08 ? 1 : 0);
}}

// Há o acessório k no pixel deslocado (dx, dy) deste?
bool acc_at(int k, vec2 quad_uv, vec2 offset) {{
    vec2 p = quad_uv + offset / cell;
    if (p.x < 0.0 || p.y < 0.0 || p.x >= 1.0 || p.y >= 1.0)
        return false;
    return extra(k, p).a > 0.5;
}}

// Segundo tom da cor: escurece (ou, numa cor já escura, clareia) para dar volume sem depender da
// borda preta, puxando um pouco para o roxo na sombra como o resto da pixel art.
vec3 second_tone(vec3 c) {{
    float lum = dot(c, vec3(0.3, 0.59, 0.11));
    return lum < 0.08 ? mix(c, vec3(0.55, 0.6, 0.7), 0.35) : c * vec3(0.55, 0.5, 0.6);
}}
vec3 highlight_tone(vec3 c) {{
    return mix(c, vec3(1.0, 0.97, 0.9), 0.45);
}}

// Correntes em tons: onde a peça tem 2 pixels de altura, o de cima pega brilho e o de baixo o
// segundo tom; no fio de 1 pixel os tons se alternam, como elos.
vec3 chain_tone(int k, vec3 c, vec2 quad_uv) {{
    bool up = acc_at(k, quad_uv, vec2(0.0, -1.0));
    bool down = acc_at(k, quad_uv, vec2(0.0, 1.0));
    ivec2 px = ivec2(floor(quad_uv * cell));
    if (up && !down)
        return second_tone(c);
    if (!up && down)
        return highlight_tone(c);
    if (!up && !down)
        return (px.x & 1) == 1 ? second_tone(c) : c;
    bool left = acc_at(k, quad_uv, vec2(-1.0, 0.0));
    bool right = acc_at(k, quad_uv, vec2(1.0, 0.0));
    if (!left && !right)
        return (px.y & 1) == 1 ? second_tone(c) : c;
    return c;
}}

// Lente dos óculos: faixas diagonais de reflexo, como no vidro dos carros.
vec3 lens_tone(vec3 c, vec2 quad_uv) {{
    ivec2 px = ivec2(floor(quad_uv * cell));
    int d = (px.x + px.y) % 5;
    vec3 streak = mix(c, vec3(0.62, 0.72, 0.86), 0.5);
    return d == 0 ? streak : (d == 1 ? mix(c, streak, 0.5) : c);
}}

// O pixel logo acima é um acessório com relevo (RAISED)? Então este é a linha preta embaixo dele, que dá o relevo.
bool under_raised_accessory(vec2 quad_uv) {{
    vec2 above = clamp(quad_uv - vec2(0.0, 1.0 / cell.y), vec2(0.0), vec2(0.999));
    int raised = accessories & RAISED;
    for (int k = 0; k < ACCESSORY_LAYERS; k++)
        if (((raised >> k) & 1) == 1 && extra(k, above).a > 0.5)
            return true;
    return false;
}}

// Cor do acessório com relevo logo acima deste pixel (alfa 0 se não houver).
vec4 raised_above(vec2 quad_uv) {{
    vec2 above = clamp(quad_uv - vec2(0.0, 1.0 / cell.y), vec2(0.0), vec2(0.999));
    int raised = accessories & RAISED;
    for (int k = 0; k < ACCESSORY_LAYERS; k++) {{
        if (((raised >> k) & 1) == 0)
            continue;
        vec4 a = extra(k, above);
        if (a.a > 0.5) {{
            int part = int(round(a.b * 255.0 / 80.0));
            return vec4(part == 1 ? silver : (part == 2 ? ember : accessory_colors[k]), 1.0);
        }}
    }}
    return vec4(0.0);
}}

// Linha de relevo embaixo de um acessório, por cima da pele ou da roupa: o tom escuro do próprio
// material (sutil). Só fica preta quando o acessório e o que está embaixo têm cor parecida e não
// dá para separar um do outro sem ela (ex.: corrente prata numa camiseta clara).
vec3 relief_color(vec3 accessory, vec3 base) {{
    return distance(accessory, base) < 0.15 ? outline_color : base * edge_shade;
}}

// Há cigarro num pixel vizinho que conta para o contorno? Nos modos do lado da sombra, só o
// vizinho do lado do sol (a borda cai no lado contrário à luz).
bool cigarette_beside(vec2 quad_uv, vec2 sun_dir) {{
    if (((accessories >> CIGARETTE) & 1) == 0)
        return false;
    vec2 dirs[4] = {{ vec2(1.0, 0.0), vec2(-1.0, 0.0), vec2(0.0, 1.0), vec2(0.0, -1.0) }};
    for (int i = 0; i < 4; i++) {{
        vec2 toward = vec2(dirs[i].x, -dirs[i].y);   // na tela, y para cima
        if (edge_mode != 0 && dot(toward, sun_dir) <= 0.05)
            continue;
        if (extra(CIGARETTE, clamp(quad_uv + dirs[i] / cell, vec2(0.0), vec2(0.999))).a > 0.5)
            return true;
    }}
    return false;
}}

float band_of(float g) {{
    int b = int(round(g * 255.0 / 100.0));
    return b == 2 ? 1.0 : (b == 1 ? 0.55 : 0.0);
}}

void fragment() {{
    vec2 o = 1.0 / (cell * grid);
    vec2 lo = vec2(float(frame), float(direction)) / grid;
    vec2 hi = lo + 1.0 / grid - o * 0.5;
    vec2 uv = lo + UV / grid;
    vec4 t = texture(sheet, uv);
    vec4 hr = hair_at(UV);
    bool hair = hr.a > 0.5;

    // Acessório por cima de tudo (o que fica atrás do corpo já saiu da camada ao gerar).
    bool has_accessory = false;
    vec3 accessory_color = vec3(0.0);
    float accessory_band = 0.0;
    int top_k = -1;
    for (int i = 0; i < ACCESSORY_LAYERS; i++) {{
        int k = ACC_ORDER[i];
        if (((accessories >> k) & 1) == 0 || (hair && ((UNDER_HAIR >> k) & 1) == 1))
            continue;
        vec4 a = extra(k, UV);
        if (a.a > 0.5) {{
            top_k = k;
            int part = int(round(a.b * 255.0 / 80.0));
            has_accessory = true;
            accessory_color = part == 1 ? silver : (part == 2 ? ember : accessory_colors[k]);
            if (part == 3)
                accessory_color = lens_tone(accessory_color, UV);
            else if (part == 0 && (k == 0 || k == 7 || k == 8))
                accessory_color = chain_tone(k, accessory_color, UV);
            accessory_band = part == 2 ? 1.0 : band_of(a.g);
        }}
    }}

    if (has_accessory) {{
        band = accessory_band;
        ALBEDO = accessory_color;
        // O cigarro passa por cima de outro acessório (corrente): a borda dele cai sobre esse
        // acessório, no tom escuro do acessório (a peça de baixo), como na pele.
        if (top_k != CIGARETTE && cigarette_beside(UV, sun_screen)) {{
            band = 0.0;
            ALBEDO = relief_color(accessory_colors[CIGARETTE], accessory_color);
        }}
    }} else if (t.a < 0.5 && !hair) {{
        // Borda de 1 px do lado de fora da figura. Nos modos do lado da sombra, só conta o vizinho
        // que fica do lado do sol (a borda cai no lado contrário à luz); no modo 1 a cor é o 4º tom dele.
        vec2 dirs[4] = {{ vec2(1.0, 0.0), vec2(-1.0, 0.0), vec2(0.0, 1.0), vec2(0.0, -1.0) }};
        float found = 0.0;
        vec3 color = vec3(0.0);
        for (int i = 0; i < 4; i++) {{
            vec4 n = texture(sheet, clamp(uv + dirs[i] * o, lo, hi));
            vec2 toward = vec2(dirs[i].x, -dirs[i].y);   // na tela, y para cima
            if (edge_mode != 0 && dot(toward, sun_screen) <= 0.05)
                continue;
            bool hair_beside = hair_at(clamp(UV + dirs[i] / cell, vec2(0.0), vec2(0.999))).a > 0.5;
            if (n.a > 0.5 || hair_beside) {{
                int zone = hair_beside ? HAIR_ZONE : clamp(int(round(n.r * 255.0 / 8.0)), 0, {CharacterMaterial.ZoneCount - 1});
                color += zone_colors[zone];
                found += 1.0;
            }} else if (((accessories >> CIGARETTE) & 1) == 1
                    && extra(CIGARETTE, clamp(UV + dirs[i] / cell, vec2(0.0), vec2(0.999))).a > 0.5) {{
                // O cigarro sai do corpo (fica solto no ar): ganha contorno também. Os outros
                // acessórios ficam colados no corpo e usam o contorno dele.
                color += accessory_colors[CIGARETTE];
                found += 1.0;
            }}
        }}
        bool under = under_raised_accessory(UV);
        if (found < 0.5 && !under)
            discard;
        band = 0.0;
        ALBEDO = edge_mode == 1 && !under ? color / found * edge_shade : outline_color;
    }} else {{
        int zone = hair ? HAIR_ZONE : clamp(int(round(t.r * 255.0 / 8.0)), 0, {CharacterMaterial.ZoneCount - 1});
        // Faixa de luz calculada agora, com a normal guardada na folha e o sol de agora (o sol pode
        // mudar com a hora do dia). Sem normal no pixel, usa a faixa gerada junto da folha.
        int b = int(round(t.g * 255.0 / 100.0));
        vec4 nrm = hair ? vec4(hr.rgb, 1.0) : extra(SURFACE_LAYER + 1, UV);
        if ((runtime_light || hair) && nrm.a > 0.5)
            b = light_band(nrm.rgb * 2.0 - 1.0);
        // Dobras um tom mais escuras: o que fica atrás de outra parte do corpo (marcado na folha)
        // e a linha logo abaixo de outra cor (barra da camisa, manga, queixo, franja).
        vec4 above = texture(sheet, clamp(uv - vec2(0.0, o.y), lo, hi));
        bool hair_above = hair_at(UV - vec2(0.0, 1.0 / cell.y)).a > 0.5;
        int up_zone = hair_above ? HAIR_ZONE : clamp(int(round(above.r * 255.0 / 8.0)), 0, {CharacterMaterial.ZoneCount - 1});
        bool seam = (above.a > 0.5 || hair_above) && distance(zone_colors[up_zone], zone_colors[zone]) > 0.05;
        if ((t.b > 0.5 && !hair) || seam)
            b = max(b - 1, 0);
        // Textura do cabelo, pixels um tom mais escuros: 1 cachos (pontinhos espalhados), 2 tranças
        // (riscas em pé), 3 ondas (riscas inclinadas).
        if (hair && hair_texture > 0) {{
            ivec2 px = ivec2(floor(UV * cell));
            bool dark = hair_texture == 1 ? ((px.x + 2 * px.y) & 3) == 0
                : hair_texture == 2 ? (px.x & 1) == 0 && (px.y % 3) != 0
                : ((2 * px.x + px.y) % 5) == 0;
            if (dark)
                b = max(b - 1, 0);
        }}
        band = b == 2 ? 1.0 : (b == 1 ? 0.55 : 0.0);
        vec3 color = zone_colors[zone];
        // Tatuagens (só na pele à mostra) e barba (também por cima da roupa); a camada diz onde cai
        // cada pixel do desenho.
        {{
            vec4 pos = extra(SURFACE_LAYER, UV);
            if (pos.a > 0.5 && !hair) {{
                vec3 rest = vec3(-0.8, -0.4, 0.0) + pos.rgb * vec3(1.6, 0.8, 2.0);   // SpriteBaker.SurfaceMin/Range
                vec3 n = nrm.rgb * 2.0 - 1.0;
                vec4 sc = scalp_ink(rest, zone);
                color = mix(color, sc.rgb, sc.a);
                vec4 ink = tattoo_ink(rest, n, zone, UV, zone_skin[zone] > 0.5);
                color = mix(color, ink.rgb, ink.a);
            }}
        }}
        // Relevo embaixo dos acessórios, e o cigarro na frente do corpo (do ombro, do peito):
        // contorno em volta dele também, por cima da pele/roupa, para ele destacar.
        vec4 raised = raised_above(UV);
        if (raised.a > 0.5) {{
            band = 0.0;
            color = relief_color(raised.rgb, color);
        }} else if (cigarette_beside(UV, sun_screen)) {{
            band = 0.0;
            color = relief_color(accessory_colors[CIGARETTE], color);   // tom escuro da pele/roupa embaixo
        }}
        ALBEDO = color;
    }}
    ROUGHNESS = 1.0;
}}

// Mesma luz em faixas do 3D, mas a faixa já vem pronta da folha.
void light() {{
    DIFFUSE_LIGHT += LIGHT_COLOR / PI * band + shadow_tint * (1.0 - band);
}}
";

    /// <summary>Direção de onde vem o sol (a luz dos sprites é calculada com ela a cada quadro).</summary>
    private static readonly bool BakedLight = Core.DevArgs.Has("--baked-light");

    public static Vector3 TowardSun { get; set; } = Basis.FromEuler(Game.SunRotationDegrees * (Mathf.Pi / 180f)).Z;

    /// <summary>Densidades com folhas geradas (pixels por metro).</summary>
    public static readonly float[] Densities = { 34f, 40f, 44f, 51f };

    /// <summary>
    /// Densidade do personagem (pixels por metro), separada da do cenário: quando difere, as pessoas
    /// são desenhadas numa camada própria nessa densidade (veja <see cref="PixelRenderer"/>).
    /// </summary>
    public static float Density { get; set; } = SpriteBaker.PixelsPerMeter;

    /// <summary>Pixels por metro da imagem onde os sprites são desenhados (0 = a do cenário).</summary>
    public static float RenderPixelsPerMeter { get; set; }

    /// <summary>Pixels da camada das pessoas por pixel do cenário, e metade da imagem do cenário.</summary>
    public static float SnapScale { get; set; } = 1;
    public static Vector2 SnapHalf { get; set; }

    /// <summary>Camada visual dos sprites (a câmera do cenário deixa de vê-la quando há camada própria).</summary>
    public const uint VisualLayer = 1u << 19;

    private static readonly Shader SpriteShader = new() { Code = Code };

    private ShaderMaterial _material;
    private float _phase;
    private float _breath = GD.Randf();   // cada pessoa respira num tempo diferente
    private static readonly bool FrozenIdle = Core.DevArgs.Has("--accessory-sheet");   // folha de referência: sempre o quadro 0
    private IsoCamera _camera;
    private bool? _female;
    private float _density;
    private Outfit _outfit;
    private bool _hasHair;

    public override void _Ready()
    {
        _material = new ShaderMaterial { Shader = SpriteShader };
        _material.SetShaderParameter("grid", new Vector2(SpriteBaker.Columns, SpriteBaker.Directions));
        _material.SetShaderParameter("extra_layers", (float)SpriteBaker.ExtraLayers);

        AddChild(new MeshInstance3D
        {
            Name = "Quad",
            Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4f,
            Layers = VisualLayer,
            Visible = !Core.DevArgs.Has("--hide-sprites"),   // teste de densidade: só as sombras
        });
        _camera = GetViewport().GetCamera3D() as IsoCamera;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        SyncPerson();
        // Na camada própria (resolução da tela), o sprite tem o tamanho da densidade dele e encaixa
        // no pixel da tela; junto com o cenário, cada pixel do sprite é um pixel da imagem.
        if (RenderPixelsPerMeter > 0)
        {
            _material.SetShaderParameter("texel", 1f / Density);
            _material.SetShaderParameter("render_texel", 1f / RenderPixelsPerMeter);
            _material.SetShaderParameter("snap_scale", SnapScale);
            _material.SetShaderParameter("snap_half", SnapHalf);
        }
        else if (_camera != null)
        {
            _material.SetShaderParameter("texel", _camera.Texel);
            _material.SetShaderParameter("render_texel", _camera.Texel);
            _material.SetShaderParameter("snap_scale", 1f);
            _material.SetShaderParameter("snap_half", Vector2.Zero);
        }
        _material.SetShaderParameter("edge_mode", (int)HumanModel.Edge);

        // Direção: 8 linhas, de 45 em 45 graus (a câmera do jogo não gira).
        var yaw = Mathf.RadToDeg(Person.GlobalRotation.Y);
        var direction = Mathf.PosMod(Mathf.RoundToInt(yaw / SpriteBaker.DirectionStep), SpriteBaker.Directions);
        _material.SetShaderParameter("direction", direction);
        _material.SetShaderParameter("runtime_light", !BakedLight);
        _material.SetShaderParameter("facing_yaw", Mathf.DegToRad(direction * SpriteBaker.DirectionStep));
        _material.SetShaderParameter("toward_sun", TowardSun);

        // Quadro: parado (respiração, colunas 0..3) ou o passo do ciclo de andar. A folha só tem o
        // andar; correndo, o mesmo ciclo passa com a passada mais longa (como no 3D).
        var speed = Person.Speed;
        _breath = (_breath + (float)delta * HumanAnimator.BreathRate / Mathf.Tau) % 1f;
        var frame = FrozenIdle ? 0 : (int)(_breath * SpriteBaker.IdleFrames) % SpriteBaker.IdleFrames;
        if (speed > 0.1f)
        {
            var cycle = Mathf.Lerp(SpriteBaker.CycleMeters, 2.6f, Mathf.SmoothStep(2.4f, 4.8f, speed));
            _phase = (_phase + speed * (float)delta / cycle) % 1f;
            frame = SpriteBaker.WalkColumn + (int)(_phase * SpriteBaker.WalkFrames) % SpriteBaker.WalkFrames;
        }
        _material.SetShaderParameter("frame", frame);
    }

    /// <summary>Acompanha corpo e roupa do dono (o editor de visual troca na hora).</summary>
    private void SyncPerson()
    {
        if (_female != Person.Female || _density != Density)
        {
            _outfit = null;   // as tatuagens dependem do corpo
            _female = Person.Female;
            _density = Density;
            var cell = SpriteBaker.CellFor(Density);
            _material.SetShaderParameter("cell", new Vector2(cell.X, cell.Y));
            _material.SetShaderParameter("feet_row", (float)cell.Z);
            _material.SetShaderParameter("sheet", SpriteBaker.Load(SpriteBaker.SheetPath(Person.Female, Density)));
            _material.SetShaderParameter("extras", SpriteBaker.Load(SpriteBaker.ExtrasPath(Person.Female, Density)));
            var hairPath = SpriteBaker.HairPath(Person.Female, Density);
            _hasHair = hairPath.StartsWith("res://") ? ResourceLoader.Exists(hairPath) : FileAccess.FileExists(hairPath);
            if (_hasHair)
                _material.SetShaderParameter("hair_sheet", SpriteBaker.Load(hairPath));
            _material.SetShaderParameter("hair_styles", (float)SpriteBaker.HairStyles);
        }
        if (!ReferenceEquals(_outfit, Person.Outfit))
        {
            _outfit = Person.Outfit;
            var colors = _outfit.ZoneColors();
            var linear = new Vector3[colors.Length];
            for (var i = 0; i < colors.Length; i++)
            {
                var c = colors[i].SrgbToLinear();
                linear[i] = new Vector3(c.R, c.G, c.B);
            }
            _material.SetShaderParameter("zone_colors", linear);
            _material.SetShaderParameter("zone_skin", System.Array.ConvertAll(_outfit.SkinZones(), s => s ? 1f : 0f));
            _material.SetShaderParameter("accessories", (int)_outfit.Accessories);
            _material.SetShaderParameter("hair_style", _hasHair ? (int)_outfit.HairStyle : 0);
            _material.SetShaderParameter("hair_texture", _outfit.HairStyle switch
            {
                HairStyle.Curly or HairStyle.Afro or HairStyle.Puff or HairStyle.Ringlets => 1,
                HairStyle.Braids => 2,
                HairStyle.Waves => 3,
                _ => 0,
            });
            _material.SetShaderParameter("accessory_colors", System.Array.ConvertAll(_outfit.AccessoryColors, c =>
            {
                var l = c.SrgbToLinear();
                return new Vector3(l.R, l.G, l.B);
            }));
            Tattoos.Apply(_material, _outfit, Person.Female);
            Scalp.Apply(_material, _outfit);
        }
    }
}
