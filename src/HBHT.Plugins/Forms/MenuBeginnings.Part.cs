using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>What other menus hold.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Parts =>
    [
        new("frame", MenuKind.Part, "A box with a title, for other menus to hold", "A part, which other menus put things in. Each says what the title is.", """
            {
              "frame": { "stack": "Column", "gap": 4, "padding": { "left": 8, "top": 6, "right": 8, "bottom": 6 }, "look": "aidyn:menulook/popup_box" },
              "title": { "parent": "frame", "text": "{title}", "look": "aidyn:menulook/popup_message" },
              "inside": { "parent": "frame", "order": 1, "slot": true }
            }
            """, """
            { "parameters": { "title": { "kind": "Text", "label": "The title" } } }
            """),
        new("button", MenuKind.Part, "A button to click, for other menus to hold", "A part with words in a box. Each menu that has one says what they are, and what a click on it does.", """
            {
              "button": { "padding": { "left": 8, "top": 4, "right": 8, "bottom": 4 }, "press": "asks", "look": "aidyn:menulook/popup_box" },
              "words": { "parent": "button", "text": "{words}", "look": "aidyn:menulook/popup_message" }
            }
            """, """
            { "parameters": { "words": { "kind": "Text", "label": "What's on it" }, "asks": { "kind": "Command", "label": "What a click on it does" } } }
            """),
    ];
}
