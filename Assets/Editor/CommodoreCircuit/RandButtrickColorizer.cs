using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Color Rand and Buttrick
    ///
    /// (Rand here means the whole Rand + Sarratt block: the Sarratt Student Center model uses the
    /// same Rand_* materials and is coloured with it.)
    ///
    /// The imported Rand Hall and Buttrick Hall models came in with the plain colours baked into
    /// their FBX files, so they look pale. This gives them simple, flat colours that match the
    /// real buildings (no textures yet):
    ///   - Rand:     red-brown brick walls, tan precast bands, grey roof
    ///   - Buttrick: red brick walls, cream limestone trim, dark slate roof
    /// Glass, storefront and clerestory parts keep their current look.
    ///
    /// The models' material slots don't line up exactly with roof and walls (some flat tops are
    /// in the trim slot, some walls in the roof slot), so faces are also sorted by direction:
    /// anything facing up (other than glass) gets the roof colour, and walls in the roof slot get
    /// the brick colour. Model meshes are copied to Environment/Models/Recolored for that; mesh
    /// assets already outside an FBX (the Rand tunnel cut) are changed in place.
    ///
    /// Updates both prefabs and the open scene. Tweak the colours on the materials in
    /// Assets/CommodoreCircuit/Environment/Materials. Safe to run again.
    /// </summary>
    public static class RandButtrickColorizer
    {
        private const string MatDir = "Assets/CommodoreCircuit/Environment/Materials";
        private const string MeshDir = "Assets/CommodoreCircuit/Environment/Models/Recolored";
        private static readonly string[] Prefabs =
        {
            "Assets/CommodoreCircuit/Environment/Prefabs/RandHallExterior.prefab",
            // Sarratt is joined onto Rand and reads as one building from the track; it was modelled
            // with the same Rand_* materials, so it gets the same colours.
            "Assets/CommodoreCircuit/Environment/Prefabs/SarrattStudentCenterExterior.prefab",
            "Assets/CommodoreCircuit/Environment/Prefabs/ButtrickHallExterior.prefab",
        };
        // FBX material name -> our material of the same name in MatDir.
        private static readonly string[] Swapped =
        {
            "Rand_Brick", "Rand_Concrete", "Rand_Roof",
            "Buttrick_Brick", "Buttrick_Limestone", "Buttrick_Roof",
        };
        // Faces whose normal points up more than this count as a top (roof).
        private const float UpFacing = 0.7f;
        // Faces in the roof slot whose normal is flatter than this are walls.
        private const float WallFacing = 0.4f;

        [MenuItem("CommodoreCircuit/Environment/Color Rand and Buttrick")]
        private static void Colorize()
        {
            var replacements = new Dictionary<string, Material>();
            foreach (string name in Swapped)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");
                if (mat == null)
                {
                    EditorUtility.DisplayDialog("Color Rand and Buttrick", $"Missing {MatDir}/{name}.mat. Nothing was changed.", "OK");
                    return;
                }
                replacements[name] = mat;
            }
            EnsureFolder(MeshDir);

            int swapped = 0, moved = 0;
            var done = new HashSet<Mesh>();

            foreach (string path in Prefabs)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        swapped += SwapMaterials(r, replacements);
                        moved += SortFaces(r, done, null);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            // Scene copies can override the mesh (the Rand tunnel cut), so sort those too.
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                bool dirty = false;
                foreach (var go in scene.GetRootGameObjects())
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!UsesOurs(r, replacements)) continue;
                    int n = SortFaces(r, done, scene.path);
                    moved += n;
                    dirty |= n > 0;
                }
                if (dirty) EditorSceneManager.MarkSceneDirty(scene);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"Color Rand and Buttrick: swapped {swapped} material slot(s), re-sorted {moved} face(s). " +
                      "Save the scene, then re-bake lighting and the minimap to see it everywhere.");
        }

        private static int SwapMaterials(Renderer r, Dictionary<string, Material> replacements)
        {
            Material[] mats = r.sharedMaterials;
            int count = 0;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (replacements.TryGetValue(mats[i].name, out Material ours) && mats[i] != ours)
                {
                    mats[i] = ours;
                    count++;
                }
            }
            if (count > 0) r.sharedMaterials = mats;
            return count;
        }

        private static bool UsesOurs(Renderer r, Dictionary<string, Material> replacements)
        {
            foreach (var m in r.sharedMaterials)
                if (m != null && replacements.ContainsValue(m)) return true;
            return false;
        }

        // Moves up-facing faces into the roof slot and wall faces out of it into the brick slot.
        private static int SortFaces(MeshRenderer r, HashSet<Mesh> done, string scenePath)
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return 0;
            Material[] mats = r.sharedMaterials;
            int roof = -1, brick = -1;
            var canBeTop = new HashSet<int>();
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] ? mats[i].name : "";
                if (n.EndsWith("_Roof")) roof = i;
                else if (n.EndsWith("_Brick")) { brick = i; canBeTop.Add(i); }
                else if (n.EndsWith("_Concrete") || n.EndsWith("_Limestone")) canBeTop.Add(i);
            }
            if (roof < 0 || brick < 0) return 0;

            Mesh mesh = filter.sharedMesh;
            if (done.Contains(mesh)) return 0;
            string assetPath = AssetDatabase.GetAssetPath(mesh);
            bool inModel = string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".asset");
            if (inModel)
            {
                // Can't change a mesh inside an FBX: work on a saved copy and point at that.
                string copyPath = $"{MeshDir}/{mesh.name}_Recolored.asset";
                var copy = Object.Instantiate(mesh);
                copy.name = mesh.name + "_Recolored";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(copyPath);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(copy, existing);
                    Object.DestroyImmediate(copy);
                    copy = existing;
                }
                else AssetDatabase.CreateAsset(copy, copyPath);
                if (scenePath != null) Undo.RecordObject(filter, "Color Rand and Buttrick");
                filter.sharedMesh = copy;
                mesh = copy;
            }
            done.Add(mesh);

            int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);
            Vector3[] verts = mesh.vertices;
            var lists = new List<int>[mesh.subMeshCount];
            for (int s = 0; s < mesh.subMeshCount; s++) lists[s] = new List<int>(mesh.GetTriangles(s));

            Transform t = r.transform;
            int moved = 0;
            var keep = new List<int>[mesh.subMeshCount];
            for (int s = 0; s < mesh.subMeshCount; s++) keep[s] = new List<int>(lists[s].Count);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                List<int> tris = lists[s];
                for (int k = 0; k + 2 < tris.Count; k += 3)
                {
                    int target = s;
                    if (s < subCount)
                    {
                        Vector3 a = verts[tris[k]], b = verts[tris[k + 1]], c = verts[tris[k + 2]];
                        Vector3 n = t.TransformDirection(Vector3.Cross(b - a, c - a)).normalized;
                        if (s == roof && Mathf.Abs(n.y) < WallFacing) target = brick;
                        else if (s != roof && canBeTop.Contains(s) && n.y > UpFacing) target = roof;
                    }
                    if (target != s) moved++;
                    keep[target].Add(tris[k]);
                    keep[target].Add(tris[k + 1]);
                    keep[target].Add(tris[k + 2]);
                }
            }
            if (moved == 0) return 0;

            for (int s = 0; s < mesh.subMeshCount; s++) mesh.SetTriangles(keep[s], s, false);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return moved;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
