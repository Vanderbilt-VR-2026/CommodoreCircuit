using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Sets the lobby's "How to Ride" TV, the back-wall character/scooter picker and the body board up exactly like
    /// the name whiteboard and the join-code chalkboard, so they work the same way: point a
    /// controller's laser at a button and pull the trigger (or poke it, or click it with the mouse
    /// in desktop mode). For each one it:
    ///   - puts the canvas and everything on it on the UI layer,
    ///   - gives it an event camera (the player's eyes),
    ///   - makes sure it has both raycasters: Graphic (mouse) and Tracked Device (lasers and pokes).
    /// Runs by itself in every scene; the picker board builds itself at runtime, so this waits a
    /// frame for it. Nothing to place by hand.
    /// </summary>
    public class PointAndClickPanels : MonoBehaviour
    {
        private const int UILayer = 5;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            Install();
            SceneManager.sceneLoaded += (scene, mode) => Install();
        }

        private static void Install() => new GameObject(nameof(PointAndClickPanels)).AddComponent<PointAndClickPanels>();

        private IEnumerator Start()
        {
            yield return null;   // the picker board builds itself after the scene loads
            foreach (var tutorial in FindObjectsByType<LobbyTvTutorial>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Setup(tutorial.GetComponentInParent<Canvas>(true));
            foreach (var picker in FindObjectsByType<Characters.LobbyPickerBoard>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Setup(picker.GetComponentInChildren<Canvas>(true));
            foreach (var body in FindObjectsByType<Characters.LobbyBodyBoard>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Setup(body.GetComponentInChildren<Canvas>(true));
            Destroy(gameObject);
        }

        private static void Setup(Canvas canvas)
        {
            if (!canvas) return;
            canvas = canvas.rootCanvas;
            foreach (var t in canvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = UILayer;
            if (!canvas.worldCamera) canvas.worldCamera = Camera.main;
            if (!canvas.GetComponent<GraphicRaycaster>()) canvas.gameObject.AddComponent<GraphicRaycaster>();
            if (!canvas.GetComponent<TrackedDeviceGraphicRaycaster>()) canvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            Debug.Log($"[Lobby] \"{canvas.name}\" under \"{(canvas.transform.parent ? canvas.transform.parent.name : "-")}\" set up for point and click.", canvas);
        }
    }
}
