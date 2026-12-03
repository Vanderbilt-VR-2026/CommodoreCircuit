using System.Collections.Generic;
using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// Collects flat-shaded, vertex-coloured shapes (jittered icospheres, boxes, cylinders, limbs)
    /// into one mesh. Every triangle gets its own vertices, so normals come out faceted.
    /// All shapes are convex, so winding is fixed up to point away from the shape's centre.
    /// </summary>
    internal class LowPolyMesh
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<int> triangles = new List<int>();

        private static readonly float T = (1f + Mathf.Sqrt(5f)) / 2f;
        private static readonly Vector3[] IcoVertices =
        {
            new Vector3(-1, T, 0), new Vector3(1, T, 0), new Vector3(-1, -T, 0), new Vector3(1, -T, 0),
            new Vector3(0, -1, T), new Vector3(0, 1, T), new Vector3(0, -1, -T), new Vector3(0, 1, -T),
            new Vector3(T, 0, -1), new Vector3(T, 0, 1), new Vector3(-T, 0, -1), new Vector3(-T, 0, 1),
        };
        private static readonly int[] IcoFaces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };

        public static Matrix4x4 M(Vector3 position, Vector3 scale) => Matrix4x4.TRS(position, Quaternion.identity, scale);
        public static Matrix4x4 M(Vector3 position, Quaternion rotation, Vector3 scale) => Matrix4x4.TRS(position, rotation, scale);

        // One triangle, wound so its normal points away from 'centre'.
        private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 centre, Color32 color)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            Vector3 mid = (a + b + c) / 3f;
            if (Vector3.Dot(normal, mid - centre) < 0f) { Vector3 t = b; b = c; c = t; }
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            colors.Add(color); colors.Add(color); colors.Add(color);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 centre, Color32 color)
        {
            Tri(a, b, c, centre, color);
            Tri(a, c, d, centre, color);
        }

        private static float Hash(Vector3 p, int seed)
        {
            float x = Mathf.Round(p.x * 1000f), y = Mathf.Round(p.y * 1000f), z = Mathf.Round(p.z * 1000f);
            float s = Mathf.Sin(x * 12.9898f + y * 78.233f + z * 37.719f + seed * 4.1414f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        /// <summary>A faceted blob: an icosphere with its points nudged in and out by 'jitter' (0.05 = 5%).</summary>
        public void Sphere(Matrix4x4 m, Color color, float jitter = 0f, int seed = 0)
        {
            Vector3 centre = m.MultiplyPoint3x4(Vector3.zero);
            for (int f = 0; f < IcoFaces.Length; f += 3)
            {
                Vector3 a = IcoVertices[IcoFaces[f]].normalized;
                Vector3 b = IcoVertices[IcoFaces[f + 1]].normalized;
                Vector3 c = IcoVertices[IcoFaces[f + 2]].normalized;
                Vector3 ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                SphereTri(m, centre, a, ab, ca, color, jitter, seed);
                SphereTri(m, centre, b, bc, ab, color, jitter, seed);
                SphereTri(m, centre, c, ca, bc, color, jitter, seed);
                SphereTri(m, centre, ab, bc, ca, color, jitter, seed);
            }
        }

        private void SphereTri(Matrix4x4 m, Vector3 centre, Vector3 a, Vector3 b, Vector3 c, Color color, float jitter, int seed)
        {
            Tri(m.MultiplyPoint3x4(Jitter(a, jitter, seed)), m.MultiplyPoint3x4(Jitter(b, jitter, seed)),
                m.MultiplyPoint3x4(Jitter(c, jitter, seed)), centre, color);
        }

        private static Vector3 Jitter(Vector3 p, float jitter, int seed) =>
            jitter <= 0f ? p : p * (1f + jitter * (Hash(p, seed) - 0.5f) * 2f);

        /// <summary>A box of the given size centred on the matrix origin.</summary>
        public void Box(Matrix4x4 m, Vector3 size, Color color)
        {
            Vector3 h = size * 0.5f;
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++)
                p[i] = m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
            Vector3 centre = m.MultiplyPoint3x4(Vector3.zero);
            Quad(p[0], p[1], p[3], p[2], centre, color);   // -Z
            Quad(p[4], p[5], p[7], p[6], centre, color);   // +Z
            Quad(p[0], p[1], p[5], p[4], centre, color);   // -Y
            Quad(p[2], p[3], p[7], p[6], centre, color);   // +Y
            Quad(p[0], p[2], p[6], p[4], centre, color);   // -X
            Quad(p[1], p[3], p[7], p[5], centre, color);   // +X
        }

        /// <summary>A (tapered) prism standing on the matrix origin and rising along local +Y.</summary>
        public void Cylinder(Matrix4x4 m, float radiusBottom, float radiusTop, float height, int sides, Color color)
        {
            Vector3 centre = m.MultiplyPoint3x4(new Vector3(0f, height * 0.5f, 0f));
            Vector3 bottomMid = m.MultiplyPoint3x4(Vector3.zero);
            Vector3 topMid = m.MultiplyPoint3x4(new Vector3(0f, height, 0f));
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 b0 = m.MultiplyPoint3x4(new Vector3(Mathf.Cos(a0) * radiusBottom, 0f, Mathf.Sin(a0) * radiusBottom));
                Vector3 b1 = m.MultiplyPoint3x4(new Vector3(Mathf.Cos(a1) * radiusBottom, 0f, Mathf.Sin(a1) * radiusBottom));
                Vector3 t0 = m.MultiplyPoint3x4(new Vector3(Mathf.Cos(a0) * radiusTop, height, Mathf.Sin(a0) * radiusTop));
                Vector3 t1 = m.MultiplyPoint3x4(new Vector3(Mathf.Cos(a1) * radiusTop, height, Mathf.Sin(a1) * radiusTop));
                Quad(b0, b1, t1, t0, centre, color);
                Tri(bottomMid, b0, b1, centre, color);
                Tri(topMid, t0, t1, centre, color);
            }
        }

        /// <summary>A straight limb from point a to point b.</summary>
        public void Limb(Vector3 a, Vector3 b, float radiusA, float radiusB, int sides, Color color)
        {
            Vector3 span = b - a;
            if (span.sqrMagnitude < 1e-6f) return;
            Cylinder(Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, span), Vector3.one), radiusA, radiusB, span.magnitude, sides, color);
        }

        /// <summary>Copies everything from another LowPolyMesh into this one.</summary>
        public void Append(LowPolyMesh other)
        {
            int offset = vertices.Count;
            vertices.AddRange(other.vertices);
            colors.AddRange(other.colors);
            foreach (int t in other.triangles) triangles.Add(t + offset);
        }

        /// <summary>Copies everything from another LowPolyMesh into this one, moved by 'm'.</summary>
        public void Append(LowPolyMesh other, Matrix4x4 m)
        {
            int offset = vertices.Count;
            foreach (var v in other.vertices) vertices.Add(m.MultiplyPoint3x4(v));
            colors.AddRange(other.colors);
            foreach (int t in other.triangles) triangles.Add(t + offset);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
