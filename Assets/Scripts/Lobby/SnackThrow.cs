using System.Collections;
using System.Collections.Generic;
using CommodoreCircuit.Audio;
using CommodoreCircuit.Interactables;
using Fusion;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Makes lobby snacks fun to throw. Goes on the Vending Item prefab next to VendingItem.
    ///
    /// Throws get a bigger velocity boost than XRI's default. Squishy snacks (donuts, cupcake) that
    /// hit something hard enough after being thrown splat: the snack disappears, and everyone sees
    /// a frosting splat stuck to whatever it hit, a burst of crumbs, and hears a squish.
    ///
    /// Only the client simulating the snack (its state authority, which is the thrower) checks
    /// for splats, then tells everyone with an RPC. Before joining a room it all runs locally.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class SnackThrow : NetworkBehaviour
    {
        [System.Serializable]
        public struct SplatSnack
        {
            [Tooltip("Snack model name from VendingMachineBuilder, e.g. donut-sprinkles.")]
            public string snack;
            public Color color;
        }

        [Header("Throwing")]
        [Tooltip("Multiplies the hand's speed on release. XRI's default is 1.5.")]
        public float throwVelocityScale = 3f;
        [Tooltip("Multiplies the hand's spin on release.")]
        public float throwAngularVelocityScale = 1.5f;

        [Header("Splat")]
        [Tooltip("Snacks that splat, and their frosting color.")]
        public SplatSnack[] splatSnacks =
        {
            new SplatSnack { snack = "donut-sprinkles", color = new Color(1f, 0.55f, 0.75f) },
            new SplatSnack { snack = "donut-chocolate", color = new Color(0.36f, 0.2f, 0.1f) },
            new SplatSnack { snack = "cupcake", color = new Color(1f, 0.8f, 0.88f) },
        };
        [Tooltip("Impact speed (m/s) needed to splat.")]
        public float splatSpeed = 5f;
        [Tooltip("Only splats this long after being let go, so a snack sitting on a table won't splat when bumped.")]
        public float thrownWindow = 3f;
        [Tooltip("Splat size at splatSpeed; harder hits make bigger splats.")]
        public float splatSize = 0.25f;
        [Tooltip("How long a splat stays before fading.")]
        public float splatLifetime = 10f;
        [Tooltip("Optional. Without it, a generated squish sound plays.")]
        public AudioClip splatClip;
        [Range(0f, 1f)] public float volume = 0.8f;

        // Ignore anything the snack touches right as it leaves the hand (the hand itself, the controller).
        private const float ReleaseGrace = 0.08f;
        private const int MaxSplats = 30;

        private static readonly Queue<GameObject> Splats = new Queue<GameObject>();
        private static Texture2D splatTexture, crumbTexture;
        private static AudioClip squishClip;

        private XRGrabInteractable grab;
        private VendingItem item;
        private float releasedAt = -100f;
        private bool splatted;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            item = GetComponent<VendingItem>();
            grab.throwOnDetach = true;
            grab.throwVelocityScale = throwVelocityScale;
            grab.throwAngularVelocityScale = throwAngularVelocityScale;
        }

        private void OnEnable() => grab.selectExited.AddListener(OnReleased);
        private void OnDisable() => grab.selectExited.RemoveListener(OnReleased);

        private void OnReleased(SelectExitEventArgs args)
        {
            if (!grab.isSelected) releasedAt = Time.time;
        }

        // True on the one client that decides what happens to this snack.
        private bool Simulating => Object && Object.IsValid ? HasStateAuthority : true;

        private void OnCollisionEnter(Collision collision)
        {
            if (splatted || !Simulating || grab.isSelected) return;
            float sinceRelease = Time.time - releasedAt;
            if (sinceRelease < ReleaseGrace || sinceRelease > thrownWindow) return;

            float speed = collision.relativeVelocity.magnitude;
            if (speed < splatSpeed || !TryGetSplatColor(out _)) return;

            ContactPoint contact = collision.GetContact(0);
            float size = splatSize * Mathf.Clamp(speed / splatSpeed, 1f, 2f);
            splatted = true;

            if (Object && Object.IsValid) RPC_Splat(contact.point, contact.normal, size);
            else Splat(contact.point, contact.normal, size);

            StartCoroutine(RemoveSoon());
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Splat(Vector3 point, Vector3 normal, float size) => Splat(point, normal, size);

        // Hide the snack right away, but despawn a moment later so the splat RPC reaches everyone first.
        private IEnumerator RemoveSoon()
        {
            yield return new WaitForSeconds(0.25f);
            if (item) item.Discard();
            else if (Object && Object.IsValid) Runner.Despawn(Object);
            else Destroy(gameObject);
        }

        private void Splat(Vector3 point, Vector3 normal, float size)
        {
            splatted = true;
            if (!TryGetSplatColor(out Color color)) color = Color.white;

            // The snack vanishes for everyone the moment it splats.
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
            if (grab) grab.enabled = false;
            var body = GetComponent<Rigidbody>();
            if (body && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            SpawnDecal(point, normal, size, color);
            SpawnCrumbs(point, normal, color);
            PlaySquish(point);
        }

        private bool TryGetSplatColor(out Color color)
        {
            string name = CurrentSnackName();
            foreach (SplatSnack s in splatSnacks)
            {
                if (!string.IsNullOrEmpty(s.snack) && name.Contains(s.snack))
                {
                    color = s.color;
                    return true;
                }
            }
            color = default;
            return false;
        }

        // VendingItem shows one child model per snack, named after it.
        private string CurrentSnackName()
        {
            if (item && item.models != null)
                foreach (GameObject model in item.models)
                    if (model && model.activeSelf) return model.name;
            return gameObject.name;
        }

        // ---------------------------------------------------------------- effects (local, per client)

        private void SpawnDecal(Vector3 point, Vector3 normal, float size, Color color)
        {
            Material mat = MakeFxMaterial(SplatTexture());
            if (!mat) return;

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Snack Splat";
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            SetColor(mat, color);

            // Lift it off the surface a little so it doesn't flicker into the wall.
            go.transform.SetPositionAndRotation(point + normal * 0.004f,
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            go.transform.localScale = Vector3.one * size;

            Splats.Enqueue(go);
            while (Splats.Count > MaxSplats)
            {
                GameObject old = Splats.Dequeue();
                if (old) Destroy(old);
            }
            go.AddComponent<SplatFade>().Begin(mat, color, splatLifetime);
        }

        private static void SpawnCrumbs(Vector3 point, Vector3 normal, Color color)
        {
            Material mat = MakeFxMaterial(CrumbTexture());
            if (!mat) return;

            var go = new GameObject("Snack Crumbs");
            go.transform.position = point + normal * 0.02f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.gravityModifier = 1.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;

            Color crumb = Color.Lerp(color, new Color(0.85f, 0.65f, 0.4f), 0.35f);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < 24; i++)
            {
                // Spray out of the surface in a wide cone.
                Vector3 dir = (normal + Random.insideUnitSphere * 0.9f).normalized;
                emit.velocity = dir * Random.Range(1f, 3.5f);
                emit.startSize = Random.Range(0.015f, 0.04f);
                emit.startLifetime = Random.Range(0.5f, 0.9f);
                emit.startColor = i % 3 == 0 ? crumb : color;
                ps.Emit(emit, 1);
            }
            ps.Play();
        }

        private void PlaySquish(Vector3 point)
        {
            AudioClip clip = splatClip ? splatClip : SquishClip();
            var go = new GameObject("Snack Splat Sound");
            go.transform.position = point;
            var source = go.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.minDistance = 1f;
            source.maxDistance = 12f;
            source.pitch = Random.Range(0.85f, 1.15f);
            GameAudio.Route(source, GameAudio.Channel.Sfx);
            source.PlayOneShot(clip, volume);
            Destroy(go, clip.length / source.pitch + 0.1f);
        }

        // Same approach as RacerFeedback: the catalog's material survives Quest shader stripping.
        private static Material MakeFxMaterial(Texture2D tex)
        {
            Material mat;
            var catalog = ItemCatalog.Instance;
            if (catalog != null && catalog.fxMaterial != null)
            {
                mat = new Material(catalog.fxMaterial);
            }
            else
            {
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
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            return mat;
        }

        private static void SetColor(Material mat, Color c)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
        }

        /// <summary>White blob with a few drips around the edge.</summary>
        private static Texture2D SplatTexture()
        {
            if (splatTexture) return splatTexture;
            const int n = 128;
            splatTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SnackSplat" };

            // Random lobes around the rim, plus a few separate droplets.
            var rng = new System.Random(7);
            float[] lobes = new float[9];
            for (int i = 0; i < lobes.Length; i++) lobes[i] = 0.55f + (float)rng.NextDouble() * 0.35f;
            var drops = new Vector3[7];
            for (int i = 0; i < drops.Length; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = 0.7f + (float)rng.NextDouble() * 0.2f;
                drops[i] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.04f + (float)rng.NextDouble() * 0.06f);
            }

            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float t = (Mathf.Atan2(v, u) / (Mathf.PI * 2f) + 1f) % 1f * lobes.Length;
                int i0 = (int)t % lobes.Length, i1 = (i0 + 1) % lobes.Length;
                float radius = Mathf.Lerp(lobes[i0], lobes[i1], Mathf.SmoothStep(0f, 1f, t - (int)t));
                float a = Mathf.Clamp01((radius - d) * 30f);
                foreach (Vector3 drop in drops)
                {
                    float dd = Vector2.Distance(new Vector2(u, v), new Vector2(drop.x, drop.y));
                    a = Mathf.Max(a, Mathf.Clamp01((drop.z - dd) * 30f));
                }
                // Slightly lighter middle so it reads as a wet glob, not a flat sticker.
                float shade = Mathf.Lerp(1f, 0.85f, Mathf.Clamp01(d / Mathf.Max(radius, 0.01f)));
                splatTexture.SetPixel(x, y, new Color(shade, shade, shade, a));
            }
            splatTexture.Apply();
            return splatTexture;
        }

        private static Texture2D CrumbTexture()
        {
            if (crumbTexture) return crumbTexture;
            const int n = 16;
            crumbTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SnackCrumb" };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                crumbTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(u * u + v * v)) * 4f)));
            }
            crumbTexture.Apply();
            return crumbTexture;
        }

        /// <summary>Generated squish: a short, falling, muffled noise burst.</summary>
        private static AudioClip SquishClip()
        {
            if (squishClip) return squishClip;
            const int rate = 44100;
            int count = Mathf.RoundToInt(rate * 0.28f);
            var data = new float[count];
            var rng = new System.Random(3);
            float low = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                // Low-pass that closes over time makes the "splt" fall in pitch.
                float cutoff = Mathf.Lerp(0.35f, 0.04f, t);
                low += ((float)rng.NextDouble() * 2f - 1f - low) * cutoff;
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 70f, t) * i / rate) * 0.4f;
                float env = Mathf.Clamp01(i / (rate * 0.004f)) * Mathf.Pow(1f - t, 2.5f);
                data[i] = (low * 1.6f + body) * env * 0.6f;
            }
            squishClip = AudioClip.Create("SnackSquish", count, 1, rate, false);
            squishClip.SetData(data, 0);
            return squishClip;
        }

        /// <summary>Holds a splat, then fades it out and removes it.</summary>
        private class SplatFade : MonoBehaviour
        {
            public void Begin(Material mat, Color color, float lifetime) => StartCoroutine(Run(mat, color, lifetime));

            private IEnumerator Run(Material mat, Color color, float lifetime)
            {
                const float fade = 1.5f;
                yield return new WaitForSeconds(Mathf.Max(0f, lifetime - fade));
                for (float t = 0f; t < fade; t += Time.deltaTime)
                {
                    color.a = 1f - t / fade;
                    SetColor(mat, color);
                    yield return null;
                }
                Destroy(mat);
                Destroy(gameObject);
            }
        }
    }
}
