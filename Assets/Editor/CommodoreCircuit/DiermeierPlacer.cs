using System.IO;
using System.Linq;
using CommodoreCircuit.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Lobby > Place Diermeier
    ///
    /// Stands the Chancellor Diermeier model at the classroom lectern in the open Lobby Scene,
    /// facing the room: scaled to real height, feet on the floor, behind the lectern (between it
    /// and the chalkboard), with <see cref="ChancellorAvatar"/> for breathing, swaying and turning
    /// to look at you. Lit by the lobby's light probes, so it fits the baked lighting.
    ///
    /// The model: the .fbx (or a prefab made from it) in Assets/Art/People/Diermeier, or the
    /// model selected in the Project window. Running it again replaces him.
    /// </summary>
    public static class DiermeierPlacer
    {
        private const string ModelFolder = "Assets/Art/People/Diermeier";
        private const string ObjectName = "Chancellor Diermeier";
        private const float Height = 1.9f;             // metres, top of head: he's tall
        private const float BehindLectern = 0.42f;     // from the lectern's centre toward the board
        // A waist-up model is sized by its width: shoulder to shoulder with arms down is about
        // 0.27 of a man's height. Where it ends (the jacket hem) must land in a believable range.
        private const float WidthToHeight = 0.27f;
        private const float MinHem = 0.8f, MaxHem = 1.05f;
        private const int TriangleWarning = 60000;     // Quest budget for one character
        private const string GeneratedFolder = ModelFolder + "/Generated";
        private static readonly Color SuitGrey = new Color32(0x54, 0x54, 0x57, 0xFF);   // his suit, from the photo
        private static readonly Color ShoeBlack = new Color32(0x14, 0x13, 0x12, 0xFF);

        [MenuItem("CommodoreCircuit/Lobby/Place Diermeier")]
        private static void Place()
        {
            GameObject model = FindModel();
            if (!model)
            {
                EnsureFolder();
                EditorUtility.DisplayDialog("Place Diermeier",
                    $"No model found. Put the exported .fbx in {ModelFolder} (or select it in the Project window) and run this again.", "OK");
                return;
            }

            GameObject classroom = GameObject.Find("Classroom");
            Transform lectern = classroom ? classroom.transform.Find("Lectern") : null;
            if (!lectern)
            {
                EditorUtility.DisplayDialog("Place Diermeier", "Open the Lobby Scene first (it needs Classroom > Lectern).", "OK");
                return;
            }

            Transform old = classroom.transform.Find(ObjectName);
            if (old) Undo.DestroyObjectImmediate(old.gameObject);

            // A plain holder does the placing, turning and sizing. The model goes inside it untouched:
            // exported models often stand themselves up with a rotation on their own root (Tripo's
            // is -90 degrees on X), and overwriting that tips them over.
            var him = new GameObject(ObjectName);
            Undo.RegisterCreatedObjectUndo(him, "Place Diermeier");
            him.transform.SetParent(classroom.transform, false);
            // Characters face +Z; the room is toward -Z from the front wall, so turn him round.
            him.transform.SetPositionAndRotation(
                new Vector3(lectern.position.x, 0f, lectern.position.z + BehindLectern),
                Quaternion.Euler(0f, 180f, 0f));
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, classroom.scene);
            body.transform.SetParent(him.transform, false);

            // Real height, feet on the floor. A waist-up model (from a waist-up photo) is barely
            // taller than it is wide: size it as an upper body with the head at his real height,
            // and give him legs down to the floor.
            Bounds b = RenderBounds(him);
            bool upperBody = false;
            float floorY = lectern.position.y;
            if (b.size.y > 0.01f)
            {
                upperBody = b.size.y < Mathf.Max(b.size.x, b.size.z) * 1.6f;
                float tall = Height;
                if (upperBody)
                {
                    float hem = Height - b.size.y * (Height * WidthToHeight / b.size.x);
                    tall = Height - Mathf.Clamp(hem, MinHem, MaxHem);
                }
                him.transform.localScale = Vector3.one * (tall / b.size.y);
                b = RenderBounds(him);
                him.transform.position += Vector3.up * (floorY + Height - b.max.y);
                // Centre him on the spot (models are often off-centre).
                b = RenderBounds(him);
                Vector3 off = him.transform.position - b.center;
                him.transform.position += new Vector3(off.x, 0f, off.z);
                b = RenderBounds(him);
            }
            if (upperBody) AddLegs(him, new Vector3(b.center.x, floorY, b.center.z), b.min.y - floorY);

            // Moving parts in a baked room: probes light him, he doesn't go into the lightmaps.
            int triangles = 0;
            foreach (var r in him.GetComponentsInChildren<Renderer>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
                Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh) triangles += (int)Enumerable.Range(0, mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i) / 3);
            }
            foreach (var smr in him.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = false;

            him.AddComponent<ChancellorAvatar>();
            EditorSceneManager.MarkSceneDirty(classroom.scene);
            Selection.activeGameObject = him;

            string warn = triangles > TriangleWarning
                ? $"\n\nHe has {triangles:N0} triangles, heavy for Quest. Re-export with fewer polygons (around 20-30k) if the lobby frame rate drops."
                : "";
            EditorUtility.DisplayDialog("Place Diermeier",
                $"Placed {model.name} at the lectern as a {(upperBody ? "waist-up" : "full-body")} figure ({triangles:N0} triangles).\n\nIf he faces the board, run CommodoreCircuit > Lobby > Turn Diermeier Around. Save the scene (Cmd+S).{warn}", "OK");
        }

        /// <summary>
        /// For a model that came out facing backwards: turns him to face the room, but keeps the
        /// generated legs and shoes pointing the way his face now points.
        /// </summary>
        [MenuItem("CommodoreCircuit/Lobby/Turn Diermeier Around")]
        private static void TurnAround()
        {
            GameObject classroom = GameObject.Find("Classroom");
            Transform him = classroom ? classroom.transform.Find(ObjectName) : null;
            if (!him)
            {
                EditorUtility.DisplayDialog("Turn Diermeier Around", "Place him first (CommodoreCircuit > Lobby > Place Diermeier).", "OK");
                return;
            }
            Undo.RecordObject(him, "Turn Diermeier Around");
            Transform legs = him.Find("Legs");
            // Turn about the middle of his feet (the model's own origin may be off to one side).
            Vector3 pivot = legs ? legs.position : him.position;
            Vector3 legsPos = pivot;
            Quaternion legsRot = legs ? legs.rotation : Quaternion.identity;
            him.RotateAround(new Vector3(pivot.x, 0f, pivot.z), Vector3.up, 180f);
            if (legs)
            {
                // The legs stay put in the world: they already face the room.
                Undo.RecordObject(legs, "Turn Diermeier Around");
                legs.SetPositionAndRotation(legsPos, legsRot);
            }
            EditorSceneManager.MarkSceneDirty(him.gameObject.scene);
        }

        // ------------------------------------------------------------------ legs

        // Suit trousers and dress shoes from the floor up into the jacket, standing straight under
        // him, in his facing. Children of him, so they turn and breathe with the rest of him.
        private static void AddLegs(GameObject him, Vector3 feet, float hem)
        {
            EnsureFolder(GeneratedFolder);
            float s = Height / 1.83f;   // proportions below are for a 1.83 m man
            Material trousers = Mat("Diermeier Trousers", SuitGrey, 0.22f);
            Material shoes = Mat("Diermeier Shoes", ShoeBlack, 0.62f);

            var legs = new GameObject("Legs");
            Undo.RegisterCreatedObjectUndo(legs, "Place Diermeier");
            legs.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(him.transform.forward, Vector3.up));

            // Fill the jacket: the trousers start as wide and deep as the bottom of the jacket
            // actually is (measured off the model), two legs side by side, centred under it.
            MeasureHem(him, legs.transform, hem, s, out float hemCenterX, out float hemCenterZ, out float hemWidth, out float hemDepth);
            legs.transform.position += legs.transform.rotation * new Vector3(hemCenterX, 0f, hemCenterZ);
            legs.transform.SetParent(him.transform, true);
            float legX = hemWidth * 0.25f;
            Mesh leg = Save(TrouserLeg(hem + 0.07f * s, s, legX * 1.04f, hemDepth * 0.48f), "Diermeier Trouser Leg");

            foreach (float side in new[] { -1f, 1f })
            {
                var trouser = new GameObject(side < 0f ? "Trouser Left" : "Trouser Right");
                trouser.transform.SetParent(legs.transform, false);
                trouser.transform.localPosition = new Vector3(side * legX, 0f, 0f);
                trouser.AddComponent<MeshFilter>().sharedMesh = leg;
                trouser.AddComponent<MeshRenderer>().sharedMaterial = trousers;

                // A dress shoe: a long rounded toe box on a thin sole, pointing a touch outward.
                var shoe = new GameObject(side < 0f ? "Shoe Left" : "Shoe Right");
                shoe.transform.SetParent(legs.transform, false);
                shoe.transform.localPosition = new Vector3(side * (legX + 0.01f * s), 0f, 0.045f * s);
                shoe.transform.localRotation = Quaternion.Euler(0f, side * 6f, 0f);
                Part(PrimitiveType.Sphere, "Upper", shoe.transform, new Vector3(0f, 0.04f, 0f) * s, new Vector3(0.1f, 0.095f, 0.29f) * s, shoes);
                Part(PrimitiveType.Cube, "Sole", shoe.transform, new Vector3(0f, 0.008f, 0f) * s, new Vector3(0.095f, 0.016f, 0.27f) * s, shoes);
                Part(PrimitiveType.Cube, "Heel", shoe.transform, new Vector3(0f, 0.018f, -0.1f) * s, new Vector3(0.075f, 0.036f, 0.07f) * s, shoes);
            }
        }

        // Where the bottom of the jacket is and how big, in the legs' frame (x across him, z forward):
        // the vertices in the lowest few centimetres of the model. Hands hanging beside the jacket
        // would make it look too wide, so only the run of filled space around the middle counts.
        private static void MeasureHem(GameObject him, Transform frame, float hem, float s,
            out float centerX, out float centerZ, out float width, out float depth)
        {
            centerX = centerZ = 0f;
            // Fallback if the mesh can't be read: in proportion to his width, arms included.
            Bounds all = RenderBounds(him);
            width = Mathf.Clamp(all.size.x * 0.72f, 0.3f * s, 0.6f * s);
            depth = Mathf.Clamp(all.size.z * 0.8f, 0.2f * s, 0.4f * s);
            Matrix4x4 toFrame = frame.worldToLocalMatrix;
            var xs = new System.Collections.Generic.List<float>();
            var zs = new System.Collections.Generic.List<float>();
            float band = 0.05f * s;
            foreach (var mf in him.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = mf.sharedMesh;
                if (!mesh) continue;
                Vector3[] v;
                try { v = mesh.vertices; } catch { continue; }
                Matrix4x4 m = toFrame * mf.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = m.MultiplyPoint3x4(v[i]);
                    if (p.y > hem + band) continue;
                    xs.Add(p.x);
                    zs.Add(p.z);
                }
            }
            if (xs.Count < 20)
            {
                Debug.Log($"[Diermeier] Couldn't read the jacket's shape; trousers sized from his width ({width:0.00} m).");
                return;
            }

            // Occupancy across, in 1 cm bins; grow out from the middle until a real gap.
            float xMin = float.MaxValue, xMax = float.MinValue;
            foreach (float x in xs) { xMin = Mathf.Min(xMin, x); xMax = Mathf.Max(xMax, x); }
            int bins = Mathf.Max(1, Mathf.CeilToInt((xMax - xMin) / 0.01f) + 1);
            var filled = new bool[bins];
            foreach (float x in xs) filled[Mathf.Clamp(Mathf.FloorToInt((x - xMin) / 0.01f), 0, bins - 1)] = true;
            var sorted = new System.Collections.Generic.List<float>(xs);
            sorted.Sort();
            int mid = Mathf.Clamp(Mathf.FloorToInt((sorted[sorted.Count / 2] - xMin) / 0.01f), 0, bins - 1);
            int lo = mid, hi = mid;
            while (lo > 0 && (filled[lo - 1] || (lo > 1 && filled[lo - 2]))) lo--;
            while (hi < bins - 1 && (filled[hi + 1] || (hi < bins - 2 && filled[hi + 2]))) hi++;
            float left = xMin + lo * 0.01f, right = xMin + (hi + 1) * 0.01f;

            float zMin = float.MaxValue, zMax = float.MinValue;
            for (int i = 0; i < xs.Count; i++)
            {
                if (xs[i] < left || xs[i] > right) continue;
                zMin = Mathf.Min(zMin, zs[i]);
                zMax = Mathf.Max(zMax, zs[i]);
            }
            // Keep it to a believable range, in case the model's bottom is odd.
            width = Mathf.Clamp(right - left, 0.3f * s, 0.6f * s);
            depth = Mathf.Clamp(zMax - zMin, 0.2f * s, 0.4f * s);
            centerX = (left + right) * 0.5f;
            centerZ = (zMin + zMax) * 0.5f;
            Debug.Log($"[Diermeier] Jacket hem measured: {width:0.00} m wide, {depth:0.00} m deep; trousers sized to fill it.");
        }

        // One trouser leg from the floor (y = 0) up to top: an elliptical tube that follows a
        // man's leg (full at the thigh, in at the knee, a little drape at the hem over the shoe),
        // with a front crease, smooth normals and its centre at x = 0. topRx and topRz are its
        // half-width and half-depth where it meets the jacket; the rest tapers from there.
        private static Mesh TrouserLeg(float top, float s, float topRx, float topRz)
        {
            const int around = 24;
            // Height (fraction of top), then half-width and half-depth as fractions of the top's,
            // never narrower than a slim man's (minimums in m for a 1.83 m man).
            var shape = new (float y, float fx, float fz, float minX, float minZ)[]
            {
                (0.065f, 0.70f, 0.72f, 0.064f, 0.072f),   // hem, resting on the shoe
                (0.12f, 0.67f, 0.68f, 0.061f, 0.068f),
                (0.30f, 0.64f, 0.64f, 0.058f, 0.064f),    // calf
                (0.48f, 0.68f, 0.66f, 0.062f, 0.066f),    // knee
                (0.70f, 0.84f, 0.83f, 0.077f, 0.083f),
                (0.88f, 0.95f, 0.94f, 0.088f, 0.094f),    // thigh
                (1.00f, 1.00f, 1.00f, 0.094f, 0.1f),      // up inside the jacket
            };
            var profile = new (float y, float rx, float rz)[shape.Length];
            for (int i = 0; i < shape.Length; i++)
                profile[i] = (shape[i].y, Mathf.Max(shape[i].minX * s, topRx * shape[i].fx) / s, Mathf.Max(shape[i].minZ * s, topRz * shape[i].fz) / s);
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            foreach (var p in profile)
            {
                float y = p.y < 0.2f ? p.y * s : p.y * top;   // the hem sits at shoe height whatever his size
                for (int i = 0; i < around; i++)
                {
                    float a = i / (float)around * Mathf.PI * 2f;
                    float crease = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a - Mathf.PI * 0.5f)), 24f) * 0.006f;   // sharp at the front
                    verts.Add(new Vector3(Mathf.Cos(a) * p.rx * s, y, Mathf.Sin(a) * (p.rz * s + crease)));
                }
            }
            for (int r = 0; r + 1 < profile.Length; r++)
            for (int i = 0; i < around; i++)
            {
                int a = r * around + i, b = r * around + (i + 1) % around, c = a + around, d = b + around;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "Diermeier Trouser Leg" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Faces were wound for one side; if the normals point in, flip them.
            if (Vector3.Dot(mesh.normals[0], verts[0] - new Vector3(0f, verts[0].y, 0f)) < 0f)
            {
                tris.Reverse();
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material Mat(string name, Color color, float smoothness)
        {
            string path = $"{GeneratedFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;   // keep colour tweaks made in the editor
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Mesh Save(Mesh mesh, string name)
        {
            string path = $"{GeneratedFolder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject FindModel()
        {
            if (Selection.activeObject is GameObject selected && EditorUtility.IsPersistent(selected)) return selected;
            if (!AssetDatabase.IsValidFolder(ModelFolder)) return null;
            // A prefab (e.g. with materials fixed up) wins over the raw model.
            foreach (string filter in new[] { "t:Prefab", "t:Model" })
            {
                string guid = AssetDatabase.FindAssets(filter, new[] { ModelFolder }).FirstOrDefault();
                if (guid != null) return AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            }
            return null;
        }

        private static Bounds RenderBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        private static void EnsureFolder(string folder = ModelFolder)
        {
            string path = "";
            foreach (string part in folder.Split('/'))
            {
                string next = path.Length == 0 ? part : path + "/" + part;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(path, part);
                path = next;
            }
            Directory.CreateDirectory(folder);
        }
    }
}
