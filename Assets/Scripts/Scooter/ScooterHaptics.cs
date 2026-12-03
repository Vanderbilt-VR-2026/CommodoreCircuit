using CommodoreCircuit.Interactables;
using UnityEngine;
using UnityEngine.XR;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// Controller rumble for the player's own scooter. ScooterController adds it
    /// next to RacerEffects, so no scene has to be edited. It only listens to the
    /// scooter and never touches movement.
    ///
    ///   - Wall bump: a sharp buzz, stronger the faster the scooter hit the wall.
    ///   - Hazard hit: a hard buzz, strongest in the hand on the side that was hit.
    ///   - Boost (drift release or speed cookie): a strong kick, then a rumble that
    ///     fades out as the boost runs down, so it feels like being pushed.
    ///   - Drift: a low rumble that grows with the charge, plus a click each time it
    ///     reaches Mini, Super and Ultra (the same moments as the spark colors).
    ///   - Road: a faint rumble that rises with speed, stronger on grass and other
    ///     rough ground.
    ///   - Shield: a light tap when it starts and when it blocks a hit.
    ///
    /// It takes over RacerEffects' own one-off pulses, so nothing buzzes twice.
    /// Rumble is how the rider feels speed and hits: the camera is never shaken.
    /// Buzzing only works on a headset (or Quest Link), not with the keyboard.
    /// </summary>
    public class ScooterHaptics : MonoBehaviour
    {
        [SerializeField] private ScooterController scooter;
        [SerializeField] private RacerEffects effects;
        [Tooltip("Turn all scooter rumble on or off.")]
        [SerializeField] private bool rumble = true;
        [Tooltip("Scales every buzz. Lower it if the rumble is too strong.")]
        [SerializeField, Range(0f, 1f)] private float masterStrength = 1f;

        [Header("Wall bump")]
        [Tooltip("Hits slower than this (m/s into the wall) don't buzz.")]
        [SerializeField] private float minImpactSpeed = 0.5f;
        [Tooltip("Hits at this speed or faster buzz at full strength.")]
        [SerializeField] private float fullImpactSpeed = 8f;
        [SerializeField, Range(0f, 1f)] private float wallMinStrength = 0.3f;
        [SerializeField, Range(0f, 1f)] private float wallMaxStrength = 1f;
        [SerializeField] private float wallDuration = 0.2f;
        [Tooltip("Ignore another hit this soon after the last one, so one crash doesn't stutter.")]
        [SerializeField] private float wallCooldown = 0.2f;

        [Header("Hazard hit")]
        [SerializeField, Range(0f, 1f)] private float hazardStrength = 1f;
        [SerializeField] private float hazardDuration = 0.35f;
        [Tooltip("The hand away from the hit buzzes at this fraction of the near hand.")]
        [SerializeField, Range(0f, 1f)] private float farHandFraction = 0.55f;

        [Header("Boost")]
        [Tooltip("The first kick at Mini, Super and Ultra.")]
        [SerializeField] private Vector3 boostKickPerTier = new Vector3(0.6f, 0.8f, 1f);
        [SerializeField, Range(0f, 1f)] private float cookieKick = 0.9f;
        [SerializeField] private float boostKickDuration = 0.15f;
        [Tooltip("The rumble right after the kick. It fades to nothing as the boost runs out.")]
        [SerializeField, Range(0f, 1f)] private float boostRumble = 0.45f;

        [Header("Drift")]
        [SerializeField, Range(0f, 1f)] private float driftRumbleMin = 0.08f;
        [Tooltip("Drift rumble once the charge reaches Ultra.")]
        [SerializeField, Range(0f, 1f)] private float driftRumbleMax = 0.3f;
        [SerializeField, Range(0f, 1f)] private float tierClickStrength = 0.5f;
        [SerializeField] private float tierClickDuration = 0.05f;

        [Header("Road")]
        [Tooltip("Rumble at top speed on the track. 0 turns the road rumble off.")]
        [SerializeField, Range(0f, 1f)] private float roadRumble = 0.05f;
        [Tooltip("Extra rumble on grass and other slow ground, at full speed.")]
        [SerializeField, Range(0f, 1f)] private float roughRumble = 0.15f;

        [Header("Shield")]
        [SerializeField, Range(0f, 1f)] private float shieldStrength = 0.35f;
        [SerializeField] private float shieldDuration = 0.08f;

        // Re-sent this often while a hand is rumbling. Each impulse is a little
        // longer than the gap, so the rumble never drops out between sends.
        private const float SendInterval = 0.05f;
        private const float ImpulseLength = 0.1f;

        // One short hit per hand that fades out on its own, layered on top of the
        // steady rumble. A new hit only replaces it if it's stronger.
        private struct KickState { public float strength, start, duration; }

        private readonly KickState[] kicks = new KickState[2];
        private readonly bool[] buzzing = new bool[2];
        private float nextSendTime;
        private float lastWallTime = -1f;
        private float cookieStart, cookieEnd;
        private bool subscribed;
        private ScooterController.BoostTier feltTier = ScooterController.BoostTier.None;

        private const int Left = 0, Right = 1;

        private void Awake()
        {
            if (scooter == null) scooter = GetComponentInParent<ScooterController>();
            if (effects == null) effects = GetComponentInParent<RacerEffects>();
        }

        private void OnEnable() => Subscribe();

        // RacerEffects may be added after this in the same frame, so look again.
        private void Start()
        {
            if (effects == null) effects = GetComponentInParent<RacerEffects>();
            Subscribe();
        }

        private void OnDisable()
        {
            if (subscribed)
            {
                if (scooter != null)
                {
                    scooter.WallHit -= HandleWallHit;
                    scooter.BoostStarted -= HandleBoostStarted;
                }
                if (effects != null)
                {
                    effects.onHit.RemoveListener(HandleHazardHit);
                    effects.onBoost.RemoveListener(HandleCookie);
                    effects.onShieldStart.RemoveListener(HandleShield);
                    effects.onShieldBlocked.RemoveListener(HandleShield);
                    effects.haptics = true;
                }
                subscribed = false;
            }
            StopAll();
        }

        private void Subscribe()
        {
            if (subscribed || scooter == null || effects == null) return;
            scooter.WallHit += HandleWallHit;
            scooter.BoostStarted += HandleBoostStarted;
            effects.onHit.AddListener(HandleHazardHit);
            effects.onBoost.AddListener(HandleCookie);
            effects.onShieldStart.AddListener(HandleShield);
            effects.onShieldBlocked.AddListener(HandleShield);
            effects.haptics = false; // this script does all the buzzing now
            subscribed = true;
        }

        private void Update()
        {
            // Paused (the menu disables the scooter) or rumble switched off: go quiet.
            if (!rumble || scooter == null || !scooter.isActiveAndEnabled)
            {
                StopAll();
                return;
            }

            // Charge clicks, felt at the same moments the drift ting plays.
            var tier = scooter.ChargeTier;
            if (tier > feltTier) KickBoth(tierClickStrength, tierClickDuration);
            feltTier = tier;

            if (Time.time < nextSendTime) return;
            nextSendTime = Time.time + SendInterval;

            float steady = SteadyRumble();
            Send(XRNode.LeftHand, Left, Mathf.Max(steady, KickNow(Left)));
            Send(XRNode.RightHand, Right, Mathf.Max(steady, KickNow(Right)));
        }

        // Boost, drift and road rumble, the same in both hands.
        private float SteadyRumble()
        {
            float level = 0f;

            float boostLeft = scooter.BoostRemaining01;
            if (Time.time < cookieEnd && cookieEnd > cookieStart)
                boostLeft = Mathf.Max(boostLeft, (cookieEnd - Time.time) / (cookieEnd - cookieStart));
            level += boostRumble * boostLeft;

            if (scooter.IsDrifting)
                level += Mathf.Lerp(driftRumbleMin, driftRumbleMax, scooter.DriftCharge01);

            float speed01 = scooter.MaxSpeed > 0f ? Mathf.Clamp01(Mathf.Abs(scooter.Speed) / scooter.MaxSpeed) : 0f;
            level += speed01 * (roadRumble + (scooter.IsOnRoughSurface ? roughRumble : 0f));

            return Mathf.Clamp01(level);
        }

        // A kick fades out over its duration, quickly at first, so it starts with a bang.
        private float KickNow(int hand)
        {
            var k = kicks[hand];
            if (k.duration <= 0f) return 0f;
            float t = (Time.time - k.start) / k.duration;
            if (t >= 1f) return 0f;
            return k.strength * Mathf.Sqrt(1f - t);
        }

        private void Kick(int hand, float strength, float duration)
        {
            if (strength <= KickNow(hand)) return;
            kicks[hand] = new KickState { strength = Mathf.Clamp01(strength), start = Time.time, duration = Mathf.Max(0.01f, duration) };
            nextSendTime = 0f; // send it this frame, not up to SendInterval later
        }

        private void KickBoth(float strength, float duration)
        {
            Kick(Left, strength, duration);
            Kick(Right, strength, duration);
        }

        private void HandleWallHit(float impactSpeed)
        {
            if (impactSpeed < minImpactSpeed || Time.time - lastWallTime < wallCooldown) return;
            lastWallTime = Time.time;
            float t = Mathf.InverseLerp(minImpactSpeed, fullImpactSpeed, impactSpeed);
            KickBoth(Mathf.Lerp(wallMinStrength, wallMaxStrength, t), wallDuration);
        }

        private void HandleHazardHit(HazardHit hit)
        {
            // Which side the hazard was on: from the hazard itself if known,
            // otherwise from the push, which points away from it.
            float side = 0f;
            if (hit.source != null)
                side = Vector3.Dot(hit.source.transform.position - scooter.transform.position, scooter.transform.right);
            else if (hit.knockback.sqrMagnitude > 0.0001f)
                side = -Vector3.Dot(hit.knockback, scooter.transform.right);

            float near = hazardStrength, far = hazardStrength * farHandFraction;
            if (Mathf.Abs(side) < 0.01f) far = near; // dead ahead: both hands
            Kick(Left, side < 0f ? near : far, hazardDuration);
            Kick(Right, side < 0f ? far : near, hazardDuration);
        }

        private void HandleBoostStarted(ScooterController.BoostTier tier)
        {
            float kick = tier == ScooterController.BoostTier.Ultra ? boostKickPerTier.z
                       : tier == ScooterController.BoostTier.Super ? boostKickPerTier.y
                       : boostKickPerTier.x;
            KickBoth(kick, boostKickDuration);
        }

        private void HandleCookie(float duration)
        {
            cookieStart = Time.time;
            cookieEnd = Time.time + duration;
            KickBoth(cookieKick, boostKickDuration);
        }

        private void HandleShield() => KickBoth(shieldStrength, shieldDuration);

        private void Send(XRNode node, int hand, float strength)
        {
            strength *= masterStrength;
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return;

            if (strength > 0.01f)
            {
                device.SendHapticImpulse(0u, strength, ImpulseLength);
                buzzing[hand] = true;
            }
            else if (buzzing[hand])
            {
                device.StopHaptics();
                buzzing[hand] = false;
            }
        }

        private void StopAll()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                if (!buzzing[hand]) continue;
                var device = InputDevices.GetDeviceAtXRNode(hand == Left ? XRNode.LeftHand : XRNode.RightHand);
                if (device.isValid) device.StopHaptics();
                buzzing[hand] = false;
            }
            kicks[Left] = kicks[Right] = default;
            cookieEnd = 0f;
        }
    }
}
