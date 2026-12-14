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
        Accessory.DropEarrings, Accessory.HoopEarrings, Accessory.Hat, Accessory.Cap, Accessory.TopHat, Accessory.Beret,
        Accessory.CapBack, Accessory.CowboyHat,
    };

    /// <summary>Cor padrão de cada acessório (mesma ordem de <see cref="All"/>).</summary>
    public static Color[] DefaultColors() => new[] { Gold, Gold, Black, Black, Gold, Black, Paper, Gold, Gold, Gold, Gold,
        new("#1c1c22"), new("#a8322d"), Black, new("#6b1f2a"), new("#2d4f8a"), new("#9a6a3c") };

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
            // Lentes claras ou coloridas (no 3D, a pele vista através delas).
            var lens = outfit.ClearLenses ? outfit.Skin : color;
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new BoxMesh { Size = new Vector3(0.07f * K, 0.046f, 0.02f) }, lens,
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

        // Brinco comprido: uma haste reta pendurada no lóbulo (2 a 3 pixels para baixo).
        if (items.HasFlag(Accessory.DropEarrings))
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new BoxMesh { Size = new Vector3(0.016f, 0.075f, 0.016f) },
                    ColorOf(Accessory.DropEarrings), Basis.Identity, H(s * 0.093f, 0, 0.065f) + B(0, 0, -0.04f));

        // Argola: anel de lado (de frente vira um risco; de perfil, a volta) pendurado no lóbulo.
        if (items.HasFlag(Accessory.HoopEarrings))
            foreach (var s in new[] { 1f, -1f })
                Add("Head", new TorusMesh { InnerRadius = 0.022f, OuterRadius = 0.034f, Rings = 16, RingSegments = 4 },
                    ColorOf(Accessory.HoopEarrings), new Basis(Vector3.Back, Mathf.Pi / 2), H(s * 0.094f, 0, 0.065f) + B(0, 0, -0.03f));

        // Chapéus: todos cobrem a cabeça da altura Garments.HatHairCut para cima (o penteado é cortado
        // ali), com a base em Up(0.17). O topo da cabeça fica a 0,225 da base, antes da escala K.
        Vector3 Up(float z) => H(0, 0.005f, z);
        foreach (var (item, back) in new[] { (Accessory.Cap, false), (Accessory.CapBack, true) })
        {
            if (!items.HasFlag(item))
                continue;
            var color = ColorOf(item);
            var s = back ? -1f : 1f;
            // Copa colada na cabeça e aba curta (para a frente ou, virado, para trás).
            Add("Head", new SphereMesh { Radius = 0.1f * K, Height = 0.1f * K, IsHemisphere = true, RadialSegments = 16, Rings = 6 },
                color, Basis.Identity, Up(0.17f));
            Add("Head", new BoxMesh { Size = new Vector3(0.12f * K, 0.025f, 0.06f * K) }, color.Darkened(0.15f),
                new Basis(Vector3.Right, 0.12f * s), H(0, 0.13f * s, 0.175f));
        }
        if (items.HasFlag(Accessory.Hat))
        {
            // Chapéu coco: copa redonda e baixa, aba estreita e fita escura.
            var color = ColorOf(Accessory.Hat);
            Add("Head", new SphereMesh { Radius = 0.088f * K, Height = 0.08f * K, IsHemisphere = true, RadialSegments = 16, Rings = 6 },
                color, Basis.Identity, Up(0.185f));
            Add("Head", new CylinderMesh { TopRadius = 0.12f * K, BottomRadius = 0.12f * K, Height = 0.024f, RadialSegments = 20 },
                color, Basis.Identity, Up(0.175f));
            Add("Head", new CylinderMesh { TopRadius = 0.09f * K, BottomRadius = 0.09f * K, Height = 0.026f, RadialSegments = 16 },
                color.Darkened(0.55f), Basis.Identity, Up(0.195f));
        }
        if (items.HasFlag(Accessory.TopHat))
        {
            var color = ColorOf(Accessory.TopHat);
            Add("Head", new CylinderMesh { TopRadius = 0.078f * K, BottomRadius = 0.074f * K, Height = 0.18f * K, RadialSegments = 16 },
                color, Basis.Identity, Up(0.27f));
            Add("Head", new CylinderMesh { TopRadius = 0.12f * K, BottomRadius = 0.12f * K, Height = 0.026f, RadialSegments = 20 },
                color, Basis.Identity, Up(0.175f));
            // Faixa clara na base da copa (de preto, a cartola leria como uma bola).
            Add("Head", new CylinderMesh { TopRadius = 0.081f * K, BottomRadius = 0.081f * K, Height = 0.032f, RadialSegments = 16 },
                color.Lightened(0.35f), Basis.Identity, Up(0.2f));
        }
        if (items.HasFlag(Accessory.CowboyHat))
        {
            var color = ColorOf(Accessory.CowboyHat);
            Add("Head", CowboyHat(), color, Basis.Identity, Up(0.17f));
            Add("Head", new CylinderMesh { TopRadius = 0.09f * K, BottomRadius = 0.092f * K, Height = 0.026f, RadialSegments = 16 },
                color.Darkened(0.55f), Basis.FromScale(new Vector3(1, 1, 1.12f)), Up(0.185f));
        }
        if (items.HasFlag(Accessory.Beret))
            // Boina: um disco fofo (esfera achatada) caído para um lado.
            Add("Head", new SphereMesh { Radius = 0.12f * K, Height = 0.08f * K, RadialSegments = 16, Rings = 6 },
                ColorOf(Accessory.Beret), new Basis(Vector3.Back, 0.2f), H(0.02f, -0.01f, 0.205f));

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
        Node3D marks = null;
        void Cord(Accessory item, (float angle, float height, float radius)[] profile)
        {
            var points = surface.Loop(profile);
            for (var i = 0; i < points.Count; i++)
                Segment("Chest", points[i], points[(i + 1) % points.Count], ColorOf(item));
            // Marcadores da volta (o 1º é a frente), para o sprite desenhar a corrente pixel a pixel.
            var rest = skeleton.GetBoneGlobalRest(skeleton.FindBone("Chest"));
            var attachment = new BoneAttachment3D { BoneName = "Chest" };
            skeleton.AddChild(attachment);
            nodes.Add(attachment);
            marks = new Node3D { Name = "ChainMarks", Transform = rest.AffineInverse() };
            attachment.AddChild(marks);
            for (var i = 0; i < points.Count; i++)
                marks.AddChild(new Node3D { Name = $"Point{i}", Position = points[i] });
        }
        void Segment(string bone, Vector3 a, Vector3 b, Color color)
        {
            var dir = b - a;
            Add(bone, new CylinderMesh { TopRadius = CordRadius, BottomRadius = CordRadius, Height = dir.Length() + CordRadius, RadialSegments = 5, Rings = 1 },
                color, AlongY(dir), (a + b) * 0.5f);
        }
        // Comprida: na frente apoiada no peito, caindo em V; dos lados e atrás uma volta redonda em
        // volta do pescoço, de raio fixo (apoiada na pele ela subia no ombro e ficava torta de lado).
        const float drop = -0.066f;   // quanto a frente cai abaixo da base do pescoço
        (float, float, float)[] longCord = { (0, drop, 0), (25, -0.03f, 0), (55, 0.0f, 0.15f), (90, 0.03f, 0.135f), (130, 0.035f, 0.1f), (180, 0.035f, 0.085f) };
        if (items.HasFlag(Accessory.Chain))
            Cord(Accessory.Chain, longCord);
        // Curta: a mesma volta, um pouco mais justa, caindo só um pouco na frente.
        if (items.HasFlag(Accessory.Choker))
            Cord(Accessory.Choker, new (float, float, float)[] { (0, -0.012f, 0), (25, 0.0f, 0), (55, 0.02f, 0.125f), (90, 0.035f, 0.115f), (130, 0.04f, 0.095f), (180, 0.04f, 0.085f) });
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
            marks?.AddChild(new Node3D { Name = "CrossTop", Position = crossTop });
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

        public Vector3 Point(float angleDegrees, float height, float fixedRadius = 0)
        {
            var a = Mathf.DegToRad(angleDegrees);
            var dir = B(Mathf.Sin(a), Mathf.Cos(a), 0);
            var center = new Vector3(_axis.X, _axis.Y + height, _axis.Z);
            if (fixedRadius > 0)
                return center + dir * fixedRadius;
            // Raio horizontal de fora para dentro, nessa altura: o primeiro toque é a pele do peito.
            // (Nos lados e atrás o raio bate antes no ombro ou na cabeça: lá a volta tem raio fixo.)
            var from = center + dir * 0.35f;
            var radius = 0.05f;
            for (var i = 0; i < _triangles.Count; i += 3)
            {
                var hit = Geometry3D.RayIntersectsTriangle(from, -dir, _triangles[i], _triangles[i + 1], _triangles[i + 2]);
                if (hit.VariantType == Variant.Type.Vector3)
                    radius = Mathf.Max(radius, (hit.AsVector3() - center).Dot(dir));
            }
            return center + dir * (radius + CordRadius * 0.4f);
        }

        /// <summary>
        /// Volta completa (o perfil vai de 0 a 180 graus e é espelhado do outro lado). Raio 0 = apoiado
        /// na pele (peito); senão, a distância fixa até o eixo do pescoço.
        /// </summary>
        public List<Vector3> Loop((float angle, float height, float radius)[] profile)
        {
            var points = new List<Vector3>();
            for (var deg = 0; deg < 360; deg += 12)
            {
                var side = deg <= 180 ? deg : 360 - deg;
                var (height, radius) = (profile[^1].height, profile[^1].radius);
                for (var i = 1; i < profile.Length; i++)
                    if (side <= profile[i].angle)
                    {
                        var (a0, h0, r0) = profile[i - 1];
                        var (a1, h1, r1) = profile[i];
                        var t = (side - a0) / (a1 - a0);
                        height = Mathf.Lerp(h0, h1, t);
                        // Entre um trecho apoiado e um de raio fixo, o raio da pele naquele ponto.
                        r0 = r0 > 0 ? r0 : (Point(a0, h0) - Point(a0, h0, 1e-4f)).Length();
                        r1 = r1 > 0 ? r1 : (Point(a1, h1) - Point(a1, h1, 1e-4f)).Length();
                        radius = profile[i - 1].radius <= 0 && profile[i].radius <= 0 ? 0 : Mathf.Lerp(r0, r1, t);
                        break;
                    }
                points.Add(Point(deg, height, radius));
            }
            return points;
        }
    }

    private static Vector3 Origin(Skeleton3D skeleton, string bone) =>
        skeleton.GetBoneGlobalRest(skeleton.FindBone(bone)).Origin;

    /// <summary>Medida nos eixos do Blender (x direita, y frente, z cima) para os eixos do esqueleto.</summary>
    private static Vector3 B(float x, float y, float z) => new(x, z, -y);

    /// <summary>
    /// Chapéu de cowboy (copa e aba, sem a fita), com a base em 0: copa oval com o vinco no meio do
    /// topo, de frente para trás, e as duas covas apertadas na frente; aba larga com os lados virados
    /// para cima e a frente e a trás um pouco caídas.
    /// </summary>
    private static ArrayMesh CowboyHat()
    {
        const float K = HeadScale;
        const int N = 24;
        float rx = 0.084f * K, ry = 0.095f * K, h = 0.085f * K;
        var mesh = new TriangleBuilder();
        float Crease(float x) => 0.032f * K * Mathf.Exp(-x * x / (0.0011f * K * K));
        // Covas: a copa aperta dos dois lados da frente, mais no alto.
        float Pinch(float a)
        {
            var p = 0f;
            foreach (var c in new[] { Mathf.Pi / 2 - 0.62f, Mathf.Pi / 2 + 0.62f })
            {
                var d = Mathf.AngleDifference(a, c);
                p += Mathf.Exp(-d * d / 0.09f);
            }
            return p;
        }
        Vector3 Side(int i, float t)
        {
            var a = i * Mathf.Tau / N;   // 0 = direita, 90 graus = frente
            var k = 1f - 0.07f * t - 0.24f * Pinch(a) * Mathf.SmoothStep(0.35f, 1f, t);
            float x = Mathf.Cos(a) * rx * k, y = Mathf.Sin(a) * ry * k;
            return B(x, y, h * t - Crease(x) * t * t * 0.7f);
        }
        Vector3 Top(int i, float f)
        {
            var rim = Side(i, 1f);
            float x = rim.X * f, y = -rim.Z * f;
            return B(x, y, h + 0.01f * K * (1 - f * f) - Crease(x) * (0.7f + 0.3f * (1 - f)));
        }
        Vector3 Brim(int i, float u)
        {
            var a = i * Mathf.Tau / N;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            float bx = Mathf.Lerp(rx * 0.98f, 0.165f * K, u), by = Mathf.Lerp(ry * 0.98f, 0.15f * K, u);
            var z = 0.004f + 0.05f * K * u * u * c * c * c * c - 0.014f * K * u * s * s;
            return B(c * bx, s * by, z);
        }
        var axis = B(0, 0, 1);
        float[] rings = { 0f, 0.35f, 0.7f, 1f };
        for (var i = 0; i < N; i++)
        {
            var j = (i + 1) % N;
            for (var r = 0; r + 1 < rings.Length; r++)
            {
                var mid = (Side(i, rings[r]) + Side(j, rings[r + 1])) / 2;
                mesh.Quad(Side(i, rings[r]), Side(j, rings[r]), Side(j, rings[r + 1]), Side(i, rings[r + 1]),
                    mid - axis * mid.Dot(axis));
            }
            float[] fs = { 1f, 0.66f, 0.33f };
            for (var r = 0; r + 1 < fs.Length; r++)
                mesh.Quad(Top(i, fs[r]), Top(j, fs[r]), Top(j, fs[r + 1]), Top(i, fs[r + 1]), axis);
            mesh.Tri(Top(i, fs[^1]), Top(j, fs[^1]), B(0, 0, h + 0.01f * K - Crease(0)), axis);
            for (var r = 0; r < 2; r++)
                mesh.Quad(Brim(i, r / 2f), Brim(j, r / 2f), Brim(j, (r + 1) / 2f), Brim(i, (r + 1) / 2f), axis);
        }
        return mesh.Commit();
    }

    /// <summary>Triângulos com a frente para o lado pedido (normal plana por triângulo).</summary>
    private sealed class TriangleBuilder
    {
        private readonly SurfaceTool _tool = new();

        public TriangleBuilder() => _tool.Begin(Mesh.PrimitiveType.Triangles);

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            var n = (b - a).Cross(c - a);
            if (n.Dot(outward) > 0)
                (b, c) = (c, b);   // no Godot a frente é a do sentido horário
            n = n.Normalized() * (n.Dot(outward) < 0 ? -1 : 1);
            foreach (var v in new[] { a, b, c })
            {
                _tool.SetNormal(n);
                _tool.AddVertex(v);
            }
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        public ArrayMesh Commit() => _tool.Commit();
    }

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
