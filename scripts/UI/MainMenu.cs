using System;
using CidadeSandbox.Core;
using Godot;

namespace CidadeSandbox.UI;

/// <summary>
/// Menu principal: Jogar, Opções e Sair. A interface é montada em código
/// para ficar fácil de ler, versionar e alterar.
/// </summary>
public partial class MainMenu : Control
{
    private const string GameScene = "res://scenes/Game.tscn";

    private static readonly Color Ink = new("#1b1035");
    private static readonly Color Gold = new("#ffd166");
    private static readonly Color Pink = new("#ef476f");
    private static readonly Color Cream = new("#fff4e0");

    private Control _mainButtons;
    private Control _optionsPanel;
    private Button _playButton;
    private Control _optionsFirst;

    public override void _Ready()
    {
        InputSetup.Ensure();
        GameSettings.LoadAndApplyOnce();

        // --background: testes automáticos sem atrapalhar quem está usando o PC (janela fora da tela,
        // sem pegar o foco). Junto, passar "--position -20000,-20000" evita que ela pisque ao abrir.
        if (DevArgs.Has("--background"))
        {
            var window = GetWindow();
            window.Mode = Window.ModeEnum.Windowed;
            window.Borderless = true;
            window.Unfocusable = true;
            // Mesmo tamanho das capturas de antes; "--bg-size=1920x1080" muda.
            var size = (DevArgs.Value("--bg-size") ?? "1366x768").Split('x');
            window.Size = new Vector2I(int.Parse(size[0]), int.Parse(size[1]));
            window.Position = new Vector2I(-20000, -20000);
        }

        BuildBackground();
        BuildMenu();

        // --bake-sprites: gera as folhas de sprite dos personagens e fecha.
        if (DevArgs.Has("--bake-sprites"))
        {
            AddChild(new World.Characters.SpriteBaker());
            return;
        }

        if (DevArgs.Has("--autoplay"))
        {
            Callable.From(StartGame).CallDeferred();
            return;
        }

        Callable.From(() =>
        {
            if (DevArgs.Has("--options")) ShowOptions(true); // teste: abre direto em Opções
            else _playButton.GrabFocus();
        }).CallDeferred();
        DevArgs.CaptureIfRequested(this, "--shot-menu");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (GameSettings.HandleGlobalInput(e))
            GetViewport().SetInputAsHandled();
    }

    // ---------------------------------------------------------------- fundo

    private void BuildBackground()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, Ink);
        gradient.SetColor(1, new Color("#ff8c5a"));
        gradient.AddPoint(0.55f, new Color("#6b2d5c"));

        var sky = new TextureRect
        {
            Texture = new GradientTexture2D
            {
                Gradient = gradient,
                FillFrom = new Vector2(0, 0),
                FillTo = new Vector2(0, 1),
                Width = 16,
                Height = 256,
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        sky.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(sky);

        // Sol ao fundo.
        var sun = new Panel();
        var sunStyle = new StyleBoxFlat { BgColor = new Color("#ffb347") };
        sunStyle.SetCornerRadiusAll(4096);
        sun.AddThemeStyleboxOverride("panel", sunStyle);
        sun.AnchorLeft = 0.5f; sun.AnchorRight = 0.5f;
        sun.AnchorTop = 0.62f; sun.AnchorBottom = 0.62f;
        sun.OffsetLeft = -260; sun.OffsetRight = 260;
        sun.OffsetTop = -260; sun.OffsetBottom = 260;
        AddChild(sun);

        // Silhueta de prédios, gerada com semente fixa.
        var rng = new RandomNumberGenerator { Seed = 7 };
        const int columns = 28;
        for (var i = 0; i < columns; i++)
        {
            var height = rng.RandfRange(0.12f, 0.42f);
            var building = new ColorRect { Color = new Color("#24123d") };
            building.AnchorLeft = (float)i / columns;
            building.AnchorRight = (float)(i + 1) / columns + 0.004f;
            building.AnchorTop = 1f - height;
            building.AnchorBottom = 1f;
            AddChild(building);

            // Algumas janelas acesas.
            var windows = rng.RandiRange(0, 4);
            for (var w = 0; w < windows; w++)
            {
                var lit = new ColorRect { Color = new Color("#ffcf6b") };
                var x = building.AnchorLeft + rng.RandfRange(0.15f, 0.7f) / columns;
                var y = 1f - rng.RandfRange(0.03f, height - 0.03f);
                lit.AnchorLeft = x; lit.AnchorRight = x;
                lit.AnchorTop = y; lit.AnchorBottom = y;
                lit.OffsetRight = 10; lit.OffsetBottom = 14;
                AddChild(lit);
            }
        }

        var ground = new ColorRect { Color = new Color("#120a24") };
        ground.AnchorLeft = 0; ground.AnchorRight = 1;
        ground.AnchorTop = 0.94f; ground.AnchorBottom = 1;
        AddChild(ground);
    }

    // ---------------------------------------------------------------- menu

    private void BuildMenu()
    {
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 16);
        center.AddChild(column);

        var title = new Label { Text = "CIDADE SANDBOX", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 110);
        title.AddThemeColorOverride("font_color", Gold);
        title.AddThemeColorOverride("font_shadow_color", Pink);
        title.AddThemeConstantOverride("shadow_offset_x", 7);
        title.AddThemeConstantOverride("shadow_offset_y", 7);
        title.AddThemeColorOverride("font_outline_color", Ink);
        title.AddThemeConstantOverride("outline_size", 18);
        column.AddChild(title);

        var subtitle = new Label { Text = "protótipo  ·  quarteirão de teste", HorizontalAlignment = HorizontalAlignment.Center };
        subtitle.AddThemeFontSizeOverride("font_size", 28);
        subtitle.AddThemeColorOverride("font_color", Cream);
        column.AddChild(subtitle);

        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 40) });

        // Botões principais.
        var buttons = new VBoxContainer();
        buttons.AddThemeConstantOverride("separation", 14);
        column.AddChild(buttons);
        _mainButtons = buttons;

        _playButton = MakeButton("Jogar", StartGame);
        buttons.AddChild(_playButton);
        buttons.AddChild(MakeButton("Opções", () => ShowOptions(true)));
        buttons.AddChild(MakeButton("Sair", () => GetTree().Quit()));

        // Painel de opções.
        var options = new VBoxContainer { Visible = false };
        options.AddThemeConstantOverride("separation", 14);
        column.AddChild(options);
        _optionsPanel = options;

        options.AddChild(SectionTitle("Gráficos"));

        var fullscreen = new CheckButton { Text = "Tela cheia (F11)", ButtonPressed = GameSettings.Fullscreen };
        fullscreen.AddThemeFontSizeOverride("font_size", 30);
        fullscreen.AddThemeColorOverride("font_color", Cream);
        fullscreen.Toggled += on => GameSettings.SetFullscreen(on);
        options.AddChild(fullscreen);
        _optionsFirst = fullscreen;

        // Limite de FPS: 30 / 60 / 90 / 120.
        var fps = MakeDropdown();
        foreach (var value in GameSettings.FpsOptions)
            fps.AddItem($"{value} FPS", value);
        fps.Select(fps.GetItemIndex(GameSettings.MaxFps));
        fps.ItemSelected += index => GameSettings.SetMaxFps(fps.GetItemId((int)index));
        options.AddChild(SettingRow("Limite de FPS", fps));

        // Modo: fixo (VSync) ou variável.
        var mode = MakeDropdown();
        mode.AddItem("Fixo", 1);
        mode.AddItem("Variável", 0);
        mode.Select(mode.GetItemIndex(GameSettings.FixedFps ? 1 : 0));
        mode.ItemSelected += index => GameSettings.SetFixedFps(mode.GetItemId((int)index) == 1);
        options.AddChild(SettingRow("Modo do FPS", mode));

        // Ampliação da imagem pixel art em telas que não são múltiplo exato (ex.: 1366x768).
        var scaling = MakeDropdown();
        scaling.AddItem("Preencher", 0);
        scaling.AddItem("Pixel perfeito", 1);
        scaling.Select(scaling.GetItemIndex(GameSettings.PixelPerfect ? 1 : 0));
        scaling.ItemSelected += index => GameSettings.SetPixelPerfect(scaling.GetItemId((int)index) == 1);
        options.AddChild(SettingRow("Escala da imagem", scaling));

        var hint = new Label
        {
            Text = "Fixo: sincronizado com o monitor (VSync), imagem estável.\nVariável: sobe livre até o limite e pode oscilar.\nPixel perfeito: pixels idênticos, com bordas pretas se a tela não for múltipla.",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        hint.AddThemeFontSizeOverride("font_size", 20);
        hint.AddThemeColorOverride("font_color", Cream);
        hint.AddThemeColorOverride("font_outline_color", Ink);
        hint.AddThemeConstantOverride("outline_size", 8);
        options.AddChild(hint);

        options.AddChild(MakeButton("Voltar", () => ShowOptions(false)));

        var version = new Label
        {
            Text = $"v{ProjectSettings.GetSetting("application/config/version")}",
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        version.AddThemeColorOverride("font_color", new Color(Cream, 0.6f));
        version.AddThemeFontSizeOverride("font_size", 22);
        version.SetAnchorsPreset(LayoutPreset.BottomRight);
        version.OffsetLeft = -200; version.OffsetTop = -50;
        version.OffsetRight = -24; version.OffsetBottom = -16;
        AddChild(version);
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(420, 72) };
        button.AddThemeFontSizeOverride("font_size", 34);
        button.AddThemeColorOverride("font_color", Cream);
        button.AddThemeColorOverride("font_hover_color", Ink);
        button.AddThemeColorOverride("font_focus_color", Ink);
        button.AddThemeColorOverride("font_pressed_color", Ink);
        button.AddThemeColorOverride("font_hover_pressed_color", Ink);
        button.AddThemeStyleboxOverride("normal", Box(new Color(Ink, 0.85f), Gold));
        button.AddThemeStyleboxOverride("hover", Box(Gold, Pink));
        button.AddThemeStyleboxOverride("focus", Box(Gold, Pink));
        button.AddThemeStyleboxOverride("pressed", Box(Pink, Gold));
        button.Pressed += onPressed;
        return button;
    }

    private static Label SectionTitle(string text)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 36);
        label.AddThemeColorOverride("font_color", Gold);
        label.AddThemeColorOverride("font_outline_color", Ink);
        label.AddThemeConstantOverride("outline_size", 10);
        return label;
    }

    /// <summary>Linha "nome da opção ......... [seletor]".</summary>
    private static HBoxContainer SettingRow(string text, Control control)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(520, 0) };
        row.AddThemeConstantOverride("separation", 20);
        var label = new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 30);
        label.AddThemeColorOverride("font_color", Cream);
        row.AddChild(label);
        row.AddChild(control);
        return row;
    }

    private static OptionButton MakeDropdown()
    {
        var dropdown = new OptionButton { CustomMinimumSize = new Vector2(200, 56) };
        dropdown.AddThemeFontSizeOverride("font_size", 28);
        dropdown.AddThemeColorOverride("font_color", Cream);
        dropdown.AddThemeColorOverride("font_hover_color", Ink);
        dropdown.AddThemeColorOverride("font_focus_color", Ink);
        dropdown.AddThemeColorOverride("font_pressed_color", Ink);
        dropdown.AddThemeStyleboxOverride("normal", Box(new Color(Ink, 0.85f), Gold));
        dropdown.AddThemeStyleboxOverride("hover", Box(Gold, Pink));
        dropdown.AddThemeStyleboxOverride("focus", Box(Gold, Pink));
        dropdown.AddThemeStyleboxOverride("pressed", Box(Pink, Gold));
        dropdown.GetPopup().AddThemeFontSizeOverride("font_size", 26);
        return dropdown;
    }

    private static StyleBoxFlat Box(Color background, Color border)
    {
        var box = new StyleBoxFlat { BgColor = background, BorderColor = border };
        box.SetBorderWidthAll(4);
        box.SetContentMarginAll(12);
        return box;
    }

    private void ShowOptions(bool show)
    {
        _mainButtons.Visible = !show;
        _optionsPanel.Visible = show;
        var focus = show ? _optionsFirst : _playButton;
        focus.GrabFocus();
    }

    private void StartGame() => GetTree().ChangeSceneToFile(GameScene);
}
