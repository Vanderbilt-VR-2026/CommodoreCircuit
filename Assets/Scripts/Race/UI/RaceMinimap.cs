using System.Collections.Generic;
using CommodoreCircuit.Interactables;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// Mario Kart-style minimap, down at the far right of the rider's view: a picture of the
    /// campus from straight above, with a dot per racer in their color. Players' dots carry their
    /// initial ("J"); bots are plain color. Your own dot is bigger with a gold ring and a ripple,
    /// and always on top; otherwise the leader is on top.
    ///
    /// The picture is baked in the editor (CommodoreCircuit > Race > Bake Minimap Image), which
    /// photographs the scene from above and stores where it was taken, so at runtime this only
    /// shows a texture and moves a few dots. Without a baked picture it draws a plain track.
    /// North-up, in the track's own space. Dots come from the session's standings, so solo bots,
    /// other players and network bots all show up.
    ///
    /// A little life on top, all cheap UI moves: the card pops in and your dot ripples.
    /// (The old running gold light and item-box diamonds were removed: power-ups don't show on the map.)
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

        [Header("Map picture (set by Bake Minimap Image)")]
        [SerializeField] private Texture2D mapImage;
        [Tooltip("Track-space (x, z) of the picture's bottom-left corner.")]
        [SerializeField] private Vector2 mapOrigin;
        [Tooltip("Metres the picture covers, side to side.")]
        [SerializeField] private float mapExtent;

        [Header("Plain track (when no picture is baked)")]
        [SerializeField, Min(64)] private int fallbackResolution = 256;
        [SerializeField] private Color fallbackRoad = new Color(1f, 1f, 1f, 0.92f);
        [SerializeField] private Color fallbackEdge = new Color(0.08f, 0.08f, 0.08f, 0.85f);

        [Header("Animation")]
        [Tooltip("Seconds for the gold light to run one lap.")]
        [SerializeField, Min(0.5f)] private float cometLapSeconds = 6f;
        [SerializeField, Range(0, 12)] private int cometLength = 7;
        [Tooltip("Comet dot size in canvas units (mm).")]
        [SerializeField] private float cometSize = 9f;
        [SerializeField] private Color cometColor = new Color32(0xFF, 0xD8, 0x6B, 0xFF);
        [SerializeField, Min(0.05f)] private float introSeconds = 0.5f;
        [SerializeField, Min(0.2f)] private float rippleSeconds = 1.5f;
        [SerializeField] private float itemBoxSize = 10f;
        [SerializeField] private Color itemBoxColor = new Color32(0xCF, 0xAE, 0x70, 0xFF);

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

        private class Box
        {
            public ItemBox Source;
            public RectTransform Rect;
            public float Phase;
        }

        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private readonly List<Marker> markers = new List<Marker>();
        private readonly List<Box> boxes = new List<Box>();
        private readonly List<RectTransform> comet = new List<RectTransform>();
        private RaceTrack builtFor;
        private Texture2D fallbackTexture;
        private RectTransform fxLayer;
        private Image ripple;
        private Marker localMarker;
        private bool shown;
        private float shownAt, refreshTimer;

        // Track space (x, z) to 0..1 across the picture.
        private Vector2 origin;
        private float extent;

        // The lap in 0..1 map space, with distance along it, for the comet.
        private Vector2[] lap;
        private float[] lapAlong;

        private static Sprite ringSprite, squareSprite;

        private void OnDestroy()
        {
            if (fallbackTexture) Destroy(fallbackTexture);
        }

        private void Update()
        {
            var session = RaceSession.Current;
            var track = RaceTrack.Instance;
            bool show = session != null && track != null && track.IsReady &&
                        session.Phase != RacePhase.Waiting && session.Phase != RacePhase.Results;
            RaceUi.Show(group, this, show);
            if (!show)
            {
                shown = false;
                return;
            }

            if (builtFor != track) Build(track);
            if (!shown)
            {
                shown = true;
                shownAt = Time.time;
            }

            // Pop in with a little overshoot.
            float k = Mathf.Clamp01((Time.time - shownAt) / introSeconds);
            if (group) group.transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.85f, 1f, EaseOutBack(k));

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

            AnimateComet();
            AnimateBoxes();
            AnimateRipple();
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        // ------------------------------------------------------------------ setup

        private void Build(RaceTrack track)
        {
            builtFor = track;
            int n = track.PointCount;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 local = track.transform.InverseTransformPoint(track.PointWorld(i));
                pts[i] = new Vector2(local.x, local.z);
            }

            if (mapImage && mapExtent > 0f)
            {
                origin = mapOrigin;
                extent = mapExtent;
                trackImage.texture = mapImage;
            }
            else
            {
                trackImage.texture = DrawPlainTrack(pts);
            }
            trackImage.material = overlay;
            trackImage.raycastTarget = false;

            lap = new Vector2[n + 1];
            lapAlong = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                lap[i] = (pts[i % n] - origin) / extent;
                if (i > 0) lapAlong[i] = lapAlong[i - 1] + Vector2.Distance(lap[i - 1], lap[i]);
            }

            if (!fxLayer)
            {
                fxLayer = NewRect("Map Effects", markerLayer.parent);
                fxLayer.anchorMin = markerLayer.anchorMin;
                fxLayer.anchorMax = markerLayer.anchorMax;
                fxLayer.pivot = markerLayer.pivot;
                fxLayer.anchoredPosition = markerLayer.anchoredPosition;
                fxLayer.sizeDelta = markerLayer.sizeDelta;
                markerLayer.SetAsLastSibling();
                ripple = NewImage("Ripple", fxLayer, RingSprite(), localRingColor);
            }
            // No running gold light and no item-box diamonds: the minimap shows only the racers.
            foreach (var c in comet) if (c) Destroy(c.gameObject);
            comet.Clear();
            foreach (var b in boxes) if (b.Rect) Destroy(b.Rect.gameObject);
            boxes.Clear();
        }

        private void BuildComet()
        {
            foreach (var c in comet) if (c) Destroy(c.gameObject);
            comet.Clear();
            for (int i = 0; i < cometLength; i++)
            {
                float k = cometLength > 1 ? i / (float)(cometLength - 1) : 0f;
                var img = NewImage("Comet " + i, fxLayer, dot, new Color(cometColor.r, cometColor.g, cometColor.b, Mathf.Lerp(1f, 0.1f, k)));
                img.rectTransform.sizeDelta = Vector2.one * cometSize * Mathf.Lerp(1f, 0.35f, k);
                comet.Add(img.rectTransform);
            }
        }

        private void BuildBoxes(RaceTrack track)
        {
            foreach (var b in boxes) if (b.Rect) Destroy(b.Rect.gameObject);
            boxes.Clear();
            foreach (var source in FindObjectsByType<ItemBox>(FindObjectsSortMode.None))
            {
                var img = NewImage("Item Box", fxLayer, SquareSprite(), itemBoxColor);
                img.rectTransform.sizeDelta = Vector2.one * itemBoxSize;
                img.rectTransform.anchoredPosition = MapPosition(track, source.transform.position);
                img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                boxes.Add(new Box { Source = source, Rect = img.rectTransform, Phase = Random.value * 6.28f });
            }
        }

        // ------------------------------------------------------------------ animation

        // A short gold light with a fading tail running laps in the race direction.
        private void AnimateComet()
        {
            if (lap == null || comet.Count == 0) return;
            float total = lapAlong[lapAlong.Length - 1];
            float head = Mathf.Repeat(Time.time / cometLapSeconds, 1f) * total;
            float spacing = cometSize * 0.55f / Mathf.Max(1f, markerLayer.rect.width);
            for (int i = 0; i < comet.Count; i++)
                comet[i].anchoredPosition = ToUi(LapPoint(Mathf.Repeat(head - i * spacing, total)));
        }

        private void AnimateBoxes()
        {
            foreach (var b in boxes)
            {
                bool up = b.Source && (b.Source.visuals == null || b.Source.visuals.activeInHierarchy);
                if (b.Rect.gameObject.activeSelf != up) b.Rect.gameObject.SetActive(up);
                if (up) b.Rect.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 4f + b.Phase) * 0.15f);
            }
        }

        private void AnimateRipple()
        {
            bool has = localMarker != null && localMarker.Root.gameObject.activeSelf;
            if (ripple.gameObject.activeSelf != has) ripple.gameObject.SetActive(has);
            if (!has) return;
            float k = Mathf.Repeat(Time.time / rippleSeconds, 1f);
            ripple.rectTransform.anchoredPosition = localMarker.Root.anchoredPosition;
            ripple.rectTransform.sizeDelta = Vector2.one * localMarkerSize * Mathf.Lerp(0.9f, 2.1f, k);
            ripple.color = new Color(localRingColor.r, localRingColor.g, localRingColor.b, (1f - k) * 0.7f);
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
            localMarker = local;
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
            return ToUi((new Vector2(local.x, local.z) - origin) / extent);
        }

        // 0..1 across the picture to the dot layer's local position.
        private Vector2 ToUi(Vector2 uv)
        {
            Vector2 rect = markerLayer.rect.size;
            return new Vector2((uv.x - 0.5f) * rect.x, (uv.y - 0.5f) * rect.y);
        }

        private Vector2 LapPoint(float along)
        {
            int lo = 0, hi = lapAlong.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (lapAlong[mid] <= along) lo = mid; else hi = mid;
            }
            float seg = lapAlong[hi] - lapAlong[lo];
            return Vector2.Lerp(lap[lo], lap[hi], seg > 0f ? (along - lapAlong[lo]) / seg : 0f);
        }

        // ------------------------------------------------------------------ plain track fallback

        private Texture2D DrawPlainTrack(Vector2[] pts)
        {
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in pts) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            float side = Mathf.Max(hi.x - lo.x, hi.y - lo.y, 1f) * 1.1f;
            origin = (lo + hi) * 0.5f - Vector2.one * side * 0.5f;
            extent = side;

            int size = fallbackResolution;
            var edge = new float[size * size];
            var road = new float[size * size];
            float px = size / extent, roadRadius = size * 0.012f;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 a = (pts[i] - origin) * px, b = (pts[(i + 1) % pts.Length] - origin) * px;
                Stroke(edge, size, a, b, roadRadius + size * 0.006f);
                Stroke(road, size, a, b, roadRadius);
            }
            var pixels = new Color32[size * size];
            Color clear = new Color(fallbackEdge.r, fallbackEdge.g, fallbackEdge.b, 0f);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.Lerp(Color.Lerp(clear, fallbackEdge, edge[i]), fallbackRoad, road[i]);

            if (!fallbackTexture)
                fallbackTexture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                    { name = "Minimap Track", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            fallbackTexture.SetPixels32(pixels);
            fallbackTexture.Apply(true);
            return fallbackTexture;
        }

        // Coverage of a round-capped line of the given radius, antialiased over one pixel; keeps the max.
        private static void Stroke(float[] into, int size, Vector2 a, Vector2 b, float radius)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 1));
            int x1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 1));
            int y1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 1));
            Vector2 ab = b - a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float cover = Mathf.Clamp01(radius + 0.5f - Vector2.Distance(p, a + ab * t));
                int i = y * size + x;
                if (cover > into[i]) into[i] = cover;
            }
        }

        // ------------------------------------------------------------------ sprites and rects

        private static Sprite RingSprite()
        {
            if (ringSprite) return ringSprite;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Minimap Ring", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * n * 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(d - n * 0.44f) / 2.5f)));
            }
            tex.Apply(true);
            return ringSprite = Sprite.Create(tex, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100f);
        }

        private static Sprite SquareSprite()
        {
            if (squareSprite) return squareSprite;
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Minimap Square", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float qx = Mathf.Abs(x + 0.5f - n * 0.5f) - n * 0.3f, qy = Mathf.Abs(y + 0.5f - n * 0.5f) - n * 0.3f;
                float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude - n * 0.12f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
            }
            tex.Apply(true);
            return squareSprite = Sprite.Create(tex, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100f);
        }

        private Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var img = NewRect(name, parent).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.material = overlay;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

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
