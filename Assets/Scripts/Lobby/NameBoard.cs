using TMPro;
using UnityEngine;

// The whiteboard by the front door: type a name on its keypad and press Save.
// Buttons call these methods through their On Click lists (CommodoreCircuit > Set Up Name Whiteboard builds it).
// The name is always editable: before a lobby it's just saved for later, in a lobby the host checks it.
public class NameBoard : MonoBehaviour
{
    public TMP_Text NameEntryText, StatusText;
    private string typed = "";
    private string status = "";

    private void Start()
    {
        typed = PlayerName.Saved;
        status = typed.Length == 0 ? "Pick a name before you race!" : "";
    }

    private void Update()
    {
        // A taken name overrides the last message until the player picks a different one.
        StatusText.text = PlayerName.Taken != null
            ? $"\"{PlayerName.Taken}\" is taken in this lobby. Pick another!"
            : status;
        // Blinking cursor while there's still room to type.
        bool cursor = typed.Length < PlayerName.MaxLength && Mathf.Repeat(Time.time, 1f) < 0.5f;
        NameEntryText.text = typed + (cursor ? "_" : " ");
    }

    // Each key passes its own character, set in that button's On Click list.
    public void AddCharacter(string character)
    {
        if (typed.Length >= PlayerName.MaxLength) return;
        // No leading or double spaces.
        if (character == " " && (typed.Length == 0 || typed.EndsWith(" "))) return;
        typed += character;
        status = "";
    }

    public void DeleteCharacter()
    {
        if (typed.Length == 0) return;
        typed = typed.Substring(0, typed.Length - 1);
        status = "";
    }

    public void Save()
    {
        string name = typed.Trim();
        if (name.Length == 0)
        {
            status = "Type a name first.";
            return;
        }
        typed = name;
        PlayerName.Saved = name;
        PlayerName.Taken = null;

        var controller = FusionPlayerSpawnerAndLobbyController.Instance;
        if (controller && controller.SendSavedName())
            status = "Checking with the lobby...";
        else
            status = "Saved! You'll use it in your next lobby.";
    }

    // The host's answer arrives through the controller; every board in the scene shows it.
    public static void ShowResult(bool accepted, string name)
    {
        PlayerName.Taken = accepted ? null : name;
        foreach (var board in FindObjectsByType<NameBoard>(FindObjectsSortMode.None))
            board.status = accepted ? $"You're racing as {name}!" : "";
    }
}
