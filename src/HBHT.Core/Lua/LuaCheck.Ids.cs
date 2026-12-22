using HBHT.Plugins;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Lua;

// The texts that are records' IDs, wherever they are.
public static partial class LuaCheck
{
    private sealed partial class Looking
    {
        /// <summary>The way into a table to where a text is in it.</summary>
        /// <param name="Name">The field, or null where which it is is worked out.</param>
        /// <param name="IsKey">Whether the text is the field's name, not what it holds.</param>
        private readonly record struct Step(string? Name, bool IsKey = false);

        // Deeper into tables than anyone keeps an ID, so that a table put in itself has an end.
        private const int Deepest = 6;

        /// <summary>A text that's an ID no record has. One that isn't an ID may be the start of one, and what another mod may or may not have is for the game to find.</summary>
        private void Id(LuaString text)
        {
            if (RecordId.TryParse(text.Value, out var id) && id.Type != RecordTypes.Lua && _plugins.Contains(id.Namespace) && !RecordNames.IsThere(catalog, id) && IsWhole(text, [], []))
                Say(text, NoSuch(id), Likely(text, id));
        }

        private static string NoSuch(RecordId id) => $"There's no {id}.";

        private LuaFix? Likely(LuaString text, RecordId id)
        {
            if (TypedPath.Nearest(id.Key, [.. catalog.Entries.Where(e => e.Id.Type == id.Type && e.Id.Namespace == id.Namespace && e.Id.Namespace != RecordId.BaseNamespace).Select(e => e.Id.Key)]) is not { } key)
                return null;
            return Instead($"{id.Namespace}:{id.Type}/{key}", text.Start + 1, text.End - 1);
        }

        /// <summary>
        /// Whether a text is an ID wherever it can be seen to go: handed to what takes one, compared with one or looked up by one. One that's joined to something, cut, searched for or shown may be
        /// a part of an ID or no ID at all, and so may one that goes where it can't be followed.
        /// </summary>
        /// <param name="value">What's followed: the text, or a table it's in.</param>
        /// <param name="into">The way to it in the table, or nothing for the text itself.</param>
        /// <param name="seen">What has been followed.</param>
        private bool IsWhole(LuaExpression value, Step[] into, HashSet<(object, string)> seen)
        {
            switch (value.Within)
            {
                case null:
                    return IsWholeAfter(value, into, seen);
                case LuaBrackets brackets:
                    return IsWhole(brackets, into, seen);
                case LuaTableOf table:
                    var at = table.Fields.FindIndex(f => f.Value == value);
                    return at >= 0 ? IsWhole(table, [new Step(table.Fields[at].Name), .. into], seen) : into.Length == 0 && IsWhole(table, [new Step(null, IsKey: true)], seen);
                case LuaField field when field.Of == value:
                    return into.Length > 0 && (source.Assignments.Exists(a => a.Target == field) || IsWholeIn(field, into, seen));
                case LuaField field:
                    // A table's field by the text's name, which it's found by or put in under.
                    return into.Length == 0 && (!source.Assignments.Exists(a => a.Target == field) || IsWholeInside(field.Of, [new Step(null, IsKey: true)], seen));
                case LuaOperation { Operator: "and" or "or" } either:
                    return IsWhole(either, into, seen);
                case LuaOperation { Operator: "==" or "~=" } compared:
                    return into.Length > 0 || IsId(compared.Left == value ? compared.Right : compared.Left);
                case LuaOperation { Operator: "not" }:
                    return true;
                case LuaCallExpression call when call.Method is null && call.Arguments.IndexOf(value) is >= 0 and var argument:
                    return IsWholeGiven(call, argument, into, seen);
                default:
                    return false;
            }
        }

        /// <summary>The same of a field of a table that has the text.</summary>
        private bool IsWholeIn(LuaField field, Step[] into, HashSet<(object, string)> seen)
        {
            if (into[0].IsKey)
                return field.Name is not null || IsId(field.Key);
            // Another field than the one it's in.
            return into[0].Name is { } name && field.Name is { } other && name != other || IsWhole(field, into[1..], seen);
        }

        /// <summary>The same of what a function is given.</summary>
        private bool IsWholeGiven(LuaCallExpression call, int argument, Step[] into, HashSet<(object, string)> seen)
        {
            if (FunctionOf(call.Function) is { } known)
            {
                if (into.Length == 0)
                    return known.FullName == "type" || argument < known.Parameters.Count && known.Parameters[argument].Is == LuaArgument.Id;
                return known.FullName switch
                {
                    "type" => true,
                    "battle.interrupt" => into is [{ Name: "entity", IsKey: false }],
                    // Each name, and what's there, for the loop that it's in.
                    "pairs" or "ipairs" => source.Variables.Where(v => v.Over == call).ToList() is { Count: > 0 } loop && loop.TrueForAll(v => v.Place > 1 || v.Place == 0 != into[0].IsKey || IsWholeOf(v, into[1..], seen)),
                    _ => false,
                };
            }
            return source.FunctionOf(call.Function) is { IsMethod: false } own && argument < own.Parameters.Count && IsWholeOf(own.Parameters[argument], into, seen);
        }

        /// <summary>The same of all that a statement does with something: what a local or a field is made, what's asked and what's handed back.</summary>
        private bool IsWholeAfter(LuaExpression value, Step[] into, HashSet<(object, string)> seen)
        {
            if (source.Variables.Find(v => v.Value == value) is { } local)
                return IsWholeOf(local, into, seen);
            if (source.Assignments.Find(a => a.Value == value).Target is { } target)
            {
                return target switch
                {
                    LuaName { Local: { } to } => IsWholeOf(to, into, seen),
                    LuaName global => IsWholeOf(global.Name, into, seen),
                    LuaField field => IsWholeInside(field.Of, [new Step(field.Name), .. into], seen),
                    _ => false,
                };
            }
            if (source.Functions.Find(f => f.Returns.Contains(value)) is { } function)
                return CallsOf(function) is { } calls && calls.TrueForAll(c => IsWhole(c, into, seen));
            return source.Conditions.Contains(value);
        }

        /// <summary>The same of a table that has the text put in it.</summary>
        private bool IsWholeInside(LuaExpression table, Step[] into, HashSet<(object, string)> seen) => table switch
        {
            // One that goes by another name too, or was handed over, may be used by that.
            LuaName { Local: { Changes: false, Value: LuaTableOf } local } => IsWholeOf(local, into, seen),
            LuaField field => IsWholeInside(field.Of, [new Step(field.Name), .. into], seen),
            _ => false,
        };

        /// <summary>The same wherever a local is used.</summary>
        private bool IsWholeOf(LuaVariable local, Step[] into, HashSet<(object, string)> seen) => IsWholeAt(local, source.Names.Where(n => n.Local == local), into, seen);

        /// <summary>The same wherever a global is.</summary>
        private bool IsWholeOf(string global, Step[] into, HashSet<(object, string)> seen) => IsWholeAt(global, source.Names.Where(n => n.Local is null && n.Name == global), into, seen);

        private bool IsWholeAt(object name, IEnumerable<LuaName> used, Step[] into, HashSet<(object, string)> seen) => into.Length <= Deepest
            && (!seen.Add((name, string.Join('/', into))) || used.Where(n => !source.Assignments.Exists(a => a.Target == n)).All(n => IsWhole(n, into, seen)));

        /// <summary>Every call of a function of the file's own, or null where it's used otherwise, or by what can't be followed.</summary>
        private List<LuaCallExpression>? CallsOf(LuaFunction function)
        {
            var named = source.Names.Where(n => source.FunctionOf(n) == function && !source.Assignments.Exists(a => a.Target == n)).ToList();
            return named.Count > 0 && named.TrueForAll(n => n.Within is LuaCallExpression { Method: null } call && call.Function == n) ? [.. named.Select(n => (LuaCallExpression)n.Within!)] : null;
        }

        /// <summary>Whether something is surely the whole of an ID, or nil: what the event is about, a skill or a spell that's walked, or a local that's only ever one of those.</summary>
        private bool IsId(LuaExpression? value, int deep = 0)
        {
            if (deep > Deepest)
                return false;
            switch (value)
            {
                case LuaBrackets brackets:
                    return IsId(brackets.Inner, deep + 1);
                case LuaConstant { Word: "nil" }:
                    return true;
                case LuaString text:
                    return RecordId.TryParse(text.Value, out _);
                case LuaOperation { Operator: "or" } either:
                    return IsId(either.Left, deep + 1) && IsId(either.Right, deep + 1);
                case LuaField { Name: { } name, Of: LuaName { Local.Kind: LuaVariableKind.Parameter } }:
                    return LuaFacts.Ids.Contains(name);
                case LuaName { Local: { Kind: LuaVariableKind.Local } local }:
                    return source.Assignments.Where(a => a.Target is LuaName to && to.Local == local).Select(a => a.Value).Prepend(local.Value).All(v => IsId(v, deep + 1));
                case LuaName { Local: { Kind: LuaVariableKind.Loop, Place: 1, Over: LuaCallExpression { Function: LuaName { Local: null, Name: "ipairs" or "pairs" }, Arguments: [var list] } } }:
                    return source.ConstantOf(list) is LuaCallExpression asked && FunctionOf(asked.Function) is { FullName: "character.skills" or "character.spells" };
                case LuaName { Local: { Kind: LuaVariableKind.Parameter, Changes: false } given }:
                    // What a function of the file's own is always handed.
                    var of = source.Functions.Find(f => f.Parameters.Contains(given))!;
                    var place = of.Parameters.IndexOf(given);
                    return CallsOf(of) is { } calls && calls.TrueForAll(c => c.Arguments.Count > place && IsId(c.Arguments[place], deep + 1));
                default:
                    return false;
            }
        }
    }
}
