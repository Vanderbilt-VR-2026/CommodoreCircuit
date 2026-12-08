using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Merge EBI Tower Into Its Building
    ///
    /// Makes the EBI tower part of the building it stands on: one object, one mesh (grouped by
    /// material, so it's still one renderer), where the building was, with its name. The building
    /// is switched back on if it was hidden, the separate "EBI Tower" object is removed, and the
    /// minimap is baked again (in a race scene) so the building is back on the map.
    ///
    /// Which building: select the tower and the building (two objects) and run it; with nothing
    /// selected it takes the building whose footprint the tower stands in (or the nearest one),
    /// hidden ones included. Undo (Cmd+Z) splits them again.
    ///
    /// First the tower is fitted to the building's real outline: the OpenStreetMap footprint has
    /// the tower in it as a run of 45-degree corners. A circle through those corners gives the
    /// tower's centre, size and turn, and it's set just outside the building's own walls there
    /// (no flicker where the two overlap). Last, the lighting is baked again: the scene's baked
    /// shadows belong to the old building shapes and land wrong on changed meshes.
    /// </summary>
    public static class EbiTowerMerger
    {
        private const string TowerName = "EBI Tower";
        private const string MeshDir = "Assets/CampusScenery/Meshes/Merged";
        private const string FootprintData = "Assets/CampusScenery/alumni_scenery.json";
        private const float TowerApothem = 4f;   // EbiTowerBuilder's shaft, centre to the middle of a face
        // Out past the outline by this fraction: the tower's walls sit just in front of the building's
        // own walls and windows there (about 9 cm), so the two never flicker against each other.
        private const float Clearance = 1.02f;
        private const string DefaultBuilding = "E. Bronson Ingram College";
        private const string MergedSuffix = " (with EBI Tower)";

        [System.Serializable] private class Sub { public string mat; public int[] tris; }
        [System.Serializable] private class Obj { public string name; public float[] verts; public Sub[] subs; }
        [System.Serializable] private class Data { public Obj[] objects; }

        [MenuItem("CommodoreCircuit/Environment/Merge EBI Tower Into Its Building")]
        private static void Merge()
        {
            // Start clean: anything a previous run merged the tower into gets its own mesh back.
            int undone = Unmerge();

            // Only a building counts as the target (the ground is easy to have selected by accident).
            GameObject building = Selection.gameObjects.FirstOrDefault(g => g && g.name != TowerName && IsBuilding(g))
                                  ?? FindInScene(DefaultBuilding);
            if (!building)
            {
                EditorUtility.DisplayDialog("Merge EBI Tower", "Couldn't tell which building the tower belongs to. Select the building, then run this again.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Merge EBI Tower",
                    $"Merge the tower into \"{building.name}\"?" + (undone > 0 ? $"\n({undone} earlier merge(s) were undone first.)" : ""), "Merge", "Cancel")) return;
            // Exactly one tower at the end: every loose tower object goes (duplicates from building it
            // more than once included), and a fresh one is built for the fit to put in place.
            int removed = RemoveLooseTowers();
            GameObject tower = EbiTowerBuilder.Create(building.transform.position);

            string fit = FitToOutline(tower, building);

            var bFilter = building.GetComponent<MeshFilter>();
            var bRenderer = building.GetComponent<MeshRenderer>();
            var tFilter = tower.GetComponent<MeshFilter>();
            var tRenderer = tower.GetComponent<MeshRenderer>();

            // Every (mesh, submesh) piece in the building's own space, gathered by material.
            Matrix4x4 towerToBuilding = building.transform.worldToLocalMatrix * tower.transform.localToWorldMatrix;
            var byMaterial = new Dictionary<Material, List<CombineInstance>>();
            var order = new List<Material>();
            void Add(Mesh mesh, Material[] mats, Matrix4x4 m)
            {
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    Material mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                    if (!mat) continue;   // an empty slot draws nothing anyway
                    if (!byMaterial.TryGetValue(mat, out var list)) { list = byMaterial[mat] = new List<CombineInstance>(); order.Add(mat); }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = m });
                }
            }
            Add(bFilter.sharedMesh, bRenderer.sharedMaterials, Matrix4x4.identity);
            // The tower bent so each of its corners lands on the matching corner of the outline.
            Mesh shaped = Warp(tFilter.sharedMesh, tower.transform.localToWorldMatrix, building.transform.worldToLocalMatrix);
            Add(shaped, tRenderer.sharedMaterials, Matrix4x4.identity);

            var perMaterial = new List<CombineInstance>();
            foreach (Material mat in order)
            {
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(byMaterial[mat].ToArray(), true, true);
                perMaterial.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            }
            var merged = new Mesh { name = building.name + MergedSuffix, indexFormat = IndexFormat.UInt32 };
            merged.CombineMeshes(perMaterial.ToArray(), false, false);
            merged.RecalculateBounds();
            LightmapUVs.Generate(merged);
            foreach (var c in perMaterial) Object.DestroyImmediate(c.mesh);
            Object.DestroyImmediate(shaped);

            EnsureFolder(MeshDir);
            string path = $"{MeshDir}/{Safe(building.name)} with EBI Tower.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(merged, path);

            Undo.RecordObjects(new Object[] { bFilter, bRenderer, building }, "Merge EBI Tower");
            bFilter.sharedMesh = merged;
            bRenderer.sharedMaterials = order.ToArray();
            bool wasHidden = !building.activeSelf;
            if (wasHidden) building.SetActive(true);
            Undo.DestroyObjectImmediate(tower);

            EditorSceneManager.MarkSceneDirty(building.scene);
            Selection.activeGameObject = building;
            AssetDatabase.SaveAssets();

            LightFromProbes(building);

            // The baked shadows were made for the old building shapes: bake them again, and only then
            // photograph the minimap (a photo taken mid-bake shows the old, smeared shadows).
            bool hasMinimap = Object.FindAnyObjectByType<Race.RaceTrack>() && Object.FindAnyObjectByType<Race.UI.RaceMinimap>(FindObjectsInactive.Include);
            bool lighting = Lightmapping.lightingDataAsset != null && Lightmapping.BakeAsync();
            bool baked = false;
            if (lighting && hasMinimap) MinimapAfterBake();
            else if (hasMinimap) baked = EditorApplication.ExecuteMenuItem("CommodoreCircuit/Race/Bake Minimap Image");
            EditorUtility.DisplayDialog("Merge EBI Tower",
                $"\"{building.name}\" now includes the EBI tower{(wasHidden ? " and is switched back on" : "")}.\n{fit}" +
                (undone + removed > 0 ? $"\nCleared up first: {undone} earlier merge(s) undone, {removed} loose tower object(s) removed." : "") +
                (baked ? "\nThe minimap was baked again." : "") +
                (lighting ? "\n\nThe lighting is baking now (progress bar at the bottom right)" + (hasMinimap ? "; the minimap is photographed again when it's done" : "") + ". When it finishes, save the scene (Cmd+S)."
                          : "\n\nSave the scene (Cmd+S)."), "OK");
        }

        // ------------------------------------------------------------------ lighting

        /// <summary>
        /// CommodoreCircuit > Environment > Fix EBI Roof Lighting: lights EBI from probes, bakes the
        /// lighting and then the minimap. For when the roof looks blotchy without merging again.
        /// </summary>
        [MenuItem("CommodoreCircuit/Environment/Fix EBI Roof Lighting")]
        private static void FixLighting()
        {
            GameObject building = FindInScene(DefaultBuilding);
            if (!building) { EditorUtility.DisplayDialog("EBI lighting", $"No \"{DefaultBuilding}\" in the open scene.", "OK"); return; }
            LightFromProbes(building);
            EditorSceneManager.MarkSceneDirty(building.scene);
            bool lighting = Lightmapping.BakeAsync();
            if (lighting) MinimapAfterBake();
            EditorUtility.DisplayDialog("EBI lighting",
                "EBI is now lit by light probes above its roof (smooth, no blotches)." +
                (lighting ? "\nThe lighting is baking (bottom right); the minimap is photographed again when it's done. Then save the scene (Cmd+S)." : "\nBake the lighting, then save."), "OK");
        }

        // EBI merged with its tower is thousands of small pieces (windows, quoins, sills), so in the
        // lightmap its huge flat roof gets squeezed into a sliver: few shadow pixels for ~7,000 m2,
        // which reads as blotches and smears from above. Lit by light probes instead, it gets smooth
        // sunlight (still casting its baked shadow on the ground). The scene's only probes are inside
        // Rand, so a small cluster goes in the open air just above EBI's roof, and EBI samples there.
        private static void LightFromProbes(GameObject building)
        {
            var mr = building.GetComponent<MeshRenderer>();
            if (!mr) return;
            Bounds b = mr.bounds;
            const string ProbeName = "EBI Light Probes";
            Transform old = building.transform.Find(ProbeName);
            if (old) Undo.DestroyObjectImmediate(old.gameObject);

            // Over the middle of the roof, a few metres up: clear sky, away from the tower.
            float roof = building.transform.position.y + 16f;
            var anchor = new GameObject(ProbeName);
            Undo.RegisterCreatedObjectUndo(anchor, "Light EBI From Probes");
            anchor.transform.SetParent(building.transform, false);
            anchor.transform.position = new Vector3(b.center.x, roof + 5f, b.center.z);
            var group = anchor.AddComponent<LightProbeGroup>();
            var probes = new List<Vector3>();
            foreach (float x in new[] { -12f, 0f, 12f })
                foreach (float z in new[] { -12f, 0f, 12f })
                    foreach (float y in new[] { -3f, 4f })
                        probes.Add(new Vector3(x, y, z));
            group.probePositions = probes.ToArray();

            Undo.RecordObject(mr, "Light EBI From Probes");
            mr.receiveGI = ReceiveGI.LightProbes;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            mr.probeAnchor = anchor.transform;
        }

        // Photograph the minimap once the lighting bake that was just started has finished.
        private static void MinimapAfterBake()
        {
            void Done()
            {
                Lightmapping.bakeCompleted -= Done;
                EditorApplication.ExecuteMenuItem("CommodoreCircuit/Race/Bake Minimap Image");
            }
            Lightmapping.bakeCompleted += Done;
        }

        // ------------------------------------------------------------------ undoing earlier merges

        // Every object in the scene showing a merged mesh gets its original mesh back, and only its
        // own materials (the merged list starts with them). Returns how many were put back.
        private static int Unmerge()
        {
            int count = 0;
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                // Recognised by where it's saved: Unity renames a mesh after its asset file when it's
                // saved, so the name set at merge time doesn't survive.
                if (!mesh || !AssetDatabase.GetAssetPath(mesh).StartsWith(MeshDir + "/")) continue;
                Mesh original = OriginalMesh(mf.gameObject.name);
                var mr = mf.GetComponent<MeshRenderer>();
                if (!original || !mr)
                {
                    Debug.LogWarning($"[EBI] \"{mf.gameObject.name}\" still has a tower merged in, and its original mesh wasn't found. Select it and Cmd+Z, or re-run its builder.", mf.gameObject);
                    continue;
                }
                Undo.RecordObjects(new Object[] { mf, mr }, "Merge EBI Tower");
                mf.sharedMesh = original;
                mr.sharedMaterials = mr.sharedMaterials.Take(original.subMeshCount).ToArray();
                count++;
            }
            return count;
        }

        // The mesh an object had before merging: its polished building, else its scenery mesh.
        private static Mesh OriginalMesh(string name)
        {
            foreach (string dir in new[] { "Assets/CampusScenery/Meshes/BuildingsPolished", "Assets/CampusScenery/Meshes/Buildings", "Assets/CampusScenery/Meshes" })
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{dir}/{Safe(name)}.asset");
                if (mesh) return mesh;
            }
            return null;
        }

        // Deletes every "EBI Tower" object in the scene ("EBI Tower (1)" and the like too).
        private static int RemoveLooseTowers()
        {
            int count = 0;
            var scene = EditorSceneManager.GetActiveScene();
            var doomed = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    if (tr.name == TowerName || tr.name.StartsWith(TowerName + " (")) doomed.Add(tr.gameObject);
            foreach (var go in doomed)
                if (go) { Undo.DestroyObjectImmediate(go); count++; }
            return count;
        }

        private static bool IsBuilding(GameObject g) => g.GetComponent<MeshFilter>() && g.transform.parent && g.transform.parent.name == "Buildings";

        // ------------------------------------------------------------------ fitting the outline

        // Moves, turns and sizes the tower onto the octagon in the building's footprint.
        private static string FitToOutline(GameObject tower, GameObject building)
        {
            fitCorners.Clear();   // no warp unless this fit succeeds
            List<Vector2> ring = Footprint(building);
            if (ring == null) return "(Its footprint wasn't found, so the tower stays where you put it.)";

            // Runs of corners that turn 25-65 degrees between short sides: an octagon or round tower.
            int n = ring.Count;
            var arc = new List<Vector2>();
            List<Vector2> best = null;
            float bestDist = float.MaxValue;
            Vector2 towerAt = new Vector2(tower.transform.position.x, tower.transform.position.z);
            float runSign = 0f;
            for (int k = 0; k <= n; k++)
            {
                int i = k % n;
                Vector2 a = ring[(i - 1 + n) % n], b = ring[i], c = ring[(i + 1) % n];
                float signed = Vector2.SignedAngle(b - a, c - b), turn = Mathf.Abs(signed);
                // All one way round: where the tower meets the building's wall the corner turns back.
                bool round = turn > 25f && turn < 65f && (b - a).magnitude < 7f && (c - b).magnitude < 7f &&
                             (arc.Count == 0 || Mathf.Sign(signed) == runSign);
                if (round && k < n) { if (arc.Count == 0) { arc.Add(a); runSign = Mathf.Sign(signed); } arc.Add(b); continue; }
                if (arc.Count >= 3)
                {
                    arc.Add(ring[i]);
                    Vector2 mid = Vector2.zero;
                    foreach (var p in arc) mid += p;
                    float d = (mid / arc.Count - towerAt).magnitude;
                    if (d < bestDist) { bestDist = d; best = new List<Vector2>(arc); }
                }
                arc.Clear();
            }
            if (best == null || !FitCircle(best, out Vector2 center, out float radius) || radius < 2f || radius > 15f)
                return "(No round tower in its footprint, so the tower stays where you put it.)";

            // Turn: the tower's corners sit at 22.5 + 45k degrees (clockwise from north); match the outline's.
            float sx = 0f, sy = 0f;
            foreach (var p in best)
            {
                float a = Mathf.Atan2(p.x - center.x, p.y - center.y) * Mathf.Rad2Deg;
                float off = (a - 22.5f) * 8f * Mathf.Deg2Rad;   // 45-degree symmetry, averaged on a circle
                sx += Mathf.Cos(off); sy += Mathf.Sin(off);
            }
            float yaw = Mathf.Atan2(sy, sx) * Mathf.Rad2Deg / 8f;
            float scale = radius * Mathf.Cos(22.5f * Mathf.Deg2Rad) / TowerApothem * Clearance;

            Undo.RecordObject(tower.transform, "Fit EBI Tower");
            // On the building's own floor, whatever the tower was standing on before.
            tower.transform.position = new Vector3(center.x, building.transform.position.y, center.y);
            tower.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            tower.transform.localScale = new Vector3(scale, 1f, scale);   // height stays the real tower's
            // Per-corner corrections for the warp: where each outline corner really is, compared with
            // the regular octagon's matching corner (angle offset, and radius as a factor).
            fitCenter = center;
            fitCorners.Clear();
            foreach (var p in best)
            {
                float a = Mathf.Atan2(p.x - center.x, p.y - center.y) * Mathf.Rad2Deg;
                int k = Mathf.RoundToInt((a - 22.5f - yaw) / 45f);
                float regular = 22.5f + yaw + 45f * k;
                fitCorners[k] = (Mathf.DeltaAngle(regular, a), (p - center).magnitude / radius);
            }
            fitYaw = yaw;
            return $"The tower was fitted to the outline: centre {center.x:0.00}, {center.y:0.00}, {radius * 2f:0.0} m across, turned {yaw:0.0} degrees, " +
                   $"each of its {fitCorners.Count} outside corners on the outline's.";
        }

        // Fit results for Warp (set by FitToOutline).
        private static Vector2 fitCenter;
        private static float fitYaw;
        private static readonly Dictionary<int, (float angle, float radius)> fitCorners = new Dictionary<int, (float, float)>();

        // A copy of the tower mesh in the building's space, each vertex turned and pushed about the
        // tower's axis by the corrections of the two corners either side of it (blended by angle),
        // so the regular octagon takes the outline's exact shape. Corners with no outline corner
        // (inside the building) stay regular.
        private static Mesh Warp(Mesh source, Matrix4x4 towerToWorld, Matrix4x4 worldToBuilding)
        {
            Vector3[] v = source.vertices;
            var outV = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 w = towerToWorld.MultiplyPoint3x4(v[i]);
                Vector2 d = new Vector2(w.x - fitCenter.x, w.z - fitCenter.y);
                if (fitCorners.Count > 0 && d.sqrMagnitude > 1e-6f)
                {
                    float a = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                    float s = (a - 22.5f - fitYaw) / 45f;   // corner index, fractional
                    int k0 = Mathf.FloorToInt(s);
                    float f = s - k0;
                    (float angle, float radius) c0 = Correction(k0), c1 = Correction(k0 + 1);
                    float turn = Mathf.Lerp(c0.angle, c1.angle, f), scale = Mathf.Lerp(c0.radius, c1.radius, f);
                    float na = (a + turn) * Mathf.Deg2Rad, r = d.magnitude * scale;
                    w = new Vector3(fitCenter.x + Mathf.Sin(na) * r, w.y, fitCenter.y + Mathf.Cos(na) * r);
                }
                outV[i] = worldToBuilding.MultiplyPoint3x4(w);
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.vertices = outV;
            mesh.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++) mesh.SetTriangles(source.GetTriangles(s), s);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static (float angle, float radius) Correction(int k)
        {
            // Corner indices wrap every 8; an unmatched corner keeps the regular shape.
            foreach (var pair in fitCorners)
                if (((pair.Key - k) % 8 + 8) % 8 == 0) return pair.Value;
            return (0f, 1f);
        }

        // The building's footprint in world x/z: the outline of the roof cap in the scenery data
        // (the mesh may have been changed since, e.g. by Polish Alumni Lawn Buildings).
        private static List<Vector2> Footprint(GameObject building)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(FootprintData);
            Obj o = json ? JsonUtility.FromJson<Data>(json.text).objects?.FirstOrDefault(x => x.name == building.name) : null;
            Sub roof = o?.subs?.FirstOrDefault(s => s.mat == "RoofFlat");
            if (roof == null) return null;

            var pos = new Dictionary<Vector2Int, Vector2>();
            var count = new Dictionary<(Vector2Int, Vector2Int), int>();
            var directed = new List<(Vector2Int, Vector2Int)>();
            Vector2Int Key(int i)
            {
                Vector3 w = building.transform.TransformPoint(new Vector3(o.verts[i * 3], o.verts[i * 3 + 1], o.verts[i * 3 + 2]));
                var k = new Vector2Int(Mathf.RoundToInt(w.x * 100f), Mathf.RoundToInt(w.z * 100f));
                pos[k] = new Vector2(w.x, w.z);
                return k;
            }
            for (int i = 0; i + 2 < roof.tris.Length; i += 3)
            {
                var k = new[] { Key(roof.tris[i]), Key(roof.tris[i + 1]), Key(roof.tris[i + 2]) };
                for (int e = 0; e < 3; e++)
                {
                    var a = k[e]; var b = k[(e + 1) % 3];
                    var und = a.x < b.x || (a.x == b.x && a.y < b.y) ? (a, b) : (b, a);
                    count[und] = count.TryGetValue(und, out int c) ? c + 1 : 1;
                    directed.Add((a, b));
                }
            }
            var next = new Dictionary<Vector2Int, Vector2Int>();
            foreach (var (a, b) in directed)
            {
                var und = a.x < b.x || (a.x == b.x && a.y < b.y) ? (a, b) : (b, a);
                if (count[und] == 1) next[a] = b;
            }
            List<Vector2> bestLoop = null;
            var seen = new HashSet<Vector2Int>();
            foreach (var start in next.Keys)
            {
                if (seen.Contains(start)) continue;
                var loop = new List<Vector2>();
                for (var cur = start; !seen.Contains(cur) && next.ContainsKey(cur); cur = next[cur]) { seen.Add(cur); loop.Add(pos[cur]); }
                if (bestLoop == null || loop.Count > bestLoop.Count) bestLoop = loop;
            }
            return bestLoop != null && bestLoop.Count >= 3 ? bestLoop : null;
        }

        // Least-squares circle through points (Kasa's method).
        private static bool FitCircle(List<Vector2> pts, out Vector2 center, out float radius)
        {
            Vector2 m = Vector2.zero;
            foreach (var p in pts) m += p;
            m /= pts.Count;
            float suu = 0, svv = 0, suv = 0, suuu = 0, svvv = 0, suvv = 0, svuu = 0;
            foreach (var p in pts)
            {
                float u = p.x - m.x, v = p.y - m.y;
                suu += u * u; svv += v * v; suv += u * v;
                suuu += u * u * u; svvv += v * v * v; suvv += u * v * v; svuu += v * u * u;
            }
            float det = suu * svv - suv * suv;
            center = m;
            radius = 0f;
            if (Mathf.Abs(det) < 1e-6f) return false;
            float bu = (suuu + suvv) * 0.5f, bv = (svvv + svuu) * 0.5f;
            float uc = (bu * svv - suv * bv) / det, vc = (suu * bv - suv * bu) / det;
            center = m + new Vector2(uc, vc);
            radius = Mathf.Sqrt(uc * uc + vc * vc + (suu + svv) / pts.Count);
            return true;
        }

        // ------------------------------------------------------------------ finding the building

        // The building the tower stands in: footprint (bounds) containing the tower's base,
        // else the nearest. Looks through every "Buildings" folder, hidden buildings included.
        private static GameObject FindBuilding(GameObject tower)
        {
            Vector3 p = tower.transform.position;
            GameObject best = null;
            float bestScore = float.MaxValue;
            foreach (var root in tower.scene.GetRootGameObjects())
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                GameObject go = mf.gameObject;
                if (go == tower || !mf.sharedMesh || !go.transform.parent || go.transform.parent.name != "Buildings") continue;
                Bounds b = WorldBounds(mf);
                var flat = new Vector2(Mathf.Max(0f, Mathf.Abs(p.x - b.center.x) - b.extents.x), Mathf.Max(0f, Mathf.Abs(p.z - b.center.z) - b.extents.z));
                // Inside (distance 0): prefer the smaller building, it's the more specific match.
                float score = flat.magnitude * 1000f + b.size.x * b.size.z * 0.001f;
                if (score < bestScore) { bestScore = score; best = go; }
            }
            return bestScore < 25f * 1000f ? best : null;   // nothing within 25 m: don't guess
        }

        private static Bounds WorldBounds(MeshFilter mf)
        {
            Bounds lb = mf.sharedMesh.bounds;
            var b = new Bounds(mf.transform.TransformPoint(lb.center), Vector3.zero);
            for (int k = 0; k < 8; k++)
                b.Encapsulate(mf.transform.TransformPoint(lb.center + Vector3.Scale(lb.extents,
                    new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))));
            return b;
        }

        private static GameObject FindInScene(string name)
        {
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            return null;
        }

        private static string Safe(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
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
