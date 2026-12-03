using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace CommodoreCircuit.Interactables.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Interactables > Rebuild Mystery Box
    ///
    /// The item box's look, from the "Black and Gold Mystery Box" design (its three.js page in
    /// Assets/Art/Interactables/Black and Gold Mystery Box): a black lacquered box and lid, gold
    /// trim down every edge with gold corner caps, a gold band round the lid and a gold lock on
    /// the front, and a framed gold "?" on each side and on top. The lid sits on a back hinge and
    /// peeks open now and then (<see cref="MysteryBoxLid"/>); the whole thing bobs and spins.
    /// Two meshes (box, lid), each one renderer with black and gold, so it stays cheap in VR.
    /// Rebuilds only Assets/Prefabs/Interactables/ItemBox.prefab, so every box in every scene updates.
    /// </summary>
    public static class MysteryBoxBuilder
    {
        // The design's own units (box 2 wide, 1.7 tall; lid 2.1 wide, 0.42 tall), scaled to an
        // item box: about 0.8 m tall, centred on the prefab's origin like the old cube.
        const float W = 2f, BH = 1.7f, LH = 0.42f, LW = 2.1f, Trim = 0.1f;
        const float Scale = 0.38f;
        static readonly Color Black = new Color32(0x0B, 0x0B, 0x0E, 0xFF);
        static readonly Color Gold = new Color32(0xD9, 0xAA, 0x3E, 0xFF);
        static readonly Color QLight = new Color32(0xFF, 0xF3, 0xC4, 0xFF), QDark = new Color32(0x9B, 0x6A, 0x17, 0xFF);

        [MenuItem("CommodoreCircuit/Interactables/Rebuild Mystery Box")]
        static void Rebuild()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(InteractablePaths.LabelFont);
            ItemPrefabBuilder.MakePrefab("ItemBox", true, root => ItemPrefabBuilder.BuildItemBoxShell(root, BuildVisual(root.transform, font)));
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog("Mystery box", "Rebuilt Assets/Prefabs/Interactables/ItemBox.prefab with the black and gold box.\nEvery item box in every scene now uses it.", "OK");
        }

        /// <summary>Builds the box under parent and returns its "Visual" root (hidden while the box is broken).</summary>
        public static GameObject BuildVisual(Transform parent, TMP_FontAsset font)
        {
            ItemPrefabBuilder.EnsureFolder(InteractablePaths.Models);
            Material black = Lit("CC_MysteryBlack", Black, 0.55f, 0.68f, Color.black);
            Material gold = Lit("CC_MysteryGold", Gold, 0.85f, 0.72f, new Color(0.35f, 0.24f, 0.05f));   // a little glow so it reads in the shade

            var visual = new GameObject("Visual");
            visual.transform.SetParent(parent, false);
            var model = new GameObject("Mystery Box").transform;
            model.SetParent(visual.transform, false);
            model.localScale = Vector3.one * Scale;
            model.localPosition = Vector3.down * (BH + LH) * 0.5f * Scale;   // centre it on the origin

            // Box: body, trim, the "?" panels' frames, the lock.
            var body = new Parts();
            body.Box(0, new Vector3(0f, BH / 2f, 0f), new Vector3(W, BH, W));
            TrimEdges(body, W, BH, W, BH / 2f);
            foreach (var (pos, rot) in SideFaces(W, BH / 2f - 0.02f)) Frames(body, pos, rot, 1.35f);
            body.Box(1, new Vector3(0f, BH - 0.18f, W / 2f + 0.06f), new Vector3(0.34f, 0.42f, 0.08f));   // lock
            body.Box(0, new Vector3(0f, BH - 0.22f, W / 2f + 0.105f), new Vector3(0.09f, 0.09f, 0.02f));  // keyhole
            MeshPart(model, "Box", body.Save("MysteryBox_Body"), black, gold);

            // Lid on a hinge along its back edge.
            var hinge = new GameObject("Lid Hinge").transform;
            hinge.SetParent(model, false);
            hinge.localPosition = new Vector3(0f, BH, -LW / 2f);
            var lid = new Parts();
            Vector3 o = new Vector3(0f, 0f, LW / 2f);   // lid space from the hinge
            lid.Box(0, o + new Vector3(0f, LH / 2f, 0f), new Vector3(LW, LH, LW));
            TrimEdges(lid, LW, LH, LW, LH / 2f, o);
            lid.Box(1, o + new Vector3(0f, LH / 2f, 0f), new Vector3(LW + 0.02f, 0.08f, LW + 0.02f));   // band
            Frames(lid, o + new Vector3(0f, LH + 0.004f, 0f), Quaternion.Euler(90f, 0f, 0f), 1.5f);
            MeshPart(hinge, "Lid", lid.Save("MysteryBox_Lid"), black, gold);

            // The "?"s: gold, light at the top and dark at the bottom, like the design's gradient.
            foreach (var (pos, rot) in SideFaces(W, BH / 2f - 0.02f)) Question(model, font, pos, rot, 1.35f);
            Question(hinge, font, o + new Vector3(0f, LH + 0.01f, 0f), Quaternion.Euler(90f, 0f, 0f), 1.5f);

            visual.AddComponent<MysteryBoxLid>().hinge = hinge;
            return visual;
        }

        // Gold bars down all 12 edges of a box, and a cube on each of its 8 corners.
        static void TrimEdges(Parts p, float w, float h, float d, float cy, Vector3 offset = default)
        {
            float hw = w / 2f, hh = h / 2f, hd = d / 2f, t = Trim;
            foreach (float a in new[] { -1f, 1f })
            foreach (float b in new[] { -1f, 1f })
            {
                p.Box(1, offset + new Vector3(0f, cy + a * hh, b * hd), new Vector3(w + t, t, t));
                p.Box(1, offset + new Vector3(a * hw, cy + b * hh, 0f), new Vector3(t, t, d + t));
                p.Box(1, offset + new Vector3(a * hw, cy, b * hd), new Vector3(t, h + t, t));
                foreach (float c in new[] { -1f, 1f })
                    p.Box(1, offset + new Vector3(a * hw, cy + b * hh, c * hd), Vector3.one * t * 1.7f);
            }
        }

        // The four sides: where a panel sits and which way it faces (its +Z outward).
        static IEnumerable<(Vector3, Quaternion)> SideFaces(float w, float cy)
        {
            const float e = 0.004f;
            yield return (new Vector3(0f, cy, w / 2f + e), Quaternion.identity);
            yield return (new Vector3(0f, cy, -w / 2f - e), Quaternion.Euler(0f, 180f, 0f));
            yield return (new Vector3(w / 2f + e, cy, 0f), Quaternion.Euler(0f, 90f, 0f));
            yield return (new Vector3(-w / 2f - e, cy, 0f), Quaternion.Euler(0f, -90f, 0f));
        }

        // The double gold square round each "?" (outer thick, inner thin), raised a hair off the face.
        static void Frames(Parts p, Vector3 pos, Quaternion rot, float panel)
        {
            foreach (var (size, line) in new[] { (panel * 0.82f, 0.045f), (panel * 0.73f, 0.016f) })
            {
                float h = size / 2f;
                p.Box(1, pos + rot * new Vector3(0f, h, 0.01f), rot * new Vector3(size + line, line, 0.02f), true);
                p.Box(1, pos + rot * new Vector3(0f, -h, 0.01f), rot * new Vector3(size + line, line, 0.02f), true);
                p.Box(1, pos + rot * new Vector3(h, 0f, 0.01f), rot * new Vector3(line, size, 0.02f), true);
                p.Box(1, pos + rot * new Vector3(-h, 0f, 0.01f), rot * new Vector3(line, size, 0.02f), true);
            }
        }

        static void Question(Transform parent, TMP_FontAsset font, Vector3 pos, Quaternion rot, float panel)
        {
            var go = new GameObject("Question Mark");
            go.transform.SetParent(parent, false);
            // TMP text faces its -Z; turn it to face the panel's +Z, a little proud of the frame.
            go.transform.localPosition = pos + rot * new Vector3(0f, 0f, 0.03f);
            go.transform.localRotation = rot * Quaternion.Euler(0f, 180f, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (font) tmp.font = font;
            tmp.text = "?";
            tmp.fontSize = 10f * panel;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = Vector2.one * panel;
            tmp.enableVertexGradient = true;
            tmp.colorGradient = new VertexGradient(QLight, QLight, QDark, QDark);
        }

        static void MeshPart(Transform parent, string name, Mesh mesh, Material black, Material gold)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = new[] { black, gold };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // floating pickup: a shadow costs more than it adds
        }

        static Material Lit(string name, Color color, float metallic, float smoothness, Color emission)
        {
            string path = $"{InteractablePaths.Materials}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;   // keep tweaks made in the editor
            mat = ItemPrefabBuilder.EnsureLit(name, color, metallic, smoothness);
            if (emission.maxColorComponent > 0f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        // Boxes gathered into one mesh, submesh 0 black and 1 gold.
        class Parts
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int>[] tris = { new List<int>(), new List<int>() };

            static readonly Vector3[] Dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

            /// <param name="size">Axis-aligned size; with rotated, a vector of rotated half-extents' axes (used by the frames).</param>
            public void Box(int sub, Vector3 center, Vector3 size, bool rotated = false)
            {
                // Rotated boxes (the frames) only ever turn about Y or X by right angles: take absolute extents.
                Vector3 half = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
                foreach (var n in Dirs)
                {
                    Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 v = Vector3.Cross(n, u);
                    Vector3 c = center + Vector3.Scale(n, half);
                    Vector3 du = Vector3.Scale(u, half), dv = Vector3.Scale(v, half);
                    int i = verts.Count;
                    verts.Add(c - du - dv); verts.Add(c + du - dv); verts.Add(c + du + dv); verts.Add(c - du + dv);
                    for (int k = 0; k < 4; k++) normals.Add(n);
                    // Front faces wind clockwise seen from outside.
                    if (Vector3.Dot(Vector3.Cross(verts[i + 1] - verts[i], verts[i + 2] - verts[i]), n) > 0f)
                        tris[sub].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                    else
                        tris[sub].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                }
            }

            public Mesh Save(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(tris[0], 0);
                mesh.SetTriangles(tris[1], 1);
                mesh.RecalculateBounds();
                string path = $"{InteractablePaths.Models}/{name}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
        }
    }
}
