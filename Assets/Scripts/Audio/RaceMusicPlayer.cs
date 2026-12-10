using CommodoreCircuit.Race;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CommodoreCircuit.Audio
{
    /// <summary>
    /// Plays a playlist: when one song ends the next starts, and after
    /// the last one it stays quiet, or starts over with Loop Playlist (the lobby
    /// uses that). Each race shuffles the order. Music is local, so each player
    /// hears their own order on their own headset and nothing goes over the network.
    ///
    /// While racing, Y on the left controller (N on a keyboard) skips to the next song.
    ///
    /// In a race the music dips when the final lap starts, so the final-lap
    /// sting (RaceTimerHud's Final Lap Clip) can be heard over it.
    ///
    /// Set the song files to Load Type = Compressed In Memory, with Preload Audio Data
    /// and Load In Background on. Streaming them was unreliable on the Quest.
    /// Lines starting [Music] in the headset log say what it's doing.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class RaceMusicPlayer : MonoBehaviour
    {
        [SerializeField] private AudioClip[] playlist;
        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;
        [Tooltip("Wait for GO before the first song, so the countdown beeps are clear. Off starts as soon as the scene loads.")]
        [SerializeField] private bool waitForGo = true;
        [Tooltip("Start the playlist again after the last song. On for the lobby, where players can stay a while.")]
        [SerializeField] private bool loopPlaylist;

        [Header("Final lap")]
        [Tooltip("Music volume (fraction of normal) while the final-lap sting plays. 1 = no dip.")]
        [SerializeField, Range(0f, 1f)] private float finalLapDuckLevel = 0.35f;
        [Tooltip("How long the dip lasts, in seconds. Match it to the length of the sting.")]
        [SerializeField, Min(0f)] private float finalLapDuckSeconds = 6f;
        [Tooltip("Seconds to fade down into the dip and back up out of it.")]
        [SerializeField, Min(0.01f)] private float duckFade = 0.4f;

        private AudioSource source;
        private int trackIndex = -1;
        private float trackStartTime;
        // Set once the current song has really been heard playing. Until then a stopped source means
        // it's still loading, not that it finished.
        private bool trackStarted, retried;
        // A song that hasn't started after this long is skipped (missing or unreadable file).
        private const float StartTimeout = 15f;
        private bool hasFocus = true;
        private float duckUntil = -1f;
        private bool duckedFinalLap;
        private float playedTo;
        private InputAction nextSongAction;
        // The song the last race opened with, so the next one opens with something else.
        private static AudioClip lastOpener;

        public AudioClip CurrentTrack => trackIndex >= 0 && trackIndex < playlist.Length ? playlist[trackIndex] : null;

        /// <summary>For a player made in code: this one song, starting now, over and over.</summary>
        public void PlayOnLoop(AudioClip clip, float level)
        {
            playlist = new[] { clip };
            volume = level;
            if (source) source.volume = level;
            waitForGo = false;
            loopPlaylist = true;
        }

        private void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = volume;
            GameAudio.Route(source, GameAudio.Channel.Music);

            nextSongAction = new InputAction("NextSong", InputActionType.Button);
            nextSongAction.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");   // Y
            nextSongAction.AddBinding("<Keyboard>/n");
        }

        private void OnDestroy() => nextSongAction?.Dispose();

        private void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
            nextSongAction.Enable();
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged;
            nextSongAction.Disable();
        }

        // Only mid-race: after you finish, Y skips the victory view instead. The lobby has one song.
        private bool WantsNextSong()
        {
            if (!waitForGo || !nextSongAction.WasPressedThisFrame() || RacePauseMenu.IsOpen) return false;
            var me = RaceProgress.Local;
            return me != null && !me.Finished;
        }

        // When the headset switches audio devices (headphones, microphone), Unity stops every
        // source. Pick the song back up where it was instead of treating it as finished.
        private void OnAudioChanged(bool deviceChanged)
        {
            if (!trackStarted || !source.clip) return;
            Debug.Log($"[Music] audio device changed; resuming \"{source.clip.name}\".", this);
            source.Play();
            source.time = Mathf.Clamp(playedTo, 0f, Mathf.Max(0f, source.clip.length - 0.1f));
        }

        private void Update()
        {
            if (playlist == null || playlist.Length == 0) return;
            UpdateFinalLapDuck();

            if (trackIndex < 0)
            {
                if (waitForGo)
                {
                    // The practice ride has no music; it's saved for real races.
                    var session = RaceSession.Current;
                    if (PracticeMode.Active || session == null || session.Phase < RacePhase.Racing) return;
                }
                if (waitForGo) Shuffle();
                PlayTrack(0);
                return;
            }

            if (WantsNextSong())
            {
                // Round to the first again after the last, or if the playlist already ran out.
                PlayTrack((trackIndex + 1) % playlist.Length);
                RaceHaptics.Pulse(0.3f, 0.08f);
                return;
            }

            if (trackIndex >= playlist.Length) return;

            // The headset menu pauses audio: that's not the song ending.
            if (!hasFocus) return;
            if (source.isPlaying)
            {
                if (!trackStarted) Debug.Log($"[Music] playing \"{source.clip.name}\" at volume {GameAudio.GetVolume(GameAudio.Channel.Music):P0}.", this);
                trackStarted = true;
                playedTo = source.time;
                return;
            }
            // Songs can take a while to load on the Quest (much longer than in the editor), so a
            // song only counts as over once it has actually played. One that never starts, or whose
            // file failed to load, is skipped.
            AudioClip clip = source.clip;
            bool failed = clip && clip.loadState == AudioDataLoadState.Failed;
            if (trackStarted || failed || Time.unscaledTime - trackStartTime > StartTimeout)
            {
                if (!trackStarted) Debug.LogWarning($"[Music] \"{(clip ? clip.name : "?")}\" didn't start; skipping it.", this);
                PlayTrack(trackIndex + 1);
            }
            else if (!retried && clip && clip.loadState == AudioDataLoadState.Loaded && Time.unscaledTime - trackStartTime > 2f)
            {
                retried = true;
                source.Play();   // loaded but still silent: the first Play() came too early, so start it once more
            }
        }

        // A new random order of a copy of the playlist. Its own generator, so it differs between
        // players even if something else has seeded Unity's.
        private void Shuffle()
        {
            var random = new System.Random(System.Guid.NewGuid().GetHashCode());
            playlist = (AudioClip[])playlist.Clone();
            for (int i = playlist.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (playlist[i], playlist[j]) = (playlist[j], playlist[i]);
            }
            if (playlist.Length > 1 && playlist[0] == lastOpener)
            {
                int j = 1 + random.Next(playlist.Length - 1);
                (playlist[0], playlist[j]) = (playlist[j], playlist[0]);
            }
            lastOpener = playlist[0];
        }

        private void PlayTrack(int index)
        {
            // Skip empty slots in the list.
            while (index < playlist.Length && playlist[index] == null) index++;
            if (index >= playlist.Length && loopPlaylist)
            {
                index = 0;
                while (index < playlist.Length && playlist[index] == null) index++;
            }
            trackIndex = index;
            if (index >= playlist.Length)
            {
                source.Stop();
                return;
            }

            source.clip = playlist[index];
            if (source.clip.loadState == AudioDataLoadState.Unloaded) source.clip.LoadAudioData();
            source.Play();
            trackStartTime = Time.unscaledTime;
            trackStarted = false;
            retried = false;
        }

        // The final lap starts once every lap but one is done. Dip once per race.
        private void UpdateFinalLapDuck()
        {
            var me = RaceProgress.Local;
            if (me != null)
            {
                bool onFinalLap = me.Laps > 1 && me.CompletedLaps == me.Laps - 1 && !me.Finished;
                if (onFinalLap && !duckedFinalLap)
                {
                    duckedFinalLap = true;
                    duckUntil = Time.time + finalLapDuckSeconds;
                }
                else if (me.CompletedLaps == 0)
                {
                    duckedFinalLap = false;   // race restarted
                }
            }

            float target = Time.time < duckUntil ? volume * finalLapDuckLevel : volume;
            source.volume = Mathf.MoveTowards(source.volume, target, volume / duckFade * Time.deltaTime);
        }

        private void OnApplicationFocus(bool focus) => hasFocus = focus;
        private void OnApplicationPause(bool paused) => hasFocus = !paused;
    }
}
