using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a menu of a mod's own asks of what it declares (docs/systems/menus.md#a-menu-of-a-mods-own).</content>
internal static partial class MenuRules
{
    /// <summary>What a value or a command that a menu declares can be called: words of letters, digits and _, with dots between.</summary>
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)*$")]
    private static partial Regex OwnName();

    private const string OwnNameIs = "it's letters, digits and _, starting with a letter, and parts of it can have a dot between them.";

    private sealed partial class Checker
    {
        /// <summary>What's wrong with what a menu declares of itself.</summary>
        private IEnumerable<(string, string)> OwnRules()
        {
            if (menu.Kind != MenuKind.Custom)
            {
                foreach (var (field, isThere) in new[] { ("values", menu.Values is { Count: > 0 }), ("commands", menu.Commands is { Count: > 0 }), ("opens", menu.Opens is { Count: > 0 }), ("heldBy", menu.HeldBy is not null), ("sounds", menu.Sounds is not null) })
                {
                    if (isThere)
                        yield return (field, $"Only a menu whose kind is {MenuKind.Custom} says this. This is {_model.What}, and what it knows and can ask for is the game's.");
                }
                yield break;
            }
            foreach (var problem in Declares("values", menu.Values, MenuModels.Of(MenuKind.Custom), mayMove: false))
                yield return problem;
            if (menu.Commands?.Count > MenuOwnValue.Most)
                yield return ("commands", $"A menu has at most {MenuOwnValue.Most} commands, and this has {menu.Commands.Count}.");
            var buttons = new Dictionary<MenuOwnButton, string>();
            foreach (var (name, its) in menu.Commands ?? new Dictionary<string, MenuOwnCommand>())
            {
                var at = $"commands.{name}";
                if (its is null)
                    continue;
                if (!OwnName().IsMatch(name))
                    yield return (at, $"\"{name}\" can't be a command's name: {OwnNameIs}");
                else if (name == MenuModels.Close)
                    yield return (at, "Every menu can ask for close already, which closes it, whatever it does itself. Call this something else, or \"back\" for what B is to do.");
                if (its.Takes == MenuCommandTakes.Row && (its.List is not { } list || _model.List(list) is null))
                    yield return ($"{at}.list", its.List is null ? $"{name} takes a row, so it has to say of which list." : $"The menu has no list called \"{its.List}\".{Forms.TypedPath.Likely(its.List, [.. _model.Lists.Select(l => l.Name)])}");
                else if (its.Takes != MenuCommandTakes.Row && its.List is not null)
                    yield return ($"{at}.list", $"{name} takes no row, so it has no list: have it take one, or take the list out.");
                if (its.Button is { } button)
                {
                    if (!Enum.IsDefined(button))
                        yield return ($"{at}.button", $"A command's button is {string.Join(", ", Enum.GetNames<MenuOwnButton>())}.");
                    else if (!buttons.TryAdd(button, name))
                        yield return ($"{at}.button", $"{button} does {buttons[button]} already.");
                    else if (its.Takes == MenuCommandTakes.Share)
                        yield return ($"{at}.button", $"{name} goes by how far across an element it was pressed, which a button can't say.");
                    else if (name == MenuModels.Back)
                        yield return ($"{at}.button", "B does back already.");
                }
                else if (name == MenuModels.Back && its.Takes != MenuCommandTakes.Nothing)
                    yield return ($"{at}.takes", "B does back, and says nothing with it.");
                for (var i = 0; i < (its.If?.Count ?? 0); i++)
                {
                    foreach (var problem in RecordRules.OpRules(its.If![i], OpUse.Condition, "a command's if").Concat(RecordRules.LuaRules(its.If[i], set, true)))
                        yield return ($"{at}.if[{i}]", problem);
                }
                foreach (var problem in OpsOf(its.Do, $"{at}.do", "a command's do"))
                    yield return problem;
            }
            foreach (var problem in OpsOf(menu.Opens, "opens", "a menu's opens"))
                yield return problem;
        }

        private IEnumerable<(string, string)> OpsOf(IReadOnlyList<ScriptOp>? ops, string path, string where)
        {
            for (var i = 0; i < (ops?.Count ?? 0); i++)
            {
                foreach (var problem in RecordRules.OpRules(ops![i], OpUse.Trigger, where).Concat(RecordRules.LuaRules(ops[i], set, false)))
                    yield return ($"{path}[{i}]", problem);
                if (BattleEvents.Refuses(ops[i], null) is { } refused)
                    yield return ($"{path}[{i}]", refused);
                // With a menu opened before it, it's that one's.
                if (ops[i] is ScriptOp.MenuSet { Value.Length: > 0 } sets && !ops.Take(i).Any(o => o is ScriptOp.MenuOpen or ScriptOp.MenuClose or ScriptOp.Lua) && SetProblem(menu, sets) is { } wrong)
                    yield return ($"{path}[{i}]", wrong);
            }
        }

        /// <summary>What's wrong with the values that a menu declares.</summary>
        /// <param name="there">What it knows without them.</param>
        /// <param name="mayMove">Whether one can change at every tick.</param>
        private IEnumerable<(string, string)> Declares(string field, IReadOnlyDictionary<string, MenuOwnValue>? values, MenuModel there, bool mayMove)
        {
            if (values?.Count > MenuOwnValue.Most)
                yield return (field, $"A menu declares at most {MenuOwnValue.Most} values, and this has {values.Count}.");
            foreach (var (name, its) in values ?? new Dictionary<string, MenuOwnValue>())
            {
                var at = $"{field}.{name}";
                if (its is null)
                    continue;
                if (!OwnName().IsMatch(name) || name == "button" || name.StartsWith(MenuButtonNames.Prefix, StringComparison.Ordinal) || MenuModels.IsNamed(name))
                    yield return (at, $"\"{name}\" can't be a value's name: {OwnNameIs} What starts with \"button\", \"setting\" or \"flag\" is one of those.");
                else if (there.Value(name) is not null || there.List(name) is not null)
                    yield return (at, $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} knows {name} already, which is the game's: call this something else.");
                if (!Enum.IsDefined(its.Kind))
                {
                    yield return ($"{at}.kind", $"A value is {string.Join(", ", Enum.GetNames<MenuOwnKind>())}.");
                    continue;
                }
                if (its.Moves && !mayMove)
                    yield return ($"{at}.moves", "What an op sets doesn't move: only a value of the menu's Lua can, in own.");
                else if (its.Moves && its.Kind != MenuOwnKind.Measure)
                    yield return ($"{at}.moves", $"Only a {MenuOwnKind.Measure} can change at every tick, and {name} is a {its.Kind}.");
                if (its.Kind != MenuOwnKind.List)
                {
                    foreach (var (its2, isGiven) in new[] { ("row", its.Row is not null), ("rows", its.Rows is not null), ("cursor", its.Cursor), ("key", its.Key is not null) })
                    {
                        if (isGiven)
                            yield return ($"{at}.{its2}", $"Only a {MenuOwnKind.List} has this, and {name} is a {its.Kind}.");
                    }
                    if (its.Start is { } start && Wrong(name, its.Kind, start) is { } wrong)
                        yield return ($"{at}.start", wrong);
                    continue;
                }
                if (its.Start is not null)
                    yield return ($"{at}.start", $"{name} is a list, which starts with its rows.");
                if (its.Row is not { Count: > 0 } row)
                {
                    yield return ($"{at}.row", $"{name} is a list, so it has to say what's in each of its rows: \"row\": {{ \"name\": \"Text\" }}.");
                    continue;
                }
                if (row.Count > MenuOwnValue.Most)
                    yield return ($"{at}.row", $"A row has at most {MenuOwnValue.Most} values, and this has {row.Count}.");
                foreach (var (value, kind) in row)
                {
                    if (!OwnName().IsMatch(value) || value == MenuModels.Chosen)
                        yield return ($"{at}.row.{value}", value == MenuModels.Chosen ? "Every row of a list with a cursor has chosen already, which is whether the cursor is on it." : $"\"{value}\" can't be a value's name: {OwnNameIs}");
                    else if (!Enum.IsDefined(kind) || kind == MenuOwnKind.List)
                        yield return ($"{at}.row.{value}", $"What's in a row is {string.Join(", ", Enum.GetNames<MenuOwnKind>().Where(k => k != nameof(MenuOwnKind.List)))}, and not a list of its own.");
                }
                if (its.Key is { } key && !row.ContainsKey(key))
                    yield return ($"{at}.key", $"{name}'s rows have no \"{key}\".{Forms.TypedPath.Likely(key, [.. row.Keys])}");
                if (RowsProblem(name, its, its.Rows) is { } bad)
                    yield return ($"{at}.rows", bad);
            }
        }

        private string? Wrong(string name, MenuOwnKind kind, MenuGiven given) => Misfit(name, kind, given) ?? (IsMissing(given, MenuOwnValue.KindOf(kind)) ? $"There's no picture {given}." : null);
    }

    private static string SaidOf(MenuOwnKind kind) => kind switch
    {
        MenuOwnKind.Text => "words",
        MenuOwnKind.Flag => "true or false",
        MenuOwnKind.Image => "a picture, by its ID",
        MenuOwnKind.Number => "a whole number",
        MenuOwnKind.List => "a list",
        _ => "a number",
    };

    /// <summary>Why something can't be a value of a kind, or null where it can.</summary>
    private static string? Misfit(string name, MenuOwnKind kind, MenuGiven given) =>
        !given.Fits(MenuOwnValue.KindOf(kind)) ? $"{name} is {SaidOf(kind)}, and {(given.Text is { } text ? $"\"{(text.Length > 60 ? text[..60] + "…" : text)}\"" : given)} isn't."
        : given.Text is { Length: > MenuOwnValue.MostLetters } ? $"{name} is given {given.Text.Length} letters, and {MenuOwnValue.MostLetters} is the most." : null;

    /// <summary>What's wrong with a list's rows, or null.</summary>
    internal static string? RowsProblem(string name, MenuOwnValue its, IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>>? rows)
    {
        if (rows?.Count > MenuOwnValue.MostRows)
            return $"{name} is given {rows.Count} rows, and {MenuOwnValue.MostRows} is the most.";
        for (var i = 0; i < (rows?.Count ?? 0); i++)
        {
            foreach (var (value, given) in rows![i] ?? new Dictionary<string, MenuGiven>())
            {
                if (its.Row?.TryGetValue(value, out var kind) != true)
                    return $"Row {i + 1} of {name} has \"{value}\", which its rows don't.{Forms.TypedPath.Likely(value, [.. its.Row?.Keys ?? []])}";
                if (Misfit($"{value} in row {i + 1} of {name}", kind, given) is { } wrong)
                    return wrong;
            }
        }
        return null;
    }

    /// <summary>Why a menu's value can't be set to something (<see cref="ScriptOp.MenuSet"/>), or null where it can: what validation says, and what the core does as it passes over it.</summary>
    internal static string? SetProblem(MenuRecord menu, ScriptOp.MenuSet to)
    {
        if (to.Value is null || menu.Values is null || !menu.Values.TryGetValue(to.Value, out var its) || its is null)
            return $"{menu.Id} has no value called \"{to.Value}\" that can be set.{Forms.TypedPath.Likely(to.Value ?? "", [.. MenuModels.Declared(menu.Values).Select(v => v.Key)])}";
        if (its.Kind == MenuOwnKind.List)
            return to.To is not null ? $"{to.Value} is a list, which is given rows." : RowsProblem(to.Value, its, to.Rows);
        return to.Rows is not null ? $"{to.Value} is {SaidOf(its.Kind)}, and not a list with rows." : to.To is { } given ? Misfit(to.Value, its.Kind, given) : null;
    }
}
