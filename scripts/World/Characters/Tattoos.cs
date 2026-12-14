using System;
using System.Collections.Generic;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>Região do corpo; cada uma recebe no máximo uma tatuagem (índice em <see cref="Outfit.Tattoos"/>).</summary>
public enum TattooRegion { Front, Back, RightArm, LeftArm, RightLeg, LeftLeg, Face, Neck }

/// <summary>Desenhos de tatuagem; cada um pertence a uma região e tem a sua posição (ver <see cref="Tattoos"/>).</summary>
public enum Tattoo
{
    None,
    Skull, YakuzaDragon, ThornFlowers,               // frente
    BackSnake, AngelWings, BackCross,                // costas
    Snake, Rose, Moon,                               // braço direito
    Tombstone, ChineseDragon, Glock, TribalBand,     // braço esquerdo
    ThornRose,                                       // perna direita
    Diamonds,                                        // perna esquerda
    FaceCross, Heart, FaceTribal,                    // rosto
    NeckTribal, ThornCrown, NeckName,                // pescoço
}

/// <summary>
/// Catálogo das tatuagens: o desenho (um PNG em assets/tattoos, em pixel art, 1 pixel do desenho
/// ≈ 1 pixel da tela) e onde ele cai no corpo. A posição é dada no corpo em repouso (eixos do
/// Blender: x = direita do personagem, y = frente, z = cima, em metros antes da escala do modelo)
/// e de dois jeitos:
/// - chapada: projeção num plano (peito, costas, rosto), só nas faces viradas para o lado certo;
/// - em volta: o desenho dá a volta num membro (eixo entre duas juntas), como uma faixa; com
///   'span' menor que 1 ele cobre só parte da volta, centrado no lado 'facing'.
/// O mesmo código de shader (<see cref="ShaderCode"/>) desenha a tatuagem no 3D e nos sprites
/// (a folha de sprite guarda a posição de repouso de cada pixel), então mudar desenho ou posição
/// não exige gerar os sprites de novo.
/// </summary>
public static class Tattoos
{
    public static readonly int RegionCount = Enum.GetValues<TattooRegion>().Length;

    /// <summary>Juntas do corpo em repouso (eixos do Blender), de um esqueleto masculino ou feminino.</summary>
    public sealed class Joints
    {
        public Vector3 NeckBase, HeadBase, ShoulderR, ShoulderL, ElbowR, ElbowL, WristR, WristL,
            HipR, HipL, KneeR, KneeL, AnkleR, AnkleL;
    }

    public abstract record Placement(int Zones);
    /// <summary>Chapada: Top = meio da borda de cima do desenho; o tamanho sai do PNG (1 pixel = 1 pixel).</summary>
    public sealed record Flat(Func<Joints, Vector3> Top, Vector3 Facing, int Zones) : Placement(Zones);
    /// <summary>
    /// Em volta de um membro (eixo Start -> End), começando em From (fração do eixo). Radius é o raio
    /// do membro: dá quanto da volta o desenho cobre (1 pixel = 1 pixel) e corta o que estiver longe
    /// do eixo (o outro braço ou a outra perna, que têm a mesma zona). Wrap: dá a volta inteira.
    /// </summary>
    public sealed record Around(Func<Joints, Vector3> Start, Func<Joints, Vector3> End, Vector3 Facing,
        float Radius, float From, int Zones, bool Wrap = false) : Placement(Zones);

    public sealed record Design(Tattoo Id, TattooRegion Region, string Name, string File, Placement Where);

    private static int Z(params BodyZone[] zones)
    {
        var mask = 0;
        foreach (var z in zones)
            mask |= 1 << (int)z;
        return mask;
    }

    private static readonly Vector3 Front = new(0, 1, 0), Back = new(0, -1, 0), Right = new(1, 0, 0), Left = new(-1, 0, 0);
    private static readonly int Torso = Z(BodyZone.Chest), TorsoLow = Z(BodyZone.Chest, BodyZone.Abdomen);
    private static readonly int UpperArm = Z(BodyZone.SleeveShort, BodyZone.SleeveUpper);
    private static readonly int WholeArm = Z(BodyZone.SleeveShort, BodyZone.SleeveUpper, BodyZone.Forearm);
    private static readonly int Thigh = Z(BodyZone.ThighTop, BodyZone.ThighMid, BodyZone.ThighLow);

    // 1 pixel do desenho = 1 pixel do sprite (34 px/m, modelo em escala 1,25): 0,0235 m na horizontal.
    // Na vertical o sprite conta as linhas de pixel (o peito inclinado não estica nem achata o desenho);
    // PixelHeight só vale para o 3D e para medir o desenho no corpo.
    public static readonly float PixelWidth = 1f / (SpriteBaker.PixelsPerMeter * 1.25f), PixelHeight = 0.031f;

    /// <summary>Deslocamento lateral em pixels (0 = no meio do corpo; desenho de largura par: use ,5).</summary>
    private static Vector3 Px(float columns, float z) => new(columns * PixelWidth, 0, z);

    public static readonly Design[] All =
    {
        // Frente (peito)
        new(Tattoo.Skull, TattooRegion.Front, "Caveira", "skull",
            new Flat(j => j.NeckBase + Px(0, -0.03f), Front, TorsoLow)),
        new(Tattoo.YakuzaDragon, TattooRegion.Front, "Dragão (peito e ombro)", "yakuza_dragon",
            new Flat(j => j.NeckBase + Px(-6.5f, 0.06f), Front, Torso | UpperArm)),
        new(Tattoo.ThornFlowers, TattooRegion.Front, "Flores e espinhos", "thorn_flowers",
            new Flat(j => j.NeckBase + Px(0, -0.035f), Front, TorsoLow)),
        // Costas
        new(Tattoo.BackSnake, TattooRegion.Back, "Cobra grande", "back_snake",
            new Flat(j => j.NeckBase + Px(0.5f, -0.04f), Back, TorsoLow)),
        new(Tattoo.AngelWings, TattooRegion.Back, "Asas de anjo", "angel_wings",
            new Flat(j => j.NeckBase + Px(0, -0.015f), Back, Torso)),
        new(Tattoo.BackCross, TattooRegion.Back, "Cruz", "back_cross",
            new Flat(j => j.NeckBase + Px(0, -0.04f), Back, TorsoLow)),
        // Braço direito
        new(Tattoo.Snake, TattooRegion.RightArm, "Cobra (bíceps)", "snake",
            new Around(j => j.ShoulderR, j => j.ElbowR, Right, 0.052f, 0.1f, UpperArm)),
        new(Tattoo.Rose, TattooRegion.RightArm, "Rosa (antebraço)", "rose",
            new Around(j => j.ElbowR, j => j.WristR, Right, 0.044f, 0.08f, Z(BodyZone.Forearm))),
        new(Tattoo.Moon, TattooRegion.RightArm, "Lua (ombro)", "moon",
            new Around(j => j.ShoulderR, j => j.ElbowR, Right, 0.052f, 0f, UpperArm)),
        // Braço esquerdo
        new(Tattoo.Tombstone, TattooRegion.LeftArm, "Lápide (bíceps)", "tombstone",
            new Around(j => j.ShoulderL, j => j.ElbowL, Left, 0.052f, 0.2f, UpperArm)),
        new(Tattoo.ChineseDragon, TattooRegion.LeftArm, "Dragão chinês (em volta)", "chinese_dragon",
            new Around(j => j.ShoulderL, j => j.WristL, Left, 0.05f, 0.02f, WholeArm, Wrap: true)),
        new(Tattoo.Glock, TattooRegion.LeftArm, "Pistola (bíceps)", "glock",
            new Around(j => j.ShoulderL, j => j.ElbowL, Left, 0.052f, 0.3f, UpperArm)),
        new(Tattoo.TribalBand, TattooRegion.LeftArm, "Faixa tribal (bíceps)", "tribal_band",
            new Around(j => j.ShoulderL, j => j.ElbowL, Left, 0.052f, 0.4f, UpperArm, Wrap: true)),
        // Pernas
        new(Tattoo.ThornRose, TattooRegion.RightLeg, "Rosa de espinhos (canela)", "thorn_rose",
            new Around(j => j.KneeR, j => j.AnkleR, new Vector3(0.3f, 1, 0), 0.06f, 0.4f, Z(BodyZone.Shin, BodyZone.Sock))),
        new(Tattoo.Diamonds, TattooRegion.LeftLeg, "Losangos (coxa)", "diamonds",
            new Around(j => j.HipL, j => j.KneeL, new Vector3(-0.3f, 1, 0), 0.09f, 0.3f, Thigh)),
        // Rosto (cabeça de 9 pixels de largura vista de frente)
        new(Tattoo.FaceCross, TattooRegion.Face, "Cruz (bochecha)", "face_cross",
            new Flat(j => j.HeadBase + Px(2, 0.13f), Front, Z(BodyZone.Head))),
        new(Tattoo.Heart, TattooRegion.Face, "Coração (olho)", "heart",
            new Flat(j => j.HeadBase + Px(2, 0.155f), Front, Z(BodyZone.Head))),
        new(Tattoo.FaceTribal, TattooRegion.Face, "Tribal (olho esq.)", "face_tribal",
            new Flat(j => j.HeadBase + Px(-2, 0.19f), Front, Z(BodyZone.Head))),
        // Pescoço
        new(Tattoo.NeckTribal, TattooRegion.Neck, "Faixa tribal", "neck_tribal",
            new Around(j => j.HeadBase, j => j.NeckBase, Front, 0.055f, 0f, Z(BodyZone.Neck), Wrap: true)),
        new(Tattoo.ThornCrown, TattooRegion.Neck, "Coroa de espinhos", "thorn_crown",
            new Around(j => j.HeadBase, j => j.NeckBase, Front, 0.055f, 0.3f, Z(BodyZone.Neck), Wrap: true)),
        new(Tattoo.NeckName, TattooRegion.Neck, "Nome (vertical)", "neck_name",
            new Around(j => j.HeadBase, j => j.NeckBase, Right, 0.055f, 0f, Z(BodyZone.Neck))),
    };

    public static Design Get(Tattoo id) => Array.Find(All, d => d.Id == id);

    // ----------------------------------------------------------------- pelos faciais

    /// <summary>
    /// Barba e bigode: pintados como tatuagem (mesmo shader, 1 pixel = 1 pixel), mas na cor do cabelo
    /// e por cima da roupa (a barba longa cai sobre a camiseta). O PNG é em cinza: 128 = a cor do
    /// cabelo, mais escuro ou mais claro = sombra e brilho. Ficam em volta do eixo da cabeça: a
    /// coluna 10 do desenho é o meio do rosto e cada coluna é 1 pixel da volta; a linha 0 fica na
    /// altura da sobrancelha, os olhos na 2, o bigode na 4, a boca na 5, o queixo na 6, e dali para
    /// baixo a barba cai sobre o pescoço e o peito.
    /// </summary>
    public static readonly (FacialHair Id, string Name, string File, int Zones)[] Beards =
    {
        (FacialHair.Stubble, "Barba por fazer", "beard_stubble", Z(BodyZone.Head)),
        (FacialHair.Sideburns, "Costeletas", "beard_sideburns", Z(BodyZone.Head)),
        (FacialHair.PetitGoatee, "Cavanhaque pequeno", "beard_petit_goatee", Z(BodyZone.Head)),
        (FacialHair.Handlebar, "Bigode guidão", "beard_handlebar", Z(BodyZone.Head)),
        (FacialHair.Anchor, "Âncora", "beard_anchor", Z(BodyZone.Head, BodyZone.Neck)),
        (FacialHair.BoxedBeard, "Barba curta", "beard_boxed", Z(BodyZone.Head, BodyZone.Neck)),
        (FacialHair.FullBeard, "Barba cheia", "beard_full", Z(BodyZone.Head, BodyZone.Neck, BodyZone.Chest)),
        (FacialHair.Bandholz, "Barba longa", "beard_long", Z(BodyZone.Head, BodyZone.Neck, BodyZone.Chest)),
        (FacialHair.Chevron, "Bigode cheio", "beard_chevron", Z(BodyZone.Head)),
        (FacialHair.Horseshoe, "Bigode ferradura", "beard_horseshoe", Z(BodyZone.Head, BodyZone.Neck)),
        (FacialHair.Pencil, "Bigode fino", "beard_pencil", Z(BodyZone.Head)),
    };

    /// <summary>Posições no shader: uma por região de tatuagem, a barba e, por último, o óculos.</summary>
    public static readonly int Slots = RegionCount + 2;
    public static readonly int GlassesSlot = RegionCount + 1;

    /// <summary>
    /// Óculos nos sprites: desenho pixel a pixel em volta da cabeça, como a barba. Os cinzas são códigos
    /// (ver glasses_ink no SpritePerson): armação, reflexo da lente, sombra e pele em meio-tom.
    /// </summary>
    public const string GlassesDark = "glasses_dark", GlassesClear = "glasses_clear";

    /// <summary>Desenhos de uma região (para o editor e o sorteio).</summary>
    public static Design[] Of(TattooRegion region) => Array.FindAll(All, d => d.Region == region);

    // ----------------------------------------------------------------- atlas

    private static ImageTexture _atlas;
    private static readonly Dictionary<string, Rect2> Rects = new();      // por arquivo
    private static readonly Dictionary<string, Vector2I> Pixels = new();

    /// <summary>Todos os PNGs lado a lado numa textura (cada desenho no seu tamanho).</summary>
    public static ImageTexture Atlas
    {
        get
        {
            if (_atlas != null)
                return _atlas;
            var images = new List<(string, Image)>();
            int width = 0, height = 1;
            var files = new List<string>(Array.ConvertAll(All, d => d.File));
            files.AddRange(Array.ConvertAll(Beards, b => b.File));
            files.Add(GlassesDark);
            files.Add(GlassesClear);
            foreach (var file in files)
            {
                var path = $"res://assets/tattoos/{file}.png";
                if (!ResourceLoader.Exists(path))
                    continue;
                var image = GD.Load<Texture2D>(path).GetImage();
                image.Decompress();
                image.Convert(Image.Format.Rgba8);
                images.Add((file, image));
                width += image.GetWidth() + 1;
                height = Math.Max(height, image.GetHeight());
            }
            var atlas = Image.CreateEmpty(Math.Max(width, 1), height, false, Image.Format.Rgba8);
            var x = 0;
            foreach (var (id, image) in images)
            {
                atlas.BlitRect(image, new Rect2I(Vector2I.Zero, image.GetSize()), new Vector2I(x, 0));
                Pixels[id] = image.GetSize();
                Rects[id] = new Rect2((float)x / atlas.GetWidth(), 0, (float)image.GetWidth() / atlas.GetWidth(),
                    (float)image.GetHeight() / height);
                x += image.GetWidth() + 1;
            }
            return _atlas = ImageTexture.CreateFromImage(atlas);
        }
    }

    // ----------------------------------------------------------------- juntas

    private static readonly Dictionary<bool, Joints> JointsByBody = new();

    /// <summary>Lê as juntas do esqueleto (em repouso) de um corpo; chamado ao carregar o modelo.</summary>
    public static Joints Register(bool female, Skeleton3D skeleton)
    {
        if (JointsByBody.TryGetValue(female, out var cached))
            return cached;
        // Esqueleto: x direita, y cima, z para trás  ->  Blender: x direita, y frente, z cima.
        Vector3 P(string bone)
        {
            var o = skeleton.GetBoneGlobalRest(skeleton.FindBone(bone)).Origin;
            return new Vector3(o.X, -o.Z, o.Y);
        }
        return JointsByBody[female] = new Joints
        {
            NeckBase = P("Neck"), HeadBase = P("Head"),
            ShoulderR = P("UpperArm.R"), ShoulderL = P("UpperArm.L"),
            ElbowR = P("LowerArm.R"), ElbowL = P("LowerArm.L"),
            WristR = P("Hand.R"), WristL = P("Hand.L"),
            HipR = P("UpperLeg.R"), HipL = P("UpperLeg.L"),
            KneeR = P("LowerLeg.R"), KneeL = P("LowerLeg.L"),
            AnkleR = P("Foot.R"), AnkleL = P("Foot.L"),
        };
    }

    /// <summary>Juntas do corpo; sem modelo carregado (modo sprite), lê uma vez o esqueleto do .glb.</summary>
    private static Joints JointsOf(bool female)
    {
        if (JointsByBody.TryGetValue(female, out var joints))
            return joints;
        var path = female ? "res://assets/characters/female.glb" : "res://assets/characters/male.glb";
        var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        joints = Register(female, (Skeleton3D)model.FindChildren("*", nameof(Skeleton3D), owned: false)[0]);
        model.Free();
        return joints;
    }

    // ----------------------------------------------------------------- shader

    /// <summary>
    /// Uniforms e a função tattoo_ink(posição de repouso, normal, zona, uv do quadro) → cor e alfa da
    /// tinta. A normal e a posição vêm nos eixos do Blender. Nos sprites (TATTOO_ROWS definido, com
    /// tattoo_rest_above(uv, linhas) → posição de repouso do pixel acima e alfa), a linha do desenho
    /// é contada em pixels a partir da borda de cima: 1 pixel do desenho = 1 pixel do sprite.
    /// </summary>
    public static readonly string ShaderCode = $@"
uniform sampler2D tattoo_atlas : source_color, filter_nearest;
uniform int tat_kind[{Slots}];      // 0 = nada, 1 = chapada, 2 = em volta
uniform int tat_zones[{Slots}];
uniform int tat_over[{Slots}];         // 1 = aparece também por cima da roupa (barba)
uniform int tat_screen[{Slots}];       // 1 = borda de cima numa linha da tela (sprites), na altura de tat_anchor
uniform vec3 tat_anchor[{Slots}];
uniform vec4 tat_tint[{Slots}];        // a = 1: desenho em cinza tingido com rgb (128 = a própria cor)
uniform vec3 tat_origin[{Slots}];   // meio da borda de cima (chapada) ou começo do eixo (em volta)
uniform vec3 tat_facing[{Slots}];
uniform vec3 tat_down[{Slots}];
uniform vec4 tat_size[{Slots}];     // chapada: largura, altura; em volta: fração da volta, comprimento, de, até
uniform float tat_radius[{Slots}];  // em volta: longe disso do eixo já é outro membro
uniform float tat_rows[{Slots}];    // altura do desenho em pixels
uniform vec4 tat_rect[{Slots}];     // onde está o desenho no atlas

vec4 tattoo_ink_in(vec3 p, vec3 n, int zone, vec2 quad_uv, bool skin, int first, int last) {{
    vec4 ink = vec4(0.0);
    for (int r = first; r < last; r++) {{
        int kind = tat_kind[r];
        if (kind == 0 || ((tat_zones[r] >> zone) & 1) == 0 || (!skin && tat_over[r] == 0))
            continue;
        vec3 q = p - tat_origin[r];
        vec3 f = tat_facing[r];
        vec3 d = tat_down[r];
        vec3 side = cross(f, d);              // direita de quem olha a tatuagem de frente
        vec4 s = tat_size[r];
        float along = dot(q, d);              // para baixo, a partir da borda de cima (ou do começo do eixo)
        float top = kind == 1 ? 0.0 : s.z * s.y;
        vec2 uv;
        if (kind == 1) {{
            if (dot(n, f) < 0.25)
                continue;
            uv = vec2(dot(q, side) / s.x + 0.5, along / s.y);
        }} else {{
            vec3 radial = q - d * along;
            if (length(radial) > tat_radius[r])
                continue;
            float angle = atan(dot(radial, side), dot(radial, f));
            // Barba: distância de verdade em volta da cabeça (ângulo × raio do próprio ponto), em metros;
            // assim o rosto e o peito embaixo do queixo ficam na mesma escala de 1 pixel = 1 pixel.
            float across = tat_screen[r] == 1 ? angle * length(radial) / s.x : angle / 6.2831853 / s.x;
            if (tat_screen[r] == 1 && abs(angle) > 1.6)
                continue;   // barba só na frente e nos lados (nada na nuca)
            uv = vec2(across + 0.5, (along / s.y - s.z) / (s.w - s.z));
        }}
        bool screen = false;
#ifdef TATTOO_ROWS
        // Barba: a borda de cima é uma linha da tela (a altura de um ponto fixo do rosto), não uma
        // altura no corpo; assim as laterais da cabeça (orelha, cabelo) não confundem a contagem.
        screen = tat_screen[r] == 1;
        float top_line = screen ? tattoo_screen_row(tat_anchor[r]) : 0.0;
        if (screen && tattoo_screen_row(p) < top_line)
            continue;
#endif
        if ((!screen && along < top) || uv.x < 0.0 || uv.x >= 1.0)
            continue;
#ifdef TATTOO_ROWS
        // Quantas linhas de pixel há entre este e a borda de cima, subindo pela mesma coluna.
        float rows = 0.0;
        bool reached_top = false;   // a contagem chegou na linha de cima (e não em outra parte do corpo)
        for (int i = 1; i <= 24; i++) {{
            vec4 a = tattoo_rest_above(quad_uv, i);
            if (a.a < 0.5)
                break;
            vec3 qa = a.xyz - tat_origin[r];
            float va = dot(qa, d);
            bool past_top = screen ? tattoo_screen_row(a.xyz) < top_line : va < top;
            reached_top = past_top;
            if (past_top || (kind == 2 && length(qa - d * va) > tat_radius[r]))
                break;
            rows += 1.0;
        }}
        if (screen && !reached_top)
            continue;
        uv.y = (rows + 0.5) / tat_rows[r];
#endif
        if (uv.y < 0.0 || uv.y >= 1.0)
            continue;
        vec4 c = texture(tattoo_atlas, tat_rect[r].xy + uv * tat_rect[r].zw);
        if (tat_tint[r].a > 0.5)
            c.rgb = tat_tint[r].rgb * (c.r / 0.2158);   // cinza 128 (0,2158 em linear) = a própria cor
        if (c.a > 0.5)
            ink = c;
    }}
    return ink;
}}

vec4 tattoo_ink(vec3 p, vec3 n, int zone, vec2 quad_uv, bool skin) {{
    return tattoo_ink_in(p, n, zone, quad_uv, skin, 0, {GlassesSlot});
}}

// Óculos (sprites): o cinza cru do desenho, que é o código do pixel (alfa 0 = nada).
vec4 glasses_ink(vec3 p, vec3 n, int zone, vec2 quad_uv) {{
    return tattoo_ink_in(p, n, zone, quad_uv, true, {GlassesSlot}, {Slots});
}}
";

    /// <summary>Barba: em volta do eixo da cabeça, com a linha 0 do desenho na altura da sobrancelha.</summary>
    private static readonly Around BeardPlacement = new(
        j => j.HeadBase + new Vector3(0, -0.04f, 0.30f), j => j.HeadBase + new Vector3(0, -0.04f, -0.30f), Front,
        0.13f, (0.30f - 0.225f) / 0.60f, 0);

    /// <summary>Passa ao material as tatuagens e a barba do visual, posicionadas no corpo dado.</summary>
    public static void Apply(ShaderMaterial material, Outfit outfit, bool female)
    {
        var atlas = Atlas;
        var joints = JointsOf(female);
        var n = Slots;
        var kind = new int[n];
        var zones = new int[n];
        var over = new int[n];
        var screenTop = new int[n];
        var anchor = new Vector3[n];
        var tint = new Vector4[n];
        var origin = new Vector3[n];
        var facing = new Vector3[n];
        var down = new Vector3[n];
        var size = new Vector4[n];
        var radius = new float[n];
        var rows = new float[n];
        var rect = new Vector4[n];
        for (var r = 0; r < n; r++)
        {
            facing[r] = Front;
            down[r] = new Vector3(0, 0, -1);
            rows[r] = 1;
        }

        void Fill(int r, string file, Placement where)
        {
            if (joints == null || !Rects.TryGetValue(file, out var box))
                return;
            var pixels = Pixels[file];
            zones[r] = where.Zones;
            rows[r] = pixels.Y;
            rect[r] = new Vector4(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y);
            var width = pixels.X * PixelWidth;
            var height = pixels.Y * PixelHeight;
            switch (where)
            {
                case Flat flat:
                    kind[r] = 1;
                    origin[r] = flat.Top(joints);
                    facing[r] = flat.Facing;
                    size[r] = new Vector4(width, height, 0, 0);
                    break;
                case Around around:
                    kind[r] = 2;
                    var start = around.Start(joints);
                    var axis = around.End(joints) - start;
                    var d = axis.Normalized();
                    origin[r] = start;
                    down[r] = d;
                    facing[r] = (around.Facing - d * around.Facing.Dot(d)).Normalized();
                    var span = around.Wrap ? 1f : Math.Min(1f, width / (Mathf.Tau * around.Radius));
                    size[r] = new Vector4(span, axis.Length(), around.From, around.From + height / axis.Length());
                    radius[r] = around.Radius * 1.7f;
                    break;
            }
        }

        for (var r = 0; r < RegionCount; r++)
        {
            var id = r < outfit.Tattoos.Length ? outfit.Tattoos[r] : Tattoo.None;
            if (id != Tattoo.None && Get(id) is { } design)
                Fill(r, design.File, design.Where);
        }
        var beard = Array.Find(Beards, b => b.Id == outfit.Beard);
        if (outfit.Beard != FacialHair.None && beard.File != null)
        {
            Fill(RegionCount, beard.File, BeardPlacement with { Zones = beard.Zones });
            over[RegionCount] = 1;
            screenTop[RegionCount] = 1;
            size[RegionCount].X = Pixels[beard.File].X * PixelWidth;   // largura em metros (ver tattoo_ink)
            anchor[RegionCount] = joints.HeadBase + new Vector3(0, 0.11f, 0.225f);   // frente do rosto, na sobrancelha
            var c = outfit.BeardColor.SrgbToLinear();
            tint[RegionCount] = new Vector4(c.R, c.G, c.B, 1);
        }

        if (outfit.Accessories.HasFlag(Accessory.Sunglasses))
        {
            var g = GlassesSlot;
            var file = outfit.ClearLenses ? GlassesClear : GlassesDark;
            Fill(g, file, BeardPlacement with { Zones = Z(BodyZone.Head) });
            over[g] = 1;
            screenTop[g] = 1;
            if (Pixels.TryGetValue(file, out var px))
                size[g].X = px.X * PixelWidth;
            anchor[g] = joints.HeadBase + new Vector3(0, 0.11f, 0.225f);
        }

        material.SetShaderParameter("tattoo_atlas", atlas);
        material.SetShaderParameter("tat_kind", kind);
        material.SetShaderParameter("tat_zones", zones);
        material.SetShaderParameter("tat_over", over);
        material.SetShaderParameter("tat_screen", screenTop);
        material.SetShaderParameter("tat_anchor", anchor);
        material.SetShaderParameter("tat_tint", tint);
        material.SetShaderParameter("tat_origin", origin);
        material.SetShaderParameter("tat_facing", facing);
        material.SetShaderParameter("tat_down", down);
        material.SetShaderParameter("tat_size", size);
        material.SetShaderParameter("tat_radius", radius);
        material.SetShaderParameter("tat_rows", rows);
        material.SetShaderParameter("tat_rect", rect);
    }
}
