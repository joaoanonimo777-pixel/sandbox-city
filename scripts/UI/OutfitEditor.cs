using System;
using CidadeSandbox.World.Characters;
using Godot;

namespace CidadeSandbox.UI;

/// <summary>
/// Painel de teste do visual do personagem (Tab abre e fecha): corpo, pele, cabelo e roupas,
/// aplicados na hora no <see cref="Target"/>. Serve para avaliar como cada combinação
/// aparece na resolução do jogo.
/// </summary>
public partial class OutfitEditor : PanelContainer
{
    public HumanModel Target { get; init; }

    /// <summary>Botão "Deixar cópia aqui": o jogo cria uma cópia parada do personagem.</summary>
    public event Action CopyRequested;

    private static readonly (string Label, TopType Type)[] Tops =
    {
        ("Sem camisa", TopType.None), ("Regata", TopType.TankTop), ("Camiseta", TopType.TShirt),
        ("Manga longa", TopType.LongSleeve), ("Top (barriga de fora)", TopType.CropTop),
        ("Vestido curto rodado", TopType.Dress), ("Vestido longo de festa", TopType.LongDress),
        ("Vestido curto justo", TopType.TightDress), ("Vestido longo justo", TopType.TightLongDress),
    };
    private static readonly (string Label, BottomType Type)[] Bottoms =
    {
        ("Short curto", BottomType.ShortShorts), ("Bermuda", BottomType.Shorts), ("Calça", BottomType.Pants),
        ("Calça moletom (folgada)", BottomType.Sweatpants), ("Saia", BottomType.Skirt),
    };
    private static readonly string[] OuterNames =
        { "Nada", "Camisa aberta", "Jaqueta", "Moletom com capuz", "Casaco de pele", "Blazer meio fechado", "Blazer aberto" };
    private static readonly string[] TieNames = { "Sem gravata", "Tradicional", "Borboleta" };
    private OptionButton _outer, _tie;
    private ColorPickerButton _outerColor, _tieColor;

    private readonly Random _rng = new();
    private OptionButton _body, _top, _bottom;
    private ColorPickerButton _skin, _hair, _topColor, _bottomColor, _sockColor, _shoeColor;
    private CheckBox _bald, _belt, _clearLenses;
    private OptionButton _neckline, _socks, _shoes;
    private ColorPickerButton _beltColor;
    private static readonly string[] NecklineNames = { "Redonda", "V", "Decote" };
    private static readonly string[] SockNames = { "Baixa (escondida)", "Cano alto", "7/8 (acima do joelho)" };
    private static readonly string[] ShoeNames = { "Tênis", "Salto", "Chinelo", "Bota" };
    private OptionButton _gloves;
    private OptionButton _beard;
    private OptionButton _hairStyle;
    private ColorPickerButton _gloveColor;
    private static readonly (string Label, GloveType Type)[] GloveItems =
        { ("Sem luva", GloveType.None), ("Longa", GloveType.Long), ("Motoqueiro", GloveType.Biker), ("Sem dedos", GloveType.Fingerless) };
    private readonly System.Collections.Generic.Dictionary<Accessory, CheckBox> _accessories = new();
    private readonly System.Collections.Generic.Dictionary<Accessory, ColorPickerButton> _accessoryColors = new();
    private readonly OptionButton[] _tattoos = new OptionButton[Tattoos.RegionCount];

    private static readonly (string Label, Accessory Item)[] AccessoryItems =
    {
        ("Corrente", Accessory.Chain), ("Brinco pequeno", Accessory.Earrings), ("Tapa-olho", Accessory.EyePatch),
        ("Óculos escuros", Accessory.Sunglasses), ("Pulseira", Accessory.Bracelet), ("Relógio", Accessory.Watch),
        ("Cigarro", Accessory.Cigarette), ("Corrente curta", Accessory.Choker), ("Corrente c/ cruz", Accessory.CrossChain),
        ("Brinco comprido", Accessory.DropEarrings), ("Brinco argola", Accessory.HoopEarrings),
        ("Chapéu coco", Accessory.Hat), ("Chapéu cowboy", Accessory.CowboyHat), ("Boné", Accessory.Cap),
        ("Boné para trás", Accessory.CapBack), ("Cartola", Accessory.TopHat), ("Boina", Accessory.Beret),
    };
    private static readonly string[] RegionNames =
        { "Peito", "Costas", "Braço dir.", "Braço esq.", "Perna dir.", "Perna esq.", "Rosto", "Pescoço" };
    private bool _syncing;

    public override void _Ready()
    {
        Visible = false;
        AnchorLeft = AnchorRight = 1f;
        OffsetLeft = -760;
        OffsetRight = -20;
        OffsetTop = 20;
        // Preso à direita da tela: se o conteúdo for mais largo, cresce para a esquerda.
        GrowHorizontal = GrowDirection.Begin;

        Theme = PanelTheme();
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);
        root.AddChild(new Label { Text = "Visual do personagem  (Tab fecha)", HorizontalAlignment = HorizontalAlignment.Center });
        // Abas: roupas (com corpo e cabelo), acessórios e tatuagens.
        var tabs = new TabContainer { FocusMode = FocusModeEnum.None };
        root.AddChild(tabs);
        VBoxContainer Tab(string name, Container parent)
        {
            var tab = new VBoxContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            tab.AddThemeConstantOverride("separation", 8);
            parent.AddChild(tab);
            return tab;
        }
        var clothes = new HBoxContainer { Name = "Roupas" };
        clothes.AddThemeConstantOverride("separation", 24);
        tabs.AddChild(clothes);
        var box = Tab("Corpo", clothes);
        var lower = Tab("Baixo", clothes);
        var extras = Tab("Acessórios", tabs);
        var ink = Tab("Tatuagens", tabs);

        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 8);
        extras.AddChild(grid);
        foreach (var (label, item) in AccessoryItems)
        {
            var check = new CheckBox { Text = label, FocusMode = FocusModeEnum.None };
            check.Toggled += on =>
            {
                // Um chapéu por vez: marcar um desmarca os outros.
                if (on && (item & Garments.Hats) != 0)
                    foreach (var (other, box) in _accessories)
                        if (other != item && (other & Garments.Hats) != 0)
                            box.SetPressedNoSignal(false);
                ApplyToTarget();
            };
            grid.AddChild(check);
            _accessories[item] = check;
            var picker = NewPicker();
            picker.CustomMinimumSize = new Vector2(44, 28);
            picker.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            grid.AddChild(picker);
            _accessoryColors[item] = picker;
        }
        // Óculos: lente escura ou transparente (de grau); a cor do óculos (acima) pinta a armação.
        _clearLenses = new CheckBox { Text = "Óculos com lente transparente (grau)", FocusMode = FocusModeEnum.None };
        _clearLenses.Toggled += _ => ApplyToTarget();
        extras.AddChild(_clearLenses);
        ink.AddChild(new Label { Text = "Só aparecem na pele à mostra" });
        for (var i = 0; i < _tattoos.Length; i++)
            _tattoos[i] = Options(ink, RegionNames[i], TattooOptions((TattooRegion)i));

        _body = Options(box, "Corpo", "Masculino", "Feminino");
        _skin = ColorRow(box, "Pele");
        (_hair, _bald) = ColorWithCheck(box, "Cabelo", "careca");
        _hairStyle = Options(box, "   corte", Outfit.HairStyleNames);
        _beard = Options(box, "Barba", BeardNames());
        _top = Options(box, "Parte de cima", Array.ConvertAll(Tops, t => t.Label));
        _topColor = ColorRow(box, "   cor");
        _neckline = Options(box, "   gola", NecklineNames);
        _outer = Options(box, "Por cima", OuterNames);
        _outerColor = ColorRow(box, "   cor");
        _tie = Options(box, "Gravata", TieNames);
        _tieColor = ColorRow(box, "   cor");
        _bottom = Options(lower, "Parte de baixo", Array.ConvertAll(Bottoms, b => b.Label));
        _bottomColor = ColorRow(lower, "   cor");
        (_beltColor, _belt) = ColorWithCheck(lower, "Cinto", "usar");
        _socks = Options(lower, "Meia", SockNames);
        _sockColor = ColorRow(lower, "   cor");
        _shoes = Options(lower, "Calçado", ShoeNames);
        _shoeColor = ColorRow(lower, "   cor");
        _gloves = Options(lower, "Luvas", Array.ConvertAll(GloveItems, g => g.Label));
        _gloveColor = ColorRow(lower, "   cor");
        // Botões embaixo das abas (aparecem em qualquer uma).
        box = Tab("Botoes", root);

        var random = new Button { Text = "Sortear visual", FocusMode = FocusModeEnum.None };
        random.Pressed += () =>
        {
            var female = _rng.Next(2) == 0;
            Target.Apply(female, Outfit.Random(_rng, female));
            SyncFromTarget();
        };
        box.AddChild(random);
        var copy = new Button { Text = "Deixar cópia aqui  (C)", FocusMode = FocusModeEnum.None };
        copy.Pressed += () => CopyRequested?.Invoke();
        box.AddChild(copy);
        box.AddChild(new Label
        {
            Text = "Dica: roda do mouse aproxima a câmera.",
            Modulate = new Color(1, 1, 1, 0.7f),
        });
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("outfit_editor") || e.IsEcho())
            return;
        Toggle();
        GetViewport().SetInputAsHandled();
    }

    public void Toggle()
    {
        Visible = !Visible;
        if (Visible)
            SyncFromTarget();
    }

    /// <summary>Copia o visual atual do personagem para os controles.</summary>
    private void SyncFromTarget()
    {
        _syncing = true;
        var o = Target.Outfit;
        _body.Selected = Target.Female ? 1 : 0;
        _skin.Color = o.Skin;
        _bald.ButtonPressed = o.Hair == null;
        _hair.Color = o.Hair ?? new Color("#2e2018");
        _hairStyle.Selected = (int)o.HairStyle;
        _top.Selected = Array.FindIndex(Tops, t => t.Type == o.Top);
        _topColor.Color = o.TopColor;
        _bottom.Selected = Array.FindIndex(Bottoms, b => b.Type == o.Bottom);
        _bottomColor.Color = o.BottomColor;
        _neckline.Selected = (int)o.Neckline;
        _outer.Selected = (int)o.Outer;
        _outerColor.Color = o.OuterColor;
        _tie.Selected = (int)o.Tie;
        _tieColor.Color = o.TieColor;
        _socks.Selected = (int)o.Socks;
        _shoes.Selected = (int)o.Shoes;
        _belt.ButtonPressed = o.Belt;
        _beltColor.Color = o.BeltColor;
        _clearLenses.ButtonPressed = o.ClearLenses;
        _sockColor.Color = o.SockColor;
        _shoeColor.Color = o.ShoeColor;
        _beard.Selected = 1 + Array.FindIndex(Tattoos.Beards, b => b.Id == o.Beard);
        _gloves.Selected = Array.FindIndex(GloveItems, g => g.Type == o.Gloves);
        _gloveColor.Color = o.GloveColor;
        foreach (var (item, check) in _accessories)
            check.ButtonPressed = o.Accessories.HasFlag(item);
        foreach (var (item, picker) in _accessoryColors)
            picker.Color = o.AccessoryColors[System.Array.IndexOf(Accessories.All, item)];
        for (var i = 0; i < _tattoos.Length; i++)
            _tattoos[i].Selected = 1 + System.Array.FindIndex(Tattoos.Of((TattooRegion)i), d => d.Id == o.Tattoos[i]);
        _syncing = false;
    }

    /// <summary>Monta o visual a partir dos controles e aplica no personagem.</summary>
    private void ApplyToTarget()
    {
        if (_syncing || Target == null)
            return;
        Target.Apply(_body.Selected == 1, new Outfit
        {
            Skin = _skin.Color,
            Hair = _bald.ButtonPressed ? null : _hair.Color,
            HairStyle = _bald.ButtonPressed ? HairStyle.None : (HairStyle)Math.Max(_hairStyle.Selected, 0),
            Top = Tops[_top.Selected].Type,
            TopColor = _topColor.Color,
            Bottom = Bottoms[_bottom.Selected].Type,
            BottomColor = _bottomColor.Color,
            Neckline = (Neckline)Math.Max(_neckline.Selected, 0),
            Outer = (OuterType)Math.Max(_outer.Selected, 0),
            OuterColor = _outerColor.Color,
            Tie = (TieType)Math.Max(_tie.Selected, 0),
            TieColor = _tieColor.Color,
            Socks = (SockType)Math.Max(_socks.Selected, 0),
            Shoes = (ShoeType)Math.Max(_shoes.Selected, 0),
            Belt = _belt.ButtonPressed,
            BeltColor = _beltColor.Color,
            ClearLenses = _clearLenses.ButtonPressed,
            SockColor = _sockColor.Color,
            ShoeColor = _shoeColor.Color,
            Beard = _beard.Selected <= 0 ? FacialHair.None : Tattoos.Beards[_beard.Selected - 1].Id,
            Gloves = GloveItems[Math.Max(_gloves.Selected, 0)].Type,
            GloveColor = _gloveColor.Color,
            Accessories = AccessoriesFromChecks(),
            AccessoryColors = System.Array.ConvertAll(Accessories.All, a => _accessoryColors[a].Color),
            Tattoos = SelectedTattoos(),
        });
    }

    private Accessory AccessoriesFromChecks()
    {
        var result = Accessory.None;
        foreach (var (item, check) in _accessories)
            if (check.ButtonPressed)
                result |= item;
        return result;
    }

    /// <summary>Mesma letra da legenda do jogo (tamanho maior, clara, com contorno escuro).</summary>
    private static Theme PanelTheme()
    {
        var theme = new Theme { DefaultFontSize = 22 };
        foreach (var type in new[] { "Label", "CheckBox", "Button", "OptionButton" })
        {
            theme.SetColor("font_color", type, new Color("#fff4e0"));
            theme.SetColor("font_outline_color", type, new Color("#1b1035"));
            theme.SetFontSize("font_size", type, 22);
            theme.SetConstant("outline_size", type, 8);
        }
        return theme;
    }

    // ------------------------------------------------------------------ linhas do painel

    private static HBoxContainer Row(VBoxContainer box, string label)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(150, 0) });
        box.AddChild(row);
        return row;
    }

    /// <summary>Opções de uma região: "Nenhuma" e os desenhos dela.</summary>
    private static string[] BeardNames()
    {
        var names = new System.Collections.Generic.List<string> { "Sem barba" };
        foreach (var b in Tattoos.Beards)
            names.Add(b.Name);
        return names.ToArray();
    }

    private static string[] TattooOptions(TattooRegion region) =>
        System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Prepend(
            System.Linq.Enumerable.Select(Tattoos.Of(region), d => d.Name), "Nenhuma"));

    private Tattoo[] SelectedTattoos()
    {
        var result = new Tattoo[Tattoos.RegionCount];
        for (var i = 0; i < result.Length; i++)
        {
            var pick = _tattoos[i].Selected;
            result[i] = pick <= 0 ? Tattoo.None : Tattoos.Of((TattooRegion)i)[pick - 1].Id;
        }
        return result;
    }

    private OptionButton Options(VBoxContainer box, string label, params string[] items)
    {
        var option = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        foreach (var item in items)
            option.AddItem(item);
        option.ItemSelected += _ => ApplyToTarget();
        Row(box, label).AddChild(option);
        return option;
    }

    private ColorPickerButton ColorRow(VBoxContainer box, string label)
    {
        var picker = NewPicker();
        Row(box, label).AddChild(picker);
        return picker;
    }

    private (ColorPickerButton, CheckBox) ColorWithCheck(VBoxContainer box, string label, string check)
    {
        var row = Row(box, label);
        var picker = NewPicker();
        var toggle = new CheckBox { Text = check, FocusMode = FocusModeEnum.None };
        toggle.Toggled += _ => ApplyToTarget();
        row.AddChild(picker);
        row.AddChild(toggle);
        return (picker, toggle);
    }

    private ColorPickerButton NewPicker()
    {
        var picker = new ColorPickerButton
        {
            EditAlpha = false,
            CustomMinimumSize = new Vector2(90, 28),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };
        picker.ColorChanged += _ => ApplyToTarget();
        return picker;
    }
}
