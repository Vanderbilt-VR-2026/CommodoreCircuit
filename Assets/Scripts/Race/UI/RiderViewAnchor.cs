using CommodoreCircuit.Scooter;
using UnityEngine;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// Keeps a world-space canvas in front of the rider: ahead along the SCOOTER's
    /// heading (so it doesn't swim when you look around), at a height relative to the
    /// rider's EYES (so it suits tall and short players), and turned to face them.
    /// Head-locked UI makes people sick in VR; this rides with the scooter instead.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after the scooter and XR rig have moved this frame
    public class RiderViewAnchor : MonoBehaviour
    {
        [Tooltip("The scooter. Its heading decides 'forward'. If empty, the camera's heading is used.")]
        public Transform vehicle;
        [Tooltip("Metres ahead of the eyes.")]
        public float distance = 3f;
        [Tooltip("Metres above (+) or below (-) eye level.")]
        public float height = 0f;
        [Tooltip("Metres to the right (+) or left (-).")]
        public float sideways = 0f;
        [Tooltip("Turn to face the eyes. Off keeps the panel upright and square to the scooter.")]
        public bool faceRider = true;

        [Header("Third person")]
        [Tooltip("In the third-person chase view, pin the panel to the bottom of the screen instead of placing it " +
                 "ahead of the scooter (which makes it swing around the screen whenever the scooter turns).")]
        public bool pinToScreenInThirdPerson = false;
        [Tooltip("Metres in front of the camera when pinned.")]
        public float pinnedDistance = 1.1f;
        [Tooltip("Metres below the middle of the screen when pinned.")]
        public float pinnedHeight = -0.38f;
        [Tooltip("How quickly the panel catches up with the camera (higher = stiffer). A little lag keeps VR comfortable.")]
        public float pinnedFollow = 14f;

        private Camera cachedCamera;
        private Vector3 baseScale = Vector3.one;
        private bool hasBaseScale, scaled;
        private Quaternion smoothedView = Quaternion.identity;
        private bool hasSmoothedView;

        private void LateUpdate()
        {
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled) cachedCamera = Camera.main;
            if (cachedCamera == null) return;

            Transform eye = cachedCamera.transform;

            // Victory overlook giant mode: the player is many times bigger, so panels sit that much further away and
            // are that much bigger (a panel 1 m from giant eyes would look doubled and tiny).
            float k = CommodoreCircuit.Race.VictoryOverlook.ViewScale;
            if (!hasBaseScale) { baseScale = transform.localScale; hasBaseScale = true; }
            if (Mathf.Abs(k - 1f) > 0.001f || scaled)
            {
                transform.localScale = baseScale * k;
                scaled = Mathf.Abs(k - 1f) > 0.001f;
            }

            if (pinToScreenInThirdPerson && (ThirdPersonView.Enabled || CommodoreCircuit.Race.VictoryOverlook.Active))
            {
                // Sit in the camera's own frame: always at the bottom of the screen, whatever the scooter does.
                if (!hasSmoothedView) { smoothedView = eye.rotation; hasSmoothedView = true; }
                smoothedView = Quaternion.Slerp(smoothedView, eye.rotation, 1f - Mathf.Exp(-pinnedFollow * Time.unscaledDeltaTime));
                transform.position = eye.position + smoothedView * new Vector3(sideways, pinnedHeight, pinnedDistance) * k;
                transform.rotation = smoothedView;
                return;
            }
            hasSmoothedView = false;

            Vector3 forward = Flat(vehicle ? vehicle.forward : eye.forward);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 pos = eye.position + (forward * distance + Vector3.up * height + right * sideways) * k;
            transform.position = pos;

            // A UI canvas reads correctly when its +Z points away from the viewer.
            Vector3 look = faceRider ? pos - eye.position : forward;
            if (look.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}
