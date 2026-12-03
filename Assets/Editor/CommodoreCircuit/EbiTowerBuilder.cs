using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Environment > Build EBI Tower
    ///
    /// The E. Bronson Ingram College tower (from the two photos in Images): a Collegiate Gothic
    /// octagon, about 33 m tall.
    ///   - limestone plinth, then a brick shaft with limestone quoins up every corner and stone
    ///     string courses between the stages,
    ///   - paired windows in stone surrounds low down, tall pointed lancets above,
    ///   - a limestone belfry with a pointed-arch opening on every face,
    ///   - corner buttresses rising into pinnacles, and a crenellated crown.
    /// One mesh, the shared CampusScenery materials (brick, limestone, windows), no collider
    /// (scenery is visual only), static for batching and lightmaps.
    ///
    /// It's built where the Scene view is looking: frame the spot (a corner of the campus) in
    /// the Scene view, then run this. Running it again moves/replaces the "EBI Tower" object.
    /// </summary>
    public static class EbiTowerBuilder
    {
        private const string MatDir = "Assets/CampusScenery/Materials";
        private const string MeshPath = "Assets/CampusScenery/Meshes/EBI Tower.asset";
        private const string ObjectName = "EBI Tower";

        // Plan: an octagon measured by its apothem (centre to the middle of a face).
        private const float Shaft = 4f, Plinth = 4.3f, Belfry = 3.8f;
        private static readonly float Tan = Mathf.Tan(22.5f * Mathf.Deg2Rad);

        [MenuItem("CommodoreCircuit/Environment/Build EBI Tower")]
        private static void Build()
        {
            var view = SceneView.lastActiveSceneView;
            Vector3 at = view ? view.pivot : Vector3.zero;
            // Stand it on the ground under that point: the lowest surface there, not a roof,
            // canopy or anything else in between (the ground isn't always at y = 0).
            at.y = 0f;
            float lowest = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(new Vector3(at.x, 200f, at.z), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore))
                lowest = Mathf.Min(lowest, hit.point.y);
            if (lowest < float.MaxValue) at.y = lowest;

            GameObject tower = Create(at);
            var mesh = tower.GetComponent<MeshFilter>().sharedMesh;
            EditorUtility.DisplayDialog("EBI Tower",
                $"Built the EBI tower at {at.x:0}, {at.z:0} ({mesh.vertexCount:N0} vertices).\n\n" +
                "Move or turn it like any object, or run Merge EBI Tower Into Its Building. Save the scene (Cmd+S).", "OK");
        }

        /// <summary>Builds the tower mesh and a fresh "EBI Tower" object standing at <paramref name="at"/>.</summary>
        internal static GameObject Create(Vector3 at)
        {
            var mb = new MeshB();
            Tower(mb);
            Mesh mesh = mb.Build("EBI Tower");
            AssetDatabase.DeleteAsset(MeshPath);
            AssetDatabase.CreateAsset(mesh, MeshPath);

            var scene = EditorSceneManager.GetActiveScene();
            foreach (var go in scene.GetRootGameObjects())
            {
                Transform old = go.name == ObjectName ? go.transform : go.transform.Find("Buildings/" + ObjectName);
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
            }
            var tower = new GameObject(ObjectName);
            Undo.RegisterCreatedObjectUndo(tower, "Build EBI Tower");
            // With the other buildings when there's a scenery Buildings folder.
            var scenery = GameObject.Find("Alumni Lawn Scenery");
            Transform buildings = scenery ? scenery.transform.Find("Buildings") : null;
            if (buildings) tower.transform.SetParent(buildings, true);
            tower.transform.position = at;
            tower.AddComponent<MeshFilter>().sharedMesh = mesh;
            tower.AddComponent<MeshRenderer>().sharedMaterials = mb.Materials(MatDir);
            GameObjectUtility.SetStaticEditorFlags(tower, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic);

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = tower;
            return tower;
        }

        // ------------------------------------------------------------------ the tower

        private static void Tower(MeshB mb)
        {
            // Plinth and shaft.
            Prism(mb, "Limestone", Plinth, 0f, 1.2f, true);
            Prism(mb, "Brick", Shaft, 1.2f, 21.2f, false);
            foreach (var (y0, y1) in new[] { (7f, 7.35f), (13f, 13.4f) }) Prism(mb, "Limestone", Shaft + 0.12f, y0, y1, true);
            Prism(mb, "Limestone", Shaft + 0.25f, 20.9f, 21.9f, true);   // cornice under the belfry

            // Quoins: stone blocks up each corner, alternately long and short on either face.
            for (int c = 0; c < 8; c++)
            {
                for (float y = 1.2f; y < 20.9f; y += 0.7f)
                {
                    bool longOne = Mathf.RoundToInt((y - 1.2f) / 0.7f) % 2 == 0;
                    float len = longOne ? 0.75f : 0.4f;
                    Corner(mb, c, Shaft, y, Mathf.Min(y + 0.62f, 20.9f), len, 0.06f);
                }
            }

            for (int f = 0; f < 8; f++)
            {
                // Paired windows in stone surrounds, two storeys of them.
                foreach (float y in new[] { 3.4f, 8.6f })
                {
                    Window(mb, f, Shaft, 0f, y, 1.3f, 2.2f, pointed: false, mullion: true);
                }
                // Tall lancet.
                Window(mb, f, Shaft, 0f, 14.1f, 1.3f, 5.6f, pointed: true, mullion: true);
            }

            // Belfry: limestone, a pointed opening per face, buttresses into pinnacles.
            Prism(mb, "Limestone", Belfry, 21.9f, 28.6f, false);
            for (int f = 0; f < 8; f++) Window(mb, f, Belfry, 0f, 22.7f, 1.7f, 5.2f, pointed: true, mullion: true, recessed: true);
            for (int c = 0; c < 8; c++)
            {
                Vector2 v = Vertex(c, Belfry + 0.1f);
                mb.Box("Limestone", v, 0.7f, 0.7f, 21.9f, 31.4f, CornerYaw(c));
                Pyramid(mb, "Limestone", v, 0.36f, 31.4f, 33.6f, CornerYaw(c));
            }

            // Crown: parapet, a merlon row on each face, flat roof inside.
            Prism(mb, "Limestone", Belfry + 0.2f, 28.6f, 29.9f, true);
            Cap(mb, "RoofFlat", Belfry - 0.2f, 29.5f);
            for (int f = 0; f < 8; f++)
                for (int k = -1; k <= 1; k++)
                    FaceBox(mb, "Limestone", f, Belfry + 0.05f, k * 0.95f, 29.9f, 30.85f, 0.5f, 0.45f);
        }

        // ------------------------------------------------------------------ octagon helpers

        // Face f's outward direction and the direction along it, in plan.
        private static Vector2 Normal(int f) { float a = f * 45f * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(a), Mathf.Cos(a)); }
        private static Vector2 Along(int f) { Vector2 n = Normal(f); return new Vector2(n.y, -n.x); }
        private static float Half(float apothem) => apothem * Tan;   // half a face's width
        private static Vector2 Vertex(int c, float apothem) => Normal(c) * apothem + Along(c) * Half(apothem);
        private static float CornerYaw(int c) => -(c * 45f + 22.5f) * Mathf.Deg2Rad;

        private static Vector3 P(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // An octagonal prism's walls (and its top when capped).
        private static void Prism(MeshB mb, string mat, float apothem, float y0, float y1, bool cap)
        {
            for (int f = 0; f < 8; f++)
            {
                Vector2 a = Vertex((f + 7) % 8, apothem), b = Vertex(f, apothem), n = Normal(f);
                mb.Quad(mat, P(a, y0), P(b, y0), P(b, y1), P(a, y1), new Vector3(n.x, 0f, n.y));
            }
            if (cap) Cap(mb, mat, apothem, y1);
        }

        private static void Cap(MeshB mb, string mat, float apothem, float y)
        {
            for (int f = 0; f < 8; f++)
                mb.Tri(mat, new Vector3(0f, y, 0f), P(Vertex((f + 7) % 8, apothem), y), P(Vertex(f, apothem), y), Vector3.up);
        }

        // A stone block wrapping corner c, reaching len along both faces, standing out by out.
        private static void Corner(MeshB mb, int c, float apothem, float y0, float y1, float len, float out_)
        {
            Vector2 v = Vertex(c, apothem);
            foreach (int f in new[] { c, (c + 1) % 8 })
            {
                Vector2 n = Normal(f), t = Along(f);
                Vector2 toward = (f == c ? -t : t);        // from the corner along face f
                Vector2 center = v + toward * len * 0.5f + n * out_ * 0.5f;
                float yaw = Mathf.Atan2(t.y, t.x);
                mb.Box("Limestone", center, len, out_ + 0.02f, y0, y1, yaw);
            }
        }

        // A small box sat on face f: offset x along it, standing out depth from the face.
        private static void FaceBox(MeshB mb, string mat, int f, float apothem, float x, float y0, float y1, float width, float depth)
        {
            Vector2 n = Normal(f), t = Along(f);
            Vector2 c = n * (apothem - depth * 0.5f) + t * x;
            mb.Box(mat, c, width, depth, y0, y1, Mathf.Atan2(t.y, t.x));
        }

        // A window on face f: glass (a pointed arch or a rectangle) in a raised stone surround,
        // with a stone mullion down the middle. Recessed: a deeper surround, for the belfry openings.
        private static void Window(MeshB mb, int f, float apothem, float x, float sill, float width, float height,
            bool pointed, bool mullion, bool recessed = false)
        {
            Vector2 n = Normal(f), t = Along(f);
            Vector3 n3 = new Vector3(n.x, 0f, n.y);
            List<Vector2> outline = Outline(width, height, pointed);          // (across, up) on the face
            List<Vector2> frame = Outline(width + 0.4f, height + 0.25f, pointed);
            float face = apothem;
            Vector3 At(Vector2 q, float outBy, float dy = 0f)
            {
                Vector2 p = n * (face + outBy) + t * (x + q.x);
                return new Vector3(p.x, sill + q.y + dy, p.y);
            }

            // Stone surround: a band between the frame and the glass outline, proud of the wall
            // (deeper round the belfry's big openings, so they read as set back into the stone).
            float proud = recessed ? 0.16f : 0.05f;
            for (int i = 0; i < outline.Count; i++)
            {
                int j = (i + 1) % outline.Count;
                mb.Quad("Limestone", At(frame[i], proud, -0.12f), At(frame[j], proud, -0.12f), At(outline[j], proud), At(outline[i], proud), n3);
                if (recessed)   // the surround's inner edge, from its face back to the glass
                    mb.Quad("Limestone", At(outline[i], proud), At(outline[j], proud), At(outline[j], 0.03f), At(outline[i], 0.03f),
                        -(At(outline[i], 0f) - At(new Vector2(0f, height * 0.45f), 0f)).normalized);
            }
            // Glass on the wall face, fanned from the middle (the outlines are convex).
            Vector2 mid = new Vector2(0f, height * 0.45f);
            for (int i = 0; i < outline.Count; i++)
                mb.Tri("Windows", At(mid, 0.03f), At(outline[i], 0.03f), At(outline[(i + 1) % outline.Count], 0.03f), n3);
            if (mullion)
            {
                float top = pointed ? height - width * 0.5f : height;
                Vector2 c = n * (face + 0.04f) + t * x;
                mb.Box("Limestone", c, 0.1f, 0.12f, sill, sill + top, Mathf.Atan2(t.y, t.x));
                if (!pointed || height > 4f)   // a transom across the tall ones
                {
                    float ty = sill + top * (pointed ? 0.55f : 0.5f);
                    mb.Box("Limestone", c, width, 0.12f, ty - 0.05f, ty + 0.05f, Mathf.Atan2(t.y, t.x));
                }
            }
        }

        // Counter-clockwise outline (seen from outside) of a window: rectangle, or rectangle with an
        // equilateral pointed arch on top. (x across the face, y up from the sill.)
        private static List<Vector2> Outline(float w, float h, bool pointed)
        {
            float hw = w / 2f;
            var pts = new List<Vector2> { new Vector2(-hw, 0f), new Vector2(hw, 0f) };
            if (!pointed)
            {
                pts.Add(new Vector2(hw, h));
                pts.Add(new Vector2(-hw, h));
                return pts;
            }
            float spring = h - w * 0.866f;
            const int seg = 6;
            // Right side: an arc centred on the left springing point, up to the apex; then the left.
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(0f, 60f, i / (float)seg) * Mathf.Deg2Rad;
                pts.Add(new Vector2(-hw + w * Mathf.Cos(a), spring + w * Mathf.Sin(a)));
            }
            for (int i = seg - 1; i >= 0; i--)
            {
                float a = Mathf.Lerp(0f, 60f, i / (float)seg) * Mathf.Deg2Rad;
                pts.Add(new Vector2(hw - w * Mathf.Cos(a), spring + w * Mathf.Sin(a)));
            }
            return pts;
        }

        private static void Pyramid(MeshB mb, string mat, Vector2 c, float half, float y0, float y1, float yaw)
        {
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            var q = new List<Vector2>();
            foreach (var (x, z) in new[] { (-half, -half), (half, -half), (half, half), (-half, half) })
                q.Add(new Vector2(c.x + cs * x - sn * z, c.y + sn * x + cs * z));
            Vector3 apex = new Vector3(c.x, y1, c.y);
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = q[i], b = q[(i + 1) % 4], mid = (a + b) * 0.5f - c;
                mb.Tri(mat, P(a, y0), P(b, y0), apex, new Vector3(mid.x, half, mid.y));
            }
        }

        // ------------------------------------------------------------------ mesh writer

        private class MeshB
        {
            private readonly List<Vector3> verts = new List<Vector3>();
            private readonly Dictionary<string, List<int>> subs = new Dictionary<string, List<int>>();
            private readonly List<string> order = new List<string>();

            public void Tri(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                // Front faces wind clockwise seen from outside (cross product along the normal).
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { Vector3 s = b; b = c; c = s; }
                if (!subs.TryGetValue(mat, out var list)) { list = subs[mat] = new List<int>(); order.Add(mat); }
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                list.Add(i); list.Add(i + 1); list.Add(i + 2);
            }

            public void Quad(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                Tri(mat, a, b, c, n);
                Tri(mat, a, c, d, n);
            }

            // A box standing from y0 to y1, sx along its yaw direction and sz across it.
            public void Box(string mat, Vector2 c, float sx, float sz, float y0, float y1, float yaw)
            {
                float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
                var q = new Vector2[4];
                var corners = new[] { (-sx / 2, -sz / 2), (sx / 2, -sz / 2), (sx / 2, sz / 2), (-sx / 2, sz / 2) };
                for (int i = 0; i < 4; i++) q[i] = new Vector2(c.x + cs * corners[i].Item1 - sn * corners[i].Item2, c.y + sn * corners[i].Item1 + cs * corners[i].Item2);
                for (int i = 0; i < 4; i++)
                {
                    Vector2 a = q[i], b = q[(i + 1) % 4], mid = (a + b) * 0.5f - c;
                    Quad(mat, P(a, y0), P(b, y0), P(b, y1), P(a, y1), new Vector3(mid.x, 0f, mid.y));
                }
                Quad(mat, P(q[0], y1), P(q[1], y1), P(q[2], y1), P(q[3], y1), Vector3.up);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(verts);
                mesh.subMeshCount = order.Count;
                for (int s = 0; s < order.Count; s++) mesh.SetTriangles(subs[order[s]], s);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                LightmapUVs.Generate(mesh);
                return mesh;
            }

            public Material[] Materials(string dir)
            {
                var mats = new Material[order.Count];
                for (int s = 0; s < order.Count; s++)
                    mats[s] = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{order[s]}.mat")
                              ?? AssetDatabase.LoadAssetAtPath<Material>($"{dir}/Limestone.mat");
                return mats;
            }
        }
    }
}
