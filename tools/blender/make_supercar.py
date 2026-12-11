"""
Gera um superesportivo híbrido de motor central, low poly, para o Cidade Sandbox.
Inspirado nas formas de um superesportivo moderno (nariz baixo, cabine em gota com teto preto,
grande tomada de ar lateral, traseira alta com painel em colmeia). Sem marcas nem logotipos.

Rodar (o Blender não precisa estar aberto):
    blender --background --factory-startup --python tools/blender/make_supercar.py -- \
        --glb assets/vehicles/supercar.glb --blend art/vehicles/supercar.blend --preview <pasta>
"""

import os
import sys

import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from carkit import (add_to_object, boolean_cut, box, clear_scene, cylinder, decal,  # noqa: E402
                    finish, hull, loft, material, surface_tree, to_object, wheel)

# --------------------------------------------------------------------------- medidas (m)

WHEEL_RADIUS = 0.34
WHEEL_WIDTH = 0.26
WHEEL_X = 0.83
FRONT_AXLE = 1.22
REAR_AXLE = -1.42
ARCH_RADIUS = 0.41

PAINT = material("Paint", "#d42a1c", roughness=0.35)
ROOF = material("Roof", "#16171b", roughness=0.3)
GLASS = material("Glass", "#1c232c", roughness=0.1)
UNDER = material("Underbody", "#141416")
DARK = material("DarkTrim", "#202024", roughness=0.6)
HEADLIGHT = material("Headlight", "#f4f6ff", emission=1.5)
TAILLIGHT = material("Taillight", "#ff3b2a", emission=1.5)
EXHAUST = material("Exhaust", "#5c5d63", metallic=0.6, roughness=0.4)
PLATE = material("Plate", "#e8e4d6")
TIRE = material("Tire", "#151517", roughness=0.9)
RIM = material("Rim", "#2a2b30", metallic=0.6, roughness=0.35)

# Seções transversais, da frente para trás: (y, meia-seção de baixo-centro até cima-centro).
# Pontos: fundo-centro, fundo-lado, flanco, ombro, linha de cintura/para-lama, borda do teto, cima-centro.
STATIONS = [
    (2.30, [(0, 0.20), (0.58, 0.20), (0.70, 0.30), (0.72, 0.44), (0.64, 0.50), (0.36, 0.51), (0, 0.50)]),
    (2.12, [(0, 0.15), (0.80, 0.15), (0.88, 0.30), (0.90, 0.52), (0.84, 0.66), (0.46, 0.60), (0, 0.58)]),
    (1.70, [(0, 0.14), (0.88, 0.14), (0.95, 0.34), (0.96, 0.60), (0.91, 0.82), (0.52, 0.70), (0, 0.68)]),
    (1.20, [(0, 0.14), (0.90, 0.14), (0.97, 0.38), (0.97, 0.68), (0.92, 0.88), (0.56, 0.76), (0, 0.75)]),
    (0.92, [(0, 0.14), (0.88, 0.14), (0.95, 0.38), (0.95, 0.68), (0.88, 0.87), (0.64, 0.86), (0, 0.84)]),
    (0.22, [(0, 0.14), (0.84, 0.14), (0.88, 0.38), (0.90, 0.66), (0.84, 0.86), (0.58, 1.13), (0, 1.16)]),
    (-0.25, [(0, 0.14), (0.84, 0.14), (0.88, 0.38), (0.90, 0.66), (0.84, 0.86), (0.55, 1.17), (0, 1.19)]),
    (-0.70, [(0, 0.14), (0.90, 0.14), (0.96, 0.38), (0.97, 0.68), (0.90, 0.88), (0.50, 1.12), (0, 1.14)]),
    (-1.15, [(0, 0.14), (0.93, 0.14), (0.98, 0.38), (0.99, 0.70), (0.94, 0.92), (0.42, 1.00), (0, 1.00)]),
    (-1.70, [(0, 0.16), (0.92, 0.16), (0.97, 0.38), (0.97, 0.72), (0.92, 0.95), (0.45, 0.93), (0, 0.92)]),
    (-2.10, [(0, 0.22), (0.86, 0.22), (0.90, 0.40), (0.90, 0.72), (0.86, 0.93), (0.45, 0.91), (0, 0.90)]),
    (-2.27, [(0, 0.32), (0.80, 0.32), (0.84, 0.42), (0.84, 0.70), (0.80, 0.88), (0.42, 0.87), (0, 0.86)]),
]

# Materiais da parte de cima (segmento 4 = lateral da cabine, 5 = topo), por faixa entre seções.
UPPER = {
    4: (GLASS, GLASS),   # vidro lateral dianteiro + para-brisa
    5: (GLASS, ROOF),    # vidro lateral + teto
    6: (GLASS, ROOF),
    7: (ROOF, GLASS),    # coluna traseira preta + vidro traseiro
}


def segment_material(i, k):
    if i == -1:
        return PAINT          # frente
    if i >= len(STATIONS) - 1:
        return DARK           # painel traseiro escuro
    if k == 0:
        return UNDER
    if k >= 4 and i in UPPER:
        return UPPER[i][k - 4]
    return PAINT


def wheel_cutters():
    cutters = []
    for y in (FRONT_AXLE, REAR_AXLE):
        for s in (1, -1):
            bm = bmesh.new()
            cylinder(bm, (s * 0.92, y, WHEEL_RADIUS), ARCH_RADIUS, 0.64, UNDER, axis="X", segments=16)
            cutters.append(to_object("Cutter", bm))

    # Recortes de verdade (afundados) na lateral: a grande tomada de ar e a saída atrás da roda.
    side_cuts = [
        ((-0.55, 0.80), (-0.98, 0.83), (-1.08, 0.66), (-0.92, 0.47), (-0.64, 0.55)),
        ((0.78, 0.72), (0.60, 0.72), (0.60, 0.63), (0.76, 0.65)),
    ]
    for outline in side_cuts:
        for s in (1, -1):
            bm = bmesh.new()
            hull(bm, [(s * x, y, z) for y, z in outline for x in (0.80, 1.30)], DARK)
            cutters.append(to_object("Cutter", bm))
    return cutters


def build_details(bm):
    tree = surface_tree(bm)
    down, back, front = (0, 0, -1), (0, -1, 0), (0, 1, 0)

    for s in (1, -1):
        # Faróis: rasgo escuro em cima do canto do nariz, com a lente fina dentro.
        decal(bm, tree, [(s * x, y, 2) for x, y in
                         ((0.40, 2.30), (0.66, 2.27), (0.86, 2.06), (0.80, 2.00), (0.52, 2.18))],
              down, DARK)
        decal(bm, tree, [(s * x, y, 2) for x, y in
                         ((0.56, 2.24), (0.72, 2.19), (0.80, 2.08), (0.64, 2.15))],
              down, HEADLIGHT, lift=0.024)
        # Filete de LED logo abaixo, na frente.
        decal(bm, tree, [(s * x, 3, z) for x, z in
                         ((0.36, 0.425), (0.68, 0.40), (0.68, 0.415), (0.36, 0.44))],
              back, HEADLIGHT)
        # Entradas de ar verticais em triângulo sob os faróis.
        decal(bm, tree, [(s * x, 3, z) for x, z in ((0.46, 0.39), (0.68, 0.39), (0.56, 0.21))],
              back, DARK)
        # Fendas no capô traseiro.
        decal(bm, tree, [(s * x, y, 2) for x, y in ((0.10, -1.28), (0.30, -1.28), (0.30, -1.36), (0.10, -1.36))],
              down, DARK)
        decal(bm, tree, [(s * x, y, 2) for x, y in ((0.10, -1.44), (0.30, -1.44), (0.30, -1.52), (0.10, -1.52))],
              down, DARK)

        # Retrovisor preto num braço fino.
        box(bm, (s * 0.92, 0.80, 0.90), (0.12, 0.04, 0.03), ROOF)
        box(bm, (s * 0.99, 0.76, 0.95), (0.12, 0.10, 0.08), ROOF)

        # Traseira: lanternas finas no alto, escapamentos altos e centrais, aletas do difusor.
        decal(bm, tree, [(s * x, -3, z) for x, z in ((0.20, 0.79), (0.78, 0.80), (0.78, 0.84), (0.20, 0.82))],
              front, TAILLIGHT)
        cylinder(bm, (s * 0.14, -2.285, 0.66), 0.065, 0.06, EXHAUST, axis="Y")
        for x in (0.22, 0.42):
            box(bm, (s * x, -2.17, 0.24), (0.025, 0.30, 0.16), UNDER)

    # Faixa escura sob o nariz (entrada central) e placa traseira lisa.
    decal(bm, tree, [(x, 3, z) for x, z in ((-0.40, 0.33), (0.40, 0.33), (0.44, 0.22), (-0.44, 0.22))],
          back, DARK)
    box(bm, (0, -2.285, 0.47), (0.40, 0.02, 0.10), PLATE)


def main():
    clear_scene()
    bm = bmesh.new()
    loft(bm, STATIONS, segment_material)
    body = to_object("Body", bm)
    boolean_cut(body, wheel_cutters())
    add_to_object(body, build_details)

    for name, x, y in (("Wheel_FL", -WHEEL_X, FRONT_AXLE), ("Wheel_FR", WHEEL_X, FRONT_AXLE),
                       ("Wheel_RL", -WHEEL_X, REAR_AXLE), ("Wheel_RR", WHEEL_X, REAR_AXLE)):
        wheel(name, body, x, y, WHEEL_RADIUS, WHEEL_WIDTH, TIRE, RIM, UNDER, rim_radius_ratio=0.74)

    finish("supercar")


main()
