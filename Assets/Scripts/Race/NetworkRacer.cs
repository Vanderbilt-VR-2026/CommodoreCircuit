using System.Collections.Generic;
using CommodoreCircuit.Interactables;
using Fusion;
using UnityEngine;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// The Network Racer prefab, spawned once per player on the race track.
    /// Each client owns its own racer in Shared mode, so each client:
    ///   - puts its scooter on its own grid slot (the slot index the lobby already gave it),
    ///   - writes its race numbers here from its local <see cref="RaceProgress"/>,
    ///   - copies its scooter's pose onto this object and its headset onto <see cref="head"/>.
    /// NetworkTransforms on the root and the Head child send those poses to everyone else,
    /// where <see cref="RemoteRacerVisual"/> draws a scooter and rider in the player's color.
    /// Every client reads everyone's numbers to build the standings. No RPCs needed.
    /// (CommodoreCircuit > Race > Set Up Network Racer Prefab adds the Head and NetworkTransforms.)
    /// </summary>
    public class NetworkRacer : NetworkBehaviour
    {
        public static readonly List<NetworkRacer> All = new List<NetworkRacer>();

        [Tooltip("Child with its own NetworkTransform. The owner moves it to their headset.")]
        [SerializeField] private Transform head;

        [Networked] public float Distance { get; set; }
        [Networked] public int CompletedLaps { get; set; }
        [Networked] public NetworkBool Finished { get; set; }
        [Networked] public float FinishTime { get; set; }
        [Networked] public float BestLap { get; set; }
        /// <summary>This player's race scene is loaded and their scooter is on its grid slot.</summary>
        [Networked] public NetworkBool Ready { get; set; }
        /// <summary>Which campus-life outfit this player picked in the lobby (CharacterSelection).</summary>
        [Networked] public int CharacterIndex { get; set; }
        /// <summary>Which scooter paint job this player picked in the lobby (ScooterSkins).</summary>
        [Networked] public int SkinIndex { get; set; }
        /// <summary>How tall / heavy this player made their character in the lobby (percent; 0 = not sent yet). Looks only.</summary>
        [Networked] public int BodyHeightPercent { get; set; }
        [Networked] public int BodyWeightPercent { get; set; }
        /// <summary>This player is up on the victory overlook; everyone else sees them as a <see cref="GodDrone"/>.</summary>
        [Networked] public NetworkBool InGod { get; set; }
        [Networked] public Vector3 GodPosition { get; set; }
        [Networked] public float GodYaw { get; set; }
        [Networked] public float GodScale { get; set; }
        /// <summary>Seconds of Commodore Card shield this player has left (0 = no shield). Drives their bubble on other screens.</summary>
        [Networked] public float ShieldLeft { get; set; }
        /// <summary>How many hits this player's shields have blocked, so other screens can play the burst.</summary>
        [Networked] public int ShieldBlocks { get; set; }

        public PlayerRef Player => Object ? Object.StateAuthority : PlayerRef.None;
        public bool IsLive => Object && Object.IsValid;

        private bool placedOnGrid;
        private RacerEffects watchedEffects;
        private int blockedHits;

        public override void Spawned()
        {
            if (!All.Contains(this)) All.Add(this);

            // Everyone else's racer gets a visible scooter and rider. Our own stays invisible:
            // we're already sitting on the real scooter. The lobby avatar also carries a
            // NetworkRacer, but it has its own body, so it's skipped.
            if (!HasStateAuthority && !GetComponent<FusionNetworkPlayer>() && !GetComponent<RemoteRacerVisual>())
                gameObject.AddComponent<RemoteRacerVisual>().Init(head, FusionNetworkPlayer.ColorForPlayer(Player));

            // And while they look over the course from the overlook, a drone with their character on top.
            if (!HasStateAuthority && !GetComponent<FusionNetworkPlayer>() && !GetComponent<GodDrone>())
                gameObject.AddComponent<GodDrone>().Init(this, FusionNetworkPlayer.ColorForPlayer(Player));
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => All.Remove(this);

        private void OnDestroy()
        {
            All.Remove(this);
            if (watchedEffects) watchedEffects.onShieldBlocked.RemoveListener(OnShieldBlocked);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            CharacterIndex = CommodoreCircuit.Characters.CharacterSelection.Index;
            SkinIndex = CommodoreCircuit.Scooter.ScooterSkins.Index;
            BodyHeightPercent = CommodoreCircuit.Characters.BodySettings.ToPercent(CommodoreCircuit.Characters.BodySettings.Height);
            BodyWeightPercent = CommodoreCircuit.Characters.BodySettings.ToPercent(CommodoreCircuit.Characters.BodySettings.Weight);

            // Tell everyone where our overlook view is (or that we are back on the ground).
            if (VictoryOverlook.TryGetGodPose(out Vector3 eyes, out float yaw, out float scale))
            {
                InGod = true;
                GodPosition = eyes;
                GodYaw = yaw;
                GodScale = scale;
            }
            else if (InGod) InGod = false;

            var me = RaceProgress.Local;
            bool onTrack = me != null && RaceTrack.Instance != null && RaceTrack.Instance.IsReady;
            if (onTrack && !placedOnGrid) PlaceOnGrid(me);
            Ready = onTrack && placedOnGrid;
            if (me != null) FollowRider(me);
            ShareShield(me);
            if (me == null || Finished) return;   // once finished the result is final

            Distance = me.RaceDistance;
            CompletedLaps = me.CompletedLaps;
            BestLap = me.BestLapTime;
            if (me.Finished)
            {
                FinishTime = me.FinishTime;
                Finished = true;
            }
        }

        // Every client loads the same scene, so every scooter starts on the same start line.
        // Move ours to the grid slot matching our lobby slot, before the countdown.
        private void PlaceOnGrid(RaceProgress me)
        {
            placedOnGrid = true;
            // Joined after GO (the race didn't wait for us): don't teleport someone mid-race.
            var session = RaceSession.Current;
            if (session != null && session.Phase > RacePhase.Countdown) return;
            if (me.Scooter == null) return;

            var lobby = FusionPlayerSpawnerAndLobbyController.Instance;
            int slot = lobby ? lobby.SpawnPlayers.IndexOf(Runner.LocalPlayer) : 0;
            Pose pose = RaceTrack.Instance.GridPose(Mathf.Max(0, slot));
            me.Scooter.Teleport(pose.position, pose.rotation);
            Debug.Log($"[Race] {Runner.LocalPlayer} starts on grid slot {slot}.", this);
        }

        // ------------------------------------------------------------ items

        /// <summary>Our own racer on the track (not the lobby avatar). Null offline.</summary>
        public static NetworkRacer LocalRacer
        {
            get
            {
                foreach (var r in All)
                    if (r && r.IsLive && r.HasStateAuthority && !r.GetComponent<FusionNetworkPlayer>()) return r;
                return null;
            }
        }

        /// <summary>Adds the body centre (0.7 m up) of every other player's racer to <paramref name="into"/>.</summary>
        public static void GetRemoteBodies(List<Vector3> into)
        {
            foreach (var r in All)
            {
                if (!r || !r.IsLive || r.HasStateAuthority || r.GetComponent<FusionNetworkPlayer>()) continue;
                into.Add(r.transform.position + Vector3.up * 0.7f);
            }
        }

        /// <summary>The nearest other player's racer whose body is within <paramref name="radius"/> of <paramref name="point"/>.</summary>
        public static NetworkRacer FindRemoteNear(Vector3 point, float radius)
        {
            NetworkRacer best = null;
            float bestSq = radius * radius;
            foreach (var r in All)
            {
                if (!r || !r.IsLive || r.HasStateAuthority || r.GetComponent<FusionNetworkPlayer>()) continue;
                float d = (r.transform.position + Vector3.up * 0.7f - point).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = r; }
            }
            return best;
        }

        /// <summary>We used an item: everyone else spawns their own copy of it. Does nothing offline.</summary>
        public static void BroadcastItem(ItemType type, Vector3 position, Vector3 direction)
        {
            var me = LocalRacer;
            if (me != null) me.RpcItemUsed((byte)type, position, direction);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RpcItemUsed(byte type, Vector3 position, Vector3 direction)
        {
            if (HasStateAuthority) return;   // the sender already spawned theirs, with no delay
            ItemSpawner.Spawn((ItemType)type, position, direction, owner: false);
        }

        /// <summary>Our cannonball struck this player: tell their headset to apply the hit.</summary>
        public void SendItemHit(float slowDuration, float slowMultiplier)
        {
            if (IsLive) RpcItemHit(slowDuration, slowMultiplier);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RpcItemHit(float slowDuration, float slowMultiplier)
        {
            // Runs on the struck player's headset. Their shield, if any, blocks it.
            var me = RaceProgress.Local;
            var effects = me && me.Scooter ? me.Scooter.GetComponent<IRacerEffects>() : null;
            effects?.ApplyHazard(new HazardHit { slowDuration = slowDuration, slowMultiplier = slowMultiplier });
        }

        // Our shield, for everyone else's copy of our bubble (RemoteRacerVisual).
        private void ShareShield(RaceProgress me)
        {
            var effects = me && me.Scooter ? me.Scooter.GetComponent<RacerEffects>() : null;
            if (effects != watchedEffects)
            {
                if (watchedEffects) watchedEffects.onShieldBlocked.RemoveListener(OnShieldBlocked);
                watchedEffects = effects;
                if (effects) effects.onShieldBlocked.AddListener(OnShieldBlocked);
            }
            ShieldLeft = effects ? effects.ShieldTimeLeft : 0f;
            ShieldBlocks = blockedHits;
        }

        private void OnShieldBlocked() => blockedHits++;

        // Copy our scooter and headset onto this object; the NetworkTransforms do the rest.
        private void FollowRider(RaceProgress me)
        {
            Transform scooter = me.Scooter ? me.Scooter.transform : me.transform;
            transform.SetPositionAndRotation(scooter.position, scooter.rotation);

            Camera eyes = Camera.main;
            if (head && eyes)
            {
                // In third-person view the camera floats behind the scooter, so show the rider
                // sitting on it instead of wherever the camera happens to be.
                if (VictoryOverlook.Active || (me.Scooter && me.Scooter.ThirdPersonControls))
                    head.SetPositionAndRotation(scooter.TransformPoint(0f, me.Scooter ? me.Scooter.RiderEyeHeight : 1.2f, 0f), scooter.rotation);
                else
                    head.SetPositionAndRotation(eyes.transform.position, eyes.transform.rotation);
            }
        }
    }
}
