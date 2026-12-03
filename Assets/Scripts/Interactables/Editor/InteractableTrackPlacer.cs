#if UNITY_EDITOR
using CommodoreCircuit.Race;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CommodoreCircuit.Interactables.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Interactables > Place Interactables On Race Track
    ///
    /// Drops a starter layout of hazards and power-ups around the lap of the
    /// RaceTrack in the open scene, under one "Interactables" object. Hazards are
    /// turned to cross the road (their waypoints span it edge to edge); power-ups
    /// float in lanes. It's a first pass to playtest from: move, delete or
    /// duplicate anything afterwards. Running it again replaces the group.
    ///
    /// CommodoreCircuit > Interactables > Make Track Harder
    ///
    /// Retimes every proximity hazard in the scene so it reaches the middle of the road
    /// about when a racer gets there (before, a racer at full speed was usually past it
    /// before it finished its tell), and adds a second wave of hazards in the gaps of the
    /// starter layout, under "Interactables (Harder)". Running it again replaces that group.
    ///
    /// CommodoreCircuit > Interactables > Place Item Boxes On Race Track
    ///
    /// Three rows of item boxes under their own "Item Boxes" object, in stretches with no
    /// hazard nearby (at least ~29 m from any hazard in either layout), so grabbing an item
    /// never means eating a squirrel. Running it again replaces only that group.
    ///
    /// CommodoreCircuit > Interactables > Place Track Features (Dash Pads, Sprinklers, Golf Cart)
    ///
    /// Dash pads, lawn sprinklers and the campus tour golf cart under "Track Features".
    /// Running it again replaces only that group.
    ///
    /// CommodoreCircuit > Interactables > Add More Squirrels, Freshmen And Pipes
    ///
    /// Three more squirrels, two more freshmen and two more pipes under
    /// "Interactables (More Hazards)". Running it again replaces only that group.
    /// </summary>
    public static class InteractableTrackPlacer
    {
        const string GroupName = "Interactables";

        struct Slot
        {
            public string prefab;
            public float lapFraction;   // 0..1 around the lap, measured from the start line
            public float lateral;       // power-ups and the freshman: metres right (+) / left (-) of centre
            public bool flip;           // hazards: cross the road from the other side

            public Slot(string prefab, float lapFraction, float lateral = 0f, bool flip = false)
            {
                this.prefab = prefab;
                this.lapFraction = lapFraction;
                this.lateral = lateral;
                this.flip = flip;
            }
        }

        // Starts gentle (cookies, a squirrel), builds to the pipe mid-lap, and gives a
        // shield before the frisbee and squirrel near the end. Nothing in the first
        // 8% of the lap, so the starting grid stays clear.
        static readonly Slot[] Layout =
        {
            new Slot("SpeedCookie", 0.10f, -2f),
            new Slot("SpeedCookie", 0.10f, 0f),
            new Slot("SpeedCookie", 0.10f, 2f),
            new Slot("Squirrel", 0.20f),
            new Slot("LostFreshman", 0.32f),
            new Slot("MealSwipe", 0.42f),
            new Slot("ConstructionPipe", 0.52f),
            new Slot("SpeedCookie", 0.63f, -1.5f),
            new Slot("SpeedCookie", 0.63f, 1.5f),
            new Slot("StrayFrisbee", 0.72f),
            new Slot("Squirrel", 0.84f),
            new Slot("MealSwipe", 0.92f),
        };

        // The second wave, in the gaps of Layout. Squirrels come in pairs from opposite
        // sides, a freshman wanders off-centre so there's one clear side to pick, and the
        // two pipes are close enough that dodging the first can line you up with the second.
        static readonly Slot[] HarderLayout =
        {
            new Slot("StrayFrisbee", 0.15f, flip: true),
            new Slot("LostFreshman", 0.26f, lateral: -1.5f),
            new Slot("Squirrel", 0.36f),
            new Slot("Squirrel", 0.38f, flip: true),
            new Slot("StrayFrisbee", 0.47f),
            new Slot("ConstructionPipe", 0.57f, flip: true),
            new Slot("LostFreshman", 0.68f, lateral: 1.5f),
            new Slot("Squirrel", 0.77f, flip: true),
            new Slot("ConstructionPipe", 0.80f),
            new Slot("StrayFrisbee", 0.88f, flip: true),
        };

        const string HarderGroupName = "Interactables (Harder)";

        // Rows of four across the road. Picked from the gaps in BOTH layouts above (980 m lap):
        //   23% - between the squirrel at 20% and the freshman at 26%
        //   60% - after the second pipe at 57%, before the cookies at 63%
        //   96% - the run back to the line, after the meal swipe at 92%
        // If you move hazards, keep these rows ~25 m+ clear of them.
        static readonly Slot[] ItemBoxLayout =
        {
            new Slot("ItemBox", 0.23f, -3f), new Slot("ItemBox", 0.23f, -1f), new Slot("ItemBox", 0.23f, 1f), new Slot("ItemBox", 0.23f, 3f),
            new Slot("ItemBox", 0.60f, -3f), new Slot("ItemBox", 0.60f, -1f), new Slot("ItemBox", 0.60f, 1f), new Slot("ItemBox", 0.60f, 3f),
            new Slot("ItemBox", 0.96f, -3f), new Slot("ItemBox", 0.96f, -1f), new Slot("ItemBox", 0.96f, 1f), new Slot("ItemBox", 0.96f, 3f),
        };

        const string ItemBoxGroupName = "Item Boxes";
        const string RaceScene = "Assets/Scenes/Alumni Lawn Scenery.unity";

        // Picked from the shape of the lap and the gaps in every layout above (980 m lap, %
        // from the start line). Nothing in the first 8% (grid) or the Rand tunnel (76-85%).
        //   Dash pads on straights, never right before a hairpin:
        //     44.5% - onto the long back straight, mid-road
        //     54.5% - off to the left after the pipe: pick your line
        //     70%   - right lane, through the gentle S
        //   Sprinklers on gentle stretches, side = sign of lateral (- left, + right):
        //     12.5% left, 49.5% right (the narrow straight, so the jet covers it all), 90% left
        //   Golf cart: 65.5%, a wide, nearly straight stretch where you can see it coming.
        static readonly Slot[] FeatureLayout =
        {
            new Slot("DashPad", 0.445f),
            new Slot("DashPad", 0.545f, -2.5f),
            new Slot("DashPad", 0.70f, 2.5f),
            new Slot("LawnSprinkler", 0.125f, -1f),
            new Slot("LawnSprinkler", 0.495f, 1f),
            new Slot("LawnSprinkler", 0.90f, -1f),
            new Slot("CampusGolfCart", 0.655f),
        };

        const string FeatureGroupName = "Track Features";

        // More of the starter hazards, in the gaps of Layout, the item boxes and the track
        // features (each ~25 m+ from its neighbours). Kept out of the first 8% (grid) and the
        // Rand tunnel (76-85%), where a crossing squirrel or pipe would come out of a wall.
        //   Squirrels: 16%, 57.5% (from the right), 87% (from the right, just out of the tunnel)
        //   Freshmen:  27% (drifting left), 67.5% (drifting right) - one clear side to pick
        //   Pipes:     37% (the short straight between the two hairpins), 74.5% (before the tunnel)
        // Meant instead of Make Track Harder, not on top of it: that layout uses some of the same gaps.
        static readonly Slot[] MoreHazardsLayout =
        {
            new Slot("Squirrel", 0.16f),
            new Slot("LostFreshman", 0.27f, lateral: -1.5f),
            new Slot("ConstructionPipe", 0.37f, flip: true),
            new Slot("Squirrel", 0.575f, flip: true),
            new Slot("LostFreshman", 0.675f, lateral: 1.5f),
            new Slot("ConstructionPipe", 0.745f),
            new Slot("Squirrel", 0.87f, flip: true),
        };

        const string MoreHazardsGroupName = "Interactables (More Hazards)";

        // Speed a hazard is timed for: a little over the scooter's top speed, for boosts.
        const float RacerSpeed = 15f;

        [MenuItem("CommodoreCircuit/Interactables/Place Interactables On Race Track")]
        static void Place()
        {
            var track = ReadyTrack();
            if (track == null) return;
            if (!ReplaceGroup(track.gameObject.scene, GroupName, out var group)) return;

            float startDistance = track.Project(track.StartPosition).Distance;
            int placed = 0;
            foreach (var slot in Layout)
                if (PlaceSlot(track, group.transform, startDistance, slot)) placed++;

            Selection.activeGameObject = group;
            EditorSceneManager.MarkSceneDirty(group.scene);
            Debug.Log($"[Commodore Circuit] Placed {placed} interactables around the {track.LapLength:F0} m lap. Drag waypoints to adjust hazard paths.", group);
        }

        [MenuItem("CommodoreCircuit/Interactables/Make Track Harder")]
        static void MakeHarder()
        {
            var track = ReadyTrack();
            if (track == null) return;
            if (!ReplaceGroup(track.gameObject.scene, HarderGroupName, out var group)) return;

            float startDistance = track.Project(track.StartPosition).Distance;
            int placed = 0;
            foreach (var slot in HarderLayout)
                if (PlaceSlot(track, group.transform, startDistance, slot)) placed++;

            int retimed = 0;
            foreach (var path in Object.FindObjectsByType<PathMover>(FindObjectsSortMode.None))
                if (Retime(path)) retimed++;

            Selection.activeGameObject = group;
            EditorSceneManager.MarkSceneDirty(group.scene);
            Debug.Log($"[Commodore Circuit] Added {placed} hazards and retimed {retimed} so they're mid-road when you arrive. Save the scene to keep it.", group);
        }

        [MenuItem("CommodoreCircuit/Interactables/Place Item Boxes On Race Track")]
        static void PlaceItemBoxes()
        {
            var track = ReadyTrack();
            if (track == null) return;
            if (!ReplaceGroup(track.gameObject.scene, ItemBoxGroupName, out var group)) return;
            int placed = PlaceItemBoxes(track, group);
            Selection.activeGameObject = group;
            Debug.Log($"[Commodore Circuit] Placed {placed} item boxes. Save the scene to keep them.", group);
        }

        static int PlaceItemBoxes(RaceTrack track, GameObject group)
        {
            // Item boxes from before they had their own group lived under "Interactables"; clear those out.
            foreach (var root in group.scene.GetRootGameObjects())
            {
                if (root.name != GroupName) continue;
                var old = new System.Collections.Generic.List<GameObject>();
                foreach (Transform child in root.transform)
                    if (child.GetComponent<ItemBox>() != null) old.Add(child.gameObject);
                foreach (var go in old) Undo.DestroyObjectImmediate(go);
            }

            float startDistance = track.Project(track.StartPosition).Distance;
            int placed = 0;
            foreach (var slot in ItemBoxLayout)
                if (PlaceSlot(track, group.transform, startDistance, slot)) placed++;
            EditorSceneManager.MarkSceneDirty(group.scene);
            return placed;
        }

        [MenuItem("CommodoreCircuit/Interactables/Place Track Features (Dash Pads, Sprinklers, Golf Cart)")]
        static void PlaceFeatures()
        {
            var track = ReadyTrack();
            if (track == null) return;
            if (!ReplaceGroup(track.gameObject.scene, FeatureGroupName, out var group)) return;
            int placed = PlaceFeatures(track, group);
            Selection.activeGameObject = group;
            Debug.Log($"[Commodore Circuit] Placed {placed} track features. Save the scene to keep them.", group);
        }

        static int PlaceFeatures(RaceTrack track, GameObject group) => PlaceLayout(track, group, FeatureLayout);

        [MenuItem("CommodoreCircuit/Interactables/Add More Squirrels, Freshmen And Pipes")]
        static void PlaceMoreHazards()
        {
            var track = ReadyTrack();
            if (track == null) return;
            if (!ReplaceGroup(track.gameObject.scene, MoreHazardsGroupName, out var group)) return;
            int placed = PlaceMoreHazards(track, group);
            Selection.activeGameObject = group;
            Debug.Log($"[Commodore Circuit] Added {placed} more hazards. Save the scene to keep them.", group);
        }

        static int PlaceMoreHazards(RaceTrack track, GameObject group) => PlaceLayout(track, group, MoreHazardsLayout);

        static int PlaceLayout(RaceTrack track, GameObject group, Slot[] layout)
        {
            float startDistance = track.Project(track.StartPosition).Distance;
            int placed = 0;
            foreach (var slot in layout)
                if (PlaceSlot(track, group.transform, startDistance, slot)) placed++;
            EditorSceneManager.MarkSceneDirty(group.scene);
            return placed;
        }

        // Command-line entry points: open the race scene, (re)place one group, save. No dialogs.
        // Unity -batchmode -quit -projectPath . -executeMethod CommodoreCircuit.Interactables.EditorTools.InteractableTrackPlacer.BatchPlaceItemBoxes
        static void BatchPlaceItemBoxes() => BatchPlace(ItemBoxGroupName, PlaceItemBoxes, "item boxes");
        static void BatchPlaceTrackFeatures() => BatchPlace(FeatureGroupName, PlaceFeatures, "track features");
        static void BatchPlaceMoreHazards() => BatchPlace(MoreHazardsGroupName, PlaceMoreHazards, "extra hazards");

        static void BatchPlace(string groupName, System.Func<RaceTrack, GameObject, int> place, string what)
        {
            var scene = EditorSceneManager.OpenScene(RaceScene, OpenSceneMode.Single);
            var track = Object.FindFirstObjectByType<RaceTrack>();
            if (track == null) { Debug.LogError("[Commodore Circuit] No RaceTrack in " + RaceScene); return; }
            track.Load();
            if (!track.IsReady) { Debug.LogError("[Commodore Circuit] RaceTrack has no data."); return; }

            foreach (var root in scene.GetRootGameObjects())
                if (root.name == groupName) Object.DestroyImmediate(root);
            Physics.SyncTransforms();
            var group = new GameObject(groupName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(group, scene);

            int placed = place(track, group);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Commodore Circuit] Placed {placed} {what} in {RaceScene} and saved it.");
            foreach (Transform child in group.transform)
                Debug.Log($"[Commodore Circuit]   {child.name} at {child.position}");
        }

        // Proximity hazards: start the run early enough that the hazard is about halfway
        // across when a racer at full speed arrives. tell + half the crossing, times speed.
        static bool Retime(PathMover path)
        {
            if (path.activation != PathMover.Activation.Proximity || path.waypoints == null || path.speed <= 0f) return false;
            float length = 0f;
            for (int i = 1; i < path.waypoints.Length; i++)
                if (path.waypoints[i - 1] && path.waypoints[i])
                    length += Vector3.Distance(path.waypoints[i - 1].position, path.waypoints[i].position);
            float radius = (path.tellDuration + 0.5f * length / path.speed) * RacerSpeed;
            Undo.RecordObject(path, "Make Track Harder");
            path.triggerRadius = Mathf.Round(Mathf.Clamp(radius, 12f, 45f));
            // Shorter rests, so the next racer along doesn't get a free pass.
            path.cooldown = Mathf.Min(path.cooldown, 1.5f);
            if (PrefabUtility.IsPartOfPrefabInstance(path)) PrefabUtility.RecordPrefabInstancePropertyModifications(path);
            return true;
        }

        static RaceTrack ReadyTrack()
        {
            var track = Object.FindFirstObjectByType<RaceTrack>();
            if (track == null)
            {
                EditorUtility.DisplayDialog("No race track", "Open the race scene (it needs a RaceTrack component) and try again.", "OK");
                return null;
            }

            track.Load();   // Awake doesn't run in edit mode.
            if (!track.IsReady)
            {
                EditorUtility.DisplayDialog("Race track not ready", "The RaceTrack has no track data (campus_track.json) assigned.", "OK");
                return null;
            }
            return track;
        }

        // A fresh, empty root object called name. Asks before replacing one that's already there.
        static bool ReplaceGroup(UnityEngine.SceneManagement.Scene scene, string name, out GameObject group)
        {
            group = null;
            GameObject existing = null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == name) { existing = root; break; }

            if (existing != null)
            {
                if (!EditorUtility.DisplayDialog("Replace interactables?",
                        $"The scene already has an \"{name}\" object. Replace it with a fresh layout? (Undo works.)",
                        "Replace", "Cancel"))
                    return false;
                Undo.DestroyObjectImmediate(existing);
            }

            Physics.SyncTransforms();
            group = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(group, "Place Interactables");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(group, scene);
            return true;
        }

        static bool PlaceSlot(RaceTrack track, Transform group, float startDistance, Slot slot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{InteractablePaths.Prefabs}/{slot.prefab}.prefab");
            if (prefab == null)
            {
                Debug.LogError($"[Commodore Circuit] Missing prefab {slot.prefab}. Run CommodoreCircuit > Interactables > Build Interactable Prefabs first.");
                return false;
            }

            Vector3 centre = track.PositionAt(startDistance + slot.lapFraction * track.LapLength);
            RaceTrack.TrackPoint here = track.Project(centre);
            Vector3 forward = here.Forward.sqrMagnitude > 0.001f ? here.Forward : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Quaternion facing = Quaternion.LookRotation(forward, Vector3.up);
            float lateral = Mathf.Clamp(slot.lateral, -(here.HalfWidth - 1f), here.HalfWidth - 1f);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            go.name = $"{slot.prefab} @ {slot.lapFraction:P0}";

            var path = go.GetComponent<PathMover>();
            var sprinkler = go.GetComponent<LawnSprinkler>();
            if (path != null)
            {
                // Hazards: prefab waypoints run along the root's local X, so facing the
                // race direction makes them cross the road left to right (flipped: right to left).
                if (slot.flip) facing *= Quaternion.Euler(0f, 180f, 0f);
                go.transform.SetPositionAndRotation(Ground(centre + right * lateral), facing);
                float span = slot.prefab == "LostFreshman" ? here.HalfWidth * 0.6f   // wanders in the road, doesn't cross it
                    : slot.prefab == "CampusGolfCart" ? here.HalfWidth + 2.2f        // long: park it fully off the road
                    : here.HalfWidth + 1.5f;                                         // starts just off the edge, out of the way
                SpanWaypoints(path, span);
            }
            else if (sprinkler != null)
            {
                // Just off the edge of the road (left for a negative lateral), aimed across it,
                // with a jet that reaches nearly to the far side.
                float side = slot.lateral < 0f ? -1f : 1f;
                go.transform.SetPositionAndRotation(
                    Ground(centre + right * side * (here.HalfWidth + 0.35f)),
                    Quaternion.LookRotation(-right * side, Vector3.up));
                var parts = new System.Collections.Generic.List<Object> { sprinkler };
                if (sprinkler.jetHitbox != null) parts.Add(sprinkler.jetHitbox);
                if (sprinkler.wetPatch != null) parts.Add(sprinkler.wetPatch);
                if (sprinkler.jet != null) parts.Add(sprinkler.jet);
                if (sprinkler.spray != null) parts.Add(sprinkler.spray);
                Undo.RecordObjects(parts.ToArray(), "Place Interactables");
                sprinkler.SetReach(2f * here.HalfWidth * 0.9f + 0.35f);
                foreach (var part in parts) PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            }
            else
            {
                // Pickups float at handlebar height; anything else (dash pads) lies on the road.
                bool floats = go.GetComponent<PowerUp>() != null || go.GetComponent<ItemBox>() != null;
                go.transform.SetPositionAndRotation(Ground(centre + right * lateral) + Vector3.up * (floats ? 0.85f : 0f), facing);
            }
            return true;
        }

        static void SpanWaypoints(PathMover path, float span)
        {
            var wps = path.waypoints;
            if (wps == null || wps.Length < 2) return;
            for (int i = 0; i < wps.Length; i++)
            {
                if (wps[i] == null) continue;
                Undo.RecordObject(wps[i], "Place Interactables");
                Vector3 local = wps[i].localPosition;
                local.x = Mathf.Lerp(-span, span, i / (float)(wps.Length - 1));
                local.z = 0f;
                wps[i].localPosition = local;
            }
            if (path.mover != null && wps[0] != null)
            {
                Undo.RecordObject(path.mover, "Place Interactables");
                path.mover.localPosition = wps[0].localPosition;
            }
        }

        // Drops a point onto whatever solid ground is under it. Starts only 2 m up so it
        // doesn't land on the roof of the Carmichael overhang.
        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            return p;
        }
    }
}
#endif
