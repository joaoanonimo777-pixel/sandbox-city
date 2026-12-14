using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Gera as folhas de sprite dos personagens a partir do manequim 3D (teste de personagens 2D).
/// Rodar: godot --path . -- --bake-sprites   (grava assets/characters/sprites/*.png e fecha).
/// Só as correntes (desenhadas pixel a pixel, veja ChainArt): -- --bake-sprites --chains-only.
///
/// Cada folha tem 8 linhas (direções, de 45 em 45 graus, com a câmera do jogo) e 12 colunas
/// (4 quadros de respiração parado + 8 do ciclo de andar). Cada quadro é renderizado 8x maior e
/// reduzido por maioria: o pixel final fica com a zona do corpo que mais aparece no bloco 8x8, e
/// um membro fino continua inteiro em vez de virar pixels soltos (como acontece ao renderizar
/// direto na resolução baixa).
///
/// Folha do corpo (*_walk.png): R = zona × 8 (a roupa vem da paleta, como no 3D), G = faixa de luz
/// (0, 100 = meio-tom, 200 = luz), B = 255 na dobra (atrás de outra parte do corpo: o jogo
/// escurece um tom), A = opaco.
///
/// Folha de extras (*_extras.png): as mesmas células, em <see cref="ExtraLayers"/> camadas
/// empilhadas na vertical (cada uma com as 8 direções):
/// - camadas 0..10, um acessório cada (ordem de <see cref="Accessories.All"/>), renderizado com o
///   corpo na frente dele (o que fica atrás do corpo some): R = 255, G = faixa de luz, B = peça
///   (0 cor do acessório, 80 mostrador prateado, 160 brasa, 240 lente dos óculos);
/// - camada 11: posição de repouso do corpo em cada pixel (eixos do Blender; R, G, B = x, y, z em
///   <see cref="SurfaceMin"/> + valor × <see cref="SurfaceRange"/>); camada 12: a normal (×0,5 + 0,5).
///   O jogo projeta as tatuagens com isso (<see cref="Tattoos"/>), igual ao 3D.
/// </summary>
public partial class SpriteBaker : Node
{
    // Densidade das folhas (pixels por metro). "--bake-sprites --sprite-ppm=44" gera folhas com mais
    // pixels por metro (em sprites/ppm44); o jogo escolhe a densidade do personagem na hora
    // (SpritePerson.Density). "--sprite-dir=pasta" guarda as folhas numa pasta fora do projeto.
    public static readonly float PixelsPerMeter =
        float.TryParse(Core.DevArgs.Value("--sprite-ppm"), System.Globalization.CultureInfo.InvariantCulture, out var ppm) ? ppm : 34f;
    private static readonly string Dir = Core.DevArgs.Value("--sprite-dir");
    public static readonly int CellWidth = CellFor(PixelsPerMeter).X;
    public static readonly int CellHeight = CellFor(PixelsPerMeter).Y;
    public static readonly int FeetRow = CellFor(PixelsPerMeter).Z;         // linha do pé no quadro (âncora do sprite); 16 px abaixo
                                            // para o pé da passada e o calcanhar não saírem do quadro
    /// <summary>Direções da folha (8; "--directions=16" gera e usa 16, para teste).</summary>
    public static readonly int Directions = int.TryParse(Core.DevArgs.Value("--directions"), out var dirs) ? dirs : 8;
    public static float DirectionStep => 360f / Directions;
    public const int IdleFrames = 4;        // parado: um ciclo de respiração
    public const int WalkFrames = 8;
    public const int WalkColumn = IdleFrames;
    public const int Columns = IdleFrames + WalkFrames;
    public const float WalkSpeed = 1.4f;
    public const float CycleMeters = 1.3f;  // um ciclo (dois passos) andando, igual ao HumanAnimator

    public static readonly int AccessoryLayers = Accessories.All.Length;
    public static readonly int SurfaceLayer = AccessoryLayers;  // posição; a seguinte é a normal
    public static readonly int ExtraLayers = AccessoryLayers + 2;
    public static readonly Vector3 SurfaceMin = new(-0.8f, -0.4f, 0f), SurfaceRange = new(1.6f, 0.8f, 2f);

    private const int Super = 8;            // renderiza 8x maior e reduz
    private const float CameraYaw = 45f, CameraPitch = -40f;

    // Faixas de luz um pouco exageradas em relação ao 3D: mais meio-tom e mais sombra.
    private const string BandCode = @"
uniform vec3 toward_sun;
varying vec3 wnormal;
float light_band() {
    float ndl = dot(normalize(wnormal), toward_sun);
    return ndl > 0.5 ? 1.0 : (ndl > 0.08 ? 0.5 : 0.0);
}
";

    private static readonly string BodyShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;
const int ZONE_MAX = " + (CharacterMaterial.ZoneCount - 1) + @";
" + BandCode + @"
// Distância até a câmera, guardada em B para achar as dobras (o que fica atrás de outra parte).
const float DEPTH_NEAR = 18.5;
const float DEPTH_RANGE = 3.0;

void vertex() {
    wnormal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}

void fragment() {
    // Zonas (BodyZone): 0..ZONE_MAX.
    int zone = clamp(int(round(COLOR.r * 32.0)), 0, ZONE_MAX);
    float depth = clamp((-VERTEX.z - DEPTH_NEAR) / DEPTH_RANGE, 0.0, 1.0);
    ALBEDO = vec3(float(zone) / float(ZONE_MAX), light_band(), depth);
}
";

    // Corpo nas camadas de acessório: só tapa (preto); o acessório sai em vermelho = 1.
    private const string OccluderShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;
void fragment() { ALBEDO = vec3(0.0); }
";

    private const string AccessoryShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
" + BandCode + @"
uniform float part = 0.0;
void vertex() {
    wnormal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}
void fragment() {
    ALBEDO = vec3(1.0, light_band(), part / 4.0);
}
";

    // Superfície: a posição de repouso (what = 0) ou a normal (what = 1) de cada ponto, nos eixos
    // do Blender. Sai pré-convertida para que o byte salvo (em sRGB) seja o valor direto.
    private static readonly string SurfaceShaderCode = $@"
shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;
uniform int what = 0;
varying vec3 rest;
varying vec3 mnormal;

void vertex() {{
    rest = vec3(UV.x, UV2.x, 1.0 - UV.y);
    mnormal = NORMAL;
}}

vec3 to_linear(vec3 c) {{
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}}

void fragment() {{
    vec3 n = normalize(mnormal);
    vec3 e = what == 0
        ? (rest - vec3(-0.8, -0.4, 0.0)) / vec3(1.6, 0.8, 2.0)   // = SurfaceMin, SurfaceRange
        : vec3(n.x, -n.z, n.y) * 0.5 + 0.5;
    ALBEDO = to_linear(clamp(e, 0.0, 1.0));
}}
";

    // Penteado embaixo do chapéu: corta acima de Garments.HatHairCut e mostra também o lado de dentro
    // (pelo corte se vê o cabelo do outro lado, não um buraco).
    private static readonly string HatHairShaderCode = SurfaceShaderCode
        .Replace("cull_back", "cull_disabled")
        .Replace("void fragment() {", "void fragment() {\n    if (rest.z > " + Garments.HatHairCut.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") discard;")
        .Replace("vec3 n = normalize(mnormal);", "vec3 n = normalize(mnormal) * (FRONT_FACING ? 1.0 : -1.0);");

    private enum Layer { Body, Accessory, Surface, Hair, Shell, HatHair }

    /// <summary>Penteados na folha de cabelo (HairStyle sem o None).</summary>
    public static readonly int HairStyles = Enum.GetValues<HairStyle>().Length - 1;

    /// <summary>Quadro (largura, altura, linha do pé) das folhas numa densidade: 48 x 96 a 34 px/m.</summary>
    public static Vector3I CellFor(float ppm)
    {
        var d = ppm / 34f;
        return new Vector3I(2 * Mathf.RoundToInt(24 * d), Mathf.RoundToInt(96 * d), Mathf.RoundToInt(80 * d));
    }

    public static string SheetPath(bool female, float ppm) => $"{Folder(ppm)}/{(female ? "female" : "male")}_walk.png";

    public static string ExtrasPath(bool female, float ppm) => $"{Folder(ppm)}/{(female ? "female" : "male")}_extras.png";

    /// <summary>
    /// Folha dos penteados (*_hair.png): as mesmas células, um penteado depois do outro (cada um com as
    /// direções), renderizados com o corpo na frente (o que fica atrás dele some). RGB = normal do
    /// cabelo no pixel (×0,5 + 0,5, eixos do Blender, para a luz em faixas), A = 255 onde há cabelo.
    /// </summary>
    public static string HairPath(bool female, float ppm) => $"{Folder(ppm)}/{(female ? "female" : "male")}_hair.png";

    /// <summary>Os mesmos penteados, cortados embaixo do chapéu (Garments.HatHairCut).</summary>
    public static string HatHairPath(bool female, float ppm) => $"{Folder(ppm)}/{(female ? "female" : "male")}_hair_hat.png";

    /// <summary>
    /// Roupas com volume (*_shells.png): uma camada por malha de Garments.Shells, as mesmas células,
    /// do corpo junto com a malha da roupa, como a folha do corpo (zona, faixa de luz, dobra). O
    /// jogo usa o pixel dela onde a folha do corpo não tem nada: a roupa fica mais larga que o corpo
    /// e a saia une as pernas; dentro do corpo, a roupa continua pintada pelas zonas.
    /// </summary>
    public static string ShellsPath(bool female, float ppm) => $"{Folder(ppm)}/{(female ? "female" : "male")}_shells.png";

    public static readonly int ShellLayers = Garments.Shells.Length;

    private static string Folder(float ppm) =>
        Dir != null && Mathf.IsEqualApprox(ppm, PixelsPerMeter) ? Dir
        : Mathf.IsEqualApprox(ppm, 34f) ? "res://assets/characters/sprites"
        : $"res://assets/characters/sprites/ppm{ppm:0}";

    /// <summary>Carrega uma folha (do projeto ou, no teste de densidade, de uma pasta qualquer).</summary>
    public static Texture2D Load(string path)
    {
        if (path.StartsWith("res://"))
            return GD.Load<Texture2D>(path);
        if (!Loaded.TryGetValue(path, out var texture))
            Loaded[path] = texture = ImageTexture.CreateFromImage(Image.LoadFromFile(path));
        return texture;
    }

    private static readonly Dictionary<string, Texture2D> Loaded = new();

    private static Vector3 TowardSun => Basis.FromEuler(Game.SunRotationDegrees * (Mathf.Pi / 180f)).Z;

    public override void _Ready() => Callable.From(() => { _ = Bake(); }).CallDeferred();

    private async Task Bake()
    {
        try
        {
            await BakeAll();
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SpriteBaker] erro: {e}");
        }
        GetTree().Quit();
    }

    private async Task BakeAll()
    {
        // --chains-only: refaz só as camadas das correntes dentro da folha de extras que já existe.
        // --only=Hat,Cap: refaz só essas camadas de acessório ("Shells": a folha das roupas com
        // volume; "HatHair": a dos penteados embaixo do chapéu).
        var only = Core.DevArgs.Value("--only")?.Split(',');
        if (Core.DevArgs.Has("--chains-only") || only != null)
        {
            foreach (var female in new[] { false, true })
            {
                if (only != null && only.Contains("Shells"))
                    Save(await BakeStack(female, Layer.Shell, ShellLayers), ShellsPath(female, PixelsPerMeter));
                if (only != null && only.Contains("HatHair"))
                    Save(await BakeStack(female, Layer.HatHair, HairStyles), HatHairPath(female, PixelsPerMeter));
                var path = ProjectSettings.GlobalizePath(ExtrasPath(female, PixelsPerMeter));
                var extras = Image.LoadFromFile(path);
                for (var layer = 0; layer < AccessoryLayers; layer++)
                {
                    if (only != null ? !only.Contains(Accessories.All[layer].ToString()) : !ChainArt.IsChain(Accessories.All[layer]))
                        continue;
                    var image = await BakeSheet(female, Layer.Accessory, layer);
                    extras.BlitRect(image, new Rect2I(Vector2I.Zero, image.GetSize()), new Vector2I(0, layer * CellHeight * Directions));
                }
                Save(extras, ExtrasPath(female, PixelsPerMeter));
            }
            return;
        }

        foreach (var female in new[] { false, true })
        {
            Save(await BakeSheet(female, Layer.Body, 0), SheetPath(female, PixelsPerMeter));

            var extras = Image.CreateEmpty(CellWidth * Columns, CellHeight * Directions * ExtraLayers, false, Image.Format.Rgba8);
            for (var layer = 0; layer < ExtraLayers; layer++)
            {
                var image = layer < AccessoryLayers
                    ? await BakeSheet(female, Layer.Accessory, layer)
                    : await BakeSheet(female, Layer.Surface, layer - SurfaceLayer);
                extras.BlitRect(image, new Rect2I(Vector2I.Zero, image.GetSize()),
                    new Vector2I(0, layer * CellHeight * Directions));
                GD.Print($"[SpriteBaker] camada {layer + 1}/{ExtraLayers}");
            }
            Save(extras, ExtrasPath(female, PixelsPerMeter));

            var hair = Image.CreateEmpty(CellWidth * Columns, CellHeight * Directions * HairStyles, false, Image.Format.Rgba8);
            for (var style = 0; style < HairStyles; style++)
            {
                var image = await BakeSheet(female, Layer.Hair, style);
                hair.BlitRect(image, new Rect2I(Vector2I.Zero, image.GetSize()), new Vector2I(0, style * CellHeight * Directions));
                GD.Print($"[SpriteBaker] penteado {style + 1}/{HairStyles}");
            }
            Save(hair, HairPath(female, PixelsPerMeter));
            Save(await BakeStack(female, Layer.HatHair, HairStyles), HatHairPath(female, PixelsPerMeter));
            Save(await BakeStack(female, Layer.Shell, ShellLayers), ShellsPath(female, PixelsPerMeter));
        }
    }

    /// <summary>Várias folhas do mesmo tipo empilhadas na vertical (cada uma com as direções).</summary>
    private async Task<Image> BakeStack(bool female, Layer kind, int count)
    {
        var stack = Image.CreateEmpty(CellWidth * Columns, CellHeight * Directions * count, false, Image.Format.Rgba8);
        for (var i = 0; i < count; i++)
        {
            var image = await BakeSheet(female, kind, i);
            stack.BlitRect(image, new Rect2I(Vector2I.Zero, image.GetSize()), new Vector2I(0, i * CellHeight * Directions));
            GD.Print($"[SpriteBaker] {kind} {i + 1}/{count}");
        }
        return stack;
    }

    private static void Save(Image image, string resPath)
    {
        var path = ProjectSettings.GlobalizePath(resPath);
        DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
        image.SavePng(path);
        GD.Print($"[SpriteBaker] {path}");
    }

    /// <summary>Uma folha (8 direções × 12 quadros) do corpo, de um acessório ou de um lugar de tatuagem.</summary>
    private async Task<Image> BakeSheet(bool female, Layer kind, int index)
    {
        var viewport = new SubViewport
        {
            Size = new Vector2I(CellWidth * Super, CellHeight * Super),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(viewport);

        // Câmera do jogo (mesmos ângulos), enquadrando o pé na linha FeetRow.
        var metersTall = CellHeight / PixelsPerMeter;
        var feetBelowCenter = (FeetRow - CellHeight / 2f) / PixelsPerMeter;
        var pitch = Mathf.DegToRad(-CameraPitch);
        var aim = new Vector3(0, feetBelowCenter / Mathf.Cos(pitch), 0);
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = metersTall,
            Near = 0.1f,
            Far = 50f,
            RotationDegrees = new Vector3(CameraPitch, CameraYaw, 0),
            Current = true,
        };
        viewport.AddChild(camera);
        // Meio pixel para a esquerda: o eixo do corpo cai no MEIO da coluna 24 (não na divisa entre
        // 23 e 24). Com larguras ímpares, de frente e de costas, o que é simétrico (rosto, pingente,
        // tatuagem no peito) fica com uma coluna central de verdade.
        camera.Position = aim + camera.Basis.Z * 20f - camera.Basis.X * (0.5f / PixelsPerMeter);

        // Um modelo novo por folha: o animador começa do zero e as poses saem iguais em todas.
        var model = new HumanModel
        {
            StartFemale = female,
            StartOutfit = new Outfit
            {
                Accessories = kind == Layer.Accessory ? Accessories.All[index] : Accessory.None,
                AccessoryColors = Accessories.DefaultColors(),
                HairStyle = kind is Layer.Hair or Layer.HatHair ? (HairStyle)(index + 1) : HairStyle.None,
            },
            AutoAnimate = false,
            NeverSprite = true,
        };
        viewport.AddChild(model);
        SetBakeMaterials(model, kind, index);

        var sheet = Image.CreateEmpty(CellWidth * Columns, CellHeight * Directions, false, Image.Format.Rgba8);

        // Parado (colunas 0..3): um ciclo de respiração em 4 quadros.
        model.Speed = 0;
        for (var i = 0; i < 120; i++)
            model.Animate(1f / 60f);
        // Tronco embaixo, em cima, em cima, embaixo: exatamente 0 ou 1 pixel, para nada deformar.
        float[] breath = { 0f, 1f, 1f, 0f };
        model.BreathLift = breath[0];
        model.Animate(1f / 60f);
        for (var d = 0; d < Directions; d++)
        {
            model.RotationDegrees = new Vector3(0, d * DirectionStep, 0);
            for (var f = 0; f < IdleFrames; f++)
            {
                sheet.BlitRect(await Capture(viewport, kind, index, camera, model, d, female), new Rect2I(0, 0, CellWidth, CellHeight),
                    new Vector2I(f * CellWidth, d * CellHeight));
                model.BreathLift = breath[(f + 1) % IdleFrames];
                model.Animate(1f / 60f);
            }
        }

        model.BreathLift = null;

        // Andando: 8 quadros por ciclo, em cada direção (o ciclo fecha a cada 8 quadros).
        model.Speed = WalkSpeed;
        for (var i = 0; i < 180; i++)
            model.Animate(1f / 60f);
        var step = CycleMeters / WalkSpeed / WalkFrames;
        for (var d = 0; d < Directions; d++)
        {
            model.RotationDegrees = new Vector3(0, d * DirectionStep, 0);
            for (var f = 0; f < WalkFrames; f++)
            {
                sheet.BlitRect(await Capture(viewport, kind, index, camera, model, d, female), new Rect2I(0, 0, CellWidth, CellHeight),
                    new Vector2I((WalkColumn + f) * CellWidth, d * CellHeight));
                model.Animate(step);
            }
        }

        viewport.QueueFree();
        return sheet;
    }

    /// <summary>Troca os materiais do modelo pelos da camada que está sendo gerada.</summary>
    private static void SetBakeMaterials(HumanModel model, Layer kind, int index)
    {
        ShaderMaterial Make(string code)
        {
            var m = new ShaderMaterial { Shader = new Shader { Code = code } };
            m.SetShaderParameter("toward_sun", TowardSun);
            return m;
        }

        var body = kind switch
        {
            Layer.Body or Layer.Shell => Make(BodyShaderCode),
            Layer.Accessory or Layer.Hair or Layer.HatHair => Make(OccluderShaderCode),
            _ => Make(SurfaceShaderCode),
        };
        if (kind == Layer.Surface)
            body.SetShaderParameter("what", index);
        ShaderMaterial hair = null;
        if (kind is Layer.Hair or Layer.HatHair)
        {
            hair = Make(kind == Layer.Hair ? SurfaceShaderCode : HatHairShaderCode);
            hair.SetShaderParameter("what", 1);   // a normal
        }

        // Peças de acessório têm o material "Solid" (com 'albedo'); o resto é o corpo.
        var accessoryByPart = new Dictionary<int, ShaderMaterial>();
        // Saia e vestidos ficam por cima das pernas: o corpo só tapa (a camada tem só a saia visível).
        var garment = kind == Layer.Shell && CoversBody(index) ? Make(BodyShaderCode) : body;
        if (kind == Layer.Shell && CoversBody(index))
            body = Make(OccluderShaderCode);
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            if (HumanModel.IsGarmentMesh(mesh))
            {
                mesh.Visible = kind == Layer.Shell && mesh.Name.ToString().EndsWith("_Garment_" + Garments.Shells[index]);
                mesh.MaterialOverride = garment;
                continue;
            }
            if (HumanModel.IsHairMesh(mesh))
            {
                mesh.MaterialOverride = hair ?? body;
                continue;
            }
            if (mesh.MaterialOverride is ShaderMaterial solid && solid.GetShaderParameter("albedo").VariantType == Variant.Type.Color)
            {
                var color = solid.GetShaderParameter("albedo").AsColor();
                var part = mesh.Name == "Lens" ? 3
                    : color.IsEqualApprox(new Color("#d8dbe0")) ? 1 : color.IsEqualApprox(new Color("#ff6a2a")) ? 2 : 0;
                if (!accessoryByPart.TryGetValue(part, out var material))
                {
                    material = Make(AccessoryShaderCode);
                    material.SetShaderParameter("part", (float)part);
                    accessoryByPart[part] = material;
                }
                mesh.MaterialOverride = material;
            }
            else
                mesh.MaterialOverride = body;
        }
    }

    /// <summary>Onde o bico do desenho de frente cai em relação à frente do cordão projetada (pixels).</summary>
    private static readonly Vector2I FrontTipOffset = new(0, 0);

    /// <summary>
    /// Corrente da célula: os pontos da volta do cordão (marcadores presos ao peito) projetados na
    /// tela. Aparece o ponto onde a malha do cordão aparece na imagem grande (o corpo esconde o resto).
    /// </summary>
    private Image ChainCell(Image big, Camera3D camera, Node3D model, Accessory item, int direction, bool female)
    {
        var marks = model.FindChild("ChainMarks", true, false);
        var points = new List<Vector2>();
        var visible = new List<bool>();
        var big_size = big.GetSize();
        bool Covered(Vector2 p)
        {
            for (var dy = -3; dy <= 3; dy++)
                for (var dx = -3; dx <= 3; dx++)
                {
                    int x = Mathf.RoundToInt(p.X) + dx, y = Mathf.RoundToInt(p.Y) + dy;
                    if (x < 0 || y < 0 || x >= big_size.X || y >= big_size.Y)
                        continue;
                    var c = big.GetPixel(x, y);
                    if (c.A > 0.5f && c.R > 0.5f)
                        return true;
                }
            return false;
        }
        Vector2? tip = null, crossTop = null;
        if (marks != null)
        {
            var count = marks.GetChildCount();
            // Entre um marcador e o seguinte, mais pontos (a linha não pula pixels).
            const int Steps = 6;
            for (var i = 0; i < count; i++)
            {
                if (marks.GetChild(i) is not Node3D a || a.Name.ToString().StartsWith("Cross"))
                    continue;
                var b = marks.GetChild((i + 1) % count) as Node3D;
                if (b == null || b.Name.ToString().StartsWith("Cross"))
                    b = marks.GetChild(0) as Node3D;
                for (var s = 0; s < Steps; s++)
                {
                    var screen = camera.UnprojectPosition(a.GlobalPosition.Lerp(b.GlobalPosition, s / (float)Steps));
                    points.Add(screen / Super);
                    visible.Add(Covered(screen));
                }
            }
            tip = camera.UnprojectPosition(((Node3D)marks.GetChild(0)).GlobalPosition) / Super;
            if (marks.FindChild("CrossTop", false, false) is Node3D cross && visible[0])
                crossTop = camera.UnprojectPosition(cross.GlobalPosition) / Super;
        }

        var relative = Mathf.DegToRad(direction * DirectionStep - CameraYaw);
        var front = Mathf.Cos(relative) > 0.99f;
        var edgeOn = Mathf.Abs(Mathf.Sin(relative)) > 0.9f;
        var pixels = ChainArt.Projected(points, visible, crossTop, edgeOn);
        if (front && tip is { } t)
            pixels = ChainArt.FrontView(item, new Vector2I(Mathf.FloorToInt(t.X), Mathf.FloorToInt(t.Y)) + FrontTipOffset);

        var cell = Image.CreateEmpty(CellWidth, CellHeight, false, Image.Format.Rgba8);
        ChainArt.Write(cell, pixels);
        return cell;
    }

    private async Task<Image> Capture(SubViewport viewport, Layer kind, int index, Camera3D camera, Node3D model,
        int direction, bool female)
    {
        // Dois frames: um para o esqueleto atualizar, outro para desenhar.
        for (var i = 0; i < 2; i++)
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var big = viewport.GetTexture().GetImage();
        if (kind == Layer.Accessory && ChainArt.IsChain(Accessories.All[index]))
            return ChainCell(big, camera, model, Accessories.All[index], direction, female);
        return kind switch
        {
            Layer.Body => DownsampleBody(big),
            Layer.Accessory => DownsampleAccessory(big, ThinAccessory(index)),
            Layer.Hair or Layer.HatHair => DownsampleHair(big),
            Layer.Shell => DownsampleBody(big, CoversBody(index)),
            _ => DownsampleSurface(big),
        };
    }

    /// <summary>
    /// Reduz 8x: cada bloco vira a zona que mais aparece nele (ou transparente). Depois marca as
    /// dobras: o pixel que tem do lado uma parte do corpo bem mais perto da câmera (o tronco
    /// atrás do braço, a coxa atrás da outra, o sovaco) fica marcado em B e o jogo escurece um tom.
    /// </summary>
    /// <summary>Malha de roupa que vai por cima do corpo (saia e vestidos), não só por fora dele.</summary>
    public static bool CoversBody(int shell) => Garments.Shells[shell].StartsWith("Skirt");

    private static Image DownsampleBody(Image big, bool occluded = false)
    {
        var (data, stride) = Bytes(big);
        // Valores esperados depois da conversão linear -> sRGB da tela.
        var zoneValues = new float[CharacterMaterial.ZoneCount];
        for (var z = 0; z < CharacterMaterial.ZoneCount; z++)
            zoneValues[z] = LinearToSrgb(z / (CharacterMaterial.ZoneCount - 1f));

        var zones = new int[CellWidth, CellHeight];
        var bands = new int[CellWidth, CellHeight];
        var depths = new float[CellWidth, CellHeight];
        var zoneCount = new int[CharacterMaterial.ZoneCount];
        var bandCount = new int[CharacterMaterial.ZoneCount, 3];
        var depthSum = new float[CharacterMaterial.ZoneCount];
        for (var y = 0; y < CellHeight; y++)
            for (var x = 0; x < CellWidth; x++)
            {
                Array.Clear(zoneCount);
                Array.Clear(bandCount);
                Array.Clear(depthSum);
                zones[x, y] = -1;
                var opaque = 0;
                for (var sy = 0; sy < Super; sy++)
                    for (var sx = 0; sx < Super; sx++)
                    {
                        var i = (y * Super + sy) * stride + (x * Super + sx) * 4;
                        if (data[i + 3] < 128)
                            continue;
                        var zone = Nearest(zoneValues, data[i] / 255f);
                        if (occluded && zone == 0)
                            continue;   // o corpo que só tapa (preto)
                        opaque++;
                        zoneCount[zone]++;
                        bandCount[zone, Band(data[i + 1])]++;
                        depthSum[zone] += DepthNear + SrgbToLinear(data[i + 2] / 255f) * DepthRange;
                    }
                // 40% do bloco coberto já conta como pixel (braço fino não some).
                if (opaque < Super * Super * 0.4f)
                    continue;
                var best = 0;
                for (var z = 1; z < CharacterMaterial.ZoneCount; z++)
                    if (zoneCount[z] > zoneCount[best])
                        best = z;
                var band = 0;
                for (var b = 1; b < 3; b++)
                    if (bandCount[best, b] > bandCount[best, band])
                        band = b;
                zones[x, y] = best;
                bands[x, y] = band;
                depths[x, y] = depthSum[best] / zoneCount[best];
            }

        var small = Image.CreateEmpty(CellWidth, CellHeight, false, Image.Format.Rgba8);
        (int dx, int dy)[] around = { (1, 0), (-1, 0), (0, 1), (0, -1) };
        for (var y = 0; y < CellHeight; y++)
            for (var x = 0; x < CellWidth; x++)
            {
                if (zones[x, y] < 0)
                    continue;
                var fold = false;
                foreach (var (dx, dy) in around)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= CellWidth || ny >= CellHeight || zones[nx, ny] < 0)
                        continue;
                    if (depths[nx, ny] < depths[x, y] - FoldDepth)
                        fold = true;
                }
                small.SetPixel(x, y, Color.Color8((byte)(zones[x, y] * 8), (byte)(bands[x, y] * 100), (byte)(fold ? 255 : 0), 255));
            }
        return small;
    }

    /// <summary>
    /// Acessório: o pixel é do acessório se ele cobre ao menos 1/4 do bloco (peças finas como a
    /// corrente e a tira do tapa-olho não somem); peça e faixa de luz pela maioria.
    /// </summary>
    /// <summary>
    /// Peças de linha fina (hastes e lentes dos óculos, tira do tapa-olho): o pixel só conta com mais
    /// da metade coberta, senão a linha que cai entre dois pixels vira uma de 2 pixels.
    /// </summary>
    private static bool ThinAccessory(int index) =>
        index >= 0 && index < Accessories.All.Length
        && Accessories.All[index] is Accessory.EyePatch or Accessory.Sunglasses;

    private static Image DownsampleAccessory(Image big, bool thin)
    {
        var (data, stride) = Bytes(big);
        var small = Image.CreateEmpty(CellWidth, CellHeight, false, Image.Format.Rgba8);
        var partCount = new int[4];
        var bandCount = new int[3];
        for (var y = 0; y < CellHeight; y++)
            for (var x = 0; x < CellWidth; x++)
            {
                Array.Clear(partCount);
                Array.Clear(bandCount);
                var count = 0;
                for (var sy = 0; sy < Super; sy++)
                    for (var sx = 0; sx < Super; sx++)
                    {
                        var i = (y * Super + sy) * stride + (x * Super + sx) * 4;
                        if (data[i + 3] < 128 || data[i] < 128)
                            continue;
                        count++;
                        bandCount[Band(data[i + 1])]++;
                        // B = peça / 4 (linear), salvo em sRGB.
                        partCount[Mathf.Clamp(Mathf.RoundToInt(SrgbToLinear(data[i + 2] / 255f) * 4f), 0, 3)]++;
                    }
                if (thin ? count <= Super * Super / 2 : count < Super * Super / 4)
                    continue;
                var part = Array.IndexOf(partCount, Mathf.Max(Mathf.Max(partCount[0], partCount[3]), Mathf.Max(partCount[1], partCount[2])));
                var band = Array.IndexOf(bandCount, Mathf.Max(bandCount[0], Mathf.Max(bandCount[1], bandCount[2])));
                small.SetPixel(x, y, Color.Color8(255, (byte)(band * 100), (byte)(part * 80), 255));
            }
        return small;
    }

    /// <summary>
    /// Superfície: o valor da amostra mais perto do centro do bloco (média misturaria o braço com o
    /// tronco atrás dele). A posição e a normal escolhem a mesma amostra.
    /// </summary>
    private static Image DownsampleSurface(Image big)
    {
        var (data, stride) = Bytes(big);
        var small = Image.CreateEmpty(CellWidth, CellHeight, false, Image.Format.Rgba8);
        for (var y = 0; y < CellHeight; y++)
            for (var x = 0; x < CellWidth; x++)
            {
                var best = -1;
                var bestDistance = float.MaxValue;
                for (var sy = 0; sy < Super; sy++)
                    for (var sx = 0; sx < Super; sx++)
                    {
                        var i = (y * Super + sy) * stride + (x * Super + sx) * 4;
                        if (data[i + 3] < 128)
                            continue;
                        var distance = (sx - 3.5f) * (sx - 3.5f) + (sy - 3.5f) * (sy - 3.5f);
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            best = i;
                        }
                    }
                if (best >= 0)
                    small.SetPixel(x, y, Color.Color8(data[best], data[best + 1], data[best + 2], 255));
            }
        return small;
    }

    /// <summary>
    /// Cabelo: o pixel é de cabelo com 40% do bloco coberto (como o corpo, para a silhueta bater); a
    /// normal é a da amostra de cabelo mais perto do centro. O corpo sai preto (não conta).
    /// </summary>
    private static Image DownsampleHair(Image big)
    {
        var (data, stride) = Bytes(big);
        var small = Image.CreateEmpty(CellWidth, CellHeight, false, Image.Format.Rgba8);
        for (var y = 0; y < CellHeight; y++)
            for (var x = 0; x < CellWidth; x++)
            {
                var best = -1;
                var count = 0;
                var bestDistance = float.MaxValue;
                for (var sy = 0; sy < Super; sy++)
                    for (var sx = 0; sx < Super; sx++)
                    {
                        var i = (y * Super + sy) * stride + (x * Super + sx) * 4;
                        if (data[i + 3] < 128 || data[i] + data[i + 1] + data[i + 2] < 30)
                            continue;
                        count++;
                        var distance = (sx - 3.5f) * (sx - 3.5f) + (sy - 3.5f) * (sy - 3.5f);
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            best = i;
                        }
                    }
                if (count >= Super * Super * 0.4f)
                    small.SetPixel(x, y, Color.Color8(data[best], data[best + 1], data[best + 2], 255));
            }
        return small;
    }

    private static (byte[] data, int stride) Bytes(Image big)
    {
        big.Convert(Image.Format.Rgba8);
        return (big.GetData(), big.GetWidth() * 4);   // ler os bytes direto (GetPixel um a um é lento)
    }

    /// <summary>Faixa de luz (0, 1, 2) a partir do valor salvo (0, 0,5 e 1 em linear).</summary>
    private static int Band(byte g) => Nearest(BandValues, g / 255f);

    private static readonly float[] BandValues = { 0f, LinearToSrgb(0.5f), 1f };

    private const float DepthNear = 18.5f, DepthRange = 3f;  // iguais ao shader
    private const float FoldDepth = 0.07f;                    // 7 cm mais perto = dobra/sombra

    private static float SrgbToLinear(float x) =>
        x <= 0.04045f ? x / 12.92f : Mathf.Pow((x + 0.055f) / 1.055f, 2.4f);

    private static int Nearest(IReadOnlyList<float> values, float v)
    {
        var best = 0;
        for (var i = 1; i < values.Count; i++)
            if (Mathf.Abs(values[i] - v) < Mathf.Abs(values[best] - v))
                best = i;
        return best;
    }

    private static float LinearToSrgb(float x) =>
        x <= 0.0031308f ? x * 12.92f : 1.055f * Mathf.Pow(x, 1f / 2.4f) - 0.055f;
}
