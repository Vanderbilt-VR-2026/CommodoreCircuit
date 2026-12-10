using CommodoreCircuit.Characters;
using CommodoreCircuit.Interactables;
using UnityEngine;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// The force field from a Commodore Card (MealSwipe): a glowing bubble around the
    /// scooter and rider while the shield is up.
    ///
    ///   - Pops in when the card is collected, then pulses gently.
    ///   - Blinks for the last couple of seconds, so you know it's about to run out.
    ///   - When it blocks a hazard it flashes white and bursts outward, then it's gone.
    ///
    /// It's sized to the rider's height and weight (the lobby body board), so it covers them
    /// head to wheels. In first person you're inside it, so from there it's drawn very faintly
    /// and you can still see the road.
    ///
    /// Your own scooter and the bots read the shield from their RacerEffects. Other players'
    /// scooters (RemoteRacerVisual) get a copy driven by <see cref="FollowNetwork"/> instead.
    /// Built by CommodoreCircuit > Add Shield Bubble to Selected Scooter.
    /// </summary>
    public class ScooterShieldBubble : MonoBehaviour
    {
        [SerializeField] private Renderer bubble;
        [SerializeField] private Color color = new Color(0.35f, 0.85f, 1f, 1f);

        [Header("Timing")]
        [Tooltip("Seconds to pop in when the shield starts.")]
        [SerializeField] private float popIn = 0.3f;
        [Tooltip("Seconds to shrink away when the shield runs out.")]
        [SerializeField] private float popOut = 0.2f;
        [Tooltip("Seconds of white flash and burst when the shield blocks a hit.")]
        [SerializeField] private float blockBurst = 0.4f;
        [Tooltip("Start blinking this many seconds before the shield runs out.")]
        [SerializeField] private float warnSeconds = 2f;

        [Header("Size (at 100% height and weight)")]
        [Tooltip("Height of a standing rider's eyes above the scooter's origin (m).")]
        [SerializeField] private float riderEyeHeight = 1.7f;
        [Tooltip("Room above the eyes (m).")]
        [SerializeField] private float headroom = 0.55f;
        [Tooltip("Bottom of the bubble, relative to the scooter's origin (m).")]
        [SerializeField] private float bottom = -0.35f;
        [SerializeField] private float width = 1.3f;
        [SerializeField] private float length = 2.2f;

        [Header("Seen from inside (first person)")]
        [Tooltip("Overall strength from inside, compared with outside.")]
        [SerializeField, Range(0f, 1f)] private float insideIntensity = 0.25f;
        [SerializeField, Range(0f, 1f)] private float insideFill = 0.03f;
        [SerializeField, Range(0f, 1f)] private float insideLineStrength = 0.08f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int LineStrengthId = Shader.PropertyToID("_LineStrength");
        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private RacerEffects effects;
        private System.Func<float> networkTimeLeft;
        private System.Func<int> networkBlocks;
        private System.Func<Vector2> networkBody;
        private ScooterController localScooter;
        private bool networkShielded;
        private int networkBlockCount;
        private Material sharedMaterial, insideMaterial;
        private float baseFill, baseLineStrength;
        private MaterialPropertyBlock block;
        private Vector3 fullScale;
        private float shownSince = -1f;
        private float blockedAt = -1f;
        private float scale;

        private void Awake()
        {
            if (bubble == null) bubble = GetComponent<Renderer>();
            fullScale = bubble != null ? bubble.transform.localScale : Vector3.one;
            block = new MaterialPropertyBlock();
            if (bubble != null)
            {
                bubble.enabled = false;
                sharedMaterial = bubble.sharedMaterial;
                if (sharedMaterial != null)
                {
                    baseFill = sharedMaterial.HasProperty(FillId) ? sharedMaterial.GetFloat(FillId) : 0.06f;
                    baseLineStrength = sharedMaterial.HasProperty(LineStrengthId) ? sharedMaterial.GetFloat(LineStrengthId) : 0.35f;
                }
            }
        }

        /// <summary>
        /// Drive this bubble from another player's networked shield instead of a local RacerEffects.
        /// <paramref name="timeLeft"/> is the seconds of shield left (0 = none); <paramref name="blocks"/>
        /// counts the hits their shield has blocked, so each new one plays the burst;
        /// <paramref name="body"/> is their (height, weight), 1 = normal.
        /// </summary>
        public void FollowNetwork(System.Func<float> timeLeft, System.Func<int> blocks, System.Func<Vector2> body)
        {
            networkBody = body;
            networkTimeLeft = timeLeft;
            networkBlocks = blocks;
            networkShielded = false;
            networkBlockCount = blocks != null ? blocks() : 0;
        }

        // RacerEffects is added by ScooterController's Awake, so look for it once everything is awake.
        private void Start()
        {
            effects = GetComponentInParent<RacerEffects>();
            if (effects == null) return;
            localScooter = effects.GetComponent<ScooterController>();   // null on bots
            effects.onShieldStart.AddListener(OnShieldStart);
            effects.onShieldBlocked.AddListener(OnShieldBlocked);
        }

        private void OnDestroy()
        {
            if (insideMaterial != null) Destroy(insideMaterial);
            if (effects == null) return;
            effects.onShieldStart.RemoveListener(OnShieldStart);
            effects.onShieldBlocked.RemoveListener(OnShieldBlocked);
        }

        private void OnShieldStart()
        {
            shownSince = Time.time;
            blockedAt = -1f;
        }

        private void OnShieldBlocked() => blockedAt = Time.time;

        private void LateUpdate()
        {
            if (bubble == null) return;
            bool shielded;
            float timeLeft;
            if (effects != null)
            {
                shielded = effects.IsShielded;
                timeLeft = effects.ShieldTimeLeft;
            }
            else if (networkTimeLeft != null)
            {
                timeLeft = networkTimeLeft();
                shielded = timeLeft > 0f;
                if (shielded && !networkShielded) OnShieldStart();
                networkShielded = shielded;
                int blocks = networkBlocks != null ? networkBlocks() : 0;
                if (blocks != networkBlockCount)
                {
                    networkBlockCount = blocks;
                    OnShieldBlocked();
                }
            }
            else return;

            float now = Time.time;
            float intensity;
            Color c = color;

            if (blockedAt >= 0f && now - blockedAt < blockBurst)
            {
                // Burst: grows outward while fading from white back to nothing.
                float t = (now - blockedAt) / blockBurst;
                scale = 1f + 0.4f * t;
                intensity = 3f * (1f - t);
                c = Color.Lerp(Color.white, color, t);
            }
            else if (shielded)
            {
                // Pop in with a little overshoot, then a slow breathing pulse.
                float t = shownSince >= 0f ? Mathf.Clamp01((now - shownSince) / popIn) : 1f;
                scale = EaseOutBack(t);
                intensity = 1f + 0.2f * Mathf.Sin(now * 5f);
                if (timeLeft < warnSeconds && Mathf.Sin(now * 22f) < 0f) intensity *= 0.25f;
            }
            else
            {
                // After a block the burst was the goodbye; otherwise shrink away.
                if (blockedAt >= 0f) scale = 0f;
                scale = Mathf.MoveTowards(scale, 0f, Time.deltaTime / Mathf.Max(0.01f, popOut));
                intensity = scale;
            }

            bool visible = scale > 0.01f && intensity > 0.01f;
            bubble.enabled = visible;
            if (!visible) return;

            FitToRider();
            bubble.transform.localScale = fullScale * scale;
            bool inside = CameraIsInside();
            UseInsideMaterial(inside);
            if (inside) intensity *= insideIntensity;
            bubble.GetPropertyBlock(block);
            block.SetColor(ColorId, c);
            block.SetFloat(IntensityId, intensity);
            block.SetFloat(FillId, inside ? insideFill : baseFill);
            block.SetFloat(LineStrengthId, inside ? insideLineStrength : baseLineStrength);
            bubble.SetPropertyBlock(block);
        }

        // Tall enough for the rider's head, and wider for a heavier rider.
        private void FitToRider()
        {
            Vector2 body = Vector2.one;   // bots
            if (localScooter != null) body = new Vector2(BodySettings.Height, BodySettings.Weight);
            else if (networkBody != null) body = networkBody();

            float eyes = riderEyeHeight * body.x;
            // Your own headset may be higher than your chosen height suggests; cover it anyway.
            Camera cam = Camera.main;
            if (localScooter != null && !ThirdPersonView.Enabled && cam != null)
                eyes = Mathf.Max(eyes, localScooter.transform.InverseTransformPoint(cam.transform.position).y);
            float top = eyes + headroom;

            fullScale = new Vector3(width * Mathf.Lerp(1f, body.y, 0.7f), top - bottom, length * Mathf.Lerp(1f, body.y, 0.3f));
            bubble.transform.localPosition = new Vector3(0f, (top + bottom) * 0.5f, 0f);
        }

        private bool CameraIsInside()
        {
            Camera cam = Camera.main;
            if (cam == null) return false;
            Transform t = bubble.transform;
            Vector3 local = t.parent != null ? t.parent.InverseTransformPoint(cam.transform.position) : cam.transform.position;
            local -= t.localPosition;
            // In bubble radii along each axis (the sphere mesh has radius 0.5 before scaling).
            Vector3 n = new Vector3(local.x / (fullScale.x * 0.5f), local.y / (fullScale.y * 0.5f), local.z / (fullScale.z * 0.5f));
            return n.sqrMagnitude < 1.15f;
        }

        // From inside, every side faces away from the camera, so draw both sides on a copy of the
        // material for this bubble only.
        private void UseInsideMaterial(bool on)
        {
            if (sharedMaterial == null || !sharedMaterial.HasProperty(CullId)) return;
            if (on && insideMaterial == null)
            {
                insideMaterial = new Material(sharedMaterial) { name = sharedMaterial.name + " (Inside)" };
                insideMaterial.SetFloat(CullId, (float)UnityEngine.Rendering.CullMode.Off);
            }
            Material want = on ? insideMaterial : sharedMaterial;
            if (bubble.sharedMaterial != want) bubble.sharedMaterial = want;
        }

        private static float EaseOutBack(float t)
        {
            const float s = 1.7f;
            t -= 1f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }
    }
}
