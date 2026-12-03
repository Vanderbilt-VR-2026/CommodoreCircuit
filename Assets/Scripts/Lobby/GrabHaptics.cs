using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Controller buzzes for grabbable food (vending snacks, the lobby apples):
    ///   - a short tick in the hand that picks it up,
    ///   - a pulse in the hand that lets it go, stronger and longer the harder it was thrown
    ///     (a gentle set-down barely ticks; a fastball thumps).
    /// Only the hand that did it buzzes, on the headset that did it.
    /// XRGrabNetworkInteractable adds this, so everything grabbable over the network gets it.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class GrabHaptics : MonoBehaviour
    {
        [Header("Pick up")]
        [Range(0f, 1f)] public float pickupAmplitude = 0.35f;
        public float pickupSeconds = 0.06f;

        [Header("Throw")]
        [Tooltip("Release speed (m/s) for the strongest throw buzz.")]
        public float hardThrowSpeed = 12f;
        [Tooltip("Below this release speed (m/s) it's a set-down: just a light tick.")]
        public float minThrowSpeed = 1.5f;
        public Vector2 throwAmplitude = new Vector2(0.2f, 0.9f);
        public Vector2 throwSeconds = new Vector2(0.05f, 0.2f);

        private XRGrabInteractable grab;
        private Rigidbody body;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
        }

        private void OnEnable()
        {
            grab.selectEntered.AddListener(OnPickedUp);
            grab.selectExited.AddListener(OnLetGo);
        }

        private void OnDisable()
        {
            grab.selectEntered.RemoveListener(OnPickedUp);
            grab.selectExited.RemoveListener(OnLetGo);
        }

        private void OnPickedUp(SelectEnterEventArgs args)
        {
            if (args.interactorObject is XRBaseInputInteractor hand)
                hand.SendHapticImpulse(pickupAmplitude, pickupSeconds);
        }

        private void OnLetGo(SelectExitEventArgs args)
        {
            // Cancelled (e.g. the object was destroyed) or handed to the other hand: no throw.
            if (args.isCanceled || grab.isSelected) return;
            if (args.interactorObject is XRBaseInputInteractor hand && isActiveAndEnabled)
                StartCoroutine(ThrowBuzz(hand));
        }

        // XRI gives the object its throw velocity as it detaches; read it a physics step later.
        private IEnumerator ThrowBuzz(XRBaseInputInteractor hand)
        {
            yield return new WaitForFixedUpdate();
            float speed = body ? body.linearVelocity.magnitude : 0f;
            if (speed < minThrowSpeed)
            {
                hand.SendHapticImpulse(throwAmplitude.x * 0.5f, throwSeconds.x);
                yield break;
            }
            float k = Mathf.Clamp01((speed - minThrowSpeed) / Mathf.Max(0.1f, hardThrowSpeed - minThrowSpeed));
            hand.SendHapticImpulse(Mathf.Lerp(throwAmplitude.x, throwAmplitude.y, k), Mathf.Lerp(throwSeconds.x, throwSeconds.y, k));
        }
    }
}
