using System.Collections.Generic;
using System.IO;
using CommodoreCircuit.Lobby;
using Fusion;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Build Vending Machine
    ///
    /// With Lobby Scene open, builds a "Vending Corner" in the back-right corner of the classroom,
    /// where the stack of spare chairs used to be (the chairs are removed):
    ///   - a free, never-empty vending machine against the back wall, in black and Commodore gold:
    ///     glass front stocked with Kenney food-kit snacks, a 4 x 4 keypad whose buttons show a tiny
    ///     copy of their snack (same grid as the shelves), and a pickup tray at the bottom
    ///   - the Kenney furniture-kit trash can beside it; let go of a snack in it and it disappears
    /// It also (re)makes Assets/Prefabs/Lobby/Vending Item.prefab, the one networked snack prefab
    /// that holds every snack model (see VendingItem).
    ///
    /// The machine is drawn from simple boxes because the Kenney kits have no vending machine.
    /// Running it again replaces "Vending Corner". Undo (Cmd+Z) reverts the scene part (the prefab
    /// stays). Bake lighting afterwards so the machine gets baked light and shadows.
    /// </summary>
    public static class VendingMachineBuilder
    {
        private const string LobbyPath = "Assets/Scenes/Lobby Scene.unity";
        private const string RootName = "Vending Corner";
        private const string PrefabFolder = "Assets/Prefabs/Lobby";
        private const string ItemPrefabPath = PrefabFolder + "/Vending Item.prefab";
        private const string MaterialFolder = "Assets/Materials/Lobby/Vending";
        private const string FoodFolder = "Assets/Third Party/Kenney (models)/kenney_food-kit/Models/FBX format";
        private const string TrashCanModel = "Assets/Third Party/Kenney (models)/kenney_furniture-kit/Models/FBX format/trashcan.fbx";
        private const string GlassMaterial = "Assets/Materials/Lobby/Classroom/WindowGlass.mat";
        private const string SfxFolder = "Assets/Audio/SFX";

        // Shelf order: top row first, left to right. Drinks, candy, bakery, then the rest.
        // The keypad uses the same 4 x 4 grid, so a button sits in the same spot as its snack.
        private static readonly string[] Snacks =
        {
            "soda-can", "soda-bottle", "can-small", "carton-small",
            "candy-bar", "chocolate", "lollypop", "cookie-chocolate",
            "donut-sprinkles", "donut-chocolate", "muffin", "croissant",
            "bag", "cupcake", "cookie", "sandwich",
        };
        private const int Columns = 4;

        // Longest side of each model: in the hand, on the shelf, and on a keypad button.
        private const float HandSize = 0.16f;
        private const float ShelfSize = 0.12f;
        private const float IconSize = 0.035f;

        // The machine's origin is on the floor at the middle of its back; it faces +Z, into the room.
        // The back wall's inner face is z = -8 and the right wall's is x = 4.
        private static readonly Vector3 MachinePosition = new Vector3(3.3f, 0f, -7.98f);
        private static readonly Vector3 TrashCanPosition = new Vector3(2.4f, 0f, -7.7f);
        private const float TrashCanHeight = 0.7f;

        // Machine size and the glass display opening (machine-local).
        private const float Width = 0.95f, Height = 1.95f, Depth = 0.8f;
        private const float CavityLeft = -0.45f, CavityRight = 0.17f, CavityBottom = 0.55f, CavityTop = 1.75f, CavityBack = 0.3f;
        private const float TrayBottom = 0.1f, TrayTop = 0.34f, TrayBack = 0.5f;
        private static readonly float[] ShelfTops = { 1.47f, 1.19f, 0.91f, 0.63f };

        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        [MenuItem("CommodoreCircuit/Build Vending Machine")]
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

            var foods = new List<GameObject>();
            var missing = new List<string>();
            foreach (string snack in Snacks)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{FoodFolder}/{snack}.fbx");
                if (model) foods.Add(model);
                else missing.Add(snack);
            }
            if (missing.Count > 0)
            {
                EditorUtility.DisplayDialog("Kenney food models missing",
                    $"Couldn't find these in {FoodFolder}:\n{string.Join(", ", missing)}\n\nNothing was changed.", "OK");
                return;
            }

            Materials.Clear();
            EnsureFolder(MaterialFolder);
            EnsureFolder(PrefabFolder);

            // The prefab first, outside the Undo group: it's an asset, not part of the scene.
            GameObject itemPrefab = BuildItemPrefab(foods);

            Undo.SetCurrentGroupName("Build Vending Machine");
            int undoGroup = Undo.GetCurrentGroup();

            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == RootName) Undo.DestroyObjectImmediate(go);
            bool removedChairs = RemoveChairStack(scene);

            Transform root = new GameObject(RootName).transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Vending Machine");

            Transform machine = Child(root, "Vending Machine");
            machine.localPosition = MachinePosition;
            BuildCabinet(machine);
            BuildDisplay(machine, foods);
            VendingMachine vending = machine.gameObject.AddComponent<VendingMachine>();
            vending.itemPrefab = itemPrefab.GetComponent<NetworkObject>();
            vending.dispensePoint = Child(machine, "Dispense Point");
            vending.dispensePoint.localPosition = new Vector3((CavityLeft + CavityRight) / 2f, 0.24f, 0.65f);
            vending.pressClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/Button.wav");
            vending.dropClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/Bump.wav");
            BuildKeypad(machine, vending, foods);

            string trash = BuildTrashCan(root);

            MarkStatic(root);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root.gameObject;

            string msg = $"Built the vending machine ({Snacks.Length} snacks) and the trash can under \"{RootName}\"." +
                         (removedChairs ? " Removed the stack of spare chairs." : "") + trash +
                         $"\n\nSnack prefab: {ItemPrefabPath}." +
                         "\n\nBake again so the machine gets baked light: Window > Rendering > Lighting > Generate Lighting." +
                         "\n\nSave the scene (Cmd+S) to keep it, or Undo (Cmd+Z) to go back.";
            Debug.Log("[Lobby] " + msg);
            EditorUtility.DisplayDialog("Vending machine built", msg, "OK");
        }

        // ---------------------------------------------------------------- snack prefab

        // One networked prefab with every snack model as a child; VendingItem shows the chosen one.
        // Set up like the lobby apples: Rigidbody, XRGrabInteractable (instantaneous), XRGrabNetworkInteractable.
        private static GameObject BuildItemPrefab(List<GameObject> foods)
        {
            var root = new GameObject("Vending Item");
            try
            {
                var body = root.AddComponent<Rigidbody>();
                body.mass = 0.2f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                root.AddComponent<BoxCollider>();
                // Its RequireComponents add NetworkObject, NetworkTransform, XRGrabInteractable and XRGeneralGrabTransformer.
                root.AddComponent<XRGrabNetworkInteractable>();
                root.GetComponent<XRGrabInteractable>().movementType = XRBaseInteractable.MovementType.Instantaneous;

                // Anyone can grab one (and so take it over), and a player's snacks leave with them.
                NetworkObject networkObject = root.GetComponent<NetworkObject>();
                networkObject.Flags = networkObject.Flags.SetCurrentVersion()
                                      | NetworkObjectFlags.AllowStateAuthorityOverride
                                      | NetworkObjectFlags.DestroyWhenStateAuthorityLeaves;

                VendingItem item = root.AddComponent<VendingItem>();
                Transform models = Child(root.transform, "Models");
                item.models = new GameObject[foods.Count];
                item.colliderSizes = new Vector3[foods.Count];
                for (int i = 0; i < foods.Count; i++)
                {
                    Transform model = Fit(foods[i], models, Snacks[i], HandSize, false, out Vector3 size);
                    model.gameObject.SetActive(i == 0);
                    item.models[i] = model.gameObject;
                    item.colliderSizes[i] = size;
                }
                root.GetComponent<BoxCollider>().size = item.colliderSizes[0];

                return PrefabUtility.SaveAsPrefabAsset(root, ItemPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ---------------------------------------------------------------- machine

        private static void BuildCabinet(Transform machine)
        {
            Material body = Mat("VendingBlack", "1C1C1E", 0.45f);
            Material gold = Mat("CommodoreGold", "CFAE70", 0.55f);
            Material inside = Mat("VendingInterior", "ECEBE6", 0.3f, 0.6f);
            Material dark = Mat("VendingTray", "0E0E10", 0.2f);
            Material metal = Mat("VendingShelf", "B8BCC2", 0.6f);
            float hw = Width / 2f;

            // Solid blocks around the glass display and the pickup tray, so snacks and hands can't get inside.
            Block("Back", machine, -hw, hw, 0f, Height, 0f, CavityBack, body, true);
            Block("Side Left", machine, -hw, CavityLeft, 0f, Height, CavityBack, Depth, body, true);
            Block("Control Column", machine, CavityRight, hw, 0f, Height, CavityBack, Depth, body, true);
            Block("Top", machine, CavityLeft, CavityRight, CavityTop, Height, CavityBack, Depth, body, true);
            Block("Above Tray", machine, CavityLeft, CavityRight, TrayTop, CavityBottom, CavityBack, Depth, body, true);
            Block("Kick Plate", machine, CavityLeft, CavityRight, 0f, TrayBottom, CavityBack, Depth, body, true);
            Block("Tray Back", machine, CavityLeft, CavityRight, TrayBottom, TrayTop, CavityBack, TrayBack, dark, true);
            Block("Tray Side Left", machine, CavityLeft, CavityLeft + 0.03f, TrayBottom, TrayTop, TrayBack, Depth, body, true);
            Block("Tray Side Right", machine, CavityRight - 0.03f, CavityRight, TrayBottom, TrayTop, TrayBack, Depth, body, true);
            Block("Tray Floor", machine, CavityLeft + 0.03f, CavityRight - 0.03f, TrayBottom, TrayBottom + 0.005f, TrayBack, Depth, dark, false);
            Block("Tray Lip", machine, CavityLeft, CavityRight, TrayBottom - 0.01f, TrayBottom + 0.02f, Depth, Depth + 0.01f, gold, false);
            Label(machine, "TAKE YOUR SNACK", new Vector3((CavityLeft + CavityRight) / 2f, (TrayTop + CavityBottom) / 2f, Depth + 0.003f), new Vector2(0.5f, 0.06f), gold.color);

            // Glass front, lit back wall and four shelves with gold price strips.
            GameObject glass = Block("Glass", machine, CavityLeft, CavityRight, CavityBottom, CavityTop, Depth - 0.012f, Depth - 0.002f,
                AssetDatabase.LoadAssetAtPath<Material>(GlassMaterial) ?? Mat("VendingGlass", "DCEBF2", 0.95f), true);
            glass.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Block("Display Back", machine, CavityLeft, CavityRight, CavityBottom, CavityTop, CavityBack, CavityBack + 0.005f, inside, false);
            Block("Display Floor", machine, CavityLeft, CavityRight, CavityBottom, CavityBottom + 0.005f, CavityBack, Depth - 0.012f, metal, false);
            foreach (float y in ShelfTops)
            {
                Block("Shelf", machine, CavityLeft, CavityRight, y - 0.012f, y, CavityBack + 0.01f, Depth - 0.03f, metal, false);
                Block("Price Strip", machine, CavityLeft, CavityRight, y - 0.035f, y, Depth - 0.03f, Depth - 0.022f, gold, false);
            }

            // Gold trim and the sign across the top.
            Block("Trim Left", machine, -hw - 0.005f, -hw + 0.02f, 0f, Height, Depth - 0.01f, Depth + 0.005f, gold, false);
            Block("Trim Right", machine, hw - 0.02f, hw + 0.005f, 0f, Height, Depth - 0.01f, Depth + 0.005f, gold, false);
            Block("Sign", machine, -hw, hw, CavityTop + 0.02f, Height - 0.02f, Depth, Depth + 0.01f, gold, false);
            Label(machine, "COMMODORE SNACKS", new Vector3(0f, (CavityTop + Height) / 2f, Depth + 0.012f), new Vector2(0.85f, 0.11f), body.color);
        }

        // Two of each snack on its shelf spot, front and back, so the machine looks stocked.
        private static void BuildDisplay(Transform machine, List<GameObject> foods)
        {
            Transform display = Child(machine, "Display");
            for (int i = 0; i < foods.Count; i++)
            {
                Vector3 spot = SlotPosition(i);
                foreach (float z in new[] { 0.64f, 0.46f })
                {
                    Transform model = Fit(foods[i], display, Snacks[i], ShelfSize, true, out _);
                    model.localPosition = new Vector3(spot.x, spot.y, z);
                }
            }
        }

        // Shelf spot for snack i, at the shelf's top surface.
        private static Vector3 SlotPosition(int i)
        {
            float column = (CavityRight - CavityLeft) / Columns;
            return new Vector3(CavityLeft + column * (i % Columns + 0.5f), ShelfTops[i / Columns], 0f);
        }

        private static void BuildKeypad(Transform machine, VendingMachine vending, List<GameObject> foods)
        {
            Material panel = Mat("VendingPanel", "2E2F33", 0.4f);
            Material cap = Mat("VendingButton", "F4F3EE", 0.5f);
            Material gold = Mat("CommodoreGold", "CFAE70", 0.55f);
            float centerX = (CavityRight + Width / 2f) / 2f;

            Block("Keypad Panel", machine, centerX - 0.13f, centerX + 0.13f, 1.0f, 1.7f, Depth, Depth + 0.005f, panel, false);
            Label(machine, "PICK A SNACK", new Vector3(centerX, 1.64f, Depth + 0.007f), new Vector2(0.24f, 0.04f), gold.color);
            Label(machine, "FREE", new Vector3(centerX, 1.23f, Depth + 0.007f), new Vector2(0.12f, 0.035f), new Color(0.4f, 1f, 0.5f));
            Block("Coin Slot", machine, centerX - 0.008f, centerX + 0.008f, 1.08f, 1.16f, Depth + 0.005f, Depth + 0.012f, Mat("VendingTray", "0E0E10", 0.2f), false);

            Transform keypad = Child(machine, "Keypad");
            for (int i = 0; i < foods.Count; i++)
            {
                int row = i / Columns, column = i % Columns;
                Transform button = Child(keypad, $"Button {i + 1} ({Snacks[i]})");
                button.localPosition = new Vector3(centerX + (column - 1.5f) * 0.062f, 1.55f - row * 0.075f, Depth + 0.005f);

                // The collider stays put; only the cap and its icon sink in when pressed.
                BoxCollider collider = button.gameObject.AddComponent<BoxCollider>();
                collider.center = new Vector3(0f, 0f, 0.015f);
                collider.size = new Vector3(0.055f, 0.065f, 0.03f);

                Transform capRoot = Child(button, "Cap");
                Box("Face", capRoot, new Vector3(0f, 0f, 0.006f), new Vector3(0.05f, 0.06f, 0.012f), cap);
                Transform icon = Fit(foods[i], capRoot, "Icon", IconSize, false, out Vector3 iconSize);
                icon.localPosition = new Vector3(0f, 0f, 0.012f + iconSize.z / 2f);

                VendingButton vendingButton = button.gameObject.AddComponent<VendingButton>();
                vendingButton.machine = vending;
                vendingButton.itemIndex = i;
                vendingButton.cap = capRoot;
            }
        }

        // ---------------------------------------------------------------- trash can

        private static string BuildTrashCan(Transform root)
        {
            Transform can = Child(root, "Trash Can");
            can.localPosition = TrashCanPosition;

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(TrashCanModel);
            Vector3 size;
            if (model)
                Fit(model, can, "Model", 1f, true, out size, TrashCanHeight);
            else
            {
                size = new Vector3(0.4f, TrashCanHeight, 0.4f);
                Box("Model", can, new Vector3(0f, TrashCanHeight / 2f, 0f), size, Mat("VendingPanel", "2E2F33", 0.4f));
            }

            // A dark disc on top reads as the opening.
            GameObject hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hole.name = "Opening";
            Object.DestroyImmediate(hole.GetComponent<Collider>());
            hole.transform.SetParent(can, false);
            hole.transform.localPosition = new Vector3(0f, size.y + 0.002f, 0f);
            hole.transform.localScale = new Vector3(size.x * 0.75f, 0.002f, size.z * 0.75f);
            hole.GetComponent<MeshRenderer>().sharedMaterial = Mat("VendingTray", "0E0E10", 0.2f);

            // Solid bottom half (so you bump into it); the trigger covers the top half and a bit above the rim.
            BoxCollider solid = can.gameObject.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, size.y * 0.25f, 0f);
            solid.size = new Vector3(size.x, size.y * 0.5f, size.z);

            Transform mouth = Child(can, "Trash Trigger");
            BoxCollider trigger = mouth.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, size.y * 0.75f + 0.05f, 0f);
            trigger.size = new Vector3(size.x * 1.1f, size.y * 0.5f + 0.1f, size.z * 1.1f);
            VendingTrashCan trash = mouth.gameObject.AddComponent<VendingTrashCan>();
            trash.trashClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/Ting.mp3");

            return model ? "" : $" The Kenney trash can ({TrashCanModel}) wasn't found, so it's a plain box.";
        }

        // ---------------------------------------------------------------- scene

        // The spare chairs built by ClassroomLobbyBuilder stood where the machine goes.
        private static bool RemoveChairStack(Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name != "Classroom") continue;
                Transform stack = go.transform.Find("Chair Stack");
                if (stack == null) return false;
                Undo.DestroyObjectImmediate(stack.gameObject);
                return true;
            }
            return false;
        }

        // Static for the bake, lit by the room's light probes. Buttons move and text is rebuilt at runtime, so they stay dynamic.
        private static void MarkStatic(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponentInParent<VendingButton>() || t.GetComponent<TextMeshPro>()) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                if (t.TryGetComponent(out MeshRenderer r)) r.receiveGI = ReceiveGI.LightProbes;
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// A plain copy of a model, scaled so its longest side is maxSize (or its height is
        /// height, when given), inside a holder. The holder's origin is the model's bottom centre
        /// (anchorBottom) or its centre. size is the scaled bounding box.
        /// </summary>
        private static Transform Fit(GameObject source, Transform parent, string name, float maxSize, bool anchorBottom, out Vector3 size, float height = 0f)
        {
            Transform holder = Child(parent, name);
            GameObject copy = Object.Instantiate(source);
            copy.name = source.name;
            foreach (Animator a in copy.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            // Measure at the origin with the model's own import rotation and scale.
            copy.transform.position = Vector3.zero;
            Bounds b = RendererBounds(copy);
            float scale = height > 0f ? height / Mathf.Max(b.size.y, 0.001f)
                                      : maxSize / Mathf.Max(b.size.x, b.size.y, b.size.z, 0.001f);
            Vector3 pivot = anchorBottom ? new Vector3(b.center.x, b.min.y, b.center.z) : b.center;

            copy.transform.SetParent(holder, false);
            copy.transform.localScale *= scale;
            copy.transform.localPosition = -pivot * scale;
            foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true))
                r.shadowCastingMode = maxSize < 0.05f ? ShadowCastingMode.Off : ShadowCastingMode.On;

            size = b.size * scale;
            return holder;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one * 0.1f);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        // Box between two corners, in the parent's space.
        private static GameObject Block(string name, Transform parent, float x0, float x1, float y0, float y1, float z0, float z1, Material mat, bool keepCollider)
        {
            GameObject box = Box(name, parent, new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f), new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);
            if (keepCollider) box.AddComponent<BoxCollider>();
            return box;
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return box;
        }

        // Flat text on the machine's front. TextMeshPro reads from -Z, so it's turned to face +Z (the room).
        private static void Label(Transform parent, string text, Vector3 position, Vector2 size, Color color)
        {
            Transform t = Child(parent, "Label " + text);
            t.localPosition = position;
            t.localRotation = Quaternion.Euler(0f, 180f, 0f);
            TextMeshPro tmp = t.gameObject.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Bold;
            tmp.rectTransform.sizeDelta = size;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.05f;
            tmp.fontSizeMax = 10f;
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // URP Lit, made once in MaterialFolder and reused after that, so colour tweaks in the editor are kept.
        private static Material Mat(string name, string hex, float smoothness, float emission = 0f)
        {
            if (Materials.TryGetValue(name, out Material cached)) return cached;
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                ColorUtility.TryParseHtmlString("#" + hex, out Color color);
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission > 0f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", color * emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                AssetDatabase.CreateAsset(mat, path);
            }
            Materials[name] = mat;
            return mat;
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
