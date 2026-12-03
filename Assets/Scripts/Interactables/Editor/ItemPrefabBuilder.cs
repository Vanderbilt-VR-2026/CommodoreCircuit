#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CommodoreCircuit.Interactables.EditorTools
{
    /// <summary>
    /// Builds the item system's prefabs from primitives (no Blender models needed yet):
    ///   ItemBox              - translucent gold box with "?" on each side
    ///   CommodoreCannonball  - gold ball with a trail (ItemProjectile)
    ///   TextbookTrap         - black-and-gold textbook (Hazard + TextbookTrap)
    /// plus their materials and the ItemCatalog asset the runtime scripts load.
    /// Run through CommodoreCircuit > Interactables > Build Interactable Prefabs.
    /// </summary>
    public static class ItemPrefabBuilder
    {
        static readonly Color Gold = new Color(0.86f, 0.69f, 0.25f);
        static readonly Color Ink = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color Paper = new Color(0.95f, 0.92f, 0.82f);

        public static int Build(bool overwrite, Material trailMat)
        {
            EnsureFolder(InteractablePaths.Materials);
            EnsureFolder(InteractablePaths.Prefabs);

            var fx = EnsureFxMaterial();
            var boxMat = EnsureBoxMaterial();
            var gold = EnsureLit("CC_ItemGold", Gold, 0.8f, 0.7f);
            var ink = EnsureLit("CC_ItemInk", Ink, 0f, 0.3f);
            var paper = EnsureLit("CC_ItemPaper", Paper, 0f, 0.1f);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(InteractablePaths.LabelFont);

            int made = 0;
            made += MakePrefab("ItemBox", overwrite, root => BuildItemBox(root, boxMat, font));
            made += MakePrefab("CommodoreCannonball", overwrite, root => BuildCannonball(root, gold, ink, trailMat));
            made += MakePrefab("TextbookTrap", overwrite, root => BuildTextbook(root, ink, paper, gold, font));
            made += MakePrefab("ThrownFrisbee", overwrite, root => BuildThrownFrisbee(root, trailMat));

            EnsureCatalog(fx, font);
            return made;
        }

        // ------------------------------------------------------------------ prefabs

        static void BuildItemBox(GameObject root, Material boxMat, TMP_FontAsset font)
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Vector3.one * 1.1f;            // a bit bigger than it looks: easy to grab in VR

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            Cube("Box", visual.transform, Vector3.zero, Vector3.one * 0.7f, boxMat);

            // A "?" on all four sides. TMP text faces away from its +Z.
            const float face = 0.352f;
            QuestionMark(visual.transform, new Vector3(0f, 0f, face), 180f, font);
            QuestionMark(visual.transform, new Vector3(0f, 0f, -face), 0f, font);
            QuestionMark(visual.transform, new Vector3(face, 0f, 0f), -90f, font);
            QuestionMark(visual.transform, new Vector3(-face, 0f, 0f), 90f, font);

            var box = root.AddComponent<ItemBox>();
            box.visuals = visual;
            var spin = root.AddComponent<FloatAndSpin>();
            spin.target = visual.transform;
            spin.spinSpeed = 60f;
            spin.bobHeight = 0.06f;
        }

        static void QuestionMark(Transform parent, Vector3 pos, float yaw, TMP_FontAsset font)
        {
            var go = new GameObject("QuestionMark");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = "?";
            tmp.fontSize = 5f;                             // TMP 3D: about 0.5 m line height
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Ink;
            tmp.rectTransform.sizeDelta = new Vector2(0.7f, 0.7f);
        }

        static void BuildCannonball(GameObject root, Material gold, Material ink, Material trailMat)
        {
            var ball = Primitive(PrimitiveType.Sphere, "Ball", root.transform, Vector3.zero, Vector3.one * 0.4f, gold);
            // A dark band so the spin reads.
            Primitive(PrimitiveType.Cylinder, "Band", ball, Vector3.zero, new Vector3(1.02f, 0.06f, 1.02f), ink)
                .localRotation = Quaternion.Euler(0f, 0f, 90f);

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.2f;
            trail.minVertexDistance = 0.05f;
            trail.widthMultiplier = 0.3f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Gold, 0f), new GradientColorKey(Gold, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) },
            };
            if (trailMat != null) trail.sharedMaterial = trailMat;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var p = root.AddComponent<ItemProjectile>();
            p.spinner = ball;
        }

        static void BuildTextbook(GameObject root, Material ink, Material paper, Material gold, TMP_FontAsset font)
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            // Tall enough to reach the scooter's body box, which rides 0.4-1.0 m up.
            trigger.center = new Vector3(0f, 0.35f, 0f);
            trigger.size = new Vector3(0.75f, 0.7f, 0.85f);

            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            model.localScale = Vector3.one * 1.3f;
            Cube("CoverBottom", model, new Vector3(0f, 0.0075f, 0f), new Vector3(0.42f, 0.015f, 0.56f), ink);
            Cube("Pages", model, new Vector3(0.012f, 0.045f, 0f), new Vector3(0.39f, 0.06f, 0.54f), paper);
            Cube("CoverTop", model, new Vector3(0f, 0.0825f, 0f), new Vector3(0.42f, 0.015f, 0.56f), ink);
            Cube("Spine", model, new Vector3(-0.2f, 0.045f, 0f), new Vector3(0.025f, 0.09f, 0.56f), gold);

            // Gold "V" on the cover, lying flat and readable from above.
            var v = new GameObject("CoverV");
            v.transform.SetParent(model, false);
            v.transform.localPosition = new Vector3(0.02f, 0.0915f, 0f);
            v.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var tmp = v.AddComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = "V";
            tmp.fontSize = 2.6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Gold;
            tmp.rectTransform.sizeDelta = new Vector2(0.35f, 0.35f);

            var hazard = root.AddComponent<Hazard>();
            hazard.slowDuration = 1.2f;
            hazard.slowMultiplier = 0.35f;
            hazard.knockback = 0f;
            hazard.rehitCooldown = 1f;
            root.AddComponent<TextbookTrap>().model = model;
        }

        /// <summary>The Stray Frisbee's model, thrown: spins flat at handlebar height and curves toward the racer ahead.</summary>
        static void BuildThrownFrisbee(GameObject root, Material trailMat)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{InteractablePaths.Models}/StrayFrisbee.fbx");
            if (fbx == null) throw new Exception($"Missing model {InteractablePaths.Models}/StrayFrisbee.fbx");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(InteractablePaths.Material);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            model.transform.SetParent(root.transform, false);
            if (mat != null)
                foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.minVertexDistance = 0.05f;
            trail.widthMultiplier = 0.3f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Gold, 0f), new GradientColorKey(Gold, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) },
            };
            if (trailMat != null) trail.sharedMaterial = trailMat;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var p = root.AddComponent<ItemProjectile>();
            p.speed = 22f;
            p.hoverHeight = 0.7f;              // handlebar height, never face height
            p.radius = 0.25f;
            p.lifetime = 3.5f;
            p.maxBounces = 0;                  // breaks on the first wall
            p.slowDuration = 0.9f;             // a bit softer than the cannon, but it finds you
            p.slowMultiplier = 0.45f;
            p.homingTurnRate = 110f;
            p.homingRange = 30f;
            p.homingCone = 50f;
            p.spinner = InteractableUtil.FindDeep(model.transform, "Disc") ?? model.transform;
            p.spinSpeed = 900f;
            p.spinAxis = Vector3.up;
        }

        // ------------------------------------------------------------------ catalog

        static void EnsureCatalog(Material fx, TMP_FontAsset font)
        {
            EnsureFolder(InteractablePaths.ItemResources);
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(InteractablePaths.Catalog);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ItemCatalog>();
                AssetDatabase.CreateAsset(catalog, InteractablePaths.Catalog);
            }
            catalog.speedCookie = LoadPrefab("SpeedCookie");
            catalog.mealSwipe = LoadPrefab("MealSwipe");
            catalog.cannonball = LoadPrefab("CommodoreCannonball");
            catalog.textbook = LoadPrefab("TextbookTrap");
            catalog.frisbee = LoadPrefab("ThrownFrisbee");
            catalog.fxMaterial = fx;
            catalog.labelFont = font;
            EditorUtility.SetDirty(catalog);
        }

        static GameObject LoadPrefab(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{InteractablePaths.Prefabs}/{name}.prefab");

        // ------------------------------------------------------------------ materials

        /// <summary>Transparent, unlit, two-sided. Copied at runtime for the hit glow and shield ring.</summary>
        static Material EnsureFxMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(InteractablePaths.FxMaterial);
            if (mat != null) return mat;
            mat = MakeTransparentUnlit("CC_FX", Color.white, cullOff: true);
            AssetDatabase.CreateAsset(mat, InteractablePaths.FxMaterial);
            return mat;
        }

        static Material EnsureBoxMaterial()
        {
            string path = $"{InteractablePaths.Materials}/CC_ItemBox.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var c = Gold;
            c.a = 0.55f;
            mat = MakeTransparentUnlit("CC_ItemBox", c, cullOff: false);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        internal static Material MakeTransparentUnlit(string name, Color color, bool cullOff)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);      // transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);          // alpha
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", cullOff ? 0f : 2f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }

        internal static Material EnsureLit(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{InteractablePaths.Materials}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ helpers

        internal static int MakePrefab(string name, bool overwrite, Action<GameObject> configure)
        {
            string path = $"{InteractablePaths.Prefabs}/{name}.prefab";
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return 0;
            var root = new GameObject(name);
            try
            {
                configure(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            return 1;
        }

        internal static Transform Cube(string name, Transform parent, Vector3 pos, Vector3 size, Material mat) =>
            Primitive(PrimitiveType.Cube, name, parent, pos, size, mat);

        internal static Transform Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go.transform;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
#endif
