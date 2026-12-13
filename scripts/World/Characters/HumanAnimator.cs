using System;
using Godot;

namespace CidadeSandbox.World.Characters;

/// <summary>
/// Animação procedural do manequim (parado, andando e correndo), feita girando os ossos
/// direto no código, sem clipes de animação. Como cada peça é rígida, basta girar as
/// articulações: o quadril e o ombro balançam para frente e para trás, o joelho dobra só
/// para trás e o cotovelo só para frente (dobradiças), e o quadril desce o quanto for
/// preciso para o pé de apoio ficar no chão.
///
/// Quem usa só informa a velocidade (<see cref="Speed"/>, m/s); o passo, a amplitude e a
/// mistura entre andar e correr saem dela.
/// </summary>
public sealed class HumanAnimator
{
    // Mistura: abaixo de ~2,6 m/s é andar; acima de ~4,5 m/s é correr.
    private const float RunBlendStart = 2.4f;
    private const float RunBlendEnd = 4.8f;

    /// <summary>Ritmo da respiração parada (radianos por segundo; um ciclo ≈ 3,9 s).</summary>
    public const float BreathRate = 1.6f;

    /// <summary>Quanto o tronco sobe ao respirar: 1 pixel do sprite (a 34 px/m, vendo de 40°, e com
    /// o modelo escalado 1,25x).</summary>
    private const float BreathHeight = 1f / (34f * 0.766f) / 1.25f;

    /// <summary>Fixa a respiração (0 = solto, 1 = cheio); o gerador de sprites usa só 0 e 1, para
    /// o tronco ficar exatamente 1 pixel acima.</summary>
    public float? BreathLift { get; set; }

    // Pose parada relaxada (graus).
    private const float IdleLegSpread = 5f;    // cada coxa abre para fora
    private const float IdleKnee = 4f;        // os dois joelhos levemente dobrados
    private const float IdleSlouch = 2f;      // coluna relaxada para frente
    private const float IdleArmIn = 7f;        // braços para perto da cintura
    private const float IdleElbow = 12f;      // cotovelo levemente dobrado

    public float Speed { get; set; }

    private readonly Skeleton3D _skeleton;
    private readonly Joint _hips, _spine, _chest, _neck, _head;
    private readonly Joint[] _thigh = new Joint[2], _shin = new Joint[2], _foot = new Joint[2];
    private readonly Joint[] _upperArm = new Joint[2], _forearm = new Joint[2];
    private readonly float _thighLen, _shinLen;

    private float _phase;     // 0..1: um ciclo = dois passos
    private float _move;      // 0 parado .. 1 em movimento (suavizado)
    private float _run;       // 0 andando .. 1 correndo (suavizado)
    private float _time;

    public HumanAnimator(Skeleton3D skeleton)
    {
        _skeleton = skeleton;
        _hips = new Joint(skeleton, "Hips");
        _spine = new Joint(skeleton, "Spine");
        _chest = new Joint(skeleton, "Chest");
        _neck = new Joint(skeleton, "Neck");
        _head = new Joint(skeleton, "Head");
        string[] sides = { "R", "L" };
        for (var i = 0; i < 2; i++)
        {
            _thigh[i] = new Joint(skeleton, $"UpperLeg.{sides[i]}");
            _shin[i] = new Joint(skeleton, $"LowerLeg.{sides[i]}");
            _foot[i] = new Joint(skeleton, $"Foot.{sides[i]}");
            _upperArm[i] = new Joint(skeleton, $"UpperArm.{sides[i]}");
            _forearm[i] = new Joint(skeleton, $"LowerArm.{sides[i]}");
        }
        _thighLen = _thigh[0].RestOrigin.DistanceTo(_shin[0].RestOrigin);
        _shinLen = _shin[0].RestOrigin.DistanceTo(_foot[0].RestOrigin);
    }

    public void Update(float dt)
    {
        _time += dt;
        _move = Mathf.Lerp(_move, Mathf.Clamp(Speed / 0.8f, 0f, 1f), 1f - Mathf.Exp(-10f * dt));
        var runTarget = Mathf.SmoothStep(RunBlendStart, RunBlendEnd, Speed);
        _run = Mathf.Lerp(_run, runTarget, 1f - Mathf.Exp(-8f * dt));

        // Comprimento de um ciclo (dois passos): passada mais longa correndo.
        var cycle = Mathf.Lerp(1.3f, 2.6f, _run);
        _phase = (_phase + Speed * dt / cycle) % 1f;

        float W(float walk, float run) => Mathf.Lerp(walk, run, _run) * _move;
        const float Deg = Mathf.Pi / 180f;

        // Pernas: direita (0) e esquerda (1) defasadas meio ciclo.
        // Andando, a perna trabalha mais à frente do corpo: a de trás estica pouco (contida)
        // e a da frente alcança o passo. Correndo, o mesmo, com mais amplitude.
        var still = 1f - _move;   // 1 parado .. 0 em movimento
        var thighAmp = W(18f, 36f) * Deg;
        var thighBias = W(6f, 12f) * Deg;
        var kneeBase = W(5f, 22f) * Deg;
        var kneeSwing = W(40f, 105f) * Deg;
        var reach = new float[2];
        for (var i = 0; i < 2; i++)
        {
            var p = (_phase + i * 0.5f) * Mathf.Tau;
            var thigh = thighBias + thighAmp * Mathf.Sin(p);
            // O joelho dobra no balanço e quase estica no apoio. Correndo, a dobra vem logo que o
            // pé sai do chão (calcanhar sobe para trás); andando, vem mais tarde, com a coxa já
            // passando embaixo do corpo, para o pé subir ali e não ficar "chutando" para trás.
            var fold = 0.5f + 0.5f * Mathf.Cos(p + Mathf.Lerp(0.2f, 0.9f, _run));
            var knee = -(kneeBase + kneeSwing * fold * fold);
            var foot = -(thigh + knee) * 0.75f;   // pé tende a ficar paralelo ao chão
            // Parado e relaxado: as duas pernas iguais, um pouco abertas e com o joelho levemente dobrado.
            var outward = (i == 0 ? 1f : -1f) * IdleLegSpread * Deg * still;
            var relaxKnee = -IdleKnee * Deg * still;
            _thigh[i].Set(thigh - relaxKnee * 0.5f, 0f, default, outward);
            _shin[i].Set(knee + relaxKnee);
            _foot[i].Set(foot + relaxKnee * -0.5f, 0f, default, -outward);
            reach[i] = _thighLen * Mathf.Cos(thigh) + _shinLen * Mathf.Cos(thigh + knee);
        }

        // O quadril desce até o pé mais esticado tocar o chão (sobe e desce sozinho a cada passo).
        var drop = _thighLen + _shinLen - Mathf.Max(reach[0], reach[1]);
        var p2 = _phase * Mathf.Tau;
        var sway = Mathf.Sin(p2) * W(0.012f, 0.008f);           // balanço lateral do quadril
        _hips.Set(0f, Mathf.Sin(p2) * W(5f, 8f) * Deg, new Vector3(sway, -drop, 0f));

        // Tronco: inclina para frente ao correr e gira ao contrário do quadril.
        // Respirando, só o tronco sobe (até 1 pixel do sprite) e desce, sem girar nada: tronco,
        // trapézio e pescoço sobem; a cabeça (rosto, óculos, tapa-olho), braços e pernas ficam
        // parados (descem o mesmo tanto que o tronco sobe), e a tatuagem do peito/costas só se
        // desloca, sem deformar. A subida é na vertical do modelo (não nos eixos de cada osso, que
        // mudam entre o esqueleto do homem e o da mulher).
        var breathAmount = BreathLift ?? (Mathf.Sin(_time * BreathRate) * 0.5f + 0.5f);
        var lift = new Vector3(0f, breathAmount * (1f - _move) * BreathHeight, 0f);
        _spine.Set(-W(2f, 7f) * Deg + IdleSlouch * Deg * still, -Mathf.Sin(p2) * W(4f, 7f) * Deg, _spine.ToParentSpace(lift));
        _chest.Set(-W(1f, 5f) * Deg, -Mathf.Sin(p2) * W(3f, 6f) * Deg);
        _neck.Set(W(2f, 8f) * Deg);
        _head.Set(W(1f, 4f) * Deg, 0f, _head.ToParentSpace(-lift));

        // Braços: balançam ao contrário da perna do mesmo lado; correndo, cotovelo bem dobrado.
        var armAmp = W(14f, 26f) * Deg;
        var armBias = W(0f, 4f) * Deg;
        for (var i = 0; i < 2; i++)
        {
            var p = (_phase + i * 0.5f) * Mathf.Tau;
            var swing = armBias - armAmp * Mathf.Sin(p);
            // Cotovelo: quase reto andando (dobra um pouco quando o braço vem à frente); ~80° correndo,
            // abrindo um pouco quando o braço vai para trás, para a mão nunca subir acima do peito.
            var elbow = Mathf.Lerp(8f * Deg + Mathf.Max(0f, swing) * 0.3f, 75f * Deg + Mathf.Min(0f, swing) * 0.5f, _run);
            elbow = Mathf.Lerp(IdleElbow * Deg, elbow, _move);
            // Parado: braços encostados perto da cintura.
            var armIn = (i == 0 ? -1f : 1f) * IdleArmIn * Deg * still;
            _upperArm[i].Set(swing, 0f, _upperArm[i].ToParentSpace(-lift), armIn);
            _forearm[i].Set(elbow);
        }
    }

    /// <summary>
    /// Osso com a rotação de dobradiça no eixo lateral do corpo (X do modelo; positivo leva
    /// para frente o que aponta para baixo) e, opcionalmente, giro no eixo vertical (Y).
    /// </summary>
    private sealed class Joint
    {
        private readonly Skeleton3D _skeleton;
        private readonly int _bone;
        private readonly Quaternion _restRotation;
        private readonly Vector3 _restPosition;
        private readonly Vector3 _side, _up, _front;

        public Vector3 RestOrigin { get; }

        public Joint(Skeleton3D skeleton, string name)
        {
            _skeleton = skeleton;
            _bone = skeleton.FindBone(name);
            if (_bone < 0)
                throw new ArgumentException($"Osso '{name}' não encontrado no modelo.");
            var rest = skeleton.GetBoneRest(_bone);
            _restRotation = rest.Basis.GetRotationQuaternion();
            _restPosition = rest.Origin;
            var global = skeleton.GetBoneGlobalRest(_bone);
            RestOrigin = global.Origin;
            var toLocal = global.Basis.Orthonormalized().Inverse();
            // Frente do modelo é -Z: girar +X leva o que aponta para baixo para a frente.
            _side = (toLocal * Vector3.Right).Normalized();
            _up = (toLocal * Vector3.Up).Normalized();
            _front = (toLocal * Vector3.Back).Normalized();
        }

        /// <param name="roll">Giro no eixo da frente (positivo leva para a direita do modelo, +X).</param>
        /// <summary>Um deslocamento do esqueleto (eixos do modelo) nos eixos do osso pai (onde a posição do osso é medida).</summary>
        public Vector3 ToParentSpace(Vector3 offset)
        {
            var parent = _skeleton.GetBoneParent(_bone);
            return parent < 0 ? offset : _skeleton.GetBoneGlobalPose(parent).Basis.Inverse() * offset;
        }

        public void Set(float hinge, float twist = 0f, Vector3 offset = default, float roll = 0f)
        {
            var rotation = _restRotation * new Quaternion(_front, roll) * new Quaternion(_side, hinge) * new Quaternion(_up, twist);
            _skeleton.SetBonePoseRotation(_bone, rotation);
            _skeleton.SetBonePosePosition(_bone, _restPosition + offset);
        }
    }
}
