using CommodoreCircuit.Scooter;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// "Try It" from the lobby's How to Ride TV: the campus track, solo, with no countdown or
    /// finish, a couple of slow bots to follow and a <see cref="PracticeCoach"/> that walks you
    /// through the controls. Leave with the pause menu's Back to Lobby.
    /// <see cref="LocalRaceSession"/> checks <see cref="Active"/> to set the ride up this way.
    /// </summary>
    public static class PracticeMode
    {
        private const string TrackScene = "Alumni Lawn Scenery";
        /// <summary>High enough that nobody finishes.</summary>
        public const int Laps = 99;

        public static bool Active { get; private set; }

        public static void Begin(bool thirdPerson)
        {
            Active = true;
            ThirdPersonView.SetEnabled(thirdPerson);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.LoadScene(TrackScene);
        }

        /// <summary>Slow, friendly bots that stay close to you and don't use items.</summary>
        public static BotSettings Bots() => new BotSettings
        {
            fillTo = 3,                 // you and two bots
            fastestPace = 0.5f,
            slowestPace = 0.42f,
            driftChance = 0.3f,
            pickupChance = 0f,
            shortcutChance = 0f,
            rubberBand = true,
            rubberBandRange = 40f,
            rubberBandSlow = 0.5f,      // wait for you if they get ahead
            rubberBandBoost = 0.5f,     // catch up if you leave them behind
        };

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (scene.name == TrackScene)
            {
                // Also runs after the pause menu's Restart, which starts the lessons over.
                new GameObject("Practice Coach").AddComponent<PracticeCoach>();
                return;
            }
            Active = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }
}
