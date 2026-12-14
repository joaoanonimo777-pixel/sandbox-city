"""
Gera o personagem base do Cidade Sandbox: um MANEQUIM ARTICULADO low poly de 1,80 m.

Corpo contínuo e low poly: tronco (bacia + abdômen + peito), braços (ombro ao pulso) e pernas
(quadril ao tornozelo) são lofts inteiros, sem frestas; nas dobras (cintura, peito, cotovelo,
joelho) os vértices dividem o peso entre dois ossos e a dobra sai suave. Cabeça, pescoço, mãos
(em punho) e pés são peças rígidas que entram um pouco na vizinha, sem deixar fresta.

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
         "ABDOMEN", "PELVIS", "THIGH_TOP", "THIGH_MID", "THIGH_LOW", "KNEE", "SHIN", "SOCK", "FOOT",
         "FINGERS",   # dedos à parte da mão (luva sem dedos)
         "HAIR_STYLE",   # penteados (malhas por cima da cabeça); HAIR é o couro cabeludo
         "SKIRT"]        # saia e vestidos (malha que une as pernas, por cima delas)
ZONE_SCALE = 32.0
Z = {name: i for i, name in enumerate(ZONES)}
ZONE_LAYER = None  # camada int das faces durante a construção (zona + 1; 0 = ainda sem zona)

# Pesos dos ossos durante a construção: cada vértice tem um osso principal (BONE_LAYER, índice + 1;
# 0 = ainda sem osso) e, nas dobras, um segundo osso (BONE2_LAYER) com peso W2_LAYER.
BONE_LAYER = BONE2_LAYER = W2_LAYER = None
BONE_INDEX = {}
SIDE = {1: "R", -1: "L"}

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

# Cabeça maior que o real (estilo): +27% na largura, na profundidade e na altura, o que dá 2 pixels
# a mais de largura e de altura no sprite (34 px/m). Mais espaço para rosto, óculos, tatuagem,
# brinco e, no futuro, barba e bigode. O queixo fica no lugar; o topo da cabeça sobe.
HEAD_SCALE = 1.27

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
    ], chamfer=0.6, offsets=[o * HEAD_SCALE for o in (0.050, 0.030, 0.012, 0.0, -0.005, -0.008)],
        zones=[(0.0, "HEAD"), (0.74, "HAIR")])
    # Nariz discreto (indica para onde o manequim olha), na mesma proporção da cabeça.
    k, h = HEAD_SCALE, t - b
    front = 0.01 + d * 0.5
    hull(bm, [(0, front + 0.0055 * k, b + 0.356 * h), (0.014 * k, front - 0.0125 * k, b + 0.325 * h),
              (-0.014 * k, front - 0.0125 * k, b + 0.325 * h), (0, front - 0.0125 * k, b + 0.533 * h)], BODY)


def build_neck(bm):
    r = M["neck_r"]
    piece(bm, (0, -0.012, M["neck_bottom"]), (0, 0.018, M["neck_top"]),
          [(0, r * 2.1, r * 2.1), (0.5, r * 2, r * 2), (1, r * 1.9, r * 1.9)], chamfer=0.75)


def chain(bm, nodes, profile, chamfer=0.55, zones=None, bones=None, blend=0.035):
    """
    Loft contínuo ao longo de uma linha quebrada (ex.: ombro -> cotovelo -> pulso), sem frestas.
    profile: [(s, largura, profundidade, deslocamento_frente)] com s = distância desde nodes[0].
    zones: [(s_inicio, zona)]; bones: [(s_inicio, osso)]. Perto de cada troca de osso (±blend)
    os vértices ficam com peso dividido entre os dois, para a dobra sair suave.
    """
    nodes = [Vector(n) for n in nodes]
    seg = [(nodes[i + 1] - nodes[i]).length for i in range(len(nodes) - 1)]
    rows = sorted(profile, key=lambda r: r[0])
    for zs, _zone in (zones or [])[1:]:
        if rows[0][0] < zs < rows[-1][0] and all(abs(r[0] - zs) > 1e-4 for r in rows):
            i = next(k for k, r in enumerate(rows) if r[0] > zs)
            a, b = rows[i - 1], rows[i]
            f = (zs - a[0]) / (b[0] - a[0])
            rows.insert(i, tuple(x + (y - x) * f for x, y in zip(a, b)))

    def locate(s):
        acc = 0.0
        for i, length in enumerate(seg):
            if s <= acc + length or i == len(seg) - 1:
                p = nodes[i].lerp(nodes[i + 1], (s - acc) / length)
                d = (nodes[i + 1] - nodes[i]).normalized()
                # Perto de uma junta a direção vira aos poucos (as seções não se cruzam na dobra).
                if i + 1 < len(seg) and acc + length - s < blend:
                    k = 0.5 * (1 - (acc + length - s) / blend)
                    d = d.lerp((nodes[i + 2] - nodes[i + 1]).normalized(), k).normalized()
                if i > 0 and s - acc < blend:
                    k = 0.5 * (1 - (s - acc) / blend)
                    d = d.lerp((nodes[i] - nodes[i - 1]).normalized(), k).normalized()
                return p, d
            acc += length

    def weights(s):
        for k in range(1, len(bones)):
            edge = bones[k][0]
            if s < edge - blend:
                return bones[k - 1][1], None, 0.0
            if s <= edge + blend:
                return bones[k - 1][1], bones[k][1], (s - (edge - blend)) / (2 * blend)
        return bones[-1][1], None, 0.0

    def zone_at(s):
        current = None
        for zs, zone in zones or []:
            if s >= zs - 1e-4:
                current = zone
        return current

    loops = []
    for s, w, d, off in rows:
        p, axis = locate(s)
        side = FRONT.cross(axis)
        side = side.normalized() if side.length > 1e-6 else Vector((1, 0, 0))
        if side.x < 0:
            side = -side
        fwd = axis.cross(side).normalized()
        if fwd.dot(FRONT) < 0:
            fwd = -fwd
        center = p + fwd * off
        loop = [bm.verts.new(center + side * a + fwd * b) for a, b in section(w, d, chamfer)]
        if bones:
            a_bone, b_bone, wb = weights(s)
            for v in loop:
                v[BONE_LAYER] = BONE_INDEX[a_bone]
                if b_bone:
                    v[BONE2_LAYER] = BONE_INDEX[b_bone]
                    v[W2_LAYER] = wb
        loops.append(loop)

    def put(face, s):
        tag([face], BODY)
        zone = zone_at(s)
        if zone is not None:
            face[ZONE_LAYER] = Z[zone] + 1

    n = len(loops[0])
    for i in range(len(loops) - 1):
        a, b = loops[i], loops[i + 1]
        mid = (rows[i][0] + rows[i + 1][0]) / 2
        for k in range(n):
            j = (k + 1) % n
            put(bm.faces.new((a[k], a[j], b[j], b[k])), mid)
    put(bm.faces.new(list(reversed(loops[0]))), rows[0][0])
    put(bm.faces.new(loops[-1]), rows[-1][0])


def build_torso(bm):
    """Bacia, abdômen e caixa torácica numa peça só (dobra suave na cintura e no peito)."""
    z0 = M["pelvis_bottom"]
    pw, pd = M["pelvis_w"], M["pelvis_d"]
    aw, ad = M["abdomen_w"], M["abdomen_d"]
    cw, cd, k, m = M["chest_w"], M["chest_d"], M["chest_taper"], M["muscle"]
    rows = []

    def add(z_from, z_to, y_from, y_to, sections):
        for t, w, d, off in sections:
            rows.append((z_from + (z_to - z_from) * t - z0, w, d, y_from + (y_to - y_from) * t + off))

    # Bacia: larga nas cristas do quadril, estreita na virilha, glúteos atrás.
    add(M["pelvis_bottom"], M["pelvis_top"], -0.012, 0.008, [
        (0.00, pw * 0.45, pd * 0.70, -0.004), (0.35, pw * 0.92, pd * 1.10, -0.008),
        (0.70, pw * 1.00, pd * 1.04, -0.004), (1.00, pw * 0.88, pd * 0.92, 0.0)])
    # Abdômen: cintura.
    add(M["abdomen_bottom"], M["abdomen_top"], 0.012, 0.004, [
        (0.5, aw * 0.96, ad * 1.00, 0.004)])
    # Caixa torácica inclinada (topo para trás); V do tronco; peitoral projeta a frente.
    pec = 0.012 * m
    add(M["chest_bottom"], M["chest_top"], 0.006, -0.022, [
        (0.00, cw * k, cd * 0.80, 0.0), (0.30, cw * (k + 1) / 2 * 1.02, cd * 0.95, 0.010),
        (0.58, cw * 1.00, cd * 1.00 + pec * 2, 0.014 + pec), (0.80, cw * 0.97, cd * 0.90 + pec, 0.004 + pec / 2),
        (1.00, cw * 0.52, cd * 0.55, -0.008)])
    waist, ribs = M["pelvis_top"] - z0, M["chest_bottom"] - z0
    chain(bm, [(0, 0, z0), (0, 0, M["chest_top"])], rows,
          zones=[(0.0, "PELVIS"), (waist, "ABDOMEN"), (ribs, "CHEST")],
          bones=[(0.0, "Hips"), (waist, "Spine"), (ribs, "Chest")], blend=0.04)
    build_traps(bm)
    if M["bust_r"] > 0:
        build_bust(bm, cw, cd)


def build_traps(bm):
    """Trapézio: rampa do pescoço até o ombro (tira o ar de 'cabide' do tronco)."""
    m, r = M["muscle"], M["neck_r"]
    for s in (1, -1):
        pts = []
        for y in (-0.05, 0.025):
            pts += [Vector((s * r * 0.8, y - 0.005, M["neck_bottom"] + 0.03 + 0.015 * m)),
                    Vector((s * M["shoulder_x"] * 0.85, y, M["shoulder_z"] + 0.02 + 0.012 * m)),
                    Vector((s * M["shoulder_x"] * 0.80, y, M["shoulder_z"] - 0.06)),
                    Vector((s * 0.03, y, M["neck_bottom"] - 0.06))]
        hull(bm, pts, BODY)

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
                            (-r * 0.15, r * 1.0, r * 0.97), (-r * 0.80, r * 0.78, r * 0.80),
                            (-r * 1.30, 0.0, r * 0.64)):   # embaixo mais cheia e mais baixa (1 pixel)
            for a in range(8):
                ang = a * math.pi / 4
                x = cx + math.cos(ang) * hw
                yy = y_surface - 0.025 + out * (0.55 + 0.45 * abs(math.sin(ang)))
                pts.append(Vector((x, yy, z + dz)))
        hull(bm, pts, BODY)


def build_arm(bm, s):
    """Braço inteiro (ombro -> cotovelo -> pulso) numa peça só; o cotovelo dobra suave."""
    shoulder, elbow, wrist, _t, down, fore = arm_joints(s)
    r, w, er, wf = M["shoulder_r"], M["upper_arm_w"], M["elbow_r"], M["forearm_w"]
    m = M["muscle"]
    start = shoulder - down * r            # topo do ombro (deltoide)
    end = wrist - fore * 0.01              # a mão cobre o pulso
    upper = (elbow - start).length
    lo = upper - er - 0.006
    total = upper + (end - elbow).length
    bic = 0.008 * m
    chain(bm, [start, elbow, end], [
        (0.0, 2 * r * 0.55, 2 * r * 0.60, 0.0),
        (r * 0.5, 2 * r * 1.0, 2 * r * 0.98, 0.0),
        (r * 1.4, w * (1 + 0.10 * m), w * 1.05, 0.0),          # deltoide
        (0.42 * lo, w * 0.90, w * 0.95, 0.0),
        (0.62 * lo, w * 0.92, w * 0.95 + bic * 2, bic),        # bíceps
        (lo, w * 0.74, w * 0.78, 0.0),
        (upper + 0.02, 2 * er, 2 * er, 0.0),                   # cotovelo
        (upper + 0.06, wf, wf, 0.0),                           # antebraço (mais largo perto do cotovelo)
        (total, wf * 0.62, wf * 0.55, 0.0),
    ], zones=[(0.0, "SLEEVE_SHORT"), (0.45 * lo, "SLEEVE_UPPER"), (upper, "FOREARM")],
        bones=[(0.0, f"UpperArm.{SIDE[s]}"), (upper, f"LowerArm.{SIDE[s]}")], blend=0.035)


def stacked_hull(bm, sections):
    """Casco convexo por seções retangulares: [(centro, eixo_largura, eixo_espessura, largura, espessura)]."""
    pts = []
    for center, wd, td, w, t in sections:
        for sw in (-1, 1):
            for st in (-1, 1):
                pts.append(center + wd * (sw * w / 2) + td * (st * t / 2))
    return hull(bm, pts, BODY)


def build_hand(bm, s):
    """
    Mão relaxada: palma, quatro dedos levemente curvados para a palma (de comprimentos diferentes,
    para lerem como dedos e não como um bloco) e o polegar bem marcado, à frente, saindo para
    dentro. Os dedos (e a ponta do polegar) são a zona FINGERS: luva sem dedos pinta só a mão.
    """
    _s, _e, wrist, _t, _d, fore = arm_joints(s)
    r = M["wrist_r"]
    side = Vector((1, 0, 0))
    inward = Vector((-s, 0, 0))            # para onde a palma olha (o corpo)
    fwd = fore.cross(side).normalized()
    if fwd.dot(FRONT) < 0:
        fwd = -fwd
    hw, ht, k = M["hand_w"], M["hand_t"], M["hand_len"] / 0.185

    def zone(faces, name):
        for f in faces:
            f[ZONE_LAYER] = Z[name] + 1

    knuckle = r + 0.07 * k
    stacked_hull(bm, [
        (wrist - fore * r * 0.9, fwd, side, 2 * r * 1.05, 2 * r * 0.8),        # pulso
        (wrist + fore * (r + 0.02 * k), fwd, side, hw * 0.92, ht * 1.5),       # base da palma
        (wrist + fore * knuckle, fwd, side, hw, ht * 1.4),                     # nós dos dedos
    ])
    # Dedos: do indicador (à frente, perto do polegar) ao mindinho (atrás).
    for u, length, curl in ((0.37, 0.058, 0.010), (0.12, 0.064, 0.013), (-0.13, 0.060, 0.016), (-0.37, 0.047, 0.018)):
        base = wrist + fore * (knuckle - 0.008 * k) + fwd * (u * hw)
        tip = base + fore * (length * k) + inward * curl
        zone(stacked_hull(bm, [(base, fwd, side, hw * 0.23, ht * 1.15),
                               (tip, fwd, side, hw * 0.2, ht * 0.95)]), "FINGERS")
    # Polegar: grosso o bastante para virar 1 pixel saindo da mão, à frente e para dentro.
    root = wrist + fore * (r + 0.012 * k) + fwd * (hw * 0.40) + inward * (ht * 0.25)
    mid = wrist + fore * (r + 0.042 * k) + fwd * (hw * 0.62) + inward * (ht * 0.55)
    tip = wrist + fore * (r + 0.072 * k) + fwd * (hw * 0.66) + inward * (ht * 0.85)
    stacked_hull(bm, [(root, side, fwd, 0.030 * k, 0.030 * k), (mid, side, fwd, 0.026 * k, 0.026 * k)])
    zone(stacked_hull(bm, [(mid, side, fwd, 0.026 * k, 0.026 * k), (tip, side, fwd, 0.021 * k, 0.021 * k)]), "FINGERS")


def build_leg(bm, s):
    """Perna inteira (quadril -> joelho -> tornozelo) numa peça só; o joelho dobra suave."""
    hip, knee, ankle, _t = leg_joints(s)
    r, w, kr, ws, m = M["hip_r"], M["thigh_w"], M["knee_r"], M["shin_w"], M["muscle"]
    start = hip - (knee - hip).normalized() * r * 0.9     # o topo entra na bacia
    end = ankle - (ankle - knee).normalized() * 0.012     # o pé cobre o tornozelo
    thigh = (knee - start).length
    lo = thigh - kr - 0.006
    shin0 = thigh - kr                                    # onde começava a canela antiga
    shin_len = (end - knee).length + kr
    total = thigh + (end - knee).length
    chain(bm, [start, knee, end], [
        (0.0, w * 0.72, w * 0.78, 0.0),
        (r, w * 0.97, w * 1.02, 0.0),
        (0.32 * lo, w, w * 1.04 + 0.016 * m, 0.008 * m),       # quadríceps
        (0.66 * lo, w * 0.82, w * 0.86 + 0.012 * m, 0.010 * m),
        (lo, w * 0.62, w * 0.66, 0.0),
        (thigh + 0.01, 2 * kr, 2 * kr, 0.0),                    # joelho
        (shin0 + 0.30 * shin_len, ws, ws * 1.05 + 0.016 * m, -0.012 - 0.008 * m),   # panturrilha
        (shin0 + 0.68 * shin_len, ws * 0.68, ws * 0.72, -0.006),
        (total, ws * 0.52, ws * 0.56, 0.0),
    ], zones=[(0.0, "THIGH_TOP"), (0.36 * lo, "THIGH_MID"), (0.74 * lo, "THIGH_LOW"),
              (shin0, "KNEE"), (shin0 + 0.24 * shin_len, "SHIN"), (shin0 + 0.80 * shin_len, "SOCK")],
        bones=[(0.0, f"UpperLeg.{SIDE[s]}"), (thigh, f"LowerLeg.{SIDE[s]}")], blend=0.045)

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


# --------------------------------------------------------------------------- penteados

# Penteados: cada um é uma malha à parte (objeto "<variação>_Hair_<Nome>", na zona HAIR_STYLE e
# presa só ao osso da cabeça); o jogo mostra a do visual escolhido. A forma é uma casca por cima
# do crânio: para cada ângulo em volta da cabeça (0 = direita, 90 = frente, 270 = nuca), a linha
# do cabelo (altura relativa da cabeça, 0 = queixo, 1 = topo) e a espessura em cada altura.
# Medidas: 1 pixel do sprite ~ 0,024 m de largura e ~0,031 m de altura.

HEAD_ROWS = [  # (t, largura, profundidade, deslocamento à frente) da cabeça, igual a build_head
    (0.00, 0.42, 0.38, 0.050), (0.12, 0.78, 0.74, 0.030), (0.35, 0.96, 0.94, 0.012),
    (0.60, 1.00, 1.00, 0.0), (0.85, 0.88, 0.90, -0.005), (1.00, 0.50, 0.55, -0.008)]


def head_section(t):
    """Largura, profundidade e centro (y) da cabeça na altura relativa t."""
    t = min(max(t, 0.0), 1.0)
    r = HEAD_ROWS[-1]
    for a, b in zip(HEAD_ROWS, HEAD_ROWS[1:]):
        if t <= b[0]:
            f = (t - a[0]) / (b[0] - a[0])
            r = [x + (y - x) * f for x, y in zip(a, b)]
            break
    jaw = M["jaw"] + (1.0 - M["jaw"]) * min(r[0] / 0.35, 1.0)
    return M["head_w"] * r[1] * jaw, M["head_d"] * r[2], 0.01 + r[3] * HEAD_SCALE


def head_radius(w, d, ang):
    """Distância do centro até a borda da seção (octógono chanfrado de build_head) no ângulo ang."""
    poly = section(w, d, 0.6)   # (lado, frente)
    dx, dy = math.cos(ang), math.sin(ang)
    best = max(w, d)
    for (ax, ay), (bx, by) in zip(poly, poly[1:] + poly[:1]):
        ex, ey = bx - ax, by - ay
        den = dx * ey - dy * ex
        if abs(den) < 1e-9:
            continue
        r = (ax * ey - ay * ex) / den
        s = (ax * dy - ay * dx) / den
        if r > 0 and -1e-6 <= s <= 1 + 1e-6:
            best = min(best, r)
    return best


def keyed(keys, deg):
    """Valor por ângulo a partir de (frente, têmpora, lado, atrás da orelha, nuca), simétrico."""
    f, t, s, r, b = keys
    table = [(0, s), (45, t), (90, f), (135, t), (180, s), (225, r), (270, b), (315, r), (360, s)]
    deg %= 360
    for (a0, v0), (a1, v1) in zip(table, table[1:]):
        if deg <= a1:
            return v0 + (v1 - v0) * (deg - a0) / (a1 - a0)
    return s


def hair_shell(bm, line, thick, steps=24, rings=(0.0, 0.12, 0.25, 0.5, 0.72, 0.88, 1.0), edge=0.08, hang=None):
    """
    Casca fechada por cima do crânio: line(graus) = altura relativa da linha do cabelo;
    thick(graus, u) = espessura (m) com u de 0 (na linha) a 1 (no topo). Por dentro, a casca
    encosta no crânio; na ponta, uma borda fecha as duas.

    hang = (levels, front, drop): cabelo solto. Nos lados e atrás (do ângulo front, à frente do
    lado, até a nuca) a mesma casca continua descendo da linha do cabelo pelas levels
    [(z, rx, ry)] de cima para baixo (a volta do cabelo em cada altura); drop = quanto as pontas
    de trás descem a mais (corte em U). É uma superfície só, sem emenda com a parte de cima; na
    frente, a borda vira a lateral da mecha que emoldura o rosto.
    """
    b, h = M["head_bottom"], M["head_top"] - M["head_bottom"]

    def point(deg, u, extra, start=None):
        l0 = line(deg) if start is None else start
        t = l0 + (1.0 - l0) * u
        w, d, y = head_section(t)
        ang = math.radians(deg)
        radial = Vector((math.cos(ang), math.sin(ang), 0))
        r = head_radius(w, d, ang)
        out = (radial * (1.0 - u) + UP * u * 1.4).normalized()
        return Vector((0, y, b + t * h)) + radial * r + out * extra

    # Na linha do cabelo a casca afina (edge = fração da espessura que sobra lá): o cabelo nasce
    # rente à pele em vez de terminar numa aba; franjas retas usam edge alto (ponta cortada reta).
    def feather(a, u):
        return thick(a, u) * (edge + (1.0 - edge) * min(1.0, u / 0.25))

    levels, front, drop = hang if hang else ([], 0.0, 0.0)

    def hangs(deg):
        a = (deg + 180.0) % 360.0 - 180.0          # -180..180
        a = 180.0 - a if a > 90.0 else (-180.0 - a if a < -90.0 else a)   # lado direito: -90 nuca, 90 testa
        return bool(levels) and a <= front

    angles = [i * 360.0 / steps for i in range(steps)]
    outer_cols, inner_cols = [], []
    for a in angles:
        ang = math.radians(a)
        radial = Vector((math.cos(ang), math.sin(ang), 0))
        # O cabelo solto cai da parte mais larga da cabeça (altura 0,6), não da nuca.
        start = max(line(a), 0.6) if hangs(a) else None
        top_out = [point(a, u, feather(a, u), start) for u in rings]
        top_in = [point(a, u, -0.004, start) for u in rings]
        if hangs(a):
            hem = []
            for k, (z, rx, ry) in enumerate(reversed(levels)):   # da ponta para cima
                zz = z - (drop * max(0.0, -math.sin(ang)) if k == 0 else 0.0)
                hem.append(Vector((math.cos(ang) * rx, -0.005 + math.sin(ang) * ry, zz)))
            hem_in = [p - radial * 0.022 for p in hem]
        else:
            hem = [top_out[0].copy() for _ in levels]
            hem_in = [top_in[0].copy() for _ in levels]
        outer_cols.append([bm.verts.new(p) for p in hem + top_out])
        inner_cols.append([bm.verts.new(p) for p in hem_in + top_in])
    rows = len(outer_cols[0])
    top = Vector((0, head_section(1.0)[2], b + h))
    crown_out = bm.verts.new(top + UP * sum(thick(a, 1.0) for a in angles) / steps * 1.1)
    crown_in = bm.verts.new(top - UP * 0.004)
    faces = []
    for k in range(steps):
        j = (k + 1) % steps
        o, oj, n, nj = outer_cols[k], outer_cols[j], inner_cols[k], inner_cols[j]
        for i in range(rows - 1):
            faces.append(bm.faces.new((o[i], oj[i], oj[i + 1], o[i + 1])))
            faces.append(bm.faces.new((n[i], n[i + 1], nj[i + 1], nj[i])))
        faces.append(bm.faces.new((o[-1], oj[-1], crown_out)))
        faces.append(bm.faces.new((nj[-1], n[-1], crown_in)))
        faces.append(bm.faces.new((n[0], nj[0], oj[0], o[0])))
    tag(faces, BODY)
    # Colunas sem cabelo solto repetem o ponto da linha do cabelo: tira as faces sem área.
    bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges[:])
    return [f for f in bm.faces if f.is_valid]


def head_point(x, y, t):
    """Ponto a partir do centro da cabeça na altura relativa t (x, y em metros)."""
    _w, _d, cy = head_section(t)
    return Vector((x, cy + y, M["head_bottom"] + t * (M["head_top"] - M["head_bottom"])))


def tail(bm, points, radii, sides=8):
    """Rabo de cavalo / trança: tubo facetado e contínuo pelos pontos, com o raio de cada um."""
    points = [Vector(p) for p in points]
    rings = []
    for i, (p, r) in enumerate(zip(points, radii)):
        a = points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]
        axis = a.normalized()
        u = axis.cross(Vector((1, 0, 0)))
        if u.length < 1e-6:
            u = axis.cross(Vector((0, 1, 0)))
        u.normalize()
        v = axis.cross(u).normalized()
        rings.append([bm.verts.new(p + (u * math.cos(k * 2 * math.pi / sides) + v * math.sin(k * 2 * math.pi / sides)) * r)
                      for k in range(sides)])
    faces = []
    for ra, rb in zip(rings, rings[1:]):
        for k in range(sides):
            j = (k + 1) % sides
            faces.append(bm.faces.new((ra[k], ra[j], rb[j], rb[k])))
    faces.append(bm.faces.new(list(reversed(rings[0]))))
    faces.append(bm.faces.new(rings[-1]))
    tag(faces, BODY)
    return faces


def fr(deg):
    return max(0.0, math.sin(math.radians(deg)))


def bk(deg):
    return max(0.0, -math.sin(math.radians(deg)))


def hair_styles():
    """Nome -> função que constrói o penteado num bmesh (cada um a partir de uma foto de referência)."""
    b = M["head_bottom"]
    hw, hd = M["head_w"] * 0.5, M["head_d"] * 0.5

    def fade(bm):          # degradê navalhado com o topo curto e o contorno marcado
        hair_shell(bm, lambda a: keyed((0.74, 0.70, 0.80, 0.80, 0.74), a),
                   lambda a, u: 0.010 + 0.014 * u)

    def crop(bm):          # franja curta texturizada para a frente, laterais curtas
        hair_shell(bm, lambda a: keyed((0.64, 0.64, 0.70, 0.68, 0.60), a),
                   lambda a, u: 0.016 + 0.018 * u + 0.012 * fr(a) * (1 - u), edge=0.6)

    def quiff(bm):         # topete: volume para cima e para trás na frente, laterais curtas
        hair_shell(bm, lambda a: keyed((0.74, 0.70, 0.72, 0.72, 0.64), a),
                   lambda a, u: 0.012 + 0.014 * u + 0.055 * fr(a) ** 2 * u ** 0.6)

    def curtain(bm):       # repartido ao meio, cobrindo a testa dos lados e o alto das orelhas
        def line(a):
            return 0.76 if 80 <= a % 360 <= 100 else keyed((0.62, 0.54, 0.38, 0.30, 0.22), a)
        hair_shell(bm, line, lambda a, u: 0.024 + 0.014 * u, steps=24, edge=0.6)

    def fringe(bm):        # franja reta até a sobrancelha, cobrindo as orelhas
        hair_shell(bm, lambda a: keyed((0.62, 0.56, 0.40, 0.30, 0.25), a),
                   lambda a, u: 0.026 + 0.014 * u, edge=0.8)

    def curly(bm):         # cachos curtos no alto, laterais raspadas
        hair_shell(bm, lambda a: keyed((0.74, 0.72, 0.80, 0.80, 0.76), a),
                   lambda a, u: 0.012 + 0.05 * u ** 1.3)

    def afro(bm):          # black power redondo
        hair_shell(bm, lambda a: keyed((0.74, 0.60, 0.44, 0.32, 0.26), a),
                   lambda a, u: 0.058 + 0.03 * u, edge=0.7)

    def medium(bm):        # médio, penteado para trás, caindo até a nuca
        hair_shell(bm, lambda a: keyed((0.80, 0.62, 0.30, 0.14, 0.10), a),
                   lambda a, u: 0.022 + 0.016 * u + 0.012 * bk(a), edge=1.0,
                   hang=([(b + 0.03, hw + 0.028, hd + 0.03), (b - 0.02, hw + 0.012, hd + 0.02)], -15, 0.015))

    def long(bm):          # longo, solto, passando dos ombros
        hair_shell(bm, lambda a: keyed((0.78, 0.55, 0.30, 0.14, 0.10), a),
                   lambda a, u: 0.020 + 0.012 * u + 0.008 * bk(a), edge=1.0,
                   hang=([(b + 0.03, hw + 0.03, hd + 0.03), (b - 0.09, hw + 0.045, hd + 0.01),
                              (M["shoulder_z"] - 0.09, hw + 0.03, hd - 0.01)], 32, 0.04))

    def side_part(bm):     # social repartido de lado, com volume no lado direito
        hair_shell(bm, lambda a: keyed((0.76, 0.70, 0.70, 0.70, 0.64), a),
                   lambda a, u: 0.012 + 0.016 * u + 0.03 * max(0.0, math.cos(math.radians(a - 70))) ** 3 * u ** 0.7)

    # ---- femininos
    def puff(bm):          # crespo volumoso, armado até a altura do queixo
        hair_shell(bm, lambda a: keyed((0.72, 0.58, 0.40, 0.28, 0.20), a),
                   lambda a, u: 0.065 + 0.03 * u, edge=1.0,
                   hang=([(b + 0.08, hw + 0.085, hd + 0.06), (b - 0.015, hw + 0.06, hd + 0.035)], 16, 0.0))

    def bob(bm):           # chanel liso repartido ao meio, na altura do queixo
        def line(a):
            return 0.78 if 84 <= a % 360 <= 96 else keyed((0.66, 0.52, 0.36, 0.26, 0.20), a)
        hair_shell(bm, line, lambda a, u: 0.016 + 0.012 * u, steps=24, edge=1.0,
                   hang=([(b + 0.06, hw + 0.022, hd + 0.022), (b + 0.002, hw + 0.016, hd + 0.016)], 34, 0.0))

    def low_pony(bm):      # franja cortininha e o resto preso num rabo baixo
        def line(a):
            return 0.72 if 84 <= a % 360 <= 96 else keyed((0.60, 0.50, 0.46, 0.32, 0.24), a)
        hair_shell(bm, line, lambda a, u: 0.016 + 0.01 * u, steps=24, edge=0.7)
        tail(bm, [head_point(0, -hd + 0.03, 0.34), head_point(0, -hd - 0.012, 0.31), head_point(0, -hd - 0.028, 0.2),
                  head_point(0, -hd - 0.034, 0.05), (0, -hd - 0.034, b - 0.07),
                  (0, -M["chest_d"] * 0.5 - 0.03, M["shoulder_z"] - 0.12)],
             [0.03, 0.036, 0.034, 0.03, 0.024, 0.014])

    def high_pony(bm):     # tudo puxado para trás num rabo de cavalo alto, ondulado
        hair_shell(bm, lambda a: keyed((0.76, 0.66, 0.58, 0.42, 0.30), a),
                   lambda a, u: 0.010 + 0.010 * u)
        tail(bm, [head_point(0, -hd + 0.05, 0.86), head_point(0, -hd + 0.0, 0.90), head_point(0, -hd - 0.045, 0.87),
                  head_point(0, -hd - 0.075, 0.74), head_point(0, -hd - 0.085, 0.54), head_point(0, -hd - 0.07, 0.32),
                  head_point(0, -hd - 0.05, 0.10), (0, -hd - 0.035, b - 0.06)],
             [0.034, 0.04, 0.042, 0.04, 0.036, 0.03, 0.022, 0.01])

    def braids(bm):        # tranças rente à cabeça, compridas até o meio das costas
        hair_shell(bm, lambda a: keyed((0.74, 0.62, 0.48, 0.34, 0.24), a),
                   lambda a, u: 0.014 + 0.006 * u, edge=1.0,
                   hang=([(b + 0.0, hw + 0.025, hd + 0.02), (b - 0.12, hw + 0.035, hd + 0.0),
                              (M["shoulder_z"] - 0.17, hw + 0.02, hd - 0.015)], -5, 0.04))
        for s in (1, -1):   # duas tranças de cada lado caindo na frente dos ombros
            for k, (ang, end) in enumerate(((22, 0.14), (2, 0.18))):
                a = math.radians(ang)
                top = head_point(s * math.cos(a) * (hw + 0.004), math.sin(a) * (hd * 0.7), 0.5)
                mid = Vector((s * (hw + 0.012 + 0.01 * k), top.y + 0.01, b - 0.02))
                bot = Vector((s * (hw + 0.02 + 0.012 * k), top.y + 0.035, M["shoulder_z"] - end))
                tail(bm, [top, mid, bot], [0.014, 0.013, 0.010], sides=6)

    def bob_bangs(bm):     # chanel com franja reta até a sobrancelha
        hair_shell(bm, lambda a: keyed((0.60, 0.52, 0.36, 0.26, 0.20), a),
                   lambda a, u: 0.022 + 0.012 * u, edge=1.0,
                   hang=([(b + 0.06, hw + 0.03, hd + 0.03), (b - 0.005, hw + 0.024, hd + 0.022)], 34, 0.0))

    def waves(bm):         # ondas longas e volumosas, repartidas de lado
        hair_shell(bm, lambda a: keyed((0.74, 0.56, 0.34, 0.20, 0.15), a),
                   lambda a, u: 0.026 + 0.016 * u + 0.012 * max(0.0, math.cos(math.radians(a - 60))) ** 2 * u, edge=1.0,
                   hang=([(b + 0.04, hw + 0.045, hd + 0.035), (b - 0.09, hw + 0.07, hd + 0.02),
                              (M["shoulder_z"] - 0.14, hw + 0.045, hd - 0.01)], 38, 0.04))

    def shag(bm):          # shaggy repicado com franja, até o pescoço
        hair_shell(bm, lambda a: keyed((0.58, 0.52, 0.38, 0.26, 0.20), a),
                   lambda a, u: 0.03 + 0.022 * u, edge=1.0,
                   hang=([(b + 0.07, hw + 0.05, hd + 0.045), (b - 0.05, hw + 0.03, hd + 0.025)], 30, 0.015))

    def pixie(bm):         # pixie comprido, franja de lado cobrindo a testa
        hair_shell(bm, lambda a: keyed((0.64, 0.58, 0.50, 0.36, 0.24), a),
                   lambda a, u: 0.022 + 0.02 * u + 0.016 * max(0.0, math.cos(math.radians(a - 60))) ** 2, edge=0.6)

    def ringlets(bm):      # cacheado longo, dos ombros para baixo
        hair_shell(bm, lambda a: keyed((0.74, 0.56, 0.36, 0.24, 0.18), a),
                   lambda a, u: 0.035 + 0.02 * u, edge=1.0,
                   hang=([(b + 0.04, hw + 0.055, hd + 0.045), (b - 0.08, hw + 0.08, hd + 0.03),
                              (M["shoulder_z"] - 0.12, hw + 0.055, hd + 0.0)], 36, 0.03))

    return {"Fade": fade, "Crop": crop, "Quiff": quiff, "Curtain": curtain, "Fringe": fringe,
            "Curly": curly, "Afro": afro, "Medium": medium, "Long": long, "SidePart": side_part,
            "Puff": puff, "Bob": bob, "LowPony": low_pony, "HighPony": high_pony, "Braids": braids,
            "BobBangs": bob_bangs, "Waves": waves, "Shag": shag, "Pixie": pixie, "Ringlets": ringlets}


def build_hair(name, build, arm):
    """Um penteado como objeto à parte, todo no osso da cabeça e na zona HAIR_STYLE."""
    bm = bmesh.new()
    build(bm)
    uv_xz = bm.loops.layers.uv.new("rest_xz")
    uv_yz = bm.loops.layers.uv.new("rest_yz")
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            loop[uv_xz].uv = (co.x, co.z)
            loop[uv_yz].uv = (co.y, co.z)
    obj = to_object(name, bm)
    group = obj.vertex_groups.new(name="Head")
    group.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    colors = obj.data.color_attributes.new("zone", "FLOAT_COLOR", "CORNER")
    for c in colors.data:
        c.color = (Z["HAIR_STYLE"] / ZONE_SCALE, 0.0, 0.0, 1.0)
    obj.data.color_attributes.active_color = colors
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    return obj

# --------------------------------------------------------------------------- roupas com volume
# Roupas mais grossas que o corpo (jaqueta, moletom, casaco de pele, calça de moletom) e as que unem
# as pernas (saia, vestidos): malhas à parte ("<variação>_Garment_<Nome>"), presas aos mesmos ossos.
# As de tronco e de perna são as faces do corpo infladas pela normal; saia e vestidos são um cone da
# cintura até a barra. Guardam a zona e a posição de repouso do corpo embaixo: o jogo pinta a roupa
# igual (mesma cor e detalhes), só com mais volume. A ordem tem que bater com Garments.Shells.

TOP_ZONES = ("CHEST", "ABDOMEN", "SLEEVE_SHORT", "SLEEVE_UPPER", "FOREARM", "PELVIS")
LEG_ZONES = ("PELVIS", "THIGH_TOP", "THIGH_MID", "THIGH_LOW", "KNEE", "SHIN")
SHELLS = {   # nome: (zonas, espessura em m, altura mínima da face)
    "Jacket": (TOP_ZONES, 0.02, 0.97),
    "Hoodie": (TOP_ZONES, 0.026, 0.95),
    "Fur": (TOP_ZONES, 0.036, 0.93),
    "Sweatpants": (LEG_ZONES, 0.022, 0.36),   # abaixo disso o punho aperta (e a bota fica por cima)
}


def finish_garment(name, bm, body, arm):
    obj = to_object(name, bm)
    for g in body.vertex_groups:   # mesma ordem dos índices do corpo
        obj.vertex_groups.new(name=g.name)
    colors = next(a for a in obj.data.color_attributes if a.data_type == "FLOAT_COLOR")
    obj.data.color_attributes.active_color = colors
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    return obj


def set_rest_uv(bm, faces):
    uv_xz, uv_yz = bm.loops.layers.uv["rest_xz"], bm.loops.layers.uv["rest_yz"]
    for f in faces:
        for loop in f.loops:
            co = loop.vert.co
            loop[uv_xz].uv = (co.x, co.z)
            loop[uv_yz].uv = (co.y, co.z)


def set_zone(bm, faces, zone):
    zl = bm.loops.layers.float_color.values()[0]   # o atributo de cor das zonas (no corpo, "zone.001")
    for f in faces:
        for loop in f.loops:
            loop[zl] = (zone / ZONE_SCALE, 0.0, 0.0, 1.0)


def inflated_shell(name, body, arm, zones, thick, zmin):
    """Faces do corpo nessas zonas, empurradas para fora (a posição de repouso continua a do corpo)."""
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.normal_update()
    zl = bm.faces.layers.int["zone"]   # zona + 1
    keep = {Z[z] + 1 for z in zones}
    dead = [f for f in bm.faces if f[zl] not in keep or f.calc_center_median().z < zmin]
    for v in bm.verts:
        v.co += v.normal * thick
    bmesh.ops.delete(bm, geom=dead, context="FACES")
    if name.endswith("Hoodie"):
        # Capuz caído nas costas, logo abaixo da nuca.
        deform = bm.verts.layers.deform.verify()
        chest = body.vertex_groups["Chest"].index
        made = bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=6, radius=1.0)
        for v in made["verts"]:
            v.co = Vector((v.co.x * 0.095, v.co.y * 0.05 - 0.105, v.co.z * 0.065 + M["neck_bottom"] - 0.03))
            v[deform].clear()
            v[deform][chest] = 1.0
        faces = {f for v in made["verts"] for f in v.link_faces}
        set_zone(bm, faces, Z["CHEST"])
        set_rest_uv(bm, faces)
    return finish_garment(name, bm, body, arm)


def skirt_cone(name, body, arm, hem_zone, flare):
    """Saia/vestido: cone da cintura até o fim da zona hem_zone, por fora das duas pernas juntas."""
    data = body.data
    zone_attr = data.attributes["zone"]   # zona + 1, por face
    leg = {Z[z] for z in ("PELVIS", "THIGH_TOP", "THIGH_MID", "THIGH_LOW", "KNEE", "SHIN")}
    verts, centers = set(), []
    hem = 9.0
    for p in data.polygons:
        zone = zone_attr.data[p.index].value - 1
        if zone in leg:
            verts.update(p.vertices)
            centers.append((p.center.z, zone))
            if zone == Z[hem_zone]:
                hem = min(hem, min(data.vertices[i].co.z for i in p.vertices))
    pts = [data.vertices[i].co.copy() for i in verts]
    pelvis = [c for c in pts if c.z > M["pelvis_bottom"]]
    cy = sum(c.y for c in pelvis) / len(pelvis)
    top = M["pelvis_top"] - 0.01
    hem -= 0.01
    sectors, rings = 24, max(5, round((top - hem) / 0.05))
    dirs = [(math.cos(i * math.tau / sectors), math.sin(i * math.tau / sectors)) for i in range(sectors)]
    radii = []
    prev = None
    for k in range(rings + 1):
        z = top + (hem - top) * k / rings
        near = [c for c in pts if abs(c.z - z) < 0.035]
        r = []
        for i, (dx, dy) in enumerate(dirs):
            reach = max((c.x * dx + (c.y - cy) * dy for c in near), default=prev[i] if prev else 0.1)
            reach += 0.022 + flare * (top - z)
            r.append(max(reach, prev[i]) if prev else reach)
        radii.append(r)
        prev = r

    bm = bmesh.new()
    deform = bm.verts.layers.deform.verify()
    groups = {g.name: g.index for g in body.vertex_groups}
    bm.loops.layers.uv.new("rest_xz")
    bm.loops.layers.uv.new("rest_yz")
    grid, face_zones = [], []
    for k, r in enumerate(radii):
        t = k / rings
        z = top + (hem - top) * t
        row = []
        for i, (dx, dy) in enumerate(dirs):
            v = bm.verts.new((dx * r[i], cy + dy * r[i], z))
            # A barra acompanha metade do movimento das pernas (cada lado puxa mais a perna dele).
            legs = 0.55 * t
            v[deform][groups["Hips"]] = 1.0 - legs
            if legs > 0:
                v[deform][groups["UpperLeg.R"]] = legs * (0.5 + 0.5 * dx)
                v[deform][groups["UpperLeg.L"]] = legs * (0.5 - 0.5 * dx)
            row.append(v)
        grid.append(row)
    for k in range(rings):
        z = top + (hem - top) * (k + 0.5) / rings
        zone = Z["SKIRT"]
        faces = []
        for i in range(sectors):
            j = (i + 1) % sectors
            faces.append(bm.faces.new((grid[k][i], grid[k][j], grid[k + 1][j], grid[k + 1][i])))
            face_zones.append(zone)
        set_rest_uv(bm, faces)
    # Normais para fora (o recalc do to_object acerta pela malha fechada; o cone é aberto).
    for f in bm.faces:
        c = f.calc_center_median()
        f.normal_update()
        if f.normal.dot(Vector((c.x, c.y - cy, 0))) < 0:
            f.normal_flip()
    obj = to_object(name, bm)
    for f in obj.data.polygons:   # o recalc pode desvirar: confere de novo
        c = f.center
        if f.normal.dot(Vector((c.x, c.y - cy, 0))) < 0:
            f.flip()
    for g in body.vertex_groups:
        obj.vertex_groups.new(name=g.name)
    # Zonas como no cabelo (atributo criado no objeto: o criado no bmesh não sai no .glb).
    colors = obj.data.color_attributes.new("zone", "FLOAT_COLOR", "CORNER")
    for poly, zone in zip(obj.data.polygons, face_zones):
        for li in poly.loop_indices:
            colors.data[li].color = (zone / ZONE_SCALE, 0.0, 0.0, 1.0)
    obj.data.color_attributes.active_color = colors
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    return obj


def leg_web(name, body, arm, hem_zone):
    """Vestido justo: as pernas são pintadas como calça e este plano une o vão entre elas (preso a
    cada perna pelo seu lado: na passada ele estica na diagonal entre as duas)."""
    data = body.data
    zone_attr = data.attributes["zone"]
    hem = min(data.vertices[i].co.z for p in data.polygons
              if zone_attr.data[p.index].value - 1 == Z[hem_zone] for i in p.vertices)
    top = M["pelvis_bottom"] + 0.05
    rings = max(4, round((top - hem) / 0.05))
    groups = {g.name: g.index for g in body.vertex_groups}

    def center(s, z):
        hip, knee, ankle, _t = leg_joints(s)
        a, b = (hip, knee) if z >= knee.z else (knee, ankle)
        t = (a.z - z) / (a.z - b.z)
        return a.lerp(b, max(0.0, min(1.0, t))), knee.z

    bm = bmesh.new()
    deform = bm.verts.layers.deform.verify()
    bm.loops.layers.uv.new("rest_xz")
    bm.loops.layers.uv.new("rest_yz")
    grid = {}
    for k in range(rings + 1):
        z = top + (hem - top) * k / rings
        depth = 0.042 + (0.026 - 0.042) * min(1.0, (top - z) / 0.4)
        for s in (1, -1):
            c, knee_z = center(s, z)
            # Abaixo do joelho, a canela; perto dele, metade de cada osso.
            lower = max(0.0, min(1.0, (knee_z + 0.04 - z) / 0.08))
            for side, dy in (("f", depth), ("b", -depth)):
                v = bm.verts.new((c.x, c.y + dy, z))
                v[deform][groups[f"UpperLeg.{SIDE[s]}"]] = 1.0 - lower
                if lower > 0:
                    v[deform][groups[f"LowerLeg.{SIDE[s]}"]] = lower
                grid[k, s, side] = v
    for k in range(rings):
        for side in ("f", "b"):
            bm.faces.new((grid[k, 1, side], grid[k, -1, side], grid[k + 1, -1, side], grid[k + 1, 1, side]))
    set_rest_uv(bm, bm.faces)
    obj = to_object(name, bm)
    # Frente para +Y, trás para -Y (o recalc do to_object não sabe disso num plano solto).
    mid = sum(v.co.y for v in obj.data.vertices) / len(obj.data.vertices)
    for f in obj.data.polygons:
        if (f.center.y - mid) * f.normal.y < 0:
            f.flip()
    for g in body.vertex_groups:
        obj.vertex_groups.new(name=g.name)
    colors = obj.data.color_attributes.new("zone", "FLOAT_COLOR", "CORNER")
    for c in colors.data:
        c.color = (Z["SKIRT"] / ZONE_SCALE, 0.0, 0.0, 1.0)
    obj.data.color_attributes.active_color = colors
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    return obj


def build_garments(name, body, arm):
    for shell, (zones, thick, zmin) in SHELLS.items():
        inflated_shell(f"{name}_Garment_{shell}", body, arm, zones, thick, zmin)
    skirt_cone(f"{name}_Garment_SkirtShort", body, arm, "THIGH_MID", 0.03)
    skirt_cone(f"{name}_Garment_SkirtLong", body, arm, "SHIN", 0.035)
    leg_web(f"{name}_Garment_TightShort", body, arm, "THIGH_MID")
    leg_web(f"{name}_Garment_TightLong", body, arm, "KNEE")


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
    global ZONE_LAYER, BONE_LAYER, BONE2_LAYER, W2_LAYER
    bm = bmesh.new()
    BONE_LAYER = bm.verts.layers.int.new("bone")
    BONE2_LAYER = bm.verts.layers.int.new("bone2")
    W2_LAYER = bm.verts.layers.float.new("w2")
    ZONE_LAYER = bm.faces.layers.int.new("zone")
    names = list(bone_table().keys())
    BONE_INDEX.clear()
    BONE_INDEX.update({name: i + 1 for i, name in enumerate(names)})

    def part(bone, zone, fn, *args):
        """Constrói uma parte; o que ela não marcou fica com este osso (rígido) e esta zona."""
        fn(bm, *args)
        for v in bm.verts:
            if v[BONE_LAYER] == 0:
                v[BONE_LAYER] = BONE_INDEX[bone]
        for f in bm.faces:
            if f[ZONE_LAYER] == 0:
                f[ZONE_LAYER] = Z[zone] + 1

    part("Head", "HEAD", build_head)
    part("Neck", "NECK", build_neck)
    part("Chest", "CHEST", build_torso)
    for s in (1, -1):
        part(f"UpperArm.{SIDE[s]}", "SLEEVE_UPPER", build_arm, s)
        part(f"Hand.{SIDE[s]}", "HAND", build_hand, s)
        part(f"UpperLeg.{SIDE[s]}", "THIGH_MID", build_leg, s)
        part(f"Foot.{SIDE[s]}", "FOOT", build_foot, s)
    face_zones = [f[ZONE_LAYER] - 1 for f in bm.faces]

    # Posição de repouso de cada vértice em duas UVs (x, z) e (y, z): no jogo, o shader projeta
    # tatuagens por elas, e a tatuagem fica presa à pele mesmo com o corpo animado.
    uv_xz = bm.loops.layers.uv.new("rest_xz")
    uv_yz = bm.loops.layers.uv.new("rest_yz")
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            loop[uv_xz].uv = (co.x, co.z)
            loop[uv_yz].uv = (co.y, co.z)

    # Pesos: osso principal (1 - w2) e, nas dobras, o segundo osso (w2).
    deform = bm.verts.layers.deform.verify()
    for v in bm.verts:
        w2 = v[W2_LAYER] if v[BONE2_LAYER] else 0.0
        v[deform][v[BONE_LAYER] - 1] = 1.0 - w2
        if w2 > 0:
            v[deform][v[BONE2_LAYER] - 1] = w2

    obj = to_object("Body", bm)
    for name in names:  # mesma ordem dos índices usados acima
        obj.vertex_groups.new(name=name)
    # Zona de cada face -> atributo de cor por canto (exportado como COLOR_0 no glTF).
    colors = obj.data.color_attributes.new("zone", "FLOAT_COLOR", "CORNER")
    for poly, zone in zip(obj.data.polygons, face_zones):
        for li in poly.loop_indices:
            colors.data[li].color = (zone / ZONE_SCALE, 0.0, 0.0, 1.0)
    obj.data.color_attributes.active_color = colors
    preview_zone_material(obj, face_zones)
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
    lineup = arg("--hair-lineup") is not None
    clear_scene()
    spacing = 0.9
    for i, name in enumerate(names):
        M.clear()
        M.update(BASE)
        M.update(VARIANTS[name])
        M["head_w"] *= HEAD_SCALE
        M["head_d"] *= HEAD_SCALE
        M["head_top"] = M["head_bottom"] + (M["head_top"] - M["head_bottom"]) * HEAD_SCALE

        arm = build_armature()
        body = build_body()
        arm.name, arm.data.name, body.name = f"{name}_Skeleton", f"{name}_Skeleton", f"{name}_Body"
        body.parent = arm
        body.modifiers.new("Armature", "ARMATURE").object = arm
        arm.location.x = (i - (len(names) - 1) / 2) * spacing
        styles = hair_styles()
        if lineup:
            # Revisão: um manequim por penteado, lado a lado (só a prévia/.blend, não vai para o jogo).
            for k, (style, build) in enumerate(styles.items()):
                if k:
                    arm = build_armature()
                    body = build_body()
                    body.parent = arm
                    body.modifiers.new("Armature", "ARMATURE").object = arm
                build_hair(f"{name}_Hair_{style}", build, arm)
                arm.location.x = (k - (len(styles) - 1) / 2) * 0.45
        else:
            for style, build in styles.items():
                build_hair(f"{name}_Hair_{style}", build, arm)
            build_garments(name, body, arm)
    if lineup:
        finish("hair", ortho_scale=4.8, center_z=1.62)
    else:
        finish("character", ortho_scale=3.0, center_z=0.92)


main()
