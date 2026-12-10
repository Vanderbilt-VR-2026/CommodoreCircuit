using System;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// A little product-commercial studio far below the lobby floor: the scooter spins on a lit
    /// podium while a camera films it into a render texture shown on the two hanging TVs.
    /// The camera works through a list of shots (wide, low hero, high three-quarter...), slowly
    /// dollying in on each. Every shot shows the next scooter skin (Lemon, Lime, Orange,
    /// Watermelon, Strawberry, Campus Security) with its name and tagline as the caption.
    ///
    /// Between shots the picture fades smoothly through black (eased, not a hard dip), the skin is
    /// swapped while it's dark, and the new scooter glides up to full size with a quick extra spin
    /// as it fades in. The captions fade and slide in a moment later. Built by LobbyTvBuilder.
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
        [Tooltip("Seconds to fade out at the end of a shot, and again to fade in at the start of the next.")]
        public float fadeTime = 0.7f;
        public Shot[] shots;

        [Header("Scooters")]
        [Tooltip("Show every scooter skin in turn, one per shot. Off: just the Lemon, with each shot's own caption.")]
        public bool cycleSkins = true;
        [Tooltip("Extra spin speed (times normal) as a new scooter fades in.")]
        public float arrivalSpin = 5f;
        [Tooltip("How small the scooter starts as it glides in (1 = no change).")]
        [Range(0.5f, 1f)] public float arrivalScale = 0.85f;
        [Tooltip("How far the captions slide in from the left (canvas units).")]
        public float captionSlide = 40f;

        [Header("TVs")]
        public RawImage[] screens;
        public TMP_Text[] titles;
        public TMP_Text[] subtitles;
        public CanvasGroup[] captions;

        [Header("Cost")]
        [Tooltip("The studio camera draws one frame in this many. 2 = about 36 fps on Quest, plenty for a TV, at half the cost.")]
        [Min(1)] public int renderEvery = 2;

        private int shot = -1;
        private int skin = -1;
        private float shotStart;
        private Transform model;
        private Vector3 modelScale = Vector3.one;
        private Vector2[] captionHome;

        private void OnEnable()
        {
            // The builder copies the race scooter onto the turntable as "Lemon Scooter".
            if (model == null && turntable != null)
            {
                model = turntable.Find("Lemon Scooter");
                if (model == null && turntable.childCount > 0) model = turntable.GetChild(0);
                if (model != null) modelScale = model.localScale;
            }
            if (captionHome == null && captions != null)
            {
                captionHome = new Vector2[captions.Length];
                for (int i = 0; i < captions.Length; i++)
                    if (captions[i] && captions[i].transform is RectTransform rt) captionHome[i] = rt.anchoredPosition;
            }
            NextShot();
        }

        private void Update()
        {
            // The render texture keeps the last picture between draws.
            if (studioCamera) studioCamera.enabled = Time.frameCount % Mathf.Max(1, renderEvery) == 0;
            if (shots == null || shots.Length == 0 || !studioCamera || !focus)
            {
                if (turntable) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
                return;
            }

            float elapsed = Time.time - shotStart;
            if (elapsed >= shotTime)
            {
                NextShot();
                elapsed = 0f;
            }
            float t = elapsed / shotTime;
            Shot s = shots[shot];

            // 0 -> 1 over the fade at the start of the shot, and 1 -> 0 over the fade at the end.
            float fade = Mathf.Max(fadeTime, 0.01f);
            float fadeIn = Smooth(elapsed / fade);
            float fadeOut = Smooth((shotTime - elapsed) / fade);
            float visible = Mathf.Min(fadeIn, fadeOut);

            // The new scooter arrives with a quick extra spin that settles, and glides up to full size.
            float arriving = 1f - fadeIn;
            if (turntable) turntable.Rotate(0f, spinSpeed * (1f + arrivalSpin * arriving) * Time.deltaTime, 0f, Space.Self);
            if (model) model.localScale = modelScale * Mathf.Lerp(arrivalScale, 1f, Smooth(elapsed / (fade * 1.6f)));

            // Ease the dolly so it starts and ends gently, like a camera on a slider.
            float ease = t * t * (3f - 2f * t);
            float distance = s.distance - s.dolly * ease;
            Quaternion around = Quaternion.Euler(0f, s.yaw + s.drift * (t - 0.5f), 0f);
            Vector3 center = focus.position;
            studioCamera.transform.position = center + around * new Vector3(0f, s.height, -distance);
            studioCamera.transform.LookAt(center + Vector3.up * s.lookHeight);
            studioCamera.fieldOfView = s.fieldOfView;

            // Fade through black at each cut, and bring the captions in a little after the picture.
            Color tint = new Color(visible, visible, visible, 1f);
            foreach (RawImage screen in screens)
                if (screen) screen.color = tint;
            float captionIn = Smooth((elapsed - fade * 0.8f) / 0.6f);
            float captionAlpha = Mathf.Min(captionIn, fadeOut);
            for (int i = 0; i < captions.Length; i++)
            {
                CanvasGroup caption = captions[i];
                if (!caption) continue;
                caption.alpha = captionAlpha;
                if (captionHome != null && i < captionHome.Length && caption.transform is RectTransform rt)
                    rt.anchoredPosition = captionHome[i] + new Vector2(-captionSlide * (1f - captionIn), 0f);
            }
        }

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private void NextShot()
        {
            if (shots == null || shots.Length == 0) return;
            shot = (shot + 1) % shots.Length;
            shotStart = Time.time;

            string title = shots[shot].title, subtitle = shots[shot].subtitle;
            if (cycleSkins && model)
            {
                // The screen is black right now, so the swap is never seen.
                skin = ScooterSkins.Wrap(skin + 1);
                ScooterSkins.Apply(model, skin);
                ScooterSkins.AddDecor(model, model, Vector3.zero, skin);
                title = skin == ScooterSkins.SecurityIndex ? ScooterSkins.Names[skin] : "THE " + ScooterSkins.Names[skin];
                subtitle = ScooterSkins.Taglines[skin];
            }
            foreach (TMP_Text t in titles)
                if (t) t.text = title;
            foreach (TMP_Text t in subtitles)
                if (t) t.text = subtitle;
        }
    }
}
