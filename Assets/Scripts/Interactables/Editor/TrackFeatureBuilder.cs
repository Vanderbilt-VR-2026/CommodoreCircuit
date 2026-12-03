#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using static CommodoreCircuit.Interactables.EditorTools.ItemPrefabBuilder;

namespace CommodoreCircuit.Interactables.EditorTools
{
    /// <summary>
    /// Builds the extra track pieces from primitives (swap in Blender models later):
    ///   DashPad         - gold boost strip with sliding arrows (DashPad)
    ///   LawnSprinkler   - roadside sprinkler sweeping a jet across the road (Hazard + LawnSprinkler)
    ///   CampusGolfCart  - tour cart that drives across the road (PathMover + Hazard + GolfCartAnimator)
    /// Run through CommodoreCircuit > Interactables > Build Interactable Prefabs.
    /// </summary>
    public static class TrackFeatureBuilder
    {
        static readonly Color Gold = new Color(0.86f, 0.69f, 0.25f);
        static readonly Color Ink = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color Cream = new Color(0.95f, 0.92f, 0.82f);

        public static int Build(bool overwrite)
        {
            EnsureFolder(InteractablePaths.Materials);
            EnsureFolder(InteractablePaths.Prefabs);

            var gold = EnsureLit("CC_ItemGold", Gold, 0.8f, 0.7f);
            var ink = EnsureLit("CC_ItemInk", Ink, 0f, 0.3f);
            var cream = EnsureLit("CC_ItemPaper", Cream, 0f, 0.1f);
            var metal = EnsureLit("CC_FeatureMetal", new Color(0.45f, 0.47f, 0.5f), 0.7f, 0.5f);
            var green = EnsureLit("CC_FeatureGreen", new Color(0.12f, 0.35f, 0.16f), 0f, 0.3f);
            var glow = EnsureUnlit("CC_FeatureGlow", new Color(1f, 0.82f, 0.3f));
            var amber = EnsureUnlit("CC_FeatureAmber", new Color(1f, 0.55f, 0.05f));
            var drop = EnsureWaterDropMaterial();
            var puddle = EnsurePuddleMaterial();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(InteractablePaths.LabelFont);

            int made = 0;
            made += MakePrefab("DashPad", overwrite, root => BuildDashPad(root, ink, gold, glow));
            made += MakePrefab("LawnSprinkler", overwrite, root => BuildSprinkler(root, green, metal, gold, drop, puddle));
            made += MakePrefab("CampusGolfCart", overwrite, root => BuildGolfCart(root, cream, ink, gold, glow, amber, font));
            made += UpgradeSprinkler(drop, puddle);
            return made;
        }

        // ------------------------------------------------------------------ dash pad

        static void BuildDashPad(GameObject root, Material ink, Material gold, Material glow)
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            // Reaches up to the scooter's body box (0.4-1.0 m up).
            trigger.center = new Vector3(0f, 0.6f, 0f);
            trigger.size = new Vector3(2.2f, 1.2f, 2.8f);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Cube("Plate", visual, new Vector3(0f, 0.012f, 0f), new Vector3(2.2f, 0.02f, 3f), ink);
            Cube("RailLeft", visual, new Vector3(-1.05f, 0.016f, 0f), new Vector3(0.1f, 0.03f, 3f), gold);
            Cube("RailRight", visual, new Vector3(1.05f, 0.016f, 0f), new Vector3(0.1f, 0.03f, 3f), gold);

            const int count = 3;
            var chevrons = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                // A "^" pointing down the road (+Z): two bars meeting at the tip.
                var c = new GameObject($"Chevron_{i}").transform;
                c.SetParent(visual, false);
                c.localPosition = new Vector3(0f, 0.03f, 0f);
                Cube("Left", c, new Vector3(-0.38f, 0f, -0.2f), new Vector3(0.95f, 0.02f, 0.22f), glow)
                    .localRotation = Quaternion.Euler(0f, -40f, 0f);
                Cube("Right", c, new Vector3(0.38f, 0f, -0.2f), new Vector3(0.95f, 0.02f, 0.22f), glow)
                    .localRotation = Quaternion.Euler(0f, 40f, 0f);
                chevrons[i] = c;
            }

            var pad = root.AddComponent<DashPad>();
            pad.chevrons = chevrons;
            pad.scrollLength = 2.4f;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ sprinkler

        static void BuildSprinkler(GameObject root, Material green, Material metal, Material gold, Material drop, Material puddle)
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            Primitive(PrimitiveType.Cylinder, "Base", root.transform, new Vector3(0f, 0.04f, 0f), new Vector3(0.32f, 0.04f, 0.32f), green);

            var head = new GameObject("Head").transform;
            head.SetParent(root.transform, false);
            head.localPosition = new Vector3(0f, 0.08f, 0f);
            Primitive(PrimitiveType.Cylinder, "Riser", head, new Vector3(0f, 0.1f, 0f), new Vector3(0.07f, 0.1f, 0.07f), metal);
            Cube("Nozzle", head, new Vector3(0f, 0.21f, 0.06f), new Vector3(0.07f, 0.07f, 0.18f), gold);

            var hitObj = new GameObject("Jet Hitbox");
            hitObj.transform.SetParent(head, false);
            var hitbox = hitObj.AddComponent<BoxCollider>();
            hitbox.isTrigger = true;

            var hazard = root.AddComponent<Hazard>();
            hazard.slowDuration = 0.9f;
            hazard.slowMultiplier = 0.55f;
            hazard.knockback = 0f;
            hazard.rehitCooldown = 1.5f;
            hazard.stopsItems = false;

            var s = root.AddComponent<LawnSprinkler>();
            s.head = head;
            s.jetHitbox = hitbox;
            AddWater(root.transform, s, drop, puddle);
        }

        /// <summary>
        /// Sprinklers built before the particle water had a row of spheres and a flat oval.
        /// Swaps those for the new water in the existing prefab, so sprinklers already placed
        /// in the scene keep their spots. Does nothing once a prefab has the new water.
        /// </summary>
        static int UpgradeSprinkler(Material drop, Material puddle)
        {
            string path = $"{InteractablePaths.Prefabs}/LawnSprinkler.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return 0;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var s = root.GetComponent<LawnSprinkler>();
                if (s == null || s.head == null || s.jet != null) return 0;
                AddWater(root.transform, s, drop, puddle);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("[Commodore Circuit] Upgraded LawnSprinkler to particle water and a glossy puddle.");
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>(Re)makes the jet, spray and puddle on a sprinkler, removing any older water.</summary>
        static void AddWater(Transform root, LawnSprinkler s, Material drop, Material puddle)
        {
            Transform head = s.head;
            foreach (var old in new[] { "Droplets", "Jet", "Spray" })
            {
                var t = head.Find(old);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }
            foreach (var old in new[] { "Wet Patch", "Puddle" })
            {
                var t = root.Find(old);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            // Aim the nozzle where the water goes; the water leaves from its tip.
            float angle = s.launchAngle;
            var nozzle = head.Find("Nozzle");
            if (nozzle != null) nozzle.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            var tip = new Vector3(0f, 0.21f + 0.09f * Mathf.Sin(angle * Mathf.Deg2Rad), 0.06f + 0.09f * Mathf.Cos(angle * Mathf.Deg2Rad));

            // The stream: tight, bright streaks. The spray: wider, softer drops that wobble as they fall.
            s.jet = Water(head, "Jet", tip, angle, drop, cone: 2f, size: new Vector2(0.03f, 0.055f), alpha: 0.8f, max: 400, wobble: 0f);
            s.spray = Water(head, "Spray", tip, angle, drop, cone: 7f, size: new Vector2(0.035f, 0.08f), alpha: 0.55f, max: 300, wobble: 0.5f);

            // The puddle: a flat quad, facing up (Quad faces -Z; tipping it 90 on X points that up).
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Puddle";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(root, false);
            quad.transform.localPosition = new Vector3(0f, 0.012f, 4.5f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = puddle;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = true;
            s.wetPatch = quad.transform;

            s.SetReach(s.reach);
        }

        static ParticleSystem Water(Transform head, string name, Vector3 tip, float angle, Material mat,
            float cone, Vector2 size, float alpha, int max, float wobble)
        {
            var go = new GameObject(name);
            go.transform.SetParent(head, false);
            go.transform.localPosition = tip;
            go.transform.localRotation = Quaternion.Euler(-angle, 0f, 0f);   // the cone fires along its +Z

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;   // a sweep leaves a curved trail
            main.startLifetime = 1f;                                      // LawnSprinkler.SetReach sets speed and lifetime
            main.startSpeed = 10f;
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = new Color(0.9f, 0.96f, 1f, alpha);
            main.gravityModifier = 1f;
            main.maxParticles = max;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;                                   // LawnSprinkler drives this

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = cone;
            shape.radius = 0.01f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.4f));

            if (wobble > 0f)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = wobble;
                noise.frequency = 1.5f;
                noise.quality = ParticleSystemNoiseQuality.Low;       // cheap enough for Quest
            }

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Stretch;           // streaks along the direction of travel
            r.velocityScale = 0.03f;
            r.lengthScale = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        // ------------------------------------------------------------------ golf cart

        static void BuildGolfCart(GameObject root, Material body, Material ink, Material gold, Material glow, Material amber, TMP_FontAsset font)
        {
            // Same layout as the other crossing hazards: waypoints on the root, a Mover that travels.
            var mover = new GameObject("Mover");
            mover.transform.SetParent(root.transform, false);
            var rb = mover.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var path = root.AddComponent<PathMover>();
            path.mover = mover.transform;
            path.waypoints = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var w = new GameObject($"Waypoint_{i}").transform;
                w.SetParent(root.transform, false);
                w.localPosition = new Vector3(i * 10f, 0f, 0f);
                path.waypoints[i] = w;
            }
            path.activation = PathMover.Activation.Proximity;
            path.triggerRadius = 32f;
            path.tellDuration = 1f;
            path.speed = 4.5f;
            path.endBehavior = PathMover.EndBehavior.PingPong;
            path.cooldown = 2.5f;
            path.faceDirection = true;
            path.turnSpeed = 360f;

            // The model faces +Z (the way it drives).
            var m = new GameObject("Model").transform;
            m.SetParent(mover.transform, false);
            Cube("Chassis", m, new Vector3(0f, 0.45f, 0f), new Vector3(1.2f, 0.35f, 2.2f), body);
            Cube("Stripe", m, new Vector3(0f, 0.6f, 0f), new Vector3(1.22f, 0.06f, 2.22f), gold);
            Cube("Cowl", m, new Vector3(0f, 0.75f, 0.85f), new Vector3(1.1f, 0.3f, 0.45f), body);
            Cube("FrontSeat", m, new Vector3(0f, 0.72f, -0.15f), new Vector3(1.1f, 0.2f, 0.55f), ink);
            Cube("RearSeat", m, new Vector3(0f, 0.72f, -0.8f), new Vector3(1.1f, 0.2f, 0.5f), ink);
            Cube("Backrest", m, new Vector3(0f, 1.02f, -0.47f), new Vector3(1.1f, 0.45f, 0.1f), ink);
            foreach (var x in new[] { -0.55f, 0.55f })
            foreach (var z in new[] { 0.6f, -0.95f })
                Cube("Post", m, new Vector3(x, 1.3f, z), new Vector3(0.05f, 1.2f, 0.05f), ink);
            Cube("Roof", m, new Vector3(0f, 1.93f, -0.17f), new Vector3(1.3f, 0.06f, 1.9f), gold);
            var beacon = Primitive(PrimitiveType.Sphere, "Beacon", m, new Vector3(0f, 2.03f, -0.17f), Vector3.one * 0.18f, amber);
            Primitive(PrimitiveType.Sphere, "HeadlightL", m, new Vector3(-0.35f, 0.62f, 1.1f), Vector3.one * 0.13f, glow);
            Primitive(PrimitiveType.Sphere, "HeadlightR", m, new Vector3(0.35f, 0.62f, 1.1f), Vector3.one * 0.13f, glow);

            var wheels = new Transform[4];
            int k = 0;
            foreach (var x in new[] { -0.62f, 0.62f })
            foreach (var z in new[] { 0.75f, -0.75f })
            {
                var pivot = new GameObject("Wheel").transform;
                pivot.SetParent(m, false);
                pivot.localPosition = new Vector3(x, 0.22f, z);
                Primitive(PrimitiveType.Cylinder, "Tyre", pivot, Vector3.zero, new Vector3(0.44f, 0.08f, 0.44f), ink)
                    .localRotation = Quaternion.Euler(0f, 0f, 90f);
                Cube("Hub", pivot, new Vector3(x > 0 ? 0.085f : -0.085f, 0f, 0f), new Vector3(0.02f, 0.2f, 0.06f), gold);
                wheels[k++] = pivot;
            }

            // "CAMPUS TOURS" down both sides. TMP text reads from its -Z side.
            SideLabel(m, new Vector3(0.611f, 0.42f, 0f), -90f, font);
            SideLabel(m, new Vector3(-0.611f, 0.42f, 0f), 90f, font);

            var col = mover.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.9f, -0.05f);
            col.size = new Vector3(1.3f, 1.8f, 2.35f);

            var hazard = mover.AddComponent<Hazard>();
            hazard.slowDuration = 1.6f;
            hazard.slowMultiplier = 0.3f;
            hazard.knockback = 4.5f;
            hazard.rehitCooldown = 1.5f;

            var anim = mover.AddComponent<GolfCartAnimator>();
            anim.path = path;
            anim.wheels = wheels;
            anim.wheelRadius = 0.22f;
            anim.beacon = beacon.GetComponent<MeshRenderer>();
        }

        static void SideLabel(Transform parent, Vector3 pos, float yaw, TMP_FontAsset font)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = "CAMPUS TOURS";
            tmp.fontSize = 1.5f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.color = Ink;
            tmp.rectTransform.sizeDelta = new Vector2(2f, 0.25f);
        }

        // ------------------------------------------------------------------ materials

        static Material EnsureUnlit(string name, Color color)
        {
            string path = $"{InteractablePaths.Materials}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            mat = new Material(shader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>Soft round drop for the water particles (transparent, unlit).</summary>
        static Material EnsureWaterDropMaterial()
        {
            string path = $"{InteractablePaths.Materials}/CC_WaterDrop.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var tex = EnsureTexture("CC_WaterDrop", 64, (u, v) =>
            {
                float d = Mathf.Clamp01(Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f);
                float a = 1f - d;
                return a * a * (3f - 2f * a);
            });
            mat = MakeTransparentUnlit("CC_WaterDrop", new Color(0.85f, 0.93f, 1f, 1f), cullOff: true);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>
        /// Wet road: dark, see-through, very smooth URP Lit, so it picks up the sky and the
        /// sun like standing water. The texture gives it ragged edges and drier spots.
        /// LawnSprinkler fades its alpha as it wets and dries.
        /// </summary>
        static Material EnsurePuddleMaterial()
        {
            string path = $"{InteractablePaths.Materials}/CC_Puddle.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var tex = EnsureTexture("CC_Puddle", 256, (u, v) =>
            {
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float edge = 1f - d * 1.05f + (Fbm(u * 5f, v * 5f) - 0.47f) * 1.1f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.3f, edge));
                return a * (0.7f + 0.3f * Fbm(u * 11f + 7f, v * 11f + 3f));   // patchy: some spots wetter
            });

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { name = "CC_Puddle" };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            // Keep reflections bright even where the water is see-through.
            if (mat.HasProperty("_BlendModePreserveSpecular")) mat.SetFloat("_BlendModePreserveSpecular", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetShaderPassEnabled("ShadowCaster", false);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.09f, 0.11f, 0.13f, 0.8f));
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.95f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>A white texture whose alpha comes from alpha(u, v), saved as a PNG in the Textures folder.</summary>
        static Texture2D EnsureTexture(string name, int size, System.Func<float, float, float> alpha)
        {
            string path = $"{InteractablePaths.Textures}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            EnsureFolder(InteractablePaths.Textures);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / size, (y + 0.5f) / size))));
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Smooth random blobs (value noise, a few octaves), 0..~1.
        static float Fbm(float x, float y)
        {
            float sum = 0f, amp = 0.5f;
            for (int i = 0; i < 4; i++)
            {
                sum += amp * ValueNoise(x, y);
                x *= 2f; y *= 2f; amp *= 0.5f;
            }
            return sum / 0.9375f;
        }

        static float ValueNoise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }
    }
}
#endif
