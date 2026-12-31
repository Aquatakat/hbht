using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The name entry's model, from its state (<see cref="NameEntry"/>). One that has been left is there still for its menu to fade out on.</summary>
/// <param name="entry">The entry, or null for none, which shows nothing.</param>
/// <param name="where">Where it's up.</param>
public sealed class NamingModel(NameEntry? entry, SystemPlace where = SystemPlace.Trek) : IMenuModel
{
    /// <summary>No entry.</summary>
    public static NamingModel None { get; } = new(null);

    /// <summary>The letter being chosen's pulse goes there and back in 54 ticks: 1.0's goes by fives between two greys 135 apart (<c>InputMenu::Tick</c>).</summary>
    public const int PulseTicks = 54;

    /// <summary>The entry it's of.</summary>
    public NameEntry? Entry { get; } = entry;

    public MenuKind Kind => MenuKind.Naming;

    public int Ticks => Entry?.Clock.Ticks ?? 0;

    public bool Shown => Entry is { IsLeft: false };

    public int ShownFrom => Entry?.ShownFrom ?? 0;

    public int StartedFrom => Entry?.OpenedAt ?? 0;

    public int Version => Entry?.Revision ?? 0;

    public object? Value(string name) => name switch
    {
        MenuModels.Where => where.ToString(),
        MenuModels.EnteredName => Entry!.Name,
        MenuModels.NameRoom => NameEntry.MaxLength,
        _ => Moving(name),
    };

    public float Moving(string name)
    {
        if (name != MenuModels.NamePulse)
            throw new ArgumentException($"Nothing called {name} moves.", nameof(name));
        var into = (Ticks - StartedFrom) % PulseTicks;
        return 2f * Math.Min(into, PulseTicks - into) / PulseTicks;
    }

    public int Rows(string list) => list switch
    {
        // The slot past the last, where the next goes, is one of them.
        MenuModels.NameLetters => Entry is { } its ? Math.Max(its.Name.Length, its.Slot + 1) : 0,
        MenuModels.NameKeys => NameEntry.Keys.Length,
        _ => throw new ArgumentException($"The name entry has no list called {list}.", nameof(list)),
    };

    public int Cursor(string list) => (list == MenuModels.NameLetters ? Entry?.Slot : Entry?.Key) ?? 0;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.NameLetters, MenuModels.LetterText) => row < Entry!.Name.Length ? Entry.Name[row].ToString() : "",
        (MenuModels.NameLetters, MenuModels.LetterThere) => row < Entry!.Name.Length,
        (MenuModels.NameLetters, MenuModels.LetterSpace) => row < Entry!.Name.Length && Entry.Name[row] == ' ',
        (MenuModels.NameLetters, MenuModels.LetterNumber) => row + 1,
        (MenuModels.NameKeys, MenuModels.KeyText) => NameEntry.Keys[row].ToString(),
        (MenuModels.NameKeys, MenuModels.KeyDoes) => NameEntry.Does(row).ToString(),
        (MenuModels.NameKeys, MenuModels.KeyRow) => row / Entry!.Columns,
        (MenuModels.NameKeys, MenuModels.KeyColumn) => row % Entry!.Columns,
        (MenuModels.NameKeys, MenuModels.KeyNumber) => row + 1,
        _ => throw new ArgumentException($"The name entry has no {name} in {list}.", nameof(name)),
    };
}
