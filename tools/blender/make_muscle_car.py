"""
Gera um muscle car low poly (estilo anos 70, original) para o Cidade Sandbox.

Rodar (o Blender não precisa estar aberto):
    blender --background --factory-startup --python tools/blender/make_muscle_car.py -- \
        --glb assets/vehicles/muscle_car.glb --blend art/vehicles/muscle_car.blend --preview <pasta>
"""

import math
import os
import sys

import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from carkit import (box, clear_scene, cylinder, finish, hull, material, mirrored,  # noqa: E402
                    tag, to_object, wheel)

# --------------------------------------------------------------------------- medidas (m)

WIDTH_HALF = 0.92
WHEEL_RADIUS = 0.34
WHEEL_WIDTH = 0.24
WHEEL_X = 0.80
WHEEL_Y = 1.40          # distância do centro até o eixo (frente e trás)
ARCH_RADIUS = 0.43
BOTTOM_Z = 0.28

PAINT = material("Paint", "#2a9d8f", roughness=0.45)
PAINT_DARK = material("PaintDark", "#1d6f66", roughness=0.5)
STRIPE = material("Stripe", "#f4f1de", roughness=0.5)
GLASS = material("Glass", "#1f2a36", roughness=0.15)  # no jogo, o shader de vidro (CarGlass) pinta por cima
CHROME = material("Chrome", "#d9dde2", metallic=0.8, roughness=0.3)
UNDER = material("Underbody", "#1a1a1d")
GRILLE = material("Grille", "#26262b")
HEADLIGHT = material("Headlight", "#fff6d5", emission=1.5)
TAILLIGHT = material("Taillight", "#d62828", emission=1.0)
TIRE = material("Tire", "#1c1c1f", roughness=0.9)
RIM = material("Rim", "#c9ccd1", metallic=0.7, roughness=0.35)
PLATE = material("Plate", "#e9e4d4")


def arch_points(center_y):
    """Arco da roda, da frente para trás, começando e terminando na linha de baixo."""
    start = math.degrees(math.asin((BOTTOM_Z - WHEEL_RADIUS) / ARCH_RADIUS))  # ângulo negativo
    pts = []
    steps = 8
    for i in range(steps + 1):
        a = math.radians(start + (180 - 2 * start) * i / steps)
        pts.append((center_y + ARCH_RADIUS * math.cos(a), WHEEL_RADIUS + ARCH_RADIUS * math.sin(a)))
    return pts


def build_body(bm):
    # Perfil lateral (y = frente/trás, z = altura), contornando a carroceria.
    top = [
        (-2.28, 0.34), (-2.32, 0.55), (-2.28, 0.80),  # traseira
        (-1.15, 0.86),   # fim do porta-malas / começo do vidro traseiro
        (0.40, 0.88),    # base do para-brisa
        (2.10, 0.82),    # ponta do capô
        (2.30, 0.74), (2.34, 0.50), (2.25, 0.30),  # nariz
    ]
    profile = top + arch_points(WHEEL_Y) + arch_points(-WHEEL_Y)
    under_edges = set(range(len(top) - 1, len(profile)))

    left = [bm.verts.new((-WIDTH_HALF, y, z)) for y, z in profile]
    right = [bm.verts.new((WIDTH_HALF, y, z)) for y, z in profile]
    tag([bm.faces.new(left), bm.faces.new(list(reversed(right)))], PAINT)

    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        face = bm.faces.new((left[i], left[j], right[j], right[i]))
        tag([face], UNDER if i in under_edges else PAINT)

    # Leve "tumblehome": a carroceria afina na parte de cima e no nariz.
    for v in left + right:
        if v.co.z > 0.6:
            v.co.x *= 0.95
        if v.co.y > 2.2:
            v.co.x *= 0.97

    # Caixas de roda: o arco atravessa a carroceria de lado a lado; um bloco escuro entre as rodas
    # fecha o túnel (senão dá para ver através do carro).
    for y in (WHEEL_Y, -WHEEL_Y):
        box(bm, (0, y, (BOTTOM_Z + WHEEL_RADIUS + ARCH_RADIUS) / 2),
            (2 * (WHEEL_X - WHEEL_WIDTH / 2 - 0.02), 2 * ARCH_RADIUS, WHEEL_RADIUS + ARCH_RADIUS - BOTTOM_Z),
            UNDER)


def build_cabin(bm):
    hull(bm, mirrored([
        (0.80, -1.10, 0.85), (0.80, 0.38, 0.87),
        (0.70, -0.80, 1.30), (0.70, -0.05, 1.30),
    ]), GLASS)
    hull(bm, mirrored([
        (0.72, -0.84, 1.29), (0.72, -0.02, 1.29),
        (0.68, -0.80, 1.34), (0.68, -0.06, 1.34),
    ]), PAINT)
    for s in (1, -1):
        hull(bm, [  # coluna A
            (s * 0.815, 0.38, 0.87), (s * 0.815, 0.26, 0.87), (s * 0.77, 0.38, 0.87),
            (s * 0.715, -0.04, 1.30), (s * 0.715, -0.14, 1.30), (s * 0.67, -0.04, 1.30),
        ], PAINT)
        hull(bm, [  # coluna C larga
            (s * 0.815, -1.10, 0.85), (s * 0.815, -0.80, 0.85), (s * 0.77, -1.10, 0.85),
            (s * 0.715, -0.80, 1.30), (s * 0.715, -0.60, 1.30), (s * 0.67, -0.80, 1.30),
        ], PAINT)
        hull(bm, [  # coluna B fina
            (s * 0.812, -0.42, 0.87), (s * 0.812, -0.36, 0.87),
            (s * 0.712, -0.42, 1.30), (s * 0.712, -0.36, 1.30),
            (s * 0.78, -0.42, 0.87), (s * 0.68, -0.42, 1.30),
        ], PAINT)


def build_details(bm):
    hood_slope = math.degrees(math.atan2(0.82 - 0.88, 2.10 - 0.40))
    deck_slope = math.degrees(math.atan2(0.86 - 0.80, -1.15 + 2.28))
    for x in (0.30, -0.30):  # faixas duplas
        box(bm, (x, 1.25, 0.857), (0.16, 1.70, 0.012), STRIPE, rot_x_deg=hood_slope)
        box(bm, (x, -0.43, 1.346), (0.16, 0.78, 0.012), STRIPE)
        box(bm, (x, -1.71, 0.837), (0.16, 1.10, 0.012), STRIPE, rot_x_deg=deck_slope)

    hull(bm, mirrored([  # tomada de ar no capô
        (0.20, 0.95, 0.85), (0.20, 1.55, 0.83),
        (0.16, 1.05, 0.95), (0.16, 1.48, 0.93),
    ]), PAINT_DARK)
    box(bm, (0, 1.565, 0.885), (0.30, 0.02, 0.06), GRILLE)

    box(bm, (0, 2.33, 0.61), (1.24, 0.06, 0.17), GRILLE)  # grade
    for x in (0.48, 0.70, -0.48, -0.70):
        cylinder(bm, (x, 2.345, 0.61), 0.075, 0.05, HEADLIGHT, axis="Y")
    box(bm, (0, 2.37, 0.39), (1.86, 0.12, 0.13), CHROME)

    for x in (0.55, -0.55):
        box(bm, (x, -2.305, 0.66), (0.50, 0.04, 0.11), TAILLIGHT)
    box(bm, (0, -2.315, 0.50), (0.34, 0.02, 0.14), PLATE)
    box(bm, (0, -2.36, 0.39), (1.86, 0.10, 0.12), CHROME)
    cylinder(bm, (0.55, -2.33, 0.27), 0.04, 0.16, CHROME, axis="Y")

    for s in (1, -1):
        box(bm, (s * 0.90, 0.30, 0.95), (0.10, 0.07, 0.07), PAINT)  # retrovisor
        box(bm, (s * 0.84, 0.30, 0.92), (0.06, 0.03, 0.03), PAINT_DARK)
        box(bm, (s * 0.925, 0.0, 0.50), (0.012, 1.80, 0.035), CHROME)  # friso


def main():
    clear_scene()
    bm = bmesh.new()
    build_body(bm)
    build_cabin(bm)
    build_details(bm)
    body = to_object("Body", bm)

    for name, x, y in (("Wheel_FL", -WHEEL_X, WHEEL_Y), ("Wheel_FR", WHEEL_X, WHEEL_Y),
                       ("Wheel_RL", -WHEEL_X, -WHEEL_Y), ("Wheel_RR", WHEEL_X, -WHEEL_Y)):
        wheel(name, body, x, y, WHEEL_RADIUS, WHEEL_WIDTH, TIRE, RIM, GRILLE)

    finish("muscle_car")


main()
