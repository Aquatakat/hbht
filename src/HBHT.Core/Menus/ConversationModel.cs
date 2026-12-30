using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A conversation box's model, from the box (<see cref="DialogueBox"/>) and the records of whoever speaks.</summary>
/// <param name="playerName">What the player is called, or null for no name.</param>
public sealed class ConversationModel(DialogueBox box, PluginSet plugins, Func<string?>? playerName = null) : IMenuModel
{
    /// <summary>The model of a box of the game's, whose player is named as they are there.</summary>
    public static ConversationModel For(DialogueBox box, GameState game) => new(box, game.Plugins, () => game.PlayerName);

    /// <summary>The box it's of.</summary>
    public DialogueBox Box { get; } = box;

    public MenuKind Kind => MenuKind.Conversation;

    public int Ticks => Box.Ticks;

    public bool Shown => Box.Shown;

    public int ShownFrom => Box.ShownFrom;

    public int StartedFrom => Box.PageFrom;

    public int Version => Box.Version;

    public object? Value(string name) => name switch
    {
        MenuModels.Line => Box.Page?.Line.Text ?? "",
        MenuModels.Speaking => Box.LineShown,
        // The player's own name, which they may have given him, and not the one his record has.
        MenuModels.SpeakerName => Box.Speaker is not { } id ? "" : (id == Box.Player ? playerName?.Invoke() : null) ?? plugins.TryGet<DbRecord>(id)?.Name ?? "",
        MenuModels.SpeakerPortrait => Box.Speaker is { } speaker ? plugins.TryGet<DbRecord>(speaker)?.Portrait : null,
        _ => throw new ArgumentException($"A conversation has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Choices ? Box.Choices.Count : throw new ArgumentException($"A conversation has no list called {list}.", nameof(list));

    public int Cursor(string list) => Box.Highlight;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Choices, MenuModels.ChoiceText) => Box.Choices[row].Text,
        (MenuModels.Choices, MenuModels.ChoiceNumber) => row + 1,
        _ => throw new ArgumentException($"A conversation has no {name} in {list}.", nameof(name)),
    };
}
