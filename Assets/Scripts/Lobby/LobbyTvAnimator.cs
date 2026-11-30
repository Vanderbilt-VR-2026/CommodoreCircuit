using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Small looping motion for the lobby TV diagrams (built by LobbyTvBuilder):
    ///   Wiggle - rocks back and forth by <see cref="amount"/> degrees (twisting handlebar, tilting stick)
    ///   Pulse  - grows by <see cref="amount"/> (x1) and back
    ///   Blink  - fades its colour to <see cref="blinkColor"/> and back (highlighting a button)
    ///   Move   - glides to <see cref="moveOffset"/>, holds, and glides back (hands reaching for the bars)
    /// Give a row of these different <see cref="phase"/> values so they take turns.
    /// </summary>
    public class LobbyTvAnimator : MonoBehaviour
    {
        public enum Mode { Wiggle, Pulse, Blink, Move }

        public Mode mode;
        public float amount = 20f;
        [Tooltip("Seconds for one full cycle.")]
        public float period = 2f;
        [Range(0f, 1f)] public float phase;
        public Color blinkColor = new Color(1f, 0.78f, 0.17f);
        public Vector2 moveOffset;

        private RectTransform rect;
        private Graphic graphic;
        private Vector2 startPosition;
        private Quaternion startRotation;
        private Vector3 startScale;
        private Color baseColor;

        private void Awake()
        {
            rect = (RectTransform)transform;
            graphic = GetComponent<Graphic>();
            startPosition = rect.anchoredPosition;
            startRotation = rect.localRotation;
            startScale = rect.localScale;
            if (graphic) baseColor = graphic.color;
        }

        private void Update()
        {
            float t = Time.time / Mathf.Max(period, 0.01f) + phase;
            float wave = Mathf.Sin(t * Mathf.PI * 2f);
            // 0 -> 1 -> 0 over a cycle, easing in and out and resting a moment at each end.
            float hold = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.PingPong(t * 2f, 1f) * 1.5f - 0.25f));

            switch (mode)
            {
                case Mode.Wiggle:
                    rect.localRotation = startRotation * Quaternion.Euler(0f, 0f, wave * amount);
                    break;
                case Mode.Pulse:
                    rect.localScale = startScale * (1f + amount * Mathf.Max(0f, wave));
                    break;
                case Mode.Blink:
                    if (graphic) graphic.color = Color.Lerp(baseColor, blinkColor, Mathf.Max(0f, wave));
                    break;
                case Mode.Move:
                    rect.anchoredPosition = startPosition + moveOffset * hold;
                    break;
            }
        }
    }
}
