using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Chão de teste: um plano grande com xadrez suave (para perceber o movimento)
/// e colisão infinita, então o jogador nunca cai.
/// </summary>
public partial class Ground : StaticBody3D
{
    private const float Size = 200f;
    private const float TileSize = 2f; // metros por quadrado do xadrez

    public override void _Ready()
    {
        AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });

        var material = new StandardMaterial3D
        {
            AlbedoTexture = CheckerTexture(new Color("#8a9a7b"), new Color("#7d8d6f")),
            Uv1Scale = new Vector3(Size / (TileSize * 2), Size / (TileSize * 2), 1),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps, // bordas nítidas na baixa resolução
        };

        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(Size, Size) },
            MaterialOverride = material,
        });
    }

    /// <summary>Textura 2x2 quadrados (64x64 px), repetida pelo Uv1Scale.</summary>
    private static ImageTexture CheckerTexture(Color a, Color b)
    {
        const int px = 64;
        var image = Image.CreateEmpty(px, px, true, Image.Format.Rgb8);
        for (var y = 0; y < px; y++)
        for (var x = 0; x < px; x++)
            image.SetPixel(x, y, (x < px / 2) == (y < px / 2) ? a : b);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
