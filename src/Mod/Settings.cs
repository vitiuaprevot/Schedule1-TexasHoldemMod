using MelonLoader;

namespace TexasHoldem;

/// <summary>Kept in the game folder, in UserData/MelonPreferences.cfg.</summary>
internal static class Settings
{
    private static MelonPreferences_Entry<bool>? _testKeys, _sounds, _odds;
    private static MelonPreferences_Entry<string>? _record;

    public static bool TestKeys => _testKeys?.Value ?? false;
    public static bool Sounds => _sounds?.Value ?? true;

    /// <summary>Whether the screen works out your chance of winning.</summary>
    public static bool Odds
    {
        get => _odds?.Value ?? false;
        set { if (_odds != null) { _odds.Value = value; MelonPreferences.Save(); } }
    }

    /// <summary>How you've done so far, see <see cref="Core.Record"/>.</summary>
    public static string Record
    {
        get => _record?.Value ?? "";
        set { if (_record != null) _record.Value = value; }
    }

    public static void Load()
    {
        var category = MelonPreferences.CreateCategory("TexasHoldem", "Texas Hold'em");
        _sounds = category.CreateEntry("Sounds", true, "Sounds", "Card and chip sounds at the poker table.");
        _odds = category.CreateEntry("ShowOdds", false, "Show odds", "Your chance of winning, next to your chips. There's a button for it at the table.");
        _record = category.CreateEntry("Record", "", "Your record", "Hands played, hands won, total won or lost, and biggest pot.");
        _testKeys = category.CreateEntry("TestKeys", false, "Test keys", "F3 takes you to the poker table. Shift+F3 does too, and today's poker night can be played again.");
    }
}
