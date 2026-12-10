using System.Collections.Generic;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// A small race display mounted on the scooter's handlebar, in first person: the race time big, with
    /// the lap and (in a race with others) your position underneath. It is part of the scooter instead of
    /// floating in your view, so you look down at it like a bike computer.
    ///
    /// It sits just above the middle of the bars and stays square to the scooter (it doesn't swing with
    /// your head or the steering). Only its tilt follows your eye height, so it faces you whether you're
    /// tall or short. In third-person view, or with no headset, it is hidden and the plain on-screen
    /// panel (<see cref="RaceTimerHud"/>) is used instead; <see cref="Showing"/> tells that panel to step aside.
    ///
    /// Currently switched off (<see cref="UseHandlebarDisplay"/>): the time sits under the minimap instead.
    ///
    /// When on, it builds itself on every scooter when the scene loads. Everything is UI, so it adds no meshes to the
    /// scooter (other players' copies of your scooter don't get a display).
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class ScooterDashboard : MonoBehaviour
    {
        /// <summary>True while the on-scooter display is up, so the on-screen panel hides.</summary>
        public static bool Showing { get; private set; }

        /// <summary>Set to true to bring back the display on the handlebar.</summary>
        public static readonly bool UseHandlebarDisplay = false;

        private const float Px = 0.0005f;                                   // 1 canvas unit = 0.5 mm
        private static readonly Vector3 AboveBars = new Vector3(0f, 0.075f, -0.03f);
        private static readonly Color Ink = new Color(0.05f, 0.06f, 0.08f, 0.94f);
        private static readonly Color Gold = new Color32(0xCF, 0xAE, 0x70, 0xFF);

        private ScooterController scooter;
        private Transform tilt;
        private TMP_Text timeText;
        private TMP_Text lapText;
        private TMP_Text positionText;
        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private float standingsTimer;
        private float pitch = 50f;

        // ------------------------------------------------------------------ start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryBuild();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryBuild();

        private static void TryBuild()
        {
            if (!UseHandlebarDisplay) return;
            foreach (var scooter in FindObjectsByType<ScooterController>(FindObjectsSortMode.None))
            {
                if (scooter.GetComponentInChildren<ScooterDashboard>(true)) continue;
                var go = new GameObject("Scooter Dashboard");
                go.transform.SetParent(scooter.transform, false);
                go.AddComponent<ScooterDashboard>().Build(scooter);
            }
        }

        // ------------------------------------------------------------------ build

        private void Build(ScooterController owner)
        {
            scooter = owner;
            var hud = FindAnyObjectByType<RaceTimerHud>(FindObjectsInactive.Include);
            TMP_FontAsset font = hud ? hud.Font : null;

            tilt = new GameObject("Tilt").transform;
            tilt.SetParent(transform, false);

            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(tilt, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasGo.transform;
            rect.sizeDelta = new Vector2(340f, 150f);
            rect.localScale = Vector3.one * Px;

            // Plain dark case, a short post down to the bars, and one thin gold line.
            Block("Post", rect, new Vector2(0f, -112f), new Vector2(18f, 70f), new Color(0.3f, 0.31f, 0.34f));
            Block("Case", rect, Vector2.zero, new Vector2(340f, 150f), Ink);
            Block("Line", rect, new Vector2(0f, -4f), new Vector2(290f, 2f), new Color(Gold.r, Gold.g, Gold.b, 0.7f));

            timeText = Label("Time", rect, new Vector2(0f, 30f), new Vector2(330f, 80f), 66f, Color.white, font);
            lapText = Label("Lap", rect, new Vector2(-80f, -42f), new Vector2(150f, 40f), 30f, Gold, font);
            positionText = Label("Position", rect, new Vector2(80f, -42f), new Vector2(150f, 40f), 30f, new Color(0.8f, 0.82f, 0.86f), font);

            tilt.gameObject.SetActive(false);
        }

        private static void Block(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = position;
            r.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static TMP_Text Label(string name, Transform parent, Vector2 position, Vector2 size, float fontSize, Color color, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font) t.font = font;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = position;
            r.sizeDelta = size;
            return t;
        }

        // ------------------------------------------------------------------ every frame

        private void OnDisable() => Showing = false;

        private void LateUpdate()
        {
            if (!scooter) return;

            // Only with the bars in front of a VR rider, and only in first person.
            bool show = scooter.HasHandlebarPose && !ThirdPersonView.Enabled;
            if (tilt.gameObject.activeSelf != show) tilt.gameObject.SetActive(show);
            Showing = show;
            if (!show) return;

            transform.localPosition = scooter.HandlebarCenterLocal + AboveBars;
            transform.localRotation = Quaternion.identity;
            FaceRider();
            UpdateText();
        }

        // Tilt back toward the rider's eyes (pitch only, so the display stays square to the scooter).
        private void FaceRider()
        {
            Camera eyes = Camera.main;
            if (!eyes) return;
            Vector3 toEyes = scooter.transform.InverseTransformPoint(eyes.transform.position) - transform.localPosition;
            float target = Mathf.Clamp(Mathf.Atan2(toEyes.y, -toEyes.z) * Mathf.Rad2Deg, 20f, 80f);
            pitch = Mathf.Lerp(pitch, target, 1f - Mathf.Exp(-3f * Time.deltaTime));
            tilt.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private void UpdateText()
        {
            var session = RaceSession.Current;
            var me = RaceProgress.Local;
            bool racing = session != null && me != null && session.Phase != RacePhase.Waiting;

            float t = racing ? (me.Finished ? me.FinishTime : me.RaceTime) : 0f;
            // Fixed-width digits so the numbers don't jitter as they change.
            timeText.text = "<mspace=0.52em>" + RaceFormat.Time(t) + "</mspace>";

            lapText.text = !racing ? "" : me.Finished ? "FINISHED" : $"LAP {me.CurrentLap}/{session.Laps}";

            standingsTimer -= Time.deltaTime;
            if (standingsTimer > 0f) return;
            standingsTimer = 0.2f;
            positionText.text = racing ? PositionLabel(session) : "";
        }

        private string PositionLabel(IRaceSession session)
        {
            session.GetStandings(standings);
            if (standings.Count <= 1) return "";            // solo race: always first
            foreach (var s in standings)
                if (s.IsLocal) return s.Position > 0 ? RaceFormat.Ordinal(s.Position) : "";
            return "";
        }
    }
}
