using System.Collections.Generic;
using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// A gold boost strip on the road. Drive over it for a short speed boost (the same
    /// boost a Speed Cookie gives, so the scooter shows its gold flame). Gold arrows
    /// slide along it toward the race direction, and race faster for a moment when
    /// someone uses it.
    ///
    /// It never runs out, and it works on every headset by itself: each player's own
    /// scooter (and the bots) set it off locally, so nothing goes over the network.
    /// Needs a trigger collider and a kinematic Rigidbody (the prefab builder sets both up).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class DashPad : MonoBehaviour
    {
        [Header("Boost")]
        public float boostMultiplier = 1.5f;
        public float boostDuration = 1.2f;
        [Tooltip("The same racer can't be boosted again by this pad for this long.")]
        public float rehitCooldown = 1f;

        [Header("Look")]
        [Tooltip("Arrows that slide forward along the pad, looping.")]
        public Transform[] chevrons;
        [Tooltip("Metres the arrows travel along the pad before wrapping round.")]
        public float scrollLength = 2.4f;
        public float scrollSpeed = 1.4f;

        readonly Dictionary<IRacerEffects, float> lastBoost = new Dictionary<IRacerEffects, float>();
        Vector3[] chevronScale;
        float scroll;
        float flash;

        static AudioClip whoosh;

        void Awake()
        {
            if (chevrons == null) chevrons = new Transform[0];
            chevronScale = new Vector3[chevrons.Length];
            for (int i = 0; i < chevrons.Length; i++)
                if (chevrons[i] != null) chevronScale[i] = chevrons[i].localScale;
        }

        void OnTriggerEnter(Collider other)
        {
            var racer = other.GetComponentInParent<IRacerEffects>();
            if (racer == null) return;
            if (lastBoost.TryGetValue(racer, out float t) && Time.time - t < rehitCooldown) return;
            lastBoost[racer] = Time.time;

            racer.ApplyBoost(boostMultiplier, boostDuration);
            flash = 1f;
            if (whoosh == null) whoosh = RaceTones.Get(0.035f, 523f, 659f, 784f, 1047f, 1319f);
            AudioSource.PlayClipAtPoint(whoosh, transform.position, 0.7f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            flash = Mathf.MoveTowards(flash, 0f, dt * 2.5f);
            scroll += scrollSpeed * (1f + flash * 4f) * dt;

            int n = chevrons.Length;
            for (int i = 0; i < n; i++)
            {
                var c = chevrons[i];
                if (c == null) continue;
                // Evenly spaced, sliding forward, shrinking away at both ends so the wrap is invisible.
                float u = Mathf.Repeat(scroll / scrollLength + i / (float)n, 1f);
                var p = c.localPosition;
                p.z = (u - 0.5f) * scrollLength;
                c.localPosition = p;
                float size = Mathf.Sin(u * Mathf.PI);
                c.localScale = chevronScale[i] * (Mathf.Lerp(0.25f, 1f, size) * (1f + flash * 0.25f));
            }
        }
    }
}
