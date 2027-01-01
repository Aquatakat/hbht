using System.Globalization;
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
        ActorRecord actor => OfParts(actor, set),
        GameRecord game => OfGame(game, set),
        _ => [],
    };

    /// <summary>The game record's menus: one for every kind, and each of the kind it's named for.</summary>
    private static IEnumerable<(string, string)> OfGame(GameRecord game, PluginSet set)
    {
        foreach (var model in MenuModels.Used)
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
            var game = set.TrySingleton<GameRecord>();
            var font = look.Font ?? (look.Slim is MenuSlim.Always ? game?.SlimFont : game?.MainFont);
            if (tall is < 1 or > MenuRecord.MostTextSize)
                yield return ("size", $"A text's size is from 1 to {MenuRecord.MostTextSize} of the menu's units.");
            else if (font is { Type: RecordTypes.Font } its && set.TryGet<FontRecord>(its) is { Sheet: not null })
                yield return ("size", $"{(look.Font is null ? $"The game's {(look.Slim is MenuSlim.Always ? "slim" : "main")} font, {its}," : its.ToString())} is a picture of its letters, so it's always the size it is. Take the size out, or give the look a font made from a font file.");
        }
        if (look.Chosen?.Pulse is { Ticks: < 2 or > MenuRecord.Longest })
            yield return ("chosen.pulse.ticks", $"A pulse, there and back, takes from 2 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
        if (look.Shadow is { } shadow)
        {
            if (look.Color is null)
                yield return ("shadow", "A shadow is under the look's text, and the look has no color for any: give it one, or take the shadow out.");
            else if (Math.Abs((long)shadow.X) > MenuShadow.Furthest || Math.Abs((long)shadow.Y) > MenuShadow.Furthest)
                yield return ("shadow", $"A shadow is at most {MenuShadow.Furthest} of the menu's units from its letters either way.");
        }
        foreach (var problem in OfBox(look.Box, "box").Concat(OfBox(look.Chosen?.Box, "chosen.box")).Concat(OfPicture(look.Picture, "picture")).Concat(OfPicture(look.Chosen?.Picture, "chosen.picture")))
            yield return problem;
        if (look.Buttons is { } buttons)
        {
            if (buttons.Height is < 1 or > MenuRecord.MostTextSize)
                yield return ("buttons.height", $"A button is from 1 to {MenuRecord.MostTextSize} of the menu's units tall.");
            foreach (var (field, name) in (buttons.Pictures?.Keys ?? []).Select(n => ("pictures", n)).Concat((buttons.Colors?.Keys ?? []).Select(n => ("colors", n))))
            {
                if (MenuButtonNames.Problem(name) is { } problem)
                    yield return ($"buttons.{field}.{name}", problem);
            }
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

    private static IEnumerable<(string, string)> OfBox(BoxStyle? given, string path)
    {
        if (given is not { } box)
            yield break;
        foreach (var problem in OfEdges(box.Feather, box.Ramp, box.Corners, path, "fill"))
            yield return problem;
        if (!InRange(box.Border, 0, MostEdge))
            yield return ($"{path}.border", $"A border is from 0 to {MostEdge} pixels wide.");
        if (box.Border > 0 && box.BorderColor is null)
            yield return ($"{path}.borderColor", "A border needs a colour.");
    }

    private static IEnumerable<(string, string)> OfPicture(PictureStyle? given, string path)
    {
        if (given is not { } picture)
            yield break;
        if (picture.Pulse is { Color: null })
            yield return ($"{path}.pulse.color", "A picture's pulse needs a colour to go toward, which it's multiplied by.");
        if (picture.Pulse is { Ticks: < 2 or > MenuRecord.Longest })
            yield return ($"{path}.pulse.ticks", $"A pulse, there and back, takes from 2 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
        foreach (var problem in OfEdges(picture.Feather, picture.Ramp, picture.Corners, path, "picture"))
            yield return problem;
    }

    /// <summary>What a box and a picture both have.</summary>
    /// <param name="what">What a ramp's shares are of.</param>
    private static IEnumerable<(string, string)> OfEdges(BoxSides? feather, IReadOnlyList<float>? ramp, BoxCorners? corners, string path, string what)
    {
        foreach (var problem in OfSides(feather, $"{path}.feather").Concat(OfSides(corners is { } c ? new BoxSides(c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft) : null, $"{path}.corners")))
            yield return problem;
        if (ramp?.Count > BoxStyle.MostSteps)
            yield return ($"{path}.ramp", $"A ramp has at most {BoxStyle.MostSteps} shares, and this has {ramp.Count}.");
        for (var i = 0; i < ramp?.Count; i++)
        {
            if (!InRange(ramp[i], 0, 1))
                yield return ($"{path}.ramp[{i}]", $"A share of the {what} is from 0 to 1.");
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

    /// <summary>What's wrong with a menu over a model that isn't its kind's, for a test's.</summary>
    internal static IEnumerable<(string Path, string Message)> Problems(MenuRecord menu, PluginSet set, MenuModel model) => new Checker(menu, set, model).Problems();

    private sealed partial class Checker(MenuRecord menu, PluginSet set, MenuModel? model = null)
    {
        private readonly MenuModel _model = MenuModels.For(menu, model);

        public IEnumerable<(string Path, string Message)> Problems()
        {
            foreach (var problem in Value("The menu", "fadeIn", menu.FadeIn, null, IsFade, fade).Concat(Value("The menu", "fadeOut", menu.FadeOut, null, IsFade, fade)))
                yield return problem;
            if (menu.Elements.Count == 0)
                yield return ("elements", "It has no elements, so nothing of it would show.");
            if (menu.Elements.Count > MenuRecord.MostElements)
            {
                yield return ("elements", $"A menu has at most {MenuRecord.MostElements} elements, and this has {menu.Elements.Count}.");
                yield break;
            }
            foreach (var problem in Styles().Concat(Parameters()).Concat(InAll()).Concat(Tracks()).Concat(OwnRules()).Concat(LuaRules()))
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
                // One says nothing of styles where it's the same in all of them.
                if (menu.Kind == MenuKind.Part)
                    yield break;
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

            var holder = RoomOf(e.Parent is { } p ? menu.Elements[p] : null);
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
            var scope = above.Prepend(name).Skip(1).Select(a => menu.Elements[a].Rows).FirstOrDefault(r => r is not null);
            foreach (var problem in Bindable("x", e.X, IsFar, far).Concat(Bindable("y", e.Y, IsFar, far)))
                yield return problem;
            foreach (var (field, number) in new[] { ("gap", e.Gap) }.Concat(Sides("padding", e.Padding)).Concat(Sides("margin", e.Margin)))
            {
                if (number is < -MenuRecord.Furthest or > MenuRecord.Furthest)
                    yield return (field, $"{name}'s {field} is at most {MenuRecord.Furthest} pixels either way.");
                else if (number < 0 && (field == "gap" || field.StartsWith("padding", StringComparison.Ordinal)))
                    yield return (field, $"{name}'s {field} can't be below 0. A margin can.");
            }

            // How large it is.
            foreach (var problem in Size(name, e, holder, "width", e.Width, e.MinWidth, e.MaxWidth, across: true).Concat(Size(name, e, holder, "height", e.Height, e.MinHeight, e.MaxHeight, across: false)))
                yield return problem;
            foreach (var (field, bound) in new[] { ("width", e.Width), ("height", e.Height) })
            {
                // What one that's given is refused for is said of its size.
                foreach (var problem in bound is { Bind: not null } ? Bindable(field, bound, s => InRange(s.Value, 0, s.Kind == MenuSizeKind.Share ? 100 : MenuRecord.Furthest), $"from 0 to {MenuRecord.Furthest} pixels, or \"0%\" to \"100%\"") : [])
                    yield return problem;
            }
            foreach (var problem in Bindable("minWidth", e.MinWidth, IsSize, size).Concat(Bindable("maxWidth", e.MaxWidth, IsSize, size)).Concat(Bindable("minHeight", e.MinHeight, IsSize, size))
                .Concat(Bindable("maxHeight", e.MaxHeight, IsSize, size)))
                yield return problem;

            // How it moves.
            if (!InRange(e.Glide, 0, MenuRecord.Longest))
                yield return ("glide", $"{name}'s glide takes from 0 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
            if (!Enum.IsDefined(e.Ease))
                yield return ("ease", $"{name}'s ease is {string.Join(", ", Enum.GetNames<MenuEase>().SkipLast(1))} or {Enum.GetNames<MenuEase>()[^1]}.");
            foreach (var (field, ease) in new[] { ("x", e.EaseBy?.X), ("y", e.EaseBy?.Y), ("width", e.EaseBy?.Width), ("height", e.EaseBy?.Height) })
            {
                if (ease is { } its && !Enum.IsDefined(its))
                    yield return ($"easeBy.{field}", $"{name}'s {field} goes by {string.Join(", ", Enum.GetNames<MenuEase>().SkipLast(1))} or {Enum.GetNames<MenuEase>()[^1]}.");
            }
            if (e.Glide == 0 && (e.Enter is not null ? "enter" : e.EaseBy is not null ? "easeBy" : null) is { } still)
                yield return (still, $"{name} has no glide, so it's where it's to be at once: give it one, for how many ticks it takes, or take its {still} out.");
            if (e.Enter is { } enter)
            {
                foreach (var problem in Bindable("enter.x", enter.X, IsFar, far).Concat(Bindable("enter.y", enter.Y, IsFar, far)).Concat(Bindable("enter.width", enter.Width, IsSize, size)).Concat(Bindable("enter.height", enter.Height, IsSize, size)))
                    yield return problem;
                if (enter.Opacity is { } from && !InRange(from, 0, 1))
                    yield return ("enter.opacity", $"{name} comes in from 0, for nothing of it, to 1.");
            }
            foreach (var problem in Bindable("shift.x", e.Shift?.X, IsFarOff, far).Concat(Bindable("shift.y", e.Shift?.Y, IsFarOff, far)).Concat(Bindable("orbit.angle", e.Orbit?.Angle, IsAngle, angle))
                .Concat(Bindable("orbit.radius", e.Orbit?.Radius, IsRadius, size)).Concat(Bindable("orbit.radiusDown", e.Orbit?.RadiusDown, IsRadius, size)).Concat(Bindable("turn", e.Turn, IsAngle, angle)))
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
                if (_model.List(rows.Bind) is null)
                    yield return ("rows.bind", $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} has no list called \"{rows.Bind}\".{Forms.TypedPath.Likely(rows.Bind, [.. _model.Lists.Select(l => l.Name)])}");
                if (!Name().IsMatch(rows.As))
                    yield return ("rows.as", $"What a row is called is letters, digits and _, starting with a letter, such as \"choice\".");
                else if (rows.As + "." == MenuButtonNames.Prefix)
                    yield return ("rows.as", "{button.use} is the button for a control, so a row can't be called \"button\".");
                else if (_model.Values.Any(v => v.Name == rows.As || v.Name.StartsWith(rows.As + ".", StringComparison.Ordinal)))
                    yield return ("rows.as", $"\"{rows.As}\" already means something in {_model.What}, so a row can't be called that.");
                else if (_model.List(rows.As) is not null)
                    yield return ("rows.as", $"\"{rows.As}\" is a list of {_model.What}'s, so a row can't be called that.");
                if (rows.GapAfter && (e.Stack is null || e.Gap <= 0))
                    yield return ("rows.gapAfter", $"{name} has no gap between its rows for its last to have after it: give it a stack and a gap, or take this out.");
                if (above.Any(a => menu.Elements[a].Rows is not null))
                    yield return ("rows", $"{name} is in a row of {above.First(a => menu.Elements[a].Rows is not null)}'s, and a list can't be in another's row.");
            }

            foreach (var problem in Scrolls(name, e).Concat(Changes(name, e, scope)).Concat(Presses(name, e, scope)).Concat(Parts(name, e, scope)).Concat(Scenes(name, e, scope)))
                yield return problem;

            // What it shows.
            if (e.Visible is { } visible)
            {
                var gate = Find(visible.Bind, scope);
                if (gate is null && _model.List(visible.Bind) is null)
                    yield return ("visible.bind", Unknown(name, visible.Bind, scope, null));
                else if (gate is { IsMoving: true })
                    yield return ("visible.bind", Moves("visible", visible.Bind));
                else if (visible.Is is { Count: 0 })
                    yield return ("visible.is", $"{name}'s visible has nothing in its is, so it would never be there. Take it out, or give it at least one.");
                else if (visible.Is is { } those && gate is { Kind: MenuValueKind.Choice, Names: { } names })
                {
                    foreach (var other in those.Where(o => !names.Contains(o)))
                        yield return ("visible.is", $"{visible.Bind} is never \"{other}\".{Forms.TypedPath.Likely(other, names)}");
                }
                else if (visible.Is is not null && gate is { IsNumeric: false })
                    yield return ("visible.is", $"{visible.Bind} is no number, so it can't be one of those in is.{Offer(scope, v => v is { IsNumeric: true, IsMoving: false } or { Kind: MenuValueKind.Choice })}");
                else if (visible.Is?.FirstOrDefault(i => MenuGate.NumberOf(i) is null) is { } word)
                    yield return ("visible.is", $"{visible.Bind} is a number, and never \"{word}\".");
            }
            foreach (var problem in Bindable("opacity", e.Opacity, o => InRange(o, 0, 1), "from 0, for nothing of it, to 1").Concat(Bindable("tint", e.Tint, _ => true, "")).Concat(Bindable("fill", e.Fill, _ => true, "")))
                yield return problem;
            if (e.Ink is { } ink)
            {
                if (e.Text is null)
                    yield return ("ink", $"{name} has no text of its own, which is all that ink is for: have it on the element that has one.{(e.Fill is null ? " What its box is filled with is fill." : "")}");
                var looks = Looks(e).ToList();
                if (ink.Pulse is not null && looks.Count > 0 && looks.All(l => l.Chosen?.Pulse is null))
                    yield return ("ink.pulse", $"{looks[0].Id} has no pulse for {name}'s ink to be the colour of: give it a chosen.pulse, which says how many ticks it takes.");
                // What a part is held in can be a list's row.
                if (ink.Chosen is not null && menu.Kind != MenuKind.Part && (scope is null || _model.List(scope.Bind) is { HasCursor: false }))
                    yield return ("ink.chosen", $"{name} isn't in the rows of a list with a cursor, so it's never in the cursor's row: its color is all it needs.");
                foreach (var problem in Bindable("ink.color", ink.Color, _ => true, "").Concat(Bindable("ink.pulse", ink.Pulse, _ => true, "")).Concat(Bindable("ink.shadow", ink.Shadow, _ => true, "")).Concat(Bindable("ink.chosen", ink.Chosen, _ => true, ""))
                    .Concat(Bindable("ink.shadowX", ink.ShadowX, IsNear, near)).Concat(Bindable("ink.shadowY", ink.ShadowY, IsNear, near)))
                    yield return problem;
            }
            foreach (var problem in Bindable("look", e.Look, _ => true, ""))
                yield return problem;
            // A picture is one the menu has, or goes by what a look does.
            if (e.Image is { Bind: { } bind, Stops: null, Toward: null } && Find(bind, scope) is var picture && picture is not { Kind: MenuValueKind.Flag or MenuValueKind.Choice })
            {
                if (picture is not { Kind: MenuValueKind.Image })
                    yield return ("image.bind", picture is null ? Unknown(name, bind, scope, MenuValueKind.Image) : $"{bind} isn't a picture, so {name}'s image can't be it.{Offer(scope, MenuValueKind.Image)}");
            }
            else
            {
                foreach (var problem in Bindable("image", e.Image, _ => true, ""))
                    yield return problem;
            }
            if (e.Fill is not null && Looks(e).FirstOrDefault(l => l.Slices is not null) is { } boxed)
                yield return ("fill", $"{name}'s box is drawn from a picture, by {boxed.Id}'s slices, so there's nothing of it to fill: give it a look with a box, or none.");
            if (e.Image is null)
            {
                foreach (var field in new[] { e.Turn is null ? null : "turn", e.Tint is null || e.Fill is not null ? null : "tint", e.Scale is null || e.Map is not null ? null : "scale" }.OfType<string>())
                    yield return (field, $"{name} has no picture of its own{(field == "tint" ? " and no fill" : "")}, which is all that {field} is for: give it an image{(field == "scale" ? " or a map" : $", or have {field} on the element that has one")}.");
            }
            if (e.Scale is { } scale)
            {
                if (!InRange(scale, 0.01f, MostScale))
                    yield return ("scale", $"{name}'s scale is from 0.01 to {MostScale} times the picture's own size.");
                else if (e.Image is not null && e.Map is null && (e.Width is not null || e.Height is not null))
                    yield return ("scale", $"{name} has a {(e.Width is not null ? "width" : "height")}, which its picture is drawn at, so its scale does nothing: take one of them out.");
            }
            if (e.Map is { } map)
            {
                if (!_model.HasMap)
                    yield return ("map", $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} has no minimap to show. Only {string.Join(" and ", MenuModels.All.Where(m => m.HasMap).Select(m => m.What))} has one.");
                if (scope is not null)
                    yield return ("map", $"{name} is in a list's row, and there's one minimap: put it outside the list.");
                var isContent = (MenuValue<MenuSize>? s) => (MenuSize.KindOf(s) ?? MenuSizeKind.Content) == MenuSizeKind.Content;
                if ((isContent(e.Width) ? "width" : isContent(e.Height) ? "height" : null) is { } none)
                    yield return ("map", $"{name} shows the minimap, which has no size of its own: give {name} a {none}.");
                foreach (var problem in Bindable("map.whole", map.Whole, _ => true, ""))
                    yield return problem;
            }
            if (e.Text is { } text)
            {
                var parts = MenuTemplate.Parts(text, out var braces);
                var buttons = parts.Where(t => t.IsName).Select(t => MenuButtonNames.ActionOf(t.Text)).OfType<string>().Distinct().ToList();
                foreach (var action in buttons.Where(a => MenuButtonNames.LabelOf(a) is null && MenuModels.NamedBy(a) is { Type: RecordTypes.Setting } its && set.TryGet<SettingRecord>(its) is { } setting && setting.Control is null))
                    yield return ("text", $"{name} has {{{MenuButtonNames.Prefix}{action}}}, and that setting has no control for the button to be of: give it one.");
                foreach (var action in buttons.Where(a => MenuButtonNames.LabelOf(a) is null && (MenuModels.NamedBy(a) is not { Type: RecordTypes.Setting } its || set.TryGet<SettingRecord>(its) is null)))
                {
                    var near = Forms.TypedPath.Nearest(action, [.. MenuButtonNames.Actions.Select(a => a.Id)]);
                    yield return ("text", $"{name} has {{{MenuButtonNames.Prefix}{action}}}, and the game has no control called \"{action}\".{(near is null ? "" : $" Did you mean {near}?")} There's {string.Join(", ", MenuButtonNames.Actions.Select(a => a.Id))}.");
                }
                if (buttons.Count > MenuButtons.Most)
                    yield return ("text", $"{name}'s text has {buttons.Count} different buttons, and {MenuButtons.Most} is the most.");
                foreach (var part in parts.Where(t => t.IsName && MenuButtonNames.ActionOf(t.Text) is null))
                {
                    if (Find(part.Text, scope) is not { } value)
                        yield return ("text", Unknown(name, part.Text, scope, MenuValueKind.Text));
                    else if (value.Kind is not (MenuValueKind.Text or MenuValueKind.Number) && !value.IsSetting)
                    {
                        yield return ("text", value.Kind == MenuValueKind.Measure ? $"{{{part.Text}}} is a number for a size, a place or a colour to go by, and no text shows it.{Offer(scope, MenuValueKind.Text)}"
                            : $"{{{part.Text}}} is {(value.Kind == MenuValueKind.Image ? "a picture, which goes in image" : value.Kind == MenuValueKind.Color ? "a colour, which goes in ink or tint" : value.Kind == MenuValueKind.Choice ? "a name for visible's is to go by" : "a flag, which goes in visible")}, not text.");
                    }
                }
                if (braces is not null)
                    yield return ("text", $"{braces} Braces go round the name of something the menu knows, such as {{{_model.Values.FirstOrDefault(v => v.Kind == MenuValueKind.Text)?.Name ?? "name"}}}.");
                if (e.Look is null)
                    yield return ("look", $"{name} has text, so it needs a look with a color to draw it in.");
                foreach (var pale in Looks(e).Where(l => l.Color is null && e.Ink?.Color is null))
                    yield return ("look", $"{name} has text, and {pale.Id} has no color to draw it in.");
                if (e is { Wrap: true, Ellipsis: true })
                    yield return ("ellipsis", $"{name}'s text goes on under itself (wrap) or is cut short (ellipsis), not both.");
            }
            IEnumerable<(string, string)> Bindable<T>(string field, MenuValue<T>? value, Func<T, bool> isInRange, string range) where T : struct => Value(name, field, value, scope, isInRange, range);
        }

        /// <summary>Every look that an element can have, of those there are.</summary>
        private IEnumerable<MenuLookRecord> Looks(MenuElement e) => e.Look.All().Distinct().Where(l => l.Type == RecordTypes.MenuLook).Select(set.TryGet<MenuLookRecord>).OfType<MenuLookRecord>();

        private const string far = "at most 4096 pixels either way", size = "from 0 to 4096 pixels", angle = "in degrees, at most 36000 either way", near = "at most 256 pixels either way",
            fade = "from 0 to 3600 whole ticks, and there are 60 in a second";

        /// <summary>The most times its own size a picture is, and the most stops a property has.</summary>
        private const int MostScale = 64, MostStops = 64;

        private static bool IsFar(int number) => number is >= -MenuRecord.Furthest and <= MenuRecord.Furthest;

        private static bool IsFarOff(float number) => InRange(number, -MenuRecord.Furthest, MenuRecord.Furthest);

        private static bool IsNear(int number) => number is >= -MenuShadow.Furthest and <= MenuShadow.Furthest;

        private static bool IsSize(int number) => number is >= 0 and <= MenuRecord.Furthest;

        private static bool IsFade(int ticks) => ticks is >= 0 and <= MenuRecord.Longest;

        private static bool IsTime(int ticks) => ticks is > 0 and <= MenuRecord.Longest;

        private static bool IsRadius(float number) => InRange(number, 0, MenuRecord.Furthest);

        private static bool IsAngle(float number) => InRange(number, -36000, 36000);

        /// <summary>What's wrong with a property that can be bound: a number out of range, a value it can't go by, or stops that aren't in order.</summary>
        private IEnumerable<(string, string)> Value<T>(string name, string field, MenuValue<T>? value, MenuRows? scope, Func<T, bool> isInRange, string range) where T : struct
        {
            if (value is not { } its)
                yield break;
            if (its.Bind is not { } bind)
            {
                if (its.Given is { } given && !isInRange(given))
                    yield return (field, $"{name}'s {field} is {range}.");
                yield break;
            }
            var takesMoving = MenuModels.TakesMoving.Contains(field.Split('.')[0]);
            var isPicked = typeof(T) == typeof(RecordId);
            // One of a few names has stops for those.
            bool Can(MenuValueInfo v) => typeof(T) == typeof(bool) ? v.Kind == MenuValueKind.Flag : isPicked ? v.Kind is MenuValueKind.Flag or MenuValueKind.Choice
                : (v.IsNumeric || v.Kind == MenuValueKind.Choice && MenuValueConverter.HasStops(typeof(T)) || typeof(T) == typeof(Rgba) && v.Kind == MenuValueKind.Color) && (takesMoving || !v.IsMoving);
            // A colour that the game says is what it is, and has no numbers for stops to be at.
            if (typeof(T) == typeof(Rgba) && Find(bind, scope) is { Kind: MenuValueKind.Color })
            {
                if (its.Stops is not null || its.Toward is not null)
                    yield return ($"{field}.{(its.Stops is not null ? "stops" : "toward")}", $"{bind} is a colour already, so {name}'s {field} has no use for stops: take them out.");
                if (its.Given is not null)
                    yield return ($"{field}.otherwise", $"Where there's no {bind}, {name}'s {field} is what it would be with nothing said, so otherwise does nothing: take it out.");
                yield break;
            }
            if (Find(bind, scope) is not { } info)
                yield return ($"{field}.bind", Unknown(name, bind, scope, Can));
            else if (info.IsMoving && !takesMoving)
                yield return ($"{field}.bind", Moves(field, bind));
            else if (!Can(info))
                yield return ($"{field}.bind", $"{bind} is {(typeof(T) == typeof(bool) ? "no flag" : isPicked ? "neither a flag nor one of a few names" : "no number")}, so {name}'s {field} can't go by it.{Offer(scope, Can)}");
            if (its.Given is not null)
                yield return ($"{field}.otherwise", $"There's always a {bind}, so {name}'s {field} has no use for otherwise: take it out. {(MenuValueConverter.HasBetween(typeof(T)) ? "What it is at which number goes in stops." : "")}".TrimEnd());
            if (its.Toward is { Count: > 0 } toward)
            {
                if (Find(bind, scope) is { IsTrack: false })
                    yield return ($"{field}.toward", $"Only a track goes toward a stop, and {bind} is none: take toward out.");
                foreach (var (to, along) in toward)
                {
                    if (menu.Tracks?.GetValueOrDefault(bind)?.Stops?.ContainsKey(to) == false)
                        yield return ($"{field}.toward.{to}", $"{bind} has no stop called \"{to}\".{Forms.TypedPath.Likely(to, [.. menu.Tracks[bind].Stops!.Keys])}");
                    foreach (var problem in Value(name, field, new MenuValue<T>(bind, null, along), scope, isInRange, range))
                        yield return (problem.Item1.Replace(".stops", $".toward.{to}", StringComparison.Ordinal), problem.Item2);
                }
            }
            var names = Find(bind, scope) is { Kind: MenuValueKind.Choice, Names: { } all } ? all : null;
            if (its.Each is { } each)
            {
                if (names is not null)
                    yield return ($"{field}.each", $"{bind} is one of a few names, so there's no so much for each of it: {name}'s {field} needs stops, each as [name, what it is then]. There's {string.Join(", ", names)}.");
                if (its.Stops is not null || its.Toward is not null)
                    yield return ($"{field}.each", $"{name}'s {field} has so much for each of {bind}, or goes by {(its.Stops is not null ? "stops" : "toward")}, not both: take one of them out, by null in a patch.");
                foreach (var (which, amount) in new[] { ("from", its.From), ("each", each) })
                {
                    if (amount is { } much && !InRange(much.Value, -MenuAmount.Furthest, MenuAmount.Furthest))
                        yield return ($"{field}.{which}", $"{name}'s {field} has at most {MenuAmount.Furthest} for each, and from as far, either way.");
                }
                if (its.From is { } from && from.IsShare != each.IsShare)
                    yield return ($"{field}.from", $"{name}'s {field} is from {from}, and has {each} for each of {bind}: they're both pixels or both shares.");
                yield break;
            }
            if (its.From is not null)
                yield return ($"{field}.from", $"{name}'s {field} says what it is while {bind} is 0, and not how much more for each: give it each too, or take from out.");
            if (its.Stops is not { } stops)
            {
                if (names is not null)
                    yield return ($"{field}.stops", $"{bind} is one of a few names, so {name}'s {field} needs stops for them, each as [name, what it is then]. There's {string.Join(", ", names)}.");
                else if (isPicked && Find(bind, scope) is { Kind: MenuValueKind.Flag })
                    yield return ($"{field}.stops", $"{bind} is a flag, so {name}'s {field} needs stops, what it is while that's off and while it's on: [[0, \"{Example(field)}\"], [1, \"{Example(field)}\"]].");
                else if (typeof(T) == typeof(Rgba))
                    yield return ($"{field}.stops", $"{bind} is a number, and {name}'s {field} is a colour: give it stops, such as [[0, [255, 0, 0, 255]], [1, [255, 255, 255, 255]]].");
                yield break;
            }
            if (stops.Count < (names is null ? 2 : 1) || stops.Count > MostStops)
                yield return ($"{field}.stops", $"{name}'s {field} has from 2 to {MostStops} stops, and this has {stops.Count}.");
            for (var i = 0; i < stops.Count; i++)
            {
                var (at, there, called) = stops[i];
                var said = $"Stop {i + 1} of {name}'s {field}";
                if (names is null && called is not null)
                    yield return ($"{field}.stops", $"{said} is at \"{called}\", and {bind} is a number: its stops are at numbers.");
                else if (names is not null && called is null)
                    yield return ($"{field}.stops", $"{said} is at a number, and {bind} is one of a few names: {string.Join(", ", names)}.");
                else if (names is not null)
                {
                    if (!names.Contains(called!))
                        yield return ($"{field}.stops", $"{bind} is never \"{called}\".{Forms.TypedPath.Likely(called!, names)}");
                    else if (stops.Take(i).Any(s => s.Name == called))
                        yield return ($"{field}.stops", $"{name}'s {field} has two stops for {called}: take one of them out.");
                }
                else if (!InRange(at, -MostAt, MostAt))
                    yield return ($"{field}.stops", $"Stop {i + 1} of {name}'s {field} is at no number {bind} could be.");
                else if (isPicked && at is not (0 or 1))
                    yield return ($"{field}.stops", string.Create(CultureInfo.InvariantCulture, $"Stop {i + 1} of {name}'s {field} is at {at}, and {bind} is a flag, which is 0 while it's off and 1 while it's on."));
                else if (i > 0 && at <= stops[i - 1].At)
                    yield return ($"{field}.stops", string.Create(CultureInfo.InvariantCulture, $"Stop {i + 1} of {name}'s {field} is at {at}, and the one before it at {stops[i - 1].At}: they go from the least to the most, and no two are alike."));
                if (there is MenuSize { Kind: MenuSizeKind.Content or MenuSizeKind.Fill } word)
                    yield return ($"{field}.stops", $"Stop {i + 1} of {name}'s {field} is \"{word}\", and there's nothing between that and another: stops are pixels, or shares such as \"50%\".");
                else if (there is MenuSize of && stops[0].Value is MenuSize first && of.Kind != first.Kind && first.Kind is MenuSizeKind.Pixels or MenuSizeKind.Share)
                    yield return ($"{field}.stops", $"Stop {i + 1} of {name}'s {field} is {(of.Kind == MenuSizeKind.Share ? "a share" : "in pixels")}, and the first is {(first.Kind == MenuSizeKind.Share ? "a share" : "in pixels")}: they're all one or the other.");
                else if (!isInRange(there))
                    yield return ($"{field}.stops", $"Stop {i + 1} of {name}'s {field} is out of range: it's {range}.");
            }
        }

        private static string Example(string field) => field == "look" ? "my_mod:menulook/plain" : "my_mod:image/plain";

        /// <summary>The furthest from 0 a stop is at.</summary>
        private const float MostAt = 1e9f;

        private static string Moves(string field, string bind) =>
            $"{bind} changes all the time, and the menu isn't laid out again for it, so {field} can't go by it. What can is {string.Join(", ", MenuModels.TakesMoving.SkipLast(1))} and {MenuModels.TakesMoving[^1]}.";

        /// <summary>What's wrong with how a list scrolls: it needs room that isn't its rows', and to know how wide they are before how tall.</summary>
        private IEnumerable<(string, string)> Scrolls(string name, MenuElement e)
        {
            if (e.Scroll is not { } scroll)
                yield break;
            if (e.Rows is null)
                yield return ("scroll", $"{name} draws no list's rows, so there's nothing to scroll: put scroll on the element that has rows.");
            else if (e.Stack == MenuStack.Row)
                yield return ("scroll", $"{name} puts its rows side by side, and only a list with one row under another scrolls: make its stack Column.");
            else
            {
                if ((MenuSize.KindOf(e.Height) ?? MenuSizeKind.Content) == MenuSizeKind.Content && e.MaxHeight is null)
                    yield return ("scroll", $"{name} is as tall as its rows, so none is ever out of sight: give it a height or a maxHeight.");
                if ((MenuSize.KindOf(e.Width) ?? MenuSizeKind.Content) == MenuSizeKind.Content)
                    yield return ("scroll", $"{name} is as wide as its rows, and those out of sight aren't there to go by: give it a width, such as \"fill\".");
            }
            if (scroll.Pace is { } pace && !(pace > 0 && pace <= MenuRecord.Furthest))
                yield return ("scroll.pace", $"{name} goes more than 0 of the menu's units in a tick, and at most {MenuRecord.Furthest}.");
            if (e.Rows is { } rows && _model.List(rows.Bind) is { } list)
            {
                if (list.HasCursor && scroll.Pace is not null)
                    yield return ("scroll.pace", $"{rows.Bind} has a cursor, and {name} follows it, in so many ticks: a pace is for a list with none, which up and down scroll freely. Give it ticks.");
                else if (!list.HasCursor)
                {
                    if (scroll.Pace is null)
                        yield return ("scroll.pace", $"{rows.Bind} has no cursor for {name} to follow, so it's scrolled freely: give it a pace, which is how many units it goes in a tick while up or down is held.");
                    foreach (var (field, isGiven) in new[] { ("ticks", scroll.Ticks != 0), ("keep", scroll.Keep != default), ("step", scroll.Step is not null), ("carriesCursor", scroll.CarriesCursor) })
                    {
                        if (isGiven)
                            yield return ($"scroll.{field}", $"{rows.Bind} has no cursor, and {name} is scrolled freely, so {field} is nothing to it: take it out.");
                    }
                }
            }
            if (scroll.Ends is < 0 or > MenuRecord.Furthest)
                yield return ("scroll.ends", $"{name} has from 0 to {MenuRecord.Furthest} pixels before its first row and after its last.");
            if (!InRange(scroll.Ticks, 0, MenuRecord.Longest))
                yield return ("scroll.ticks", $"{name} takes from 0 to {MenuRecord.Longest} ticks to scroll, and there are 60 in a second.");
            if (!Enum.IsDefined(scroll.Keep))
                yield return ("scroll.keep", $"{name}'s keep is {string.Join(" or ", Enum.GetNames<MenuKeep>())}.");
            if (scroll.Step is < 1 or > MenuRecord.Furthest)
                yield return ("scroll.step", $"{name} stops at every so many units, from 1 to {MenuRecord.Furthest}.");
        }

        private IEnumerable<(string, string)> Changes(string name, MenuElement e, MenuRows? scope)
        {
            if (e.Change is not { } change)
                yield break;
            if (change.On.Count is 0 or > MenuChange.Most)
                yield return ("change.on", $"{name} changes for from 1 to {MenuChange.Most} values, and this names {change.On.Count}.");
            foreach (var on in change.On)
            {
                var value = Find(on, scope);
                if (value is null && _model.List(on) is null)
                    yield return ("change.on", Unknown(name, on, scope, null));
                else if (value is { IsMoving: true })
                    yield return ("change.on", $"{on} changes all the time, so {name} would never have done changing. Name something that doesn't.");
            }
            if (change.Ticks is { Bind: null, Given: not (> 0 and <= MenuRecord.Longest) })
                yield return ("change.ticks", $"{name} takes more than 0 ticks to change, and at most {MenuRecord.Longest}. There are 60 in a second.");
            foreach (var problem in Value<int>(name, "change.ticks", change.Ticks.Bind is null ? null : change.Ticks, scope, IsTime, $"more than 0 ticks, and at most {MenuRecord.Longest}"))
                yield return problem;
            if (!Enum.IsDefined(change.How))
                yield return ("change.how", $"{name}'s how is {string.Join(" or ", Enum.GetNames<MenuChangeHow>())}.");
            else if (change.How == MenuChangeHow.Slide && change is { X: 0, Y: 0 })
                yield return ("change.how", $"{name} slides, so it needs to know how far: give its change an x, a y or both.");
            else if (change.How == MenuChangeHow.Fade && change is not { X: 0, Y: 0 })
                yield return ("change.how", $"{name} fades where it is, so its change's x and y do nothing: take them out, or have it Slide.");
            foreach (var (field, number) in new[] { ("change.x", change.X), ("change.y", change.Y) })
            {
                if (!IsFar(number))
                    yield return (field, $"{name}'s {field} is {far}.");
            }
        }

        private IEnumerable<(string, string)> Presses(string name, MenuElement e, MenuRows? scope)
        {
            if (e.Press is { } press && Refused(name, press, scope) is { } problem)
                yield return ("press", problem);
        }

        /// <summary>Why an element, or the part that it holds, can't ask for something, or null for what it can.</summary>
        private string? Refused(string name, string press, MenuRows? scope)
        {
            if (_model.Command(press) is not { } command)
            {
                return _model.Commands.Count > 0 ? $"{name} asks for \"{press}\", and {_model.What} can't ask for that.{Forms.TypedPath.Likely(press, [.. _model.Commands.Select(c => c.Name)])}"
                    : $"{name} asks for \"{press}\", and there's nothing that {_model.What} can ask for.{(menu.Kind == MenuKind.Part ? $" Give it a parameter whose kind is {MenuValueKind.Command}, which the menu that holds it says." : "")}";
            }
            return command.Takes == MenuCommandTakes.Row && scope?.Bind != command.List ? $"{name} asks for {press}, which is for one of {command.List}'s rows: put {name} in the element that draws those." : null;
        }

        private static bool IsShare(Vector2 point) => InRange(point.X, 0, 1) && InRange(point.Y, 0, 1);

        private static IEnumerable<(string, int)> Sides(string field, MenuSides? sides) =>
            sides is { } s ? [($"{field}.left", s.Left), ($"{field}.top", s.Top), ($"{field}.right", s.Right), ($"{field}.bottom", s.Bottom)] : [];

        /// <summary>
        /// What's wrong with a size. A share or what's left of a parent that's itself as large as what's in it would go round in a ring, but for what's left along a stack, which has a
        /// size of its own to start from: its content's.
        /// </summary>
        private IEnumerable<(string, string)> Size(string name, MenuElement e, MenuElement? holder, string field, MenuValue<MenuSize>? bindable, MenuValue<int>? min, MenuValue<int>? max, bool across)
        {
            var size = bindable is { Bind: not null } ? null : bindable?.Given;
            if (size is { Kind: MenuSizeKind.Pixels, Value: < 0 or > MenuRecord.Furthest })
                yield return (field, $"{name}'s {field} is from 0 to {MenuRecord.Furthest} pixels.");
            if (size is { Kind: MenuSizeKind.Share } share && !InRange(share.Value, 0, 100))
                yield return (field, $"{name}'s {field} is a share of its parent, from \"0%\" to \"100%\".");
            var (least, most) = across ? ("minWidth", "maxWidth") : ("minHeight", "maxHeight");
            if (max is { Bind: null, Given: { } no } && no < (min is { Bind: null, Given: { } from } ? from : 0) && IsSize(no))
                yield return (most, $"{name}'s {most}, {no}, is less than its {least}, {min?.Given ?? 0}.");
            var kind = MenuSize.KindOf(bindable);
            if (kind is not (MenuSizeKind.Share or MenuSizeKind.Fill) || holder is null || IsGiven(holder, across, inRow: true))
                yield break;
            var said = size?.ToString() ?? bindable!.Value.Each?.ToString() ?? bindable.Value.Stops![0].Value.ToString();
            var along = holder.Rows is null && holder.Stack == (across ? MenuStack.Row : MenuStack.Column);
            if (kind == MenuSizeKind.Fill && along)
                yield break;
            yield return (field, holder.Rows is not null && !IsAcross(holder, across)
                ? $"{name}'s {field} is \"{said}\" of a row of {e.Parent}'s, and a row is as {(across ? "wide" : "tall")} as what's in it. Give {name} a number, or \"content\"."
                : $"{name}'s {field} is \"{said}\" of {e.Parent}, and {e.Parent} is as {(across ? "wide" : "tall")} as what's in it, so neither can be worked out. Give {e.Parent} a {field}, or {name} a number or \"content\".");
        }

        /// <summary>Whether a list's rows are as large as it is this way: as wide in a column, as tall in a row.</summary>
        private static bool IsAcross(MenuElement list, bool across) => list.Stack is null || list.Stack == (across ? MenuStack.Column : MenuStack.Row);

        /// <summary>Whether an element's size one way is known without looking at what's in it.</summary>
        /// <param name="inRow">Whether what's asked is the room of what's in it, which in a list is a row's.</param>
        private static bool IsGiven(MenuElement e, bool across, bool inRow) =>
            !(inRow && e.Rows is not null && !IsAcross(e, across)) && MenuSize.KindOf(across ? e.Width : e.Height) is MenuSizeKind.Pixels or MenuSizeKind.Share or MenuSizeKind.Fill;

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
            scope is not null && name.StartsWith(scope.As + ".", StringComparison.Ordinal) ? _model.List(scope.Bind)?.Value(name[(scope.As.Length + 1)..]) : _model.Value(name) ?? MenuModels.NamedValue(set, menu.Kind, name);

        /// <param name="fits">Which of them there's a use for, or null for all that something can be there by.</param>
        private string Offer(MenuRows? scope, Func<MenuValueInfo, bool>? fits)
        {
            bool Fits(MenuValueInfo v) => fits?.Invoke(v) ?? !v.IsMoving;
            List<string> names = [.. _model.Values.Where(Fits).Select(v => v.Name), .. (scope is null ? null : _model.List(scope.Bind)?.Values)?.Where(Fits).Select(v => $"{scope!.As}.{v.Name}") ?? [],
                .. fits is null ? _model.Lists.Select(l => l.Name) : []];
            return names.Count == 0 ? "" : $" There's {string.Join(", ", names)}.";
        }

        private string Offer(MenuRows? scope, MenuValueKind kind) => Offer(scope, v => Fits(v, kind));

        private static bool Fits(MenuValueInfo value, MenuValueKind kind) => value.Kind == kind || kind == MenuValueKind.Text && value.Kind == MenuValueKind.Number;

        private string Unknown(string element, string name, MenuRows? scope, MenuValueKind kind) => Unknown(element, name, scope, v => Fits(v, kind));

        private string Unknown(string element, string name, MenuRows? scope, Func<MenuValueInfo, bool>? kind)
        {
            if (MenuModels.IsNamed(name))
            {
                return name.StartsWith(MenuModels.FlagPrefix, StringComparison.Ordinal) && !MenuModels.KnowsFlags(menu.Kind)
                    ? $"{element} goes by {name}, and {_model.What} doesn't know the game's flags: only a menu whose kind is {MenuKind.TrekHud} or {MenuKind.Custom} does."
                    : $"{element} goes by \"{name}\", and there's no such {(name.StartsWith(MenuModels.FlagPrefix, StringComparison.Ordinal) ? "flag" : "setting")}: it's the ID without its type, such as {name[..(name.IndexOf('.') + 1)]}my_mod:hints.";
            }
            // A row's own, asked for outside the rows.
            var list = _model.Lists.FirstOrDefault(l => l.Values.Any(v => name.EndsWith("." + v.Name, StringComparison.Ordinal))
                && menu.Elements.Values.Any(e => e.Rows?.Bind == l.Name && name.StartsWith(e.Rows.As + ".", StringComparison.Ordinal)));
            return list is not null && scope is null
                ? $"{element} goes by {name}, which is a row's: only what's in the element that draws {list.Name} has it."
                : $"{element} goes by \"{name}\", and {_model.What} knows nothing called that.{Offer(scope, kind)}";
        }
    }
}
