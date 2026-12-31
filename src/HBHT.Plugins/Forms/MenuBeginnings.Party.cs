using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>The Party tab's, those of the windows in its place, and those of what comes up over them.</content>
public static partial class MenuBeginnings
{
    /// <summary>The box that each of the windows is in, with the party along its top, whom a click shows, and the way to the other tabs beside them.</summary>
    private const string Window = """
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 304, "height": 224, "padding": { "left": 8, "top": 8, "right": 8, "bottom": 8 }, "opacity": { "bind": "window.opacity" }, "look": "aidyn:menulook/popup_box" },
              "party": { "parent": "box", "stack": "Row", "gap": 2, "rows": { "bind": "party", "as": "one" } },
              "one": { "parent": "party", "width": 24, "height": 24, "opacity": { "bind": "one.place", "stops": [[0, 1], [1, 0.5]] }, "image": { "bind": "one.portrait" }, "press": "member" },
              "who": { "parent": "box", "order": 1, "x": 108, "width": 90, "stack": "Column" },
              "name": { "parent": "who", "width": "fill", "text": "{member.name}", "ellipsis": true, "look": "aidyn:menulook/popup_message" },
              "health": { "parent": "who", "order": 1, "text": "{member.health.now}/{member.health.most}", "look": "aidyn:menulook/popup_message" },
              "tabs": { "parent": "box", "order": 2, "at": [1, 0], "stack": "Column", "align": [1, 0] },
              "last_tab": { "parent": "tabs", "text": "Last tab", "press": "tab.previous", "look": "aidyn:menulook/popup_message" },
              "next_tab": { "parent": "tabs", "order": 1, "text": "Next tab", "press": "tab.next", "look": "aidyn:menulook/popup_message" },
              "back": { "parent": "box", "order": 3, "at": [1, 1], "text": "Back", "press": "back", "look": "aidyn:menulook/popup_message" },
        """;

    /// <summary>What's said of the row that the cursor is on, down the right.</summary>
    private const string About = """
              "about": { "parent": "box", "order": 5, "at": [1, 0], "y": 28, "width": 132, "height": 160, "stack": "Column", "gap": 2, "clip": {} },
              "about_name": { "parent": "about", "width": "fill", "text": "{about.name}", "wrap": true, "look": "aidyn:menulook/popup_message" },
        """ + "\n";

    /// <summary>A list of the lines that are said of something.</summary>
    /// <param name="its">What the lines are called there: <c>about.</c>, or nothing.</param>
    private static string Lines(string its, string parent) => string.Join(",\n", new[] { "lines", "needs", "totals" }.Select((name, i) => $$"""
              "{{name}}": { "parent": "{{parent}}", "order": {{i + 1}}, "width": "fill", "stack": "Column", "rows": { "bind": "{{its}}{{name}}", "as": "line" } },
              "{{name}}_line": { "parent": "{{name}}", "width": "fill", "stack": "Row", "gap": 4 },
              "{{name}}_says": { "parent": "{{name}}_line", "width": "fill", "text": "{line.text}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "{{name}}_value": { "parent": "{{name}}_line", "order": 1, "text": "{line.value}", "visible": { "bind": "line.value" }, "look": "aidyn:menulook/popup_message" }
        """));

    /// <summary>One of the windows' lists, whose rows have a picture, a name and a number.</summary>
    /// <param name="place">Where it is and how large, and what it's there for.</param>
    private static string List(string bind, string number, string place, string parent = "box")
    {
        var name = bind.Replace('.', '_');
        return $$"""
              "{{name}}": { "parent": "{{parent}}", "order": 4, {{place}}, "stack": "Column", "gap": 2, "rows": { "bind": "{{bind}}", "as": "row" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "{{name}}_row": { "parent": "{{name}}", "width": "fill", "stack": "Row", "gap": 4, "press": "accept" },
              "{{name}}_icon": { "parent": "{{name}}_row", "width": 12, "height": 12, "image": { "bind": "row.icon" } },
              "{{name}}_name": { "parent": "{{name}}_row", "order": 1, "width": "fill", "text": "{row.name}", "ellipsis": true, "look": "aidyn:menulook/popup_answer" },
              "{{name}}_number": { "parent": "{{name}}_row", "order": 2, "text": "{row.{{number}}}", "visible": { "bind": "row.{{number}}" }, "look": "aidyn:menulook/popup_message" },

        """;
    }

    /// <summary>The stats, which have no pictures, with the experience there is under them.</summary>
    private static string StatRows => $$"""
              "stats": { "parent": "box", "order": 4, {{Down + Open("Stats")}}, "stack": "Column", "gap": 8 },
              "stat_rows": { "parent": "stats", "width": "fill", "stack": "Column", "gap": 2, "rows": { "bind": "stats", "as": "row" } },
              "stat": { "parent": "stat_rows", "width": "fill", "stack": "Row", "gap": 4, "press": "accept" },
              "stat_name": { "parent": "stat", "width": "fill", "text": "{row.name}", "ellipsis": true, "look": "aidyn:menulook/popup_answer" },
              "stat_number": { "parent": "stat", "order": 1, "text": "{row.value}", "look": "aidyn:menulook/popup_message" },
              "experience": { "parent": "stats", "order": 1, "width": "fill", "stack": "Column", "rows": { "bind": "experience", "as": "line" } },
              "experience_line": { "parent": "experience", "width": "fill", "text": "{line.label} {line.value}", "ellipsis": true, "look": "aidyn:menulook/popup_message" },
        """;

    /// <summary>The way to the other lists, along the foot.</summary>
    private const string ListTurns = """
              "turns": { "parent": "box", "order": 6, "at": [0, 1], "stack": "Row", "gap": 12 },
              "last_list": { "parent": "turns", "text": "Last list", "press": "list.previous", "look": "aidyn:menulook/popup_message" },
              "next_list": { "parent": "turns", "order": 1, "text": "Next list", "press": "list.next", "look": "aidyn:menulook/popup_message" },
        """ + "\n";

    private static string Open(string list) => $$""", "visible": { "bind": "list", "is": ["{{list}}"] }""";

    private const string Down = "\"y\": 28, \"width\": 144, \"height\": 160";

    private static IReadOnlyList<MenuBeginning> PartyWindows =>
    [
        new("window", MenuKind.Party, "The Party tab: a box with a list and what it's about", "The party along the top, the list that's open down the left, and what there is to say of the row that the cursor is on at the right.",
            $$"""
            {
            {{Window}}
            {{List("items", "count", Down + Open("Inventory"))}}{{List("spells", "rank", Down + Open("Spells"))}}{{List("skills", "value", Down + Open("Skills"))}}
            {{StatRows}}
            {{ListTurns}}{{About}}{{Lines("about.", "about")}}
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Barters =>
    [
        new("barter", MenuKind.Barter, "Loot or a shop: two lists side by side", "What was found or is for sale at the left and what the party has at the right, with what the chosen row costs under them.", $$"""
            {
            {{Window}}
            {{List("pile", "price", "\"y\": 28, \"width\": 140, \"height\": 100")}}{{List("items", "price", "\"x\": 148, \"y\": 28, \"width\": 140, \"height\": 100")}}
              "summary": { "parent": "box", "order": 5, "y": 134, "width": 140, "text": "{summary}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "gold": { "parent": "box", "order": 5, "x": 148, "y": 134, "text": "Gold: {gold}", "look": "aidyn:menulook/popup_message" },
              "appraise": { "parent": "box", "order": 5, "at": [0, 1], "text": "Appraise", "press": "appraise", "visible": { "bind": "shop" }, "look": "aidyn:menulook/popup_message" },
              "about": { "parent": "box", "order": 5, "y": 158, "width": "100%", "height": 34, "stack": "Column", "clip": {} },
            {{Lines("about.", "about")}}
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Trainings =>
    [
        new("training", MenuKind.Training, "Training: what's taught, and what's known", "What the trainer teaches at the left and the member's own at the right, with what the chosen row costs under them.", $$"""
            {
            {{Window}}
            {{List("taught.skills", "value", Left + Open("Skills"))}}{{List("taught.spells", "rank", Left + Open("Spells"))}}{{List("skills", "value", Right + Open("Skills"))}}{{List("spells", "rank", Right + Open("Spells"))}}
              "costs": { "parent": "box", "order": 5, "y": 146, "stack": "Column" },
              "experience": { "parent": "costs", "text": "{cost.experience}", "look": "aidyn:menulook/popup_message" },
              "gold": { "parent": "costs", "order": 1, "text": "{cost.gold}", "look": "aidyn:menulook/popup_message" },
              "left": { "parent": "costs", "order": 2, "text": "{cost.remaining}", "look": "aidyn:menulook/popup_message" },
            {{ListTurns}}
              "about": { "parent": "box", "order": 5, "x": 148, "y": 146, "width": 140, "height": 44, "stack": "Column", "clip": {} },
            {{Lines("about.", "about")}}
            }
            """),
    ];

    private const string Left = "\"y\": 28, \"width\": 140, \"height\": 112", Right = "\"x\": 148, " + Left;

    private static IReadOnlyList<MenuBeginning> AfterBattles =>
    [
        new("spoils", MenuKind.Spoils, "What a battle came to: a list to spend experience on", "What each member earned, who gained a level, and the member's lists to spend it on.", $$"""
            {
            {{Window}}
            {{List("spells", "rank", Down + Open("Spells"))}}{{List("skills", "value", Down + Open("Skills"))}}{{StatRows}}
              "news": { "parent": "box", "order": 5, "at": [1, 0], "y": 28, "width": 132, "stack": "Column", "gap": 6 },
              "earned": { "parent": "news", "width": "fill", "text": "{earned}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "levelled": { "parent": "news", "order": 1, "width": "fill", "stack": "Column", "rows": { "bind": "levelled", "as": "line" } },
              "levelled_line": { "parent": "levelled", "width": "fill", "text": "{line.text}", "ellipsis": true, "look": "aidyn:menulook/popup_answer" },
              "costs": { "parent": "news", "order": 2, "width": "fill", "stack": "Column" },
              "cost": { "parent": "costs", "width": "fill", "text": "{cost.experience}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "left": { "parent": "costs", "order": 1, "width": "fill", "text": "{cost.remaining}", "wrap": true, "look": "aidyn:menulook/popup_message" },
            {{ListTurns}}
              "about_name": { "parent": "news", "order": 3, "width": "fill", "text": "{about.name}", "ellipsis": true, "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> AboutSomething =>
    [
        new("details", MenuKind.Details, "The details: a box in the middle", "What there is to say of an item, a spell, a skill or a stat, line by line under its name.", $$"""
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 220, "maxHeight": 220, "stack": "Column", "gap": 4, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "clip": {}, "look": "aidyn:menulook/popup_box" },
              "head": { "parent": "box", "width": "fill", "stack": "Row", "gap": 6, "visible": { "bind": "name" } },
              "icon": { "parent": "head", "image": { "bind": "icon" } },
              "name": { "parent": "head", "order": 1, "width": "fill", "text": "{name}", "wrap": true, "look": "aidyn:menulook/popup_message" },
            {{Lines("", "box")}}
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Craftings =>
    [
        new("crafting", MenuKind.Crafting, "A skill's popup: a box with a list", "What a skill can make or do, or whom to do it to, in a list that scrolls.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 200, "stack": "Column", "gap": 6, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "aidyn:menulook/popup_box" },
              "title": { "parent": "box", "width": "fill", "text": "{title}", "textAlign": "Center", "look": "aidyn:menulook/popup_message" },
              "rows": { "parent": "box", "order": 1, "width": "fill", "maxHeight": 130, "stack": "Column", "gap": 3, "rows": { "bind": "rows", "as": "row" }, "scroll": { "ticks": 8 }, "ease": "Out" },
              "row": { "parent": "rows", "width": "fill", "stack": "Row", "gap": 6, "press": "accept" },
              "icon": { "parent": "row", "width": 16, "height": 16, "visible": { "bind": "row.icon" }, "image": { "bind": "row.icon" } },
              "portrait": { "parent": "row", "width": 24, "height": 24, "visible": { "bind": "row.portrait" }, "image": { "bind": "row.portrait" } },
              "text": { "parent": "row", "order": 1, "width": "fill", "text": "{row.text}", "ellipsis": true, "look": "aidyn:menulook/popup_answer" },
              "health": { "parent": "row", "order": 2, "text": "{row.health}", "visible": { "bind": "row.health" }, "look": "aidyn:menulook/popup_message" },
              "back": { "parent": "box", "order": 2, "text": "Back", "press": "back", "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> Hints =>
    [
        new("hint", MenuKind.Hint, "The help: a box with its words", "The help that comes up over the Party tab, in a box that a click closes.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "width": 240, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "aidyn:menulook/popup_box" },
              "words": { "parent": "box", "width": "100%", "text": "{text}", "wrap": true, "look": "aidyn:menulook/popup_message" }
            }
            """),
    ];
}
