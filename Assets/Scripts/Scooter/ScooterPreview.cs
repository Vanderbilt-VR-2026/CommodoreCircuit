using System.Collections.Generic;
using CommodoreCircuit.Characters;
using UnityEngine;

namespace CommodoreCircuit.Scooter
{
    /// <summary>
    /// A small low-poly scooter in a skin's colours, for the lobby picker board. It is only a picture of
    /// the real Lemon scooter (same proportions, same extra parts), so the lobby doesn't need the race
    /// scene's scooter. +Z is forward and the model is centred so it spins on the spot.
    /// </summary>
    internal static class ScooterPreview
    {
        private static readonly Color Dark = new Color(0.08f, 0.08f, 0.09f);
        private static readonly Color Metal = new Color(0.62f, 0.64f, 0.68f);

        public static Mesh Build(int skin)
        {
            skin = ScooterSkins.Wrap(skin);
            if (skin == ScooterSkins.SecurityIndex) return BuildSecurity();
            Color primary = ScooterSkins.Primary[skin];
            Color secondary = ScooterSkins.Secondary[skin];
            var m = new LowPolyMesh();

            // Deck, grip tape and the two side rails.
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.185f, -0.02f), Vector3.one), new Vector3(0.2f, 0.04f, 0.88f), secondary);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.208f, -0.02f), Vector3.one), new Vector3(0.17f, 0.004f, 0.8f), Dark);
            foreach (float side in new[] { -1f, 1f })
                m.Box(LowPolyMesh.M(new Vector3(side * 0.1f, 0.185f, -0.02f), Vector3.one), new Vector3(0.03f, 0.03f, 0.86f), primary);

            // Wheels (axle along X).
            Wheel(m, new Vector3(0f, 0.15f, -0.48f), primary, secondary);
            Wheel(m, new Vector3(0f, 0.15f, 0.6f), primary, secondary);

            // Rear fender: a few short slabs following the top of the back wheel.
            foreach (float angle in new[] { 98f, 118f, 138f, 158f })
            {
                float r = Mathf.Deg2Rad * angle;
                Vector3 pos = new Vector3(0f, 0.15f, -0.48f) + 0.19f * new Vector3(0f, Mathf.Sin(r), Mathf.Cos(r));
                m.Box(LowPolyMesh.M(pos, Quaternion.Euler(angle + 90f, 0f, 0f), Vector3.one), new Vector3(0.1f, 0.012f, 0.085f), primary);
            }

            // Front fork, stem, stem cover, headlight.
            m.Limb(new Vector3(-0.05f, 0.15f, 0.6f), new Vector3(-0.03f, 0.55f, 0.545f), 0.012f, 0.012f, 6, secondary);
            m.Limb(new Vector3(0.05f, 0.15f, 0.6f), new Vector3(0.03f, 0.55f, 0.545f), 0.012f, 0.012f, 6, secondary);
            m.Box(LowPolyMesh.M(new Vector3(0f, 0.74f, 0.532f), Vector3.one), new Vector3(0.09f, 0.26f, 0.085f), secondary);
            m.Sphere(LowPolyMesh.M(new Vector3(0f, 0.7f, 0.577f), new Vector3(0.026f, 0.026f, 0.02f)), new Color(1f, 0.97f, 0.8f), 0.04f, 2);

            // Handlebar and grips.
            m.Limb(new Vector3(0f, 0.87f, 0.53f), new Vector3(0f, 1.08f, 0.5f), 0.016f, 0.016f, 6, primary);
            m.Box(LowPolyMesh.M(new Vector3(0f, 1.08f, 0.5f), Vector3.one), new Vector3(0.5f, 0.02f, 0.02f), Metal);
            foreach (float side in new[] { -1f, 1f })
                m.Box(LowPolyMesh.M(new Vector3(side * 0.27f, 1.08f, 0.5f), Vector3.one), new Vector3(0.1f, 0.032f, 0.032f), Dark);
            m.Box(LowPolyMesh.M(new Vector3(0f, 1.045f, 0.5f), Vector3.one), new Vector3(0.07f, 0.03f, 0.03f), Dark);
            m.Sphere(LowPolyMesh.M(new Vector3(0f, 1.062f, 0.5f), new Vector3(0.008f, 0.008f, 0.008f)), ScooterSkins.Indicator[skin], 0f, 1);

            // The skin's extra parts, lit up (the light bar doesn't flash on the board).
            var front = new LowPolyMesh();
            var lights = new List<ScooterSkinDecor.Light>();
            ScooterSkinDecor.Build(skin, m, front, Vector3.zero, lights, new List<ScooterSkinDecor.WheelPart>(), new List<ScooterSkinDecor.Label>());
            m.Append(front);
            foreach (var light in lights)
                m.Box(LowPolyMesh.M(light.Position, Vector3.one), light.Size, light.Color);

            // Centre the model on its middle so it spins in place.
            var mesh = m.ToMesh("Scooter Preview " + skin);
            return mesh;
        }

        // The patrol transporter: platform, wheels, column and bag, with the beacon lit.
        private static Mesh BuildSecurity()
        {
            var m = new LowPolyMesh();
            var front = new LowPolyMesh();
            var lights = new List<ScooterSkinDecor.Light>();
            var wheels = new List<ScooterSkinDecor.WheelPart>();
            ScooterSkinDecor.Build(ScooterSkins.SecurityIndex, m, front, Vector3.zero, lights, wheels, new List<ScooterSkinDecor.Label>());
            m.Append(front);
            foreach (var wheel in wheels) m.Append(wheel.Mesh, LowPolyMesh.M(wheel.Position, Vector3.one));
            foreach (var light in lights)
                m.Box(LowPolyMesh.M(light.Position, Vector3.one), light.Size, light.Color);
            return m.ToMesh("Scooter Preview Security");
        }

        // A tyre with a coloured rim and hub, the axle running along X.
        private static void Wheel(LowPolyMesh m, Vector3 centre, Color hub, Color rim)
        {
            Quaternion along = Quaternion.Euler(0f, 0f, 90f);   // local +Y becomes -X
            m.Cylinder(LowPolyMesh.M(centre + new Vector3(0.035f, 0f, 0f), along, Vector3.one), 0.15f, 0.15f, 0.07f, 14, Dark);
            m.Cylinder(LowPolyMesh.M(centre + new Vector3(0.0375f, 0f, 0f), along, Vector3.one), 0.095f, 0.095f, 0.075f, 12, rim);
            m.Cylinder(LowPolyMesh.M(centre + new Vector3(0.04f, 0f, 0f), along, Vector3.one), 0.035f, 0.035f, 0.08f, 8, hub);
        }
    }
}
