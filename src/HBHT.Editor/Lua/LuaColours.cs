using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>Colours a Lua file by its words (<see cref="LuaTokens"/>), the game's functions and the records' IDs told apart from the rest. It's asked for a line as that's drawn.</summary>
public partial class LuaColours : SyntaxHighlighter
{
    private static readonly Color Plain = new(0.9f, 0.9f, 0.9f), Keyword = new(1f, 0.72f, 0.5f), Number = new(0.72f, 0.84f, 0.6f), Text = new(0.86f, 0.8f, 0.58f), Id = new(0.62f, 0.8f, 1f), Comment = new(0.56f, 0.64f, 0.56f),
        Game = new(0.62f, 0.86f, 0.8f), Library = new(0.78f, 0.74f, 0.95f), Symbol = new(0.72f, 0.72f, 0.76f), Wrong = new(1f, 0.5f, 0.45f);

    /// <summary>What the file has to call.</summary>
    public LuaKnown Api { get; set; } = LuaKnown.Handlers;

    private string? _text;
    private readonly List<LuaToken> _tokens = [];
    // Where each line starts, in the text as C# counts it.
    private readonly List<int> _lines = [];

    public override void _ClearHighlightingCache() => _text = null;

    public override Godot.Collections.Dictionary _GetLineSyntaxHighlighting(int line)
    {
        var made = new Godot.Collections.Dictionary();
        if (GetTextEdit() is not LuaBox box)
            return made;
        if (!ReferenceEquals(_text, box.Source))
        {
            _text = box.Source;
            _tokens.Clear();
            _tokens.AddRange(LuaTokens.Of(_text));
            _lines.Clear();
            _lines.Add(0);
            for (var at = _text.IndexOf('\n'); at >= 0; at = _text.IndexOf('\n', at + 1))
                _lines.Add(at + 1);
        }
        if (line >= _lines.Count)
            return made;
        var (start, end) = (_lines[line], line + 1 < _lines.Count ? _lines[line + 1] - 1 : _text!.Length);
        var column = -1;
        for (var i = First(start); i < _tokens.Count && _tokens[i].Start <= end; i++)
        {
            var token = _tokens[i];
            if (token.End <= start)
                continue;
            Add(Math.Max(token.Start, start), ColourOf(i));
        }
        return made;

        // A colour holds until the next, so one's only needed where it changes, and in the columns' order.
        void Add(int at, Color colour)
        {
            var place = LuaBox.ColumnOf(_text!, start, at);
            if (place <= column)
                return;
            column = place;
            made[place] = new Godot.Collections.Dictionary { ["color"] = colour };
        }
    }

    /// <summary>The first word that ends after a place.</summary>
    private int First(int at)
    {
        var (low, high) = (0, _tokens.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_tokens[middle].End <= at)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private Color ColourOf(int i)
    {
        var token = _tokens[i];
        switch (token.Kind)
        {
            case LuaTokenKind.Keyword:
                return Keyword;
            case LuaTokenKind.Number:
                return Number;
            case LuaTokenKind.Comment:
                return Comment;
            case LuaTokenKind.Unknown:
                return Wrong;
            case LuaTokenKind.Symbol:
                return Symbol;
            case LuaTokenKind.String:
                return RecordId.TryParse(token.Value, out _) ? Id : Text;
        }
        // A table's name, or what comes after its dot.
        var of = i >= 2 && _tokens[i - 1].Is(".") && _tokens[i - 2].Kind == LuaTokenKind.Name && !(i >= 3 && _tokens[i - 3].Is(".")) ? _tokens[i - 2].Value : "";
        var isField = i >= 1 && (_tokens[i - 1].Is(".") || _tokens[i - 1].Is(":"));
        if (isField ? of.Length > 0 && Api.Of($"{of}.{token.Value}") is not null : Api.AllTables.Contains(token.Value) && i + 1 < _tokens.Count && _tokens[i + 1].Is("."))
            return Api.Tables.Contains(isField ? of : token.Value) ? Game : Library;
        return !isField && Api.Of(token.Value) is { Table: "" } ? Library : Plain;
    }
}
