using System;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Renderiza o mundo 3D numa resolução baixa (≈640x360) e amplia na tela sem suavização,
/// por um fator inteiro: cada pixel do jogo vira um bloco exato de pixels da tela.
/// Não é um "filtro de pixel" por cima da imagem: os pixels vêm da própria renderização.
///
/// Movimento suave: a câmera anda em pixels inteiros (ver <see cref="IsoCamera"/>) e a sobra
/// é compensada deslocando a imagem ampliada. Para isso a renderização tem 1 pixel de margem
/// escondida em cada lado.
/// </summary>
public partial class PixelRenderer : Node
{
    /// <summary>Altura alvo da renderização. 360 amplia exato em 1080p (3x), 1440p (4x) e 4K (6x).</summary>
    public const int TargetHeight = 360;
    public const int Margin = 1;

    /// <summary>Raiz da cena 3D: tudo que aparece no jogo vai aqui dentro.</summary>
    public Node3D World { get; private set; }

    /// <summary>Câmera cuja sobra de pixel é compensada.</summary>
    public IsoCamera Camera { get; set; }

    /// <summary>Fator de ampliação atual (pixels de tela por pixel do jogo).</summary>
    public int Scale { get; private set; } = 1;

    /// <summary>Deslocamento atual da imagem ampliada, em pixels reais de tela.</summary>
    public Vector2 DisplayOffset { get; private set; }

    private SubViewport _viewport;
    private TextureRect _display;
    private Vector2 _canvasPerScreenPixel = Vector2.One;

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

        _display = new TextureRect
        {
            Name = "Display",
            Texture = _viewport.GetTexture(),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        GetTree().Root.SizeChanged += UpdateLayout;
        UpdateLayout();
    }

    public override void _ExitTree()
    {
        GetTree().Root.SizeChanged -= UpdateLayout;
    }

    public override void _Process(double delta)
    {
        PlaceDisplay(Camera?.SubPixelOffset ?? Vector2.Zero);
    }

    /// <summary>Recalcula resolução interna e fator de ampliação quando a janela muda de tamanho.</summary>
    private void UpdateLayout()
    {
        var window = GetWindow().Size;
        Scale = Math.Max(1, Mathf.RoundToInt(window.Y / (float)TargetHeight));
        _viewport.Size = new Vector2I(
            Mathf.CeilToInt(window.X / (float)Scale) + Margin * 2,
            Mathf.CeilToInt(window.Y / (float)Scale) + Margin * 2);

        // A UI usa unidades de "canvas" (base 1920x1080); convertemos pixels reais para essas unidades.
        var visible = GetViewport().GetVisibleRect().Size;
        _canvasPerScreenPixel = new Vector2(visible.X / window.X, visible.Y / window.Y);
        _display.Size = (Vector2)(_viewport.Size * Scale) * _canvasPerScreenPixel;
        PlaceDisplay(Vector2.Zero);
    }

    /// <param name="subPixel">Sobra da câmera em pixels do jogo (x para a direita, y para cima).</param>
    private void PlaceDisplay(Vector2 subPixel)
    {
        // Esconde a margem e desloca a imagem no sentido contrário ao da câmera.
        var screen = (new Vector2(-Margin - subPixel.X, -Margin + subPixel.Y) * Scale).Round();
        DisplayOffset = screen;
        _display.Position = screen * _canvasPerScreenPixel;
    }
}
