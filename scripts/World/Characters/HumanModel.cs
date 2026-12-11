using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Modelo visual de uma pessoa: o manequim masculino ou feminino (tools/blender/make_character.py)
/// pintado com um <see cref="Outfit"/> e animado por <see cref="HumanAnimator"/>.
/// A frente do nó é +Z (o .glb vem com a frente em -Z e é girado 180° aqui dentro).
/// </summary>
public partial class HumanModel : Node3D
{
    public bool Female { get; init; }
    public Outfit Outfit { get; init; }

    /// <summary>Velocidade no chão (m/s); define se está parado, andando ou correndo.</summary>
    public float Speed { get; set; }

    private HumanAnimator _animator;

    public override void _Ready()
    {
        var path = Female ? "res://assets/characters/female.glb" : "res://assets/characters/male.glb";
        var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        model.RotationDegrees = new Vector3(0, 180, 0);
        AddChild(model);

        var material = CharacterMaterial.Create(Outfit.ZoneColors());
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.MaterialOverride = material;
            // Sombra dos dois lados das faces: as peças são finas e soltas, e assim nenhuma some da sombra.
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided;
        }

        var skeleton = (Skeleton3D)model.FindChildren("*", nameof(Skeleton3D), owned: false)[0];
        _animator = new HumanAnimator(skeleton);
    }

    public override void _Process(double delta)
    {
        _animator.Speed = Speed;
        _animator.Update((float)delta);
    }
}
