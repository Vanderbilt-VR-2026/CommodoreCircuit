using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Makes throws go far. While an object is held it watches how fast the hand moves, and on
    /// release launches it at the fastest recent hand speed, multiplied up.
    /// XRGrabNetworkInteractable adds this to everything grabbable over the network.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public class ThrowBoost : MonoBehaviour
    {
        [Tooltip("Thrown speed as a multiple of the hand's speed.")]
        public float multiplier = 4f;
        [Tooltip("Fastest a throw can go (m/s).")]
        public float maxSpeed = 22f;
        [Tooltip("Slower than this (m/s) is setting it down, which isn't boosted.")]
        public float minHandSpeed = 0.7f;

        // How far back to look for the peak of the swing; people let go a little after it.
        private const float Window = 0.2f;

        private struct Sample { public float time; public Vector3 velocity; }

        private readonly List<Sample> samples = new List<Sample>();
        private XRGrabInteractable grab;
        private Rigidbody body;
        private Transform hand;
        private Vector3 lastPosition;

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
            StopAllCoroutines();
            hand = args.interactorObject.transform;
            lastPosition = hand.position;
            samples.Clear();
        }

        private void Update()
        {
            if (!hand || !grab.isSelected || Time.deltaTime <= 0f) return;
            samples.Add(new Sample { time = Time.time, velocity = (hand.position - lastPosition) / Time.deltaTime });
            lastPosition = hand.position;
            samples.RemoveAll(s => Time.time - s.time > Window);
        }

        private void OnLetGo(SelectExitEventArgs args)
        {
            if (args.isCanceled || grab.isSelected || !isActiveAndEnabled) return;
            hand = null;

            Vector3 fastest = Vector3.zero;
            foreach (Sample s in samples)
                if (s.velocity.sqrMagnitude > fastest.sqrMagnitude) fastest = s.velocity;
            float speed = fastest.magnitude;
            if (speed < minHandSpeed) return;

            StartCoroutine(Launch(fastest / speed * Mathf.Min(speed * multiplier, maxSpeed)));
        }

        // XRI sets its own, weaker throw velocity as it lets go, so ours goes on just after.
        private IEnumerator Launch(Vector3 velocity)
        {
            yield return null;
            yield return new WaitForFixedUpdate();

            // Online, only the owner can move it. Right after a quick grab, ownership may still be on its way.
            var net = GetComponent<NetworkObject>();
            for (float waited = 0f; net && net.IsValid && !net.HasStateAuthority; waited += Time.deltaTime)
            {
                if (waited > 0.5f) yield break;
                yield return null;
            }
            if (grab.isSelected) yield break;

            body.isKinematic = false;
            body.linearVelocity = velocity;
            body.WakeUp();
        }
    }
}
