using HBHT.Core.Audio;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

// Small helpers several test files share. A file that uses one imports its class with `using static`.

/// <summary>Sounds for the audio tests.</summary>
internal static class AudioData
{
    /// <summary>A bank over no plugins, which a test adds its own sequences to.</summary>
    public static SoundBank Bank() => new(PluginSet.Load([]));

    /// <summary>One loud note held for <paramref name="rows"/> rows of silence after it.</summary>
    public static Sequence LongNote(int rows = 1000) =>
        new(1, [new Instrument([.. Enumerable.Repeat((short)8000, 1_000_000)], null)], [0x7A, 0x22, 0x76, 0xFF, 0x80, 0x00, .. new byte[rows]]);
}

/// <summary>Text for the layout tests.</summary>
internal static class TextData
{
    /// <summary><paramref name="count"/> lines of one letter each.</summary>
    public static string Lines(int count) => string.Join('\n', Enumerable.Repeat("a", count));
}

/// <summary>Stepping the menus and finding their rows.</summary>
internal static class MenuSteps
{
    /// <summary>Steps the pause menu <paramref name="frames"/> of its frames.</summary>
    public static void Frames(PartyMenu menu, int frames)
    {
        for (var tick = 0; tick < frames * Cadence.MenuFrameTicks; tick++)
            menu.Step();
    }

    /// <summary>The row of the party's list that holds <paramref name="item"/> unworn.</summary>
    public static int PartyRow(BarterMenu menu, RecordId item) =>
        menu.Party.Inventory.Rows.Select((r, i) => (r, i)).First(e => e.r.Wearer is null && e.r.Item.Id == item).i;
}
