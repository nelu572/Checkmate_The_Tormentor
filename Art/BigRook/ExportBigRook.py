"""Blender -b --factory-startup -P Art/BigRook/ExportBigRook.py 로 다시 내보낸다."""
import gzip
import io
import math
import struct
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

SOURCE = Path(__file__).resolve().parent
OUTPUT = SOURCE.parents[1] / "Assets/Resources/Models/BigRook.bytes"
if "--" in sys.argv:
    OUTPUT = Path(sys.argv[sys.argv.index("--") + 1])
# 블렌더의 정면 -Y, 위쪽 +Z를 유니티의 정면 +Z, 위쪽 +Y로 옮긴다.
AXIS = Matrix(((-1, 0, 0), (0, 0, 1), (0, -1, 0)))
ACTIONS = {
    "Idle": "Idle", "Waddle": "Waddle", "SplitCannon": "SplitCannon",
    "SideRoll": "SideRoll", "CannonShot": "CannonShot", "RearUp": "P2 | 01 Rear up",
    "SpiderIdle": "SpiderIdle", "Stride": "P2 | 04 Stride loop", "Pierce": "P2 | 03 Double pierce",
}
TAKES = {2: "Rollers", 3: "Billiards", 5: "Hinge", 8: "Toss", 9: "Brake"}
FIRST_PHASE = {0: "Rampage", 6: "Scatter", 8: "Fracture"}
parts = {}
indices = [[] for _ in range(10)]
vertices = {}
clips = []


def pivot(name):
    return parts.setdefault(name, len(parts))


def geometry(mesh, bindings, split_cap=False, use_ids=False):
    # 면의 경계와 나뭇결이 바뀌는 곳은 정점을 따로 두어 원본 노멀과 UV를 보존한다.
    mesh.calc_loop_triangles()
    uv = mesh.uv_layers.active
    corners = []
    for i, loop in enumerate(mesh.loops):
        bone, transform = bindings[loop.vertex_index]
        position = AXIS @ (transform @ mesh.vertices[loop.vertex_index].co)
        normal = AXIS @ (transform.to_3x3() @ mesh.corner_normals[i].vector)
        texture = uv.data[i].uv if uv else (0, 0)
        vertex = struct.pack("<8fB", *position, *normal, *texture, bone)
        corners.append(vertices.setdefault(vertex, len(vertices)))
    for tri in mesh.loop_triangles:
        if split_cap:
            # 분리 전 성가퀴의 중앙 절단면이 머리 위에 얇게 남지 않도록 뺀다.
            points = [mesh.vertices[v].co for v in tri.vertices]
            if all(abs(p.x) < .0001 for p in points) and max(p.z for p in points) > 1:
                continue
        slot = tri.material_index
        material = mesh.materials[slot]
        if use_ids:
            slot = material["id"]
        elif material.name == "Shot":
            slot = 9
        elif material.name == "Shadow":
            slot = 6
        indices[slot].extend(corners[i] for i in reversed(tri.loops))


def pack(matrix):
    axis = AXIS.to_4x4()
    pos, q, scale = (axis @ matrix @ axis.transposed()).decompose()
    return struct.pack("<10f", *pos, q.x, q.y, q.z, q.w, *scale)


def sample(scene, name, tracks, anchor, length):
    assert scene.render.fps == 60
    scene.frame_set(1)
    offset = anchor().translation.copy()
    offset.z = 0
    poses = {pivot(label): [] for label in tracks}
    for frame in range(1, length + 1):
        scene.frame_set(frame)
        for channel, get_matrix in zip(poses.values(), tracks.values()):
            matrix = get_matrix().copy()
            matrix.translation -= offset
            channel.append(pack(matrix))
    if name in TAKES.values():
        assert abs(struct.unpack_from("<3f", poses[parts["Hub"]][0])[1] - 10.24) < .001
    clips.append((name, length, poses))
    print(name, length, len(tracks), flush=True)


def export_rig():
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / "BigRook_Rig_v20.blend"), load_ui=False)
    scene = bpy.context.scene
    rig, model = scene.objects["Attack rig"], scene.objects["Attacker"]
    tracks = {bone.name: (lambda b=bone: rig.matrix_world @ b.matrix) for bone in rig.pose.bones}
    # 각 정점은 본 하나에 속한다. 정지 자세의 역행렬을 정점에 미리 적용한다.
    to_rig = rig.matrix_world.inverted() @ model.matrix_world
    bind = [(pivot(g.name), rig.data.bones[g.name].matrix_local.inverted() @ to_rig)
            for g in model.vertex_groups]
    assert all(len(v.groups) == 1 and v.groups[0].weight == 1 for v in model.data.vertices)
    geometry(model.data, [bind[v.groups[0].group] for v in model.data.vertices])
    for name, action in ACTIONS.items():
        clip = bpy.data.actions[action]
        rig.animation_data.action = clip
        rig.animation_data.action_slot = clip.slots[0]
        sample(scene, name, tracks, tracks["Root"], int(clip.frame_range.y))


def export_parts():
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / "BigRook_Rig_v21.blend"), load_ui=False)
    included = {}
    for scene in sorted(bpy.data.scenes, key=lambda s: s.name):
        take = scene.get("take")
        if take not in TAKES:
            continue
        bpy.context.window.scene = scene
        tracks = {}
        for obj in scene.objects:
            if obj.type != "MESH" or obj.get("stage"):
                continue
            name = obj.name.removeprefix(f"{take:02d} ")
            if not obj.data.name.startswith("Maple |") and not name.startswith(("Shot", "Piston")):
                continue
            tracks[name] = lambda part=obj: part.matrix_world
            if name not in included:
                included[name] = obj.data
                # v21의 발목 아래 목재에는 원본 휴식 자세의 기울기가 남아 있다.
                # 분리된 각 마디의 길이 방향을 관절이 이동하는 로컬 +Z 축에 맞춘다.
                local = Matrix.Identity(4)
                if name.startswith(("Tarsus", "Fold Tarsus")):
                    local = Matrix.Rotation(math.radians(-34), 4, "X")
                geometry(obj.data, [(pivot(name), local)] * len(obj.data.vertices), split_cap=name == "Cap")
            assert obj.data == included[name]
        sample(scene, TAKES[take], tracks, tracks["Hub"], scene.frame_end)


def cut_waist(mesh, label, kind):
    # 포를 좌우로 펼칠 때는 파단면과 붙어 있는 섬유까지 해당 외피를 따라가야 한다.
    for side in ("L", "R"):
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.bisect_plane(bm, geom=[*bm.verts, *bm.edges, *bm.faces],
                               plane_co=(0, 0, 0), plane_no=(1, 0, 0), dist=.000001,
                               clear_outer=side == "L", clear_inner=side == "R")
        if not bm.faces:
            bm.free()
            continue
        if kind in ("Whole stem", "Lower fracture", "Upper fracture"):
            edges = [e for e in bm.edges if e.is_boundary]
            caps = bmesh.ops.holes_fill(bm, edges=edges, sides=0)["faces"]
            uv = bm.loops.layers.uv.active
            for face in caps:
                face.material_index = 1
                for loop in face.loops:
                    loop[uv].uv = (.5 + loop.vert.co.y * .124, loop.vert.co.z * .094)
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            assert all(e.is_manifold for e in bm.edges)
        elif kind != "Torn fiber":
            # 두께 없는 실금과 가지는 그린 방향에 따라 면이 뒤집힌다. 목재 바깥을 앞면으로 맞춘다.
            bm.normal_update()
            for face in bm.faces:
                if face.normal.xy.dot(face.calc_center_median().xy) < 0:
                    face.normal_flip()
            bm.normal_update()
        half = mesh.copy()
        bm.to_mesh(half)
        bm.free()
        half.update()
        name = label + "." + side
        geometry(half, [(pivot(name), Matrix.Translation((0, 0, -3.05)))] * len(half.vertices), use_ids=True)
        bpy.data.meshes.remove(half)
        yield name


def waist_meshes(scene):
    # 같은 시점에 드러나 같은 쪽에 붙어 있는 실금과 파편은 한 본으로 묶는다.
    selected = ("Whole stem", "Lower fracture", "Upper fracture", "Resting crack",
                "Resting branch", "First split", "Grain split", "Torn fiber")
    pieces = [o for o in scene.objects if o.name[5:].split(".")[0] in selected]
    starts = {}
    for f in (0, 82, 225, 263, 338, 392, 394):
        scene.frame_set(f + 1)
        for o in pieces:
            if o.matrix_world.translation.z > -40:
                starts.setdefault(o, f)
    torso = scene.objects["08 | Foot"].matrix_world
    groups = {}
    for o in pieces:
        kind = o.name[5:].split(".")[0]
        first = starts[o]
        top = kind != "First split" and first >= 82 and (o.matrix_world.translation - torso.translation).length > .01
        if kind == "Whole stem":
            stage = "Whole"
        elif first == 0:
            stage = "Rest"
        elif kind == "First split":
            stage = "First"
        elif first == 82:
            stage = "Grain"
        elif first == 225:
            stage = "Break"
        else:
            stage = f"Late{first}"
        label = "Waist." + stage + (".High" if top else ".Low")
        for name in cut_waist(o.data, label, kind):
            groups[name] = (stage, top, first)
    return groups


def export_first_phase():
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / "BigRook_Rig_v28.blend"), load_ui=False)
    scenes = {s["take"]: s for s in bpy.data.scenes if "take" in s}
    scene = scenes[8]
    bpy.context.window.scene = scene
    waist = waist_meshes(scene)
    move = Matrix.Translation
    rim = []
    for label, key, h in (("FootShell", "Foot", 0), ("HeadShell", "Crown", 6.31)):
        mesh = scene.objects["08 | " + key].data
        rim.extend(v.co.copy() for v in mesh.vertices)
        geometry(mesh, [(pivot(label), move((0, 0, -h)))] * len(mesh.vertices), use_ids=True)

    # 원본은 +X로 폭주한다. 룩의 정면은 유지하면서 이동 방향을 -Y로 바꾼다.
    forward = Matrix.Rotation(-math.pi / 2, 4, "Z")
    for take, name in FIRST_PHASE.items():
        scene = scenes[take]
        bpy.context.window.scene = scene
        start = 225 if take == 8 else 0
        length = scene.frame_end - start
        assert scene.render.fps == 60
        foot = scene.objects[f"{take:02d} | Foot"]
        head = scene.objects[f"{take:02d} | Crown"]
        torso = scene.objects["06 | Stem"] if take == 6 else foot
        scene.frame_set(start + 1)
        anchor = foot.matrix_world.translation.copy()
        tracks = {pivot(k): [] for k in ("Root", "Base", "Crown", "Visor", "FootShell", "HeadShell")}
        groups = waist if take == 8 else {k: v for k, v in waist.items() if v[0] in ("Whole", "Rest")}
        tracks.update({pivot(k): [] for k in groups})
        for f in range(start, scene.frame_end):
            scene.frame_set(f + 1)
            # 연속 도약 여섯 번은 게임에서 착지점을 정한다. 회전과 기상은 마지막 착지점 기준이다.
            if take == 8 and f <= 387:
                anchor = foot.matrix_world.translation.copy()
            anchor.z = 0
            origin = move(-anchor)
            base, stem, cap = (origin @ o.matrix_world for o in (foot, torso, head))
            if take == 0:
                # 여섯 성가퀴는 90도 회전 대칭이 아니다. 접지와 튀어 오르는 높이를 원본과 맞춘다.
                turned = forward @ base @ forward.transposed()
                turned.translation.z += min((base @ p).z for p in rim) - min((turned @ p).z for p in rim)
                base = stem = cap = turned
                root = base @ Vector((0, 0, 5.1585))
            else:
                root = base.translation.copy() if take == 8 else Vector((0, 0, 0))
            root.z = 0
            low = stem @ move((0, 0, 3.05))
            high = cap @ move((0, 0, 3.05))
            visor = cap @ move((0, 0, 6.31))
            for key, matrix in (("Root", move(root)), ("Base", base), ("Crown", low),
                                ("Visor", visor), ("FootShell", base), ("HeadShell", visor)):
                tracks[parts[key]].append(pack(matrix))
            for key, (stage, top, first) in groups.items():
                data = pack(high if top else low)
                if take == 8:
                    show = f >= 744 if stage in ("Whole", "Rest") else first <= f < 744 and stage != "First"
                    if not show:
                        data = data[:28] + bytes(12)
                tracks[parts[key]].append(data)
        clips.append((name, length, tracks))
        print(name, length, len(tracks), flush=True)


def write():
    stream = io.BytesIO()

    def number(n):
        stream.write(struct.pack("<i", n))

    def text(value):
        encoded = value.encode("ascii")
        assert len(encoded) < 128
        stream.write(bytes((len(encoded),)) + encoded)

    number(len(parts))
    for label in parts:
        text(label)
    number(len(vertices))
    stream.writelines(vertices)
    for triangles in indices:
        number(len(triangles))
        stream.write(struct.pack(f"<{len(triangles)}I", *triangles))

    assert len(parts) <= 256
    assert len(clips) == len(ACTIONS) + len(TAKES) + len(FIRST_PHASE)
    number(len(clips))
    for name, length, poses in clips:
        text(name)
        number(length)
        number(len(poses))
        for bone, channel in poses.items():
            number(bone)
            constant = len(set(channel)) == 1
            number(1 if constant else length)
            stream.writelines(channel[:1] if constant else channel)
    data = gzip.compress(stream.getvalue(), compresslevel=6, mtime=0)
    OUTPUT.write_bytes(data)
    print(f"{len(parts)} parts, {len(vertices)} vertices, {len(data)} bytes", flush=True)


if __name__ == "__main__":
    export_rig()
    export_parts()
    export_first_phase()
    write()
