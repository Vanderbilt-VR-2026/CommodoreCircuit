using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Cut Shortcut Roof Window
    ///
    /// Splits the strip of the Rand and Sarratt roofs that sits right over the Rand shortcut (the
    /// tunnel's width plus a little margin) onto its own material slot, Rand_Roof_Shortcut. That
    /// material is a variant of Rand_Roof, so the roof looks exactly the same as before. In victory
    /// god mode ShortcutRoofXRay swaps only that slot for the see-through roof, so finished players
    /// can watch racers in the shortcut while the rest of the roof stays solid.
    ///
    /// Roof triangles near the path are cut into small pieces (vertex data, lightmap UVs included, is
    /// interpolated, so the lighting doesn't change) and sorted by whether they sit over the road.
    /// Works on the tunnel-cut meshes in the open scene. Run Color Rand and Buttrick first (it puts
    /// the roofs on Rand_Roof). Safe to run again; if the tunnels are rebuilt, run both again.
    /// </summary>
    public static class ShortcutRoofWindow
    {
        private const string DataPath = "Assets/CampusTrack/rand_shortcut.json";
        private const string MatDir = "Assets/CommodoreCircuit/Environment/Materials";
        private const string RoofName = "Rand_Roof";
        private const string WindowName = "Rand_Roof_Shortcut";
        // Extra width past the tunnel's half width, so the edge of the cut is never right over a racer.
        private const float Margin = 0.8f;
        // Pieces near the edge of the strip are cut down to about this size (m).
        private const float PieceSize = 0.75f;
        private const int MaxDepth = 16;

        [System.Serializable] private class Meta { public float tunnelHalfWidth; }
        [System.Serializable] private class Data { public Meta meta; public float[] centerline; }

        [MenuItem("CommodoreCircuit/Environment/Cut Shortcut Roof Window")]
        private static void Cut()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            Data data = json ? JsonUtility.FromJson<Data>(json.text) : null;
            if (data == null || data.centerline == null || data.centerline.Length < 4)
            {
                EditorUtility.DisplayDialog("Cut Shortcut Roof Window", $"Couldn't read the shortcut path from {DataPath}.", "OK");
                return;
            }
            var roofMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{RoofName}.mat");
            if (roofMat == null)
            {
                EditorUtility.DisplayDialog("Cut Shortcut Roof Window", $"Missing {MatDir}/{RoofName}.mat. Run Color Rand and Buttrick first.", "OK");
                return;
            }
            Material windowMat = WindowMaterial(roofMat);

            var path = new Vector2[data.centerline.Length / 2];
            for (int i = 0; i < path.Length; i++) path[i] = new Vector2(data.centerline[i * 2], data.centerline[i * 2 + 1]);
            float radius = (data.meta != null && data.meta.tunnelHalfWidth > 0f ? data.meta.tunnelHalfWidth : 5.5f) + Margin;

            int renderers = 0, windowTris = 0;
            var done = new HashSet<Mesh>();
            for (int s = 0; s < EditorSceneManager.sceneCount; s++)
            {
                var scene = EditorSceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                bool dirty = false;
                foreach (var go in scene.GetRootGameObjects())
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    int n = Process(r, windowMat, path, radius, done);
                    if (n < 0) continue;
                    renderers++;
                    windowTris += n;
                    dirty = true;
                }
                if (dirty) EditorSceneManager.MarkSceneDirty(scene);
            }
            AssetDatabase.SaveAssets();

            if (renderers == 0)
                EditorUtility.DisplayDialog("Cut Shortcut Roof Window",
                    "No Rand_Roof on a tunnel mesh in the open scene. Open Alumni Lawn Scenery and run Color Rand and Buttrick first.", "OK");
            else
                Debug.Log($"Cut Shortcut Roof Window: {windowTris} roof triangle(s) over the shortcut on {renderers} building(s). Save the scene.");
        }

        // A variant of Rand_Roof: identical, and follows any colour change made to Rand_Roof.
        private static Material WindowMaterial(Material roof)
        {
            string p = $"{MatDir}/{WindowName}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null) return m;
            m = new Material(roof) { name = WindowName };
            AssetDatabase.CreateAsset(m, p);
            m.parent = roof;
            EditorUtility.SetDirty(m);
            return m;
        }

        // Returns the number of window triangles, or -1 if this renderer isn't a Rand/Sarratt roof.
        private static int Process(MeshRenderer r, Material windowMat, Vector2[] path, float radius, HashSet<Mesh> done)
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return -1;
            Material[] mats = r.sharedMaterials;
            int roof = -1, window = -1;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].name == RoofName) roof = i;
                else if (mats[i].name == WindowName) window = i;
            }
            if (roof < 0) return -1;

            Mesh mesh = filter.sharedMesh;
            string assetPath = AssetDatabase.GetAssetPath(mesh);
            if (!assetPath.EndsWith(".asset") || !mesh.isReadable) return -1;   // only the tunnel-cut meshes
            if (done.Contains(mesh)) return -1;
            done.Add(mesh);

            var cutter = new Cutter(mesh, r.transform, path, radius);

            int subCount = mesh.subMeshCount;
            var subs = new List<int>[Mathf.Max(subCount, mats.Length)];
            for (int s = 0; s < subs.Length; s++) subs[s] = s < subCount ? new List<int>(mesh.GetTriangles(s)) : new List<int>();

            // Running again: put the old window back into the roof first.
            if (window >= 0 && window < subs.Length)
            {
                subs[roof].AddRange(subs[window]);
                subs[window].Clear();
            }
            else
            {
                window = subs.Length;
                System.Array.Resize(ref subs, subs.Length + 1);
                subs[window] = new List<int>();
                System.Array.Resize(ref mats, mats.Length + 1);
                mats[window] = windowMat;
            }

            List<int> roofTris = subs[roof];
            var keep = new List<int>();
            var over = new List<int>();
            for (int k = 0; k + 2 < roofTris.Count; k += 3)
                cutter.Split(roofTris[k], roofTris[k + 1], roofTris[k + 2], 0, keep, over);
            subs[roof] = keep;
            subs[window] = over;

            cutter.WriteTo(mesh, subs);
            EditorUtility.SetDirty(mesh);
            Undo.RecordObject(r, "Cut Shortcut Roof Window");
            r.sharedMaterials = mats;
            return over.Count / 3;
        }

        /// <summary>Cuts triangles near the path into small pieces, interpolating every vertex attribute.</summary>
        private class Cutter
        {
            private readonly Transform t;
            private readonly Vector2[] path;
            private readonly float radius;
            private readonly List<Vector3> pos = new List<Vector3>();
            private readonly List<Vector3> nrm = new List<Vector3>();
            private readonly List<Vector4> tan = new List<Vector4>();
            private readonly List<Color> col = new List<Color>();
            private readonly List<Vector4>[] uvs = new List<Vector4>[8];
            private readonly Dictionary<long, int> mids = new Dictionary<long, int>();

            public Cutter(Mesh mesh, Transform t, Vector2[] path, float radius)
            {
                this.t = t;
                this.path = path;
                this.radius = radius;
                mesh.GetVertices(pos);
                if (mesh.HasVertexAttribute(VertexAttribute.Normal)) mesh.GetNormals(nrm);
                if (mesh.HasVertexAttribute(VertexAttribute.Tangent)) mesh.GetTangents(tan);
                if (mesh.HasVertexAttribute(VertexAttribute.Color)) mesh.GetColors(col);
                for (int c = 0; c < 8; c++)
                {
                    if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + c)) continue;
                    uvs[c] = new List<Vector4>();
                    mesh.GetUVs(c, uvs[c]);
                }
            }

            public void Split(int a, int b, int c, int depth, List<int> keep, List<int> over)
            {
                Vector3 pa = t.TransformPoint(pos[a]), pb = t.TransformPoint(pos[b]), pc = t.TransformPoint(pos[c]);
                float ab = (pb - pa).magnitude, bc = (pc - pb).magnitude, ca = (pa - pc).magnitude;
                float longest = Mathf.Max(ab, Mathf.Max(bc, ca));
                Vector3 centre = (pa + pb + pc) / 3f;
                float d = DistanceToPath(new Vector2(centre.x, centre.z));

                // Every point of the triangle is within 'longest' of its centre.
                if (d > radius + longest) { Add(keep, a, b, c); return; }
                if (d < radius - longest) { Add(over, a, b, c); return; }
                if (longest <= PieceSize || depth >= MaxDepth) { Add(d <= radius ? over : keep, a, b, c); return; }

                if (ab >= bc && ab >= ca)
                {
                    int m = Mid(a, b);
                    Split(a, m, c, depth + 1, keep, over);
                    Split(m, b, c, depth + 1, keep, over);
                }
                else if (bc >= ca)
                {
                    int m = Mid(b, c);
                    Split(a, b, m, depth + 1, keep, over);
                    Split(a, m, c, depth + 1, keep, over);
                }
                else
                {
                    int m = Mid(c, a);
                    Split(a, b, m, depth + 1, keep, over);
                    Split(m, b, c, depth + 1, keep, over);
                }
            }

            private static void Add(List<int> into, int a, int b, int c)
            {
                into.Add(a);
                into.Add(b);
                into.Add(c);
            }

            private int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mids.TryGetValue(key, out int i)) return i;
                i = pos.Count;
                pos.Add((pos[a] + pos[b]) * 0.5f);
                if (nrm.Count > 0) nrm.Add(((nrm[a] + nrm[b]) * 0.5f).normalized);
                if (tan.Count > 0)
                {
                    Vector4 tv = (tan[a] + tan[b]) * 0.5f;
                    Vector3 dir = new Vector3(tv.x, tv.y, tv.z).normalized;
                    tan.Add(new Vector4(dir.x, dir.y, dir.z, tan[a].w));
                }
                if (col.Count > 0) col.Add(Color.Lerp(col[a], col[b], 0.5f));
                foreach (var uv in uvs)
                    if (uv != null) uv.Add((uv[a] + uv[b]) * 0.5f);
                mids[key] = i;
                return i;
            }

            private float DistanceToPath(Vector2 p)
            {
                float best = float.PositiveInfinity;
                for (int i = 0; i + 1 < path.Length; i++)
                {
                    Vector2 a = path[i], ab = path[i + 1] - a;
                    float len = ab.sqrMagnitude;
                    float u = len > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len) : 0f;
                    best = Mathf.Min(best, (p - (a + ab * u)).sqrMagnitude);
                }
                return Mathf.Sqrt(best);
            }

            public void WriteTo(Mesh mesh, List<int>[] subs)
            {
                mesh.Clear();
                mesh.indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(pos);
                if (nrm.Count > 0) mesh.SetNormals(nrm);
                if (tan.Count > 0) mesh.SetTangents(tan);
                if (col.Count > 0) mesh.SetColors(col);
                for (int c = 0; c < 8; c++)
                    if (uvs[c] != null) mesh.SetUVs(c, uvs[c]);
                mesh.subMeshCount = subs.Length;
                for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
            }
        }
    }
}
