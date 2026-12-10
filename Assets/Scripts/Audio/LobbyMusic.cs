using UnityEngine;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.Audio
{
    /// <summary>
    /// The lobby's background song, on repeat. Adds itself whenever the lobby loads, so there's
    /// nothing to place in the scene. To change the song, replace
    /// Assets/Audio/Resources/LobbyMusic.wav. The pause menu's Music volume applies to it too.
    /// </summary>
    public static class LobbyMusic
    {
        private const string LobbyScene = "Lobby Scene";
        private const string ClipResource = "LobbyMusic";
        // Quiet enough to talk over.
        private const float Volume = 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (scene, mode) => TryAdd(scene);
            TryAdd(SceneManager.GetActiveScene());
        }

        private static void TryAdd(Scene scene)
        {
            if (scene.name != LobbyScene || Object.FindAnyObjectByType<RaceMusicPlayer>()) return;
            var clip = Resources.Load<AudioClip>(ClipResource);
            if (!clip)
            {
                Debug.LogWarning($"[Music] no \"{ClipResource}\" clip in a Resources folder, so the lobby is quiet.");
                return;
            }
            var go = new GameObject("Lobby Music", typeof(AudioSource));
            // Belongs to the lobby, so it stops when the race loads.
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<RaceMusicPlayer>().PlayOnLoop(clip, Volume);
        }
    }
}
