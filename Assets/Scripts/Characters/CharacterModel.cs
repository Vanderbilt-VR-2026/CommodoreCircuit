using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// A rider made of two meshes: a head that sits where the head target is, and a body that
    /// stretches from the scooter deck up to just under the head, leaning as the rider leans.
    ///
    /// Create one under a scooter (fixed head position, third-person view), under a remote racer
    /// (head follows the networked head transform) or on a lobby whiteboard (fixed head, spinning).
    /// </summary>
    public class CharacterModel : MonoBehaviour
    {
        private const float DeckHeight = 0.25f;
        private const float NeckDrop = 0.18f;   // head centre to the top of the body (the collar), along the neck
        private static readonly Vector3 FeetOffset = new Vector3(0f, DeckHeight, -0.05f);

        private static Material sharedMaterial;

        public int Index { get; private set; } = -1;

        private Transform headTarget;
        private bool standing;
        private Transform ground;
        private float bodyYaw;
        private Vector3 fixedHeadLocal;
        private Transform head;
        private Transform body;
        private MeshFilter headFilter;
        private MeshFilter bodyFilter;
        private Material markerMaterial;

        /// <summary>
        /// Builds a rider under 'parent'. If 'headTarget' is set the head follows it; otherwise the
        /// head sits at 'fixedHeadLocal' (in the parent's space).
        /// </summary>
        public static CharacterModel Create(Transform parent, int index, Transform headTarget, Vector3 fixedHeadLocal)
        {
            var root = new GameObject("Character");
            root.transform.SetParent(parent, false);
            var model = root.AddComponent<CharacterModel>();
            model.headTarget = headTarget;
            model.fixedHeadLocal = fixedHeadLocal;
            model.head = MakePart("Head", root.transform, out model.headFilter);
            model.body = MakePart("Body", root.transform, out model.bodyFilter);
            model.Apply(index);
            model.Pose();
            return model;
        }

        /// <summary>
        /// A rider standing on the ground (lobby avatars, the mirror): the head follows 'headTarget', and
        /// the body stands upright under it on the floor, turning to follow where the head looks.
        /// 'ground' gives the floor height (null = world y 0).
        /// </summary>
        public static CharacterModel CreateStanding(Transform parent, int index, Transform headTarget, Transform ground)
        {
            var root = new GameObject("Character");
            root.transform.SetParent(parent, false);
            var model = root.AddComponent<CharacterModel>();
            model.headTarget = headTarget;
            model.standing = true;
            model.ground = ground;
            model.head = MakePart("Head", root.transform, out model.headFilter);
            model.body = MakePart("Body", root.transform, out model.bodyFilter);
            model.Apply(index);
            model.Pose();
            return model;
        }

        /// <summary>A small floating gem in the player's colour, so you can tell racers apart.</summary>
        public void AddMarker(Color color)
        {
            if (!head) return;
            var go = new GameObject("Marker");
            go.transform.SetParent(head, false);
            go.transform.localPosition = new Vector3(0f, 0.32f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = CharacterBuilder.Gem();
            var renderer = go.AddComponent<MeshRenderer>();
            markerMaterial = new Material(Shared()) { name = "Racer Marker" };
            markerMaterial.SetColor("_Tint", color);
            markerMaterial.SetFloat("_Ambient", 0.9f);
            renderer.sharedMaterial = markerMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Swaps to another outfit.</summary>
        public void Apply(int index)
        {
            index = CharacterSelection.Wrap(index);
            if (index == Index) return;
            Index = index;
            headFilter.sharedMesh = CharacterBuilder.Head(index);
            bodyFilter.sharedMesh = CharacterBuilder.Body(index, !standing);
        }

        private void LateUpdate() => Pose();

        private void Pose()
        {
            if (!head) return;

            if (headTarget)
                head.SetPositionAndRotation(headTarget.position, headTarget.rotation);
            else
            {
                head.localPosition = fixedHeadLocal;
                head.localRotation = Quaternion.identity;
            }

            if (standing)
            {
                PoseStanding();
                return;
            }

            // Stretch the body from the deck up to just under the head.
            // The neck follows the head's tilt (about 60% of it), so when the player looks down or leans the
            // collar stays under the neck instead of the neck swinging off to one side.
            Vector3 neckDown = Vector3.Slerp(transform.up, head.up, 0.6f).normalized;
            Vector3 neck = transform.InverseTransformPoint(head.position - neckDown * NeckDrop);
            Vector3 span = neck - FeetOffset;
            // Before the first head update arrives the head sits at the root; keep a sane shape.
            if (span.y < 0.4f) span = new Vector3(0f, CharacterBuilder.BodyHeight, 0f);

            body.localPosition = FeetOffset;
            body.localRotation = Quaternion.FromToRotation(Vector3.up, span);
            body.localScale = new Vector3(1f, span.magnitude / CharacterBuilder.BodyHeight, 1f);
        }

        // Upright body from the floor up to just under the head, turning (smoothly) to where the head faces.
        private void PoseStanding()
        {
            Vector3 headPos = head.position;
            float floor = ground ? ground.position.y : 0f;

            Vector3 flat = head.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.04f)
            {
                float target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                bodyYaw = Mathf.LerpAngle(bodyYaw, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
            }

            float length = Mathf.Max(0.6f, headPos.y - NeckDrop - floor);
            body.SetPositionAndRotation(new Vector3(headPos.x, floor, headPos.z), Quaternion.Euler(0f, bodyYaw, 0f));
            body.localScale = new Vector3(1f, length / CharacterBuilder.BodyHeight, 1f);
        }

        private static Transform MakePart(string name, Transform parent, out MeshFilter filter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Shared();
            return go.transform;
        }

        /// <summary>The one vertex-coloured material every character shares.</summary>
        public static Material Shared()
        {
            if (sharedMaterial) return sharedMaterial;
            Shader shader = Resources.Load<Shader>("CharacterLowPoly");
            if (!shader) shader = Shader.Find("CommodoreCircuit/CharacterLowPoly");
            // Unlit but vertex-coloured, and always in the build.
            if (!shader) shader = Shader.Find("Sprites/Default");
            sharedMaterial = new Material(shader) { name = "Character" };
            return sharedMaterial;
        }

        private void OnDestroy()
        {
            if (markerMaterial) Destroy(markerMaterial);
        }
    }
}
