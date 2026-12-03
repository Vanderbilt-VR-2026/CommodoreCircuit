using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// Mario Kart-style minimap, down at the far right of the rider's view: the lap drawn as a
    /// road, and a dot per racer in their color. Players' dots carry their initial ("J");
    /// bots are plain color.
    /// Your own dot is bigger with a gold ring and always on top; otherwise the leader is on top.
    ///
    /// The road is drawn once into a texture from <see cref="RaceTrack"/>'s centerline
    /// (north-up, in the track's own space). Dots come from the session's standings,
    /// so solo bots, other players and network bots all show up.
    /// </summary>
    public class RaceMinimap : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RawImage trackImage;
        [Tooltip("Same rect as the track image; the dots are placed inside it.")]
        [SerializeField] private RectTransform markerLayer;
        [SerializeField] private Sprite dot;
        [SerializeField] private Material overlay;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Material fontMaterial;

        [Header("Road")]
        [SerializeField, Min(64)] private int textureSize = 512;
        [Tooltip("Road thickness in texture pixels.")]
        [SerializeField, Min(1f)] private float roadPixels = 12f;
        [SerializeField, Min(0f)] private float edgePixels = 3f;
        [SerializeField] private Color roadColor = new Color(1f, 1f, 1f, 0.92f);
        [SerializeField] private Color edgeColor = new Color(0.08f, 0.08f, 0.08f, 0.85f);
        [SerializeField] private Color startColor = new Color(1f, 0.78f, 0.17f);   // Bright Gold

        [Header("Dots")]
        [Tooltip("Dot diameter in canvas units (mm).")]
        [SerializeField] private float markerSize = 30f;
        [SerializeField] private float localMarkerSize = 40f;
        [SerializeField] private Color ringColor = new Color(0.08f, 0.08f, 0.08f);
        [SerializeField] private Color localRingColor = new Color(1f, 0.78f, 0.17f);
        [Tooltip("How quickly dots catch up to their latest position. Standings refresh at 20 Hz.")]
        [SerializeField, Min(1f)] private float smoothing = 18f;

        private class Marker
        {
            public RectTransform Root;
            public Image Ring, Fill;
            public TMP_Text Initial;
            public string Name;
            public Vector2 Target;
            public bool Placed;
        }

        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private readonly List<Marker> markers = new List<Marker>();
        private RaceTrack builtFor;
        private Texture2D texture;
        // Track space (local x, z) to texture pixels: (p - min) * scale + pad.
        private Vector2 min;
        private float scale, pad;
        private float refreshTimer;

        private void OnDestroy()
        {
            if (texture) Destroy(texture);
        }

        private void Update()
        {
            var session = RaceSession.Current;
            var track = RaceTrack.Instance;
            bool show = session != null && track != null && track.IsReady &&
                        session.Phase != RacePhase.Waiting && session.Phase != RacePhase.Results;
            RaceUi.Show(group, this, show);
            if (!show) return;

            if (builtFor != track) DrawTrack(track);

            refreshTimer -= Time.deltaTime;
            if (refreshTimer <= 0f)
            {
                refreshTimer = 0.05f;
                session.GetStandings(standings);
                Refresh(track);
            }

            float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            foreach (var m in markers)
                if (m.Root.gameObject.activeSelf)
                    m.Root.anchoredPosition = Vector2.Lerp(m.Root.anchoredPosition, m.Target, t);
        }

        // ------------------------------------------------------------------ dots

        private void Refresh(RaceTrack track)
        {
            while (markers.Count < standings.Count) markers.Add(CreateMarker(markers.Count));

            Marker local = null;
            for (int i = 0; i < markers.Count; i++)
            {
                var m = markers[i];
                bool used = i < standings.Count;
                m.Root.gameObject.SetActive(used);
                if (!used) continue;

                var s = standings[i];
                m.Fill.color = s.Color;
                m.Ring.color = s.IsLocal ? localRingColor : ringColor;
                m.Root.sizeDelta = Vector2.one * (s.IsLocal ? localMarkerSize : markerSize);
                string label = s.IsBot ? "" : Initial(s.DisplayName);
                if (m.Name != label)
                {
                    m.Name = label;
                    m.Initial.text = label;
                }
                // Dark letters on light colors, white on dark ones.
                m.Initial.color = s.Color.grayscale > 0.6f ? new Color(0.08f, 0.08f, 0.08f) : Color.white;

                m.Target = MapPosition(track, s.WorldPosition);
                if (!m.Placed) m.Root.anchoredPosition = m.Target;
                m.Placed = true;

                // Standings are 1st first: draw last place underneath, the leader on top.
                m.Root.SetSiblingIndex(standings.Count - 1 - i);
                if (s.IsLocal) local = m;
            }
            if (local != null) local.Root.SetAsLastSibling();
        }

        private Marker CreateMarker(int index)
        {
            var m = new Marker();
            m.Root = NewRect("Racer " + (index + 1), markerLayer);
            m.Ring = m.Root.gameObject.AddComponent<Image>();
            m.Ring.sprite = dot;
            m.Ring.material = overlay;
            m.Ring.raycastTarget = false;

            var fillRect = NewRect("Fill", m.Root);
            Stretch(fillRect, 0.14f);
            m.Fill = fillRect.gameObject.AddComponent<Image>();
            m.Fill.sprite = dot;
            m.Fill.material = overlay;
            m.Fill.raycastTarget = false;

            var textRect = NewRect("Initial", m.Root);
            Stretch(textRect, 0f);
            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font) text.font = font;
            if (fontMaterial) text.fontSharedMaterial = fontMaterial;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 6f;
            text.fontSizeMax = 22f;
            text.margin = new Vector4(5f, 4f, 5f, 2f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            m.Initial = text;
            return m;
        }

        /// <summary>"Josh" → "J", "Player 3" → "P", "You" → "Y". One letter reads at a glance; numbers don't.</summary>
        private static string Initial(string name) =>
            string.IsNullOrWhiteSpace(name) ? "" : char.ToUpperInvariant(name.Trim()[0]).ToString();

        private Vector2 MapPosition(RaceTrack track, Vector3 world)
        {
            Vector3 local = track.transform.InverseTransformPoint(world);
            Vector2 px = (new Vector2(local.x, local.z) - min) * scale + Vector2.one * pad;
            Vector2 size = markerLayer.rect.size;
            return new Vector2((px.x / textureSize - 0.5f) * size.x, (px.y / textureSize - 0.5f) * size.y);
        }

        // ------------------------------------------------------------------ road

        private void DrawTrack(RaceTrack track)
        {
            builtFor = track;
            int n = track.PointCount;
            var pts = new Vector2[n];
            min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                Vector3 local = track.transform.InverseTransformPoint(track.PointWorld(i));
                pts[i] = new Vector2(local.x, local.z);
                min = Vector2.Min(min, pts[i]);
                max = Vector2.Max(max, pts[i]);
            }

            // Fit the longer side, centre the shorter one, and leave room for the road and dots.
            pad = roadPixels + edgePixels + 4f;
            Vector2 extent = max - min;
            scale = (textureSize - 2f * pad) / Mathf.Max(extent.x, extent.y, 1f);
            Vector2 centring = (Vector2.one * (textureSize - 2f * pad) - extent * scale) * 0.5f / scale;
            min -= centring;

            var edge = new float[textureSize * textureSize];
            var road = new float[textureSize * textureSize];
            var start = new float[textureSize * textureSize];
            for (int i = 0; i < n; i++)
            {
                Vector2 a = ToPixels(pts[i]), b = ToPixels(pts[(i + 1) % n]);
                Stroke(edge, a, b, roadPixels * 0.5f + edgePixels);
                Stroke(road, a, b, roadPixels * 0.5f);
            }

            // Start line: a short gold bar across the road.
            Vector3 startLocal = track.transform.InverseTransformPoint(track.StartPosition);
            Vector3 fwdLocal = track.transform.InverseTransformDirection(track.StartForward);
            Vector2 s = ToPixels(new Vector2(startLocal.x, startLocal.z));
            Vector2 across = new Vector2(fwdLocal.z, -fwdLocal.x).normalized * (roadPixels * 0.5f + edgePixels);
            Stroke(start, s - across, s + across, 1.6f);

            if (!texture)
            {
                texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, true)
                {
                    name = "Minimap Track",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,   // mipmaps stop the thin road shimmering in the headset
                };
            }
            var pixels = new Color32[textureSize * textureSize];
            Color clear = new Color(edgeColor.r, edgeColor.g, edgeColor.b, 0f);
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = Color.Lerp(clear, edgeColor, edge[i]);
                c = Color.Lerp(c, roadColor, road[i]);
                c = Color.Lerp(c, startColor, start[i]);
                pixels[i] = c;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true);

            trackImage.texture = texture;
            trackImage.material = overlay;
            trackImage.raycastTarget = false;
        }

        private Vector2 ToPixels(Vector2 p) => (p - min) * scale + Vector2.one * pad;

        // Coverage of a round-capped line of the given radius, antialiased over one pixel; keeps the max.
        private void Stroke(float[] into, Vector2 a, Vector2 b, float radius)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 1));
            int x1 = Mathf.Min(textureSize - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 1));
            int y1 = Mathf.Min(textureSize - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 1));
            Vector2 ab = b - a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float d = Vector2.Distance(p, a + ab * t);
                float cover = Mathf.Clamp01(radius + 0.5f - d);
                int i = y * textureSize + x;
                if (cover > into[i]) into[i] = cover;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        // Fill the parent, inset by a fraction of its size on every side.
        private static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.one * inset;
            rt.anchorMax = Vector2.one * (1f - inset);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
