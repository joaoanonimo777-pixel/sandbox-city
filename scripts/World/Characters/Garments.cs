using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Detalhes de roupa pintados pela posição no corpo (como a linha do cabelo em <see cref="Scalp"/>),
/// sem malha própria: gola em V e decote, a frente aberta das peças de cima (camisa aberta, blazer),
/// zíper, bolso e capuz do moletom, pelo do casaco, gravatas, cinto, punho da calça de moletom,
/// meia 7/8 e os calçados (salto, chinelo, bota).
/// A posição é a de repouso do modelo, nos eixos do Blender (x direita, y frente, z cima; chão em 0).
/// </summary>
public static class Garments
{
    /// <summary>
    /// Roupas com malha própria por cima do corpo (make_character.py, objetos "*_Garment_<nome>"):
    /// mais grossas que o corpo ou unindo as pernas. Mesma ordem das camadas da folha *_shells.png.
    /// </summary>
    public static readonly string[] Shells = { "Jacket", "Hoodie", "Fur", "Sweatpants", "SkirtShort", "SkirtLong", "TightShort", "TightLong" };

    /// <summary>Bits (ordem de <see cref="Shells"/>) das malhas de roupa que o visual usa.</summary>
    public static int ShellMask(Outfit o)
    {
        var mask = o.Outer switch
        {
            OuterType.Jacket => 1 << 0,
            OuterType.Hoodie => 1 << 1,
            OuterType.FurCoat => 1 << 2,
            _ => 0,
        };
        if (o.Top == TopType.LongDress)
            return mask | 1 << 5;
        if (o.Top == TopType.TightDress)
            return mask | 1 << 6;
        if (o.Top == TopType.TightLongDress)
            return mask | 1 << 7;
        if (o.Top == TopType.Dress || o.Bottom == BottomType.Skirt)
            return mask | 1 << 4;
        return o.Bottom == BottomType.Sweatpants ? mask | 1 << 3 : mask;
    }

    public static readonly Accessory Hats = Accessory.Hat | Accessory.Cap | Accessory.CapBack | Accessory.TopHat
        | Accessory.Beret | Accessory.CowboyHat;

    /// <summary>
    /// Com chapéu, o penteado é cortado nesta altura (repouso, eixos do Blender): o que fica acima
    /// (o volume do black power, o topete) some embaixo do chapéu; os lados e a nuca continuam.
    /// Todos os chapéus cobrem a cabeça daqui para cima (veja Accessories).
    /// </summary>
    public const float HatHairCut = 1.795f;

    public static bool WearsHat(Outfit o) => (o.Accessories & Hats) != 0;

    public static readonly string ShaderCode = $@"
uniform vec3 g_skin;
uniform int neck_cut = 0;          // 0 gola redonda, 1 V, 2 decote fundo
uniform vec3 inner_color;          // a parte de cima (ou a pele, sem ela): aparece na frente aberta
uniform int outer_type = 0;        // ordem de OuterType
uniform vec3 outer_color;
uniform vec3 trim_color;           // pelo do casaco, cordão do capuz, botão
uniform int tie_type = 0;          // ordem de TieType
uniform vec3 tie_color;
uniform int sweatpants = 0;
uniform vec3 bottom_color;
uniform int belt_on = 0;
uniform vec3 belt_color;
uniform vec3 buckle_color;
uniform int stock_on = 0;          // meia 7/8
uniform vec3 stock_color;
uniform int shoe_type = 0;         // ordem de ShoeType
uniform vec3 shoe_color;

// Ruído fixo por ponto do corpo (pelo do casaco).
float g_hash(vec3 p) {{
    vec3 q = floor(p * 60.0);
    return fract(sin(dot(q, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
}}

// Largura (meia) da abertura da frente da peça de cima nessa altura (0 = fechada).
float outer_opening(float z) {{
    if (outer_type == 1)            // camisa aberta: faixa reta, abrindo na gola
        return 0.03 + max(z - 1.38, 0.0) * 0.3;
    if (outer_type == 5)            // blazer meio fechado: só o V das lapelas, até o botão
        return z > 1.29 ? (z - 1.29) * 0.33 : 0.0;
    if (outer_type == 6)            // blazer aberto
        return 0.045 + max(z - 1.30, 0.0) * 0.18;
    return 0.0;
}}

// Cor da roupa pintada nesse ponto (alfa 0 = fica a cor da zona).
vec4 garment_ink(vec3 p, int zone, bool skin) {{
    bool torso = zone == {(int)BodyZone.Chest} || zone == {(int)BodyZone.Abdomen};
    bool front = p.y > 0.0;
    // Peça de cima: o que fica à mostra embaixo dela (na abertura) e os detalhes de cada uma.
    bool inner_shows = outer_type == 0;
    if (outer_type > 0 && torso) {{
        if (front && abs(p.x) < outer_opening(p.z))
            inner_shows = true;
        else {{
            if (outer_type == 2 && front && abs(p.x) < 0.006)                 // zíper da jaqueta
                return vec4(outer_color * 0.55, 1.0);
            if (outer_type == 3 && front && zone == {(int)BodyZone.Abdomen} && p.z < 1.13 && abs(p.x) < 0.085)
                return vec4(outer_color * 0.78, 1.0);                          // bolso do moletom
            if (outer_type == 3 && front && p.z > 1.40 && p.z < 1.47 && abs(abs(p.x) - 0.028) < 0.006)
                return vec4(trim_color, 1.0);                                  // cordões do capuz
            if (outer_type == 4 && (p.z > 1.47 || (zone == {(int)BodyZone.Abdomen} && p.z < 1.04)))
                return vec4(trim_color, 1.0);                                  // gola e barra de pelo
            if (outer_type == 5 && front && abs(p.x) < 0.012 && abs(p.z - 1.265) < 0.012)
                return vec4(trim_color, 1.0);                                  // botão do blazer
        }}
    }}
    if (outer_type == 3 && zone == {(int)BodyZone.Neck} && p.y < -0.01)
        return vec4(outer_color * 0.8, 1.0);                                   // capuz caído na nuca
    if (outer_type == 4 && zone == {(int)BodyZone.Forearm} && p.z < 0.92)
        return vec4(trim_color, 1.0);                                          // punho de pelo
    if (outer_type == 4 && (torso || zone == {(int)BodyZone.SleeveShort} || zone == {(int)BodyZone.SleeveUpper}
            || zone == {(int)BodyZone.Forearm}) && g_hash(p) < 0.18)
        return vec4(outer_color * 0.82, 1.0);                                  // pelo (manchas)

    if (inner_shows && zone == {(int)BodyZone.Chest} && front) {{
        // Gravata: nó embaixo do queixo e a ponta descendo até a barriga; borboleta só o laço.
        if (tie_type == 1 && ((p.z > 1.44 && p.z < 1.49 && abs(p.x) < 0.016) || (p.z > 1.20 && p.z <= 1.44 && abs(p.x) < 0.011 + (1.44 - p.z) * 0.04)))
            return vec4(p.z > 1.44 ? tie_color * 0.8 : tie_color, 1.0);
        if (tie_type == 2 && p.z > 1.455 && p.z < 1.495 && abs(p.x) < 0.036)
            return vec4(abs(p.x) < 0.01 ? tie_color * 0.7 : tie_color, 1.0);
        // V que desce da base do pescoço (1,50 m); o decote desce mais e abre mais.
        if (neck_cut > 0) {{
            float apex = neck_cut == 1 ? 1.44 : 1.35;
            float half_top = neck_cut == 1 ? 0.045 : 0.066;
            float f = clamp((p.z - apex) / (1.50 - apex), 0.0, 1.0);
            if (p.z > apex && abs(p.x) < half_top * f)
                return vec4(g_skin, 1.0);
        }}
    }}
    if (inner_shows && zone == {(int)BodyZone.Abdomen} && front && tie_type == 1 && p.z > 1.20 && abs(p.x) < 0.011 + (1.44 - p.z) * 0.04)
        return vec4(tie_color, 1.0);
    if (inner_shows && outer_type > 0 && torso)
        return vec4(inner_color, 1.0);

    // Cinto na borda de cima da calça (1,02 m), com a fivela na frente.
    if (zone == {(int)BodyZone.Pelvis} && belt_on == 1 && p.z > 0.975)
        return vec4(p.y > 0.0 && abs(p.x) < 0.024 ? buckle_color : belt_color, 1.0);
    // Calça de moletom: elástico na cintura e punho franzido no tornozelo, um tom mais escuros.
    if (sweatpants == 1 && ((zone == {(int)BodyZone.Pelvis} && p.z > 0.985) || (zone == {(int)BodyZone.Sock} && p.z < 0.13)))
        return vec4(bottom_color * 0.72, 1.0);
    vec3 bare = stock_on == 1 ? stock_color : g_skin;   // pé à mostra (no salto e no chinelo)
    if (zone >= {(int)BodyZone.ThighTop} && zone <= {(int)BodyZone.Sock}) {{
        // Bota até o meio da canela, por cima da calça.
        if (shoe_type == 3 && zone >= {(int)BodyZone.Shin} && p.z < 0.36)
            return vec4(shoe_color, 1.0);
        // Meia 7/8: até um palmo acima do joelho, só na perna à mostra.
        if (stock_on == 1 && skin && p.z < 0.66)
            return vec4(stock_color, 1.0);
    }}
    if (zone == {(int)BodyZone.Foot}) {{
        if (shoe_type == 1) {{
            // Salto: sola, bico e calcanhar fechados; o peito do pé e o tornozelo à mostra.
            bool shoe = p.z < 0.022 || p.y > 0.115 || (p.y < -0.03 && p.z < 0.07);
            if (!shoe)
                return vec4(bare, 1.0);
        }} else if (shoe_type == 2) {{
            // Chinelo: só a sola e a tira por cima dos dedos.
            bool sole = p.z < 0.02 || (p.y > 0.06 && p.y < 0.09 && p.z > 0.034);
            if (!sole)
                return vec4(bare, 1.0);
        }}
    }}
    return vec4(0.0);
}}
";

    public static void Apply(ShaderMaterial material, Outfit outfit)
    {
        var bareLegs = outfit.Bottom is not (BottomType.Pants or BottomType.Sweatpants) ;
        var inner = outfit.Top == TopType.None ? outfit.Skin : outfit.TopColor;
        var closed = outfit.Outer is OuterType.Jacket or OuterType.Hoodie or OuterType.FurCoat;
        material.SetShaderParameter("g_skin", Linear(outfit.Skin));
        material.SetShaderParameter("hair_cut", WearsHat(outfit) ? HatHairCut : 99f);
        material.SetShaderParameter("neck_cut", outfit.Top == TopType.None || closed ? 0 : (int)outfit.Neckline);
        material.SetShaderParameter("inner_color", Linear(inner));
        material.SetShaderParameter("outer_type", (int)outfit.Outer);
        material.SetShaderParameter("outer_color", Linear(outfit.OuterColor));
        material.SetShaderParameter("trim_color", Linear(outfit.Outer switch
        {
            OuterType.FurCoat => outfit.OuterColor.Lerp(new Color("#f4ead8"), 0.65f),
            OuterType.BlazerClosed => outfit.OuterColor.Darkened(0.5f),
            _ => new Color("#f2f2ee"),
        }));
        material.SetShaderParameter("tie_type", (int)outfit.Tie);
        material.SetShaderParameter("tie_color", Linear(outfit.TieColor));
        material.SetShaderParameter("sweatpants", outfit.Bottom == BottomType.Sweatpants ? 1 : 0);
        material.SetShaderParameter("bottom_color", Linear(outfit.BottomColor));
        material.SetShaderParameter("belt_on", outfit.Belt ? 1 : 0);
        material.SetShaderParameter("belt_color", Linear(outfit.BeltColor));
        material.SetShaderParameter("buckle_color", Linear(new Color("#d8dbe0")));
        material.SetShaderParameter("stock_on", outfit.Socks == SockType.ThighHigh && bareLegs ? 1 : 0);
        material.SetShaderParameter("stock_color", Linear(outfit.SockColor));
        material.SetShaderParameter("shoe_type", (int)outfit.Shoes);
        material.SetShaderParameter("shoe_color", Linear(outfit.ShoeColor));
    }

    private static Vector3 Linear(Color c)
    {
        var l = c.SrgbToLinear();
        return new Vector3(l.R, l.G, l.B);
    }
}
