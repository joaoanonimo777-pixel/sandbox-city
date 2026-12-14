using Godot;

namespace CidadeSandbox.Core;

/// <summary>
/// Registra as ações de entrada do jogo em tempo de execução.
/// Mantém o mapeamento de teclas em código (fácil de ler e versionar).
/// </summary>
public static class InputSetup
{
    public static void Ensure()
    {
        Add("move_left", Key.A, Key.Left);
        Add("move_right", Key.D, Key.Right);
        Add("move_up", Key.W, Key.Up);
        Add("move_down", Key.S, Key.Down);
        Add("sprint", Key.Shift);
        Add("pause", Key.Escape);
        Add("toggle_fullscreen", Key.F11);
        Add("outfit_editor", Key.Tab);
        Add("copy_player", Key.C);
        // Teste de densidade de pixels
        Add("density_up", Key.Equal, Key.KpAdd);
        Add("density_down", Key.Minus, Key.KpSubtract);
    }

    private static void Add(string action, params Key[] keys)
    {
        if (InputMap.HasAction(action))
            return;

        InputMap.AddAction(action);
        foreach (var key in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }
}
