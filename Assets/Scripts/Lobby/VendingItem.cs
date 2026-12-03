using Fusion;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// One snack from the lobby vending machine. A single networked prefab (built by
    /// VendingMachineBuilder) holds every snack model as a child; ItemIndex picks which one
    /// shows. The machine sets it before spawning, so every client shows the same snack.
    /// Grabbing and throwing work like the lobby apples (XRGrabNetworkInteractable).
    ///
    /// Before joining a room (still on the lobby menu) the machine instantiates a plain local
    /// copy instead, and SetLocal picks the model.
    /// </summary>
    public class VendingItem : NetworkBehaviour
    {
        [Tooltip("One child per snack, in the machine's shelf order. Filled in by VendingMachineBuilder.")]
        public GameObject[] models;
        [Tooltip("Box collider size for each model.")]
        public Vector3[] colliderSizes;

        [Networked] public int ItemIndex { get; set; }

        private XRGrabInteractable grab;
        private bool local;
        private bool discarded;

        public bool IsHeld => grab && grab.isSelected;

        private void Awake() => grab = GetComponent<XRGrabInteractable>();

        public override void Spawned() => Show(ItemIndex);

        public void SetLocal(int index)
        {
            local = true;
            Show(index);
        }

        private void Show(int index)
        {
            if (models == null || models.Length == 0) return;
            index = Mathf.Clamp(index, 0, models.Length - 1);
            for (int i = 0; i < models.Length; i++)
                if (models[i]) models[i].SetActive(i == index);
            var box = GetComponent<BoxCollider>();
            if (box && colliderSizes != null && index < colliderSizes.Length) box.size = colliderSizes[index];
        }

        /// <summary>
        /// Removes the snack for everyone. Only the client simulating it (its state authority) can
        /// despawn it; on the others this does nothing and the despawn arrives over the network.
        /// Returns true if it was removed here.
        /// </summary>
        public bool Discard()
        {
            if (discarded) return false;
            if (Object && Object.IsValid)
            {
                if (!HasStateAuthority) return false;
                discarded = true;
                Runner.Despawn(Object);
                return true;
            }
            if (!local) return false;
            discarded = true;
            Destroy(gameObject);
            return true;
        }
    }
}
