using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>A mod's own.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Customs =>
    [
        new("list", MenuKind.Custom, "A menu of your own: a list, and a button to close it", "A box with a title, a list to choose from, and a button that closes it. It works as it is: a menu.open op in a trigger, a script or an item's use brings it up.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "stack": "Column", "align": [0.5, 0], "gap": 8, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "aidyn:menulook/popup_box" },
              "title": { "parent": "box", "text": "{title}", "look": "aidyn:menulook/popup_message" },
              "things": { "parent": "box", "order": 1, "width": 160, "maxHeight": 104, "stack": "Column", "gap": 4, "rows": { "bind": "things", "as": "thing" }, "scroll": { "ticks": 8 } },
              "thing": { "parent": "things", "width": "fill", "text": "{thing.name}", "ellipsis": true, "press": "choose", "look": "aidyn:menulook/popup_answer" },
              "close": { "parent": "box", "order": 2, "text": "Close", "press": "close", "look": "aidyn:menulook/popup_message" }
            }
            """, """
            {
              "values": {
                "title": { "kind": "Text", "label": "The title", "start": "Choose one" },
                "things": { "kind": "List", "label": "What there is to choose from", "cursor": true, "row": { "name": "Text" }, "rows": [{ "name": "The first" }, { "name": "The second" }, { "name": "The third" }] }
              },
              "commands": {
                "choose": { "label": "Chooses the row", "takes": "Row", "list": "things", "button": "Accept", "do": [{ "op": "message.show", "text": "You chose one." }] }
              }
            }
            """),
    ];
}
