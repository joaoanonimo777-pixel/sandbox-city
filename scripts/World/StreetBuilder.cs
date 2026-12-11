using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Cruzamento simples: duas ruas em cruz (cinza-escuro), quatro calçadas (cinza)
/// e prédios como caixas brancas. Sem detalhes por enquanto.
/// O centro do cruzamento fica na origem.
/// </summary>
public static class StreetBuilder
{
    public const float RoadHalfWidth = 6f;     // rua de 12 m
    public const float Extent = 60f;           // até onde as ruas vão a partir do centro
    public const float SidewalkHeight = 0.15f;
    private const float RoadTop = 0.02f;
    private const float SidewalkWidth = 4f;

    private static readonly StandardMaterial3D RoadMaterial = new() { AlbedoColor = new Color("#3a3a3f") };
    private static readonly StandardMaterial3D SidewalkMaterial = new() { AlbedoColor = new Color("#9a9a9a") };
    private static readonly StandardMaterial3D BuildingMaterial = new() { AlbedoColor = new Color("#f2f2f2") };

    public static void Build(Node3D root)
    {
        var city = new Node3D { Name = "Street" };
        root.AddChild(city);

        // Ruas: a do eixo X inteira, a do eixo Z em dois pedaços para não sobrepor no centro.
        Box(city, new Vector3(0, RoadTop / 2, 0), new Vector3(Extent * 2, RoadTop, RoadHalfWidth * 2), RoadMaterial);
        var arm = Extent - RoadHalfWidth;
        foreach (var s in new[] { -1f, 1f })
            Box(city, new Vector3(0, RoadTop / 2, s * (RoadHalfWidth + arm / 2)), new Vector3(RoadHalfWidth * 2, RoadTop, arm), RoadMaterial);

        // Quatro calçadas (uma por quadrante) e os prédios em cima delas.
        var lotStart = RoadHalfWidth + SidewalkWidth;
        foreach (var sx in new[] { -1f, 1f })
        foreach (var sz in new[] { -1f, 1f })
        {
            var center = RoadHalfWidth + arm / 2;
            Box(city, new Vector3(sx * center, SidewalkHeight / 2, sz * center), new Vector3(arm, SidewalkHeight, arm),
                SidewalkMaterial, solid: true);

            // A calçada de baixo na tela (mais perto da câmera, quadrante +X/+Z) fica sem prédios.
            if (sx > 0 && sz > 0)
                continue;

            // Três prédios por quadrante: esquina, ao longo da rua X e ao longo da rua Z.
            Building(city, sx, sz, lotStart, lotStart, new Vector3(12, 20, 12));
            Building(city, sx, sz, lotStart + 14, lotStart, new Vector3(14, 12, 12));
            Building(city, sx, sz, lotStart, lotStart + 14, new Vector3(12, 12, 14));
        }
    }

    /// <summary>Caixa branca. nearX/nearZ: distância do centro até a borda do prédio mais próxima da rua.</summary>
    private static void Building(Node3D parent, float sx, float sz, float nearX, float nearZ, Vector3 size)
    {
        var node = new Node3D
        {
            Name = $"Building_{parent.GetChildCount()}",
            Position = new Vector3(sx * (nearX + size.X / 2), SidewalkHeight, sz * (nearZ + size.Z / 2)),
        };
        node.AddToGroup(OcclusionFader.OccluderGroup); // fica transparente se tapar o jogador
        parent.AddChild(node);
        Box(node, new Vector3(0, size.Y / 2, 0), size, BuildingMaterial, solid: true);
    }

    private static void Box(Node3D parent, Vector3 center, Vector3 size, Material material, bool solid = false)
    {
        parent.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = material, Position = center });
        if (!solid)
            return;

        var body = new StaticBody3D { Position = center };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }
}
