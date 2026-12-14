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
        PlaceCopyButtons();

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
            foreach (var dir in (DevArgs.Value("--walk-dir") ?? "up").Split('+'))   // --walk-dir=down+left
                Input.ActionPress("move_" + dir);
            if (DevArgs.Value("--walk") != "slow")
                Input.ActionPress("sprint");
        }
    }

    public override void _Ready()
    {
        InputSetup.Ensure();
        // Antes de criar as pessoas: no modo sprite elas nem carregam o modelo 3D.
        HumanModel.SpritesEnabled = !DevArgs.Has("--3d");
        if (float.TryParse(DevArgs.Value("--people-ppm"), System.Globalization.CultureInfo.InvariantCulture, out var peoplePpm))
            SpritePerson.Density = peoplePpm;   // teste: densidade só do personagem
        HumanModel.Edge = DevArgs.Has("--full-edge") ? SpriteEdge.FullBlack
            : DevArgs.Has("--shadow-edge") ? SpriteEdge.ShadowTone : SpriteEdge.ShadowBlack;

        _renderer = new PixelRenderer { Name = "PixelRenderer" };
        AddChild(_renderer);
        var world = _renderer.World;

        world.AddChild(new Ground { Name = "Ground" });
        if (!DevArgs.Has("--accessory-sheet"))   // a folha de referência fica sobre o chão liso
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

        if (DevArgs.Has("--accessory-sheet"))
        {
            foreach (var car in world.GetChildren())
                if (car is CarProp)
                    car.QueueFree();
            SpawnAccessorySheet(world);
        }
        else if (DevArgs.Has("--pose-test"))
            SpawnPoseTest(world);
        else
            SpawnCharacters(world);

        var player = new Player { Name = "Player", Position = new Vector3(0, 0.1f, 0) };
        if (DevArgs.Has("--accessory-sheet"))
            player.Visible = false;
        world.AddChild(player);

        _camera = new IsoCamera { Name = "Camera", Target = player };
        world.AddChild(_camera);
        if (!DevArgs.Has("--no-outline"))
            _camera.AddChild(OutlinePass.Create(world.GetNode<DirectionalLight3D>("Sun").GlobalTransform.Basis.Z)); // contorno de 1 px
        player.CameraRef = _camera;
        _renderer.Camera = _camera;
        _camera.PixelSnap = !DevArgs.Has("--no-snap"); // teste: compara sem o encaixe

        AddChild(new OcclusionFader { Name = "OcclusionFader", Target = player, CameraRef = _camera });

        BuildHud();
        var editor = new UI.OutfitEditor { Name = "OutfitEditor", Target = player.Visual };
        editor.CopyRequested += LeaveCopy;
        GetNode("HUD").AddChild(editor);
        if (DevArgs.Has("--open-editor"))
            Callable.From(editor.Toggle).CallDeferred();   // teste: abre o painel do visual
        // --style-test: jogador sem camisa com todos os acessórios e tatuagens (para avaliar em pixels);
        // com --glasses, óculos no lugar do tapa-olho; --chain=short ou --chain=cross trocam a corrente.
        if (DevArgs.Has("--style-test"))
            player.Visual.Apply(player.Visual.Female, player.Visual.Outfit with
            {
                Top = TopType.None, Bottom = BottomType.ShortShorts,
                Accessories = StyleTestAccessories(), Tattoos = StyleTestTattoos(),
            });
        if (DevArgs.Has("--accessory-sheet") || DevArgs.Has("--only-people") || DevArgs.Has("--hide-sprites"))
            ((CanvasLayer)GetNode("HUD")).Visible = false;
        if (DevArgs.Has("--outfit-editor"))
            editor.Toggle();
        if (DevArgs.Has("--leave-copy"))
            Callable.From(LeaveCopy).CallDeferred();   // teste: cópia no ponto de partida

        // Testes: "--person=40" (densidade) e "--view=N" (degraus de enquadramento; negativo aproxima).
        if (int.TryParse(DevArgs.Value("--person"), out var personPx))
            _densityIndex = Mathf.Max(0, System.Array.IndexOf(PersonHeights, personPx));
        if (int.TryParse(DevArgs.Value("--view"), out var viewSteps))
            _viewIndex = Mathf.Clamp(_viewIndex + viewSteps, 0, ViewHeights.Length - 1);
        ApplyDensity();

        _devWalk = DevArgs.Has("--walk") || DevArgs.Value("--walk") != null;
        _player = player;
        if (DevArgs.Has("--trace"))
        {
            ProcessPriority = 100; // mede depois de câmera e jogador atualizarem
            GD.Print($"[DevArgs] monitor: {DisplayServer.ScreenGetRefreshRate():F2} Hz · resolução: {DisplayServer.ScreenGetSize()} · " +
                     $"max_fps: {Engine.MaxFps} · vsync: {DisplayServer.WindowGetVsyncMode()} · física: {Engine.PhysicsTicksPerSecond} Hz");
        }
        var shotDelay = double.TryParse(DevArgs.Value("--shot-delay"), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 2.5;
        if (DevArgs.Has("--perf"))
            MeasurePerformance();
        if (DevArgs.Has("--only-people"))
            OnlyPeople(world);
        DevArgs.CaptureIfRequested(this, "--shot-game", shotDelay,
            () => GD.Print($"[DevArgs] posição do jogador: {player.GlobalPosition} · FPS: {Engine.GetFramesPerSecond()}"));
    }

    /// <summary>Teste de densidade: esconde tudo menos as pessoas, sobre um fundo magenta (para recortar).</summary>
    private static void OnlyPeople(Node3D world)
    {
        foreach (var node in world.GetChildren())
            if (node is Node3D n and not (Npc or Player or DirectionalLight3D))
                n.Visible = false;
        world.GetNode<WorldEnvironment>("Environment").Environment.BackgroundColor = new Color(1, 0, 1);
    }

    /// <summary>
    /// Teste "--perf": espera 4 s, mede 300 quadros (tempo de script, física e de desenho na CPU e
    /// na GPU, chamadas de desenho) e imprime as médias. O limite de 60 FPS continua ligado.
    /// </summary>
    private async void MeasurePerformance()
    {
        RenderingServer.ViewportSetMeasureRenderTime(_renderer.ViewportRid, true);
        await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
        double process = 0, physics = 0, cpu = 0, gpu = 0, calls = 0, objects = 0;
        const int frames = 300;
        for (var i = 0; i < frames; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            process += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
            physics += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000;
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(_renderer.ViewportRid);
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(_renderer.ViewportRid);
            calls += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            objects += Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
        }
        GD.Print($"[Perf] {(HumanModel.SpritesEnabled ? "sprite" : "3D")}: script {process / frames:F2} ms · física {physics / frames:F2} ms · " +
                 $"desenho CPU {cpu / frames:F2} ms · GPU {gpu / frames:F2} ms · {calls / frames:F0} chamadas · {objects / frames:F0} objetos · " +
                 $"memória {OS.GetStaticMemoryUsage() / 1048576.0:F0} MB · FPS {Engine.GetFramesPerSecond():F0}");
        GetTree().Quit();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("copy_player") && !e.IsEcho())
        {
            LeaveCopy();
            GetViewport().SetInputAsHandled();
            return;
        }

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
    private static readonly int[] PersonHeights = { 16, 20, 28, 40, 47, 50, 60 };

    /// <summary>
    /// Metros do mundo que cabem na altura da tela.
    /// 15,85 m com 47 px (34 px/m) dá base 540p (1080 / 2): exata em 1080p (2x) e 4K (4x).
    /// </summary>
    private static readonly float[] ViewHeights = { 10f, 14f, 15.85f, 18.6f, 24f, 30f };

    /// <summary>Em pé, 1,80 m aparece encurtado pela inclinação da câmera (40°).</summary>
    private static readonly float PersonScreenMeters = 1.8f * Mathf.Cos(Mathf.DegToRad(40));

    // Padrão escolhido: 34 px/m (pessoa de 1,80 m com 47 px), base 540p.
    private int _densityIndex = 4;   // 47 px
    private int _viewIndex = 2;      // 15,85 m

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
        // "--ppm=N": densidade exata (teste de densidade dos sprites).
        var pixelsPerMeter = float.TryParse(DevArgs.Value("--ppm"), System.Globalization.CultureInfo.InvariantCulture, out var ppm)
            ? ppm : PersonHeights[_densityIndex] / PersonScreenMeters;
        _renderer.SetBaseHeight(Mathf.RoundToInt(pixelsPerMeter * ViewHeights[_viewIndex]));
        // Se a base foi limitada pela altura da tela, mantém a densidade e mostra menos área.
        _camera.PixelsPerMeter = pixelsPerMeter;
        _renderer.SetPeopleDensity(SpritePerson.Density, pixelsPerMeter);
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
                Socks = SockType.Crew, SockColor = new Color("#f2f2ee"), ShoeColor = new Color("#ececea"),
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
        // andando por um trecho da calçada e alguns ficam parados.
        // --seed=N repete o mesmo sorteio (para comparar prints).
        var rng = int.TryParse(DevArgs.Value("--seed"), out var seed) ? new System.Random(seed) : new System.Random();
        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        // "--crowd=N": N pedestres (teste de desempenho); mede quanto tempo leva para criar todos.
        var count = int.TryParse(DevArgs.Value("--crowd"), out var crowd) ? crowd : 18;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < count; i++)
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

            var kind = rng.NextDouble();   // < 0,15 parado · resto andando (ninguém corre por enquanto)
            var female = rng.Next(2) == 0;
            world.AddChild(new Npc
            {
                Name = $"Pedestre_{i}", Female = female, Outfit = Outfit.Random(rng, female),
                Position = At(Range(from, to)), RotationDegrees = new Vector3(0, rng.Next(360), 0),
                RouteStart = kind < 0.15 ? null : At(from),
                RouteEnd = kind < 0.15 ? null : At(to),
                WalkSpeed = Range(1.1f, 1.7f),
            });
        }
        if (DevArgs.Has("--perf"))
            GD.Print($"[Perf] criar {count} pedestres: {clock.Elapsed.TotalMilliseconds:F0} ms");
    }
    /// <summary>
    /// Folha de referência ("--accessory-sheet"): uma linha por acessório (a primeira sem nenhum) e
    /// uma coluna por direção, parados no quadro 0 da respiração; homem à esquerda, mulher à
    /// direita. Com "--view=4" a tela fica em 1:1 e a captura sai pixel a pixel como no jogo.
    /// </summary>
    private static void SpawnAccessorySheet(Node3D world)
    {
        var right = new Vector3(1, 0, -1).Normalized();   // direita da tela, no chão
        var away = new Vector3(-1, 0, -1).Normalized();   // para cima na tela, no chão
        var rows = new Accessory[Characters.Accessories.All.Length + 1];
        Characters.Accessories.All.CopyTo(rows, 1);
        // "--tattoo-sheet": em vez de acessórios, a linha N tem o N-ésimo desenho de cada região.
        var tattooSheet = DevArgs.Has("--tattoo-sheet");
        if (tattooSheet)
            rows = new Accessory[4];
        // "--beard-sheet": uma linha por estilo de barba (a primeira sem).
        var beardSheet = DevArgs.Has("--beard-sheet");
        if (beardSheet)
            rows = new Accessory[Tattoos.Beards.Length + 1];
        // "--hair-sheet": uma linha por penteado (a primeira raspada).
        var hairSheet = DevArgs.Has("--hair-sheet");
        if (hairSheet)
            rows = new Accessory[(int)HairStyle.SidePart + 1];
        // "--garment-sheet": golas, cinto, meias, calçados, brincos e lentes (ver GarmentRow).
        var garmentSheet = DevArgs.Has("--garment-sheet");
        if (garmentSheet)
            rows = new Accessory[11];
        // "--female-hair": as linhas mostram os penteados femininos.
        var hairOffset = DevArgs.Has("--female-hair") ? (int)HairStyle.SidePart : 0;
        foreach (var female in new[] { false, true })
            for (var r = 0; r < rows.Length; r++)
                for (var c = 0; c < SpriteBaker.Directions; c++)
                {
                    var n = SpriteBaker.Directions;
                    var column = c + (female ? n + 1 : 0) - (n + 0.5f);
                    var outfit = new Outfit
                        {
                            Skin = new Color("#e3b48f"), Hair = new Color(hairSheet ? "#7a5432" : "#2e2018"),
                            Top = female ? TopType.TankTop : TopType.None, TopColor = new Color("#f2f2ee"),
                            Bottom = tattooSheet ? BottomType.ShortShorts : BottomType.Pants, BottomColor = new Color("#2b3f63"), ShoeColor = new Color("#f2f2ee"),
                            // O cigarro vem com a corrente, para ver um passando por cima do outro.
                            Accessories = rows[r] == Accessory.Cigarette ? rows[r] | Accessory.Chain : rows[r],
                            // "--gloves": cada linha com uma luva (nenhuma, longa, motoqueiro, sem dedos).
                            Gloves = DevArgs.Has("--gloves") ? (GloveType)(r % 4) : GloveType.None,
                            GloveColor = new Color("#5a3a28"),
                            Tattoos = tattooSheet ? TattoosRow(r) : new Tattoo[Tattoos.RegionCount],
                            Beard = beardSheet && r > 0 ? Tattoos.Beards[r - 1].Id : FacialHair.None,
                            HairStyle = hairSheet && r > 0 ? (HairStyle)(r + hairOffset) : HairStyle.None,
                    };
                    world.AddChild(new HumanModel
                    {
                        StartFemale = female,
                        StartOutfit = garmentSheet ? GarmentRow(r, outfit) : outfit,
                        Position = right * column * 1.4f + away * (4.1f - r) * 3.3f,
                        RotationDegrees = new Vector3(0, 45 + c * SpriteBaker.DirectionStep, 0),
                    });
                }
    }

    private static Color[] GreenGlasses()
    {
        var colors = Characters.Accessories.DefaultColors();
        colors[System.Array.IndexOf(Characters.Accessories.All, Accessory.Sunglasses)] = new Color("#1d5a34");
        return colors;
    }

    /// <summary>Linha da folha "--garment-sheet": uma combinação das peças novas por linha.</summary>
    private static Outfit GarmentRow(int r, Outfit o) => r switch
    {
        0 => o with { Top = TopType.TShirt, TopColor = new Color("#3d6fa8"), Neckline = Neckline.VNeck, Shoes = ShoeType.Boots, ShoeColor = new Color("#5a3a28"), Accessories = Accessory.Cap, HairStyle = HairStyle.Afro },
        1 => o with { Top = TopType.TShirt, TopColor = new Color("#f2f2ee"), Outer = OuterType.OpenShirt, OuterColor = new Color("#a8322d"), Accessories = Accessory.Hat, HairStyle = HairStyle.Quiff },
        2 => o with { Top = TopType.TShirt, Outer = OuterType.Jacket, OuterColor = new Color("#e8c24a"), Bottom = BottomType.Sweatpants, BottomColor = new Color("#8c8c8c"), Accessories = Accessory.TopHat, HairStyle = HairStyle.Puff },
        3 => o with { Top = TopType.TShirt, Outer = OuterType.Hoodie, OuterColor = new Color("#454c57"), Bottom = BottomType.Sweatpants, BottomColor = new Color("#2a2a2c"), Accessories = Accessory.Beret, HairStyle = HairStyle.Afro },
        4 => o with { Top = TopType.TankTop, TopColor = new Color("#2a2a2c"), Outer = OuterType.FurCoat, OuterColor = new Color("#7a5432"), Bottom = BottomType.Skirt, BottomColor = new Color("#2a2a2c"), Accessories = Accessory.CapBack, HairStyle = HairStyle.Curly },
        5 => o with { Top = TopType.LongSleeve, TopColor = new Color("#f2f2ee"), Outer = OuterType.BlazerClosed, OuterColor = new Color("#1f3550"), Tie = TieType.Tie, BottomColor = new Color("#1f3550"), ShoeColor = new Color("#111216"), Accessories = Accessory.CowboyHat, HairStyle = HairStyle.Long },
        6 => o with { Top = TopType.LongSleeve, TopColor = new Color("#f2f2ee"), Outer = OuterType.BlazerOpen, OuterColor = new Color("#2a2a2c"), Tie = TieType.BowTie, TieColor = new Color("#111216"), BottomColor = new Color("#2a2a2c") },
        _ => o with { Top = r switch { 7 => TopType.Dress, 8 => TopType.LongDress, 9 => TopType.TightDress, _ => TopType.TightLongDress }, TopColor = new Color("#3f7a4a"), Shoes = ShoeType.Heels, ShoeColor = new Color("#111216") },
    };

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
                StartOutfit = new Outfit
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

    /// <summary>Direção do sol (também usada para gerar a luz dos sprites dos personagens).</summary>
    public static readonly Vector3 SunRotationDegrees = new(-50, 75, 0);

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
            RotationDegrees = SunRotationDegrees,
            Layers = 1 | SpritePerson.VisualLayer,   // ilumina também a camada própria das pessoas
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

    // ------------------------------------------------------------------ cópias para comparar

    private readonly System.Collections.Generic.List<(Npc Copy, Button Close)> _copies = new();

    /// <summary>Deixa uma cópia parada do jogador onde ele está (mesmo visual e direção), com um X para excluir.</summary>
    private void LeaveCopy()
    {
        if (_player == null)
            return;
        var copy = new Npc
        {
            Name = "Copia",
            Female = _player.Visual.Female,
            Outfit = _player.Visual.Outfit,
            Position = _player.GlobalPosition,
            Rotation = new Vector3(0, _player.Visual.GlobalRotation.Y, 0),
        };
        _player.GetParent().AddChild(copy);
        copy.CollisionLayer = 0;   // o jogador atravessa a cópia (ela nasce em cima dele)

        var close = new Button { Text = "X", TooltipText = "Excluir cópia", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30, 30) };
        close.Pressed += () =>
        {
            _copies.RemoveAll(c => c.Close == close);
            copy.QueueFree();
            close.QueueFree();
        };
        GetNode("HUD").AddChild(close);
        _copies.Add((copy, close));
        PlaceCopyButtons();
    }

    /// <summary>Mantém o X de cada cópia logo acima da cabeça dela, na tela.</summary>
    private void PlaceCopyButtons()
    {
        foreach (var (copy, close) in _copies)
        {
            var head = copy.GlobalPosition + Vector3.Up * 2.55f;
            close.Visible = !_camera.IsPositionBehind(head);
            close.Position = (_renderer.ToCanvas(head) - close.Size / 2).Round();
        }
    }

    private void BuildHud()
    {
        var hud = new CanvasLayer { Name = "HUD" };
        AddChild(hud);

        var help = new Label
        {
            Text = "WASD / setas: mover   ·   Shift: toque = trote, segurar = correr   ·   Roda do mouse: zoom   ·   − / +: densidade de pixels   ·   Tab: visual   ·   C: deixar cópia   ·   F11: tela cheia   ·   Esc: menu",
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

        // Personagem travado em 34 px/m por enquanto (teste de outras densidades: "--people-ppm=40").

        _densityLabel = new Label();
        StyleHudLabel(_densityLabel);
        panel.AddChild(_densityLabel);

        // Teste dos sprites pré-renderizados: liga em todas as pessoas (jogador e pedestres) e
        // escolhe a borda (preta na figura toda ou 4º tom só no lado da sombra).
        // Padrão: sprites com borda preta só na sombra. Testes: "--3d", "--full-edge", "--shadow-edge".
        var toggles = new HBoxContainer();
        toggles.AddThemeConstantOverride("separation", 12);
        panel.AddChild(toggles);
        string SpriteText() => HumanModel.SpritesEnabled ? "Pessoas: sprite" : "Pessoas: 3D";
        string EdgeText() => HumanModel.Edge switch
        {
            SpriteEdge.ShadowTone => "Borda: tom escuro na sombra",
            SpriteEdge.ShadowBlack => "Borda: preta na sombra",
            _ => "Borda: preta inteira",
        };
        Button spriteButton = null, edgeButton = null;
        spriteButton = HudToggle(SpriteText(), () =>
        {
            HumanModel.SpritesEnabled = !HumanModel.SpritesEnabled;
            spriteButton.Text = SpriteText();
        });
        edgeButton = HudToggle(EdgeText(), () =>
        {
            HumanModel.Edge = (SpriteEdge)(((int)HumanModel.Edge + 1) % 3);
            edgeButton.Text = EdgeText();
        });
        toggles.AddChild(spriteButton);
        toggles.AddChild(edgeButton);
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

    private static Button HudToggle(string text, System.Action onPressed)
    {
        var button = HudButton(text, onPressed);
        button.CustomMinimumSize = new Vector2(0, 44);
        button.AddThemeFontSizeOverride("font_size", 22);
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
        _densityValue.Text = $"Cenário {ppm:0} px/m";
        _densityLabel.Text =
            $"Pessoa de 1,80 m ≈ {Mathf.RoundToInt(PersonScreenMeters * SpritePerson.Density * HumanModel.Scale)} px · carro de 4,5 m ≈ {4.5f * ppm:0} px de comprimento\n" +
            $"Base {_renderer.BaseHeight}p{limited} · ampliação {_renderer.Scale:0.##}x ({mode})\n" +
            $"Área visível ≈ {_renderer.BaseHeight / ppm:0} m de altura";
    }

    /// <summary>
    /// Tatuagens do --style-test: um desenho por região; "--tattoos=N" escolhe a N-ésima opção de
    /// cada região (a que existir), para ver todas em poucas rodadas.
    /// </summary>
    private static Tattoo[] StyleTestTattoos()
    {
        var pick = int.TryParse(DevArgs.Value("--tattoos"), out var n) ? n : 0;
        var result = new Tattoo[Tattoos.RegionCount];
        for (var r = 0; r < result.Length; r++)
        {
            var designs = Tattoos.Of((TattooRegion)r);
            result[r] = designs[System.Math.Min(pick, designs.Length - 1)].Id;
        }
        return result;
    }

    private static Tattoo[] TattoosRow(int pick)
    {
        var result = new Tattoo[Tattoos.RegionCount];
        for (var r = 0; r < result.Length; r++)
        {
            var designs = Tattoos.Of((TattooRegion)r);
            result[r] = pick < designs.Length ? designs[pick].Id : Tattoo.None;
        }
        return result;
    }

    private static Accessory StyleTestAccessories()
    {
        var items = (Accessory)127 & ~(DevArgs.Has("--glasses") ? Accessory.EyePatch : Accessory.Sunglasses);
        return DevArgs.Value("--chain") switch
        {
            "short" => items & ~Accessory.Chain | Accessory.Choker,
            "cross" => items & ~Accessory.Chain | Accessory.CrossChain,
            _ => items,
        };
    }
}
