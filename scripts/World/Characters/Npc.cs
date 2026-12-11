using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Personagem parado (por enquanto sem animação): o manequim masculino ou feminino gerado por
/// tools/blender/make_character.py, pintado com as cores de um <see cref="Outfit"/>.
/// </summary>
public partial class Npc : StaticBody3D
{
    public bool Female { get; init; }
    public Outfit Outfit { get; init; }

    public override void _Ready()
    {
        var path = Female ? "res://assets/characters/female.glb" : "res://assets/characters/male.glb";
        var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        AddChild(model);

        var material = CharacterMaterial.Create(Outfit.ZoneColors());
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.MaterialOverride = material;
            // Sombra dos dois lados das faces: as peças são finas e soltas, e assim nenhuma some da sombra.
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided;
        }

        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f },
            Position = new Vector3(0, 0.9f, 0),
        });
    }
}
