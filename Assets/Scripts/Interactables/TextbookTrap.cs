using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// A textbook dropped behind a racer. It's a <see cref="Hazard"/>, so whoever
    /// drives into it is slowed (a Meal Swipe shield blocks it), then it's gone.
    ///
    /// Every client has its own copy (see <see cref="ItemSpawner"/>) and each copy only
    /// hits that client's own scooter. Other players have no colliders on our screen,
    /// so a copy also disappears when one of them drives over it, to stay in step
    /// with what they saw.
    /// </summary>
    [RequireComponent(typeof(Hazard))]
    public class TextbookTrap : MonoBehaviour
    {
        public float lifetime = 45f;
        [Tooltip("The person who dropped it can't hit it for this long.")]
        public float dropperGrace = 1.5f;

        [Header("Landing")]
        public Transform model;
        public float dropHeight = 0.8f;
        public float dropDuration = 0.35f;

        Hazard hazard;
        float age;
        Vector3 restPos;
        Quaternion restRot;
        float tumble;

        void Awake()
        {
            hazard = GetComponent<Hazard>();
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model != null) { restPos = model.localPosition; restRot = model.localRotation; }
            tumble = Random.Range(-1f, 1f) * 200f;
        }

        void OnEnable() { hazard.Hit += OnHit; }
        void OnDisable() { hazard.Hit -= OnHit; }

        /// <summary>Settle onto the ground below and let the dropper drive off.</summary>
        public void Drop(IRacerEffects dropper)
        {
            if (Physics.Raycast(transform.position + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 4f, ~0, QueryTriggerInteraction.Ignore))
                transform.position = ground.point;
            if (dropper != null) hazard.IgnoreRacer(dropper, dropperGrace);
        }

        void OnHit(Transform racer)
        {
            // A racer driving into it gets RacerFeedback's hit sound; only a cannonball bonk (no racer) sounds here.
            if (racer == null)
                AudioSource.PlayClipAtPoint(RaceTones.Get(0.06f, 196f, 147f), transform.position, 0.8f);
            Destroy(gameObject);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age > lifetime) { Destroy(gameObject); return; }

            if (model != null && age < dropDuration)
            {
                float k = age / dropDuration;
                model.localPosition = restPos + Vector3.up * (dropHeight * (1f - k * k));
                model.localRotation = Quaternion.Euler(0f, tumble * (1f - k), 0f) * restRot;
            }
            else if (model != null && age - Time.deltaTime < dropDuration)
            {
                model.localPosition = restPos;
                model.localRotation = restRot;
                AudioSource.PlayClipAtPoint(RaceTones.Get(0.05f, 110f), transform.position, 0.6f);   // thud
            }

            if (age > dropperGrace && NetworkRacer.FindRemoteNear(transform.position + Vector3.up * 0.7f, 0.8f) != null)
                Destroy(gameObject);
        }
    }
}
