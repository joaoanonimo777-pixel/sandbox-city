using System.Collections.Generic;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Deixa semitransparente qualquer prédio que esteja entre a câmera e o jogador.
/// Lança alguns raios do jogador em direção à câmera; os prédios atingidos (nós do grupo
/// "occluder") têm a transparência animada até <see cref="FadedTransparency"/>.
/// </summary>
public partial class OcclusionFader : Node
{
    public const string OccluderGroup = "occluder";

    public Node3D Target { get; set; }
    public Camera3D CameraRef { get; set; }

    public float FadedTransparency { get; set; } = 0.75f;
    public float FadeSpeed { get; set; } = 8f;

    private static readonly float[] RayHeights = { 0.2f, 1.0f, 1.8f };
    private readonly Dictionary<Node3D, float> _current = new();
    private readonly HashSet<Node3D> _blocking = new();

    public override void _PhysicsProcess(double delta)
    {
        if (Target == null || CameraRef == null)
            return;

        _blocking.Clear();
        var space = Target.GetWorld3D().DirectSpaceState;
        var towardCamera = CameraRef.GlobalTransform.Basis.Z; // câmera ortográfica: raios paralelos

        foreach (var height in RayHeights)
        {
            var from = Target.GlobalPosition + Vector3.Up * height;
            var query = PhysicsRayQueryParameters3D.Create(from, from + towardCamera * 150f);
            var exclude = new Godot.Collections.Array<Rid>();

            // Atravessa vários prédios no mesmo raio.
            for (var i = 0; i < 4; i++)
            {
                query.Exclude = exclude;
                var hit = space.IntersectRay(query);
                if (hit.Count == 0)
                    break;

                var collider = hit["collider"].As<Node>();
                if (collider?.GetParent() is Node3D building && building.IsInGroup(OccluderGroup))
                    _blocking.Add(building);
                exclude.Add(hit["rid"].AsRid());
            }
        }

        var step = 1f - Mathf.Exp(-FadeSpeed * (float)delta);
        foreach (var node in GetTree().GetNodesInGroup(OccluderGroup))
        {
            if (node is not Node3D building)
                continue;

            var target = _blocking.Contains(building) ? FadedTransparency : 0f;
            _current.TryGetValue(building, out var value);
            if (Mathf.IsEqualApprox(value, target))
                continue;

            value = Mathf.Abs(value - target) < 0.01f ? target : Mathf.Lerp(value, target, step);
            _current[building] = value;
            SetTransparency(building, value);
        }
    }

    private static void SetTransparency(Node node, float value)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is GeometryInstance3D geometry)
            {
                geometry.Transparency = value;
                // Prédio transparente não deve projetar sombra "fantasma" sobre o jogador.
                geometry.CastShadow = value > 0.01f
                    ? GeometryInstance3D.ShadowCastingSetting.Off
                    : GeometryInstance3D.ShadowCastingSetting.On;
            }
            SetTransparency(child, value);
        }
    }
}
