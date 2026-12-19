using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A record as JSON, whole, as the open mod sees it, to change by hand and apply as one step (<see cref="ModSession.SetJson"/>). What's typed and not
/// applied is kept, record by record, until it's applied or put back, whatever else is opened or undone meanwhile.
/// </summary>
public partial class JsonPanel : VBoxContainer
{
    private static readonly Color Refused = new(1, 0.5f, 0.4f), Dim = new(0.7f, 0.7f, 0.7f);

    private readonly CodeEdit _text = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill,
        GuttersDrawLineNumbers = true,
        IndentAutomatic = true,
        IndentUseSpaces = true,
        IndentSize = 2,
        AutoBraceCompletionEnabled = true,
        AutoBraceCompletionHighlightMatching = true,
        WrapMode = TextEdit.LineWrappingMode.Boundary,
    };
    private readonly Button _apply = new() { Text = "Apply", TooltipText = "Make the record what's written here, as one step to undo (Ctrl+Enter)" };
    private readonly Button _putBack = new() { Text = "Put back", TooltipText = "Forget what's typed here, for the record as it is" };
    private readonly Label _note = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Dictionary<RecordId, string> _typed = [];

    private ModSession? _session;
    private RecordId? _record;
    // The record as it was last shown, which the text is unless something's been typed.
    private string _shown = "";
    private bool _stale;

    public JsonPanel()
    {
        AddThemeConstantOverride("separation", 6);
        var font = new SystemFont { FontNames = ["Cascadia Mono", "Consolas", "DejaVu Sans Mono", "monospace"] };
        _text.AddThemeFontOverride("font", font);
        _text.SyntaxHighlighter = Colours();
        var bar = new HBoxContainer();
        bar.AddChild(_apply);
        bar.AddChild(_putBack);
        bar.AddChild(_note);
        AddChild(bar);
        AddChild(_text);
        _apply.Pressed += Apply;
        _putBack.Pressed += PutBack;
        _text.TextChanged += () =>
        {
            Remember();
            Say("");
            ShowButtons();
        };
        _text.GuiInput += OnTextInput;
        // Text takes a while to lay out, as a chunk's does, so it waits until it's looked at.
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree() && _stale)
                Read();
        };
    }

    /// <summary>Undo or redo was pressed in the text with none of its own left, so it's the mod's that's meant.</summary>
    public event Action<bool>? UndoPressed;

    /// <summary>The records with something typed that isn't applied.</summary>
    public IReadOnlyCollection<RecordId> Unapplied => _typed.Keys;

    /// <summary>Forgets what's typed, as another mod is opened.</summary>
    public void Forget() => _typed.Clear();

    /// <summary>Shows a record, or the one shown as an edit left it.</summary>
    public void Show(ModSession? session, RecordId? record)
    {
        if (_record != record || _session != session)
            Say("");
        (_session, _record) = (session, record);
        _stale = true;
        if (IsVisibleInTree())
            Read();
    }

    /// <summary>Makes the record what's typed. A refusal is shown, and the text stays as it is.</summary>
    public void Apply()
    {
        if (_session is not { Mod: not null } session || _record is not { } record || !_typed.TryGetValue(record, out var text))
            return;
        // Taken off first, as the session tells of the change before this is done, and then what's shown is the record.
        _typed.Remove(record);
        try
        {
            var change = session.SetJson(record, text);
            Read();
            Say(change.Records.Count == 0 ? "That's what it was already." : "Applied.");
        }
        catch (Exception e)
        {
            _typed[record] = text;
            Read();
            Say(e.Message, Refused);
            if (e is not ModEditException)
                GD.PrintErr(e.ToString());
        }
    }

    /// <summary>Types over the record's whole text, for scripts.</summary>
    public void Type(string text)
    {
        _text.Text = text;
        Remember();
        ShowButtons();
    }

    private void PutBack()
    {
        if (_record is { } record)
            _typed.Remove(record);
        Read();
        Say("");
    }

    private void Remember()
    {
        if (_record is not { } record)
            return;
        if (_text.Text == _shown)
            _typed.Remove(record);
        else
            _typed[record] = _text.Text;
    }

    /// <summary>Puts the record's text in the box, or what's typed of it.</summary>
    private void Read()
    {
        _stale = false;
        var now = _record is { } id && _session is { } session ? session.GetText(id) : null;
        // A record no plugin has starts from its ID, if the mod can have it.
        now ??= _record is { } own && own.Namespace == _session?.Mod?.Id && RecordTypes.ClassOf(own.Type) is not null ? $"{{\n  \"id\": \"{own}\"\n}}" : "";
        var typed = _record is { } record ? _typed.GetValueOrDefault(record) : null;
        var moved = typed is not null && _shown != now && _text.Text == typed;
        if (_shown != now)
            Say("");
        _shown = now;
        if (_text.Text != (typed ?? now))
        {
            var (line, column, scroll) = (_text.GetCaretLine(), _text.GetCaretColumn(), _text.ScrollVertical);
            // A new text has no steps of its own to undo, so that Undo then means the mod's.
            _text.Text = typed ?? now;
            _text.ClearUndoHistory();
            _text.SetCaretLine(Math.Min(line, _text.GetLineCount() - 1));
            _text.SetCaretColumn(column);
            _text.ScrollVertical = scroll;
        }
        if (moved)
            Say("The record has changed since you started typing. Applying makes it what's written here.");
        else if (typed is not null && _note.Text.Length == 0)
            Say("This isn't applied yet.");
        _text.Editable = _session?.Mod is not null && now.Length > 0;
        if (_record is null)
            Say("");
        else if (now.Length == 0)
            Say($"{_record} has no record to change.");
        else if (_session?.Mod is null)
            Say("Open a mod, or make one, to change this.");
        ShowButtons();
    }

    private void ShowButtons() => _apply.Disabled = _putBack.Disabled = _record is not { } record || !_typed.ContainsKey(record);

    private void Say(string text, Color? colour = null)
    {
        _note.Text = text;
        _note.Modulate = colour ?? Dim;
    }

    private void OnTextInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, CtrlPressed: true, Keycode: Key.Enter or Key.KpEnter })
            Apply();
        else if (e.IsActionPressed("ui_undo", exactMatch: true) && !_text.HasUndo())
            UndoPressed?.Invoke(true);
        else if (e.IsActionPressed("ui_redo", exactMatch: true) && !_text.HasRedo())
            UndoPressed?.Invoke(false);
        else
            return;
        _text.AcceptEvent();
    }

    private static CodeHighlighter Colours()
    {
        var colours = new CodeHighlighter
        {
            NumberColor = new Color(0.72f, 0.84f, 0.6f),
            SymbolColor = new Color(0.75f, 0.75f, 0.78f),
            FunctionColor = new Color(0.9f, 0.9f, 0.9f),
            MemberVariableColor = new Color(0.9f, 0.9f, 0.9f),
        };
        colours.AddColorRegion("\"", "\"", new Color(0.62f, 0.8f, 1f));
        foreach (var word in new[] { "true", "false", "null" })
            colours.AddKeywordColor(word, new Color(1f, 0.72f, 0.5f));
        return colours;
    }
}
