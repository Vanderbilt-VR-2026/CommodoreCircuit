using System.Collections.Generic;
using TMPro;
using CommodoreCircuit.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// A small panel docked right under the minimap, as wide as it is:
    ///   [position]  00:42.17
    ///               LAP 2/3      BEST 00:31.20
    /// plus a big "LAP 2" / "FINAL LAP!" callout up in view when a lap is completed.
    /// The timer freezes on your finish time.
    /// </summary>
    [DefaultExecutionOrder(1001)]   // after RiderViewAnchor has placed the minimap
    public class RaceTimerHud : MonoBehaviour
    {
        private const float PanelWidth = 500f, PanelHeight = 118f;
        private const float GapMetres = 0.008f;
        // The minimap moves up this much to make room underneath.
        private const float MinimapLift = 0.07f;

        private RectTransform panelRect;
        private RectTransform minimap;

        [SerializeField] private CanvasGroup group;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text lapText;
        [SerializeField] private TMP_Text bestLapText;

        [Header("Position")]
        [SerializeField] private Image positionBadge;
        [Tooltip("Badge art for 1st, 2nd, 3rd, 4th... Positions past the end use the text instead.")]
        [SerializeField] private Sprite[] positionBadges;
        [SerializeField] private TMP_Text positionText;
        [Tooltip("Hide position in solo races (always 1st).")]
        [SerializeField] private bool hidePositionWhenSolo = true;

        [Header("Lap callout")]
        [SerializeField] private CanvasGroup calloutGroup;
        [SerializeField] private TMP_Text calloutText;
        [SerializeField] private float calloutSeconds = 1.8f;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip lapClip;
        [SerializeField] private AudioClip finalLapClip;

        [Header("Colors")]
        [SerializeField] private Color timeColor = new Color(1f, 0.78f, 0.17f);       // Bright Gold
        [SerializeField] private Color newBestColor = new Color(0.68f, 0.92f, 0f);    // Lime Green #AEEA00
        [SerializeField] private Color bestColor = new Color(0.8f, 0.8f, 0.8f);

        /// <summary>The font the readout uses, so the on-scooter display can match it.</summary>
        public TMP_FontAsset Font => timeText ? timeText.font : null;

        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private RaceProgress subscribed;
        private float calloutUntil = -1f;
        private float bestFlashUntil = -1f;
        private int lastPosition = -1;
        private float standingsTimer;

        private void Awake()
        {
            GameAudio.Route(audioSource, GameAudio.Channel.UI);
            if (lapClip == null) lapClip = RaceTones.Get(0.1f, 659f, 988f);
            if (finalLapClip == null) finalLapClip = RaceTones.Get(0.1f, 659f, 880f, 988f, 1319f);
            RaceUi.Show(calloutGroup, this, false);
            ApplySimpleStyle();
        }

        private void LateUpdate()
        {
            if (!minimap && !FindMinimap()) return;
            if (!panelRect) return;

            // As wide as the map, and just below its bottom edge, wherever the map is.
            float mapScale = minimap.lossyScale.y;
            float scale = minimap.rect.width * minimap.lossyScale.x / PanelWidth;
            transform.localScale = Vector3.one * (scale / (transform.parent ? transform.parent.lossyScale.x : 1f));
            transform.rotation = minimap.rotation;
            Vector3 target = minimap.position -
                             minimap.up * (minimap.rect.height * 0.5f * mapScale + GapMetres + PanelHeight * 0.5f * scale);
            transform.position += target - panelRect.position;
        }

        private bool FindMinimap()
        {
            var map = FindAnyObjectByType<RaceMinimap>(FindObjectsInactive.Include);
            if (!map) return false;   // no minimap: stay where the scene put us
            minimap = (RectTransform)map.transform;
            var mapAnchor = map.GetComponent<RiderViewAnchor>();
            if (mapAnchor) mapAnchor.height += MinimapLift;
            var ownAnchor = GetComponent<RiderViewAnchor>();
            if (ownAnchor) ownAnchor.enabled = false;
            return true;
        }

        // A plain look in place of the framed art plate and medal badges: white text in one font on a soft
        // dark panel. It is done here, on the objects already in the scene, so no scene has to be edited.
        private void ApplySimpleStyle()
        {
            Transform content = timeText ? timeText.transform.parent : null;
            if (content == null) return;

            Transform plate = content.Find("Plate");
            if (plate) plate.gameObject.SetActive(false);
            positionBadges = null;
            if (positionBadge) positionBadge.gameObject.SetActive(false);

            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(content, false);
            panel.transform.SetAsFirstSibling();
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(20f, 0f);
            rect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            panelRect = rect;
            var image = panel.AddComponent<Image>();
            image.color = new Color(0.05f, 0.06f, 0.08f, 0.6f);
            image.raycastTarget = false;

            TMP_FontAsset font = timeText.font;
            foreach (TMP_Text text in new[] { lapText, bestLapText, positionText })
                if (text && font) text.font = font;
            if (positionText) positionText.rectTransform.anchoredPosition = new Vector2(-170f, 6f);
            if (lapText) lapText.color = Color.white;
            timeColor = Color.white;
            bestColor = new Color(0.75f, 0.78f, 0.82f);
        }

        private void OnDisable() => Subscribe(null);

        private void Update()
        {
            var session = RaceSession.Current;
            var me = RaceProgress.Local;
            Subscribe(me);

            // Hidden only if the handlebar display is switched on and showing instead.
            bool show = session != null && me != null && session.Phase != RacePhase.Waiting && !ScooterDashboard.Showing;
            RaceUi.Show(group, this, show);
            UpdateCallout();
            if (!show) return;

            float t = me.Finished ? me.FinishTime : me.RaceTime;
            timeText.text = RaceFormat.Time(t);
            timeText.color = me.Finished ? newBestColor : timeColor;

            lapText.text = me.Finished ? "FINISHED" : $"LAP {me.CurrentLap}/{session.Laps}";

            bool flashing = Time.time < bestFlashUntil;
            bestLapText.text = me.BestLapTime > 0f ? $"BEST {RaceFormat.Time(me.BestLapTime)}" : $"BEST {RaceFormat.NoTime}";
            bestLapText.color = flashing ? newBestColor : bestColor;

            // Standings don't change every frame; 5 Hz is plenty and avoids garbage.
            standingsTimer -= Time.deltaTime;
            if (standingsTimer <= 0f)
            {
                standingsTimer = 0.2f;
                UpdatePosition(session);
            }
        }

        private void UpdatePosition(IRaceSession session)
        {
            session.GetStandings(standings);
            int pos = 0;
            foreach (var s in standings) if (s.IsLocal) { pos = s.Position; break; }

            bool hide = pos <= 0 || (hidePositionWhenSolo && standings.Count <= 1);
            if (positionBadge) positionBadge.enabled = !hide && positionBadges != null && pos <= positionBadges.Length && positionBadges[pos - 1];
            if (positionText) positionText.enabled = !hide && (positionBadge == null || !positionBadge.enabled);
            if (hide || pos == lastPosition) return;

            lastPosition = pos;
            if (positionBadge && positionBadge.enabled) positionBadge.sprite = positionBadges[pos - 1];
            if (positionText) positionText.text = RaceFormat.Ordinal(pos);
        }

        private void Subscribe(RaceProgress me)
        {
            if (subscribed == me) return;
            if (subscribed) subscribed.LapCompleted -= OnLapCompleted;
            subscribed = me;
            if (subscribed) subscribed.LapCompleted += OnLapCompleted;
        }

        private void OnLapCompleted(int completed)
        {
            var session = RaceSession.Current;
            int laps = session?.Laps ?? 3;
            bool final = completed == laps - 1;
            if (calloutText) calloutText.text = final ? "FINAL LAP!" : $"LAP {completed + 1}";
            calloutUntil = Time.time + calloutSeconds;

            var me = RaceProgress.Local;
            if (me && me.LastLapTime > 0f && Mathf.Approximately(me.LastLapTime, me.BestLapTime) && completed > 1)
                bestFlashUntil = Time.time + 2f;

            if (audioSource) audioSource.PlayOneShot(final ? finalLapClip : lapClip);
            RaceHaptics.Pulse(0.4f, 0.12f);
        }

        private void UpdateCallout()
        {
            bool on = Time.time < calloutUntil;
            RaceUi.Show(calloutGroup, this, on);
            if (!on || !calloutGroup) return;
            float remaining = calloutUntil - Time.time;
            float age = calloutSeconds - remaining;
            calloutGroup.alpha = Mathf.Clamp01(remaining / 0.35f);
            calloutGroup.transform.localScale = Vector3.one * Mathf.Lerp(1.35f, 1f, Mathf.Clamp01(age / 0.2f));
        }
    }
}
