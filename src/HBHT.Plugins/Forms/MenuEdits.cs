using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What a form does to a menu besides what it's told, so that each of its elements is in a style to be seen in (docs/systems/menus.md#styles).</summary>
public static class MenuEdits
{
    /// <summary>What a new menu's first element is called: one as large as the screen, for all the others to be in.</summary>
    public const string Whole = "screen";

    private static readonly RecordId First = RecordId.Named(RecordTypes.MenuStyle, "original");

    private const int FirstLines = 240;

    /// <summary>Gives a new menu an element that's the whole screen, which is what it shows in its one style, the game's first.</summary>
    public static void Begin(JsonObject menu)
    {
        menu["styles"] = new JsonObject { [First.ToString()] = new JsonObject { ["height"] = FirstLines, ["root"] = Whole } };
        menu["elements"] = new JsonObject { [Whole] = new JsonObject { ["width"] = "100%", ["height"] = "100%" } };
    }

    /// <summary>
    /// Settles what's just been added to a menu: an element is in what the menu shows, or is that where there's nothing; and a style shows what the others do, as tall as its own lines.
    /// </summary>
    internal static void Added(JsonObject menu, FieldPath at, PluginSet plugins)
    {
        if (menu["elements"] is not JsonObject elements || at.In(menu) is not JsonObject made)
            return;
        var styles = menu["styles"] as JsonObject;
        var shown = (styles ?? []).Select(s => (s.Value as JsonObject)?["root"]?.ToString()).FirstOrDefault(r => r is not null && r != at.Name && elements[r] is JsonObject its && its["parent"] is null);
        if (at.Parent!.Text == "elements")
        {
            if (shown is not null)
            {
                made["parent"] = shown;
                return;
            }
            if (styles is not { Count: > 0 })
                menu["styles"] = styles = new JsonObject { [First.ToString()] = new JsonObject { ["height"] = FirstLines } };
            foreach (var its in styles.Select(s => s.Value).OfType<JsonObject>())
                its["root"] = at.Name;
        }
        else if (at.Parent.Text == "styles")
        {
            made["height"] = RecordId.TryParse(at.Name, out var id) && plugins.TryGet<MenuStyleRecord>(id) is { } style ? style.Lines : FirstLines;
            if ((shown ?? elements.FirstOrDefault(e => e.Value is JsonObject its && its["parent"] is null).Key) is { } root)
                made["root"] = root;
        }
    }
}
