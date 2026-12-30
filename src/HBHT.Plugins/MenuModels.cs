using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What sort of thing a value of a menu's model is.</summary>
public enum MenuValueKind
{
    /// <summary>Words, which a text shows.</summary>
    Text,
    /// <summary>Something that's so or not, which a gate goes by.</summary>
    Flag,
    /// <summary>A picture, or none.</summary>
    Image,
    /// <summary>A whole number, which a text shows.</summary>
    Number,
}

/// <summary>A value a menu's model has.</summary>
/// <param name="Name">What a menu calls it: <c>speaker.name</c>.</param>
/// <param name="Description">What it is, for a mod's author.</param>
public sealed record MenuValueInfo(string Name, MenuValueKind Kind, string Description);

/// <summary>A list a menu's model has.</summary>
/// <param name="HasCursor">Whether one of its rows is the one chosen, which pointing at a row changes and a click takes.</param>
/// <param name="Values">What each row has. In a menu they come after what the element calls a row: <c>choice.text</c>.</param>
public sealed record MenuListInfo(string Name, string Description, bool HasCursor, IReadOnlyList<MenuValueInfo> Values);

/// <summary>
/// What a kind of menu can show (docs/systems/menus.md#models): all that the core tells a menu, by name. It's declared here alone, for what checks a menu, its schema, the editor,
/// the docs and the core, which fills it in.
/// </summary>
/// <param name="What">What a menu of the kind is, in a few words.</param>
public sealed record MenuModel(MenuKind Kind, string What, IReadOnlyList<MenuValueInfo> Values, IReadOnlyList<MenuListInfo> Lists)
{
    public MenuValueInfo? Value(string name) => Values.FirstOrDefault(v => v.Name == name);

    public MenuListInfo? List(string name) => Lists.FirstOrDefault(l => l.Name == name);
}

/// <summary>Every kind of menu's model.</summary>
public static class MenuModels
{
    /// <summary>The conversation's names, as the core fills them in.</summary>
    public const string Line = "line", Speaking = "speaking", SpeakerName = "speaker.name", SpeakerPortrait = "speaker.portrait", Choices = "choices", ChoiceText = "text", ChoiceNumber = "number";

    public static IReadOnlyList<MenuModel> All { get; } =
    [
        new(MenuKind.Conversation, "the conversation box",
        [
            new(Line, MenuValueKind.Text, "The line being said, which stays here while its choices are up alone."),
            new(Speaking, MenuValueKind.Flag, "Whether the line is up. It isn't while the choices are up alone, once the player has read a line said by whoever has the choices."),
            new(SpeakerName, MenuValueKind.Text, "The name of whoever is shown: who says the line, or the player's while the choices are up alone. Empty for a line no one says."),
            new(SpeakerPortrait, MenuValueKind.Image, "Their portrait, or none for someone without one."),
        ],
        [
            new(Choices, "The choices that can be taken now, none while a line is up by itself.", HasCursor: true,
            [
                new(ChoiceText, MenuValueKind.Text, "What the choice says."),
                new(ChoiceNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ]),
    ];

    /// <summary>A kind's model.</summary>
    public static MenuModel Of(MenuKind kind) => All.First(m => m.Kind == kind);
}

/// <summary>A piece of a menu's text: words as they are, or the name of what stands there.</summary>
public readonly record struct MenuTextPart(string Text, bool IsName);

/// <summary>A menu's text with names in braces in it: <c>"{choice.number}. {choice.text}"</c>.</summary>
public static class MenuTemplate
{
    /// <summary>The text's pieces, in order. What a name stands for is never looked through in its turn, so a line with a brace in it is just that.</summary>
    /// <param name="problem">What's wrong with its braces, or null.</param>
    public static IReadOnlyList<MenuTextPart> Parts(string text, out string? problem)
    {
        var parts = new List<MenuTextPart>();
        problem = null;
        for (var at = 0; at < text.Length;)
        {
            var open = text.IndexOfAny(['{', '}'], at);
            if (open < 0 || text[open] == '}' || text.IndexOf('}', open) is not (> 0 and var close))
            {
                if (open >= 0)
                    problem = text[open] == '{' ? "A { has no } after it." : "A } has no { before it.";
                parts.Add(new(text[at..], false));
                break;
            }
            if (open > at)
                parts.Add(new(text[at..open], false));
            parts.Add(new(text[(open + 1)..close], true));
            at = close + 1;
        }
        return parts;
    }
}
