using System;
using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// How tall and how heavy the player's lobby avatar is (picked on the left-wall whiteboard).
    ///
    /// In the lobby it changes what other people see of you and, because your own headset rig is scaled to match,
    /// how big the lobby looks to you. In the race your view stays the same, but others see your size, your
    /// shield fits it, and weight changes handling (ScooterController) and bumps (RacerBumper).
    ///
    /// Values are fractions of the normal size (1 = normal) and are saved between runs. Other players get them
    /// as whole percentages (see FusionNetworkPlayer).
    /// </summary>
    public static class BodySettings
    {
        public const float MinHeight = 0.7f, MaxHeight = 1.4f;
        public const float MinWeight = 0.7f, MaxWeight = 1.5f;
        public const float Step = 0.05f;

        private const string HeightKey = "CommodoreCircuit.BodyHeight";
        private const string WeightKey = "CommodoreCircuit.BodyWeight";

        private static float height = -1f, weight = -1f;

        /// <summary>Raised after the local player changes height or weight.</summary>
        public static event Action Changed;

        public static float Height
        {
            get
            {
                if (height < 0f) height = Mathf.Clamp(PlayerPrefs.GetFloat(HeightKey, 1f), MinHeight, MaxHeight);
                return height;
            }
        }

        public static float Weight
        {
            get
            {
                if (weight < 0f) weight = Mathf.Clamp(PlayerPrefs.GetFloat(WeightKey, 1f), MinWeight, MaxWeight);
                return weight;
            }
        }

        public static void SetHeight(float value)
        {
            value = Mathf.Clamp(Mathf.Round(value / Step) * Step, MinHeight, MaxHeight);
            if (Mathf.Approximately(value, Height)) return;
            height = value;
            PlayerPrefs.SetFloat(HeightKey, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void SetWeight(float value)
        {
            value = Mathf.Clamp(Mathf.Round(value / Step) * Step, MinWeight, MaxWeight);
            if (Mathf.Approximately(value, Weight)) return;
            weight = value;
            PlayerPrefs.SetFloat(WeightKey, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Reset()
        {
            SetHeight(1f);
            SetWeight(1f);
        }

        // ---- Network form: whole percentages (so a Networked int can carry them).
        public static int ToPercent(float fraction) => Mathf.RoundToInt(fraction * 100f);
        public static float FromPercent(int percent, float min, float max) =>
            percent <= 0 ? 1f : Mathf.Clamp(percent / 100f, min, max);
        public static float HeightFromPercent(int percent) => FromPercent(percent, MinHeight, MaxHeight);
        public static float WeightFromPercent(int percent) => FromPercent(percent, MinWeight, MaxWeight);
    }
}
