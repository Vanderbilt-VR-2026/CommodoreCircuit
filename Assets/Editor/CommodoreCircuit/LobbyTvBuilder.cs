using System.Collections.Generic;
using System.IO;
using CommodoreCircuit.Lobby;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Build Lobby TVs
    ///
    /// With Lobby Scene open (after Build Classroom Lobby), puts a picture on the classroom's TVs:
    ///   - "TV Front" (hanging in the front-right corner): a "How to Ride" menu. Its
    ///     FIRST PERSON CONTROLS and THIRD PERSON CONTROLS buttons open pages with animated diagrams
    ///     (grab the bars, twist to steer, triggers and drift / stick steering / switching views),
    ///     paged with BACK / MENU / NEXT. Point the right-hand laser at a button and pull the trigger
    ///     (like the chalkboard), poke it if you can reach, or click it in desktop mode.
    ///     Content follows Design/driving-controls.svg and the bindings in ScooterController / ThirdPersonView.
    ///   - "TV Hanging Left" / "TV Hanging Right": a product commercial for the scooter. A copy of the
    ///     race scene's Lemon scooter spins on a lit podium in a small studio 100 m below the lobby,
    ///     filmed by a camera into one render texture both TVs show, with the logo and captions on top.
    ///   - all three: when the host starts the race, "GAME STARTING IN" and then 3, 2, 1, GO!, styled
    ///     after Design/assets/Racing Victory 123 Emblem.png (its checkered flags are on either side).
    /// The scooter is copied from the first of RaceScenes that has one (the scene is opened in the
    /// background and closed again, unchanged).
    ///
    /// Running it again replaces the TV pictures and the studio. Rebuilding the classroom removes them,
    /// so run this again after Build Classroom Lobby. Undo (Cmd+Z) reverts the scene changes.
    /// Bake lighting afterwards so the studio's reflection probe captures its lights.
    /// </summary>
    public static class LobbyTvBuilder
    {
        private const string LobbyPath = "Assets/Scenes/Lobby Scene.unity";
        private static readonly string[] RaceScenes =
        {
            "Assets/Scenes/Alumni Lawn Scenery.unity",
            "Assets/Scenes/Campus Track Scene.unity",
            "Assets/Scenes/Game Scene.unity",
        };
        private const string TutorialTv = "TV Front";
        private static readonly string[] ProductTvs = { "TV Hanging Left", "TV Hanging Right" };
        private const string DisplayName = "TV Display";
        private const string StudioName = "TV Studio";
        private static readonly Vector3 StudioPosition = new Vector3(0f, -100f, 0f);

        private const string FontFolder = "Assets/Fonts/Race SDF";
        private const string ArtFolder = "Assets/Art/UI/Lobby";
        private const string MaterialFolder = "Assets/Materials/Lobby/TV";
        private const string RenderTexturePath = ArtFolder + "/TV Studio.renderTexture";
        private const string SfxFolder = "Assets/Audio/SFX";
        // Every TV is laid out 1160 px wide and scaled to fit its screen, whatever size the TVs are built at.
        private const float DesignWidth = 1160f;

        // Design language colours.
        private static readonly Color Black = Hex("141414");
        private static readonly Color Gold = Hex("FFC72C");
        private static readonly Color Cream = Hex("F7F5EF");
        private static readonly Color Sand = Hex("E2DCCA");
        private static readonly Color Grey = Hex("6B6B6B");
        private static readonly Color Steel = Hex("8A8A8A");
        private static readonly Color Lime = Hex("AEEA00");
        private static readonly Color Lawn = Hex("27AE60");
        private static readonly Color EmblemNavy = Hex("121116");

        private static TMP_FontAsset anton, lucky, poppins;
        private static Sprite rounded, knob;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        [MenuItem("CommodoreCircuit/Build Lobby TVs")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode and run this command again.", "OK");
                return;
            }
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != LobbyPath)
            {
                EditorUtility.DisplayDialog("Open the Lobby first", $"Open {LobbyPath} and run this command again.", "OK");
                return;
            }

            GameObject classroom = FindRoot(scene, "Classroom");
            Transform tutorialTv = classroom ? FindDeep(classroom.transform, TutorialTv) : null;
            var productTvs = new List<Transform>();
            if (classroom)
                foreach (string name in ProductTvs)
                {
                    Transform tv = FindDeep(classroom.transform, name);
                    if (tv) productTvs.Add(tv);
                }
            if (!tutorialTv && productTvs.Count == 0)
            {
                EditorUtility.DisplayDialog("No TVs found",
                    "Couldn't find the classroom TVs. Run CommodoreCircuit > Build Classroom Lobby first.", "OK");
                return;
            }

            LoadUiAssets();
            Materials.Clear();
            EnsureFolder(ArtFolder);
            EnsureFolder(MaterialFolder);
            RenderTexture studioTexture = StudioTexture();
            Material countdownMaterial = CountdownMaterial();

            Undo.SetCurrentGroupName("Build Lobby TVs");
            int undoGroup = Undo.GetCurrentGroup();

            var allTvs = new List<Transform>(productTvs);
            if (tutorialTv) allTvs.Add(tutorialTv);
            foreach (Transform tv in allTvs)
            {
                Transform old = tv.Find(DisplayName);
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
            }
            GameObject oldStudio = FindRoot(scene, StudioName);
            if (oldStudio) Undo.DestroyObjectImmediate(oldStudio);

            if (tutorialTv)
            {
                RectTransform display = CreateDisplay(tutorialTv, out Vector2 size, out CanvasGroup content, true);
                BuildTutorial(content.transform, size);
                BuildCountdown(display, size, content, countdownMaterial);
            }

            string studioNote = "";
            if (productTvs.Count > 0)
            {
                LobbyTvStudio studio = BuildStudio(studioTexture, out studioNote);
                var screens = new List<RawImage>();
                var titles = new List<TMP_Text>();
                var subtitles = new List<TMP_Text>();
                var captions = new List<CanvasGroup>();
                foreach (Transform tv in productTvs)
                {
                    RectTransform display = CreateDisplay(tv, out Vector2 size, out CanvasGroup content);
                    BuildProductScreen(content.transform, size, studioTexture, screens, titles, subtitles, captions);
                    BuildCountdown(display, size, content, countdownMaterial);
                }
                studio.screens = screens.ToArray();
                studio.titles = titles.ToArray();
                studio.subtitles = subtitles.ToArray();
                studio.captions = captions.ToArray();
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            string msg = (tutorialTv ? "Front TV: How to Ride slideshow.\n" : $"\"{TutorialTv}\" not found.\n") +
                         $"Hanging TVs ({productTvs.Count}): scooter commercial. {studioNote}\n" +
                         "All TVs: GAME STARTING IN, 3, 2, 1, GO! when the host starts the race." +
                         "\n\nBake lighting again so the studio's reflections show: Window > Rendering > Lighting > Generate Lighting." +
                         "\n\nSave the scene (Cmd+S) to keep it, or Undo (Cmd+Z) to go back.";
            Debug.Log("[Lobby] " + msg);
            EditorUtility.DisplayDialog("Lobby TVs built", msg, "OK");
        }

        // ---------------------------------------------------------------- TV canvas

        // A world-space canvas laid over the TV's black screen box, DesignWidth px across, clipped to the screen.
        // interactive: takes pokes and laser presses (XRI) on its buttons.
        private static RectTransform CreateDisplay(Transform tv, out Vector2 size, out CanvasGroup content, bool interactive = false)
        {
            Transform screen = tv.Find("Screen");
            Vector3 screenScale = screen ? screen.localScale : new Vector3(1.41f, 0.78f, 0.002f);
            float pixelsPerMetre = DesignWidth / screenScale.x;
            size = new Vector2(DesignWidth, screenScale.y * pixelsPerMetre);

            var go = new GameObject(DisplayName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Build Lobby TVs");
            var rect = (RectTransform)go.transform;
            rect.SetParent(tv, false);
            rect.localPosition = (screen ? screen.localPosition : Vector3.zero) + new Vector3(0f, 0f, -0.003f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one / pixelsPerMetre;
            rect.sizeDelta = size;
            go.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.AddComponent<RectMask2D>();
            if (interactive) go.AddComponent<TrackedDeviceGraphicRaycaster>();

            RectTransform contentRect = Fill("Content", rect);
            content = contentRect.gameObject.AddComponent<CanvasGroup>();
            return rect;
        }

        // ---------------------------------------------------------------- tutorial TV

        private static void BuildTutorial(Transform root, Vector2 size)
        {
            float top = size.y / 2f, bottom = -size.y / 2f;
            Fill("Background", root).gameObject.AddComponent<Image>().color = Cream;

            // Header: title on the left, which view is open (or PICK A VIEW) on the right.
            Box("Header", root, new Vector2(0f, top - 40f), new Vector2(size.x, 80f), Black);
            Label("HOW TO RIDE", root, new Vector2(-size.x / 2f + 260f, top - 40f), new Vector2(480f, 70f), anton, 50f, Gold, TextAlignmentOptions.Left);
            Box("Mode Tag", root, new Vector2(size.x / 2f - 160f, top - 40f), new Vector2(270f, 50f), Gold, true);
            TextMeshProUGUI modeLabel = Label("PICK A VIEW", root, new Vector2(size.x / 2f - 160f, top - 40f), new Vector2(260f, 46f), poppins, 26f, Black);

            // Pages, by index: 0-2 first person, 3 third person, 4 switching views (ends both sections).
            var slides = new List<CanvasGroup>
            {
                GrabSlide(root),
                TwistSlide(root),
                ButtonsSlide(root),
                ThirdPersonSlide(root),
                SwitchSlide(root),
            };

            CanvasGroup menu = BuildMenu(root, out Button firstPerson, out Button thirdPerson);

            RectTransform nav = Node("Navigation", root, new Vector2(0f, bottom + 45f), new Vector2(size.x, 90f));
            CanvasGroup navGroup = nav.gameObject.AddComponent<CanvasGroup>();
            Button back = NavButton(nav, "<  BACK", new Vector2(-size.x / 2f + 140f, 0f), 230f, out _);
            Button home = NavButton(nav, "MENU", Vector2.zero, 190f, out _);
            Button next = NavButton(nav, "NEXT  >", new Vector2(size.x / 2f - 140f, 0f), 230f, out TextMeshProUGUI nextLabel);
            TextMeshProUGUI pageLabel = Label("1 / 4", nav, new Vector2(190f, 0f), new Vector2(140f, 50f), poppins, 26f, Grey);

            LobbyTvTutorial tutorial = root.gameObject.AddComponent<LobbyTvTutorial>();
            tutorial.menu = menu;
            tutorial.slides = slides.ToArray();
            tutorial.sections = new[]
            {
                new LobbyTvTutorial.Section { label = "FIRST PERSON", pages = new[] { 0, 1, 2, 4 }, button = firstPerson },
                new LobbyTvTutorial.Section { label = "THIRD PERSON", pages = new[] { 3, 4 }, button = thirdPerson },
            };
            tutorial.modeLabel = modeLabel;
            tutorial.navigation = navGroup;
            tutorial.backButton = back;
            tutorial.menuButton = home;
            tutorial.nextButton = next;
            tutorial.nextLabel = nextLabel;
            tutorial.pageLabel = pageLabel;

            // Hidden until LobbyTvTutorial fades them in, so the scene view shows the menu.
            foreach (CanvasGroup slide in slides) slide.alpha = 0f;
            navGroup.alpha = 0f;
        }

        // The landing page: two big buttons, one per view.
        private static CanvasGroup BuildMenu(Transform root, out Button firstPerson, out Button thirdPerson)
        {
            RectTransform page = Fill("Menu", root);
            CanvasGroup group = page.gameObject.AddComponent<CanvasGroup>();
            Label("Pick a view to read its controls", page, new Vector2(0f, 195f), new Vector2(1000f, 50f), poppins, 34f, Black);
            firstPerson = MenuCard(page, new Vector2(-275f, -25f), "FIRST PERSON\nCONTROLS", "Ride with your hands on the handlebar", true);
            thirdPerson = MenuCard(page, new Vector2(275f, -25f), "THIRD PERSON\nCONTROLS", "Chase camera, steer with the sticks", false);
            Label("Point your right controller at a button and pull the trigger", page, new Vector2(0f, -235f), new Vector2(900f, 40f), poppins, 22f, Grey);
            return group;
        }

        // A white card that lights up gold when touched: black title band, a little picture, a line of text.
        private static Button MenuCard(Transform parent, Vector2 position, string title, string line, bool firstPerson)
        {
            Image card = Box(title.Replace("\n", " "), parent, position, new Vector2(490f, 330f), Color.white, true);
            Button button = MakeButton(card, Color.white, Hex("FFF1C7"), Gold);

            Box("Band", card.transform, new Vector2(0f, 110f), new Vector2(490f, 110f), Black, true);
            Label(title, card.transform, new Vector2(0f, 110f), new Vector2(450f, 100f), anton, 40f, Gold);
            if (firstPerson)
            {
                Box("Stem", card.transform, new Vector2(0f, -5f), new Vector2(10f, 70f), Steel, true);
                Box("Bar", card.transform, new Vector2(0f, 25f), new Vector2(240f, 12f), Steel, true);
                Pill(card.transform, "L", new Vector2(-115f, 25f), new Vector2(70f, 32f), Black, Color.white, 18f);
                Pill(card.transform, "R", new Vector2(115f, 25f), new Vector2(70f, 32f), Black, Color.white, 18f);
            }
            else
            {
                foreach (float x in new[] { -60f, 60f })
                {
                    Circle("Stick Base", card.transform, new Vector2(x, 5f), 80f, Sand);
                    Image stick = Circle("Stick", card.transform, new Vector2(x - 14f, 5f), 38f, Black);
                    Animate(stick.gameObject, LobbyTvAnimator.Mode.Move, 0f, 3.2f, moveOffset: new Vector2(28f, 0f));
                }
            }
            Label(line, card.transform, new Vector2(0f, -70f), new Vector2(450f, 40f), poppins, 22f, Black);
            Image open = Pill(card.transform, "OPEN", new Vector2(0f, -125f), new Vector2(170f, 44f), Gold, Black, 22f);
            Animate(open.gameObject, LobbyTvAnimator.Mode.Pulse, 0.06f, 1.8f, firstPerson ? 0f : 0.5f);
            return button;
        }

        // Black button with gold text along the bottom of the pages.
        private static Button NavButton(Transform parent, string text, Vector2 position, float width, out TextMeshProUGUI label)
        {
            Image image = Box(text, parent, position, new Vector2(width, 66f), Color.white, true);
            Button button = MakeButton(image, Black, Hex("3A3A3A"), Gold);
            label = Label(text, image.transform, Vector2.zero, new Vector2(width - 20f, 60f), poppins, 28f, Gold);
            return button;
        }

        // Tinted by the button's colours (the image itself stays white so dark colours can still light up).
        private static Button MakeButton(Image image, Color normal, Color highlighted, Color pressed)
        {
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.selectedColor = normal;
            colors.highlightedColor = highlighted;
            colors.pressedColor = pressed;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            return button;
        }

        // Numbered heading shared by every slide.
        private static RectTransform Slide(Transform root, int number, string heading)
        {
            RectTransform slide = Fill("Slide " + number + " " + heading, root);
            slide.gameObject.AddComponent<CanvasGroup>();
            Circle("Step", slide, new Vector2(-510f, 205f), 56f, Gold);
            Label(number.ToString(), slide, new Vector2(-510f, 205f), new Vector2(56f, 56f), poppins, 32f, Black);
            Label(heading, slide, new Vector2(-30f, 205f), new Vector2(900f, 60f), poppins, 40f, Black, TextAlignmentOptions.Left);
            return slide;
        }

        private static CanvasGroup GrabSlide(Transform root)
        {
            RectTransform slide = Slide(root, 1, "Grab the handlebar");
            Vector2 c = new Vector2(-250f, 0f);

            Box("Level Line", slide, c + new Vector2(0f, 135f), new Vector2(460f, 4f), Lawn);
            Label("level with the ground", slide, c + new Vector2(0f, 155f), new Vector2(400f, 30f), poppins, 20f, Lawn);
            Box("Stem", slide, c + new Vector2(0f, -20f), new Vector2(16f, 170f), Steel, true);
            Box("Deck", slide, c + new Vector2(0f, -110f), new Vector2(220f, 24f), Lime, true);
            Box("Bar", slide, c + new Vector2(0f, 65f), new Vector2(400f, 18f), Steel, true);

            // Hands come up from below and settle on the bar ends, then drop away again.
            Controller(slide, "L", c + new Vector2(-150f, -60f), new Vector2(0f, 125f), -1f, 0f);
            Controller(slide, "R", c + new Vector2(150f, -60f), new Vector2(0f, 125f), 1f, 0f);

            Body(slide, "<b>Hold the grip</b> (middle finger) on both hands to grab the bars.\n\n" +
                        "Hold the controllers <b>level</b>, like the handles of a real scooter.");
            return slide.GetComponent<CanvasGroup>();
        }

        private static CanvasGroup TwistSlide(Transform root)
        {
            RectTransform slide = Slide(root, 2, "Twist to steer");
            Vector2 c = new Vector2(-250f, -10f);

            Label("seen from above", slide, c + new Vector2(0f, 150f), new Vector2(300f, 30f), poppins, 20f, Grey);
            Box("Forward", slide, c + new Vector2(240f, 40f), new Vector2(4f, 120f), Grey);
            Label("forward", slide, c + new Vector2(240f, 115f), new Vector2(140f, 30f), poppins, 18f, Grey);
            Box("Straight Bar", slide, c, new Vector2(420f, 6f), Hex("BDBDBD"));

            RectTransform twist = Node("Twisting Bar", slide, c, new Vector2(460f, 60f));
            Box("Bar", twist, Vector2.zero, new Vector2(420f, 20f), Steel, true);
            Pill(twist, "L", new Vector2(-190f, 0f), new Vector2(110f, 48f), Black, Color.white);
            Pill(twist, "R", new Vector2(190f, 0f), new Vector2(110f, 48f), Black, Color.white);
            Animate(twist.gameObject, LobbyTvAnimator.Mode.Wiggle, 20f, 3.2f);
            Circle("Pivot", slide, c, 18f, Black);

            Body(slide, "Keep both grips held and <b>twist</b> the bars like a real scooter.\n\n" +
                        "Right hand forward = <b>turn left</b>.\nLeft hand forward = <b>turn right</b>.");
            return slide.GetComponent<CanvasGroup>();
        }

        private static CanvasGroup ButtonsSlide(Transform root)
        {
            RectTransform slide = Slide(root, 3, "Go, brake, drift");
            ButtonColumn(slide, -280f, "LEFT CONTROLLER", new[]
            {
                ("TRIGGER", "<b>Go</b> (accelerate)", true),
                ("GRIP", "Hold the bars", false),
                ("MENU", "Pause, switch view", false),
            }, 0f);
            ButtonColumn(slide, 280f, "RIGHT CONTROLLER", new[]
            {
                ("TRIGGER", "<b>Brake</b>, then reverse", true),
                ("GRIP", "Hold the bars", false),
                ("A", "<b>Drift</b>: hold in a turn, let go to boost", true),
            }, 0.5f);
            Label("Click either thumbstick to recenter the bars.  Stopped? Right stick up / down sets your height.",
                slide, new Vector2(0f, -175f), new Vector2(1040f, 40f), poppins, 21f, Grey);
            return slide.GetComponent<CanvasGroup>();
        }

        private static CanvasGroup ThirdPersonSlide(Transform root)
        {
            RectTransform slide = Slide(root, 4, "Third person: steer with the sticks");

            // Two thumbsticks rocking left and right together.
            foreach ((string hand, float x) in new[] { ("L", -400f), ("R", -180f) })
            {
                Circle("Stick Base " + hand, slide, new Vector2(x, 30f), 150f, Sand);
                Image knobImage = Circle("Stick " + hand, slide, new Vector2(x - 35f, 30f), 70f, Black);
                Animate(knobImage.gameObject, LobbyTvAnimator.Mode.Move, 0f, 3.2f, moveOffset: new Vector2(70f, 0f));
                Label(hand, slide, new Vector2(x, -65f), new Vector2(60f, 36f), poppins, 26f, Black);
            }
            Label("left / right = steer", slide, new Vector2(-290f, -110f), new Vector2(400f, 34f), poppins, 22f, Grey);

            (string button, string action, bool key)[] rows =
            {
                ("EITHER STICK", "Steer", true),
                ("LEFT TRIGGER", "<b>Go</b>", true),
                ("RIGHT TRIGGER", "<b>Brake</b>, then reverse", false),
                ("GRIP, A or X", "<b>Drift</b>, let go to boost", false),
            };
            for (int i = 0; i < rows.Length; i++)
                ButtonRow(slide, new Vector2(40f, 110f - i * 62f), 200f, rows[i].button, rows[i].action, rows[i].key, i * 0.2f, 300f);

            Label("The camera rides behind you, so there's no handlebar to hold.",
                slide, new Vector2(0f, -175f), new Vector2(1040f, 40f), poppins, 22f, Grey);
            return slide.GetComponent<CanvasGroup>();
        }

        private static CanvasGroup SwitchSlide(Transform root)
        {
            RectTransform slide = Slide(root, 5, "Switch views anytime");

            ViewCard(slide, new Vector2(-300f, 55f), "FIRST PERSON", "Your own hands on the bars");
            ViewCard(slide, new Vector2(300f, 55f), "THIRD PERSON", "Chase camera, stick steering");
            Image swap = Pill(slide, "MENU  >  VIEW", new Vector2(0f, 55f), new Vector2(210f, 56f), Gold, Black);
            Animate(swap.gameObject, LobbyTvAnimator.Mode.Pulse, 0.08f, 1.6f);

            Label("In a race, press <b>MENU</b> on the left controller, then pick <b>View</b>. Your choice is remembered.",
                slide, new Vector2(0f, -85f), new Vector2(1040f, 70f), poppins, 26f, Black);
            Label("No headset?  W / S go and brake,  A / D steer,  Space drift,  T switch view,  R recenter",
                slide, new Vector2(0f, -170f), new Vector2(1040f, 40f), poppins, 21f, Grey);
            return slide.GetComponent<CanvasGroup>();
        }

        // A controller lying on its side: black body with a ring at the outer end, a gold trigger
        // underneath and a GRIP tag. It glides from start by travel and back.
        private static void Controller(Transform parent, string hand, Vector2 start, Vector2 travel, float side, float phase)
        {
            RectTransform group = Node("Controller " + hand, parent, start, new Vector2(220f, 120f));
            Circle("Ring", group, new Vector2(side * 70f, 0f), 54f, Black);
            Circle("Ring Hole", group, new Vector2(side * 70f, 0f), 32f, Cream);
            Pill(group, hand, Vector2.zero, new Vector2(110f, 44f), Black, Color.white);
            Box("Trigger", group, new Vector2(0f, -27f), new Vector2(40f, 12f), Gold, true);
            Image tag = Pill(group, "GRIP", new Vector2(0f, -62f), new Vector2(90f, 30f), Gold, Black, 18f);
            Animate(tag.gameObject, LobbyTvAnimator.Mode.Blink, 0f, 1.6f, phase, Color.white);
            Animate(group.gameObject, LobbyTvAnimator.Mode.Move, 0f, 4f, phase, moveOffset: travel);
        }

        private static void ButtonColumn(Transform parent, float x, string title, (string button, string action, bool key)[] rows, float phase)
        {
            Box(title, parent, new Vector2(x, 130f), new Vector2(520f, 44f), Black, true);
            Label(title, parent, new Vector2(x, 130f), new Vector2(490f, 40f), poppins, 22f, Gold, TextAlignmentOptions.Left);
            for (int i = 0; i < rows.Length; i++)
                ButtonRow(parent, new Vector2(x - 260f, 70f - i * 62f), 140f, rows[i].button, rows[i].action, rows[i].key, phase + i * 0.15f);
        }

        // A button pill (gold for the key ones, sand otherwise, taking turns lighting up) and what it does.
        private static void ButtonRow(Transform parent, Vector2 left, float pillWidth, string button, string action, bool key, float phase, float textWidth = 360f)
        {
            Image pill = Pill(parent, button, left + new Vector2(pillWidth / 2f, 0f), new Vector2(pillWidth, 44f), key ? Gold : Sand, Black, 20f);
            Animate(pill.gameObject, LobbyTvAnimator.Mode.Blink, 0f, 2.4f, phase, key ? Color.white : Gold);
            Label(action, parent, left + new Vector2(pillWidth + 16f + textWidth / 2f, 0f), new Vector2(textWidth, 50f), poppins, 23f, Black, TextAlignmentOptions.Left);
        }

        private static void ViewCard(Transform parent, Vector2 position, string title, string line)
        {
            Box(title + " Card", parent, position, new Vector2(380f, 150f), Color.white, true);
            Box(title + " Bar", parent, position + new Vector2(0f, 50f), new Vector2(380f, 50f), Black, true);
            Label(title, parent, position + new Vector2(0f, 50f), new Vector2(360f, 46f), anton, 30f, Gold);
            Label(line, parent, position + new Vector2(0f, -20f), new Vector2(350f, 70f), poppins, 24f, Black);
        }

        // The explanation on the right half of a slide.
        private static void Body(Transform slide, string text)
        {
            Label(text, slide, new Vector2(280f, -10f), new Vector2(500f, 330f), poppins, 29f, Black, TextAlignmentOptions.Left);
        }

        // ---------------------------------------------------------------- product TVs

        private static void BuildProductScreen(Transform root, Vector2 size, RenderTexture texture,
            List<RawImage> screens, List<TMP_Text> titles, List<TMP_Text> subtitles, List<CanvasGroup> captions)
        {
            RawImage picture = Fill("Studio Feed", root).gameObject.AddComponent<RawImage>();
            picture.texture = texture;
            picture.raycastTarget = false;
            screens.Add(picture);

            Texture2D logo = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/tv_logo_wordmark.png");
            if (logo)
            {
                RawImage logoImage = Node("Logo", root, new Vector2(-size.x / 2f + 170f, size.y / 2f - 95f), new Vector2(300f, 154f)).gameObject.AddComponent<RawImage>();
                logoImage.texture = logo;
                logoImage.raycastTarget = false;
            }
            Image badge = Pill(root, "NOW RACING", new Vector2(size.x / 2f - 125f, size.y / 2f - 50f), new Vector2(190f, 44f), Gold, Black, 22f);
            Animate(badge.gameObject, LobbyTvAnimator.Mode.Pulse, 0.06f, 2f);

            // Lower third: gold accent bar, big title, one line under it.
            RectTransform caption = Node("Caption", root, new Vector2(-size.x / 2f + 400f, -size.y / 2f + 105f), new Vector2(760f, 150f));
            captions.Add(caption.gameObject.AddComponent<CanvasGroup>());
            Box("Shade", caption, Vector2.zero, new Vector2(760f, 150f), new Color(0f, 0f, 0f, 0.45f), true);
            Box("Accent", caption, new Vector2(-370f, 0f), new Vector2(10f, 118f), Gold);
            titles.Add(Label("MEET THE LEMON", caption, new Vector2(15f, 28f), new Vector2(720f, 80f), lucky, 58f, Color.white, TextAlignmentOptions.Left));
            subtitles.Add(Label("The official ride of Commodore Circuit", caption, new Vector2(15f, -38f), new Vector2(720f, 44f), poppins, 26f, Gold, TextAlignmentOptions.Left));
        }

        // ---------------------------------------------------------------- studio

        private static LobbyTvStudio BuildStudio(RenderTexture texture, out string note)
        {
            Transform root = new GameObject(StudioName).transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Lobby TVs");
            root.position = StudioPosition;

            Material floor = Mat("StudioFloor", Hex("0B0B0D"), 0.92f);
            Material podium = Mat("StudioPodium", Black, 0.85f);
            Material glow = Mat("StudioGlow", Gold, 0.5f, 1.6f);
            Material softbox = Mat("StudioSoftbox", Color.white, 0f, 2.2f);

            Shape(PrimitiveType.Cylinder, "Floor", root, new Vector3(0f, -0.01f, 0f), new Vector3(14f, 0.01f, 14f), floor);
            Shape(PrimitiveType.Cylinder, "Podium", root, new Vector3(0f, 0.08f, 0f), new Vector3(1.9f, 0.08f, 1.9f), podium);
            Shape(PrimitiveType.Cylinder, "Podium Glow", root, new Vector3(0f, 0.13f, 0f), new Vector3(1.96f, 0.012f, 1.96f), glow);

            // A curved wall of three panels behind the podium with a gold glow in the middle.
            Material backdrop = BackdropMaterial();
            for (int i = -1; i <= 1; i++)
            {
                Transform panel = Shape(PrimitiveType.Quad, "Backdrop", root, Vector3.zero, new Vector3(9f, 8f, 1f), backdrop).transform;
                Quaternion turn = Quaternion.Euler(0f, i * 40f, 0f);
                panel.localPosition = turn * new Vector3(0f, 2.5f, 7f);
                panel.localRotation = turn;
            }

            // Softboxes: the glossy paint and floor reflect these (through the baked reflection probe).
            Shape(PrimitiveType.Cube, "Softbox Left", root, new Vector3(-2.8f, 2.2f, -0.8f), new Vector3(0.08f, 1.6f, 2.4f), softbox);
            Shape(PrimitiveType.Cube, "Softbox Right", root, new Vector3(2.8f, 2.2f, -0.8f), new Vector3(0.08f, 1.6f, 2.4f), softbox);
            Shape(PrimitiveType.Cube, "Softbox Top", root, new Vector3(0f, 3.6f, 0f), new Vector3(2.4f, 0.08f, 1.2f), softbox);

            Transform turntable = Child(root, "Turntable");
            turntable.localPosition = new Vector3(0f, 0.16f, 0f);
            GameObject scooter = CopyRaceScooter(turntable, out string source);
            note = scooter ? $"Scooter copied from {source}." : "No Lemon scooter found in the race scenes, so the podium is empty.";

            Transform focus = Child(root, "Focus");
            focus.localPosition = new Vector3(0f, 0.16f, 0f);

            // Realtime lights, so the spinning scooter catches moving highlights. Their range keeps them in the studio.
            StudioLight(root, "Key Light", LightType.Spot, new Vector3(-2.2f, 3f, -2.6f), Hex("FFF1DD"), 28f);
            StudioLight(root, "Rim Light", LightType.Spot, new Vector3(2.4f, 2.4f, 2.6f), Gold, 40f);
            StudioLight(root, "Fill Light", LightType.Point, new Vector3(2.2f, 1.2f, -2.4f), Hex("DDE8FF"), 3f);

            Transform probeTransform = Child(root, "Reflection Probe");
            probeTransform.localPosition = new Vector3(0f, 1f, 0f);
            ReflectionProbe probe = probeTransform.gameObject.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = new Vector3(14f, 8f, 14f);
            probe.importance = 10;
            probe.resolution = 128;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Hex("0D0D10");

            Camera cam = new GameObject("Studio Camera").AddComponent<Camera>();
            cam.transform.SetParent(root, false);
            cam.transform.localPosition = new Vector3(0f, 1.1f, -3.6f);
            cam.targetTexture = texture;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("0D0D10");
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 25f;
            cam.depth = -10f;
            cam.allowHDR = false;
            cam.useOcclusionCulling = false;
            cam.stereoTargetEye = StereoTargetEyeMask.None;   // a flat camera, never the headset
            UniversalAdditionalCameraData cameraData = cam.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = false;

            // Lit by its own lights and the sky ambient, not the classroom's light probes 100 m up.
            // Only the reflection probe bake sees the props; they take no lightmap.
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.lightProbeUsage = LightProbeUsage.Off;
                r.shadowCastingMode = ShadowCastingMode.Off;
                if (!r.transform.IsChildOf(turntable))
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ReflectionProbeStatic);
            }

            LobbyTvStudio studio = root.gameObject.AddComponent<LobbyTvStudio>();
            studio.turntable = turntable;
            studio.studioCamera = cam;
            studio.focus = focus;
            studio.shots = new[]
            {
                new LobbyTvStudio.Shot { distance = 3.6f, dolly = 0.5f, height = 1.1f, lookHeight = 0.55f, yaw = 0f, drift = 12f, fieldOfView = 30f,
                    title = "MEET THE LEMON", subtitle = "The official ride of Commodore Circuit" },
                new LobbyTvStudio.Shot { distance = 2.4f, dolly = 0.4f, height = 0.25f, lookHeight = 0.6f, yaw = 25f, drift = -15f, fieldOfView = 34f,
                    title = "BUILT FOR SPEED", subtitle = "Twist the bars to steer, like a real scooter" },
                new LobbyTvStudio.Shot { distance = 3.0f, dolly = 0.6f, height = 2.2f, lookHeight = 0.4f, yaw = -30f, drift = 15f, fieldOfView = 28f,
                    title = "DRIFT. BOOST. WIN.", subtitle = "Hold drift through a turn, let go for a boost" },
                new LobbyTvStudio.Shot { distance = 1.7f, dolly = 0.3f, height = 1.0f, lookHeight = 0.85f, yaw = 10f, drift = 10f, fieldOfView = 26f,
                    title = "RACE YOUR FRIENDS", subtitle = "Across campus, first to the finish wins" },
            };
            return studio;
        }

        private static void StudioLight(Transform root, string name, LightType type, Vector3 position, Color color, float intensity)
        {
            Transform t = Child(root, name);
            t.localPosition = position;
            t.LookAt(root.TransformPoint(new Vector3(0f, 0.6f, 0f)));
            Light light = t.gameObject.AddComponent<Light>();
            light.type = type;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            light.color = color;
            light.intensity = intensity;
            light.range = 8f;
            light.spotAngle = 50f;
            light.shadows = LightShadows.None;
        }

        // Copies the visible parts of the Lemon scooter from a race scene (opened in the background
        // if needed), the same way RemoteRacerVisual does at runtime: plain meshes, no scripts or colliders.
        private static GameObject CopyRaceScooter(Transform parent, out string source)
        {
            foreach (string path in RaceScenes)
            {
                if (!File.Exists(path)) continue;
                Scene race = SceneManager.GetSceneByPath(path);
                bool wasOpen = race.isLoaded;
                if (!wasOpen) race = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    ScooterController scooter = FindLemonScooter(race);
                    if (!scooter) continue;
                    source = Path.GetFileNameWithoutExtension(path);
                    return CopyModel(scooter.transform, parent);
                }
                finally
                {
                    if (!wasOpen) EditorSceneManager.CloseScene(race, true);
                }
            }
            source = null;
            return null;
        }

        private static ScooterController FindLemonScooter(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (ScooterController scooter in root.GetComponentsInChildren<ScooterController>(true))
                    foreach (Transform t in scooter.GetComponentsInChildren<Transform>(true))
                        if (t.name == "LemonScooterModel") return scooter;
            return null;
        }

        private static GameObject CopyModel(Transform scooter, Transform parent)
        {
            var model = new GameObject("Lemon Scooter").transform;
            model.SetParent(parent, false);
            Matrix4x4 toScooter = scooter.worldToLocalMatrix;

            foreach (MeshRenderer source in scooter.GetComponentsInChildren<MeshRenderer>())
            {
                if (!source.enabled || IsNotScooter(source.transform, scooter)) continue;
                MeshFilter filter = source.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;

                Matrix4x4 m = toScooter * source.transform.localToWorldMatrix;
                var part = new GameObject(source.name).transform;
                part.SetParent(model, false);
                part.localPosition = m.GetColumn(3);
                part.localRotation = m.rotation;
                part.localScale = m.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = Keep(filter.sharedMesh);
                Material[] materials = source.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = Keep(materials[i]);
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = materials;
            }

            // Stand it in the middle of the podium.
            Bounds bounds = new Bounds();
            bool first = true;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                if (first) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                first = false;
            }
            if (!first)
            {
                Vector3 offset = parent.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                model.position += offset;
            }
            return model.gameObject;
        }

        // Rider rig, camera, HUD, VR handlebar and effects: not part of the scooter you'd see in a showroom.
        private static bool IsNotScooter(Transform t, Transform scooter)
        {
            for (; t && t != scooter; t = t.parent)
            {
                if (t.GetComponent<Camera>() || t.GetComponent<Canvas>() || t.GetComponent<ScooterHandlebar>() ||
                    t.GetComponent<ScooterShieldBubble>() || t.GetComponent<ScooterBoostEffects>()) return true;
                if (t.name == "VRRig" || t.name.EndsWith("HandAnchor") || t.name == "Third Person Rider") return true;
            }
            return false;
        }

        // Assets are shared as they are; anything that only lives in the race scene is copied into the lobby.
        private static T Keep<T>(T obj) where T : Object => !obj || AssetDatabase.Contains(obj) ? obj : Object.Instantiate(obj);

        // ---------------------------------------------------------------- countdown

        // "GAME STARTING IN" / 3 / 2 / 1 / GO! between the emblem's checkered flags, over everything else on the TV.
        private static void BuildCountdown(RectTransform display, Vector2 size, CanvasGroup content, Material numberMaterial)
        {
            RectTransform panel = Fill("Countdown", display);
            CanvasGroup group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            Fill("Background", panel).gameObject.AddComponent<Image>().color = EmblemNavy;

            float h = size.y * 0.88f;
            Texture2D left = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/tv_countdown_flags_left.png");
            Texture2D right = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/tv_countdown_flags_right.png");
            float leftWidth = left ? h * left.width / left.height : 0f;
            float rightWidth = right ? h * right.width / right.height : 0f;
            if (left)
                Node("Flags Left", panel, new Vector2(-size.x / 2f + leftWidth / 2f - 20f, 0f), new Vector2(leftWidth, h)).gameObject.AddComponent<RawImage>().texture = left;
            if (right)
                Node("Flags Right", panel, new Vector2(size.x / 2f - rightWidth / 2f + 20f, 0f), new Vector2(rightWidth, h)).gameObject.AddComponent<RawImage>().texture = right;

            float middle = size.x - leftWidth - rightWidth + 80f;
            TextMeshProUGUI headline = Label(LobbyTvCountdown.Heading.Replace("STARTING IN", "STARTING\nIN"), panel, Vector2.zero,
                new Vector2(middle, size.y * 0.8f), lucky, 110f, Color.white);
            headline.fontSharedMaterial = numberMaterial;
            headline.lineSpacing = -20f;
            TextMeshProUGUI number = Label("3", panel, new Vector2(0f, -10f), new Vector2(middle, size.y), lucky, 430f, Color.white);
            number.fontSharedMaterial = numberMaterial;

            Image flash = Fill("Flash", panel).gameObject.AddComponent<Image>();
            flash.color = new Color(1f, 1f, 1f, 0f);
            flash.raycastTarget = false;

            LobbyTvCountdown countdown = panel.gameObject.AddComponent<LobbyTvCountdown>();
            countdown.content = content;
            countdown.panel = group;
            countdown.headline = headline;
            countdown.number = number;
            countdown.flash = flash;
            countdown.goColor = Gold;
            countdown.tickClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/Button.wav");
            countdown.goClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/Boost.wav");
        }

        // Luckiest Guy like the emblem's numbers: white face, thick gold outline, hard black drop shadow.
        private static Material CountdownMaterial()
        {
            if (!lucky) return null;
            string path = ArtFolder + "/LuckiestGuy TV Countdown.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(lucky.material);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = lucky.material.shader;
            mat.SetTexture("_MainTex", lucky.material.GetTexture("_MainTex"));
            mat.EnableKeyword("OUTLINE_ON");
            mat.SetFloat("_OutlineWidth", 0.22f);
            mat.SetColor("_OutlineColor", Gold);
            mat.SetFloat("_FaceDilate", 0.08f);
            mat.EnableKeyword("UNDERLAY_ON");
            mat.SetColor("_UnderlayColor", Color.black);
            mat.SetFloat("_UnderlayOffsetX", 0.6f);
            mat.SetFloat("_UnderlayOffsetY", -0.6f);
            mat.SetFloat("_UnderlayDilate", 0.6f);
            mat.SetFloat("_UnderlaySoftness", 0.05f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------------- assets

        private static void LoadUiAssets()
        {
            anton = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFolder + "/Anton-Regular SDF.asset");
            lucky = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFolder + "/LuckiestGuy-Regular SDF.asset");
            poppins = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFolder + "/Poppins-SemiBold SDF.asset");
            TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
            if (!anton) anton = fallback;
            if (!lucky) lucky = fallback;
            if (!poppins) poppins = fallback;

            rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            foreach (string name in new[] { "tv_logo_wordmark.png", "tv_countdown_flags_left.png", "tv_countdown_flags_right.png" })
            {
                var importer = AssetImporter.GetAtPath($"{ArtFolder}/{name}") as TextureImporter;
                if (!importer || (importer.alphaIsTransparency && importer.npotScale == TextureImporterNPOTScale.None)) continue;
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
        }

        // One texture shared by the camera and both hanging TVs. 16:9 at a size Quest renders cheaply.
        private static RenderTexture StudioTexture()
        {
            var texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(RenderTexturePath);
            if (texture) return texture;
            texture = new RenderTexture(768, 432, 24) { name = "TV Studio", antiAliasing = 1 };   // MSAA here costs a lot on Quest
            AssetDatabase.CreateAsset(texture, RenderTexturePath);
            return texture;
        }

        // Dark navy fading to a warm gold glow in the middle, saved once as a texture on an unlit material.
        private static Material BackdropMaterial()
        {
            string texturePath = ArtFolder + "/tv_studio_backdrop.png";
            if (!File.Exists(texturePath))
            {
                const int size = 256;
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                Color edge = Hex("0D0D10"), centre = Color.Lerp(EmblemNavy, Gold, 0.38f);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - size / 2f) / (size / 2f), dy = (y - size * 0.42f) / (size / 2f);
                        float k = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx * 0.7f + dy * dy * 1.4f));
                        tex.SetPixel(x, y, Color.Lerp(edge, centre, k * k));
                    }
                File.WriteAllBytes(texturePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texturePath);
            }

            string path = $"{MaterialFolder}/StudioBackdrop.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            mat.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // URP Lit, made once and reused after that, so tweaks in the editor are kept.
        private static Material Mat(string name, Color color, float smoothness, float emission = 0f)
        {
            if (Materials.TryGetValue(name, out Material cached)) return cached;
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission > 0f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", color * emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                AssetDatabase.CreateAsset(mat, path);
            }
            Materials[name] = mat;
            return mat;
        }

        // ---------------------------------------------------------------- UI helpers (px, from the canvas centre)

        private static RectTransform Node(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static RectTransform Fill(string name, Transform parent)
        {
            RectTransform rect = Node(name, parent, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            return rect;
        }

        private static Image Box(string name, Transform parent, Vector2 position, Vector2 size, Color color, bool round = false)
        {
            Image image = Node(name, parent, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (round && rounded)
            {
                image.sprite = rounded;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 0.4f;
            }
            return image;
        }

        private static Image Circle(string name, Transform parent, Vector2 position, float diameter, Color color)
        {
            Image image = Node(name, parent, position, new Vector2(diameter, diameter)).gameObject.AddComponent<Image>();
            image.sprite = knob;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // Rounded label: the box carries the animation, the text rides along as its child.
        private static Image Pill(Transform parent, string text, Vector2 position, Vector2 size, Color fill, Color textColor, float fontSize = 24f)
        {
            Image pill = Box(text, parent, position, size, fill, true);
            Label(text, pill.transform, Vector2.zero, size, poppins, fontSize, textColor);
            return pill;
        }

        private static TextMeshProUGUI Label(string text, Transform parent, Vector2 position, Vector2 size, TMP_FontAsset font, float fontSize, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            TextMeshProUGUI label = Node("Text " + text.Split('\n')[0], parent, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * 0.5f;
            label.fontSizeMax = fontSize;
            return label;
        }

        private static void Animate(GameObject target, LobbyTvAnimator.Mode mode, float amount, float period, float phase = 0f,
            Color? blinkColor = null, Vector2 moveOffset = default)
        {
            LobbyTvAnimator animator = target.AddComponent<LobbyTvAnimator>();
            animator.mode = mode;
            animator.amount = amount;
            animator.period = period;
            animator.phase = phase;
            if (blinkColor.HasValue) animator.blinkColor = blinkColor.Value;
            animator.moveOffset = moveOffset;
        }

        // ---------------------------------------------------------------- scene helpers

        private static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out Color c) ? c : Color.magenta;

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
