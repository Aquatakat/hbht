using System.Collections.Frozen;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Lua 5.2's grammar, over a file in any state: it goes past whatever isn't there yet, for which there's a <see cref="LuaMissing"/>, and passes over a word that has no place, so that the rest of
/// the file is still taken for what it is. What it finds goes in the <see cref="LuaSource"/>.
/// </summary>
internal sealed class LuaParser(LuaSource source)
{
    // How tightly each operator holds what's on its left and its right.
    private static readonly FrozenDictionary<string, (int Left, int Right)> Binary = new Dictionary<string, (int, int)>
    {
        ["or"] = (1, 1), ["and"] = (2, 2), ["<"] = (3, 3), [">"] = (3, 3), ["<="] = (3, 3), [">="] = (3, 3), ["~="] = (3, 3), ["=="] = (3, 3), [".."] = (5, 4),
        ["+"] = (6, 6), ["-"] = (6, 6), ["*"] = (7, 7), ["/"] = (7, 7), ["%"] = (7, 7), ["^"] = (10, 9),
    }.ToFrozenDictionary();

    private const int Unary = 8;

    // Deeper than anyone writes, so that a file of brackets can't run the stack out.
    private const int Deepest = 150;

    private static readonly string[] End = ["end"], Until = ["until"], IfEnds = ["end", "else", "elseif"];

    private readonly IReadOnlyList<LuaToken> _tokens = source.Tokens;
    // What would close each of the blocks that are open.
    private readonly Stack<string[]> _closers = new();
    private LuaBlock _block = source.Body;
    private LuaFunction? _in;
    private LuaExpression? _returned;
    private int _at;
    private int _depth;

    private LuaToken Now => _at < _tokens.Count ? _tokens[_at] : new LuaToken(LuaTokenKind.Unknown, source.Text.Length, source.Text.Length, "");

    private bool IsOver => _at >= _tokens.Count;

    /// <summary>Where the word before ends.</summary>
    private int Last => _at > 0 ? _tokens[_at - 1].End : 0;

    /// <summary>Goes through the file, and returns what it hands back at its end, if anything.</summary>
    public LuaExpression? Parse()
    {
        while (!IsOver)
        {
            Statements();
            // A word that closes nothing.
            _at++;
        }
        return _returned;
    }

    private bool Take(string text)
    {
        if (!Now.Is(text))
            return false;
        _at++;
        return true;
    }

    // ---- Statements ------------------------------------------------------------------------------------------------------

    private bool Closes => Now is { Kind: LuaTokenKind.Keyword, Value: "end" or "else" or "elseif" or "until" };

    private void Statements()
    {
        while (!IsOver && !(Closes && (_closers.Count == 0 || _closers.Any(c => c.Contains(Now.Value)))))
        {
            var before = _at;
            if (_depth < Deepest)
            {
                _depth++;
                Statement();
                _depth--;
            }
            if (_at == before)
                _at++;
        }
    }

    private LuaBlock Block(string[] closers, Action? first = null, int? from = null)
    {
        var block = new LuaBlock(_block) { Start = from ?? Last };
        _block.Inner.Add(block);
        _block = block;
        _closers.Push(closers);
        first?.Invoke();
        Statements();
        _closers.Pop();
        block.End = IsOver ? source.Text.Length : Now.Start;
        _block = block.Outer!;
        return block;
    }

    private void Statement()
    {
        var token = Now;
        if (token.Kind != LuaTokenKind.Keyword)
        {
            if (Take(";"))
                return;
            if (Take("::"))
            {
                Name();
                Take("::");
                return;
            }
            CallOrAssignment();
            return;
        }
        _at++;
        switch (token.Value)
        {
            case "if":
                Condition();
                Take("then");
                Block(IfEnds);
                while (Take("elseif"))
                {
                    Condition();
                    Take("then");
                    Block(IfEnds);
                }
                if (Take("else"))
                    Block(End);
                Take("end");
                break;
            case "while":
                Condition();
                Take("do");
                Block(End);
                Take("end");
                break;
            case "do":
                Block(End);
                Take("end");
                break;
            case "for":
                For();
                break;
            case "repeat":
                var body = Block(Until);
                if (!Take("until"))
                    break;
                // What ends it sees its locals.
                _block = body;
                Condition();
                _block = body.Outer!;
                body.End = Last;
                break;
            case "function":
                FunctionStatement(token.Start);
                break;
            case "local":
                Local(token.Start);
                break;
            case "return":
                var returned = Closes || Now.Is(";") || IsOver ? [] : Expressions();
                Take(";");
                if (_in is not null)
                    _in.Returns.AddRange(returned.Take(1));
                else if (_block == source.Body)
                    _returned = returned.FirstOrDefault();
                else
                    source.MayReturnEarly = true;
                break;
            case "goto":
                Name();
                break;
            case "nil" or "true" or "false" or "not":
                _at--;
                Expression();
                break;
        }

        void Name()
        {
            if (Now.Kind == LuaTokenKind.Name)
                _at++;
        }
    }

    private void Condition() => source.Conditions.Add(Expression());

    private List<LuaToken> NameList()
    {
        var names = new List<LuaToken>();
        while (Now.Kind == LuaTokenKind.Name)
        {
            names.Add(Now);
            _at++;
            if (!Take(","))
                break;
        }
        return names;
    }

    private void For()
    {
        var names = NameList();
        LuaExpression? over = null;
        if (Take("="))
            Expressions();
        else if (Take("in"))
            over = Expressions()[0];
        Take("do");
        Block(End, () =>
        {
            foreach (var (place, name) in names.Index())
                Declare(new LuaVariable { Name = name.Value, Kind = LuaVariableKind.Loop, Start = name.Start, From = Last, Over = over, Place = place });
        });
        Take("end");
    }

    private LuaVariable Declare(LuaToken name, LuaVariableKind kind, int from, LuaExpression? value = null) =>
        Declare(new LuaVariable { Name = name.Value, Kind = kind, Start = name.Start, From = from, Value = value });

    private LuaVariable Declare(LuaVariable variable)
    {
        _block.Variables.Add(variable);
        source.Variables.Add(variable);
        return variable;
    }

    private void Local(int start)
    {
        if (Take("function"))
        {
            if (Now.Kind != LuaTokenKind.Name)
            {
                Function(start, null, Now.Start);
                return;
            }
            var name = Now;
            _at++;
            var itself = Declare(name, LuaVariableKind.Local, name.End);
            itself.Value = Function(start, name.Value, name.Start);
            return;
        }
        var names = NameList();
        var values = Take("=") ? Expressions() : null;
        for (var i = 0; i < names.Count; i++)
        {
            var value = values is null ? new LuaConstant("nil") { Start = names[i].Start, End = names[i].End, In = _in } : i < values.Count ? values[i] : null;
            Christen(value, names[i].Value, names[i].Start);
            Declare(names[i], LuaVariableKind.Local, Last, value);
        }
    }

    /// <summary>Gives a function with no name that of what it's put in.</summary>
    private static void Christen(LuaExpression? value, string name, int at)
    {
        if (value is LuaFunction { Name: null } function)
            (function.Name, function.NameAt) = (name, at);
    }

    private void FunctionStatement(int start)
    {
        if (Now.Kind != LuaTokenKind.Name)
        {
            Function(start, null, Now.Start);
            return;
        }
        var (nameAt, isMethod) = (Now.Start, false);
        LuaExpression target = Name();
        while (!isMethod && (Now.Is(".") || Now.Is(":")))
        {
            isMethod = Now.Is(":");
            _at++;
            target = Field(target);
        }
        Assign(target, Function(start, source.Text[nameAt..Last], nameAt, isMethod));
    }

    private void Assign(LuaExpression target, LuaExpression? value)
    {
        if (target is LuaName { Local: { } local })
            local.Changes = true;
        source.Assignments.Add((target, value));
    }

    private void CallOrAssignment()
    {
        var targets = new List<LuaExpression> { Suffixed() };
        while (Take(","))
            targets.Add(Suffixed());
        if (!Take("="))
            return;
        var values = Expressions();
        for (var i = 0; i < targets.Count; i++)
        {
            var value = i < values.Count ? values[i] : null;
            Christen(value, source.Text[targets[i].Start..targets[i].End], targets[i].Start);
            Assign(targets[i], value);
        }
    }

    // ---- Expressions -----------------------------------------------------------------------------------------------------

    private List<LuaExpression> Expressions()
    {
        var all = new List<LuaExpression> { Expression() };
        while (Take(","))
            all.Add(Expression());
        return all;
    }

    private LuaMissing Missing() => new() { Start = Last, End = Last, In = _in };

    private LuaExpression Expression(int limit = 0)
    {
        if (_depth >= Deepest)
        {
            _at++;
            return Missing();
        }
        _depth++;
        LuaExpression left;
        if (Now.Is("not") || Now.Is("-") || Now.Is("#"))
        {
            var op = Now;
            _at++;
            left = Operation(op.Value, null, Expression(Unary), op.Start);
        }
        else
        {
            left = Simple();
        }
        while (Now.Kind is LuaTokenKind.Symbol or LuaTokenKind.Keyword && Binary.TryGetValue(Now.Value, out var holds) && holds.Left > limit)
        {
            var op = Now.Value;
            _at++;
            left = Operation(op, left, Expression(holds.Right), left.Start);
        }
        _depth--;
        return left;
    }

    private LuaOperation Operation(string op, LuaExpression? left, LuaExpression right, int start)
    {
        foreach (var part in op == ".." ? new[] { left, right }.OfType<LuaString>() : [])
            part.IsJoined = true;
        var made = new LuaOperation(op, left, right) { Start = start, End = right.End, In = _in };
        right.Within = made;
        if (left is not null)
            left.Within = made;
        source.Operations.Add(made);
        return made;
    }

    private LuaExpression Simple()
    {
        var token = Now;
        switch (token)
        {
            case { Kind: LuaTokenKind.Number }:
                _at++;
                return new LuaNumber(token.Value) { Start = token.Start, End = token.End, In = _in };
            case { Kind: LuaTokenKind.String }:
                return Text();
            case { Kind: LuaTokenKind.Keyword, Value: "nil" or "true" or "false" }:
                _at++;
                return new LuaConstant(token.Value) { Start = token.Start, End = token.End, In = _in };
            case { Kind: LuaTokenKind.Keyword, Value: "function" }:
                _at++;
                return Function(token.Start, null, token.Start);
            case { Kind: LuaTokenKind.Symbol, Value: "..." }:
                _at++;
                return new LuaRest { Start = token.Start, End = token.End, In = _in };
            case { Kind: LuaTokenKind.Symbol, Value: "{" }:
                return Table();
            default:
                return Suffixed();
        }
    }

    private LuaString Text()
    {
        var token = Now;
        _at++;
        var text = new LuaString(token) { Start = token.Start, End = token.End, In = _in };
        source.Strings.Add(text);
        return text;
    }

    private LuaName Name()
    {
        var token = Now;
        _at++;
        LuaVariable? local = null;
        for (var block = _block; block is not null && local is null; block = block.Outer)
            local = block.Variables.LastOrDefault(v => v.Name == token.Value);
        var name = new LuaName(token.Value, local) { Start = token.Start, End = token.End, In = _in };
        source.Names.Add(name);
        return name;
    }

    /// <summary>The field after a dot, whose name may be still to come.</summary>
    private LuaField Field(LuaExpression of)
    {
        var isThere = Now.Kind == LuaTokenKind.Name;
        var field = new LuaField(of, isThere ? Now.Value : "", isThere ? Now.Start : Last, null) { Start = of.Start, End = isThere ? Now.End : Last, In = _in };
        if (isThere)
            _at++;
        of.Within = field;
        source.Fields.Add(field);
        return field;
    }

    private LuaExpression Suffixed()
    {
        LuaExpression value;
        var token = Now;
        if (token.Kind == LuaTokenKind.Name)
        {
            value = Name();
        }
        else if (Take("("))
        {
            var inner = Expression();
            Take(")");
            value = inner.Within = new LuaBrackets(inner) { Start = token.Start, End = Last, In = _in };
        }
        else
        {
            return Missing();
        }
        while (true)
        {
            if (Take("."))
            {
                value = Field(value);
            }
            else if (Take("["))
            {
                var key = Expression();
                Take("]");
                var field = new LuaField(value, (key as LuaString)?.Value, key.Start, key) { Start = value.Start, End = Last, In = _in };
                value.Within = key.Within = field;
                source.Fields.Add(field);
                value = field;
            }
            else if (Take(":"))
            {
                var method = Now.Kind == LuaTokenKind.Name ? Now.Value : "";
                if (method.Length > 0)
                    _at++;
                value = Call(value, method);
            }
            else if (Now.Is("(") || Now.Is("{") || Now.Kind == LuaTokenKind.String)
            {
                value = Call(value, null);
            }
            else
            {
                return value;
            }
        }
    }

    private LuaCallExpression Call(LuaExpression function, string? method)
    {
        var call = new LuaCallExpression(function, method) { Start = function.Start, End = Last, In = _in };
        function.Within = call;
        source.Calls.Add(call);
        if (Now.Kind == LuaTokenKind.String)
        {
            call.ArgumentsAt = Now.Start;
            call.IsClosed = !Now.IsOpen;
            call.Arguments.Add(Text());
        }
        else if (Now.Is("{"))
        {
            call.ArgumentsAt = Now.Start;
            call.IsClosed = true;
            call.Arguments.Add(Table());
        }
        else if (Take("("))
        {
            call.ArgumentsAt = Last;
            if (!Now.Is(")") && !IsOver)
            {
                call.Arguments.Add(Expression());
                while (Now.Is(","))
                {
                    call.Commas.Add(Now.Start);
                    _at++;
                    call.Arguments.Add(Expression());
                }
            }
            call.IsClosed = Take(")");
            if (call.Arguments is [LuaMissing])
                call.Arguments.Clear();
        }
        call.End = Last;
        foreach (var argument in call.Arguments)
            argument.Within = call;
        return call;
    }

    private LuaTableOf Table()
    {
        var table = new LuaTableOf { Start = Now.Start, In = _in };
        source.Tables.Add(table);
        _at++;
        while (!IsOver && !Now.Is("}"))
        {
            var before = _at;
            if (Take("["))
            {
                var key = Expression();
                Take("]");
                Take("=");
                key.Within = table;
                table.Fields.Add(((key as LuaString)?.Value, key.Start + 1, Expression()));
            }
            else if (Now.Kind == LuaTokenKind.Name && _at + 1 < _tokens.Count && _tokens[_at + 1].Is("="))
            {
                var name = Now;
                _at += 2;
                var value = Expression();
                Christen(value, name.Value, name.Start);
                table.Fields.Add((name.Value, name.Start, value));
            }
            else
            {
                table.Fields.Add((null, 0, Expression()));
            }
            if (!Take(",") && !Take(";") && !Now.Is("}") || _at == before)
                break;
        }
        Take("}");
        table.End = Last;
        foreach (var (_, _, value) in table.Fields)
            value.Within = table;
        return table;
    }

    private LuaFunction Function(int start, string? name, int nameAt, bool isMethod = false)
    {
        var function = new LuaFunction { Start = start, Name = name, NameAt = nameAt, In = _in, IsMethod = isMethod };
        source.Functions.Add(function);
        var (outer, from, parameters) = (_in, Last, new List<LuaToken>());
        if (Take("("))
        {
            while (Now.Kind == LuaTokenKind.Name || Now.Is(",") || Now.Is("..."))
            {
                if (Now.Kind == LuaTokenKind.Name)
                    parameters.Add(Now);
                _at++;
            }
            Take(")");
        }
        function.BodyAt = Last;
        _in = function;
        function.Body = Block(End, () =>
        {
            if (isMethod)
                function.Parameters.Add(Declare(new LuaToken(LuaTokenKind.Name, nameAt, nameAt, "self"), LuaVariableKind.Parameter, from));
            foreach (var parameter in parameters)
                function.Parameters.Add(Declare(parameter, LuaVariableKind.Parameter, parameter.End));
        }, from);
        _in = outer;
        Take("end");
        function.End = Last;
        return function;
    }
}
