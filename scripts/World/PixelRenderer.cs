using System;
using CidadeSandbox.Core;
using CidadeSandbox.World.Characters;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Renderiza o mundo 3D numa resolução base fixa (altura <see cref="BaseHeight"/>, igual para todo
/// jogador) e amplia para a tela. A largura acompanha a proporção da tela (ultrawide vê mais dos lados).
/// Não é um "filtro de pixel" por cima da imagem: os pixels vêm da própria renderização.
///
/// Ampliação:
/// - telas múltiplas da base (1080p, 1440p, 4K para base 360) ficam exatas nos dois modos;
/// - "Preencher": fator quebrado (ex.: 2,13x) com "sharp bilinear" — pixels nítidos e só uma
///   transição de 1 pixel de tela entre eles, sem pixels de larguras diferentes;
/// - "Pixel perfeito": só fator inteiro, com bordas pretas.
///
/// Movimento suave: a câmera anda em pixels inteiros (ver <see cref="IsoCamera"/>) e a sobra
/// é compensada deslocando a imagem ampliada. Para isso a renderização tem 1 pixel de margem
/// escondida em cada lado.
/// </summary>
public partial class PixelRenderer : Node
{
    public const int Margin = 1;

    /// <summary>Altura da renderização, em pixels do jogo.</summary>
    public int BaseHeight { get; private set; } = 360;

    /// <summary>Maior base que ainda amplia (não encolhe) na janela atual.</summary>
    public int MaxBaseHeight => GetWindow().Size.Y;

    /// <summary>Raiz da cena 3D: tudo que aparece no jogo vai aqui dentro.</summary>
    public Node3D World { get; private set; }

    /// <summary>Câmera cuja sobra de pixel é compensada.</summary>
    public IsoCamera Camera { get; set; }

    /// <summary>Pixels de tela por pixel do jogo (pode ser quebrado no modo "Preencher").</summary>
    public float Scale { get; private set; } = 1;

    /// <summary>Altura total da renderização, contando a margem.</summary>
    public int RenderHeight => _viewport.Size.Y;

    /// <summary>Viewport do mundo (para medir o tempo de desenho).</summary>
    public Rid ViewportRid => _viewport.GetViewportRid();

    /// <summary>Canto do quadro da imagem, em pixels reais de tela (bordas pretas no modo pixel perfeito).</summary>
    public Vector2 FrameOrigin { get; private set; }

    /// <summary>Deslocamento atual da imagem ampliada, em pixels reais de tela, relativo à tela.</summary>
    public Vector2 DisplayOffset { get; private set; }

    private SubViewport _viewport;
    private Control _frame;
    private TextureRect _display;
    private ShaderMaterial _sharpBilinear;
    private Vector2 _canvasPerScreenPixel = Vector2.One;

    // Camada das pessoas (teste de densidade do personagem): outra renderização do mesmo mundo, só
    // com os sprites, na densidade deles, ampliada por cima da imagem do cenário no mesmo lugar.
    private SubViewport _people;
    private Camera3D _peopleCamera;
    private TextureRect _peopleDisplay;
    private float _peopleRatio;      // densidade das pessoas / do cenário (0 = sem camada própria)
    private float _worldPixelsPerMeter = 34f;

    private const string SharpBilinearShader = @"
shader_type canvas_item;
// Ampliação por fator quebrado mantendo os pixels nítidos: dentro de cada pixel do jogo a cor é
// constante e só a faixa de 1 pixel de tela na borda mistura com o vizinho.
uniform float prescale = 1.0;
void fragment() {
    vec2 tex_size = 1.0 / TEXTURE_PIXEL_SIZE;
    vec2 texel = UV * tex_size;
    float region = 0.5 - 0.5 / max(prescale, 1.0);
    vec2 dist = fract(texel) - 0.5;
    vec2 f = (dist - clamp(dist, -region, region)) * max(prescale, 1.0) + 0.5;
    COLOR = texture(TEXTURE, (floor(texel) + f) / tex_size);
}";

    public override void _Ready()
    {
        _viewport = new SubViewport
        {
            Name = "LowResViewport",
            OwnWorld3D = true, // o mundo 3D (física incluída) vive só dentro desta renderização
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Msaa3D = Viewport.Msaa.Disabled,
            ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled,
            HandleInputLocally = false,
            PhysicsObjectPicking = false,
        };
        AddChild(_viewport);

        World = new Node3D { Name = "World" };
        _viewport.AddChild(World);

        var background = new ColorRect { Name = "Bars", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        background.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(background);

        // Quadro que recorta a margem escondida (e não deixa ela vazar nas bordas pretas).
        _frame = new Control { Name = "Frame", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_frame);

        _sharpBilinear = new ShaderMaterial { Shader = new Shader { Code = SharpBilinearShader } };
        _display = new TextureRect
        {
            Name = "Display",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _frame.AddChild(_display);

        GetTree().Root.SizeChanged += UpdateLayout;
        GameSettings.VideoChanged += UpdateLayout;
        UpdateLayout();
    }

    public override void _ExitTree()
    {
        GetTree().Root.SizeChanged -= UpdateLayout;
        GameSettings.VideoChanged -= UpdateLayout;
    }

    public override void _Process(double delta)
    {
        if (_peopleRatio > 0 && Camera != null)
        {
            // A camada das pessoas tem a resolução da tela e a mesma câmera (encaixada) do cenário.
            // Cada pessoa encaixa a própria posição na grade de pixels do cenário: o desenho dela
            // (pixels de 1,7 pixel de tela, por exemplo) fica sempre igual e anda junto com o chão.
            // Ampliar uma camada de baixa resolução fazia o desenho tremer ao andar a câmera.
            _peopleCamera.GlobalTransform = Camera.GlobalTransform;
            _peopleCamera.Size = Camera.Size * BaseHeight / _viewport.Size.Y;
        }
        PlaceDisplay(Camera?.SubPixelOffset ?? Vector2.Zero);
    }

    /// <summary>Troca a altura da renderização (teste de densidade).</summary>
    public void SetBaseHeight(int height)
    {
        height = Math.Clamp(height, 90, MaxBaseHeight);
        if (height == BaseHeight)
            return;
        BaseHeight = height;
        UpdateLayout();
    }

    /// <summary>
    /// Densidade do personagem separada da do cenário: se for diferente, as pessoas vão para a
    /// camada própria. Sem oclusão com o cenário por enquanto (as pessoas ficam sempre na frente).
    /// </summary>
    public void SetPeopleDensity(float peoplePixelsPerMeter, float worldPixelsPerMeter)
    {
        _worldPixelsPerMeter = worldPixelsPerMeter;
        _peopleRatio = Mathf.Abs(peoplePixelsPerMeter - worldPixelsPerMeter) > 0.5f ? peoplePixelsPerMeter / worldPixelsPerMeter : 0;
        if (_peopleRatio > 0 && _people == null)
            CreatePeopleLayer();
        if (_people != null)
        {
            _people.RenderTargetUpdateMode = _peopleRatio > 0 ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
            _peopleDisplay.Visible = _peopleRatio > 0;
        }
        if (Camera != null)
            Camera.CullMask = _peopleRatio > 0 ? Camera.CullMask & ~SpritePerson.VisualLayer : Camera.CullMask | SpritePerson.VisualLayer;
        UpdateLayout();
    }

    private void CreatePeopleLayer()
    {
        _people = new SubViewport
        {
            Name = "PeopleViewport",
            World3D = _viewport.FindWorld3D(),
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Disabled,
            ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled,
            HandleInputLocally = false,
            PhysicsObjectPicking = false,
        };
        AddChild(_people);
        _peopleCamera = new Camera3D
        {
            Name = "PeopleCamera",
            Projection = Camera3D.ProjectionType.Orthogonal,
            Near = 1f,
            Far = 120f,
            CullMask = SpritePerson.VisualLayer,
            Current = true,
        };
        _people.AddChild(_peopleCamera);
        _peopleDisplay = new TextureRect
        {
            Name = "PeopleDisplay",
            Texture = _people.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _frame.AddChild(_peopleDisplay);
    }

    /// <summary>Recalcula resolução interna, fator de ampliação e posição do quadro.</summary>
    private void UpdateLayout()
    {
        var window = GetWindow().Size;
        var baseWidth = Mathf.RoundToInt(BaseHeight * window.X / (float)window.Y);
        _viewport.Size = new Vector2I(baseWidth + Margin * 2, BaseHeight + Margin * 2);

        var fill = window.Y / (float)BaseHeight;
        var pixelPerfect = GameSettings.PixelPerfect || Mathf.IsEqualApprox(fill, Mathf.Round(fill));
        Scale = pixelPerfect ? Math.Max(1, Mathf.FloorToInt(fill + 0.001f)) : fill;

        _display.TextureFilter = pixelPerfect ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear;
        _display.Material = pixelPerfect ? null : _sharpBilinear;
        _sharpBilinear.SetShaderParameter("prescale", Scale);

        // A UI usa unidades de "canvas" (base 1920x1080); convertemos pixels reais para essas unidades.
        var visible = GetViewport().GetVisibleRect().Size;
        _canvasPerScreenPixel = new Vector2(visible.X / window.X, visible.Y / window.Y);

        var content = new Vector2(baseWidth, BaseHeight) * Scale;
        FrameOrigin = ((window - content) / 2).Floor();
        _frame.Position = FrameOrigin * _canvasPerScreenPixel;
        _frame.Size = content.Round() * _canvasPerScreenPixel;
        _display.Size = (Vector2)_viewport.Size * Scale * _canvasPerScreenPixel;

        SpritePerson.RenderPixelsPerMeter = 0;
        SpritePerson.SnapScale = 1;
        SpritePerson.SnapHalf = Vector2.Zero;
        if (_peopleRatio > 0)
        {
            // A área do quadro (sem a margem), em pixels de tela.
            _people.Size = new Vector2I(Mathf.RoundToInt(content.X), Mathf.RoundToInt(content.Y));
            _peopleDisplay.Size = (Vector2)_people.Size * _canvasPerScreenPixel;
            SpritePerson.RenderPixelsPerMeter = _worldPixelsPerMeter * _people.Size.Y / BaseHeight;
            SpritePerson.SnapScale = (float)_people.Size.Y / BaseHeight;
            SpritePerson.SnapHalf = (Vector2)_viewport.Size / 2;
        }
        PlaceDisplay(Vector2.Zero);
    }

    /// <summary>Ponto do mundo 3D na tela, em coordenadas da interface (HUD).</summary>
    public Vector2 ToCanvas(Vector3 point)
    {
        var rect = _display.GetGlobalRect();
        return rect.Position + Camera.UnprojectPosition(point) / (Vector2)_viewport.Size * rect.Size;
    }

    /// <param name="subPixel">Sobra da câmera em pixels do jogo (x para a direita, y para cima).</param>
    private void PlaceDisplay(Vector2 subPixel)
    {
        // Esconde a margem e desloca a imagem no sentido contrário ao da câmera.
        var local = (new Vector2(-Margin - subPixel.X, -Margin + subPixel.Y) * Scale).Round();
        DisplayOffset = FrameOrigin + local;
        _display.Position = local * _canvasPerScreenPixel;
        if (_peopleRatio > 0)
        {
            // No mesmo lugar do conteúdo da imagem do cenário (sem a margem escondida).
            _peopleDisplay.Position = (local + Vector2.One * Margin * Scale) * _canvasPerScreenPixel;
        }
    }
}
