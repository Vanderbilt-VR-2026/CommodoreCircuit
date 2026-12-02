using CommodoreCircuit.Race;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Brings the campus tour golf cart to life: beep-beep and a flashing roof light as
    /// its tell, the light keeps flashing while it drives across, and the wheels roll.
    /// The driving itself is the <see cref="PathMover"/> on the prefab root.
    /// </summary>
    public class GolfCartAnimator : MonoBehaviour
    {
        public PathMover path;
        [Tooltip("Rolled around their own X axis while driving.")]
        public Transform[] wheels;
        public float wheelRadius = 0.22f;
        [Tooltip("Flashes during the tell and while driving.")]
        public Renderer beacon;
        public float flashRate = 4f;
        [Range(0f, 1f)] public float hornVolume = 0.8f;

        float roll;
        Quaternion[] wheelRest;

        void Awake()
        {
            if (path == null) path = GetComponentInParent<PathMover>();
            if (wheels == null) wheels = new Transform[0];
            wheelRest = new Quaternion[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i] != null) wheelRest[i] = wheels[i].localRotation;
        }

        void OnEnable()
        {
            if (path != null) path.onTell.AddListener(Honk);
        }

        void OnDisable()
        {
            if (path != null) path.onTell.RemoveListener(Honk);
        }

        void Honk()
        {
            // Two short beeps (0 Hz = a gap).
            AudioSource.PlayClipAtPoint(RaceTones.Get(0.12f, 466f, 0f, 466f), transform.position, hornVolume);
        }

        void Update()
        {
            if (path == null) return;

            float speed = path.CurrentSpeed;
            if (speed > 0f && wheelRadius > 0f)
            {
                roll += speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
                for (int i = 0; i < wheels.Length; i++)
                    if (wheels[i] != null) wheels[i].localRotation = wheelRest[i] * Quaternion.Euler(roll, 0f, 0f);
            }

            if (beacon != null)
            {
                bool busy = path.State == PathMover.MoveState.Tell || path.State == PathMover.MoveState.Moving;
                beacon.enabled = !busy || Mathf.Repeat(Time.time * flashRate, 1f) < 0.5f;
            }
        }
    }
}
