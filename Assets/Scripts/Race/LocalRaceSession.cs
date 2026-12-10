using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// A one-player race with no networking, for testing in Campus Track Scene (or in
    /// the editor with the keyboard). If a <see cref="NetworkRaceSession"/> comes online,
    /// or a Fusion runner is already running, this one steps aside, so the same scene
    /// can hold both. Bots fill the rest of the grid, so solo you race Fill To - 1 of them.
    /// </summary>
    public class LocalRaceSession : MonoBehaviour, IRaceSession
    {
        [SerializeField, Min(1)] private int laps = 3;
        [Tooltip("Seconds after the scene starts before 'Get ready' (gives the headset time to place the rider and handlebar).")]
        [SerializeField, Min(0f)] private float startDelay = 2.5f;
        [Tooltip("How long 'Get ready' shows before 3-2-1.")]
        [SerializeField, Min(0f)] private float getReadySeconds = 2f;
        [SerializeField, Min(1f)] private float countdownSeconds = 3f;
        [Tooltip("Wait this long for a network session before running solo.")]
        [SerializeField, Min(0f)] private float networkGraceSeconds = 1f;
        [SerializeField] private BotSettings bots = new BotSettings();

        private RacePhase phase = RacePhase.Waiting;
        private float goTime = float.MaxValue;
        private float finishedAt = -1f;
        private bool active;
        private readonly List<BotRacer> botRacers = new List<BotRacer>();

        public RacePhase Phase => phase;
        public int Laps => PracticeMode.Active ? PracticeMode.Laps : laps;
        public float CountdownSeconds => countdownSeconds;
        public float TimeUntilGo => phase == RacePhase.Countdown ? goTime - Time.time : 0f;
        public float RaceTime => phase >= RacePhase.Racing ? Time.time - goTime : 0f;
        public bool IsNetworked => false;
        public float ResultsTimeRemaining => -1f;

        private IEnumerator Start()
        {
            yield return new WaitForSeconds(networkGraceSeconds);
            if (RaceSession.HasNetworkSession || FusionIsRunning())
            {
                enabled = false;
                yield break;
            }

            active = true;
            RaceSession.Register(this, RaceSession.SoloPriority);
            yield return new WaitForSeconds(Mathf.Max(0f, startDelay - networkGraceSeconds));
            if (!active) yield break;
            if (PracticeMode.Active) BeginPractice();
            else BeginCountdown();
        }

        // Straight to riding: no "Get ready" or 3-2-1.
        private void BeginPractice()
        {
            goTime = Time.time;
            phase = RacePhase.Racing;
            SpawnBots();
        }

        private void OnDisable()
        {
            active = false;
            RaceSession.Unregister(this);
            foreach (var bot in botRacers)
                if (bot) Destroy(bot.gameObject);
            botRacers.Clear();
        }

        private const float SoloWatchSeconds = 100f;

        private bool AllBotsFinished()
        {
            foreach (var bot in botRacers)
                if (bot && !bot.Finished) return false;
            return true;
        }

        private void BeginCountdown()
        {
            goTime = Time.time + getReadySeconds + countdownSeconds;
            phase = RacePhase.Countdown;
            SpawnBots();
        }

        // You start on pole, the bots line up behind.
        private void SpawnBots()
        {
            var track = RaceTrack.Instance;
            BotSettings settings = PracticeMode.Active ? PracticeMode.Bots() : bots;
            int count = Mathf.Clamp(settings.fillTo - 1, 0, BotSettings.MaxBots);
            if (count == 0 || track == null || !track.IsReady) return;

            var me = RaceProgress.Local;
            if (me && me.Scooter)
            {
                Pose pole = track.GridPose(0);
                me.Scooter.Teleport(pole.position, pole.rotation);
            }
            for (int i = 0; i < count; i++)
            {
                var bot = BotRacer.Create(i, count, settings);
                // Nobody should get hit by an item while learning.
                if (PracticeMode.Active && bot.TryGetComponent(out BotItems items)) items.enabled = false;
                bot.Load(BotRacer.StartState(track.GridPose(i + 1), track));
                bot.Driving = true;
                botRacers.Add(bot);
            }
        }

        private void Update()
        {
            if (!active) return;
            if (RaceSession.HasNetworkSession)
            {
                // A network race arrived late; let it run the show.
                enabled = false;
                return;
            }

            switch (phase)
            {
                case RacePhase.Countdown:
                    if (Time.time >= goTime) phase = RacePhase.Racing;
                    break;
                case RacePhase.Racing:
                    var me = RaceProgress.Local;
                    if (me && me.Finished)
                    {
                        if (finishedAt < 0f) finishedAt = Time.time;
                        // With a victory overlook in the scene you watch the bots finish from above, so the race
                        // runs on until they're all done (or a long grace time passes). Otherwise it ends now.
                        bool watch = VictoryOverlook.Available && botRacers.Count > 0 && !AllBotsFinished()
                            && Time.time - finishedAt < SoloWatchSeconds;
                        if (!watch) phase = RacePhase.Results;
                    }
                    break;
            }
        }

        public void GetStandings(List<RaceStanding> into)
        {
            into.Clear();
            var me = RaceProgress.Local;
            if (!me) return;
            into.Add(new RaceStanding
            {
                DisplayName = "You",
                Color = new Color(1f, 0.78f, 0.17f),
                IsLocal = true,
                Finished = me.Finished,
                FinishTime = me.FinishTime,
                BestLap = me.BestLapTime,
                CompletedLaps = me.CompletedLaps,
                Distance = me.RaceDistance,
                WorldPosition = me.transform.position,
            });
            foreach (var bot in botRacers)
            {
                if (!bot) continue;
                into.Add(new RaceStanding
                {
                    DisplayName = bot.DisplayName,
                    Color = bot.Color,
                    IsBot = true,
                    Finished = bot.Finished,
                    FinishTime = bot.FinishTime,
                    BestLap = bot.BestLapTime,
                    CompletedLaps = bot.CompletedLaps,
                    Distance = bot.RaceDistance,
                    WorldPosition = bot.transform.position,
                });
            }
            RaceSession.Rank(into);
        }

        /// <summary>Reloads the scene for a fresh race.</summary>
        public void RequestRestart()
        {
            if (!active) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
            {
                SceneManager.LoadScene(scene.buildIndex);
                return;
            }
#if UNITY_EDITOR
            // Campus Track Scene isn't in Build Settings, which LoadScene needs; the editor can still reload it.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Debug.LogWarning("[Race] Add this scene to Build Settings to restart it.");
#endif
        }

        private static bool FusionIsRunning()
        {
            foreach (var runner in NetworkRunner.Instances)
                if (runner && runner.IsRunning) return true;
            return false;
        }
    }
}
