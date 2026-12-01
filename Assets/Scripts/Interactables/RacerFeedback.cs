using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// What the rider sees and hears when hazards and power-ups affect them, on top of
    /// what other scripts already do. Listens to <see cref="RacerEffects"/> and never
    /// moves the scooter or the camera.
    ///
    ///   Hit            - red glow around the edge of view, fading out fast
    ///   Shield blocks  - gold edge glow and a "ding"
    ///   Shield runs out - a falling two-note tone
    ///
    /// Left to other scripts (so nothing doubles up):
    ///   - the shield itself and its burst: Scooter.ScooterShieldBubble
    ///   - the spin on a hit: Scooter.ScooterSpinOut
    ///   - hazard and pickup sounds: the Hazard's Hit Audio / PowerUp's Pickup Audio
    ///     (CommodoreCircuit > Interactables > Add Sounds To Interactable Prefabs). A hit
    ///     from something with no sound of its own (another player's cannonball) gets a
    ///     placeholder "bonk" here instead.
    ///   - the Speed Cookie flame: Scooter.ScooterBoostEffects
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

        [Header("Sounds (generated tones until real ones are assigned)")]
        [Tooltip("Only for hits from something with no sound of its own, e.g. another player's cannonball.")]
        public AudioClip fallbackHitClip;
        public AudioClip blockClip;
        public AudioClip shieldOffClip;
        [Range(0f, 1f)] public float volume = 0.7f;

        RacerEffects effects;
        AudioSource audioSource;

        Transform glow;
        Material glowMat;
        Color glowColor;
        float glowT = -1f;
        Camera glowCamera;
        bool blocked;

        static Texture2D edgeTexture;

        void Awake()
        {
            effects = GetComponent<RacerEffects>();
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            if (fallbackHitClip == null) fallbackHitClip = RaceTones.Get(0.06f, 392f, 262f, 175f);
            if (blockClip == null) blockClip = RaceTones.Get(0.06f, 1568f, 1175f, 1568f);
            if (shieldOffClip == null) shieldOffClip = RaceTones.Get(0.08f, 784f, 523f);
        }

        void OnEnable()
        {
            effects.onHit.AddListener(OnHit);
            effects.onShieldStart.AddListener(OnShieldStart);
            effects.onShieldBlocked.AddListener(OnShieldBlocked);
            effects.onShieldEnd.AddListener(OnShieldEnd);
        }

        void OnDisable()
        {
            effects.onHit.RemoveListener(OnHit);
            effects.onShieldStart.RemoveListener(OnShieldStart);
            effects.onShieldBlocked.RemoveListener(OnShieldBlocked);
            effects.onShieldEnd.RemoveListener(OnShieldEnd);
            if (glow != null) glow.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (glow != null) Destroy(glow.gameObject);
            if (glowMat != null) Destroy(glowMat);
        }

        // ------------------------------------------------------------ events

        void OnHit(HazardHit hit)
        {
            bool hasOwnSound = hit.source != null && hit.source.hitAudio != null && hit.source.hitAudio.clip != null;
            if (!hasOwnSound) Play(fallbackHitClip);
            Flash(hitColor);
        }

        void OnShieldStart() => blocked = false;

        void OnShieldBlocked()
        {
            blocked = true;
            Play(blockClip);
            Flash(blockColor);
        }

        void OnShieldEnd()
        {
            if (!blocked) Play(shieldOffClip);   // ran out (a block already made its own sound)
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

        void LateUpdate()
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
    }
}
