using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using CommodoreCircuit.Scooter;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Race > Build Dare to Grow Banners
    ///
    /// Dresses the Alumni Lawn race track with "DARE TO GROW" banners in the style guide's black and gold:
    ///   - a banner skin on the track-facing side of every visible barrier (every BarrierPath in the open
    ///     scene), all the way round the lap, repeating seamlessly,
    ///   - two gantry arches over the road: one on the long west straight past the Greek houses and one on
    ///     the home stretch just before the finish. Both sides of each board carry the banner.
    /// The skins are separate meshes 1 cm proud of the barriers (no colliders), so rebuilding barriers with
    /// Build Barriers doesn't touch them; run this again afterwards to refit. Running it again replaces
    /// everything it made last time. Art: Assets/Art/Environment/DareToGrow (made by ArtSource/Banners).
    /// </summary>
    public static class DareToGrowBannerBuilder
    {
        private const string RoutePath = "Assets/CampusTrack/alumni_track_route.json";
        private const string ArtDir = "Assets/Art/Environment/DareToGrow";
        private const string BarrierTexPath = ArtDir + "/DareToGrow_BarrierBanner.png";
        private const string ArchTexPath = ArtDir + "/DareToGrow_ArchBanner.png";
        private const string MatDir = "Assets/CampusTrack/Banners";
        private const string MeshDir = MatDir + "/Meshes";
        private const string RootName = "Dare to Grow Banners";

        // Barrier skin
        private const float SkinGap = 0.012f;          // off the barrier face, so it never z-fights
        private const float SkinBottom = 0.12f;        // above the barrier's foot
        private const float SkinTopInset = 0.08f;      // below the barrier's top edge
        private const float BarrierTexAspect = 8f;     // 2048 x 256

        // Arches, by distance along the lap from the start line (metres). Picked where the road runs
        // straight for 40+ m beforehand and both posts stand clear of every building footprint:
        //   351 m: west straight, between Tri Delt and the Kappa Alpha / Theta houses (posts ~9 m clear)
        //   840 m: home stretch by Neely Auditorium, ~55 m before the finish line (posts ~6 m clear)
        private static readonly float[] ArchAt = { 351f, 840f };
        private const float PostOutside = 1.2f;        // post centre beyond the barrier line
        private const float PostSize = 0.45f;
        private const float BoardBottom = 5.4f;        // clear of everything that drives under it
        private const float BoardDepth = 0.3f;
        private const float ArchTexAspect = 12f;       // 3072 x 256

        private static readonly Color Black = new Color32(0x14, 0x14, 0x14, 0xFF);
        private static readonly Color Gold = new Color32(0xFF, 0xC7, 0x2C, 0xFF);

        [Serializable] private class RouteData { public float[] centerline, barrierLeft, barrierRight; }

        [MenuItem("CommodoreCircuit/Race/Build Dare to Grow Banners")]
        public static void Build()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(RoutePath);
            RouteData route = json != null ? JsonUtility.FromJson<RouteData>(json.text) : null;
            if (route == null || route.centerline == null || route.centerline.Length < 8)
            {
                EditorUtility.DisplayDialog("Dare to Grow banners", $"Couldn't read the track route ({RoutePath}). Nothing was changed.", "OK");
                return;
            }
            var center = new List<Vector2>();
            for (int i = 0; i + 1 < route.centerline.Length; i += 2) center.Add(new Vector2(route.centerline[i], route.centerline[i + 1]));

            var scene = EditorSceneManager.GetActiveScene();
            var paths = new List<BarrierPath>();
            foreach (BarrierPath bp in UnityEngine.Object.FindObjectsByType<BarrierPath>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (bp.gameObject.scene == scene && bp.showVisibleBarrier && bp.visibleHeight > 0.3f && bp.points.Count >= 2) paths.Add(bp);
            if (paths.Count == 0)
            {
                EditorUtility.DisplayDialog("Dare to Grow banners", "No visible barriers in this scene. Open Alumni Lawn Scenery first.", "OK");
                return;
            }

            EnsureFolder(MatDir);
            EnsureFolder(MeshDir);
            Texture2D barrierTex = ConfigureTexture(BarrierTexPath, true, 2048);
            Texture2D archTex = ConfigureTexture(ArchTexPath, false, 4096);
            if (barrierTex == null || archTex == null)
            {
                EditorUtility.DisplayDialog("Dare to Grow banners", $"Banner art missing in {ArtDir}. Nothing was changed.", "OK");
                return;
            }
            Material barrierMat = LitMaterial("DareToGrow_Barrier", barrierTex, Color.white, 0.2f, 0.35f);
            Material archMat = LitMaterial("DareToGrow_Arch", archTex, Color.white, 0.2f, 0.45f);
            Material postMat = LitMaterial("DareToGrow_Post", null, Black, 0.45f, 0f);
            Material goldMat = LitMaterial("DareToGrow_Gold", null, Gold, 0.55f, 0f);

            // Replace what we made last time.
            foreach (GameObject r in scene.GetRootGameObjects())
                if (r.name == RootName) Undo.DestroyObjectImmediate(r);
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Build Dare to Grow banners");
            SceneManager_Move(root, scene);

            // ---- barrier skins
            float bannerMetres = 0f;
            int segs = 0;
            paths.Sort((x, y) => string.CompareOrdinal(HierarchyPath(x.transform), HierarchyPath(y.transform)));
            for (int pi = 0; pi < paths.Count; pi++)
            {
                BarrierPath bp = paths[pi];
                Mesh mesh = BarrierSkin(bp, center, ref bannerMetres, ref segs);
                if (mesh == null) continue;
                string meshPath = $"{MeshDir}/DareToGrow_Barrier_{pi:00}_{Safe(bp.name)}.asset";
                AssetDatabase.CreateAsset(mesh, meshPath);
                var go = new GameObject("Banner - " + bp.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = barrierMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            // ---- arches
            var notes = new List<string>();
            float[] s = ArcLengths(center, out float lap);
            for (int k = 0; k < ArchAt.Length; k++)
                notes.Add(BuildArch(root.transform, k + 1, ArchAt[k] % lap, center, s, route, archMat, postMat, goldMat));

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            string msg = $"Banner skins on {paths.Count} barrier line(s): {segs} segments, {bannerMetres:0} m of banner.\n" +
                         string.Join("\n", notes) + "\n\nSave the scene (Cmd+S).";
            Debug.Log("[Dare to Grow] " + msg);
            EditorUtility.DisplayDialog("Dare to Grow banners", msg, "OK");
        }

        // ------------------------------------------------------------------ barrier skins

        // One quad per barrier segment on the side facing the track, with U running continuously along the
        // line (so the tile repeats without restarting at each segment) and reading left-to-right from the road.
        private static Mesh BarrierSkin(BarrierPath bp, List<Vector2> center, ref float metres, ref int segs)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float half = Mathf.Min(Mathf.Max(0.2f, bp.thickness), bp.visibleThickness) * 0.5f + SkinGap;
            float height = bp.visibleHeight - SkinBottom - SkinTopInset;
            float tile = height * BarrierTexAspect;
            float along = 0f;

            for (int i = 0; i < bp.SegmentCount; i++)
            {
                Vector3 a = bp.WorldPoint(i), b = bp.WorldPoint((i + 1) % bp.points.Count);
                Vector3 dir = b - a;
                dir.y = 0f;
                float len = dir.magnitude;
                if (len < 0.3f) continue;
                dir /= len;
                Vector3 side = new Vector3(dir.z, 0f, -dir.x);
                Vector3 mid = (a + b) * 0.5f;
                bool plus = DistanceToTrack(center, mid + side * 1.5f) <= DistanceToTrack(center, mid - side * 1.5f);
                Vector3 face = plus ? side : -side;

                float baseY = Mathf.Min(a.y, b.y);
                float y0 = baseY + SkinBottom, y1 = y0 + height;
                Vector3 pa = new Vector3(a.x, 0f, a.z) + face * half, pb = new Vector3(b.x, 0f, b.z) + face * half;

                // Viewer on the road looks along -face; their right is Cross(up, -face).
                Vector3 right = Vector3.Cross(Vector3.up, -face);
                float sign = Vector3.Dot(dir, right) >= 0f ? 1f : -1f;
                float ua = sign * along / tile, ub = sign * (along + len) / tile;
                along += len;

                int v = verts.Count;
                verts.Add(new Vector3(pa.x, y0, pa.z)); uvs.Add(new Vector2(ua, 0f));
                verts.Add(new Vector3(pb.x, y0, pb.z)); uvs.Add(new Vector2(ub, 0f));
                verts.Add(new Vector3(pb.x, y1, pb.z)); uvs.Add(new Vector2(ub, 1f));
                verts.Add(new Vector3(pa.x, y1, pa.z)); uvs.Add(new Vector2(ua, 1f));
                for (int n = 0; n < 4; n++) norms.Add(face);
                AddQuad(tris, v, verts, face);
                metres += len;
                segs++;
            }
            if (verts.Count == 0) return null;
            var mesh = new Mesh { name = "DareToGrow " + bp.name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            LightmapUVs.Generate(mesh);
            return mesh;
        }

        // Unity's front faces wind clockwise seen from the front: pick the order whose normal matches `face`.
        private static void AddQuad(List<int> tris, int v, List<Vector3> verts, Vector3 face)
        {
            Vector3 n = Vector3.Cross(verts[v + 1] - verts[v], verts[v + 2] - verts[v]);
            if (Vector3.Dot(n, face) > 0f) tris.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            else tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
        }

        private static float DistanceToTrack(List<Vector2> c, Vector3 p)
        {
            var q = new Vector2(p.x, p.z);
            float best = float.MaxValue;
            for (int i = 0; i < c.Count; i++)
            {
                Vector2 a = c[i], b = c[(i + 1) % c.Count], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                best = Mathf.Min(best, (a + ab * t - q).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        // ------------------------------------------------------------------ arches

        private static string BuildArch(Transform parent, int number, float atMetres, List<Vector2> c, float[] s,
            RouteData route, Material boardMat, Material postMat, Material goldMat)
        {
            int i = 0;
            float bestD = float.MaxValue;
            for (int k = 0; k < s.Length; k++)
            {
                float d = Mathf.Abs(s[k] - atMetres);
                if (d < bestD) { bestD = d; i = k; }
            }
            int n = c.Count;
            Vector2 p = c[i], f2 = (c[(i + 1) % n] - c[(i - 1 + n) % n]).normalized;
            Vector3 fwd = new Vector3(f2.x, 0f, f2.y);
            float wl = route.barrierLeft != null && i < route.barrierLeft.Length ? route.barrierLeft[i] : 8.5f;
            float wr = route.barrierRight != null && i < route.barrierRight.Length ? route.barrierRight[i] : 8.5f;

            // Local frame: +Z along the racing line, +X to the racers' right (left barrier is at -X).
            float xL = -(wl + PostOutside), xR = wr + PostOutside;
            float ground = GroundY(new Vector3(p.x, 0f, p.y));
            var arch = new GameObject($"Dare to Grow Arch {number}");
            arch.transform.SetParent(parent, false);
            arch.transform.SetPositionAndRotation(new Vector3(p.x, ground, p.y), Quaternion.LookRotation(fwd, Vector3.up));
            GameObjectUtility.SetStaticEditorFlags(arch, StaticEditorFlags.BatchingStatic);

            float width = (xR - xL) + PostSize;
            float boardH = Mathf.Clamp(width / ArchTexAspect, 1.4f, 2.2f);
            float cx = (xL + xR) * 0.5f;
            float top = BoardBottom + boardH;

            foreach (float x in new[] { xL, xR })
            {
                Box(arch.transform, "Post", postMat, new Vector3(x, (top + 0.25f) * 0.5f, 0f), new Vector3(PostSize, top + 0.25f, PostSize), true);
                Box(arch.transform, "Post Foot", goldMat, new Vector3(x, 0.2f, 0f), new Vector3(0.85f, 0.4f, 0.85f), true);
                Box(arch.transform, "Post Cap", goldMat, new Vector3(x, top + 0.31f, 0f), new Vector3(0.62f, 0.12f, 0.62f), false);
            }
            // Gold frame behind the printed faces, then the two faces.
            Box(arch.transform, "Board Frame", goldMat, new Vector3(cx, BoardBottom + boardH * 0.5f, 0f),
                new Vector3(width + 0.24f, boardH + 0.24f, BoardDepth), false);
            Mesh faces = BoardFaces(width, boardH, BoardDepth * 0.5f + 0.006f);
            string meshPath = $"{MeshDir}/DareToGrow_ArchBoard_{number}.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(faces, meshPath);
            var board = new GameObject("Board");
            board.transform.SetParent(arch.transform, false);
            board.transform.localPosition = new Vector3(cx, BoardBottom + boardH * 0.5f, 0f);
            board.AddComponent<MeshFilter>().sharedMesh = faces;
            board.AddComponent<MeshRenderer>().sharedMaterial = boardMat;
            GameObjectUtility.SetStaticEditorFlags(board, StaticEditorFlags.BatchingStatic);

            // Clearance check against the campus buildings that are switched on (models and gray boxes).
            var clash = new List<string>();
            foreach (float x in new[] { xL, xR })
            {
                Vector3 post = arch.transform.TransformPoint(new Vector3(x, 1f, 0f));
                foreach (string hit in BuildingsAt(post, 0.6f))
                    if (!clash.Contains(hit)) clash.Add(hit);
            }
            string where = $"Arch {number}: {atMetres:0} m round the lap, {width:0.0} m wide, board {BoardBottom:0.0}-{top:0.0} m up";
            return clash.Count == 0 ? where + ", posts clear of the buildings."
                                    : where + $". Check the posts: they touch {string.Join(", ", clash)} (move it with ArchAt in DareToGrowBannerBuilder.cs).";
        }

        // Front (faces oncoming racers, -Z) and back (+Z) printed faces, each reading left-to-right.
        private static Mesh BoardFaces(float w, float h, float z)
        {
            float x0 = -w * 0.5f, x1 = w * 0.5f, y0 = -h * 0.5f, y1 = h * 0.5f;
            var verts = new List<Vector3>
            {
                new Vector3(x0, y0, -z), new Vector3(x1, y0, -z), new Vector3(x1, y1, -z), new Vector3(x0, y1, -z),
                new Vector3(x1, y0, z), new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z),
            };
            var uvs = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
            };
            var norms = new List<Vector3>();
            for (int k = 0; k < 4; k++) norms.Add(Vector3.back);
            for (int k = 0; k < 4; k++) norms.Add(Vector3.forward);
            var tris = new List<int>();
            AddQuad(tris, 0, verts, Vector3.back);
            AddQuad(tris, 4, verts, Vector3.forward);
            var mesh = new Mesh { name = "DareToGrow Arch Board" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            LightmapUVs.Generate(mesh);
            return mesh;
        }

        private static GameObject Box(Transform parent, string name, Material mat, Vector3 localPos, Vector3 size, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        private static float GroundY(Vector3 p)
        {
            foreach (RaycastHit h in Physics.RaycastAll(new Vector3(p.x, 40f, p.z), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
                if (h.point.y < 3f && h.point.y > -3f) return h.point.y;
            return 0f;
        }

        // Names of active building objects (under Alumni Lawn Scenery > Buildings) whose footprint box holds p.
        private static IEnumerable<string> BuildingsAt(Vector3 p, float margin)
        {
            GameObject scenery = GameObject.Find("Alumni Lawn Scenery");
            Transform buildings = scenery != null ? scenery.transform.Find("Buildings") : null;
            if (buildings == null) yield break;
            foreach (Transform b in buildings)
            {
                if (!b.gameObject.activeInHierarchy) continue;
                foreach (Renderer r in b.GetComponentsInChildren<Renderer>(false))
                {
                    Bounds bb = r.bounds;
                    if (p.x > bb.min.x - margin && p.x < bb.max.x + margin && p.z > bb.min.z - margin && p.z < bb.max.z + margin)
                    {
                        yield return b.name;
                        break;
                    }
                }
            }
        }

        private static float[] ArcLengths(List<Vector2> c, out float lap)
        {
            var s = new float[c.Count];
            for (int i = 1; i < c.Count; i++) s[i] = s[i - 1] + Vector2.Distance(c[i], c[i - 1]);
            lap = s[c.Count - 1] + Vector2.Distance(c[0], c[c.Count - 1]);
            return s;
        }

        // ------------------------------------------------------------------ assets

        private static Texture2D ConfigureTexture(string path, bool repeat, int maxSize)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.filterMode = FilterMode.Trilinear;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = maxSize;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // URP Lit (Standard if URP isn't there). A little emission keeps the print readable in shade.
        private static Material LitMaterial(string name, Texture2D tex, Color color, float smoothness, float emission)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_EmissionColor"))
            {
                if (emission > 0f && tex != null)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetTexture("_EmissionMap", tex);
                    mat.SetColor("_EmissionColor", Color.white * emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene)
        {
            if (go.scene != scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        }

        private static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;

        private static string Safe(string name)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            return name.Replace(' ', '_').Replace('(', '_').Replace(')', '_');
        }

        private static void EnsureFolder(string folder)
        {
            string path = "";
            foreach (string part in folder.Split('/'))
            {
                string next = path.Length == 0 ? part : path + "/" + part;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(path, part);
                path = next;
            }
        }
    }
}
