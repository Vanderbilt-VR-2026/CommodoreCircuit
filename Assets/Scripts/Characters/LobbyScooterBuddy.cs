using CommodoreCircuit.Scooter;
using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// A small copy of a lobby player's scooter parked beside their avatar, in the paint job they picked on
    /// the whiteboard, so everyone in the lobby can see each other's scooter. It follows the avatar around
    /// and turns to face the way they look.
    /// </summary>
    public class LobbyScooterBuddy : MonoBehaviour
    {
        private const float Scale = 0.5f;
        private const float Side = 0.6f;

        private Transform head;
        private Transform ground;
        private MeshFilter filter;
        private int skin = -1;
        private float yaw;

        public static LobbyScooterBuddy Create(Transform parent, Transform head, Transform ground, int skin)
        {
            var go = new GameObject("Lobby Scooter");
            go.transform.SetParent(parent, false);
            var buddy = go.AddComponent<LobbyScooterBuddy>();
            buddy.head = head;
            buddy.ground = ground;
            buddy.filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CharacterModel.Shared();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.transform.localScale = Vector3.one * Scale;
            buddy.yaw = head ? head.eulerAngles.y : 0f;
            buddy.SetSkin(skin);
            buddy.Pose();
            return buddy;
        }

        /// <summary>Repaints it when the owner picks another scooter.</summary>
        public void SetSkin(int value)
        {
            value = ScooterSkins.Wrap(value);
            if (value == skin) return;
            skin = value;
            if (filter.sharedMesh) Destroy(filter.sharedMesh);
            filter.sharedMesh = ScooterPreview.Build(value);
        }

        private void LateUpdate() => Pose();

        private void Pose()
        {
            if (!head) return;
            Vector3 flat = head.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.04f)
            {
                float target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                yaw = Mathf.LerpAngle(yaw, target, 1f - Mathf.Exp(-3f * Time.deltaTime));
            }
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 floor = new Vector3(head.position.x, ground ? ground.position.y : 0f, head.position.z);
            transform.SetPositionAndRotation(floor + turn * new Vector3(Side, 0f, -0.1f), turn);
        }

        private void OnDestroy()
        {
            if (filter && filter.sharedMesh) Destroy(filter.sharedMesh);
        }
    }
}
