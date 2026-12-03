using System.Collections.Generic;
using CommodoreCircuit.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// The scooter paint jobs: the original Lemon, four more fruits (lime, orange, watermelon,
    /// strawberry) and an original campus-security patrol transporter (two big wheels, a column with a bag, a siren and a flashing beacon) that the bots wear by default.
    ///
    /// A skin repaints the Lemon model's materials (LemonYellow becomes the skin's main colour and
    /// LemonWhite its second colour) and adds a few extra parts (leaf and stem, seeds, a flashing
    /// light bar...) that are built at runtime. Nothing in the scene or prefabs has to change.
    ///
    /// Your pick is chosen on the lobby whiteboard, remembered between runs, applied to your scooter
    /// when the race scene loads, and sent to the other players by NetworkRacer so they see it too.
    /// </summary>
    public static class ScooterSkins
    {
        public const int Count = 6;
        /// <summary>The campus-security patrol transporter: the bots' default skin.</summary>
        public const int SecurityIndex = 5;
        public const string DecorName = "Skin Decor";
        private const string PrefKey = "CommodoreCircuit.ScooterSkin";

        public static readonly string[] Names = { "LEMON", "LIME", "ORANGE", "WATERMELON", "STRAWBERRY", "CAMPUS SECURITY" };
        public static readonly string[] Taglines =
        {
            "The original", "Zesty and green", "Citrus orange", "Seeds and stripes", "Berry fast", "Always on patrol",
        };

        /// <summary>Replaces the Lemon's yellow: fenders, rails, stem, hubs.</summary>
        public static readonly Color[] Primary =
        {
            new Color(1f, 0.84f, 0.05f), new Color(0.55f, 0.82f, 0.12f), new Color(1f, 0.5f, 0.05f),
            new Color(0.1f, 0.48f, 0.2f), new Color(0.86f, 0.08f, 0.16f), new Color(0.06f, 0.06f, 0.08f),
        };
        /// <summary>Replaces the Lemon's white: deck, fork, stem cover, rims.</summary>
        public static readonly Color[] Secondary =
        {
            new Color(0.96f, 0.96f, 0.93f), new Color(0.94f, 0.98f, 0.8f), new Color(1f, 0.92f, 0.78f),
            new Color(0.96f, 0.24f, 0.32f), new Color(1f, 0.86f, 0.9f), new Color(0.17f, 0.17f, 0.2f),
        };
        /// <summary>The little light on the display.</summary>
        public static readonly Color[] Indicator =
        {
            new Color(1f, 0.84f, 0.05f), new Color(0.7f, 1f, 0.2f), new Color(1f, 0.6f, 0.1f),
            new Color(1f, 0.4f, 0.5f), new Color(1f, 0.5f, 0.6f), new Color(1f, 0.7f, 0.1f),
        };

        private static int index = -1;
        private static readonly Dictionary<string, Material> variants = new Dictionary<string, Material>();

        /// <summary>Raised after the local player picks a different skin.</summary>
        public static event System.Action Changed;

        public static int Index
        {
            get
            {
                if (index < 0) index = Wrap(PlayerPrefs.GetInt(PrefKey, 0));
                return index;
            }
        }

        public static void Set(int value)
        {
            value = Wrap(value);
            if (value == Index) return;
            index = value;
            PlayerPrefs.SetInt(PrefKey, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Step(int direction) => Set(Index + direction);
        public static int Wrap(int value) => ((value % Count) + Count) % Count;

        // ------------------------------------------------------------------ equipping

        /// <summary>Repaints and decorates a real scooter (the one that has the Lemon model).</summary>
        public static void Equip(Transform scooterRoot, int skin)
        {
            Transform model = scooterRoot.Find("LemonScooterModel");
            if (!model) return;                                   // the placeholder box scooter has no skins

            // ScooterController moves the steering assembly under a steer pivot when it wakes up, so it is no
            // longer a child of the model: look for it anywhere under the scooter. Its position is the front
            // axle, which is what the skin's front parts are measured from.
            Transform front = FindDeep(scooterRoot, "FrontAssembly");
            Vector3 axle = front ? scooterRoot.InverseTransformPoint(front.position) : Vector3.zero;

            // The whole scooter, not just the model: the wheels hang off the scooter root, so a repaint
            // (or the security skin hiding the Lemon) must reach them too.
            Apply(scooterRoot, skin);
            AddDecor(model, front ? front : model, axle, skin);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        /// <summary>Repaints every Lemon material under 'root'. Safe to call again with another skin.</summary>
        public static void Apply(Transform root, int skin)
        {
            skin = Wrap(skin);
            bool hideLemon = skin == SecurityIndex;                // the patrol transporter replaces the whole scooter
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (IsDecor(renderer.transform, root)) continue;
                Material[] materials = renderer.sharedMaterials;
                bool changed = false, isLemon = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (!material) continue;
                    string baseName = BaseName(material.name);
                    if (!baseName.StartsWith("Lemon")) continue;
                    isLemon = true;
                    Material variant = Variant(material, baseName, skin);
                    if (variant != material) { materials[i] = variant; changed = true; }
                }
                if (changed) renderer.sharedMaterials = materials;

                if (!isLemon) continue;
                var marker = renderer.GetComponent<SkinHidden>();
                if (hideLemon)
                {
                    if (!marker) renderer.gameObject.AddComponent<SkinHidden>();
                    renderer.enabled = false;
                }
                else if (marker)
                {
                    renderer.enabled = true;
                    Destroy(marker);
                }
            }
        }

        /// <summary>True for a part a skin switched off (so a copy of the scooter still knows it exists).</summary>
        public static bool IsSkinHidden(Renderer renderer) => renderer && renderer.GetComponent<SkinHidden>();

        private static void Destroy(Object o) => Object.Destroy(o);

        public static bool IsDecor(Transform t, Transform root)
        {
            for (; t && t != root; t = t.parent)
                if (t.name == DecorName) return true;
            return false;
        }

        // "LemonYellow|2" and "LemonYellow (Instance)" both come from "LemonYellow".
        private static string BaseName(string materialName)
        {
            int bar = materialName.IndexOf('|');
            if (bar >= 0) materialName = materialName.Substring(0, bar);
            return materialName.Replace(" (Instance)", "").Trim();
        }

        private static Material Variant(Material source, string baseName, int skin)
        {
            Color color;
            Color? glow = null;
            switch (baseName)
            {
                case "LemonYellow": color = Primary[skin]; break;
                case "LemonWhite": color = Secondary[skin]; break;
                case "LemonIndicator": color = Indicator[skin]; glow = Indicator[skin] * 1.5f; break;
                default: return source;                           // tires, lights, grips stay as they are
            }

            string key = baseName + "|" + skin;
            if (variants.TryGetValue(key, out Material cached) && cached) return cached;

            var variant = new Material(source) { name = key };
            if (variant.HasProperty("_BaseColor")) variant.SetColor("_BaseColor", color);
            if (variant.HasProperty("_Color")) variant.SetColor("_Color", color);
            if (glow.HasValue && variant.HasProperty("_EmissionColor")) variant.SetColor("_EmissionColor", glow.Value);
            variants[key] = variant;
            return variant;
        }

        // ------------------------------------------------------------------ extra parts

        /// <summary>
        /// Adds the skin's extra parts. 'bodyParent' holds parts fixed to the scooter; 'frontParent' holds
        /// parts that turn with the bars, positioned relative to 'frontOrigin' (the front axle). For a flat
        /// copy of the scooter (other players' racers) pass the same parent twice and a zero origin.
        /// </summary>
        public static void AddDecor(Transform bodyParent, Transform frontParent, Vector3 frontOrigin, int skin)
        {
            skin = Wrap(skin);
            RemoveDecor(bodyParent);
            if (frontParent != bodyParent) RemoveDecor(frontParent);
            if (skin == 0) return;                                // the Lemon is the plain original

            var body = new LowPolyMesh();
            var front = new LowPolyMesh();
            var lights = new List<ScooterSkinDecor.Light>();
            var wheels = new List<ScooterSkinDecor.WheelPart>();
            var labels = new List<ScooterSkinDecor.Label>();
            ScooterSkinDecor.Build(skin, body, front, frontOrigin, lights, wheels, labels);

            Transform bodyRoot, frontRoot;
            if (frontParent == bodyParent)
            {
                body.Append(front);
                bodyRoot = frontRoot = MakeDecorRoot(bodyParent, body.ToMesh("Skin Decor " + skin));
            }
            else
            {
                bodyRoot = MakeDecorRoot(bodyParent, body.ToMesh("Skin Body Decor " + skin));
                frontRoot = MakeDecorRoot(frontParent, front.ToMesh("Skin Front Decor " + skin));
            }

            // Wheels that turn as the scooter rolls.
            foreach (var wheel in wheels)
            {
                var go = new GameObject("Skin Wheel");
                go.transform.SetParent(bodyRoot, false);
                go.transform.localPosition = wheel.Position;
                go.AddComponent<MeshFilter>().sharedMesh = wheel.Mesh.ToMesh("Skin Wheel");
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = CharacterModel.Shared();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                go.AddComponent<SkinWheelSpinner>().Radius = wheel.Radius;
            }

            // Flashing lights and lettering turn with the bars.
            if (lights.Count > 0)
            {
                var flasher = frontRoot.gameObject.AddComponent<SkinLightFlasher>();
                foreach (var light in lights) flasher.Add(frontRoot, light);
            }
            foreach (var label in labels) AddLabel(frontRoot, label);
        }

        private static Transform MakeDecorRoot(Transform parent, Mesh mesh)
        {
            var go = new GameObject(DecorName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CharacterModel.Shared();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go.transform;
        }

        private static void RemoveDecor(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name != DecorName) continue;
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
        }

        // Lettering on the front of the scooter (the badge on the security bag).
        private static void AddLabel(Transform parent, ScooterSkinDecor.Label label)
        {
            var canvasGo = new GameObject("Skin Label", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            canvasGo.transform.localPosition = label.Position;
            canvasGo.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasGo.transform;
            rect.sizeDelta = label.Size;
            rect.localScale = Vector3.one * 0.0005f;
            // The scooter's front faces +Z, so the lettering must read when looking at it from +Z.
            rect.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(rect, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = label.Text;
            text.fontSize = label.FontSize;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = label.Color;
            text.raycastTarget = false;
            var tr = text.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = tr.offsetMax = Vector2.zero;
        }

        // ------------------------------------------------------------------ start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            EquipScene();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EquipScene();

        // Every scooter in the scene wears the local player's pick. (Other players' copies are dressed by
        // RemoteRacerVisual, from the skin number NetworkRacer sends.)
        private static void EquipScene()
        {
            foreach (var scooter in Object.FindObjectsByType<ScooterController>(FindObjectsSortMode.None))
                Equip(scooter.transform, Index);
        }
    }

    /// <summary>Alternates two lights on the Campus Patrol light bar.</summary>
    public class SkinLightFlasher : MonoBehaviour
    {
        private struct Entry { public Material Material; public Color Bright; public Color Dim; public bool Odd; }
        private readonly List<Entry> entries = new List<Entry>();

        internal void Add(Transform parent, ScooterSkinDecor.Light light)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = light.Position;
            var mesh = new LowPolyMesh();
            mesh.Box(Matrix4x4.identity, light.Size, Color.white);
            go.AddComponent<MeshFilter>().sharedMesh = mesh.ToMesh("Patrol Light");
            var material = new Material(CharacterModel.Shared()) { name = "Patrol Light" };
            material.SetFloat("_Ambient", 1f);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            entries.Add(new Entry { Material = material, Bright = light.Color, Dim = light.Dim, Odd = entries.Count % 2 == 1 });
        }

        private void Update()
        {
            bool phase = Mathf.FloorToInt(Time.time * 6f) % 2 == 0;
            foreach (var e in entries)
                if (e.Material) e.Material.SetColor("_Tint", phase != e.Odd ? e.Bright : e.Dim);
        }

        private void OnDestroy()
        {
            foreach (var e in entries) if (e.Material) Destroy(e.Material);
        }
    }

    /// <summary>Marks a part that a skin switched off (see ScooterSkins.Apply).</summary>
    public class SkinHidden : MonoBehaviour { }

    /// <summary>Spins a skin's wheel as the scooter rolls forward.</summary>
    public class SkinWheelSpinner : MonoBehaviour
    {
        public float Radius = 0.24f;
        private Vector3 last;
        private float angle;

        private void OnEnable() => last = transform.position;

        private void LateUpdate()
        {
            Vector3 now = transform.position;
            Vector3 step = now - last;
            last = now;
            if (step.sqrMagnitude > 25f) return;                    // a teleport, not rolling
            Transform reference = transform.parent ? transform.parent : transform;
            angle += Vector3.Dot(step, reference.forward) / Mathf.Max(0.05f, Radius) * Mathf.Rad2Deg;
            transform.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }
    }
}
