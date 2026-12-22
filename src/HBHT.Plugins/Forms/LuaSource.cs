namespace HBHT.Plugins.Forms;

/// <summary>
/// A Lua file taken apart as far as it can be, whatever state it's in (docs/systems/editor.md#lua): its words, what each name stands for, its functions and what they call. What the editor offers and
/// checks is worked out from it, as it's typed. Whether it compiles is the interpreter's to say (<see cref="LuaFiles.Compile(string, string)"/>): its own syntax tree has nothing to give for a file
/// that doesn't, which is how one is while it's being written, and gives places by line and column alone.
/// </summary>
public sealed class LuaSource
{
    private LuaSource(string text)
    {
        Text = text;
        All = LuaTokens.Of(text);
        Tokens = [.. All.Where(t => t.Kind != LuaTokenKind.Comment)];
        Body = new LuaBlock(null) { End = text.Length };
        Returned = new LuaParser(this).Parse();
        _callable = new(FindHandlers);
    }

    public static LuaSource Of(string text) => new(text);

    public string Text { get; }

    /// <summary>Its words, comments among them.</summary>
    public IReadOnlyList<LuaToken> All { get; }

    /// <summary>Its words without the comments.</summary>
    public IReadOnlyList<LuaToken> Tokens { get; }

    /// <summary>The whole file, as a block.</summary>
    public LuaBlock Body { get; }

    /// <summary>Every name used, as a value or to set it, but not those that only declare.</summary>
    public List<LuaName> Names { get; } = [];

    public List<LuaField> Fields { get; } = [];

    public List<LuaCallExpression> Calls { get; } = [];

    public List<LuaString> Strings { get; } = [];

    public List<LuaOperation> Operations { get; } = [];

    public List<LuaTableOf> Tables { get; } = [];

    public List<LuaFunction> Functions { get; } = [];

    /// <summary>Every local, parameters and loops' among them.</summary>
    public List<LuaVariable> Variables { get; } = [];

    /// <summary>What each <c>if</c> and loop goes by.</summary>
    public List<LuaExpression> Conditions { get; } = [];

    /// <summary>Everything that's set by an assignment, and what to, where that's written.</summary>
    public List<(LuaExpression Target, LuaExpression? Value)> Assignments { get; } = [];

    /// <summary>What the file hands back at its end, or null where it hands back nothing.</summary>
    public LuaExpression? Returned { get; }

    /// <summary>Whether it may hand back something before its end, or nothing: with a <c>return</c> in an <c>if</c>.</summary>
    public bool MayReturnEarly { get; internal set; }

    /// <summary>Whether it names <c>_ENV</c>, what globals are fields of, so that what one is, or whether there is one, can't be told by its name.</summary>
    public bool HasEnvironment => Names.Exists(n => n.Name == "_ENV") || Variables.Exists(v => v.Name == "_ENV");

    // ---- What an op can call ---------------------------------------------------------------------------------------------

    /// <summary>
    /// The functions an op can call (docs/systems/lua.md#the-op), by name: the fields of the table the file returns, or where it returns none, its globals. Only those that can be seen: a name
    /// that isn't among them may still be there (<see cref="Has"/>). Null where none can be, as where the table comes from something else.
    /// </summary>
    public IReadOnlyDictionary<string, LuaFunction>? Handlers => Callable?.Seen;

    /// <summary>The names an op could call that are given what may be a function and may not: <c>M.onKill = pay(3)</c>.</summary>
    public IReadOnlySet<string> Unclear => Callable?.Unclear ?? [];

    /// <summary>Whether there's a function of a name that an op can call, or null where that can't be told: it's among the <see cref="Unclear"/>, or any name may be there.</summary>
    public bool? Has(string handler) => Callable is not { } all || all.Unclear.Contains(handler) ? null : all.Seen.ContainsKey(handler) ? true : all.IsAll ? false : null;

    /// <param name="IsAll">Whether there are no names but these, as none is worked out and the table isn't handed to anything that could give it more.</param>
    private sealed record Found(Dictionary<string, LuaFunction> Seen, HashSet<string> Unclear, bool IsAll);

    private readonly Lazy<Found?> _callable;

    private Found? Callable => _callable.Value;

    private Found? FindHandlers()
    {
        if (MayReturnEarly)
            return null;
        if (Returned is null)
            return Of(Assignments.Where(a => a.Target is LuaName { Local: null }).Select(a => (((LuaName)a.Target).Name, a.Value)), !HasEnvironment);
        var module = (Returned as LuaName)?.Local;
        if (module is { Changes: true } || (module is null ? Returned : module.Value) is not LuaTableOf made)
            return null;
        var set = module is null ? [] : Assignments.Where(a => a.Target is LuaField { Of: LuaName of, Name: { Length: > 0 } } && of.Local == module).Select(a => (((LuaField)a.Target).Name!, a.Value));
        return Of(made.Fields.Where(f => f.Name is not null).Select(f => (f.Name!, (LuaExpression?)f.Value)).Concat(set),
            made.Fields.TrueForAll(f => f.Name is not null || f.NameAt == 0) && (module is null || IsAllSeen(module)));

        Found Of(IEnumerable<(string Name, LuaExpression? Value)> given, bool isAll)
        {
            var found = new Found(new(StringComparer.Ordinal), new(StringComparer.Ordinal), isAll);
            foreach (var (name, value) in given)
            {
                if (FunctionOf(value) is { } function)
                    found.Seen[name] = function;
                else if (ConstantOf(value) is not (LuaConstant or LuaNumber or LuaString or LuaTableOf))
                    found.Unclear.Add(name);
            }
            foreach (var name in found.Unclear)
                found.Seen.Remove(name);
            return found;
        }
    }

    /// <summary>The function something stands for, where that can be seen.</summary>
    public LuaFunction? FunctionOf(LuaExpression? value) => value switch
    {
        LuaFunction function => function,
        LuaBrackets brackets => FunctionOf(brackets.Inner),
        LuaName { Local: { Changes: false } local } => local.Value is LuaName self && self.Local == local ? null : FunctionOf(local.Value),
        // One that's named first and made further on, as two that call each other are.
        LuaName { Local: { Value: LuaConstant { Word: "nil" } } later } when Assignments.Where(a => a.Target is LuaName { Local: { } l } && l == later).ToList() is [{ Value: LuaFunction only }] => only,
        LuaName { Local: null } global when Assignments.Where(a => a.Target is LuaName { Local: null } g && g.Name == global.Name).ToList() is [{ Value: LuaFunction only }] => only,
        _ => null,
    };

    // ---- What something comes to -----------------------------------------------------------------------------------------

    /// <summary>The text something always is, where that can be seen, else null: a string, or a local or a field of a local table that's made one and never changed.</summary>
    public LuaString? TextOf(LuaExpression? value) => ConstantOf(value) is LuaString { IsJoined: false } text ? text : null;

    /// <summary>What's written where something's value was settled for good, itself where it stands for nothing else, or null where that can't be seen.</summary>
    public LuaExpression? ConstantOf(LuaExpression? value) => ConstantOf(value, 0);

    private LuaExpression? ConstantOf(LuaExpression? value, int deep) => value switch
    {
        _ when deep > 8 => null,
        LuaBrackets brackets => ConstantOf(brackets.Inner, deep + 1),
        LuaName { Local: { Kind: LuaVariableKind.Local, Changes: false } local } => ConstantOf(local.Value, deep + 1),
        LuaName => null,
        LuaField { Name: { Length: > 0 } name, Of: LuaName { Local: { } of } table } =>
            !IsChanged(of) && ConstantOf(table, deep + 1) is LuaTableOf made && made.Fields.Where(f => f.Name == name).ToList() is [var only] ? ConstantOf(only.Value, deep + 1) : null,
        LuaField => null,
        _ => value,
    };

    /// <summary>Whether the table a local is may have had a field set, or been handed to something that could.</summary>
    private bool IsChanged(LuaVariable table) => !IsAllSeen(table) || Assignments.Any(a => a.Target is LuaField { Of: LuaName { Local: { } of } } && of == table);

    /// <summary>Whether whatever's put in the table a local is, is put there by that name with the field's own written: it goes by no other name, and isn't handed to anything that could set more.</summary>
    private bool IsAllSeen(LuaVariable table) => !table.Changes && Names.Where(n => n.Local == table && n != Returned).All(n => n.Within switch
    {
        LuaField field => field.Of == n && (field.Name is not null || !Assignments.Any(a => a.Target == field)),
        LuaCallExpression call => call.Function is LuaName { Local: null, Name: "pairs" or "ipairs" or "next" or "type" or "tostring" or "print" or "rawget" or "rawlen" },
        LuaOperation operation => operation.Operator is not ("and" or "or"),
        _ => Conditions.Contains(n),
    });

    /// <summary>The table that something is or starts as, where that's written in the file, else null. Where which of a table's is meant is worked out, it's the first, as they're mostly alike.</summary>
    private LuaTableOf? TableOf(LuaExpression? value, int deep = 0) => deep > 8 ? null : value switch
    {
        LuaTableOf table => table,
        LuaBrackets brackets => TableOf(brackets.Inner, deep + 1),
        LuaName { Local: { } local } => TableOf(local.Value, deep + 1),
        LuaName global => Assignments.Where(a => a.Target is LuaName { Local: null } g && g.Name == global.Name).Select(a => TableOf(a.Value, deep + 1)).FirstOrDefault(t => t is not null),
        LuaField { Name: { } name } field => TableOf(TableOf(field.Of, deep + 1)?.Fields.FirstOrDefault(f => f.Name == name).Value, deep + 1),
        LuaField field => TableOf(field.Of, deep + 1)?.Fields.Select(f => TableOf(f.Value, deep + 1)).FirstOrDefault(t => t is not null),
        _ => null,
    };

    /// <summary>The fields of a table of the file's own, as far as they're written: those it starts with, and those it's given.</summary>
    private IEnumerable<(string Name, int At)> FieldsOf(LuaExpression table)
    {
        var made = TableOf(table);
        foreach (var (name, at, _) in made?.Fields ?? [])
        {
            if (name is { Length: > 0 } && name.All(LuaTokens.IsNameLetter))
                yield return (name, at);
        }
        foreach (var (target, _) in Assignments)
        {
            if (target is LuaField { Name: { Length: > 0 } name } field && (made is not null ? TableOf(field.Of) == made : field.Of is LuaName a && table is LuaName b && a.Name == b.Name && a.Local == b.Local))
                yield return (name, field.NameAt);
        }
    }

    /// <summary>The names of a table's fields, as far as they're written.</summary>
    public IEnumerable<string> NamesIn(LuaExpression table) => FieldsOf(table).Select(f => f.Name).Distinct();

    /// <summary>Where a field of a table of the file's own is made, or null where that can't be seen.</summary>
    public int? PlaceOf(LuaField field) => FieldsOf(field.Of).Where(f => f.Name == field.Name).Select(f => (int?)f.At).FirstOrDefault();

    // ---- What's at a place -----------------------------------------------------------------------------------------------

    /// <summary>The locals that can be used at a place, the nearest first, one of each name.</summary>
    public IReadOnlyList<LuaVariable> VisibleAt(int at)
    {
        var (found, names) = (new List<LuaVariable>(), new HashSet<string>(StringComparer.Ordinal));
        var innermost = Body;
        while (innermost.Inner.LastOrDefault(b => b.Start <= at && at <= b.End) is { } inner)
            innermost = inner;
        for (var block = innermost; block is not null; block = block.Outer)
            found.AddRange(Enumerable.Reverse(block.Variables).Where(v => v.From <= at && names.Add(v.Name)));
        return found;
    }

    /// <summary>The innermost function at a place, or null at the top level.</summary>
    public LuaFunction? FunctionAt(int at) => Functions.Where(f => f.Start <= at && at <= f.End).MaxBy(f => f.Start);

    /// <summary>The call whose arguments a place is among, and which of them it's at, from 0, or null.</summary>
    public (LuaCallExpression Call, int Argument)? CallAt(int at) =>
        Calls.Where(c => c.ArgumentsAt > 0 && c.ArgumentsAt <= at && (c.IsClosed ? at < c.End : at <= PastBlank(c.End))).MaxBy(c => c.ArgumentsAt) is { } call ? (call, call.Commas.Count(c => c < at)) : null;

    private int PastBlank(int at)
    {
        while (at < Text.Length && Text[at] is ' ' or '\t' or ',')
            at++;
        return at;
    }

    /// <summary>The word at a place, or the one that ends there, a comment among them; null for none.</summary>
    public LuaToken? TokenAt(int at)
    {
        var (low, high) = (0, All.Count - 1);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (All[middle].End < at)
                low = middle + 1;
            else
                high = middle;
        }
        if (All.Count == 0 || All[low].Start > at || All[low].End < at)
            return null;
        // Between two words that touch, a name or a string is meant before a sign.
        return All[low].End == at && low + 1 < All.Count && All[low + 1].Start == at && All[low].Kind == LuaTokenKind.Symbol ? All[low + 1] : All[low];
    }

    public int LineStart(int at) => at == 0 ? 0 : Text.LastIndexOf('\n', at - 1) + 1;

    /// <summary>The line a place is on, from 1.</summary>
    public int LineOf(int at) => Text.AsSpan(0, Math.Min(at, Text.Length)).Count('\n') + 1;

    /// <summary>What's said of something in the comment over its line, without the dashes, or null for none.</summary>
    public string? CommentOver(int at)
    {
        var (line, said) = (LineStart(at), new List<string>());
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var token = All[i];
            if (token.Start >= line)
                continue;
            // The whole of a line of its own, and the line right above.
            if (token.Kind != LuaTokenKind.Comment || Text[LineStart(token.Start)..token.Start].Any(c => !char.IsWhiteSpace(c)) || Text.AsSpan(token.End..line).Count('\n') != 1)
                break;
            said.Insert(0, token.Value.Trim('-', ' ', '\r', '\n', '\t'));
            line = LineStart(token.Start);
        }
        return said.Count == 0 ? null : string.Join(' ', said);
    }
}
