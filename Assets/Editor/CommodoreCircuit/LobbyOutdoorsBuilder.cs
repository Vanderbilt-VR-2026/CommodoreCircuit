using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Build Lobby Outdoors
    ///
    /// With Lobby Scene open, builds an "Outdoors" object: the view out of the classroom's
    /// right-hand windows (the window wall is at x = 4).
    ///   - grass from the window wall out to the horizon, at GroundHeight (the floor outside
    ///     sits a little higher than the classroom floor, so the path shows over the sill)
    ///   - a paved scooter path with a dashed centre line, right outside the windows, where
    ///     LobbyScooterPreview's riders race past
    ///   - a row of bushes behind the path, campus trees beyond, low hills on the horizon
    ///   - light probes outside, so the scooters and trees pick up the baked sun
    /// Trees and canopy materials are the campus ones (Assets/CampusScenery), so the lobby
    /// previews the race scenery. It also deletes the old flat "Outside" window backdrops.
    /// Running it again replaces "Outdoors". Undo (Cmd+Z) reverts it. Bake lighting afterwards.
    /// </summary>
    public static class LobbyOutdoorsBuilder
    {
        private const string LobbyPath = "Assets/Scenes/Lobby Scene.unity";
        private const string RootName = "Outdoors";
        private const string CampusMaterials = "Assets/CampusScenery/Materials";
        private const string CampusTrees = "Assets/CampusScenery/Meshes/Props";
        private const string MaterialFolder = "Assets/Materials/Lobby/Outdoors";

        // Keep in step with LobbyScooterPreview.rideHeight so the riders sit on the path.
        private const float GroundHeight = 0.45f;
        private const float WallOuterX = 4.2f;
        private const float PathCenterX = 4.85f;
        private const float PathWidth = 1.1f;
        private const float MinZ = -47f, MaxZ = 43f, FarX = 70f;

        // Trees closer than this would throw baked shade over the windows and darken the room.
        private const float TreeShadowMinX = 20f;

        [MenuItem("CommodoreCircuit/Build Lobby Outdoors")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode and run this command again.", "OK");
                return;
            }
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != LobbyPath)
            {
                EditorUtility.DisplayDialog("Open the Lobby first", $"Open {LobbyPath} and run this command again.", "OK");
                return;
            }

            Undo.SetCurrentGroupName("Build Lobby Outdoors");
            int undoGroup = Undo.GetCurrentGroup();

            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == RootName) Undo.DestroyObjectImmediate(go);
            int backdrops = RemoveOldBackdrops(scene);

            var root = new GameObject(RootName).transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Lobby Outdoors");
            var rng = new System.Random(7);

            Material grass = CampusMat("AlumniLawn", new Color(0.48f, 0.70f, 0.32f));
            Material hillGrass = CampusMat("Ground", new Color(0.42f, 0.56f, 0.33f));
            Material pavement = CampusMat("Pavement", new Color(0.62f, 0.62f, 0.6f));
            Material line = CampusMat("RoadLine", new Color(0.95f, 0.95f, 0.9f));
            Material trunk = CampusMat("Trunk", new Color(0.36f, 0.26f, 0.18f));
            Material[] canopies = { CampusMat("CanopyGreen", new Color(0.25f, 0.5f, 0.2f)), CampusMat("CanopyLight", new Color(0.42f, 0.62f, 0.25f)), CampusMat("CanopyAutumn", new Color(0.8f, 0.45f, 0.15f)) };

            // Ground and path. Big flat surfaces get a low lightmap scale to keep the bake small for Quest.
            GameObject ground = Box("Grass", root, new Vector3((WallOuterX + FarX) / 2f, GroundHeight - 0.05f, (MinZ + MaxZ) / 2f),
                new Vector3(FarX - WallOuterX, 0.1f, MaxZ - MinZ), grass);
            Baked(ground, 0.05f, true);
            GameObject path = Box("Scooter Path", root, new Vector3(PathCenterX, GroundHeight + 0.005f, (MinZ + MaxZ) / 2f),
                new Vector3(PathWidth, 0.02f, MaxZ - MinZ), pavement);
            Baked(path, 0.3f, true);
            Transform dashes = Child(root, "Centre Line");
            for (float z = MinZ + 1f; z < MaxZ; z += 2f)
                Baked(Box("Dash", dashes, new Vector3(PathCenterX - 0.07f, GroundHeight + 0.016f, z), new Vector3(0.06f, 0.002f, 1f), line), 0f, false);

            // Bushes behind the path, with gaps so you see through to the trees.
            Transform bushes = Child(root, "Bushes");
            for (float z = MinZ + 2f; z < MaxZ; z += Range(rng, 1.6f, 3.2f))
            {
                if (rng.NextDouble() < 0.3) continue;
                GameObject bush = Sphere("Bush", bushes, new Vector3(Range(rng, 6.1f, 7.2f), GroundHeight + Range(rng, 0.2f, 0.4f), z),
                    new Vector3(Range(rng, 1.2f, 2.0f), Range(rng, 0.8f, 1.2f), Range(rng, 1.0f, 1.6f)), canopies[rng.Next(2)]);
                Baked(bush, 0f, false);
            }

            // Campus trees, spaced out, filling the view from the windows.
            Transform trees = Child(root, "Trees");
            int treeCount = 0;
            Mesh[] shapes = TreeShapes();
            if (shapes.Length > 0)
            {
                var placed = new List<Vector2>();
                for (int tries = 0; tries < 400 && placed.Count < 32; tries++)
                {
                    var p = new Vector2(Range(rng, 11f, 45f), Range(rng, MinZ + 5f, MaxZ - 5f));
                    if (placed.Exists(q => (q - p).sqrMagnitude < 36f)) continue;
                    placed.Add(p);

                    var tree = new GameObject("Tree");
                    tree.transform.SetParent(trees, false);
                    tree.transform.localPosition = new Vector3(p.x, GroundHeight, p.y);
                    tree.transform.localRotation = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
                    tree.transform.localScale = Vector3.one * Range(rng, 0.55f, 0.9f);
                    tree.AddComponent<MeshFilter>().sharedMesh = shapes[rng.Next(shapes.Length)];
                    var r = tree.AddComponent<MeshRenderer>();
                    r.sharedMaterials = new[] { trunk, canopies[rng.NextDouble() < 0.15 ? 2 : rng.Next(2)] };
                    r.shadowCastingMode = p.x >= TreeShadowMinX ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    Baked(tree, 0f, false);
                    treeCount++;
                }
            }

            // Low hills on the horizon. Not baked (they'd take a lot of lightmap); the probes light them.
            Transform hills = Child(root, "Hills");
            for (int i = 0; i < 5; i++)
            {
                GameObject hill = Sphere("Hill", hills, new Vector3(Range(rng, 75f, 95f), GroundHeight - 4f, MinZ + 10f + i * 18f + Range(rng, -4f, 4f)),
                    new Vector3(Range(rng, 40f, 60f), Range(rng, 14f, 22f), Range(rng, 30f, 45f)), hillGrass);
                hill.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(hill, StaticEditorFlags.BatchingStatic);
            }

            AddLightProbes(root);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root.gameObject;

            string treeNote = shapes.Length > 0 ? $"{treeCount} trees" : "no trees (campus tree meshes not found in " + CampusTrees + ")";
            string msg = $"Built grass, the scooter path, bushes, {treeNote} and hills under \"Outdoors\"." +
                         (backdrops > 0 ? $" Removed {backdrops} old window backdrops." : "") +
                         "\n\nBake again so the room and the outdoors match: Window > Rendering > Lighting > Generate Lighting." +
                         "\n\nSave the scene (Cmd+S) to keep it, or Undo (Cmd+Z) to go back.";
            Debug.Log("[Lobby] " + msg);
            EditorUtility.DisplayDialog("Outdoors built", msg, "OK");
        }

        // The flat white "Outside" panels the classroom builder used to put behind each window.
        private static int RemoveOldBackdrops(Scene scene)
        {
            var old = new List<GameObject>();
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == "Classroom")
                    foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Outside") old.Add(t.gameObject);
            foreach (GameObject go in old) Undo.DestroyObjectImmediate(go);
            return old.Count;
        }

        // Along the scooter path (low and dense, the riders pass through here) plus a sparse grid over the trees.
        private static void AddLightProbes(Transform root)
        {
            var positions = new List<Vector3>();
            for (float z = -12f; z <= 8f; z += 2f)
                foreach (float x in new[] { 4.5f, 5.3f })
                    foreach (float y in new[] { 0.3f, 1.3f, 2.4f })
                        positions.Add(new Vector3(x, GroundHeight + y, z));
            for (float x = 8f; x <= 48f; x += 8f)
                for (float z = MinZ + 4f; z <= MaxZ - 4f; z += 8f)
                    foreach (float y in new[] { 1f, 6f })
                        positions.Add(new Vector3(x, GroundHeight + y, z));
            Child(root, "Light Probes").gameObject.AddComponent<LightProbeGroup>().probePositions = positions.ToArray();
        }

        // Static for the bake. lightmapScale > 0 takes a lightmap; 0 means light probes only (small or detailed things).
        private static void Baked(GameObject go, float lightmapScale, bool lightmapped)
        {
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
            var r = go.GetComponent<MeshRenderer>();
            if (lightmapped)
            {
                r.receiveGI = ReceiveGI.Lightmaps;
                r.scaleInLightmap = lightmapScale;
            }
            else r.receiveGI = ReceiveGI.LightProbes;
        }

        private static Mesh[] TreeShapes()
        {
            var shapes = new List<Mesh>();
            for (int i = 0; i < 6; i++)
            {
                Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>($"{CampusTrees}/TreeShape_{i}.asset");
                if (m != null) shapes.Add(m);
            }
            return shapes.ToArray();
        }

        // The campus material if it's there, so the lobby matches the race; otherwise a plain URP Lit one of our own.
        private static Material CampusMat(string name, Color fallback)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{CampusMaterials}/{name}.mat");
            if (mat != null) return mat;
            string path = $"{MaterialFolder}/{name}.mat";
            mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            EnsureFolder(MaterialFolder);
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", fallback);
            mat.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material mat) =>
            Primitive(PrimitiveType.Cube, name, parent, position, size, mat);

        private static GameObject Sphere(string name, Transform parent, Vector3 position, Vector3 size, Material mat) =>
            Primitive(PrimitiveType.Sphere, name, parent, position, size, mat);

        // No colliders: nobody can get out there, and the scooters don't use physics.
        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 size, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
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
