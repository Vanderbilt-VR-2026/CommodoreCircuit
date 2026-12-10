using CommodoreCircuit.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// A poster on the lobby's front wall, left of the chalkboard: press Y during a race to change
    /// the song. Adds itself to the classroom, so there's nothing to set up.
    /// </summary>
    public static class MusicSign
    {
        private const string Name = "Music Sign";
        // Local to the "Front Wall" group: +x is right as you face it, -z comes out into the room.
        private static readonly Vector3 Position = new Vector3(-2.95f, 1.6f, -0.05f);
        private static readonly Color Gold = new Color32(0xFF, 0xC7, 0x2C, 0xFF);
        private static readonly Color Black = new Color32(0x14, 0x14, 0x14, 0xFF);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (scene, mode) => TryBuild();
            TryBuild();
        }

        private static void TryBuild()
        {
            GameObject classroom = GameObject.Find("Classroom");
            Transform wall = classroom ? classroom.transform.Find("Front Wall") : null;
            if (!wall || wall.Find(Name)) return;

            var go = new GameObject(Name, typeof(RectTransform));
            go.transform.SetParent(wall, false);
            go.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.localPosition = Position;
            rect.localScale = Vector3.one * 0.002f;   // 1 unit = 2 mm
            rect.sizeDelta = new Vector2(740f, 560f); // 1.48 x 1.12 m

            Panel(rect, rect.sizeDelta, Gold);
            Panel(rect, rect.sizeDelta - Vector2.one * 36f, Black);

            TMP_FontAsset font = LobbyPickerBoard.FindChalkFont();
            Text(rect, font, "WANT A NEW SONG?", 185f, 66f, Color.white);
            Text(rect, font, "PRESS  Y", 30f, 150f, Gold);
            Text(rect, font, "during a race to change\nyour music", -130f, 54f, Color.white);
            Text(rect, font, "(left controller)", -222f, 36f, new Color(0.75f, 0.75f, 0.75f));
        }

        private static void Panel(Transform parent, Vector2 size, Color color)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static void Text(Transform parent, TMP_FontAsset font, string text, float y, float size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var label = go.AddComponent<TextMeshProUGUI>();
            if (font) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.rectTransform.anchoredPosition = new Vector2(0f, y);
            label.rectTransform.sizeDelta = new Vector2(690f, size * 2.6f);
        }
    }
}
