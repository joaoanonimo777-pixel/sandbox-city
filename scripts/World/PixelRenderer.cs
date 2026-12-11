using System;
using CidadeSandbox.Core;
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

    /// <summary>Canto do quadro da imagem, em pixels reais de tela (bordas pretas no modo pixel perfeito).</summary>
    public Vector2 FrameOrigin { get; private set; }

    /// <summary>Deslocamento atual da imagem ampliada, em pixels reais de tela, relativo à tela.</summary>
    public Vector2 DisplayOffset { get; private set; }

    private SubViewport _viewport;
    private Control _frame;
    private TextureRect _display;
    private ShaderMaterial _sharpBilinear;
    private Vector2 _canvasPerScreenPixel = Vector2.One;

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
        PlaceDisplay(Vector2.Zero);
    }

    /// <param name="subPixel">Sobra da câmera em pixels do jogo (x para a direita, y para cima).</param>
    private void PlaceDisplay(Vector2 subPixel)
    {
        // Esconde a margem e desloca a imagem no sentido contrário ao da câmera.
        var local = (new Vector2(-Margin - subPixel.X, -Margin + subPixel.Y) * Scale).Round();
        DisplayOffset = FrameOrigin + local;
        _display.Position = local * _canvasPerScreenPixel;
    }
}
