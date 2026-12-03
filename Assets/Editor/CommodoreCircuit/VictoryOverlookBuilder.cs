using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using CommodoreCircuit.Characters;
using CommodoreCircuit.Race;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Race > Build Victory Overlook.
    ///
    /// Adds the "Victory Overlook" to the Alumni Lawn race scene: a platform floating high above the course with a
    /// big tabletop copy of the lobby's map model. A player who finishes the race is taken up there to watch everyone
    /// else (see <see cref="VictoryOverlook"/>).
    ///
    /// It copies the model from the Lobby Scene, so run CommodoreCircuit > Lobby > Build Track Map On Table first
    /// (and again whenever the track changes), then this. Running this again replaces the old overlook.
    /// </summary>
    public static class VictoryOverlookBuilder
    {
        private const string AlumniScenePath = "Assets/Scenes/Alumni Lawn Scenery.unity";
        private const string LobbyScenePath = "Assets/Scenes/Lobby Scene.unity";
        private const string LobbyMapName = "Lobby Track Map";
        private const string OverlookName = "Victory Overlook";
        private const string MaterialFolder = "Assets/CampusTrack/Overlook";

        private const float TableWidth = 4.2f;      // the model's long side, in metres
        private const float TableHeight = 0.95f;    // top of the table above the platform
        private const float TableMargin = 0.2f;     // table top beyond the model's edge
        private const float DeckMargin = 3.0f;      // platform beyond the table
        private const float HeightAboveTrack = 220f;

        [MenuItem("CommodoreCircuit/Race/Build Victory Overlook")]
        public static void Build()
        {
            if (!EditorUtility.DisplayDialog("Build victory overlook",
                    "This opens the Alumni Lawn scene, copies the table map from the Lobby Scene (run 'Lobby > Build Track Map On Table' first if you haven't), " +
                    "and adds a floating viewing platform high above the track. Save anything you want to keep first. Continue?", "Build", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Scene alumni = EditorSceneManager.OpenScene(AlumniScenePath, OpenSceneMode.Single);
            RaceTrack track = null;
            foreach (GameObject root in alumni.GetRootGameObjects())
            {
                track = root.GetComponentInChildren<RaceTrack>(true);
                if (track != null) break;
            }
            if (track == null)
            {
                EditorUtility.DisplayDialog("No race track", "I couldn't find a RaceTrack in the Alumni Lawn scene. Nothing was changed.", "OK");
                return;
            }
            track.Load();
            if (!track.IsReady)
            {
                EditorUtility.DisplayDialog("Race track has no data", "The RaceTrack in the Alumni Lawn scene isn't ready. Nothing was changed.", "OK");
                return;
            }

            // ---- 1. The model, from the lobby.
            Scene lobby = EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Additive);
            GameObject source = null;
            foreach (GameObject root in lobby.GetRootGameObjects())
                if (root.name == LobbyMapName) { source = root; break; }
            LobbyMapRacers sourceRacers = source ? source.GetComponent<LobbyMapRacers>() : null;
            if (source == null || sourceRacers == null || sourceRacers.path == null || sourceRacers.path.Length < 3)
            {
                EditorSceneManager.CloseScene(lobby, true);
                EditorUtility.DisplayDialog("Lobby map missing",
                    "The Lobby Scene has no up-to-date 'Lobby Track Map'. Run CommodoreCircuit > Lobby > Build Track Map On Table first, then run this again.", "OK");
                return;
            }

            // The model's space is the real map's space shifted by a constant, so one point is enough to find the shift.
            float startDistance = track.Project(track.StartPosition).Distance;
            Vector3 startWorld = track.PositionAt(startDistance);
            Vector3 worldToMap = sourceRacers.path[0] - startWorld;

            // Where the platform goes: over the middle of the course.
            Bounds course = new Bounds(startWorld, Vector3.zero);
            const int samples = 120;
            for (int i = 0; i < samples; i++)
                course.Encapsulate(track.PositionAt(startDistance + track.LapLength * i / samples));

            SceneManager.SetActiveScene(alumni);
            GameObject copy = Object.Instantiate(source);
            if (copy.scene != alumni) SceneManager.MoveGameObjectToScene(copy, alumni);
            EditorSceneManager.CloseScene(lobby, true);

            // ---- 2. Start clean.
            foreach (GameObject root in alumni.GetRootGameObjects())
                if (root.name == OverlookName) Object.DestroyImmediate(root);

            Object.DestroyImmediate(copy.GetComponent<LobbyMapRacers>());
            copy.name = "Table Map";
            Transform map = copy.transform.Find("Map");
            if (map == null)
            {
                Object.DestroyImmediate(copy);
                EditorUtility.DisplayDialog("Lobby map looks wrong", "The lobby model has no 'Map' child. Run 'Build Track Map On Table' again.", "OK");
                return;
            }

            // Footprint of the model as it stands in the lobby (the copy keeps the lobby's position, no rotation).
            Bounds footprint = new Bounds();
            bool have = false;
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>())
            {
                if (!have) { footprint = r.bounds; have = true; }
                else footprint.Encapsulate(r.bounds);
            }
            if (!have)
            {
                Object.DestroyImmediate(copy);
                EditorUtility.DisplayDialog("Lobby map is empty", "The lobby model has no meshes. Run 'Build Track Map On Table' again.", "OK");
                return;
            }
            float scale = TableWidth / Mathf.Max(footprint.size.x, footprint.size.z);
            Vector2 modelHalf = new Vector2(footprint.size.x, footprint.size.z) * (scale * 0.5f);
            Vector2 tableHalf = modelHalf + Vector2.one * TableMargin;
            Vector2 deckHalf = tableHalf + Vector2.one * DeckMargin;

            // ---- 3. Build it.
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/CampusTrack", "Overlook");
            Material cream = Plain("OverlookDeck", new Color(0.93f, 0.9f, 0.82f), 0.35f);
            Material gold = Plain("OverlookTrim", new Color(0.86f, 0.66f, 0.18f), 0.6f);
            Material wood = Plain("OverlookTable", new Color(0.42f, 0.27f, 0.15f), 0.3f);
            Material cloud = Plain("OverlookCloud", new Color(0.97f, 0.98f, 1f), 0.0f);

            var rootObject = new GameObject(OverlookName);
            SceneManager.MoveGameObjectToScene(rootObject, alumni);
            rootObject.transform.position = new Vector3(course.center.x, course.max.y + HeightAboveTrack, course.center.z);

            var visuals = new GameObject("Overlook Visuals").transform;
            visuals.SetParent(rootObject.transform, false);

            // Platform: a slab with a gold edge, floor at y = 0.
            AddPart(PrimitiveType.Cube, "Deck", visuals, new Vector3(0f, -0.25f, 0f), new Vector3(deckHalf.x * 2f, 0.5f, deckHalf.y * 2f), cream);
            AddPart(PrimitiveType.Cube, "Deck Trim", visuals, new Vector3(0f, -0.55f, 0f), new Vector3(deckHalf.x * 2f + 0.3f, 0.12f, deckHalf.y * 2f + 0.3f), gold);

            // Table: top, four legs.
            AddPart(PrimitiveType.Cube, "Table Top", visuals, new Vector3(0f, TableHeight - 0.06f, 0f), new Vector3(tableHalf.x * 2f, 0.12f, tableHalf.y * 2f), wood);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    AddPart(PrimitiveType.Cube, "Table Leg", visuals,
                        new Vector3(sx * (tableHalf.x - 0.15f), (TableHeight - 0.12f) * 0.5f, sz * (tableHalf.y - 0.15f)),
                        new Vector3(0.12f, TableHeight - 0.12f, 0.12f), wood);

            copy.transform.SetParent(visuals, false);
            copy.transform.localPosition = new Vector3(0f, TableHeight, 0f);
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = ShadowCastingMode.Off;   // a shadow from up here would fall on the racers below

            // A few clouds under and around the platform.
            var random = new System.Random(7);
            for (int i = 0; i < 16; i++)
            {
                double angle = random.NextDouble() * System.Math.PI * 2.0;
                float radius = 1.05f + (float)random.NextDouble() * 0.9f;
                Vector3 centre = new Vector3(Mathf.Cos((float)angle) * deckHalf.x * radius, -1.2f - (float)random.NextDouble() * 3.5f, Mathf.Sin((float)angle) * deckHalf.y * radius);
                float size = 2.5f + (float)random.NextDouble() * 4f;
                for (int puff = 0; puff < 3; puff++)
                {
                    Vector3 offset = new Vector3((puff - 1) * size * 0.45f, (float)random.NextDouble() * 0.4f, (float)random.NextDouble() * 0.8f - 0.4f);
                    float puffSize = size * (0.7f + (float)random.NextDouble() * 0.5f);
                    AddPart(PrimitiveType.Sphere, "Cloud", visuals, centre + offset, new Vector3(puffSize, puffSize * 0.45f, puffSize * 0.8f), cloud);
                }
            }

            var stand = new GameObject("Stand Point").transform;
            stand.SetParent(visuals, false);
            stand.localPosition = new Vector3(0f, 0f, -(tableHalf.y + 1.3f));

            var overlook = rootObject.AddComponent<VictoryOverlook>();
            overlook.visuals = visuals.gameObject;
            overlook.map = map;
            overlook.standPoint = stand;
            overlook.worldToMap = worldToMap;
            overlook.deckHalfSize = deckHalf;
            overlook.tableHalfSize = tableHalf;
            visuals.gameObject.SetActive(false);   // switched on when someone finishes

            EditorUtility.SetDirty(overlook);
            EditorSceneManager.MarkSceneDirty(alumni);
            EditorSceneManager.SaveScene(alumni);
            Selection.activeGameObject = rootObject;

            Debug.Log($"VictoryOverlookBuilder: platform {deckHalf.x * 2f:0.#} x {deckHalf.y * 2f:0.#} m, {HeightAboveTrack:0} m above the track, " +
                      $"table {tableHalf.x * 2f:0.#} x {tableHalf.y * 2f:0.#} m (model scaled x{scale:0.0} from the lobby). " +
                      "Finish a race to try it: you're taken up after the FINISH banner.");
        }

        private static void AddPart(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 size, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = size;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material Plain(string name, Color color, float smoothness)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                if (existing.HasProperty("_BaseColor")) existing.SetColor("_BaseColor", color);
                return existing;
            }
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
