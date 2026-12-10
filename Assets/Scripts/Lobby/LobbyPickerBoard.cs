using System;
using System.Collections.Generic;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// The back-wall whiteboard in the lobby: "WHAT ARE YOU WEARING" (the four campus-life characters) on
    /// the left and "PICK YOUR RIDE" (the scooter paint jobs) on the right. Each side shows a slowly
    /// spinning picture with an arrow either side to flip through the choices.
    ///
    /// It builds itself at runtime when the Lobby scene loads, so nothing has to be hand-placed in the
    /// scene. Choices are saved by <see cref="CharacterSelection"/> / <see cref="ScooterSkins"/> and sent
    /// to the other players by NetworkRacer.
    /// </summary>
    public class LobbyPickerBoard : MonoBehaviour
    {
        private const string RootName = "Picker Board";
        private const float PixelsToMetres = 0.002f;   // 1 canvas unit = 2 mm

        internal static readonly Color Ink = new Color(0.1f, 0.12f, 0.22f);
        internal static readonly Color Gold = new Color32(0xCF, 0xAE, 0x70, 0xFF);

        // One half of the board: a title, a picture, arrows, a name and a tagline.
        private class Panel
        {
            public string Title;
            public string[] Names, Taglines;
            public int Count;
            public Func<int> Get;
            public Action<int> Step;
            public Action<Action> Subscribe, Unsubscribe;
            public Vector2 FrameSize, TextureSize;
            public Vector3 StudioPosition, CameraLocal;
            public float SpinSpeed;
            // Puts the preview into 'spin' and returns the function that shows a given choice.
            public Func<Transform, Action<int>> BuildPreview;

            public Transform Spin;
            public Camera Camera;
            public RenderTexture Texture;
            public Transform Studio;
            public Action<int> Show;
            public Action Refresh;
            public TMP_Text NameText, TaglineText, CounterText;
        }

        private readonly List<Panel> panels = new List<Panel>();
        private Canvas canvas;

        // ------------------------------------------------------------------ start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryBuild();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryBuild();

        private static void TryBuild()
        {
            // Only the classroom lobby has these whiteboards (the controller itself is spawned by the
            // network, so it can't be used to tell which scene this is).
            Transform best = null;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Whiteboard" || !t.parent || t.parent.name == "Furniture" || !t.Find("Surface")) continue;
                if (t.Find(RootName)) return;                                    // already built
                bool backWall = t.parent.name == "Back Wall";
                bool bestIsBack = best && best.parent.name == "Back Wall";
                if (!best || (backWall && !bestIsBack) ||
                    (backWall == bestIsBack && t.Find("Surface").localScale.x > best.Find("Surface").localScale.x))
                    best = t;
            }
            if (!best) return;

            Vector3 size = best.Find("Surface").localScale;
            var root = new GameObject(RootName);
            root.transform.SetParent(best, false);
            root.AddComponent<LobbyPickerBoard>().Build(size.x, size.y);
        }

        // ------------------------------------------------------------------ layout

        private void Build(float boardWidth, float boardHeight)
        {
            // Local -Z is out into the room on a wall whiteboard; the canvas reads correctly from there.
            float pxW = (boardWidth - 0.1f) / PixelsToMetres;
            float pxH = (boardHeight - 0.1f) / PixelsToMetres;
            TMP_FontAsset chalk = FindChalkFont();

            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.045f);
            canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasGo.transform;
            rect.sizeDelta = new Vector2(pxW, pxH);
            rect.localScale = Vector3.one * PixelsToMetres;
            canvasGo.AddComponent<GraphicRaycaster>();              // mouse
            canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>(); // XR pokes and rays

            panels.Add(new Panel
            {
                Title = "WHAT ARE YOU WEARING",
                Names = CharacterSelection.Names,
                Taglines = CharacterSelection.Taglines,
                Count = CharacterSelection.PlayableCount,
                Get = () => CharacterSelection.Index,
                Step = CharacterSelection.Step,
                Subscribe = a => CharacterSelection.Changed += a,
                Unsubscribe = a => CharacterSelection.Changed -= a,
                FrameSize = new Vector2(260f, 300f),
                TextureSize = new Vector2(400f, 462f),
                StudioPosition = new Vector3(60f, -500f, 0f),
                CameraLocal = new Vector3(0f, 0.93f, 5.2f),
                SpinSpeed = 35f,
                BuildPreview = spin =>
                {
                    spin.localRotation = Quaternion.Euler(0f, 180f, 0f);   // start facing the camera
                    var model = CharacterModel.Create(spin, CharacterSelection.Index, null, new Vector3(0f, 1.7f, 0f));
                    return model.Apply;
                },
            });

            panels.Add(new Panel
            {
                Title = "PICK YOUR RIDE",
                Names = ScooterSkins.Names,
                Taglines = ScooterSkins.Taglines,
                Count = ScooterSkins.Count,
                Get = () => ScooterSkins.Index,
                Step = ScooterSkins.Step,
                Subscribe = a => ScooterSkins.Changed += a,
                Unsubscribe = a => ScooterSkins.Changed -= a,
                FrameSize = new Vector2(360f, 280f),
                TextureSize = new Vector2(512f, 398f),
                StudioPosition = new Vector3(120f, -500f, 0f),
                CameraLocal = new Vector3(0f, 0.58f, 3.4f),
                SpinSpeed = 30f,
                BuildPreview = spin =>
                {
                    spin.localRotation = Quaternion.Euler(0f, 35f, 0f);    // three-quarter view
                    var go = new GameObject("Scooter Preview");
                    go.transform.SetParent(spin, false);
                    go.transform.localPosition = new Vector3(0f, 0f, -0.06f);   // spin on the scooter's middle
                    var filter = go.AddComponent<MeshFilter>();
                    go.AddComponent<MeshRenderer>().sharedMaterial = CharacterModel.Shared();
                    return i =>
                    {
                        if (filter.sharedMesh) Destroy(filter.sharedMesh);
                        filter.sharedMesh = ScooterPreview.Build(i);
                    };
                },
            });

            // The divider and the two halves.
            var divider = new GameObject("Divider", typeof(RectTransform)) { layer = rect.gameObject.layer };
            divider.transform.SetParent(rect, false);
            var dr = (RectTransform)divider.transform;
            dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(0.5f, 0.5f);
            dr.anchoredPosition = new Vector2(0f, -10f);
            dr.sizeDelta = new Vector2(3f, pxH - 140f);
            var line = divider.AddComponent<Image>();
            line.color = new Color(Ink.r, Ink.g, Ink.b, 0.35f);
            line.raycastTarget = false;

            float half = pxW / 4f;
            for (int i = 0; i < panels.Count; i++)
                BuildPanel(panels[i], rect, (i == 0 ? -1f : 1f) * half, pxH, chalk);

            foreach (var p in panels) { p.Subscribe(p.Refresh); p.Refresh(); }
        }

        private void BuildPanel(Panel p, RectTransform canvasRect, float cx, float pxH, TMP_FontAsset chalk)
        {
            const float panelW = 600f;
            Label("Title " + p.Title, canvasRect, p.Title, new Vector2(cx, pxH / 2f - 48f), new Vector2(panelW, 70f), 44f, chalk, 3f);
            p.CounterText = Label("Counter", canvasRect, "", new Vector2(cx, pxH / 2f - 92f), new Vector2(panelW, 30f), 22f, chalk, 2f);
            p.NameText = Label("Name", canvasRect, "", new Vector2(cx, -pxH / 2f + 82f), new Vector2(panelW, 60f), 48f, chalk, 3f);
            p.TaglineText = Label("Tagline", canvasRect, "", new Vector2(cx, -pxH / 2f + 40f), new Vector2(panelW, 40f), 26f, chalk, 0f);

            ArrowButton("Previous", canvasRect, "<", new Vector2(cx - 250f, 0f), () => p.Step(-1));
            ArrowButton("Next", canvasRect, ">", new Vector2(cx + 250f, 0f), () => p.Step(1));

            BuildPicture(p, canvasRect, cx);

            p.Refresh = () =>
            {
                int i = p.Get();
                p.Show?.Invoke(i);
                if (p.NameText) p.NameText.text = p.Names[i];
                if (p.TaglineText) p.TaglineText.text = p.Taglines[i];
                if (p.CounterText) p.CounterText.text = (i + 1) + " / " + p.Count;
            };
        }

        // The picture is drawn onto the board itself: a hidden camera far below the floor films a slowly
        // spinning copy of the model and the result is shown in a gold frame between the arrows.
        private void BuildPicture(Panel p, RectTransform canvasRect, float cx)
        {
            var frame = new GameObject("Picture Frame", typeof(RectTransform)) { layer = canvasRect.gameObject.layer };
            frame.transform.SetParent(canvasRect, false);
            var frameRect = (RectTransform)frame.transform;
            frameRect.anchorMin = frameRect.anchorMax = frameRect.pivot = new Vector2(0.5f, 0.5f);
            frameRect.anchoredPosition = new Vector2(cx, 0f);
            frameRect.sizeDelta = p.FrameSize + new Vector2(14f, 14f);
            var frameImage = frame.AddComponent<Image>();
            frameImage.color = Gold;
            frameImage.raycastTarget = false;

            p.Texture = new RenderTexture((int)p.TextureSize.x, (int)p.TextureSize.y, 16) { name = "Picker " + p.Title, antiAliasing = 1 };
            p.Texture.Create();
            var picture = new GameObject("Picture", typeof(RectTransform)) { layer = canvasRect.gameObject.layer };
            picture.transform.SetParent(frameRect, false);
            var pictureRect = (RectTransform)picture.transform;
            pictureRect.anchorMin = pictureRect.anchorMax = pictureRect.pivot = new Vector2(0.5f, 0.5f);
            pictureRect.anchoredPosition = Vector2.zero;
            pictureRect.sizeDelta = p.FrameSize;
            var raw = picture.AddComponent<RawImage>();
            raw.texture = p.Texture;
            raw.raycastTarget = false;

            // The photo studio: far below the lobby, in the lobby's scene so it goes when the scene does.
            p.Studio = new GameObject("Picker Studio " + p.Title).transform;
            SceneManager.MoveGameObjectToScene(p.Studio.gameObject, gameObject.scene);
            p.Studio.SetPositionAndRotation(p.StudioPosition, Quaternion.identity);

            p.Spin = new GameObject("Spin").transform;
            p.Spin.SetParent(p.Studio, false);
            p.Show = p.BuildPreview(p.Spin);

            var camGo = new GameObject("Picker Camera");
            camGo.transform.SetParent(p.Studio, false);
            camGo.transform.localPosition = p.CameraLocal;
            camGo.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            p.Camera = camGo.AddComponent<Camera>();
            p.Camera.clearFlags = CameraClearFlags.SolidColor;
            p.Camera.backgroundColor = new Color(0.96f, 0.93f, 0.85f);   // warm paper
            p.Camera.fieldOfView = 25f;
            p.Camera.nearClipPlane = 0.3f;
            p.Camera.farClipPlane = 12f;
            p.Camera.targetTexture = p.Texture;
            p.Camera.allowMSAA = false;
            p.Camera.allowHDR = false;
            p.Camera.depth = -20f;
            p.Camera.enabled = false;
        }

        private void OnDestroy()
        {
            foreach (var p in panels)
            {
                p.Unsubscribe?.Invoke(p.Refresh);
                if (p.Studio) Destroy(p.Studio.gameObject);
                if (p.Texture) { p.Texture.Release(); Destroy(p.Texture); }
            }
        }

        private void Start()
        {
            if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;
        }

        private void Update()
        {
            Camera eyes = Camera.main;
            // Only film the pictures while someone is near the board, to save the headset's frame rate.
            bool near = eyes && (eyes.transform.position - transform.position).sqrMagnitude < 36f;
            foreach (var p in panels)
            {
                if (p.Spin) p.Spin.Rotate(0f, p.SpinSpeed * Time.deltaTime, 0f, Space.Self);
                if (p.Camera) p.Camera.enabled = near;
            }
            if (canvas && !canvas.worldCamera && eyes) canvas.worldCamera = eyes;
        }

        // ------------------------------------------------------------------ UI helpers

        internal static TMP_FontAsset FindChalkFont()
        {
            // The lobby chalkboard already uses it, so it's loaded.
            foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (f.name.StartsWith("CabinSketch")) return f;
            return null;
        }

        internal static TMP_Text Label(string name, Transform parent, string text, Vector2 position, Vector2 size, float fontSize, TMP_FontAsset font, float spacing = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font) { t.font = font; t.fontSharedMaterial = font.material; }
            t.text = text;
            t.fontSize = fontSize;
            t.characterSpacing = spacing;
            // The chalk font asset has wrong kerning values baked in (roughly 16 times too strong), which is
            // what pulled pairs like CO, EN and WE on top of each other. Plain letter spacing instead.
#pragma warning disable CS0618
            t.enableKerning = false;
#pragma warning restore CS0618
            t.alignment = TextAlignmentOptions.Center;
            t.color = Ink;
            t.raycastTarget = false;   // labels must not catch the poke meant for a button
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = position;
            r.sizeDelta = size;
            return t;
        }

        internal static void ArrowButton(string name, Transform parent, string glyph, Vector2 position, UnityEngine.Events.UnityAction onClick,
            Vector2? size = null, float glyphSize = 110f)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size ?? new Vector2(90f, 150f);

            var image = go.AddComponent<Image>();
            image.color = Color.white;   // the button's colour block below sets the actual colour

            var button = go.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = new Color(Ink.r, Ink.g, Ink.b, 0.92f);
            colors.highlightedColor = Gold;
            colors.pressedColor = new Color(0.7f, 0.58f, 0.34f, 1f);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(Ink.r, Ink.g, Ink.b, 0.3f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            button.onClick.AddListener(onClick);

            // Default TMP font here: the chalk font may not carry < and >.
            var label = Label("Label", rect, glyph, Vector2.zero, rect.sizeDelta, glyphSize, null);
            label.color = Color.white;
            label.fontStyle = FontStyles.Bold;
        }
    }
}
