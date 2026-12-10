"""
Commodore Circuit: detail pass on the imported campus building models.

Brings Knathifa's FBX buildings up to the detail of the procedurally polished Alumni Lawn
buildings (AlumniBuildingPolisher.cs):
  - a stone parapet with a projecting coping (cornice) round every exposed flat roof,
  - rooftop mechanical units on the big flat roofs,
  - 3D stone sills (and flat lintels) under/over the windows painted on the brick bay textures.
Nothing already in the model is moved: new geometry is added to the same mesh, using the model's
own trim/roof materials, so the prefab, swapper placement and tunnels all keep working.

Run:  python3 polish_models.py <in_dir> <out_dir> [renders_dir]
"""
import bpy, bmesh, math, os, random, sys, zlib
from mathutils import Vector
from mathutils.bvhtree import BVHTree

IN, OUT = sys.argv[1], sys.argv[2]
RENDERS = sys.argv[3] if len(sys.argv) > 3 else None

# Window rectangles in each bay texture (u0, u1, v0, v1), measured from the dark glass.
RAND_BAY = [(0.302, 0.700, 0.237, 0.849)]
CONFIG = {
    "RandHallExterior":                  dict(trim="Rand_Concrete", unit="Rand_Roof", bays={"Rand_Brick": RAND_BAY}),
    "SarrattStudentCenterExterior":      dict(trim="Rand_Concrete", unit="Rand_Roof", bays={"Rand_Brick": RAND_BAY}),
    "ButtrickHallExterior":              dict(trim="Buttrick_Limestone", unit="Buttrick_Limestone",
                                              bays={"Buttrick_Brick": [(0.281, 0.458, 0.184, 0.857), (0.544, 0.722, 0.184, 0.857)]}),
    "PowerHouseExterior":                dict(trim="PH_Steel", unit="PH_DarkMetal", bays={"PH_Brick": [(0.433, 0.571, 0.298, 0.875)]}),
    "BishopJosephJohnsonCenterExterior": dict(trim="BCC_Trim", unit="BCC_Slate",
                                              bays={"BCC_HouseBrick": [(0.36, 0.643, 0.302, 0.849)],
                                                    "BCC_WingBrick": [(0.237, 0.767, 0.224, 0.733)]}),
    "KappaSigmaHouseExterior":           dict(trim="KS_Trim", unit="KS_Dark",
                                              bays={"KS_Walls": [(0.077, 0.173, 0.778, 0.957), (0.532, 0.609, 0.548, 0.679), (0.63, 0.717, 0.548, 0.679)]}),
    "TriDeltHouseExterior":              dict(trim="TD_Trim", unit="TD_Roof",
                                              bays={"TD_Walls": [(0.074, 0.176, 0.775, 0.949), (0.077, 0.172, 0.493, 0.668)]}),
    "WestSideRowHouseExterior":          dict(trim="WSR_Trim", unit="WSR_Dark",
                                              bays={"WSR_Brick": [(0.078, 0.172, 0.734, 0.939), (0.828, 0.922, 0.734, 0.939)]}),
}

ROOF_MIN_Z = 2.5        # flat faces lower than this are porches/steps/ground, not roofs
ROOF_MIN_AREA = 12.0    # m^2 of exposed flat roof before it gets a parapet
UNIT_MIN_AREA = 150.0   # m^2 before rooftop units appear
PARAPET_T = 0.30        # parapet thickness
COPING_OUT = 0.10       # coping overhang past the wall face (the "cornice")
COPING_H = 0.12
UV_SCALE = 0.5          # 1 texture tile per 2 m on new trim geometry


class Builder:
    """Adds flat-shaded faces to a bmesh with box-projected UVs."""

    def __init__(self, bm, uv):
        self.bm, self.uv, self.faces = bm, uv, 0

    def quad(self, pts, mat, normal):
        a, b, c, d = pts
        if (b - a).cross(c - a).dot(normal) < 0:
            pts = [a, d, c, b]
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs)
        f.material_index = mat
        f.smooth = False
        n = Vector(normal).normalized()
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = l.vert.co
            u, v = [(p.y, p.z), (p.x, p.z), (p.x, p.y)][ax]
            l[self.uv].uv = (u * UV_SCALE, v * UV_SCALE)
        self.faces += 1
        return f

    def prism(self, base, y0, y1, mat, top=True, bottom=False):
        """Closed vertical prism over a convex 2D polygon (counter-clockwise, XY plane)."""
        n = len(base)
        for i in range(n):
            p, q = base[i], base[(i + 1) % n]
            e = (q - p)
            out = Vector((e.y, -e.x, 0)).normalized()
            self.quad([Vector((p.x, p.y, y0)), Vector((q.x, q.y, y0)), Vector((q.x, q.y, y1)), Vector((p.x, p.y, y1))], mat, out)
        if top and n == 4:
            self.quad([Vector((p.x, p.y, y1)) for p in base], mat, Vector((0, 0, 1)))
        if bottom and n == 4:
            self.quad([Vector((p.x, p.y, y0)) for p in base], mat, Vector((0, 0, -1)))


def ccw(poly):
    area = sum(poly[i].x * poly[(i + 1) % len(poly)].y - poly[(i + 1) % len(poly)].x * poly[i].y for i in range(len(poly)))
    return poly if area > 0 else list(reversed(poly))


def mat_index(obj, name):
    for i, m in enumerate(obj.data.materials):
        if m and m.name.split(".")[0] == name:
            return i
    raise KeyError(f"{obj.name}: material {name} not found ({[m.name for m in obj.data.materials]})")


# ---------------------------------------------------------------------------- flat roofs

def key(v):
    return (round(v.x, 2), round(v.y, 2), round(v.z, 2))


def roof_regions(bm, bvh):
    """Exposed, flat, upward faces above ROOF_MIN_Z, grouped into connected regions of one height."""
    cand = []
    for f in bm.faces:
        if f.normal.z < 0.98 or f.calc_center_median().z < ROOF_MIN_Z or f.calc_area() < 0.05:
            continue
        c = f.calc_center_median()
        hit = bvh.ray_cast(c + Vector((0, 0, 0.05)), Vector((0, 0, 1)), 200.0)
        if hit[0] is not None:
            continue  # something above: not an exposed roof
        cand.append(f)
    # union-find on shared edge positions + equal height
    parent = {f.index: f.index for f in cand}

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    edge_owner = {}
    for f in cand:
        z = round(f.calc_center_median().z, 1)
        for e in f.edges:
            k = tuple(sorted((key(e.verts[0].co), key(e.verts[1].co)))) + (z,)
            if k in edge_owner:
                parent[find(f.index)] = find(edge_owner[k].index)
            else:
                edge_owner[k] = f
    groups = {}
    for f in cand:
        groups.setdefault(find(f.index), []).append(f)
    regions = []
    for faces in groups.values():
        area = sum(f.calc_area() for f in faces)
        if area >= ROOF_MIN_AREA:
            regions.append((faces, area))
    return regions


def boundary_edges(faces):
    """Edges used by one face of the region, with the outward direction (in XY) for each."""
    count, info = {}, {}
    for f in faces:
        c = f.calc_center_median()
        for e in f.edges:
            a, b = e.verts[0].co.copy(), e.verts[1].co.copy()
            k = tuple(sorted((key(a), key(b))))
            count[k] = count.get(k, 0) + 1
            info[k] = (a, b, c)
    out = []
    for k, n in count.items():
        if n != 1:
            continue
        a, b, c = info[k]
        d = (b - a)
        d.z = 0
        if d.length < 0.3:
            continue
        nrm = Vector((d.y, -d.x, 0)).normalized()
        mid = (a + b) / 2
        if nrm.dot(Vector((mid.x - c.x, mid.y - c.y, 0))) < 0:
            nrm = -nrm
        out.append((a, b, nrm))
    return out


def is_open_edge(bvh, a, b, nrm, z):
    """True if the roof really drops away here (no taller wall rising, no adjoining roof)."""
    for t in (0.25, 0.5, 0.75):
        p = a.lerp(b, t)
        start = Vector((p.x, p.y, z + 0.4)) - nrm * 0.05
        hit = bvh.ray_cast(start, nrm, 0.6)
        if hit[0] is not None:
            return False  # a wall carries on above the roof here
        below = Vector((p.x, p.y, z + 0.02)) + nrm * 0.35
        hit = bvh.ray_cast(below, Vector((0, 0, -1)), 1.2)
        if hit[0] is not None:
            return False  # another roof (or terrace) right next to it
    return True


def add_parapets(B, bvh, faces, mat, civic):
    z = max(f.calc_center_median().z for f in faces)
    H = 0.9 if civic else 0.6
    made = 0
    for a, b, nrm in boundary_edges(faces):
        if not is_open_edge(bvh, a, b, nrm, z):
            continue
        d = (b - a)
        d.z = 0
        L = d.length
        t = d / L
        # runs meet at the corner points: at outside corners the two strips overlap inside the
        # roof, so nothing pokes past the walls (keeps the model's footprint and pivot unchanged)
        a2 = Vector((a.x, a.y, 0))
        b2 = Vector((b.x, b.y, 0))
        inner = -nrm * PARAPET_T
        body = ccw([a2, b2, b2 + inner, a2 + inner])
        B.prism([Vector((p.x, p.y, 0)) for p in body], z, z + H, mat, top=False)
        ca = a2 - t * COPING_OUT
        cb = b2 + t * COPING_OUT
        cop = ccw([ca + nrm * COPING_OUT, cb + nrm * COPING_OUT, cb + inner - nrm * 0.05, ca + inner - nrm * 0.05])
        B.prism(cop, z + H, z + H + COPING_H, mat, top=True, bottom=True)
        made += 1
    return made


def add_units(B, bvh, faces, area, mat, seed):
    face_ids = {f.index for f in faces}
    z = max(f.calc_center_median().z for f in faces)
    # align units with the region's longest edge
    edges = boundary_edges(faces)
    a, b, _ = max(edges, key=lambda e: (e[1] - e[0]).length)
    ax = (b - a)
    ax.z = 0
    ax.normalize()
    ay = Vector((-ax.y, ax.x, 0))
    xs = [v.co for f in faces for v in f.verts]
    lo = Vector((min(p.x for p in xs), min(p.y for p in xs), 0))
    hi = Vector((max(p.x for p in xs), max(p.y for p in xs), 0))
    rng = random.Random(seed)
    want = min(4, 1 + int(area // 450))
    placed, boxes = 0, []

    def on_roof(p):
        hit = bvh.ray_cast(Vector((p.x, p.y, z + 0.5)), Vector((0, 0, -1)), 0.8)
        return hit[0] is not None and hit[2] in face_ids

    for _ in range(80):
        if placed >= want:
            break
        c = Vector((rng.uniform(lo.x, hi.x), rng.uniform(lo.y, hi.y), 0))
        sx, sy, h = rng.uniform(2.5, 4.5), rng.uniform(2.0, 3.2), rng.uniform(1.2, 1.9)
        m = 1.6  # clearance from the parapet
        corners = [c + ax * (sx / 2 + m) * i + ay * (sy / 2 + m) * j for i in (-1, 1) for j in (-1, 1)]
        if not all(on_roof(p) for p in corners + [c]):
            continue
        if any((c - o).length < r + max(sx, sy) / 2 + 1.0 for o, r in boxes):
            continue
        base = ccw([c - ax * sx / 2 - ay * sy / 2, c + ax * sx / 2 - ay * sy / 2, c + ax * sx / 2 + ay * sy / 2, c - ax * sx / 2 + ay * sy / 2])
        B.prism(base, z, z + h, mat)
        # a low curb under it and a vent stack beside the bigger ones
        curb = ccw([c - ax * (sx / 2 + 0.2) - ay * (sy / 2 + 0.2), c + ax * (sx / 2 + 0.2) - ay * (sy / 2 + 0.2),
                    c + ax * (sx / 2 + 0.2) + ay * (sy / 2 + 0.2), c - ax * (sx / 2 + 0.2) + ay * (sy / 2 + 0.2)])
        B.prism(curb, z, z + 0.25, mat)
        if sx > 3.2:
            vc = c + ax * (sx / 2 + 0.7)
            vent = [vc + Vector((math.cos(k * math.pi / 4), math.sin(k * math.pi / 4), 0)) * 0.22 for k in range(8)]
            B.prism(vent, z, z + h + 0.8, mat, top=False)
        boxes.append((c, max(sx, sy) / 2))
        placed += 1
    return placed


# ---------------------------------------------------------------------------- window sills

def add_sills(B, bm, uv, obj, bays, trim):
    made = 0
    for f in list(bm.faces):
        mname = obj.data.materials[f.material_index].name.split(".")[0]
        if mname not in bays or abs(f.normal.z) > 0.1 or len(f.loops) != 4:
            continue
        loops = list(f.loops)
        # affine map uv -> 3D from three corners
        p0, p1, p3 = loops[0].vert.co, loops[1].vert.co, loops[3].vert.co
        u0, u1, u3 = loops[0][uv].uv, loops[1][uv].uv, loops[3][uv].uv
        du, dv = u1 - u0, u3 - u0
        det = du.x * dv.y - du.y * dv.x
        if abs(det) < 1e-6:
            continue

        def to3d(u, v):
            # solve (u,v) = u0 + s*du + r*dv
            rx, ry = u - u0.x, v - u0.y
            s = (rx * dv.y - ry * dv.x) / det
            r = (du.x * ry - du.y * rx) / det
            return p0 + (p1 - p0) * s + (p3 - p0) * r

        us = [l[uv].uv.x for l in loops]
        vs = [l[uv].uv.y for l in loops]
        umin, umax, vmin, vmax = min(us), max(us), min(vs), max(vs)
        n = f.normal.copy()
        n.z = 0
        n.normalize()
        for tu in range(math.floor(umin), math.ceil(umax)):
            for tv in range(math.floor(vmin), math.ceil(vmax)):
                for (wu0, wu1, wv0, wv1) in bays[mname]:
                    a, b = tu + wu0, tu + wu1
                    lo, hi = tv + wv0, tv + wv1
                    if a < umin + 0.01 or b > umax - 0.01 or lo < vmin + 0.01 or hi > vmax - 0.01:
                        continue
                    pa, pb, pt = to3d(a, lo), to3d(b, lo), to3d(a, hi)
                    width = (pb - pa).length
                    if width < 0.4 or (pt - pa).length < 0.6:
                        continue
                    t = (pb - pa).normalized()
                    # sill: a bit wider than the window, sticking out 0.14 m, top at the window's foot
                    s0, s1 = pa - t * 0.12, pb + t * 0.12
                    base = ccw([Vector((s0.x, s0.y, 0)), Vector((s1.x, s1.y, 0)),
                                Vector((s1.x, s1.y, 0)) + n * 0.14, Vector((s0.x, s0.y, 0)) + n * 0.14])
                    B.prism(base, pa.z - 0.13, pa.z, trim, top=True, bottom=True)
                    # flat lintel over the window, proud of the wall by 0.05 m
                    l0, l1 = to3d(a, hi) - t * 0.08, to3d(b, hi) + t * 0.08
                    lb = ccw([Vector((l0.x, l0.y, 0)), Vector((l1.x, l1.y, 0)),
                              Vector((l1.x, l1.y, 0)) + n * 0.05, Vector((l0.x, l0.y, 0)) + n * 0.05])
                    B.prism(lb, l0.z, l0.z + 0.14, trim, top=True, bottom=True)
                    made += 1
    return made


# ---------------------------------------------------------------------------- per model

def polish(name):
    cfg = CONFIG[name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(IN, name + ".fbx"))
    for o in list(bpy.data.objects):
        if o.type in ("CAMERA", "LIGHT") or o.name == "Cube":
            bpy.data.objects.remove(o)
    obj = [o for o in bpy.data.objects if o.type == "MESH"][0]
    me = obj.data
    nverts0, nfaces0 = len(me.vertices), len(me.polygons)
    co0 = [v.co.copy() for v in me.vertices]

    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    uv = bm.loops.layers.uv.active
    bvh = BVHTree.FromBMesh(bm)
    B = Builder(bm, uv)
    trim, unit = mat_index(obj, cfg["trim"]), mat_index(obj, cfg["unit"])

    regions = roof_regions(bm, bvh)
    parapets = units = 0
    for i, (faces, area) in enumerate(regions):
        civic = "House" not in name and area > 250
        parapets += add_parapets(B, bvh, faces, trim, civic)
        if area >= UNIT_MIN_AREA:
            units += add_units(B, bvh, faces, area, unit, seed=zlib.crc32(f"{name}:{i}".encode()))
    sills = add_sills(B, bm, uv, obj, cfg["bays"], trim)

    bm.to_mesh(me)
    bm.free()
    me.update()
    # sanity: the original vertices are untouched
    moved = sum(1 for i, c in enumerate(co0) if (me.vertices[i].co - c).length > 1e-5)
    report = (f"{name}: {len(regions)} flat roof(s), {parapets} parapet runs, {units} rooftop units, "
              f"{sills} window sills+lintels; faces {nfaces0} -> {len(me.polygons)}; original verts moved: {moved}")
    print("REPORT", report)

    os.makedirs(OUT, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=False,
                             object_types={"MESH"}, path_mode="COPY", embed_textures=True,
                             mesh_smooth_type="FACE", apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False)
    if RENDERS:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from render_lib import setup_scene, render_views
        c, s = setup_scene([obj])
        render_views(c, s, os.path.join(RENDERS, name))
    return report


if __name__ == "__main__":
    only = os.environ.get("ONLY")
    for n in CONFIG:
        if only and n != only:
            continue
        polish(n)
