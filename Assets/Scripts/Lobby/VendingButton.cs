using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// One keypad button on the vending machine. Poke it with a finger or grab it with the grip,
    /// and the machine drops that snack. The cap sinks in briefly so you can feel it press.
    /// Built by VendingMachineBuilder; the button's local -Z points into the machine.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class VendingButton : MonoBehaviour
    {
        public VendingMachine machine;
        public int itemIndex;
        [Tooltip("The moving part (cap and icon).")]
        public Transform cap;
        public float pressDepth = 0.008f;
        public float pressTime = 0.15f;

        private XRSimpleInteractable interactable;
        private Vector3 capRest;
        private float releaseAt = -1f;

        private void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            if (cap) capRest = cap.localPosition;
        }

        private void OnEnable() => interactable.selectEntered.AddListener(OnSelectEntered);
        private void OnDisable() => interactable.selectEntered.RemoveListener(OnSelectEntered);

        private void OnSelectEntered(SelectEnterEventArgs args) => Press();

        public void Press()
        {
            if (machine) machine.Dispense(itemIndex);
            if (!cap) return;
            cap.localPosition = capRest - Vector3.forward * pressDepth;
            releaseAt = Time.time + pressTime;
        }

        private void Update()
        {
            if (releaseAt < 0f || Time.time < releaseAt) return;
            cap.localPosition = capRest;
            releaseAt = -1f;
        }
    }
}
