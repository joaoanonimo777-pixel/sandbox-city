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

    public static bool Fullscreen { get; private set; } = true;

    /// <summary>Carrega as configurações e aplica uma única vez, ao abrir o jogo.</summary>
    public static void LoadAndApplyOnce()
    {
        if (_loaded)
            return;
        _loaded = true;

        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) == Error.Ok)
            Fullscreen = cfg.GetValue("video", "fullscreen", true).AsBool();

        // Em execuções de teste (com argumentos de desenvolvedor) respeitamos a janela pedida na linha de comando.
        if (!DevArgs.Any)
            Apply();
    }

    public static void SetFullscreen(bool on)
    {
        Fullscreen = on;
        Apply();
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

    private static void Apply()
    {
        DisplayServer.WindowSetMode(Fullscreen
            ? DisplayServer.WindowMode.Fullscreen
            : DisplayServer.WindowMode.Maximized);
    }

    private static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("video", "fullscreen", Fullscreen);
        cfg.Save(FilePath);
    }
}
