using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CommodoreCircuit.EditorTools
{
    // The polished building FBX files carry their textures embedded, and Unity doesn't connect embedded
    // textures to the imported materials, so the buildings come in plain white/gray. Unity's own
    // "Extract Textures..." button stays disabled for these files, but ModelImporter.ExtractTextures
    // still works: it writes the PNGs next to the models, and on reimport the materials find them by name.
    public static class BuildingTextureExtractor
    {
        private const string ModelDir = "Assets/CommodoreCircuit/Environment/Models";
        private const string TextureDir = ModelDir + "/textures";

        // The polished models whose textures only exist inside the FBX. (Carmichael and McGill also embed
        // images, but their textures already sit in TextureDir, so extracting them again would duplicate files.)
        private static readonly string[] Models =
        {
            "BishopJosephJohnsonCenterExterior", "ButtrickHallExterior", "KappaSigmaHouseExterior", "PowerHouseExterior",
            "RandHallExterior", "SarrattStudentCenterExterior", "TriDeltHouseExterior", "WestSideRowHouseExterior",
        };

        [MenuItem("CommodoreCircuit/Environment/Extract Building Textures")]
        public static void ExtractAll()
        {
            var report = new List<string>();
            int extracted = 0;
            foreach (string model in Models)
            {
                string path = $"{ModelDir}/{model}.fbx";
                if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) { report.Add($"{model}: model not found"); continue; }
                if (!HasEmbeddedImages(path)) { report.Add($"{model}: no embedded textures"); continue; }

                string[] before = Directory.GetFiles(TextureDir, "*.png");
                bool ok = mi.ExtractTextures(TextureDir);
                int added = Directory.GetFiles(TextureDir, "*.png").Length - before.Length;
                extracted += Mathf.Max(0, added);
                report.Add($"{model}: {(ok ? $"{added} new texture(s)" : "nothing extracted")}");
            }

            AssetDatabase.Refresh();
            // Reimport so the materials pick up the textures that now sit beside them.
            foreach (string model in Models)
                AssetDatabase.ImportAsset($"{ModelDir}/{model}.fbx", ImportAssetOptions.ForceUpdate);

            string msg = string.Join("\n", report) + $"\n\n{extracted} texture file(s) written to {TextureDir}.";
            Debug.Log("Extract Building Textures:\n" + msg);
            EditorUtility.DisplayDialog("Building textures", msg, "OK");
        }

        // True if the FBX file holds at least one embedded PNG or JPEG.
        private static bool HasEmbeddedImages(string assetPath)
        {
            if (!assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) return false;
            byte[] b = File.ReadAllBytes(assetPath);
            for (int i = 0; i + 3 < b.Length; i++)
            {
                if (b[i] == 0x89 && b[i + 1] == 0x50 && b[i + 2] == 0x4E && b[i + 3] == 0x47) return true; // PNG
                if (b[i] == 0xFF && b[i + 1] == 0xD8 && b[i + 2] == 0xFF) return true;                         // JPEG
            }
            return false;
        }
    }
}
