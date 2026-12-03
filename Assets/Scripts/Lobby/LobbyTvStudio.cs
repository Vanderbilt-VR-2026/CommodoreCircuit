using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// A little product-commercial studio far below the lobby floor: the scooter spins on a lit
    /// podium while a camera films it into a render texture shown on the two hanging TVs.
    /// The camera works through a list of shots (wide, low hero, high three-quarter...), slowly
    /// dollying in on each, dipping to black between them, and the TVs' captions change with
    /// each shot. Built by LobbyTvBuilder.
    /// </summary>
    public class LobbyTvStudio : MonoBehaviour
    {
        [Serializable]
        public class Shot
        {
            [Tooltip("Metres from the focus point at the start of the shot.")]
            public float distance = 3.5f;
            [Tooltip("How far the camera creeps in over the shot.")]
            public float dolly = 0.6f;
            public float height = 1f;
            [Tooltip("Where the camera aims, above the focus point.")]
            public float lookHeight = 0.5f;
            [Tooltip("Camera angle around the podium. The scooter spins anyway; this sets the background.")]
            public float yaw;
            [Tooltip("Degrees the camera drifts sideways over the shot.")]
            public float drift = 10f;
            public float fieldOfView = 30f;
            public string title;
            public string subtitle;
        }

        public Transform turntable;
        public Camera studioCamera;
        [Tooltip("The point the camera circles and looks at: the middle of the podium top.")]
        public Transform focus;
        public float spinSpeed = 18f;
        public float shotTime = 7f;
        public float dipTime = 0.35f;
        public Shot[] shots;

        [Header("TVs")]
        public RawImage[] screens;
        public TMP_Text[] titles;
        public TMP_Text[] subtitles;
        public CanvasGroup[] captions;

        [Header("Cost")]
        [Tooltip("The studio camera draws one frame in this many. 2 = about 36 fps on Quest, plenty for a TV, at half the cost.")]
        [Min(1)] public int renderEvery = 2;

        private int shot = -1;
        private float shotStart;

        private void OnEnable() => NextShot();

        private void Update()
        {
            // The render texture keeps the last picture between draws.
            if (studioCamera) studioCamera.enabled = Time.frameCount % Mathf.Max(1, renderEvery) == 0;
            if (turntable) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
            if (shots == null || shots.Length == 0 || !studioCamera || !focus) return;

            float elapsed = Time.time - shotStart;
            if (elapsed >= shotTime)
            {
                NextShot();
                elapsed = 0f;
            }
            float t = elapsed / shotTime;
            Shot s = shots[shot];

            // Ease the dolly so it starts and ends gently, like a camera on a slider.
            float ease = t * t * (3f - 2f * t);
            float distance = s.distance - s.dolly * ease;
            Quaternion around = Quaternion.Euler(0f, s.yaw + s.drift * (t - 0.5f), 0f);
            Vector3 center = focus.position;
            studioCamera.transform.position = center + around * new Vector3(0f, s.height, -distance);
            studioCamera.transform.LookAt(center + Vector3.up * s.lookHeight);
            studioCamera.fieldOfView = s.fieldOfView;

            // Dip to black at each cut, and fade the captions in a little after the picture.
            float dip = Mathf.Clamp01(Mathf.Min(elapsed, shotTime - elapsed) / Mathf.Max(dipTime, 0.01f));
            Color tint = new Color(dip, dip, dip, 1f);
            foreach (RawImage screen in screens)
                if (screen) screen.color = tint;
            float captionAlpha = Mathf.Clamp01(Mathf.Min(elapsed - 0.6f, shotTime - elapsed) / 0.5f);
            foreach (CanvasGroup caption in captions)
                if (caption) caption.alpha = captionAlpha;
        }

        private void NextShot()
        {
            if (shots == null || shots.Length == 0) return;
            shot = (shot + 1) % shots.Length;
            shotStart = Time.time;
            foreach (TMP_Text title in titles)
                if (title) title.text = shots[shot].title;
            foreach (TMP_Text subtitle in subtitles)
                if (subtitle) subtitle.text = shots[shot].subtitle;
        }
    }
}
