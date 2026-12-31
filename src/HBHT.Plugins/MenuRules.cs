using System.Numerics;
using System.Text.RegularExpressions;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a menu asks of its elements and its styles together, a menu look of its numbers, a menu style of the looks it replaces, and the game record of the menus it names (docs/systems/menus.md#what-validation-refuses), so that a
/// menu that loads can be laid out and shows what its author meant. Each problem names the element it's in, and says what to write instead.
/// </summary>
internal static partial class MenuRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        // A number for a kind is read, whatever it is.
        MenuRecord menu when !Enum.IsDefined(menu.Kind) => [("kind", $"There's no kind of menu called {menu.Kind}. There's {string.Join(", ", Enum.GetNames<MenuKind>())}.")],
        MenuRecord menu => new Checker(menu, set).Problems(),
        MenuStyleRecord style => OfStyle(style, set),
        MenuLookRecord look => OfLook(look, set),
        GameRecord game => OfGame(game, set),
        _ => [],
    };

    /// <summary>The game record's menus: one for every kind, and each of the kind it's named for.</summary>
    private static IEnumerable<(string, string)> OfGame(GameRecord game, PluginSet set)
    {
        foreach (var model in MenuModels.All)
        {
            if (game.Menus?.TryGetValue(model.Kind, out var id) != true)
                yield return ("menus", $"The game needs a menu for {model.What}: menus.{model.Kind} names it.");
            else if (set.TryGet<MenuRecord>(id) is { } menu && menu.Kind != model.Kind)
                yield return ($"menus.{model.Kind}", $"{id} is a menu of the kind {menu.Kind}, and the one named here is for {model.What}: a menu whose kind is {model.Kind}.");
        }
    }

    // ---- A style -----------------------------------------------------------------------------------------------------------

    private static IEnumerable<(string, string)> OfStyle(MenuStyleRecord style, PluginSet set)
    {
        if (string.IsNullOrWhiteSpace(style.Name))
            yield return ("name", "The player picks a style by its name, so it needs one.");
        if (style.Lines is < MenuStyleRecord.LeastLines or > MenuStyleRecord.MostLines)
            yield return ("lines", $"A style's lines are from {MenuStyleRecord.LeastLines} to {MenuStyleRecord.MostLines}. The game's three are 240, 360 and 480, and more is smaller.");
        foreach (var (look, by) in style.Looks ?? new Dictionary<RecordId, RecordId>())
        {
            if (by == look)
                yield return ($"looks.{look}", $"{look} is in place of itself, which changes nothing: name another look, or take this out.");
            else if (RingOf(style.Looks!, look) is { } ring)
                yield return ($"looks.{look}", $"{ring[0]} gives way to {string.Join(", which gives way to ", ring.Skip(1))}, so there's no telling which is used. Take one of them out.");
            else if (look.Type == RecordTypes.MenuLook && by.Type == RecordTypes.MenuLook && set.TryGet<MenuLookRecord>(look)?.Color is not null && set.TryGet<MenuLookRecord>(by) is { Color: null })
                yield return ($"looks.{look}", $"{by} has no color, and {look} has one for its text: give {by} a color as well.");
        }
    }

    /// <summary>The looks that give way to one another in a ring from one and back to it, or null where they don't.</summary>
    private static List<RecordId>? RingOf(IReadOnlyDictionary<RecordId, RecordId> looks, RecordId from)
    {
        var way = new List<RecordId> { from };
        for (var at = from; looks.TryGetValue(at, out var next) && way.Count <= looks.Count; at = next)
        {
            way.Add(next);
            if (next == from)
                return way;
        }
        return null;
    }

    // ---- A look -----------------------------------------------------------------------------------------------------------

    private static IEnumerable<(string, string)> OfLook(MenuLookRecord look, PluginSet set)
    {
        if (look is { Box: not null, Slices: not null })
            yield return ("slices", "A look's box is drawn by its numbers (box) or from a picture (slices), not both: take one out, by null in a patch.");
        if (look.Size is { } tall)
        {
            var font = look.Font ?? set.TrySingleton<GameRecord>()?.MainFont;
            if (tall is < 1 or > MenuRecord.MostTextSize)
                yield return ("size", $"A text's size is from 1 to {MenuRecord.MostTextSize} of the menu's units.");
            else if (font is { Type: RecordTypes.Font } its && set.TryGet<FontRecord>(its) is { Sheet: not null })
                yield return ("size", $"{(look.Font is null ? $"The game's main font, {its}," : its.ToString())} is a picture of its letters, so it's always the size it is. Take the size out, or give the look a font made from a font file.");
        }
        if (look.Chosen?.Pulse is { Ticks: < 2 or > MenuRecord.Longest })
            yield return ("chosen.pulse.ticks", $"A pulse, there and back, takes from 2 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
        if (look.Box is { } box)
        {
            foreach (var problem in OfEdges(box.Feather, box.Ramp, box.Corners, "box"))
                yield return problem;
            if (!InRange(box.Border, 0, MostEdge))
                yield return ("box.border", $"A border is from 0 to {MostEdge} pixels wide.");
            if (box.Border > 0 && box.BorderColor is null)
                yield return ("box.borderColor", "A border needs a colour.");
        }
        if (look.Picture is { } picture)
        {
            foreach (var problem in OfEdges(picture.Feather, picture.Ramp, picture.Corners, "picture"))
                yield return problem;
        }
        if (look.Slices is { } slices)
        {
            foreach (var problem in OfSides(slices.Cuts, "slices.cuts"))
                yield return problem;
            if (slices.Cuts is { } cuts && set.ImageSize(slices.Image) is { Width: > 0 } size && (cuts.Left + cuts.Right > size.Width || cuts.Top + cuts.Bottom > size.Height))
                yield return ("slices.cuts", $"The picture is {size.Width} × {size.Height} pixels, and the cuts take more of it than there is.");
        }
    }

    /// <summary>The widest a feather, a border or a corner is.</summary>
    private const int MostEdge = 256;

    /// <summary>What a box and a picture both have.</summary>
    private static IEnumerable<(string, string)> OfEdges(BoxSides? feather, IReadOnlyList<float>? ramp, BoxCorners? corners, string path)
    {
        foreach (var problem in OfSides(feather, $"{path}.feather").Concat(OfSides(corners is { } c ? new BoxSides(c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft) : null, $"{path}.corners")))
            yield return problem;
        if (ramp?.Count > BoxStyle.MostSteps)
            yield return ($"{path}.ramp", $"A ramp has at most {BoxStyle.MostSteps} shares, and this has {ramp.Count}.");
        for (var i = 0; i < ramp?.Count; i++)
        {
            if (!InRange(ramp[i], 0, 1))
                yield return ($"{path}.ramp[{i}]", $"A share of the {(path == "box" ? "fill" : path)} is from 0 to 1.");
        }
    }

    private static IEnumerable<(string, string)> OfSides(BoxSides? sides, string path)
    {
        if (sides is { } s && !(InRange(s.Left, 0, MostEdge) && InRange(s.Top, 0, MostEdge) && InRange(s.Right, 0, MostEdge) && InRange(s.Bottom, 0, MostEdge)))
            yield return (path, $"Each is from 0 to {MostEdge} pixels.");
    }

    // Not one is in the range of a number that isn't one, as 1e999 is read.
    private static bool InRange(float value, float least, float most) => value >= least && value <= most;

    // ---- A menu ------------------------------------------------------------------------------------------------------------

    /// <summary>What an element's name can be: it's part of the path a patch, a problem and a conflict say it by.</summary>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex Name();

    private sealed class Checker(MenuRecord menu, PluginSet set)
    {
        private readonly MenuModel _model = MenuModels.Of(menu.Kind);

        public IEnumerable<(string Path, string Message)> Problems()
        {
            if (!InRange(menu.FadeIn, 0, MenuRecord.Longest))
                yield return ("fadeIn", $"A fade takes from 0 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
            if (!InRange(menu.FadeOut, 0, MenuRecord.Longest))
                yield return ("fadeOut", $"A fade takes from 0 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
            if (menu.Elements.Count == 0)
                yield return ("elements", "It has no elements, so nothing of it would show.");
            if (menu.Elements.Count > MenuRecord.MostElements)
            {
                yield return ("elements", $"A menu has at most {MenuRecord.MostElements} elements, and this has {menu.Elements.Count}.");
                yield break;
            }
            foreach (var problem in Styles())
                yield return problem;
            foreach (var (name, element) in menu.Elements)
            {
                foreach (var (field, message) in Of(name, element))
                    yield return (field.Length == 0 ? $"elements.{name}" : $"elements.{name}.{field}", message);
            }
        }

        private IEnumerable<(string, string)> Styles()
        {
            if (menu.Styles is not { Count: > 0 } styles)
            {
                yield return ("styles", "It's in none of the styles the player can pick, so there's nothing to show of it: give it at least one, with its height and the element that's its root.");
                yield break;
            }
            var tops = menu.Elements.Where(e => e.Value.Parent is null).Select(e => e.Key).ToList();
            foreach (var (style, its) in styles)
            {
                if (menu.Resolution == MenuResolution.Lines && its.Height is < MenuStyleRecord.LeastLines or > MenuStyleRecord.MostLines)
                    yield return ($"styles.{style}.height", $"A menu whose resolution is Lines is from {MenuStyleRecord.LeastLines} to {MenuStyleRecord.MostLines} lines tall, and this is {its.Height}. One that's Native can have a height of up to {MenuRecord.MostHeight}.");
                else if (its.Height is < MenuRecord.LeastHeight or > MenuRecord.MostHeight)
                    yield return ($"styles.{style}.height", $"A menu is from {MenuRecord.LeastHeight} to {MenuRecord.MostHeight} units tall, and this is {its.Height}.");
                if (!menu.Elements.TryGetValue(its.Root, out var root))
                    yield return ($"styles.{style}.root", $"The menu has no element called \"{its.Root}\".{Forms.TypedPath.Likely(its.Root, tops)}");
                else if (root.Parent is { } parent && parent != its.Root && menu.Elements.ContainsKey(parent))
                    yield return ($"styles.{style}.root", $"{its.Root} is in {parent}, and the root is an element that's in no other: {(tops.Count > 0 ? string.Join(" or ", tops) : $"take out {its.Root}'s parent")}.");
            }
        }

        private IEnumerable<(string Field, string Message)> Of(string name, MenuElement e)
        {
            if (!Name().IsMatch(name))
                yield return ("", $"\"{name}\" can't be an element's name: it's letters, digits and _, starting with a letter.");

            // Where it is. What's wrong with its place among the others says enough of it.
            if (e.Parent is { } parent && !menu.Elements.ContainsKey(parent))
            {
                yield return ("parent", $"{name} is in \"{parent}\", and the menu has no element called that.");
                yield break;
            }
            var above = Above(name, out var ring);
            if (ring is not null)
            {
                yield return ("parent", ring == name && e.Parent == name ? $"{name} can't be in itself." : $"{name} is in {e.Parent}, which is in {name} in its turn, so neither is anywhere.");
                yield break;
            }
            if (above is null)
                yield break;
            if (above.Count >= MenuRecord.MostDeep)
                yield return ("parent", $"{name} is {above.Count + 1} elements deep, and {MenuRecord.MostDeep} is the most.");

            var holder = e.Parent is { } p ? menu.Elements[p] : null;
            var isStacked = holder is { Stack: not null, Rows: null };
            foreach (var (field, point) in new[] { ("at", e.At), ("pivot", e.Pivot) })
            {
                if (point is null)
                    continue;
                if (isStacked)
                    yield return (field, $"{e.Parent} is a stack, which places what's in it one after another, so {name} has no {field} of its own: {e.Parent}'s align places them all, and x and y move this one.");
                else if (!IsShare(point.Value))
                    yield return (field, $"{name}'s {field} is a share of the way across and down, each from 0 to 1, such as [0.5, 1] for the middle of the bottom. x and y are the pixels.");
            }
            foreach (var (field, number) in new[] { ("x", e.X), ("y", e.Y), ("gap", e.Gap) }.Concat(Sides("padding", e.Padding)).Concat(Sides("margin", e.Margin)))
            {
                if (number is < -MenuRecord.Furthest or > MenuRecord.Furthest)
                    yield return (field, $"{name}'s {field} is at most {MenuRecord.Furthest} pixels either way.");
                else if (number < 0 && (field == "gap" || field.StartsWith("padding", StringComparison.Ordinal)))
                    yield return (field, $"{name}'s {field} can't be below 0. A margin can.");
            }

            // How large it is.
            foreach (var problem in Size(name, e, holder, "width", e.Width, e.MinWidth, e.MaxWidth, across: true).Concat(Size(name, e, holder, "height", e.Height, e.MinHeight, e.MaxHeight, across: false)))
                yield return problem;

            // What it does with what's in it.
            if (e.Stack is null && e.Gap != 0)
                yield return ("gap", $"{name} isn't a stack, so it has no gap: give it a stack, Row or Column.");
            if (e.Align is { } align)
            {
                if (e.Stack is null)
                    yield return ("align", $"{name} isn't a stack, so it lines nothing up: give it a stack, Row or Column, or what's in it an at.");
                else if (!IsShare(align))
                    yield return ("align", $"{name}'s align is a share of the room left across and down, each from 0 to 1.");
            }
            if (e.Rows is { } rows)
            {
                if (e.Stack is null)
                    yield return ("stack", $"{name} draws a list's rows, so it needs a stack to put them in: Column for one under another, or Row.");
                if (_model.List(rows.Bind) is null)
                    yield return ("rows.bind", $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} has no list called \"{rows.Bind}\".{Forms.TypedPath.Likely(rows.Bind, [.. _model.Lists.Select(l => l.Name)])}");
                if (!Name().IsMatch(rows.As))
                    yield return ("rows.as", $"What a row is called is letters, digits and _, starting with a letter, such as \"choice\".");
                else if (_model.Values.Any(v => v.Name == rows.As || v.Name.StartsWith(rows.As + ".", StringComparison.Ordinal)))
                    yield return ("rows.as", $"\"{rows.As}\" already means something in {_model.What}, so a row can't be called that.");
                if (above.Any(a => menu.Elements[a].Rows is not null))
                    yield return ("rows", $"{name} is in a row of {above.First(a => menu.Elements[a].Rows is not null)}'s, and a list can't be in another's row.");
            }

            // What it shows.
            var scope = above.Prepend(name).Skip(1).Select(a => menu.Elements[a].Rows).FirstOrDefault(r => r is not null);
            if (e.Visible is { } visible && Find(visible.Bind, scope) is null && _model.List(visible.Bind) is null)
                yield return ("visible.bind", Unknown(name, visible.Bind, scope, null));
            if (e.Opacity is { } opacity && !InRange(opacity, 0, 1))
                yield return ("opacity", $"{name}'s opacity is from 0, for nothing of it, to 1.");
            if (e.Image is { Bind: { } bind } && Find(bind, scope) is var picture && picture is not { Kind: MenuValueKind.Image })
                yield return ("image.bind", picture is null ? Unknown(name, bind, scope, MenuValueKind.Image) : $"{bind} isn't a picture, so {name}'s image can't be it.{Offer(scope, MenuValueKind.Image)}");
            if (e.Text is { } text)
            {
                var parts = MenuTemplate.Parts(text, out var braces);
                foreach (var part in parts.Where(t => t.IsName))
                {
                    if (Find(part.Text, scope) is not { } value)
                        yield return ("text", Unknown(name, part.Text, scope, MenuValueKind.Text));
                    else if (value.Kind is not (MenuValueKind.Text or MenuValueKind.Number))
                        yield return ("text", $"{{{part.Text}}} is {(value.Kind == MenuValueKind.Image ? "a picture, which goes in image" : "a flag, which goes in visible")}, not text.");
                }
                if (braces is not null)
                    yield return ("text", $"{braces} Braces go round the name of something the menu knows, such as {{{_model.Values.First(v => v.Kind == MenuValueKind.Text).Name}}}.");
                if (e.Look is not { } look)
                    yield return ("look", $"{name} has text, so it needs a look with a color to draw it in.");
                else if (look.Type == RecordTypes.MenuLook && set.TryGet<MenuLookRecord>(look) is { Color: null })
                    yield return ("look", $"{name} has text, and {look} has no color to draw it in.");
                if (e is { Wrap: true, Ellipsis: true })
                    yield return ("ellipsis", $"{name}'s text goes on under itself (wrap) or is cut short (ellipsis), not both.");
            }
        }

        private static bool IsShare(Vector2 point) => InRange(point.X, 0, 1) && InRange(point.Y, 0, 1);

        private static IEnumerable<(string, int)> Sides(string field, MenuSides? sides) =>
            sides is { } s ? [($"{field}.left", s.Left), ($"{field}.top", s.Top), ($"{field}.right", s.Right), ($"{field}.bottom", s.Bottom)] : [];

        /// <summary>
        /// What's wrong with a size. A share or what's left of a parent that's itself as large as what's in it would go round in a ring, but for what's left along a stack, which has a
        /// size of its own to start from: its content's.
        /// </summary>
        private IEnumerable<(string, string)> Size(string name, MenuElement e, MenuElement? holder, string field, MenuSize? size, int least, int? most, bool across)
        {
            if (size is { Kind: MenuSizeKind.Pixels, Value: < 0 or > MenuRecord.Furthest })
                yield return (field, $"{name}'s {field} is from 0 to {MenuRecord.Furthest} pixels.");
            if (size is { Kind: MenuSizeKind.Share } share && !InRange(share.Value, 0, 100))
                yield return (field, $"{name}'s {field} is a share of its parent, from \"0%\" to \"100%\".");
            var (min, max) = across ? ("minWidth", "maxWidth") : ("minHeight", "maxHeight");
            if (least is < 0 or > MenuRecord.Furthest)
                yield return (min, $"{name}'s {min} is from 0 to {MenuRecord.Furthest} pixels.");
            if (most is < 0 or > MenuRecord.Furthest)
                yield return (max, $"{name}'s {max} is from 0 to {MenuRecord.Furthest} pixels.");
            else if (most < least)
                yield return (max, $"{name}'s {max}, {most}, is less than its {min}, {least}.");
            if (size?.Kind is not (MenuSizeKind.Share or MenuSizeKind.Fill) || holder is null || IsGiven(holder, across, inRow: true))
                yield break;
            var along = holder.Rows is null && holder.Stack == (across ? MenuStack.Row : MenuStack.Column);
            if (size.Value.Kind == MenuSizeKind.Fill && along)
                yield break;
            yield return (field, holder.Rows is not null && !IsAcross(holder, across)
                ? $"{name}'s {field} is \"{size}\" of a row of {e.Parent}'s, and a row is as {(across ? "wide" : "tall")} as what's in it. Give {name} a number, or \"content\"."
                : $"{name}'s {field} is \"{size}\" of {e.Parent}, and {e.Parent} is as {(across ? "wide" : "tall")} as what's in it, so neither can be worked out. Give {e.Parent} a {field}, or {name} a number or \"content\".");
        }

        /// <summary>Whether a list's rows are as large as it is this way: as wide in a column, as tall in a row.</summary>
        private static bool IsAcross(MenuElement list, bool across) => list.Stack == (across ? MenuStack.Column : MenuStack.Row);

        /// <summary>Whether an element's size one way is known without looking at what's in it.</summary>
        /// <param name="inRow">Whether what's asked is the room of what's in it, which in a list is a row's.</param>
        private static bool IsGiven(MenuElement e, bool across, bool inRow) =>
            !(inRow && e.Rows is not null && !IsAcross(e, across)) && (across ? e.Width : e.Height)?.Kind is MenuSizeKind.Pixels or MenuSizeKind.Share or MenuSizeKind.Fill;

        /// <summary>The elements it's in, the nearest first. Null where one of them is in one there isn't or in a ring it's not part of, which is said of that one.</summary>
        private List<string>? Above(string name, out string? ring)
        {
            ring = null;
            var above = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal) { name };
            for (var at = menu.Elements[name].Parent; at is not null; at = menu.Elements[at].Parent)
            {
                if (!menu.Elements.ContainsKey(at))
                    return null;
                if (!seen.Add(at))
                {
                    if (at == name)
                        ring = at;
                    return null;
                }
                above.Add(at);
            }
            return above;
        }

        /// <summary>A value by its name, a row's among them where it's in one.</summary>
        private MenuValueInfo? Find(string name, MenuRows? scope) =>
            scope is not null && name.StartsWith(scope.As + ".", StringComparison.Ordinal) ? _model.List(scope.Bind)?.Values.FirstOrDefault(v => v.Name == name[(scope.As.Length + 1)..]) : _model.Value(name);

        private IEnumerable<string> Names(MenuRows? scope, MenuValueKind? kind) => _model.Values.Where(v => Fits(v, kind)).Select(v => v.Name)
            .Concat(scope is null ? [] : (_model.List(scope.Bind)?.Values ?? []).Where(v => Fits(v, kind)).Select(v => $"{scope.As}.{v.Name}"))
            .Concat(kind is null ? _model.Lists.Select(l => l.Name) : []);

        private static bool Fits(MenuValueInfo value, MenuValueKind? kind) => kind is null || value.Kind == kind || kind == MenuValueKind.Text && value.Kind == MenuValueKind.Number;

        private string Offer(MenuRows? scope, MenuValueKind? kind) => $" There's {string.Join(", ", Names(scope, kind))}.";

        private string Unknown(string element, string name, MenuRows? scope, MenuValueKind? kind)
        {
            // A row's own, asked for outside the rows.
            var list = _model.Lists.FirstOrDefault(l => l.Values.Any(v => name.EndsWith("." + v.Name, StringComparison.Ordinal))
                && menu.Elements.Values.Any(e => e.Rows?.Bind == l.Name && name.StartsWith(e.Rows.As + ".", StringComparison.Ordinal)));
            return list is not null && scope is null
                ? $"{element} goes by {name}, which is a row's: only what's in the element that draws {list.Name} has it."
                : $"{element} goes by \"{name}\", and {_model.What} knows nothing called that.{Offer(scope, kind)}";
        }
    }
}
