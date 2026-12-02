using TMPro;
using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    // Sent over the network as a byte: only ever add new items at the end.
    public enum ItemType : byte { None, SpeedCookie, MealSwipe, Cannon, Textbook, Frisbee }

    /// <summary>
    /// Everything the item system spawns at runtime, in one asset under Resources so
    /// scripts added to the scooter at runtime can find it without scene wiring.
    /// Created and filled by CommodoreCircuit > Interactables > Build Interactable Prefabs.
    /// </summary>
    public class ItemCatalog : ScriptableObject
    {
        /// <summary>Path under a Resources folder (no extension).</summary>
        public const string ResourcePath = "CommodoreCircuit/ItemCatalog";

        [Header("Shown floating in front of the rider while held")]
        public GameObject speedCookie;
        public GameObject mealSwipe;

        [Header("Spawned when used (also shown while held)")]
        public GameObject cannonball;
        public GameObject textbook;
        public GameObject frisbee;

        [Header("Effects")]
        [Tooltip("Transparent unlit material (URP Particles/Unlit). Copied for the hit flash and shield ring.")]
        public Material fxMaterial;
        public TMP_FontAsset labelFont;

        static ItemCatalog instance;
        static bool warned;

        public static ItemCatalog Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<ItemCatalog>(ResourcePath);
                    if (instance == null && !warned)
                    {
                        warned = true;
                        Debug.LogWarning("[Commodore Circuit] No ItemCatalog found. Run CommodoreCircuit > Interactables > " +
                                         "Build Interactable Prefabs (keep existing) to create it.");
                    }
                }
                return instance;
            }
        }

        public GameObject PrefabFor(ItemType type)
        {
            switch (type)
            {
                case ItemType.SpeedCookie: return speedCookie;
                case ItemType.MealSwipe: return mealSwipe;
                case ItemType.Cannon: return cannonball;
                case ItemType.Textbook: return textbook;
                case ItemType.Frisbee: return frisbee;
                default: return null;
            }
        }

        public static string DisplayName(ItemType type)
        {
            switch (type)
            {
                case ItemType.SpeedCookie: return "SPEED COOKIE";
                case ItemType.MealSwipe: return "MEAL SWIPE";
                case ItemType.Cannon: return "COMMODORE CANNON";
                case ItemType.Textbook: return "TEXTBOOK";
                case ItemType.Frisbee: return "FRISBEE";
                default: return "";
            }
        }
    }
}
