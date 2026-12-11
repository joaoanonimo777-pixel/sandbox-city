using System;
using Godot;

namespace CidadeSandbox.World;

/// <summary>
/// Câmera isométrica ortográfica que segue o alvo suavemente.
/// Zoom em degraus com a roda do mouse (chamado pelo Game).
///
/// Na renderização em baixa resolução, a imagem só anda em pixels inteiros; numa velocidade de
/// 1,3 pixel por frame isso vira passos 1-1-2 (tremedeira). Por isso a câmera anda em pixels
/// inteiros e a fração que sobra (<see cref="SubPixelOffset"/>) é compensada pelo
/// <see cref="PixelRenderer"/>, deslocando a imagem ampliada na tela.
/// </summary>
public partial class IsoCamera : Camera3D
{
    public Node3D Target { get; set; }

    /// <summary>Encaixa a câmera na grade de pixels da renderização.</summary>
    public bool PixelSnap { get; set; } = true;

    /// <summary>Sobra do encaixe, em pixels da renderização (x para a direita, y para cima).</summary>
    public Vector2 SubPixelOffset { get; private set; }

    /// <summary>Tamanho de 1 pixel da renderização, em metros (Size = altura visível da câmera ortográfica).</summary>
    public float Texel => Size / GetViewport().GetVisibleRect().Size.Y;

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
        ProcessPriority = -10; // atualiza antes do PixelRenderer ler o SubPixelOffset
        // A câmera é movida a cada frame (não na física): sem isso o Godot a desenharia com a posição
        // interpolada de um frame atrás, dessincronizada da compensação de sobra de pixel.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
    }

    public override void _Process(double delta)
    {
        if (Target != null)
        {
            var targetPos = Target.GetGlobalTransformInterpolated().Origin;
            _focus = _focus.Lerp(targetPos, 1f - Mathf.Exp(-FollowSharpness * (float)delta));
        }

        var basis = GlobalTransform.Basis;
        var desired = _focus + basis.Z * Distance;
        if (!PixelSnap)
        {
            GlobalPosition = desired;
            SubPixelOffset = Vector2.Zero;
            return;
        }

        // Coordenadas nos eixos da tela (direita, cima, profundidade); direita/cima em pixels inteiros.
        var texel = Texel;
        var x = desired.Dot(basis.X);
        var y = desired.Dot(basis.Y);
        var snappedX = Mathf.Round(x / texel) * texel;
        var snappedY = Mathf.Round(y / texel) * texel;
        GlobalPosition = basis.X * snappedX + basis.Y * snappedY + basis.Z * desired.Dot(basis.Z);
        SubPixelOffset = new Vector2((x - snappedX) / texel, (y - snappedY) / texel);
    }

    /// <summary>step &lt; 0 aproxima, step &gt; 0 afasta.</summary>
    public void Zoom(int step)
    {
        _zoomIndex = Math.Clamp(_zoomIndex + step, 0, ZoomLevels.Length - 1);
        Size = ZoomLevels[_zoomIndex];
    }
}
