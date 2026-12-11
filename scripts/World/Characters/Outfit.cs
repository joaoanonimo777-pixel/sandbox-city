using System;
using Godot;

namespace CidadeSandbox.World.Characters;

public enum TopType { None, TankTop, TShirt, LongSleeve, CropTop }
public enum BottomType { ShortShorts, Shorts, Pants }

/// <summary>
/// Visual de um personagem: pele, cabelo e roupa. Cada peça só diz quais zonas do corpo cobre
/// e com que cor; o resto fica com a cor da pele. Peças que mudam a silhueta (jaqueta, saia,
/// boné, cabelo comprido) virão depois como malhas por cima do corpo.
/// </summary>
public sealed class Outfit
{
    public Color Skin { get; init; }
    public Color? Hair { get; init; }          // null = careca
    public TopType Top { get; init; }
    public Color TopColor { get; init; }
    public BottomType Bottom { get; init; }
    public Color BottomColor { get; init; }
    public bool CrewSocks { get; init; }       // meia aparecendo acima do tênis
    public Color SockColor { get; init; }
    public Color ShoeColor { get; init; }

    public Color[] ZoneColors()
    {
        var zones = new Color[CharacterMaterial.ZoneCount];
        Array.Fill(zones, Skin);
        void Paint(Color color, params BodyZone[] list)
        {
            foreach (var zone in list)
                zones[(int)zone] = color;
        }

        if (Hair is { } hair)
            Paint(hair, BodyZone.Hair);

        switch (Top)
        {
            case TopType.TankTop:
                Paint(TopColor, BodyZone.Chest, BodyZone.Abdomen);
                break;
            case TopType.TShirt:
                Paint(TopColor, BodyZone.Chest, BodyZone.Abdomen, BodyZone.SleeveShort);
                break;
            case TopType.LongSleeve:
                Paint(TopColor, BodyZone.Chest, BodyZone.Abdomen, BodyZone.SleeveShort, BodyZone.SleeveUpper, BodyZone.Forearm);
                break;
            case TopType.CropTop:
                Paint(TopColor, BodyZone.Chest);
                break;
        }

        Paint(BottomColor, BodyZone.Pelvis, BodyZone.ThighTop);
        if (Bottom is BottomType.Shorts or BottomType.Pants)
            Paint(BottomColor, BodyZone.ThighMid, BodyZone.ThighLow);
        if (Bottom == BottomType.Pants)
            Paint(BottomColor, BodyZone.Knee, BodyZone.Shin, BodyZone.Sock);
        else if (CrewSocks)
            Paint(SockColor, BodyZone.Sock);

        Paint(ShoeColor, BodyZone.Foot);
        return zones;
    }

    // ------------------------------------------------------------------ sorteio

    private static readonly Color[] SkinTones =
        Hex("#f1d3b8", "#e3b48f", "#c99069", "#a86c46", "#7d4c2f", "#5a3521");
    private static readonly Color[] HairColors =
        Hex("#1c1512", "#2e2018", "#4a3020", "#7a5432", "#b08850", "#8c8c8c");
    private static readonly Color[] ClothColors =
        Hex("#f2f2ee", "#d8d8d4", "#2a2a2c", "#454c57", "#1f3550", "#3d6fa8", "#8fb3d6",
            "#a8322d", "#d46a3c", "#e8c24a", "#3f7a4a", "#7c9a6b", "#a8936e", "#6b4a3a", "#c9a3c8");
    private static readonly Color[] JeansColors = Hex("#8fb3d6", "#4f74a3", "#2b3f63", "#2a2a2c");
    private static readonly Color[] ShoeColors = Hex("#f2f2ee", "#2a2a2c", "#5a3a28", "#8c8c8c", "#a8322d");

    public static Outfit Random(Random rng, bool female)
    {
        T Pick<T>(params T[] items) => items[rng.Next(items.Length)];

        var top = female
            ? Pick(TopType.TankTop, TopType.TShirt, TopType.LongSleeve, TopType.CropTop, TopType.CropTop)
            : Pick(TopType.TankTop, TopType.TShirt, TopType.TShirt, TopType.LongSleeve, TopType.None);
        var bottom = Pick(BottomType.ShortShorts, BottomType.Shorts, BottomType.Pants, BottomType.Pants);
        if (!female && bottom == BottomType.ShortShorts)
            bottom = BottomType.Shorts;
        var denim = rng.NextDouble() < 0.5;

        return new Outfit
        {
            Skin = Pick(SkinTones),
            Hair = !female && rng.NextDouble() < 0.15 ? null : Pick(HairColors),
            Top = top,
            TopColor = Pick(ClothColors),
            Bottom = bottom,
            BottomColor = denim ? Pick(JeansColors) : Pick(ClothColors),
            CrewSocks = rng.NextDouble() < 0.5,
            SockColor = Pick(Hex("#f2f2ee", "#2a2a2c")),
            ShoeColor = Pick(ShoeColors),
        };
    }

    private static Color[] Hex(params string[] codes) => Array.ConvertAll(codes, c => new Color(c));
}
