using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Pedestre. Sem rota fica parado (respirando); com rota anda (ou corre) de
/// <see cref="RouteStart"/> até <see cref="RouteEnd"/> e volta, sem fim. A frente do nó é +Z.
/// </summary>
public partial class Npc : AnimatableBody3D
{
    public bool Female { get; init; }
    public Outfit Outfit { get; init; }
    public Vector3? RouteStart { get; init; }
    public Vector3? RouteEnd { get; init; }
    public float WalkSpeed { get; init; } = 1.4f;

    private HumanModel _model;
    private bool _towardEnd = true;

    public override void _Ready()
    {
        SyncToPhysics = false;
        AddChild(_model = new HumanModel { Name = "Model", StartFemale = Female, StartOutfit = Outfit });
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.3f * HumanModel.Scale, Height = 1.8f * HumanModel.Scale },
            Position = new Vector3(0, 0.9f * HumanModel.Scale, 0),
        });
    }

    public override void _PhysicsProcess(double delta)
    {
        if (RouteStart is not { } start || RouteEnd is not { } end)
            return;

        var dt = (float)delta;
        var target = _towardEnd ? end : start;
        var toTarget = target - GlobalPosition;
        toTarget.Y = 0;
        if (toTarget.Length() < 0.2f)
        {
            _towardEnd = !_towardEnd;
            return;
        }

        var direction = toTarget.Normalized();
        var targetYaw = Mathf.Atan2(direction.X, direction.Z);
        var yaw = Mathf.LerpAngle(Rotation.Y, targetYaw, 1f - Mathf.Exp(-6f * dt));
        Rotation = new Vector3(0, yaw, 0);

        // Só anda depois de virar quase toda para o destino (na volta, gira no lugar).
        var facing = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)).Dot(direction);
        var speed = facing > 0.7f ? WalkSpeed : 0f;
        GlobalPosition += direction * speed * dt;
        _model.Speed = speed;
    }
}
