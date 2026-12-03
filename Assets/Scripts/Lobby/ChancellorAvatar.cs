using UnityEngine;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// Brings the Chancellor Diermeier model at the lobby lectern to life, cheaply enough for Quest:
    ///   - breathes (a slow rise and fall of the chest),
    ///   - sways a touch from foot to foot,
    ///   - turns his head (or, for an unrigged model, his whole body a little) to look at you
    ///     when you're in front of him and close enough.
    /// Works with a rigged humanoid (head, neck and chest bones are found by Humanoid mapping
    /// or by name) and falls back to whole-body moves for a single static mesh. If the model
    /// comes with its own idle animation in an Animator, this layers the look-at on top of it.
    /// Each headset sees him look at its own player.
    /// Added by CommodoreCircuit > Lobby > Place Diermeier.
    /// </summary>
    public class ChancellorAvatar : MonoBehaviour
    {
        [Header("Look at the player")]
        [Tooltip("He notices you within this many metres.")]
        public float lookRange = 7f;
        [Tooltip("Furthest he turns his head left or right (degrees).")]
        public float maxYaw = 55f;
        [Tooltip("Furthest he tilts his head up or down (degrees).")]
        public float maxPitch = 20f;
        [Tooltip("How quickly he turns to look (higher = snappier).")]
        public float lookSpeed = 3f;
        [Tooltip("Unrigged model (like Tripo's): the whole body turns to face you, up to this far (degrees).")]
        public float bodyTurn = 45f;

        [Header("Idle")]
        public float breathsPerMinute = 14f;
        [Tooltip("Chest lift per breath (degrees of chest pitch, or fraction of height without bones).")]
        public float breathDepth = 1.6f;
        public float swayDegrees = 1.5f;
        public float swaySeconds = 7f;

        Transform head, neck, chest;
        Quaternion headRest, neckRest, chestRest, rootRest;
        Vector3 rootScale;
        bool animated;
        float lookWeight, yaw, pitch;
        float eyeHeight = 1.65f;   // above his origin, measured from the model in Awake

        void Awake()
        {
            var animator = GetComponentInChildren<Animator>();
            animated = animator && animator.runtimeAnimatorController;
            if (animator && animator.isHuman)
            {
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                        ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            }
            if (!head) head = FindBone("head");
            if (!neck) neck = FindBone("neck");
            if (!chest) chest = FindBone("spine2") ?? FindBone("chest") ?? FindBone("spine1") ?? FindBone("spine");

            if (head) headRest = head.localRotation;
            if (neck) neckRest = neck.localRotation;
            if (chest) chestRest = chest.localRotation;
            rootRest = transform.localRotation;
            rootScale = transform.localScale;

            // Eyes just under the top of his head, wherever the model's origin happens to be.
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                float top = float.MinValue;
                foreach (var r in renderers) top = Mathf.Max(top, r.bounds.max.y);
                eyeHeight = top - 0.12f - transform.position.y;
            }
        }

        // A bone whose name contains this (case-insensitive), skipping end markers like "HeadTop_End".
        Transform FindBone(string part)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (t != transform && n.Contains(part) && !n.Contains("end") && !n.Contains("top")) return t;
            }
            return null;
        }

        void LateUpdate()
        {
            float time = Time.time;
            float breath = Mathf.Sin(time * breathsPerMinute / 60f * Mathf.PI * 2f);
            float sway = Mathf.Sin(time / swaySeconds * Mathf.PI * 2f) * swayDegrees;

            // Where the viewer is, relative to him: in front, in range?
            float wantWeight = 0f, wantYaw = 0f, wantPitch = 0f;
            Camera eyes = Camera.main;
            if (eyes)
            {
                Vector3 to = eyes.transform.position - (head ? head.position : transform.position + Vector3.up * eyeHeight);
                // Measured from where he faces at rest, not where he's turned to, or turning toward
                // you would change the answer and he'd swing back and forth.
                Quaternion rest = (transform.parent ? transform.parent.rotation : Quaternion.identity) * rootRest;
                Vector3 local = Quaternion.Inverse(rest) * to;
                float flat = new Vector2(local.x, local.z).magnitude;
                if (to.magnitude < lookRange && local.z > -0.2f * flat)
                {
                    wantWeight = 1f;
                    wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxYaw, maxYaw);
                    wantPitch = Mathf.Clamp(-Mathf.Atan2(local.y, Mathf.Max(0.1f, flat)) * Mathf.Rad2Deg, -maxPitch, maxPitch);
                }
            }
            float k = 1f - Mathf.Exp(-lookSpeed * Time.deltaTime);
            lookWeight = Mathf.Lerp(lookWeight, wantWeight, k);
            yaw = Mathf.Lerp(yaw, wantYaw, k);
            pitch = Mathf.Lerp(pitch, wantPitch, k);

            if (head)
            {
                // Bones: breathe with the chest, split the look between neck and head.
                // With an Animator the clip has already posed the bones this frame; add on top of it.
                if (chest) chest.localRotation = (animated ? chest.localRotation : chestRest) * Quaternion.Euler(-breath * breathDepth, 0f, 0f);
                ApplyLook(neck, neckRest, 0.4f);
                ApplyLook(head, headRest, neck ? 0.6f : 1f);
                transform.localRotation = rootRest * Quaternion.Euler(0f, sway * 0.5f, 0f);
            }
            else
            {
                // One static mesh: the whole body turns a little toward you and breathes by scale.
                transform.localRotation = rootRest * Quaternion.Euler(0f, sway + Mathf.Clamp(yaw, -bodyTurn, bodyTurn) * lookWeight, 0f);
                transform.localScale = Vector3.Scale(rootScale, new Vector3(1f, 1f + breath * breathDepth * 0.002f, 1f));
            }
        }

        // Turn a bone by a share of the look, in world terms (yaw around up, pitch around his right),
        // so it works whatever way the rig's bone axes point.
        void ApplyLook(Transform bone, Quaternion rest, float share)
        {
            if (!bone) return;
            Quaternion baseRotation = animated ? bone.localRotation : rest;
            bone.localRotation = baseRotation;
            Quaternion turn = Quaternion.AngleAxis(yaw * share * lookWeight, transform.up)
                              * Quaternion.AngleAxis(pitch * share * lookWeight, transform.right);
            bone.rotation = turn * bone.rotation;
        }
    }
}
