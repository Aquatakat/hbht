using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Something plain for a new menu to begin with, that shows all a menu of its kind has to, in the game's own looks (docs/systems/editor.md#a-menus-page).</summary>
/// <param name="Key">What a command calls it.</param>
/// <param name="Label">What the editor does.</param>
/// <param name="Description">What's in it, in a sentence.</param>
/// <param name="Elements">Its elements in <see cref="MenuEdits.Whole"/>, which is the screen, as a menu of 240 units has them. A part's are in whatever holds it.</param>
/// <param name="Rest">What else its record has, such as a part's parameters, or null for nothing.</param>
public sealed record MenuBeginning(string Key, MenuKind Kind, string Label, string Description, string Elements, string? Rest = null)
{
    /// <summary>Puts it in a menu that has just been made.</summary>
    internal void Write(JsonObject menu)
    {
        menu["kind"] = Kind.ToString();
        MenuEdits.Begin(menu);
        var elements = menu["elements"]!.AsObject();
        menu.Remove("elements");
        foreach (var (name, value) in Rest is null ? [] : Read(Rest))
            menu[name] = value?.DeepClone();
        foreach (var (name, element) in Read(Elements))
            elements[name] = element!.DeepClone();
        menu["elements"] = elements;

        static JsonObject Read(string json) => JsonNode.Parse(json, documentOptions: PluginJson.DocumentOptions)!.AsObject();
    }
}

/// <summary>What a new menu can begin with, by its kind. A new kind of menu adds a line to <see cref="All"/>, and has its own in a file beside this one, as properties with a getter.</summary>
public static partial class MenuBeginnings
{
    public static IReadOnlyList<MenuBeginning> All { get; } =
    [
        .. Conversations,
        .. TrekHuds,
        .. Popups,
        .. Theatres,
        .. Pauses,
        .. Systems,
        .. OptionPages,
        .. SaveScreens,
        .. NameEntries,
        .. Titles,
        .. ShortPauses,
        .. PartyWindows,
        .. Barters,
        .. Trainings,
        .. AfterBattles,
        .. AboutSomething,
        .. Craftings,
        .. Hints,
        .. Battles,
        .. BattleMenus,
        .. Worlds,
        .. Journals,
        .. Backdrops,
        .. Customs,
        .. Parts,
    ];

    private static IReadOnlyList<MenuBeginning> Conversations =>
    [
        new("talk", MenuKind.Conversation, "A conversation: a box with a portrait", "A box along the foot of the screen, with whoever speaks at the left of it.", $$"""
            {
              "talk": { "parent": "screen", "at": [0.5, 1], "y": -12, "width": 288, "stack": "Row", "gap": 10, "padding": { "left": 8, "top": 8, "right": 8, "bottom": 8 }, "look": "aidyn:menulook/conversation_box" },
              "portrait": { "parent": "talk", "width": 40, "height": 40, "image": { "bind": "speaker.portrait", "otherwise": "{{MenuImages.NoPortrait}}" } },
              "words": { "parent": "talk", "order": 1, "width": "fill", "stack": "Column", "gap": 4 },
              "line": { "parent": "words", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "aidyn:menulook/conversation_line" },
              "choices": { "parent": "words", "order": 1, "width": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "choices", "as": "choice" } },
              "choice": { "parent": "choices", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "aidyn:menulook/conversation_choice" }
            }
            """),
        new("words", MenuKind.Conversation, "A conversation: only words", "A strip as wide as the screen along its foot, with whoever speaks named over the line.", """
            {
              "strip": { "parent": "screen", "at": [0, 1], "width": "100%", "stack": "Column", "gap": 4, "padding": { "left": 24, "top": 8, "right": 24, "bottom": 10 }, "look": "aidyn:menulook/conversation_box" },
              "name": { "parent": "strip", "text": "{speaker.name}", "visible": { "bind": "speaker.name" }, "look": "aidyn:menulook/conversation_choice" },
              "line": { "parent": "strip", "order": 1, "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "aidyn:menulook/conversation_line" },
              "choices": { "parent": "strip", "order": 2, "width": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "choices", "as": "choice" } },
              "choice": { "parent": "choices", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "aidyn:menulook/conversation_choice" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> TrekHuds =>
    [
        new("party", MenuKind.TrekHud, "A HUD: the party, and a compass or the minimap", "The party's portraits in the middle of the foot, and at the right the minimap, or where there's none a compass.", $$"""
            {
              "party": { "parent": "screen", "at": [0.5, 1], "y": { "bind": "raised", "stops": [[0, 48], [1, -8]] }, "glide": 28, "stack": "Row", "rows": { "bind": "party", "as": "member" } },
              "portrait": { "parent": "party", "width": 32, "height": 32, "margin": { "left": 2, "right": 2 }, "visible": { "bind": "member.there" }, "image": { "bind": "member.portrait" } },
              "compass": { "parent": "screen", "order": 1, "at": [1, 1], "x": -16, "y": -12, "visible": { "bind": "outdoors" }, "look": "aidyn:menulook/hud_ring", "image": "{{MenuImages.SundialRing}}" },
              "north": { "parent": "compass", "at": [0.5, 0.5], "look": "aidyn:menulook/hud_letter", "image": "{{MenuImages.CompassNorth}}", "orbit": { "angle": { "bind": "heading", "stops": [[0, 0], [360, -360]] }, "radius": 25 } },
              "minimap": { "parent": "screen", "order": 1, "at": [1, 1], "x": -12, "y": -8, "width": 68, "height": 68, "padding": { "left": 4, "top": 4, "right": 4, "bottom": 4 }, "visible": { "bind": "minimap" }, "look": "aidyn:menulook/popup_box" },
              "plan": { "parent": "minimap", "width": "fill", "height": "fill", "map": {} }
            }
            """),
        new("clock", MenuKind.TrekHud, "A HUD: only the time", "The time of day and the date in a corner, for a screen with little on it.", """
            {
              "clock": { "parent": "screen", "at": [1, 0], "x": -12, "y": 10, "stack": "Column", "align": [1, 0], "gap": 2 },
              "time": { "parent": "clock", "text": "{time}", "look": "aidyn:menulook/popup_message" },
              "date": { "parent": "clock", "order": 1, "text": "{date}", "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Popups =>
    [
        new("box", MenuKind.Popup, "A popup: a box in the middle", "What's said, and the answers to a question under it.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "stack": "Column", "gap": 10, "padding": { "left": 8, "top": 6, "right": 8, "bottom": 6 }, "look": "aidyn:menulook/popup_box" },
              "words": { "parent": "box", "maxWidth": 220, "text": "{text}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "answers": { "parent": "box", "order": 1, "maxWidth": 220, "stack": "Column", "gap": 2, "visible": { "bind": "choices" }, "rows": { "bind": "choices", "as": "answer" } },
              "answer": { "parent": "answers", "text": "{answer.text}", "wrap": true, "look": "aidyn:menulook/popup_answer" }
            }
            """),
        new("strip", MenuKind.Popup, "A popup: a strip along the top", "The same in a strip as wide as the screen, out of the way of what's behind it.", """
            {
              "strip": { "parent": "screen", "width": "100%", "stack": "Column", "gap": 6, "align": [0.5, 0], "padding": { "left": 24, "top": 8, "right": 24, "bottom": 8 }, "look": "aidyn:menulook/popup_box" },
              "words": { "parent": "strip", "text": "{text}", "wrap": true, "textAlign": "Center", "look": "aidyn:menulook/popup_message" },
              "answers": { "parent": "strip", "order": 1, "stack": "Column", "gap": 2, "visible": { "bind": "choices" }, "rows": { "bind": "choices", "as": "answer" } },
              "answer": { "parent": "answers", "text": "{answer.text}", "wrap": true, "look": "aidyn:menulook/popup_answer" }
            }
            """),
    ];
}
