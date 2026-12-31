using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What a form does to a menu besides what it's told, so that each of its elements is in a style to be seen in (docs/systems/menus.md#styles).</summary>
public static class MenuEdits
{
    /// <summary>What a new menu's first element is called: one as large as the screen, for all the others to be in.</summary>
    public const string Whole = "screen";

    private static readonly RecordId First = RecordId.Named(RecordTypes.MenuStyle, "original");

    private const int FirstLines = 240;

    private static bool IsPart(JsonObject menu) => menu["kind"]?.ToString() == nameof(MenuKind.Part);

    /// <summary>Gives a new menu an element that's the whole screen, which is what it shows in its one style, the game's first. A part is on no screen, and is the same in every style until it says otherwise.</summary>
    public static void Begin(JsonObject menu)
    {
        if (IsPart(menu))
        {
            menu.Remove("styles");
            menu["elements"] = new JsonObject();
            return;
        }
        menu["styles"] = new JsonObject { [First.ToString()] = new JsonObject { ["height"] = FirstLines, ["root"] = Whole } };
        menu["elements"] = new JsonObject { [Whole] = new JsonObject { ["width"] = "100%", ["height"] = "100%" } };
    }

    /// <summary>Why an element can't be called something else whatever that is, or null where it can: only the mod's own can.</summary>
    public static string? WhyCantRename(RecordForm form, string name) => form.WhyNot
        ?? (form.Record.Namespace != form.Session.Mod!.Id && form.Mark(FieldPath.Root.Field("elements").Entry(name)) is not { Kind: ChangeKind.Added, IsWithin: false }
            ? $"{name} isn't the mod's own, and other mods change it by that name." : null);

    /// <summary>
    /// Calls an element something else, for all that names it, as one step: in the menu itself (<see cref="MenuPieces.Rename"/>), and in those that hold it, whose edges and transitions can go by what's in it. What
    /// a menu's Lua or its commands' ops say isn't changed, as the same word there may be something else's.
    /// </summary>
    /// <returns>Where the old name still is among those, each in words.</returns>
    public static IReadOnlyList<string> Rename(RecordForm form, string name, string to)
    {
        if (form.WhyNot is { } why)
            throw new ModEditException(why);
        var (session, menu) = (form.Session, form.Record);
        var holding = session.Plugins.All<MenuRecord>().Where(m => m.Id != menu).Select(m => (m.Id, Prefixes: MenuParts.PrefixesOf(session.Plugins, m, menu)))
            .Where(m => m.Prefixes.Count > 0 && session.GetJson(m.Id) is { } json && Follow(json, m.Prefixes)).ToList();
        session.Edit($"Rename {name}, in {RecordNames.Of(session.Catalog, menu)}", mod =>
        {
            mod.Change(menu, json => MenuPieces.Rename(json, name, to));
            foreach (var (id, prefixes) in holding)
                mod.Change(id, json => Follow(json, prefixes));
        });
        return name == to ? [] : MenuLuaUses.StillSaying(session, menu, name);

        bool Follow(JsonObject json, IReadOnlyList<string> prefixes) => prefixes.Select(p => MenuPieces.Follow(json, $"{p}{name}.", $"{p}{to}.")).ToList().Contains(true);
    }

    /// <summary>
    /// Makes a copy of a menu that's the mod's own, and has the game use it in that one's place where it used that, all as one step. Returns what it is.
    /// </summary>
    public static RecordId MakeOwn(ModSession session, RecordId menu)
    {
        var mod = session.Mod ?? throw new ModEditException("Open a mod, or make one, to change this.");
        var name = session.Plugins.TryGet<MenuRecord>(menu)?.Label;
        var id = RecordId.Parse($"{mod.Id}:{RecordTypes.Menu}/{RecordNames.KeyFor(session.Plugins, mod.Id, RecordTypes.Menu, menu.Key)}");
        var json = session.Starting(id, menu, name is null ? null : $"{name}, {mod.Manifest.Name}'s");
        var game = RecordTypes.SingletonOf<GameRecord>().SingletonId;
        session.Edit($"Make a copy of {RecordNames.Of(session.Catalog, menu)} to change", m =>
        {
            m.Set(id, json);
            if (session.GetJson(game)?["menus"] is JsonObject menus && menus.FirstOrDefault(u => u.Value?.ToString() == menu.ToString()).Key is { } kind)
                m.Change(game, r => r["menus"]![kind] = id.ToString());
        });
        return id;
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
        // A part that's in no style shows all of its elements.
        var isAll = IsPart(menu) && styles is not { Count: > 0 };
        if (isAll)
            shown = elements.FirstOrDefault(e => e.Key != at.Name && e.Value is JsonObject its && its["parent"] is null).Key;
        if (at.Parent!.Text == "elements")
        {
            if (shown is not null)
            {
                made["parent"] = shown;
                return;
            }
            if (isAll)
                return;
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
