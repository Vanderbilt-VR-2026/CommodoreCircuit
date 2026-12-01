using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// Turns the small whiteboard by the front door (left wall, built by ClassroomLobbyBuilder)
    /// into the place players set their name.
    ///
    /// Menu command under CommodoreCircuit:
    ///   - "Set Up Name Whiteboard" - with Lobby Scene:
    ///     1. Builds a "Name Whiteboard" canvas flat on that board (1 canvas unit = 1 cm,
    ///        140 x 120 = the 1.4 m x 1.2 m board): the name being typed, a status line,
    ///        a 1-0 / QWERTY keypad with Del, Space and Save, written in dark marker.
    ///        Every key is wired to NameBoard, so the On Click lists show what each one does.
    ///     2. Adds "Name Warning Text" to the chalkboard's lobby panel, which tells a player
    ///        whose name is already taken in the lobby to come over here.
    ///   The canvas is its own root object, so re-running ClassroomLobbyBuilder leaves it alone
    ///   (run this again afterwards to snap it back onto the new board).
    ///   Running it again rebuilds the board. There is no Undo across scene loads; use git to revert.
    /// </summary>
    public static class NameBoardSetup
    {
        private const string LobbyPath = "Assets/Scenes/Lobby Scene.unity";
        private const string RootName = "Name Whiteboard";
        private const string WarningName = "Name Warning Text";
        // The door's whiteboard sits at x = 4.0 along the Left Wall group (the long one is at -3.3).
        private const float DoorBoardX = 4.0f;
        private static readonly Vector2 CanvasSize = new Vector2(140f, 120f);
        // Just in front of the board's surface (front face at local z = -0.037).
        private const float SurfaceOffset = -0.045f;
        private static readonly Color Marker = new Color32(0x1E, 0x3A, 0x8A, 0xFF);
        private static readonly string[] KeyRows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };

        [MenuItem("CommodoreCircuit/Set Up Name Whiteboard")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode and run this command again.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            TMP_FontAsset font = ChalkboardLobbySetup.GetOrCreateChalkFont();
            if (font == null)
                return;

            Scene lobby = EditorSceneManager.OpenScene(LobbyPath, OpenSceneMode.Single);

            Transform board = FindDoorWhiteboard(lobby);
            LobbyMenu menu = Object.FindFirstObjectByType<LobbyMenu>(FindObjectsInactive.Include);
            if (board == null || menu == null || menu.LobbyPanel == null)
            {
                EditorUtility.DisplayDialog("Lobby not ready",
                    "Needs Classroom/Left Wall/Whiteboard (Build Classroom Lobby) and the chalkboard LobbyMenu " +
                    "(Set Up Chalkboard Lobby Display). Nothing was changed.", "OK");
                return;
            }

            BuildBoard(board, menu.GetComponent<Canvas>(), font);
            BuildWarning(menu, font);

            EditorSceneManager.MarkSceneDirty(lobby);
            EditorSceneManager.SaveScene(lobby);
            Debug.Log("NameBoardSetup: name whiteboard built by the front door.");
        }

        private static Transform FindDoorWhiteboard(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "Classroom") continue;
                Transform wall = root.transform.Find("Left Wall");
                if (wall == null) return null;
                Transform best = null;
                foreach (Transform child in wall)
                    if (child.name == "Whiteboard" &&
                        (best == null || Mathf.Abs(child.localPosition.x - DoorBoardX) < Mathf.Abs(best.localPosition.x - DoorBoardX)))
                        best = child;
                return best;
            }
            return null;
        }

        private static void BuildBoard(Transform board, Canvas lobbyCanvas, TMP_FontAsset font)
        {
            foreach (GameObject root in board.gameObject.scene.GetRootGameObjects())
                if (root.name == RootName)
                    Object.DestroyImmediate(root);

            var go = new GameObject(RootName, typeof(RectTransform));
            if (lobbyCanvas != null) go.layer = lobbyCanvas.gameObject.layer;
            var rect = (RectTransform)go.transform;
            // The wall group's -Z faces into the room, the same way a canvas faces its viewer.
            rect.SetPositionAndRotation(board.TransformPoint(0f, 0f, SurfaceOffset), board.rotation);
            rect.sizeDelta = CanvasSize;
            rect.localScale = Vector3.one * 0.01f;

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            if (lobbyCanvas != null) canvas.worldCamera = lobbyCanvas.worldCamera;
            // Plain raycaster for the mouse in desktop mode, tracked one for the rig's poke fingers.
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var nameBoard = go.AddComponent<NameBoard>();

            Text(ChalkboardLobbySetup.CreateText("Title Text", rect, font, "Your Name", new Vector2(0f, 50f), new Vector2(130f, 12f), 9f));
            nameBoard.NameEntryText = Text(ChalkboardLobbySetup.CreateText("Name Entry Text", rect, font, "_",
                new Vector2(0f, 36f), new Vector2(134f, 18f), 16f));
            nameBoard.StatusText = Text(ChalkboardLobbySetup.CreateText("Status Text", rect, font, "",
                new Vector2(0f, 22f), new Vector2(134f, 10f), 5.5f));

            // 12 x 12 cm keys on a 13 cm grid, each row centred; Del ends the last row.
            for (int row = 0; row < KeyRows.Length; row++)
            {
                string keys = KeyRows[row];
                int count = keys.Length + (row == KeyRows.Length - 1 ? 1 : 0);
                float y = 8f - row * 13f;
                for (int i = 0; i < count; i++)
                {
                    var position = new Vector2((i - (count - 1) * 0.5f) * 13f, y);
                    if (i == keys.Length)
                    {
                        ChalkboardLobbySetup.Wire(Key("Key Del", rect, font, "Del", position, new Vector2(12f, 12f), 5f),
                            nameBoard.DeleteCharacter);
                        break;
                    }
                    string key = keys[i].ToString();
                    Button button = Key("Key " + key, rect, font, key, position, new Vector2(12f, 12f), 8f);
                    UnityEventTools.AddStringPersistentListener(button.onClick, new UnityAction<string>(nameBoard.AddCharacter), key);
                }
            }

            Button space = Key("Key Space", rect, font, "Space", new Vector2(-25f, -46f), new Vector2(64f, 12f), 6f);
            UnityEventTools.AddStringPersistentListener(space.onClick, new UnityAction<string>(nameBoard.AddCharacter), " ");
            ChalkboardLobbySetup.Wire(Key("Save Button", rect, font, "Save", new Vector2(40f, -46f), new Vector2(40f, 14f), 8f),
                nameBoard.Save);

            EditorUtility.SetDirty(nameBoard);
        }

        // The warning sits between the countdown line and the Start Race / Leave buttons.
        private static void BuildWarning(LobbyMenu menu, TMP_FontAsset font)
        {
            ChalkboardLobbySetup.DestroyChild(menu.LobbyPanel.transform, WarningName);
            TMP_Text warning = ChalkboardLobbySetup.CreateText(WarningName, menu.LobbyPanel.transform, font, "",
                new Vector2(0f, -47f), new Vector2(380f, 10f), 8f);
            warning.color = new Color32(0xF5, 0xC5, 0x5A, 0xFF); // Gold chalk, so it stands out.
            menu.NameWarningText = warning;
            EditorUtility.SetDirty(menu);
        }

        // Chalk-white text would vanish on a whiteboard; tint it marker blue.
        private static TMP_Text Text(TMP_Text text)
        {
            text.color = Marker;
            return text;
        }

        // The chalkboard button, re-coloured as a faint marker outline that darkens under a finger.
        private static Button Key(string name, Transform parent, TMP_FontAsset font, string label,
            Vector2 position, Vector2 size, float fontSize)
        {
            Button button = ChalkboardLobbySetup.CreateButton(name, parent, font, label, position, size, fontSize);
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.12f, 0.23f, 0.54f, 0.12f);
            colors.highlightedColor = new Color(0.81f, 0.68f, 0.44f, 0.55f);
            colors.pressedColor = new Color(0.12f, 0.23f, 0.54f, 0.45f);
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
            Text(button.GetComponentInChildren<TMP_Text>());
            return button;
        }
    }
}
