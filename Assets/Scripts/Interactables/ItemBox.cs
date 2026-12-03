using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Drive through it to get a random item (see <see cref="RacerInventory"/>). It
    /// breaks, then grows back. Needs a trigger collider and a kinematic Rigidbody
    /// (the prefab builder sets both up).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ItemBox : MonoBehaviour
    {
        public float respawnSeconds = 4f;
        public float regrowSeconds = 0.35f;
        [Tooltip("Hidden while broken. Defaults to the first child.")]
        public GameObject visuals;

        Collider[] colliders;
        bool available = true;
        float respawnAt = -1f;
        float regrowT = -1f;
        Vector3 visualScale = Vector3.one;

        void Awake()
        {
            colliders = GetComponentsInChildren<Collider>();
            if (visuals == null && transform.childCount > 0) visuals = transform.GetChild(0).gameObject;
            if (visuals != null) visualScale = visuals.transform.localScale;
        }

        void OnTriggerEnter(Collider other)
        {
            if (!available) return;
            var inventory = other.GetComponentInParent<RacerInventory>();
            // Bots break it on every client; only the copy that drives the bot gets the item.
            var botItems = inventory == null ? other.GetComponentInParent<BotItems>() : null;
            if (inventory == null && botItems == null) return;
            if (inventory != null) inventory.GiveRandomItem();
            else botItems.GiveRandomItem();
            Break();
        }

        void Update()
        {
            // Other players have no colliders on our screen; break when they pass through too.
            if (available && NetworkRacer.FindRemoteNear(transform.position, 1.1f) != null) Break();

            if (!available && respawnAt > 0f && Time.time >= respawnAt) Respawn();

            if (regrowT >= 0f && visuals != null)
            {
                regrowT += Time.deltaTime;
                float k = Mathf.Clamp01(regrowT / regrowSeconds);
                float overshoot = 1f + Mathf.Sin(k * Mathf.PI) * 0.15f;
                visuals.transform.localScale = visualScale * (k * overshoot);
                if (k >= 1f) { visuals.transform.localScale = visualScale; regrowT = -1f; }
            }
        }

        void Break()
        {
            AudioSource.PlayClipAtPoint(RaceTones.Get(0.04f, 1319f, 1047f, 1568f), transform.position, 0.6f);
            SetAvailable(false);
            respawnAt = respawnSeconds > 0f ? Time.time + respawnSeconds : -1f;
        }

        void Respawn()
        {
            SetAvailable(true);
            respawnAt = -1f;
            regrowT = 0f;
            if (visuals != null) visuals.transform.localScale = Vector3.zero;
        }

        void SetAvailable(bool value)
        {
            available = value;
            foreach (var c in colliders) c.enabled = value;
            if (visuals != null) visuals.SetActive(value);
        }
    }
}
