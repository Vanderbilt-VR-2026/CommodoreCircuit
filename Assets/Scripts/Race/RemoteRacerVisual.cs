using CommodoreCircuit.Characters;
using CommodoreCircuit.Scooter;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// What you see of another racer: a copy of the scooter model plus a simple rider
    /// (body and head) in that player's color, which matches their scoreboard row.
    /// <see cref="NetworkRacer"/> adds this to other players' racers only, at runtime.
    ///
    /// The scooter is copied from this client's own scooter, so it always matches the
    /// Lemon model in the scene with no prefab to keep in sync. The copy has no colliders
    /// and no scripts: it can't block the ground raycast, walls, power-ups or hazards.
    /// To use a Mixamo rider later, replace BuildRider.
    /// </summary>
    public class RemoteRacerVisual : MonoBehaviour
    {
        private const float DeckHeight = 0.25f;
        private const float NeckDrop = 0.22f;

        private Transform head;
        private Color color;
        private CharacterModel character;
        private NetworkRacer racer;
        private Transform scooterModel;
        private int skin = -1;
        private bool built;
        private float nextTry;

        public void Init(Transform headTarget, Color playerColor)
        {
            head = headTarget;
            color = playerColor;
        }

        private void LateUpdate()
        {
            if (!built)
            {
                // Our scooter may not exist for a moment while the scene finishes loading.
                if (Time.unscaledTime < nextTry) return;
                nextTry = Time.unscaledTime + 0.5f;
                built = TryBuild();
                if (!built) return;
            }
            // The outfit arrives over the network; swap if this player changed it.
            if (character && racer && racer.IsLive && racer.CharacterIndex != character.Index)
                character.Apply(racer.CharacterIndex);
            // And how tall / heavy they made themselves.
            if (character && racer && racer.IsLive)
                character.SetBody(BodySettings.HeightFromPercent(racer.BodyHeightPercent), BodySettings.WeightFromPercent(racer.BodyWeightPercent));
            // Same for the scooter's paint job.
            if (scooterModel && racer && racer.IsLive && racer.SkinIndex != skin) DressScooter(racer.SkinIndex);
        }

        private bool TryBuild()
        {
            ScooterController source = RaceProgress.Local ? RaceProgress.Local.Scooter : null;
            if (!source) source = FindAnyObjectByType<ScooterController>();
            if (!source) return false;

            Material sample = CopyScooterModel(source.transform);
            BuildRider(sample);
            CopyShield(source.transform);
            // Bots have no network racer; they all patrol in the campus-security skin.
            DressScooter(GetComponent<BotRacer>() ? ScooterSkins.SecurityIndex : racer && racer.IsLive ? racer.SkinIndex : 0);
            return true;
        }

        // Repaint the copy and add the skin's extra parts (leaf, seeds, light bar...).
        private void DressScooter(int index)
        {
            skin = ScooterSkins.Wrap(index);
            ScooterSkins.Apply(scooterModel, skin);
            ScooterSkins.AddDecor(scooterModel, scooterModel, Vector3.zero, skin);
        }

        // A flat copy of every visible mesh on our scooter, posed the same relative to the
        // scooter root. The rider's rig, camera and controller models are left out.
        private Material CopyScooterModel(Transform scooter)
        {
            var model = new GameObject("Scooter Model").transform;
            model.SetParent(transform, false);
            scooterModel = model;
            Matrix4x4 toScooter = scooter.worldToLocalMatrix;
            Material sample = null;

            foreach (var source in scooter.GetComponentsInChildren<MeshRenderer>())
            {
                if ((!source.enabled && !ScooterSkins.IsSkinHidden(source)) || IsRiderPart(source.transform, scooter)) continue;
                var filter = source.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;

                Matrix4x4 m = toScooter * source.transform.localToWorldMatrix;
                var part = new GameObject(source.name).transform;
                part.SetParent(model, false);
                part.localPosition = m.GetColumn(3);
                part.localRotation = m.rotation;
                part.localScale = m.lossyScale;

                part.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = part.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = source.sharedMaterials;
                copy.shadowCastingMode = source.shadowCastingMode;
                if (!sample) sample = source.sharedMaterial;
            }
            return sample;
        }

        // The camera, the VR rig with the hands and controller models, and any HUD canvas.
        private static bool IsRiderPart(Transform t, Transform scooter)
        {
            for (; t && t != scooter; t = t.parent)
            {
                if (t.GetComponent<Camera>() || t.GetComponent<Canvas>() || t.GetComponent<ScooterHandlebar>()) return true;
                if (t.name == "VRRig" || t.name.EndsWith("HandAnchor") || t.name == "Third Person Rider") return true;
                if (t.name == ScooterSkins.DecorName) return true;   // rebuilt from the skin number instead
            }
            return false;
        }

        // Another player's Commodore Card bubble: a copy of ours, driven by their networked shield.
        // Bots get theirs from BotRacerEffects (they have a real RacerEffects), so skip them here.
        private void CopyShield(Transform scooter)
        {
            if (GetComponent<BotRacer>() || !racer) return;
            var original = scooter.GetComponentInChildren<ScooterShieldBubble>(true);
            if (!original) return;

            // Same pose relative to the scooter, under an anchor matching the bubble's parent, so the
            // bubble's own local transform (which it reads in Awake) stays exactly as on our scooter.
            var anchor = new GameObject(original.name + " Anchor").transform;
            anchor.SetParent(transform, false);
            Matrix4x4 m = scooter.worldToLocalMatrix * original.transform.parent.localToWorldMatrix;
            anchor.localPosition = m.GetColumn(3);
            anchor.localRotation = m.rotation;
            anchor.localScale = m.lossyScale;
            var copy = Instantiate(original.gameObject, anchor, false);
            copy.name = original.name;

            NetworkRacer source = racer;
            copy.GetComponent<ScooterShieldBubble>().FollowNetwork(
                () => source && source.IsLive ? source.ShieldLeft : 0f,
                () => source && source.IsLive ? source.ShieldBlocks : 0,
                () => source && source.IsLive
                    ? new Vector2(BodySettings.HeightFromPercent(source.BodyHeightPercent), BodySettings.WeightFromPercent(source.BodyWeightPercent))
                    : Vector2.one);
        }

        // The chosen character, riding on the scooter, with a gem in the player's colour above the head
        // that matches their scoreboard row.
        private void BuildRider(Material sample)
        {
            racer = GetComponent<NetworkRacer>();
            // Bots have no network racer: they all dress as campus security.
            int index = racer && racer.IsLive ? racer.CharacterIndex : GetComponent<BotRacer>() ? CharacterSelection.GuardIndex : 0;
            character = CharacterModel.Create(transform, index, head, new Vector3(0f, 1.7f, 0f));
            character.AddMarker(color);
        }

        private static Transform Primitive(PrimitiveType type, string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            // Remove the collider now, not at the end of the frame: our scooter's ground
            // raycast would otherwise hit it for one physics step.
            DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.On;
            if (material) renderer.sharedMaterial = material;
            return go.transform;
        }

        // Copy a scooter material, so the rider uses a shader that's already in the build.
        private static Material Tinted(Material sample, Color c)
        {
            if (!sample) return null;
            var m = new Material(sample) { name = "Rider " + ColorUtility.ToHtmlStringRGB(c) };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            return m;
        }

        private void OnDestroy()
        {
            // The tinted materials are ours; the copied scooter materials are shared assets.
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial && r.sharedMaterial.name.StartsWith("Rider ")) Destroy(r.sharedMaterial);
        }
    }
}
