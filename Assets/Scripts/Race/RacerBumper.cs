using System.Collections.Generic;
using CommodoreCircuit.Audio;
using CommodoreCircuit.Characters;
using CommodoreCircuit.Interactables;
using CommodoreCircuit.Scooter;
using UnityEngine;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// Racer-to-racer bumps: players, bots, any mix. Goes on the local player's scooter
    /// (ScooterController adds it) and on every bot (BotRacer.Create adds it).
    ///
    /// Racers have no solid colliders (other players are visuals only, bots are triggers), so this
    /// does its own check: every physics step it treats each racer as a flat capsule along its
    /// heading and looks for overlaps with every other racer on this client. On contact it works
    /// out a simple mass-weighted bounce and hands it to ScooterController.Bump or BotRacer.Bump:
    ///   - being hit from behind shoves you forward, hitting someone from behind slows you down,
    ///   - side hits push you sideways, and racers are always nudged apart so they can't overlap.
    ///
    /// Each racer only moves itself, on the client that drives it. The other side runs the same
    /// check from its own point of view (the other player's headset, or the master for bots), so
    /// both react without any RPCs.
    ///
    /// A player's mass follows the weight they picked on the lobby's body board (see <see cref="Mass"/>);
    /// other players' weight arrives through their NetworkRacer. Bots have normal weight.
    /// </summary>
    public class RacerBumper : MonoBehaviour
    {
        [Header("Shape (flat capsule along the heading)")]
        [Tooltip("Half the scooter's length, nose to tail, minus the radius (m).")]
        public float halfLength = 0.45f;
        [Tooltip("Half the scooter's width including the rider (m).")]
        public float radius = 0.35f;

        [Header("Bump")]
        [Tooltip("Our weight. Heavier racers get pushed less and push others more.")]
        public float mass = 1f;
        [Tooltip("Weight of another player at normal (100%) body weight.")]
        public float defaultOtherMass = 1f;
        [Tooltip("Bounciness. 0 = racers just stop pushing into each other, 1 = full bounce.")]
        [Range(0f, 1f)] public float bounciness = 0.4f;
        [Tooltip("Extra sideways push on every bump (m/s), so racers glance off instead of sticking.")]
        public float minimumPush = 1.5f;
        [Tooltip("How hard overlapping racers are pushed apart (m/s per metre of overlap).")]
        public float separationStrength = 8f;
        [Tooltip("Seconds before the same racer can bump us again. Separation still runs meanwhile.")]
        public float bumpCooldown = 0.3f;

        [Header("Feedback (player only)")]
        [Tooltip("Optional bump sound, e.g. Assets/Audio/SFX/Bump.wav.")]
        public AudioClip bumpClip;
        [Range(0f, 1f)] public float volume = 0.7f;
        [Tooltip("Impact speed (m/s) for the strongest controller buzz.")]
        public float hardHitSpeed = 8f;

        /// <summary>Our weight including the player's chosen body weight.</summary>
        public float Mass => scooter ? mass * BodySettings.Weight : mass;

        /// <summary>Raised on each bump with the closing speed in m/s.</summary>
        public event System.Action<float> Bumped;

        private class Tracked
        {
            public Vector3 lastPosition;
            public Vector3 velocity;
            public float nextBump;
            public bool seen;
        }

        private readonly Dictionary<Transform, Tracked> others = new Dictionary<Transform, Tracked>();
        private readonly List<Transform> stale = new List<Transform>();
        private ScooterController scooter;
        private BotRacer bot;
        private AudioSource source;
        private Vector3 lastPosition;
        private Vector3 velocity;

        private void Awake()
        {
            scooter = GetComponent<ScooterController>();
            bot = GetComponent<BotRacer>();
            lastPosition = transform.position;

            if (bumpClip && scooter)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                GameAudio.Route(source, GameAudio.Channel.Sfx);
            }
        }

        private void FixedUpdate()
        {
            // Bots are moved by whoever drives them (the master online); other copies just follow.
            if (bot && !bot.Driving) return;

            float dt = Time.fixedDeltaTime;
            velocity = EstimateVelocity(transform.position, ref lastPosition, velocity, dt);
            foreach (Tracked t in others.Values) t.seen = false;

            // Our own scooter and the bots on this client.
            foreach (RacerEffects racer in RacerEffects.All)
            {
                if (!racer || racer.transform == transform) continue;
                var theirs = racer.GetComponent<RacerBumper>();
                Check(racer.transform, theirs ? theirs.Mass : defaultOtherMass, dt);
            }
            // Other players' racers (not ours, and not lobby avatars).
            foreach (NetworkRacer racer in NetworkRacer.All)
            {
                if (!racer || !racer.IsLive || racer.HasStateAuthority || racer.GetComponent<FusionNetworkPlayer>()) continue;
                Check(racer.transform, defaultOtherMass * BodySettings.WeightFromPercent(racer.BodyWeightPercent), dt);
            }

            // Forget racers that left, so a returning one doesn't read as a huge jump.
            stale.Clear();
            foreach (var pair in others) if (!pair.Value.seen) stale.Add(pair.Key);
            foreach (Transform t in stale) others.Remove(t);
        }

        private void Check(Transform racer, float otherMass, float dt)
        {
            if (!others.TryGetValue(racer, out Tracked other))
            {
                others[racer] = new Tracked { lastPosition = racer.position, seen = true };
                return;
            }
            other.seen = true;
            other.velocity = EstimateVelocity(racer.position, ref other.lastPosition, other.velocity, dt);
            Collide(racer, other, otherMass);
        }

        private void Collide(Transform racer, Tracked other, float otherMass)
        {
            Vector3 mePos = transform.position, themPos = racer.position;
            if (Mathf.Abs(mePos.y - themPos.y) > 1.5f) return;   // on a different level
            Vector3 me = Flat(mePos), them = Flat(themPos);
            if ((me - them).sqrMagnitude > 9f) return;            // nowhere near

            Vector3 forward = Heading();
            Vector3 myAxis = forward * halfLength;
            Vector3 theirAxis = Flat(racer.forward).normalized * halfLength;
            ClosestPoints(me - myAxis, me + myAxis, them - theirAxis, them + theirAxis, out Vector3 a, out Vector3 b);

            Vector3 gap = a - b;
            float distance = gap.magnitude;
            float overlap = radius * 2f - distance;
            if (overlap <= 0f) return;

            // Points from them to us. Dead-on centres: push away from their centre instead.
            Vector3 normal = distance > 0.001f ? gap / distance : (me - them).normalized;
            if (normal.sqrMagnitude < 0.5f) normal = Vector3.Cross(Vector3.up, forward);

            // Our share of the bounce: the lighter racer moves more.
            float share = otherMass / Mathf.Max(0.01f, Mass + otherMass);
            Vector3 change = normal * (overlap * separationStrength * share * 2f);

            float closing = -Vector3.Dot(Flat(velocity - other.velocity), normal);
            if (closing > 0.2f && Time.time >= other.nextBump)
            {
                other.nextBump = Time.time + bumpCooldown;
                change += normal * ((1f + bounciness) * closing * share + minimumPush * share * 2f);
                Feedback(closing);
            }

            // Pushes that point backwards come off our speed; the rest becomes a sliding push.
            float along = Vector3.Dot(change, forward);
            float speedLoss = along < 0f ? -along : 0f;
            Vector3 push = along < 0f ? change - forward * along : change;
            if (scooter) scooter.Bump(push, speedLoss);
            else if (bot) bot.Bump(push, speedLoss);
        }

        // Which way we're driving. The bot's transform also carries drift slip and spin-outs.
        private Vector3 Heading()
        {
            Vector3 f = bot ? bot.Heading : Flat(transform.forward);
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        private void Feedback(float closing)
        {
            if (!scooter) { Bumped?.Invoke(closing); return; }
            float strength = Mathf.Clamp01(closing / Mathf.Max(0.1f, hardHitSpeed));
            RaceHaptics.Pulse(Mathf.Lerp(0.25f, 0.8f, strength), Mathf.Lerp(0.05f, 0.15f, strength));
            if (source) source.PlayOneShot(bumpClip, volume * Mathf.Lerp(0.4f, 1f, strength));
            Bumped?.Invoke(closing);
        }

        // Smoothed so network jitter (repeated or late poses) doesn't read as a big hit.
        // A jump of several metres is a teleport (grid placement, respawn), not movement.
        private static Vector3 EstimateVelocity(Vector3 position, ref Vector3 last, Vector3 smoothed, float dt)
        {
            Vector3 step = position - last;
            last = position;
            if (step.sqrMagnitude > 9f) return Vector3.zero;
            return Vector3.Lerp(smoothed, step / dt, 1f - Mathf.Exp(-dt / 0.08f));
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // Closest points between segments p1-q1 and p2-q2 (Ericson, Real-Time Collision Detection 5.1.9).
        private static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-6f && e <= 1e-6f) { c1 = p1; c2 = p2; return; }
            if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                    s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        private void OnDisable() => others.Clear();
    }
}
