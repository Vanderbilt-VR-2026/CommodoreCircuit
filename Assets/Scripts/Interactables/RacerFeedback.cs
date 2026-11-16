using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// What the rider sees and hears when hazards and power-ups affect them. Listens to
    /// <see cref="RacerEffects"/> and never moves the scooter or the camera.
    ///
    ///   Hit            - red glow around the edge of view, fading out fast, plus a "bonk"
    ///   Shield         - gold ring on the ground around the scooter while it lasts
    ///   Shield blocks  - gold edge glow, the ring bursts outward, a "ding"
    ///   Speed cookie   - rising whoosh (the boost flame is ScooterBoostEffects)
    ///
    /// VR comfort: the edge glow only tints the outside of your view and never covers
    /// the centre, and nothing shakes. Haptics come from RacerEffects.
    /// Added to the scooter automatically by Scooter.ScooterController.
    /// </summary>
    [RequireComponent(typeof(RacerEffects))]
    public class RacerFeedback : MonoBehaviour
    {
        [Header("Edge glow")]
        public Color hitColor = new Color(0.95f, 0.12f, 0.1f, 0.6f);
        public Color blockColor = new Color(1f, 0.8f, 0.2f, 0.5f);
        public float glowSeconds = 0.4f;
        [Tooltip("Metres in front of the eyes. Must stay beyond the camera's near clip plane.")]
        public float glowDistance = 0.3f;

        [Header("Shield ring")]
        public Color shieldColor = new Color(1f, 0.8f, 0.2f, 0.7f);
        public float ringRadius = 1.1f;
        public float ringPulseSpeed = 4f;
        public float burstSeconds = 0.45f;
        [Tooltip("The last few seconds of the shield, the ring blinks as a warning.")]
        public float warnSeconds = 2f;

        [Header("Sounds (generated tones until real ones are assigned)")]
        public AudioClip hitClip;
        public AudioClip blockClip;
        public AudioClip shieldOnClip;
        public AudioClip shieldOffClip;
        public AudioClip boostClip;
        [Range(0f, 1f)] public float volume = 0.7f;

        RacerEffects effects;
        AudioSource audioSource;

        Transform glow;
        Material glowMat;
        Color glowColor;
        float glowT = -1f;
        Camera glowCamera;

        Transform ring;
        Material ringMat;
        float burstT = -1f;

        static Texture2D edgeTexture, ringTexture;

        void Awake()
        {
            effects = GetComponent<RacerEffects>();
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            if (hitClip == null) hitClip = RaceTones.Get(0.06f, 392f, 262f, 175f);
            if (blockClip == null) blockClip = RaceTones.Get(0.06f, 1568f, 1175f, 1568f);
            if (shieldOnClip == null) shieldOnClip = RaceTones.Get(0.07f, 587f, 784f, 1175f);
            if (shieldOffClip == null) shieldOffClip = RaceTones.Get(0.08f, 784f, 523f);
            if (boostClip == null) boostClip = RaceTones.Get(0.045f, 523f, 659f, 784f, 1047f, 1319f);
        }

        void OnEnable()
        {
            effects.onHit.AddListener(OnHit);
            effects.onBoost.AddListener(OnBoost);
            effects.onShieldStart.AddListener(OnShieldStart);
            effects.onShieldBlocked.AddListener(OnShieldBlocked);
            effects.onShieldEnd.AddListener(OnShieldEnd);
        }

        void OnDisable()
        {
            effects.onHit.RemoveListener(OnHit);
            effects.onBoost.RemoveListener(OnBoost);
            effects.onShieldStart.RemoveListener(OnShieldStart);
            effects.onShieldBlocked.RemoveListener(OnShieldBlocked);
            effects.onShieldEnd.RemoveListener(OnShieldEnd);
            if (glow != null) glow.gameObject.SetActive(false);
            if (ring != null) ring.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (glow != null) Destroy(glow.gameObject);
            if (ring != null) Destroy(ring.gameObject);
            if (glowMat != null) Destroy(glowMat);
            if (ringMat != null) Destroy(ringMat);
        }

        // ------------------------------------------------------------ events

        void OnHit(HazardHit hit)
        {
            Play(hitClip);
            Flash(hitColor);
        }

        void OnBoost(float duration) => Play(boostClip);

        void OnShieldStart()
        {
            Play(shieldOnClip);
            burstT = -1f;
            EnsureRing();
        }

        void OnShieldBlocked()
        {
            Play(blockClip);
            Flash(blockColor);
            burstT = 0f;        // the ring bursts outward and fades
        }

        void OnShieldEnd()
        {
            if (burstT < 0f) Play(shieldOffClip);   // ran out (a block already made its own sound)
        }

        void Play(AudioClip clip)
        {
            if (clip != null) audioSource.PlayOneShot(clip, volume);
        }

        // ------------------------------------------------------------ edge glow

        void Flash(Color color)
        {
            if (!EnsureGlow()) return;
            glowColor = color;
            glowT = 0f;
            glow.gameObject.SetActive(true);
        }

        bool EnsureGlow()
        {
            var cam = Camera.main;
            if (cam == null) return false;
            if (glow == null)
            {
                glowMat = MakeFxMaterial(EdgeTexture());
                if (glowMat == null) return false;
                glowMat.renderQueue = 4000;   // over everything else in the transparent pass
                glow = MakeQuad("Hit Edge Glow", glowMat);
            }
            if (glowCamera != cam)
            {
                glowCamera = cam;
                glow.SetParent(cam.transform, false);
                // Wide enough to reach past the edges of the headset's view at this distance.
                glow.localPosition = new Vector3(0f, 0f, glowDistance);
                glow.localRotation = Quaternion.identity;
                glow.localScale = new Vector3(glowDistance * 5f, glowDistance * 4.2f, 1f);
            }
            return true;
        }

        // ------------------------------------------------------------ shield ring

        void EnsureRing()
        {
            if (ring == null)
            {
                ringMat = MakeFxMaterial(RingTexture());
                if (ringMat == null) return;
                // Its own root object (not a scooter child) so RemoteRacerVisual never copies it.
                ring = MakeQuad("Shield Ring", ringMat);
            }
            ring.gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            UpdateGlow();
            UpdateRing();
        }

        void UpdateGlow()
        {
            if (glowT < 0f || glow == null) return;
            glowT += Time.deltaTime;
            float k = Mathf.Clamp01(glowT / glowSeconds);
            // Quick rise, slower fade.
            float a = k < 0.15f ? k / 0.15f : 1f - (k - 0.15f) / 0.85f;
            var c = glowColor;
            c.a *= Mathf.Clamp01(a);
            SetColor(glowMat, c);
            if (k >= 1f) { glowT = -1f; glow.gameObject.SetActive(false); }
        }

        void UpdateRing()
        {
            if (ring == null || !ring.gameObject.activeSelf) return;

            ring.SetPositionAndRotation(transform.position + Vector3.up * 0.04f, Quaternion.Euler(90f, 0f, 0f));

            if (burstT >= 0f)
            {
                burstT += Time.deltaTime;
                float k = Mathf.Clamp01(burstT / burstSeconds);
                ring.localScale = Vector3.one * (ringRadius * 2f * (1f + k * 1.5f));
                var c = shieldColor;
                c.a *= 1f - k;
                SetColor(ringMat, c);
                if (k >= 1f) { burstT = -1f; ring.gameObject.SetActive(false); }
                return;
            }

            if (!effects.IsShielded) { ring.gameObject.SetActive(false); return; }

            float left = effects.ShieldTimeLeft;
            bool blink = left < warnSeconds && Mathf.Repeat(Time.time * 6f, 1f) < 0.35f;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * ringPulseSpeed);
            ring.localScale = Vector3.one * (ringRadius * 2f * (0.97f + 0.03f * pulse));
            var col = shieldColor;
            col.a *= blink ? 0.2f : pulse;
            SetColor(ringMat, col);
        }

        // ------------------------------------------------------------ helpers

        static Transform MakeQuad(string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return go.transform;
        }

        static Material MakeFxMaterial(Texture2D tex)
        {
            var catalog = ItemCatalog.Instance;
            Material mat;
            if (catalog != null && catalog.fxMaterial != null)
            {
                mat = new Material(catalog.fxMaterial);
            }
            else
            {
                // Works in the editor; on Quest the shader variant may be stripped without the catalog's material.
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) return null;
                mat = new Material(shader);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
            }
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);   // visible from both sides
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            return mat;
        }

        static void SetColor(Material mat, Color c)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
        }

        /// <summary>White, clear in the middle, solid toward the corners.</summary>
        static Texture2D EdgeTexture()
        {
            if (edgeTexture != null) return edgeTexture;
            const int n = 64;
            edgeTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "EdgeGlow" };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);                    // 0 centre, ~1.41 corners
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.05f, d));
                edgeTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            edgeTexture.Apply();
            return edgeTexture;
        }

        /// <summary>White ring with a soft inner glow; clear outside.</summary>
        static Texture2D RingTexture()
        {
            if (ringTexture != null) return ringTexture;
            const int n = 128;
            ringTexture = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "ShieldRing" };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);                    // 0 centre, 1 at the ring's edge
                float band = Mathf.Clamp01(1f - Mathf.Abs(d - 0.9f) / 0.07f);
                float inner = d < 0.9f ? Mathf.SmoothStep(0f, 0.25f, d / 0.9f) : 0f;
                float a = Mathf.Max(band, inner);
                ringTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            ringTexture.Apply();
            return ringTexture;
        }
    }
}
