using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>The System tab's menus', wherever they're up, and those of the title and the short pause, which hold them.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Systems =>
    [
        new("system", MenuKind.System, "The System tab: a box with the list in it", "The list in a box in the middle, which goes while one of its pages is up.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "stack": "Column", "align": [0.5, 0], "gap": 8, "padding": { "left": 24, "top": 10, "right": 24, "bottom": 10 }, "visible": { "bind": "page", "is": ["List"] }, "look": "aidyn:menulook/popup_box" },
              "items": { "parent": "box", "stack": "Column", "align": [0.5, 0], "gap": 6, "rows": { "bind": "items", "as": "item" } },
              "item": { "parent": "items", "text": "{item.text}", "look": "aidyn:menulook/popup_answer" },
              "version": { "parent": "box", "order": 1, "text": "{version}", "visible": { "bind": "version" }, "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> OptionPages =>
    [
        new("options", MenuKind.Options, "The options: every page in one list", "Whichever page is up in a list that scrolls, with what each option is set to beside it, and a bar for each volume.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 288, "stack": "Column", "gap": 6, "padding": { "left": 12, "top": 10, "right": 12, "bottom": 10 }, "look": "aidyn:menulook/popup_box" },
              "rows": { "parent": "box", "width": "fill", "maxHeight": 170, "stack": "Column", "gap": 4, "rows": { "bind": "rows", "as": "row" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "row": { "parent": "rows", "width": "fill", "stack": "Column", "gap": 3 },
              "heading": { "parent": "row", "text": "{row.heading}", "visible": { "bind": "row.heading" }, "look": "aidyn:menulook/popup_message" },
              "way": { "parent": "row", "order": 1, "width": "fill", "text": "{row.text}", "press": "accept", "visible": { "bind": "row.kind", "is": ["Link", "Command", "Binding"] }, "look": "aidyn:menulook/popup_answer" },
              "option": { "parent": "row", "order": 1, "width": "fill", "text": "{row.text}", "press": "choose", "visible": { "bind": "row.kind", "is": ["Choice", "Volume"] }, "look": "aidyn:menulook/popup_answer" },
              "bar": { "parent": "row", "order": 2, "width": 160, "height": 6, "press": "volume", "visible": { "bind": "row.kind", "is": ["Volume"] }, "look": "aidyn:menulook/popup_box" },
              "loud": { "parent": "bar", "width": { "bind": "row.share", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "look": "aidyn:menulook/naming_slot_lit" },
              "set": { "parent": "row", "order": 3, "width": "fill", "text": "{row.value}", "ellipsis": true, "press": "step", "margin": { "left": 16 }, "visible": { "bind": "row.value" }, "look": "aidyn:menulook/popup_message" },
              "said": { "parent": "box", "order": 1, "width": "fill", "text": "{message}{hint}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "back": { "parent": "box", "order": 2, "text": "Back", "press": "back", "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> SaveScreens =>
    [
        new("saves", MenuKind.Saves, "Saving and loading: every game in a list", "The games down the left, with the picture of the one that's picked beside them and what can be done with it.", $$"""
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 304, "height": 200, "padding": { "left": 10, "top": 10, "right": 10, "bottom": 10 }, "look": "aidyn:menulook/popup_box" },
              "saves": { "parent": "box", "width": 160, "height": 180, "stack": "Column", "gap": 6, "rows": { "bind": "saves", "as": "one" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "one": { "parent": "saves", "width": "fill", "stack": "Row", "gap": 6, "press": "show" },
              "face": { "parent": "one", "width": 24, "height": 24, "image": { "bind": "one.portrait.1" }, "visible": { "bind": "one.there" } },
              "words": { "parent": "one", "order": 1, "width": "fill", "stack": "Column" },
              "name": { "parent": "words", "width": "fill", "text": "{one.name}", "ellipsis": true, "look": "aidyn:menulook/popup_answer" },
              "hours": { "parent": "words", "order": 1, "width": "fill", "text": "{one.hours}", "ellipsis": true, "look": "aidyn:menulook/popup_message" },
              "side": { "parent": "box", "order": 1, "at": [1, 0], "width": 104, "stack": "Column", "align": [0.5, 0], "gap": 6 },
              "picture": { "parent": "side", "width": 104, "height": 78, "image": { "bind": "save.picture" } },
              "turns": { "parent": "side", "order": 1, "height": 9, "stack": "Row", "gap": 12 },
              "before": { "parent": "turns", "press": "previous", "visible": { "bind": "before" }, "image": "{{MenuImages.SliderLeft}}" },
              "after": { "parent": "turns", "order": 1, "press": "next", "visible": { "bind": "after" }, "image": "{{MenuImages.SliderRight}}" },
              "actions": { "parent": "side", "order": 2, "stack": "Column", "align": [0.5, 0], "gap": 3, "rows": { "bind": "actions", "as": "action" } },
              "action": { "parent": "actions", "text": "{action.text}", "press": "accept", "look": "aidyn:menulook/popup_answer" },
              "back": { "parent": "box", "order": 2, "at": [1, 1], "text": "Back", "press": "back", "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> NameEntries =>
    [
        new("naming", MenuKind.Naming, "The name entry: the name over its keys", "The name as it stands in a box, and the keys under it in the rows that the stick goes by.", $$"""
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 224, "height": 128, "padding": { "left": 12, "top": 10, "right": 12, "bottom": 10 }, "look": "aidyn:menulook/popup_box" },
              "letters": { "parent": "box", "at": [0.5, 0], "height": 12, "stack": "Row", "rows": { "bind": "letters", "as": "letter" } },
              "letter": { "parent": "letters", "text": "{letter.text}", "visible": { "bind": "letter.there" }, "look": "aidyn:menulook/popup_answer" },
              "next": { "parent": "letters", "order": 1, "width": 6, "height": 1, "margin": { "left": 1, "top": 8 }, "visible": { "bind": "letter.there", "inverted": true }, "look": "aidyn:menulook/naming_slot_lit" },
              "keys": { "parent": "box", "order": 1, "y": 24, "stack": "Column" },
            {{string.Join(",\n", Enumerable.Range(0, 5).Select(KeysIn))}}
            }
            """),
    ];

    /// <summary>One row of the keys, as each is as wide as it's there, and one that's in another takes no room.</summary>
    private static string KeysIn(int row) => $$"""
              "keys_{{row + 1}}": { "parent": "keys", "order": {{row}}, "height": 15, "stack": "Row", "rows": { "bind": "keys", "as": "key" } },
              "key_{{row + 1}}": { "parent": "keys_{{row + 1}}", "width": 15, "height": 15, "text": "{key.text}", "textAlign": "Center", "visible": { "bind": "key.row", "is": [{{row}}] }, "look": "aidyn:menulook/popup_answer" }
        """;

    private static IReadOnlyList<MenuBeginning> Titles =>
    [
        new("title", MenuKind.Title, "The title: the logo, and the menu in its place", "The logo in the middle over what the title shows behind it, and the menu that comes up once Start is pressed.", $$"""
            {
              "cards": { "parent": "screen", "width": "100%", "height": "100%", "screen": { "show": "cards" } },
              "logo": { "parent": "screen", "order": 1, "at": [0.5, 0.3], "opacity": { "bind": "logo" }, "image": "{{MenuImages.Logo}}" },
              "start": { "parent": "screen", "order": 2, "at": [0.5, 0.9], "visible": { "bind": "press_start" }, "opacity": { "bind": "logo" }, "image": "{{MenuImages.PressStart}}" },
              "menu": { "parent": "screen", "order": 3, "width": "100%", "height": "100%", "visible": { "bind": "menu" }, "screen": { "show": "system" } }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> ShortPauses =>
    [
        new("pause", MenuKind.ShortPause, "The short pause: its menu over a darker world", "What's behind darkens, and the menu that comes up over a cut-scene or a battle is in front of it.", """
            {
              "darkness": { "parent": "screen", "width": "100%", "height": "100%", "look": "aidyn:menulook/pause_darkness", "opacity": { "bind": "dark", "stops": [[0, 0], [1, 0.5]] } },
              "menu": { "parent": "screen", "order": 1, "width": "100%", "height": "100%", "opacity": { "bind": "here" }, "screen": { "show": "system" } }
            }
            """),
    ];
}
