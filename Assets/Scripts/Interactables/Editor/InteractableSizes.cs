#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CommodoreCircuit.Interactables.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Interactables > Apply Interactable Sizes
    ///
    /// Sets how big each interactable is, relative to its model (1 = as modelled). Change
    /// the numbers below and run the menu again; it sets the size outright, so running it
    /// twice doesn't keep growing things. Every copy already on the track follows its prefab.
    ///
    /// What gets scaled is the part that moves (the "Mover", for hazards) or the whole
    /// pickup, so the hitbox grows with the model and what you see is what hits you.
    /// Bigger hazards are easier to see in the headset but also harder to dodge.
    /// Build Interactable Prefabs runs this too, so rebuilt prefabs keep their size.
    /// </summary>
    public static class InteractableSizes
    {
        static readonly (string prefab, float size)[] Sizes =
        {
            ("Squirrel", 1.6f),          // small and low: the one most worth enlarging
            ("StrayFrisbee", 1.5f),
            ("ConstructionPipe", 1.3f),
            ("LostFreshman", 1.15f),     // a person: much more and they look like a giant
            ("SpeedCookie", 1.5f),
            ("MealSwipe", 1.5f),
        };

        [MenuItem("CommodoreCircuit/Interactables/Apply Interactable Sizes")]
        static void ApplyFromMenu()
        {
            string report = Apply();
            Debug.Log("[Commodore Circuit] Interactable sizes:\n" + report);
            EditorUtility.DisplayDialog("Interactable sizes", report, "OK");
        }

        /// <summary>Sets every listed prefab to its size. Returns a line per prefab.</summary>
        public static string Apply()
        {
            var report = new StringBuilder();
            foreach (var (prefab, size) in Sizes)
            {
                string path = $"{InteractablePaths.Prefabs}/{prefab}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    report.AppendLine($"{prefab}: prefab missing, skipped");
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var mover = root.GetComponent<PathMover>();
                    Transform target = mover != null && mover.mover != null ? mover.mover : root.transform;
                    float old = target.localScale.x;
                    target.localScale = Vector3.one * size;

                    // The pipe rolls by distance / radius: keep it rolling without skidding.
                    if (mover != null && mover.roller != null && old > 0f)
                        mover.rollRadius *= size / old;

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    report.AppendLine($"{prefab}: x{size:0.##}");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            AssetDatabase.SaveAssets();
            return report.ToString();
        }
    }
}
#endif
