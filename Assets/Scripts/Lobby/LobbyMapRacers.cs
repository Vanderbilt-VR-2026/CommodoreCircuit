using System.Collections.Generic;
using CommodoreCircuit.Scooter;
using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// Little racers driving laps round the model of the race map on the lobby table.
    ///
    /// One of them is YOU: it wears whatever character and scooter you've picked on the whiteboard, and changes
    /// when you pick something else. The others are a campus-security guard on the patrol segway and a couple of
    /// campus characters. They are only decoration (nothing is networked or simulated), so each client runs its own.
    ///
    /// CommodoreCircuit > Lobby > Build Track Map On Table adds this to "Lobby Track Map" and fills in
    /// <see cref="path"/> from the race track's centreline.
    /// </summary>
    public class LobbyMapRacers : MonoBehaviour
    {
        [Tooltip("The scaled 'Map' object. The path is in its local space (the original map's metres).")]
        public Transform map;
        [Tooltip("The track's centreline as a closed loop, starting at the start line, in the Map's local space.")]
        public Vector3[] path;
        [Tooltip("Average half road width, in the original map's metres.")]
        public float halfWidth = 4f;
        [Tooltip("Size of a racer on the table: 1 = full size, 0.012 = about 2 cm tall.")]
        public float racerScale = 0.012f;
        [Tooltip("Seconds for one lap.")]
        public float lapSeconds = 24f;
        [Tooltip("Racers stop updating when nobody is this close to the table (metres).")]
        public float activeDistance = 14f;

        private class Racer
        {
            public bool IsPlayer;
            public int Character, Skin;
            public float Lane, Speed, Phase, Distance;
            public Transform Root, Lean;
            public Mesh ScooterMesh;
            public float Roll;
        }

        private readonly List<Racer> racers = new List<Racer>();
        private float[] cumulative;
        private float length;

        private void Start()
        {
            if (!map || path == null || path.Length < 3) { enabled = false; return; }

            cumulative = new float[path.Length + 1];
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 a = path[i], b = path[(i + 1) % path.Length];
                cumulative[i + 1] = cumulative[i] + new Vector2(b.x - a.x, b.z - a.z).magnitude;
            }
            length = cumulative[path.Length];

            // 'startBack' is metres behind the start line (original map metres), so they begin on a grid.
            Add(true, 0, 0, -0.45f, 1.00f, 0f, 0f);
            Add(false, CharacterSelection.GuardIndex, ScooterSkins.SecurityIndex, 0.45f, 1.03f, 1.7f, 11f);
            Add(false, 4, 3, -0.45f, 0.97f, 3.1f, 22f);
            Add(false, 5, 2, 0.45f, 1.0f, 4.6f, 33f);

            CharacterSelection.Changed += RefreshPlayer;
            ScooterSkins.Changed += RefreshPlayer;
            RefreshPlayer();
        }

        private void OnDestroy()
        {
            CharacterSelection.Changed -= RefreshPlayer;
            ScooterSkins.Changed -= RefreshPlayer;
            foreach (var r in racers) if (r.ScooterMesh) Destroy(r.ScooterMesh);
        }

        private void Add(bool player, int character, int skin, float lane, float speed, float phase, float startBack)
        {
            var racer = new Racer
            {
                IsPlayer = player, Character = character, Skin = skin, Lane = lane, Speed = speed, Phase = phase,
                Distance = Mathf.Repeat(-startBack, length),
            };
            var root = new GameObject(player ? "Mini Racer (You)" : "Mini Racer");
            root.transform.SetParent(transform, false);
            root.transform.localScale = Vector3.one * racerScale;
            racer.Root = root.transform;
            racers.Add(racer);
            Build(racer);
            Place(racer, 0f);
        }

        private void RefreshPlayer()
        {
            foreach (var r in racers)
            {
                if (!r.IsPlayer) continue;
                r.Character = CharacterSelection.Index;
                r.Skin = ScooterSkins.Index;
                Build(r);
            }
        }

        // The scooter and its rider, on a pivot that leans into corners.
        private void Build(Racer r)
        {
            if (r.Lean) Destroy(r.Lean.gameObject);
            if (r.ScooterMesh) Destroy(r.ScooterMesh);

            r.Lean = new GameObject("Lean").transform;
            r.Lean.SetParent(r.Root, false);

            var scooter = new GameObject("Scooter");
            scooter.transform.SetParent(r.Lean, false);
            r.ScooterMesh = ScooterPreview.Build(r.Skin);
            scooter.AddComponent<MeshFilter>().sharedMesh = r.ScooterMesh;
            var renderer = scooter.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CharacterModel.Shared();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            CharacterModel.Create(r.Lean, r.Character, null, new Vector3(0f, 1.7f, 0f));
        }

        private void Update()
        {
            Camera eyes = Camera.main;
            if (eyes && (eyes.transform.position - transform.position).sqrMagnitude > activeDistance * activeDistance) return;

            float metresPerSecond = length / Mathf.Max(5f, lapSeconds);
            foreach (var r in racers)
            {
                // A gentle surge and ease so they trade places now and then.
                float surge = 1f + 0.08f * Mathf.Sin(Time.time * 0.6f + r.Phase);
                r.Distance = Mathf.Repeat(r.Distance + metresPerSecond * r.Speed * surge * Time.deltaTime, length);
                Place(r, Time.deltaTime);
            }
        }

        // ------------------------------------------------------------------ path

        private Vector3 PathAt(float distance)
        {
            distance = Mathf.Repeat(distance, length);
            int lo = 0, hi = path.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (cumulative[mid] <= distance) lo = mid; else hi = mid - 1;
            }
            float seg = cumulative[lo + 1] - cumulative[lo];
            float t = seg > 1e-4f ? (distance - cumulative[lo]) / seg : 0f;
            return Vector3.Lerp(path[lo], path[(lo + 1) % path.Length], t);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // The point in the lane at 'distance', in the map's local space.
        private Vector3 LanePoint(float distance, float lane)
        {
            Vector3 p = PathAt(distance);
            Vector3 tangent = Flat(PathAt(distance + 1.5f) - p).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, tangent);
            return p + right * (lane * halfWidth);
        }

        private void Place(Racer r, float dt)
        {
            float lane = r.Lane + 0.08f * Mathf.Sin(Time.time * 0.8f + r.Phase * 2f);
            Vector3 here = LanePoint(r.Distance, lane);
            Vector3 ahead = LanePoint(r.Distance + 3f, lane);

            Vector3 worldHere = map.TransformPoint(here + Vector3.up * 0.15f);
            Vector3 forward = Flat(map.TransformPoint(ahead) - map.TransformPoint(here));
            r.Root.position = worldHere;
            if (forward.sqrMagnitude > 1e-10f) r.Root.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);

            // Lean into the bend (right turn = lean right).
            Vector3 t0 = Flat(PathAt(r.Distance + 2f) - PathAt(r.Distance));
            Vector3 t1 = Flat(PathAt(r.Distance + 9f) - PathAt(r.Distance + 7f));
            float turn = t0.sqrMagnitude > 1e-6f && t1.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(t0, t1, Vector3.up) : 0f;
            float target = Mathf.Clamp(-turn * 0.7f, -14f, 14f);
            r.Roll = dt > 0f ? Mathf.Lerp(r.Roll, target, 1f - Mathf.Exp(-6f * dt)) : target;
            if (r.Lean) r.Lean.localRotation = Quaternion.Euler(0f, 0f, r.Roll);
        }
    }
}
