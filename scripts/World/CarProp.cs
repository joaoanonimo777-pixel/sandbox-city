using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Carro parado (modelo .glb feito no Blender) com uma caixa de colisão do tamanho do modelo.
/// Por enquanto só serve de referência visual; dirigir vem depois.
/// </summary>
public partial class CarProp : StaticBody3D
{
    /// <summary>Escala dos carros no jogo, para ficarem proporcionais às pessoas (ver HumanModel.Scale).</summary>
    public const float Scale = 1.25f;

    public string ModelPath { get; init; }

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>(ModelPath).Instantiate<Node3D>();
        model.Scale = Vector3.One * Scale;
        AddChild(model);
        CarGlass.Apply(model);

        var bounds = MeshBounds(model);
        AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = bounds.Size },
            Position = bounds.GetCenter(),
        });
        AddToGroup("occluder"); // fica transparente se tampar o jogador
    }

    /// <summary>Caixa que envolve todas as malhas do modelo, nas coordenadas deste nó.</summary>
    private Aabb MeshBounds(Node root)
    {
        var toLocal = GlobalTransform.AffineInverse();
        Aabb? total = null;
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            var box = toLocal * mesh.GlobalTransform * mesh.GetAabb();
            total = total?.Merge(box) ?? box;
        }
        return total ?? new Aabb(Vector3.Zero, Vector3.One);
    }
}
