using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// The black-and-gold mystery box's lid peeks: every few seconds it rattles open a crack on
    /// its back hinge and drops shut, like something inside wants out. Cheap (one rotation).
    /// Built onto the ItemBox prefab by CommodoreCircuit > Interactables > Rebuild Mystery Box.
    /// </summary>
    public class MysteryBoxLid : MonoBehaviour
    {
        [Tooltip("The hinge along the back edge of the lid; it tips around its local X.")]
        public Transform hinge;
        public float everySeconds = 5f;
        public float peekSeconds = 0.4f;
        [Tooltip("How far the lid lifts at most (degrees).")]
        public float peekDegrees = 5f;

        float offset;

        void Awake() => offset = Random.value * everySeconds;   // boxes don't all peek together

        void Update()
        {
            if (!hinge) return;
            float t = Mathf.Repeat(Time.time + offset, everySeconds) - (everySeconds - peekSeconds);
            float angle = t > 0f ? Mathf.Abs(Mathf.Sin(t * 40f)) * peekDegrees : 0f;
            hinge.localRotation = Quaternion.Euler(-angle, 0f, 0f);
        }
    }
}
