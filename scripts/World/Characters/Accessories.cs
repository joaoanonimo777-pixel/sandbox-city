using System.Collections.Generic;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Acessórios do personagem (correntes, brinco, tapa-olho, óculos, pulseira, relógio, cigarro):
/// pecinhas simples presas aos ossos, que acompanham a animação. As medidas são as do manequim
/// de 1,80 m (o modelo inteiro é escalado depois) e levemente exageradas para lerem em pixels.
/// </summary>
public static class Accessories
{
    /// <summary>Quanto a cabeça do modelo foi ampliada (HEAD_SCALE no make_character.py).</summary>
    public const float HeadScale = 1.27f;

    private static readonly Color Black = new("#111216");
    private static readonly Color Gold = new("#e3b341");
    private static readonly Color Silver = new("#d8dbe0");
    private static readonly Color Paper = new("#f2efe6");
    private static readonly Color Ember = new("#ff6a2a");

    /// <summary>Todos os acessórios, na ordem dos bits de <see cref="Accessory"/> (índice das cores).</summary>
    public static readonly Accessory[] All =
    {
        Accessory.Chain, Accessory.Earrings, Accessory.EyePatch, Accessory.Sunglasses,
        Accessory.Bracelet, Accessory.Watch, Accessory.Cigarette, Accessory.Choker, Accessory.CrossChain,
    };

    /// <summary>Cor padrão de cada acessório (mesma ordem de <see cref="All"/>).</summary>
    public static Color[] DefaultColors() => new[] { Gold, Gold, Black, Black, Gold, Black, Paper, Gold, Gold };

    /// <summary>Cria os acessórios do visual no esqueleto e devolve os nós (para remover depois).</summary>
    public static List<Node> Build(Skeleton3D skeleton, Outfit outfit)
    {
        var items = outfit.Accessories;
        Color ColorOf(Accessory a) => outfit.AccessoryColors[System.Array.IndexOf(All, a)];
        var nodes = new List<Node>();
        var head = Origin(skeleton, "Head");   // base da cabeça (queixo)
        var neck = Origin(skeleton, "Neck");   // base do pescoço

        MeshInstance3D Add(string bone, Mesh mesh, Color color, Basis basis, Vector3 position)
        {
            var rest = skeleton.GetBoneGlobalRest(skeleton.FindBone(bone));
            var attachment = new BoneAttachment3D { BoneName = bone };
            skeleton.AddChild(attachment);
            var instance = new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = CharacterMaterial.Solid(color),
                Transform = rest.AffineInverse() * new Transform3D(basis, position),
            };
            attachment.AddChild(instance);
            nodes.Add(attachment);
            return instance;
        }

        // Peças da cabeça: medidas tiradas na cabeça antiga e ampliadas junto com ela (o modelo tem a
        // cabeça 27% maior, veja HEAD_SCALE no make_character.py). Espessuras de 1 pixel não mudam.
        const float K = HeadScale;
        Vector3 H(float x, float y, float z) => head + B(x, y, z) * K;

        if (items.HasFlag(Accessory.Sunglasses))
        {
            var color = ColorOf(Accessory.Sunglasses);
            // Duas lentes (o nome marca a peça para o reflexo do sprite) com a ponte só em cima: embaixo,
            // entre elas, fica o encaixe do nariz. Hastes até as orelhas com 1 pixel de espessura
            // (1 pixel do sprite: ~0,019 m de largura e ~0,031 m de altura no modelo).
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new BoxMesh { Size = new Vector3(0.07f * K, 0.046f, 0.02f) }, color,
                    Basis.Identity, H(s * 0.0575f, 0.096f, 0.115f)).Name = "Lens";
            // Ponte: 1 pixel de altura no topo, cobrindo o vão (~2 pixels) entre as lentes.
            Add("Head", new BoxMesh { Size = new Vector3(0.06f * K, 0.022f, 0.02f) }, color,
                Basis.Identity, H(0, 0.098f, 0.115f) + B(0, 0, 0.02f));
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new BoxMesh { Size = new Vector3(0.014f, 0.024f, 0.125f * K) }, color,
                    new Basis(Vector3.Right, -0.12f), H(s * 0.093f, 0.06f, 0.09f));
        }

        if (items.HasFlag(Accessory.EyePatch))
        {
            var color = ColorOf(Accessory.EyePatch);
            Add("Head", new BoxMesh { Size = new Vector3(0.05f, 0.05f, 0.02f) }, color,
                Basis.Identity, H(-0.042f, 0.103f, 0.115f));
            // Tira: anel em volta da cabeça, baixo no lado do tapa-olho (passa por ele) e subindo
            // pela testa até acima da outra orelha. Espessura de ~1 pixel do sprite (o gerador só
            // conta o pixel com mais da metade coberta). Achatada dos lados, como a cabeça.
            var strap = new Basis(Vector3.Back, 0.45f) * Basis.FromScale(new Vector3(0.86f, 1, 1));
            Add("Head", new TorusMesh { InnerRadius = 0.1f * K, OuterRadius = 0.1f * K + 0.026f, Rings = 32, RingSegments = 6 },
                color, strap, H(0, 0.005f, 0.133f));
        }

        if (items.HasFlag(Accessory.Earrings))
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new SphereMesh { Radius = 0.017f, Height = 0.034f, RadialSegments = 6, Rings = 3 },
                    ColorOf(Accessory.Earrings), Basis.Identity, H(s * 0.092f, 0, 0.065f));

        if (items.HasFlag(Accessory.Cigarette))
        {
            var mouth = H(0.025f, 0.098f, 0.055f);
            var dir = B(0.35f, 1, -0.3f).Normalized();
            Add("Head", new CylinderMesh { TopRadius = 0.009f, BottomRadius = 0.009f, Height = 0.08f, RadialSegments = 6 },
                ColorOf(Accessory.Cigarette), AlongY(dir), mouth + dir * 0.04f);
            Add("Head", new BoxMesh { Size = Vector3.One * 0.02f }, Ember, AlongY(dir), mouth + dir * 0.085f);
        }

        // Correntes: um cordão que dá a volta no pescoço apoiado na pele (passa por cima do trapézio
        // e por trás do pescoço). A altura em cada ângulo (0 = frente, 180 = nuca) é relativa à base
        // do pescoço; a distância até o eixo do pescoço sai da própria malha do corpo.
        var surface = new BodySurface(skeleton, neck);
        void Cord(Accessory item, (float angle, float height)[] profile)
        {
            var points = surface.Loop(profile);
            for (var i = 0; i < points.Count; i++)
                Segment("Chest", points[i], points[(i + 1) % points.Count], ColorOf(item));
        }
        void Segment(string bone, Vector3 a, Vector3 b, Color color)
        {
            var dir = b - a;
            Add(bone, new CylinderMesh { TopRadius = CordRadius, BottomRadius = CordRadius, Height = dir.Length() + CordRadius, RadialSegments = 5, Rings = 1 },
                color, AlongY(dir), (a + b) * 0.5f);
        }
        // Comprida: cai no peito e fica folgada nas costas (não grudada na nuca).
        const float drop = -0.095f;   // quanto a frente cai abaixo da base do pescoço
        (float, float)[] longCord = { (0, drop), (30, -0.06f), (60, 0.0f), (90, 0.03f), (125, 0.015f), (155, -0.01f), (180, -0.02f) };
        if (items.HasFlag(Accessory.Chain))
            Cord(Accessory.Chain, longCord);
        // Curta: colada no pescoço atrás e dos lados, caindo só um pouco na frente. A frente é quase
        // plana (curva em U, como atrás), sem formar um bico em V.
        if (items.HasFlag(Accessory.Choker))
            Cord(Accessory.Choker, new (float, float)[] { (0, -0.03f), (24, -0.028f), (48, -0.016f), (72, 0.006f), (100, 0.03f), (130, 0.042f), (180, 0.045f) });
        // Com cruz: o mesmo cordão da comprida e uma cruz pendurada na frente (haste de baixo mais
        // comprida que as de cima e dos lados). Medidas em pixels do sprite: 3 de largura, 5 de altura.
        if (items.HasFlag(Accessory.CrossChain))
        {
            var color = ColorOf(Accessory.CrossChain);
            Cord(Accessory.CrossChain, longCord);
            // Tamanho de 1 pixel do sprite antes da escala 1,25 do modelo: na horizontal 1/34 m; na
            // vertical a câmera inclinada encurta, então precisa de mais altura no mundo.
            const float pxX = 1f / 34f / 1.25f, pxY = pxX / 0.766f;
            var top = surface.Point(0, drop);
            // Elo de 1 pixel entre o cordão e o topo da cruz, para ela não grudar no V da corrente.
            var crossTop = surface.Point(0, drop - 1.4f * pxY);
            Segment("Chest", top, crossTop, color);
            var down = (surface.Point(0, drop - 6f * pxY) - crossTop).Normalized();
            var outward = B(0, 1, 0);
            var basis = new Basis(Vector3.Right, -down, Vector3.Right.Cross(-down));
            var depth = 0.014f;
            Vector3 At(float pixelsDown) => crossTop + down * (pixelsDown * pxY) + outward * 0.006f;
            // Haste com 5 pixels (1 em cima da travessa, 3 embaixo) e travessa de 3 na 2ª linha.
            Add("Chest", new BoxMesh { Size = new Vector3(0.9f * pxX, 5f * pxY, depth) }, color, basis, At(2.5f));
            Add("Chest", new BoxMesh { Size = new Vector3(2.9f * pxX, 0.9f * pxY, depth) }, color, basis, At(1.5f));
        }

        if (items.HasFlag(Accessory.Bracelet))
            Wrist(skeleton, "R", ColorOf(Accessory.Bracelet), (b, m, c, ba, p) => Add(b, m, c, ba, p), null);
        if (items.HasFlag(Accessory.Watch))
            Wrist(skeleton, "L", ColorOf(Accessory.Watch), (b, m, c, ba, p) => Add(b, m, c, ba, p), Silver);

        return nodes;
    }

    /// <summary>Argola no pulso; com 'face', um mostrador por fora (relógio).</summary>
    private static void Wrist(Skeleton3D skeleton, string side, Color band,
        System.Action<string, Mesh, Color, Basis, Vector3> add, Color? face)
    {
        var elbow = Origin(skeleton, $"LowerArm.{side}");
        var wrist = Origin(skeleton, $"Hand.{side}");
        var dir = (wrist - elbow).Normalized();
        var at = elbow.Lerp(wrist, 0.85f);
        var bone = $"LowerArm.{side}";
        add(bone, new TorusMesh { InnerRadius = 0.027f, OuterRadius = 0.047f, Rings = 10, RingSegments = 4 },
            band, AlongY(dir), at);
        if (face is { } color)
        {
            var outward = new Vector3(Mathf.Sign(at.X), 0, 0);
            outward = (outward - dir * outward.Dot(dir)).Normalized();
            add(bone, new BoxMesh { Size = new Vector3(0.012f, 0.035f, 0.035f) }, color,
                AlongY(dir), at + outward * 0.038f);
        }
    }

    /// <summary>Raio do cordão das correntes (grosso o bastante para virar 1 pixel contínuo).</summary>
    private const float CordRadius = 0.0085f;

    /// <summary>
    /// Superfície do corpo em volta do pescoço, lida dos vértices da malha em repouso: dá o ponto
    /// da pele num ângulo (0 = frente, 90 = lado, 180 = nuca) e numa altura relativa à base do
    /// pescoço, para o cordão ficar apoiado no peito, no trapézio e nas costas.
    /// </summary>
    private sealed class BodySurface
    {
        private readonly List<Vector3> _triangles = new();
        private readonly Vector3 _axis;

        public BodySurface(Skeleton3D skeleton, Vector3 neckBase)
        {
            _axis = neckBase;
            foreach (var child in skeleton.GetChildren())
                if (child is MeshInstance3D { Mesh: { } mesh } instance)
                    foreach (var v in mesh.GetFaces())
                        _triangles.Add(instance.Transform * v);
        }

        public Vector3 Point(float angleDegrees, float height)
        {
            var a = Mathf.DegToRad(angleDegrees);
            var dir = B(Mathf.Sin(a), Mathf.Cos(a), 0);
            var y = _axis.Y + height;
            // Raio horizontal de fora para dentro, nessa altura: o primeiro toque é a pele por onde o
            // cordão passa (no lado, a rampa do trapézio perto do pescoço; na frente, o peito).
            var center = new Vector3(_axis.X, y, _axis.Z);
            var from = center + dir * 0.35f;
            var radius = 0.05f;
            for (var i = 0; i < _triangles.Count; i += 3)
            {
                var hit = Geometry3D.RayIntersectsTriangle(from, -dir, _triangles[i], _triangles[i + 1], _triangles[i + 2]);
                if (hit.VariantType == Variant.Type.Vector3)
                    radius = Mathf.Max(radius, (hit.AsVector3() - center).Dot(dir));
            }
            return new Vector3(_axis.X, y, _axis.Z) + dir * (radius + CordRadius * 0.4f);
        }

        /// <summary>Volta completa (o perfil vai de 0 a 180 graus e é espelhado do outro lado).</summary>
        public List<Vector3> Loop((float angle, float height)[] profile)
        {
            var points = new List<Vector3>();
            for (var deg = 0; deg < 360; deg += 12)
            {
                var side = deg <= 180 ? deg : 360 - deg;
                var height = profile[^1].height;
                for (var i = 1; i < profile.Length; i++)
                    if (side <= profile[i].angle)
                    {
                        var (a0, h0) = profile[i - 1];
                        var (a1, h1) = profile[i];
                        height = Mathf.Lerp(h0, h1, (side - a0) / (a1 - a0));
                        break;
                    }
                points.Add(Point(deg, height));
            }
            return points;
        }
    }

    private static Vector3 Origin(Skeleton3D skeleton, string bone) =>
        skeleton.GetBoneGlobalRest(skeleton.FindBone(bone)).Origin;

    /// <summary>Medida nos eixos do Blender (x direita, y frente, z cima) para os eixos do esqueleto.</summary>
    private static Vector3 B(float x, float y, float z) => new(x, z, -y);

    /// <summary>Orientação com o eixo Y na direção dada (cilindro e anel ficam ao longo dela).</summary>
    private static Basis AlongY(Vector3 y)
    {
        y = y.Normalized();
        var x = y.Cross(Vector3.Back);
        if (x.LengthSquared() < 1e-4f)
            x = Vector3.Right;
        x = x.Normalized();
        return new Basis(x, y, x.Cross(y));
    }
}
