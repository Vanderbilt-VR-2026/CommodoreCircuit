#!/usr/bin/env python3
"""Campus Track grey-box -> finished low-poly campus scenery.

Reads Assets/CampusTrack/campus_track.json (the traced grey-box) and writes
Assets/CampusTrack/campus_track_scenery.json for the Unity menu item
CommodoreCircuit > Environment > Finish Campus Track Scenery.

Same world frame as the track: x = east, z = north, y = up (meters).
Every grey building footprint becomes a building with brick / tan brick /
limestone walls, windows on every floor, a limestone base and cornice, and a
flat roof with parapet or a slate gable roof. Around them: pavement aprons,
walkways between buildings, trees, lamp posts and benches, kept off the track.
Visual only; no colliders except the new ground.

usage: python3 gen_track_scenery.py <campus_track.json> <out.json>
"""
import sys, json, math, hashlib, random
import numpy as np
import mapbox_earcut as earcut
from shapely.geometry import Polygon, Point, LineString, MultiPolygon
from shapely.ops import unary_union
from shapely.prepared import prep

SRC, OUT = sys.argv[1], sys.argv[2]
D = json.load(open(SRC))
random.seed(7)


def h01(s):
    return int(hashlib.md5(s.encode()).hexdigest()[:8], 16) / 0xFFFFFFFF


# ------------------------------------------------------------- track corridor
cl = np.array(D["centerline"]).reshape(-1, 2)
widths = np.array(D["widths"])
loop = LineString(np.vstack([cl, cl[:1]]))
HALF = widths.max() / 2
corridor = loop.buffer(HALF + 1.5)              # nothing built here
track_keepout = prep(loop.buffer(HALF + 3.5))    # trees / benches stay out of this
tunnel_v = np.array(D["tunnel"]["verts"]).reshape(-1, 3)
tunnel_box = Polygon([(tunnel_v[:, 0].min() - 2, tunnel_v[:, 2].min() - 2), (tunnel_v[:, 0].max() + 2, tunnel_v[:, 2].min() - 2),
                      (tunnel_v[:, 0].max() + 2, tunnel_v[:, 2].max() + 2), (tunnel_v[:, 0].min() - 2, tunnel_v[:, 2].max() + 2)])


def flat_polys(key):
    v = np.array(D[key]["verts"]).reshape(-1, 3)
    t = np.array(D[key]["tris"]).reshape(-1, 3)
    ps = [Polygon(v[tr][:, [0, 2]]) for tr in t if np.ptp(v[tr, 1]) < 1e-3]
    return unary_union([p.buffer(0.01) for p in ps if p.area > 1e-4])


grass_poly = flat_polys("grass")
lawn_poly = flat_polys("lawns")


# ------------------------------------------------------------- footprints
def footprints(key):
    v = np.array(D[key]["verts"]).reshape(-1, 3)
    t = np.array(D[key]["tris"]).reshape(-1, 3)
    by_h = {}
    for tr in t:
        ys = v[tr, 1]
        if ys.min() > 0.5 and np.ptp(ys) < 1e-3:
            p = Polygon(v[tr][:, [0, 2]])
            if p.area > 1e-4:
                by_h.setdefault(round(float(ys[0]), 2), []).append(p.buffer(0.01))
    out = []
    for hgt, ps in by_h.items():
        u = unary_union(ps)
        for g in (u.geoms if u.geom_type == "MultiPolygon" else [u]):
            g = g.buffer(-0.01)
            if g.area > 2:
                out.append((hgt, g))
    out.sort(key=lambda x: (round(x[1].centroid.x), round(x[1].centroid.y)))
    return out


def clean(poly, tol=0.8):
    poly = poly.simplify(tol, preserve_topology=True).buffer(0)
    parts = []
    for g in (poly.geoms if poly.geom_type == "MultiPolygon" else [poly]):
        if g.geom_type != "Polygon" or g.area < 25:
            continue
        g = Polygon(g.exterior)              # drop courtyards: keeps meshes simple
        ring = list(g.exterior.coords)[:-1]
        # drop very short edges
        keep = [ring[0]]
        for p in ring[1:]:
            if math.dist(p, keep[-1]) > 0.6:
                keep.append(p)
        if len(keep) >= 3 and math.dist(keep[0], keep[-1]) < 0.6:
            keep.pop()
        if len(keep) < 3:
            continue
        g = Polygon(keep).buffer(0)
        if g.geom_type == "Polygon" and g.area >= 25:
            parts.append(g)
    return parts


# ------------------------------------------------------------- mesh writer
class MeshB:
    def __init__(self):
        self.v = []
        self.sub = {}

    def tri(self, mat, a, b, c, n):
        a, b, c = np.asarray(a, float), np.asarray(b, float), np.asarray(c, float)
        if np.dot(np.cross(b - a, c - a), n) < 0:
            b, c = c, b
        i = len(self.v)
        self.v += [a, b, c]
        self.sub.setdefault(mat, []).extend([i, i + 1, i + 2])

    def quad(self, mat, a, b, c, d, n):
        self.tri(mat, a, b, c, n)
        self.tri(mat, a, c, d, n)

    def cap(self, mat, ring, y, up=True, holes=()):
        """Flat polygon (with optional holes) at height y."""
        rings = [list(ring)] + [list(h) for h in holes]
        flat = np.array([p for r in rings for p in r], float)
        ends, k = [], 0
        for r in rings:
            k += len(r)
            ends.append(k)
        idx = earcut.triangulate_float64(flat, np.array(ends, dtype=np.uint32))
        n = (0, 1 if up else -1, 0)
        for i in range(0, len(idx), 3):
            p = [flat[idx[i + j]] for j in range(3)]
            self.tri(mat, (p[0][0], y, p[0][1]), (p[1][0], y, p[1][1]), (p[2][0], y, p[2][1]), n)

    def walls(self, mat, poly, y0, y1, outward=True):
        ring = list(poly.exterior.coords)[:-1]
        for i in range(len(ring)):
            p0, p1 = np.array(ring[i]), np.array(ring[(i + 1) % len(ring)])
            e = p1 - p0
            L = np.linalg.norm(e)
            if L < 1e-6:
                continue
            nrm = np.array([e[1], -e[0]]) / L
            mid = (p0 + p1) / 2
            if poly.contains(Point(*(mid + nrm * 0.05))):
                nrm = -nrm
            if not outward:
                nrm = -nrm
            n3 = (nrm[0], 0, nrm[1])
            self.quad(mat, (p0[0], y0, p0[1]), (p1[0], y0, p1[1]), (p1[0], y1, p1[1]), (p0[0], y1, p0[1]), n3)

    def box(self, mat, cx, cz, sx, sz, y0, y1, yaw=0.0):
        c, s = math.cos(yaw), math.sin(yaw)
        pts = [(cx + c * x - s * z, cz + s * x + c * z) for x, z in [(-sx / 2, -sz / 2), (sx / 2, -sz / 2), (sx / 2, sz / 2), (-sx / 2, sz / 2)]]
        poly = Polygon(pts)
        self.walls(mat, poly, y0, y1)
        self.cap(mat, pts, y1)

    def export(self, origin):
        ox, oz = origin
        verts = []
        for p in self.v:
            verts += [round(p[0] - ox, 3), round(p[1], 3), round(p[2] - oz, 3)]
        return verts, [{"mat": m, "tris": t} for m, t in self.sub.items()]


def outward_edges(poly):
    ring = list(poly.exterior.coords)[:-1]
    for i in range(len(ring)):
        p0, p1 = np.array(ring[i]), np.array(ring[(i + 1) % len(ring)])
        e = p1 - p0
        L = np.linalg.norm(e)
        if L < 1e-6:
            continue
        nrm = np.array([e[1], -e[0]]) / L
        if poly.contains(Point(*((p0 + p1) / 2 + nrm * 0.05))):
            nrm = -nrm
        yield p0, p1, e / L, L, nrm


def ring_of(poly):
    return list(poly.exterior.coords)[:-1]


# ------------------------------------------------------------- buildings
FLOOR = 3.6


def windows(mb, poly, height, civic, wall_mat):
    floors = max(1, int(round(height / FLOOR)))
    fh = height / floors
    ww, wh = (1.6, 2.0) if civic else (1.2, 1.7)
    spacing = 3.4 if civic else 3.0
    for p0, p1, t, L, nrm in outward_edges(poly):
        if L < 2.6:
            continue
        n = max(1, int((L - 1.0) // spacing))
        gap = L / n
        off = nrm * 0.04
        n3 = (nrm[0], 0, nrm[1])
        for f in range(floors):
            sill = f * fh + (1.0 if f > 0 else 1.1)
            top = min(sill + wh, (f + 1) * fh - 0.45)
            if top - sill < 0.8:
                continue
            for k in range(n):
                c = p0 + t * (gap * (k + 0.5)) + off
                a, b = c - t * ww / 2, c + t * ww / 2
                mb.quad("Windows", (a[0], sill, a[1]), (b[0], sill, b[1]), (b[0], top, b[1]), (a[0], top, a[1]), n3)
                if civic:   # limestone sill
                    s0, s1 = a - t * 0.1 + nrm * 0.06, b + t * 0.1 + nrm * 0.06
                    mb.quad("Limestone", (s0[0], sill - 0.18, s0[1]), (s1[0], sill - 0.18, s1[1]), (s1[0], sill, s1[1]), (s0[0], sill, s0[1]), n3)


def door(mb, poly, trim_mat):
    best = max(outward_edges(poly), key=lambda e: e[3])
    p0, p1, t, L, nrm = best
    c = (p0 + p1) / 2
    n3 = (nrm[0], 0, nrm[1])
    for w, hgt, mat, off in [(3.0, 3.2, trim_mat, 0.05), (2.0, 2.6, "Windows", 0.08)]:
        a, b = c - t * w / 2 + nrm * off, c + t * w / 2 + nrm * off
        mb.quad(mat, (a[0], 0.02, a[1]), (b[0], 0.02, b[1]), (b[0], hgt, b[1]), (a[0], hgt, a[1]), n3)
    # entry steps
    s0, s1 = c - t * 2.0, c + t * 2.0
    q = [s0, s1, s1 + nrm * 1.4, s0 + nrm * 1.4]
    sp = Polygon(q)
    mb.walls(trim_mat, sp, 0, 0.18)
    mb.cap(trim_mat, ring_of(sp), 0.18)


def flat_roof_building(mb, poly, height, wall, trim, civic, seed):
    mb.walls(wall, poly, 0, height)
    # base band
    base = poly.buffer(0.06, join_style=2)
    mb.walls(trim, base, 0, 0.7)
    # cornice / parapet ring
    outer = poly.buffer(0.2, join_style=2)
    inner = poly.buffer(-0.35, join_style=2)
    ptop = height + (0.9 if civic else 0.6)
    mb.walls(trim, outer, height - 0.45, ptop)
    if inner.geom_type == "Polygon" and inner.area > 4:
        mb.walls(trim, inner, height, ptop, outward=False)
        mb.cap(trim, ring_of(outer), ptop, holes=[ring_of(inner)[::-1]])
        mb.cap("RoofFlat", ring_of(inner), height)
        # rooftop units
        rng = random.Random(seed)
        for _ in range(1 if inner.area < 400 else 3):
            for _try in range(12):
                minx, minz, maxx, maxz = inner.bounds
                x, z = rng.uniform(minx, maxx), rng.uniform(minz, maxz)
                sx, sz = rng.uniform(2.5, 5), rng.uniform(2, 4)
                if inner.buffer(-1).contains(Point(x, z).buffer(max(sx, sz))):
                    mb.box("RoofFlat", x, z, sx, sz, height, height + rng.uniform(1.2, 2.2))
                    break
    else:
        mb.cap(trim, ring_of(outer), ptop)


def gable_building(mb, rect, height, wall, trim):
    """rect: 4-corner rectangle polygon. Ridge along the long side."""
    pts = [np.array(p) for p in ring_of(rect)]
    e0, e1 = pts[1] - pts[0], pts[2] - pts[1]
    if np.linalg.norm(e0) < np.linalg.norm(e1):
        pts = pts[1:] + pts[:1]
        e0, e1 = pts[1] - pts[0], pts[2] - pts[1]
    eave = height - 2.2
    span = np.linalg.norm(e1)
    rise = min(span * 0.42, 5.5)
    mb.walls(wall, rect, 0, eave)
    mb.walls(trim, rect.buffer(0.06, join_style=2), 0, 0.6)
    # overhang
    over = 0.45
    u0 = e0 / np.linalg.norm(e0)
    u1 = e1 / span
    a = pts[0] - u0 * over - u1 * over
    b = pts[1] + u0 * over - u1 * over
    c = pts[2] + u0 * over + u1 * over
    d = pts[3] - u0 * over + u1 * over
    r0 = (a + d) / 2
    r1 = (b + c) / 2
    ey = eave - over * rise / (span / 2)
    top = eave + rise
    P = lambda p, y: (p[0], y, p[1])
    up1 = np.array([-u1[0], 1, -u1[1]])
    up2 = np.array([u1[0], 1, u1[1]])
    mb.quad("RoofSlate", P(a, ey), P(b, ey), P(r1, top), P(r0, top), up1)
    mb.quad("RoofSlate", P(d, ey), P(c, ey), P(r1, top), P(r0, top), up2)
    mb.quad("RoofSlate", P(a, ey), P(b, ey), P(r1, top), P(r0, top), -up2)   # undersides
    mb.quad("RoofSlate", P(d, ey), P(c, ey), P(r1, top), P(r0, top), -up1)
    # gable ends (wall material)
    for p, q, n in [(pts[0], pts[3], -u0), (pts[1], pts[2], u0)]:
        m = (p + q) / 2
        mb.tri(wall, P(p, eave), P(q, eave), P(m, top - 0.05), (n[0], 0, n[1]))
    # dormer-less: chimney
    ch = pts[0] + u0 * np.linalg.norm(e0) * 0.25 + u1 * span * 0.5
    mb.box(trim, ch[0], ch[1], 0.9, 0.9, eave, top + 1.0, math.atan2(u0[1], u0[0]))


buildings = []
built_polys = []
for key in ["houses", "civic"]:
    civic = key == "civic"
    for i, (hgt, raw) in enumerate(footprints(key)):
        area = raw.area
        raw = raw.difference(corridor)
        if raw.is_empty:
            continue
        for j, poly in enumerate(clean(raw)):
            name = f"{'Hall' if civic else 'Building'}_{key[0].upper()}{i:02d}" + (f"_{j}" if j else "")
            r = h01(name)
            if civic:
                wall, trim = ("Limestone", "Limestone") if r < 0.45 else ("Brick", "Limestone")
            else:
                wall = "Brick" if r < 0.55 else ("TanBrick" if r < 0.85 else "Limestone")
                trim = "Limestone" if wall != "Limestone" else "TanBrick"
            mb = MeshB()
            obb = poly.minimum_rotated_rectangle
            rectish = poly.area / obb.area > 0.82 and poly.area < 700 and not civic
            if rectish:
                gable_building(mb, obb, hgt + 1.5, wall, trim)
                windows(mb, obb, hgt - 2.2, False, wall)
                door(mb, obb, trim)
                foot = obb
                style = "gable"
            else:
                flat_roof_building(mb, poly, hgt, wall, trim, civic, name)
                windows(mb, poly, hgt, civic, wall)
                door(mb, poly, trim)
                foot = poly
                style = "flat"
            c = foot.centroid
            verts, subs = mb.export((c.x, c.y))
            buildings.append({"name": name, "pos": [round(c.x, 3), round(c.y, 3)], "verts": verts, "subs": subs,
                              "style": style, "wall": wall})
            built_polys.append(foot)

blds = unary_union(built_polys)
blds_p = prep(blds.buffer(1.0))

# ------------------------------------------------------------- ground, aprons, walkways
g = D["ground"]
gcx, gcz = g["center"]
gsx, gsz = g["size"][0] + 1600, g["size"][1] + 1600   # far edge well past the horizon
ground = MeshB()
TILE = 100.0   # small tiles: Unity's MeshCollider warns about triangles over 500 m
nx, nz = int(math.ceil(gsx / TILE)), int(math.ceil(gsz / TILE))
x0, z0 = gcx - nx * TILE / 2, gcz - nz * TILE / 2
for ix in range(nx):
    for iz in range(nz):
        a, b = x0 + ix * TILE, z0 + iz * TILE
        ground.cap("Ground", [(a, b), (a + TILE, b), (a + TILE, b + TILE), (a, b + TILE)], -0.02)

# walkways: minimum spanning tree between building centroids (+ a few extra short links)
cents = [p.centroid for p in built_polys]
n = len(cents)
edges = sorted(((cents[a].distance(cents[b]), a, b) for a in range(n) for b in range(a + 1, n)))
par = list(range(n))


def find(a):
    while par[a] != a:
        par[a] = par[par[a]]
        a = par[a]
    return a


links = []
for dist, a, b in edges:
    if dist > 140:
        break
    ra, rb = find(a), find(b)
    if ra != rb:
        par[ra] = rb
        links.append((a, b))
    elif dist < 45 and random.random() < 0.35:
        links.append((a, b))

path_lines = [LineString([(cents[a].x, cents[a].y), (cents[b].x, cents[b].y)]) for a, b in links]
# paths that would cross the track stop at it (riders don't need pedestrians on the road)
walk = unary_union([l.buffer(1.6, cap_style=2) for l in path_lines])
aprons = unary_union([p.buffer(2.5, join_style=2) for p in built_polys])
paved = unary_union([walk, aprons]).difference(blds).difference(loop.buffer(HALF + 0.3)).simplify(0.2)
paved_parts = [p for p in (paved.geoms if paved.geom_type == "MultiPolygon" else [paved]) if p.area > 1]

pav = MeshB()
for p in paved_parts:
    holes = [list(h.coords)[:-1][::-1] for h in p.interiors if Polygon(h).area > 0.5]
    try:
        pav.cap("Pavement", list(p.exterior.coords)[:-1], 0.025, holes=holes)
    except Exception:
        pass

# ------------------------------------------------------------- trees, lamps, benches
paved_p = prep(paved.buffer(0.8))
grass_p = prep(grass_poly.buffer(1.0))
tun_p = prep(tunnel_box)


def free(pt, r=0.0):
    p = Point(pt)
    return not (track_keepout.contains(p) or blds_p.contains(p) or tun_p.contains(p) or grass_p.contains(p)
                or (r and blds_p.intersects(p.buffer(r))))


trees = []
tree_pts = []


def add_tree(x, z, min_d=8.5):
    if not free((x, z), 3.0):
        return False
    if paved_p.contains(Point(x, z)):
        return False
    for tx, tz in tree_pts:
        if (tx - x) ** 2 + (tz - z) ** 2 < min_d * min_d:
            return False
    tree_pts.append((x, z))
    kind = random.choices([0, 1, 2], weights=[6, 1.2, 3])[0]   # 1 = Small (pink blossom): keep it an accent
    trees.append({"pos": [round(x, 2), round(z, 2)], "yaw": round(random.uniform(0, 360), 1),
                  "scale": round(random.uniform(0.8, 1.25), 2), "kind": kind})
    return True


# rows along walkways (both sides)
for l in path_lines:
    L = l.length
    k = 6.0
    while k < L - 6:
        p = np.array(l.interpolate(k).coords[0])
        q = np.array(l.interpolate(k + 0.5).coords[0])
        t = (q - p) / max(np.linalg.norm(q - p), 1e-6)
        nrm = np.array([-t[1], t[0]])
        for s in (1, -1):
            c = p + nrm * s * 4.2
            add_tree(c[0], c[1])
        k += 11.0

# rows along the track (outside the hedges)
dist = 0.0
L = loop.length
while dist < L:
    p = np.array(loop.interpolate(dist).coords[0])
    q = np.array(loop.interpolate(dist + 0.5).coords[0])
    t = (q - p) / max(np.linalg.norm(q - p), 1e-6)
    nrm = np.array([-t[1], t[0]])
    for s in (1, -1):
        c = p + nrm * s * (HALF + 6.5 + random.uniform(-0.8, 1.5))
        add_tree(c[0], c[1], 9.0)
    dist += 13.0

# scattered groves over the open ground (denser near the track, thinner far away)
minx, minz = gcx - g["size"][0] / 2 - 60, gcz - g["size"][1] / 2 - 60
maxx, maxz = gcx + g["size"][0] / 2 + 60, gcz + g["size"][1] / 2 + 60
for _ in range(9000):
    x, z = random.uniform(minx, maxx), random.uniform(minz, maxz)
    d = loop.distance(Point(x, z))
    pk = 0.55 if d < 70 else (0.25 if d < 160 else 0.12)
    if random.random() < pk:
        add_tree(x, z, 13.0)
    if len(trees) >= 520:
        break

lamps = []
lamp_pts = []


def add_lamp(x, z, yaw, min_d=14):
    if not free((x, z), 0.8):
        return
    for lx, lz in lamp_pts:
        if (lx - x) ** 2 + (lz - z) ** 2 < min_d * min_d:
            return
    lamp_pts.append((x, z))
    lamps.append({"pos": [round(x, 2), round(z, 2)], "yaw": round(yaw, 1)})


dist, side = 0.0, 1
while dist < L:
    p = np.array(loop.interpolate(dist).coords[0])
    q = np.array(loop.interpolate(dist + 0.5).coords[0])
    t = (q - p) / max(np.linalg.norm(q - p), 1e-6)
    nrm = np.array([-t[1], t[0]])
    c = p + nrm * side * (HALF + 4.0)
    add_lamp(c[0], c[1], math.degrees(math.atan2(-nrm[0] * side, -nrm[1] * side)))
    side = -side
    dist += 16.0
for l in path_lines:
    k = 10.0
    while k < l.length - 8:
        p = np.array(l.interpolate(k).coords[0])
        q = np.array(l.interpolate(k + 0.5).coords[0])
        t = (q - p) / max(np.linalg.norm(q - p), 1e-6)
        nrm = np.array([-t[1], t[0]])
        c = p + nrm * 2.2
        add_lamp(c[0], c[1], math.degrees(math.atan2(-nrm[0], -nrm[1])), 18)
        k += 24.0

benches = []
for l in path_lines:
    if l.length < 25 or random.random() > 0.55:
        continue
    k = l.length * random.uniform(0.3, 0.7)
    p = np.array(l.interpolate(k).coords[0])
    q = np.array(l.interpolate(k + 0.5).coords[0])
    t = (q - p) / max(np.linalg.norm(q - p), 1e-6)
    nrm = np.array([-t[1], t[0]])
    s = random.choice([1, -1])
    c = p + nrm * s * 2.3
    if free(tuple(c), 0.6):
        # BenchShape: seat along local X, backrest on local +Z, so +Z points away from the walkway
        yaw = math.degrees(math.atan2(nrm[0] * s, nrm[1] * s))
        benches.append({"pos": [round(c[0], 2), round(c[1], 2)], "yaw": round(yaw, 1)})

gv, gs = ground.export((0, 0))
pv, ps = pav.export((0, 0))
out = {
    "meta": {"source": "campus_track.json", "buildings": len(buildings), "trees": len(trees), "lamps": len(lamps), "benches": len(benches)},
    "ground": {"verts": gv, "subs": gs},
    "paving": {"verts": pv, "subs": ps},
    "buildings": buildings,
    "trees": trees, "lamps": lamps, "benches": benches,
}
json.dump(out, open(OUT, "w"), separators=(",", ":"))
tv = sum(len(b["verts"]) // 3 for b in buildings)
print(f"buildings {len(buildings)} ({sum(b['style']=='gable' for b in buildings)} gable), building verts {tv}, paving verts {len(pv)//3}, "
      f"trees {len(trees)}, lamps {len(lamps)}, benches {len(benches)}")
