using CidadeSandbox.Core;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Cena de jogo: chão, cruzamento com prédios, iluminação, jogador (cilindro), câmera e HUD.
/// O mundo 3D é desenhado pelo <see cref="PixelRenderer"/> em baixa resolução (visual pixel art);
/// o HUD fica em resolução cheia por cima.
/// Esc volta ao menu principal.
/// </summary>
public partial class Game : Node
{
    private const string MenuScene = "res://scenes/MainMenu.tscn";

    private PixelRenderer _renderer;
    private IsoCamera _camera;
    private bool _devWalk;
    private Player _player;

    public override void _Process(double delta)
    {
        // Teste "--trace": posição na tela (pixels reais) do jogador e de um ponto fixo do chão, a cada frame.
        if (!DevArgs.Has("--trace") || _player == null)
            return;
        // Simula o que aparece: o ponto cai num pixel inteiro da renderização, que é ampliado e deslocado.
        var scale = _renderer.Scale;
        Vector2 OnScreen(Vector3 p) => _camera.UnprojectPosition(p).Floor() * scale + _renderer.DisplayOffset;
        var player = OnScreen(_player.GetGlobalTransformInterpolated().Origin + Vector3.Up);
        var ground = OnScreen(new Vector3(-20, 0, -20));
        GD.Print($"[trace] {player.X:F1} {player.Y:F1} {ground.X:F1} {ground.Y:F1} {delta * 1000:F1}");
    }

    public override void _PhysicsProcess(double delta)
    {
        // Teste automático: "--walk" segura andar para cima + correr a cada frame
        // (o Godot solta as teclas se a janela perder o foco).
        if (_devWalk)
        {
            Input.ActionPress("move_up");
            Input.ActionPress("sprint");
        }
    }

    public override void _Ready()
    {
        InputSetup.Ensure();

        _renderer = new PixelRenderer { Name = "PixelRenderer" };
        AddChild(_renderer);
        var world = _renderer.World;

        world.AddChild(new Ground { Name = "Ground" });
        StreetBuilder.Build(world);
        BuildLighting(world);

        var player = new Player { Name = "Player", Position = new Vector3(0, 0.1f, 0) };
        world.AddChild(player);

        _camera = new IsoCamera { Name = "Camera", Target = player };
        world.AddChild(_camera);
        player.CameraRef = _camera;
        _renderer.Camera = _camera;
        _camera.PixelSnap = !DevArgs.Has("--no-snap"); // teste: compara sem o encaixe

        AddChild(new OcclusionFader { Name = "OcclusionFader", Target = player, CameraRef = _camera });

        BuildHud();

        _devWalk = DevArgs.Has("--walk");
        _player = player;
        if (DevArgs.Has("--trace"))
        {
            ProcessPriority = 100; // mede depois de câmera e jogador atualizarem
            GD.Print($"[DevArgs] monitor: {DisplayServer.ScreenGetRefreshRate():F2} Hz · resolução: {DisplayServer.ScreenGetSize()} · " +
                     $"max_fps: {Engine.MaxFps} · vsync: {DisplayServer.WindowGetVsyncMode()} · física: {Engine.PhysicsTicksPerSecond} Hz");
        }
        DevArgs.CaptureIfRequested(this, "--shot-game", 2.5,
            () => GD.Print($"[DevArgs] posição do jogador: {player.GlobalPosition} · FPS: {Engine.GetFramesPerSecond()}"));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (GameSettings.HandleGlobalInput(e))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (e.IsActionPressed("pause"))
        {
            GetTree().ChangeSceneToFile(MenuScene);
            return;
        }

        if (e is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp) _camera.Zoom(-1);
            else if (mouse.ButtonIndex == MouseButton.WheelDown) _camera.Zoom(1);
        }
    }

    private static void BuildLighting(Node3D world)
    {
        // Sol de fim de tarde, vindo de um ângulo que ilumina as faces viradas para a câmera de forma diferente.
        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = new Color("#fff1d6"),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 120f,
            RotationDegrees = new Vector3(-50, 75, 0),
        };
        world.AddChild(sun);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("#8fd0e8"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("#c4cfe8"),
            AmbientLightEnergy = 0.7f,
        };
        world.AddChild(new WorldEnvironment { Name = "Environment", Environment = env });
    }

    private void BuildHud()
    {
        var hud = new CanvasLayer { Name = "HUD" };
        AddChild(hud);

        var help = new Label
        {
            Text = "WASD / setas: mover   ·   Shift: correr   ·   Roda do mouse: zoom   ·   F11: tela cheia   ·   Esc: menu",
        };
        help.AddThemeFontSizeOverride("font_size", 22);
        help.AddThemeColorOverride("font_color", new Color("#fff4e0"));
        help.AddThemeColorOverride("font_outline_color", new Color("#1b1035"));
        help.AddThemeConstantOverride("outline_size", 8);
        help.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        help.OffsetLeft = 24;
        help.OffsetTop = -56;
        help.OffsetBottom = -20;
        hud.AddChild(help);
    }
}
