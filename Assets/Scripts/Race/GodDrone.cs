using CommodoreCircuit.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// What you see of another player while they look over the course from the victory overlook: a little
    /// quadcopter in their colour with their character sitting on top, hovering where their eyes are.
    /// The drone is scaled by the viewer's size (a giant gets a giant drone), so it fits the world they look down on.
    /// <see cref="NetworkRacer"/> adds this to other players' racers at runtime; it stays hidden until the player
    /// is on the overlook (NetworkRacer.InGod).
    /// </summary>
    public class GodDrone : MonoBehaviour
    {
        private const float SmoothTime = 0.12f;
        private const float MaxWorldScale = 6f;

        /// <summary>
        /// How big a drone is in the world for a viewer of this size. A 30x giant would otherwise get a 14 m drone
        /// carrying a 55 m rider, which towers over everyone; it is kept to a size you can still take in.
        /// </summary>
        public static float WorldScaleFor(float viewScale) => Mathf.Clamp(viewScale, 1f, MaxWorldScale);

        private NetworkRacer racer;
        private Color color;
        private Transform root;
        private Transform body;
        private readonly Transform[] rotors = new Transform[4];
        private CharacterModel character;
        private Material bodyMaterial, glowMaterial;
        private Vector3 velocity, smoothedPosition, lastPosition;
        private float yaw, scale = 1f;
        private bool shown;
        private float bobPhase;

        // Preview: your own drone, shown in front of you so you can look at it (see VictoryOverlook, A / X / P).
        private bool preview;
        private int previewCharacter;
        private float previewSpin;
        private float loggedPosition;

        /// <summary>A drone for the local player, hovering in front of the camera and slowly turning. Destroy it to remove it.</summary>
        public static GodDrone CreatePreview(int characterIndex, Color playerColor)
        {
            var go = new GameObject("God Drone Preview");
            var drone = go.AddComponent<GodDrone>();
            drone.preview = true;
            drone.previewCharacter = characterIndex;
            drone.color = playerColor;
            return drone;
        }

        private int CharacterNumber => preview ? CharacterSelection.Index : racer.CharacterIndex;

        private void UpdatePreview()
        {
            Camera eyes = Camera.main;
            if (!eyes) { Debug.LogWarning("[GodDrone] No main camera to show the drone in front of."); return; }
            if (!root)
            {
                Build();
                Debug.Log($"[GodDrone] Preview built: {root.GetComponentsInChildren<Renderer>(true).Length} parts.");
                loggedPosition = 0f;
            }
            if (Time.unscaledTime > loggedPosition)
            {
                loggedPosition = Time.unscaledTime + 3f;
                Debug.Log($"[GodDrone] Preview at {root.position} (camera at {eyes.transform.position}, camera scale {eyes.transform.lossyScale.x:0.##}, drone scale {root.localScale.x:0.##}).");
            }
            root.gameObject.SetActive(true);

            float dt = Time.unscaledDeltaTime;
            // Sized and placed relative to YOUR eyes (the giant rig is scaled up, so a metre for you is 'cs' world units):
            // a normal-sized drone about 9 m in front of you, in the middle of your view, whatever you are doing in the race.
            float cs = Mathf.Max(0.01f, eyes.transform.lossyScale.x);
            float size = cs;
            Vector3 ahead = eyes.transform.forward;

            bobPhase += dt * 2.2f;
            previewSpin += 28f * dt;
            root.position = eyes.transform.position + ahead * (9f * cs) + Vector3.down * ((0.45f + Mathf.Sin(bobPhase) * 0.04f) * cs);
            root.rotation = Quaternion.Euler(0f, previewSpin, 0f);
            root.localScale = Vector3.one * size;
            body.localRotation = Quaternion.identity;

            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i]) rotors[i].Rotate(0f, (i % 2 == 0 ? 1f : -1f) * 2600f * dt, 0f, Space.Self);
            if (character && CharacterNumber != character.Index) character.Apply(CharacterNumber);
        }

        public void Init(NetworkRacer owner, Color playerColor)
        {
            racer = owner;
            color = playerColor;
        }

        private void LateUpdate()
        {
            if (preview) { UpdatePreview(); return; }

            bool live = racer && racer.IsLive && racer.InGod;
            if (!live)
            {
                if (shown) { root.gameObject.SetActive(false); shown = false; }
                return;
            }

            if (!root) Build();
            if (!shown)
            {
                // Appear exactly where they are instead of flying in from the old spot.
                root.gameObject.SetActive(true);
                shown = true;
                smoothedPosition = racer.GodPosition;
                lastPosition = smoothedPosition;
                velocity = Vector3.zero;
                yaw = racer.GodYaw;
                scale = Mathf.Max(0.1f, racer.GodScale);
            }

            float dt = Time.deltaTime;
            smoothedPosition = Vector3.SmoothDamp(smoothedPosition, racer.GodPosition, ref velocity, SmoothTime);
            yaw = Mathf.LerpAngle(yaw, racer.GodYaw, 1f - Mathf.Exp(-8f * dt));
            scale = Mathf.Lerp(scale, Mathf.Max(0.1f, racer.GodScale), 1f - Mathf.Exp(-4f * dt));

            // Their eyes are where the character's head goes: the drone hangs just below that.
            float headAboveDrone = CharacterBuilder.DroneTop + CharacterBuilder.TorsoLength + 0.18f;
            bobPhase += dt * 2.2f;
            float bob = Mathf.Sin(bobPhase) * 0.04f;

            // Tilt a little toward where it's moving, like a real drone.
            Vector3 move = (smoothedPosition - lastPosition) / Mathf.Max(dt, 1e-4f) / scale;
            lastPosition = smoothedPosition;
            Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * move;
            Quaternion tilt = Quaternion.Euler(Mathf.Clamp(local.z * 4f, -15f, 15f), 0f, Mathf.Clamp(-local.x * 4f, -15f, 15f));

            root.position = smoothedPosition - Vector3.up * (headAboveDrone + bob) * scale;
            root.rotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * scale;
            body.localRotation = tilt;

            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i]) rotors[i].Rotate(0f, (i % 2 == 0 ? 1f : -1f) * 2600f * dt, 0f, Space.Self);

            if (character && racer.CharacterIndex != character.Index) character.Apply(racer.CharacterIndex);
        }

        private void OnDestroy()
        {
            if (root) Destroy(root.gameObject);
            if (bodyMaterial) Destroy(bodyMaterial);
            if (glowMaterial) Destroy(glowMaterial);
        }

        private void Build()
        {
            // Not a child of the racer, so the racer's own pose (the scooter) doesn't move it.
            root = new GameObject("God Drone").transform;
            root.SetParent(null, false);
            body = new GameObject("Body").transform;
            body.SetParent(root, false);

            bodyMaterial = new Material(CharacterModel.Shared()) { name = "God Drone" };
            bodyMaterial.SetColor("_Tint", Color.Lerp(color, Color.white, 0.25f));
            glowMaterial = new Material(CharacterModel.Shared()) { name = "God Drone Glow" };
            glowMaterial.SetColor("_Tint", color);
            glowMaterial.SetFloat("_Ambient", 1f);

            AddMesh(body, "Shell", CharacterBuilder.DroneBody(), bodyMaterial);
            AddMesh(body, "Lights", CharacterBuilder.DroneGlow(), glowMaterial);
            Vector3[] motors = CharacterBuilder.DroneMotors();
            for (int i = 0; i < rotors.Length; i++)
            {
                rotors[i] = AddMesh(body, "Rotor " + (i + 1), CharacterBuilder.DroneRotor(), bodyMaterial);
                rotors[i].localPosition = new Vector3(motors[i].x, motors[i].y + 0.1f, motors[i].z);
            }

            // The player sits on top with their hips on the shell.
            character = CharacterModel.CreateSeated(body, CharacterNumber);
            character.transform.localPosition = new Vector3(0f, CharacterBuilder.DroneTop, -0.05f);
            character.AddMarker(color);

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = ShadowCastingMode.Off;
            root.gameObject.SetActive(false);
        }

        private static Transform AddMesh(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }
    }
}
