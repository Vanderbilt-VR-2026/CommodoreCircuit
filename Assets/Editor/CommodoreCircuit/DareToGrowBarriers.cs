using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CommodoreCircuit.Scooter;
using Object = UnityEngine.Object;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// Swaps the plain concrete barriers on the Alumni Lawn track for "Dare to Grow" ones,
    /// like the construction on campus. The whole track gets the white water barrier base;
    /// the stretches listed below also get the black privacy fence and banners on top.
    ///
    ///   CommodoreCircuit > Barriers > Apply Dare To Grow Barriers             (fence on the stretches below)
    ///   CommodoreCircuit > Barriers > Apply Dare To Grow Barriers Everywhere  (fence on every track wall)
    ///   CommodoreCircuit > Barriers > Remove Dare To Grow Barriers            (all plain again)
    ///
    /// Only the look changes. The barrier colliders are untouched, so driving is the same.
    /// The plain barrier visuals are switched off, not deleted.
    /// Running it again rebuilds from scratch, so it is safe to re-run, and you
    /// must re-run it after "Build Barriers" on a path (that brings the plain visuals back).
    ///
    /// To change where the fence goes, edit the Stretches list below (segment numbers are
    /// the Barrier_### children under each path's "__Built Barriers").
    /// Source art: ArtSource/ConstructionBarrier/DareToGrowBarrier.blend
    /// </summary>
    public static class DareToGrowBarriers
    {
        private struct Stretch
        {
            public string path; public int first; public int last; public string note;
            public Stretch(string p, int f, int l, string n) { path = p; first = f; last = l; note = n; }
        }

        private static readonly Stretch[] Stretches =
        {
            new Stretch("Alumni Track/Barriers/Barrier Right", 67, 76, "west corner, outside"),
            new Stretch("Alumni Track/Barriers/Barrier Right", 90, 98, "south corner, outside"),
        };

        // Section order along a stretch: mostly plain mesh with a banner every few panels.
        private static readonly string[] Pattern = { "Plain", "DareToGrow", "Plain", "Plain", "AnchorAlerts", "Plain", "DareToGrow", "Plain" };

        private const string RootName = "Dare To Grow Barriers";
        private const string ScenePath = "Assets/Scenes/Alumni Lawn Scenery.unity";
        private const string FbxPath = "Assets/CommodoreCircuit/Environment/Models/DareToGrowBarrier.fbx";
        private const string TexPath = "Assets/CommodoreCircuit/Environment/Models/textures/DareToGrow_Banners.png";
        private const string MatDir = "Assets/CommodoreCircuit/Environment/Materials";
        private const string RoutePath = "Assets/CampusTrack/alumni_track_route.json";
        private const string BaseMeshPath = "Assets/CommodoreCircuit/Environment/Models/DTG_BarrierBase.asset";
        private const string BaseNote = "base only";
        private const float ModuleLength = 3f;

        [Serializable] private class Route { public float[] centerline; }

        [MenuItem("CommodoreCircuit/Barriers/Apply Dare To Grow Barriers")]
        public static void Apply()
        {
            if (OpenTrackScene()) Build(Stretches);
        }

        [MenuItem("CommodoreCircuit/Barriers/Apply Dare To Grow Barriers Everywhere")]
        public static void ApplyEverywhere()
        {
            if (OpenTrackScene()) Build(EveryStretch());
        }

        [MenuItem("CommodoreCircuit/Barriers/Remove Dare To Grow Barriers")]
        public static void Remove()
        {
            if (!OpenTrackScene()) return;
            Clear();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Dare To Grow: removed the fencing and restored the plain barriers. Scene saved.");
        }

        private static bool OpenTrackScene()
        {
            if (EditorSceneManager.GetActiveScene().path == ScenePath) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            return true;
        }

        /// <summary>Every unbroken run of visible barrier on every barrier path in the scene.</summary>
        private static Stretch[] EveryStretch()
        {
            var all = new List<Stretch>();
            foreach (BarrierPath path in Object.FindObjectsByType<BarrierPath>(FindObjectsSortMode.None))
            {
                Transform built = path.transform.Find(BarrierPath.BuiltChildName);
                if (built == null || !path.showVisibleBarrier) continue;
                string full = HierarchyPath(path.transform);
                int first = -1;
                for (int i = 0; i <= path.SegmentCount; i++)
                {
                    bool has = i < path.SegmentCount && built.Find($"Barrier_{i:000}/Visible") != null;
                    if (has && first < 0) first = i;
                    else if (!has && first >= 0)
                    {
                        all.Add(new Stretch(full, first, i - 1, "whole track"));
                        first = -1;
                    }
                }
            }
            return all.ToArray();
        }

        private static string HierarchyPath(Transform t) =>
            t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;

        /// <summary>Deletes any fencing and switches every plain barrier visual back on.</summary>
        private static void Clear()
        {
            GameObject old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            foreach (BarrierPath path in Object.FindObjectsByType<BarrierPath>(FindObjectsSortMode.None))
            {
                Transform built = path.transform.Find(BarrierPath.BuiltChildName);
                if (built == null) continue;
                foreach (Transform segment in built)
                {
                    Transform vis = segment.Find("Visible");
                    if (vis == null || vis.gameObject.activeSelf) continue;
                    Undo.RecordObject(vis.gameObject, "Show plain barrier");
                    vis.gameObject.SetActive(true);
                }
            }
        }

        private static void Build(Stretch[] stretches)
        {
            var meshes = LoadMeshes();
            if (meshes == null) return;
            Material[] mats = Materials();
            List<Vector3> center = Centerline();

            Mesh baseMesh = BaseMesh(meshes["Plain"], MaterialsFor("Plain", meshes["Plain"], mats));

            Clear();
            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Dare To Grow barriers");
            GameObject track = GameObject.Find("Alumni Track");
            if (track != null) root.transform.SetParent(track.transform, false);

            int placed = 0, hidden = 0;
            foreach (Stretch s in WholeTrack(stretches))
            {
                bool fenced = s.note != BaseNote;
                GameObject pgo = GameObject.Find(s.path);
                BarrierPath path = pgo != null ? pgo.GetComponent<BarrierPath>() : null;
                if (path == null) { Debug.LogWarning($"Dare To Grow: no barrier path at '{s.path}'"); continue; }
                Transform built = path.transform.Find(BarrierPath.BuiltChildName);

                // Polyline of the stretch, and hide the plain barrier visuals on it.
                var pts = new List<Vector3>();
                for (int i = s.first; i <= s.last + 1; i++) pts.Add(path.WorldPoint(i % path.points.Count));
                for (int i = s.first; i <= s.last; i++)
                {
                    Transform vis = built != null ? built.Find($"Barrier_{i:000}/Visible") : null;
                    if (vis != null && vis.gameObject.activeSelf)
                    {
                        Undo.RecordObject(vis.gameObject, "Hide plain barrier");
                        vis.gameObject.SetActive(false); hidden++;
                    }
                }

                var group = new GameObject($"{path.name} {s.first}-{s.last} ({s.note})");
                group.transform.SetParent(root.transform, true);

                float total = 0f;
                var cum = new List<float> { 0f };
                for (int i = 1; i < pts.Count; i++) { total += Flat(pts[i] - pts[i - 1]).magnitude; cum.Add(total); }
                int n = Mathf.Max(1, Mathf.RoundToInt(total / ModuleLength));
                float len = total / n;

                for (int k = 0; k < n; k++)
                {
                    Vector3 a = At(pts, cum, k * len), b = At(pts, cum, (k + 1) * len);
                    Vector3 mid = (a + b) * 0.5f;
                    Vector3 tangent = Flat(b - a).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, tangent);
                    Vector3 toTrack = Flat(Nearest(center, mid) - mid);
                    Vector3 front = Vector3.Dot(side, toTrack) >= 0 ? side : -side;

                    // Base-only sections are placed like a plain one, then drawn without the fence.
                    string variant = fenced ? Pattern[k % Pattern.Length] : "Plain";
                    Mesh mesh = meshes[variant];
                    var go = new GameObject($"DTG_{(fenced ? variant : "Base")}_{k:00}");
                    go.transform.SetParent(group.transform, true);
                    go.transform.position = new Vector3(mid.x, Mathf.Min(a.y, b.y), mid.z);
                    go.transform.rotation = Quaternion.LookRotation(front, Vector3.up) * MeshBasis(mesh, out float meshLen);
                    // Stretch along the mesh's length axis so the sections meet exactly.
                    Vector3 sc = Vector3.one;
                    if (LengthAxisIsX(mesh)) sc.x = len / meshLen; else sc.z = len / meshLen;
                    go.transform.localScale = sc;
                    go.AddComponent<MeshFilter>().sharedMesh = fenced ? mesh : baseMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = MaterialsFor(variant, mesh, mats);
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    placed++;
                }
            }

            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
            Debug.Log($"Dare To Grow: placed {placed} barrier sections, hid {hidden} plain barrier pieces. Scene saved.");
            Capture(root);
        }

        /// <summary>Splits every barrier path into runs that get the fence and runs that only get the base.</summary>
        private static List<Stretch> WholeTrack(Stretch[] fenced)
        {
            var runs = new List<Stretch>();
            foreach (Stretch whole in EveryStretch())
            {
                int start = whole.first;
                string note = NoteAt(fenced, whole.path, start);
                for (int i = whole.first + 1; i <= whole.last + 1; i++)
                {
                    string next = i <= whole.last ? NoteAt(fenced, whole.path, i) : null;
                    if (next == note) continue;
                    runs.Add(new Stretch(whole.path, start, i - 1, note));
                    start = i;
                    note = next;
                }
            }
            return runs;
        }

        private static string NoteAt(Stretch[] fenced, string path, int segment)
        {
            foreach (Stretch s in fenced)
                if (s.path == path && segment >= s.first && segment <= s.last) return s.note;
            return BaseNote;
        }

        // ------------------------------------------------------------------ geometry helpers

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private static Vector3 At(List<Vector3> pts, List<float> cum, float d)
        {
            for (int i = 1; i < pts.Count; i++)
                if (d <= cum[i] || i == pts.Count - 1)
                {
                    float seg = Mathf.Max(1e-4f, cum[i] - cum[i - 1]);
                    return Vector3.Lerp(pts[i - 1], pts[i], Mathf.Clamp01((d - cum[i - 1]) / seg));
                }
            return pts[pts.Count - 1];
        }

        private static Vector3 Nearest(List<Vector3> c, Vector3 p)
        {
            Vector3 best = p; float bd = float.MaxValue;
            for (int i = 0; i < c.Count; i++)
            {
                Vector3 a = c[i], b = c[(i + 1) % c.Count];
                Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                Vector3 q = a + ab * t; float d = (Flat(q - p)).sqrMagnitude;
                if (d < bd) { bd = d; best = q; }
            }
            return best;
        }

        private static List<Vector3> Centerline()
        {
            var list = new List<Vector3>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(RoutePath);
            if (ta == null) return list;
            Route r = JsonUtility.FromJson<Route>(ta.text);
            for (int i = 0; i + 1 < r.centerline.Length; i += 2) list.Add(new Vector3(r.centerline[i], 0f, r.centerline[i + 1]));
            return list;
        }

        private static bool LengthAxisIsX(Mesh m) => m.bounds.size.x >= m.bounds.size.z;

        /// <summary>Rotation that turns the mesh so its banner side faces local +Z.</summary>
        private static Quaternion MeshBasis(Mesh m, out float length)
        {
            bool alongX = LengthAxisIsX(m);
            length = alongX ? m.bounds.size.x : m.bounds.size.z;
            // The white barriers (submesh 0) sit on the banner side of the fence line.
            Vector3 c = m.GetSubMesh(0).bounds.center - m.bounds.center;
            Vector3 meshFront = alongX ? new Vector3(0, 0, Mathf.Sign(c.z)) : new Vector3(Mathf.Sign(c.x), 0, 0);
            return Quaternion.Inverse(Quaternion.LookRotation(meshFront, Vector3.up));
        }

        // ------------------------------------------------------------------ assets

        private static Dictionary<string, Mesh> LoadMeshes()
        {
            var d = new Dictionary<string, Mesh>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
                if (o is Mesh m && m.name.StartsWith("DTG_Barrier_")) d[m.name.Substring("DTG_Barrier_".Length)] = m;
            foreach (string v in new[] { "Plain", "DareToGrow", "AnchorAlerts" })
                if (!d.ContainsKey(v))
                {
                    EditorUtility.DisplayDialog("Dare To Grow", $"Couldn't find mesh DTG_Barrier_{v} in {FbxPath}.", "OK");
                    return null;
                }
            return d;
        }

        /// <summary>
        /// The fence section with everything above the white barrier cut off. Keeps the same
        /// submeshes, so it uses the same materials, and the dark slots in the barrier stay.
        /// </summary>
        private static Mesh BaseMesh(Mesh full, Material[] use)
        {
            int plastic = Mathf.Max(0, Array.FindIndex(use, m => m.name == "DTG_BarrierPlastic"));
            float top = full.GetSubMesh(plastic).bounds.max.y + 0.01f;
            Vector3[] verts = full.vertices;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(BaseMeshPath);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            EditorUtility.CopySerialized(full, mesh);
            mesh.name = "DTG_BarrierBase";

            for (int sub = 0; sub < full.subMeshCount; sub++)
            {
                int[] tris = full.GetTriangles(sub);
                var keep = new List<int>();
                bool metal = use[sub].name == "DTG_FenceMetal";
                for (int t = 0; t < tris.Length && !metal; t += 3)
                    if (verts[tris[t]].y <= top && verts[tris[t + 1]].y <= top && verts[tris[t + 2]].y <= top)
                        keep.AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
                mesh.SetTriangles(keep, sub, false);
            }
            mesh.RecalculateBounds();

            if (isNew) AssetDatabase.CreateAsset(mesh, BaseMeshPath);
            else EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        /// <summary>
        /// Matches each submesh to our material by the material name the FBX carries
        /// (submesh order in the FBX follows first use, not the Blender slot order).
        /// </summary>
        private static Material[] MaterialsFor(string variant, Mesh mesh, Material[] mats)
        {
            var use = new Material[mesh.subMeshCount];
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            Transform child = model != null ? model.transform.Find("DTG_Barrier_" + variant) : null;
            Material[] src = child != null ? child.GetComponent<MeshRenderer>()?.sharedMaterials : null;
            for (int i = 0; i < use.Length; i++)
            {
                string n = src != null && i < src.Length && src[i] != null ? src[i].name : "";
                foreach (Material m in mats)
                    if (n.StartsWith(m.name)) { use[i] = m; break; }
                if (use[i] == null) use[i] = mats[Mathf.Min(i, mats.Length - 1)];
            }
            return use;
        }

        private static Material[] Materials()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            var ti = AssetImporter.GetAtPath(TexPath) as TextureImporter;
            if (ti != null && (ti.maxTextureSize != 1024 || ti.mipmapEnabled == false))
            {
                ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.anisoLevel = 4; ti.SaveAndReimport();
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            }
            return new[]
            {
                Mat("DTG_BarrierPlastic", new Color(0.86f, 0.86f, 0.83f), 0.25f, 0f, null),
                Mat("DTG_FenceMetal", new Color(0.66f, 0.68f, 0.69f), 0.55f, 0.8f, null),
                Mat("DTG_PrivacyMesh", new Color(0.05f, 0.05f, 0.055f), 0.08f, 0f, null),
                Mat("DTG_Banner", Color.white, 0.15f, 0f, tex),
            };
        }

        private static Material Mat(string name, Color c, float smooth, float metal, Texture2D tex)
        {
            string p = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null) return m;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(sh) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (tex != null) { m.mainTexture = tex; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex); }
            m.enableInstancing = true;
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/CommodoreCircuit/Environment", "Materials");
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        // ------------------------------------------------------------------ preview captures

        /// <summary>Saves rider-height views of each fenced stretch to .utmp/dtg_views (git-ignored).</summary>
        [MenuItem("CommodoreCircuit/Debug/Capture Dare To Grow Views")]
        private static void CaptureMenu()
        {
            GameObject root = GameObject.Find(RootName);
            if (root != null) Capture(root);
        }

        private static void Capture(GameObject root)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../.utmp/dtg_views"));
            Directory.CreateDirectory(dir);
            var go = new GameObject("__CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            Camera cam = go.AddComponent<Camera>();
            cam.farClipPlane = 2000f; cam.fieldOfView = 70f; cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            int shot = 0;
            List<Vector3> center = Centerline();
            try
            {
                foreach (Transform group in root.transform)
                {
                    int n = group.childCount;
                    if (n == 0 || group.name.Contains(BaseNote)) continue;
                    Transform first = group.GetChild(0), mid = group.GetChild(n / 2), last = group.GetChild(n - 1);
                    Vector3 along = Flat(last.position - first.position).normalized;
                    Vector3 front = Flat(Nearest(center, mid.position) - mid.position).normalized; // toward the track
                    // 1) rider view looking down the stretch, 2) closer view of the middle panels
                    Vector3 eye1 = first.position + front * 6f - along * 6f + Vector3.up * 1.6f;
                    Vector3 eye2 = mid.position + front * 7f - along * 3f + Vector3.up * 1.5f;
                    foreach (var (eye, look) in new[] { (eye1, mid.position + Vector3.up * 1.2f), (eye2, mid.position + along * 2f + Vector3.up * 1.2f) })
                    {
                        cam.transform.position = eye; cam.transform.LookAt(look);
                        cam.targetTexture = rt; cam.Render();
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                        File.WriteAllBytes(Path.Combine(dir, $"dtg_view{shot++}.png"), tex.EncodeToPNG());
                    }
                }
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
            }
            Debug.Log($"Dare To Grow views saved to {dir}");
        }
    }
}
