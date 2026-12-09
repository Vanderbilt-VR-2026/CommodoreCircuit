using TMPro;
using UnityEngine;

namespace CommodoreCircuit.Race.UI
{
    /// <summary>
    /// The project's four fonts (Assets/Fonts/Race SDF), for UI that is built in code at runtime
    /// (the pause menu, the victory overlook) and so can't have them assigned in the Inspector.
    /// Same roles as RaceSystemsBuilder and the lobby TV:
    ///   Display  = Anton         titles and column headings, usually in caps
    ///   Accent   = Luckiest Guy  big callouts and place numbers
    ///   Body     = Poppins       names, menu rows, hints
    ///   Numerals = Rajdhani      times
    /// The race scenes' HUD and results board already use all four, so they are loaded; this finds them
    /// by name. If one isn't loaded the getter returns null and the text keeps TextMesh Pro's default font.
    /// </summary>
    public static class ProjectFonts
    {
        private static TMP_FontAsset display, accent, body, numerals;

        public static TMP_FontAsset Display => Find(ref display, "Anton-Regular SDF");
        public static TMP_FontAsset Accent => Find(ref accent, "LuckiestGuy-Regular SDF");
        public static TMP_FontAsset Body => Find(ref body, "Poppins-SemiBold SDF");
        public static TMP_FontAsset Numerals => Find(ref numerals, "Rajdhani-Bold SDF");

        /// <summary>Sets the text's font (and that font's own material) if the font is loaded.</summary>
        public static void Apply(TMP_Text text, TMP_FontAsset font)
        {
            if (text == null || font == null) return;
            text.font = font;
            text.fontSharedMaterial = font.material;
        }

        private static TMP_FontAsset Find(ref TMP_FontAsset cache, string name)
        {
            if (cache != null) return cache;
            foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (f.name == name) return cache = f;
            return null;
        }
    }
}
