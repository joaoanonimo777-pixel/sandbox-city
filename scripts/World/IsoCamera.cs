using System;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Câmera isométrica ortográfica que segue o alvo suavemente.
/// Zoom em degraus com a roda do mouse (chamado pelo Game).
/// </summary>
public partial class IsoCamera : Camera3D
{
    public Node3D Target { get; set; }

    public float Yaw { get; set; } = 45f;
    public float Pitch { get; set; } = -40f;
    public float Distance { get; set; } = 80f;
    public float FollowSharpness { get; set; } = 8f;

    private static readonly float[] ZoomLevels = { 14f, 20f, 28f, 40f };
    private int _zoomIndex = 2;
    private Vector3 _focus;

    public override void _Ready()
    {
        Projection = ProjectionType.Orthogonal;
        Size = ZoomLevels[_zoomIndex];
        Near = 1f;
        Far = 250f;
        RotationDegrees = new Vector3(Pitch, Yaw, 0);
        if (Target != null)
            _focus = Target.GlobalPosition;
        Current = true;
    }

    public override void _Process(double delta)
    {
        if (Target != null)
        {
            var targetPos = Target.GetGlobalTransformInterpolated().Origin;
            _focus = _focus.Lerp(targetPos, 1f - Mathf.Exp(-FollowSharpness * (float)delta));
        }
        GlobalPosition = _focus + GlobalTransform.Basis.Z * Distance;
    }

    /// <summary>step &lt; 0 aproxima, step &gt; 0 afasta.</summary>
    public void Zoom(int step)
    {
        _zoomIndex = Math.Clamp(_zoomIndex + step, 0, ZoomLevels.Length - 1);
        Size = ZoomLevels[_zoomIndex];
    }
}
