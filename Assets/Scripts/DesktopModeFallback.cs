using System.Collections;
using CommodoreCircuit.Lobby;
using CommodoreCircuit.Scooter;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// Lets people without a headset test the game with keyboard and mouse.
/// Adds itself to every scene, so nothing needs to be placed by hand. If no
/// headset turns up, it lifts the camera to eye height, lets the mouse click
/// world-space menus like the chalkboard, and adds the WASD walker in the lobby.
/// On the race track it puts the camera at the rider's eyes (true first person, like
/// the headset); T switches to the same third-person chase camera headset players get.
/// </summary>
public class DesktopModeFallback : MonoBehaviour
{
    private const float HeadsetWait = 5f;
    private const float EyeHeight = 1.6f;

    // Null until the first scene has checked for a headset; later scenes reuse the answer.
    private static bool? desktopMode;
    public static bool IsDesktopMode => desktopMode == true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        // The first scene has already loaded by now, so cover it here and the rest on load.
        AddToScene();
        SceneManager.sceneLoaded += (scene, mode) => { if (mode == LoadSceneMode.Single) AddToScene(); };
    }

    // Not DontDestroyOnLoad: each scene gets its own, which is gone when the scene unloads.
    private static void AddToScene() => new GameObject(nameof(DesktopModeFallback)).AddComponent<DesktopModeFallback>();

    private IEnumerator Start()
    {
        if (desktopMode == null)
        {
            float waited = 0f;
            while (!XRSettings.isDeviceActive && waited < HeadsetWait)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            desktopMode = !XRSettings.isDeviceActive;
            if (desktopMode == true) Debug.Log("No headset found; using keyboard and mouse.");
        }
        if (desktopMode != true) yield break;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        EnableMouseOnWorldCanvases();

        var scooter = FindFirstObjectByType<ScooterController>();
        if (scooter)
        {
            UseRiderCamera(scooter);
            yield break;
        }

        var origin = FindFirstObjectByType<XROrigin>();
        if (!origin) yield break;

        // Floor tracking leaves the camera on the ground when nothing tracks a head.
        if (origin.CameraFloorOffsetObject)
            origin.CameraFloorOffsetObject.transform.localPosition = new Vector3(0f, EyeHeight, 0f);
        if (!origin.GetComponent<LobbyPlayerController>())
            origin.gameObject.AddComponent<LobbyPlayerController>();
    }

    // First person without a headset: the camera sits where a VR rider's eyes would be, just
    // behind the handlebar, tipped down so the bars, boost canister and dashboard are in view
    // the way a headset rider sees them when glancing down. A headset's field of view is much
    // wider than a monitor's default 60 degrees, so first person widens it to match.
    private const float RiderLookDown = 16f;
    private const float FirstPersonFov = 85f;

    private ScooterController rider;
    private Camera riderCamera;
    private float normalFov;

    /// <summary>
    /// Where the desktop camera sits in first person, in the scooter's local space: the rider's
    /// eye height, standing behind the handlebar like a VR rider. ThirdPersonView builds its
    /// chase camera from this on desktop, so both views match what a headset player sees.
    /// </summary>
    public static void RiderEyePose(ScooterController scooter, out Vector3 localPosition, out Quaternion localRotation)
    {
        float z;
        if (scooter.HasHandlebarPose)
        {
            z = scooter.HandlebarCenterLocal.z - scooter.BarsAheadOfHead;
        }
        else
        {
            Transform rig = scooter.LeftHandAnchor ? scooter.LeftHandAnchor.parent : null;
            z = rig && rig != scooter.transform && rig.IsChildOf(scooter.transform)
                ? scooter.transform.InverseTransformPoint(rig.position).z
                : 0f;
        }
        localPosition = new Vector3(0f, scooter.RiderEyeHeight, z);
        localRotation = Quaternion.Euler(RiderLookDown, 0f, 0f);
    }

    // The camera's Tracked Pose Driver would otherwise drag it down to the scooter's base.
    private void UseRiderCamera(ScooterController scooter)
    {
        Camera eye = Camera.main;
        if (!eye) return;
        var poseDriver = eye.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
        if (poseDriver) poseDriver.enabled = false;
        // Bars where the model's handlebar is, so the dashboard shows as in VR.
        scooter.UseDesktopHandlebarPose();
        rider = scooter;
        riderCamera = eye;
        normalFov = eye.fieldOfView;
        PlaceRiderCamera();
    }

    // Runs every frame so nothing else can move the camera back. Third person (T) moves the
    // camera itself, so leave it alone while that's on (with the normal field of view).
    private void LateUpdate()
    {
        if (!rider || !riderCamera) return;
        bool firstPerson = !ThirdPersonView.Enabled && !ThirdPersonView.Suspended;
        riderCamera.fieldOfView = firstPerson ? FirstPersonFov : normalFov;
        if (ThirdPersonView.Enabled && !ThirdPersonView.Suspended) return;
        PlaceRiderCamera();
    }

    private void PlaceRiderCamera()
    {
        RiderEyePose(rider, out Vector3 local, out Quaternion rotation);
        Transform scooter = rider.transform;
        riderCamera.transform.SetPositionAndRotation(scooter.TransformPoint(local), scooter.rotation * rotation);
    }

    // The chalkboard only has a Tracked Device Graphic Raycaster, which ignores the mouse.
    private static void EnableMouseOnWorldCanvases()
    {
        Camera eye = Camera.main;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.renderMode != RenderMode.WorldSpace || !canvas.isRootCanvas) continue;
            if (!canvas.GetComponent<GraphicRaycaster>()) canvas.gameObject.AddComponent<GraphicRaycaster>();
            if (eye) canvas.worldCamera = eye;
        }
    }
}
