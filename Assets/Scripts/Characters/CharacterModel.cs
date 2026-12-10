using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// A rider made of low-poly pieces, in one of three poses (see <see cref="BodyMode"/>):
    ///
    ///   Riding   the body is one mesh stretched from the scooter deck up to just under the head, arms out to the
    ///            handlebar and feet on the deck. Used on scooters and in previews.
    ///   Standing a lobby avatar. The torso is a fixed-size piece with its own height and weight; the neck, both
    ///            arms and both legs are separate pieces that move: the arms reach for the owner's hands, the legs
    ///            bend to fit the owner's head height and step as they walk, and the torso leans toward the head.
    ///            The body NEVER stretches to match the head, so people can't "grow" or "shrink".
    ///   Seated   sitting with the legs dangling (the god-mode drone riders).
    ///
    /// In every pose the neck is two short pieces joined in a curve between the collar and the head, so it bends
    /// when the head tilts or leans instead of sticking out of the body.
    /// </summary>
    public class CharacterModel : MonoBehaviour
    {
        private const float DeckHeight = 0.25f;
        private const float NeckDrop = 0.18f;   // head centre to the top of the collar, along the neck
        private static readonly Vector3 FeetOffset = new Vector3(0f, DeckHeight, -0.05f);

        // Standing avatars
        private const float MaxLean = 0.30f;     // how far (m) the head may get ahead of the feet before they step
        private const float FeetDrift = 0.35f;   // how fast (m/s) the feet catch up when the head is just swaying
        private const float StepsPerMetre = 4.5f; // walk-cycle radians per metre walked

        private static Material sharedMaterial;

        public int Index { get; private set; } = -1;

        private BodyMode mode;
        private Transform headTarget;
        private Transform ground;
        private Vector3 fixedHeadLocal;
        private Transform head;
        private Transform body;
        private MeshFilter headFilter;
        private MeshFilter bodyFilter;
        private Material markerMaterial;

        // Neck (all poses)
        private Transform neckLower, neckUpper;

        // Standing pieces
        private class ArmParts { public Transform Upper, Lower; public MeshFilter UpperFilter, LowerFilter; }
        private class LegParts { public Transform Thigh, Shin, Shoe; public MeshFilter ThighFilter, ShinFilter, ShoeFilter; }
        private ArmParts[] arms;      // [0] left, [1] right
        private LegParts[] legs;
        private Transform leftHand, rightHand;
        private float heightScale = 1f, girth = 1f;
        private float bodyYaw;
        private Vector3 anchor, lastAnchor, anchorVelocity;
        private bool hasAnchor;
        private float walkPhase, walkBlend;

        // ------------------------------------------------------------------ creation

        /// <summary>
        /// Builds a rider under 'parent'. If 'headTarget' is set the head follows it; otherwise the
        /// head sits at 'fixedHeadLocal' (in the parent's space).
        /// </summary>
        public static CharacterModel Create(Transform parent, int index, Transform headTarget, Vector3 fixedHeadLocal)
        {
            var model = Make(parent, BodyMode.Riding, index);
            model.headTarget = headTarget;
            model.fixedHeadLocal = fixedHeadLocal;
            model.Pose();
            return model;
        }

        /// <summary>
        /// A rider standing on the ground (lobby avatars): the head follows 'headTarget', the torso stands under it
        /// on the floor, turning to follow where the head looks. 'ground' gives the floor height (null = world y 0).
        /// Give it the owner's hands with <see cref="SetHands"/> and a size with <see cref="SetBody"/>.
        /// </summary>
        public static CharacterModel CreateStanding(Transform parent, int index, Transform headTarget, Transform ground)
        {
            var model = Make(parent, BodyMode.Standing, index);
            model.headTarget = headTarget;
            model.ground = ground;
            model.Pose();
            return model;
        }

        /// <summary>A rider sitting on whatever 'parent' is (hips at the parent's origin), for the god-mode drones.</summary>
        public static CharacterModel CreateSeated(Transform parent, int index)
        {
            var model = Make(parent, BodyMode.Seated, index);
            model.fixedHeadLocal = new Vector3(0f, CharacterBuilder.TorsoLength + NeckDrop, 0f);
            model.Pose();
            return model;
        }

        private static CharacterModel Make(Transform parent, BodyMode mode, int index)
        {
            var root = new GameObject("Character");
            root.transform.SetParent(parent, false);
            var model = root.AddComponent<CharacterModel>();
            model.mode = mode;
            model.head = MakePart("Head", root.transform, out model.headFilter);
            model.body = MakePart("Body", root.transform, out model.bodyFilter);
            model.neckLower = MakePiece("Neck Lower", root.transform, CharacterBuilder.Neck());
            model.neckUpper = MakePiece("Neck Upper", root.transform, CharacterBuilder.Neck());

            if (mode == BodyMode.Standing)
            {
                model.arms = new ArmParts[2];
                model.legs = new LegParts[2];
                for (int i = 0; i < 2; i++)
                {
                    var arm = new ArmParts();
                    arm.Upper = MakePart("Upper Arm", root.transform, out arm.UpperFilter);
                    arm.Lower = MakePart("Forearm", root.transform, out arm.LowerFilter);
                    model.arms[i] = arm;
                    var leg = new LegParts();
                    leg.Thigh = MakePart("Thigh", root.transform, out leg.ThighFilter);
                    leg.Shin = MakePart("Shin", root.transform, out leg.ShinFilter);
                    leg.Shoe = MakePart("Shoe", root.transform, out leg.ShoeFilter);
                    model.legs[i] = leg;
                }
            }
            model.Apply(index);
            return model;
        }

        /// <summary>Standing avatars only: the tracked hands the arms reach for. Without them the arms hang.</summary>
        public void SetHands(Transform left, Transform right)
        {
            leftHand = left;
            rightHand = right;
        }

        /// <summary>
        /// How tall (1 = normal) and how heavy (1 = normal) this person looks (standing avatars and riders; seated ones ignore it). Height scales
        /// every length; weight scales the girth of the torso, limbs and neck.
        /// </summary>
        public void SetBody(float height, float weight)
        {
            heightScale = Mathf.Clamp(height, 0.4f, 2f);
            girth = Mathf.Clamp(weight, 0.4f, 2f);
            if (head) head.localScale = Vector3.one * (Mathf.Lerp(1f, heightScale, 0.6f) * Mathf.Pow(girth, 0.25f));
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
            bodyFilter.sharedMesh = CharacterBuilder.Body(index, mode);

            if (mode != BodyMode.Standing) return;
            for (int i = 0; i < 2; i++)
            {
                Mesh[] arm = CharacterBuilder.Arm(index, i == 0 ? -1 : 1);
                arms[i].UpperFilter.sharedMesh = arm[0];
                arms[i].LowerFilter.sharedMesh = arm[1];
                Mesh[] leg = CharacterBuilder.Leg(index);
                legs[i].ThighFilter.sharedMesh = leg[0];
                legs[i].ShinFilter.sharedMesh = leg[1];
                legs[i].ShoeFilter.sharedMesh = leg[2];
            }
        }

        // ------------------------------------------------------------------ posing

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

            // A rider on a scooter: the chosen height lifts or lowers the head above the deck, so a tall person really
            // is taller. This only changes how the rider LOOKS (the player's own view comes from their headset).
            if (mode == BodyMode.Riding && !Mathf.Approximately(heightScale, 1f))
            {
                Vector3 p = transform.InverseTransformPoint(head.position);
                p = FeetOffset + (p - FeetOffset) * heightScale;
                head.position = transform.TransformPoint(p);
            }

            switch (mode)
            {
                case BodyMode.Standing: PoseStanding(Mathf.Min(Time.deltaTime, 0.1f)); break;
                case BodyMode.Seated: PoseSeated(); break;
                default: PoseRiding(); break;
            }
        }

        // The body is one piece stretched from the deck up to just under the head. The neck follows the head's
        // tilt (about 60% of it) so the collar stays under the head when the player looks down or leans.
        private void PoseRiding()
        {
            Vector3 neckDown = Vector3.Slerp(transform.up, head.up, 0.6f).normalized;
            Vector3 neck = transform.InverseTransformPoint(head.position - neckDown * NeckDrop);
            Vector3 span = neck - FeetOffset;
            // Before the first head update arrives the head sits at the root; keep a sane shape.
            if (span.y < 0.4f) span = new Vector3(0f, CharacterBuilder.BodyHeight, 0f);

            body.localPosition = FeetOffset;
            body.localRotation = Quaternion.FromToRotation(Vector3.up, span);
            body.localScale = new Vector3(girth, span.magnitude / CharacterBuilder.BodyHeight, girth);

            PoseNeck(body.TransformPoint(0f, CharacterBuilder.BodyHeight - 0.02f, 0f), body.up);
        }

        private void PoseSeated()
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            PoseNeck(body.TransformPoint(0f, CharacterBuilder.TorsoLength - 0.02f, 0f), body.up);
        }

        // Standing: fixed-size body, adjustable legs. See the class comment.
        private void PoseStanding(float dt)
        {
            float h = heightScale;
            Vector3 headPos = head.position;
            float floor = ground ? ground.position.y : 0f;

            // Turn (smoothly) to where the head faces.
            Vector3 flat = head.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.04f && dt > 0f)
            {
                float target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                bodyYaw = Mathf.LerpAngle(bodyYaw, target, 1f - Mathf.Exp(-6f * dt));
            }
            Quaternion yaw = Quaternion.Euler(0f, bodyYaw, 0f);

            // The feet's spot on the floor. It follows the head, but lags a little when the head moves quickly, which
            // is what makes the torso lean when you lunge or walk and gives the legs something to step with.
            Vector3 headFloor = new Vector3(headPos.x, floor, headPos.z);
            if (!hasAnchor || (anchor - headFloor).sqrMagnitude > 9f)
            {
                anchor = lastAnchor = headFloor;
                anchorVelocity = Vector3.zero;
                hasAnchor = true;
            }
            Vector3 toHead = headFloor - anchor;
            float distance = toHead.magnitude;
            if (distance > 1e-4f && dt > 0f)
                anchor += toHead / distance * Mathf.Max(distance - MaxLean * h, Mathf.Min(distance, FeetDrift * dt));
            if (dt > 0f)
            {
                anchorVelocity = Vector3.Lerp(anchorVelocity, (anchor - lastAnchor) / dt, 1f - Mathf.Exp(-10f * dt));
                lastAnchor = anchor;
            }

            // Torso: its top (the base of the neck) reaches the head; it tilts toward the head when the head is ahead of the feet.
            float headScale = Mathf.Lerp(1f, h, 0.6f) * Mathf.Pow(girth, 0.25f);
            Vector3 neckBase = headPos - Vector3.Slerp(Vector3.up, head.up, 0.5f).normalized * (NeckDrop * headScale);
            float torsoLength = CharacterBuilder.TorsoLength * h;
            float legReach = (CharacterBuilder.ThighLength + CharacterBuilder.ShinLength) * h;
            float ankle = CharacterBuilder.AnkleHeight * h;

            Vector3 lean = new Vector3(neckBase.x - anchor.x, 0f, neckBase.z - anchor.z);
            float leanDistance = lean.magnitude;
            float tilt = Mathf.Min(55f * Mathf.Deg2Rad, Mathf.Atan2(leanDistance, Mathf.Max(0.3f, torsoLength)));
            Vector3 leanDirection = leanDistance > 1e-4f ? lean / leanDistance : yaw * Vector3.forward;
            Vector3 up = (Vector3.up * Mathf.Cos(tilt) + leanDirection * Mathf.Sin(tilt)).normalized;

            Vector3 hip = neckBase - up * torsoLength;
            // Legs can stretch a little further than their length and bend as far as a deep crouch.
            hip.y = Mathf.Clamp(hip.y, floor + ankle + 0.18f * h, floor + ankle + legReach * 1.02f);

            Quaternion torsoRotation = Quaternion.FromToRotation(Vector3.up, up) * yaw;
            Vector3 torsoScale = new Vector3(girth, h, girth);
            body.rotation = torsoRotation;
            body.localScale = torsoScale;
            body.position = hip - torsoRotation * Vector3.Scale(new Vector3(0f, CharacterBuilder.HipHeight, 0f), torsoScale);

            head.localScale = Vector3.one * headScale;
            PoseNeck(body.TransformPoint(0f, CharacterBuilder.BodyHeight - 0.02f, 0f), body.up);
            PoseLegs(hip, floor, yaw, dt);
            PoseArms(yaw);
        }

        private void PoseLegs(Vector3 hip, float floor, Quaternion yaw, float dt)
        {
            float h = heightScale;
            float speed = new Vector2(anchorVelocity.x, anchorVelocity.z).magnitude;
            walkBlend = Mathf.MoveTowards(walkBlend, speed > 0.12f ? 1f : 0f, dt * 5f);
            if (dt > 0f) walkPhase += speed * dt * StepsPerMetre;
            Vector3 moveDirection = speed > 0.05f ? new Vector3(anchorVelocity.x, 0f, anchorVelocity.z).normalized : yaw * Vector3.forward;
            float amplitude = Mathf.Min(0.3f * h, speed * 0.22f) * walkBlend;

            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                float phase = walkPhase + (side > 0 ? Mathf.PI : 0f);
                Vector3 step = moveDirection * (Mathf.Sin(phase) * amplitude);
                float lift = Mathf.Max(0f, Mathf.Cos(phase)) * 0.1f * h * walkBlend;

                Vector3 ankleTarget = anchor + yaw * new Vector3(side * 0.1f * girth, 0f, 0f) + step;
                ankleTarget.y = floor + CharacterBuilder.AnkleHeight * h + lift;

                Vector3 hipJoint = hip + yaw * new Vector3(side * 0.085f * girth, -0.02f * h, 0f);
                Vector3 pole = yaw * new Vector3(side * 0.15f, 0f, 1f);   // knees bend forward
                SolveTwoBone(hipJoint, ankleTarget, pole, CharacterBuilder.ThighLength * h, CharacterBuilder.ShinLength * h, out Vector3 knee);

                LegParts leg = legs[i];
                Place(leg.Thigh, hipJoint, knee, CharacterBuilder.ThighLength, girth);
                Place(leg.Shin, knee, ankleTarget, CharacterBuilder.ShinLength, girth);
                leg.Shoe.SetPositionAndRotation(ankleTarget, yaw);
                leg.Shoe.localScale = new Vector3(girth, h, h);
            }
        }

        private void PoseArms(Quaternion yaw)
        {
            float h = heightScale;
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                Vector3 shoulder = body.TransformPoint(side * CharacterBuilder.ShoulderSpread, CharacterBuilder.ShoulderHeight, 0f);
                Transform handTarget = side < 0 ? leftHand : rightHand;
                // No tracked hand (previews): let the arm hang with the hand a little out from the hip.
                Vector3 hand = handTarget ? handTarget.position : shoulder + yaw * new Vector3(side * 0.07f, -0.55f * h, 0.04f);

                Vector3 pole = yaw * new Vector3(side * 0.5f, -1f, -0.3f);   // elbows down, out and back
                SolveTwoBone(shoulder, hand, pole, CharacterBuilder.UpperArmLength * h, CharacterBuilder.LowerArmLength * h, out Vector3 elbow);

                Vector3 outward = yaw * Vector3.right;   // keeps the flowers on the outside of the sleeve
                ArmParts arm = arms[i];
                Place(arm.Upper, shoulder, elbow, CharacterBuilder.UpperArmLength, girth, outward);
                Place(arm.Lower, elbow, hand, CharacterBuilder.LowerArmLength, girth, outward);
            }
        }

        // Two short pieces joined along a curve: it leaves the collar along the body's up and arrives at the head along
        // the head's up, so tilting the head bends the neck.
        private void PoseNeck(Vector3 from, Vector3 fromUp)
        {
            float scale = head.localScale.x;
            Vector3 to = head.position - head.up * (0.1f * scale);
            float reach = Mathf.Max(0.04f, (to - from).magnitude * 0.4f);
            Vector3 c1 = from + fromUp.normalized * reach;
            Vector3 c2 = to - head.up * reach;
            Vector3 middle = (from + 3f * c1 + 3f * c2 + to) * 0.125f;
            Place(neckLower, from, middle, CharacterBuilder.NeckLength, girth);
            Place(neckUpper, middle, to, CharacterBuilder.NeckLength, girth);
        }

        // ------------------------------------------------------------------ helpers

        // Puts a piece that runs from (0,0,0) to (0, baseLength, 0) between two world points. 'thickness' scales its width.
        // 'sideReference' fixes which way the piece's local X points (so flowers and badges face the right way).
        private void Place(Transform piece, Vector3 a, Vector3 b, float baseLength, float thickness, Vector3? sideReference = null)
        {
            Vector3 d = b - a;
            float length = d.magnitude;
            if (length < 1e-4f) { piece.localScale = Vector3.zero; return; }
            Vector3 along = d / length;

            Quaternion rotation;
            if (sideReference.HasValue)
            {
                Vector3 x = sideReference.Value - along * Vector3.Dot(sideReference.Value, along);
                rotation = x.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(Vector3.Cross(x.normalized, along), along)
                                                  : Quaternion.FromToRotation(Vector3.up, along);
            }
            else rotation = Quaternion.FromToRotation(Vector3.up, along);

            piece.SetPositionAndRotation(a, rotation);
            float parentScale = Mathf.Max(1e-4f, transform.lossyScale.y);
            piece.localScale = new Vector3(thickness, length / (baseLength * parentScale), thickness);
        }

        // Finds the middle joint of a two-piece limb. When the target is out of reach the limb simply straightens
        // (the pieces are stretched to still meet it), so hands and feet always arrive where the owner's are.
        private static void SolveTwoBone(Vector3 root, Vector3 target, Vector3 poleDirection, float l1, float l2, out Vector3 middle)
        {
            Vector3 d = target - root;
            float distance = d.magnitude;
            if (distance < 1e-4f) { middle = root + Vector3.down * l1; return; }
            Vector3 direction = d / distance;
            float reach = l1 + l2;
            if (distance >= reach * 0.999f)
            {
                middle = root + direction * (distance * l1 / reach);
                return;
            }
            float along = (l1 * l1 - l2 * l2 + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - along * along));
            Vector3 pole = poleDirection - direction * Vector3.Dot(poleDirection, direction);
            pole = pole.sqrMagnitude > 1e-6f ? pole.normalized : Vector3.up;
            middle = root + direction * along + pole * height;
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

        private static Transform MakePiece(string name, Transform parent, Mesh mesh)
        {
            Transform t = MakePart(name, parent, out MeshFilter filter);
            filter.sharedMesh = mesh;
            return t;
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
