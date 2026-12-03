using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Finish Campus Track Scenery
    ///
    /// Opens "Campus Track Scene" if it isn't open yet, then replaces the grey-box look of the campus track with
    /// finished campus scenery, built from Assets/CampusTrack/campus_track_scenery.json
    /// (made by CampusSource/gen_track_scenery.py from campus_track.json):
    ///   - every grey / tan block becomes a building: brick, tan brick or limestone walls, windows on
    ///     each floor, limestone base and cornice, a flat roof with parapet or a slate gable roof, a door,
    ///   - grass ground (bigger than the old grey one, so the edge is far away), pavement aprons
    ///     around buildings and walkways between them,
    ///   - trees (Tifa's three tree models), lamp posts and benches, all kept off the track.
    /// The old grey pieces (Campus Track/Buildings, CivicBuildings, Ground) are switched OFF, not deleted.
    /// The road, hedges, lawns, rough grass, Rand tunnel and scooter are not touched.
    /// Safe to run again: it replaces the "Campus Track Scenery" object it made last time.
    /// </summary>
    public static class CampusTrackSceneryBuilder
    {
        private const string DataPath = "Assets/CampusTrack/campus_track_scenery.json";
        private const string MeshDir = "Assets/CampusTrack/SceneryMeshes";
        private const string MatDir = "Assets/CampusScenery/Materials";
        private const string PrefabDir = "Assets/CommodoreCircuit/Environment/Prefabs";
        private const string BenchMeshPath = "Assets/CampusScenery/Meshes/Props/BenchShape.asset";
        private const string TrackRoot = "Campus Track";
        private const string ScenePath = "Assets/Campus Track Scene.unity";
        private const string RootName = "Campus Track Scenery";
        private static readonly string[] TreePrefabs = { "CampusTree_Broad", "CampusTree_Small", "CampusTree_Tall" };
        private static readonly string[] GreyBoxParts = { "Buildings", "CivicBuildings", "Ground" };

        [Serializable] private class Sub { public string mat; public int[] tris; }
        [Serializable] private class MeshData { public float[] verts; public Sub[] subs; }
        [Serializable] private class BuildingData { public string name; public float[] pos; public float[] verts; public Sub[] subs; public string style; public string wall; }
        [Serializable] private class TreeData { public float[] pos; public float yaw; public float scale; public int kind; }
        [Serializable] private class PropData { public float[] pos; public float yaw; }
        [Serializable] private class Meta { public int buildings; public int trees; public int lamps; public int benches; }
        [Serializable]
        private class SceneryData
        {
            public Meta meta;
            public MeshData ground, paving;
            public BuildingData[] buildings;
            public TreeData[] trees;
            public PropData[] lamps, benches;
        }

        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        [MenuItem("CommodoreCircuit/Environment/Finish Campus Track Scenery")]
        private static void Build()
        {
            GameObject track = GameObject.Find(TrackRoot);
            if (track == null && File.Exists(ScenePath))
            {
                // Open Campus Track Scene (asks to save the current scene first if it has changes).
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                track = GameObject.Find(TrackRoot);
            }
            if (track == null)
            {
                EditorUtility.DisplayDialog("Open Campus Track Scene first",
                    "Could not find the \"" + TrackRoot + "\" object. Open Assets/Campus Track Scene.unity and run this again.", "OK");
                return;
            }
            // Read straight from disk so a freshly regenerated file is used even before Unity re-imports it.
            if (!File.Exists(DataPath))
            {
                EditorUtility.DisplayDialog("Scenery data missing", "Could not find " + DataPath + ".", "OK");
                return;
            }
            SceneryData data = JsonUtility.FromJson<SceneryData>(File.ReadAllText(DataPath));

            Mats.Clear();
            foreach (string m in new[] { "Brick", "TanBrick", "Limestone", "Windows", "RoofFlat", "RoofSlate", "Pavement", "Ground", "WhitePaint", "Bench" })
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + m + ".mat");
                if (mat == null)
                {
                    EditorUtility.DisplayDialog("Material missing", MatDir + "/" + m + ".mat was not found. Nothing was changed.", "OK");
                    return;
                }
                Mats[m] = mat;
            }

            GameObject old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            if (AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
            AssetDatabase.CreateFolder(Path.GetDirectoryName(MeshDir).Replace('\\', '/'), Path.GetFileName(MeshDir));

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Finish Campus Track Scenery");
            var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ContributeGI;

            try
            {
                EditorUtility.DisplayProgressBar("Campus Track Scenery", "Ground and walkways", 0f);
                GameObject ground = Part(root.transform, "Ground", MakeMesh("CampusGround", data.ground), data.ground.subs, Vector3.zero, false);
                ground.AddComponent<MeshCollider>().sharedMesh = ground.GetComponent<MeshFilter>().sharedMesh;
                GameObjectUtility.SetStaticEditorFlags(ground, flags);
                GameObject paving = Part(root.transform, "Walkways", MakeMesh("Walkways", data.paving), data.paving.subs, Vector3.zero, false);
                GameObjectUtility.SetStaticEditorFlags(paving, flags);

                Transform bParent = Group(root, "Buildings");
                for (int i = 0; i < data.buildings.Length; i++)
                {
                    BuildingData b = data.buildings[i];
                    EditorUtility.DisplayProgressBar("Campus Track Scenery", b.name, 0.1f + 0.6f * i / data.buildings.Length);
                    MeshData md = new MeshData { verts = b.verts, subs = b.subs };
                    GameObject go = Part(bParent, b.name, MakeMesh(b.name, md), b.subs, new Vector3(b.pos[0], 0f, b.pos[1]), true);
                    GameObjectUtility.SetStaticEditorFlags(go, flags);
                }

                EditorUtility.DisplayProgressBar("Campus Track Scenery", "Trees, lamp posts, benches", 0.75f);
                var trees = new List<GameObject>();
                foreach (string t in TreePrefabs)
                {
                    GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + t + ".prefab");
                    if (p != null) trees.Add(p);
                }
                int treeCount = 0, lampCount = 0, benchCount = 0;
                if (trees.Count > 0)
                {
                    Transform tParent = Group(root, "Trees");
                    foreach (TreeData t in data.trees)
                    {
                        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(trees[Mathf.Clamp(t.kind, 0, trees.Count - 1) % trees.Count], tParent);
                        inst.name = "Tree_" + (treeCount++).ToString("000");
                        inst.transform.SetPositionAndRotation(new Vector3(t.pos[0], 0f, t.pos[1]), Quaternion.Euler(0f, t.yaw, 0f));
                        inst.transform.localScale = Vector3.one * t.scale;
                        GameObjectUtility.SetStaticEditorFlags(inst, flags);
                    }
                }
                else Debug.LogWarning("Campus Track Scenery: no tree prefabs found in " + PrefabDir + " (run Environment > Swap In Campus Models once to make them). Trees skipped.");

                GameObject lamp = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/CampusLamppost.prefab");
                if (lamp != null)
                {
                    Transform lParent = Group(root, "LampPosts");
                    foreach (PropData l in data.lamps)
                    {
                        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(lamp, lParent);
                        inst.name = "LampPost_" + (lampCount++).ToString("000");
                        inst.transform.SetPositionAndRotation(new Vector3(l.pos[0], 0f, l.pos[1]), Quaternion.Euler(0f, l.yaw, 0f));
                        GameObjectUtility.SetStaticEditorFlags(inst, flags);
                    }
                }
                else Debug.LogWarning("Campus Track Scenery: CampusLamppost.prefab not found. Lamp posts skipped.");

                Mesh bench = AssetDatabase.LoadAssetAtPath<Mesh>(BenchMeshPath);
                if (bench != null)
                {
                    Transform bnParent = Group(root, "Benches");
                    foreach (PropData b in data.benches)
                    {
                        GameObject go = new GameObject("Bench_" + (benchCount++).ToString("00"));
                        go.transform.SetParent(bnParent, false);
                        go.transform.SetPositionAndRotation(new Vector3(b.pos[0], 0f, b.pos[1]), Quaternion.Euler(0f, b.yaw, 0f));
                        go.AddComponent<MeshFilter>().sharedMesh = bench;
                        go.AddComponent<MeshRenderer>().sharedMaterial = Mats["Bench"];
                        GameObjectUtility.SetStaticEditorFlags(go, flags);
                    }
                }

                // Switch the grey-box pieces off (kept in the scene so nothing is lost).
                foreach (string part in GreyBoxParts)
                {
                    Transform t = track.transform.Find(part);
                    if (t != null && t.gameObject.activeSelf)
                    {
                        Undo.RecordObject(t.gameObject, "Hide grey box");
                        t.gameObject.SetActive(false);
                    }
                }

                EditorSceneManager.MarkSceneDirty(root.scene);
                AssetDatabase.SaveAssets();
                Selection.activeGameObject = root;
                string msg = $"{data.buildings.Length} buildings, {treeCount} trees, {lampCount} lamp posts, {benchCount} benches.\n\n" +
                             "The grey Buildings, CivicBuildings and Ground under \"Campus Track\" are switched off (not deleted).\n\nSave the scene (Cmd+S).";
                Debug.Log("Campus Track Scenery built: " + msg.Replace("\n", " "));
                EditorUtility.DisplayDialog("Campus Track Scenery built", msg, "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static Transform Group(GameObject root, string name)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(root.transform, false);
            return g.transform;
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Sub[] subs, Vector3 pos, bool castShadows)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            var mats = new Material[subs.Length];
            for (int i = 0; i < subs.Length; i++) mats[i] = Mats.TryGetValue(subs[i].mat, out Material m) ? m : Mats["Limestone"];
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        private static Mesh MakeMesh(string name, MeshData d)
        {
            int n = d.verts.Length / 3;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = new Vector3(d.verts[i * 3], d.verts[i * 3 + 1], d.verts[i * 3 + 2]);
            Mesh m = new Mesh { name = name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = v;
            m.subMeshCount = d.subs.Length;
            for (int s = 0; s < d.subs.Length; s++) m.SetTriangles(d.subs[s].tris, s);
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.UploadMeshData(false);
            string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
            AssetDatabase.CreateAsset(m, MeshDir + "/" + safe + ".asset");
            return m;
        }
    }
}
