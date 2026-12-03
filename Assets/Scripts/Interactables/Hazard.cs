using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Costs a racer time on contact. Needs a trigger collider and (because hazards
    /// move) a kinematic Rigidbody on the same GameObject; the prefab builder sets
    /// both up. Racers are found via <see cref="IRacerEffects"/> on the other
    /// collider or any of its parents.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Hazard : MonoBehaviour
    {
        [Header("Penalty")]
        [Tooltip("Seconds the racer stays slowed.")]
        public float slowDuration = 1f;
        [Tooltip("Speed multiplier while slowed (0.4 = 40% speed).")]
        [Range(0.05f, 1f)] public float slowMultiplier = 0.4f;
        [Tooltip("Horizontal knockback speed in m/s (0 = none). Only used if the racer has a Rigidbody.")]
        public float knockback = 0f;
        [Tooltip("The same racer can't be hit again by this hazard for this long.")]
        public float rehitCooldown = 1.5f;
        [Tooltip("Thrown items (the Commodore Cannon) stop on it and knock it. Off for things a cannonball should fly straight through, like a sprinkler's water.")]
        public bool stopsItems = true;

        [Header("Feedback")]
        public AudioSource hitAudio;
        public UnityEvent onHit = new UnityEvent();

        /// <summary>Raised when a hit lands (not when a shield blocks it). Arg = racer transform.</summary>
        public event Action<Transform> Hit;
        /// <summary>Raised when a thrown item strikes it. Arg = the item's flight direction.</summary>
        public event Action<Vector3> Bonked;

        /// <summary>True while it can't hurt anyone (e.g. a freshman knocked flat by a cannonball).</summary>
        public bool Disarmed => Time.time < disarmedUntil;
        float disarmedUntil;

        readonly Dictionary<IRacerEffects, float> lastHitTime = new Dictionary<IRacerEffects, float>();

        void Reset()
        {
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.isTrigger = true;
        }

        /// <summary>Struck by a thrown item: plays the hit reaction (tumble, map flies off) with no racer involved.</summary>
        public void Bonk(Vector3 itemDirection = default)
        {
            if (hitAudio != null) hitAudio.Play();
            onHit.Invoke();
            Hit?.Invoke(null);
            Bonked?.Invoke(itemDirection);
        }

        /// <summary>Racers pass through harmlessly, and thrown items fly past, for this long.</summary>
        public void Disarm(float seconds) => disarmedUntil = Mathf.Max(disarmedUntil, Time.time + seconds);

        /// <summary>This racer passes through harmlessly for the next few seconds (e.g. the one who dropped it).</summary>
        public void IgnoreRacer(IRacerEffects racer, float seconds)
        {
            if (racer != null) lastHitTime[racer] = Time.time - rehitCooldown + seconds;
        }

        void OnTriggerEnter(Collider other)
        {
            if (Disarmed) return;
            var racer = other.GetComponentInParent<IRacerEffects>();
            if (racer == null) return;

            if (lastHitTime.TryGetValue(racer, out float t) && Time.time - t < rehitCooldown) return;
            lastHitTime[racer] = Time.time;

            Vector3 away = other.transform.position - transform.position;
            away.y = 0f;
            Vector3 push = away.sqrMagnitude > 1e-4f ? away.normalized * knockback : Vector3.zero;
            if (knockback > 0f) push += Vector3.up * (knockback * 0.25f);

            bool landed = racer.ApplyHazard(new HazardHit
            {
                slowDuration = slowDuration,
                slowMultiplier = slowMultiplier,
                knockback = push,
                source = this,
            });
            if (!landed) return;

            if (hitAudio != null) hitAudio.Play();
            onHit.Invoke();
            Hit?.Invoke(other.transform);
        }
    }
}
