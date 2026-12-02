using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// An Alumni Lawn sprinkler at the side of the road. It sputters (the tell), then
    /// sweeps a jet of water back and forth across the road, then rests. Driving through
    /// the jet slows you a little (a Meal Swipe shield blocks it). Time it: go while it
    /// rests, or slip past behind the jet as it swings away.
    ///
    /// The water is two particle systems fired from the nozzle under real gravity: a
    /// tight jet that lands at the far side of the road, and spray that breaks off and
    /// falls all along the way. They simulate in world space, so a sweep leaves a curved
    /// trail. The puddle is a glossy, ragged-edged patch that gets wetter while it sprays
    /// and slowly dries between bursts.
    ///
    /// The jet peaks around 1 m, below face height (VR comfort). Cannonballs fly
    /// straight through it (<see cref="Hazard.stopsItems"/> is off).
    ///
    /// Each headset runs its own sprinkler. The cycle is timed from the sprinkler's
    /// position, so two sprinklers near each other don't move in step.
    /// Prefab layout (made by the prefab builder):
    ///   LawnSprinkler       &lt;- Rigidbody, Hazard, LawnSprinkler; its +Z points across the road
    ///     Base, Puddle
    ///     Head              &lt;- turns
    ///       Nozzle, Jet Hitbox (trigger), Jet, Spray
    /// </summary>
    [RequireComponent(typeof(Hazard))]
    public class LawnSprinkler : MonoBehaviour
    {
        [Header("Parts")]
        [Tooltip("Turns to sweep the jet. The jet points along its +Z.")]
        public Transform head;
        [Tooltip("The main stream: lands near the end of the reach.")]
        public ParticleSystem jet;
        [Tooltip("Drops breaking off the stream and falling along the way.")]
        public ParticleSystem spray;
        [Tooltip("Child of the head. Only switched on while the jet is at full power.")]
        public BoxCollider jetHitbox;
        [Tooltip("The wet patch on the road (a flat quad). Scaled to the reach.")]
        public Transform wetPatch;

        [Header("Jet")]
        [Tooltip("How far the jet reaches, in metres. The track placer sets it to just short of the far side of the road.")]
        public float reach = 7.5f;
        [Tooltip("Degrees above level the nozzle fires at. ~22 keeps the arc's peak around 1 m.")]
        public float launchAngle = 22f;
        [Tooltip("Particles per second at full power.")]
        public float jetRate = 220f;
        public float sprayRate = 140f;

        [Header("Timing")]
        [Tooltip("Degrees either side of straight across the road.")]
        public float sweepAngle = 60f;
        [Tooltip("Seconds for one swing from one side to the other.")]
        public float swingSeconds = 2.2f;
        public int swingsPerBurst = 2;
        [Tooltip("Off between bursts: the window to get past.")]
        public float restSeconds = 2.5f;
        [Tooltip("Sputters this long before a burst (the tell).")]
        public float sputterSeconds = 0.8f;

        [Header("Puddle")]
        [Tooltip("How wet the puddle looks when the sprinkler has been off a long time (0-1).")]
        [Range(0f, 1f)] public float dryWetness = 0.35f;
        public float wettingSpeed = 0.5f;
        public float dryingSpeed = 0.06f;

        [Header("Sound")]
        [Range(0f, 1f)] public float volume = 0.35f;

        enum Phase { Rest, Sputter, Spray }

        AudioSource hiss;
        float cycleOffset;
        float power;
        float wetness;
        Renderer puddleRenderer;
        MaterialPropertyBlock puddleBlock;
        Color puddleColor;

        static AudioClip hissClip;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        float BurstSeconds => swingSeconds * Mathf.Max(1, swingsPerBurst);
        float CycleSeconds => restSeconds + sputterSeconds + BurstSeconds;

        void Awake()
        {
            Vector3 p = transform.position;
            cycleOffset = Mathf.Repeat(p.x * 0.37f + p.z * 0.61f, CycleSeconds);
            wetness = dryWetness;

            hiss = gameObject.AddComponent<AudioSource>();
            hiss.clip = HissClip();
            hiss.loop = true;
            hiss.playOnAwake = false;
            hiss.spatialBlend = 1f;
            hiss.rolloffMode = AudioRolloffMode.Linear;
            hiss.minDistance = 2f;
            hiss.maxDistance = 25f;
            hiss.volume = 0f;

            if (wetPatch != null) puddleRenderer = wetPatch.GetComponent<Renderer>();
            if (puddleRenderer != null && puddleRenderer.sharedMaterial != null)
            {
                puddleBlock = new MaterialPropertyBlock();
                var mat = puddleRenderer.sharedMaterial;
                puddleColor = mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : mat.color;
            }

            SetReach(reach);
            SetRate(jet, 0f);
            SetRate(spray, 0f);
        }

        void OnEnable()
        {
            if (hiss != null) hiss.Play();
            if (jet != null) jet.Play();
            if (spray != null) spray.Play();
        }

        /// <summary>Sizes the jet, hitbox and puddle to the reach. The track placer calls this in the editor too.</summary>
        public void SetReach(float metres)
        {
            reach = Mathf.Max(1f, metres);

            // Launch speed for a projectile to land `reach` away at launchAngle: v^2 = R g / sin(2θ).
            float g = Mathf.Max(1f, Physics.gravity.magnitude);
            float angle = Mathf.Clamp(launchAngle, 5f, 60f) * Mathf.Deg2Rad;
            float v = Mathf.Sqrt(reach * g / Mathf.Sin(2f * angle));
            // Time to come back down to the ground from the nozzle (~0.3 m up), with a little spare.
            float vy = v * Mathf.Sin(angle);
            float flight = (vy + Mathf.Sqrt(vy * vy + 2f * g * 0.3f)) / g * 1.05f;

            SetFlight(jet, v * 0.92f, v * 1.0f, flight);
            SetFlight(spray, v * 0.35f, v * 0.95f, flight);

            if (jetHitbox != null)
            {
                // From just past the nozzle to the end of the jet, at the scooter body's height (0.4-1.0 m).
                jetHitbox.center = new Vector3(0f, 0.7f, reach * 0.55f);
                jetHitbox.size = new Vector3(0.6f, 0.8f, reach * 0.9f);
            }
            if (wetPatch != null)
            {
                // A flat quad: x = along the road (as wide as the sweep reaches), y = across it.
                float along = 2f * reach * Mathf.Sin(sweepAngle * Mathf.Deg2Rad) * 0.85f;
                wetPatch.localPosition = new Vector3(0f, wetPatch.localPosition.y, reach * 0.6f);
                wetPatch.localScale = new Vector3(along, reach * 1.05f, 1f);
            }
        }

        static void SetFlight(ParticleSystem ps, float minSpeed, float maxSpeed, float lifetime)
        {
            if (ps == null) return;
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startLifetime = lifetime;
        }

        static void SetRate(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var emission = ps.emission;
            emission.rateOverTimeMultiplier = rate;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float t = Mathf.Repeat(Time.time + cycleOffset, CycleSeconds);

            Phase phase;
            float sprayT = 0f;
            if (t < restSeconds) phase = Phase.Rest;
            else if (t < restSeconds + sputterSeconds) phase = Phase.Sputter;
            else { phase = Phase.Spray; sprayT = t - restSeconds - sputterSeconds; }

            // Swing back and forth; an even number of swings ends where it started, so rest is still.
            float u = phase == Phase.Spray ? Mathf.PingPong(sprayT / swingSeconds, 1f) : 0f;
            if (head != null)
                head.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-sweepAngle, sweepAngle, Mathf.SmoothStep(0f, 1f, u)), 0f);

            // Power: full while spraying (quick ramp), spurts while sputtering, off at rest.
            if (phase == Phase.Spray) power = Mathf.MoveTowards(power, 1f, dt * 5f);
            else if (phase == Phase.Sputter) power = Mathf.PerlinNoise(Time.time * 9f, cycleOffset) > 0.55f ? 0.35f : 0f;
            else power = Mathf.MoveTowards(power, 0f, dt * 6f);

            // Sputtering only spits a little spray; the jet itself comes with full power.
            SetRate(jet, phase == Phase.Spray ? jetRate * power : 0f);
            SetRate(spray, sprayRate * power);

            if (jetHitbox != null) jetHitbox.enabled = phase == Phase.Spray && power > 0.8f;
            if (hiss != null)
            {
                hiss.volume = volume * power;
                hiss.pitch = 0.85f + 0.25f * power;
            }
            UpdatePuddle(phase == Phase.Spray, dt);
        }

        void UpdatePuddle(bool spraying, float dt)
        {
            if (puddleBlock == null) return;
            wetness = spraying
                ? Mathf.MoveTowards(wetness, 1f, wettingSpeed * dt)
                : Mathf.MoveTowards(wetness, dryWetness, dryingSpeed * dt);
            var c = puddleColor;
            c.a *= wetness;
            puddleRenderer.GetPropertyBlock(puddleBlock);
            puddleBlock.SetColor(BaseColorId, c);
            puddleRenderer.SetPropertyBlock(puddleBlock);
        }

        /// <summary>Soft, filtered noise that loops cleanly: the hiss of the spray.</summary>
        static AudioClip HissClip()
        {
            if (hissClip != null) return hissClip;
            const int rate = 22050;
            var data = new float[rate];
            var rng = new System.Random(7);
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                low += (white - low) * 0.3f;          // take the harsh top off
                data[i] = (white - low) * 0.25f + low * 0.35f;
            }
            // Fade the seam so the loop doesn't click.
            const int fade = 400;
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[i] *= k;
                data[data.Length - 1 - i] *= k;
            }
            hissClip = AudioClip.Create("SprinklerHiss", data.Length, 1, rate, false);
            hissClip.SetData(data, 0);
            return hissClip;
        }
    }
}
