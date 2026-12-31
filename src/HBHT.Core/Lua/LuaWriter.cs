using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lua;

public enum LuaOfferKind
{
    /// <summary>One of the game's functions, or a library's.</summary>
    Function,
    /// <summary>A table of them.</summary>
    Table,
    /// <summary>A field of what the handler is given.</summary>
    Fact,
    /// <summary>Something of the file's own.</summary>
    Own,
    Keyword,
    Record,
    /// <summary>One of the texts that something may be.</summary>
    Word,
}

/// <summary>Something that can be written where the caret is.</summary>
/// <param name="Shown">What to call it in a list.</param>
/// <param name="Inserts">What's written for it.</param>
/// <param name="Detail">More about it.</param>
/// <param name="Back">How far before the end of what's written the caret goes: between the brackets of a call.</param>
/// <param name="GoesOn">Whether there's more to offer where that leaves the caret, such as the records an argument takes.</param>
public sealed record LuaOffer(string Shown, string Inserts, LuaOfferKind Kind, string Detail, int Back = 0, bool GoesOn = false);

/// <summary>What can be written at a place, and what of the text it goes in place of.</summary>
public sealed record LuaOffers(int Start, int End, IReadOnlyList<LuaOffer> Items);

/// <summary>What something in a Lua file is.</summary>
/// <param name="Start">Where it is, to <paramref name="End"/>.</param>
/// <param name="Title">What it is, in a line: a function's arguments, a record's name and ID.</param>
/// <param name="More">What it does, or more about it.</param>
/// <param name="Record">The record it names, to open.</param>
/// <param name="GoTo">Where in the file it's made, to go to.</param>
/// <param name="Argument">For a call that's being written, where in <paramref name="Title"/> the argument that the caret's at is.</param>
public sealed record LuaAbout(int Start, int End, string Title, string More, RecordId? Record = null, int? GoTo = null, (int Start, int End)? Argument = null);

/// <summary>
/// Helps whoever writes a Lua file (docs/systems/editor.md#lua): what can be written at a place, what something there is, and what's wrong. It's over the catalog as it is at one time, and what the
/// file says is handed to it each time, as it's typed.
/// </summary>
public sealed class LuaWriter(PluginCatalog catalog, RecordId file)
{
    private const int Most = 60;

    private readonly Dictionary<string, LinkSearch> _searches = [];
    private LuaSource? _source;

    public PluginCatalog Catalog => catalog;

    public RecordId File => file;

    /// <summary>The ops that call the file's functions.</summary>
    public IReadOnlyList<LuaCaller> Callers { get; } = LuaCaller.Of(catalog, file);

    /// <summary>The menus whose own Lua it is, which has no handlers.</summary>
    public IReadOnlyList<MenuRecord> Menus { get; } = MenuLuaUses.Of(catalog, file);

    /// <summary>What it has to call.</summary>
    public LuaKnown Api => Menus.Count > 0 ? LuaKnown.Menus : LuaKnown.Handlers;

    /// <summary>The file taken apart, once for a text.</summary>
    public LuaSource Read(string text) => _source?.Text == text ? _source : _source = LuaSource.Of(text);

    public LuaReport Check(string text) => LuaCheck.Of(catalog, file, text, Callers);

    // ---- What can be written ---------------------------------------------------------------------------------------------

    /// <summary>What can be written at a place, the likeliest first, or null for nothing.</summary>
    /// <param name="asked">Whether it's asked for, rather than offered as letters are typed, so that there's something where nothing's typed yet.</param>
    public LuaOffers? At(string text, int at, bool asked = false)
    {
        var source = Read(text);
        var token = source.TokenAt(at);
        if (token is { Kind: LuaTokenKind.Comment } comment && at > comment.Start && (at < comment.End || !comment.IsLong || comment.IsOpen))
            return null;
        if (token is { Kind: LuaTokenKind.String } held && at > held.Start && (at < held.End || held.IsOpen))
            return InText(source, held, asked);
        if (token is { Kind: LuaTokenKind.Number } number && at > number.Start)
            return null;
        // A name that's being typed, or the place of one.
        var (start, end) = token is { Kind: LuaTokenKind.Name or LuaTokenKind.Keyword } word && word.Start <= at ? (word.Start, word.End) : (at, at);
        var typed = text[start..at];
        var before = source.Tokens.LastOrDefault(t => t.End <= start);
        if (before.Is(".") || before.Is(":"))
        {
            var isMethod = before.Is(":");
            var of = isMethod ? source.Calls.Where(c => c.Method is not null && c.Function.End <= before.Start).MaxBy(c => c.Function.End)?.Function
                : source.Fields.Where(f => f.Key is null && f.Of.End <= before.Start && f.NameAt >= before.End).MinBy(f => f.NameAt)?.Of;
            return of is null ? null : Offers(start, end, typed, isMethod ? Methods(of) : In(source, of), IsCalled(text, end), asked);
        }
        // What's being given a name of its own.
        if (before.Is("local") || before.Is("function") || before.Is("for") || before.Is("goto") || source.VisibleAt(text.Length).Any(v => v.Start == start) || source.Functions.SelectMany(f => f.Parameters).Any(p => p.Start == start && p.End() >= at))
            return null;
        if (typed.Length == 0 && !asked)
            return null;
        return Offers(start, end, typed, Anywhere(source, start), IsCalled(text, end), asked);
    }

    private static bool IsCalled(string text, int end) => end < text.Length && text[end] is '(' or '\'' or '"' or '{';

    /// <summary>Those that go with what's typed, and what they're called with left out where that's there already.</summary>
    private static LuaOffers? Offers(int start, int end, string typed, IEnumerable<LuaOffer> all, bool isCalled, bool asked)
    {
        var found = all.Select(o => (Offer: o, Rank: Rank(o.Shown, typed))).Where(o => o.Rank < 4).OrderBy(o => o.Rank).Select(o => o.Offer).DistinctBy(o => o.Shown).Take(Most)
            .Select(o => isCalled && o.Inserts.IndexOf('(') is > 0 and var bracket ? o with { Inserts = o.Inserts[..bracket], Back = 0, GoesOn = false } : o).ToList();
        // What's typed whole already needs no list, which would only take the Enter that's pressed next.
        return found.Count == 0 || found[0].Inserts == typed && !asked ? null : new LuaOffers(start, end, found);
    }

    private static int Rank(string name, string typed)
    {
        name = name.IndexOf('(') is > 0 and var bracket ? name[..bracket] : name;
        return name.StartsWith(typed, StringComparison.Ordinal) ? 0 : name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 1 : typed.Length > 1 && name.Contains(typed, StringComparison.OrdinalIgnoreCase) ? 2 : 4;
    }

    private static LuaOffer Function(LuaFunctionInfo function, bool asMethod = false)
    {
        var parameters = asMethod ? [.. function.Parameters.Skip(1)] : function.Parameters;
        var shown = function.IsValue ? function.Name : $"{function.Name}({string.Join(", ", parameters.Select(p => p.IsOptional ? $"[{p.Name}]" : p.Name))}{(function.TakesMore ? parameters.Count > 0 ? ", …" : "…" : "")})";
        // The first argument, where a record's, is picked next.
        var isRecord = parameters is [{ Is: LuaArgument.Id, IsOptional: false }, ..];
        var inserts = function.IsValue ? function.Name : isRecord ? $"{function.Name}('')" : $"{function.Name}()";
        return new LuaOffer(shown, inserts, function.IsValue ? LuaOfferKind.Word : LuaOfferKind.Function, function.Does, function.IsValue || parameters.Count == 0 && !function.TakesMore ? 0 : isRecord ? 2 : 1, isRecord);
    }

    /// <summary>What a text can do: the string library's, with the text itself before the colon.</summary>
    private IEnumerable<LuaOffer> Methods(LuaExpression of) => of is LuaName { Local: null } name && Api.AllTables.Contains(name.Name) ? []
        : Api.In("string").Where(f => f.Parameters is [{ Name: "text" }, ..]).Select(f => Function(f, asMethod: true));

    private IEnumerable<LuaOffer> In(LuaSource source, LuaExpression of)
    {
        if (of is LuaName { Local: null } table && Api.AllTables.Contains(table.Name))
            return Api.In(table.Name).Select(f => Function(f));
        if (of is LuaName { Local: { } what } && FactsOfMenu(source, what) is { Count: > 0 } told)
            return told.Select(f => new LuaOffer(f.Name, f.Name, LuaOfferKind.Fact, $"It's {f.Is}."));
        if (of is LuaName { Local: { } given } && GivenBy(source, given) is { } callers)
            return FactsOf(callers).Select(f => new LuaOffer(f.Name, f.Name, LuaOfferKind.Fact, $"It's {f.Is}."));
        if (of is LuaField { Name: "args", Of: LuaName { Local: { } by } } && GivenBy(source, by) is { } those)
            return those.SelectMany(c => c.Args).Distinct().Select(a => new LuaOffer(a, a, LuaOfferKind.Fact, "It's what the op's Args say for it."));
        return source.NamesIn(of).Select(n => new LuaOffer(n, n, LuaOfferKind.Own, ""));
    }

    /// <summary>What the game hands a function of a menu's own, where a local's that.</summary>
    private IReadOnlyList<LuaFact> FactsOfMenu(LuaSource source, LuaVariable given) => Menus.Count == 0 ? []
        : source.Handlers?.Where(h => h.Value.Parameters is [var first, ..] && first == given).Select(h => MenuLuaUses.FactsOf(h.Key)).FirstOrDefault() ?? [];

    /// <summary>The ops whose facts a local is, as a handler's argument or handed on from one, or null for a local that's something else. None, where nothing calls the handler yet.</summary>
    private IReadOnlyList<LuaCaller>? GivenBy(LuaSource source, LuaVariable given, int deep = 0)
    {
        if (given.Kind != LuaVariableKind.Parameter || given.Changes || deep > 4)
            return null;
        foreach (var (name, function) in source.Handlers ?? new Dictionary<string, LuaFunction>())
        {
            if (function.Parameters is [var first, ..] && first == given && (Callers.Any(c => c.Handler == name) || given.Name == "e"))
                return [.. Callers.Where(c => c.Handler == name)];
        }
        // A function of the file's own that a handler hands it to.
        var of = source.Functions.First(f => f.Parameters.Contains(given));
        var place = of.Parameters.IndexOf(given);
        return source.Calls.Where(c => c.Arguments.Count > place && c.Arguments[place] is LuaName { Local: { } } && source.FunctionOf(c.Function) == of)
            .Select(c => GivenBy(source, ((LuaName)c.Arguments[place]).Local!, deep + 1)).FirstOrDefault(c => c is not null);
    }

    private static IReadOnlyList<LuaFact> FactsOf(IReadOnlyList<LuaCaller> callers) =>
        callers.Count == 0 ? [.. LuaFacts.Names.Select(n => new LuaFact(n, "there by what calls the function, which nothing does yet", [], []))] : [.. callers.SelectMany(LuaFacts.For).DistinctBy(f => f.Name)];

    private IEnumerable<LuaOffer> Anywhere(LuaSource source, int at)
    {
        foreach (var local in source.VisibleAt(at))
            yield return new LuaOffer(local.Name, local.Name, LuaOfferKind.Own, local.Kind switch { LuaVariableKind.Parameter => GivenBy(source, local) is null ? "The function's argument." : "What the handler is given.", LuaVariableKind.Loop => "The loop's.", _ => "A local of the file's." });
        foreach (var name in source.Assignments.Select(a => a.Target).OfType<LuaName>().Where(n => n.Local is null).Select(n => n.Name).Distinct())
            yield return new LuaOffer(name, name, LuaOfferKind.Own, "The file's own.");
        foreach (var table in Api.AllTables)
            yield return new LuaOffer(table, table, LuaOfferKind.Table, Api.About(table));
        foreach (var function in Api.In(""))
            yield return Function(function);
        foreach (var word in LuaTokens.Keywords.Order(StringComparer.Ordinal))
            yield return new LuaOffer(word, word, LuaOfferKind.Keyword, "");
    }

    // ---- In a text -------------------------------------------------------------------------------------------------------

    private LuaOffers? InText(LuaSource source, LuaToken held, bool asked)
    {
        var open = held.IsLong ? held.Value.Length == 0 ? 2 : source.Text.IndexOf(held.Value, held.Start, StringComparison.Ordinal) - held.Start : 1;
        var (start, end) = (held.Start + open, held.IsOpen ? held.End : held.End - open);
        var typed = source.Text[start..end];
        var text = source.Strings.FirstOrDefault(s => s.Start == held.Start);
        var close = held.IsOpen && !held.IsLong ? source.Text[held.Start].ToString() : "";
        if (text is not null && ComparedWith(source, text) is { } facts)
        {
            if (facts.SelectMany(f => f.Values).Distinct().ToList() is { Count: > 0 } values)
                return Offers(start, end, typed, values.Select(v => new LuaOffer(v, v + close, LuaOfferKind.Word, TriggerEvents.Of(v)?.Label ?? "")), isCalled: false, asked);
            if (facts.SelectMany(f => f.Targets).Distinct().ToList() is { Count: > 0 } targets)
                return Records(targets, typed, start, end, close, []);
        }
        if (text is not null && source.Calls.FirstOrDefault(c => c.Arguments.Contains(text)) is { } call && Called(source, call.Function) is { } function && call.Arguments.IndexOf(text) is var place && place < function.Parameters.Count)
        {
            var wants = function.Parameters[place];
            if (place == 0 && Menus.Count > 0 && function.Table == "menu")
                return Offers(start, end, typed, Menus.SelectMany(m => LuaCheck.NamesFor(function.Name, m)).Distinct().Select(n => new LuaOffer(n, n + close, LuaOfferKind.Word, "")), isCalled: false, asked: true);
            if (wants.Types is { } types)
                return Records(types, typed, start, end, close, wants.Declared ? [.. Callers.SelectMany(c => wants.Writes ? c.Writes : c.Reads.Concat(c.Writes)).Where(r => types.Contains(r.Type)).Distinct()] : []);
        }
        // One that starts as an ID does, or is among IDs, is taken for one.
        var slash = typed.IndexOf('/', StringComparison.Ordinal);
        var colon = typed.IndexOf(':', StringComparison.Ordinal);
        if (colon > 0 && slash > colon && RecordTypes.IsKnown(typed[(colon + 1)..slash]))
            return Records([typed[(colon + 1)..slash]], typed, start, end, close, []);
        if (source.Tables.FirstOrDefault(t => t.Fields.Any(f => f.NameAt == held.Start + 1 || f.Value == text)) is { } table
            && table.Fields.SelectMany(f => new[] { f.Name, (f.Value as LuaString)?.Value }).Select(n => RecordId.TryParse(n, out var id) ? id.Type : null).OfType<string>().Distinct().ToList() is { Count: > 0 } kin)
            return Records(kin, typed, start, end, close, []);
        return asked && text is { IsJoined: false } ? Records([RecordTypes.Flag, RecordTypes.Item, RecordTypes.Entity, RecordTypes.Spell, RecordTypes.Skill, RecordTypes.WeaponSkill, RecordTypes.Stat], typed, start, end, close, []) : null;
    }

    /// <summary>The facts that a text is held against, as in <c>e.side == 'Party'</c>, or null.</summary>
    private IReadOnlyList<LuaFact>? ComparedWith(LuaSource source, LuaString text)
    {
        var other = source.Operations.Where(o => o.Operator is "==" or "~=" && (o.Left == text || o.Right == text)).Select(o => o.Left == text ? o.Right : o.Left).FirstOrDefault();
        return other is LuaField { Name: { } name, Of: LuaName { Local: { } given } } && GivenBy(source, given) is { Count: > 0 } callers ? [.. callers.SelectMany(LuaFacts.For).Where(f => f.Name == name)] : null;
    }

    /// <summary>The game's or a library's function that something is, or null.</summary>
    private LuaFunctionInfo? Called(LuaSource source, LuaExpression function)
    {
        bool IsOwn(string name) => source.Assignments.Any(a => a.Target is LuaName { Local: null } global && global.Name == name);
        return function switch
        {
            LuaField { Name: { Length: > 0 } name, Of: LuaName { Local: null } table } when !IsOwn(table.Name) => Api.Of($"{table.Name}.{name}"),
            LuaName { Local: null } global when !IsOwn(global.Name) && Api.Of(global.Name) is { Table: "" } found => found,
            _ => null,
        };
    }

    /// <summary>Records by name, label, text or ID, to write the ID of.</summary>
    /// <param name="first">Those to have first while nothing's typed: the ones the op says the handler touches.</param>
    private LuaOffers? Records(IReadOnlyList<string> types, string typed, int start, int end, string close, IReadOnlyList<RecordId> first)
    {
        var key = string.Join(' ', types);
        if (!_searches.TryGetValue(key, out var search))
            _searches[key] = search = new LinkSearch(catalog, types);
        var found = search.Find(typed, typed.Trim().Length == 0 ? int.MaxValue : Most * 4, out _);
        // Nothing's to be picked where it's written already.
        if (found.Count == 0 || found is [var only] && only.Id.ToString() == typed)
            return null;
        return new LuaOffers(start, end, [.. found.Where(c => c.Id.ToString() != typed).OrderBy(c => typed.Length == 0 && first.Contains(c.Id) ? 0 : c.Id.Namespace == file.Namespace ? 1 : 2).Take(Most)
            .Select(c => new LuaOffer(c.Name, c.Id + close, LuaOfferKind.Record, c.Detail))]);
    }

    // ---- What something is -----------------------------------------------------------------------------------------------

    /// <summary>What's at a place, or null for nothing there's anything to say of.</summary>
    public LuaAbout? About(string text, int at)
    {
        var source = Read(text);
        if (source.TokenAt(at) is not { } token)
            return null;
        if (token.Kind == LuaTokenKind.String)
        {
            if (!RecordId.TryParse(token.Value, out var id))
                return null;
            var isThere = RecordNames.IsThere(catalog, id);
            return new LuaAbout(token.Start, token.End, $"{RecordNames.Of(catalog, id)} · {id}", isThere ? catalog.Find(id)?.Summary ?? "" : "There's none.", isThere ? id : null);
        }
        if (token.Kind != LuaTokenKind.Name)
            return null;
        if (source.Fields.FirstOrDefault(f => f.Key is null && f.NameAt == token.Start) is { } field)
        {
            if (Called(source, field) is { } function)
                return Of(function, token);
            if (field.Of is LuaName { Local: { } what } && FactsOfMenu(source, what).FirstOrDefault(f => f.Name == token.Value) is { } told)
                return new LuaAbout(token.Start, token.End, $"{what.Name}.{told.Name}", $"It's {told.Is}.");
            if (field.Of is LuaName { Local: { } given } && GivenBy(source, given) is { } callers && FactsOf(callers).FirstOrDefault(f => f.Name == token.Value) is { } fact)
                return new LuaAbout(token.Start, token.End, $"{given.Name}.{fact.Name}", $"It's {fact.Is}{(fact.Values.Count is > 0 and <= 5 ? $": {string.Join(", ", fact.Values.Select(v => $"'{v}'"))}" : "")}.");
            return source.PlaceOf(field) is { } made ? new LuaAbout(token.Start, token.End, token.Value, source.CommentOver(made) ?? $"It's on line {source.LineOf(made)}.", GoTo: made) : null;
        }
        if (source.Names.FirstOrDefault(n => n.Start == token.Start) is not { } name)
            return null;
        if (name.Local is { } local)
        {
            var isGiven = GivenBy(source, local);
            return new LuaAbout(token.Start, token.End, local.Name, isGiven is { Count: > 0 } ? $"What the handler is given: {string.Join(", ", FactsOf(isGiven).Select(f => f.Name))}."
                : source.CommentOver(local.Start) ?? (source.TextOf(name) is { } held ? $"'{held.Value}'" : $"It's on line {source.LineOf(local.Start)}."), GoTo: local.Start);
        }
        if (source.Assignments.FirstOrDefault(a => a.Target is LuaName { Local: null } global && global.Name == name.Name).Target is { } set)
            return new LuaAbout(token.Start, token.End, source.FunctionOf(name) is { } own ? $"{name.Name}({string.Join(", ", own.Parameters.Select(p => p.Name))})" : name.Name, source.CommentOver(set.Start) ?? $"It's on line {source.LineOf(set.Start)}.", GoTo: set.Start);
        return Api.AllTables.Contains(name.Name) ? new LuaAbout(token.Start, token.End, name.Name, Api.About(name.Name)) : Api.Of(name.Name) is { Table: "" } known ? Of(known, token) : null;
    }

    private static LuaAbout Of(LuaFunctionInfo function, LuaToken token) => new(token.Start, token.End, function.Signature + (function.Gives is null || function.IsValue ? "" : $" gives {function.Gives}"), function.Does);

    /// <summary>The call that a place is among the arguments of, with which it's at, or null.</summary>
    public LuaAbout? CallAt(string text, int at)
    {
        var source = Read(text);
        if (source.CallAt(at) is not var (call, place) || call.Method is not null)
            return null;
        if (Called(source, call.Function) is not { IsValue: false } function)
            return null;
        var about = Of(function, new LuaToken(LuaTokenKind.Name, call.Start, call.End, ""));
        if (place >= function.Parameters.Count)
            return about;
        var name = function.Parameters[place].Name;
        var from = function.FullName.Length + 1;
        for (var i = 0; i < place; i++)
            from = about.Title.IndexOf(function.Parameters[i].Name, from, StringComparison.Ordinal) + function.Parameters[i].Name.Length;
        from = about.Title.IndexOf(name, from, StringComparison.Ordinal);
        return about with { Argument = (from, from + name.Length) };
    }
}

file static class Places
{
    public static int End(this LuaVariable variable) => variable.Start + variable.Name.Length;
}
