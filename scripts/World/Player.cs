using CidadeSandbox.World.Characters;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Jogador: o manequim que anda com WASD/setas. Como no GTA: segurar a direção anda, um toque no
/// Shift troca para trote (outro toque volta a andar) e segurar o Shift corre. Parar volta a andar.
/// O movimento é relativo à câmera, então "W" sempre vai para cima na tela.
/// </summary>
public partial class Player : CharacterBody3D
{
    private const float WalkSpeed = 2.0f;  // andar
    private const float JogSpeed = 3.4f;   // trote (toque no Shift)
    private const float RunSpeed = 5.0f;   // correr (segurando o Shift)
    private const float TapTime = 0.25f;   // Shift solto antes disso = toque
    private const float Acceleration = 9f; // m/s² para trocar de passo sem tranco
    private const float Braking = 40f;     // m/s² ao soltar: para em ~0,1 s, sem deslizar
    private const float ReleaseGrace = 0.09f; // soltando uma diagonal: as duas teclas raramente saem juntas
    private const float Gravity = 20f;
    private const float Radius = 0.3f * HumanModel.Scale;
    private const float Height = 1.8f * HumanModel.Scale;
    private const float MaxStepHeight = 0.35f;

    public Camera3D CameraRef { get; set; }

    private HumanModel _visual;
    private bool _jogging;
    private float _sprintHeld = -1f;   // tempo segurando o Shift (-1 = solto)
    private float _speed;
    private Vector3 _lastDirection;
    private bool _wasDiagonal;
    private float _releaseTimer;

    public HumanModel Visual => _visual;

    public override void _Ready()
    {
        FloorSnapLength = 0.4f; // continua "no chão" ao descer do meio-fio

        AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = Radius, Height = Height },
            Position = new Vector3(0, Height / 2, 0),
        });

        _visual = new HumanModel
        {
            Name = "Visual",
            StartOutfit = new Outfit
            {
                Skin = new Color("#e3b48f"), Hair = new Color("#2e2018"),
                Top = TopType.TShirt, TopColor = new Color("#ef476f"),
                Bottom = BottomType.Pants, BottomColor = new Color("#2b3f63"),
                ShoeColor = new Color("#f2f2ee"),
            },
        };
        AddChild(_visual);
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

        // Soltando uma diagonal (ex.: W+D), uma tecla sai um ou dois quadros antes da outra. Sem esta
        // espera, o boneco virava para o lado da tecla que ficou e parava olhando para lá.
        var diagonal = input.X != 0 && input.Y != 0;
        if (_wasDiagonal && !diagonal && direction != Vector3.Zero && _releaseTimer < ReleaseGrace)
        {
            _releaseTimer += dt;
            direction = _lastDirection;
        }
        else
        {
            _releaseTimer = 0f;
            _wasDiagonal = diagonal;
        }

        var moving = direction != Vector3.Zero;
        if (Input.IsActionJustPressed("sprint"))
            _sprintHeld = 0f;
        else if (_sprintHeld >= 0f && Input.IsActionPressed("sprint"))
            _sprintHeld += dt;
        if (Input.IsActionJustReleased("sprint"))
        {
            if (_sprintHeld is >= 0f and < TapTime && moving)
                _jogging = !_jogging;
            _sprintHeld = -1f;
        }
        if (!moving)
            _jogging = false;

        var running = _sprintHeld >= TapTime;
        var targetSpeed = !moving ? 0f : running ? RunSpeed : _jogging ? JogSpeed : WalkSpeed;
        _speed = Mathf.MoveToward(_speed, targetSpeed, (moving ? Acceleration : Braking) * dt);
        if (moving)
            _lastDirection = direction;
        var motion = _lastDirection * _speed;

        if (IsOnFloor() && moving)
            TryStepUp(motion * dt);

        var velocity = Velocity;
        velocity.X = motion.X;
        velocity.Z = motion.Z;
        velocity.Y = IsOnFloor() ? 0f : velocity.Y - Gravity * dt;
        Velocity = velocity;
        MoveAndSlide();

        var ground = GetRealVelocity();
        ground.Y = 0;
        _visual.Speed = ground.Length();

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
