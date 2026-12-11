using System;
using Godot;

namespace CidadeSandbox.Core;

/// <summary>
/// Configurações do jogador, salvas em user://settings.cfg
/// (no Windows: %APPDATA%\Godot\app_userdata\Cidade Sandbox).
/// </summary>
public static class GameSettings
{
    private const string FilePath = "user://settings.cfg";
    private static bool _loaded;

    /// <summary>Opções de limite de FPS oferecidas no menu.</summary>
    public static readonly int[] FpsOptions = { 30, 60, 90, 120 };

    public const int DefaultMaxFps = 60;
    public const bool DefaultFixedFps = true;

    public static bool Fullscreen { get; private set; } = true;

    /// <summary>Limite de quadros por segundo.</summary>
    public static int MaxFps { get; private set; } = DefaultMaxFps;

    /// <summary>
    /// Fixo: VSync ligado, o quadro sai sincronizado com o monitor (imagem estável, sem "rasgos").
    /// Variável: VSync desligado, o FPS sobe livremente até o limite e pode oscilar.
    /// </summary>
    public static bool FixedFps { get; private set; } = DefaultFixedFps;

    /// <summary>Carrega as configurações e aplica uma única vez, ao abrir o jogo.</summary>
    public static void LoadAndApplyOnce()
    {
        if (_loaded)
            return;
        _loaded = true;

        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) == Error.Ok)
        {
            Fullscreen = cfg.GetValue("video", "fullscreen", true).AsBool();
            MaxFps = cfg.GetValue("video", "max_fps", DefaultMaxFps).AsInt32();
            FixedFps = cfg.GetValue("video", "fixed_fps", DefaultFixedFps).AsBool();
        }
        if (Array.IndexOf(FpsOptions, MaxFps) < 0)
            MaxFps = DefaultMaxFps;

        ApplyFrameRate();
        // Em execuções de teste (com argumentos de desenvolvedor) respeitamos a janela pedida na linha de comando.
        if (!DevArgs.Any)
            ApplyWindowMode();
    }

    public static void SetFullscreen(bool on)
    {
        Fullscreen = on;
        ApplyWindowMode();
        Save();
    }

    public static void SetMaxFps(int fps)
    {
        MaxFps = fps;
        ApplyFrameRate();
        Save();
    }

    public static void SetFixedFps(bool on)
    {
        FixedFps = on;
        ApplyFrameRate();
        Save();
    }

    /// <summary>Atalhos globais (F11 alterna tela cheia). Chame de _UnhandledInput.</summary>
    public static bool HandleGlobalInput(InputEvent e)
    {
        if (e.IsActionPressed("toggle_fullscreen"))
        {
            SetFullscreen(!Fullscreen);
            return true;
        }
        return false;
    }

    private static void ApplyWindowMode()
    {
        DisplayServer.WindowSetMode(Fullscreen
            ? DisplayServer.WindowMode.Fullscreen
            : DisplayServer.WindowMode.Maximized);
    }

    private static void ApplyFrameRate()
    {
        Engine.MaxFps = MaxFps;
        DisplayServer.WindowSetVsyncMode(FixedFps
            ? DisplayServer.VSyncMode.Enabled
            : DisplayServer.VSyncMode.Disabled);
    }

    private static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("video", "fullscreen", Fullscreen);
        cfg.SetValue("video", "max_fps", MaxFps);
        cfg.SetValue("video", "fixed_fps", FixedFps);
        cfg.Save(FilePath);
    }
}
