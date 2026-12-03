using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using CommodoreCircuit.Characters;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Lobby > Build Track Map On Table.
    ///
    /// Shrinks the Alumni Lawn race map (ground, lawns, roads, footpaths, buildings, the track road, run-off
    /// and start line; no trees, lamp posts or benches) into a tabletop model on a front-row table in the
    /// classroom. The pieces are combined per material, so the whole map is only a handful of draw calls,
    /// and saved as mesh assets in Assets/CampusTrack/LobbyMap. The model is a root object called
    /// "Lobby Track Map" in the Lobby Scene, so it survives re-running the classroom builder only if you
    /// don't delete it; running this menu again replaces it.
    /// </summary>
    public static class LobbyTrackMapBuilder
    {
        private const string AlumniScenePath = "Assets/Scenes/Alumni Lawn Scenery.unity";
        private const string LobbyScenePath = "Assets/Scenes/Lobby Scene.unity";
        private const string OutputFolder = "Assets/CampusTrack/LobbyMap";
        private const string MapName = "Lobby Track Map";

        private const string TableName = "Table_1";      // front row (z = 1.2), left of the aisle
        private const float TableTopHeight = 0.74f;
        private const float FootprintX = 1.0f;           // the table is 1.1 x 0.5
        private const float FootprintZ = 0.44f;
        private const float HeightBoost = 1.5f;          // buildings are exaggerated a bit so they read at this size

        // Millimetres of height between flat layers (lawn, path, road...) once shrunk. The real scenery has them
        // almost at the same height, which flickers (z-fighting) at this size, so each layer is lifted a bit.
        private const float LayerStepMetres = 0.0015f;

        // Root object in the Alumni scene -> child group -> layer (0 = on the base, higher = lifted).
        // The brown "Ground" soil plane is left out: the model sits on a green plate instead.
        private static readonly object[][] Sources =
        {
            new object[] { "Alumni Lawn Scenery", "Lawns", 1 },
            new object[] { "Alumni Lawn Scenery", "Footpaths", 2 },
            new object[] { "Alumni Lawn Scenery", "Roads", 3 },
            new object[] { "Alumni Lawn Scenery", "Buildings", 0 },
            new object[] { "Alumni Track", "Run-off", 2 },
            new object[] { "Alumni Track", "Road", 4 },
            new object[] { "Alumni Track", "StartLine", 5 },
        };

        private struct Piece
        {
            public Mesh Mesh;
            public int SubMesh;
            public Matrix4x4 ToWorld;
            public Material Material;
            public int Layer;
        }

        [MenuItem("CommodoreCircuit/Lobby/Build Track Map On Table")]
        public static void Build()
        {
            if (!EditorUtility.DisplayDialog("Build lobby track map",
                    "This opens the Alumni Lawn scene to copy the map, then opens the Lobby Scene and puts a small model on the front-row table. " +
                    "Save anything you want to keep first. Continue?", "Build", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            // ---- 1. Read the race map.
            Scene alumni = EditorSceneManager.OpenScene(AlumniScenePath, OpenSceneMode.Single);
            var pieces = new List<Piece>();
            Bounds bounds = new Bounds();
            bool haveBounds = false;
            foreach (object[] source in Sources)
            {
                string rootName = (string)source[0], groupName = (string)source[1];
                int layer = (int)source[2];
                GameObject root = FindRoot(alumni, rootName);
                if (root == null)
                {
                    Debug.LogWarning($"LobbyTrackMapBuilder: '{rootName}' not found in the Alumni scene; skipped.");
                    continue;
                }
                Transform group = root.transform.Find(groupName);
                if (group == null) { Debug.LogWarning($"LobbyTrackMapBuilder: '{rootName}/{groupName}' not found; skipped."); continue; }
                // Inactive objects (buildings the team turned off) stay out of the model too.
                foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>(false))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (!renderer.enabled || filter == null || filter.sharedMesh == null) continue;
                    Material[] materials = renderer.sharedMaterials;
                    if (materials.Length == 0) continue;

                    for (int sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                    {
                        Material material = materials[Mathf.Min(sub, materials.Length - 1)];
                        if (material == null) continue;
                        pieces.Add(new Piece { Mesh = filter.sharedMesh, SubMesh = sub, ToWorld = renderer.transform.localToWorldMatrix, Material = material, Layer = layer });
                    }
                    if (!haveBounds) { bounds = renderer.bounds; haveBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            }

            // The race track's centreline, so little racers can drive round the model. Sampled evenly, starting at the
            // start line, in the Alumni scene's world space (turned into the model's space further down).
            var worldPath = new List<Vector3>();
            float averageHalfWidth = 4f;
            var raceTrack = Object.FindFirstObjectByType<CommodoreCircuit.Race.RaceTrack>();
            if (raceTrack != null)
            {
                raceTrack.Load();
                if (raceTrack.IsReady)
                {
                    const int samples = 240;
                    float startDistance = raceTrack.Project(raceTrack.StartPosition).Distance;
                    float widthSum = 0f;
                    for (int i = 0; i < samples; i++)
                    {
                        Vector3 point = raceTrack.PositionAt(startDistance + raceTrack.LapLength * i / samples);
                        worldPath.Add(point);
                        widthSum += raceTrack.Project(point).HalfWidth;
                    }
                    averageHalfWidth = widthSum / samples;
                }
                else Debug.LogWarning("LobbyTrackMapBuilder: the race track has no data, so the table map gets no little racers.");
            }
            else Debug.LogWarning("LobbyTrackMapBuilder: no RaceTrack in the Alumni scene, so the table map gets no little racers.");

            if (pieces.Count == 0 || !haveBounds)
            {
                EditorUtility.DisplayDialog("Nothing to copy", "I couldn't find any scenery or track meshes in the Alumni Lawn scene. Nothing was changed.", "OK");
                return;
            }

            // ---- 2. Work out the size on the table: pick the orientation that lets the map be biggest.
            Vector3 size = bounds.size;
            float scaleAlong = Mathf.Min(FootprintX / size.x, FootprintZ / size.z);
            float scaleAcross = Mathf.Min(FootprintX / size.z, FootprintZ / size.x);
            bool turned = scaleAcross > scaleAlong;
            float scale = Mathf.Max(scaleAlong, scaleAcross);
            float layerStep = LayerStepMetres / (scale * HeightBoost);   // in the original map's metres

            // ---- 3. Combine per material, centred on the map's middle with its lowest point at y = 0.
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/CampusTrack", "LobbyMap");
            // Clear out meshes from an earlier run.
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { OutputFolder }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

            Matrix4x4 recentre = Matrix4x4.Translate(new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z));
            var groups = new Dictionary<Material, List<CombineInstance>>();
            foreach (Piece p in pieces)
            {
                if (!groups.TryGetValue(p.Material, out var list)) groups[p.Material] = list = new List<CombineInstance>();
                Matrix4x4 lift = Matrix4x4.Translate(new Vector3(0f, p.Layer * layerStep, 0f));
                list.Add(new CombineInstance { mesh = p.Mesh, subMeshIndex = p.SubMesh, transform = lift * recentre * p.ToWorld });
            }

            var built = new List<KeyValuePair<Mesh, Material>>();
            int triangles = 0, serial = 0;
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = "LobbyMap_" + Sanitize(pair.Key.name), indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                triangles += (int)(mesh.GetIndexCount(0) / 3);

                string meshPath = $"{OutputFolder}/{mesh.name}_{serial++}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                // A material that only lived inside the Alumni scene would be lost when it closes: copy it to an asset.
                Material material = pair.Key;
                if (!AssetDatabase.Contains(material))
                {
                    var copy = new Material(material) { name = "LobbyMap_" + Sanitize(material.name) };
                    string materialPath = $"{OutputFolder}/{copy.name}_{serial}.mat";
                    AssetDatabase.DeleteAsset(materialPath);
                    AssetDatabase.CreateAsset(copy, materialPath);
                    material = copy;
                }
                built.Add(new KeyValuePair<Mesh, Material>(mesh, material));
            }
            AssetDatabase.SaveAssets();

            // ---- 4. Put it on the table in the lobby.
            EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);
            GameObject table = GameObject.Find(TableName);
            if (table == null)
            {
                EditorUtility.DisplayDialog("Table not found",
                    $"There is no '{TableName}' in the Lobby Scene (the classroom builder makes it). The meshes were saved in {OutputFolder}, but nothing was placed.", "OK");
                return;
            }

            GameObject old = GameObject.Find(MapName);
            if (old != null) Object.DestroyImmediate(old);

            var mapRoot = new GameObject(MapName).transform;
            mapRoot.position = table.transform.position + new Vector3(0f, TableTopHeight, 0f);

            // A thin display board under the model, sized to the map: a green plate in a wooden edge.
            float boardX = (turned ? size.z : size.x) * scale + 0.03f;
            float boardZ = (turned ? size.x : size.z) * scale + 0.03f;
            AddSlab(mapRoot, "Edge", new Vector3(boardX + 0.03f, 0.02f, boardZ + 0.03f), 0.01f, PlainMaterial("LobbyMapEdge", new Color(0.36f, 0.24f, 0.14f)));
            AddSlab(mapRoot, "Plate", new Vector3(boardX, 0.0215f, boardZ), 0.01075f, PlainMaterial("LobbyMapPlate", new Color(0.4f, 0.58f, 0.27f)));

            var map = new GameObject("Map").transform;
            map.SetParent(mapRoot, false);
            map.localPosition = new Vector3(0f, 0.0215f, 0f);
            map.localRotation = Quaternion.Euler(0f, turned ? 90f : 0f, 0f);
            map.localScale = new Vector3(scale, scale * HeightBoost, scale);

            // Little racers: the path in the model's own space (the original map's metres, road layer height).
            if (worldPath.Count >= 3)
            {
                var racers = mapRoot.gameObject.AddComponent<LobbyMapRacers>();
                racers.map = map;
                racers.halfWidth = averageHalfWidth;
                var local = new Vector3[worldPath.Count];
                for (int i = 0; i < local.Length; i++)
                {
                    Vector3 q = recentre.MultiplyPoint3x4(worldPath[i]);
                    q.y += 4 * layerStep;   // the track road is layer 4
                    local[i] = q;
                }
                racers.path = local;
            }

            foreach (var pair in built)
            {
                var part = new GameObject(pair.Key.name);
                part.transform.SetParent(map, false);
                part.AddComponent<MeshFilter>().sharedMesh = pair.Key;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Value;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Selection.activeGameObject = mapRoot.gameObject;

            Debug.Log($"LobbyTrackMapBuilder: map {size.x:0} x {size.z:0} m shrunk to 1/{1f / scale:0} on {TableName}; " +
                      $"{groups.Count} draw calls, {triangles:N0} triangles. Meshes are in {OutputFolder}.");
            if (triangles > 250000)
                Debug.LogWarning("LobbyTrackMapBuilder: that's a lot of triangles for a headset. If the lobby runs slowly, leave the Buildings group out of the Sources list in this script.");
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        private static string Sanitize(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }

        private static void AddSlab(Transform parent, string name, Vector3 size, float centreY, Material material)
        {
            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = name;
            Object.DestroyImmediate(slab.GetComponent<Collider>());
            slab.transform.SetParent(parent, false);
            slab.transform.localScale = size;
            slab.transform.localPosition = new Vector3(0f, centreY, 0f);
            var renderer = slab.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Material PlainMaterial(string name, Color color)
        {
            string path = $"{OutputFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                if (existing.HasProperty("_BaseColor")) existing.SetColor("_BaseColor", color);
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
