using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Modelo visual de uma pessoa: o manequim masculino ou feminino (tools/blender/make_character.py)
/// pintado com um <see cref="Outfit"/> e animado por <see cref="HumanAnimator"/>.
/// A frente do nó é +Z (o .glb vem com a frente em -Z e é girado 180° aqui dentro).
/// </summary>
/// <summary>Borda de 1 px dos sprites: preta na figura toda, ou só no lado contrário à luz (no 4º
/// tom da cor vizinha, mais escuro que a sombra, ou preta).</summary>
public enum SpriteEdge { FullBlack, ShadowTone, ShadowBlack }

public partial class HumanModel : Node3D
{
    /// <summary>
    /// Escala do personagem no jogo (o modelo tem 1,80 m). Maior que o real, como em todo jogo
    /// visto de cima: assim a pessoa fica proporcional aos carros e ganha pixels na tela.
    /// </summary>
    public const float Scale = 1.25f;

    public bool Female { get; private set; }
    public Outfit Outfit { get; private set; }

    /// <summary>Corpo e roupa iniciais (antes de entrar na árvore).</summary>
    public bool StartFemale { init => Female = value; }
    public Outfit StartOutfit { init => Outfit = value; }

    /// <summary>Velocidade no chão (m/s); define se está parado, andando ou correndo.</summary>
    public float Speed { get; set; }

    private HumanAnimator _animator;
    private Node3D _model;
    private ShaderMaterial _material;
    private Skeleton3D _skeleton;
    private System.Collections.Generic.List<Node> _accessories = new();

    /// <summary>No modo sprite (o padrão), a pessoa nem carrega o modelo 3D: só o sprite e a sombra simples.</summary>
    private bool UsesSprite => SpritesEnabled && !NeverSprite;

    public override void _Ready()
    {
        if (!UsesSprite)
            BuildModel();
    }

    /// <summary>Troca corpo, roupa, acessórios e tatuagens na hora (o editor de visual usa isto).</summary>
    public void Apply(bool female, Outfit outfit)
    {
        var rebuild = female != Female;
        var newHair = outfit.HairStyle != Outfit.HairStyle;
        var newAccessories = outfit.Accessories != Outfit.Accessories
            || !System.Linq.Enumerable.SequenceEqual(outfit.AccessoryColors, Outfit.AccessoryColors)
            || outfit.ClearLenses != Outfit.ClearLenses
            || (outfit.Skin != Outfit.Skin && outfit.ClearLenses);
        Female = female;
        Outfit = outfit;
        if (_model == null)
            return;   // só sprite: ele lê corpo e roupa daqui
        if (rebuild)
            BuildModel();
        else
        {
            _material = CharacterMaterial.Update(_material, outfit, Female);
            if (newAccessories)
                BuildAccessories();
            if (newHair)
                ShowHairStyle();
            ShowGarments();
        }
    }

    private void BuildModel()
    {
        _model?.QueueFree();
        var path = Female ? "res://assets/characters/female.glb" : "res://assets/characters/male.glb";
        var model = _model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        model.RotationDegrees = new Vector3(0, 180, 0);
        model.Scale = Vector3.One * Scale;
        AddChild(model);

        var skeleton = _skeleton = (Skeleton3D)model.FindChildren("*", nameof(Skeleton3D), owned: false)[0];
        Tattoos.Register(Female, skeleton);
        var material = _material = CharacterMaterial.Create(Outfit, Female);
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), owned: false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.MaterialOverride = material;
        }

        ShowHairStyle();
        ShowGarments();
        _animator = new HumanAnimator(skeleton);
        _accessories.Clear();
        BuildAccessories();
    }

    /// <summary>Malha de um penteado (o .glb traz todos; só o do visual aparece).</summary>
    public static bool IsHairMesh(Node node) => node.Name.ToString().Contains("_Hair_");

    /// <summary>Malha de roupa com volume (o .glb traz todas; veja Garments.Shells).</summary>
    public static bool IsGarmentMesh(Node node) => node.Name.ToString().Contains("_Garment_");

    private void ShowGarments()
    {
        var mask = Garments.ShellMask(Outfit);
        foreach (var node in _model.FindChildren("*_Garment_*", nameof(MeshInstance3D), owned: false))
        {
            var name = node.Name.ToString();
            var index = System.Array.FindIndex(Garments.Shells, s => name.EndsWith("_Garment_" + s));
            ((MeshInstance3D)node).Visible = index >= 0 && (mask >> index & 1) == 1;
        }
    }

    private void ShowHairStyle()
    {
        foreach (var node in _model.FindChildren("*_Hair_*", nameof(MeshInstance3D), owned: false))
            ((MeshInstance3D)node).Visible = node.Name.ToString().EndsWith("_Hair_" + Outfit.HairStyle);
    }

    private void BuildAccessories()
    {
        foreach (var node in _accessories)
            node.QueueFree();
        _accessories = Accessories.Build(_skeleton, Outfit);
        ApplyShadowMode();
    }

    /// <summary>Teste: todas as pessoas desenhadas como sprites pré-renderizados (botão no HUD).</summary>
    public static bool SpritesEnabled { get; set; }

    /// <summary>Borda do sprite (botão no HUD).</summary>
    public static SpriteEdge Edge { get; set; }

    /// <summary>Fica de fora do modo sprite (o gerador de sprites).</summary>
    public bool NeverSprite { get; init; }

    private SpritePerson _sprite;
    private bool _showingSprite;

    /// <summary>Com sprite, o 3D só projeta a sombra (invisível); sem, aparece e faz sombra.</summary>
    private void ApplyShadowMode()
    {
        if (_model == null)
            return;
        // Sombra dos dois lados das faces: as peças são finas e soltas, e assim nenhuma some da sombra.
        var mode = _showingSprite
            ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            : GeometryInstance3D.ShadowCastingSetting.DoubleSided;
        foreach (var node in _model.FindChildren("*", nameof(MeshInstance3D), owned: false))
            ((MeshInstance3D)node).CastShadow = mode;
    }

    /// <summary>Anima sozinho a cada frame (desligado, quem usa chama <see cref="Animate"/>).</summary>
    public bool AutoAnimate { get; set; } = true;

    public override void _Process(double delta)
    {
        if (AutoAnimate)
            Animate((float)delta);

        var sprite = UsesSprite;
        if (sprite != _showingSprite || (!sprite && _model == null))
        {
            _showingSprite = sprite;
            if (sprite)
            {
                // Sprite: o 3D sai de vez (memória e animação), e a sombra fica com a forma simples.
                _sprite ??= AddSprite();
                _shadow ??= AddShadow();
                FreeModel();
            }
            else if (_model == null)
                BuildModel();
            if (_sprite != null)
                _sprite.Visible = sprite;
            if (_shadow != null)
                _shadow.Visible = sprite;
            ApplyShadowMode();
        }
        if (sprite)
            _shadow.Update(Speed, (float)delta);
    }

    private SpriteShadow _shadow;

    private SpritePerson AddSprite()
    {
        var sprite = new SpritePerson { Name = "Sprite", Person = this };
        AddChild(sprite);
        return sprite;
    }

    private SpriteShadow AddShadow()
    {
        var shadow = new SpriteShadow { Name = "Shadow" };
        AddChild(shadow);
        return shadow;
    }

    private void FreeModel()
    {
        if (_model == null)
            return;
        _model.QueueFree();
        _model = null;
        _skeleton = null;
        _animator = null;
        _material = null;
        _accessories.Clear();
    }

    /// <summary>Fixa a respiração (veja <see cref="HumanAnimator.BreathLift"/>).</summary>
    public float? BreathLift
    {
        set
        {
            if (_animator != null)
                _animator.BreathLift = value;
        }
    }

    /// <summary>Avança a animação em dt segundos.</summary>
    public void Animate(float dt)
    {
        if (_animator == null)
            return;
        _animator.Speed = Speed;
        _animator.Update(dt);
    }

    /// <summary>Troca o material do corpo (o gerador de sprites usa um material próprio).</summary>
    public void UseMaterial(Material material)
    {
        if (_model == null)
            return;
        foreach (var node in _model.FindChildren("*", nameof(MeshInstance3D), owned: false))
            ((MeshInstance3D)node).MaterialOverride = material;
    }
}
