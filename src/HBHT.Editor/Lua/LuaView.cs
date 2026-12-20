using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A Lua file to write in (docs/systems/editor.md#lua): its text (<see cref="LuaBox"/>), with what calls it over it and what's wrong, what's at the caret and a way to try it (<see cref="LuaTry"/>)
/// under it. What's typed is made the mod's by itself, as steps (<see cref="TypingSteps"/>): after a pause, as it's left, and before anything that goes by what the mod says.
/// </summary>
public partial class LuaView : VBoxContainer
{
    // How long after the last letter it's the mod's, what's wrong is said, and what's wrong with what's being written at the caret is.
    private const double TakenAfter = 2, SaidAfter = 0.7, SaidHereAfter = 2.5;

    // As many as are read at once, in a list that scrolls for the rest.
    private const int MostRows = 4, Row = 31;

    private static readonly Color Dim = new(1, 1, 1, 0.6f), LinkColour = new(0.55f, 0.75f, 1f), Stops = new(1f, 0.6f, 0.55f), Doubts = new(1f, 0.82f, 0.5f), At = new(1f, 0.88f, 0.5f);

    private readonly RecordTab _tab;
    private readonly LuaBox _box = new();
    private readonly OptionButton _functions = new() { Text = "Functions", FitToLongestItem = false, CustomMinimumSize = new Vector2(110, 0), ClipText = true, TooltipText = "Go to a function", FocusMode = FocusModeEnum.None };
    private readonly Button _find = new() { Text = "Find", TooltipText = "Find and replace (Ctrl+F), or go to a line (Ctrl+G)", FocusMode = FocusModeEnum.None };
    private readonly Button _rename = new() { Text = "Rename…", TooltipText = "Call the file something else, with every op that names it", FocusMode = FocusModeEnum.None };
    private readonly Button _try = new() { Text = "Try it", ToggleMode = true, TooltipText = "Run a function as the game would, and see what it does (F5)", FocusMode = FocusModeEnum.None };
    private readonly HBoxContainer _closed = new();
    private readonly Label _why = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.7f), CustomMinimumSize = new Vector2(120, 0) };
    private readonly Button _new = new() { Text = "New mod…" }, _open = new() { Text = "Open mod…" }, _copy = new() { Text = "Copy it into the mod…" };
    private readonly HFlowContainer _callers = new();
    private readonly VBoxContainer _lacks = new();
    private readonly HBoxContainer _finding = new() { Visible = false };
    private readonly LineEdit _what = new() { PlaceholderText = "Find, or :12 for a line", SizeFlagsHorizontal = SizeFlags.ExpandFill, SelectAllOnFocus = true, KeepEditingOnTextSubmit = true, CustomMinimumSize = new Vector2(90, 0) };
    private readonly LineEdit _with = new() { PlaceholderText = "Put in its place", SizeFlagsHorizontal = SizeFlags.ExpandFill, KeepEditingOnTextSubmit = true, CustomMinimumSize = new Vector2(90, 0) };
    private readonly Label _found = new() { Modulate = Dim };
    private readonly VSplitContainer _split = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly ScrollContainer _wrongs = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Visible = false };
    private readonly VBoxContainer _wrong = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Label _before = new() { ClipText = false }, _argument = new() { Modulate = At }, _after = new(), _more = new() { ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = Dim, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }, _place = new() { Modulate = Dim };
    private readonly LuaTry _trial;

    private ModSession? _session;
    private LuaWriter? _writer;
    private TypingSteps? _steps;
    private RecordId? _file;
    // The file's text as the mod had it when it was last shown.
    private string _shown = "";
    private LuaReport _report = new([], []);
    private IReadOnlyList<LuaMistake> _said = [];
    private double _sinceTyped = double.MaxValue;
    private int _line;
    private LuaOffer? _chosen;
    private bool _isChecked = true;
    // Whether the box has the text as it is, as one with characters it drops doesn't.
    private bool _canShow;

    public LuaView(RecordTab tab)
    {
        _tab = tab;
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        AddThemeConstantOverride("separation", 4);
        _trial = new LuaTry(tab) { Visible = false };
        var bar = new HBoxContainer();
        foreach (var control in new Control[] { _functions, _find, new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }, _rename, _try })
            bar.AddChild(control);
        AddChild(bar);
        foreach (var control in new Control[] { _why, _copy, _new, _open })
            _closed.AddChild(control);
        AddChild(_closed);
        _callers.AddThemeConstantOverride("h_separation", 10);
        _callers.AddThemeConstantOverride("v_separation", 0);
        AddChild(_callers);
        AddChild(_lacks);
        MakeFinding();
        AddChild(_finding);
        _split.AddChild(_box);
        _split.AddChild(_trial);
        AddChild(_split);
        _wrong.AddThemeConstantOverride("separation", 0);
        _wrongs.AddChild(_wrong);
        AddChild(_wrongs);
        var line = new HBoxContainer { ClipContents = true, CustomMinimumSize = new Vector2(0, 20) };
        line.AddThemeConstantOverride("separation", 0);
        foreach (var control in new Control[] { _before, _argument, _after, _more, _place })
            line.AddChild(control);
        AddChild(line);
        Listen();
    }

    private void Listen()
    {
        _functions.ItemSelected += at =>
        {
            _box.GoTo(_functions.GetItemMetadata((int)at).AsInt32());
            _functions.Select(-1);
            _functions.Text = "Functions";
        };
        _find.Pressed += () => ShowFinding("");
        _rename.Pressed += RenameFile;
        _try.Toggled += on =>
        {
            if (on)
                Try();
            else
                _trial.Visible = false;
        };
        _new.Pressed += () => _tab.Press(ModBar.Command.New);
        _open.Pressed += () => _tab.Press(ModBar.Command.Open);
        _copy.Pressed += () => _tab.CopyLua(_file!.Value);
        _box.Typed += OnTyped;
        _box.Followed += Follow;
        _box.UndoPressed += undo =>
        {
            Take();
            _tab.PressUndo(undo);
        };
        _box.CaretChanged += OnCaret;
        _box.GuiInput += OnKey;
        // As it's left for another field, tab or window, and not for a list or a menu of its own.
        _box.FocusExited += TakeLater;
        VisibilityChanged += TakeLater;
        _trial.RunPressed += Try;
        _trial.LinePicked += line => GoToLine(line);
        var menu = _box.GetMenu();
        menu.AddSeparator();
        menu.AddItem("Comment out, or back in\tCtrl+/", CommentItem);
        menu.AddItem("Go to it\tF12", FollowItem);
        menu.AddItem("Rename the function…\tF2", RenameItem);
        menu.AboutToPopup += () =>
        {
            menu.SetItemDisabled(menu.GetItemIndex(CommentItem), !_box.Editable);
            menu.SetItemDisabled(menu.GetItemIndex(RenameItem), !_box.Editable || HandlerHere is null);
        };
        menu.IdPressed += id =>
        {
            if (id == CommentItem)
                _box.Comment();
            else if (id == FollowItem)
                Follow(_box.CaretAt);
            else if (id == RenameItem)
                RenameHandler();
        };
    }

    private const int CommentItem = 9001, FollowItem = 9002, RenameItem = 9003;

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    private bool IsOwn => _session?.Mod is { } mod && _file?.Namespace == mod.Id;

    /// <summary>The file as the mod has it, its lines ended as a text box ends them; null for one that isn't there.</summary>
    private string? Now() => (IsOwn ? _session!.Mod!.Lua(_file!.Value.Key) : _session!.Plugins.Lua.SourceOf(_file!.Value))?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>Shows a file, or the one that's shown as it is now. Returns false where there's none.</summary>
    public bool Show(RecordId file)
    {
        var state = _tab.State;
        var isOther = _file != file || _session != state.Session;
        (_file, _session) = (file, state.Session);
        _writer = _box.Writer = new LuaWriter(state.Catalog, file);
        if (Now() is not { } text)
            return false;
        if (isOther)
        {
            _steps = new TypingSteps(() => Now() ?? "", typed => LuaEdits.Write(state.Session, file, typed), () => state.Session.Undo());
            (_sinceTyped, _said) = (double.MaxValue, []);
            // One that's only called something else now is looked at where it was.
            _box.Put(text, keeps: text == _box.Source);
            _steps.Forget(_box.GetVersion());
            (_isChecked, _canShow) = (false, _box.Source == text);
        }
        else if (!_steps!.IsTaking)
        {
            // Something else was done since, which is what Undo takes back first from now on. What's typed and not taken yet stays, to be taken over it.
            if (_box.Source == _shown)
                _box.Put(text, keeps: true);
            _steps.Forget(_box.GetVersion());
        }
        _shown = text;
        _box.Editable = IsOwn && _canShow;
        ShowBars();
        Check(all: !_isChecked || _sinceTyped > SaidAfter);
        _isChecked = true;
        if (_trial.Visible)
            _trial.Show(_writer);
        OnCaret();
        return true;
    }

    private void ShowBars()
    {
        var mod = _session!.Mod;
        _closed.Visible = !_box.Editable;
        _why.Text = mod is null ? "Open a mod, or make one, to write Lua of its own." : IsOwn ? "This has characters in it that can't be shown here, so it's to be changed with another editor."
            : $"This is {_file!.Value.Namespace}'s own, to read: a mod can't change another's Lua, but it can have a copy, and have what calls this call that.";
        (_new.Visible, _open.Visible, _copy.Visible) = (mod is null, mod is null, mod is not null && !IsOwn);
        _rename.Visible = _box.Editable;

        Empty(_callers);
        _callers.AddChild(new Label { Text = _writer!.Callers.Count == 0 ? "Nothing calls this yet. A trigger or a conversation does with “Call Lua”." : "Called by", Modulate = Dim });
        foreach (var caller in _writer.Callers)
            _callers.AddChild(Link(caller.InWords(_session.Catalog), $"{caller.Record}, {caller.Op}\nClick to open it.", () => _tab.OpenAt(caller.Record, caller.Op.Text)));
    }

    private static LinkButton Link(string text, string tooltip, Action pressed)
    {
        var link = new LinkButton { Text = text, TooltipText = tooltip, Underline = LinkButton.UnderlineMode.OnHover, FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        link.AddThemeColorOverride("font_color", LinkColour);
        link.Pressed += () => Callable.From(pressed).CallDeferred();
        return link;
    }

    /// <summary>Scrolls to the caret once the box has the size it's about to have.</summary>
    private void BringCaretInLater() => Callable.From(() => Callable.From(() => _box.AdjustViewportToCaret()).CallDeferred()).CallDeferred();

    private static void Empty(Node of)
    {
        foreach (var child in of.GetChildren())
        {
            of.RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>Goes to a line by its number, or a function by its name.</summary>
    public void PointAt(string path)
    {
        if (int.TryParse(path, out var line))
            GoToLine(line);
        else if (_writer?.Read(_box.Source) is { } source && (source.Handlers?.GetValueOrDefault(path) ?? source.Functions.FirstOrDefault(f => f.Name == path)) is { } function)
            GoToFunction(function);
        else
            _box.GrabFocus();
    }

    /// <summary>Into a function: to its first line, to write in it.</summary>
    private void GoToFunction(LuaFunction function)
    {
        var next = _box.Source.IndexOf('\n', function.BodyAt);
        var end = next < 0 ? -1 : _box.Source.IndexOf('\n', next + 1);
        _box.GoTo(next < 0 || next >= function.End ? function.NameAt : end < 0 ? _box.Source.Length : end);
    }

    private void GoToLine(int line)
    {
        var at = 0;
        for (var i = 1; i < line && _box.Source.IndexOf('\n', at) is >= 0 and var next; i++)
            at = next + 1;
        while (at < _box.Source.Length && _box.Source[at] is ' ' or '\t')
            at++;
        _box.GoTo(at);
    }

    // ---- Typing ----------------------------------------------------------------------------------------------------------

    private void OnTyped()
    {
        _sinceTyped = 0;
        _tab.Keep();
        Check(all: false);
        OnCaret();
    }

    /// <summary>Makes what's typed the mod's, if any is: before anything that goes by what the mod says.</summary>
    public void Take()
    {
        // What's as it was shown isn't typing, whatever has become of the file since, which may be gone.
        if (_steps is null || !_box.Editable || _steps.IsTaking || _session != _tab.StateNow?.Session || _box.Source == _shown || !_steps.IsBehind(_box.Source))
            return;
        try
        {
            _steps.Take(_box.Source, _box.GetVersion());
            _shown = _box.Source;
        }
        catch (ModEditException e)
        {
            _tab.Say(e.Message);
        }
    }

    /// <summary>Whether it's making its typing the mod's now, or undoing a step that's been taken back here, which nobody is to be shown: it's what they're looking at, or have just left.</summary>
    public bool IsTaking => _steps?.IsTaking == true;

    private void TakeLater() => Callable.From(() =>
    {
        if (IsInstanceValid(this) && !IsQueuedForDeletion() && !(_box.IsInsideTree() && _box.HasFocus()))
            Take();
    }).CallDeferred();

    public override void _Process(double delta)
    {
        if (_sinceTyped < double.MaxValue)
        {
            var was = _sinceTyped;
            _sinceTyped += delta;
            if (was < SaidAfter && _sinceTyped >= SaidAfter || was < SaidHereAfter && _sinceTyped >= SaidHereAfter)
                Check(all: true);
            // A list that's up is in the middle of a word.
            if (_sinceTyped >= TakenAfter && _box.Chosen is null)
            {
                Take();
                if (_sinceTyped >= SaidHereAfter)
                    _sinceTyped = double.MaxValue;
            }
        }
        if (_box.Chosen != _chosen)
        {
            _chosen = _box.Chosen;
            ShowCaret();
        }
    }

    // ---- What's wrong ----------------------------------------------------------------------------------------------------

    /// <summary>Finds what's wrong. What's been put right goes at once; what's new waits for a pause, so that nothing's said of a word that's half typed.</summary>
    /// <param name="all">Whether there's been one.</param>
    private void Check(bool all)
    {
        if (_writer is null)
            return;
        _report = _writer.Check(_box.Source);
        var caret = _box.CaretAt;
        bool IsBeingWritten(LuaMistake m) => _sinceTyped < SaidHereAfter && (m.StopsAll || m.Start <= caret && caret <= m.End + 1);
        var said = _said.Select(m => m.Message).ToHashSet();
        _said = [.. _report.Mistakes.Where(m => said.Contains(m.Message) || all && !IsBeingWritten(m))];
        _box.Mark(_said);
        ShowWrong();
        ShowFunctions();
    }

    private void ShowWrong()
    {
        Empty(_wrong);
        var source = _writer!.Read(_box.Source);
        foreach (var mistake in _said)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, Row) };
            var line = Link($"Line {source.LineOf(mistake.Start)}", "Go to it", () => _box.GoTo(Math.Min(mistake.Start, _box.Source.Length)));
            line.CustomMinimumSize = new Vector2(62, 0);
            row.AddChild(line);
            row.AddChild(new Label { Text = mistake.Message, TooltipText = PickList.Wrapped(mistake.Message), MouseFilter = MouseFilterEnum.Pass, Modulate = mistake.StopsAll ? Stops : Doubts, ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            if (mistake.Fix is { } fix && _box.Editable)
                row.AddChild(Button(fix.Text, () => Mend(fix)));
            _wrong.AddChild(row);
        }
        var height = Math.Min(_said.Count, MostRows) * Row;
        _wrongs.Visible = height > 0;
        // The box has less room with more of it, and the line that's being written is to stay in sight.
        if (height > _wrongs.CustomMinimumSize.Y && _box.HasFocus())
            BringCaretInLater();
        _wrongs.CustomMinimumSize = new Vector2(0, height);

        Empty(_lacks);
        foreach (var lack in _sinceTyped < SaidAfter ? [] : _report.Lacks)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = lack.Message, TooltipText = PickList.Wrapped(lack.Message), MouseFilter = MouseFilterEnum.Pass, Modulate = Doubts, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            if (_box.Editable)
            {
                if (lack.Nearest is { } near)
                    row.AddChild(Button($"Have it call {near}", () => Do(() => LuaEdits.Call(_session!, lack.Caller, near))));
                if (LuaFiles.IsHandlerName(lack.Caller.Handler))
                    row.AddChild(Button($"Make {lack.Caller.Handler}", () => Do(() => LuaEdits.MakeHandler(new RecordForm(_session!, lack.Caller.Record), lack.Caller.Op, lack.Caller.Handler, _file!.Value.Key))));
            }
            _lacks.AddChild(row);
        }
        _lacks.Visible = _lacks.GetChildCount() > 0;
    }

    private static Button Button(string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        // What it does may take it away.
        button.Pressed += () => Callable.From(pressed).CallDeferred();
        return button;
    }

    private void Mend(LuaFix fix)
    {
        if (fix.With is { } with)
        {
            _box.Replace(fix.Start, fix.End, with);
            _box.GrabFocus();
            return;
        }
        Do(() => fix.Do(_session!));
    }

    /// <summary>Does something to the mod, after what's typed, and says what's wrong where it can't be.</summary>
    private void Do(Action act)
    {
        Take();
        try
        {
            act();
        }
        catch (ModEditException e)
        {
            _tab.Say(e.Message);
        }
    }

    private void ShowFunctions()
    {
        var source = _writer!.Read(_box.Source);
        _functions.Clear();
        foreach (var function in source.Functions.Where(f => f.Name is not null))
        {
            _functions.AddItem(function.Name);
            _functions.SetItemMetadata(_functions.ItemCount - 1, function.NameAt);
        }
        _functions.Select(-1);
        _functions.Text = "Functions";
        _functions.Disabled = _functions.ItemCount == 0;
    }

    // ---- What's at the caret ---------------------------------------------------------------------------------------------

    private void OnCaret()
    {
        // Leaving a line is the end of what was being written on it.
        if (_box.GetCaretLine() is var line && line != _line)
        {
            _line = line;
            if (_sinceTyped < SaidHereAfter)
                _sinceTyped = Math.Max(_sinceTyped, SaidAfter - 0.2);
        }
        ShowCaret();
    }

    private void ShowCaret()
    {
        var (place, column) = _box.CaretPlace;
        _place.Text = $"  Line {place}, {column}";
        if (_writer is null)
            return;
        var about = _box.Chosen is { } offer ? new LuaAbout(0, 0, offer.Shown, offer.Detail) : _writer.CallAt(_box.Source, _box.CaretAt) ?? _writer.About(_box.Source, _box.CaretAt);
        var title = about?.Title ?? "";
        var (from, to) = about?.Argument ?? (title.Length, title.Length);
        (_before.Text, _argument.Text, _after.Text) = (title[..from], title[from..to], title[to..]);
        _more.Text = about is null ? "" : $"   {about.More}";
    }

    private void Follow(int at)
    {
        if (_writer?.About(_box.Source, at) is not { } about)
            return;
        if (about.Record is { } record)
        {
            Take();
            _tab.Open(record, record.Type is RecordTypes.Chunk or RecordTypes.MapObject or RecordTypes.Script ? PageSlot.Preview : PageSlot.Fields);
        }
        else if (about.GoTo is { } place)
        {
            _box.GoTo(place);
        }
    }

    // ---- Names -----------------------------------------------------------------------------------------------------------

    /// <summary>The function an op can call whose name the caret's on, or null.</summary>
    private string? HandlerHere => _writer?.Read(_box.Source) is { } source && source.TokenAt(_box.CaretAt) is { Kind: LuaTokenKind.Name } name && source.Handlers?.ContainsKey(name.Value) == true
        && LuaEdits.IsName(source, name.Value, name.Start) ? name.Value : null;

    private void RenameHandler()
    {
        if (HandlerHere is not { } name)
        {
            _tab.Say("Put the caret on the name of a function that a Call Lua can call, to rename it.");
            return;
        }
        ModDialogs.Rename(_tab.GetWindow(), $"Rename {name}", "What calls it follows.", name, now =>
        {
            Take();
            LuaEdits.RenameHandler(_session!, _file!.Value, name, now.Trim());
        });
    }

    private void RenameFile()
    {
        var file = _file!.Value;
        ModDialogs.Rename(_tab.GetWindow(), $"Rename {file.Key}", "Its name, with / for a folder. What calls it follows.", file.Key, now =>
        {
            Take();
            _tab.RenameLua(file, () => LuaEdits.Rename(_session!, file, LuaEdits.PathOf(now)));
        });
    }

    // ---- Trying ----------------------------------------------------------------------------------------------------------

    private void Try()
    {
        Take();
        if (_writer is null)
            return;
        _try.SetPressedNoSignal(true);
        if (!_trial.Visible)
        {
            _trial.Visible = true;
            _trial.Show(_writer);
            BringCaretInLater();
        }
        _ = BackgroundTask.Report(_trial.RunAsync(), e => _tab.Say(e.Message));
    }

    // ---- Finding ---------------------------------------------------------------------------------------------------------

    private void MakeFinding()
    {
        Button Small(string text, string tooltip, Action pressed)
        {
            var button = new Button { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None };
            button.Pressed += pressed;
            return button;
        }
        _finding.AddChild(_what);
        _finding.AddChild(_found);
        _finding.AddChild(Small("▲", "The one before (Shift+F3)", () => Find(-1)));
        _finding.AddChild(Small("▼", "The next (F3)", () => Find(1)));
        _finding.AddChild(_with);
        _finding.AddChild(Small("Replace", "This one, and on to the next (Enter in the box)", ReplaceOne));
        _finding.AddChild(Small("All", "Every one", ReplaceAll));
        _finding.AddChild(Small("×", "Done (Escape)", HideFinding));
        _what.TextChanged += _ => Find(0);
        _what.TextSubmitted += _ => Find(Input.IsKeyPressed(Key.Shift) ? -1 : 1);
        _with.TextSubmitted += _ => ReplaceOne();
        foreach (var box in new[] { _what, _with })
        {
            box.GuiInput += e =>
            {
                if (e is not InputEventKey { Pressed: true } key)
                    return;
                if (key.Keycode == Key.Escape)
                    HideFinding();
                else if (key.Keycode == Key.F3)
                    Find(key.ShiftPressed ? -1 : 1);
                else
                    return;
                box.AcceptEvent();
            };
        }
    }

    /// <param name="typed">What to look for, or none for what's picked in the text.</param>
    private void ShowFinding(string typed)
    {
        _finding.Visible = true;
        _with.Editable = _box.Editable;
        if (typed.Length > 0)
            _what.Text = typed;
        else if (_box.HasSelection() && _box.GetSelectedText() is var picked && !picked.Contains('\n', StringComparison.Ordinal))
            _what.Text = picked;
        _what.GrabFocus();
        if (typed.Length > 0)
        {
            // To go on from, where the rest is typed over.
            _what.Deselect();
            _what.CaretColumn = typed.Length;
        }
        Find(0);
    }

    private void HideFinding()
    {
        _finding.Visible = false;
        _box.SetSearchText("");
        _box.QueueRedraw();
        _box.GrabFocus();
    }

    private List<int> Finds()
    {
        var finds = new List<int>();
        for (var at = _what.Text.Length == 0 ? -1 : _box.Source.IndexOf(_what.Text, StringComparison.OrdinalIgnoreCase); at >= 0; at = _box.Source.IndexOf(_what.Text, at + _what.Text.Length, StringComparison.OrdinalIgnoreCase))
            finds.Add(at);
        return finds;
    }

    /// <summary>Goes to the next of what's looked for (1), the one before (-1), or the first from where the caret is (0). The keys stay where they are.</summary>
    private void Find(int by)
    {
        if (_what.Text.StartsWith(':'))
        {
            _box.SetSearchText("");
            _found.Text = "";
            if (int.TryParse(_what.Text.AsSpan(1), out var line) && by != 0)
            {
                HideFinding();
                GoToLine(line);
            }
            return;
        }
        _box.SetSearchText(_what.Text);
        _box.SetSearchFlags(0);
        _box.QueueRedraw();
        var finds = Finds();
        if (finds.Count == 0)
        {
            _found.Text = _what.Text.Length == 0 ? "" : "none";
            return;
        }
        var caret = _box.HasSelection() ? _box.CaretAt - _what.Text.Length : _box.CaretAt;
        var at = by < 0 ? finds.FindLastIndex(f => f < caret) : finds.FindIndex(f => by == 0 ? f >= caret : f > caret || !_box.HasSelection() && f == caret);
        at = at < 0 ? by < 0 ? finds.Count - 1 : 0 : at;
        var (box, focus) = (_box, GetViewport().GuiGetFocusOwner());
        box.GoTo(finds[at], finds[at] + _what.Text.Length);
        focus?.GrabFocus();
        _found.Text = $"{at + 1} of {finds.Count}";
    }

    private void ReplaceOne()
    {
        if (!_box.Editable || _what.Text.Length == 0)
            return;
        if (_box.HasSelection() && string.Equals(_box.GetSelectedText(), _what.Text, StringComparison.OrdinalIgnoreCase))
        {
            var start = _box.CaretAt - _what.Text.Length;
            _box.Deselect();
            _box.Replace(start, start + _what.Text.Length, _with.Text);
        }
        Find(1);
    }

    private void ReplaceAll()
    {
        if (!_box.Editable || Finds() is not { Count: > 0 } finds)
            return;
        _box.BeginComplexOperation();
        foreach (var at in Enumerable.Reverse(finds))
            _box.Replace(at, at + _what.Text.Length, _with.Text);
        _box.EndComplexOperation();
        _tab.Say($"Replaced {finds.Count}.");
        Find(0);
    }

    // ---- Keys ------------------------------------------------------------------------------------------------------------

    private void OnKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key)
            return;
        var ctrl = key is { CtrlPressed: true, AltPressed: false, ShiftPressed: false };
        var bare = key is { CtrlPressed: false, AltPressed: false };
        switch (key.Keycode)
        {
            case Key.F or Key.H when ctrl:
                ShowFinding("");
                break;
            case Key.G when ctrl:
                ShowFinding(":");
                break;
            case Key.F3 when bare && _what.Text.Length > 0:
                Find(key.ShiftPressed ? -1 : 1);
                break;
            case Key.F5 when bare:
                Try();
                break;
            case Key.F2 when bare && _box.Editable:
                RenameHandler();
                break;
            case Key.Escape when bare && _finding.Visible && _box.Chosen is null:
                HideFinding();
                break;
            default:
                return;
        }
        _box.AcceptEvent();
    }
}
