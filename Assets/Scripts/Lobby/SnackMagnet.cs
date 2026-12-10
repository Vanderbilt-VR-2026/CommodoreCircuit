using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Vending snacks fly to your hand: point toward one from up to a couple of metres away and
    /// squeeze grip. Anything you can already reach is grabbed the normal way first.
    /// Adds itself to the scene, so there's nothing to set up.
    /// </summary>
    public class SnackMagnet : MonoBehaviour
    {
        private const float Reach = 2.5f;        // metres from the hand
        private const float AimAngle = 40f;      // degrees off where the hand points
        private const float CloseEnough = 0.7f;  // this near, aim doesn't matter
        private const float FlyTime = 0.25f;     // seconds to reach the hand

        private XRBaseInputInteractor[] hands = new XRBaseInputInteractor[0];
        private float nextHandSearch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (scene, mode) => TryAdd();
            TryAdd();
        }

        private static void TryAdd()
        {
            if (FindAnyObjectByType<VendingMachine>() && !FindAnyObjectByType<SnackMagnet>())
                new GameObject("Snack Magnet").AddComponent<SnackMagnet>();
        }

        // After the interaction system, so a normal grab this frame wins.
        private void LateUpdate()
        {
            if (Time.unscaledTime >= nextHandSearch)
            {
                nextHandSearch = Time.unscaledTime + 1f;
                hands = FindObjectsByType<XRBaseInputInteractor>(FindObjectsSortMode.None);
            }

            foreach (var hand in hands)
            {
                if (!hand || !hand.isActiveAndEnabled || hand.hasSelection) continue;
                if (!(hand is NearFarInteractor || hand is XRDirectInteractor)) continue;
                if (!hand.selectInput.ReadWasPerformedThisFrame()) continue;
                Pull(hand);
            }
        }

        private static void Pull(XRBaseInputInteractor hand)
        {
            XRGrabInteractable best = null;
            float bestScore = float.MaxValue;
            foreach (var snack in FindObjectsByType<VendingItem>(FindObjectsSortMode.None))
            {
                if (snack.IsHeld || !snack.TryGetComponent(out XRGrabInteractable grab) || !grab.enabled) continue;
                Vector3 to = snack.transform.position - hand.transform.position;
                float distance = to.magnitude;
                float angle = Vector3.Angle(hand.transform.forward, to);
                if (distance > Reach || (distance > CloseEnough && angle > AimAngle)) continue;
                float score = distance + angle / AimAngle;
                if (score < bestScore) { bestScore = score; best = grab; }
            }
            if (!best || !hand.interactionManager) return;

            best.attachEaseInTime = FlyTime;
            best.farAttachMode = InteractableFarAttachMode.Near;
            hand.interactionManager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)best);
        }
    }
}
