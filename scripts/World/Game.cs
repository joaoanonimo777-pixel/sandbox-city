using CidadeSandbox.Core;
using CidadeSandbox.World.Characters;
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
    private Label _densityLabel;
    private Label _densityValue;

    public override void _Process(double delta)
    {
        UpdateDensityLabel();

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
        // Teste automático: "--walk" segura andar para cima + correr a cada frame ("--walk=slow": só andar)
        // (o Godot solta as teclas se a janela perder o foco).
        if (_devWalk)
        {
            Input.ActionPress("move_up");
            if (DevArgs.Value("--walk") != "slow")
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

        // Carros de referência parados ao lado do jogador (para comparar escala e densidade de pixels).
        world.AddChild(new CarProp
        {
            Name = "Supercar", ModelPath = "res://assets/vehicles/supercar.glb",
            Position = new Vector3(3.5f, 0, -1.5f), RotationDegrees = new Vector3(0, -120, 0),
        });
        world.AddChild(new CarProp
        {
            Name = "MuscleCar", ModelPath = "res://assets/vehicles/muscle_car.glb",
            Position = new Vector3(-3.5f, 0, 1.5f), RotationDegrees = new Vector3(0, -150, 0),
        });

        if (DevArgs.Has("--pose-test"))
            SpawnPoseTest(world);
        else
            SpawnCharacters(world);

        var player = new Player { Name = "Player", Position = new Vector3(0, 0.1f, 0) };
        world.AddChild(player);

        _camera = new IsoCamera { Name = "Camera", Target = player };
        world.AddChild(_camera);
        player.CameraRef = _camera;
        _renderer.Camera = _camera;
        _camera.PixelSnap = !DevArgs.Has("--no-snap"); // teste: compara sem o encaixe

        AddChild(new OcclusionFader { Name = "OcclusionFader", Target = player, CameraRef = _camera });

        BuildHud();

        // Testes: "--person=40" (densidade) e "--view=N" (degraus de enquadramento; negativo aproxima).
        if (int.TryParse(DevArgs.Value("--person"), out var personPx))
            _densityIndex = Mathf.Max(0, System.Array.IndexOf(PersonHeights, personPx));
        if (int.TryParse(DevArgs.Value("--view"), out var viewSteps))
            _viewIndex = Mathf.Clamp(_viewIndex + viewSteps, 0, ViewHeights.Length - 1);
        ApplyDensity();

        _devWalk = DevArgs.Has("--walk");
        _player = player;
        if (DevArgs.Has("--trace"))
        {
            ProcessPriority = 100; // mede depois de câmera e jogador atualizarem
            GD.Print($"[DevArgs] monitor: {DisplayServer.ScreenGetRefreshRate():F2} Hz · resolução: {DisplayServer.ScreenGetSize()} · " +
                     $"max_fps: {Engine.MaxFps} · vsync: {DisplayServer.WindowGetVsyncMode()} · física: {Engine.PhysicsTicksPerSecond} Hz");
        }
        var shotDelay = double.TryParse(DevArgs.Value("--shot-delay"), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 2.5;
        DevArgs.CaptureIfRequested(this, "--shot-game", shotDelay,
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

        if (e.IsActionPressed("density_up")) { ChangeDensity(1); return; }
        if (e.IsActionPressed("density_down")) { ChangeDensity(-1); return; }

        if (e is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp) ChangeView(-1);
            else if (mouse.ButtonIndex == MouseButton.WheelDown) ChangeView(1);
        }
    }

    // ------------------------------------------------------------------ teste de densidade de pixels
    //
    // Duas coisas separadas:
    // - densidade: quantos pixels uma pessoa de 1,80 m ocupa (define o tamanho do pixel);
    // - enquadramento: quantos metros da cidade cabem na altura da tela (o "zoom").
    // A resolução base sai das duas: base = pixels por metro × metros visíveis.

    /// <summary>Altura de uma pessoa de 1,80 m na tela, em pixels do jogo.</summary>
    private static readonly int[] PersonHeights = { 16, 20, 28, 40, 50, 60 };

    /// <summary>
    /// Metros do mundo que cabem na altura da tela.
    /// 18,6 m com pessoa de 40 px dá base 540p (1080 / 2): exata em 1080p (2x) e 4K (4x).
    /// </summary>
    private static readonly float[] ViewHeights = { 10f, 14f, 18.6f, 24f, 30f };

    /// <summary>Em pé, 1,80 m aparece encurtado pela inclinação da câmera (40°).</summary>
    private static readonly float PersonScreenMeters = 1.8f * Mathf.Cos(Mathf.DegToRad(40));

    // Padrão escolhido: pessoa de 40 px (~29 px/m), base 540p.
    private int _densityIndex = 3;   // 40 px
    private int _viewIndex = 2;      // 18,6 m

    private void ChangeDensity(int step)
    {
        _densityIndex = Mathf.Clamp(_densityIndex + step, 0, PersonHeights.Length - 1);
        ApplyDensity();
    }

    private void ChangeView(int step)
    {
        _viewIndex = Mathf.Clamp(_viewIndex + step, 0, ViewHeights.Length - 1);
        ApplyDensity();
    }

    private void ApplyDensity()
    {
        var pixelsPerMeter = PersonHeights[_densityIndex] / PersonScreenMeters;
        _renderer.SetBaseHeight(Mathf.RoundToInt(pixelsPerMeter * ViewHeights[_viewIndex]));
        // Se a base foi limitada pela altura da tela, mantém a densidade e mostra menos área.
        _camera.PixelsPerMeter = pixelsPerMeter;
    }

    /// <summary>
    /// Dois personagens de teste ao lado do jogador (regata clara + bermuda bege; top escuro + short
    /// jeans) e pedestres com roupa sorteada nas calçadas. Todos parados por enquanto.
    /// </summary>
    private static void SpawnCharacters(Node3D world)
    {
        world.AddChild(new Npc
        {
            Name = "TesteRegata", Position = new Vector3(1.3f, 0, 1.9f), RotationDegrees = new Vector3(0, 45, 0),
            Outfit = new Outfit
            {
                Skin = new Color("#d9a27a"), Hair = new Color("#3a2a1e"),
                Top = TopType.TankTop, TopColor = new Color("#dcdcd6"),
                Bottom = BottomType.Shorts, BottomColor = new Color("#a08a64"),
                CrewSocks = true, SockColor = new Color("#f2f2ee"), ShoeColor = new Color("#ececea"),
            },
        });
        world.AddChild(new Npc
        {
            Name = "TesteTop", Female = true, Position = new Vector3(2.2f, 0, 1.4f), RotationDegrees = new Vector3(0, 45, 0),
            Outfit = new Outfit
            {
                Skin = new Color("#b97f58"), Hair = new Color("#1e1612"),
                Top = TopType.CropTop, TopColor = new Color("#2c2c2e"),
                Bottom = BottomType.ShortShorts, BottomColor = new Color("#8fb3d6"),
                ShoeColor = new Color("#232325"),
            },
        });

        // Pedestres nas calçadas (faixa de 6 a 10 m do centro das ruas): a maioria vai e volta
        // andando por um trecho da calçada, alguns correm e alguns ficam parados.
        // --seed=N repete o mesmo sorteio (para comparar prints).
        var rng = int.TryParse(DevArgs.Value("--seed"), out var seed) ? new System.Random(seed) : new System.Random();
        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        for (var i = 0; i < 18; i++)
        {
            var sx = rng.Next(2) == 0 ? -1f : 1f;
            var sz = rng.Next(2) == 0 ? -1f : 1f;
            var alongX = rng.Next(2) == 0;
            var across = StreetBuilder.RoadHalfWidth + Range(0.6f, 3.4f);
            var from = StreetBuilder.RoadHalfWidth + Range(0.6f, 4f);
            var to = from + Range(5f, 10f);
            Vector3 At(float along) => alongX
                ? new Vector3(sx * along, StreetBuilder.SidewalkHeight, sz * across)
                : new Vector3(sx * across, StreetBuilder.SidewalkHeight, sz * along);

            var kind = rng.NextDouble();   // < 0,15 parado · < 0,3 correndo · resto andando
            var female = rng.Next(2) == 0;
            world.AddChild(new Npc
            {
                Name = $"Pedestre_{i}", Female = female, Outfit = Outfit.Random(rng, female),
                Position = At(Range(from, to)), RotationDegrees = new Vector3(0, rng.Next(360), 0),
                RouteStart = kind < 0.15 ? null : At(from),
                RouteEnd = kind < 0.15 ? null : At(to),
                WalkSpeed = kind < 0.3 ? Range(3.8f, 5f) : Range(1.1f, 1.7f),
            });
        }
    }
    /// <summary>
    /// Teste ("--pose-test"): três bonecos de perfil para a câmera, animando no lugar
    /// (parado, andando e correndo), para conferir as poses.
    /// </summary>
    private static void SpawnPoseTest(Node3D world)
    {
        // Direita da câmera no chão (a câmera isométrica olha de +X/+Z).
        var right = new Vector3(1, 0, -1).Normalized();
        var yaw = Mathf.Atan2(right.X, right.Z);
        float[] speeds = { 0f, 1.6f, 5f };
        for (var i = 0; i < speeds.Length; i++)
        {
            var model = new HumanModel
            {
                Name = $"Pose_{i}", Speed = speeds[i],
                Outfit = new Outfit
                {
                    Skin = new Color("#e3b48f"), Hair = new Color("#2e2018"), Top = TopType.TShirt,
                    TopColor = new Color("#ef476f"), Bottom = BottomType.Pants, BottomColor = new Color("#2b3f63"),
                    ShoeColor = new Color("#f2f2ee"),
                },
                Position = right * (i - 1) * 1.6f + new Vector3(1.5f, 0, 1.5f),
                Rotation = new Vector3(0, yaw, 0),
            };
            world.AddChild(model);
        }
    }

    private static void BuildLighting(Node3D world)    {
        // Sol de fim de tarde, vindo de um ângulo que ilumina as faces viradas para a câmera de forma diferente.
        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = new Color("#fff1d6"),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            // A câmera fica a 40 m da cena: uma única cascata até 70 m cobre tudo o que aparece
            // com resolução alta. Com o padrão (4 cascatas até 120 m) a cena caía na cascata mais
            // grosseira e braços e pernas finos sumiam da sombra. Bias baixo pelo mesmo motivo.
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 70f,
            ShadowBias = 0.03f,
            ShadowNormalBias = 0.3f,
            RotationDegrees = new Vector3(-50, 75, 0),
        };
        world.AddChild(sun);
        // Sombra dura (sem desfoque): combina com o pixel art e não apaga membros finos.
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.Hard);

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
            Text = "WASD / setas: mover   ·   Shift: correr   ·   Roda do mouse: zoom   ·   − / +: densidade de pixels   ·   F11: tela cheia   ·   Esc: menu",
        };
        StyleHudLabel(help);
        help.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        help.OffsetLeft = 24;
        help.OffsetTop = -56;
        help.OffsetBottom = -20;
        hud.AddChild(help);

        // Painel de teste: botões − / + de densidade e os números da imagem.
        var panel = new VBoxContainer { Position = new Vector2(24, 20) };
        panel.AddThemeConstantOverride("separation", 8);
        hud.AddChild(panel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);
        row.AddChild(HudButton("−", () => ChangeDensity(-1)));
        _densityValue = new Label { CustomMinimumSize = new Vector2(330, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        StyleHudLabel(_densityValue);
        _densityValue.AddThemeFontSizeOverride("font_size", 30);
        row.AddChild(_densityValue);
        row.AddChild(HudButton("+", () => ChangeDensity(1)));

        _densityLabel = new Label();
        StyleHudLabel(_densityLabel);
        panel.AddChild(_densityLabel);
    }

    private static Button HudButton(string text, System.Action onPressed)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(64, 56),
            FocusMode = Control.FocusModeEnum.None, // não rouba as setas/WASD
        };
        button.AddThemeFontSizeOverride("font_size", 32);
        button.Pressed += onPressed;
        return button;
    }

    private static void StyleHudLabel(Label label)
    {
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", new Color("#fff4e0"));
        label.AddThemeColorOverride("font_outline_color", new Color("#1b1035"));
        label.AddThemeConstantOverride("outline_size", 8);
    }

    /// <summary>Mostra a resolução base, a ampliação e quantos pixels uma pessoa de 1,80 m ocupa.</summary>
    private void UpdateDensityLabel()
    {
        if (_densityLabel == null)
            return;
        var ppm = _camera.PixelsPerMeter;
        var mode = GameSettings.PixelPerfect ? "pixel perfeito" : "preencher";
        var limited = _renderer.BaseHeight >= _renderer.MaxBaseHeight ? " (limitada pela altura da tela)" : "";
        _densityValue.Text = $"Pessoa ≈ {PersonHeights[_densityIndex]} px";
        _densityLabel.Text =
            $"{ppm:0} px por metro · carro de 4,5 m ≈ {4.5f * ppm:0} px de comprimento\n" +
            $"Base {_renderer.BaseHeight}p{limited} · ampliação {_renderer.Scale:0.##}x ({mode})\n" +
            $"Área visível ≈ {_renderer.BaseHeight / ppm:0} m de altura";
    }
}
