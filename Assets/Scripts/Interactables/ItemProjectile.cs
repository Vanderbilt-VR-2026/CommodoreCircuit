using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// The Commodore Cannon's gold cannonball. Skims along the ground, bounces off
    /// walls a few times, and pops on the first racer, hazard or trap it reaches.
    ///
    /// Every client flies its own copy (see <see cref="ItemSpawner"/>). Only the
    /// owner's copy sends the hit to the struck player; the other copies just pop
    /// in the same place so everyone sees the same thing.
    /// </summary>
    public class ItemProjectile : MonoBehaviour
    {
        [Header("Flight")]
        public float speed = 26f;
        [Tooltip("Height of the ball's centre above the ground.")]
        public float hoverHeight = 0.5f;
        public float radius = 0.2f;
        public float lifetime = 4f;
        public int maxBounces = 3;

        [Header("Hit")]
        public float slowDuration = 1.2f;
        [Range(0.05f, 1f)] public float slowMultiplier = 0.3f;
        [Tooltip("How close (m) the ball must pass to a racer's body to count as a hit.")]
        public float racerHitRadius = 0.9f;

        [Header("Look")]
        [Tooltip("Spun while flying. Defaults to the first child.")]
        public Transform spinner;
        public float spinSpeed = 720f;

        bool owner;
        Vector3 direction = Vector3.forward;
        float age;
        int bounces;
        static readonly Collider[] Overlaps = new Collider[16];

        IRacerEffects shooter;

        /// <param name="isOwner">True on the headset of the player who fired it: only that copy deals hits.</param>
        /// <param name="firedBy">The shooter's own racer, which the ball never hits.</param>
        public void Launch(Vector3 dir, bool isOwner, IRacerEffects firedBy = null)
        {
            dir.y = 0f;
            direction = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
            owner = isOwner;
            shooter = firedBy;
        }

        void Awake()
        {
            if (spinner == null && transform.childCount > 0) spinner = transform.GetChild(0);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age > lifetime) { Pop(); return; }

            Vector3 pos = transform.position;
            float step = speed * dt;

            if (Physics.SphereCast(pos, radius, direction, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore)
                && IsWall(hit))
            {
                if (++bounces > maxBounces) { Pop(); return; }
                pos += direction * hit.distance;
                Vector3 n = hit.normal;
                n.y = 0f;
                direction = Vector3.Reflect(direction, n.sqrMagnitude > 1e-4f ? n.normalized : -direction);
                direction.y = 0f;
                direction.Normalize();
                PlayAt(pos, RaceTones.Get(0.04f, 330f, 262f), 0.5f);
            }
            else
            {
                pos += direction * step;
            }

            // Follow the ground. Off the edge of the world: gone.
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 4f, ~0, QueryTriggerInteraction.Ignore))
                pos.y = ground.point.y + hoverHeight;
            else { Pop(); return; }

            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(direction, Vector3.up));
            if (spinner != null) spinner.Rotate(Vector3.right, spinSpeed * dt, Space.Self);

            if (CheckHits(pos)) Pop();
        }

        bool CheckHits(Vector3 pos)
        {
            // Hazards and dropped textbooks (their colliders are triggers).
            int count = Physics.OverlapSphereNonAlloc(pos, radius + 0.25f, Overlaps, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var hazard = Overlaps[i].GetComponentInParent<Hazard>();
                if (hazard != null) { hazard.Bonk(); return true; }
            }

            // Racers on this headset: our own scooter and the bots. The shooter's copy hits
            // bots directly. Our own scooter can only be reached by another player's ball,
            // and that hit arrives from the shooter over the network, so this copy just pops.
            float r2 = racerHitRadius * racerHitRadius;
            foreach (var racer in RacerEffects.All)
            {
                if (racer == null || ReferenceEquals(racer, shooter)) continue;
                if ((racer.transform.position + Vector3.up * 0.7f - pos).sqrMagnitude >= r2) continue;
                if (owner)
                    racer.ApplyHazard(new HazardHit { slowDuration = slowDuration, slowMultiplier = slowMultiplier });
                return true;
            }

            // Other players.
            var victim = NetworkRacer.FindRemoteNear(pos, racerHitRadius);
            if (victim != null)
            {
                if (owner) victim.SendItemHit(slowDuration, slowMultiplier);
                return true;
            }
            return false;
        }

        static bool IsWall(RaycastHit hit)
        {
            var col = hit.collider;
            if (col == null || col.GetComponentInParent<RacerEffects>() != null) return false;
            if (col.GetComponentInParent<Scooter.TrackWall>() != null) return true;
            return Mathf.Abs(hit.normal.y) < 0.6f;   // steep faces (buildings, kerbs) count as walls
        }

        void Pop()
        {
            PlayAt(transform.position, RaceTones.Get(0.05f, 880f, 440f, 220f), 0.8f);
            Destroy(gameObject);
        }

        static void PlayAt(Vector3 position, AudioClip clip, float volume)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, position, volume);
        }
    }
}
