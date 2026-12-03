using System.Collections;
using System.Collections.Generic;
using CommodoreCircuit.Race;
using UnityEngine;
using UnityEngine.Events;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Moves a hazard along its waypoints with a telegraph ("tell") before each run.
    ///
    /// Prefab layout (made by the prefab builder):
    ///   Squirrel            &lt;- PathMover (stays put; drag it into the scene)
    ///     Waypoint_0..N     &lt;- move these in the scene to lay out the path
    ///     Mover             &lt;- Rigidbody, trigger collider, Hazard, animator, model
    ///
    /// Waypoints are children of THIS object (not of Mover), so they stay fixed
    /// while the Mover travels.
    ///
    /// Run styles:
    ///   Steady        - one run end to end at Speed (golf cart, freshman, frisbee).
    ///   Erratic       - dashes at random speeds, stops mid-road, sometimes turns back and
    ///                   goes home, and doesn't just alternate sides (squirrel).
    ///   DropAndBounce - falls in from above during the tell, bounces as it lands and keeps
    ///                   hopping as it rolls; steady speed each run, picked per lap, so a given
    ///                   pipe on a given lap is the same speed every race (construction pipe).
    /// The random picks are seeded from where the hazard sits, so they don't change when
    /// the scene is reloaded.
    /// </summary>
    public class PathMover : MonoBehaviour
    {
        public enum Activation { Proximity, Interval, Continuous, Manual }
        public enum EndBehavior { PingPong, ResetToStart, Loop }
        public enum MoveState { Idle, Tell, Moving, Cooldown }
        public enum RunStyle { Steady, Erratic, DropAndBounce }

        [Header("Parts")]
        public Transform mover;
        public Transform[] waypoints;

        [Header("When it moves")]
        public Activation activation = Activation.Proximity;
        [Tooltip("Proximity: a racer within this many metres starts a run.")]
        public float triggerRadius = 18f;
        [Tooltip("Interval: seconds between runs.")]
        public float interval = 5f;
        [Tooltip("Pause after each run before it can trigger again.")]
        public float cooldown = 2f;

        [Header("Telegraph (VR readability: always give 0.5-1 s)")]
        public float tellDuration = 0.6f;
        public AudioSource tellAudio;

        [Header("How it moves")]
        public float speed = 6f;
        public EndBehavior endBehavior = EndBehavior.PingPong;
        [Tooltip("Parabolic arc height over a run (frisbee). Keep the peak below face height.")]
        public float arcHeight = 0f;
        [Tooltip("Side-to-side wander amplitude in metres (lost freshman).")]
        public float zigzagAmplitude = 0f;
        public float zigzagFrequency = 0.3f;
        public bool faceDirection = true;
        public float turnSpeed = 720f;

        [Header("Run style")]
        public RunStyle style = RunStyle.Steady;
        [Tooltip("Erratic: speed of each dash, picked at random (m/s).")]
        public Vector2 dashSpeed = new Vector2(3.5f, 9f);
        [Tooltip("Erratic: how many times it stops mid-run (min, max).")]
        public Vector2Int stops = new Vector2Int(0, 2);
        [Tooltip("Erratic: seconds each stop lasts (min, max). It flicks its tail meanwhile.")]
        public Vector2 stopSeconds = new Vector2(0.25f, 0.9f);
        [Tooltip("Erratic: chance a run is a fake-out: out into the road, stop, back the way it came.")]
        [Range(0f, 1f)] public float fakeOutChance = 0.3f;
        [Tooltip("DropAndBounce: run speed (m/s), one pick per lap and steady through the run.")]
        public Vector2 lapSpeed = new Vector2(2.5f, 6f);
        [Tooltip("DropAndBounce: how high it hangs during the tell before it drops (m).")]
        public float dropHeight = 3.5f;
        public float gravity = 20f;
        [Tooltip("DropAndBounce: fraction of its fall speed kept on each bounce.")]
        [Range(0f, 0.9f)] public float bounciness = 0.45f;
        [Tooltip("DropAndBounce: height of the little hops as it rolls (m).")]
        public float rollHop = 0.14f;
        [Tooltip("DropAndBounce: metres rolled between hops.")]
        public float rollHopSpacing = 1.6f;

        [Header("Rolling / spinning parts (optional)")]
        [Tooltip("Rotated around the mover's right axis by distance / radius (construction pipe).")]
        public Transform roller;
        public float rollRadius = 0.467f;
        [Tooltip("Spun around its own up axis while moving (frisbee).")]
        public Transform spinner;
        public float spinnerSpeed = 900f;
        [Tooltip("Cleared and switched on for each run, off between runs (so resets don't streak).")]
        public TrailRenderer trail;

        [Header("Events")]
        public UnityEvent onTell = new UnityEvent();
        public UnityEvent onRunStart = new UnityEvent();
        public UnityEvent onRunEnd = new UnityEvent();

        public MoveState State { get; private set; } = MoveState.Idle;
        /// <summary>While true, a run in progress holds still (e.g. a freshman lying on the ground).</summary>
        public bool Paused { get; set; }
        /// <summary>0..1 progress of the current run.</summary>
        public float RunProgress { get; private set; }
        public float CurrentSpeed { get; private set; }

        bool forward = true;
        float nextInterval;
        bool manualTrigger;
        float rollAngle;
        Quaternion rollerBase = Quaternion.identity;
        System.Random rng;
        int seed;
        Renderer[] renderers;

        // Drives the zigzag; stops while paused so it doesn't jump on resume.
        float wanderClock;

        public void Trigger() => manualTrigger = true;

        void Update()
        {
            if (!Paused) wanderClock += Time.deltaTime;
        }

        void Reset()
        {
            var m = transform.Find("Mover");
            if (m != null) mover = m;
        }

        void OnEnable()
        {
            if (mover == null || waypoints == null || waypoints.Length < 2)
            {
                Debug.LogWarning($"{name}: PathMover needs a mover and at least 2 waypoints.", this);
                enabled = false;
                return;
            }
            if (roller != null) rollerBase = roller.localRotation;
            if (trail != null) trail.emitting = false;
            // Seeded from where it sits: the same hazard makes the same picks every race.
            Vector3 at = waypoints[0].position;
            seed = Mathf.RoundToInt(at.x * 4f) * 73856093 ^ Mathf.RoundToInt(at.z * 4f) * 19349663;
            rng = new System.Random(seed);
            renderers = mover.GetComponentsInChildren<Renderer>(true);
            PlaceAt(0f, true);
            // A dropping pipe isn't there until it drops.
            if (style == RunStyle.DropAndBounce) SetVisible(false);
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            nextInterval = Time.time + interval;
            while (true)
            {
                // Wait for activation.
                State = MoveState.Idle;
                CurrentSpeed = 0f;
                while (!ShouldStart()) yield return null;
                manualTrigger = false;

                bool drop = style == RunStyle.DropAndBounce;
                if (drop)
                {
                    // Appears up high at the road edge and sways there for the tell.
                    SetVisible(true);
                    PlaceAt(0f, true, dropHeight);
                }
                if (tellDuration > 0f)
                {
                    State = MoveState.Tell;
                    onTell.Invoke();
                    if (tellAudio != null) tellAudio.Play();
                    for (float t = 0f; t < tellDuration; t += Time.deltaTime)
                    {
                        if (drop) PlaceAt(0f, true, dropHeight + Mathf.Sin(t * 18f) * 0.05f);
                        yield return null;
                    }
                }

                State = MoveState.Moving;
                if (trail != null) { trail.Clear(); trail.emitting = true; }
                onRunStart.Invoke();
                if (style == RunStyle.Erratic) yield return ErraticRun();
                else yield return SteadyRun(drop);
                if (trail != null) trail.emitting = false;
                onRunEnd.Invoke();

                // An erratic run has already picked where it ended up.
                if (style != RunStyle.Erratic && endBehavior == EndBehavior.PingPong) forward = !forward;
                State = MoveState.Cooldown;
                CurrentSpeed = 0f;
                if (cooldown > 0f) yield return new WaitForSeconds(cooldown);
                if (style != RunStyle.Erratic && endBehavior != EndBehavior.PingPong) PlaceAt(0f, true);  // ResetToStart / Loop
                if (drop) SetVisible(false);
                nextInterval = Time.time + interval;
            }
        }

        // End to end at one speed. Dropping: falls from dropHeight, bounces down to the road,
        // then keeps hopping as it rolls.
        IEnumerator SteadyRun(bool drop)
        {
            float length = PathLength();
            float runSpeed = drop ? LapSpeed() : speed;
            float d = 0f, height = drop ? dropHeight : 0f, fall = 0f;
            bool landed = !drop;
            CurrentSpeed = runSpeed;
            while (d < length)
            {
                if (Paused) { yield return null; continue; }
                float dt = Time.deltaTime;
                float step = runSpeed * dt;
                d = Mathf.Min(length, d + step);
                RunProgress = d / length;

                float lift = 0f;
                if (drop)
                {
                    if (!landed)
                    {
                        fall -= gravity * dt;
                        height += fall * dt;
                        if (height <= 0f)
                        {
                            height = 0f;
                            fall = -fall * bounciness;
                            if (fall < 1.2f) landed = true;   // too small to see: just roll
                        }
                    }
                    lift = landed
                        ? rollHop * Mathf.Abs(Mathf.Sin(d / Mathf.Max(0.1f, rollHopSpacing) * Mathf.PI))
                        : height;
                }
                PlaceAt(RunProgress, false, lift);
                Roll(step);
                if (spinner != null) spinner.Rotate(Vector3.up, spinnerSpeed * dt, Space.Self);
                yield return null;
            }
        }

        // Dashes at random speeds between random stops. Usually ends on the far side, but a
        // fake-out runs into the road, stops and goes back. Either way the next run starts from
        // wherever it ended, so you can't learn which side it comes from.
        IEnumerator ErraticRun()
        {
            float length = PathLength();
            float u = forward ? 0f : 1f;
            bool fakeOut = rng.NextDouble() < fakeOutChance;
            float home = u, goal = fakeOut ? u : 1f - u;

            var legs = new List<float>();
            if (fakeOut)
            {
                float reach = Range(0.25f, 0.65f);
                legs.Add(Mathf.Abs(home - reach));
            }
            else
            {
                int count = rng.Next(stops.x, stops.y + 1);
                var cuts = new List<float>();
                for (int i = 0; i < count; i++) cuts.Add(Range(0.15f, 0.85f));
                cuts.Sort();
                foreach (float c in cuts) legs.Add(home < 0.5f ? c : 1f - c);
            }
            legs.Add(goal);

            for (int i = 0; i < legs.Count; i++)
            {
                float target = legs[i];
                float dashSpeedNow = Range(dashSpeed.x, dashSpeed.y);
                bool towardEnd = target > u;
                State = MoveState.Moving;
                CurrentSpeed = dashSpeedNow;
                while (!Mathf.Approximately(u, target))
                {
                    if (Paused) { yield return null; continue; }
                    u = Mathf.MoveTowards(u, target, dashSpeedNow * Time.deltaTime / length);
                    RunProgress = forward ? u : 1f - u;
                    PlaceAtU(u, towardEnd, 0f, false);
                    yield return null;
                }
                if (i == legs.Count - 1) break;

                // Freeze mid-road, tail going (the animator flicks it in the Tell state).
                State = MoveState.Tell;
                CurrentSpeed = 0f;
                yield return new WaitForSeconds(Range(stopSeconds.x, stopSeconds.y));
            }
            forward = goal < 0.5f;
        }

        // Same pick for a given pipe on a given lap, every race.
        float LapSpeed()
        {
            int lap = RaceProgress.Local ? RaceProgress.Local.CompletedLaps : 0;
            var lapRng = new System.Random(seed * 31 + lap * 7919);
            return Mathf.Lerp(lapSpeed.x, lapSpeed.y, (float)lapRng.NextDouble());
        }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        void Roll(float step)
        {
            if (roller == null || rollRadius <= 0f) return;
            rollAngle += step / rollRadius * Mathf.Rad2Deg;
            roller.localRotation = Quaternion.Euler(rollAngle, 0f, 0f) * rollerBase;  // parent-space X = pipe axis
        }

        void SetVisible(bool visible)
        {
            if (renderers == null) return;
            foreach (var r in renderers) if (r) r.enabled = visible;
        }

        bool ShouldStart()
        {
            switch (activation)
            {
                case Activation.Continuous: return true;
                case Activation.Manual: return manualTrigger;
                case Activation.Interval: return Time.time >= nextInterval || manualTrigger;
                default: return manualTrigger || RacerWithin(triggerRadius);
            }
        }

        bool RacerWithin(float radius)
        {
            float r2 = radius * radius;
            Vector3 c = mover.position;
            foreach (var racer in RacerEffects.All)
                if ((racer.transform.position - c).sqrMagnitude < r2) return true;
            // Fallback when the team's racer doesn't use RacerEffects: the VR camera.
            if (RacerEffects.All.Count == 0 && Camera.main != null)
                return (Camera.main.transform.position - c).sqrMagnitude < r2;
            return false;
        }

        float PathLength()
        {
            float total = 0f;
            for (int i = 1; i < waypoints.Length; i++)
                total += Vector3.Distance(waypoints[i - 1].position, waypoints[i].position);
            return Mathf.Max(total, 0.01f);
        }

        /// <summary>Place the mover at progress t (0..1) of the current run direction, lift metres up.</summary>
        void PlaceAt(float t, bool snapRotation, float lift = 0f)
        {
            if (arcHeight > 0f) lift += 4f * arcHeight * t * (1f - t);
            PlaceAtU(forward ? t : 1f - t, forward, lift, snapRotation);
        }

        /// <summary>Place the mover at u (0 = first waypoint, 1 = last), facing toward the last one or back.</summary>
        void PlaceAtU(float u, bool towardEnd, float lift, bool snapRotation)
        {
            float target = u * PathLength();
            int seg = 1;
            float acc = 0f;
            Vector3 a = waypoints[0].position, b = waypoints[1].position;
            for (; seg < waypoints.Length; seg++)
            {
                a = waypoints[seg - 1].position;
                b = waypoints[seg].position;
                float len = Vector3.Distance(a, b);
                if (acc + len >= target || seg == waypoints.Length - 1)
                {
                    float k = len > 1e-5f ? Mathf.Clamp01((target - acc) / len) : 0f;
                    Vector3 pos = Vector3.Lerp(a, b, k);
                    Vector3 dir = towardEnd ? b - a : a - b;
                    dir.y = 0f;
                    if (zigzagAmplitude > 0f && dir.sqrMagnitude > 1e-6f)
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, dir.normalized);
                        pos += side * (Mathf.Sin(wanderClock * zigzagFrequency * Mathf.PI * 2f) * zigzagAmplitude);
                    }
                    mover.position = pos + Vector3.up * lift;

                    if (faceDirection && dir.sqrMagnitude > 1e-6f)
                    {
                        var want = Quaternion.LookRotation(dir.normalized, Vector3.up);
                        mover.rotation = snapRotation
                            ? want
                            : Quaternion.RotateTowards(mover.rotation, want, turnSpeed * Time.deltaTime);
                    }
                    return;
                }
                acc += len;
            }
        }

        void OnDrawGizmos()
        {
            if (waypoints == null) return;
            Gizmos.color = new Color(1f, 0.78f, 0.17f);
            for (int i = 1; i < waypoints.Length; i++)
                if (waypoints[i - 1] != null && waypoints[i] != null)
                    Gizmos.DrawLine(waypoints[i - 1].position, waypoints[i].position);
            if (activation == Activation.Proximity)
            {
                Gizmos.color = new Color(1f, 0.19f, 0.19f, 0.25f);
                Gizmos.DrawWireSphere(mover != null ? mover.position : transform.position, triggerRadius);
            }
        }
    }
}
