using CommodoreCircuit.Audio;
using UnityEngine;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Trigger over the lobby trash can: a vending machine snack that's let go inside it disappears
    /// (for everyone, when in a Fusion room). Snacks still in a hand are left alone until released.
    /// Built by VendingMachineBuilder.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class VendingTrashCan : MonoBehaviour
    {
        public AudioClip trashClip;
        [Range(0f, 1f)] public float volume = 0.7f;

        private AudioSource source;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.maxDistance = 10f;
            GameAudio.Route(source, GameAudio.Channel.Sfx);
        }

        // Stay, not Enter, so a snack released while already inside the opening still goes.
        private void OnTriggerStay(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            VendingItem item = body ? body.GetComponent<VendingItem>() : null;
            if (!item || item.IsHeld) return;
            if (item.Discard() && trashClip) source.PlayOneShot(trashClip, volume);
        }
    }
}
