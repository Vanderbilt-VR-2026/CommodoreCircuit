using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Lobby teaser: every few seconds a pack of scooters races past outside the classroom windows.
    /// Put it on an empty at (4.8, 0, -2), over the scooter path that LobbyOutdoorsBuilder lays
    /// just outside the window glass (x = 4.1). The lane runs along this object's local Z and ends behind the front
    /// and back walls, so riders appear and vanish out of sight.
    /// Riders have no colliders or physics; they're visual only.
    /// </summary>
    public class LobbyScooterPreview : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("Optional scooter model. Leave empty to build a simple Lemon-coloured scooter from primitives.")]
        public GameObject scooterPrefab;
        [Tooltip("Material the simple scooter and riders are built from (recoloured per part). Must be a URP material " +
                 "that's in the build: the primitives' own default material isn't drawn on Quest and shows pink.")]
        public Material partMaterial;
        public bool addRider = true;
        public Color[] riderColors =
        {
            new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.5f, 0.95f), new Color(0.2f, 0.8f, 0.35f),
            new Color(0.95f, 0.55f, 0.1f), new Color(0.65f, 0.3f, 0.9f), new Color(0.1f, 0.8f, 0.8f)
        };

        [Header("Lane (local space; the lane runs along Z)")]
        public float laneHalfLength = 7.5f;
        [Tooltip("Side-by-side lanes as local X offsets, so a pack can overtake.")]
        public float[] laneOffsets = { -0.25f, 0.2f };
        [Tooltip("Height of the scooter path outside. Matches GroundHeight in LobbyOutdoorsBuilder; raised so the riders show over the window sill.")]
        public float rideHeight = 0.45f;

        [Header("Racing")]
        public Vector2 gapSeconds = new Vector2(2f, 6f);
        public Vector2 speed = new Vector2(9f, 15f);
        [Range(1, 4)] public int maxPackSize = 3;
        public float weave = 0.1f;
        public float maxLean = 12f;

        [Header("Sound (optional)")]
        public AudioClip passClip;
        [Range(0f, 1f)] public float passVolume = 0.6f;

        private class Racer { public Transform root; public AudioSource audio; public bool busy; }

        private readonly List<Racer> pool = new List<Racer>();
        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private Material baseMaterial;

        private IEnumerator Start()
        {
            for (int i = 0; i < maxPackSize * 2; i++) pool.Add(BuildRacer(i));

            while (true)
            {
                yield return new WaitForSeconds(Random.Range(gapSeconds.x, gapSeconds.y));

                // A pack all heads the same way at about the same speed, staggered, so it reads as a race.
                int dir = Random.value < 0.5f ? 1 : -1;
                int pack = Random.Range(1, maxPackSize + 1);
                float packSpeed = Random.Range(speed.x, speed.y);
                int firstLane = Random.Range(0, laneOffsets.Length);
                float delay = 0f;
                for (int i = 0; i < pack; i++)
                {
                    Racer r = pool.Find(p => !p.busy);
                    if (r == null) break;
                    float lane = laneOffsets[(firstLane + i) % laneOffsets.Length];
                    StartCoroutine(Ride(r, lane, dir, packSpeed * Random.Range(0.92f, 1.08f), delay));
                    delay += Random.Range(0.25f, 0.6f);
                }
            }
        }

        private IEnumerator Ride(Racer r, float lane, int dir, float spd, float delay)
        {
            r.busy = true;
            if (delay > 0f) yield return new WaitForSeconds(delay);

            r.root.gameObject.SetActive(true);
            if (r.audio && passClip) r.audio.PlayOneShot(passClip, passVolume);

            float z = -dir * laneHalfLength;
            float phase = Random.value * 10f;
            while (dir > 0 ? z < laneHalfLength : z > -laneHalfLength)
            {
                z += dir * spd * Time.deltaTime;
                float t = (Time.time + phase) * 2.2f;
                r.root.localPosition = new Vector3(lane + Mathf.Sin(t) * weave, rideHeight, z);
                // Lean into the weave.
                r.root.localRotation = Quaternion.Euler(0f, dir > 0 ? 0f : 180f, -Mathf.Cos(t) * maxLean);
                yield return null;
            }

            r.root.gameObject.SetActive(false);
            r.busy = false;
        }

        // ---------------------------------------------------------------- building

        private Racer BuildRacer(int index)
        {
            var r = new Racer { root = new GameObject("Preview Scooter " + index).transform };
            r.root.SetParent(transform, false);

            if (scooterPrefab)
            {
                GameObject model = Instantiate(scooterPrefab, r.root, false);
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
                foreach (var b in model.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
            }
            else BuildScooter(r.root);

            if (addRider && riderColors.Length > 0) BuildRider(r.root, riderColors[index % riderColors.Length]);

            r.audio = r.root.gameObject.AddComponent<AudioSource>();
            r.audio.playOnAwake = false;
            r.audio.spatialBlend = 1f;
            r.audio.minDistance = 1f;
            r.audio.maxDistance = 15f;

            r.root.gameObject.SetActive(false);
            return r;
        }

        // Rough Lemon shape (forward = +Z), sized like the real one.
        private void BuildScooter(Transform root)
        {
            Color yellow = new Color(1f, 0.84f, 0.05f), white = new Color(0.96f, 0.96f, 0.93f), black = new Color(0.07f, 0.07f, 0.08f);
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.185f, -0.02f), new Vector3(0.2f, 0.04f, 0.88f), white);
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.3f, -0.6f), new Vector3(0.12f, 0.03f, 0.3f), yellow, new Vector3(-10f, 0f, 0f));
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, 0.15f, 0.6f), new Vector3(0.3f, 0.03f, 0.3f), black, new Vector3(0f, 0f, 90f));
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, 0.15f, -0.6f), new Vector3(0.3f, 0.03f, 0.3f), black, new Vector3(0f, 0f, 90f));
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, 0.6f, 0.55f), new Vector3(0.05f, 0.38f, 0.05f), yellow, new Vector3(-8f, 0f, 0f));
            Part(PrimitiveType.Cylinder, root, new Vector3(0f, 0.98f, 0.5f), new Vector3(0.03f, 0.25f, 0.03f), black, new Vector3(0f, 0f, 90f));
            Part(PrimitiveType.Sphere, root, new Vector3(0f, 0.75f, 0.6f), new Vector3(0.08f, 0.08f, 0.03f), new Color(1f, 0.97f, 0.82f));
        }

        // Same simple rider as RemoteRacerVisual, crouched forward like they're racing.
        private void BuildRider(Transform root, Color color)
        {
            Part(PrimitiveType.Capsule, root, new Vector3(0f, 0.95f, -0.05f), new Vector3(0.34f, 0.6f, 0.26f), color, new Vector3(15f, 0f, 0f));
            Transform head = Part(PrimitiveType.Sphere, root, new Vector3(0f, 1.62f, 0.14f), Vector3.one * 0.24f, color);
            Part(PrimitiveType.Cube, head, new Vector3(0f, 0.08f, 0.42f), new Vector3(0.75f, 0.28f, 0.2f), new Color(0.08f, 0.08f, 0.1f));
        }

        private Transform Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color color, Vector3 euler = default)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.sharedMaterial = MaterialFor(color, mr.sharedMaterial);
            return go.transform;
        }

        // Copies Part Material (a real asset, so its shader is in the build), recoloured.
        // Falls back to the primitive's default material, which only draws in the editor.
        private Material MaterialFor(Color color, Material template)
        {
            if (!baseMaterial) baseMaterial = partMaterial ? partMaterial : template;
            if (!materials.TryGetValue(color, out Material m))
            {
                m = new Material(baseMaterial) { color = color };
                materials[color] = m;
            }
            return m;
        }

        private void OnDestroy()
        {
            foreach (Material m in materials.Values) Destroy(m);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.84f, 0.05f);
            Gizmos.matrix = transform.localToWorldMatrix;
            foreach (float x in laneOffsets)
                Gizmos.DrawLine(new Vector3(x, rideHeight, -laneHalfLength), new Vector3(x, rideHeight, laneHalfLength));
        }
    }
}
