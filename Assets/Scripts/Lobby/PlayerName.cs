using UnityEngine;

// The player's chosen name. It's saved on the headset, so it carries over from lobby to lobby
// (and across app restarts). The host checks it against everyone else's when we join a lobby.
public static class PlayerName
{
    public const int MaxLength = 12;
    private const string Key = "PlayerName";

    // Empty until the player saves one on the name whiteboard; the lobby then calls them "Player N".
    public static string Saved
    {
        get => PlayerPrefs.GetString(Key, "");
        set
        {
            PlayerPrefs.SetString(Key, value);
            PlayerPrefs.Save();
        }
    }

    // The name the host just turned down because someone in this lobby already has it, or null.
    // The whiteboard and the chalkboard both show a warning while this is set.
    public static string Taken;

    // Whether two names would read as the same on the board ("josh" and "JOSH" do).
    public static bool SameName(string a, string b) =>
        string.Equals(a?.Trim(), b?.Trim(), System.StringComparison.OrdinalIgnoreCase);
}
