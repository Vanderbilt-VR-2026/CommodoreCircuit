using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>How the body mesh is posed.</summary>
    public enum BodyMode
    {
        /// <summary>Feet one in front of the other and arms out to the handlebar (racing, previews). Legs and arms are part of the mesh.</summary>
        Riding,
        /// <summary>Torso only. Neck, arms and legs are separate moving pieces (see CharacterModel), used by lobby avatars.</summary>
        Standing,
        /// <summary>Sitting, legs dangling and hands on the knees, with the hips at the origin (god-mode drone riders).</summary>
        Seated,
    }

    /// <summary>
    /// Builds the goofy low-poly riders at runtime: one bald, big-googly-eyed head shared by everyone,
    /// plus a campus-life outfit and accessory per character. Meshes are cached and shared.
    ///
    /// Head: origin at the middle of the head, +Z is the face.
    /// Body: origin at the feet, rising along +Y for <see cref="BodyHeight"/> metres, collar on top.
    /// </summary>
    internal static class CharacterBuilder
    {
        public const float BodyHeight = 1.25f;

        // Proportions of the pieces that move on their own (standing avatars). All in metres at normal size.
        public const float HipHeight = BodyHeight * 0.42f;        // where the hips are on the body mesh
        public const float TorsoLength = BodyHeight - HipHeight;   // hips to the top of the collar
        public const float ShoulderHeight = BodyHeight - 0.11f;    // shoulder joint, on the body mesh
        public const float ShoulderSpread = 0.2f;
        public const float NeckLength = 0.2f;
        public const float UpperArmLength = 0.30f, LowerArmLength = 0.28f;
        public const float ThighLength = 0.32f, ShinLength = 0.32f;
        public const float AnkleHeight = 0.06f;

        private static readonly Color Skin = new Color(0.84f, 0.66f, 0.47f);
        private static readonly Color SkinDark = new Color(0.72f, 0.54f, 0.37f);
        private static readonly Color White = new Color(0.97f, 0.97f, 0.97f);
        private static readonly Color Black = new Color(0.04f, 0.04f, 0.05f);
        private static readonly Color Gold = new Color(0.85f, 0.68f, 0.25f);

        private static readonly Mesh[] heads = new Mesh[CharacterSelection.Count];
        private static readonly Mesh[] bodies = new Mesh[CharacterSelection.Count * 3];
        private static readonly Mesh[] neckMeshes = new Mesh[1];
        private static readonly Mesh[][] armMeshes = new Mesh[CharacterSelection.Count * 2][];   // [outfit * 2 + side][upper, lower]
        private static readonly Mesh[][] legMeshes = new Mesh[CharacterSelection.Count][];       // [outfit][thigh, shin, shoe]
        private static Mesh stage;
        private static Mesh gem, droneBody, droneRotor, droneGlow;

        public static Mesh Head(int index)
        {
            index = CharacterSelection.Wrap(index);
            if (!heads[index]) heads[index] = BuildHead(index);
            return heads[index];
        }

        /// <summary>The body for a pose (see <see cref="BodyMode"/>).</summary>
        public static Mesh Body(int index, BodyMode mode = BodyMode.Riding)
        {
            index = CharacterSelection.Wrap(index);
            int slot = index * 3 + (int)mode;
            if (!bodies[slot])
            {
                LowPolyMesh m = mode == BodyMode.Seated ? BuildSeated(index) : BuildBody(index, mode == BodyMode.Riding, mode == BodyMode.Riding);
                bodies[slot] = m.ToMesh("Character Body " + index + " " + mode);
            }
            return bodies[slot];
        }

        // ------------------------------------------------------------------ moving pieces

        /// <summary>A neck piece: a short rounded tube from (0,0,0) up to (0, NeckLength, 0). Bent by joining two of them.</summary>
        public static Mesh Neck()
        {
            if (neckMeshes[0]) return neckMeshes[0];
            var m = new LowPolyMesh();
            m.Limb(Vector3.zero, new Vector3(0f, NeckLength, 0f), 0.066f, 0.064f, 8, SkinDark);
            m.Sphere(LowPolyMesh.M(new Vector3(0f, NeckLength, 0f), Vector3.one * 0.067f), SkinDark, 0f, 0);
            return neckMeshes[0] = m.ToMesh("Character Neck");
        }

        /// <summary>
        /// One arm as two pieces, each running from (0,0,0) up to (0, length, 0): [0] shoulder to elbow, [1] elbow to hand.
        /// 'side' is -1 for the left arm and +1 for the right; it only decides which way flowers face.
        /// </summary>
        public static Mesh[] Arm(int index, int side)
        {
            index = CharacterSelection.Wrap(index);
            int slot = index * 2 + (side < 0 ? 0 : 1);
            if (armMeshes[slot] != null) return armMeshes[slot];

            Palette(index, out Color top, out Color topTrim, out _, out _, out _);
            bool shortSleeves = index == 4 || index == 6;
            Color forearm = shortSleeves ? Skin : top;

            var upper = new LowPolyMesh();
            upper.Limb(Vector3.zero, new Vector3(0f, UpperArmLength, 0f), 0.06f, 0.054f, 6, top);
            upper.Sphere(LowPolyMesh.M(Vector3.zero, Vector3.one * 0.062f), top, 0f, 0);
            upper.Sphere(LowPolyMesh.M(new Vector3(0f, UpperArmLength, 0f), Vector3.one * 0.056f), shortSleeves ? Skin : top, 0f, 0);
            if (index == 4)
                Hibiscus(upper, new Vector3(side * 0.055f, UpperArmLength * 0.3f, 0f), new Vector3(side, 0f, 0f), 0.022f, topTrim, 90 + side);
            if (index == 5)   // gold bars round the sleeve
                for (int i = 0; i < 3; i++)
                {
                    float y = UpperArmLength * (0.35f + i * 0.2f);
                    upper.Limb(new Vector3(0f, y - 0.02f, 0f), new Vector3(0f, y + 0.02f, 0f), 0.062f, 0.062f, 6, Gold);
                }

            var lower = new LowPolyMesh();
            lower.Limb(Vector3.zero, new Vector3(0f, LowerArmLength, 0f), 0.05f, 0.042f, 6, forearm);
            lower.Sphere(LowPolyMesh.M(new Vector3(0f, LowerArmLength, 0f), Vector3.one * 0.048f), Skin, 0.05f, 22 + side);

            return armMeshes[slot] = new[] { upper.ToMesh("Character Upper Arm"), lower.ToMesh("Character Forearm") };
        }

        /// <summary>One leg as pieces: [0] hip to knee, [1] knee to ankle, [2] a shoe hanging below the ankle (origin at the ankle).</summary>
        public static Mesh[] Leg(int index)
        {
            index = CharacterSelection.Wrap(index);
            if (legMeshes[index] != null) return legMeshes[index];

            Palette(index, out _, out _, out Color pants, out Color shoes, out _);
            var thigh = new LowPolyMesh();
            thigh.Limb(Vector3.zero, new Vector3(0f, ThighLength, 0f), 0.075f, 0.063f, 6, pants);
            thigh.Sphere(LowPolyMesh.M(new Vector3(0f, ThighLength, 0f), Vector3.one * 0.064f), pants, 0f, 0);
            var shin = new LowPolyMesh();
            shin.Limb(Vector3.zero, new Vector3(0f, ShinLength, 0f), 0.063f, 0.05f, 6, pants);
            var shoe = new LowPolyMesh();
            shoe.Box(LowPolyMesh.M(new Vector3(0f, -AnkleHeight * 0.5f, 0.05f), Vector3.one), new Vector3(0.09f, AnkleHeight, 0.2f), shoes);

            return legMeshes[index] = new[] { thigh.ToMesh("Character Thigh"), shin.ToMesh("Character Shin"), shoe.ToMesh("Character Shoe") };
        }

        // A round pedestal for the lobby preview.
        public static Mesh Stage()
        {
            if (stage) return stage;
            var mesh = new LowPolyMesh();
            mesh.Cylinder(Matrix4x4.TRS(new Vector3(0f, -0.06f, 0f), Quaternion.identity, Vector3.one), 0.5f, 0.46f, 0.06f, 14, Gold);
            mesh.Cylinder(Matrix4x4.TRS(new Vector3(0f, -0.1f, 0f), Quaternion.identity, Vector3.one), 0.52f, 0.52f, 0.04f, 14, new Color(0.12f, 0.12f, 0.14f));
            return stage = mesh.ToMesh("Character Stage");
        }

        // The little marker above a remote racer's head; tinted with the player's colour by the material.
        public static Mesh Gem()
        {
            if (gem) return gem;
            var mesh = new LowPolyMesh();
            mesh.Sphere(LowPolyMesh.M(Vector3.zero, new Vector3(0.05f, 0.075f, 0.05f)), White, 0.05f, 9);
            return gem = mesh.ToMesh("Racer Marker");
        }

        // ------------------------------------------------------------------ drone (victory overlook)

        /// <summary>Half the drone's width between motors, and how high its top is above its centre. Riders sit on the top.</summary>
        public const float DroneArm = 0.8f;
        public const float DroneTop = 0.15f;

        private static readonly Color DroneDark = new Color(0.22f, 0.22f, 0.25f);

        public static Vector3[] DroneMotors() => new[]
        {
            new Vector3(-DroneArm, 0.1f, -DroneArm), new Vector3(DroneArm, 0.1f, -DroneArm),
            new Vector3(-DroneArm, 0.1f, DroneArm), new Vector3(DroneArm, 0.1f, DroneArm),
        };

        /// <summary>A quadcopter body: a wide tinted deck for the rider to sit on, dark arms and motors, skids. Centre is the middle of the deck.</summary>
        public static Mesh DroneBody()
        {
            if (droneBody) return droneBody;
            var m = new LowPolyMesh();
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.07f, -0.05f), Vector3.one), new Vector3(0.7f, 0.16f, 0.7f), White);          // deck
            m.Box(LowPolyMesh.M(new Vector3(0f, -0.04f, -0.05f), Vector3.one), new Vector3(0.5f, 0.1f, 0.5f), DroneDark);        // battery
            m.Sphere(LowPolyMesh.M(new Vector3(0f, 0.02f, 0.42f), new Vector3(0.18f, 0.12f, 0.14f)), DroneDark, 0.05f, 2);       // camera nose
            foreach (Vector3 motor in DroneMotors())
            {
                // Arm from the deck corner out to the motor, then the motor itself.
                m.Limb(new Vector3(Mathf.Sign(motor.x) * 0.3f, 0.06f, Mathf.Sign(motor.z) * 0.3f - 0.05f), new Vector3(motor.x, 0.07f, motor.z), 0.05f, 0.04f, 5, DroneDark);
                m.Cylinder(LowPolyMesh.M(new Vector3(motor.x, 0.03f, motor.z), Vector3.one), 0.1f, 0.08f, 0.12f, 8, DroneDark);
            }
            // Skids underneath.
            m.Limb(new Vector3(-0.38f, -0.3f, -0.5f), new Vector3(-0.38f, -0.3f, 0.5f), 0.025f, 0.025f, 4, DroneDark);
            m.Limb(new Vector3(0.38f, -0.3f, -0.5f), new Vector3(0.38f, -0.3f, 0.5f), 0.025f, 0.025f, 4, DroneDark);
            foreach (float x in new[] { -0.38f, 0.38f })
                foreach (float z in new[] { -0.32f, 0.32f })
                    m.Limb(new Vector3(x, -0.3f, z), new Vector3(x * 0.7f, -0.02f, z * 0.7f), 0.02f, 0.02f, 4, DroneDark);
            return droneBody = m.ToMesh("Drone Body");
        }

        /// <summary>One propeller (two blades) centred on the origin, lying flat. Spin it around Y.</summary>
        public static Mesh DroneRotor()
        {
            if (droneRotor) return droneRotor;
            var m = new LowPolyMesh();
            m.Box(LowPolyMesh.M(Vector3.zero, Vector3.one), new Vector3(0.8f, 0.015f, 0.1f), White);
            m.Box(LowPolyMesh.M(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), Vector3.one), new Vector3(0.8f, 0.015f, 0.1f), White);
            return droneRotor = m.ToMesh("Drone Rotor");
        }

        /// <summary>Tiny glowing lights (tinted with the player's colour): one under each motor and one on the nose.</summary>
        public static Mesh DroneGlow()
        {
            if (droneGlow) return droneGlow;
            var m = new LowPolyMesh();
            foreach (Vector3 motor in DroneMotors())
                m.Sphere(LowPolyMesh.M(new Vector3(motor.x, -0.04f, motor.z), Vector3.one * 0.07f), White, 0.05f, 3);
            m.Sphere(LowPolyMesh.M(new Vector3(0f, 0.1f, 0.52f), Vector3.one * 0.05f), White, 0.05f, 7);
            return droneGlow = m.ToMesh("Drone Glow");
        }

        // ------------------------------------------------------------------ head

        private static Mesh BuildHead(int index)
        {
            var m = new LowPolyMesh();

            // Bald, slightly lumpy dome.
            m.Sphere(LowPolyMesh.M(Vector3.zero, new Vector3(0.135f, 0.15f, 0.14f)), Skin, 0.07f, 1);
            // Ears. (The neck is its own bendable piece, see Neck().)
            m.Sphere(LowPolyMesh.M(new Vector3(-0.135f, -0.005f, -0.005f), new Vector3(0.022f, 0.04f, 0.03f)), SkinDark, 0.05f, 2);
            m.Sphere(LowPolyMesh.M(new Vector3(0.135f, -0.005f, -0.005f), new Vector3(0.022f, 0.04f, 0.03f)), SkinDark, 0.05f, 3);

            // The goofy part: huge white eyes, tiny pupils pointing slightly different ways.
            m.Sphere(LowPolyMesh.M(new Vector3(-0.062f, 0.025f, 0.1f), Vector3.one * 0.062f), White, 0.04f, 4);
            m.Sphere(LowPolyMesh.M(new Vector3(0.062f, 0.025f, 0.1f), Vector3.one * 0.062f), White, 0.04f, 5);
            m.Sphere(LowPolyMesh.M(new Vector3(-0.048f, 0.014f, 0.157f), Vector3.one * 0.016f), Black, 0f, 6);
            m.Sphere(LowPolyMesh.M(new Vector3(0.074f, 0.036f, 0.157f), Vector3.one * 0.016f), Black, 0f, 7);

            // Small nose, small mouth with a bit of teeth.
            m.Sphere(LowPolyMesh.M(new Vector3(0f, -0.035f, 0.125f), new Vector3(0.026f, 0.03f, 0.03f)), SkinDark, 0.06f, 8);
            m.Box(LowPolyMesh.M(new Vector3(0f, -0.085f, 0.112f), Vector3.one), new Vector3(0.06f, 0.012f, 0.012f), new Color(0.25f, 0.1f, 0.1f));
            m.Box(LowPolyMesh.M(new Vector3(-0.008f, -0.094f, 0.113f), Vector3.one), new Vector3(0.016f, 0.012f, 0.01f), White);
            m.Box(LowPolyMesh.M(new Vector3(0.012f, -0.094f, 0.113f), Vector3.one), new Vector3(0.012f, 0.011f, 0.01f), White);

            switch (index)
            {
                case 0: Sunglasses(m); break;
                case 1: AirPods(m); break;
                case 2: VrHeadset(m); break;
                case 3: Goggles(m); break;
                case 4: Professor(m); break;
                case 5: Chancellor(m); break;
                default: SecurityCap(m); break;
            }
            return m.ToMesh("Character Head " + index);
        }

        private static readonly Color Grey = new Color(0.72f, 0.72f, 0.75f);

        // Grey hair round the sides and back, and round tortoiseshell glasses.
        private static void Professor(LowPolyMesh m)
        {
            Hair(m, true);
            Color frame = new Color(0.32f, 0.2f, 0.12f);
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 36f * Mathf.Deg2Rad;
                    Vector3 p = new Vector3(side * 0.062f + Mathf.Cos(a) * 0.05f, 0.025f + Mathf.Sin(a) * 0.05f, 0.168f);
                    m.Box(LowPolyMesh.M(p, Quaternion.Euler(0f, 0f, i * 36f + 90f), Vector3.one), new Vector3(0.034f, 0.008f, 0.008f), frame);
                }
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.038f, 0.168f), Vector3.one), new Vector3(0.03f, 0.008f, 0.008f), frame);
            m.Box(LowPolyMesh.M(new Vector3(-0.128f, 0.035f, 0.09f), Vector3.one), new Vector3(0.008f, 0.008f, 0.16f), frame);
            m.Box(LowPolyMesh.M(new Vector3(0.128f, 0.035f, 0.09f), Vector3.one), new Vector3(0.008f, 0.008f, 0.16f), frame);
        }

        // A navy peaked cap with a gold badge.
        private static void SecurityCap(LowPolyMesh m)
        {
            Color navy = new Color(0.07f, 0.09f, 0.2f);
            m.Cylinder(LowPolyMesh.M(new Vector3(0f, 0.09f, 0f), Vector3.one), 0.146f, 0.142f, 0.065f, 12, navy);
            m.Cylinder(LowPolyMesh.M(new Vector3(0f, 0.15f, 0f), Vector3.one), 0.156f, 0.15f, 0.025f, 12, new Color(0.1f, 0.12f, 0.26f));
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.097f, 0.17f), Quaternion.Euler(-8f, 0f, 0f), Vector3.one), new Vector3(0.2f, 0.012f, 0.09f), Black);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.125f, 0.149f), Vector3.one), new Vector3(0.032f, 0.036f, 0.006f), Gold);
        }

        // A black velvet tam with a gold tassel, over grey hair.
        private static void Chancellor(LowPolyMesh m)
        {
            Hair(m, false);
            Color velvet = new Color(0.04f, 0.04f, 0.05f);
            m.Sphere(LowPolyMesh.M(new Vector3(0.005f, 0.155f, -0.005f), Quaternion.Euler(0f, 0f, -8f), new Vector3(0.2f, 0.05f, 0.2f)), velvet, 0.04f, 40);
            m.Cylinder(LowPolyMesh.M(new Vector3(0f, 0.085f, 0f), Vector3.one), 0.142f, 0.142f, 0.05f, 12, velvet);
            m.Limb(new Vector3(0.14f, 0.175f, 0.02f), new Vector3(0.2f, 0.09f, 0.03f), 0.007f, 0.007f, 5, Gold);
            m.Sphere(LowPolyMesh.M(new Vector3(0.2f, 0.075f, 0.03f), new Vector3(0.016f, 0.03f, 0.016f)), Gold, 0.05f, 41);
        }

        // Grey hair on the sides and back. 'topToo' adds a thin layer over the crown (no tam to cover it).
        private static void Hair(LowPolyMesh m, bool topToo)
        {
            m.Sphere(LowPolyMesh.M(new Vector3(-0.122f, 0.045f, -0.025f), new Vector3(0.05f, 0.07f, 0.08f)), Grey, 0.06f, 50);
            m.Sphere(LowPolyMesh.M(new Vector3(0.122f, 0.045f, -0.025f), new Vector3(0.05f, 0.07f, 0.08f)), Grey, 0.06f, 51);
            m.Sphere(LowPolyMesh.M(new Vector3(0f, 0.025f, -0.105f), new Vector3(0.125f, 0.1f, 0.06f)), Grey, 0.06f, 52);
            if (topToo)
                m.Sphere(LowPolyMesh.M(new Vector3(0f, 0.08f, -0.05f), new Vector3(0.14f, 0.095f, 0.135f)), Grey, 0.07f, 53);
        }

        private static void Sunglasses(LowPolyMesh m)
        {
            Color lens = new Color(0.05f, 0.05f, 0.08f);
            m.Sphere(LowPolyMesh.M(new Vector3(-0.062f, 0.025f, 0.158f), new Vector3(0.062f, 0.045f, 0.025f)), lens, 0f, 0);
            m.Sphere(LowPolyMesh.M(new Vector3(0.062f, 0.025f, 0.158f), new Vector3(0.062f, 0.045f, 0.025f)), lens, 0f, 0);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.038f, 0.17f), Vector3.one), new Vector3(0.04f, 0.012f, 0.012f), Gold);
            m.Box(LowPolyMesh.M(new Vector3(-0.128f, 0.035f, 0.09f), Vector3.one), new Vector3(0.01f, 0.01f, 0.16f), Gold);
            m.Box(LowPolyMesh.M(new Vector3(0.128f, 0.035f, 0.09f), Vector3.one), new Vector3(0.01f, 0.01f, 0.16f), Gold);
        }

        private static void AirPods(LowPolyMesh m)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 0.158f;
                m.Sphere(LowPolyMesh.M(new Vector3(x, -0.005f, 0.005f), Vector3.one * 0.024f), White, 0.03f, 10 + side);
                m.Box(LowPolyMesh.M(new Vector3(x, -0.05f, 0.012f), Vector3.one), new Vector3(0.013f, 0.07f, 0.013f), White);
            }
        }

        private static void VrHeadset(LowPolyMesh m)
        {
            Color shell = new Color(0.82f, 0.83f, 0.88f);
            Color dark = new Color(0.1f, 0.1f, 0.12f);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.025f, 0.19f), Vector3.one), new Vector3(0.23f, 0.11f, 0.1f), shell);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.025f, 0.2425f), Vector3.one), new Vector3(0.2f, 0.085f, 0.006f), dark);
            // Tracking cameras.
            m.Box(LowPolyMesh.M(new Vector3(-0.085f, 0.04f, 0.249f), Vector3.one), new Vector3(0.02f, 0.02f, 0.006f), Black);
            m.Box(LowPolyMesh.M(new Vector3(0.085f, 0.04f, 0.249f), Vector3.one), new Vector3(0.02f, 0.02f, 0.006f), Black);
            // Straps around and over the head.
            m.Box(LowPolyMesh.M(new Vector3(-0.14f, 0.03f, 0.06f), Vector3.one), new Vector3(0.022f, 0.05f, 0.2f), dark);
            m.Box(LowPolyMesh.M(new Vector3(0.14f, 0.03f, 0.06f), Vector3.one), new Vector3(0.022f, 0.05f, 0.2f), dark);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.03f, -0.135f), Vector3.one), new Vector3(0.28f, 0.05f, 0.022f), dark);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.15f, 0.02f), Vector3.one), new Vector3(0.03f, 0.012f, 0.24f), dark);
        }

        private static void Goggles(LowPolyMesh m)
        {
            Color strap = new Color(0.1f, 0.1f, 0.12f);
            Color frame = new Color(0.14f, 0.14f, 0.16f);
            Color lens = new Color(1f, 0.72f, 0.12f);
            Quaternion toZ = Quaternion.Euler(90f, 0f, 0f);
            // Elastic band wrapping the head.
            m.Cylinder(LowPolyMesh.M(new Vector3(0f, 0.005f, 0f), Vector3.one), 0.146f, 0.146f, 0.045f, 12, strap);
            for (int side = -1; side <= 1; side += 2)
            {
                m.Cylinder(LowPolyMesh.M(new Vector3(side * 0.062f, 0.025f, 0.14f), toZ, Vector3.one), 0.08f, 0.08f, 0.04f, 10, frame);
                m.Cylinder(LowPolyMesh.M(new Vector3(side * 0.062f, 0.025f, 0.15f), toZ, Vector3.one), 0.066f, 0.066f, 0.04f, 10, lens);
            }
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.025f, 0.165f), Vector3.one), new Vector3(0.03f, 0.03f, 0.03f), frame);
        }

        // ------------------------------------------------------------------ body

        // Torso surface in front of / behind the middle of the body at a given height and sideways offset.
        private static float TorsoSurface(float y, float x, float torsoBottom, float shoulder, float bottomRadius)
        {
            float t = Mathf.Clamp01((y - torsoBottom) / (shoulder - torsoBottom));
            float r = Mathf.Lerp(bottomRadius, 0.185f, t) * 0.93f;
            return 0.72f * Mathf.Sqrt(Mathf.Max(0f, r * r - x * x)) + 0.003f;
        }

        // The chambray Hawaiian shirt: big sage hibiscus blooms with leaves, front and back.
        private static void Flowers(LowPolyMesh m, float L, float torsoBottom, float shoulder, Color petal)
        {
            // (sideways, metres down from the neck, size)
            Vector3[] blooms =
            {
                new Vector3(-0.075f, 0.2f, 1f), new Vector3(0.085f, 0.24f, 0.85f), new Vector3(0.005f, 0.38f, 1.05f),
                new Vector3(-0.1f, 0.5f, 0.9f), new Vector3(0.09f, 0.55f, 1f), new Vector3(-0.02f, 0.68f, 1f),
                new Vector3(0.1f, 0.7f, 0.8f),
            };
            Vector3[] leaves =   // sideways, down, turn (degrees)
            {
                new Vector3(0.03f, 0.27f, 40f), new Vector3(-0.1f, 0.33f, -30f), new Vector3(0.1f, 0.4f, 20f),
                new Vector3(-0.05f, 0.45f, 70f), new Vector3(0.0f, 0.55f, -45f), new Vector3(-0.1f, 0.63f, 30f),
                new Vector3(0.06f, 0.62f, -60f), new Vector3(-0.04f, 0.76f, 15f),
            };
            Color leaf = new Color(0.56f, 0.67f, 0.6f);
            foreach (float side in new[] { 1f, -1f })                    // front, then the back
            {
                foreach (var l in leaves)
                {
                    float x = l.x * side, y = L - l.y;
                    float z = side * TorsoSurface(y, x, torsoBottom, shoulder, 0.155f);
                    m.Sphere(LowPolyMesh.M(new Vector3(x, y, z), Quaternion.Euler(0f, 0f, l.z), new Vector3(0.038f, 0.017f, 0.006f)), leaf, 0.08f, 80 + (int)l.y);
                }
                foreach (var b in blooms)
                {
                    float x = b.x * side, y = L - b.y;
                    float z = side * TorsoSurface(y, x, torsoBottom, shoulder, 0.155f);
                    Hibiscus(m, new Vector3(x, y, z), new Vector3(0f, 0f, side), 0.03f * b.z, petal, 60 + (int)(b.y * 10f));
                }
            }
        }

        // Five overlapping petals round a darker centre, lying flat against a surface that faces 'normal'.
        private static void Hibiscus(LowPolyMesh m, Vector3 centre, Vector3 normal, float size, Color petal, int seed)
        {
            Quaternion face = Quaternion.LookRotation(normal);            // local +Z points away from the shirt
            Color heart = new Color(0.3f, 0.42f, 0.6f);
            for (int i = 0; i < 5; i++)
            {
                float angle = (i * 72f + seed * 13f) * Mathf.Deg2Rad;
                Vector3 offset = face * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * size * 0.62f;
                m.Sphere(LowPolyMesh.M(centre + offset, face, new Vector3(size * 0.62f, size * 0.62f, size * 0.16f)), petal, 0.06f, seed + i);
            }
            m.Sphere(LowPolyMesh.M(centre + normal * size * 0.1f, face, new Vector3(size * 0.28f, size * 0.28f, size * 0.12f)), heart, 0f, seed);
        }

        // Campus security: short-sleeved shirt with a black tie, gold badge, shoulder boards, radio and belt.
        private static void Uniform(LowPolyMesh m, float L, float shoulder, float torsoBottom, Color tie)
        {
            Color black = new Color(0.05f, 0.05f, 0.06f);
            float tieY = L - 0.34f;
            m.Box(LowPolyMesh.M(new Vector3(0f, tieY, TorsoSurface(tieY, 0f, torsoBottom, shoulder, 0.155f) + 0.006f), Vector3.one), new Vector3(0.035f, 0.3f, 0.008f), tie);
            m.Box(LowPolyMesh.M(new Vector3(-0.075f, L - 0.3f, TorsoSurface(L - 0.3f, 0.075f, torsoBottom, shoulder, 0.155f) + 0.006f), Vector3.one), new Vector3(0.04f, 0.05f, 0.008f), Gold);
            m.Box(LowPolyMesh.M(new Vector3(0.085f, L - 0.2f, TorsoSurface(L - 0.2f, 0.085f, torsoBottom, shoulder, 0.155f) + 0.012f), Vector3.one), new Vector3(0.035f, 0.07f, 0.025f), black);
            m.Box(LowPolyMesh.M(new Vector3(0.095f, L - 0.145f, TorsoSurface(L - 0.2f, 0.085f, torsoBottom, shoulder, 0.155f) + 0.012f), Vector3.one), new Vector3(0.006f, 0.05f, 0.006f), black);
            foreach (float side in new[] { -1f, 1f })
                m.Box(LowPolyMesh.M(new Vector3(side * 0.19f, shoulder + 0.03f, 0f), Quaternion.Euler(0f, 0f, side * -12f), Vector3.one), new Vector3(0.09f, 0.012f, 0.07f), tie);
            // Belt, buckle and a ring of keys.
            m.Cylinder(Matrix4x4.TRS(new Vector3(0f, torsoBottom + 0.01f, 0f), Quaternion.identity, new Vector3(1f, 1f, 0.72f)), 0.161f, 0.161f, 0.05f, 8, black);
            m.Box(LowPolyMesh.M(new Vector3(0f, torsoBottom + 0.035f, 0.72f * 0.161f * 0.924f + 0.004f), Vector3.one), new Vector3(0.04f, 0.035f, 0.008f), Gold);
            m.Box(LowPolyMesh.M(new Vector3(0.15f, torsoBottom + 0.02f, 0.06f), Vector3.one), new Vector3(0.016f, 0.045f, 0.014f), new Color(0.7f, 0.72f, 0.76f));
        }

        // Doctoral regalia: a blue velvet hood over the shoulders, gold bars on the sleeves, gold piping
        // down the front gown and a medallion on a chain.
        private static void Regalia(LowPolyMesh m, float L, float shoulder, float torsoBottom, Color hood, Color gold, bool riding, bool limbs)
        {
            // Hood draped around the shoulders.
            m.Cylinder(Matrix4x4.TRS(new Vector3(0f, shoulder - 0.15f, 0f), Quaternion.identity, new Vector3(1f, 1f, 0.8f)), 0.215f, 0.16f, 0.15f, 8, hood);
            // Gold piping down the front, and the gown's gold hem.
            m.Box(LowPolyMesh.M(new Vector3(0f, (torsoBottom + shoulder - 0.15f) * 0.5f, TorsoSurface(0.7f, 0f, torsoBottom, shoulder, 0.225f) + 0.004f), Vector3.one),
                new Vector3(0.014f, shoulder - 0.15f - torsoBottom, 0.008f), gold);
            m.Cylinder(Matrix4x4.TRS(new Vector3(0f, torsoBottom, 0f), Quaternion.identity, new Vector3(1f, 1f, 0.72f)), 0.2275f, 0.226f, 0.025f, 8, gold);
            // Three gold bars round each sleeve.
            for (int side = -1; side <= 1 && limbs; side += 2)
            {
                Vector3 a = new Vector3(side * 0.2f, shoulder - 0.03f, 0f);
                Vector3 b = riding ? new Vector3(side * 0.2f, L - 0.58f, 0.46f) : new Vector3(side * 0.25f, L - 0.62f, 0.05f);
                for (int i = 1; i <= 3; i++)
                {
                    float t = 0.14f + i * 0.17f;
                    m.Limb(Vector3.Lerp(a, b, t - 0.022f), Vector3.Lerp(a, b, t + 0.022f), Mathf.Lerp(0.055f, 0.045f, t) + 0.007f, Mathf.Lerp(0.055f, 0.045f, t) + 0.007f, 6, gold);
                }
            }
            // Chain from both shoulders meeting at a big medallion.
            float chest = TorsoSurface(L - 0.4f, 0f, torsoBottom, shoulder, 0.225f);
            Vector3 medallion = new Vector3(0f, L - 0.42f, chest + 0.02f);
            m.Limb(new Vector3(-0.09f, L - 0.12f, 0.08f), medallion, 0.007f, 0.007f, 4, gold);
            m.Limb(new Vector3(0.09f, L - 0.12f, 0.08f), medallion, 0.007f, 0.007f, 4, gold);
            m.Cylinder(LowPolyMesh.M(medallion - new Vector3(0f, 0f, 0.008f), Quaternion.Euler(90f, 0f, 0f), Vector3.one), 0.05f, 0.05f, 0.016f, 10, gold);
            m.Cylinder(LowPolyMesh.M(medallion + new Vector3(0f, 0f, 0.006f), Quaternion.Euler(90f, 0f, 0f), Vector3.one), 0.03f, 0.03f, 0.006f, 10, new Color(0.7f, 0.55f, 0.18f));
        }

        // index: 0 Commodore, 1 Student, 2 Gamer, 3 Engineer, 4 Professor, 5 Chancellor, 6 Campus Security
        private static void Palette(int index, out Color top, out Color topTrim, out Color pants, out Color shoes, out Color collar)
        {
            switch (index)
            {
                case 0:  top = new Color(0.07f, 0.07f, 0.09f); topTrim = Gold; pants = new Color(0.15f, 0.15f, 0.18f); shoes = White; collar = Gold; break;
                case 1:  top = new Color(0.52f, 0.52f, 0.58f); topTrim = new Color(0.42f, 0.42f, 0.48f); pants = new Color(0.2f, 0.3f, 0.5f); shoes = White; collar = new Color(0.4f, 0.4f, 0.46f); break;
                case 2:  top = new Color(0.1f, 0.62f, 0.68f); topTrim = new Color(0.9f, 0.3f, 0.6f); pants = new Color(0.2f, 0.2f, 0.3f); shoes = new Color(0.95f, 0.4f, 0.2f); collar = new Color(0.07f, 0.45f, 0.5f); break;
                case 4:  top = new Color(0.32f, 0.43f, 0.62f); topTrim = new Color(0.7f, 0.78f, 0.72f); pants = new Color(0.77f, 0.69f, 0.5f); shoes = new Color(0.36f, 0.23f, 0.13f); collar = new Color(0.4f, 0.51f, 0.68f); break;
                case 6:  top = new Color(0.93f, 0.92f, 0.86f); topTrim = new Color(0.07f, 0.08f, 0.16f); pants = new Color(0.08f, 0.09f, 0.17f); shoes = new Color(0.05f, 0.05f, 0.06f); collar = new Color(0.9f, 0.89f, 0.83f); break;
                case 5:  top = new Color(0.05f, 0.05f, 0.07f); topTrim = Gold; pants = new Color(0.1f, 0.1f, 0.12f); shoes = new Color(0.08f, 0.08f, 0.09f); collar = new Color(0.1f, 0.18f, 0.62f); break;
                default: top = new Color(0.95f, 0.95f, 0.93f); topTrim = new Color(0.85f, 0.85f, 0.82f); pants = new Color(0.62f, 0.55f, 0.4f); shoes = new Color(0.2f, 0.2f, 0.22f); collar = new Color(0.82f, 0.82f, 0.8f); break;
            }
        }

        // The whole body in feet-origin coordinates. 'limbs' false leaves out the legs and arms (they are separate pieces).
        private static LowPolyMesh BuildBody(int index, bool riding, bool limbs)
        {
            float L = BodyHeight;
            float legs = L * 0.42f;
            float shoulder = L - 0.08f;

            Palette(index, out Color top, out Color topTrim, out Color pants, out Color shoes, out Color collar);

            var m = new LowPolyMesh();

            if (!limbs)
            {
                // No legs here.
            }
            else if (riding)
            {
                // One foot forward and one back, like standing on a scooter deck.
                m.Limb(new Vector3(-0.075f, legs, 0f), new Vector3(-0.02f, 0.03f, 0.13f), 0.065f, 0.05f, 6, pants);
                m.Limb(new Vector3(0.075f, legs, 0f), new Vector3(0.02f, 0.03f, -0.13f), 0.065f, 0.05f, 6, pants);
                m.Box(LowPolyMesh.M(new Vector3(-0.02f, 0.03f, 0.16f), Vector3.one), new Vector3(0.09f, 0.06f, 0.2f), shoes);
                m.Box(LowPolyMesh.M(new Vector3(0.02f, 0.03f, -0.1f), Vector3.one), new Vector3(0.09f, 0.06f, 0.2f), shoes);
            }
            else
            {
                m.Limb(new Vector3(-0.08f, legs, 0f), new Vector3(-0.085f, 0.03f, 0.02f), 0.065f, 0.05f, 6, pants);
                m.Limb(new Vector3(0.08f, legs, 0f), new Vector3(0.085f, 0.03f, 0.02f), 0.065f, 0.05f, 6, pants);
                m.Box(LowPolyMesh.M(new Vector3(-0.085f, 0.03f, 0.06f), Vector3.one), new Vector3(0.09f, 0.06f, 0.2f), shoes);
                m.Box(LowPolyMesh.M(new Vector3(0.085f, 0.03f, 0.06f), Vector3.one), new Vector3(0.09f, 0.06f, 0.2f), shoes);
            }

            // Torso, a little flattened front to back; the lab coat hangs lower.
            float torsoBottom = index == 5 ? legs - 0.25f : index == 3 ? legs - 0.2f : legs - 0.02f;
            float bottomRadius = index == 5 ? 0.225f : index == 3 ? 0.19f : 0.155f;
            m.Cylinder(Matrix4x4.TRS(new Vector3(0f, torsoBottom, 0f), Quaternion.identity, new Vector3(1f, 1f, 0.72f)),
                bottomRadius, 0.185f, shoulder - torsoBottom, 8, top);
            m.Sphere(LowPolyMesh.M(new Vector3(-0.19f, shoulder - 0.03f, 0f), Vector3.one * 0.065f), top, 0.05f, 20);
            m.Sphere(LowPolyMesh.M(new Vector3(0.19f, shoulder - 0.03f, 0f), Vector3.one * 0.065f), top, 0.05f, 21);

            // Arms: out to the handlebar when riding, hanging down otherwise, with hands.
            for (int side = -1; side <= 1 && limbs; side += 2)
            {
                Vector3 shoulderPoint = new Vector3(side * 0.2f, shoulder - 0.03f, 0f);
                Vector3 handPoint = riding ? new Vector3(side * 0.2f, L - 0.58f, 0.46f) : new Vector3(side * 0.25f, L - 0.62f, 0.05f);
                if (index == 4 || index == 6)
                {
                    // Short sleeves: shirt to just above the elbow, bare forearm below.
                    Vector3 cuff = Vector3.Lerp(shoulderPoint, handPoint, 0.3f);
                    m.Limb(shoulderPoint, cuff, 0.06f, 0.056f, 6, top);
                    m.Limb(cuff, handPoint, 0.045f, 0.04f, 6, Skin);
                    Vector3 onSleeve = Vector3.Lerp(shoulderPoint, handPoint, 0.12f) + new Vector3(side * 0.05f, 0.012f, 0f);
                    if (index == 4) Hibiscus(m, onSleeve, new Vector3(side, 0f, 0f), 0.022f, topTrim, 90 + side);
                }
                else
                    m.Limb(shoulderPoint, handPoint, 0.055f, 0.045f, 6, top);
                m.Sphere(LowPolyMesh.M(handPoint, Vector3.one * 0.048f), Skin, 0.05f, 22 + side);
            }

            // Collar around the neck.
            // The collar tapers up towards the neck's width, so there is no flat disc under the chin.
            m.Cylinder(LowPolyMesh.M(new Vector3(0f, L - 0.115f, 0f), Vector3.one), 0.14f, 0.08f, 0.105f, 8, collar);   // starts below the top of the torso, so no neck shows under it

            switch (index)
            {
                case 0:
                    // Gold chest and cuff stripes on the jersey.
                    m.Cylinder(Matrix4x4.TRS(new Vector3(0f, shoulder - 0.4f, 0f), Quaternion.identity, new Vector3(1f, 1f, 0.72f)), 0.172f, 0.175f, 0.07f, 8, topTrim);
                    break;
                case 1:
                    // Hood bunched behind the neck and a backpack with straps.
                    m.Sphere(LowPolyMesh.M(new Vector3(0f, L - 0.04f, -0.095f), new Vector3(0.11f, 0.07f, 0.065f)), topTrim, 0.06f, 30);
                    m.Box(LowPolyMesh.M(new Vector3(0f, L - 0.36f, -0.17f), Vector3.one), new Vector3(0.28f, 0.36f, 0.11f), new Color(0.88f, 0.32f, 0.26f));
                    m.Box(LowPolyMesh.M(new Vector3(0f, L - 0.48f, -0.235f), Vector3.one), new Vector3(0.2f, 0.12f, 0.03f), new Color(0.7f, 0.22f, 0.18f));
                    m.Box(LowPolyMesh.M(new Vector3(-0.1f, L - 0.3f, 0.01f), Vector3.one), new Vector3(0.03f, 0.3f, 0.15f), new Color(0.3f, 0.12f, 0.1f));
                    m.Box(LowPolyMesh.M(new Vector3(0.1f, L - 0.3f, 0.01f), Vector3.one), new Vector3(0.03f, 0.3f, 0.15f), new Color(0.3f, 0.12f, 0.1f));
                    break;
                case 2:
                    // A big pink graphic on the tee.
                    m.Box(LowPolyMesh.M(new Vector3(0f, L - 0.32f, 0.118f), Vector3.one), new Vector3(0.14f, 0.1f, 0.012f), topTrim);
                    m.Box(LowPolyMesh.M(new Vector3(0f, L - 0.32f, 0.125f), Vector3.one), new Vector3(0.05f, 0.04f, 0.01f), White);
                    break;
                case 4:
                    Flowers(m, L, torsoBottom, shoulder, topTrim);
                    break;
                case 5:
                    Regalia(m, L, shoulder, torsoBottom, collar, topTrim, riding, limbs);
                    break;
                case 6:
                    Uniform(m, L, shoulder, torsoBottom, topTrim);
                    break;
                default:
                    // Chest pocket with a pen, and a name badge.
                    m.Box(LowPolyMesh.M(new Vector3(-0.07f, L - 0.42f, 0.118f), Vector3.one), new Vector3(0.07f, 0.06f, 0.012f), topTrim);
                    m.Box(LowPolyMesh.M(new Vector3(-0.055f, L - 0.385f, 0.126f), Vector3.one), new Vector3(0.008f, 0.05f, 0.008f), new Color(0.15f, 0.3f, 0.85f));
                    m.Box(LowPolyMesh.M(new Vector3(0.07f, L - 0.33f, 0.118f), Vector3.one), new Vector3(0.05f, 0.03f, 0.01f), new Color(0.35f, 0.55f, 0.9f));
                    break;
            }

            return m;
        }

        // Sitting, hips at the origin: legs forward and dangling, hands resting on the knees.
        private static LowPolyMesh BuildSeated(int index)
        {
            Palette(index, out Color top, out _, out Color pants, out Color shoes, out _);
            bool shortSleeves = index == 4 || index == 6;

            var m = new LowPolyMesh();
            m.Append(BuildBody(index, false, false), Matrix4x4.Translate(new Vector3(0f, -HipHeight, 0f)));

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 hip = new Vector3(side * 0.085f, 0.02f, 0f);
                Vector3 knee = new Vector3(side * 0.1f, 0.03f, 0.34f);
                Vector3 ankle = new Vector3(side * 0.1f, -0.3f, 0.4f);
                m.Limb(hip, knee, 0.075f, 0.063f, 6, pants);
                m.Sphere(LowPolyMesh.M(knee, Vector3.one * 0.064f), pants, 0f, 0);
                m.Limb(knee, ankle, 0.063f, 0.05f, 6, pants);
                m.Box(LowPolyMesh.M(ankle + new Vector3(0f, -AnkleHeight * 0.5f, 0.05f), Vector3.one), new Vector3(0.09f, AnkleHeight, 0.2f), shoes);

                Vector3 shoulder = new Vector3(side * ShoulderSpread, ShoulderHeight - HipHeight, 0f);
                Vector3 elbow = new Vector3(side * 0.27f, shoulder.y - 0.27f, 0.08f);
                Vector3 hand = new Vector3(side * 0.13f, 0.12f, 0.3f);
                m.Limb(shoulder, elbow, 0.06f, 0.054f, 6, top);
                m.Sphere(LowPolyMesh.M(elbow, Vector3.one * 0.056f), shortSleeves ? Skin : top, 0f, 0);
                m.Limb(elbow, hand, 0.05f, 0.042f, 6, shortSleeves ? Skin : top);
                m.Sphere(LowPolyMesh.M(hand, Vector3.one * 0.048f), Skin, 0.05f, 22 + side);
            }
            return m;
        }
    }
}
