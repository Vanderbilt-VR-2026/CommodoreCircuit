using System;
using CommodoreCircuit.Race;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// The "How to Ride" TV in the front-right corner. It opens on a menu with two buttons,
    /// FIRST PERSON CONTROLS and THIRD PERSON CONTROLS; pressing one (poke it, point at it, or click
    /// it in desktop mode) steps through that view's pages with BACK / MENU / NEXT along the bottom.
    /// NEXT on the last page, or BACK on the first, returns to the menu, and so does leaving it alone
    /// for <see cref="idleReset"/> seconds, so the next player finds the menu.
    /// Pages are shared: a section lists the slide numbers it shows. Built by LobbyTvBuilder.
    /// The menu also gets TRY FIRST PERSON and TRY THIRD PERSON buttons (added at runtime) that start
    /// <see cref="PracticeMode"/> in that view.
    /// </summary>
    public class LobbyTvTutorial : MonoBehaviour
    {
        [Serializable]
        public class Section
        {
            [Tooltip("Header tag while this section is open, e.g. FIRST PERSON.")]
            public string label;
            [Tooltip("Indexes into slides, in reading order.")]
            public int[] pages;
            [Tooltip("The menu button that opens this section.")]
            public Button button;
        }

        public CanvasGroup menu;
        public CanvasGroup[] slides;
        public Section[] sections;

        [Header("Header and navigation")]
        public TMP_Text modeLabel;
        public string menuLabel = "PICK A VIEW";
        public CanvasGroup navigation;
        public Button backButton;
        public Button menuButton;
        public Button nextButton;
        public TMP_Text nextLabel;
        public TMP_Text pageLabel;

        [Header("Timing")]
        public float fadeTime = 0.25f;
        [Tooltip("Seconds without a press before it goes back to the menu.")]
        public float idleReset = 60f;

        private int section = -1;
        private int page;
        private float lastPress;

        private void Awake()
        {
            for (int i = 0; i < sections.Length; i++)
            {
                int index = i;
                if (sections[i].button) sections[i].button.onClick.AddListener(() => Open(index));
            }
            if (backButton) backButton.onClick.AddListener(() => Step(-1));
            if (nextButton) nextButton.onClick.AddListener(() => Step(1));
            if (menuButton) menuButton.onClick.AddListener(ShowMenu);
            tryFirstLabel = AddTryButton(TryFirstText, -275f, false);
            tryThirdLabel = AddTryButton(TryThirdText, 275f, true);
        }

        private const string TryFirstText = "TRY FIRST PERSON", TryThirdText = "TRY THIRD PERSON";
        private TMP_Text tryFirstLabel, tryThirdLabel;

        // A gold button along the bottom of the menu page, under that view's card.
        private TMP_Text AddTryButton(string text, float x, bool thirdPerson)
        {
            if (!menu) return null;
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
            go.layer = menu.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(menu.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(x, 34f);
            rect.sizeDelta = new Vector2(490f, 56f);

            var image = go.GetComponent<Image>();
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = colors.selectedColor = new Color32(0xFF, 0xC7, 0x2C, 0xFF);
            colors.highlightedColor = new Color32(0xFF, 0xDF, 0x80, 0xFF);
            colors.pressedColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(() => TryIt(thirdPerson));

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.layer = go.layer;
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            if (modeLabel) label.font = modeLabel.font;
            label.text = text;
            label.fontSize = 30f;
            label.color = new Color32(0x14, 0x14, 0x14, 0xFF);
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        // Practice is solo, so it would pull you out of a lobby your friends are waiting in.
        private void TryIt(bool thirdPerson)
        {
            var manager = FusionNetworkManager.Instance;
            if (manager && manager.State != FusionNetworkManager.LobbyState.Menu)
            {
                TMP_Text pressed = thirdPerson ? tryThirdLabel : tryFirstLabel;
                if (pressed) pressed.text = "LEAVE YOUR LOBBY FIRST";
                return;
            }
            PracticeMode.Begin(thirdPerson);
        }

        private void OnEnable()
        {
            ShowMenu();
            // Start already faded to the menu, not fading in from whatever was saved.
            Apply(1f);
        }

        private void Update()
        {
            if (section >= 0 && Time.time - lastPress > idleReset) ShowMenu();
            Apply(Time.deltaTime / Mathf.Max(fadeTime, 0.01f));
        }

        private void Open(int index)
        {
            section = index;
            page = 0;
            Refresh();
        }

        private void Step(int direction)
        {
            if (section < 0) return;
            page += direction;
            if (page < 0 || page >= sections[section].pages.Length) ShowMenu();
            else Refresh();
        }

        private void ShowMenu()
        {
            if (tryFirstLabel) tryFirstLabel.text = TryFirstText;
            if (tryThirdLabel) tryThirdLabel.text = TryThirdText;
            section = -1;
            page = 0;
            Refresh();
        }

        private void Refresh()
        {
            lastPress = Time.time;
            bool open = section >= 0;
            if (modeLabel) modeLabel.text = open ? sections[section].label : menuLabel;
            if (!open) return;
            int count = sections[section].pages.Length;
            if (pageLabel) pageLabel.text = $"{page + 1} / {count}";
            if (nextLabel) nextLabel.text = page == count - 1 ? "DONE" : "NEXT  >";
        }

        // Fade each page toward shown or hidden. Only the visible page takes presses.
        private void Apply(float step)
        {
            int shown = section >= 0 ? sections[section].pages[page] : -1;
            Fade(menu, section < 0, step);
            Fade(navigation, section >= 0, step);
            for (int i = 0; i < slides.Length; i++) Fade(slides[i], i == shown, step);
        }

        private static void Fade(CanvasGroup group, bool visible, float step)
        {
            if (!group) return;
            group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, step);
            group.interactable = visible;
            group.blocksRaycasts = visible;
        }
    }
}
