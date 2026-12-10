using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CommodoreCircuit.Interactables;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// Arcade scooter for VR. Movement is applied directly to the rigidbody
    /// so the wheel colliders cannot bounce the rider. Turning leans the
    /// scooter into the corner. Holding drift slides the nose into the turn
    /// while the scooter itself takes a wider line.
    ///
    /// Keyboard: W accelerate, S brake/reverse, A/D steer, Space drift, R recenter.
    /// VR: left trigger go, right trigger brake then reverse, A or X drift,
    /// squeeze both grips on the handlebar to steer by twisting your hands,
    /// click a thumbstick to recenter the bars.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ScooterController : MonoBehaviour
    {
        [Header("Wheels (visual only)")]
        [SerializeField] private WheelCollider frontWheel;
        [SerializeField] private WheelCollider rearWheel;
        [SerializeField] private Transform frontWheelVisual;
        [SerializeField] private Transform rearWheelVisual;
        [SerializeField] private Vector3 frontWheelVisualEulerOffset = new Vector3(0f, 0f, 90f);
        [SerializeField] private Vector3 rearWheelVisualEulerOffset = new Vector3(0f, 0f, 90f);
        [SerializeField] private float wheelRadius = 0.15f;

        [Header("Lemon Model (optional)")]
        [Tooltip("Fork, stem and handlebar. Moved onto the front wheel's steering pivot so they turn with it.")]
        [SerializeField] private Transform frontSteerAssembly;
        [Tooltip("Center of the handlebar. When set, VR players grab the model's real handlebar.")]
        [SerializeField] private Transform steeringBarsAnchor;

        [Header("VR Hand Anchors (optional)")]
        [SerializeField] private Transform leftHandAnchor;
        [SerializeField] private Transform rightHandAnchor;

        [Header("VR Handlebar")]
        [Tooltip("Handlebar twist, in degrees, that counts as full steering lock.")]
        [SerializeField] private float handlebarFullLockAngle = 30f;
        [Tooltip("Twist, in degrees, ignored around center so small hand wobble does not steer.")]
        [SerializeField] private float handlebarDeadzone = 2f;
        [Tooltip("Seconds after the headset starts before the bars appear in front of the rider. Click a thumbstick (or press R) any time to move the bars to your hands.")]
        [SerializeField] private float autoRecenterDelay = 1.5f;
        [Tooltip("If you squeeze both grips away from the bars, move the bars to your hands and grab them. Turn off to make players reach the bars.")]
        [SerializeField] private bool grabAnywhere = true;
        [Tooltip("Where the bars first appear, relative to the rider's head, in meters (down and forward).")]
        [SerializeField] private float barsBelowHead = 0.6f;
        [SerializeField] private float barsAheadOfHead = 0.5f;
        [Tooltip("How close each hand must be to its grip on the bars, in meters, to grab them.")]
        [SerializeField] private float grabRadius = 0.3f;
        [Tooltip("Grip squeeze (0-1) that grabs the bars.")]
        [SerializeField, Range(0f, 1f)] private float gripPressThreshold = 0.6f;
        [Tooltip("Grip squeeze (0-1) below which the bars are let go.")]
        [SerializeField, Range(0f, 1f)] private float gripReleaseThreshold = 0.3f;

        [Header("VR Rider")]
        [Tooltip("Puts the player on the scooter: the headset origin is set to eye level and recentered at start, and the rig is raised to Rider Eye Height.")]
        [SerializeField] private bool setUpRiderOnStart = true;
        [Tooltip("Height of the player's eyes above the scooter's origin, in meters.")]
        [SerializeField] private float riderEyeHeight = 1.7f;
        // Off: every rider sits at the same eye height (see LockRiderHeight).
        private static readonly bool allowRiderHeightAdjust = false;
        [Tooltip("How fast the rider moves while the thumbstick is held, in meters per second.")]
        [SerializeField] private float riderHeightAdjustSpeed = 0.3f;
        [SerializeField] private float riderHeightMin = 0.8f;
        [SerializeField] private float riderHeightMax = 2.2f;

        [Header("Speed")]
        [SerializeField] private float maxSpeed = 14f;
        [SerializeField] private float acceleration = 18f;
        [SerializeField] private float brakeDeceleration = 28f;
        [SerializeField] private float coastDeceleration = 4f;
        [SerializeField] private float reverseMaxSpeed = 3f;
        [SerializeField] private float reverseAcceleration = 8f;
        [SerializeField] private float brakeToReverseSpeedThreshold = 0.5f;

        [Header("Turning")]
        [Tooltip("Degrees per second at full steer, once up to speed.")]
        [SerializeField] private float turnRate = 100f;
        [Tooltip("Unused since handlebar-twist steering. Kept so saved scenes keep their value.")]
        [SerializeField] private float steerSmoothSpeed = 6f;
        [Tooltip("How far the front wheel mesh visually turns.")]
        [SerializeField] private float maxSteerAngle = 28f;
        [Tooltip("Comfort: scales how fast the scooter turns for a given steer input. 1 = the original sharpness, lower = slower, gentler turns (turning fast is a big cause of VR nausea). Drifts are scaled by its square root so they still bite.")]
        [SerializeField, Range(0.2f, 1f)] private float steeringSensitivity = 0.6f;
        [Tooltip("Comfort: scales how quickly the steering ramps up and back to centre. Lower = softer onset, so a twitch of the bars or stick doesn't snap the view around.")]
        [SerializeField, Range(0.2f, 1f)] private float steeringResponse = 0.6f;

        [Header("Lean")]
        [Tooltip("Roll into a normal turn, in degrees. Kept small for VR.")]
        [SerializeField] private float turnLeanAngle = 10f;
        [Tooltip("Extra roll while drifting.")]
        [SerializeField] private float driftLeanAngle = 18f;
        [SerializeField] private float leanSmoothTime = 0.2f;
        [Tooltip("Scales the roll into turns and drifts. 0 keeps the scooter (and your view) level, which is the most comfortable in VR. 1 = the full angles above.")]
        [SerializeField, Range(0f, 1f)] private float leanScale = 0f;

        [Header("Drift")]
        [SerializeField, Range(0f, 1f)] private float driftTriggerThreshold = 0.15f;
        [SerializeField] private float minDriftSpeed = 4f;
        [Tooltip("How hard the slide turns. Lower than Turning / Turn Rate, so a drift takes a wider line.")]
        [SerializeField] private float driftTurnRate = 48f;
        [Tooltip("How far the nose points into the corner, away from the direction of travel.")]
        [SerializeField] private float driftSlideAngle = 35f;
        [Tooltip("How quickly the slide angle settles in and back out.")]
        [SerializeField] private float driftSlideCatchup = 90f;
        [Tooltip("A drift is locked to the side it started on, like Mario Kart. Steering a little the other way widens the line: this is how hard it would still turn into the drift with the bars full the other way (0-1). Steering into the drift turns at full.")]
        [SerializeField, Range(0f, 1f)] private float driftCounterSteerTurn = 0.3f;
        [Tooltip("Steering this far the other way (0-1 of full lock) breaks the drift and throws away its charge. Let go of drift and press it again to start a new one.")]
        [SerializeField, Range(0.05f, 1f)] private float driftBreakSteer = 0.3f;

        [Header("Drift Boost")]
        [Tooltip("Steer amount (0-1) that counts as steering hard into the drift. Hard steering fills the boost meter faster.")]
        [SerializeField, Range(0f, 1f)] private float chargeOptimalSteer = 0.7f;
        [Tooltip("Meter fill speed while steering hard (seconds of charge per second).")]
        [SerializeField] private float chargeRateOptimal = 1f;
        [Tooltip("Meter fill speed while steering gently.")]
        [SerializeField] private float chargeRateShallow = 0.4f;
        [Tooltip("Seconds of charge needed for each boost level.")]
        [SerializeField] private float miniChargeTime = 0.7f;
        [SerializeField] private float superChargeTime = 1.7f;
        [SerializeField] private float ultraChargeTime = 2.6f;
        [Tooltip("How much faster than Max Speed each boost level pushes you (m/s).")]
        [SerializeField] private float miniBoostSpeedBonus = 2.5f;
        [SerializeField] private float superBoostSpeedBonus = 3.5f;
        [SerializeField] private float ultraBoostSpeedBonus = 4.5f;
        [Tooltip("How long each boost level lasts (seconds).")]
        [SerializeField] private float miniBoostDuration = 0.4f;
        [SerializeField] private float superBoostDuration = 0.8f;
        [SerializeField] private float ultraBoostDuration = 1.3f;
        [Tooltip("How fast speed surges up to the boost speed (m/s per second).")]
        [SerializeField] private float boostAcceleration = 30f;
        [Tooltip("How gently speed eases back down to Max Speed after a boost ends (m/s per second). Lower is a softer fade.")]
        [SerializeField] private float boostFadeDeceleration = 6f;

        [Header("Walls")]
        [Tooltip("Fraction of speed kept after a wall hit.")]
        [SerializeField, Range(0.05f, 1f)] private float wallSpeedRetention = 0.35f;
        [Tooltip("Small push straight back off the wall, in meters.")]
        [SerializeField] private float wallBumpDistance = 0.12f;
        [Tooltip("Acceleration is multiplied by this after a wall hit. Lower means a bigger drop.")]
        [SerializeField, Range(0.05f, 1f)] private float wallAccelerationMultiplier = 0.2f;
        [SerializeField] private float wallAccelerationPenaltyDuration = 1.2f;
        [Tooltip("Block the scooter on ANY steep collider (buildings, props, barriers, other scooters), not only objects with a TrackWall component.")]
        [SerializeField] private bool solidSteepSurfaces = true;
        [Tooltip("Gap kept between the scooter body and a wall, in meters.")]
        [SerializeField] private float wallSkin = 0.04f;
        [Tooltip("Hits shallower than this (0 = scraping along, 1 = straight on) keep their speed, so brushing a barrier is forgiving.")]
        [SerializeField, Range(0f, 1f)] private float wallPenaltyMinHeadOn = 0.3f;

        [Header("Safety Net")]
        [Tooltip("If the scooter ever drops below this height it is put back where it last had ground under it.")]
        [SerializeField] private float fallResetHeight = -15f;
        [Tooltip("Seconds with no ground under the scooter (driven off the map) before it is put back. 0 turns this off.")]
        [SerializeField] private float noGroundResetTime = 1.5f;

        [Header("Ground")]
        [SerializeField] private float rideHeight = 0f;

        [Header("Track Interactables")]
        [Tooltip("How fast a hazard slowdown pulls the scooter down to its reduced top speed (m/s per second).")]
        [SerializeField] private float hazardSlowDeceleration = 25f;
        [Tooltip("How fast a hazard's knockback push dies away (m/s per second). Keep it quick and small for comfort.")]
        [SerializeField] private float knockbackDecay = 12f;
        [Tooltip("Largest sideways push a hazard can give (m/s). The scooter slides about speed squared / (2 x Knockback Decay) metres: 4.5 m/s is ~0.85 m.")]
        [SerializeField] private float maxHazardPushSpeed = 5f;

        private RacerEffects racerEffects;
        private Vector3 knockbackVelocity;

        private Rigidbody rb;
        private BoxCollider bodyCollider;
        private InputAction accelerateAction;
        private InputAction brakeAction;
        private InputAction driftAction;
        private InputAction keyboardSteerAction;

        private InputAction recenterAction;
        private InputAction leftGripAction;
        private InputAction rightGripAction;
        private InputAction riderHeightAction;
        private InputAction leftStickSteerAction, rightStickSteerAction;
        private Transform riderRig;
        private bool riderHeightDirty;
        private const string RiderHeightPrefKey = "CommodoreCircuit.RiderEyeHeight";
        private bool leftGripHeld;
        private bool rightGripHeld;
        private bool isGrabbingHandlebar;

        private Vector3 barsRestLocal;
        private bool hasBarsRest;
        private float neutralHandlebarAngle;
        private Vector3 handlebarCenterLocal;
        private float handlebarWidth = 0.5f;
        private float handlebarAngle;
        private bool isCalibrated;

        private float smoothedSteer;
        private float currentSlip;
        private float currentLean;
        private float leanVelocity;
        private float wheelSpinAngle;
        private float currentSpeed;
        private TrackSurface currentSurface;
        private float headingYaw;
        private Transform frontSteerPivot;
        private bool wasAgainstWall;
        // Side the current drift is locked to: 1 right, -1 left, 0 not drifting.
        private int driftDirection;
        // Set when the drift was broken by steering the other way; cleared when the button is let go.
        private bool driftBroken;
        private Vector3 lastSafePosition;
        private float lastSafeYaw;
        private bool hasSafePosition;
        private float noGroundTimer;
        private static readonly RaycastHit[] castBuffer = new RaycastHit[32];
        private static readonly Collider[] overlapBuffer = new Collider[32];
        private float wallPenaltyTimer;

        public enum BoostTier { None, Mini, Super, Ultra }

        public bool IsDrifting { get; private set; }
        /// <summary>Forward speed in m/s (negative when reversing). Includes boost.</summary>
        public float Speed => currentSpeed;
        /// <summary>Normal top speed in m/s, before boost.</summary>
        public float MaxSpeed => maxSpeed;
        /// <summary>
        /// Third-person controls: the thumbsticks steer (left or right stick, left/right) and the
        /// handlebar grab is ignored. Triggers work the same, and either grip button drifts (A/X still do too). Set by <see cref="ThirdPersonView"/>.
        /// </summary>
        public bool ThirdPersonControls { get; set; }
        /// <summary>The VR rig (head and hands) under the scooter, once the rider has been set up. Null before that and without a headset.</summary>
        public Transform RiderRig => riderRig;
        public Transform LeftHandAnchor => leftHandAnchor;
        public Transform RightHandAnchor => rightHandAnchor;
        /// <summary>Where the real handlebar is on the scooter, wherever the player's hands are.</summary>
        public Vector3 BarsMountLocal => hasBarsRest ? barsRestLocal : handlebarCenterLocal;
        /// <summary>Height of the rider's eyes above the scooter's origin, in metres.</summary>
        public float RiderEyeHeight => riderEyeHeight;
        /// <summary>Raised once the VR rider is set up (rig placed, controller models added, bars placed).</summary>
        public event System.Action RiderSetUp;
        /// <summary>True while the ground under the scooter is rough (grass).</summary>
        public bool IsOnRoughSurface => currentSurface != null && currentSurface.SpeedMultiplier < 0.999f;

        /// <summary>True while both hands are squeezing their grips on the handlebar.</summary>
        public bool IsGrabbingHandlebar => isGrabbingHandlebar;
        /// <summary>True once the bars have been set to the player's hands.</summary>
        public bool HasHandlebarPose => isCalibrated;
        /// <summary>Where the player's hands rested when recentered, in this scooter's local space.</summary>
        public Vector3 HandlebarCenterLocal => handlebarCenterLocal;
        /// <summary>Distance between the hands when recentered, in meters.</summary>
        public float HandlebarWidth => handlebarWidth;
        /// <summary>Current twist of the hands in degrees. Positive turns right.</summary>
        public float HandlebarAngle => handlebarAngle;
        /// <summary>True while a drift boost is pushing the scooter past top speed.</summary>
        public bool IsBoosting => boostTimer > 0f;
        /// <summary>True while a Speed Cookie (or other item boost) is running.</summary>
        public bool IsItemBoosting => racerEffects != null && racerEffects.IsBoosting;
        /// <summary>Boost level the current drift has charged so far (None until the first threshold).</summary>
        public BoostTier ChargeTier { get; private set; } = BoostTier.None;
        /// <summary>Level of the boost that is running now, or the last one that ran.</summary>
        public BoostTier ActiveBoostTier { get; private set; } = BoostTier.None;
        /// <summary>Drift charge from 0 (none) to 1 (Ultra reached). Drops back to 0 when the drift ends.</summary>
        public float DriftCharge01 => ultraChargeTime > 0f ? Mathf.Clamp01(driftCharge / ultraChargeTime) : 0f;
        /// <summary>Where Mini and Super sit on the 0-1 charge scale (Ultra is 1).</summary>
        public float MiniCharge01 => ultraChargeTime > 0f ? miniChargeTime / ultraChargeTime : 0f;
        public float SuperCharge01 => ultraChargeTime > 0f ? superChargeTime / ultraChargeTime : 0f;
        /// <summary>How much of the running boost is left, 1 just after release down to 0. 0 when not boosting.</summary>
        public float BoostRemaining01 => boostTimer > 0f && activeBoostDuration > 0f ? Mathf.Clamp01(boostTimer / activeBoostDuration) : 0f;
        /// <summary>Raised the moment a drift is released with enough charge for a boost.</summary>
        public event System.Action<BoostTier> BoostStarted;
        /// <summary>
        /// Raised the moment the scooter bumps into a wall, with how fast it was
        /// going into the wall in m/s. Scraping along a wall doesn't count.
        /// </summary>
        public event System.Action<float> WallHit;
        /// <summary>Raised when a drift is broken by steering the other way, losing its charge.</summary>
        public event System.Action DriftBroken;
        /// <summary>
        /// While true, throttle, brake and drift are ignored and the scooter coasts.
        /// Steering and recentering still work. The race sets this during the
        /// countdown and after the finish (RaceProgress).
        /// </summary>
        public bool InputLocked { get; set; }

        private float driftCharge;
        private float boostTimer;
        private float boostTargetSpeed;
        private float activeBoostDuration;

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            ResolveHandAnchors();
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            headingYaw = transform.eulerAngles.y;

            if (frontWheel != null) frontWheel.enabled = false;
            if (rearWheel != null) rearWheel.enabled = false;
            SetupWheelVisuals();

            // Hazards and power-ups find the racer through RacerEffects on the
            // scooter root. Add it here so no scene has to be edited by hand.
            racerEffects = GetComponent<RacerEffects>();
            if (racerEffects == null) racerEffects = gameObject.AddComponent<RacerEffects>();
            // Controller rumble for hits, boosts and drifts. It takes over RacerEffects' own buzzes.
            if (GetComponent<ScooterHaptics>() == null) gameObject.AddComponent<ScooterHaptics>();
            if (GetComponent<RacerFeedback>() == null) gameObject.AddComponent<RacerFeedback>();
            if (GetComponent<CommodoreCircuit.Race.RacerBumper>() == null) gameObject.AddComponent<CommodoreCircuit.Race.RacerBumper>();
            if (GetComponent<RacerInventory>() == null) gameObject.AddComponent<RacerInventory>();

            // Lift the body box off the asphalt so track seams cannot kick the scooter.
            bodyCollider = GetComponent<BoxCollider>();
            if (bodyCollider != null)
            {
                bodyCollider.center = new Vector3(0f, 0.7f, 0f);
                bodyCollider.size = new Vector3(0.35f, 0.6f, 1.4f);
            }

            accelerateAction = new InputAction("Accelerate", InputActionType.Value, "<XRController>{LeftHand}/trigger");
            accelerateAction.AddBinding("<Keyboard>/w");
            accelerateAction.AddBinding("<Keyboard>/upArrow");

            brakeAction = new InputAction("Brake", InputActionType.Value, "<XRController>{RightHand}/trigger");
            brakeAction.AddBinding("<Keyboard>/s");
            brakeAction.AddBinding("<Keyboard>/downArrow");

            driftAction = new InputAction("Drift", InputActionType.Value);
            driftAction.AddBinding("<Keyboard>/space");
            driftAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");   // X
            driftAction.AddBinding("<XRController>{RightHand}/{PrimaryButton}");  // A

            leftGripAction = new InputAction("LeftGrip", InputActionType.Value, "<XRController>{LeftHand}/grip");
            rightGripAction = new InputAction("RightGrip", InputActionType.Value, "<XRController>{RightHand}/grip");

            riderHeightAction = new InputAction("RiderHeight", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}");
            // Third-person controls: either thumbstick steers.
            leftStickSteerAction = new InputAction("LeftStickSteer", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
            rightStickSteerAction = new InputAction("RightStickSteer", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}");

            recenterAction = new InputAction("RecenterSteering", InputActionType.Button);
            recenterAction.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");
            recenterAction.AddBinding("<XRController>{RightHand}/{Primary2DAxisClick}");
            recenterAction.AddBinding("<Keyboard>/r");

            keyboardSteerAction = new InputAction("KeyboardSteer", InputActionType.Value);
            keyboardSteerAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/a")
                .With("Negative", "<Keyboard>/leftArrow")
                .With("Positive", "<Keyboard>/d")
                .With("Positive", "<Keyboard>/rightArrow");
        }

        private void OnEnable()
        {
            accelerateAction.Enable();
            brakeAction.Enable();
            driftAction.Enable();
            keyboardSteerAction.Enable();
            leftGripAction.Enable();
            rightGripAction.Enable();
            riderHeightAction.Enable();
            leftStickSteerAction.Enable();
            rightStickSteerAction.Enable();
            recenterAction.performed += OnRecenterPerformed;
            recenterAction.Enable();
            if (racerEffects != null) racerEffects.onHit.AddListener(OnHazardHit);
        }

        private void OnDisable()
        {
            accelerateAction.Disable();
            brakeAction.Disable();
            driftAction.Disable();
            keyboardSteerAction.Disable();
            leftGripAction.Disable();
            rightGripAction.Disable();
            riderHeightAction.Disable();
            leftStickSteerAction.Disable();
            rightStickSteerAction.Disable();
            SaveRiderHeight();
            recenterAction.performed -= OnRecenterPerformed;
            recenterAction.Disable();
            if (racerEffects != null) racerEffects.onHit.RemoveListener(OnHazardHit);
        }

        // A hazard landed: drop any drift boost and take its push. The slowdown
        // itself comes from RacerEffects.SpeedMultiplier in FixedUpdate.
        //
        // The push is turned sideways, so the scooter glances off and slides past
        // the hazard on the side it hit, instead of bouncing straight back on a
        // head-on hit or carrying on through it.
        private void OnHazardHit(HazardHit hit)
        {
            boostTimer = 0f;
            Vector3 push = hit.knockback;
            push.y = 0f;
            float strength = Mathf.Min(push.magnitude, maxHazardPushSpeed);
            if (strength < 0.01f) return;

            Vector3 right = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.right;
            float side = Vector3.Dot(push, right);
            // Nearly dead centre: go by which side of the hazard the scooter is on.
            if (Mathf.Abs(side) < 0.1f * strength && hit.source != null)
                side = Vector3.Dot(rb.position - hit.source.transform.position, right);
            knockbackVelocity = right * (side < 0f ? -1f : 1f) * strength;
        }

        public void Bump(Vector3 push, float speedLoss)
        {
            push.y = 0f;
            knockbackVelocity = Vector3.ClampMagnitude(knockbackVelocity + push, maxHazardPushSpeed);
            if (speedLoss > 0f) currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, speedLoss);
        }

        private void Start()
        {
            // Remember where the real handlebar sits while the wheel is still straight.
            if (steeringBarsAnchor != null)
            {
                barsRestLocal = transform.InverseTransformPoint(steeringBarsAnchor.position);
                hasBarsRest = true;
            }

            if (leftHandAnchor != null && rightHandAnchor != null)
                StartCoroutine(SetUpRider());
        }

        // The hand anchors are normally wired in the Inspector. Scenes built
        // before that was saved have them empty, which silently turned off all
        // hand steering, so look them up by name under the scooter.
        private void ResolveHandAnchors()
        {
            if (leftHandAnchor != null && rightHandAnchor != null) return;

            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (leftHandAnchor == null && child.name == "LeftHandAnchor") leftHandAnchor = child;
                else if (rightHandAnchor == null && child.name == "RightHandAnchor") rightHandAnchor = child;
            }
        }

        // Waits for the headset, puts the player on the scooter, then puts the
        // bars in front of them. Does nothing when there is no headset, so
        // keyboard play in the editor is unchanged.
        private IEnumerator SetUpRider()
        {
            float waited = 0f;
            while (!UnityEngine.XR.XRSettings.isDeviceActive && waited < 8f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!UnityEngine.XR.XRSettings.isDeviceActive) yield break;

            // The head and both hands must share one parent so they stay in the same
            // tracking space. In this scene the camera sat directly under the scooter
            // while the hands sat under the VR rig, which left the hands floating.
            Transform trackingRig = leftHandAnchor.parent;
            Camera headCamera = Camera.main;
            if (trackingRig != null && trackingRig != transform && headCamera != null && headCamera.transform.parent != trackingRig)
                headCamera.transform.SetParent(trackingRig, false);

            // Controller models on the hands, and a floating handlebar unless the scooter
            // model has its own real one.
            if (hasBarsRest)
                ScooterHandlebar.AddControllerModels(this, leftHandAnchor, rightHandAnchor);
            else if (GetComponentInChildren<ScooterHandlebar>(true) == null)
                ScooterHandlebar.CreateInScene(this, leftHandAnchor, rightHandAnchor);

            if (setUpRiderOnStart)
            {
                // Eye level origin: the headset starts where the player is sitting or
                // standing, so it lands on the scooter instead of wherever the room's
                // floor origin happens to be.
                UnityEngine.XR.InputDevice head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
                UnityEngine.XR.XRInputSubsystem tracking = head.isValid ? head.subsystem : null;
                if (tracking != null)
                {
                    tracking.TrySetTrackingOriginMode(UnityEngine.XR.TrackingOriginModeFlags.Device);
                    tracking.TryRecenter();
                }

                // A height the player set on an earlier launch wins over the default.
                if (allowRiderHeightAdjust && PlayerPrefs.HasKey(RiderHeightPrefKey))
                    riderEyeHeight = Mathf.Clamp(PlayerPrefs.GetFloat(RiderHeightPrefKey), riderHeightMin, riderHeightMax);

                Transform rig = leftHandAnchor.parent;
                if (rig != null && rig != transform)
                {
                    Vector3 rigPosition = rig.localPosition;
                    rigPosition.y = riderEyeHeight;
                    rig.localPosition = rigPosition;
                    riderRig = rig;
                }
            }

            yield return new WaitForSeconds(Mathf.Max(0.5f, autoRecenterDelay));
            PlaceBarsInFrontOfRider();
            RiderSetUp?.Invoke();
        }

        /// <summary>
        /// Keyboard testing (no headset): put the bars where the scooter model's handlebar is, as a
        /// VR rider gets them, so the dashboard shows. Hand steering stays idle: no controllers grab them.
        /// </summary>
        public void UseDesktopHandlebarPose()
        {
            if (isCalibrated) return;
            handlebarCenterLocal = hasBarsRest
                ? barsRestLocal
                : new Vector3(0f, riderEyeHeight - barsBelowHead, barsAheadOfHead);
            handlebarWidth = 0.5f;
            neutralHandlebarAngle = 0f;
            isCalibrated = true;
        }

        /// <summary>How far in front of the rider's eyes the bars sit, in metres.</summary>
        public float BarsAheadOfHead => barsAheadOfHead;

        private void PlaceBarsInFrontOfRider()
        {
            if (hasBarsRest)
            {
                // The scooter model's real handlebar.
                handlebarCenterLocal = barsRestLocal;
            }
            else
            {
                Transform head = Camera.main != null ? Camera.main.transform : null;
                if (head == null) return;

                Vector3 headLocal = transform.InverseTransformPoint(head.position);
                handlebarCenterLocal = headLocal + new Vector3(0f, -barsBelowHead, barsAheadOfHead);
            }
            handlebarWidth = 0.5f;
            neutralHandlebarAngle = 0f;
            isCalibrated = true;
        }

        private void OnRecenterPerformed(InputAction.CallbackContext context)
        {
            RecenterSteering();
        }

        /// <summary>
        /// Treats wherever the hands are right now as the straight-ahead
        /// handlebar position. Does nothing until both controllers are tracked.
        /// </summary>
        public void RecenterSteering()
        {
            if (leftHandAnchor == null || rightHandAnchor == null) return;

            Vector3 left = transform.InverseTransformPoint(leftHandAnchor.position);
            Vector3 right = transform.InverseTransformPoint(rightHandAnchor.position);
            Vector3 across = right - left;
            across.y = 0f;
            if (across.magnitude < 0.05f) return;

            neutralHandlebarAngle = Vector3.SignedAngle(Vector3.right, across, Vector3.up);
            handlebarCenterLocal = (left + right) * 0.5f;
            handlebarWidth = Mathf.Clamp(across.magnitude, 0.3f, 0.8f);
            isCalibrated = true;
        }

        /// <summary>
        /// Puts the scooter at a new spot, stopped and upright. Only the yaw of
        /// <paramref name="rotation"/> is used. The next physics step snaps it to the ground.
        /// Used by the race to put each player on their own grid slot.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            headingYaw = rotation.eulerAngles.y;
            Quaternion upright = Quaternion.Euler(0f, headingYaw, 0f);
            currentSpeed = 0f;
            currentSlip = 0f;
            currentLean = 0f;
            leanVelocity = 0f;
            driftCharge = 0f;
            boostTimer = 0f;
            knockbackVelocity = Vector3.zero;
            IsDrifting = false;
            driftDirection = 0;
            driftBroken = false;
            ChargeTier = BoostTier.None;
            wasAgainstWall = false;
            wallPenaltyTimer = 0f;

            transform.SetPositionAndRotation(position, upright);
            if (rb == null) rb = GetComponent<Rigidbody>();
            rb.position = position;
            rb.rotation = upright;
        }

        private void FixedUpdate()
        {
            float accelInput = accelerateAction.ReadValue<float>();
            float brakeInput = brakeAction.ReadValue<float>();
            float driftInput = driftAction.ReadValue<float>();
            // Third person: the thumb is busy on the stick, so either grip button drifts too.
            if (ThirdPersonControls)
                driftInput = Mathf.Max(driftInput, leftGripAction.ReadValue<float>(), rightGripAction.ReadValue<float>());
            float padSteer = ThirdPersonControls ? ComputeStickSteerInput() : ComputeHandSteerInput();
            float steerInput = Mathf.Clamp(padSteer + keyboardSteerAction.ReadValue<float>(), -1f, 1f);
            if (InputLocked)
            {
                accelInput = 0f;
                brakeInput = 0f;
                driftInput = 0f;
            }

            // Lighter riders are nimbler, heavier ones slower to steer and speed up. Top speed is the same.
            float agility = 1f / Mathf.Sqrt(CommodoreCircuit.Characters.BodySettings.Weight);

            smoothedSteer = Mathf.MoveTowards(smoothedSteer, steerInput, steerSmoothSpeed * steeringResponse * agility * Time.fixedDeltaTime);

            // Speed is kept here, not read back off the rigidbody. Reading it
            // back mixed the drift slide into the speed and made the drift
            // flicker, which is what shook the camera.
            float signedSpeed = currentSpeed;

            bool driftHeld = driftInput > driftTriggerThreshold
                && Mathf.Abs(signedSpeed) > minDriftSpeed;
            // The drift starts on whichever side you're steering when you hold the
            // button, and stays on that side until you let go. Steering clearly the
            // other way breaks it: the charge is lost, and a new drift needs a fresh
            // press, so you can't just flick the drift over to the other side.
            if (!driftHeld)
            {
                driftDirection = 0;
                driftBroken = false;
            }
            else if (driftDirection != 0 && smoothedSteer * driftDirection < -driftBreakSteer)
            {
                driftDirection = 0;
                driftBroken = true;
                driftCharge = 0f;
                ChargeTier = BoostTier.None;
                DriftBroken?.Invoke();
            }
            else if (driftDirection == 0 && !driftBroken && Mathf.Abs(smoothedSteer) > 0.08f)
            {
                driftDirection = smoothedSteer > 0f ? 1 : -1;
            }
            IsDrifting = driftDirection != 0;

            // While drifting, the bars only change how tight the drift is, never its
            // side: full into the drift turns at full, a little the other way widens
            // the line (any further breaks it, above). Without this, holding drift was just a free turn.
            float driftInto = smoothedSteer * driftDirection;
            float turnSteer = IsDrifting
                ? driftDirection * Mathf.Lerp(driftCounterSteerTurn, 1f, (driftInto + 1f) * 0.5f)
                : smoothedSteer;
            UpdateDriftCharge(driftHeld, driftInto);

            float targetSlip = IsDrifting ? driftDirection * driftSlideAngle : 0f;
            currentSlip = Mathf.MoveTowards(currentSlip, targetSlip, driftSlideCatchup * Time.fixedDeltaTime);

            float rate = IsDrifting ? driftTurnRate * Mathf.Sqrt(steeringSensitivity) : turnRate * steeringSensitivity;
            float speedFactor = Mathf.Clamp01(Mathf.Abs(signedSpeed) / 4f);
            headingYaw += turnSteer * rate * agility * speedFactor * Time.fixedDeltaTime;

            Vector3 nose = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;

            float targetSpeed = 0f;
            float speedChange = coastDeceleration;
            bool isBraking = brakeInput > 0.01f && signedSpeed > brakeToReverseSpeedThreshold;

            if (wallPenaltyTimer > 0f)
                wallPenaltyTimer -= Time.fixedDeltaTime;

            if (accelInput > 0.01f)
            {
                targetSpeed = maxSpeed * accelInput;
                speedChange = acceleration * agility;
                if (wallPenaltyTimer > 0f)
                    speedChange *= wallAccelerationMultiplier;
            }
            else if (isBraking)
            {
                targetSpeed = 0f;
                speedChange = brakeDeceleration;
            }
            else if (brakeInput > 0.01f)
            {
                targetSpeed = -reverseMaxSpeed * brakeInput;
                speedChange = reverseAcceleration;
            }

            if (boostTimer > 0f)
            {
                boostTimer -= Time.fixedDeltaTime;
                if (!isBraking)
                {
                    targetSpeed = Mathf.Max(targetSpeed, boostTargetSpeed);
                    speedChange = Mathf.Max(speedChange, boostAcceleration);
                }
            }
            else if (signedSpeed > maxSpeed && !isBraking)
            {
                // Boost is over: ease back to normal top speed instead of snapping.
                speedChange = Mathf.Min(speedChange, boostFadeDeceleration);
            }

            // Rough ground (grass): lower top speed, slower pickup, and the
            // scooter sheds speed above the new cap instead of keeping it.
            if (currentSurface != null && currentSurface.SpeedMultiplier < 0.999f)
            {
                float cap = maxSpeed * currentSurface.SpeedMultiplier;
                if (targetSpeed > cap)
                    targetSpeed = cap;
                if (signedSpeed > cap && !isBraking)
                    speedChange = currentSurface.DragDeceleration;
                else if (targetSpeed > signedSpeed)
                    speedChange *= currentSurface.AccelerationMultiplier;
            }

            // Track interactables: a hazard hit lowers the top speed for a moment,
            // a speed cookie raises it like a drift boost.
            float effectMultiplier = racerEffects != null ? racerEffects.SpeedMultiplier : 1f;
            if (effectMultiplier < 0.999f)
            {
                float cap = maxSpeed * effectMultiplier;
                if (targetSpeed > cap)
                    targetSpeed = cap;
                if (signedSpeed > cap)
                    speedChange = Mathf.Max(speedChange, hazardSlowDeceleration);
            }
            else if (effectMultiplier > 1.001f && !isBraking && signedSpeed >= 0f)
            {
                targetSpeed = Mathf.Max(targetSpeed, maxSpeed * effectMultiplier);
                speedChange = Mathf.Max(speedChange, boostAcceleration);
            }

            currentSpeed = Mathf.MoveTowards(signedSpeed, targetSpeed, speedChange * Time.fixedDeltaTime);

            // Positive slip yaws the nose to the left of travel. Negating it
            // puts the travel direction on the outside of the turn.
            Vector3 travel = Quaternion.AngleAxis(-currentSlip, Vector3.up) * nose;

            float leanTarget = 0f;
            if (Mathf.Abs(turnSteer) > 0.01f && Mathf.Abs(signedSpeed) > 0.5f)
            {
                float leanAmount = (IsDrifting ? driftLeanAngle : turnLeanAngle) * leanScale;
                leanTarget = -turnSteer * leanAmount * Mathf.Clamp01(Mathf.Abs(signedSpeed) / 6f);
            }

            currentLean = Mathf.SmoothDamp(currentLean, leanTarget, ref leanVelocity, leanSmoothTime);

            Vector3 delta = travel.sqrMagnitude > 0.0001f
                ? travel.normalized * currentSpeed * Time.fixedDeltaTime
                : Vector3.zero;
            if (knockbackVelocity.sqrMagnitude > 0.0001f)
            {
                // Goes through the wall sweep below, so a push can't shove the scooter through a barrier.
                delta += knockbackVelocity * Time.fixedDeltaTime;
                knockbackVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, knockbackDecay * Time.fixedDeltaTime);
            }
            delta.y = 0f;
            // Walls are checked with the body box at its NEW heading. Turning or
            // drifting swings the 1.4 m body sideways, and a sweep cannot see a
            // wall it starts inside, so first push out of anything the turn
            // swung us into, then sweep the move, then push out once more.
            Quaternion collisionRotation = Quaternion.Euler(0f, headingYaw, 0f);
            Vector3 start = rb.position + PushOutOfWalls(rb.position, collisionRotation);
            Vector3 next = start + BounceOffWalls(start, collisionRotation, delta);
            next += PushOutOfWalls(next, collisionRotation);

            if (TryGetGroundY(out float groundY))
            {
                next.y = groundY;
                noGroundTimer = 0f;
                lastSafePosition = next;
                lastSafeYaw = headingYaw;
                hasSafePosition = true;
            }
            else
            {
                noGroundTimer += Time.fixedDeltaTime;
            }

            // Safety net: fell through the world or drove off the map.
            if (hasSafePosition
                && (next.y < fallResetHeight || (noGroundResetTime > 0f && noGroundTimer > noGroundResetTime)))
            {
                next = lastSafePosition;
                headingYaw = lastSafeYaw;
                currentSpeed = 0f;
                currentSlip = 0f;
                boostTimer = 0f;
                noGroundTimer = 0f;
            }

            Vector3 facing = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
            rb.MovePosition(next);
            rb.MoveRotation(Quaternion.LookRotation(facing, Vector3.up) * Quaternion.Euler(0f, 0f, currentLean));
        }

        // Fills the boost meter while drifting. Steering hard into the drift
        // (driftInto: 1 = full into it, -1 = full the other way) fills it faster.
        private void UpdateDriftCharge(bool driftHeld, float driftInto)
        {
            if (IsDrifting)
            {
                bool steeringHard = driftInto >= chargeOptimalSteer;
                driftCharge += (steeringHard ? chargeRateOptimal : chargeRateShallow) * Time.fixedDeltaTime;
                ChargeTier = TierForCharge(driftCharge);
            }
            else if (!driftHeld && driftCharge > 0f)
            {
                ReleaseBoost();
            }
        }

        private BoostTier TierForCharge(float charge)
        {
            if (charge >= ultraChargeTime) return BoostTier.Ultra;
            if (charge >= superChargeTime) return BoostTier.Super;
            if (charge >= miniChargeTime) return BoostTier.Mini;
            return BoostTier.None;
        }

        private void ReleaseBoost()
        {
            BoostTier tier = TierForCharge(driftCharge);
            driftCharge = 0f;
            ChargeTier = BoostTier.None;
            if (tier == BoostTier.None) return;

            float bonus = miniBoostSpeedBonus;
            float duration = miniBoostDuration;
            if (tier == BoostTier.Super)
            {
                bonus = superBoostSpeedBonus;
                duration = superBoostDuration;
            }
            else if (tier == BoostTier.Ultra)
            {
                bonus = ultraBoostSpeedBonus;
                duration = ultraBoostDuration;
            }

            boostTargetSpeed = maxSpeed + bonus;
            boostTimer = duration;
            activeBoostDuration = duration;
            ActiveBoostTier = tier;
            BoostStarted?.Invoke(tier);
        }

        /// <summary>Puts the scooter back where it last had ground under it.</summary>
        public void ResetToLastSafePosition()
        {
            if (!hasSafePosition) return;
            headingYaw = lastSafeYaw;
            currentSpeed = 0f;
            currentSlip = 0f;
            boostTimer = 0f;
            rb.position = lastSafePosition;
            rb.rotation = Quaternion.Euler(0f, lastSafeYaw, 0f);
        }

        // Moves by delta, stopping at walls and sliding along them. Up to three
        // contacts per step, so corners (two walls at once) cannot leak.
        private Vector3 BounceOffWalls(Vector3 start, Quaternion rotation, Vector3 delta)
        {
            if (delta.sqrMagnitude < 0.00000001f || bodyCollider == null)
            {
                wasAgainstWall = false;
                return delta;
            }

            Vector3 moved = Vector3.zero;
            Vector3 remaining = delta;
            bool hitWall = false;
            float headOn = 0f;
            Vector3 bumpNormal = Vector3.zero;
            Vector3 travelDir = delta.normalized;

            for (int i = 0; i < 3; i++)
            {
                float distance = remaining.magnitude;
                if (distance < 0.0001f) break;
                Vector3 dir = remaining / distance;

                if (!CastBody(start + moved, rotation, dir, distance + wallSkin, out RaycastHit hit))
                {
                    moved += remaining;
                    break;
                }

                Vector3 normal = hit.normal;
                normal.y = 0f;
                if (normal.sqrMagnitude < 0.0001f) normal = -dir;
                normal.Normalize();

                float allowed = Mathf.Min(distance, Mathf.Max(0f, hit.distance - wallSkin));
                moved += dir * allowed;

                hitWall = true;
                headOn = Mathf.Max(headOn, Mathf.Clamp01(-Vector3.Dot(travelDir, normal)));
                bumpNormal = normal;

                Vector3 leftover = dir * (distance - allowed);
                remaining = Vector3.ProjectOnPlane(leftover, normal);
                remaining.y = 0f;
            }

            if (hitWall && !wasAgainstWall && headOn >= wallPenaltyMinHeadOn)
            {
                WallHit?.Invoke(Mathf.Abs(currentSpeed) * headOn);
                // Straight-on hits lose the full amount; glancing hits lose less.
                currentSpeed *= Mathf.Lerp(1f, wallSpeedRetention, headOn);
                if (headOn > 0.5f) boostTimer = 0f;
                wallPenaltyTimer = wallAccelerationPenaltyDuration * headOn;
                moved += bumpNormal * wallBumpDistance * headOn;
            }

            wasAgainstWall = hitWall;
            return moved;
        }

        private void GetBodyBox(Vector3 position, Quaternion rotation, out Vector3 center, out Vector3 halfExtents)
        {
            Vector3 scale = transform.lossyScale;
            center = position + rotation * Vector3.Scale(bodyCollider.center, scale);
            halfExtents = Vector3.Scale(bodyCollider.size, scale) * 0.5f;
        }

        // True if this collider should stop the scooter.
        private bool IsBlocker(Collider other, Vector3 normal)
        {
            if (other == null || other.isTrigger) return false;
            Transform t = other.transform;
            if (t == transform || t.IsChildOf(transform)) return false;
            if (other.GetComponentInParent<TrackWall>() != null) return true;
            if (!solidSteepSurfaces) return false;
            // Ground and ramps are walkable; steep faces are walls.
            return Mathf.Abs(normal.y) < 0.6f;
        }

        private bool CastBody(Vector3 position, Quaternion rotation, Vector3 dir, float distance, out RaycastHit closest)
        {
            closest = default;
            GetBodyBox(position, rotation, out Vector3 center, out Vector3 half);
            // Shrink a hair so the box does not snag on the ground it rides over.
            half -= Vector3.one * 0.01f;
            int count = Physics.BoxCastNonAlloc(center, half, dir, castBuffer, rotation, distance, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = castBuffer[i];
                // Distance 0 means we started inside it; PushOutOfWalls handles that.
                if (h.distance <= 0f && h.point == Vector3.zero) continue;
                if (!IsBlocker(h.collider, h.normal)) continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    closest = h;
                    found = true;
                }
            }
            return found;
        }

        // Returns the horizontal offset that moves the body box out of any wall it overlaps.
        private Vector3 PushOutOfWalls(Vector3 position, Quaternion rotation)
        {
            if (bodyCollider == null) return Vector3.zero;
            Vector3 total = Vector3.zero;

            for (int pass = 0; pass < 3; pass++)
            {
                GetBodyBox(position + total, rotation, out Vector3 center, out Vector3 half);
                int count = Physics.OverlapBoxNonAlloc(center, half, overlapBuffer, rotation, ~0, QueryTriggerInteraction.Ignore);
                bool pushed = false;

                for (int i = 0; i < count; i++)
                {
                    Collider other = overlapBuffer[i];
                    if (other == bodyCollider) continue;
                    if (!Physics.ComputePenetration(
                            bodyCollider, position + total, rotation,
                            other, other.transform.position, other.transform.rotation,
                            out Vector3 dir, out float depth))
                        continue;
                    if (!IsBlocker(other, dir)) continue;

                    Vector3 flat = new Vector3(dir.x, 0f, dir.z);
                    if (flat.sqrMagnitude < 0.0001f) continue;
                    flat.Normalize();
                    total += flat * (depth + 0.01f);
                    pushed = true;
                }

                if (!pushed) break;
            }

            return total;
        }

        private void SetupWheelVisuals()
        {
            Vector3 frontAxle = frontWheel != null
                ? frontWheel.transform.localPosition
                : new Vector3(0f, wheelRadius, 0.6f);
            Vector3 rearAxle = rearWheel != null
                ? rearWheel.transform.localPosition
                : new Vector3(0f, wheelRadius, -0.6f);

            frontSteerPivot = CreateSteerPivot("FrontWheel_Steer", frontAxle);
            AttachWheel(frontWheelVisual, frontSteerPivot);
            AttachWheel(rearWheelVisual, CreateSteerPivot("RearWheel_Hub", rearAxle));

            // The fork, stem and handlebar turn with the front wheel.
            if (frontSteerAssembly != null)
                frontSteerAssembly.SetParent(frontSteerPivot, true);
        }

        private Transform CreateSteerPivot(string pivotName, Vector3 localPosition)
        {
            Transform existing = transform.Find(pivotName);
            if (existing != null)
                return existing;

            GameObject pivot = new GameObject(pivotName);
            pivot.transform.SetParent(transform, false);
            pivot.transform.localPosition = localPosition;
            pivot.transform.localRotation = Quaternion.identity;
            return pivot.transform;
        }

        private static void AttachWheel(Transform visual, Transform pivot)
        {
            if (visual == null)
                return;

            visual.SetParent(pivot, false);
            visual.localPosition = Vector3.zero;
        }

        private bool TryGetGroundY(out float groundY)
        {
            groundY = rb.position.y;
            currentSurface = null;
            Vector3 origin = rb.position + Vector3.up * 1.5f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            bool grounded = false;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].normal.y < 0.6f)
                    continue;

                Transform hitTransform = hits[i].collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform))
                    continue;
                if (hits[i].distance < closest)
                {
                    closest = hits[i].distance;
                    groundY = hits[i].point.y + rideHeight;
                    currentSurface = hits[i].collider.GetComponent<TrackSurface>();
                    grounded = true;
                }
            }

            return grounded;
        }

        // Handlebar twist: while both grips are squeezed with the hands on the
        // bars, steering follows the angle of the line between the two hands as
        // seen from above, like turning real scooter bars. Right hand back and
        // left hand forward turns right.
        private float ComputeHandSteerInput()
        {
            handlebarAngle = 0f;
            if (leftHandAnchor == null || rightHandAnchor == null)
            {
                isGrabbingHandlebar = false;
                return 0f;
            }

            float leftSqueeze = leftGripAction.ReadValue<float>();
            float rightSqueeze = rightGripAction.ReadValue<float>();
            leftGripHeld = leftGripHeld ? leftSqueeze > gripReleaseThreshold : leftSqueeze > gripPressThreshold;
            rightGripHeld = rightGripHeld ? rightSqueeze > gripReleaseThreshold : rightSqueeze > gripPressThreshold;

            Vector3 left = transform.InverseTransformPoint(leftHandAnchor.position);
            Vector3 right = transform.InverseTransformPoint(rightHandAnchor.position);
            Vector3 across = right - left;
            across.y = 0f;
            bool handsApart = across.sqrMagnitude >= 0.0025f;

            if (isGrabbingHandlebar)
            {
                // Keep hold for as long as both grips stay squeezed.
                isGrabbingHandlebar = leftGripHeld && rightGripHeld && handsApart;
            }
            else if (leftGripHeld && rightGripHeld && handsApart)
            {
                // Grab when each hand is on its end of the bars. If the hands are
                // somewhere else, bring the bars to them so a squeeze always works.
                bool onBars = isCalibrated && HandsAreOnBars(left, right);
                if (!onBars && grabAnywhere)
                {
                    RecenterSteering();
                    onBars = isCalibrated;
                }
                if (onBars)
                {
                    isGrabbingHandlebar = true;
                    neutralHandlebarAngle = Vector3.SignedAngle(Vector3.right, across, Vector3.up);
                }
            }

            if (!isGrabbingHandlebar) return 0f;

            handlebarAngle = Mathf.DeltaAngle(neutralHandlebarAngle, Vector3.SignedAngle(Vector3.right, across, Vector3.up));

            float beyondDeadzone = Mathf.Max(0f, Mathf.Abs(handlebarAngle) - handlebarDeadzone);
            float fullRange = Mathf.Max(1f, handlebarFullLockAngle - handlebarDeadzone);
            return Mathf.Clamp(Mathf.Sign(handlebarAngle) * beyondDeadzone / fullRange, -1f, 1f);
        }

        // Third-person steering: push either thumbstick left or right. A small dead zone ignores
        // stick drift, and the curve gives fine control near the middle and full lock at the edge.
        private float ComputeStickSteerInput()
        {
            isGrabbingHandlebar = false;
            handlebarAngle = 0f;

            float left = leftStickSteerAction.ReadValue<Vector2>().x;
            float right = rightStickSteerAction.ReadValue<Vector2>().x;
            float x = Mathf.Abs(left) > Mathf.Abs(right) ? left : right;

            const float deadzone = 0.15f;
            float magnitude = Mathf.Max(0f, Mathf.Abs(x) - deadzone) / (1f - deadzone);
            return Mathf.Sign(x) * Mathf.Pow(Mathf.Clamp01(magnitude), 1.3f);
        }

        private bool HandsAreOnBars(Vector3 leftLocal, Vector3 rightLocal)
        {
            float halfWidth = handlebarWidth * 0.5f;
            Vector3 leftSpot = handlebarCenterLocal + Vector3.left * halfWidth;
            Vector3 rightSpot = handlebarCenterLocal + Vector3.right * halfWidth;
            float radiusSqr = grabRadius * grabRadius;
            return (leftLocal - leftSpot).sqrMagnitude <= radiusSqr
                && (rightLocal - rightSpot).sqrMagnitude <= radiusSqr;
        }

        // Positioning aid: with the scooter stopped, the right thumbstick moves
        // the rider down (stick back) or up (stick forward).
        private void UpdateRiderHeight()
        {
            if (!allowRiderHeightAdjust || ThirdPersonControls || riderRig == null || riderHeightAction == null) return;

            Vector2 stick = riderHeightAction.ReadValue<Vector2>();
            bool adjusting = Mathf.Abs(currentSpeed) < 0.5f
                && Mathf.Abs(stick.y) > 0.6f
                && Mathf.Abs(stick.y) > Mathf.Abs(stick.x);

            if (!adjusting)
            {
                if (riderHeightDirty) SaveRiderHeight();
                return;
            }

            riderEyeHeight = Mathf.Clamp(
                riderEyeHeight + Mathf.Sign(stick.y) * riderHeightAdjustSpeed * Time.deltaTime,
                riderHeightMin, riderHeightMax);
            Vector3 rigPosition = riderRig.localPosition;
            rigPosition.y = riderEyeHeight;
            riderRig.localPosition = rigPosition;
            riderHeightDirty = true;
        }

        // In first person the eyes are always Rider Eye Height above the scooter, whether the
        // player is tall, short, sitting or standing. The whole rig (head and hands) moves, so the
        // hands stay where they are relative to the head.
        private void LockRiderHeight()
        {
            if (riderRig == null || ThirdPersonControls || ThirdPersonView.Enabled ||
                CommodoreCircuit.Race.VictoryOverlook.Active) return;
            Camera head = Camera.main;
            if (head == null || !head.transform.IsChildOf(riderRig)) return;

            float error = riderEyeHeight - transform.InverseTransformPoint(head.transform.position).y;
            riderRig.position += transform.TransformVector(0f, error, 0f);
        }

        private void LateUpdate() => LockRiderHeight();

        private void SaveRiderHeight()
        {
            if (!riderHeightDirty) return;
            PlayerPrefs.SetFloat(RiderHeightPrefKey, riderEyeHeight);
            PlayerPrefs.Save();
            riderHeightDirty = false;
        }

        private void Update()
        {
            UpdateRiderHeight();
            float speed = Mathf.Abs(currentSpeed);
            wheelSpinAngle += speed / Mathf.Max(0.05f, wheelRadius) * Time.deltaTime * Mathf.Rad2Deg;

            if (frontSteerPivot != null)
                frontSteerPivot.localRotation = Quaternion.Euler(0f, smoothedSteer * maxSteerAngle, 0f);

            Quaternion spin = Quaternion.AngleAxis(wheelSpinAngle, Vector3.right);
            if (frontWheelVisual != null)
                frontWheelVisual.localRotation = spin * Quaternion.Euler(frontWheelVisualEulerOffset);
            if (rearWheelVisual != null)
                rearWheelVisual.localRotation = spin * Quaternion.Euler(rearWheelVisualEulerOffset);
        }
    }
}
