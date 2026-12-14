using System;
using System.Collections.Generic;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Correntes dos sprites desenhadas pixel a pixel, em vez da malha 3D reduzida (que saía grossa e
/// torta). De frente vale o desenho feito à mão; nas outras direções a volta 3D do cordão é
/// projetada e vira uma linha de 1 pixel com os mesmos tons. Na camada do acessório, R = tom × 12.
/// </summary>
public static class ChainArt
{
    public const int ToneScale = 12;

    /// <summary>
    /// Tons (o jogo tira cada um da cor da corrente; com o dourado padrão saem as cores do desenho):
    /// H brilho FFFEC8, Y dourado FFD34B, M segundo tom D39B3A, D segundo tom na meia-luz B98534,
    /// E segundo tom na sombra 92612C, K contorno escuro 8B6026, P pingente F2B644 e S a sombra da
    /// corrente no corpo (um tom mais escuro da pele ou da roupa).
    /// </summary>
    private static readonly Dictionary<char, int> Codes = new()
    {
        ['H'] = 1, ['Y'] = 2, ['M'] = 3, ['D'] = 4, ['E'] = 5, ['K'] = 6, ['P'] = 7, ['S'] = 8,
    };
    private const int Dark = 4, Shadow = 8;

    /// <summary>Desenho de frente: a coluna 6 é o meio do corpo e Anchor a linha do bico (a frente do cordão).</summary>
    private sealed record Drawing(string[] Rows, int Anchor);

    private static readonly Drawing LongFront = new(new[]
    {
        ".D.........D.",
        "Y...........M",
        "K...........E",
        "D...........D",
        "SH.........HS",
        ".MM.......ED.",
        ".SY.......YS.",
        "..SMH...HMS..",
        "...SMMHMMS...",
        "....SSMSS....",
        "......S......",
    }, 9);

    private static readonly Drawing ShortFront = new(new[]
    {
        ".D.........D.",
        ".Y.........M.",
        ".K.........E.",
        ".D.........D.",
        ".SM.......MS.",
        "..SYH...HYS..",
        "...SSMMMSS...",
        ".....SSS.....",
    }, 6);

    private static readonly Drawing CrossFront = new(new[]
    {
        ".D.........D.",
        "Y...........M",
        "K...........E",
        "D...........D",
        "SH.........HS",
        ".MM.......ED.",
        ".SY.......YS.",
        "..SMH...HMS..",
        "...SMMHMMS...",
        "....SSMSS....",
        "......Y......",
        ".....HPH.....",
        ".....DPD.....",
        ".....SDS.....",
        "......D......",
        "......S......",
    }, 9);

    /// <summary>Cruz vista de frente ou de 3/4 (topo no elo embaixo do bico) e de lado (só a haste).</summary>
    private static readonly string[] Cross = { ".Y.", "HPH", "DPD", "SDS", ".D.", ".S." };
    private static readonly string[] CrossEdge = { "Y", "P", "P", "D", "D", "S" };

    /// <summary>Tons ao longo da linha (de uma ponta à outra), imitando os elos do desenho de frente.</summary>
    private static readonly int[] Links = { 2, 5, 4, 1, 3, 3 };

    public static bool IsChain(Accessory item) => item is Accessory.Chain or Accessory.Choker or Accessory.CrossChain;

    /// <summary>
    /// Desenho de frente com o bico (a frente do cordão) no pixel dado.
    /// </summary>
    public static Dictionary<Vector2I, int> FrontView(Accessory item, Vector2I tip)
    {
        var drawing = item switch
        {
            Accessory.Choker => ShortFront,
            Accessory.CrossChain => CrossFront,
            _ => LongFront,
        };
        var pixels = new Dictionary<Vector2I, int>();
        for (var r = 0; r < drawing.Rows.Length; r++)
            for (var c = 0; c < drawing.Rows[r].Length; c++)
                if (Codes.TryGetValue(drawing.Rows[r][c], out var tone))
                    pixels[tip + new Vector2I(c - 6, r - drawing.Anchor)] = tone;
        return pixels;
    }

    /// <summary>
    /// Outras direções: a volta do cordão (pontos na tela, em pixels, e se cada um aparece) vira
    /// linhas de 1 pixel sem degraus duplos, com a sombra embaixo. Com cruz, ela pendura do bico.
    /// </summary>
    public static Dictionary<Vector2I, int> Projected(IReadOnlyList<Vector2> points, IReadOnlyList<bool> visible,
        Vector2? crossTop, bool edgeOn)
    {
        var pixels = new Dictionary<Vector2I, int>();
        var n = points.Count;
        var start = 0;
        while (start < n && visible[start])
            start++;
        // Volta inteira à mostra: começa em qualquer ponto (a linha fecha sozinha).
        var closed = start == n;
        if (closed)
            start = 0;

        var run = new List<Vector2I>();
        void Flush()
        {
            var line = Clean(run);
            for (var i = 0; i < line.Count; i++)
            {
                var end = !closed && (i == 0 || i == line.Count - 1);
                pixels.TryAdd(line[i], end ? Dark : Links[i % Links.Length]);
            }
            run.Clear();
        }
        for (var k = 0; k <= n; k++)
        {
            var i = (start + k) % n;
            if (!visible[i] || (k == n && !closed))
            {
                Flush();
                continue;
            }
            Add(run, Floor(points[i]));
        }
        Flush();

        if (crossTop is { } top)
        {
            var art = edgeOn ? CrossEdge : Cross;
            var origin = Floor(top) - new Vector2I(art[0].Length / 2, 0);
            for (var r = 0; r < art.Length; r++)
                for (var c = 0; c < art[r].Length; c++)
                    if (Codes.TryGetValue(art[r][c], out var tone))
                        pixels[origin + new Vector2I(c, r)] = tone;
        }

        // Sombra no corpo logo abaixo de cada pixel da corrente (o jogo só pinta onde há corpo).
        foreach (var (p, tone) in new List<KeyValuePair<Vector2I, int>>(pixels))
            if (tone != Shadow)
                pixels.TryAdd(p + Vector2I.Down, Shadow);
        return pixels;
    }

    /// <summary>Grava os pixels na célula da camada (R = tom × 12).</summary>
    public static void Write(Image cell, Dictionary<Vector2I, int> pixels)
    {
        var size = cell.GetSize();
        foreach (var (p, tone) in pixels)
            if (p.X >= 0 && p.Y >= 0 && p.X < size.X && p.Y < size.Y)
                cell.SetPixel(p.X, p.Y, Color.Color8((byte)(tone * ToneScale), 200, 0, 255));
    }

    private static Vector2I Floor(Vector2 p) => new(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));

    /// <summary>Acrescenta o pixel ao traço, preenchendo o caminho desde o último (Bresenham).</summary>
    private static void Add(List<Vector2I> run, Vector2I p)
    {
        if (run.Count == 0)
        {
            run.Add(p);
            return;
        }
        var a = run[^1];
        if (a == p)
            return;
        int dx = Math.Abs(p.X - a.X), dy = -Math.Abs(p.Y - a.Y);
        int sx = a.X < p.X ? 1 : -1, sy = a.Y < p.Y ? 1 : -1, err = dx + dy;
        while (a != p)
        {
            var e2 = 2 * err;
            if (e2 >= dy) { err += dy; a.X += sx; }
            if (e2 <= dx) { err += dx; a.Y += sy; }
            run.Add(a);
        }
    }

    /// <summary>Tira os cantos em L (degrau de 2 pixels), para a linha ficar com 1 pixel de espessura.</summary>
    private static List<Vector2I> Clean(List<Vector2I> run)
    {
        var line = new List<Vector2I>();
        foreach (var p in run)
        {
            if (line.Count >= 2)
            {
                var a = line[^2];
                var b = line[^1];
                bool ab = a.X == b.X || a.Y == b.Y, bp = b.X == p.X || b.Y == p.Y;
                if (ab && bp && a.X != p.X && a.Y != p.Y && Math.Abs(a.X - p.X) == 1 && Math.Abs(a.Y - p.Y) == 1)
                    line.RemoveAt(line.Count - 1);
            }
            if (line.Count == 0 || line[^1] != p)
                line.Add(p);
        }
        return line;
    }
}
