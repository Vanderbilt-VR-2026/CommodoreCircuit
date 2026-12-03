using System.Collections.Generic;
using CommodoreCircuit.Characters;
using UnityEngine;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// The extra parts of each skin, in the Lemon scooter's own coordinates (+Z is forward, +Y up).
    /// Parts that turn with the handlebars go in 'front'; they are written relative to the front axle
    /// ('origin'), so a flat copy of the scooter can pass a zero origin.
    ///
    /// The fruit skins add a few small parts to the Lemon scooter. The campus-security skin replaces the
    /// whole scooter (ScooterSkins.Apply switches the Lemon parts off) with a two-wheeled patrol
    /// transporter that keeps the same deck height and handlebar position, so the rider's feet and hands
    /// still line up.
    /// </summary>
    internal static class ScooterSkinDecor
    {
        internal struct Light { public Vector3 Position; public Vector3 Size; public Color Color; public Color Dim; }
        internal struct WheelPart { public Vector3 Position; public float Radius; public LowPolyMesh Mesh; }
        internal struct Label { public Vector3 Position; public Vector2 Size; public string Text; public float FontSize; public Color Color; }

        private static readonly Color Brown = new Color(0.36f, 0.22f, 0.1f);
        private static readonly Color Leaf = new Color(0.3f, 0.7f, 0.15f);
        private static readonly Color DarkLeaf = new Color(0.16f, 0.5f, 0.12f);
        private static readonly Color Seed = new Color(0.07f, 0.06f, 0.05f);
        private static readonly Color Gold = new Color(1f, 0.78f, 0.15f);
        private static readonly Color Black = new Color(0.05f, 0.05f, 0.06f);
        private static readonly Color Charcoal = new Color(0.13f, 0.13f, 0.15f);
        private static readonly Color Steel = new Color(0.6f, 0.62f, 0.66f);
        private static readonly Color Navy = new Color(0.1f, 0.18f, 0.45f);

        // Stem cover of the Lemon scooter: centre (0,0.74,0.532), 0.09 wide, 0.26 tall, 0.085 deep.
        private const float CoverTop = 0.87f;
        private const float CoverFront = 0.5745f;
        private const float CoverZ = 0.532f;

        public static void Build(int skin, LowPolyMesh body, LowPolyMesh front, Vector3 origin,
            List<Light> lights, List<WheelPart> wheels, List<Label> labels)
        {
            switch (skin)
            {
                case 1: StemAndLeaf(front, origin, Leaf); break;                       // lime
                case 2: StemAndLeaf(front, origin, DarkLeaf); break;                   // orange
                case 3: Seeds(front, origin, Seed, 0.0035f); break;                    // watermelon
                case 4: Strawberry(front, origin); break;
                case ScooterSkins.SecurityIndex: Security(body, front, origin, lights, wheels, labels); break;
            }
        }

        private static Vector3 P(Vector3 world, Vector3 origin) => world - origin;
        private static Matrix4x4 At(Vector3 position) => LowPolyMesh.M(position, Vector3.one);

        private static void StemAndLeaf(LowPolyMesh front, Vector3 origin, Color leaf)
        {
            front.Cylinder(At(P(new Vector3(0f, CoverTop, CoverZ), origin)), 0.013f, 0.009f, 0.05f, 6, Brown);
            front.Sphere(LowPolyMesh.M(P(new Vector3(0.034f, CoverTop + 0.045f, CoverZ), origin),
                Quaternion.Euler(0f, 0f, -14f), new Vector3(0.05f, 0.009f, 0.026f)), leaf, 0.08f, 3);
            front.Sphere(LowPolyMesh.M(P(new Vector3(-0.03f, CoverTop + 0.038f, CoverZ + 0.008f), origin),
                Quaternion.Euler(0f, 25f, 16f), new Vector3(0.04f, 0.008f, 0.022f)), leaf, 0.08f, 7);
        }

        // Spots on the front of the stem cover.
        private static void Seeds(LowPolyMesh front, Vector3 origin, Color color, float depth)
        {
            Vector2[] spots =
            {
                new Vector2(-0.022f, 0.84f), new Vector2(0.022f, 0.84f), new Vector2(0f, 0.79f),
                new Vector2(-0.026f, 0.76f), new Vector2(0.026f, 0.76f),
                new Vector2(-0.02f, 0.645f), new Vector2(0.02f, 0.645f),
            };
            foreach (var s in spots)
                front.Sphere(LowPolyMesh.M(P(new Vector3(s.x, s.y, CoverFront), origin), new Vector3(0.008f, 0.013f, depth)), color, 0.05f, 11);
        }

        private static void Strawberry(LowPolyMesh front, Vector3 origin)
        {
            Vector3 centre = P(new Vector3(0f, CoverTop + 0.005f, CoverZ), origin);
            for (int i = 0; i < 5; i++)
            {
                var dir = Quaternion.Euler(0f, i * 72f, 0f);
                Vector3 offset = dir * new Vector3(0f, 0f, 0.022f);
                front.Sphere(LowPolyMesh.M(centre + offset, dir * Quaternion.Euler(-12f, 0f, 0f), new Vector3(0.012f, 0.006f, 0.026f)), Leaf, 0.06f, i);
            }
            front.Cylinder(At(centre), 0.007f, 0.005f, 0.03f, 5, DarkLeaf);
            Seeds(front, origin, new Color(1f, 0.88f, 0.3f), 0.003f);
        }

        // ------------------------------------------------------------------ campus security transporter

        // Wheel axle: x = +-0.3, y = 0.24, z = 0.04. Deck top is at y 0.205 like the Lemon's.
        private const float WheelX = 0.3f, WheelY = 0.24f, WheelZ = 0.04f, WheelRadius = 0.25f;   // radius 1 cm more than the axle height: the tyre sits just into the ground, never hovering

        private static void Security(LowPolyMesh body, LowPolyMesh front, Vector3 origin,
            List<Light> lights, List<WheelPart> wheels, List<Label> labels)
        {
            // ---- fixed to the scooter: platform, wheel covers, tail light, wheels ----
            body.Box(At(new Vector3(0f, 0.175f, 0.03f)), new Vector3(0.52f, 0.06f, 0.68f), Black);            // platform
            body.Box(At(new Vector3(0f, 0.2075f, 0.03f)), new Vector3(0.46f, 0.004f, 0.6f), Charcoal);         // grip pad
            body.Box(At(new Vector3(0f, 0.2f, -0.315f)), new Vector3(0.14f, 0.022f, 0.012f), new Color(1f, 0.1f, 0.08f)); // tail light
            foreach (float side in new[] { -1f, 1f })
            {
                // Fender: a row of short slabs following the top half of the wheel.
                for (int deg = 5; deg <= 175; deg += 15)
                {
                    float r = deg * Mathf.Deg2Rad;
                    Vector3 pos = new Vector3(side * WheelX, WheelY, WheelZ) + 0.285f * new Vector3(0f, Mathf.Sin(r), Mathf.Cos(r));
                    body.Box(LowPolyMesh.M(pos, Quaternion.Euler(deg + 90f, 0f, 0f), Vector3.one), new Vector3(0.14f, 0.012f, 0.085f), Black);
                }
                wheels.Add(new WheelPart { Position = new Vector3(side * WheelX, WheelY, WheelZ), Radius = WheelRadius, Mesh = WheelMesh() });
            }

            // ---- turns with the bars: column, handlebar, bag, badge, siren, beacon ----
            front.Limb(P(new Vector3(0f, 0.2f, 0.46f), origin), P(new Vector3(0f, 1f, 0.5f), origin), 0.034f, 0.026f, 8, Black);
            front.Box(At(P(new Vector3(0f, 0.23f, 0.45f), origin)), new Vector3(0.12f, 0.07f, 0.1f), Black);          // base
            front.Limb(P(new Vector3(0f, 1f, 0.5f), origin), P(new Vector3(0f, 1.08f, 0.5f), origin), 0.026f, 0.022f, 8, Black);
            front.Box(At(P(new Vector3(0f, 1.08f, 0.5f), origin)), new Vector3(0.5f, 0.022f, 0.022f), Steel);          // handlebar
            foreach (float side in new[] { -1f, 1f })
                front.Box(At(P(new Vector3(side * 0.27f, 1.08f, 0.5f), origin)), new Vector3(0.1f, 0.034f, 0.034f), Black); // grips

            // The drift-boost canister sits on the column at y 0.61-0.87, so the bag goes above it.
            front.Box(At(P(new Vector3(0f, 0.975f, 0.55f), origin)), new Vector3(0.25f, 0.14f, 0.11f), Black);
            front.Box(At(P(new Vector3(0f, 1.047f, 0.55f), origin)), new Vector3(0.23f, 0.012f, 0.1f), Charcoal);     // lid
            // Shield badge with a star, and its lettering (drawn by ScooterSkins.AddLabel).
            front.Box(At(P(new Vector3(0f, 0.975f, 0.6065f), origin)), new Vector3(0.08f, 0.092f, 0.003f), Gold);
            front.Box(At(P(new Vector3(0f, 0.975f, 0.6085f), origin)), new Vector3(0.07f, 0.082f, 0.003f), Navy);
            front.Box(LowPolyMesh.M(P(new Vector3(0f, 0.975f, 0.611f), origin), Quaternion.Euler(0f, 0f, 45f), Vector3.one), new Vector3(0.018f, 0.018f, 0.003f), Gold);
            front.Box(At(P(new Vector3(0f, 0.975f, 0.611f), origin)), new Vector3(0.018f, 0.018f, 0.003f), Gold);
            labels.Add(new Label { Position = P(new Vector3(0f, 1.003f, 0.6135f), origin), Size = new Vector2(120f, 24f), Text = "CAMPUS", FontSize = 15f, Color = Color.white });
            labels.Add(new Label { Position = P(new Vector3(0f, 0.947f, 0.6135f), origin), Size = new Vector2(120f, 24f), Text = "SECURITY", FontSize = 13f, Color = Color.white });

            // Beacon on top of the bag: blue and red take turns.
            front.Box(At(P(new Vector3(0f, 1.056f, 0.55f), origin)), new Vector3(0.09f, 0.01f, 0.06f), Black);
            lights.Add(new Light
            {
                Position = P(new Vector3(-0.02f, 1.075f, 0.55f), origin), Size = new Vector3(0.036f, 0.03f, 0.045f),
                Color = new Color(0.25f, 0.45f, 1f), Dim = new Color(0.04f, 0.07f, 0.2f),
            });
            lights.Add(new Light
            {
                Position = P(new Vector3(0.02f, 1.075f, 0.55f), origin), Size = new Vector3(0.036f, 0.03f, 0.045f),
                Color = new Color(1f, 0.18f, 0.12f), Dim = new Color(0.25f, 0.04f, 0.03f),
            });
        }

        // One wheel centred on its own origin with its axle along X, so it can spin by itself.
        private static LowPolyMesh WheelMesh()
        {
            var m = new LowPolyMesh();
            Quaternion along = Quaternion.Euler(0f, 0f, 90f);                 // local +Y becomes -X
            m.Cylinder(LowPolyMesh.M(new Vector3(0.05f, 0f, 0f), along, Vector3.one), WheelRadius, WheelRadius, 0.1f, 18, new Color(0.05f, 0.05f, 0.055f));
            m.Cylinder(LowPolyMesh.M(new Vector3(0.0525f, 0f, 0f), along, Vector3.one), 0.15f, 0.15f, 0.105f, 14, new Color(0.55f, 0.57f, 0.6f));
            m.Cylinder(LowPolyMesh.M(new Vector3(0.056f, 0f, 0f), along, Vector3.one), 0.045f, 0.045f, 0.112f, 8, Charcoal);
            for (int k = 0; k < 3; k++)                                        // three bars across = six spokes
                foreach (float side in new[] { -1f, 1f })
                    m.Box(LowPolyMesh.M(new Vector3(side * 0.0545f, 0f, 0f), Quaternion.Euler(k * 60f, 0f, 0f), Vector3.one),
                        new Vector3(0.004f, 0.024f, 0.28f), Charcoal);
            return m;
        }

        /// <summary>The same wheel, for the lobby preview picture.</summary>
        internal static LowPolyMesh PreviewWheel() => WheelMesh();
    }
}
