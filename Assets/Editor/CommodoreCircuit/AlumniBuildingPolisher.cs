using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Polish Alumni Lawn Buildings
    ///
    /// Gives the generic OpenStreetMap buildings in Alumni Lawn Scenery the finished look of
    /// Tifa's Campus Track buildings (CampusSource/gen_track_scenery.py), ported to C#:
    ///   - a stone base band and a cornice with a parapet round the flat roof, rooftop units,
    ///   - windows on every floor (stone sills on the big halls), a framed glass door with steps
    ///     on the longest side,
    ///   - houses keep their gable roofs, now with eaves that overhang, gable-end walls and a chimney.
    /// Each building keeps its exact footprint, height, wall material, name and place (the
    /// outline is read back from its own roof), so the track, collisions and minimap don't move.
    /// Buildings already replaced by imported models (switched off) and Kirkland Hall (its clock
    /// tower) are left alone. Uses the shared CampusScenery materials, so both scenes match.
    /// Undo (Cmd+Z) puts the old meshes back; so does re-running Build Alumni Lawn Scenery.
    /// </summary>
    public static class AlumniBuildingPolisher
    {
        private const string SceneryRoot = "Alumni Lawn Scenery";
        private const string MatDir = "Assets/CampusScenery/Materials";
        private const string MeshDir = "Assets/CampusScenery/Meshes/BuildingsPolished";
        private const float Floor = 3.6f;
        private static readonly HashSet<string> Skip = new HashSet<string> { "Kirkland Hall" };
        private static readonly HashSet<string> WallMats = new HashSet<string> { "Brick", "TanBrick", "Limestone", "WhitePaint" };

        [MenuItem("CommodoreCircuit/Environment/Polish Alumni Lawn Buildings")]
        private static void Polish()
        {
            GameObject root = GameObject.Find(SceneryRoot);
            Transform buildings = root ? root.transform.Find("Buildings") : null;
            if (!buildings)
            {
                EditorUtility.DisplayDialog("Polish buildings", "Open Alumni Lawn Scenery first (it needs Alumni Lawn Scenery > Buildings).", "OK");
                return;
            }
            EnsureFolder(MeshDir);

            int done = 0, skipped = 0;
            var notes = new List<string>();
            foreach (Transform b in buildings)
            {
                if (!b.gameObject.activeSelf || Skip.Contains(b.name)) { skipped++; continue; }
                var mf = b.GetComponent<MeshFilter>();
                var mr = b.GetComponent<MeshRenderer>();
                if (!mf || !mr || !mf.sharedMesh) { skipped++; continue; }
                if (!TryRead(mf.sharedMesh, mr.sharedMaterials, out List<Vector2> ring, out float height, out bool gable, out string wall))
                {
                    notes.Add(b.name);
                    skipped++;
                    continue;
                }

                var mb = new MeshB();
                float area = Mathf.Abs(SignedArea(ring));
                bool civic = !b.name.Contains("House") && area >= 250f;
                string trim = wall == "Limestone" ? "TanBrick" : "Limestone";
                int seed = b.name.GetHashCode();
                if (gable) Gable(mb, ring, height, wall, trim);
                else FlatRoof(mb, ring, height, wall, trim, civic, seed);
                Windows(mb, ring, height, civic);
                Door(mb, ring, trim);

                Mesh mesh = mb.Build(b.name);
                string path = $"{MeshDir}/{Safe(b.name)}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);

                Undo.RecordObjects(new Object[] { mf, mr }, "Polish Alumni Lawn Buildings");
                mf.sharedMesh = mesh;
                mr.sharedMaterials = mb.Materials();
                done++;
            }

            // The new meshes have no texture coordinates; give them (and their materials) textures again.
            BuildingTexturer.Apply(buildings.gameObject.scene);

            EditorSceneManager.MarkSceneDirty(buildings.gameObject.scene);
            AssetDatabase.SaveAssets();
            string msg = $"Polished {done} buildings ({skipped} left as they were: imported models, Kirkland Hall" +
                         (notes.Count > 0 ? $", and {string.Join(", ", notes)} whose shape couldn't be read" : "") + ").\n\n" +
                         "Save the scene (Cmd+S). If the scene uses baked lighting, bake again; then re-run Race > Bake Minimap Image.";
            Debug.Log("[Polish] " + msg);
            EditorUtility.DisplayDialog("Polish buildings", msg, "OK");
        }

        // ------------------------------------------------------------------ reading the old building

        // The old mesh has a flat "RoofFlat" cap over the footprint at the wall height (5 cm lower
        // under a gable). Its outline (edges used by only one triangle) is the footprint.
        private static bool TryRead(Mesh mesh, Material[] mats, out List<Vector2> ring, out float height, out bool gable, out string wall)
        {
            ring = null;
            height = 0f;
            gable = false;
            wall = "Brick";
            int roof = -1;
            for (int s = 0; s < mats.Length && s < mesh.subMeshCount; s++)
            {
                string n = mats[s] ? mats[s].name : "";
                if (n == "RoofFlat") roof = s;
                else if (n == "RoofSlate") gable = true;
                else if (WallMats.Contains(n)) wall = n;
            }
            if (roof < 0 || !mesh.isReadable) return false;

            Vector3[] v = mesh.vertices;
            int[] tris = mesh.GetTriangles(roof);
            if (tris.Length < 3) return false;
            height = v[tris[0]].y + (gable ? 0.05f : 0f);

            // Boundary edges, by rounded position (the cap's triangles don't share vertices).
            var count = new Dictionary<(Vector2Int, Vector2Int), int>();
            var directed = new List<(Vector2Int a, Vector2Int b)>();
            var pos = new Dictionary<Vector2Int, Vector2>();
            Vector2Int Key(Vector3 p)
            {
                var k = new Vector2Int(Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.z * 100f));
                pos[k] = new Vector2(p.x, p.z);
                return k;
            }
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                var k = new[] { Key(v[tris[i]]), Key(v[tris[i + 1]]), Key(v[tris[i + 2]]) };
                for (int e = 0; e < 3; e++)
                {
                    Vector2Int a = k[e], b = k[(e + 1) % 3];
                    var und = Less(a, b) ? (a, b) : (b, a);
                    count[und] = count.TryGetValue(und, out int c) ? c + 1 : 1;
                    directed.Add((a, b));
                }
            }
            var next = new Dictionary<Vector2Int, Vector2Int>();
            foreach (var (a, b) in directed)
            {
                var und = Less(a, b) ? (a, b) : (b, a);
                if (count[und] == 1) next[a] = b;
            }

            // Walk the loops; keep the biggest (the outside; courtyards are dropped, as Tifa's does).
            var seen = new HashSet<Vector2Int>();
            List<Vector2> best = null;
            float bestArea = 0f;
            foreach (var start in next.Keys)
            {
                if (seen.Contains(start)) continue;
                var loop = new List<Vector2>();
                var cur = start;
                while (!seen.Contains(cur) && next.ContainsKey(cur))
                {
                    seen.Add(cur);
                    loop.Add(pos[cur]);
                    cur = next[cur];
                }
                float area = Mathf.Abs(SignedArea(loop));
                if (loop.Count >= 3 && area > bestArea) { bestArea = area; best = loop; }
            }
            if (best == null || bestArea < 12f) return false;
            ring = Clean(best);
            if (SignedArea(ring) < 0f) ring.Reverse();   // counter-clockwise: outward is to the right of each edge
            return ring.Count >= 3;
        }

        private static bool Less(Vector2Int a, Vector2Int b) => a.x < b.x || (a.x == b.x && a.y < b.y);

        // Drop near-duplicate points and points on a straight run.
        private static List<Vector2> Clean(List<Vector2> pts)
        {
            var r = new List<Vector2>(pts);
            bool changed = true;
            while (changed && r.Count > 3)
            {
                changed = false;
                for (int i = 0; i < r.Count && r.Count > 3; i++)
                {
                    Vector2 a = r[(i - 1 + r.Count) % r.Count], b = r[i], c = r[(i + 1) % r.Count];
                    bool tiny = (b - a).magnitude < 0.6f;
                    bool straight = Vector2.Angle(b - a, c - b) < 4f;
                    if (tiny || straight) { r.RemoveAt(i); changed = true; i--; }
                }
            }
            return r;
        }

        // ------------------------------------------------------------------ the new building

        // Walls, a stone base band, a cornice and parapet round a flat roof, and a unit or two on top.
        private static void FlatRoof(MeshB mb, List<Vector2> ring, float h, string wall, string trim, bool civic, int seed)
        {
            mb.Walls(wall, ring, 0f, h);
            mb.Walls(trim, Offset(ring, 0.06f), 0f, 0.7f);

            List<Vector2> outer = Offset(ring, 0.2f), inner = Offset(ring, -0.35f);
            float top = h + (civic ? 0.9f : 0.6f);
            mb.Walls(trim, outer, h - 0.45f, top);
            if (InsetIsSound(ring, inner))
            {
                mb.Walls(trim, inner, h, top, outward: false);
                mb.Band(trim, outer, inner, top);
                mb.Cap("RoofFlat", inner, h);

                var rng = new System.Random(seed);
                int units = Mathf.Abs(SignedArea(inner)) < 400f ? 1 : 3;
                for (int u = 0; u < units; u++)
                {
                    for (int attempt = 0; attempt < 12; attempt++)
                    {
                        Bounds2(inner, out Vector2 lo, out Vector2 hi);
                        var c = new Vector2(Lerp(rng, lo.x, hi.x), Lerp(rng, lo.y, hi.y));
                        float sx = Lerp(rng, 2.5f, 5f), sz = Lerp(rng, 2f, 4f), r = Mathf.Max(sx, sz) + 1f;
                        if (!Inside(inner, c + new Vector2(r, r)) || !Inside(inner, c + new Vector2(-r, r)) ||
                            !Inside(inner, c + new Vector2(r, -r)) || !Inside(inner, c + new Vector2(-r, -r)) || !Inside(inner, c)) continue;
                        mb.Box("RoofFlat", c, sx, sz, h, h + Lerp(rng, 1.2f, 2.2f), 0f);
                        break;
                    }
                }
            }
            else
            {
                mb.Cap(trim, outer, top);   // too narrow for a parapet: a solid stone top
            }
        }

        // Walls to the eaves, a slate roof over the footprint's rectangle with eaves overhanging,
        // gable ends in the wall material, and a chimney.
        private static void Gable(MeshB mb, List<Vector2> ring, float eave, string wall, string trim)
        {
            mb.Walls(wall, ring, 0f, eave);
            mb.Walls(trim, Offset(ring, 0.06f), 0f, 0.6f);
            mb.Cap("RoofFlat", ring, eave - 0.05f);   // closes the top under the roof

            MinRect(ring, out Vector2 center, out Vector2 u0, out float halfLong, out float halfShort);
            Vector2 u1 = new Vector2(-u0.y, u0.x);
            const float over = 0.45f;
            float span = halfShort * 2f, rise = Mathf.Min(span * 0.42f, 5.5f);
            float ey = eave - over * rise / (span / 2f), top = eave + rise;
            Vector2 a = center - u0 * (halfLong + over) - u1 * (halfShort + over);
            Vector2 b = center + u0 * (halfLong + over) - u1 * (halfShort + over);
            Vector2 c = center + u0 * (halfLong + over) + u1 * (halfShort + over);
            Vector2 d = center - u0 * (halfLong + over) + u1 * (halfShort + over);
            Vector2 r0 = center - u0 * (halfLong + over), r1 = center + u0 * (halfLong + over);
            Vector3 up1 = new Vector3(-u1.x, 1f, -u1.y), up2 = new Vector3(u1.x, 1f, u1.y);
            mb.Quad("RoofSlate", P(a, ey), P(b, ey), P(r1, top), P(r0, top), up1);
            mb.Quad("RoofSlate", P(d, ey), P(c, ey), P(r1, top), P(r0, top), up2);
            mb.Quad("RoofSlate", P(a, ey), P(b, ey), P(r1, top), P(r0, top), -up2);   // undersides
            mb.Quad("RoofSlate", P(d, ey), P(c, ey), P(r1, top), P(r0, top), -up1);
            // Gable ends, on the rectangle's short sides.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 m = center + u0 * halfLong * side;
                Vector2 p = m - u1 * halfShort, q = m + u1 * halfShort;
                Vector2 n = u0 * side;
                mb.Tri(wall, P(p, eave), P(q, eave), P(m, top - 0.05f), new Vector3(n.x, 0f, n.y));
            }
            Vector2 ch = center - u0 * halfLong * 0.5f;
            mb.Box(trim, ch, 0.9f, 0.9f, eave, top + 1f, Mathf.Atan2(u0.y, u0.x));
        }

        private static void Windows(MeshB mb, List<Vector2> ring, float height, bool civic)
        {
            int floors = Mathf.Max(1, Mathf.RoundToInt(height / Floor));
            float fh = height / floors;
            float ww = civic ? 1.6f : 1.2f, wh = civic ? 2f : 1.7f, spacing = civic ? 3.4f : 3f;
            foreach (var (p0, _, t, len, n) in Edges(ring))
            {
                if (len < 2.6f) continue;
                int count = Mathf.Max(1, (int)((len - 1f) / spacing));
                float gap = len / count;
                Vector3 n3 = new Vector3(n.x, 0f, n.y);
                for (int f = 0; f < floors; f++)
                {
                    float sill = f * fh + (f > 0 ? 1f : 1.1f);
                    float top = Mathf.Min(sill + wh, (f + 1) * fh - 0.45f);
                    if (top - sill < 0.8f) continue;
                    for (int k = 0; k < count; k++)
                    {
                        Vector2 c = p0 + t * (gap * (k + 0.5f)) + n * 0.04f;
                        Vector2 a = c - t * ww / 2f, b = c + t * ww / 2f;
                        mb.Quad("Windows", P(a, sill), P(b, sill), P(b, top), P(a, top), n3);
                        if (civic)
                        {
                            Vector2 s0 = a - t * 0.1f + n * 0.06f, s1 = b + t * 0.1f + n * 0.06f;
                            mb.Quad("Limestone", P(s0, sill - 0.18f), P(s1, sill - 0.18f), P(s1, sill), P(s0, sill), n3);
                        }
                    }
                }
            }
        }

        // A stone frame, a glass door and steps, in the middle of the longest side.
        private static void Door(MeshB mb, List<Vector2> ring, string trim)
        {
            (Vector2 p0, Vector2 p1, Vector2 t, float len, Vector2 n) best = default;
            foreach (var e in Edges(ring)) if (e.len > best.len) best = e;
            if (best.len < 4f) return;
            Vector2 c = (best.p0 + best.p1) * 0.5f;
            Vector3 n3 = new Vector3(best.n.x, 0f, best.n.y);
            foreach (var (w, hgt, mat, off) in new[] { (3f, 3.2f, trim, 0.05f), (2f, 2.6f, "Windows", 0.08f) })
            {
                Vector2 a = c - best.t * w / 2f + best.n * off, b = c + best.t * w / 2f + best.n * off;
                mb.Quad(mat, P(a, 0.02f), P(b, 0.02f), P(b, hgt), P(a, hgt), n3);
            }
            var steps = new List<Vector2> { c - best.t * 2f, c + best.t * 2f, c + best.t * 2f + best.n * 1.4f, c - best.t * 2f + best.n * 1.4f };
            if (SignedArea(steps) < 0f) steps.Reverse();
            mb.Walls(trim, steps, 0f, 0.18f);
            mb.Cap(trim, steps, 0.18f);
        }

        // ------------------------------------------------------------------ geometry helpers

        private static Vector3 P(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // Each edge of a counter-clockwise ring with its direction, length and outward normal.
        private static IEnumerable<(Vector2 p0, Vector2 p1, Vector2 t, float len, Vector2 n)> Edges(List<Vector2> ring)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 p0 = ring[i], p1 = ring[(i + 1) % ring.Count], e = p1 - p0;
                float len = e.magnitude;
                if (len < 1e-4f) continue;
                Vector2 t = e / len;
                yield return (p0, p1, t, len, new Vector2(t.y, -t.x));
            }
        }

        private static float SignedArea(List<Vector2> r)
        {
            float a = 0f;
            for (int i = 0; i < r.Count; i++)
            {
                Vector2 p = r[i], q = r[(i + 1) % r.Count];
                a += p.x * q.y - q.x * p.y;
            }
            return a * 0.5f;
        }

        // Moves every edge of a counter-clockwise ring out by d (in for negative d), mitred corners.
        private static List<Vector2> Offset(List<Vector2> ring, float d)
        {
            int n = ring.Count;
            var outRing = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = ring[(i - 1 + n) % n], p = ring[i], next = ring[(i + 1) % n];
                Vector2 t0 = (p - prev).normalized, t1 = (next - p).normalized;
                Vector2 n0 = new Vector2(t0.y, -t0.x), n1 = new Vector2(t1.y, -t1.x);
                Vector2 m = (n0 + n1);
                if (m.sqrMagnitude < 1e-6f) m = n1;
                m.Normalize();
                float k = Mathf.Max(0.35f, Vector2.Dot(m, n1));
                outRing.Add(p + m * Mathf.Clamp(d / k, -3f * Mathf.Abs(d), 3f * Mathf.Abs(d)));
            }
            return outRing;
        }

        // An inset is usable if it kept its turn and every corner is still inside the footprint.
        private static bool InsetIsSound(List<Vector2> ring, List<Vector2> inner)
        {
            if (SignedArea(inner) < 4f) return false;
            foreach (var p in inner) if (!Inside(ring, p)) return false;
            return true;
        }

        private static bool Inside(List<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        private static void Bounds2(List<Vector2> r, out Vector2 lo, out Vector2 hi)
        {
            lo = new Vector2(float.MaxValue, float.MaxValue);
            hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in r) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
        }

        private static float Lerp(System.Random rng, float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        // Smallest rectangle round the footprint, lined up with one of its edges.
        private static void MinRect(List<Vector2> ring, out Vector2 center, out Vector2 axisLong, out float halfLong, out float halfShort)
        {
            float bestArea = float.MaxValue;
            center = Vector2.zero; axisLong = Vector2.right; halfLong = halfShort = 1f;
            foreach (var (_, _, t, _, n) in Edges(ring))
            {
                float minT = float.MaxValue, maxT = float.MinValue, minN = float.MaxValue, maxN = float.MinValue;
                foreach (var p in ring)
                {
                    float a = Vector2.Dot(p, t), b = Vector2.Dot(p, n);
                    minT = Mathf.Min(minT, a); maxT = Mathf.Max(maxT, a);
                    minN = Mathf.Min(minN, b); maxN = Mathf.Max(maxN, b);
                }
                float area = (maxT - minT) * (maxN - minN);
                if (area >= bestArea) continue;
                bestArea = area;
                center = t * (minT + maxT) * 0.5f + n * (minN + maxN) * 0.5f;
                float lt = (maxT - minT) * 0.5f, ln = (maxN - minN) * 0.5f;
                if (lt >= ln) { axisLong = t; halfLong = lt; halfShort = ln; }
                else { axisLong = n; halfLong = ln; halfShort = lt; }
            }
        }

        // ------------------------------------------------------------------ mesh writer (Tifa's MeshB)

        private class MeshB
        {
            private readonly List<Vector3> verts = new List<Vector3>();
            private readonly Dictionary<string, List<int>> subs = new Dictionary<string, List<int>>();
            private readonly List<string> order = new List<string>();

            public void Tri(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { Vector3 t = b; b = c; c = t; }
                if (!subs.TryGetValue(mat, out var list)) { list = subs[mat] = new List<int>(); order.Add(mat); }
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                list.Add(i); list.Add(i + 1); list.Add(i + 2);
            }

            public void Quad(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                Tri(mat, a, b, c, n);
                Tri(mat, a, c, d, n);
            }

            public void Walls(string mat, List<Vector2> ring, float y0, float y1, bool outward = true)
            {
                foreach (var (p0, p1, _, _, n) in Edges(ring))
                {
                    Vector3 n3 = outward ? new Vector3(n.x, 0f, n.y) : new Vector3(-n.x, 0f, -n.y);
                    Quad(mat, P(p0, y0), P(p1, y0), P(p1, y1), P(p0, y1), n3);
                }
            }

            // The flat top between two rings with matching corners (the parapet's cap).
            public void Band(string mat, List<Vector2> outer, List<Vector2> inner, float y)
            {
                for (int i = 0; i < outer.Count; i++)
                {
                    int j = (i + 1) % outer.Count;
                    Quad(mat, P(outer[i], y), P(outer[j], y), P(inner[j], y), P(inner[i], y), Vector3.up);
                }
            }

            // A flat polygon facing up (ear clipping; a fan if the outline is too odd to clip).
            public void Cap(string mat, List<Vector2> ring, float y)
            {
                var idx = new List<int>();
                for (int i = 0; i < ring.Count; i++) idx.Add(i);
                int guard = ring.Count * ring.Count;
                while (idx.Count > 3 && guard-- > 0)
                {
                    bool clipped = false;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        Vector2 a = ring[idx[(i - 1 + idx.Count) % idx.Count]], b = ring[idx[i]], c = ring[idx[(i + 1) % idx.Count]];
                        if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 0f) continue;   // reflex corner
                        bool empty = true;
                        foreach (int k in idx)
                        {
                            Vector2 p = ring[k];
                            if (p == a || p == b || p == c) continue;
                            if (InTri(p, a, b, c)) { empty = false; break; }
                        }
                        if (!empty) continue;
                        Tri(mat, P(a, y), P(b, y), P(c, y), Vector3.up);
                        idx.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                    if (!clipped) break;
                }
                for (int i = 1; i + 1 < idx.Count; i++)
                    Tri(mat, P(ring[idx[0]], y), P(ring[idx[i]], y), P(ring[idx[i + 1]], y), Vector3.up);
            }

            public void Box(string mat, Vector2 c, float sx, float sz, float y0, float y1, float yaw)
            {
                float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
                var pts = new List<Vector2>();
                foreach (var (x, z) in new[] { (-sx / 2, -sz / 2), (sx / 2, -sz / 2), (sx / 2, sz / 2), (-sx / 2, sz / 2) })
                    pts.Add(new Vector2(c.x + cs * x - sn * z, c.y + sn * x + cs * z));
                if (SignedArea(pts) < 0f) pts.Reverse();
                Walls(mat, pts, y0, y1);
                Cap(mat, pts, y1);
            }

            private static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            {
                float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
                float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
                return d1 >= 0f && d2 >= 0f && d3 >= 0f;
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name + " (Polished)", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(verts);
                mesh.subMeshCount = order.Count;
                for (int s = 0; s < order.Count; s++) mesh.SetTriangles(subs[order[s]], s);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                LightmapUVs.Generate(mesh);
                return mesh;
            }

            public Material[] Materials()
            {
                var mats = new Material[order.Count];
                for (int s = 0; s < order.Count; s++)
                    mats[s] = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{order[s]}.mat")
                              ?? AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Limestone.mat");
                return mats;
            }
        }

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace('/', '_');
        }

        private static void EnsureFolder(string folder)
        {
            string path = "";
            foreach (string part in folder.Split('/'))
            {
                string next = path.Length == 0 ? part : path + "/" + part;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(path, part);
                path = next;
            }
        }
    }
}
