using System;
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
