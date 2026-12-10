using System.Collections;
using System.Collections.Generic;
using CommodoreCircuit.Characters;
using CommodoreCircuit.Race.UI;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// Victory god mode. When YOU cross the finish line, a moment later the view fades out and you appear on a
    /// platform floating high above the course, next to a big tabletop model of the map. Everyone still racing is
    /// shown on the model as a little racer (their real outfit and scooter, a coloured gem, and a place + name tag)
    /// moving live with their real position. You can walk round the table. When the race is over (everyone has
    /// finished, or the grace time runs out) you drop back to your scooter and the results board comes up.
    ///
    /// Only your CAMERA moves. Your scooter stays parked on the finish line (frozen), so other players still see
    /// you there and the race numbers are unaffected.
    ///
    /// The scene objects are made by CommodoreCircuit > Race > Build Victory Overlook. Without that, nothing here
    /// does anything and the race behaves as before.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class VictoryOverlook : MonoBehaviour
    {
        public static VictoryOverlook Instance { get; private set; }
        /// <summary>This scene has a victory overlook.</summary>
        public static bool Available => Instance != null;
        /// <summary>The local player is up on the overlook right now (camera moved, scooter frozen).</summary>
        public static bool Active { get; private set; }
        /// <summary>The results board waits while this is true (from the finish until you are back on the ground).</summary>
        public static bool HoldResults { get; private set; }
        /// <summary>How many times bigger than normal the viewer is (1 on the ground). On-screen panels scale with it.</summary>
        public static float ViewScale { get; private set; } = 1f;

        /// <summary>
        /// Where the local player's eyes are while they look over the course (for the drone other players see),
        /// and how big the viewer is. False when not on the overlook.
        /// </summary>
        public static bool TryGetGodPose(out Vector3 eyes, out float yawDegrees, out float scale)
        {
            eyes = default; yawDegrees = 0f; scale = 1f;
            if (!Active || Instance == null || Instance.cam == null) return false;
            eyes = Instance.cam.transform.position;
            yawDegrees = Instance.cam.transform.eulerAngles.y;
            scale = GodDrone.WorldScaleFor(ViewScale);   // the size other players see your drone at
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; Active = false; HoldResults = false; ViewScale = 1f; }

        [Header("Scene objects (filled in by the builder)")]
        [Tooltip("Everything you see up there. Kept switched off until you finish.")]
        public GameObject visuals;
        [Tooltip("The scaled 'Map' object of the tabletop model.")]
        public Transform map;
        [Tooltip("Where you appear, in front of the table. Its height is the platform floor.")]
        public Transform standPoint;
        [Tooltip("Add this to a real-world position to get the model's local position (metres of the original map).")]
        public Vector3 worldToMap;
        [Tooltip("Half the platform's size (x, z), in the visuals' space.")]
        public Vector2 deckHalfSize = new Vector2(6f, 4f);
        [Tooltip("Half the table top's size (x, z). You can't walk into it.")]
        public Vector2 tableHalfSize = new Vector2(2.3f, 1.1f);

        [Header("Giant mode")]
        [Tooltip("On: you become a giant standing over the real course and watch the actual race. Off: the floating platform with the tabletop model.")]
        public bool giantMode = true;
        [Tooltip("How many times bigger than normal you are. Bigger = a wider view, but the racers look smaller.")]
        public float giantScale = 30f;
        [Tooltip("Walking speed while giant, in metres per second per unit of scale (1.2 x 30 = 36 m/s).")]
        public float giantWalkSpeed = 1.2f;
        [Tooltip("How far past the edge of the course you can wander (m).")]
        public float giantRoam = 150f;

        [Header("Testing")]
        [Tooltip("Press K (keyboard) at any time to jump into the overlook without finishing the race, and K again to leave.")]
        public bool testKey = true;

        [Header("Feel")]
        [Tooltip("Seconds between crossing the line and being whisked up (the FINISH banner plays first).")]
        public float enterDelay = 2.6f;
        public float fadeSeconds = 0.3f;
        public float eyeHeight = 1.65f;
        public float walkSpeed = 1.8f;
        [Tooltip("Snap-turn angle with the right stick (VR).")]
        public float snapTurnDegrees = 30f;
        [Tooltip("1 = the lobby table's racers' size; bigger so they read on a large table.")]
        public float racerMagnify = 1.6f;
        [Tooltip("Solo only: stop watching after this many seconds even if a bot is stuck.")]
        public float soloWatchSeconds = 90f;

        private const float BaseRacerScale = 0.012f;   // same as the lobby table's little racers

        private bool forced;   // started with the test key: stays until K is pressed again
        private enum State { Idle, Entering, God, Leaving }
        private State state = State.Idle;
        private bool armed = true;

        private ScooterController scooter;
        private bool scooterWasEnabled;
        private Camera cam;
        private Transform rig;
        private Vector3 savedLocalPosition;
        private Quaternion savedLocalRotation;
        private Vector3 stand;
        private float yaw, pitch = 28f;
        private float godTime;
        private bool snapLatch;

        // Giant mode
        private bool giantNow;
        private float viewScale = 1f;
        private float groundY;
        private Bounds courseBounds;
        private Vector3 savedLocalScale = Vector3.one;
        private readonly List<Renderer> hiddenHands = new List<Renderer>();

        private InputAction moveAction, turnAction, skipAction, previewAction;
        private GodDrone dronePreview;

        private class Mini
        {
            public string Key;
            public int Character = -1, Skin = -1;
            public Transform Root;
            public TextMeshPro Label;
            public Vector3 Target, Position, PreviousTarget;
            public Quaternion Rotation = Quaternion.identity;
            public bool HasPosition;
            public bool Seen;
        }
        private readonly List<Mini> minis = new List<Mini>();
        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private readonly Dictionary<int, Mesh> scooterMeshes = new Dictionary<int, Mesh>();
        private float pollTimer;
        private TextMeshPro hint, hintBody;   // the sign's title, and the lines under it (a child of the title)

        private Renderer fadeQuad;
        private Material fadeMaterial;
        private float fadeAlpha;

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            Instance = this;
            if (visuals) visuals.SetActive(false);

            moveAction = new InputAction("OverlookMove", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
            turnAction = new InputAction("OverlookTurn", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}");
            skipAction = new InputAction("OverlookSkip", InputActionType.Button);
            skipAction.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");    // Y
            skipAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");   // B
            skipAction.AddBinding("<Keyboard>/space");
            // Look at your own drone (other players see you as one): A or X on the controllers, P on the keyboard.
            previewAction = new InputAction("OverlookDronePreview", InputActionType.Button);
            previewAction.AddBinding("<XRController>{RightHand}/{PrimaryButton}");   // A
            previewAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");    // X
            previewAction.AddBinding("<Keyboard>/p");
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                if (Active) ThirdPersonView.Suspended = false;
                Active = false;
                HoldResults = false;
                ViewScale = 1f;
            }
            moveAction?.Dispose();
            turnAction?.Dispose();
            skipAction?.Dispose();
            previewAction?.Dispose();
            foreach (var mesh in scooterMeshes.Values) if (mesh) Destroy(mesh);
            if (fadeMaterial) Destroy(fadeMaterial);
        }

        // ------------------------------------------------------------------ flow

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (testKey && keyboard != null && keyboard.kKey.wasPressedThisFrame)
            {
                if (state == State.Idle) TryForce();
                else if (state == State.God) StartCoroutine(Leave());
            }

            switch (state)
            {
                case State.Idle: TryStart(); break;
                case State.God: UpdateGod(); break;
            }
        }

        private void TryStart()
        {
            var me = RaceProgress.Local;
            if (me == null || !me.Finished) { armed = true; return; }
            if (!armed) return;
            var session = RaceSession.Current;
            if (session == null || session.Phase != RacePhase.Racing) return;   // already over: just show the results
            if (map == null || standPoint == null || visuals == null) return;
            armed = false;
            StartCoroutine(Enter(me));
        }

        // The K key: straight into the overlook, whatever the race is doing.
        private void TryForce()
        {
            var me = RaceProgress.Local;
            if (me == null || me.Scooter == null) return;
            if (map == null || standPoint == null || visuals == null) return;
            forced = true;
            StartCoroutine(Enter(me));
        }

        private static bool StillRacing()
        {
            var session = RaceSession.Current;
            return session != null && session.Phase == RacePhase.Racing;
        }

        private IEnumerator Enter(RaceProgress me)
        {
            HoldResults = true;
            state = State.Entering;

            // Let the FINISH banner play and the scooter roll to a stop (no wait with the test key).
            for (float t = 0f; t < (forced ? 0f : enterDelay); t += Time.unscaledDeltaTime)
            {
                if (!StillRacing() || RaceProgress.Local != me) { Abort(); yield break; }
                yield return null;
            }

            yield return Fade(1f);
            if (RaceProgress.Local != me || (!forced && !StillRacing())) { yield return Fade(0f); Abort(); yield break; }

            // Switch the third-person chase camera off and give it a couple of frames to hand the rig back,
            // so the pose saved below is the normal riding pose.
            ThirdPersonView.Suspended = true;
            yield return null;
            yield return null;

            if (!BeginGod(me)) { ThirdPersonView.Suspended = false; yield return Fade(0f); Abort(); yield break; }
            yield return Fade(0f);
            state = State.God;
        }

        private void Abort()
        {
            forced = false;
            HoldResults = false;
            state = State.Idle;
        }

        private bool BeginGod(RaceProgress me)
        {
            cam = Camera.main;
            if (cam == null) return false;
            scooter = me.Scooter;
            rig = ResolveRig();
            if (rig == null) return false;

            savedLocalPosition = rig.localPosition;
            savedLocalRotation = rig.localRotation;
            savedLocalScale = rig.localScale;

            // The scooter moves itself in FixedUpdate: switching it off parks it exactly where it is. This also stops
            // the thumbsticks (used for walking here) from steering it.
            if (scooter)
            {
                scooterWasEnabled = scooter.enabled;
                scooter.enabled = false;
            }

            // Giant mode needs the course outline to know where to stand; without it, fall back to the platform.
            Vector3 giantStand = Vector3.zero, lookAt = Vector3.zero;
            giantNow = giantMode && PrepareGiant(out giantStand, out lookAt);
            viewScale = giantNow ? Mathf.Max(2f, giantScale) : 1f;
            if (giantNow)
            {
                // A headset can scale its rig; a plain camera can't be made "bigger", it just goes up.
                stand = giantStand;
                HideHands();
                Vector3 toStart = lookAt - stand;
                toStart.y = 0f;
                yaw = toStart.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toStart).eulerAngles.y : 0f;
                pitch = 25f;
            }
            else
            {
                visuals.SetActive(true);
                stand = standPoint.position;
                Vector3 toTable = map.position - stand;
                toTable.y = 0f;
                yaw = toTable.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toTable).eulerAngles.y : 0f;
                pitch = 28f;
            }
            godTime = 0f;
            snapLatch = false;
            pollTimer = 0f;

            moveAction.Enable();
            turnAction.Enable();
            skipAction.Enable();
            previewAction.Enable();

            Active = true;
            ViewScale = viewScale;
            BuildHint();
            ApplyView();
            return true;
        }

        // Hands and controllers would be as big as the giant: switch them off while it lasts.
        private void HideHands()
        {
            if (scooter == null) return;
            foreach (Transform anchor in new[] { scooter.LeftHandAnchor, scooter.RightHandAnchor })
            {
                if (anchor == null) continue;
                foreach (var r in anchor.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled) continue;
                    r.enabled = false;
                    hiddenHands.Add(r);
                }
            }
        }

        // Where the giant stands: in the middle of the course, on the ground, facing the start line.
        private bool PrepareGiant(out Vector3 position, out Vector3 lookAt)
        {
            position = lookAt = Vector3.zero;
            var track = RaceTrack.Instance;
            if (track == null || !track.IsReady) return false;

            float lap = track.LapLength;
            Vector3 first = track.PositionAt(0f);
            courseBounds = new Bounds(first, Vector3.zero);
            const int samples = 80;
            for (int i = 1; i < samples; i++)
                courseBounds.Encapsulate(track.PositionAt(lap * i / samples));

            groundY = courseBounds.min.y;
            position = new Vector3(courseBounds.center.x, groundY, courseBounds.center.z);
            lookAt = track.StartPosition;
            return true;
        }

        private Transform ResolveRig()
        {
            if (scooter && scooter.RiderRig) return scooter.RiderRig;
            // A headset without the scooter's own rig: the camera's parent carries the tracking.
            if (UnityEngine.XR.XRSettings.isDeviceActive && cam.transform.parent != null) return cam.transform.parent;
            return cam.transform;
        }

        private void UpdateGod()
        {
            var me = RaceProgress.Local;
            if (me == null || (!forced && (!me.Finished || !StillRacing())))
            {
                StartCoroutine(Leave());
                return;
            }

            godTime += Time.unscaledDeltaTime;
            if (previewAction.WasPressedThisFrame())
            {
                if (dronePreview)
                {
                    Destroy(dronePreview.gameObject);
                    dronePreview = null;
                    Debug.Log("[Overlook] Drone preview closed.");
                }
                else
                {
                    dronePreview = GodDrone.CreatePreview(CharacterSelection.Index, FusionColor());
                    Debug.Log("[Overlook] Showing your drone.");
                }
            }
            if (godTime > 3f && skipAction.WasPressedThisFrame())
            {
                StartCoroutine(Leave());
                return;
            }

            // Solo bots keep racing until they finish; don't wait for one that's stuck.
            var session = RaceSession.Current;
            if (!forced && session != null && !session.IsNetworked && godTime > soloWatchSeconds)
            {
                StartCoroutine(Leave());
                return;
            }

            pollTimer -= Time.unscaledDeltaTime;
            if (pollTimer <= 0f)
            {
                pollTimer = 0.1f;
                PollStandings();
            }
            UpdateMinis(Time.unscaledDeltaTime);
            UpdateHint();
        }

        private IEnumerator Leave()
        {
            if (state == State.Leaving) yield break;
            state = State.Leaving;
            yield return Fade(1f);

            DestroyMinis();
            if (hint) Destroy(hint.gameObject);
            visuals.SetActive(false);
            moveAction.Disable();
            turnAction.Disable();
            skipAction.Disable();
            previewAction.Disable();
            if (dronePreview) Destroy(dronePreview.gameObject);

            // Hand everything back in the order that keeps the third-person camera's saved pose correct.
            if (rig) { rig.localPosition = savedLocalPosition; rig.localRotation = savedLocalRotation; rig.localScale = savedLocalScale; }
            foreach (var r in hiddenHands) if (r) r.enabled = true;
            hiddenHands.Clear();
            ViewScale = 1f;
            viewScale = 1f;
            giantNow = false;
            if (scooter && scooterWasEnabled) scooter.enabled = true;
            Active = false;
            ThirdPersonView.Suspended = false;
            HoldResults = false;
            forced = false;
            state = State.Idle;

            yield return null;
            yield return Fade(0f);
        }

        // ------------------------------------------------------------------ walking

        private void LateUpdate()
        {
            if (!Active) return;
            if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
            if (cam == null || rig == null) return;
            if (state == State.God) Walk(Time.unscaledDeltaTime);
            ApplyView();
        }

        private void Walk(float dt)
        {
            bool headset = rig != cam.transform;
            Vector2 move = moveAction.ReadValue<Vector2>();
            Vector2 turn = turnAction.ReadValue<Vector2>();

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1f;
                if (keyboard.eKey.isPressed) yaw += 100f * dt;
                if (keyboard.qKey.isPressed) yaw -= 100f * dt;
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.15f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.15f, -80f, 80f);
            }

            // Snap turn (VR): flick the right stick once per turn.
            if (headset)
            {
                if (Mathf.Abs(turn.x) > 0.7f && !snapLatch) { yaw += Mathf.Sign(turn.x) * snapTurnDegrees; snapLatch = true; }
                else if (Mathf.Abs(turn.x) < 0.3f) snapLatch = false;
            }

            if (move.sqrMagnitude > 1f) move.Normalize();
            float heading = headset ? cam.transform.eulerAngles.y : yaw;
            Vector3 direction = Quaternion.Euler(0f, heading, 0f) * new Vector3(move.x, 0f, move.y);
            stand += direction * ((giantNow ? viewScale * giantWalkSpeed : walkSpeed) * dt);
            stand = Clamp(stand);
        }

        // Stay on the platform and out of the table (both measured in the visuals' space).
        private Vector3 Clamp(Vector3 world)
        {
            if (giantNow)
            {
                float roam = giantRoam;
                world.x = Mathf.Clamp(world.x, courseBounds.min.x - roam, courseBounds.max.x + roam);
                world.z = Mathf.Clamp(world.z, courseBounds.min.z - roam, courseBounds.max.z + roam);
                world.y = groundY;
                return world;
            }
            Transform space = visuals.transform;
            Vector3 p = space.InverseTransformPoint(world);
            p.x = Mathf.Clamp(p.x, -deckHalfSize.x + 0.3f, deckHalfSize.x - 0.3f);
            p.z = Mathf.Clamp(p.z, -deckHalfSize.y + 0.3f, deckHalfSize.y - 0.3f);

            const float margin = 0.3f;
            float hx = tableHalfSize.x + margin, hz = tableHalfSize.y + margin;
            if (Mathf.Abs(p.x) < hx && Mathf.Abs(p.z) < hz)
            {
                float dx = hx - Mathf.Abs(p.x), dz = hz - Mathf.Abs(p.z);
                if (dx < dz) p.x = (p.x >= 0f ? 1f : -1f) * hx;
                else p.z = (p.z >= 0f ? 1f : -1f) * hz;
            }
            p.y = 0f;
            return space.TransformPoint(p);
        }

        private void ApplyView()
        {
            float k = viewScale;
            float floorY = giantNow ? groundY : visuals.transform.position.y;
            if (rig == cam.transform)
            {
                // No headset: the camera itself (a giant just floats up high).
                cam.transform.SetPositionAndRotation(new Vector3(stand.x, floorY + eyeHeight * k, stand.z), Quaternion.Euler(pitch, yaw, 0f));
                return;
            }

            if (giantNow)
            {
                // Scaling the head-and-hands rig makes the whole world look small (and the hands huge). The headset's own
                // movement is scaled up with it, so cancel the sideways part: leaning shouldn't fling you across the course.
                Vector3 local = cam.transform.parent == rig ? cam.transform.localPosition : rig.InverseTransformPoint(cam.transform.position);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                Vector3 sideways = turn * new Vector3(local.x, 0f, local.z) * k;
                rig.localScale = Vector3.one * k;
                rig.SetPositionAndRotation(new Vector3(stand.x - sideways.x, floorY + (eyeHeight - local.y) * k, stand.z - sideways.z), turn);
                return;
            }

            // Headset: move the head-and-hands rig so the player stands at 'stand'. Their own head tracking still applies
            // on top, so they can lean over the table.
            Vector3 headInRig = cam.transform.parent == rig ? cam.transform.localPosition : rig.InverseTransformPoint(cam.transform.position);
            rig.SetPositionAndRotation(new Vector3(stand.x, floorY + eyeHeight - headInRig.y, stand.z), Quaternion.Euler(0f, yaw, 0f));
        }

        // ------------------------------------------------------------------ the little racers

        private float RacerWorldScale => BaseRacerScale * map.lossyScale.x * racerMagnify;

        private void PollStandings()
        {
            var session = RaceSession.Current;
            if (session == null || map == null) return;
            session.GetStandings(standings);
            foreach (var m in minis) m.Seen = false;

            foreach (var s in standings)
            {
                if (giantNow) { PollGiantTag(s); continue; }
                string key = (s.IsBot ? "B:" : s.IsLocal ? "L:" : "P:") + s.DisplayName;
                Mini mini = minis.Find(m => m.Key == key);
                if (mini == null)
                {
                    mini = new Mini { Key = key };
                    var root = new GameObject("Mini Racer " + s.DisplayName);
                    root.transform.SetParent(visuals.transform, false);
                    mini.Root = root.transform;
                    mini.Label = MakeLabel();
                    minis.Add(mini);
                }
                mini.Seen = true;

                Outfit(s, out int character, out int skin);
                if (character != mini.Character || skin != mini.Skin) Dress(mini, character, skin, s.Color);

                mini.PreviousTarget = mini.Target;
                Vector3 local = s.WorldPosition + worldToMap + Vector3.up * 0.15f;
                mini.Target = map.TransformPoint(local);
                if (!mini.HasPosition)
                {
                    mini.Position = mini.PreviousTarget = mini.Target;
                    mini.HasPosition = true;
                }
                else
                {
                    Vector3 step = mini.Target - mini.PreviousTarget;
                    step.y = 0f;
                    if (step.sqrMagnitude > 1e-8f)
                        mini.Rotation = Quaternion.LookRotation(step.normalized, Vector3.up);
                }

                mini.Label.text = RaceFormat.Ordinal(s.Position) + "  " + s.DisplayName + (s.Finished ? "  FIN" : "");
                mini.Label.color = s.Color;
            }

            for (int i = minis.Count - 1; i >= 0; i--)
            {
                if (minis[i].Seen) continue;
                DestroyMini(minis[i]);
                minis.RemoveAt(i);
            }
        }

        // Giant mode: the real racers are right there, so each just gets a coloured beacon and a name tag floating over it.
        private void PollGiantTag(RaceStanding s)
        {
            string key = (s.IsBot ? "B:" : s.IsLocal ? "L:" : "P:") + s.DisplayName;
            Mini mini = minis.Find(m => m.Key == key);
            if (mini == null)
            {
                mini = new Mini { Key = key };
                var beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(beacon.GetComponent<Collider>());
                beacon.name = "Racer Beacon " + s.DisplayName;
                beacon.transform.SetParent(transform, false);
                var renderer = beacon.GetComponent<MeshRenderer>();
                var material = new Material(CharacterModel.Shared()) { name = "Racer Beacon" };
                material.SetColor("_Tint", s.Color);
                material.SetFloat("_Ambient", 0.9f);
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mini.Root = beacon.transform;
                mini.Label = MakeLabel();
                mini.Label.transform.SetParent(transform, false);
                minis.Add(mini);
            }
            mini.Seen = true;
            mini.Target = s.WorldPosition;
            if (!mini.HasPosition) { mini.Position = mini.Target; mini.HasPosition = true; }
            mini.Label.text = RaceFormat.Ordinal(s.Position) + "  " + s.DisplayName + (s.Finished ? "  FIN" : "");
            mini.Label.color = s.Color;
        }

        // Which character and scooter skin a standing wears.
        private static void Outfit(RaceStanding s, out int character, out int skin)
        {
            if (s.IsBot) { character = CharacterSelection.GuardIndex; skin = ScooterSkins.SecurityIndex; return; }
            if (s.IsLocal) { character = CharacterSelection.Index; skin = ScooterSkins.Index; return; }
            character = 0; skin = 0;
            foreach (var r in NetworkRacer.All)
            {
                if (!r || !r.IsLive || r.HasStateAuthority || r.GetComponent<FusionNetworkPlayer>()) continue;
                if (FusionNetworkPlayer.ColorForPlayer(r.Player) != s.Color) continue;
                character = CharacterSelection.Wrap(r.CharacterIndex);
                skin = ScooterSkins.Wrap(r.SkinIndex);
                return;
            }
        }

        private void Dress(Mini mini, int character, int skin, Color color)
        {
            mini.Character = character;
            mini.Skin = skin;
            for (int i = mini.Root.childCount - 1; i >= 0; i--) Destroy(mini.Root.GetChild(i).gameObject);

            var lean = new GameObject("Lean").transform;
            lean.SetParent(mini.Root, false);

            var scooterObject = new GameObject("Scooter");
            scooterObject.transform.SetParent(lean, false);
            if (!scooterMeshes.TryGetValue(skin, out Mesh mesh) || mesh == null)
                scooterMeshes[skin] = mesh = ScooterPreview.Build(skin);
            scooterObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = scooterObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CharacterModel.Shared();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var model = CharacterModel.Create(lean, character, null, new Vector3(0f, 1.7f, 0f));
            model.AddMarker(color);
            foreach (var r in lean.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            mini.Root.localScale = Vector3.one * RacerWorldScale;
        }

        // A black outline so the text reads against the sky. TextMeshPro throws if the text has no font material yet
        // (it happens when its default font did not load), so give it one first and never let a missing outline break the view.
        private static void Outline(TMP_Text text)
        {
            try
            {
                if (text.font == null) text.font = TMP_Settings.defaultFontAsset;
                if (text.font == null) return;
                if (text.fontSharedMaterial == null) text.fontSharedMaterial = text.font.material;
                if (text.fontSharedMaterial == null) return;
                text.outlineWidth = 0.25f;
                text.outlineColor = new Color32(0, 0, 0, 255);
            }
            catch (System.Exception) { /* plain text is fine */ }
        }

        private TextMeshPro MakeLabel()
        {
            var go = new GameObject("Racer Tag");
            go.transform.SetParent(visuals.transform, false);
            var text = go.AddComponent<TextMeshPro>();
            ProjectFonts.Apply(text, ProjectFonts.Body);    // racer names, as on the results board
            text.fontSize = 1.1f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            Outline(text);
            text.rectTransform.sizeDelta = new Vector2(4f, 0.5f);
            return text;
        }

        private void UpdateMinis(float dt)
        {
            if (cam == null) return;
            float follow = 1f - Mathf.Exp(-12f * dt);
            if (giantNow)
            {
                float k = viewScale;
                foreach (var m in minis)
                {
                    if (!m.HasPosition) continue;
                    m.Position = Vector3.Lerp(m.Position, m.Target, follow);
                    m.Root.position = m.Position + Vector3.up * 3.2f;
                    m.Root.localScale = Vector3.one * (0.9f * k * 0.1f);
                    Vector3 tagPosition = m.Position + Vector3.up * (3.2f + 0.2f * k);
                    m.Label.transform.position = tagPosition;
                    m.Label.transform.localScale = Vector3.one * (k * 1.5f);
                    Vector3 toward = tagPosition - cam.transform.position;
                    if (toward.sqrMagnitude > 1e-6f) m.Label.transform.rotation = Quaternion.LookRotation(toward, Vector3.up);
                }
                return;
            }

            float scale = RacerWorldScale;
            foreach (var m in minis)
            {
                if (!m.HasPosition) continue;
                m.Position = Vector3.Lerp(m.Position, m.Target, follow);
                m.Root.SetPositionAndRotation(m.Position, Quaternion.Slerp(m.Root.rotation, m.Rotation, 1f - Mathf.Exp(-8f * dt)));
                m.Root.localScale = Vector3.one * scale;

                Vector3 tag = m.Position + Vector3.up * (scale * 2.7f);
                m.Label.transform.position = tag;
                Vector3 away = tag - cam.transform.position;
                if (away.sqrMagnitude > 1e-6f) m.Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }
        }

        private void DestroyMini(Mini m)
        {
            if (m.Root) Destroy(m.Root.gameObject);
            if (m.Label) Destroy(m.Label.gameObject);
        }

        private void DestroyMinis()
        {
            foreach (var m in minis) DestroyMini(m);
            minis.Clear();
        }

        // ------------------------------------------------------------------ the sign in front of you

        private void BuildHint()
        {
            var go = new GameObject("Overlook Hint");
            go.transform.SetParent(transform, false);
            // Title in Anton and gold, like the results board's FINAL STANDINGS; the lines under it in Poppins.
            hint = go.AddComponent<TextMeshPro>();
            ProjectFonts.Apply(hint, ProjectFonts.Display);
            hint.fontSize = 2f;
            hint.characterSpacing = 4f;
            hint.alignment = TextAlignmentOptions.Center;
            hint.color = new Color32(0xFF, 0xC7, 0x2C, 0xFF);
            Outline(hint);
            // (3D text: font size 1 is about 0.1 m, so the title is ~0.3 m tall and the two lines under it ~0.4 m)
            hint.rectTransform.sizeDelta = new Vector2(7f, 0.4f);
            hint.rectTransform.localPosition = new Vector3(0f, 0.26f, 0f);
            hint.text = forced ? "GOD VIEW (test key: K leaves)" : "YOU FINISHED!";

            var bodyGo = new GameObject("Overlook Hint Lines");
            bodyGo.transform.SetParent(go.transform, false);
            hintBody = bodyGo.AddComponent<TextMeshPro>();
            ProjectFonts.Apply(hintBody, ProjectFonts.Body);
            hintBody.fontSize = 1.3f;
            hintBody.alignment = TextAlignmentOptions.Center;
            hintBody.color = Color.white;
            Outline(hintBody);
            hintBody.rectTransform.sizeDelta = new Vector2(7f, 0.6f);
            hintBody.rectTransform.localPosition = new Vector3(0f, -0.38f, 0f);   // relative to the title, so 0.12 m below the sign's centre
            bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
            hintBody.text = (giantNow ? "You're a giant now. Watch the race below.\n" : "Watch the rest of the race from up here.\n") +
                            (headset ? "Left stick: walk   Right stick: turn   Y or B: skip   A or X: see your drone"
                                     : "W A S D: walk   Q / E or right mouse: turn   Space: skip   P: see your drone");

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            go.transform.localScale = Vector3.one * viewScale;
            go.transform.position = stand + forward * (1.4f * viewScale) + Vector3.up * (1.5f * viewScale);
            go.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        // Our own player colour, the same one the other players see on our drone.
        private static Color FusionColor()
        {
            var racer = NetworkRacer.LocalRacer;
            return racer && racer.IsLive ? FusionNetworkPlayer.ColorForPlayer(racer.Player) : new Color(0.95f, 0.75f, 0.2f);
        }

        private void UpdateHint()
        {
            if (!hint) return;
            float alpha = Mathf.Clamp01((14f - godTime) / 3f);
            hint.alpha = alpha;
            if (hintBody) hintBody.alpha = alpha;
            if (alpha <= 0f) { Destroy(hint.gameObject); hint = null; hintBody = null; }
        }

        // ------------------------------------------------------------------ fade to black

        private void EnsureFade()
        {
            Camera eyes = Camera.main;
            if (eyes == null) return;
            if (fadeMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                fadeMaterial = new Material(shader) { name = "Overlook Fade", renderQueue = 4000 };
            }
            if (fadeQuad != null && fadeQuad.transform.parent == eyes.transform) return;
            if (fadeQuad) Destroy(fadeQuad.gameObject);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "Overlook Fade";
            quad.transform.SetParent(eyes.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, Mathf.Max(0.1f, eyes.nearClipPlane + 0.05f));
            quad.transform.localScale = Vector3.one * 4f;
            fadeQuad = quad.GetComponent<Renderer>();
            fadeQuad.sharedMaterial = fadeMaterial;
            fadeQuad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fadeQuad.receiveShadows = false;
        }

        private void SetFade(float alpha)
        {
            fadeAlpha = alpha;
            if (fadeQuad == null || fadeMaterial == null) return;
            fadeMaterial.color = new Color(0f, 0f, 0f, alpha);
            fadeQuad.enabled = alpha > 0.001f;
        }

        private IEnumerator Fade(float target)
        {
            EnsureFade();
            if (fadeQuad == null) { fadeAlpha = target; yield break; }
            float from = fadeAlpha;
            for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(from, target, t / fadeSeconds));
                yield return null;
            }
            SetFade(target);
        }
    }
}
