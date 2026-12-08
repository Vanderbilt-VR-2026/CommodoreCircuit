using System.Collections.Generic;
using System.IO;
using CommodoreCircuit.Race;
using CommodoreCircuit.Race.UI;
using CommodoreCircuit.Scooter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Race > Bake Minimap Image
    ///
    /// Photographs the open race scene from straight above (orthographic, north-up in the track's
    /// space, the lap plus a margin of campus), gives it a light illustrated look (richer color,
    /// soft ink lines along edges, a gold dashed line down the lap so it reads under the trees),
    /// cuts it into a rounded card with a gold border, and saves it as a PNG next to the scene.
    /// Then it hands the picture and where it was taken to the scene's RaceMinimap, which just
    /// shows it at runtime: no drawing in the headset.
    ///
    /// The scooter, UI and fog are left out of the shot. Run it again after changing the scenery.
    /// </summary>
    public static class MinimapBaker
    {
        private const int Resolution = 1024;
        private const int Supersample = 2;
        private const float Margin = 25f;              // metres of campus around the lap
        private const float Saturation = 1.2f;
        private const float Contrast = 1.08f;
        private const float InkStrength = 0.45f;       // darkening along edges, 0 = none
        private const float CornerRadius = 56f;        // card corners, in pixels
        private const float BorderPixels = 7f;
        private static readonly Color Paper = new Color32(0xF2, 0xEC, 0xDF, 0xFF);
        private static readonly Color Gold = new Color32(0xCF, 0xAE, 0x70, 0xFF);   // Vanderbilt gold
        private static readonly Color LapLine = new Color32(0xFF, 0xD8, 0x6B, 0xFF);

        [MenuItem("CommodoreCircuit/Race/Bake Minimap Image")]
        private static void Bake()
        {
            var track = Object.FindAnyObjectByType<RaceTrack>();
            if (!track)
            {
                EditorUtility.DisplayDialog("Bake Minimap Image", "No RaceTrack in the open scene.", "OK");
                return;
            }
            if (!track.IsReady) track.Load();
            if (!track.IsReady)
            {
                EditorUtility.DisplayDialog("Bake Minimap Image", "The RaceTrack has no track data.", "OK");
                return;
            }

            // The lap in track space, framed square with a margin.
            int n = track.PointCount;
            var pts = new Vector2[n];
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                Vector3 local = track.transform.InverseTransformPoint(track.PointWorld(i));
                pts[i] = new Vector2(local.x, local.z);
                lo = Vector2.Min(lo, pts[i]);
                hi = Vector2.Max(hi, pts[i]);
            }
            lo -= Vector2.one * Margin;
            hi += Vector2.one * Margin;
            float extent = Mathf.Max(hi.x - lo.x, hi.y - lo.y);
            Vector2 center = (lo + hi) * 0.5f;
            Vector2 origin = center - Vector2.one * extent * 0.5f;

            Color32[] shot = Photograph(track, center, extent);
            if (shot == null) return;

            Stylize(shot);
            DrawLap(shot, pts, origin, extent);
            Card(shot);

            string path = SavePng(shot, track.gameObject.scene);
            var image = AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int assigned = 0;
            foreach (var map in Object.FindObjectsByType<RaceMinimap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var so = new SerializedObject(map);
                so.FindProperty("mapImage").objectReferenceValue = image;
                so.FindProperty("mapOrigin").vector2Value = origin;
                so.FindProperty("mapExtent").floatValue = extent;
                so.ApplyModifiedProperties();
                assigned++;
            }
            EditorSceneManager.MarkSceneDirty(track.gameObject.scene);
            Selection.activeObject = image;
            EditorUtility.DisplayDialog("Bake Minimap Image",
                $"Saved {path} ({extent:0} m across) and gave it to {assigned} minimap(s).\n\nSave the scene (Cmd+S).", "OK");
        }

        // ------------------------------------------------------------------ the photo

        private static Color32[] Photograph(RaceTrack track, Vector2 center, float extent)
        {
            int size = Resolution * Supersample;
            var hidden = new List<GameObject>();
            bool fog = RenderSettings.fog;
            // Studio lighting for the photo (see CleanLighting); put back in finally.
            var lightmapped = new List<(Renderer r, int index)>();
            var probed = new List<(Renderer r, LightProbeUsage usage)>();
            var ambientMode = RenderSettings.ambientMode;
            Color ambient = RenderSettings.ambientLight;
            GameObject sun = null;
            var camGo = new GameObject("Minimap Bake Camera") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                // Out of the shot: our scooter and every canvas (the HUD, the minimap itself).
                foreach (var s in Object.FindObjectsByType<ScooterController>(FindObjectsSortMode.None)) Hide(s.gameObject, hidden);
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (c.isRootCanvas) Hide(c.gameObject, hidden);
                RenderSettings.fog = false;
                sun = CleanLighting(lightmapped, probed);

                // High enough to clear every roof, looking straight down, track +z up the picture.
                float top = 0f;
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    top = Mathf.Max(top, track.transform.InverseTransformPoint(r.bounds.max).y);
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = extent * 0.5f;
                cam.aspect = 1f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Paper;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = top + 60f;
                cam.cullingMask = ~(1 << 5);   // not the UI layer
                cam.transform.SetPositionAndRotation(
                    track.transform.TransformPoint(new Vector3(center.x, top + 20f, center.y)),
                    Quaternion.LookRotation(-track.transform.up, track.transform.forward));

                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }

                var read = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                read.Apply();
                RenderTexture.active = previous;
                Color32[] big = read.GetPixels32();
                Object.DestroyImmediate(read);
                return Downsample(big, size, Supersample);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Bake Minimap Image", "Rendering the scene from above failed:\n" + e.Message, "OK");
                return null;
            }
            finally
            {
                RenderSettings.fog = fog;
                foreach (var (r, index) in lightmapped) if (r) r.lightmapIndex = index;
                foreach (var (r, usage) in probed) if (r) r.lightProbeUsage = usage;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambient;
                if (sun) Object.DestroyImmediate(sun);
                foreach (var go in hidden) if (go) go.SetActive(true);
                Object.DestroyImmediate(camGo);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        // The baked lightmaps across a whole campus are low resolution: from straight above their
        // shadows read as dark, blocky squares on the grass and smears on big roofs. The map doesn't
        // need them, so for the photo the lightmaps are switched off and the scene is lit by a clean
        // temporary sun (no shadows) and an even fill instead. Restored straight after.
        private static GameObject CleanLighting(List<(Renderer, int)> lightmapped, List<(Renderer, LightProbeUsage)> probed)
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                // Probe-lit objects (EBI) would get their baked light on top of the photo sun: same look for all.
                if (r.lightProbeUsage != LightProbeUsage.Off)
                {
                    probed.Add((r, r.lightProbeUsage));
                    r.lightProbeUsage = LightProbeUsage.Off;
                }
                if (r.lightmapIndex < 0 || r.lightmapIndex >= 0xFFFE) continue;
                lightmapped.Add((r, r.lightmapIndex));
                r.lightmapIndex = -1;
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.62f, 0.66f);

            var sun = new GameObject("Minimap Bake Sun") { hideFlags = HideFlags.HideAndDontSave };
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            light.color = new Color(1f, 0.97f, 0.9f);
            light.intensity = 1.05f;
            light.shadows = LightShadows.None;   // shadows from far above come out patchy; the ink lines give the shapes
            sun.transform.rotation = Quaternion.Euler(60f, -35f, 0f);
            return sun;
        }

        private static void Hide(GameObject go, List<GameObject> hidden)
        {
            if (!go.activeSelf) return;
            go.SetActive(false);
            hidden.Add(go);
        }

        // Average each block of k x k pixels: smooth edges without relying on MSAA in the request.
        private static Color32[] Downsample(Color32[] src, int srcSize, int k)
        {
            int size = srcSize / k;
            var dst = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int r = 0, g = 0, b = 0;
                for (int dy = 0; dy < k; dy++)
                for (int dx = 0; dx < k; dx++)
                {
                    Color32 c = src[(y * k + dy) * srcSize + x * k + dx];
                    r += c.r; g += c.g; b += c.b;
                }
                int count = k * k;
                dst[y * size + x] = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), 255);
            }
            return dst;
        }

        // ------------------------------------------------------------------ the look

        // Richer color and a soft ink line wherever brightness changes sharply (roof edges,
        // the road's kerbs, tree crowns), which reads as drawn rather than photographed.
        private static void Stylize(Color32[] px)
        {
            int size = Resolution;
            var lum = new float[px.Length];
            for (int i = 0; i < px.Length; i++) lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Color c = px[i];
                float l = lum[i];
                c = Color.LerpUnclamped(new Color(l, l, l), c, Saturation);
                c = new Color((c.r - 0.5f) * Contrast + 0.5f, (c.g - 0.5f) * Contrast + 0.5f, (c.b - 0.5f) * Contrast + 0.5f);

                if (x > 0 && y > 0 && x < size - 1 && y < size - 1)
                {
                    // Sobel edge strength on brightness.
                    float gx = -lum[i - size - 1] - 2f * lum[i - 1] - lum[i + size - 1] + lum[i - size + 1] + 2f * lum[i + 1] + lum[i + size + 1];
                    float gy = -lum[i - size - 1] - 2f * lum[i - size] - lum[i - size + 1] + lum[i + size - 1] + 2f * lum[i + size] + lum[i + size + 1];
                    float ink = Mathf.Clamp01((Mathf.Sqrt(gx * gx + gy * gy) - 0.15f) * 2f) * InkStrength;
                    c *= 1f - ink;
                }
                c.a = 1f;
                px[i] = c;
            }
        }

        // A thin gold dashed line down the middle of the lap, so it reads even under tree crowns.
        private static void DrawLap(Color32[] px, Vector2[] pts, Vector2 origin, float extent)
        {
            int size = Resolution;
            float scale = size / extent, radius = size * 0.0022f, dash = size * 0.012f, along = 0f;
            var cover = new float[px.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 a = (pts[i] - origin) * scale, b = (pts[(i + 1) % pts.Length] - origin) * scale;
                if (Mathf.Repeat(along, dash * 2f) < dash) Stroke(cover, size, a, b, radius);
                along += Vector2.Distance(a, b);
            }
            Color32 gold = LapLine;
            for (int i = 0; i < px.Length; i++)
                if (cover[i] > 0f) px[i] = Color32.Lerp(px[i], gold, cover[i] * 0.9f);
        }

        // Rounded card: transparent outside the corners, a gold border inside the edge.
        private static void Card(Color32[] px)
        {
            int size = Resolution;
            Color32 gold = Gold;
            float half = size * 0.5f, r = CornerRadius;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Abs(x + 0.5f - half) - (half - r), qy = Mathf.Abs(y + 0.5f - half) - (half - r);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                int i = y * size + x;
                Color32 c = Color32.Lerp(px[i], gold, Mathf.Clamp01(outside + BorderPixels + 0.5f));
                c.a = (byte)(Mathf.Clamp01(0.5f - outside) * 255f);
                px[i] = c;
            }
        }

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

        // ------------------------------------------------------------------ saving

        private static string SavePng(Color32[] px, UnityEngine.SceneManagement.Scene scene)
        {
            const string folder = "Assets/Art/UI/Minimap";
            if (!AssetDatabase.IsValidFolder("Assets/Art/UI")) AssetDatabase.CreateFolder("Assets/Art", "UI");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Art/UI", "Minimap");
            string path = $"{folder}/{scene.name} Minimap.png";

            var tex = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;          // stops it shimmering in the headset
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = Resolution;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return path;
        }
    }
}
