using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Sombra da pessoa no modo sprite: um boneco de cápsulas invisível (só projeta sombra) no lugar
/// do modelo 3D, com pernas e braços balançando ao andar. Bem mais barato que o modelo com
/// esqueleto, e a sombra continua seguindo o sol. Medidas do manequim já na escala do jogo.
/// </summary>
public partial class SpriteShadow : Node3D
{
    private const float S = HumanModel.Scale;
    private readonly Node3D[] _legs = new Node3D[2];
    private readonly Node3D[] _arms = new Node3D[2];
    private float _phase;

    public override void _Ready()
    {
        // Tronco achatado (mais largo que fundo), ombros, quadril e pescoço: sem eles a sombra tinha
        // buracos entre os braços e o corpo e entre a cabeça e o tronco.
        Part(this, new CapsuleMesh { Radius = 0.17f * S, Height = 0.68f * S }, new Vector3(0, 1.21f * S, 0), new Vector3(1.25f, 1f, 0.8f));
        Part(this, new CapsuleMesh { Radius = 0.075f * S, Height = 0.52f * S }, new Vector3(0, 1.42f * S, 0), Vector3.One, new Vector3(0, 0, Mathf.Pi / 2));
        Part(this, new BoxMesh { Size = new Vector3(0.36f, 0.22f, 0.22f) * S }, new Vector3(0, 0.95f * S, 0));
        Part(this, new CylinderMesh { TopRadius = 0.06f * S, BottomRadius = 0.065f * S, Height = 0.2f * S, RadialSegments = 8 }, new Vector3(0, 1.56f * S, 0));
        Part(this, new SphereMesh { Radius = 0.105f * S, Height = 0.23f * S, RadialSegments = 8, Rings = 4 }, new Vector3(0, 1.69f * S, 0.01f * S));
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? 1f : -1f;
            _legs[i] = Pivot(new Vector3(side * 0.1f * S, 0.9f * S, 0));
            Part(_legs[i], new CapsuleMesh { Radius = 0.07f * S, Height = 0.9f * S }, new Vector3(0, -0.45f * S, 0));
            // Braço colado ao tronco (encosta nele, como no sprite parado).
            _arms[i] = Pivot(new Vector3(side * 0.235f * S, 1.44f * S, 0));
            Part(_arms[i], new CapsuleMesh { Radius = 0.055f * S, Height = 0.74f * S }, new Vector3(side * 0.01f * S, -0.35f * S, 0));
        }
    }

    /// <summary>Balança pernas e braços conforme a velocidade (mesmo ciclo dos sprites).</summary>
    public void Update(float speed, float dt)
    {
        if (_legs[0] == null)
            return;
        var amount = Mathf.Clamp(speed / 1.4f, 0f, 1f);
        var cycle = Mathf.Lerp(SpriteBaker.CycleMeters, 2.6f, Mathf.SmoothStep(2.4f, 4.8f, speed));
        _phase = (_phase + speed * dt / cycle) % 1f;
        var swing = Mathf.Sin(_phase * Mathf.Tau) * 0.5f * amount;
        for (var i = 0; i < 2; i++)
        {
            var sign = i == 0 ? 1f : -1f;
            _legs[i].Rotation = new Vector3(sign * swing, 0, 0);
            _arms[i].Rotation = new Vector3(-sign * swing * 0.8f, 0, 0);
        }
    }

    private Node3D Pivot(Vector3 at)
    {
        var pivot = new Node3D { Position = at };
        AddChild(pivot);
        return pivot;
    }

    private static void Part(Node3D parent, Mesh mesh, Vector3 at, Vector3? scale = null, Vector3? rotation = null) =>
        parent.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            Position = at,
            Scale = scale ?? Vector3.One,
            Rotation = rotation ?? Vector3.Zero,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
        });
}
