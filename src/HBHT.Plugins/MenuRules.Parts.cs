using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a part asks, and what an element that holds one does (docs/systems/menus.md#parts).</content>
internal static partial class MenuRules
{
    private sealed partial class Checker
    {
        /// <summary>What's wrong with what a part is told, by its own record.</summary>
        private IEnumerable<(string, string)> Parameters()
        {
            if (menu.Parameters is not { Count: > 0 } parameters)
                yield break;
            if (menu.Kind != MenuKind.Part)
            {
                yield return ("parameters", $"Only a menu whose kind is {MenuKind.Part} is told anything, by the menu that holds it. This is {_model.What}, which knows what it does by itself.");
                yield break;
            }
            foreach (var (name, its) in parameters)
            {
                if (!Name().IsMatch(name) || name + "." == MenuButtonNames.Prefix)
                    yield return ($"parameters.{name}", $"\"{name}\" can't be a parameter's name: it's letters, digits and _, starting with a letter, and not \"button\".");
                else if (!Enum.IsDefined(its.Kind) || its.Kind == MenuValueKind.Choice)
                    yield return ($"parameters.{name}.kind", $"What a part is told is {string.Join(", ", Enum.GetNames<MenuValueKind>().Where(k => k != nameof(MenuValueKind.Choice)))}, and {name} is a {its.Kind}. What goes by one of a few names is the menu that holds it: tell the part a Flag, or have an element there for each.");
                else if (its is { Kind: MenuValueKind.Command, Otherwise: not null })
                    yield return ($"parameters.{name}.otherwise", $"What {name} asks for is up to the menu that holds the part, so it has no otherwise. Where it isn't told, a press on it does nothing.");
                else if (its.Moves && its.Kind != MenuValueKind.Measure)
                    yield return ($"parameters.{name}.moves", $"Only a {MenuValueKind.Measure} changes all the time, and {name} is a {its.Kind}: take moves out, or make it a {MenuValueKind.Measure}.");
                if (its.Otherwise is { } otherwise && !otherwise.Fits(its.Kind))
                    yield return ($"parameters.{name}.otherwise", $"{name} is {Said(its.Kind)}, and \"{otherwise}\" isn't.");
                else if (IsMissing(its.Otherwise, its.Kind))
                    yield return ($"parameters.{name}.otherwise", $"There's no picture {its.Otherwise}.");
            }
        }

        /// <summary>Whether what's told is a picture that no plugin has. A field that's always an ID is checked with the rest (<see cref="PluginSet.Validate"/>), and this can be words.</summary>
        private bool IsMissing(MenuGiven? given, MenuValueKind kind) => kind == MenuValueKind.Image && given is { } its && its.Fits(kind) && set.FindAsset(RecordId.Parse(its.Text!), "png") is null;

        /// <summary>What's wrong with a part that an element holds, and with an element that's a part's slot.</summary>
        private IEnumerable<(string, string)> Parts(string name, MenuElement e, MenuRows? scope)
        {
            if (e.Slot)
            {
                if (menu.Kind != MenuKind.Part)
                    yield return ("slot", $"Only a part has a slot, for what the menu that holds it puts there, and this is {_model.What}.");
                else if (e.Menu is not null)
                    yield return ("slot", $"{name} holds a part, whose own slot has what's in it. Put an element in {name}, and have that be the slot.");
                else if (menu.Elements.FirstOrDefault(o => o.Value.Slot && o.Key != name && TopOf(o.Key) == TopOf(name)).Key is { } other && string.CompareOrdinal(other, name) < 0)
                    yield return ("slot", $"{other} is the slot already, and what's put in a part goes in one place.");
            }
            if (e.Menu is not { } id)
            {
                if (e.With is { Count: > 0 })
                    yield return ("with", $"{name} holds no part to tell anything: give it a menu, which names one.");
                yield break;
            }
            if (e.Rows is not null)
                yield return ("menu", $"{name} draws a list's rows, so what's in each is an element in it: have one in {name} hold the part.");
            // One that isn't there is a problem of its own.
            if (id.Type != RecordTypes.Menu || set.TryGet<MenuRecord>(id) is not { } part)
                yield break;
            if (part.Kind != MenuKind.Part)
            {
                yield return ("menu", $"{id} is {(Enum.IsDefined(part.Kind) ? MenuModels.Of(part.Kind).What : "a menu of no kind there is")}, which can't be in another menu. What can is a menu whose kind is {MenuKind.Part}.");
                yield break;
            }
            if (RingOf(part) is { } ring)
            {
                yield return ("menu", ring.Count == 1 ? $"{name} holds {id}, which is this part itself." : $"{name} holds {id}, which holds {string.Join(", which holds ", ring.Skip(1))}, and so would go on without end. Take one of them out.");
                yield break;
            }
            foreach (var (told, value) in e.With ?? new Dictionary<string, MenuValue<MenuGiven>>())
            {
                if (part.Parameters?.GetValueOrDefault(told) is not { } its)
                {
                    List<string> names = [.. part.Parameters?.Keys ?? []];
                    yield return ($"with.{told}", names.Count == 0 ? $"{id} is told nothing, so {name} has no use for {told}." : $"{id} has no parameter called \"{told}\".{Forms.TypedPath.Likely(told, names)}");
                }
                else if (value.Bind is not { } bind)
                {
                    if (value.Given is { } given && !given.Fits(its.Kind))
                        yield return ($"with.{told}", $"{told} is {Said(its.Kind)}, and \"{given}\" isn't.");
                    else if (IsMissing(value.Given, its.Kind))
                        yield return ($"with.{told}", $"There's no picture {value.Given}.");
                    else if (its.Kind == MenuValueKind.Command && Refused(name, value.Given?.Text ?? "", scope) is { } refused)
                        yield return ($"with.{told}", refused);
                }
                else if (its.Kind == MenuValueKind.Command)
                    yield return ($"with.{told}.bind", $"{told} is something to ask the game for, which is named and not bound: \"{told}\": \"accept\".");
                else if (Find(bind, scope) is not { } info)
                    yield return ($"with.{told}.bind", Unknown(name, bind, scope, v => Tells(v, its)));
                else if (info.IsMoving && !its.Moves)
                    yield return ($"with.{told}.bind", $"{bind} changes all the time, and {id} doesn't say that {told} may: its parameter needs moves to be true.");
                else if (!Tells(info, its))
                    yield return ($"with.{told}.bind", $"{told} is {Said(its.Kind)}, and {bind} is {Said(info.Kind)}.{Offer(scope, v => Tells(v, its))}");
            }
            foreach (var (needed, its) in part.Parameters ?? new Dictionary<string, MenuParameter>())
            {
                if (its is { Otherwise: null } && its.Kind is not (MenuValueKind.Image or MenuValueKind.Command) && e.With?.ContainsKey(needed) != true)
                    yield return ("with", $"{id} needs to be told {needed}{(its.Label is { Length: > 0 } label ? $" ({label})" : "")}, {Said(its.Kind)}: give {name}'s with one.");
            }
            if (SlotOf(part) is null && menu.Elements.FirstOrDefault(o => o.Value.Parent == name).Key is { } inside)
                yield return ("menu", $"{inside} is in {name}, and {id} has no slot to put it in: have one of the part's elements be its slot, or put {inside} elsewhere.");
            var (count, deep) = SizeOf(part);
            if (Above(name, out _) is { } above && above.Count + 1 + deep > MenuRecord.MostDeep)
                yield return ("menu", $"With what's in {id}, {name} has elements {above.Count + 1 + deep} deep in it, and {MenuRecord.MostDeep} is the most.");
            else if (count > MenuRecord.MostInAll)
                yield return ("menu", $"{id} comes to more than {MenuRecord.MostInAll} elements with all the parts in it, which is the most.");
            foreach (var (across, field) in new[] { (true, "width"), (false, "height") })
            {
                // What's left along a stack is worked out from what's in it (Size).
                var isAlong = e.Stack == (across ? MenuStack.Row : MenuStack.Column);
                if (!IsGiven(e, across, inRow: false) && TopsOf(part).FirstOrDefault(t => KindOf(across ? t.Value.Width : t.Value.Height) is var kind && (kind == MenuSizeKind.Share || kind == MenuSizeKind.Fill && !isAlong)) is { Key: { } top })
                    yield return (field, $"{id}'s {top} is as {(across ? "wide" : "tall")} as the room it's given, and {name} as what's in it, so neither can be worked out. Give {name} a {field}.");
            }
        }

        /// <summary>All of a menu's own elements with those of the parts in it, where that's more than there can be.</summary>
        private IEnumerable<(string, string)> InAll()
        {
            var all = menu.Elements.Count;
            foreach (var e in menu.Elements.Values)
            {
                if (e.Menu is { Type: RecordTypes.Menu } id && set.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part } part && RingOf(part) is null)
                    all += SizeOf(part).Count;
            }
            if (all > MenuRecord.MostInAll)
                yield return ("elements", $"With the parts in it, it has more than {MenuRecord.MostInAll} elements, which is the most.");
        }

        /// <summary>What's in an element is really in: the element, or where that holds a part, the part's slot.</summary>
        private MenuElement? RoomOf(MenuElement? holder) =>
            holder?.Menu is { Type: RecordTypes.Menu } id && set.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part } part && SlotOf(part) is { } slot ? slot : holder;

        private static MenuElement? SlotOf(MenuRecord part) => part.Elements?.Values.FirstOrDefault(o => o is { Slot: true, Menu: null });

        /// <summary>The parts from one in this menu back to one that's there already, which is this menu itself or one on the way, or null where there's no such ring.</summary>
        private List<RecordId>? RingOf(MenuRecord part)
        {
            var clear = new HashSet<RecordId>();
            return From(part, []);

            List<RecordId>? From(MenuRecord at, List<RecordId> way)
            {
                if (at.Id == menu.Id || way.Contains(at.Id))
                    return [.. way, at.Id];
                if (clear.Contains(at.Id))
                    return null;
                List<RecordId> on = [.. way, at.Id];
                foreach (var id in (at.Elements?.Values ?? []).Select(o => o?.Menu).OfType<RecordId>().Distinct())
                {
                    if (id.Type == RecordTypes.Menu && set.TryGet<MenuRecord>(id) is { } next && From(next, on) is { } ring)
                        return ring;
                }
                clear.Add(at.Id);
                return null;
            }
        }

        /// <summary>How many elements a part comes to with the parts in it, counted no further than there can be, and how deep they go. It's in no ring.</summary>
        private (int Count, int Deep) SizeOf(MenuRecord part)
        {
            var known = new Dictionary<RecordId, (int, int)>();
            return Of(part);

            (int Count, int Deep) Of(MenuRecord at)
            {
                if (known.TryGetValue(at.Id, out var there))
                    return there;
                var (count, deep) = (at.Elements.Count, 0);
                foreach (var (name, e) in at.Elements)
                {
                    var own = 1;
                    for (var up = e.Parent; up is not null && own <= MenuRecord.MostDeep && at.Elements.TryGetValue(up, out var above); up = above.Parent)
                        own++;
                    if (e.Menu is { Type: RecordTypes.Menu } id && set.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part } next)
                    {
                        var its = Of(next);
                        (count, own) = (Math.Min(count + its.Count, MenuRecord.MostInAll + 1), own + its.Deep);
                    }
                    deep = Math.Max(deep, own);
                }
                return known[at.Id] = (count, deep);
            }
        }

        private static IEnumerable<KeyValuePair<string, MenuElement>> TopsOf(MenuRecord part) => part.Elements.Where(o => o.Value.Parent is null);

        private string TopOf(string name) => Above(name, out _) is [.., var top] ? top : name;

        /// <summary>Whether a value can be what a parameter is told.</summary>
        private static bool Tells(MenuValueInfo value, MenuParameter to) => (to.Moves || !value.IsMoving) && (value.Kind == to.Kind || to.Kind switch
        {
            MenuValueKind.Text => value.Kind == MenuValueKind.Number,
            MenuValueKind.Measure => value.IsNumeric,
            MenuValueKind.Number => value.Kind == MenuValueKind.Flag,
            _ => false,
        });

        private static string Said(MenuValueKind kind) => kind switch
        {
            MenuValueKind.Text => "words",
            MenuValueKind.Flag => "a flag, true or false",
            MenuValueKind.Image => "a picture, by its ID",
            MenuValueKind.Number => "a whole number",
            MenuValueKind.Choice => "one of a few names",
            MenuValueKind.Command => "what a press asks for",
            _ => "a number",
        };
    }
}
