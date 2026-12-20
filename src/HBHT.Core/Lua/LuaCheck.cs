using System.Globalization;
using System.Text.RegularExpressions;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lua;

/// <summary>What would put a mistake right: other text in its place, or what an op that calls the handler is to say.</summary>
/// <param name="Text">What to call it, for a button.</param>
/// <param name="Start">Where the text it's to go in place of starts, where it's a change to the file, and <paramref name="End"/> where that ends.</param>
/// <param name="With">That other text, or null where it's a change to a record.</param>
/// <param name="Caller">The op to change, where it's that.</param>
/// <param name="Declares">The records the op is to list, and whether among its writes.</param>
public sealed record LuaFix(string Text, int Start = 0, int End = 0, string? With = null, LuaCaller? Caller = null, IReadOnlyList<(RecordId Record, bool Writes)>? Declares = null)
{
    /// <summary>Changes the record, as a step of the session's. A change to the file is for whoever has its text.</summary>
    public void Do(ModSession session)
    {
        if (Caller is not null && Declares is not null)
            LuaEdits.Declare(session, Caller, Declares);
    }
}

/// <summary>Something wrong in a Lua file.</summary>
/// <param name="Start">Where it is in the text, and <paramref name="End"/> where that ends.</param>
/// <param name="StopsAll">Whether the file doesn't compile for it, so that nothing that calls it works and the game refuses the mod.</param>
public sealed record LuaMistake(int Start, int End, string Message, bool StopsAll = false, LuaFix? Fix = null);

/// <summary>An op that calls a function its file doesn't have.</summary>
/// <param name="Nearest">The function that may have been meant, or null where none is like it.</param>
public sealed record LuaLack(LuaCaller Caller, string Message, string? Nearest);

/// <summary>What's wrong with a Lua file, as far as can be told without running it.</summary>
/// <param name="Mistakes">In the order of the text.</param>
/// <param name="Lacks">The ops that call functions it hasn't.</param>
public sealed record LuaReport(IReadOnlyList<LuaMistake> Mistakes, IReadOnlyList<LuaLack> Lacks)
{
    public bool IsClean => Mistakes.Count == 0 && Lacks.Count == 0;
}

/// <summary>
/// What's wrong with a Lua file before it's run (docs/systems/editor.md#lua): that it doesn't compile, and what the host would refuse or could only come to nothing. It says only what it's sure of:
/// what a name stands for has to be there to see, so a value that's worked out, or a table that's handed on, goes unremarked.
/// </summary>
public static partial class LuaCheck
{
    /// <param name="text">The file's text as it is now, which may be ahead of the catalog's.</param>
    /// <param name="callers">What calls it, or null to look (<see cref="LuaCaller.Of"/>).</param>
    public static LuaReport Of(PluginCatalog catalog, RecordId file, string text, IReadOnlyList<LuaCaller>? callers = null)
    {
        var source = LuaSource.Of(text);
        // Until it compiles nothing more can be made of it without guessing.
        if (LuaSyntax.Wrong(source) is var (start, end, message))
            return new LuaReport([new LuaMistake(start, end, message, StopsAll: true)], []);
        return new Looking(catalog, source, callers ?? LuaCaller.Of(catalog, file)).Report();
    }

    /// <summary>
    /// What's wrong in all of the open mod's own Lua that the game finds only as it runs, whether or not its files are open, with the line each is on: none with no mod open. A file that doesn't compile
    /// and is called is among the session's problems already, as the game refuses the mod for it.
    /// </summary>
    public static IReadOnlyList<(RecordId File, int Line, string Message)> OfMod(ModSession session)
    {
        var found = new List<(RecordId, int, string)>();
        foreach (var file in session.Mod is not { } mod ? [] : session.Catalog.Entries.Where(e => e.Id.Type == RecordTypes.Lua && e.Id.Namespace == mod.Id).Select(e => e.Id))
        {
            var text = session.Plugins.Lua.SourceOf(file) ?? "";
            var (callers, source) = (LuaCaller.Of(session.Catalog, file), LuaSource.Of(text));
            var wrong = Of(session.Catalog, file, text, callers);
            found.AddRange(wrong.Mistakes.Where(m => !m.StopsAll || callers.Count == 0).Select(m => (file, source.LineOf(m.Start), m.Message)));
            found.AddRange(wrong.Lacks.Select(l => (file, 1, l.Message)));
        }
        return found;
    }

    [GeneratedRegex("^[a-z0-9_]+:[a-z]+/")]
    private static partial Regex LooksLikeId();

    private sealed class Looking(PluginCatalog catalog, LuaSource source, IReadOnlyList<LuaCaller> callers)
    {
        private readonly List<LuaMistake> _mistakes = [];
        private readonly HashSet<string> _globals = [.. source.Assignments.Select(a => a.Target).OfType<LuaName>().Where(n => n.Local is null).Select(n => n.Name)];
        private readonly HashSet<string> _plugins = [.. catalog.Plugins.Plugins.Select(p => p.Manifest.Id)];
        // The records that each call has to have declared, where what they are can be seen.
        private readonly List<(LuaCallExpression Call, LuaExpression At, RecordId Record, bool Writes)> _touched = [];
        // And those where it can't be, as with whoever the event's about.
        private readonly List<(LuaCallExpression Call, LuaExpression At, LuaParameter Wants)> _unseen = [];

        public LuaReport Report()
        {
            foreach (var field in source.Fields)
                Field(field);
            foreach (var call in source.Calls)
                Call(call);
            foreach (var text in source.Strings)
                Id(text);
            foreach (var name in source.Names)
                Name(name);
            var lacks = new List<LuaLack>();
            foreach (var by in callers.GroupBy(c => c.Handler))
            {
                if (source.Handlers is not { } handlers)
                    continue;
                if (handlers.TryGetValue(by.Key, out var function))
                    Handler(function, [.. by]);
                else
                    lacks.AddRange(by.Select(c => Lack(c, handlers)));
            }
            return new LuaReport([.. _mistakes.DistinctBy(m => (m.Start, m.End, m.Message)).OrderBy(m => m.Start)], lacks);
        }

        private void Say(LuaExpression at, string message, LuaFix? fix = null) => _mistakes.Add(new LuaMistake(at.Start, at.End, message, Fix: fix));

        private static LuaFix? Instead(string? name, int start, int end) => name is null ? null : new LuaFix($"Make it {name}", start, end, name);

        private LuaLack Lack(LuaCaller caller, IReadOnlyDictionary<string, LuaFunction> handlers)
        {
            var near = TypedPath.Nearest(caller.Handler, [.. handlers.Keys]);
            return new(caller, $"{caller.InWords(catalog)}, calls {(caller.Handler.Length == 0 ? "no function" : caller.Handler)}, which {(near is null ? "isn't here" : $"isn't here: {near} is")}.", near);
        }

        // ---- What there is to call -----------------------------------------------------------------------------------------

        /// <summary>The game's or a library's table that something is, or null: a name by itself that the file hasn't made its own.</summary>
        private string? TableOf(LuaExpression value) => value is LuaName { Local: null } name && !_globals.Contains(name.Name) && LuaApi.AllTables.Contains(name.Name) ? name.Name : null;

        private LuaFunctionInfo? FunctionOf(LuaExpression value) => value switch
        {
            LuaField { Name: { Length: > 0 } name, Of: var of } when TableOf(of) is { } table => LuaApi.Of($"{table}.{name}"),
            LuaName { Local: null } global when !_globals.Contains(global.Name) && LuaApi.Of(global.Name) is { Table: "" } known => known,
            _ => null,
        };

        private void Field(LuaField field)
        {
            if (field.Name is not { Length: > 0 } name || TableOf(field.Of) is not { } table)
                return;
            var end = field.NameAt + (field.Key is null ? name.Length : name.Length + 2);
            if (source.Assignments.Any(a => a.Target == field))
                _mistakes.Add(new LuaMistake(field.Start, field.End, $"{table} is {(LuaApi.Tables.Contains(table) ? "the game's" : "Lua's")} own, so nothing in it can be changed."));
            else if (LuaApi.Of($"{table}.{name}") is null && (LuaApi.Tables.Contains(table) || source.Calls.Any(c => c.Function == field)))
                _mistakes.Add(new LuaMistake(field.NameAt, end, $"{table} has no {name}.{TypedPath.Likely(name, [.. LuaApi.In(table).Select(f => f.Name)])}",
                    Fix: field.Key is null ? Instead(TypedPath.Nearest(name, [.. LuaApi.In(table).Select(f => f.Name)]), field.NameAt, end) : null));
        }

        private void Name(LuaName name)
        {
            if (name.Local is not null || _globals.Contains(name.Name) || LuaApi.AllTables.Contains(name.Name) || LuaApi.Of(name.Name) is { Table: "" })
                return;
            if (LuaApi.Without(name.Name) is { } without)
            {
                if (!IsAsked(name))
                    Say(name, $"There's no {name.Name}. {without}");
                return;
            }
            var near = TypedPath.Nearest(name.Name, [.. source.VisibleAt(name.Start).Select(v => v.Name), .. _globals, .. LuaApi.AllTables, .. LuaApi.In("").Select(f => f.Name)]);
            // Something asked whether it's there may be meant not to be, unless it's a slip for something that is.
            if (near is not null || !IsAsked(name))
                Say(name, $"Nothing here is called {name.Name}, so it's nil.{(near is null ? "" : $" Did you mean {near}?")}", Instead(near, name.Start, name.End));
        }

        /// <summary>Whether a name is only asked after: whether it's there, or what it is if it is.</summary>
        private bool IsAsked(LuaExpression name) => source.Conditions.Contains(name)
            || source.Operations.Any(o => o.Operator is "not" or "and" or "or" or "==" or "~=" && (o.Left == name || o.Right == name));

        // ---- What a call is given ------------------------------------------------------------------------------------------

        private void Call(LuaCallExpression call)
        {
            if (call.Method is { Length: > 0 } method && TableOf(call.Function) is { } table && LuaApi.Of($"{table}.{method}") is not null && table != "string")
            {
                _mistakes.Add(new LuaMistake(call.Start, call.End, $"{table}.{method} is called with a dot: a : hands it {table} itself first."));
                return;
            }
            if (call.Method is not null || FunctionOf(call.Function) is not { IsValue: false } function)
                return;
            var least = function.Parameters.Count(p => !p.IsOptional);
            if (!call.HasMore && call.Arguments.Count < least)
            {
                var lacking = function.Parameters.Skip(call.Arguments.Count).Where(p => !p.IsOptional).Select(p => p.Name);
                Say(call, $"{function.Signature} also wants {string.Join(" and ", lacking)}.");
            }
            // What a library is given too much of it passes over, as what a call gives back often is.
            if (!LuaApi.Tables.Contains(function.Table))
                return;
            if (call.Arguments.Count > function.Parameters.Count && !function.TakesMore)
                Say(call.Arguments[function.Parameters.Count], function.Parameters.Count == 0 ? $"{function.FullName} takes nothing." : $"{function.Signature} takes {(function.Parameters.Count == 1 ? "one thing" : $"{function.Parameters.Count} things")}.");
            for (var i = 0; i < Math.Min(call.Arguments.Count, function.Parameters.Count); i++)
                Argument(call, function, function.Parameters[i], call.Arguments[i]);
        }

        private void Argument(LuaCallExpression call, LuaFunctionInfo function, LuaParameter wants, LuaExpression given)
        {
            var value = source.ConstantOf(given);
            // One that may be left out may be nil here.
            if (wants is { Declared: true, IsOptional: false } && value is null or LuaCallExpression or LuaOperation)
                _unseen.Add((call, given, wants));
            if (value is LuaConstant { Word: "nil" } && wants.IsOptional || value is null)
                return;
            var what = value switch
            {
                LuaConstant { Word: "nil" } => "nil",
                LuaConstant => "true or false",
                LuaTableOf => "a table",
                LuaFunction => "a function",
                LuaNumber => "a number",
                _ => null,
            };
            switch (wants.Is)
            {
                case LuaArgument.Id when value is LuaString { IsJoined: false } text:
                    Named(call, function, wants, given, text);
                    break;
                case LuaArgument.Id when what is not null:
                    Say(given, $"{function.FullName} wants {FieldWords.Either(wants.Types!)}'s ID here, as text, not {what}.");
                    break;
                case LuaArgument.Text when what is not null and not "a number":
                    Say(given, $"{function.FullName} wants a text here, not {what}.");
                    break;
                case LuaArgument.Table when value is LuaTableOf table:
                    Ending(table);
                    break;
                case LuaArgument.Table when what is not null || value is LuaString:
                    Say(given, $"{function.FullName} wants a table here, of text, frames and entity.");
                    break;
                case LuaArgument.Whole when NumberOf(value) is { } number:
                    if (number != Math.Floor(number))
                        Say(given, $"{function.FullName} wants a whole number: math.floor rounds one down.");
                    else if (number < wants.Least || number > wants.Most)
                        Say(given, string.Create(CultureInfo.InvariantCulture, $"{wants.Name} goes from {wants.Least}{(wants.Most == int.MaxValue ? " up" : $" to {wants.Most}")}."));
                    break;
                case LuaArgument.Whole when what is not null || value is LuaString { IsJoined: false } word && !double.TryParse(word.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out _):
                    Say(given, $"{function.FullName} wants a number here, not {what ?? "a text"}.");
                    break;
            }
        }

        private static double? NumberOf(LuaExpression value) => value switch
        {
            LuaNumber number => number.Value,
            LuaOperation { Operator: "-", Left: null, Right: LuaNumber below } => -below.Value,
            _ => null,
        };

        /// <summary>What <c>battle.interrupt</c> is handed.</summary>
        private void Ending(LuaTableOf how)
        {
            foreach (var (name, at, value) in how.Fields.Where(f => f.Name is not null and not ("text" or "frames" or "entity")))
                _mistakes.Add(new LuaMistake(at, at + name!.Length, $"battle.interrupt's table has no {name}: only text, frames and entity."));
            if (how.Fields.FirstOrDefault(f => f.Name == "text").Value is { } text && how.Fields.TrueForAll(f => f.Name is not null and not "frames"))
                Say(text, "With no frames the battle is left at once, so this is never seen.");
        }

        private void Named(LuaCallExpression call, LuaFunctionInfo function, LuaParameter wants, LuaExpression given, LuaString text)
        {
            var a = FieldWords.Either(wants.Types!);
            if (!RecordId.TryParse(text.Value, out var id, out _))
            {
                Say(given, text.Value.Length == 0 ? $"{function.FullName} wants {a}'s ID here." : $"“{text.Value}” isn't a record's ID: {function.FullName} wants {a}'s, such as '{Example(wants.Types![0])}'.");
                return;
            }
            if (!wants.Types!.Contains(id.Type))
                Say(given, $"{Called(id)} is {FieldWords.A(FieldWords.TypeName(id.Type))}, and {function.FullName} wants {a}.");
            else if (!RecordNames.IsThere(catalog, id))
                Say(text, NoSuch(id), Likely(text, id));
            else if (wants.Declared)
                _touched.Add((call, given, id, wants.Writes));
        }

        private string Example(string type) => (catalog.Entries.LastOrDefault(e => e.Id.Type == type && e.Id.Namespace != RecordId.BaseNamespace) ?? catalog.Entries.FirstOrDefault(e => e.Id.Type == type))?.Id.ToString() ?? $"mymod:{type}/name";

        private string Called(RecordId id) => RecordNames.Given(catalog, id) is { } name ? $"{id} ({name})" : id.ToString();

        // ---- IDs, wherever they are ----------------------------------------------------------------------------------------

        private void Id(LuaString text)
        {
            // What's put together, and what another mod may or may not have, is for the game to find.
            if (text.IsJoined || !LooksLikeId().IsMatch(text.Value) || !_plugins.Contains(text.Value[..text.Value.IndexOf(':')]))
                return;
            if (!RecordId.TryParse(text.Value, out var id, out var error))
                Say(text, $"“{text.Value}” can't be a record's ID: {error}.");
            else if (id.Type != RecordTypes.Lua && !RecordNames.IsThere(catalog, id))
                Say(text, NoSuch(id), Likely(text, id));
        }

        private static string NoSuch(RecordId id) => $"There's no {id}.";

        private LuaFix? Likely(LuaString text, RecordId id)
        {
            if (TypedPath.Nearest(id.Key, [.. catalog.Entries.Where(e => e.Id.Type == id.Type && e.Id.Namespace == id.Namespace && e.Id.Namespace != RecordId.BaseNamespace).Select(e => e.Id.Key)]) is not { } key)
                return null;
            return Instead($"{id.Namespace}:{id.Type}/{key}", text.Start + 1, text.End - 1);
        }

        // ---- By what calls it ----------------------------------------------------------------------------------------------

        private void Handler(LuaFunction function, IReadOnlyList<LuaCaller> by)
        {
            var facts = by.SelectMany(LuaFacts.For).ToLookup(f => f.Name);
            if (function.Parameters is [{ Changes: false } given, ..])
                Given(given, by, facts);

            var reached = Reached(function);
            var calls = source.Calls.Where(c => c.In is null || reached.Contains(c.In)).ToHashSet();
            // One that several call may go by which of them it is, and then do one thing for one and another for the next.
            if (by.Count > 1 && function.Parameters is [var e, ..] && source.Fields.Any(f => f.Of is LuaName of && of.Local == e && f.Name is null || f.Of is LuaName { Local: { } local } && local == e && LuaFacts.OfCaller.Contains(f.Name)))
                return;
            foreach (var caller in by)
            {
                foreach (var call in calls)
                {
                    if (FunctionOf(call.Function) is { Op: { } op } asked && call.Method is null && OpWords.Refuses(op, caller.Place, caller.Event) is not null)
                        Say(call.Function, $"{asked.FullName} can't be asked for {Where(caller)}, and {RecordNames.Of(catalog, caller.Record)} calls it there.");
                }
                // Which record it'll be can't be seen, but with none of its type listed it can't be one that is.
                foreach (var (call, at, wants) in _unseen.Where(u => calls.Contains(u.Call) && !(u.Wants.Writes ? caller.Writes : caller.Reads.Concat(caller.Writes)).Any(r => u.Wants.Types!.Contains(r.Type))))
                {
                    var type = FieldWords.TypeName(wants.Types![0]);
                    Say(at, $"{caller.InWords(catalog)}, lists no {type} that {caller.Handler} {(wants.Writes ? "changes" : "reads")}, so whichever this is, the game stops it here. Its {(wants.Writes ? "Writes" : "Reads")} are to have each {type} it may be.");
                }
                var lacking = _touched.Where(t => calls.Contains(t.Call) && !(t.Writes ? caller.Writes : caller.Reads.Concat(caller.Writes)).Contains(t.Record)).ToList();
                foreach (var touched in lacking)
                {
                    // All that it lacks is put right at once, as each change to the op would be a step of its own.
                    Say(touched.At, $"{caller.InWords(catalog)}, has to say that {caller.Handler} {(touched.Writes ? "changes" : "reads")} {RecordNames.Of(catalog, touched.Record)}, or the game stops it here.",
                        new LuaFix($"Say so in {caller.Record.ShortName}", Caller: caller, Declares: [.. lacking.GroupBy(t => t.Record).Select(t => (t.Key, t.Any(l => l.Writes)))]));
                }
            }
        }

        private static string Where(LuaCaller caller) => (caller.Place & OpUse.Condition) != 0 ? "in a condition, which only asks" : (caller.Place & OpUse.Setup) != 0 ? "as a node is set up"
            : (caller.Place & OpUse.Effect) != 0 ? "by a conversation's node" : TriggerEvents.Of(caller.Event)?.Label is { } label ? $"as {char.ToLowerInvariant(label[0])}{label[1..]}" : "there";

        /// <summary>What a handler makes of what it's given.</summary>
        private void Given(LuaVariable given, IReadOnlyList<LuaCaller> by, ILookup<string, LuaFact> facts)
        {
            var set = source.Assignments.Select(a => a.Target).OfType<LuaField>().Where(f => f.Of is LuaName of && of.Local == given).Select(f => f.Name).ToHashSet();
            foreach (var field in source.Fields.Where(f => f.Of is LuaName of && of.Local == given && f.Name is { Length: > 0 } && !set.Contains(f.Name)))
            {
                var name = field.Name!;
                if (!LuaFacts.Names.Contains(name))
                {
                    var near = TypedPath.Nearest(name, [.. facts.Select(f => f.Key)]);
                    _mistakes.Add(new LuaMistake(field.NameAt, field.NameAt + name.Length, $"{given.Name} has no {name}, so it's nil.{(near is null ? $" It has {string.Join(", ", facts.Select(f => f.Key))}." : $" Did you mean {near}?")}",
                        Fix: field.Key is null ? Instead(near, field.NameAt, field.NameAt + name.Length) : null));
                    continue;
                }
                var compared = source.Operations.Where(o => o.Left == field || o.Right == field).ToList();
                if (!facts.Contains(name))
                {
                    // One that may be nil may be asked whether it is, but not reckoned with.
                    if (compared.Any(o => o.Operator is not ("not" or "and" or "or" or "==" or "~=")) && !source.Fields.Any(f => f.Name == name && f.Of is LuaName of && of.Local == given && IsAsked(f)))
                        Say(field, $"{given.Name}.{name} is nil here: {by[0].InWords(catalog)}, doesn't give it.");
                    continue;
                }
                foreach (var other in compared.Where(o => o.Operator is "==" or "~=").Select(o => o.Left == field ? o.Right : o.Left))
                    Compared(given, name, [.. facts[name]], other);
            }
        }

        private void Compared(LuaVariable given, string name, IReadOnlyList<LuaFact> facts, LuaExpression? other)
        {
            if (source.TextOf(other) is not { } text || text.Value.Length == 0)
                return;
            var values = facts.SelectMany(f => f.Values).Distinct().ToList();
            if (values.Count > 0 && !values.Contains(text.Value))
                Say(text, $"{given.Name}.{name} is never “{text.Value}”.{TypedPath.Likely(text.Value, values)}", Instead(TypedPath.Nearest(text.Value, values), text.Start + 1, text.End - 1));
            var types = facts.SelectMany(f => f.Targets).Distinct().ToList();
            if (types.Count > 0 && !(RecordId.TryParse(text.Value, out var id, out _) && types.Contains(id.Type)))
                Say(text, $"{given.Name}.{name} is the ID of {FieldWords.Either(types)}, so it's never “{text.Value}”.");
        }

        /// <summary>The functions that run where one does, as far as can be seen: itself, those in it, and those it names.</summary>
        private HashSet<LuaFunction> Reached(LuaFunction from)
        {
            var (reached, next) = (new HashSet<LuaFunction>(), new Queue<LuaFunction>([from]));
            while (next.TryDequeue(out var function))
            {
                if (!reached.Add(function))
                    continue;
                foreach (var inner in source.Functions.Where(f => f.In == function))
                    next.Enqueue(inner);
                foreach (var named in source.Names.Where(n => n.In == function))
                {
                    if (source.FunctionOf(named) is { } called)
                        next.Enqueue(called);
                }
                // A function kept in a table: helpers.pay.
                foreach (var field in source.Fields.Where(f => f.In == function && f.Name is { Length: > 0 } && f.Of is LuaName { Local: not null }))
                {
                    var table = ((LuaName)field.Of).Local;
                    var kept = source.Assignments.Where(a => a.Target is LuaField { Of: LuaName of } target && of.Local == table && target.Name == field.Name).Select(a => a.Value)
                        .Concat((table!.Value as LuaTableOf)?.Fields.Where(f => f.Name == field.Name).Select(f => f.Value) ?? []);
                    foreach (var called in kept.Select(source.FunctionOf).OfType<LuaFunction>())
                        next.Enqueue(called);
                }
            }
            return reached;
        }
    }
}
