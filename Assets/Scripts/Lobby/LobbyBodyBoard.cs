using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CommodoreCircuit.Characters
{
    /// <summary>
    /// The long whiteboard on the lobby's left wall: "YOUR BODY". A spinning picture of your character with
    /// - / + buttons for height and weight and a RESET button. The result is saved by <see cref="BodySettings"/>,
    /// sent to the other players by FusionNetworkPlayer, and scales your own view of the lobby (LobbyBodyScale).
    ///
    /// In the race your size shows on your rider, and weight also changes handling and bumps.
    ///
    /// It builds itself when the Lobby scene loads, like the picker board on the back wall.
    /// </summary>
    public class LobbyBodyBoard : MonoBehaviour
    {
        private const string RootName = "Body Board";
        private const float PixelsToMetres = 0.002f;

        private Canvas canvas;
        private TMP_Text heightText, weightText;
        private Camera studioCamera;
        private RenderTexture texture;
        private Transform studio, spin, headTarget;
        private CharacterModel model;

        // ------------------------------------------------------------------ start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (scene, mode) => TryBuild();
            TryBuild();
        }

        private static void TryBuild()
        {
            // The long whiteboard on the left wall (the short one by the door holds the name board).
            Transform best = null;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Whiteboard" || !t.parent || t.parent.name != "Left Wall" || !t.Find("Surface")) continue;
                if (t.Find(RootName)) return;                       // already built
                if (t.Find("Name Whiteboard")) continue;            // the name board is on this one
                if (!best || t.Find("Surface").localScale.x > best.Find("Surface").localScale.x) best = t;
            }
            if (!best) return;

            Vector3 size = best.Find("Surface").localScale;
            var root = new GameObject(RootName);
            root.transform.SetParent(best, false);
            root.AddComponent<LobbyBodyBoard>().Build(size.x, size.y);
        }

        // ------------------------------------------------------------------ layout

        private void Build(float boardWidth, float boardHeight)
        {
            float pxW = (boardWidth - 0.1f) / PixelsToMetres;
            float pxH = (boardHeight - 0.1f) / PixelsToMetres;
            TMP_FontAsset chalk = LobbyPickerBoard.FindChalkFont();

            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.045f);
            canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasGo.transform;
            rect.sizeDelta = new Vector2(pxW, pxH);
            rect.localScale = Vector3.one * PixelsToMetres;
            canvasGo.AddComponent<GraphicRaycaster>();
            canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();

            LobbyPickerBoard.Label("Title", rect, "YOUR BODY", new Vector2(0f, pxH / 2f - 48f), new Vector2(900f, 70f), 44f, chalk, 3f);
            LobbyPickerBoard.Label("Note", rect, "Heavier: you shove others harder, but steer and speed up slower.",
                new Vector2(0f, -pxH / 2f + 34f), new Vector2(1500f, 40f), 26f, chalk, 0f);

            BuildPicture(rect, new Vector2(-620f, -10f));

            // Two rows: label, minus, value, plus.
            float labelX = -160f, minusX = 70f, valueX = 250f, plusX = 430f;
            BuildRow(rect, chalk, "HEIGHT", 85f, labelX, minusX, valueX, plusX, -BodySettings.Step, BodySettings.Step, true);
            BuildRow(rect, chalk, "WEIGHT", -70f, labelX, minusX, valueX, plusX, -BodySettings.Step, BodySettings.Step, false);

            LobbyPickerBoard.ArrowButton("Reset", rect, "RESET", new Vector2(790f, 8f), BodySettings.Reset, new Vector2(240f, 120f), 46f);

            BodySettings.Changed += Refresh;
            CharacterSelection.Changed += RefreshModel;
            Refresh();
        }

        private void BuildRow(RectTransform rect, TMP_FontAsset chalk, string title, float y, float labelX, float minusX, float valueX, float plusX,
            float minusStep, float plusStep, bool isHeight)
        {
            LobbyPickerBoard.Label("Label " + title, rect, title, new Vector2(labelX, y), new Vector2(300f, 70f), 50f, chalk, 3f);
            var tile = new Vector2(110f, 110f);
            LobbyPickerBoard.ArrowButton("Less " + title, rect, "-", new Vector2(minusX, y),
                () => Nudge(isHeight, minusStep), tile, 90f);
            TMP_Text value = LobbyPickerBoard.Label("Value " + title, rect, "", new Vector2(valueX, y), new Vector2(220f, 80f), 58f, chalk, 2f);
            LobbyPickerBoard.ArrowButton("More " + title, rect, "+", new Vector2(plusX, y),
                () => Nudge(isHeight, plusStep), tile, 90f);
            if (isHeight) heightText = value; else weightText = value;
        }

        private static void Nudge(bool isHeight, float delta)
        {
            if (isHeight) BodySettings.SetHeight(BodySettings.Height + delta);
            else BodySettings.SetWeight(BodySettings.Weight + delta);
        }

        // The picture is a hidden camera far below the floor filming a slowly spinning copy of your character,
        // shown in a gold frame (the same trick the picker board uses).
        private void BuildPicture(RectTransform canvasRect, Vector2 centre)
        {
            var frameSize = new Vector2(280f, 400f);
            var frame = new GameObject("Picture Frame", typeof(RectTransform)) { layer = canvasRect.gameObject.layer };
            frame.transform.SetParent(canvasRect, false);
            var frameRect = (RectTransform)frame.transform;
            frameRect.anchorMin = frameRect.anchorMax = frameRect.pivot = new Vector2(0.5f, 0.5f);
            frameRect.anchoredPosition = centre;
            frameRect.sizeDelta = frameSize + new Vector2(14f, 14f);
            var frameImage = frame.AddComponent<Image>();
            frameImage.color = LobbyPickerBoard.Gold;
            frameImage.raycastTarget = false;

            texture = new RenderTexture(350, 500, 16) { name = "Body Board Picture", antiAliasing = 1 };
            texture.Create();
            var picture = new GameObject("Picture", typeof(RectTransform)) { layer = canvasRect.gameObject.layer };
            picture.transform.SetParent(frameRect, false);
            var pictureRect = (RectTransform)picture.transform;
            pictureRect.anchorMin = pictureRect.anchorMax = pictureRect.pivot = new Vector2(0.5f, 0.5f);
            pictureRect.anchoredPosition = Vector2.zero;
            pictureRect.sizeDelta = frameSize;
            var raw = picture.AddComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;

            studio = new GameObject("Body Studio").transform;
            SceneManager.MoveGameObjectToScene(studio.gameObject, gameObject.scene);
            studio.SetPositionAndRotation(new Vector3(180f, -500f, 0f), Quaternion.identity);

            spin = new GameObject("Spin").transform;
            spin.SetParent(studio, false);
            headTarget = new GameObject("Head").transform;
            headTarget.SetParent(spin, false);
            BuildModel();

            var camGo = new GameObject("Body Camera");
            camGo.transform.SetParent(studio, false);
            camGo.transform.localPosition = new Vector3(0f, 0.95f, 5.8f);
            camGo.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            studioCamera = camGo.AddComponent<Camera>();
            studioCamera.clearFlags = CameraClearFlags.SolidColor;
            studioCamera.backgroundColor = new Color(0.96f, 0.93f, 0.85f);
            studioCamera.fieldOfView = 30f;
            studioCamera.nearClipPlane = 0.3f;
            studioCamera.farClipPlane = 14f;
            studioCamera.targetTexture = texture;
            studioCamera.allowMSAA = false;
            studioCamera.allowHDR = false;
            studioCamera.depth = -20f;
            studioCamera.enabled = false;
        }

        private void BuildModel()
        {
            if (model) Destroy(model.gameObject);
            model = CharacterModel.CreateStanding(spin, CharacterSelection.Index, headTarget, studio);
        }

        private void RefreshModel()
        {
            if (model) model.Apply(CharacterSelection.Index);
        }

        private void Refresh()
        {
            float height = BodySettings.Height, weight = BodySettings.Weight;
            if (heightText) heightText.text = BodySettings.ToPercent(height) + "%";
            if (weightText) weightText.text = BodySettings.ToPercent(weight) + "%";
            if (headTarget) headTarget.localPosition = new Vector3(0f, 1.6f * height, 0f);   // standing eye height
            if (model) model.SetBody(height, weight);
        }

        private void OnDestroy()
        {
            BodySettings.Changed -= Refresh;
            CharacterSelection.Changed -= RefreshModel;
            if (studio) Destroy(studio.gameObject);
            if (texture) { texture.Release(); Destroy(texture); }
        }

        private void Start()
        {
            if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;
        }

        private void Update()
        {
            Camera eyes = Camera.main;
            bool near = eyes && (eyes.transform.position - transform.position).sqrMagnitude < 36f;
            if (spin) spin.Rotate(0f, 30f * Time.deltaTime, 0f, Space.Self);
            if (studioCamera) studioCamera.enabled = near;
            if (canvas && !canvas.worldCamera && eyes) canvas.worldCamera = eyes;
        }
    }
}
