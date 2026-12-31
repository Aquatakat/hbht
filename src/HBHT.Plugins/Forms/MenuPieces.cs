using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>An element of a menu with all that's in it, copied to be put somewhere else.</summary>
/// <param name="Name">What the element is called, in whose <see cref="Elements"/> it's in nothing.</param>
/// <param name="Height">How many units tall the menu it's from was, which its numbers are of.</param>
/// <param name="Elements">Those, by name, as the menu's JSON had them.</param>
public sealed record MenuCopy(string Name, int Height, JsonObject Elements);

/// <summary>
/// What's done to whole elements of a menu, with what's in them (docs/systems/editor.md#editing-a-menu-by-sight): copied, put somewhere, called something else. Each is done to the menu's JSON, so what can't be
/// read of an element goes along with it. What can't be done is a <see cref="ModEditException"/>, and changes nothing.
/// </summary>
public static partial class MenuPieces
{
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex Name();

    private static JsonObject ElementsOf(JsonObject menu) => menu["elements"] as JsonObject ?? throw new ModEditException("The menu has no elements.");

    private static JsonObject Find(JsonObject menu, string name) => ElementsOf(menu)[name] as JsonObject ?? throw new ModEditException($"There's no {name} in the menu.");

    private static string? ParentOf(JsonNode? element) => (element as JsonObject)?["parent"] is JsonValue v && v.TryGetValue(out string? parent) ? parent : null;

    /// <summary>An element and all that's in it, each after what it's in.</summary>
    public static IReadOnlyList<string> Within(JsonObject menu, string name)
    {
        var elements = ElementsOf(menu);
        var under = elements.Where(e => ParentOf(e.Value) is not null).ToLookup(e => ParentOf(e.Value)!, e => e.Key, StringComparer.Ordinal);
        var (all, there) = (new List<string> { name }, new HashSet<string>(StringComparer.Ordinal) { name });
        for (var i = 0; i < all.Count; i++)
            all.AddRange(under[all[i]].Where(there.Add));
        return all;
    }

    /// <summary>Copies an element with all that's in it.</summary>
    /// <param name="height">How many units tall the menu is where it's copied.</param>
    public static MenuCopy Copy(JsonObject menu, string name, int height)
    {
        _ = Find(menu, name);
        var copied = new JsonObject(Within(menu, name).Select(n => KeyValuePair.Create(n, ElementsOf(menu)[n]?.DeepClone())));
        (copied[name] as JsonObject)!.Remove("parent");
        return new MenuCopy(name, height, copied);
    }

    /// <summary>
    /// Puts what was copied in a menu, each element under a name that's free, and returns what the one that was copied is called there. In a stack it takes its turn, without the place it had. In a menu of
    /// another height its numbers are as many times what they were, so that it's as large on the screen.
    /// </summary>
    /// <param name="parent">What it's to be in, or null for the screen itself.</param>
    /// <param name="height">How many units tall the menu is where it's put.</param>
    /// <param name="off">How far from the place it had it's put, right and down, so that it isn't out of sight over what it was copied from.</param>
    /// <param name="plugins">What has the parts that are held, whose slot can be a stack, and which can be told lengths. With none, nothing is known of those.</param>
    public static string Paste(JsonObject menu, MenuCopy copy, string? parent, int height, int off = 0, PluginSet? plugins = null)
    {
        var elements = ElementsOf(menu);
        if (elements.Count + copy.Elements.Count > MenuRecord.MostElements)
            throw new ModEditException($"A menu has at most {MenuRecord.MostElements} elements, and with these it would have {elements.Count + copy.Elements.Count}.");
        var (isStacked, hasSlot) = (false, menu["kind"]?.ToString() != nameof(MenuKind.Part));
        if (parent is not null)
        {
            var holder = Find(menu, parent);
            isStacked = PartIn(holder, plugins) is { } held && MenuParts.SlotOf(held) is { } room ? room.Stack is not null : holder["stack"] is not null && holder["rows"] is null;
            var isInRow = false;
            var top = parent;
            for (var (at, left) = ((string?)parent, MenuRecord.MostDeep); at is not null && left > 0; at = ParentOf(elements[at]), left--)
                (top, isInRow) = (at, isInRow || (elements[at] as JsonObject)?["rows"] is not null);
            hasSlot |= Within(menu, top).Any(n => (elements[n] as JsonObject)?["slot"] is not null);
            if (isInRow && copy.Elements.FirstOrDefault(e => (e.Value as JsonObject)?["rows"] is not null).Key is { } list)
                throw new ModEditException($"{parent} is in a list's row, and {list} is a list too, which can't be in another's row.");
            if (isInRow && copy.Elements.FirstOrDefault(e => (e.Value as JsonObject)?["scene"] is not null || (e.Value as JsonObject)?["screen"] is not null).Key is { } one)
                throw new ModEditException($"{parent} is in a list's row, and {one} shows {((copy.Elements[one] as JsonObject)!["scene"] is not null ? "a 3D scene" : "one of the game's screens")}, which can't be in one.");
        }
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, _) in copy.Elements)
            names[name] = FreeName(name, n => elements.ContainsKey(n) || names.ContainsValue(n));
        foreach (var (name, value) in copy.Elements)
        {
            var made = (JsonObject)value!.DeepClone();
            if (height != copy.Height)
                Resize(made, (double)height / Math.Max(copy.Height, 1), plugins);
            // What's put in a part goes in one place, and nothing is put in another menu.
            if (hasSlot)
                made.Remove("slot");
            Follow(made, by => names.FirstOrDefault(n => by.StartsWith($"{n.Key}.", StringComparison.Ordinal)) is { Key: { } was, Value: { } now } ? now + by[was.Length..] : by);
            if (name == copy.Name)
            {
                foreach (var field in isStacked ? ["at", "pivot", "x", "y"] : Array.Empty<string>())
                {
                    if (made[field] is not JsonObject)
                        made.Remove(field);
                }
                foreach (var field in off == 0 || isStacked ? [] : new[] { "x", "y" })
                {
                    if (made[field] is null or JsonValue)
                        made[field] = Clamped(((made[field] as JsonValue)?.TryGetValue(out int was) == true ? was : 0) + off);
                }
                if (parent is not null)
                    made.Insert(0, "parent", parent);
            }
            else if (ParentOf(made) is { } holder && names.TryGetValue(holder, out var called))
                made["parent"] = called;
            elements[names[name]] = made;
        }
        return names[copy.Name];
    }

    private static MenuRecord? PartIn(JsonObject element, PluginSet? plugins) =>
        plugins is not null && element["menu"] is JsonValue v && v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id) ? MenuParts.In(plugins, new MenuElement(Menu: id)) : null;

    /// <summary>Puts other names for the elements with scenes that an element's edges go by, each with what comes after it, <c>left_end.left_roller</c>.</summary>
    private static bool Follow(JsonObject element, Func<string, string> call) =>
        (element["clip"] as JsonObject)?["follow"] is JsonObject follow && follow.Select(f => f.Key).ToList().Select(side => Call(follow, side, call)).ToList().Contains(true);

    private static bool Call(JsonObject of, string field, Func<string, string> call)
    {
        if (of[field] is not JsonValue v || !v.TryGetValue(out string? was) || call(was) is var now && now == was)
            return false;
        of[field] = now;
        return true;
    }

    private static int Clamped(int value) => Math.Clamp(value, -MenuRecord.Furthest, MenuRecord.Furthest);

    /// <summary>A name that nothing has: the one that's wanted, or that with a number after it.</summary>
    private static string FreeName(string wanted, Func<string, bool> isTaken)
    {
        if (!isTaken(wanted))
            return wanted;
        var stem = wanted.TrimEnd("0123456789".ToCharArray());
        for (var n = 2; ; n++)
        {
            if (string.Create(CultureInfo.InvariantCulture, $"{stem}{n}") is var free && !isTaken(free))
                return free;
        }
    }

    // What's in the menu's units: the rest are shares, times, names and angles.
    private static readonly string[] Measures = ["x", "y", "width", "height", "minWidth", "maxWidth", "minHeight", "maxHeight", "gap", "padding", "margin", "shift"];

    // The same of what's in a field of its own. A 3D scene's are in the scene's units, or as large as they are in any menu.
    private static readonly (string Field, string[] Measures)[] Inner = [("orbit", ["radius", "radiusDown"]), ("change", ["x", "y"]), ("enter", ["x", "y", "width", "height"]), ("scroll", ["step", "pace", "ends"]), ("ink", ["shadowX", "shadowY"]), ("clip", ["left", "top", "right", "bottom"])];

    private static void Resize(JsonObject element, double times, PluginSet? plugins)
    {
        foreach (var field in Measures)
        {
            if (element[field] is { } value)
                element[field] = Times(value);
        }
        foreach (var (field, measures) in Inner)
        {
            foreach (var one in element[field] is JsonObject its ? measures.Where(m => its[m] is not null) : [])
                element[field]![one] = Times(element[field]![one]);
        }
        // What a part is told can be a length in the part.
        if (element["with"] is JsonObject with && PartIn(element, plugins) is { } part)
        {
            foreach (var told in with.Where(w => w.Value is JsonValue && MenuParts.IsLength(plugins!, part, w.Key)).Select(w => w.Key).ToList())
                with[told] = Times(with[told]);
        }

        JsonNode? Times(JsonNode? value) => value switch
        {
            JsonObject { } o when o[MenuValueConverter.Bind] is not null => new JsonObject(o.Select(f => KeyValuePair.Create(f.Key, (f.Key, f.Value) switch
            {
                (MenuValueConverter.Stops, JsonArray stops) => Stops(stops),
                (MenuValueConverter.From or MenuValueConverter.Each, JsonValue v) => Amount(v),
                (MenuValueConverter.Toward, JsonObject toward) => new JsonObject(toward.Select(t => KeyValuePair.Create(t.Key, t.Value is JsonArray stops ? Stops(stops) : t.Value?.DeepClone()))),
                _ => f.Value?.DeepClone(),
            }))),
            JsonObject sides => new JsonObject(sides.Select(f => KeyValuePair.Create(f.Key, Times(f.Value)))),
            // A line stays a line, however thin.
            JsonValue v when v.TryGetValue(out double number) => JsonValue.Create(Clamped((int)Math.Round(Math.Clamp(number * times, -1e6, 1e6), MidpointRounding.AwayFromZero)) is var made && made == 0 ? Math.Sign(number) : made),
            _ => value?.DeepClone(),
        };

        // So much for each needn't be whole, and a share is one of whatever it's in.
        JsonNode Amount(JsonValue v) => v.TryGetValue(out double number) ? JsonValue.Create(Math.Round(number * times, 4)) : v.DeepClone();

        // Only what it is there, not the number it's there at.
        JsonNode Stops(JsonArray stops) => new JsonArray([.. stops.Select(s => s is JsonArray { Count: 2 } pair ? new JsonArray(pair[0]?.DeepClone(), Times(pair[1])) : s?.DeepClone())]);
    }

    /// <summary>Puts another of an element, with all that's in it, right after it, and returns what that's called.</summary>
    /// <param name="off">How far from it that is, right and down, where no stack places it.</param>
    public static string Duplicate(JsonObject menu, string name, int off, PluginSet? plugins = null) => Paste(menu, Copy(menu, name, 1), ParentOf(Find(menu, name)), 1, off, plugins);

    /// <summary>Takes an element out with all that's in it.</summary>
    public static void TakeOut(JsonObject menu, string name)
    {
        if (RootIn(menu, name) is { } style)
            throw new ModEditException($"{name} is what the menu shows in {style}. Have that show another first, by its root.");
        foreach (var one in Within(menu, name))
            ElementsOf(menu).Remove(one);
    }

    private static string? RootIn(JsonObject menu, string name) =>
        (menu["styles"] as JsonObject)?.FirstOrDefault(s => (s.Value as JsonObject)?["root"] is JsonValue v && v.TryGetValue(out string? root) && root == name).Key;

    /// <summary>Why an element can't be called something, or null where it can.</summary>
    public static string? WhyNotCalled(JsonObject menu, string name) =>
        !Name().IsMatch(name) ? "An element's name is letters, digits and _, starting with a letter."
        : ElementsOf(menu).ContainsKey(name) ? $"There's a {name} in the menu already." : null;

    /// <summary>
    /// Calls an element something else, for all in the menu that names it too: what's in it, the styles that show it, the edges that go by its scene and the transitions that send its part's tracks. It keeps its
    /// place in the file. Other menus that hold this one are <see cref="MenuEdits.Rename"/>'s.
    /// </summary>
    public static void Rename(JsonObject menu, string name, string to)
    {
        _ = Find(menu, name);
        if (name == to)
            return;
        if (WhyNotCalled(menu, to) is { } why)
            throw new ModEditException(why);
        var elements = ElementsOf(menu);
        var at = elements.IndexOf(name);
        var element = elements[name];
        elements.RemoveAt(at);
        elements.Insert(at, to, element);
        foreach (var one in elements.Select(e => e.Value).OfType<JsonObject>().Where(e => ParentOf(e) == name))
            one["parent"] = to;
        foreach (var style in (menu["styles"] as JsonObject)?.Select(s => s.Value).OfType<JsonObject>() ?? [])
        {
            if (style["root"] is JsonValue v && v.TryGetValue(out string? root) && root == name)
                style["root"] = to;
        }
        Follow(menu, $"{name}.", $"{to}.");
    }

    /// <summary>Whether anything in a menu goes by the scene or the tracks of an element whose name with those before it starts so, which is then called something else there.</summary>
    internal static bool Follow(JsonObject menu, string was, string now)
    {
        var elements = (menu["elements"] as JsonObject)?.Select(e => e.Value).OfType<JsonObject>().ToList() ?? [];
        var moves = (menu["transitions"] as JsonObject)?.Select(t => (t.Value as JsonObject)?["moves"]).OfType<JsonArray>().SelectMany(m => m.OfType<JsonObject>()).ToList() ?? [];
        return elements.Select(e => Follow(e, Called)).Concat(moves.Select(m => Call(m, "track", Called))).ToList().Contains(true);

        string Called(string name) => name.StartsWith(was, StringComparison.Ordinal) ? now + name[was.Length..] : name;
    }
}
