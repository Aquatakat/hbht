using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>The pause menu's, and those of the menus in its tabs.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Theatres =>
    [
        new("films", MenuKind.Theatre, "The Theater: a box with the list in it", "The films in a list that scrolls, with something to click to go back.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "stack": "Column", "align": [0.5, 0], "gap": 8, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "aidyn:menulook/popup_box" },
              "title": { "parent": "box", "text": "Theater", "look": "aidyn:menulook/popup_message" },
              "films": { "parent": "box", "order": 1, "width": 180, "maxHeight": 104, "stack": "Column", "gap": 4, "rows": { "bind": "films", "as": "film" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "film": { "parent": "films", "width": "fill", "text": "{film.text}", "ellipsis": true, "press": "accept", "look": "aidyn:menulook/popup_answer" },
              "more": { "parent": "box", "order": 2, "text": "More", "opacity": { "bind": "films.below", "stops": [[0, 0], [1, 0.6]] }, "look": "aidyn:menulook/popup_message" },
              "back": { "parent": "box", "order": 3, "text": "Back", "press": "back", "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Pauses =>
    [
        new("tabs", MenuKind.Pause, "A pause menu: no scroll, and tabs that fade", "The world darkens, and the game's own tabs come up in the middle of the screen and fade from one to the next.", """
            {
              "darkness": { "parent": "screen", "width": "100%", "height": "100%", "look": "aidyn:menulook/pause_darkness", "opacity": { "bind": "dark", "stops": [[0, 0], [1, 0.6]] } },
              "tabs": { "parent": "screen", "order": 1, "at": [0.5, 0.5], "width": 320, "height": 240, "visible": { "bind": "shown" }, "opacity": { "bind": "up", "stops": [[0, 0], [12, 1]] }, "group": true },
              "system": { "parent": "tabs", "width": "100%", "height": "100%", "visible": { "bind": "tabs.system" }, "opacity": { "bind": "tab.position", "stops": [[0, 1], [0.5, 0]] }, "screen": { "show": "system" } },
              "party": { "parent": "tabs", "order": 1, "width": "100%", "height": "100%", "visible": { "bind": "tabs.party" }, "opacity": { "bind": "tab.position", "stops": [[0.5, 0], [1, 1], [1.5, 0]] }, "screen": { "show": "party" } },
              "world": { "parent": "tabs", "order": 2, "width": "100%", "height": "100%", "visible": { "bind": "tabs.world" }, "opacity": { "bind": "tab.position", "stops": [[1.5, 0], [2, 1]] }, "screen": { "show": "world" } },
              "journal": { "parent": "screen", "order": 2, "width": "100%", "height": "100%", "visible": { "bind": "shown" }, "screen": { "show": "journal" } }
            }
            """, """
            {
              "tracks": { "up": { "stops": { "away": 0, "there": 12 } } },
              "transitions": {
                "opening": { "moves": [{ "track": "up", "from": "away", "to": "there" }] },
                "closing": { "moves": [{ "track": "up", "to": "away" }] }
              }
            }
            """),
    ];
}
