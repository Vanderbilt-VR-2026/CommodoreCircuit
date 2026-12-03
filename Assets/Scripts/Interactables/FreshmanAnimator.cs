using UnityEngine;
using static CommodoreCircuit.Interactables.InteractableUtil;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Procedural lost-freshman animation, no rig needed: legs, arms, torso, head
    /// and the map are separate pivoted parts.
    ///   Walking - slow shuffle, head swivelling (they're lost)
    ///   Paused  - stops at each end of the path to stare at the map
    ///   Hit     - the map goes flying, then they pull out a fresh one
    ///   Knocked - hit by a cannonball or frisbee: the map flies, they topple over the way the
    ///             item was going, lie there (harmless: racers ride over them, items fly past),
    ///             then get back up and carry on
    /// The floating "?" (TellMark) bobs above their head as the always-on tell; it spins
    /// like dizzy stars while they're down.
    /// </summary>
    public class FreshmanAnimator : MonoBehaviour
    {
        public PathMover path;
        public Hazard hazard;
        public Transform model;

        public float strideDegrees = 26f;
        public float stepsPerMetre = 2.2f;

        [Header("Map on hit")]
        public float mapFlightDuration = 1.1f;
        public float mapRespawnSeconds = 3f;

        [Header("Knocked over by a thrown item")]
        public float fallSeconds = 0.45f;
        [Tooltip("Lying on the ground, harmless.")]
        public float downSeconds = 4f;
        public float getUpSeconds = 0.8f;

        Rest legL, legR, armL, armR, torso, head, map, mark, body;
        float distance;
        float mapT = -1f;
        float knockT = -1f;
        Vector3 fallAxis = Vector3.right;   // in the model's parent space

        void Awake()
        {
            if (path == null) path = GetComponentInParent<PathMover>();
            if (hazard == null) hazard = GetComponent<Hazard>();
            if (model == null) model = FindDeep(transform, "LostFreshman");
            legL = new Rest(FindDeep(model, "Leg_L"));
            legR = new Rest(FindDeep(model, "Leg_R"));
            armL = new Rest(FindDeep(model, "Arm_L"));
            armR = new Rest(FindDeep(model, "Arm_R"));
            torso = new Rest(FindDeep(model, "Torso"));
            head = new Rest(FindDeep(model, "Head"));
            map = new Rest(FindDeep(model, "Map"));
            mark = new Rest(FindDeep(model, "TellMark"));
            body = new Rest(model);
        }

        void OnEnable()
        {
            if (hazard == null) return;
            hazard.Hit += OnHit;
            hazard.Bonked += OnKnocked;
        }

        void OnDisable()
        {
            if (hazard == null) return;
            hazard.Hit -= OnHit;
            hazard.Bonked -= OnKnocked;
        }

        void OnKnocked(Vector3 itemDirection)
        {
            if (knockT >= 0f) return;   // already down
            knockT = 0f;
            // Topple the way the item was flying; straight back if we don't know.
            Vector3 dir = model.parent ? model.parent.InverseTransformDirection(itemDirection) : itemDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.back;
            fallAxis = Vector3.Cross(Vector3.up, dir.normalized);
            if (hazard != null) hazard.Disarm(fallSeconds + downSeconds + getUpSeconds);
            if (path != null) path.Paused = true;
        }

        void OnHit(Transform racer)
        {
            if (mapT < 0f) mapT = 0f;
        }

        void Update()
        {
            float t = Time.time;
            bool walking = path != null && path.State == PathMover.MoveState.Moving && !path.Paused;
            if (walking) distance += path.CurrentSpeed * Time.deltaTime;

            float phase = distance * Mathf.PI * stepsPerMetre;
            float stride = walking ? Mathf.Sin(phase) * strideDegrees : 0f;
            legL.Pose(new Vector3(stride, 0f, 0f));
            legR.Pose(new Vector3(-stride, 0f, 0f));
            armL.Pose(new Vector3(walking ? Mathf.Sin(phase) * 4f : 0f, 0f, 0f));
            armR.Pose(new Vector3(walking ? -Mathf.Sin(phase) * 4f : 0f, 0f, 0f));

            float bob = walking ? Mathf.Abs(Mathf.Sin(phase)) * 0.03f : Mathf.Sin(t * 2f) * 0.005f;
            float stumble = mapT >= 0f ? Mathf.Sin(Mathf.Clamp01(mapT / 0.5f) * Mathf.PI) * -14f : 0f;
            torso.Pose(new Vector3(stumble, 0f, walking ? Mathf.Sin(phase) * 3f : 0f), new Vector3(0f, bob, 0f));

            // Lost: the head keeps swivelling, faster while stopped and squinting at the map.
            float look = walking ? Mathf.Sin(t * 0.9f) * 18f : Mathf.Sin(t * 2.4f) * 28f;
            head.Pose(new Vector3(0f, look, Mathf.Sin(t * 1.3f) * 6f));

            bool down = knockT >= 0f;
            mark.Pose(new Vector3(0f, t * (down ? 400f : 90f), 0f), new Vector3(0f, Mathf.Sin(t * 3f) * 0.05f, 0f));

            AnimateMap();
            AnimateKnock();
        }

        // Fall (accelerating, with a small bounce on landing), lie there, then push back up.
        void AnimateKnock()
        {
            if (knockT < 0f || body.t == null) return;
            knockT += Time.deltaTime;
            float tilt, lift = 0f;
            if (knockT < fallSeconds)
            {
                float k = knockT / fallSeconds;
                tilt = 90f * k * k;
            }
            else if (knockT < fallSeconds + downSeconds)
            {
                float k = (knockT - fallSeconds) / 0.3f;
                tilt = 90f - (k < 1f ? Mathf.Sin(k * Mathf.PI) * 10f : 0f);   // thud
                lift = k < 1f ? Mathf.Sin(k * Mathf.PI) * 0.05f : 0f;
                // Legs and arms splayed out while lying there.
                legL.Pose(new Vector3(12f, 0f, 10f));
                legR.Pose(new Vector3(-8f, 0f, -10f));
                armL.Pose(new Vector3(0f, 0f, 60f));
                armR.Pose(new Vector3(0f, 0f, -60f));
            }
            else if (knockT < fallSeconds + downSeconds + getUpSeconds)
            {
                float k = (knockT - fallSeconds - downSeconds) / getUpSeconds;
                tilt = 90f * (1f - Mathf.SmoothStep(0f, 1f, k));
            }
            else
            {
                knockT = -1f;
                body.t.localRotation = body.rot;
                body.t.localPosition = body.pos;
                if (path != null) path.Paused = false;
                return;
            }
            body.t.localRotation = Quaternion.AngleAxis(tilt, fallAxis) * body.rot;
            // Pivot is at the feet; lying flat, lift by about half the body's thickness so it rests on the ground.
            body.t.localPosition = body.pos + Vector3.up * (lift + 0.12f * tilt / 90f);
        }

        void AnimateMap()
        {
            if (map.t == null) return;
            if (mapT < 0f) { map.Pose(new Vector3(0f, 0f, Mathf.Sin(Time.time * 1.7f) * 3f)); return; }

            mapT += Time.deltaTime;
            if (mapT <= mapFlightDuration)
            {
                float k = mapT / mapFlightDuration;
                // Up and back over their head, tumbling.
                var offset = new Vector3(0.3f * k, 1.6f * k - 1.4f * k * k, -0.9f * k);
                map.Pose(new Vector3(-540f * k, 120f * k, 200f * k), offset);
                map.t.gameObject.SetActive(true);
            }
            else if (mapT <= mapFlightDuration + mapRespawnSeconds)
            {
                map.t.gameObject.SetActive(false);
            }
            else
            {
                map.Pose(Vector3.zero);
                map.t.gameObject.SetActive(true);
                mapT = -1f;
            }
        }
    }
}
