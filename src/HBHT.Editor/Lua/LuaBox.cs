using HBHT.Core.Lua;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The box a Lua file is written in: Godot's code box with the words of <see cref="LuaWriter"/>. It offers what can be written as it's typed, puts a new line where it goes, marks what's wrong, and says
/// what's under the mouse. Places in it are counted as C# counts the text (<see cref="Source"/>), and the box's own lines and columns stay in here.
/// </summary>
public partial class LuaBox : CodeEdit
{
    private static readonly Color Wrong = new(1f, 0.42f, 0.38f), Doubtful = new(1f, 0.75f, 0.35f);

    private readonly Marks _marks;
    private LuaOffers? _offers;
    private string _source = "";
    // Whether the last key typed a letter, which is when something's offered.
    private bool _letter;
    private bool _writing;

    public LuaBox()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        GuttersDrawLineNumbers = true;
        IndentUseSpaces = true;
        IndentSize = 2;
        AutoBraceCompletionEnabled = true;
        AutoBraceCompletionHighlightMatching = true;
        CodeCompletionEnabled = true;
        CaretMultiple = true;
        HighlightCurrentLine = true;
        HighlightAllOccurrences = true;
        ScrollPastEndOfFile = true;
        // What's found is picked while the keys are in the box that looks for it.
        DeselectOnFocusLossEnabled = false;
        MinimapDraw = false;
        ClearStringDelimiters();
        AddStringDelimiter("\"", "\"", true);
        AddStringDelimiter("'", "'", true);
        ClearCommentDelimiters();
        AddCommentDelimiter("--", "", true);
        AddThemeFontOverride("font", new SystemFont { FontNames = ["Cascadia Mono", "Consolas", "DejaVu Sans Mono", "monospace"] });
        AddThemeColorOverride("current_line_color", new Color(1, 1, 1, 0.045f));
        // One to read is read as easily: the box's ground and what's said over it are enough to tell it.
        AddThemeColorOverride("font_readonly_color", new Color(0.9f, 0.9f, 0.9f));
        AddThemeColorOverride("word_highlighted_color", new Color(0.55f, 0.75f, 1, 0.16f));
        AddThemeConstantOverride("completion_lines", 10);
        AddThemeConstantOverride("completion_max_width", 60);
        SyntaxHighlighter = new LuaColours();
        _marks = new Marks(this) { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_marks);
        _marks.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Draw += _marks.QueueRedraw;
        TextChanged += OnChanged;
    }

    /// <summary>What knows what can be written, over the records as they are now.</summary>
    public LuaWriter? Writer
    {
        get;
        set
        {
            field = value;
            if (value is not null)
                ((LuaColours)SyntaxHighlighter).Api = value.Api;
        }
    }

    /// <summary>The text.</summary>
    public string Source => _source;

    /// <summary>Something was typed, pasted, or taken back.</summary>
    public event Action? Typed;

    /// <summary>What's at a place was asked to be gone to, with Ctrl and a click or F12.</summary>
    public event Action<int>? Followed;

    /// <summary>Undo, or redo, was pressed with nothing typed left to take back.</summary>
    public event Action<bool>? UndoPressed;

    // ---- The text --------------------------------------------------------------------------------------------------------

    /// <summary>Puts another text in the box, with the caret and what's in sight left where they were, as far as they can be.</summary>
    /// <param name="keeps">Whether it's the same file as before.</param>
    public void Put(string text, bool keeps)
    {
        var (line, column, scroll) = (GetCaretLine(), GetCaretColumn(), ScrollVertical);
        _writing = true;
        // Where a change was made is where whoever undoes it looks.
        var same = keeps ? Enumerable.Range(0, Math.Min(text.Length, _source.Length)).FirstOrDefault(i => text[i] != _source[i], Math.Min(text.Length, _source.Length)) : 0;
        var isSame = keeps && text == _source;
        Text = text;
        _source = Text;
        ClearUndoHistory();
        RemoveSecondaryCarets();
        var step = LuaTyping.StepOf(text);
        (IndentUseSpaces, IndentSize) = (step != "\t", step == "\t" ? 4 : step.Length);
        if (isSame)
        {
            SetCaretLine(line, adjustViewport: false);
            SetCaretColumn(column, adjustViewport: false);
        }
        else
        {
            CaretAt = same;
        }
        ScrollVertical = keeps ? Math.Min(scroll, GetLineCount() - 1) : 0;
        if (keeps && !isSame)
            AdjustViewportToCaret();
        _writing = false;
    }

    private void OnChanged()
    {
        _source = Text;
        if (_writing)
            return;
        // What's wrong is found again in a moment, and what's marked of it is where it was only until then.
        _marks.Moved();
        Typed?.Invoke();
        if (_letter)
        {
            _letter = false;
            Outdent();
            Offer(asked: false);
        }
        else if (GetCodeCompletionSelectedIndex() >= 0)
        {
            Offer(asked: false);
        }
    }

    // ---- Places ----------------------------------------------------------------------------------------------------------

    /// <summary>The column of a place in a line, counted in characters as Godot counts them, where C# counts two for some.</summary>
    internal static int ColumnOf(string text, int lineStart, int at)
    {
        var column = 0;
        for (var i = lineStart; i < at && i < text.Length; i++)
        {
            if (!char.IsLowSurrogate(text[i]))
                column++;
        }
        return column;
    }

    private (int Line, int Column) PlaceOf(int at)
    {
        at = Math.Clamp(at, 0, _source.Length);
        var start = at == 0 ? 0 : _source.LastIndexOf('\n', at - 1) + 1;
        return (_source.AsSpan(0, start).Count('\n'), ColumnOf(_source, start, at));
    }

    private int At(int line, int column)
    {
        var at = 0;
        for (; line > 0; line--)
        {
            at = _source.IndexOf('\n', at) + 1;
            if (at == 0)
                return _source.Length;
        }
        for (; column > 0 && at < _source.Length && _source[at] != '\n'; column--)
            at += char.IsHighSurrogate(_source[at]) ? 2 : 1;
        return at;
    }

    /// <summary>Where the caret is.</summary>
    public int CaretAt
    {
        get => At(GetCaretLine(), GetCaretColumn());
        set
        {
            var (line, column) = PlaceOf(value);
            SetCaretLine(line, adjustViewport: false);
            SetCaretColumn(column);
        }
    }

    public (int Line, int Column) CaretPlace => (GetCaretLine() + 1, GetCaretColumn() + 1);

    /// <summary>Goes to a place, with some of what's round it in sight, and picks what's there to an end, if one's given.</summary>
    public void GoTo(int at, int? end = null)
    {
        Deselect();
        RemoveSecondaryCarets();
        CaretAt = end ?? at;
        if (end is { } to)
        {
            var ((line, column), (toLine, toColumn)) = (PlaceOf(at), PlaceOf(to));
            Select(line, column, toLine, toColumn);
        }
        CenterViewportToCaret();
        GrabFocus();
    }

    /// <summary>Writes something in place of a part of the text, as one thing to take back.</summary>
    public void Replace(int start, int end, string with, int? caret = null)
    {
        var ((line, column), (toLine, toColumn)) = (PlaceOf(start), PlaceOf(end));
        BeginComplexOperation();
        RemoveSecondaryCarets();
        // What's written at the caret goes in place of what's picked.
        Deselect();
        if (end > start)
            RemoveText(line, column, toLine, toColumn);
        SetCaretLine(line, adjustViewport: false);
        SetCaretColumn(column, adjustViewport: false);
        if (with.Length > 0)
            InsertTextAtCaret(with);
        EndComplexOperation();
        _source = Text;
        CaretAt = caret ?? start + with.Length;
    }

    // ---- What's offered --------------------------------------------------------------------------------------------------

    /// <summary>The one chosen in the list that's up, or null for none.</summary>
    public LuaOffer? Chosen => GetCodeCompletionSelectedIndex() is >= 0 and var at && at < _offers?.Items.Count ? _offers.Items[at] : null;

    public override void _RequestCodeCompletion(bool force) => Offer(asked: true);

    private void Offer(bool asked)
    {
        _offers = Editable && GetCaretCount() == 1 && !HasSelection() ? Writer?.At(_source, CaretAt, asked) : null;
        if (_offers is null)
        {
            if (GetCodeCompletionSelectedIndex() >= 0)
                CancelCodeCompletion();
            return;
        }
        foreach (var offer in _offers.Items)
        {
            var (kind, colour) = offer.Kind switch
            {
                LuaOfferKind.Function => (CodeCompletionKind.Function, new Color(0.62f, 0.86f, 0.8f)),
                LuaOfferKind.Table => (CodeCompletionKind.Class, new Color(0.62f, 0.86f, 0.8f)),
                LuaOfferKind.Fact => (CodeCompletionKind.Member, new Color(0.95f, 0.88f, 0.65f)),
                LuaOfferKind.Record => (CodeCompletionKind.NodePath, new Color(0.62f, 0.8f, 1f)),
                LuaOfferKind.Word => (CodeCompletionKind.Constant, new Color(0.86f, 0.8f, 0.58f)),
                LuaOfferKind.Keyword => (CodeCompletionKind.PlainText, new Color(1f, 0.72f, 0.5f)),
                _ => (CodeCompletionKind.Variable, new Color(0.9f, 0.9f, 0.9f)),
            };
            AddCodeCompletionOption(kind, offer.Shown, offer.Inserts, colour);
        }
        UpdateCodeCompletionOptions(force: true);
    }

    // They're found already, for what's typed and in their order.
    public override Godot.Collections.Array<Godot.Collections.Dictionary> _FilterCodeCompletionCandidates(Godot.Collections.Array<Godot.Collections.Dictionary> candidates) => candidates;

    public override void _ConfirmCodeCompletion(bool replace)
    {
        if (Chosen is not { } offer || _offers is not { } offers)
        {
            CancelCodeCompletion();
            return;
        }
        CancelCodeCompletion();
        Replace(offers.Start, offers.End, offer.Inserts, offers.Start + offer.Inserts.Length - offer.Back);
        if (offer.GoesOn)
            Callable.From(() => Offer(asked: true)).CallDeferred();
    }

    // ---- Keys ------------------------------------------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, CtrlPressed: true, AltPressed: false } click && PlaceAt(click.Position) is { } at)
        {
            Followed?.Invoke(at);
            AcceptEvent();
            return;
        }
        if (e is not InputEventKey { Pressed: true } key)
            return;
        var (ctrl, shift, alt) = (key.CtrlPressed, key.ShiftPressed, key.AltPressed);
        _letter = key.Unicode > 32 && !ctrl;
        if (Editable && Press(key, ctrl, shift, alt) || !ctrl && !alt && key.Keycode == Key.F12 && Follow())
            AcceptEvent();
        else if (e.IsActionPressed("ui_undo", allowEcho: true, exactMatch: true) && !HasUndo() || !Editable && e.IsActionPressed("ui_undo", exactMatch: true))
            Tell(undo: true);
        else if (e.IsActionPressed("ui_redo", allowEcho: true, exactMatch: true) && !HasRedo() || !Editable && e.IsActionPressed("ui_redo", exactMatch: true))
            Tell(undo: false);

        void Tell(bool undo)
        {
            UndoPressed?.Invoke(undo);
            AcceptEvent();
        }
    }

    private bool Follow()
    {
        Followed?.Invoke(CaretAt);
        return true;
    }

    private bool Press(InputEventKey key, bool ctrl, bool shift, bool alt)
    {
        switch (key.Keycode)
        {
            case Key.Enter or Key.KpEnter when !ctrl && !alt && GetCodeCompletionSelectedIndex() < 0 && GetCaretCount() == 1:
                if (HasSelection())
                    DeleteSelection();
                _source = Text;
                var at = CaretAt;
                var (inserts, caret) = LuaTyping.Enter(_source, at);
                Replace(at, at, inserts, at + caret);
                return true;
            case Key.Slash or Key.KpDivide when ctrl && !alt:
                Comment();
                return true;
            case Key.Up or Key.Down when alt && !ctrl && !shift:
                if (key.Keycode == Key.Up)
                    MoveLinesUp();
                else
                    MoveLinesDown();
                return true;
            case Key.K when ctrl && shift:
                DeleteLines();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Puts a word that closes something under what it closes, once its last letter is typed.</summary>
    private void Outdent()
    {
        if (GetCaretCount() > 1 || LuaTyping.Closing(_source, CaretAt) is not { } blank)
            return;
        var (caret, start) = (CaretAt, _source.LastIndexOf('\n', Math.Max(0, CaretAt - 1)) + 1);
        var end = start;
        while (end < caret && _source[end] is ' ' or '\t')
            end++;
        if (_source[start..end] != blank)
            Replace(start, end, blank, caret - (end - start) + blank.Length);
    }

    /// <summary>Puts the lines that are picked, or the caret's, in a comment, or takes them out of one.</summary>
    public void Comment()
    {
        var (first, last) = HasSelection() ? (GetSelectionFromLine(), GetSelectionToLine()) : (GetCaretLine(), GetCaretLine());
        // A selection that ends at a line's start has none of it.
        if (last > first && GetSelectionToColumn() == 0)
            last--;
        var column = GetCaretColumn();
        var lines = LuaTyping.Comment([.. Enumerable.Range(first, last - first + 1).Select(GetLine)]);
        var isPicked = HasSelection();
        Deselect();
        BeginComplexOperation();
        for (var i = 0; i < lines.Count; i++)
        {
            if (GetLine(first + i) != lines[i])
                SetLine(first + i, lines[i]);
        }
        EndComplexOperation();
        _source = Text;
        if (isPicked)
        {
            Select(first, 0, last, GetLine(last).Length);
        }
        else
        {
            // On to the next, so that some in a row are a key held down.
            SetCaretLine(Math.Min(last + 1, GetLineCount() - 1));
            SetCaretColumn(column);
        }
    }

    // ---- The mouse -------------------------------------------------------------------------------------------------------

    /// <summary>The place in the text at a point of the box, or null where there's none.</summary>
    private int? PlaceAt(Vector2 point) => GetLineColumnAtPos((Vector2I)point, clampLine: false, clampColumn: false) is { X: >= 0, Y: >= 0 } place ? At(place.Y, place.X) : null;

    public override string _GetTooltip(Vector2 atPosition)
    {
        if (PlaceAt(atPosition) is not { } at || Writer is not { } writer)
            return "";
        var said = _marks.Wrong.Where(m => m.Start <= at && at <= m.End).Select(m => m.Message).ToList();
        if (writer.About(_source, at) is { } about)
            said.Add($"{about.Title}{(about.More.Length == 0 ? "" : $"\n{about.More}")}{(about.Record is not null ? "\nCtrl+click to open it." : "")}");
        return said.Count == 0 ? "" : PickList.Wrapped(string.Join("\n\n", said));
    }

    // ---- What's wrong ----------------------------------------------------------------------------------------------------

    /// <summary>Marks what's wrong in the text as it is now.</summary>
    public void Mark(IReadOnlyList<LuaMistake> mistakes)
    {
        for (var i = 0; i < GetLineCount(); i++)
            SetLineBackgroundColor(i, new Color(0, 0, 0, 0));
        foreach (var mistake in mistakes)
        {
            var line = PlaceOf(mistake.Start).Line;
            if (line < GetLineCount())
                SetLineBackgroundColor(line, (mistake.StopsAll ? Wrong : Doubtful) with { A = 0.09f });
        }
        _marks.Show(mistakes);
    }

    /// <summary>Draws a wavy line under each mistake, over the box.</summary>
    private sealed partial class Marks(LuaBox box) : Control
    {
        public IReadOnlyList<LuaMistake> Wrong { get; private set; } = [];

        private bool _moved;

        public void Show(IReadOnlyList<LuaMistake> mistakes)
        {
            (Wrong, _moved) = (mistakes, false);
            QueueRedraw();
        }

        public void Moved()
        {
            _moved = true;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_moved)
                return;
            foreach (var mistake in Wrong)
            {
                var ((line, from), (toLine, to)) = (box.PlaceOf(mistake.Start), box.PlaceOf(mistake.End));
                // One over several lines is marked on its first.
                if (toLine > line)
                    to = box.GetLine(line).Length;
                var start = box.GetRectAtLineColumn(line, from);
                var end = box.GetRectAtLineColumn(line, Math.Max(to, from + 1));
                if (start.Position.X < 0 || start.Position.Y < 0)
                    continue;
                var x = start.Position.X + (float)(from == 0 ? 0 : start.Size.X);
                var last = end.Position.X < 0 || end.Position.Y != start.Position.Y ? Size.X : end.End.X;
                Wave(x, Math.Max(last, x + 6), start.End.Y - 1, mistake.StopsAll ? LuaBox.Wrong : Doubtful);
            }
        }

        private void Wave(float from, float to, float y, Color colour)
        {
            var points = new List<Vector2>();
            for (var (x, up) = (from, false); x < to + 2; x += 2, up = !up)
                points.Add(new Vector2(x, y + (up ? -1.5f : 0.5f)));
            if (points.Count > 1)
                DrawPolyline([.. points], colour, 1);
        }
    }
}
