using CommodoreCircuit.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Takes over a lobby TV when the host starts the race: "GAME STARTING IN", then 3, 2, 1 punching
    /// in with a white flash, then GO! until the track loads. Styled after the "123" racing emblem
    /// (Design/assets). Every TV has one, and they all follow the shared network countdown
    /// (FusionPlayerSpawnerAndLobbyController.CountdownEndTime), so every TV and every player
    /// sees the same number at the same time. Built by LobbyTvBuilder.
    /// </summary>
    public class LobbyTvCountdown : MonoBehaviour
    {
        public const string Heading = "GAME STARTING IN";
        // The heading shows for whatever is left of the countdown before these last numbers.
        private const int Numbers = 3;

        [Tooltip("The TV's normal picture, faded out while the countdown shows.")]
        public CanvasGroup content;
        public CanvasGroup panel;
        public TMP_Text headline;
        public TMP_Text number;
        public Graphic flash;
        public Color numberColor = Color.white;
        public Color goColor = new Color(1f, 0.78f, 0.17f);

        [Header("Sound (optional)")]
        public AudioClip tickClip;
        public AudioClip goClip;
        [Range(0f, 1f)] public float volume = 0.6f;

        private AudioSource source;
        private string showing;
        private float shownAt;

        private void Awake()
        {
            if (panel) panel.alpha = 0f;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.maxDistance = 15f;
            GameAudio.Route(source, GameAudio.Channel.Sfx);
        }

        private void Update()
        {
            string step = CurrentStep();

            float fade = Time.deltaTime * 6f;
            if (panel) panel.alpha = Mathf.MoveTowards(panel.alpha, step != null ? 1f : 0f, fade);
            if (content && panel) content.alpha = 1f - panel.alpha;

            if (step == null)
            {
                showing = null;
                return;
            }
            if (step != showing) Begin(step);

            // Punch in: start big and snap down to size, with a white flash that fades out.
            float k = Time.time - shownAt;
            float settle = Mathf.Clamp01(k / 0.25f);
            float scale = 1f + 0.6f * (1f - settle) * (1f - settle);
            TMP_Text active = step == Heading ? headline : number;
            if (active) active.rectTransform.localScale = Vector3.one * scale;
            if (flash)
            {
                Color c = flash.color;
                c.a = 0.75f * Mathf.Clamp01(1f - k / 0.35f);
                flash.color = c;
            }
        }

        private void Begin(string step)
        {
            showing = step;
            shownAt = Time.time;
            bool heading = step == Heading;
            if (headline) headline.gameObject.SetActive(heading);
            if (number)
            {
                number.gameObject.SetActive(!heading);
                number.text = step;
                number.color = step == "GO!" ? goColor : numberColor;
            }
            AudioClip clip = heading ? null : step == "GO!" ? goClip : tickClip;
            if (clip) source.PlayOneShot(clip, volume);
        }

        // Null when no countdown is running (or we're not in a room yet).
        private static string CurrentStep()
        {
            var lobby = FusionPlayerSpawnerAndLobbyController.Instance;
            if (!lobby || !lobby.Object || !lobby.Object.IsValid || lobby.CountdownEndTime <= 0f) return null;
            float left = lobby.CountdownEndTime - lobby.Runner.SimulationTime;
            if (left > Numbers) return Heading;
            if (left > 0f) return Mathf.CeilToInt(left).ToString();
            return "GO!";
        }
    }
}
