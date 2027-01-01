using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>The World tab's, the journal's, and those of books and help.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Worlds =>
    [
        new("map", MenuKind.World, "The World tab: the map in a box", "The game's page with the map found so far, today's date under it, and Camp and Journal to click.", $$"""
            {
              "page": { "parent": "screen", "at": [0.5, 0.5], "width": 320, "height": 240, "image": "{{MenuImages.WorldTabPlain}}" },
              "pieces": { "parent": "page", "width": "100%", "stack": "Column", "rows": { "bind": "pieces", "as": "piece" } },
              "piece_place": { "parent": "pieces", "width": 0, "height": 0 },
              "piece": { "parent": "piece_place", "x": { "bind": "piece.x" }, "y": { "bind": "piece.y" }, "image": { "bind": "piece.picture" }, "look": "aidyn:menulook/world_piece" },
              "towns": { "parent": "page", "order": 1, "width": "100%", "stack": "Column", "rows": { "bind": "towns", "as": "town" } },
              "town_place": { "parent": "towns", "width": 0, "height": 0 },
              "town": { "parent": "town_place", "x": { "bind": "town.x" }, "y": { "bind": "town.y" }, "image": { "bind": "town.picture" } },
              "ring": { "parent": "page", "order": 2, "x": { "bind": "here.x" }, "y": { "bind": "here.y" }, "visible": { "bind": "here" }, "image": { "bind": "here.picture" }, "look": "aidyn:menulook/world_ring" },
              "side": { "parent": "page", "order": 3, "x": 170, "y": 50, "width": 110, "stack": "Column", "gap": 6 },
              "date": { "parent": "side", "width": "fill", "text": "{season}, day {day}", "wrap": true, "look": "aidyn:menulook/world_text" },
              "places": { "parent": "side", "order": 1, "width": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "places", "as": "place" } },
              "place": { "parent": "places", "width": "fill", "text": "{place.text}", "press": "accept", "look": "aidyn:menulook/theatre_film" },
              "party": { "parent": "side", "order": 2, "text": "Party", "press": "tab.previous", "look": "aidyn:menulook/world_text" },
              "next": { "parent": "side", "order": 3, "text": "Next", "press": "tab.next", "look": "aidyn:menulook/world_text" },
              "close": { "parent": "side", "order": 4, "text": "Close", "press": "back", "look": "aidyn:menulook/world_text" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Journals =>
    [
        new("entries", MenuKind.Journal, "The journal: a page to scroll", "All of the entries one under another, the newest in a colour of its own, which up and down and the wheel scroll.", $$"""
            {
              "book": { "parent": "screen", "at": [0.5, 0.5], "width": 320, "height": 240, "image": "{{MenuImages.Book}}" },
              "entries": { "parent": "book", "x": 64, "y": 34, "width": 180, "height": 165, "stack": "Column", "gap": 6, "rows": { "bind": "entries", "as": "entry" }, "scroll": { "pace": 6 } },
              "old": { "parent": "entries", "width": "fill", "text": "{entry.text}", "wrap": true, "visible": { "bind": "entry.new", "inverted": true }, "look": "aidyn:menulook/journal_entry" },
              "newest": { "parent": "entries", "order": 1, "width": "fill", "text": "{entry.text}", "wrap": true, "visible": { "bind": "entry.new" }, "look": "aidyn:menulook/journal_entry_new" },
              "none": { "parent": "book", "order": 1, "x": 64, "y": 34, "width": 180, "text": "{none}", "wrap": true, "look": "aidyn:menulook/journal_entry" },
              "buttons": { "parent": "book", "order": 2, "x": 60, "y": 208, "stack": "Row", "gap": 12 },
              "close": { "parent": "buttons", "text": "Close", "press": "accept", "look": "aidyn:menulook/journal_entry" },
              "back": { "parent": "buttons", "order": 1, "text": "Back", "press": "back", "look": "aidyn:menulook/journal_entry" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Backdrops =>
    [
        new("book", MenuKind.Backdrop, "A book: its picture with the text on it", "Each book's own picture and colours, with its choices under the text in a list that scrolls.", """
            {
              "page": { "parent": "screen", "at": [0.5, 0.5], "width": 320, "height": 240, "image": { "bind": "picture" }, "look": "aidyn:menulook/backdrop_picture" },
              "words": { "parent": "page", "x": 64, "y": 30, "width": 180, "height": 165, "stack": "Column", "gap": 6 },
              "text": { "parent": "words", "width": "fill", "text": "{text}", "wrap": true, "ink": { "color": { "bind": "color" }, "shadow": { "bind": "shadow" } }, "look": "aidyn:menulook/backdrop_text" },
              "choices": { "parent": "words", "order": 1, "width": "fill", "height": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "choices", "as": "choice" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "choice": { "parent": "choices", "width": "fill", "text": "{choice.text}", "wrap": true, "ink": { "color": { "bind": "color" }, "chosen": { "bind": "pulse.from" }, "pulse": { "bind": "pulse.to" } }, "look": "aidyn:menulook/backdrop_choice" },
              "buttons": { "parent": "page", "order": 1, "x": 64, "y": 200, "stack": "Row", "gap": 12 },
              "on": { "parent": "buttons", "text": "Go on", "press": "accept", "ink": { "color": { "bind": "color" } }, "look": "aidyn:menulook/backdrop_text" },
              "back": { "parent": "buttons", "order": 1, "text": "Back", "press": "back", "visible": { "bind": "help" }, "ink": { "color": { "bind": "color" } }, "look": "aidyn:menulook/backdrop_text" }
            }
            """),
    ];
}
