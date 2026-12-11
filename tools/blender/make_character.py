"""
Gera o personagem base do Cidade Sandbox: um MANEQUIM ARTICULADO low poly de 1,80 m.

Como um manequim de madeira de desenho, mas minimalista: cada parte do corpo é uma peça
separada, sem transição contínua entre elas — cada peça gira inteira com o seu osso
(animação rígida, simples e boa no pixelado). Não há bolas nas juntas: em cada articulação,
o membro menor cresce até ocupar o lugar da bola (o braço cobre o ombro, o antebraço o
cotovelo, a mão o pulso, a coxa o quadril, a canela o joelho, o pé o tornozelo).

Peças: cabeça, pescoço, caixa torácica (peito + costas), abdômen, bacia, e de cada lado
braço, antebraço, mão (chapa), coxa, canela, pé (chapa).

Proporções (cânone de 8 cabeças, cabeça = 22,5 cm): virilha na metade da altura (4 cabeças),
ombros ~2,3 cabeças de largura, braço até o meio da coxa.
Todas as medidas ficam na tabela M abaixo para ajuste fácil.

Rodar:
    blender --background --factory-startup --python tools/blender/make_character.py -- \
        --glb assets/characters/character.glb --blend art/characters/character.blend --preview <pasta>

Convenções: metros, origem entre os pés, frente = +Y (vira -Z no Godot, como os carros).
+X é a direita do personagem.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from carkit import clear_scene, finish, hull, material, tag, to_object  # noqa: E402

BODY = material("Body", "#d2c2a4", roughness=0.8)

# Zonas de cor: cada face guarda a zona do corpo (no atributo de cor "zone", R = zona / ZONE_SCALE).
# No jogo, um shader pinta cada zona com a cor da roupa que a cobre (ou da pele). A ordem tem
# que bater com scripts/World/Characters/BodyZone.cs.
ZONES = ["HEAD", "HAIR", "NECK", "CHEST", "SLEEVE_SHORT", "SLEEVE_UPPER", "FOREARM", "HAND",
         "ABDOMEN", "PELVIS", "THIGH_TOP", "THIGH_MID", "THIGH_LOW", "KNEE", "SHIN", "SOCK", "FOOT"]
ZONE_SCALE = 32.0
Z = {name: i for i, name in enumerate(ZONES)}
ZONE_LAYER = None  # camada int das faces durante a construção (zona + 1; 0 = ainda sem zona)

FRONT = Vector((0, 1, 0))
UP = Vector((0, 0, 1))

# --------------------------------------------------------------------------- medidas (m)

BASE = {
    # cabeça (altura 0,225 = 1 "cabeça"); jaw = largura relativa de queixo e mandíbula
    "head_bottom": 1.575, "head_top": 1.80, "head_w": 0.175, "head_d": 0.205, "jaw": 1.0,
    # seios (0 = sem): raio e saliência à frente do peito
    "bust_r": 0.0,
    # forma: afunilamento do tórax (largura embaixo / em cima), volume muscular (1 = neutro)
    "chest_taper": 0.74, "muscle": 1.0,
    # pescoço
    "neck_bottom": 1.495, "neck_top": 1.605, "neck_r": 0.052,
    # tronco
    "chest_bottom": 1.21, "chest_top": 1.53, "chest_w": 0.40, "chest_d": 0.235,
    "abdomen_bottom": 1.03, "abdomen_top": 1.20, "abdomen_w": 0.27, "abdomen_d": 0.18,
    "pelvis_bottom": 0.87, "pelvis_top": 1.02, "pelvis_w": 0.33, "pelvis_d": 0.20,
    # braços
    "shoulder_x": 0.228, "shoulder_z": 1.445, "shoulder_r": 0.052,
    "arm_spread_deg": 8,
    "upper_arm_len": 0.30, "upper_arm_w": 0.098, "elbow_r": 0.040,
    "forearm_len": 0.26, "forearm_w": 0.085, "wrist_r": 0.030,
    "hand_len": 0.185, "hand_w": 0.088, "hand_t": 0.032,
    # pernas
    "hip_x": 0.100, "hip_z": 0.905, "hip_r": 0.062,
    "thigh_len": 0.395, "thigh_w": 0.180, "knee_r": 0.052,
    "shin_len": 0.415, "shin_w": 0.118, "ankle_r": 0.036,
    "foot_len": 0.255, "foot_w": 0.095, "foot_h": 0.052, "heel_back": 0.06,
}

# Variações sobre a base (mesma altura de 1,80 m e mesmo esqueleto, para as animações servirem a todos).
# Estilo "desenho animado com anatomia real": diferenças levemente acentuadas para lerem bem em pixels.
VARIANTS = {
    "base": {},
    "male": {
        # ombros "de armário", peito e braços mais fortes, cintura e bacia retas, pescoço grosso
        "shoulder_x": 0.245, "chest_w": 0.43, "chest_d": 0.25,
        "upper_arm_w": 0.108, "forearm_w": 0.092, "neck_r": 0.058,
        "abdomen_w": 0.28, "pelvis_w": 0.32, "thigh_w": 0.182, "shin_w": 0.122,
        "jaw": 1.08, "hand_w": 0.094, "chest_taper": 0.66, "muscle": 1.35,
    },
    "female": {
        # ombros mais estreitos, cintura mais fina, bacia e coxas levemente mais largas, seios
        "shoulder_x": 0.198, "chest_w": 0.345, "chest_d": 0.215,
        "upper_arm_w": 0.084, "forearm_w": 0.072, "neck_r": 0.046,
        "abdomen_w": 0.235, "abdomen_d": 0.165,
        "pelvis_w": 0.345, "pelvis_d": 0.215, "hip_x": 0.104, "chest_taper": 0.80, "muscle": 0.8,
        "thigh_w": 0.188, "shin_w": 0.112,
        "head_w": 0.165, "head_d": 0.198, "jaw": 0.88,
        "hand_len": 0.172, "hand_w": 0.078, "hand_t": 0.028,
        "foot_len": 0.235, "foot_w": 0.085,
        "bust_r": 0.066,
    },
}

M = dict(BASE)  # medidas da variação sendo construída

# --------------------------------------------------------------------------- pontos das juntas


def arm_joints(s):
    spread = math.radians(M["arm_spread_deg"])
    shoulder = Vector((s * M["shoulder_x"], -0.01, M["shoulder_z"]))
    down = Vector((s * math.sin(spread), 0, -math.cos(spread)))
    elbow = shoulder + down * M["upper_arm_len"]
    fore = Vector((s * math.sin(spread), 0.06, -1)).normalized()  # cotovelo levemente dobrado
    wrist = elbow + fore * M["forearm_len"]
    tip = wrist + fore * (M["wrist_r"] + M["hand_len"])
    return shoulder, elbow, wrist, tip, down, fore


def leg_joints(s):
    hip = Vector((s * M["hip_x"], 0, M["hip_z"]))
    knee = hip + Vector((-s * 0.016, 0.022, -M["thigh_len"]))   # fêmur desce para dentro e à frente
    ankle = knee + Vector((-s * 0.004, -0.034, -M["shin_len"]))  # canela inclinada para trás
    toe = Vector((ankle.x, ankle.y + M["foot_len"] - M["heel_back"], 0.02))
    return hip, knee, ankle, toe


def bone_table():
    neck_base = Vector((0, 0, M["neck_bottom"]))
    head_base = Vector((0, 0.01, M["head_bottom"]))
    bones = {
        "Hips": (Vector((0, 0, M["hip_z"])), Vector((0, 0, M["pelvis_top"])), None),
        "Spine": (Vector((0, 0, M["pelvis_top"])), Vector((0, 0, M["chest_bottom"])), "Hips"),
        "Chest": (Vector((0, 0, M["chest_bottom"])), neck_base, "Spine"),
        "Neck": (neck_base, head_base, "Chest"),
        "Head": (head_base, Vector((0, 0.01, M["head_top"])), "Neck"),
    }
    for s, side in ((1, "R"), (-1, "L")):
        shoulder, elbow, wrist, tip, _, _ = arm_joints(s)
        hip, knee, ankle, toe = leg_joints(s)
        bones[f"UpperArm.{side}"] = (shoulder, elbow, "Chest")
        bones[f"LowerArm.{side}"] = (elbow, wrist, f"UpperArm.{side}")
        bones[f"Hand.{side}"] = (wrist, tip, f"LowerArm.{side}")
        bones[f"UpperLeg.{side}"] = (hip, knee, "Hips")
        bones[f"LowerLeg.{side}"] = (knee, ankle, f"UpperLeg.{side}")
        bones[f"Foot.{side}"] = (ankle, toe, f"LowerLeg.{side}")
    return bones


# --------------------------------------------------------------------------- formas


def section(w, d, chamfer):
    """Retângulo w (lado) x d (frente-trás) com cantos chanfrados: 8 pontos (u, v)."""
    hw, hd = w / 2, d / 2
    k = chamfer * min(hw, hd)
    return [(hw, -hd + k), (hw, hd - k), (hw - k, hd), (-hw + k, hd),
            (-hw, hd - k), (-hw, -hd + k), (-hw + k, -hd), (hw - k, -hd)]


def piece(bm, start, end, profile, chamfer=0.55, offsets=None, zones=None):
    """
    Peça ao longo de start -> end. profile: [(t, largura, profundidade)] com t de 0 a 1.
    offsets (opcional): deslocamento para frente (+) / trás (-) de cada seção.
    zones (opcional): [(t_inicio, zona)] em ordem; cria um corte em cada troca de zona,
    para a cor da roupa terminar numa linha reta (manga, barra da bermuda, meia...).
    """
    start, end = Vector(start), Vector(end)
    offsets = list(offsets) if offsets else [0.0] * len(profile)
    rows = [(t, w, d, o) for (t, w, d), o in zip(profile, offsets)]
    for zt, _zone in (zones or [])[1:]:
        if all(abs(r[0] - zt) > 1e-4 for r in rows):
            i = next(k for k, r in enumerate(rows) if r[0] > zt)
            a, b = rows[i - 1], rows[i]
            f = (zt - a[0]) / (b[0] - a[0])
            rows.insert(i, tuple(x + (y - x) * f for x, y in zip(a, b)))
    profile = [(t, w, d) for t, w, d, _o in rows]
    offsets = [o for *_r, o in rows]

    def zone_at(t):
        current = None
        for zt, zone in zones or []:
            if t >= zt - 1e-4:
                current = zone
        return current

    axis = (end - start).normalized()
    side = FRONT.cross(axis)
    if side.length < 1e-6:
        side = Vector((1, 0, 0))
    side.normalize()
    if side.x < 0:
        side = -side
    fwd = axis.cross(side).normalized()
    if fwd.dot(FRONT) < 0:
        fwd = -fwd

    loops = []
    for i, (t, w, d) in enumerate(profile):
        center = start.lerp(end, t) + fwd * offsets[i]
        loops.append([bm.verts.new(center + side * a + fwd * b) for a, b in section(w, d, chamfer)])
    n = len(loops[0])

    def put(face, t):
        tag([face], BODY)
        zone = zone_at(t)
        if zone is not None:
            face[ZONE_LAYER] = Z[zone] + 1

    for i in range(len(loops) - 1):
        a, b = loops[i], loops[i + 1]
        mid = (profile[i][0] + profile[i + 1][0]) / 2
        for k in range(n):
            j = (k + 1) % n
            put(bm.faces.new((a[k], a[j], b[j], b[k])), mid)
    put(bm.faces.new(list(reversed(loops[0]))), 0.0)
    put(bm.faces.new(loops[-1]), 1.0)


def plate(bm, base, length_dir, width_dir, thick_dir, length, w0, w1, t0, t1):
    """Chapa (mão/pé): começa em base, largura w0->w1 e espessura t0->t1 ao longo do comprimento."""
    pts = []
    for d, w, t in ((0, w0, t0), (length, w1, t1)):
        for sw in (-1, 1):
            for st in (-1, 1):
                pts.append(base + length_dir * d + width_dir * (sw * w / 2) + thick_dir * (st * t / 2))
    hull(bm, pts, BODY)


# --------------------------------------------------------------------------- peças


def build_head(bm):
    b, t = M["head_bottom"], M["head_top"]
    w, d = M["head_w"], M["head_d"]
    # Ovo facetado: queixo à frente, mandíbula, bochechas, crânio mais largo atrás e em cima.
    piece(bm, (0, 0.01, b), (0, 0.01, t), [
        (0.00, w * 0.42 * M["jaw"], d * 0.38),
        (0.12, w * 0.78 * M["jaw"], d * 0.74),
        (0.35, w * 0.96, d * 0.94),
        (0.60, w * 1.00, d * 1.00),
        (0.85, w * 0.88, d * 0.90),
        (1.00, w * 0.50, d * 0.55),
    ], chamfer=0.6, offsets=[0.050, 0.030, 0.012, 0.0, -0.005, -0.008],
        zones=[(0.0, "HEAD"), (0.74, "HAIR")])
    # Nariz discreto (indica para onde o manequim olha).
    hull(bm, [(0, 0.118, 1.655), (0.014, 0.100, 1.648), (-0.014, 0.100, 1.648),
              (0, 0.100, 1.695)], BODY)


def build_neck(bm):
    r = M["neck_r"]
    piece(bm, (0, -0.012, M["neck_bottom"]), (0, 0.018, M["neck_top"]),
          [(0, r * 2.1, r * 2.1), (0.5, r * 2, r * 2), (1, r * 1.9, r * 1.9)], chamfer=0.75)


def build_chest(bm):
    w, d, k, m = M["chest_w"], M["chest_d"], M["chest_taper"], M["muscle"]
    # Caixa torácica inclinada (o topo vai para trás, o peito "olha" levemente para cima).
    # Larga em cima (peitoral e dorsais = V do tronco), afunila para a cintura. O peitoral
    # projeta a frente: cada seção cresce em profundidade e avança metade disso.
    pec = 0.012 * m
    piece(bm, (0, 0.006, M["chest_bottom"]), (0, -0.022, M["chest_top"]), [
        (0.00, w * k, d * 0.80),
        (0.30, w * (k + 1) / 2 * 1.02, d * 0.95),
        (0.58, w * 1.00, d * 1.00 + pec * 2),
        (0.80, w * 0.97, d * 0.90 + pec),
        (1.00, w * 0.52, d * 0.55),
    ], chamfer=0.5, offsets=[0.0, 0.010, 0.014 + pec, 0.004 + pec / 2, -0.008])
    if M["bust_r"] > 0:
        build_bust(bm, w, d)


def build_bust(bm, w, d):
    """Seios: cada um é uma gota facetada que nasce do peito em cima e fica mais cheia embaixo."""
    r = M["bust_r"]
    b, t = M["chest_bottom"], M["chest_top"]
    z = b + (t - b) * 0.40              # altura do volume mais cheio
    y_surface = d * 0.5 + 0.022         # frente do peito nessa altura (aprox.)
    for s in (1, -1):
        cx = s * w * 0.2
        pts = []
        # (altura relativa, quanto avança, meia-largura, meia-altura do anel)
        for dz, out, hw in ((r * 1.35, 0.0, r * 0.80), (r * 0.50, r * 0.70, r * 1.0),
                            (-r * 0.15, r * 0.95, r * 0.95), (-r * 0.70, r * 0.55, r * 0.75),
                            (-r * 0.95, 0.0, r * 0.62)):
            for a in range(8):
                ang = a * math.pi / 4
                x = cx + math.cos(ang) * hw
                yy = y_surface - 0.025 + out * (0.55 + 0.45 * abs(math.sin(ang)))
                pts.append(Vector((x, yy, z + dz)))
        hull(bm, pts, BODY)

def build_abdomen(bm):
    w, d = M["abdomen_w"], M["abdomen_d"]
    piece(bm, (0, 0.012, M["abdomen_bottom"]), (0, 0.004, M["abdomen_top"]), [
        (0.0, w * 1.00, d * 0.98),
        (0.5, w * 0.96, d * 1.00),
        (1.0, w * 1.02, d * 0.96),
    ], chamfer=0.6, offsets=[0.0, 0.004, 0.0])


def build_pelvis(bm):
    w, d = M["pelvis_w"], M["pelvis_d"]
    # Bacia: larga em cima (cristas do quadril), estreita embaixo (virilha).
    piece(bm, (0, -0.012, M["pelvis_bottom"]), (0, 0.008, M["pelvis_top"]), [
        (0.00, w * 0.45, d * 0.70),
        (0.35, w * 0.92, d * 1.10),
        (0.70, w * 1.00, d * 1.04),
        (1.00, w * 0.88, d * 0.92),
    ], chamfer=0.55, offsets=[-0.004, -0.008, -0.004, 0.0])  # glúteos


def build_upper_arm(bm, s):
    # O braço engole a bola do ombro: começa no topo dela, com a ponta arredondada.
    shoulder, elbow, _w, _t, down, _f = arm_joints(s)
    r, w = M["shoulder_r"], M["upper_arm_w"]
    start = shoulder - down * r
    end = elbow - down * (M["elbow_r"] + 0.006)
    length = (end - start).length
    m = M["muscle"]
    bic = 0.008 * m
    piece(bm, start, end, [
        (0.0, 2 * r * 0.55, 2 * r * 0.60),
        (r * 0.5 / length, 2 * r * 1.0, 2 * r * 0.98),
        (r * 1.4 / length, w * (1 + 0.10 * m), w * 1.05),   # deltoide
        (0.42, w * 0.90, w * 0.95),
        (0.62, w * 0.92, w * 0.95 + bic * 2),               # bíceps
        (1.0, w * 0.74, w * 0.78),
    ], offsets=[0.0, 0.0, 0.0, 0.0, bic, 0.0], zones=[(0.0, "SLEEVE_SHORT"), (0.45, "SLEEVE_UPPER")])


def build_forearm(bm, s):
    # O antebraço engole a bola do cotovelo (dobra só num sentido, não precisa de bola).
    _s, elbow, wrist, _t, _d, fore = arm_joints(s)
    r, w = M["elbow_r"], M["forearm_w"]
    start = elbow - fore * r
    end = wrist - fore * (M["wrist_r"] + 0.006)
    length = (end - start).length
    piece(bm, start, end, [
        (0.0, 2 * r * 0.80, 2 * r * 0.85),
        (r / length, 2 * r * 1.0, 2 * r * 1.0),
        ((r + 0.06) / length, w, w),
        (1.0, w * 0.62, w * 0.55),
    ])


def stacked_hull(bm, sections):
    """Casco convexo por seções retangulares: [(centro, eixo_largura, eixo_espessura, largura, espessura)]."""
    pts = []
    for center, wd, td, w, t in sections:
        for sw in (-1, 1):
            for st in (-1, 1):
                pts.append(center + wd * (sw * w / 2) + td * (st * t / 2))
    hull(bm, pts, BODY)


def build_hand(bm, s):
    # A mão engole a bola do pulso: chapa reta que começa no pulso.
    _s, _e, wrist, _t, _d, fore = arm_joints(s)
    r = M["wrist_r"]
    side = Vector((1, 0, 0))
    fwd = fore.cross(side).normalized()
    if fwd.dot(FRONT) < 0:
        fwd = -fwd
    hw, ht, hl = M["hand_w"], M["hand_t"], M["hand_len"]
    stacked_hull(bm, [
        (wrist - fore * r * 0.9, fwd, side, 2 * r * 1.05, 2 * r * 0.8),       # pulso
        (wrist + fore * (r + 0.06), fwd, side, hw, ht),                       # palma
        (wrist + fore * (r + hl), fwd, side, hw * 0.8, ht * 0.7),             # ponta dos dedos
    ])
    # Polegar: pequena chapa à frente da palma.
    thumb_base = wrist + fore * (r + 0.015) + fwd * (hw * 0.4) - side * (s * 0.008)
    thumb_dir = (fore + fwd * 0.6).normalized()
    plate(bm, thumb_base, thumb_dir, side, fwd, 0.075, 0.026, 0.020, 0.024, 0.018)


def build_thigh(bm, s):
    # A coxa engole a bola do quadril: o topo entra na bacia.
    hip, knee, _a, _t = leg_joints(s)
    r, w = M["hip_r"], M["thigh_w"]
    axis = (knee - hip).normalized()
    start = hip - axis * r * 0.9
    end = knee - axis * (M["knee_r"] + 0.006)
    length = (end - start).length
    piece(bm, start, end, [
        (0.0, w * 0.72, w * 0.78),
        (r / length, w * 0.97, w * 1.02),
        (0.32, w, w * 1.04 + 0.016 * M["muscle"]),
        (0.66, w * 0.82, w * 0.86 + 0.012 * M["muscle"]),
        (1.0, w * 0.62, w * 0.66),
    ], offsets=[0.0, 0.0, 0.008 * M["muscle"], 0.010 * M["muscle"], 0.0],
        zones=[(0.0, "THIGH_TOP"), (0.36, "THIGH_MID"), (0.74, "THIGH_LOW")])


def build_shin(bm, s):
    # A canela engole a bola do joelho (o joelho só dobra para trás).
    _h, knee, ankle, _t = leg_joints(s)
    r, w = M["knee_r"], M["shin_w"]
    axis = (ankle - knee).normalized()
    start = knee - axis * r
    end = ankle - axis * 0.012   # desce até perto do tornozelo (o pé é baixo)
    length = (end - start).length
    # Joelho arredondado em cima, panturrilha com volume para trás, afinando até o tornozelo.
    piece(bm, start, end, [
        (0.0, 2 * r * 0.80, 2 * r * 0.85),
        (r / length, 2 * r * 1.0, 2 * r * 1.0),
        (0.30, w, w * 1.05 + 0.016 * M["muscle"]),
        (0.68, w * 0.68, w * 0.72),
        (1.0, w * 0.52, w * 0.56),
    ], offsets=[0.0, 0.0, -0.012 - 0.008 * M["muscle"], -0.006, 0.0],
        zones=[(0.0, "KNEE"), (0.24, "SHIN"), (0.80, "SOCK")])


def build_foot(bm, s):
    # O pé engole a bola do tornozelo: chapa do calcanhar à ponta que sobe até o tornozelo.
    _h, _k, ankle, _t = leg_joints(s)
    r = M["ankle_r"]
    heel = Vector((ankle.x, ankle.y - M["heel_back"], 0.0))
    length, w, h = M["foot_len"], M["foot_w"], M["foot_h"]
    pts = []
    for y, top, width in ((0, h, w * 0.85), (length * 0.45, h * 0.9, w), (length, h * 0.4, w * 0.9)):
        for sw in (-1, 1):
            for z in (0.0, top):
                pts.append(heel + Vector((sw * width / 2, y, z)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            pts.append(ankle + Vector((sx * r * 0.95, sy * r * 0.95, 0.0)))  # sobe só até o tornozelo
    hull(bm, pts, BODY)

# --------------------------------------------------------------------------- montagem


def preview_zone_material(obj, face_zones):
    """Só para revisar no Blender: o material mostra as zonas com cores distintas (o jogo usa o shader)."""
    mat = obj.data.materials[0] if obj.data.materials else None
    if mat is None:
        return
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "zone"
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    import colorsys
    elements = ramp.color_ramp.elements
    for i in range(len(ZONES)):
        r, g, b = colorsys.hsv_to_rgb((i * 0.381) % 1.0, 0.45, 0.9)
        e = elements[i] if i < len(elements) else elements.new(0)
        e.position = (i - 0.5) / ZONE_SCALE if i else 0.0
        e.color = (r, g, b, 1)
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(attr.outputs["Color"], sep.inputs[0])
    links.new(sep.outputs[0], ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])


def build_body():
    global ZONE_LAYER
    bm = bmesh.new()
    layer = bm.verts.layers.int.new("bone")
    ZONE_LAYER = bm.faces.layers.int.new("zone")
    names = list(bone_table().keys())

    def part(bone, zone, fn, *args):
        fn(bm, *args)
        index = names.index(bone) + 1
        for v in bm.verts:
            if v[layer] == 0:
                v[layer] = index
        for f in bm.faces:
            if f[ZONE_LAYER] == 0:
                f[ZONE_LAYER] = Z[zone] + 1

    part("Head", "HEAD", build_head)
    part("Neck", "NECK", build_neck)
    part("Chest", "CHEST", build_chest)
    part("Spine", "ABDOMEN", build_abdomen)
    part("Hips", "PELVIS", build_pelvis)
    for s, side in ((1, "R"), (-1, "L")):
        part(f"UpperArm.{side}", "SLEEVE_UPPER", build_upper_arm, s)
        part(f"LowerArm.{side}", "FOREARM", build_forearm, s)
        part(f"Hand.{side}", "HAND", build_hand, s)
        part(f"UpperLeg.{side}", "THIGH_MID", build_thigh, s)
        part(f"LowerLeg.{side}", "SHIN", build_shin, s)
        part(f"Foot.{side}", "FOOT", build_foot, s)
    face_zones = [f[ZONE_LAYER] - 1 for f in bm.faces]

    bm.verts.index_update()
    groups = {}
    for v in bm.verts:
        groups.setdefault(names[v[layer] - 1], []).append(v.index)
    obj = to_object("Body", bm)
    # Zona de cada face -> atributo de cor por canto (exportado como COLOR_0 no glTF).
    colors = obj.data.color_attributes.new("zone", "FLOAT_COLOR", "CORNER")
    for poly, zone in zip(obj.data.polygons, face_zones):
        for li in poly.loop_indices:
            colors.data[li].color = (zone / ZONE_SCALE, 0.0, 0.0, 1.0)
    obj.data.color_attributes.active_color = colors
    preview_zone_material(obj, face_zones)
    for name, indices in groups.items():
        obj.vertex_groups.new(name=name).add(indices, 1.0, "REPLACE")
    return obj


def build_armature():
    data = bpy.data.armatures.new("Skeleton")
    arm = bpy.data.objects.new("Skeleton", data)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    edit = {}
    for name, (head, tail, parent) in bone_table().items():
        bone = data.edit_bones.new(name)
        bone.head, bone.tail = head, tail
        if parent:
            bone.parent = edit[parent]
            bone.use_connect = False
        edit[name] = bone
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def main():
    # --variants male,female: constrói as variações pedidas; mais de uma fica lado a lado (comparação).
    from carkit import arg
    names = (arg("--variants") or "base").split(",")
    clear_scene()
    spacing = 0.9
    for i, name in enumerate(names):
        M.clear()
        M.update(BASE)
        M.update(VARIANTS[name])
        arm = build_armature()
        body = build_body()
        arm.name, arm.data.name, body.name = f"{name}_Skeleton", f"{name}_Skeleton", f"{name}_Body"
        body.parent = arm
        body.modifiers.new("Armature", "ARMATURE").object = arm
        arm.location.x = (i - (len(names) - 1) / 2) * spacing
    finish("character", ortho_scale=3.0, center_z=0.92)


main()
