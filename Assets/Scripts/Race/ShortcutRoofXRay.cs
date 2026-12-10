using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// Lets finished players in victory god mode (<see cref="VictoryOverlook"/>) see racers taking the
    /// Rand shortcut, which runs indoors through Sarratt and Rand.
    ///
    /// While the overlook is active:
    ///   - the strip of the Rand and Sarratt roofs right over the shortcut turns into a faint
    ///     see-through grey (Resources/ShortcutRoofSeeThrough). The rest of the roof stays solid.
    ///     That strip is its own material slot, Rand_Roof_Shortcut, cut by
    ///     CommodoreCircuit > Environment > Cut Shortcut Roof Window; without it no roof changes,
    ///   - everything high up inside "Rand Interior" (ceilings, skylight, ceiling lights, the
    ///     overhang) is hidden.
    /// All of it goes back the moment you drop back to your scooter. Racers on the ground never see
    /// a difference. Adds itself to every scene; does nothing where there is no Rand shortcut.
    /// </summary>
    public class ShortcutRoofXRay : MonoBehaviour
    {
        private const string RoofMaterialName = "Rand_Roof_Shortcut";
        private const string InteriorName = "Rand Interior";
        private const string SeeThroughPath = "ShortcutRoofSeeThrough";
        // Interior parts whose bottom is this far above the interior floor count as ceiling.
        private const float CeilingAbove = 2.2f;

        private Material seeThrough;
        private bool applied;
        private readonly List<(Renderer r, Material[] mats)> roofs = new List<(Renderer, Material[])>();
        private readonly List<Renderer> hiddenCeilings = new List<Renderer>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            AddToScene();
            SceneManager.sceneLoaded += (scene, mode) => { if (mode == LoadSceneMode.Single) AddToScene(); };
        }

        // Not DontDestroyOnLoad: each scene gets its own, gone (with its changes) when the scene unloads.
        private static void AddToScene() => new GameObject(nameof(ShortcutRoofXRay)).AddComponent<ShortcutRoofXRay>();

        private void Awake() => seeThrough = Resources.Load<Material>(SeeThroughPath);

        private void LateUpdate()
        {
            bool want = VictoryOverlook.Active;
            if (want == applied) return;
            if (want) Apply();
            else Restore();
        }

        private void OnDestroy() => Restore();

        private void Apply()
        {
            applied = true;

            if (seeThrough != null)
            {
                foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    Material[] mats = r.sharedMaterials;
                    Material[] swapped = null;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null || mats[i].name != RoofMaterialName) continue;
                        swapped ??= (Material[])mats.Clone();
                        swapped[i] = seeThrough;
                    }
                    if (swapped == null) continue;
                    roofs.Add((r, mats));
                    r.sharedMaterials = swapped;
                }
            }

            GameObject interior = GameObject.Find(InteriorName);
            if (interior != null)
            {
                var parts = interior.GetComponentsInChildren<Renderer>();
                float floor = float.PositiveInfinity;
                foreach (var r in parts) floor = Mathf.Min(floor, r.bounds.min.y);
                foreach (var r in parts)
                {
                    if (!r.enabled || r.bounds.min.y < floor + CeilingAbove) continue;
                    r.enabled = false;
                    hiddenCeilings.Add(r);
                }
            }
        }

        private void Restore()
        {
            if (!applied) return;
            applied = false;
            foreach (var (r, mats) in roofs) if (r) r.sharedMaterials = mats;
            roofs.Clear();
            foreach (var r in hiddenCeilings) if (r) r.enabled = true;
            hiddenCeilings.Clear();
        }
    }
}
