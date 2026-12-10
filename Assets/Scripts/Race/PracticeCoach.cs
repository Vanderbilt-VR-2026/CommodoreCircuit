using CommodoreCircuit.Race.UI;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// The floating instructions in <see cref="PracticeMode"/>. Shows one lesson at a time ahead
    /// of the rider and moves on once they've done it: hold the bars, go, steer, brake, drift.
    /// The wording follows how they're playing (headset first person, third person, or keyboard).
    /// </summary>
    public class PracticeCoach : MonoBehaviour
    {
        private enum Lesson { Grab, Go, Steer, Brake, Drift, Done }

        private const float PraiseSeconds = 1.5f;
        private const float GrabHoldSeconds = 1f;
        private const float GoSpeed = 6f, GoHoldSeconds = 1f;
        private const float SteerDegrees = 30f;
        private const float BrakeFromSpeed = 5f, StoppedSpeed = 1f;
        private const float Distance = 3f, HeightAboveEyes = 0.45f;

        private ScooterController scooter;
        private TextMeshPro text;
        private Lesson lesson = Lesson.Grab;
        private float held;
        private float turnedLeft, turnedRight, lastYaw;
        private bool wasFast, boosted;
        private float praiseUntil = -1f;

        private void Start()
        {
            var go = new GameObject("Practice Prompt");
            go.transform.SetParent(transform, false);
            text = go.AddComponent<TextMeshPro>();
            ProjectFonts.Apply(text, ProjectFonts.Body);
            text.fontSize = 1.8f;
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(3.6f, 1f);
            if (text.fontSharedMaterial)
            {
                text.outlineWidth = 0.25f;
                text.outlineColor = new Color32(0, 0, 0, 255);
            }
        }

        private void OnDestroy()
        {
            if (scooter) scooter.BoostStarted -= OnBoost;
        }

        private void OnBoost(ScooterController.BoostTier tier)
        {
            if (lesson == Lesson.Drift) boosted = true;
        }

        private void LateUpdate()
        {
            if (!text) return;
            text.enabled = !RacePauseMenu.IsOpen;
            if (!scooter)
            {
                var me = RaceProgress.Local;
                scooter = me ? me.Scooter : null;
                if (!scooter) { text.text = ""; return; }
                scooter.BoostStarted += OnBoost;
                lastYaw = scooter.transform.eulerAngles.y;
            }

            Place();

            var session = RaceSession.Current;
            if (session == null || session.Phase != RacePhase.Racing) { text.text = ""; return; }

            if (praiseUntil >= 0f)
            {
                if (Time.time < praiseUntil) return;
                praiseUntil = -1f;
                Next();
            }

            bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
            // No handlebar to hold on a keyboard or in third person.
            if (lesson == Lesson.Grab && (!headset || ThirdPersonView.Enabled)) lesson = Lesson.Go;

            if (Passed())
            {
                RaceHaptics.Pulse(0.5f, 0.15f);
                text.text = "<color=#FFC72C><size=140%>NICE!</size></color>";
                praiseUntil = Time.time + PraiseSeconds;
                return;
            }
            Show(headset);
        }

        // Level, ahead of the scooter, a little above the rider's eyes so the road stays clear.
        private void Place()
        {
            Vector3 forward = Vector3.ProjectOnPlane(scooter.transform.forward, Vector3.up).normalized;
            Vector3 position = scooter.transform.position + forward * Distance
                               + Vector3.up * (scooter.RiderEyeHeight + HeightAboveEyes);
            text.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
        }

        private bool Passed()
        {
            float yaw = scooter.transform.eulerAngles.y;
            float turned = Mathf.DeltaAngle(lastYaw, yaw);
            lastYaw = yaw;

            switch (lesson)
            {
                case Lesson.Grab:
                    held = scooter.IsGrabbingHandlebar ? held + Time.deltaTime : 0f;
                    return held >= GrabHoldSeconds;
                case Lesson.Go:
                    held = scooter.Speed >= GoSpeed ? held + Time.deltaTime : 0f;
                    return held >= GoHoldSeconds;
                case Lesson.Steer:
                    // Ignore jumps from a respawn.
                    if (Mathf.Abs(scooter.Speed) > 2f && Mathf.Abs(turned) < 20f)
                    {
                        if (turned > 0f) turnedRight += turned;
                        else turnedLeft -= turned;
                    }
                    return turnedLeft >= SteerDegrees && turnedRight >= SteerDegrees;
                case Lesson.Brake:
                    if (scooter.Speed >= BrakeFromSpeed) wasFast = true;
                    return wasFast && scooter.Speed <= StoppedSpeed;
                case Lesson.Drift:
                    return boosted;
                default:
                    return false;
            }
        }

        private void Next()
        {
            if (lesson < Lesson.Done) lesson++;
            held = 0f;
        }

        private void Show(bool headset)
        {
            bool third = ThirdPersonView.Enabled;
            bool sticks = headset && third;
            string title, how;
            switch (lesson)
            {
                case Lesson.Grab:
                    title = "GRAB THE HANDLEBAR";
                    how = "Reach out and hold both grip buttons.";
                    break;
                case Lesson.Go:
                    title = "SPEED UP";
                    how = headset ? "Hold the LEFT trigger." : "Hold W.";
                    break;
                case Lesson.Steer:
                    title = "TURN LEFT AND RIGHT";
                    how = !headset ? "While moving, press A and D."
                        : sticks ? "While moving, push a thumbstick left and right."
                        : "While moving, hold the bars and turn them like a wheel.";
                    break;
                case Lesson.Brake:
                    title = "BRAKE TO A STOP";
                    how = headset ? "Speed up, then hold the RIGHT trigger." : "Speed up, then hold S.";
                    break;
                case Lesson.Drift:
                    title = "DRIFT FOR A BOOST";
                    string drift = !headset ? "Space" : sticks ? "a grip button" : "A";
                    how = $"At speed, hold {drift} while turning. Wait for sparks, then let go.";
                    break;
                default:
                    title = "YOU'RE READY!";
                    how = "Keep riding as long as you like.";
                    break;
            }
            string leave = headset ? "Press MENU, then Back to Lobby, to leave." : "Press Esc, then Back to Lobby, to leave.";
            string view = third ? "THIRD PERSON" : "FIRST PERSON";
            string swap = headset ? "MENU, then View" : "T";
            text.text = $"<size=65%>{view}  ({swap} switches)</size>\n" +
                        $"<color=#FFC72C><size=130%>{title}</size></color>\n{how}\n<size=65%>{leave}</size>";
        }
    }
}
