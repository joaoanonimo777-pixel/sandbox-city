using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Jogador provisório: um cilindro que anda com WASD/setas (Shift corre).
/// O movimento é relativo à câmera, então "W" sempre vai para cima na tela.
/// </summary>
public partial class Player : CharacterBody3D
{
    private const float WalkSpeed = 5f;
    private const float RunSpeed = 9f;
    private const float Gravity = 20f;
    private const float Radius = 0.4f;
    private const float Height = 1.8f;
    private const float MaxStepHeight = 0.35f;

    public Camera3D CameraRef { get; set; }

    private Node3D _visual;

    public override void _Ready()
    {
        FloorSnapLength = 0.4f; // continua "no chão" ao descer do meio-fio

        AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = Radius, Height = Height },
            Position = new Vector3(0, Height / 2, 0),
        });

        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        _visual.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = Radius, BottomRadius = Radius, Height = Height, RadialSegments = 16 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#ef476f") },
            Position = new Vector3(0, Height / 2, 0),
        });

        // "Nariz" para mostrar para onde o jogador está virado.
        _visual.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.25f, 0.25f, 0.3f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#ffd166") },
            Position = new Vector3(0, Height * 0.75f, Radius + 0.1f),
        });
    }

    public override void _PhysicsProcess(double delta)
    {
        var dt = (float)delta;
        var input = Input.GetVector("move_left", "move_right", "move_up", "move_down");

        var direction = Vector3.Zero;
        if (input != Vector2.Zero && CameraRef != null)
        {
            var basis = CameraRef.GlobalTransform.Basis;
            var right = new Vector3(basis.X.X, 0, basis.X.Z).Normalized();
            var forward = new Vector3(-basis.Z.X, 0, -basis.Z.Z).Normalized();
            direction = (right * input.X - forward * input.Y).LimitLength(1f);
        }

        var speed = Input.IsActionPressed("sprint") ? RunSpeed : WalkSpeed;
        if (IsOnFloor() && direction != Vector3.Zero)
            TryStepUp(direction * speed * dt);

        var velocity = Velocity;
        velocity.X = direction.X * speed;
        velocity.Z = direction.Z * speed;
        velocity.Y = IsOnFloor() ? 0f : velocity.Y - Gravity * dt;
        Velocity = velocity;
        MoveAndSlide();

        if (direction.LengthSquared() > 0.01f)
        {
            var targetYaw = Mathf.Atan2(direction.X, direction.Z);
            var yaw = Mathf.LerpAngle(_visual.Rotation.Y, targetYaw, 1f - Mathf.Exp(-15f * dt));
            _visual.Rotation = new Vector3(0, yaw, 0);
        }
    }

    /// <summary>
    /// Sobe degraus baixos (meio-fio, calçada): se algo bloqueia à frente na altura do pé,
    /// mas o caminho está livre um degrau acima, o jogador é colocado em cima do degrau.
    /// </summary>
    private void TryStepUp(Vector3 motion)
    {
        var probe = motion.Normalized() * Mathf.Max(motion.Length(), 0.1f);
        var from = GlobalTransform;
        if (!TestMove(from, probe))
            return; // nada à frente

        var up = Vector3.Up * MaxStepHeight;
        if (TestMove(from, up))
            return; // sem espaço acima

        var raised = from.Translated(up);
        if (TestMove(raised, probe))
            return; // continua bloqueado: é uma parede, não um degrau

        var ahead = raised.Translated(probe);
        var hit = new KinematicCollision3D();
        if (!TestMove(ahead, -up, hit))
            return; // não há chão logo à frente

        GlobalPosition = ahead.Origin + hit.GetTravel();
    }
}
