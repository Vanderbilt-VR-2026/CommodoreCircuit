using System.Collections.Generic;
using CommodoreCircuit.Scooter;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// In the lobby only: makes you as tall and wide as you chose on the "YOUR BODY" board. Your headset rig is
    /// scaled by your height, so the lobby really looks bigger or smaller to you, and everyone else sees the avatar
    /// at the matching size. It is not used in the race scene (the race has its own rig).
    ///
    /// It also puts the headset back into floor-level tracking. The scooter switches to seated "device" tracking for
    /// the race, and without this the lobby would keep that setting afterwards: heads then sit at the wrong height,
    /// which showed up as lobby avatars suddenly shrinking or growing.
    /// </summary>
    public class LobbyBodyScale : MonoBehaviour
    {
        private XROrigin origin;
        private float lastHeight = -1f;
        private float nextTrackingCheck;
        private float trackingChecksUntil;
        private readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (scene, mode) => TryAdd();
            TryAdd();
        }

        private static void TryAdd()
        {
            // The race scene has a scooter; only the lobby gets this.
            if (FindAnyObjectByType<ScooterController>() != null) return;
            if (FindAnyObjectByType<XROrigin>() == null) return;
            if (FindAnyObjectByType<LobbyBodyScale>() != null) return;
            new GameObject("Lobby Body Scale").AddComponent<LobbyBodyScale>();
        }

        private void Start()
        {
            origin = FindAnyObjectByType<XROrigin>();
            trackingChecksUntil = Time.unscaledTime + 12f;
        }

        private void OnDestroy()
        {
            // Leaving the lobby: give the rig its normal size back.
            if (origin) origin.transform.localScale = Vector3.one;
        }

        private void Update()
        {
            // The headset can take a few seconds to start, so keep making sure for a while.
            if (Time.unscaledTime < trackingChecksUntil && Time.unscaledTime >= nextTrackingCheck)
            {
                nextTrackingCheck = Time.unscaledTime + 1f;
                EnsureFloorTracking();
            }

            if (!origin) return;
            float height = BodySettings.Height;
            if (Mathf.Approximately(height, lastHeight)) return;
            lastHeight = height;
            origin.transform.localScale = Vector3.one * height;
        }

        private void EnsureFloorTracking()
        {
            if (origin && origin.RequestedTrackingOriginMode != XROrigin.TrackingOriginMode.Floor)
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var subsystem in subsystems)
            {
                if (!subsystem.running) continue;
                if ((subsystem.GetTrackingOriginMode() & TrackingOriginModeFlags.Floor) == 0)
                    subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            }
        }
    }
}
