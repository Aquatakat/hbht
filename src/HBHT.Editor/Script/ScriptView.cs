using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A script's page (docs/systems/editor.md#conversations): its cards to read and write in (<see cref="ScriptCanvas"/>), and beside them the game's own box with the line that's chosen, the rest of
/// that line as a form, a player and the script's facts. What each key and button does to the script is <see cref="ScriptForm"/>'s; this is which of them it is, and what's being written meanwhile.
/// </summary>
public partial class ScriptView : VBoxContainer
{
    // Under this wide the rest goes under the graph, and under this the game's box is there only to play in.
    private const int Narrow = 860, Tight = 570;

    // What the box leaves the tabs by itself, under it and beside it; less in a short pane, where it's no smaller than the game's own; and what's left of either however it's dragged.
    private const int TabsHigh = 230, TabsWide = 330, StripHigh = 60, Short = 120, Least = 80;

    private static readonly FieldType Effects = FieldType.Of(RecordSchema.Find(typeof(ScriptNode), "effect")!), Conditions = FieldType.Of(RecordSchema.Find(typeof(ScriptNode), "condition")!);

    private readonly RecordTab _tab;
    private readonly ScriptCanvas _canvas = new();
    // What opens over the canvas opens under this, put where it's about.
    private readonly Control _anchor = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly ScriptPlayer _player;
    private readonly StagePane _stage;
    private readonly FormView _line, _facts = new() { Without = field => field.Name is "nodes" or "number" };
    private readonly Label _about = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly TabContainer _tabs = new() { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly SplitContainer _split = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly SplitContainer _side = new() { Vertical = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly AspectRatioContainer _box = new() { AlignmentVertical = AspectRatioContainer.AlignmentMode.Begin };
    private readonly HFlowContainer _bar = new();
    private readonly List<Button> _edits = [];
    private readonly LineEdit _find = new() { PlaceholderText = "Find a line (Ctrl+F)", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(150, 0), KeepEditingOnTextSubmit = true };
    private readonly Label _found = new();
    private readonly UiScreenOptions _screen;
    private readonly RecordPicks _picks;

    private ScriptForm? _form;
    private (JsonObject? Json, PluginCatalog? Catalog, SessionCheck? Check) _shown;
    private ScriptGraph? _graph;
    private Draft? _draft;
    private string? _writing;
    private bool _isDoing;

    /// <summary>A line that's being written and isn't the script's yet, as one that's left with nothing in it never is.</summary>
    /// <param name="Add">Puts it in a copy of the script, to show it in its place, and returns its key.</param>
    /// <param name="Commit">Puts it in the script, as one step, with what was written.</param>
    /// <param name="Near">The node it was added from, to go back to if it comes to nothing.</param>
    private sealed record Draft(Func<JsonObject, string?, string> Add, Func<string, string?, string> Commit, string Near, string? Speaker);

    /// <summary>Whether it's playing something that moves.</summary>
    public bool IsMoving => _player.IsMoving || _stage.IsPlaying;

    public ScriptView(RecordTab tab)
    {
        _tab = tab;
        _line = new FormView { HasSearch = false, Without = IsElsewhere };
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        _player = new ScriptPlayer(id => _tab.Open(id)) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _stage = new StagePane(_player.Screen, _player.Log);
        _picks = new RecordPicks(() => _form!.Form, id => _facts.Picture(id, 112), text => _tab.Say(text));
        _screen = new UiScreenOptions(_player.Screen, "on a wider one the box floats at the bottom centre.", fills: true);
        MakeBar();
        AddChild(_bar);
        MakeNote();
        _canvas.AddChild(_anchor);
        _canvas.Text.Theme = EditorTheme.Form;
        _split.AddChild(_canvas);
        MakeSide();
        _split.AddChild(_side);
        AddChild(_split);
        _split.SplitOffsets = [0];
        Resized += Arrange;
        _tabs.TabChanged += _ => Arrange();
        Listen();
    }

    /// <summary>Whether a field of the node that's chosen isn't in the form beside the graph, as its card has it, or as one of its kind never goes by it.</summary>
    private bool IsElsewhere(FormField field) => field.Name is "index" or "kind" or "text" or "speaker" or "links" or "note" || !field.IsSet && _canvas.Here is { } key && _graph?[key] is { } step && field.Name switch
    {
        "condition" => step.Kind is ScriptNodeKind.Line or ScriptNodeKind.Menu,
        "effect" => step.Kind == ScriptNodeKind.If,
        // Nothing but a cut-scene's has a camera to keep to a side.
        "lineOfAction" => _form?.Mode != ScriptMode.Cutscene,
        "selects" => !_graph.Into(key).Any(f => _graph[f.From]?.Kind == ScriptNodeKind.Case),
        _ => false,
    };

    // ---- What it's made of -------------------------------------------------------------------------------------------------

    private void MakeBar()
    {
        _bar.AddThemeConstantOverride("h_separation", 4);
        MakeMode();
        _bar.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) });
        Edit("+ Line", "A line after the one that's chosen (Shift+Enter). As one's written, Enter goes on to the next.", AddLine);
        Edit("+ Choice", "A choice under the one that's chosen, or beside it where that's a choice (Ctrl+Enter).", AddChoice);
        Edit("+ Test…", "Insert a test: a flag, an item or who's in the party, before the chosen line, or a number such as gold, for the line to branch on (Ctrl+T).", () => AddTest());
        Edit("+ Action…", "Add an action, done as the script leaves the chosen line: set a flag, give an item, open a shop (Ctrl+E).", AddEffect);
        Edit("Set next line…", "Pick which line comes next, or end the script (Ctrl+L). You can also drag a line's ring to a card.", () => PickWay());
        Edit("Delete", "Delete the chosen line (Delete). What led to it then leads to the line after.", TakeOut);
        Edit("Note", "Add a note to the chosen line, or edit it (N). Notes show in the editor only.", () => NoteOn());
        Edit("Script's note", "Add a note to the whole script, or edit it (Shift+N). Notes show in the editor only.", NoteOnScript);
        var gap = new Control { CustomMinimumSize = new Vector2(10, 0) };
        _bar.AddChild(gap);
        _bar.AddChild(_find);
        _bar.AddChild(_found);
        Look("−", "Smaller (Ctrl+− or Ctrl+wheel)", () => _canvas.ZoomBy(1 / 1.25f));
        Look("+", "Larger (Ctrl++ or Ctrl+wheel)", () => _canvas.ZoomBy(1.25f));
        Look("All", "All of it at once (Ctrl+0)", _canvas.ShowAll);

        void Edit(string text, string tip, Action act)
        {
            var button = new Button { Text = text, TooltipText = tip, FocusMode = FocusModeEnum.None };
            button.Pressed += act;
            _edits.Add(button);
            _bar.AddChild(button);
        }

        void Look(string text, string tip, Action act)
        {
            var button = new Button { Text = text, TooltipText = tip, FocusMode = FocusModeEnum.None };
            button.Pressed += act;
            _bar.AddChild(button);
        }
    }

    private void MakeSide()
    {
        _box.AddChild(_stage);
        _side.AddChild(_box);
        var under = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        under.AddChild(_stage.Strip);
        under.AddChild(_tabs);
        _side.AddChild(under);
        var line = new VBoxContainer { Name = "Line" };
        line.AddChild(_about);
        line.AddChild(_line);
        var play = new ScrollContainer { Name = "Play", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var inside = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _player.SizeFlagsVertical = SizeFlags.ExpandFill;
        inside.AddChild(_player);
        inside.AddChild(_screen);
        play.AddChild(inside);
        _facts.Name = "Script";
        _tabs.AddChild(line);
        _tabs.AddChild(play);
        _tabs.AddChild(_facts);
        _side.Resized += FitBox;
        _side.Dragged += to =>
        {
            _dragged = Math.Min(1, to / BoxAtMost);
            FitBox();
        };
        _screen.Reshaped += FitBox;
        _screen.Restyled += style => _player.Style = style;
    }

    /// <summary>How much of its most the box was dragged to, or null where it wasn't.</summary>
    private float? _dragged;

    /// <summary>How far the box goes, down or across, where it has the whole of the pane's width, or of its height with the tabs beside it.</summary>
    private float BoxAtMost => Math.Max(1, _side.Vertical ? _side.Size.X / _screen.Shape : _side.Size.Y * _screen.Shape);

    /// <summary>Has the game's box fill the pane, in its own shape, as far as that leaves the tabs their room, or as it was dragged.</summary>
    private void FitBox()
    {
        _box.Ratio = _screen.Shape;
        var room = _side.Vertical ? _side.Size.Y : _side.Size.X;
        var most = _dragged is not null ? room - Least : _side.Vertical ? Math.Max(room - TabsHigh - (_stage.IsStaged ? StripHigh : 0), Math.Min(UiScreen.Height, room - Short)) : room - Math.Min(TabsWide, room / 2);
        int[] at = [(int)Math.Max(Math.Min(BoxAtMost * (_dragged ?? 1), most), Math.Min(Least, room / 2))];
        if (!_side.SplitOffsets.SequenceEqual(at))
            _side.SplitOffsets = at;
    }

    /// <summary>Beside the graph where there's room, and else under it, with the box to its left, or where there's no room for that, only while it's for playing.</summary>
    private void Arrange()
    {
        var (isNarrow, isTight) = (Size.X < Narrow, Size.X < Tight);
        _box.Visible = !isTight || _tabs.CurrentTab == 1;
        _side.Vertical = !isNarrow || isTight;
        // A scene is looked at as much as its words are.
        var share = _stage.IsStaged ? 1.15f : 2.5f;
        (_canvas.SizeFlagsStretchRatio, _side.CustomMinimumSize) = isTight ? (2, new Vector2(200, _tabs.CurrentTab == 1 ? 380 : 190)) : isNarrow ? (2, new Vector2(200, 244)) : (share, new Vector2(330, 250));
        FitBox();
        if (_split.Vertical == isNarrow)
            return;
        _split.Vertical = isNarrow;
        _split.SplitOffsets = [0];
    }

    /// <summary>The ID of the text box's own item in its right-click menu, clear of Godot's.</summary>
    private const int InsertItem = 9001;

    private void Listen()
    {
        foreach (var form in new[] { _line, _facts })
        {
            form.Opened += id => _tab.Open(id);
            form.OpenedAt += (file, function) => _tab.OpenAt(file, function);
            form.ModWanted += isNew => _tab.Press(isNew ? ModBar.Command.New : ModBar.Command.Open);
            form.UndoPressed += undo => _tab.PressUndo(undo);
            form.Said += text => _tab.Say(text);
            form.Done += () => Callable.From(() => _canvas.GrabFocus()).CallDeferred();
        }
        _canvas.Picked += key =>
        {
            Leave();
            Choose(key, brings: false);
        };
        _canvas.Left += () => Leave();
        _canvas.Entered += key => Write(key);
        _canvas.Pressed += Press;
        _canvas.MenuWanted += ShowMenu;
        _canvas.Dragged += (from, slot, to) => Do(() =>
        {
            _form!.Go(from, slot, to);
            return from;
        });
        _canvas.Stopped += (track, at) => Do(() =>
        {
            _form!.StopTrackAt(track, at);
            _tab.Say("The side track stops there now. Ctrl+Z takes it back.");
            return at;
        });
        _canvas.ShotDropped += (from, to, copies) => Do(() =>
        {
            // With its stage there, the marks that only the shot in its place was by go too.
            var at = _stage.Edits is { } edits ? edits.MoveShot(from, to, copies) : _form!.MoveShot(from, to, copies);
            _tab.Say($"The shot is {(copies ? "copied" : "moved")}. Ctrl+Z takes it back.");
            return at;
        });
        _canvas.KeyPressed += OnKey;
        var text = _canvas.Text;
        text.GuiInput += OnTextKey;
        text.TextChanged += Typed;
        var menu = text.GetMenu();
        menu.AddSeparator();
        menu.AddItem("Insert…\tCtrl+M", InsertItem);
        menu.IdPressed += id =>
        {
            if (id == InsertItem)
                PickMark();
        };
        text.FocusExited += () => Callable.From(() =>
        {
            if (IsInstanceValid(text) && IsInsideTree() && !text.HasFocus())
                Leave();
        }).CallDeferred();
        _player.CameTo += key =>
        {
            _canvas.PlaysAt = key;
            if (key is not null)
                _canvas.Bring(key);
        };
        _player.HereWanted += PlayFromHere;
        ListenToStage();
        _player.IsBeside = key => _graph?.CardOf(key)?.InTrack is not null;
        _player.Over = key => _graph?.CardOf(key) is { } card ? _graph.MenuOver(card)?.Key : null;
        _find.TextChanged += _ => Find(0);
        _find.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true } key)
                return;
            if (key.Keycode is Key.Enter or Key.KpEnter or Key.F3 or Key.Down or Key.Up)
                Find(key.ShiftPressed || key.Keycode == Key.Up ? -1 : 1);
            else if (key.Keycode == Key.Escape)
                _canvas.GrabFocus();
            else
                return;
            _find.AcceptEvent();
        };
    }

    // ---- Showing it --------------------------------------------------------------------------------------------------------

    /// <summary>The player.</summary>
    public ScriptPlayer Player => _player;

    public UiScreenOptions ScreenOptions => _screen;

    /// <summary>Shows a script, or the one that's shown as it is now, with what's chosen, what's being written and what's being played left as they are.</summary>
    public void Show(RecordId script)
    {
        var state = _tab.State;
        var isOther = _form is null || _form.Script != script || _form.Session != state.Session;
        if (isOther)
        {
            Leave();
            _form = new ScriptForm(state.Session, script);
            (_shown, _graph) = (default, null);
        }
        _line.Typed = _facts.Typed = _tab.TypedFields;
        var now = (_form!.Form.Json, state.Catalog, state.Session.Check);
        if (_shown == now)
            return;
        var was = _graph;
        var isPlayed = _shown.Catalog != now.Catalog;
        _shown = now;
        Redraw();
        var canChange = _form.WhyNot is null;
        foreach (var button in _edits)
            button.Visible = canChange;
        _facts.Show(state.Session, script);
        ShowMode();
        ShowNote();
        if (isPlayed)
        {
            _isFollowing = true;
            _screen.Offer(MenuStyles.For(state.Plugins).Offered);
            _player.Style = _screen.Style;
            _player.Show(state.Catalog, state.Game, Read(state.Plugins, script));
            _stage.Follow(state, Read(state.Plugins, script), _player.FixedChecks);
            _isFollowing = false;
        }
        if (isOther)
        {
            Choose(ScriptGraph.Start, brings: false);
            _canvas.ShowStart();
            // One with nothing in it yet is there to be written.
            if (canChange && _graph is { Steps: [{ Text.Length: 0, Speaker: null, IsCall: false }] } && script.Namespace == state.Session.Mod?.Id)
                Callable.From(() => Begin()).CallDeferred();
            return;
        }
        // An undo, or an edit made elsewhere: what changed is gone to, unless it's in sight.
        if (!_isDoing && _writing is null && was is not null && Differs(was, _graph!) is { } changed && !_canvas.Sees(changed))
            Choose(changed);
        else if (_canvas.Here is { } key && _graph![key] is null)
            Choose(was?.Before(key)?.Key is { } before && _graph[before] is not null ? before : ScriptGraph.Start);
        else
            ShowLine();
    }

    /// <summary>The editor's game is another, so what was played against the one before stops, and the next showing is over this one.</summary>
    public void OtherGame()
    {
        _player.Stop();
        _stage.Stop();
        _shown = default;
    }

    private static ScriptRecord? Read(PluginSet plugins, RecordId script)
    {
        try
        {
            return plugins.TryGet<ScriptRecord>(script);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The first node that isn't as it was, or where one that's gone was come to from.</summary>
    private static string? Differs(ScriptGraph was, ScriptGraph now) =>
        now.Steps.Where(s => was[s.Key] is not { } before || !FieldText.Same(before.Json, s.Json)).Select(s => s.Key).OrderBy(k => was[k] is null ? 0 : 1).FirstOrDefault()
            ?? was.Steps.Where(s => now[s.Key] is null).Select(s => was.Before(s.Key)?.Key).FirstOrDefault(k => now[k] is not null);

    /// <summary>The edit was one of this page's, so that what's chosen is settled here.</summary>
    private void Do(Func<string?> edit)
    {
        Leave();
        Try(edit);
    }

    private bool Try(Func<string?> edit, (string Was, Func<string?> Is)? renamed = null)
    {
        _isDoing = true;
        try
        {
            var key = edit();
            _renamed = renamed is var (was, now) && now() is { } to && was != to ? (was, to) : null;
            Show(_form!.Script);
            if (key is not null)
                Choose(key);
            return true;
        }
        catch (ModEditException e)
        {
            _tab.Say(e.Message);
            return false;
        }
        finally
        {
            (_isDoing, _renamed) = (false, null);
        }
    }

    private (string Was, string Is)? _renamed;

    /// <summary>Draws the script as it is, with the line that's being written in it where it'll go.</summary>
    private void Redraw()
    {
        if (_form?.Form.Json is not { } json)
            return;
        if (_draft is { } draft)
        {
            var with = (JsonObject)json.DeepClone();
            _writing = draft.Add(with, draft.Speaker);
            _graph = new ScriptGraph(with, _form.IsCalled);
        }
        else
        {
            _graph = _form.Graph;
        }
        if (_writing is { } key && _graph[key] is null)
            (_writing, _draft) = (null, null);
        if (_noting is { } noted && _graph[noted] is null)
            _noting = null;
        if (_canvas.Cards is { } cards)
            (cards.Typing, cards.Noting) = (_writing is null ? null : (_writing, _canvas.Text.Text, TextHeight), _noting is null ? null : (_noting, _canvas.Note.Text, NoteHeight));
        _canvas.Show(_form, _graph, _renamed);
        if (_writing is null != !_canvas.Text.Visible)
            _canvas.Write(_writing);
        if (_noting is null && _canvas.Note.Visible)
            _canvas.WriteNote(null);
    }

    private void Choose(string? key, bool brings = true)
    {
        _canvas.Choose(key, brings);
        ShowLine();
    }

    private const string ReadKeys = "Arrows go about · Ctrl+F finds · F5 plays from here",
        CardKeys = "Enter write · Shift+Enter line after · Ctrl+Enter choice · Ctrl+T test · Ctrl+E action · Ctrl+L next line · Ctrl+P speaker · N note · Alt+↑↓ move · Del delete · F5 play from here",
        PlayKeys = "Space goes on · 1 to 9 take a choice · Escape stops · what's written meanwhile is played as it's come to",
        WritingKeys = "Enter next line · Shift+Enter line break · Ctrl+Enter choice · Tab next speaker · Ctrl+P pick speaker · Ctrl+M insert · Ctrl+E action · Escape done";

    /// <summary>Shows what's chosen beside the graph: in the game's box, and the rest of it as a form.</summary>
    private void ShowLine()
    {
        if (_form is null || _graph is null || _canvas.Here is not { } key)
            return;
        // Its own picture first, as what the box has over it goes by that.
        _stage.Look(key);
        ShowBox(key);
        _canvas.Hint = IsPlaying ? PlayKeys : _form.WhyNot is not null ? ReadKeys : _writing is not null ? WritingKeys : CardKeys;
        var step = _graph[key];
        // What isn't the script's yet has nothing more to it.
        (_line.Visible, _about.Text) = (step is not null && _draft is null, step is null ? "" : _draft is not null ? "A new line, the script's once something's written" : $"{step.Kind switch { ScriptNodeKind.If => "Test", ScriptNodeKind.Menu => "Line with choices", ScriptNodeKind.Case => "Line that branches on a number", _ => "Line" }}: {_form.Says(step)}");
        _about.TooltipText = $"{_about.Text}\nThe JSON calls it {key}.";
        if (_line.Visible)
            _line.Show(_tab.State.Session, _form.Script, ScriptForm.PathOf(key));
    }

    /// <summary>A line as the game shows it, with its choices; a choice, among its menu's.</summary>
    private void ShowBox(string key)
    {
        if (IsPlaying || _graph?[key] is not { } step)
            return;
        // On its stage, only while it's up. A line that says nothing leaves up what was said before it.
        var frame = _stage.IsStaged ? _stage.Frame : null;
        if (frame is { Page: null })
        {
            _player.Preview(null);
            return;
        }
        ScriptLine Line(ScriptStep s) => new(0, s.Speaker is { } who && RecordId.TryParse(who, out var id) ? id : null, s.Key == _writing ? ScriptText.Read(_canvas.Text.Text) : s.Text);
        var card = _graph.CardOf(key)!;
        var isChoice = card.IsChoice && card.Head == step;
        var top = isChoice ? card.Under!.Tail : step;
        if (Line(top).Text.Length == 0)
        {
            _player.Preview(frame?.Page);
            return;
        }
        var choices = top.Kind == ScriptNodeKind.Menu ? top.Links.Select(l => _graph[l]).OfType<ScriptStep>().Take(8).Select(Line).ToList() : [];
        _player.Preview(new ScriptPage(Line(top), choices), isChoice ? card.Slot : null);
    }

    /// <summary>Whether a script's page has somewhere to show a field: any of its own, and of the nodes those that are there.</summary>
    public static bool Has(ModSession session, RecordId record, string path)
    {
        if (record.Type != RecordTypes.Script || session.Plugins.GetJson(record) is not { } json)
            return false;
        var at = FieldPath.Find(path, json, typeof(ScriptRecord));
        return at.Text.Length > 0 && path.StartsWith("nodes[", StringComparison.Ordinal) == at.Text.StartsWith("nodes[", StringComparison.Ordinal);
    }

    /// <summary>Goes to a field of the script by its path: a node's, in its form, or one of the script's own.</summary>
    public void PointAt(string path)
    {
        if (_form is null || _graph is null)
            return;
        var at = FieldPath.Find(path, _graph.Json, typeof(ScriptRecord));
        var element = at;
        while (element.Depth > 2)
            element = element.Parent!;
        if (element.Depth < 2 || _graph[element.Name] is null)
        {
            _tabs.CurrentTab = 2;
            _facts.PointAt(path);
            return;
        }
        Leave();
        Choose(element.Name);
        _tabs.CurrentTab = 0;
        if (at.Depth > 2 && at.Text[element.Text.Length..].TrimStart('.').Split('.', '[')[0] is "setup" or "condition" or "effect" or "selects")
            _line.PointAt(path);
        else
            _canvas.GrabFocus();
    }

    // ---- Writing -------------------------------------------------------------------------------------------------------------

    private bool CanChange()
    {
        if (_form?.WhyNot is not { } why)
            return _form is not null;
        _tab.Say(why);
        return false;
    }

    private float TextHeight => Math.Max(1, _canvas.Text.GetTotalVisibleLineCount()) * _canvas.Text.GetLineHeight() + 2;

    /// <summary>Writes in a node.</summary>
    private void Write(string key, bool atStart = false)
    {
        if (_writing == key || !CanChange() || !CanSay(key))
            return;
        Leave();
        if (_graph?[key] is not { } step)
            return;
        if (_graph.Steps.Count == 1 && step is { Text.Length: 0, Speaker: null, IsCall: false })
        {
            Begin();
            return;
        }
        if (step.Kind == ScriptNodeKind.If)
        {
            _tab.Say("A test says nothing. What it asks is beside it.");
            Focus(key, "condition");
            return;
        }
        Open(key, ScriptText.Typed(step.Text), atStart);
    }

    /// <summary>Starts a script that says nothing yet, with whoever on the map has it speaking.</summary>
    private void Begin() => Start(ScriptGraph.Start, _form!.Talker, (script, speaker) =>
    {
        ScriptEdits.Begin(script);
        if (speaker is not null)
            ((JsonArray)script["nodes"]!)[0]!["speaker"] = speaker;
        return ScriptGraph.Start;
    }, _form.WriteFirst);

    /// <summary>Puts the text box in place with a text in it.</summary>
    private void Open(string key, string text, bool atStart = false)
    {
        var box = _canvas.Text;
        box.Size = new Vector2(ScriptCards.TextWidth + 16, 30);
        box.Text = text;
        box.ClearUndoHistory();
        _writing = key;
        box.PlaceholderText = "Write what's said. Enter goes on to the next line.";
        Redraw();
        Choose(_writing);
        _canvas.Write(_writing);
        box.GrabFocus();
        if (!atStart)
        {
            box.SetCaretLine(box.GetLineCount() - 1);
            box.SetCaretColumn(box.GetLine(box.GetLineCount() - 1).Length);
        }
        // How its text breaks is known only once it's been laid out at its width.
        Callable.From(Typed).CallDeferred();
    }

    /// <summary>Starts a new line, which is the script's once something's written in it.</summary>
    private void Start(string near, string? speaker, Func<JsonObject, string?, string> add, Func<string, string?, string> commit)
    {
        // One that can't go there is refused before it's shown.
        try
        {
            _ = add((JsonObject)_form!.Graph.Json.DeepClone(), speaker);
        }
        catch (ModEditException e)
        {
            _tab.Say(e.Message);
            return;
        }
        _draft = new Draft(add, commit, near, speaker);
        Open("", "");
    }

    private void Typed()
    {
        if (_writing is null || _canvas.Cards is not { } cards)
            return;
        // Everything's laid out again only as the line grows or shrinks.
        if (cards.Typing is not { } typing || typing.Key != _writing || Math.Abs(typing.Height - TextHeight) > 0.5f)
        {
            Redraw();
            _canvas.Bring(_writing);
        }
        ShowBox(_writing);
    }

    /// <summary>Takes in what's being written, and returns the key it's under then: null for a new line that came to nothing.</summary>
    private string? Leave(bool drops = false)
    {
        LeaveNote();
        if (_writing is not { } key || _form is null)
            return _canvas.Here;
        var (text, draft) = (ScriptText.Read(_canvas.Text.Text), _draft);
        (_writing, _draft) = (null, null);
        var had = _canvas.Text.HasFocus();
        string? now = key;
        if (draft is not null)
        {
            now = null;
            if (!drops && text.Trim().Length > 0)
                Try(() => now = draft.Commit(text, draft.Speaker), (key, () => now));
        }
        else if (!drops && _form.Graph[key] is { } step && step.Text != text && ScriptText.Read(ScriptText.Typed(step.Text)) != text)
        {
            Try(() =>
            {
                _form.Write(key, text);
                return null;
            });
        }
        Redraw();
        _canvas.Write(null);
        if (now is null && draft is not null)
            Choose(_graph![draft.Near] is null ? ScriptGraph.Start : draft.Near, brings: false);
        else
            ShowLine();
        if (had)
            _canvas.GrabFocus();
        return now;
    }

    /// <summary>Takes in anything that's being typed here.</summary>
    public void CommitTyping()
    {
        Leave();
        _stage.Outside.FinishNudging();
        _line.CommitTyping();
        _facts.CommitTyping();
    }

    private void OnTextKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key || _writing is not { } at)
            return;
        var box = _canvas.Text;
        var isEmpty = box.Text.Length == 0;
        switch (key.Keycode)
        {
            case Key.Enter or Key.KpEnter when key is { ShiftPressed: true, CtrlPressed: false }:
                box.InsertTextAtCaret("\n");
                break;
            case Key.Enter or Key.KpEnter when key.Echo:
            case Key.Backspace when key.Echo && isEmpty:
                // Held down to rub out what's written, it's not to go on and take out the lines above.
                break;
            case Key.Enter or Key.KpEnter when key is { CtrlPressed: true, ShiftPressed: true }:
                AddBefore();
                break;
            case Key.Enter or Key.KpEnter when key.CtrlPressed:
                AddChoice();
                break;
            case Key.Enter or Key.KpEnter when isEmpty && _draft is not null:
                // Enter twice is done.
                Leave();
                break;
            case Key.Enter or Key.KpEnter:
                AddLine();
                break;
            case Key.Escape:
                Leave();
                break;
            case Key.Tab when !key.CtrlPressed:
                Turn(key.ShiftPressed ? -1 : 1);
                break;
            case Key.Backspace when isEmpty:
                var before = _draft?.Near ?? _graph!.Before(at)?.Key;
                if (_draft is null)
                    TakeOut();
                else
                    Leave();
                if (before is not null && _graph![before] is { Kind: not ScriptNodeKind.If })
                    Write(before);
                break;
            case Key.Z when key is { CtrlPressed: true, ShiftPressed: false } && !box.HasUndo():
                Leave(drops: true);
                _tab.PressUndo(true);
                break;
            case Key.Up when !key.CtrlPressed && !key.ShiftPressed && !key.AltPressed && box.GetCaretLine() == 0 && box.GetCaretWrapIndex() == 0:
                WriteNext(-1);
                break;
            case Key.Down when !key.CtrlPressed && !key.ShiftPressed && !key.AltPressed && box.GetCaretLine() == box.GetLineCount() - 1 && box.GetCaretWrapIndex() == box.GetLineWrapCount(box.GetCaretLine()):
                WriteNext(1);
                break;
            default:
                // The rest of the page's keys do here what they do on a card, but for those that a text has a use for.
                if ((!key.CtrlPressed || key.Keycode is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Backspace or Key.Delete or Key.D)
                    && !(key.AltPressed && key.Keycode is Key.Up or Key.Down) && key.Keycode is not Key.F5 || !OnKey(key))
                    return;
                break;
        }
        box.AcceptEvent();
    }

    /// <summary>Goes on writing in the line over or under this one.</summary>
    private void WriteNext(int by)
    {
        if (_canvas.Next(new Vector2I(0, by)) is not { } next || Leave() is null && _graph![next] is null)
            return;
        if (_graph![next] is { Kind: not ScriptNodeKind.If })
            Write(next, atStart: by > 0);
        else
            Choose(next);
    }

    // ---- The gestures ----------------------------------------------------------------------------------------------------------

    private string? Here => _canvas.Here is { } key && _form?.Graph[key] is not null ? key : null;

    /// <summary>Whether something may be said at a line, or put beside it to say something: on a side track nobody speaks.</summary>
    private bool CanSay(string key, bool isNew = false)
    {
        if (_form!.LimitsAt(key).WhyNotSay is not { } why || !isNew && _graph?[key] is { } step && (step.Text.Length > 0 || step.Speaker is not null))
            return true;
        _tab.Say(why);
        return false;
    }

    private void AddLine()
    {
        if (!CanChange() || Leave() is null || Here is not { } at || !CanSay(at, isNew: true))
            return;
        var kind = _graph![at]!.Kind;
        if (kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
        {
            AddChoice();
            return;
        }
        Start(at, ScriptEdits.NextSpeaker(_graph, at, _form!.Player), (script, speaker) => ScriptEdits.AddAfter(script, at, _form.Names, "", speaker), (text, speaker) => _form.AddAfter(at, text, speaker));
    }

    private void AddBefore()
    {
        if (!CanChange() || Leave() is null || Here is not { } at || !CanSay(at, isNew: true))
            return;
        var speaker = ScriptEdits.ChoiceOf(_form!.Graph.Json, at) is not null ? _graph![at]!.Speaker : ScriptEdits.NextSpeaker(_graph!, at, _form.Player);
        Start(at, speaker, (script, who) => ScriptEdits.AddBefore(script, at, _form.Names, "", who), (text, who) => _form.AddBefore(at, text, who));
    }

    private void AddChoice()
    {
        if (!CanChange() || Leave() is null || Here is not { } at || !CanSay(at, isNew: true))
            return;
        var (menu, place) = (at, (int?)null);
        // Beside a choice it's the next one.
        if (ScriptEdits.ChoiceOf(_form!.Graph.Json, at) is var (over, slot))
            (menu, place) = (over, slot + 1);
        Start(at, ScriptEdits.ChoiceSpeaker(_graph!, menu, _form.Player), (script, speaker) => ScriptEdits.AddChoice(script, menu, _form.Names, "", speaker, place), (text, speaker) => _form.AddChoice(menu, text, speaker, place));
    }

    private void AddTest()
    {
        if (!CanChange() || Leave() is null || Here is not { } at)
            return;
        var (whyNotBefore, whyNotNumber) = (ScriptMenu.WhyNoTest(_form!, at, byNumber: false), ScriptMenu.WhyNoTest(_form!, at, byNumber: true));
        _picks.Kind(Conditions, Under(at), null, (kind, link) =>
        {
            if (!OpWords.IsQuestion(kind))
            {
                string? turned = null;
                if (Try(() => turned = _form!.TurnToCase(at, kind, link)))
                    AskRest(turned!, "condition");
                return;
            }
            (string Test, string Holds) made = default;
            if (!Try(() => (made = _form!.AddTest(at, kind, link)).Holds))
                return;
            if (kind == "lua")
                AskForLua(made.Test!, "condition");
            else if (!AskRest(made.Test!, "condition", () => Write(made.Holds!)))
                Write(made.Holds!);
        }, first: Likely(at), at: PathOf(at, "condition"), group: kind => OpWords.IsQuestion(kind) ? ("Yes or no (before this line)", whyNotBefore) : ("By number (after this line)", whyNotNumber));
    }

    private void AddEffect()
    {
        if (!CanChange() || Leave() is null || Here is not { } at)
            return;
        _picks.Kind(Effects, Under(at), null, (kind, link) =>
        {
            if (kind == "script.call")
            {
                RunScript(at);
                return;
            }
            string? does = null;
            if (!Try(() => does = _form!.AddEffect(at, kind, link)) || AskRest(does!, "effect", _canvas.GrabFocus))
                return;
            // What more there is to say of it, such as how much gold, is beside it.
            if (kind == "lua")
                AskForLua(does!, "effect");
            else if (_form!.Graph[does!]?.Effect is { } op && FieldType.PropertiesOf(Effects.ConcreteOf(op)).FirstOrDefault(p => op[p.Name] is null && FieldType.Of(p).Kind is not FieldKind.Switch) is { } more)
                Focus(does!, $"effect.{more.Name}");
            else
                _canvas.GrabFocus();
        }, first: Likely(at), at: PathOf(at, "effect"));
    }

    /// <summary>Has a line run a script that's picked, or made, after those it runs already.</summary>
    private void RunScript(string at)
    {
        if (!CanChange() || Leave() is null)
            return;
        _picks.Link([RecordTypes.Script], Under(at, PieceKind.Effect), pick =>
        {
            Try(() => _form!.AddCalled(at, pick));
            _canvas.GrabFocus();
        }, "", null, null);
    }

    /// <summary>Picks what stops a line's scripts early.</summary>
    private void StopEarly(string at)
    {
        if (!CanChange() || Leave() is null)
            return;
        _picks.Kind(Conditions, Under(at, PieceKind.Effect), null, (kind, link) =>
        {
            if (!Try(() =>
            {
                _form!.StopWhen(at, kind, link);
                return at;
            }))
                return;
            if (kind == "lua")
                AskForLua(at, "effect.stopWhen");
            else if (!AskRest(at, "effect.stopWhen"))
                Focus(at, "effect.stopWhen");
        }, first: Likely(at), at: PathOf(at, "effect.stopWhen"));
    }

    /// <summary>What can be done to each of the scripts that a line runs, in its right-click menu.</summary>
    private void AddCalledTo(PopupMenu menu, string key, ScriptStep step)
    {
        for (var i = 0; i < step.Calls.Count; i++)
        {
            var (at, one) = (i, new PopupMenu());
            one.AddItem("Open", 0);
            one.AddItem("Move up", 1);
            Off(1, at == 0, "It's the first already.");
            one.AddItem("Move down", 2);
            Off(2, at == step.Calls.Count - 1, "It's the last already.");
            one.AddItem("Remove from list", 3);
            one.IdPressed += what =>
            {
                if (what == 0 && RecordId.TryParse(step.Calls[at], out var script))
                    _tab.Open(script);
                else if (what > 0)
                    Do(() =>
                    {
                        if (what == 3)
                            _form!.RemoveCalled(key, at);
                        else
                            _form!.MoveCalled(key, at, what == 1 ? -1 : 1);
                        return key;
                    });
            };
            menu.AddSubmenuNodeItem($"{at + 1}. {_form!.Form.Words.Link(step.Calls[at])}", one);

            void Off(int item, bool isOff, string why)
            {
                one.SetItemDisabled(item, isOff);
                one.SetItemTooltip(item, isOff ? why : "");
            }
        }
    }

    /// <summary>Who's likeliest to be who something's about: whoever speaks there, then the others in the talk.</summary>
    private IReadOnlyList<RecordId> Likely(string key) => [.. new[] { _graph![key]?.Speaker }.Concat(_graph.Speakers).Distinct().Select(s => s is not null && RecordId.TryParse(s, out var id) ? id : (RecordId?)null).OfType<RecordId>()];

    /// <summary>Asks for what else an op just made can't be without, in its form beside. Returns false where that's nothing.</summary>
    private bool AskRest(string key, string field, Action? then = null)
    {
        Choose(key, brings: false);
        _tabs.CurrentTab = 0;
        return _line.AskRest(PathOf(key, field), then);
    }

    private void TakeOut()
    {
        if (!CanChange() || Leave(drops: true) is null || Here is not { } at)
            return;
        var going = _form!.Going(at).Count - 1;
        if (Try(() => _form.Remove(at) ?? ScriptGraph.Start) && going > 0)
            _tab.Say($"Deleted, with {going} more that only it led to. Ctrl+Z brings them back.");
        _canvas.GrabFocus();
    }

    private void Copy() => Do(() => Here is { } at ? _form!.Duplicate(at) : null);

    private void Shift(int by)
    {
        if (CanChange() && Leave() is not null && Here is { } at)
            Try(() => _form!.Move(at, by) ?? throw new ModEditException(by < 0 ? "It's the first already." : "It's the last already."));
    }

    /// <summary>Has the next of those who talk here say it.</summary>
    private void Turn(int by)
    {
        if (!CanChange() || (_writing ?? Here) is not { } at || _graph?[at] is not { Kind: not ScriptNodeKind.If } step || !CanSay(at))
            return;
        var all = new[] { _form!.Player }.Concat(_graph.Speakers).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
        if (all.Count == 0)
            return;
        var next = all[((all.IndexOf(step.Speaker!) is >= 0 and var i ? i + by : by > 0 ? 0 : -1) + all.Count) % all.Count];
        Speak(at, RecordId.Parse(next));
    }

    private void Speak(string at, LinkPick? speaker)
    {
        if (_draft is { } draft && _writing == at && speaker is not { Name: not null })
        {
            _draft = draft with { Speaker = speaker?.Id.ToString() };
            Redraw();
            ShowBox(at);
            return;
        }
        if (_draft is not null)
            at = Leave() ?? at;
        Try(() =>
        {
            _form!.Speak(at, speaker);
            return null;
        });
        ShowBox(at);
    }

    /// <summary>Picks who says it, those who talk here before anyone else.</summary>
    private void PickSpeaker(string? key = null)
    {
        if (!CanChange() || (key ?? _writing ?? Here) is not { } at || _graph?[at] is not { Kind: not ScriptNodeKind.If } step || !CanSay(at))
            return;
        var first = _graph.Speakers.Append(_form!.Player).OfType<string>().Distinct().Select(s => RecordId.TryParse(s, out var id) ? id : (RecordId?)null).OfType<RecordId>().ToList();
        _picks.Link([RecordTypes.Entity, RecordTypes.Who], Under(at, PieceKind.Speaker), pick => Speak(at, pick), "", step.Speaker, () => Speak(at, null), first: first);
    }

    private const string ToEnd = "\u0001end", ToMenu = "\u0001menu", ToNew = "\u0001new";

    /// <summary>Picks where one of a node's ways goes, by what's said there.</summary>
    /// <param name="slot">Which of its ways, or null for the one it has, or that a test goes where it isn't so.</param>
    private void PickWay(string? key = null, int? slot = null)
    {
        if (!CanChange() || Leave() is null || (key ?? Here) is not { } at || _form!.Graph[at] is not { } step)
            return;
        var graph = _form.Graph;
        // From a line in the middle of a card it's still that line's way on.
        var which = slot ?? step.Kind switch { ScriptNodeKind.Line => 0, ScriptNodeKind.If => 1, _ => step.Links.Count };
        var items = new List<PickItem>();
        if (step.Kind == ScriptNodeKind.Line)
            items.Add(new PickItem(ToEnd, "The end", "the script ends after it"));
        if (step.Kind == ScriptNodeKind.Line || step.Kind == ScriptNodeKind.If && which == 1)
        {
            if (graph.MenuOver(graph.CardOf(at)!) is { } menu)
                items.Add(new PickItem(ToMenu, "Back to the choices", $"{_form.Says(menu)}, for those not yet taken"));
            else if (step.Kind == ScriptNodeKind.If && _form.IsCalled)
                items.Add(new PickItem(ToMenu, "The end", "this script is done, and the one that runs it carries on"));
        }
        items.Add(new PickItem(ToNew, "A new line", "to write now"));
        items.AddRange(graph.Cards.SelectMany(c => c.Steps).Where(s => !s.IsStaging).Select(s => new PickItem(s.Key, _form.Says(s).Trim('“', '”'),
            $"{(s.Speaker is { } who ? _form.Form.Words.Link(who) : s.Kind == ScriptNodeKind.If ? "a test" : "")}", IsTaken: step.Kind is not ScriptNodeKind.If && step.Links.Contains(s.Key))));
        _picks.Offer(new PickOffer("Where it goes on, by what's said there", text => WordEditor.Match(items, text), to =>
        {
            if (to == ToNew)
            {
                Start(at, ScriptEdits.NextSpeaker(graph, at, _form.Player), (script, who) => ScriptEdits.AddOn(script, at, which, _form.Names, "", who), (text, who) => _form.AddOn(at, which, text, who));
                return;
            }
            Try(() =>
            {
                if (to == ToEnd)
                    _form.End(at);
                else
                    _form.Go(at, which, to == ToMenu ? null : to);
                return at;
            });
            _canvas.GrabFocus();
        }) { Current = step.Links.ElementAtOrDefault(which) }, Under(at, PieceKind.Exit));
    }

    public void PlayFromHere()
    {
        Leave();
        _tabs.CurrentTab = 1;
        _player.Play(_canvas.Here);
        _canvas.Hint = PlayKeys;
        _canvas.GrabFocus();
    }

    // ---- On its stage ---------------------------------------------------------------------------------------------------------------

    private bool _isFollowing;

    /// <summary>The picture of a cut-scene on its stage.</summary>
    public StagePane Stage => _stage;

    /// <summary>The cards, for a script that drives the editor.</summary>
    internal ScriptCanvas Canvas => _canvas;

    private bool IsPlaying => _player.IsPlaying || _stage.IsPlaying;

    private void Press(int? choice = null)
    {
        if (_stage.IsPlaying)
            _stage.Press(choice);
        else
            _player.Press(choice);
    }

    private void ListenToStage()
    {
        _player.OnStage = from =>
        {
            if (!_stage.IsStaged)
                return false;
            _stage.Play(from);
            return true;
        };
        _player.Stopped += _stage.Stop;
        _player.Answers += () =>
        {
            if (!_isFollowing)
                _stage.FollowGame(_player.FixedChecks);
        };
        _stage.PlayWanted += PlayFromHere;
        _stage.KeyPressed += key => OnKey(key);
        _stage.Said += _tab.Say;
        _stage.Does = act =>
        {
            Leave();
            return Try(() =>
            {
                act();
                return _canvas.Here;
            });
        };
        _stage.Asks = key => _graph?[key] is { } step ? _form!.StopsWhen(step) ?? _form.Holds(step) : null;
        _stage.Staged += Arrange;
        _stage.Judged += faults =>
        {
            if (_canvas.Faults.SelectMany(f => f.Select(t => (f.Key, t))).SequenceEqual(faults.SelectMany(f => f.Select(t => (f.Key, t)))))
                return;
            _canvas.Faults = faults;
            if (_form is not null && _graph is not null)
                _canvas.Show(_form, _graph);
        };
        _stage.CameTo += key =>
        {
            _canvas.PlaysAt = key;
            if (key is not null)
                _canvas.Bring(key);
            else
                _canvas.Hint = _form?.WhyNot is not null ? ReadKeys : CardKeys;
        };
        _stage.Shown += () =>
        {
            // The scene's own box while it plays.
            _player.ShowBoxOf(_stage.Run?.Scene.Box);
            if (_stage.Run is not null)
                return;
            if (_canvas.Here is { } key && _graph?[key] is not null)
                ShowBox(key);
        };
    }

    /// <summary>Chooses a line by its node's key, for a script that drives the editor.</summary>
    public void ChooseLine(string key)
    {
        if (_graph?[key] is not null)
            Choose(key);
    }

    /// <summary>Plays it from its start.</summary>
    public void PlayFromStart(int? moves = null)
    {
        Leave();
        _tabs.CurrentTab = 1;
        if (moves is { } many)
            _player.Play(many);
        else
            _player.Play(null);
        _canvas.Hint = PlayKeys;
        _canvas.GrabFocus();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        // Done beside the graph, so back to it.
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is { } at && _side.IsAncestorOf(at))
        {
            _canvas.GrabFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---- What's pressed ---------------------------------------------------------------------------------------------------------

    /// <summary>Where something about a piece of a node opens.</summary>
    private Control Under(string key, PieceKind kind = PieceKind.Text)
    {
        if (_canvas.ScreenOf(key, kind) is { } at)
            (_anchor.Position, _anchor.Size) = (at.Position.Clamp(Vector2.Zero, _canvas.Size), at.Size);
        return _anchor;
    }

    /// <summary>Goes to a field of a node in the form beside the graph.</summary>
    private void Focus(string key, string field)
    {
        Choose(key, brings: false);
        _tabs.CurrentTab = 0;
        _line.PointAt($"{ScriptForm.PathOf(key)}.{field}");
    }

    /// <summary>Asks a “Call Lua” that was just added which function it's to call, beside its line.</summary>
    private void AskForLua(string key, string field)
    {
        Focus(key, $"{field}.handler");
        _line.AskForLua(PathOf(key, field));
    }

    /// <summary>Where a node's field is, which may be in another's: <c>effect.stopWhen</c>.</summary>
    private static FieldPath PathOf(string key, string field) => field.Split('.').Aggregate(ScriptForm.PathOf(key), (path, name) => path.Field(name));

    private void Press(string key, CardPiece? piece)
    {
        switch (piece?.Kind)
        {
            case PieceKind.Speaker when _form!.WhyNot is null:
                PickSpeaker(key);
                break;
            case PieceKind.Speaker when _graph![key]!.Speaker is { } who && RecordId.TryParse(who, out var id) && !Who.Is(id):
                _tab.Open(id);
                break;
            case PieceKind.Called when piece.Called is { } script:
                _tab.Open(script);
                break;
            case PieceKind.Called:
                Focus(key, "effect.scripts");
                break;
            case PieceKind.Stops:
                Focus(key, "effect.stopWhen");
                break;
            case PieceKind.Condition or PieceKind.Effect or PieceKind.Setup or PieceKind.Selects:
                Focus(key, piece.Kind.ToString().ToLowerInvariant());
                break;
            case PieceKind.Sides:
                Focus(key, "lineOfAction");
                break;
            case PieceKind.Remark when _form!.WhyNot is null:
                NoteOn(key);
                break;
            case PieceKind.Exit when piece.Exit is { Goes: ScriptGoes.On or ScriptGoes.Back, IsBroken: false, To: { } to }:
                Choose(to);
                break;
            case PieceKind.Exit when _form!.WhyNot is null:
                PickWay(_graph!.CardOf(key)!.Tail.Key, piece.Exit!.Slot);
                break;
            case PieceKind.WaysIn:
                ShowWaysIn(key);
                break;
        }
    }

    private void ShowWaysIn(string key)
    {
        var head = _graph!.CardOf(key)!.Head.Key;
        var menu = new PopupMenu();
        var from = _graph.Into(head).Select(f => f.From).Distinct().ToList();
        foreach (var step in from)
            menu.AddItem(_form!.Says(step));
        menu.IdPressed += i => Choose(from[(int)i]);
        PopUp(menu, (_canvas.ScreenOf(key, PieceKind.WaysIn) ?? default).Position + new Vector2(0, 20));
    }

    private void PopUp(PopupMenu menu, Vector2 at)
    {
        menu.PopupHide += menu.QueueFree;
        _canvas.AddChild(menu);
        menu.Popup(new Rect2I((Vector2I)(_canvas.GetScreenPosition() + at), Vector2I.Zero));
    }

    private void ShowMenu(string key, CardPiece? piece, Vector2 at)
    {
        var step = _graph![key]!;
        var menu = new PopupMenu();
        foreach (var (n, group) in ScriptMenu.Of(_form!, key, piece?.Op is not null).Index())
        {
            if (n > 0)
                menu.AddSeparator();
            foreach (var item in group)
            {
                if (item.Gesture == ScriptGesture.Called)
                {
                    AddCalledTo(menu, key, step);
                    continue;
                }
                if (item is { Gesture: ScriptGesture.StopTrack, WhyNot: null })
                {
                    var (tracks, which) = (_form!.TracksToStop(key), new PopupMenu());
                    foreach (var track in tracks)
                        which.AddItem(track);
                    which.IndexPressed += i => Do(() =>
                    {
                        _form!.StopTrack(key, tracks[(int)i]);
                        return key;
                    });
                    menu.AddSubmenuNodeItem(item.Text, which);
                    continue;
                }
                // The keys are only to be read here: a menu that's no button's hears none of its own, so the page's (OnKey) are all that does anything by them.
                menu.AddItem(item.Text, (int)item.Gesture, KeysOf(item.Gesture));
                if (item.WhyNot is not { } why)
                    continue;
                menu.SetItemDisabled(menu.ItemCount - 1, true);
                menu.SetItemTooltip(menu.ItemCount - 1, PickList.Wrapped(why, 60));
            }
        }
        menu.IdPressed += id => Act((ScriptGesture)id, key, piece?.Op);
        PopUp(menu, at);
    }

    private static Key KeysOf(ScriptGesture gesture) => gesture switch
    {
        ScriptGesture.Write => Key.Enter,
        ScriptGesture.Speaker => With(Key.P, KeyModifierMask.MaskCtrl),
        ScriptGesture.Note => Key.N,
        ScriptGesture.LineAfter => With(Key.Enter, KeyModifierMask.MaskShift),
        ScriptGesture.LineBefore => With(Key.Enter, KeyModifierMask.MaskCtrl | KeyModifierMask.MaskShift),
        ScriptGesture.Choice => With(Key.Enter, KeyModifierMask.MaskCtrl),
        ScriptGesture.Test => With(Key.T, KeyModifierMask.MaskCtrl),
        ScriptGesture.Action => With(Key.E, KeyModifierMask.MaskCtrl),
        ScriptGesture.Goes => With(Key.L, KeyModifierMask.MaskCtrl),
        ScriptGesture.Copy => With(Key.D, KeyModifierMask.MaskCtrl),
        ScriptGesture.Up => With(Key.Up, KeyModifierMask.MaskAlt),
        ScriptGesture.Down => With(Key.Down, KeyModifierMask.MaskAlt),
        ScriptGesture.Remove => Key.Delete,
        ScriptGesture.Play => Key.F5,
        _ => Key.None,
    };

    private static Key With(Key key, KeyModifierMask mask) => (Key)((KeyModifierMask)key | mask);

    /// <summary>Does what was picked from a line's menu.</summary>
    private void Act(ScriptGesture gesture, string key, int? setup)
    {
        switch (gesture)
        {
            case ScriptGesture.Write:
                Write(key);
                break;
            case ScriptGesture.Speaker:
                PickSpeaker();
                break;
            case ScriptGesture.Note:
                NoteOn(key);
                break;
            case ScriptGesture.RemoveNote:
                RemoveNote(key);
                break;
            case ScriptGesture.LineAfter:
                AddLine();
                break;
            case ScriptGesture.LineBefore:
                AddBefore();
                break;
            case ScriptGesture.Choice:
                AddChoice();
                break;
            case ScriptGesture.Test:
                AddTest();
                break;
            case ScriptGesture.Action:
                AddEffect();
                break;
            case ScriptGesture.Shots:
                _stage.PickShot();
                break;
            case ScriptGesture.Run:
                RunScript(key);
                break;
            case ScriptGesture.StopEarly:
                StopEarly(key);
                break;
            case ScriptGesture.DontStop:
                Done(() => _form!.StopWhen(key, null));
                break;
            case ScriptGesture.Track:
                Do(() => _form!.AddTrack(key));
                break;
            case ScriptGesture.RemoveAction:
                Do(() => setup is { } op ? _form!.RemoveSetup(key, op) : _form!.RemoveEffect(key));
                break;
            case ScriptGesture.GoesSo:
                PickWay(key, 0);
                break;
            case ScriptGesture.Goes:
                PickWay();
                break;
            case ScriptGesture.Copy:
                Copy();
                break;
            case ScriptGesture.Up:
                Shift(-1);
                break;
            case ScriptGesture.Down:
                Shift(1);
                break;
            case ScriptGesture.Remove:
                TakeOut();
                break;
            case ScriptGesture.SetBack:
                Done(() => _form!.Form.SetBack(ScriptForm.PathOf(key)));
                break;
            case ScriptGesture.Play:
                PlayFromHere();
                break;
        }

        void Done(Action edit) => Do(() =>
        {
            edit();
            return key;
        });
    }

    /// <summary>Offers what a text can have that a keyboard has no key for, and puts it in what's being written.</summary>
    private void PickMark()
    {
        if (_writing is null && Here is { } key)
            Write(key);
        if (_writing is not { } at)
            return;
        var items = ScriptText.Marks.Select(m => new PickItem(m.Typed, m.Typed, m.Says)).ToList();
        _picks.Offer(new PickOffer("What to insert", text => WordEditor.Match(items, text), mark =>
        {
            if (_writing is null)
                return;
            _canvas.Text.InsertTextAtCaret(mark);
            _canvas.Text.GrabFocus();
        }), Under(at));
    }

    /// <summary>A key on the cards. Whether it was one of this page's.</summary>
    private bool OnKey(InputEventKey key)
    {
        var (ctrl, shift, alt) = (key.CtrlPressed, key.ShiftPressed, key.AltPressed);
        // What makes something or takes it out does so once for a press, however long it's held.
        if (key.Echo && key.Keycode is Key.Enter or Key.KpEnter or Key.F2 or Key.Delete or Key.Backspace or Key.D)
            return true;
        switch (key.Keycode)
        {
            case Key.Up or Key.Down when alt && !ctrl:
                Shift(key.Keycode == Key.Up ? -1 : 1);
                return true;
            case Key.Up or Key.Down or Key.Left or Key.Right when !ctrl && !alt:
                var way = key.Keycode switch { Key.Up => Vector2I.Up, Key.Down => Vector2I.Down, Key.Left => Vector2I.Left, _ => Vector2I.Right };
                if (_canvas.Next(way) is { } next)
                    Choose(next);
                return true;
            case Key.Home when !ctrl:
                Choose(ScriptGraph.Start);
                return true;
            case Key.Pageup or Key.Pagedown when !ctrl:
                _canvas.ScrollBy(new Vector2(0, (key.Keycode == Key.Pageup ? -0.8f : 0.8f) * _canvas.Size.Y));
                return true;
            case Key.Enter or Key.KpEnter when ctrl && shift:
                AddBefore();
                return true;
            case Key.Enter or Key.KpEnter when ctrl:
                AddChoice();
                return true;
            case Key.Enter or Key.KpEnter when shift:
                AddLine();
                return true;
            case Key.Enter or Key.KpEnter or Key.F2 when Here is { } at:
                Write(at);
                return true;
            case Key.Delete or Key.Backspace when !ctrl:
                TakeOut();
                return true;
            case Key.D when ctrl && !shift:
                Copy();
                return true;
            case Key.T when ctrl:
                AddTest();
                return true;
            case Key.E when ctrl:
                AddEffect();
                return true;
            case Key.L when ctrl:
                PickWay();
                return true;
            case Key.P when ctrl:
                PickSpeaker();
                return true;
            case Key.M when ctrl:
                PickMark();
                return true;
            case Key.F when ctrl:
                _find.GrabFocus();
                _find.SelectAll();
                return true;
            case Key.F3:
                Find(shift ? -1 : 1);
                return true;
            case Key.Space when IsPlaying:
                Press();
                return true;
            case >= Key.Key1 and <= Key.Key9 when IsPlaying && !ctrl:
                Press((int)(key.Keycode - Key.Key1));
                return true;
            case Key.Escape when IsPlaying:
                _player.Stop();
                _stage.Stop();
                _tabs.CurrentTab = 0;
                ShowLine();
                return true;
            case Key.F5 when shift && !ctrl:
                PlayFromStart();
                return true;
            case Key.F5 when !ctrl:
                PlayFromHere();
                return true;
            case Key.F4 or Key.F6 when !_stage.IsStaged && !ctrl && !alt && _stage.WhyNoStage is { } whyNot:
                _tab.Say(whyNot);
                return true;
            case Key.F4 when _stage.IsStaged && !ctrl && !alt:
                Leave();
                _stage.UseView(shift);
                return true;
            case Key.F6 when _stage.IsStaged:
                _stage.Turn();
                return true;
            case Key.Key0 or Key.Kp0 when ctrl:
                _canvas.ShowAll();
                return true;
            case Key.Equal or Key.Plus or Key.KpAdd when ctrl:
                _canvas.ZoomBy(1.25f);
                return true;
            case Key.Minus or Key.KpSubtract when ctrl:
                _canvas.ZoomBy(1 / 1.25f);
                return true;
            case Key.Tab when !ctrl && Here is not null && _form!.WhyNot is null:
                Turn(shift ? -1 : 1);
                return true;
            case Key.N when !ctrl && !alt:
                if (shift)
                    NoteOnScript();
                else
                    NoteOn();
                return true;
            case Key.Menu when Here is { } at:
                ShowMenu(at, null, (_canvas.ScreenOf(at, PieceKind.Text) ?? default).Position);
                return true;
            default:
                return false;
        }
    }

    // ---- Finding -----------------------------------------------------------------------------------------------------------------

    /// <summary>Lights up what has what's typed in it, by its text, who says it, what it does or what's noted on it, and goes to the next of them, the one before, or with 0 the nearest from here on.</summary>
    private void Find(int by)
    {
        var text = _find.Text.Trim();
        if (_graph is null || _form is null)
            return;
        var order = _graph.Cards.SelectMany(c => c.Steps).ToList();
        var finds = text.Length == 0 ? [] : order.Where(s => Has(s.Text) || s.Note is { } note && Has(note) || s.Speaker is { } who && Has(_form.Form.Words.Link(who)) || s.Condition is { } asks && Has(_form.Does(asks)) || s.Effect is { } op && Has(_form.Does(op))
            || s.Setup.Any(o => Has(_form.Does(o)))).Select(s => s.Key).ToList();
        _canvas.Finds = finds.ToHashSet();
        _found.Text = text.Length == 0 ? "" : "none";
        if (finds.Count == 0)
            return;
        var here = order.FindIndex(s => s.Key == _canvas.Here);
        var places = finds.Select(f => order.FindIndex(s => s.Key == f)).ToList();
        var at = by < 0 ? places.FindLastIndex(p => p < here) : places.FindIndex(p => by == 0 ? p >= here : p > here);
        // Round to the first again after the last.
        at = at >= 0 ? at : by < 0 ? finds.Count - 1 : 0;
        _found.Text = $"{at + 1} of {finds.Count}";
        Choose(finds[at]);

        bool Has(string said) => said.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }
}
