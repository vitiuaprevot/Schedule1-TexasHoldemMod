using MelonLoader;

namespace TexasHoldem;

/// <summary>Kept in the game folder, in UserData/MelonPreferences.cfg.</summary>
internal static class Settings
{
    private static MelonPreferences_Entry<bool>? _testKeys, _sounds;

    public static bool TestKeys => _testKeys?.Value ?? false;
    public static bool Sounds => _sounds?.Value ?? true;

    public static void Load()
    {
        var category = MelonPreferences.CreateCategory("TexasHoldem", "Texas Hold'em");
        _sounds = category.CreateEntry("Sounds", true, "Sounds", "Card and chip sounds at the poker table.");
        _testKeys = category.CreateEntry("TestKeys", false, "Test keys", "F3 takes you to the poker table.");
    }
}
