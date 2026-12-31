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
    public static string Paste(JsonObject menu, MenuCopy copy, string? parent, int height, int off = 0)
    {
        var elements = ElementsOf(menu);
        if (elements.Count + copy.Elements.Count > MenuRecord.MostElements)
            throw new ModEditException($"A menu has at most {MenuRecord.MostElements} elements, and with these it would have {elements.Count + copy.Elements.Count}.");
        var isStacked = false;
        if (parent is not null)
        {
            var holder = Find(menu, parent);
            isStacked = holder["stack"] is not null && holder["rows"] is null;
            var isInRow = false;
            var at = parent;
            for (var left = MenuRecord.MostDeep; at is not null && left > 0; at = ParentOf(elements[at]), left--)
                isInRow |= (elements[at] as JsonObject)?["rows"] is not null;
            if (isInRow && copy.Elements.FirstOrDefault(e => (e.Value as JsonObject)?["rows"] is not null).Key is { } list)
                throw new ModEditException($"{parent} is in a list's row, and {list} is a list too, which can't be in another's row.");
        }
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, _) in copy.Elements)
            names[name] = FreeName(name, n => elements.ContainsKey(n) || names.ContainsValue(n));
        foreach (var (name, value) in copy.Elements)
        {
            var made = (JsonObject)value!.DeepClone();
            if (height != copy.Height)
                Resize(made, (double)height / Math.Max(copy.Height, 1));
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

    private static void Resize(JsonObject element, double times)
    {
        foreach (var field in Measures)
        {
            if (element[field] is { } value)
                element[field] = Times(value);
        }
        if (element["orbit"] is JsonObject orbit)
        {
            foreach (var field in new[] { "radius", "radiusDown" })
            {
                if (orbit[field] is { } value)
                    orbit[field] = Times(value);
            }
        }

        JsonNode? Times(JsonNode? value) => value switch
        {
            JsonObject { } o when o[MenuValueConverter.Bind] is not null => new JsonObject(o.Select(f => KeyValuePair.Create(f.Key, f.Key == MenuValueConverter.Stops && f.Value is JsonArray stops
                // Only what it is there, not the number it's there at.
                ? new JsonArray([.. stops.Select(s => s is JsonArray { Count: 2 } pair ? new JsonArray(pair[0]?.DeepClone(), Times(pair[1])) : s?.DeepClone())]) : f.Value?.DeepClone()))),
            JsonObject sides => new JsonObject(sides.Select(f => KeyValuePair.Create(f.Key, Times(f.Value)))),
            // A line stays a line, however thin.
            JsonValue v when v.TryGetValue(out double number) => JsonValue.Create(Clamped((int)Math.Round(Math.Clamp(number * times, -1e6, 1e6), MidpointRounding.AwayFromZero)) is var made && made == 0 ? Math.Sign(number) : made),
            _ => value?.DeepClone(),
        };
    }

    /// <summary>Puts another of an element, with all that's in it, right after it, and returns what that's called.</summary>
    /// <param name="off">How far from it that is, right and down, where no stack places it.</param>
    public static string Duplicate(JsonObject menu, string name, int off) => Paste(menu, Copy(menu, name, 1), ParentOf(Find(menu, name)), 1, off);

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

    /// <summary>Calls an element something else, for what's in it and for the styles that show it too. It keeps its place in the file.</summary>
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
    }
}
