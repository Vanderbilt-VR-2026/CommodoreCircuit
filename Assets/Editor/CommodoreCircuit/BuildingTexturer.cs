using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Texture Campus Buildings
    ///
    /// Gives the generated campus buildings (the OpenStreetMap ones, polished or not, plus anything
    /// else in the open scene built from the shared CampusScenery wall/roof/window materials) the
    /// textured look of the imported building models: brick coursing, ashlar stone, clapboard
    /// siding, slate shingles, a gravel flat roof and framed window panes.
    ///
    /// The textures (Assets/CampusScenery/Textures, drawn by ArtSource/Buildings/make_scenery_textures.py)
    /// average to each material's own colour, so every building keeps its colour.
    ///
    /// The generated meshes have no texture coordinates, so each one gets a copy with them
    /// (Assets/CampusScenery/Meshes/BuildingsTextured), measured in metres so brick and stone are
    /// the same real size on every building; every window pane gets a whole frame. The buildings
    /// then use textured copies of the materials (Assets/CampusScenery/Materials/Textured, same
    /// names), so the Lobby and Campus Track scenes, which share the plain ones, don't change.
    /// Only the open scene changes; Undo (Cmd+Z) puts the old meshes and materials back.
    /// Running it again is safe, and Polish Alumni Lawn Buildings runs it after polishing.
    /// </summary>
    public static class BuildingTexturer
    {
        private const string MatDir = "Assets/CampusScenery/Materials";
        private const string TexMatDir = MatDir + "/Textured";
        private const string TexDir = "Assets/CampusScenery/Textures";
        private const string MeshDir = "Assets/CampusScenery/Meshes/BuildingsTextured";

        // Material name -> metres one texture tile covers (0 = stretched over each window pane).
        // Keep in step with make_scenery_textures.py.
        private static readonly Dictionary<string, float> Tile = new Dictionary<string, float>
        {
            { "Brick", 2.4f }, { "TanBrick", 2.4f }, { "Limestone", 2.4f }, { "WhitePaint", 2.4f },
            { "RoofSlate", 2.4f }, { "RoofFlat", 4.8f }, { "Windows", 0f },
        };

        // A window pane gets one frame per this much glass, so long strips of glass get several.
        private const float PaneWidth = 1.6f;
        private const float PaneHeight = 2.6f;

        [MenuItem("CommodoreCircuit/Environment/Texture Campus Buildings")]
        private static void Menu()
        {
            string msg = Apply(SceneManager.GetActiveScene());
            Debug.Log("[Texture Campus Buildings] " + msg);
            EditorUtility.DisplayDialog("Texture campus buildings", msg, "OK");
        }

        /// <summary>Textures every building in the scene that uses the shared campus materials. Returns a report.</summary>
        public static string Apply(Scene scene)
        {
            // plain material -> textured copy; the textured copies map to themselves, so a re-run works
            var swap = new Dictionary<Material, Material>();
            var missing = new List<string>();
            foreach (var kv in Tile)
            {
                Material plain = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{kv.Key}.mat");
                Material textured = TexturedMaterial(kv.Key, plain, kv.Value);
                if (plain == null || textured == null) { missing.Add(kv.Key); continue; }
                swap[plain] = textured;
                swap[textured] = textured;
            }
            if (swap.Count == 0)
                return $"Couldn't find the campus materials in {MatDir} or the textures in {TexDir}. Nothing was changed.";
            EnsureFolder(MeshDir);

            var made = new Dictionary<Mesh, Mesh>();      // source mesh -> textured mesh, for shared meshes
            var used = new HashSet<string>();             // mesh files written this run
            int buildings = 0;
            var skipped = new List<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] mats = mr.sharedMaterials;
                bool uses = false;
                foreach (Material m in mats) if (m != null && swap.ContainsKey(m)) uses = true;
                if (!uses) continue;

                var mf = mr.GetComponent<MeshFilter>();
                Mesh src = mf ? mf.sharedMesh : null;
                if (src == null) continue;
                string srcPath = AssetDatabase.GetAssetPath(src);
                if (srcPath.Length > 0 && !srcPath.EndsWith(".asset")) { skipped.Add(mr.name + " (imported model)"); continue; }
                if (!src.isReadable) { skipped.Add(mr.name + " (mesh not readable)"); continue; }

                if (!made.TryGetValue(src, out Mesh mesh))
                {
                    if (srcPath.StartsWith(MeshDir + "/"))
                    {
                        // already one of ours (a re-run): rebuild it in place, so references to it stay put
                        Unwrap(src, src, mats, mr.transform.lossyScale);
                        EditorUtility.SetDirty(src);
                        mesh = src;
                        used.Add(srcPath);
                    }
                    else
                    {
                        string stem = $"{MeshDir}/{Safe(src.name)}";
                        string path = stem + ".asset";
                        for (int i = 2; used.Contains(path); i++) path = $"{stem} {i}.asset";
                        used.Add(path);
                        mesh = new Mesh();
                        Unwrap(src, mesh, mats, mr.transform.lossyScale);
                        AssetDatabase.DeleteAsset(path);      // a stale copy from an earlier run
                        AssetDatabase.CreateAsset(mesh, path);
                    }
                    made[src] = mesh;
                }

                var newMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                    newMats[i] = mats[i] != null && swap.TryGetValue(mats[i], out Material t) ? t : mats[i];

                Undo.RecordObjects(new Object[] { mf, mr }, "Texture Campus Buildings");
                mf.sharedMesh = mesh;
                mr.sharedMaterials = newMats;
                buildings++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            return $"Textured {buildings} building(s) in {scene.name}." +
                   (skipped.Count > 0 ? $"\nLeft alone: {string.Join(", ", skipped)}." : "") +
                   (missing.Count > 0 ? $"\nMissing material or texture for: {string.Join(", ", missing)}." : "") +
                   "\n\nSave the scene (Cmd+S). If it uses baked lighting, bake again; then re-run Race > Bake Minimap Image.";
        }

        // ------------------------------------------------------------------ materials

        private static Material TexturedMaterial(string name, Material plain, float tile)
        {
            if (plain == null) return null;
            string texPath = $"{TexDir}/Campus_{name}.png";
            var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer == null) return null;
            bool pane = tile <= 0f;
            if (importer.anisoLevel != 8 || importer.wrapMode != TextureWrapMode.Repeat || importer.maxTextureSize != 512)
            {
                importer.anisoLevel = 8;          // walls are mostly seen at a slant from the road
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.maxTextureSize = 512;
                importer.SaveAndReimport();
            }
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) return null;

            EnsureFolder(TexMatDir);
            string path = $"{TexMatDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = mat == null;
            if (fresh) mat = new Material(plain);
            else mat.CopyPropertiesFromMaterial(plain);
            // Same name as the plain one: the polisher and the EBI tools look materials up by name.
            mat.name = name;
            Vector2 scale = pane ? Vector2.one : new Vector2(1f / tile, 1f / tile);
            foreach (string prop in new[] { "_BaseMap", "_MainTex" })
            {
                if (!mat.HasProperty(prop)) continue;
                mat.SetTexture(prop, tex);
                mat.SetTextureScale(prop, scale);
                mat.SetTextureOffset(prop, Vector2.zero);
            }
            // The texture carries the colour now.
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (fresh) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ texture coordinates

        // A copy of the mesh where every triangle has its own corners and texture coordinates in metres:
        // across a wall and up it, so brick courses run level from the ground; across a roof slope and up it;
        // east and north on flat roofs. Window panes get 0-1 over each pane (a few frames on long strips).
        private static void Unwrap(Mesh src, Mesh mesh, Material[] mats, Vector3 scale)
        {
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Vector3[] v = src.vertices;
            Vector3[] n = src.normals;
            bool hasN = n != null && n.Length == v.Length;
            var uv2Src = new List<Vector2>();
            src.GetUVs(1, uv2Src);
            bool hasUv2 = uv2Src.Count == v.Length;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var subs = new List<int[]>();

            for (int s = 0; s < src.subMeshCount; s++)
            {
                int[] tris = src.GetTriangles(s);
                string matName = s < mats.Length && mats[s] != null ? mats[s].name : "";
                bool pane = Tile.TryGetValue(matName, out float tile) && tile <= 0f;
                var outTris = new int[tris.Length];
                int t = 0;
                while (t + 2 < tris.Length)
                {
                    // a window pane is usually two triangles making a rectangle; unwrap them together
                    int count = 3;
                    if (pane && t + 5 < tris.Length && SameQuad(v, tris, t)) count = 6;

                    Vector3 fn = FaceNormal(v, n, hasN, tris, t);
                    Axes(fn, out Vector3 tu, out Vector3 tv);
                    var local = new Vector2[count];
                    for (int k = 0; k < count; k++)
                    {
                        Vector3 p = Vector3.Scale(v[tris[t + k]], scale);
                        local[k] = new Vector2(Vector3.Dot(p, tu), Vector3.Dot(p, tv));
                    }
                    if (pane) FitPane(local);

                    for (int k = 0; k < count; k++)
                    {
                        int src_i = tris[t + k];
                        outTris[t + k] = verts.Count;
                        verts.Add(v[src_i]);
                        norms.Add(hasN ? n[src_i] : fn);
                        uvs.Add(local[k]);
                        if (hasUv2) uv2.Add(uv2Src[src_i]);
                    }
                    t += count;
                }
                subs.Add(outTris);
            }

            string name = src.name.Replace(" (Textured)", "") + " (Textured)";
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            if (hasUv2) mesh.SetUVs(1, uv2);
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateBounds();
            if (!hasUv2) LightmapUVs.Generate(mesh);
        }

        private static Vector3 FaceNormal(Vector3[] v, Vector3[] n, bool hasN, int[] tris, int t)
        {
            Vector3 fn = hasN ? n[tris[t]] + n[tris[t + 1]] + n[tris[t + 2]] : Vector3.zero;
            if (fn.sqrMagnitude < 1e-6f)
                fn = Vector3.Cross(v[tris[t + 1]] - v[tris[t]], v[tris[t + 2]] - v[tris[t]]);
            return fn.sqrMagnitude < 1e-12f ? Vector3.up : fn.normalized;
        }

        // "Across" and "up" directions for a face, as seen from outside it.
        private static void Axes(Vector3 fn, out Vector3 across, out Vector3 up)
        {
            across = Vector3.Cross(fn, Vector3.up);
            if (across.sqrMagnitude < 0.04f)
            {
                // (nearly) flat: east and north from above, east and south from below
                across = Vector3.right;
                up = fn.y >= 0f ? Vector3.forward : Vector3.back;
                return;
            }
            across.Normalize();
            up = Vector3.Cross(across, fn).normalized;
        }

        // Two consecutive triangles that share an edge and face the same way.
        private static bool SameQuad(Vector3[] v, int[] tris, int t)
        {
            int shared = 0;
            for (int a = 0; a < 3; a++)
            for (int b = 3; b < 6; b++)
                if ((v[tris[t + a]] - v[tris[t + b]]).sqrMagnitude < 1e-6f) { shared++; break; }
            if (shared < 2) return false;
            Vector3 n0 = Vector3.Cross(v[tris[t + 1]] - v[tris[t]], v[tris[t + 2]] - v[tris[t]]);
            Vector3 n1 = Vector3.Cross(v[tris[t + 4]] - v[tris[t + 3]], v[tris[t + 5]] - v[tris[t + 3]]);
            return n0.sqrMagnitude > 1e-10f && n1.sqrMagnitude > 1e-10f && Vector3.Dot(n0.normalized, n1.normalized) > 0.99f;
        }

        // Stretches a pane's coordinates to whole frames: 0-1 for a normal window, more for a long strip.
        private static void FitPane(Vector2[] p)
        {
            Vector2 min = p[0], max = p[0];
            foreach (Vector2 q in p) { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
            Vector2 size = max - min;
            float fx = Mathf.Max(1, Mathf.Round(size.x / PaneWidth));
            float fy = Mathf.Max(1, Mathf.Round(size.y / PaneHeight));
            for (int i = 0; i < p.Length; i++)
                p[i] = new Vector2(size.x > 1e-4f ? (p[i].x - min.x) / size.x * fx : 0f,
                                   size.y > 1e-4f ? (p[i].y - min.y) / size.y * fy : 0f);
        }

        // ------------------------------------------------------------------ helpers

        private static string Safe(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(" (Polished)", "").Replace(" (Textured)", "");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
