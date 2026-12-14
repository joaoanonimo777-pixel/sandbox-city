using System;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>Parte de cima. Os vestidos cobrem também a parte de baixo (curto: até a coxa; longo: até a canela).</summary>
public enum TopType { None, TankTop, TShirt, LongSleeve, CropTop, Dress, LongDress, TightDress, TightLongDress }
public enum BottomType { ShortShorts, Shorts, Pants, Sweatpants, Skirt }

/// <summary>Peça por cima da parte de cima (a de baixo aparece na abertura da frente).</summary>
public enum OuterType { None, OpenShirt, Jacket, Hoodie, FurCoat, BlazerClosed, BlazerOpen }

/// <summary>Gravata: tradicional ou borboleta (pintadas no peito, ver <see cref="Garments"/>).</summary>
public enum TieType { None, Tie, BowTie }

/// <summary>Gola da parte de cima: redonda (fechada), V ou decote fundo (pele à mostra no peito).</summary>
public enum Neckline { Round, VNeck, Deep }

/// <summary>Meia: baixa (escondida no tênis), cano alto (aparece acima do tênis) ou 7/8 (até acima do joelho).</summary>
public enum SockType { Low, Crew, ThighHigh }

/// <summary>Calçados (pintados no pé, ver <see cref="Garments"/>).</summary>
public enum ShoeType { Sneakers, Heels, FlipFlops, Boots }

/// <summary>Luvas: longa (até o antebraço), de motoqueiro (mão inteira até o pulso), sem dedos.</summary>
public enum GloveType { None, Long, Biker, Fingerless }

/// <summary>Pelos faciais (pintados na cor do cabelo, ver <see cref="Tattoos.Beards"/>).</summary>
public enum FacialHair { None, Stubble, Sideburns, PetitGoatee, Handlebar, Anchor, BoxedBeard, FullBeard, Bandholz,
    Chevron, Horseshoe, Pencil }

/// <summary>
/// Penteados (malhas por cima da cabeça, ver make_character.py). None = raspado: só o couro
/// cabeludo pintado na cor do cabelo, como antes.
/// </summary>
public enum HairStyle
{
    None, Fade, Crop, Quiff, Curtain, Fringe, Curly, Afro, Medium, Long, SidePart,
    Puff, Bob, LowPony, HighPony, Braids, BobBangs, Waves, Shag, Pixie, Ringlets,   // femininos
}

/// <summary>Acessórios (podem ser vários ao mesmo tempo).</summary>
[Flags]
public enum Accessory
{
    None = 0, Chain = 1, Earrings = 2, EyePatch = 4, Sunglasses = 8, Bracelet = 16, Watch = 32, Cigarette = 64,
    Choker = 128, CrossChain = 256, DropEarrings = 512, HoopEarrings = 1024,
    Hat = 2048, Cap = 4096, TopHat = 8192, Beret = 16384, CapBack = 32768, CowboyHat = 65536,
}

/// <summary>
/// Visual de um personagem: pele, cabelo e roupa. Cada peça só diz quais zonas do corpo cobre
/// e com que cor; o resto fica com a cor da pele. Peças que mudam a silhueta (jaqueta, saia,
/// boné, cabelo comprido) virão depois como malhas por cima do corpo.
/// </summary>
public sealed record Outfit
{
    public Color Skin { get; init; }
    public Color? Hair { get; init; }          // null = careca
    public HairStyle HairStyle { get; init; }
    public TopType Top { get; init; }
    public Color TopColor { get; init; }
    public Neckline Neckline { get; init; }
    public OuterType Outer { get; init; }
    public Color OuterColor { get; init; } = new("#3d6fa8");
    public TieType Tie { get; init; }
    public Color TieColor { get; init; } = new("#a8322d");
    public BottomType Bottom { get; init; }
    public Color BottomColor { get; init; }
    public SockType Socks { get; init; }
    public Color SockColor { get; init; }
    public Color ShoeColor { get; init; }
    public ShoeType Shoes { get; init; }
    public bool Belt { get; init; }
    public Color BeltColor { get; init; } = new("#2a1d16");
    /// <summary>Óculos de grau: lente transparente (a pele aparece); sem isso, lente escura. A cor do óculos pinta a armação.</summary>
    public bool ClearLenses { get; init; }
    public GloveType Gloves { get; init; }
    public Color GloveColor { get; init; } = new("#2a2a2c");
    public FacialHair Beard { get; init; }
    /// <summary>
    /// Cor da barba: a do cabelo (careca: castanho-escuro). A barba por fazer é a própria pele, um
    /// pouco mais escura e levemente acinzentada.
    /// </summary>
    public Color BeardColor => Beard == FacialHair.Stubble
        ? (Skin * 0.8f).Lerp(new Color(0.5f, 0.5f, 0.52f) * Skin.Luminance * 0.8f / 0.5f, 0.3f) with { A = 1 }
        : Hair ?? new Color("#2e2018");
    public Accessory Accessories { get; init; }
    /// <summary>Cor de cada acessório, na ordem de <see cref="Characters.Accessories.All"/>.</summary>
    public Color[] AccessoryColors { get; init; } = Characters.Accessories.DefaultColors();
    /// <summary>Uma tatuagem por <see cref="TattooRegion"/> (só aparece onde a pele está à mostra).</summary>
    public Tattoo[] Tattoos { get; init; } = new Tattoo[Characters.Tattoos.RegionCount];

    /// <summary>Zonas sem roupa (pele à mostra): só nelas a tatuagem aparece.</summary>
    public bool[] SkinZones()
    {
        var colors = ZoneColors();
        return Array.ConvertAll(colors, c => c == Skin);
    }

    /// <summary>Nomes dos penteados (na ordem de <see cref="HairStyle"/>), para o editor.</summary>
    public static readonly string[] HairStyleNames =
    {
        "Raspado", "Degradê", "Franja curta", "Topete", "Repartido ao meio", "Franja reta",
        "Cacheado", "Black power", "Médio para trás", "Longo", "Social de lado",
        "Crespo volumoso", "Chanel liso", "Rabo baixo com franja", "Rabo de cavalo alto", "Tranças",
        "Chanel com franja", "Ondas longas", "Shaggy", "Pixie", "Cacheado longo",
    };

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
        {
            // Couro cabeludo: com penteado, a mesma cor da linha do cabelo pintada (ver Scalp).
            Paint(HairStyle == HairStyle.None ? hair : Scalp.Colors(this).High, BodyZone.Hair);
            Paint(hair, BodyZone.HairStyle);
        }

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

        var dress = Top is TopType.Dress or TopType.LongDress or TopType.TightDress or TopType.TightLongDress;
        if (!dress)
            Paint(BottomColor, BodyZone.Pelvis, BodyZone.ThighTop);
        if (!dress && Bottom is BottomType.Shorts or BottomType.Pants or BottomType.Sweatpants)
            Paint(BottomColor, BodyZone.ThighMid, BodyZone.ThighLow);
        if (!dress && Bottom == BottomType.Skirt)
            Paint(BottomColor, BodyZone.Skirt);   // a saia é a malha por cima das pernas (que ficam de pele)
        var longLegs = !dress && Bottom is BottomType.Pants or BottomType.Sweatpants;
        if (longLegs)
            Paint(BottomColor, BodyZone.Knee, BodyZone.Shin, BodyZone.Sock);
        // Vestido (sem manga): tronco e a parte de baixo até a coxa ou até a canela.
        if (dress)
        {
            // A saia do vestido é a malha por cima das pernas; as pernas ficam de pele (aparecem na
            // passada, como num vestido de verdade).
            Paint(TopColor, BodyZone.Chest, BodyZone.Abdomen, BodyZone.Pelvis, BodyZone.ThighTop, BodyZone.Skirt);
            // Justo: as pernas pintadas como calça até a barra (o vão entre elas é a malha, na zona Skirt).
            if (Top is TopType.TightDress or TopType.TightLongDress)
                Paint(TopColor, BodyZone.ThighMid);
            if (Top == TopType.TightLongDress)
                Paint(TopColor, BodyZone.ThighLow, BodyZone.Knee);
        }
        if (!longLegs && Socks != SockType.Low)
            Paint(SockColor, BodyZone.Sock);   // a 7/8 sobe mais (pintada por Garments)

        // Por cima: a camisa aberta tem manga curta; as outras, manga longa. A frente aberta (e a
        // gravata) são pintadas por Garments.
        if (Outer != OuterType.None)
        {
            Paint(OuterColor, BodyZone.Chest, BodyZone.Abdomen, BodyZone.SleeveShort);
            if (Outer != OuterType.OpenShirt)
                Paint(OuterColor, BodyZone.SleeveUpper, BodyZone.Forearm);
        }

        Paint(ShoeColor, BodyZone.Foot);
        switch (Gloves)
        {
            case GloveType.Long:
                Paint(GloveColor, BodyZone.Hand, BodyZone.Fingers, BodyZone.Forearm);
                break;
            case GloveType.Biker:
                Paint(GloveColor, BodyZone.Hand, BodyZone.Fingers);
                break;
            case GloveType.Fingerless:
                Paint(GloveColor, BodyZone.Hand);
                break;
        }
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
        Color? hairColor = !female && rng.NextDouble() < 0.15 ? null : Pick(HairColors);

        return new Outfit
        {
            Skin = Pick(SkinTones),
            Hair = hairColor,
            HairStyle = hairColor == null ? HairStyle.None
                : female ? (HairStyle)rng.Next((int)HairStyle.Puff, (int)HairStyle.Ringlets + 1)
                : (HairStyle)rng.Next((int)HairStyle.SidePart + 1),
            Top = top,
            TopColor = Pick(ClothColors),
            Bottom = bottom,
            BottomColor = denim ? Pick(JeansColors) : Pick(ClothColors),
            Socks = female && bottom != BottomType.Pants && rng.NextDouble() < 0.12 ? SockType.ThighHigh
                : rng.NextDouble() < 0.5 ? SockType.Crew : SockType.Low,
            SockColor = Pick(Hex("#f2f2ee", "#2a2a2c")),
            ShoeColor = Pick(ShoeColors),
            Shoes = female ? Pick(ShoeType.Sneakers, ShoeType.Sneakers, ShoeType.Heels, ShoeType.FlipFlops, ShoeType.Boots)
                : Pick(ShoeType.Sneakers, ShoeType.Sneakers, ShoeType.Sneakers, ShoeType.FlipFlops, ShoeType.Boots),
            Neckline = female ? Pick(Neckline.Round, Neckline.VNeck, Neckline.Deep) : Pick(Neckline.Round, Neckline.Round, Neckline.VNeck),
            Belt = bottom != BottomType.ShortShorts && rng.NextDouble() < 0.3,
            BeltColor = Pick(Hex("#2a1d16", "#111216", "#6b4a3a")),
            Outer = rng.NextDouble() < 0.2
                ? Pick(OuterType.OpenShirt, OuterType.Jacket, OuterType.Hoodie, OuterType.Hoodie, OuterType.FurCoat, OuterType.BlazerClosed, OuterType.BlazerOpen)
                : OuterType.None,
            OuterColor = Pick(ClothColors),
            Tie = !female && rng.NextDouble() < 0.06 ? Pick(TieType.Tie, TieType.BowTie) : TieType.None,
            TieColor = Pick(Hex("#a8322d", "#1f3550", "#111216", "#3f7a4a")),
            Gloves = rng.NextDouble() < 0.06 ? Pick(GloveType.Long, GloveType.Biker, GloveType.Fingerless) : GloveType.None,
            GloveColor = Pick(Hex("#2a2a2c", "#5a3a28", "#111216", "#a8322d")),
            Beard = !female && rng.NextDouble() < 0.35 ? Characters.Tattoos.Beards[rng.Next(Characters.Tattoos.Beards.Length)].Id : FacialHair.None,
            Accessories = RandomAccessories(rng),
            AccessoryColors = RandomAccessoryColors(rng),
            Tattoos = RandomTattoos(rng),
        };
    }

    private static readonly Color[] MetalColors = Hex("#e3b341", "#d8dbe0", "#111216", "#b87333");

    private static Color[] RandomAccessoryColors(Random rng)
    {
        var colors = Characters.Accessories.DefaultColors();
        foreach (var i in new[] { 0, 1, 4, 5, 7, 8, 9, 10 })   // correntes, brincos, pulseira, relógio
            colors[i] = MetalColors[rng.Next(MetalColors.Length)];
        return colors;
    }

    /// <summary>Cada região tem uma chance de ganhar um dos seus desenhos (rosto e pescoço, menos).</summary>
    private static Tattoo[] RandomTattoos(Random rng)
    {
        var result = new Tattoo[Characters.Tattoos.RegionCount];
        for (var r = 0; r < result.Length; r++)
        {
            var region = (TattooRegion)r;
            var chance = region is TattooRegion.Face or TattooRegion.Neck ? 0.06 : 0.2;
            var designs = Characters.Tattoos.Of(region);
            if (designs.Length > 0 && rng.NextDouble() < chance)
                result[r] = designs[rng.Next(designs.Length)].Id;
        }
        return result;
    }

    private static Accessory RandomAccessories(Random rng)
    {
        var result = Accessory.None;
        foreach (var a in Enum.GetValues<Accessory>())
            if (a != Accessory.None && rng.NextDouble() < 0.15)
                result |= a;
        if ((result & Accessory.EyePatch) != 0)
            result &= ~Accessory.Sunglasses;
        // Uma corrente só.
        if ((result & Accessory.Chain) != 0)
            result &= ~(Accessory.Choker | Accessory.CrossChain);
        if ((result & Accessory.Choker) != 0)
            result &= ~Accessory.CrossChain;
        // Um par de brincos só.
        if ((result & Accessory.Earrings) != 0)
            result &= ~(Accessory.DropEarrings | Accessory.HoopEarrings);
        if ((result & Accessory.DropEarrings) != 0)
            result &= ~Accessory.HoopEarrings;
        // Um chapéu só, e mais raro.
        result &= ~Garments.Hats;
        if (rng.NextDouble() < 0.12)
            result |= Pick(rng, Accessory.Cap, Accessory.Cap, Accessory.CapBack, Accessory.Hat, Accessory.Beret,
                Accessory.TopHat, Accessory.CowboyHat);
        return result;
    }

    private static T Pick<T>(Random rng, params T[] items) => items[rng.Next(items.Length)];

    private static Color[] Hex(params string[] codes) => Array.ConvertAll(codes, c => new Color(c));
}
