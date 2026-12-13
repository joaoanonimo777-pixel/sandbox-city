using System;
using Godot;

namespace CidadeSandbox.Core;

/// <summary>
/// Argumentos de desenvolvedor, passados depois de "--" na linha de comando. Exemplos:
///   godot --path . -- --autoplay                       (pula o menu e entra no jogo)
///   godot --path . -- --shot-menu=C:/tmp/menu.png      (salva um print do menu e fecha)
///   godot --path . -- --autoplay --shot-game=C:/tmp/game.png
/// </summary>
public static class DevArgs
{
    private static string[] _args;
    private static string[] Args => _args ??= OS.GetCmdlineUserArgs();

    public static bool Any => Args.Length > 0;

    public static bool Has(string flag) => Array.IndexOf(Args, flag) >= 0;

    public static string Value(string name)
    {
        var prefix = name + "=";
        foreach (var arg in Args)
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
                return arg[prefix.Length..];
        return null;
    }

    /// <summary>Se o argumento pedir, espera alguns frames, salva um print da tela e fecha o jogo.</summary>
    public static async void CaptureIfRequested(Node node, string argName, double seconds = 1.5, Action beforeCapture = null)
    {
        var path = Value(argName);
        if (string.IsNullOrEmpty(path))
            return;

        var tree = node.GetTree();
        await node.ToSignal(tree.CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        await node.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        beforeCapture?.Invoke();

        // "--shot-frames=N": N quadros seguidos (path_0.png, path_1.png...), para ver tremidas.
        var frames = int.TryParse(Value("--shot-frames"), out var n) ? n : 1;
        for (var i = 0; i < frames; i++)
        {
            if (i > 0)
                await node.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var image = node.GetViewport().GetTexture().GetImage();
            var file = frames == 1 ? path : path.Replace(".png", $"_{i}.png");
            var err = image.SavePng(file);
            GD.Print($"[DevArgs] print salvo em {file}: {err}");
        }
        tree.Quit();
    }
}
