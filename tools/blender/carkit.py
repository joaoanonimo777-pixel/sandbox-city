"""
Funções comuns dos scripts de carro (Blender, rodando em --background).

Convenções:
- Metros. Origem no chão, no centro do carro.
- Frente do carro = +Y no Blender (vira -Z no Godot, o "para frente" padrão).
- Carroceria = objeto "Body"; rodas = Wheel_FL/FR/RL/RR, filhas da carroceria,
  com a origem no centro da roda (para girar/esterçar no jogo).
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def arg(name, default=None):
    if name in ARGS:
        return ARGS[ARGS.index(name) + 1]
    return default


# --------------------------------------------------------------------------- cena e materiais

MATERIALS = []


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj)


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hex_color(h):
    h = h.lstrip("#")
    return tuple(srgb_to_linear(int(h[i:i + 2], 16) / 255) for i in (0, 2, 4))


def material(name, hex_rgb, metallic=0.0, roughness=0.75, emission=0.0):
    """Cria um material e devolve o índice dele (todas as malhas recebem a mesma lista)."""
    mat = bpy.data.materials.new(name)
    rgb = hex_color(hex_rgb)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission > 0:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission
    mat.diffuse_color = (*rgb, 1.0)  # cor usada na prévia (Workbench)
    MATERIALS.append(mat)
    return len(MATERIALS) - 1


# --------------------------------------------------------------------------- bmesh


def tag(faces, mat):
    for f in faces:
        f.material_index = mat
        f.smooth = False


def faces_of(verts):
    return {f for v in verts for f in v.link_faces}


def box(bm, center, size, mat, rot_x_deg=0.0, rot_z_deg=0.0):
    m = (Matrix.Translation(Vector(center))
         @ Matrix.Rotation(math.radians(rot_z_deg), 4, "Z")
         @ Matrix.Rotation(math.radians(rot_x_deg), 4, "X")
         @ Matrix.Diagonal((*size, 1.0)))
    verts = bmesh.ops.create_cube(bm, size=1.0, matrix=m)["verts"]
    tag(faces_of(verts), mat)


def cylinder(bm, center, radius, depth, mat, axis="Z", segments=8):
    rot = {"Z": Matrix.Identity(4),
           "X": Matrix.Rotation(math.radians(90), 4, "Y"),
           "Y": Matrix.Rotation(math.radians(90), 4, "X")}[axis]
    m = Matrix.Translation(Vector(center)) @ rot
    verts = bmesh.ops.create_cone(bm, cap_ends=True, segments=segments,
                                  radius1=radius, radius2=radius, depth=depth, matrix=m)["verts"]
    tag(faces_of(verts), mat)


def hull(bm, points, mat):
    verts = [bm.verts.new(p) for p in points]
    result = bmesh.ops.convex_hull(bm, input=verts)
    faces = [g for g in result["geom"] if isinstance(g, bmesh.types.BMFace)]
    loose = [v for v in verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    tag(faces, mat)
    return faces


def mirrored(points):
    """Para cada (x, y, z) devolve também o espelho em -x."""
    out = []
    for x, y, z in points:
        out += [(x, y, z), (-x, y, z)]
    return out


def both_sides(fn):
    """Chama fn(s) para s = +1 e -1 (lado direito e esquerdo)."""
    for s in (1, -1):
        fn(s)


def to_object(name, bm, parent=None, location=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for mat in MATERIALS:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    if parent is not None:
        obj.parent = parent
    return obj


def add_to_object(obj, build):
    """Acrescenta geometria (build(bm)) a um objeto já existente."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()


def boolean_cut(obj, cutters):
    """Recorta os cortadores do objeto. As faces novas ficam com o material do cortador."""
    for cutter in cutters:
        mod = obj.modifiers.new("Cut", "BOOLEAN")
        mod.operation = "DIFFERENCE"
        mod.solver = "EXACT"
        mod.object = cutter
        mod.material_mode = "INDEX"
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
        bpy.data.objects.remove(cutter)


def loft(bm, stations, segment_material):
    """
    Carroceria por seções transversais (costelas), da frente para trás.
    stations: [(y, [(x, z) * 7])], meia-seção de baixo-centro (x=0) até cima-centro (x=0).
    segment_material(i, k): material da faixa entre a seção i e i+1, no segmento k (0 = fundo, 5 = topo).
    As tampas da frente e de trás usam segment_material(-1, 0) e segment_material(len, 0).
    """
    rings = []
    for y, half in stations:
        right = [(x, y, z) for x, z in half]
        left = [(-x, y, z) for x, z in reversed(half[1:-1])]
        rings.append([bm.verts.new(p) for p in right + left])

    n = len(rings[0])
    half_segments = len(stations[0][1]) - 1
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for e in range(n):
            k = e if e < half_segments else n - 1 - e
            face = bm.faces.new((a[e], a[(e + 1) % n], b[(e + 1) % n], b[e]))
            tag([face], segment_material(i, k))
    tag([bm.faces.new(rings[0])], segment_material(-1, 0))
    tag([bm.faces.new(list(reversed(rings[-1])))], segment_material(len(rings), 0))


def surface_tree(bm):
    from mathutils.bvhtree import BVHTree
    bm.normal_update()
    return BVHTree.FromBMesh(bm)


def decal(bm, tree, starts, direction, mat, lift=0.012, depth=0.05):
    """
    Peça fina "colada" na superfície: cada ponto de partida é projetado na carroceria na direção dada.
    O contorno deve ser convexo. Pontos que não acertam a carroceria são ignorados.
    """
    d = Vector(direction).normalized()
    pts = []
    for p in starts:
        loc, _normal, _index, _dist = tree.ray_cast(Vector(p), d)
        if loc is None:
            continue
        pts += [loc - d * lift, loc + d * depth]
    if len(pts) >= 6:
        hull(bm, pts, mat)


def wheel(name, parent, x, y, radius, width, tire, rim, hub, rim_radius_ratio=0.68):
    bm = bmesh.new()
    cylinder(bm, (0, 0, 0), radius, width, tire, axis="X", segments=12)
    cylinder(bm, (0, 0, 0), radius * rim_radius_ratio, width + 0.01, rim, axis="X", segments=12)
    cylinder(bm, (0, 0, 0), radius * 0.2, width + 0.02, hub, axis="X", segments=6)
    return to_object(name, bm, parent=parent, location=(x, y, radius))


# --------------------------------------------------------------------------- prévia e exportação


def render_previews(folder, prefix, ortho_scale=5.6, center_z=0.6):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.render.resolution_x = 900
    scene.render.resolution_y = 600
    world = bpy.data.worlds.new("Preview")
    scene.world = world
    world.color = (0.55, 0.55, 0.58)

    target = bpy.data.objects.new("PreviewTarget", None)
    target.location = (0, 0, center_z)
    scene.collection.objects.link(target)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    track = cam.constraints.new("TRACK_TO")
    track.target = target
    track.track_axis = "TRACK_NEGATIVE_Z"
    track.up_axis = "UP_Y"
    scene.camera = cam

    views = {
        "iso_frente": (45, 40),   # mesma inclinação da câmera do jogo
        "iso_tras": (225, 40),
        "lateral": (90, 0),
        "frente": (0, 5),
        "tras": (180, 5),
    }
    for name, (yaw, pitch) in views.items():
        yaw_r, pitch_r = math.radians(yaw), math.radians(pitch)
        d = 20
        cam.location = (d * math.cos(pitch_r) * math.sin(yaw_r),
                        d * math.cos(pitch_r) * math.cos(yaw_r),
                        center_z + d * math.sin(pitch_r))
        scene.render.filepath = os.path.join(folder, f"{prefix}_{name}.png")
        bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(target)


def finish(tag_name, ortho_scale=5.6, center_z=0.6):
    """Prévia (--preview pasta), .blend (--blend arquivo) e .glb (--glb arquivo), conforme os argumentos."""
    preview = arg("--preview")
    if preview:
        os.makedirs(preview, exist_ok=True)
        render_previews(preview, tag_name, ortho_scale, center_z)

    blend = arg("--blend")
    if blend:
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(blend))

    glb = arg("--glb")
    if glb:
        os.makedirs(os.path.dirname(glb), exist_ok=True)
        # Exporta o atributo de cor ativo (as zonas do personagem) mesmo sem o material usá-lo.
        bpy.ops.export_scene.gltf(filepath=os.path.abspath(glb), export_format="GLB", export_yup=True,
                                  export_vertex_color="ACTIVE")

    tris = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" for p in o.data.polygons)
    print(f"[{tag_name}] pronto: {len(bpy.data.objects)} objetos, ~{tris} triângulos")
