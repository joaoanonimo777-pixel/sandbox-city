using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Boneco de referência de 1,80 m feito de caixas, parado e virado para a câmera.
/// Serve para medir quantos pixels uma pessoa ocupa e se acessórios pequenos
/// (óculos, corrente, relógio, tatuagem) continuam legíveis na densidade escolhida.
/// A frente do boneco é -Z.
/// </summary>
public partial class Mannequin : StaticBody3D
{
    private static readonly Color Skin = new("#c98d63");
    private static readonly Color Shirt = new("#f1f1ee");
    private static readonly Color Jeans = new("#3b5b8c");
    private static readonly Color Shoes = new("#2a2a2e");
    private static readonly Color Hair = new("#2b1d14");
    private static readonly Color Gold = new("#f2c230");
    private static readonly Color Ink = new("#24323f");
    private static readonly Color Lens = new("#101014");

    public override void _Ready()
    {
        // Pernas e sapatos
        foreach (var x in new[] { -0.1f, 0.1f })
        {
            Part(new Vector3(x, 0.45f, 0), new Vector3(0.16f, 0.8f, 0.18f), Jeans);
            Part(new Vector3(x, 0.04f, -0.03f), new Vector3(0.17f, 0.08f, 0.26f), Shoes);
        }
        // Tronco (camiseta) e pescoço
        Part(new Vector3(0, 1.16f, 0), new Vector3(0.42f, 0.62f, 0.24f), Shirt);
        Part(new Vector3(0, 1.5f, 0), new Vector3(0.1f, 0.06f, 0.1f), Skin);
        // Braços: manga curta, antebraço de pele
        foreach (var x in new[] { -0.27f, 0.27f })
        {
            Part(new Vector3(x, 1.36f, 0), new Vector3(0.11f, 0.22f, 0.12f), Shirt);
            Part(new Vector3(x, 1.0f, 0), new Vector3(0.1f, 0.5f, 0.1f), Skin);
        }
        // Cabeça e cabelo
        Part(new Vector3(0, 1.66f, 0), new Vector3(0.22f, 0.26f, 0.24f), Skin);
        Part(new Vector3(0, 1.8f, 0.02f), new Vector3(0.24f, 0.05f, 0.26f), Hair);

        // Acessórios
        Part(new Vector3(0, 1.69f, -0.125f), new Vector3(0.22f, 0.05f, 0.02f), Lens);   // óculos escuros
        Part(new Vector3(0, 1.4f, -0.125f), new Vector3(0.16f, 0.025f, 0.02f), Gold);   // corrente
        Part(new Vector3(0, 1.36f, -0.125f), new Vector3(0.04f, 0.05f, 0.02f), Gold);   // pingente
        Part(new Vector3(0.27f, 0.82f, 0), new Vector3(0.12f, 0.05f, 0.12f), Gold);     // relógio
        Part(new Vector3(-0.27f, 1.02f, -0.055f), new Vector3(0.08f, 0.16f, 0.02f), Ink); // tatuagem

        AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.6f, 1.82f, 0.3f) },
            Position = new Vector3(0, 0.91f, 0),
        });
    }

    private void Part(Vector3 center, Vector3 size, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            Position = center,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.8f },
        });
    }
}
