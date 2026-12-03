using System;
using UnityEngine;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// Which outfit this player picked on the lobby whiteboard. Remembered between runs and read by
    /// the third-person rider and by NetworkRacer, which sends it to everyone else.
    /// </summary>
    public static class CharacterSelection
    {
        /// <summary>Every outfit that exists, including ones players can't pick.</summary>
        public const int Count = 7;
        /// <summary>How many outfits are on the lobby whiteboard (the first ones).</summary>
        public const int PlayableCount = 6;
        /// <summary>The campus security guard: worn by the bots, not selectable.</summary>
        public const int GuardIndex = 6;
        private const string PrefKey = "CommodoreCircuit.Character";

        public static readonly string[] Names = { "COMMODORE", "STUDENT", "GAMER", "ENGINEER", "PROFESSOR", "CHANCELLOR", "CAMPUS SECURITY" };
        public static readonly string[] Taglines = { "Shades and a gold jersey", "AirPods and a hoodie", "VR headset and a tee", "Goggles and a lab coat", "Floral shirt, khakis, glasses", "Regalia, tam and medallion", "Always on patrol" };

        private static int index = -1;

        /// <summary>Raised after the local player picks a different character.</summary>
        public static event Action Changed;

        public static int Index
        {
            get
            {
                if (index < 0) index = WrapPlayable(PlayerPrefs.GetInt(PrefKey, 0));
                return index;
            }
        }

        public static void Set(int value)
        {
            value = WrapPlayable(value);
            if (value == Index) return;
            index = value;
            PlayerPrefs.SetInt(PrefKey, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Step(int direction) => Set(Index + direction);

        /// <summary>Wraps into the outfits a player can pick.</summary>
        public static int WrapPlayable(int value) => ((value % PlayableCount) + PlayableCount) % PlayableCount;

        /// <summary>Wraps into every outfit there is.</summary>
        public static int Wrap(int value) => ((value % Count) + Count) % Count;
    }
}
