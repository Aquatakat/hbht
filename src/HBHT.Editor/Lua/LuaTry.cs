using System.Globalization;
using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Tries a function of a Lua file as one of the ops that call it would have it run (<see cref="Trial"/>): which op, what its event is to be about, filled in by what its trigger checks for, and what
/// came of it. It runs on a copy of the editor's game, which goes on as the copy is after it if that's asked for.
/// </summary>
public partial class LuaTry : VBoxContainer
{
    private static readonly Color Dim = new(1, 1, 1, 0.6f), Failed = new(1f, 0.6f, 0.55f), Doubt = new(1f, 0.82f, 0.5f), Good = new(0.7f, 0.9f, 0.7f);

    private readonly RecordTab _tab;
    private readonly OptionButton _callers = new() { FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(120, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "Which of the ops that call this file is to call it" };
    private readonly Button _run = new() { Text = "Run", TooltipText = "Run it again (F5)" };
    private readonly CheckBox _keeps = new() { Text = "In the editor's game", TooltipText = "Leave the editor's game as it is after this, with the flags that were set and the gold that was given. Otherwise it's tried on a copy." };
    private readonly HFlowContainer _facts = new();
    private readonly Tree _said = new() { Columns = 1, HideRoot = true, SizeFlagsVertical = SizeFlags.ExpandFill, SelectMode = Tree.SelectModeEnum.Row, HideFolding = true };
    private readonly RecordPicks _picks;

    private LuaWriter? _writer;
    private LuaCaller? _caller;
    // What's been said of each op's event by hand, over what's filled in.
    private readonly Dictionary<(RecordId Record, string Op), TrialFacts> _given = [];
    private TrialFacts _now = new();
    private bool _isRunning;

    public LuaTry(RecordTab tab)
    {
        _tab = tab;
        _picks = new RecordPicks(() => new RecordForm(_tab.State.Session, _caller!.Record), _ => null, text => _tab.Say(text));
        CustomMinimumSize = new Vector2(0, 210);
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.Fill);
        AddThemeConstantOverride("separation", 4);
        var bar = new HFlowContainer();
        foreach (var control in new Control[] { new Label { Text = "As", Modulate = Dim }, _callers, _run, _keeps })
            bar.AddChild(control);
        AddChild(bar);
        _facts.AddThemeConstantOverride("h_separation", 12);
        AddChild(_facts);
        AddChild(_said);
        _run.Pressed += () => RunPressed?.Invoke();
        _callers.ItemSelected += at => Choose(_writer!.Callers[(int)at]);
        _said.ItemActivated += () =>
        {
            if (_said.GetSelected()?.GetMetadata(0).AsInt32() is > 0 and var line)
                Callable.From(() => LinePicked?.Invoke(line)).CallDeferred();
        };
    }

    /// <summary>It's to be run, once what's typed is the mod's.</summary>
    public event Action? RunPressed;

    /// <summary>The line of the file that something went wrong on was double-clicked.</summary>
    public event Action<int>? LinePicked;

    /// <summary>Goes by the ops that call the file now.</summary>
    public void Show(LuaWriter writer)
    {
        _writer = writer;
        _callers.Clear();
        foreach (var caller in writer.Callers)
            _callers.AddItem($"{caller.Handler}: {caller.InWords(writer.Catalog)}");
        var same = writer.Callers.ToList().FindIndex(c => _caller is not null && c.Record == _caller.Record && c.Op.Equals(_caller.Op));
        _run.Disabled = _callers.Disabled = writer.Callers.Count == 0;
        if (writer.Callers.Count == 0)
        {
            _caller = null;
            Clear(_facts);
            _callers.Text = "nothing that calls it yet";
            return;
        }
        _callers.Select(Math.Max(0, same));
        // What's been said by hand stays, and what's only been filled in is filled in again, as it goes by what the file and its trigger say.
        var now = writer.Callers[Math.Max(0, same)];
        if (same < 0 || _caller!.Event != now.Event || !_given.ContainsKey((now.Record, now.Op.Text)))
            Choose(now);
        else
            _caller = now;
    }

    private static void Clear(Node of)
    {
        foreach (var child in of.GetChildren())
        {
            of.RemoveChild(child);
            child.QueueFree();
        }
    }

    // ---- What the event is about -----------------------------------------------------------------------------------------

    private TriggerRecord? Trigger => _caller is { Record.Type: RecordTypes.Trigger } caller ? _tab.State.Plugins.TryGet<TriggerRecord>(caller.Record) : null;

    private void Choose(LuaCaller caller)
    {
        _caller = caller;
        Clear(_facts);
        _now = _given.GetValueOrDefault((caller.Record, caller.Op.Text)) ?? (Trigger is { } trigger && _tab.State.Game?.Game is { } game ? Trial.Sensible(_writer!.Catalog, trigger, game) : new());
        if (Trigger is null)
            return;
        foreach (var fact in LuaFacts.For(caller))
        {
            switch (fact.Name)
            {
                case "subject":
                    Link("About", fact, _now.Subject, id => _now with { Subject = id }, caller.Event!.StartsWith("battle.", StringComparison.Ordinal) || caller.Event.StartsWith("round.", StringComparison.Ordinal));
                    break;
                case "side" when caller.Event != BattleEvents.Lost:
                    Pick("Side", fact, [.. Enum.GetValues<BattleSide>()], _now.Side, side => _now with { Side = side });
                    break;
                case "outcome" when caller.Event is BattleEvents.Ending or GameEvents.BattleEnded:
                    Pick("Outcome", fact, [.. Enum.GetValues<BattleOutcome>().Where(o => o != BattleOutcome.None)], _now.Outcome, outcome => _now with { Outcome = outcome });
                    break;
                case "round":
                    Number("Round", fact, _now.Round, 1, n => _now with { Round = n });
                    break;
                case "hitsTaken" when caller.Event != BattleEvents.Lost:
                    Number("Hits taken", fact, _now.HitsTaken, 0, n => _now with { HitsTaken = n });
                    break;
                case "damage":
                    Number("Damage", fact, _now.Damage, 1, n => _now with { Damage = n });
                    break;
                case "spell":
                    Link("Spell", fact, _now.Spell, id => _now with { Spell = id }, mayBeNone: true);
                    break;
                case "text":
                    Text("Typed", fact, _now.Text ?? "", text => _now with { Text = text });
                    break;
            }
        }
    }

    private void Give(TrialFacts facts)
    {
        _now = facts;
        _given[(_caller!.Record, _caller.Op.Text)] = facts;
    }

    private void Add(string label, LuaFact fact, Control control)
    {
        var row = new HBoxContainer { TooltipText = $"e.{fact.Name}: {fact.Is}", MouseFilter = MouseFilterEnum.Pass };
        row.AddChild(new Label { Text = label, Modulate = Dim });
        row.AddChild(control);
        _facts.AddChild(row);
    }

    private void Number(string label, LuaFact fact, int now, int least, Func<int, TrialFacts> given)
    {
        var box = new LineEdit { Text = now.ToString(CultureInfo.InvariantCulture), CustomMinimumSize = new Vector2(44, 0), SelectAllOnFocus = true, KeepEditingOnTextSubmit = true };
        box.TextChanged += text =>
        {
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= least)
                Give(given(n));
        };
        Runs(box);
        Add(label, fact, box);
    }

    private void Text(string label, LuaFact fact, string now, Func<string, TrialFacts> given)
    {
        var box = new LineEdit { Text = now, CustomMinimumSize = new Vector2(110, 0), KeepEditingOnTextSubmit = true };
        box.TextChanged += text => Give(given(text));
        Runs(box);
        Add(label, fact, box);
    }

    private void Runs(LineEdit box)
    {
        box.TextSubmitted += _ => RunPressed?.Invoke();
        box.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.F5 })
                return;
            RunPressed?.Invoke();
            box.AcceptEvent();
        };
    }

    private void Pick<T>(string label, LuaFact fact, IReadOnlyList<T> all, T now, Func<T, TrialFacts> given) where T : struct, Enum
    {
        var menu = new OptionButton();
        foreach (var one in all)
            menu.AddItem(FieldWords.Member(one.ToString()));
        menu.Select(all.ToList().IndexOf(now));
        menu.ItemSelected += at => Give(given(all[(int)at]));
        Add(label, fact, menu);
    }

    private void Link(string label, LuaFact fact, RecordId? now, Func<RecordId?, TrialFacts> given, bool mayBeNone)
    {
        string Name(RecordId? id) => id is { } there ? RecordNames.Of(_writer!.Catalog, there) : "nothing";
        var button = new Button { Text = Name(now), Icon = Icons.Down, IconAlignment = HorizontalAlignment.Right };
        button.Pressed += () => _picks.Link(fact.Targets, button, pick => Set(pick.Id), "", now?.ToString(), mayBeNone ? () => Set(null) : null);
        Add(label, fact, button);

        void Set(RecordId? id)
        {
            now = id;
            button.Text = Name(id);
            Give(given(id));
        }
    }

    // ---- Running ---------------------------------------------------------------------------------------------------------

    /// <summary>Runs it, off the main thread, and shows what came of it.</summary>
    public async Task RunAsync()
    {
        if (_isRunning)
            return;
        if (_caller is null)
        {
            Say("Nothing calls it yet, so there's nothing to run it as. Give a trigger's Do, or a conversation's line, a “Call Lua” that names this file and a function of it.", Dim);
            return;
        }
        if (_tab.State.Game is not { } played)
        {
            Say("There's no game to try it on, as a new one can't start with what's wrong in the mod: the Problems panel says what.", Failed);
            return;
        }
        var (caller, catalog, facts, trigger) = (_caller, _tab.State.Catalog, _now, Trigger);
        if (caller.Read() is not { } op || caller.Record.Type == RecordTypes.Trigger && trigger is null)
        {
            Say($"{RecordNames.Of(catalog, caller.Record)} can't be read, so it can't be tried: the Problems panel says what's wrong with it.", Failed);
            return;
        }
        var save = played.Game.Save() with { Plugins = [] };
        (_isRunning, _run.Disabled) = (true, true);
        try
        {
            var (game, report) = await Task.Run(() =>
            {
                var game = GameState.Load(catalog.Plugins, save);
                var place = (caller.Place & OpUse.Condition) != 0 ? OpUse.Condition : caller.Place;
                return (game, trigger is not null ? Trial.Fire(game, catalog, trigger, facts, anyway: true)
                    : Trial.Run(game, catalog, op, place, caller.Record, int.TryParse(caller.Node, CultureInfo.InvariantCulture, out var node) ? node : 0));
            });
            if (!IsInstanceValid(this))
                return;
            Show(report, catalog, caller);
            if (_keeps.ButtonPressed && _tab.StateNow?.Game == played)
                played.GoOnFrom(game, this);
        }
        catch (InvalidOperationException e)
        {
            Say(e.Message, Failed);
        }
        finally
        {
            if (IsInstanceValid(this))
                (_isRunning, _run.Disabled) = (false, false);
        }
    }

    private void Say(string text, Color colour)
    {
        _said.Clear();
        Line(_said.CreateItem(), text, colour);
    }

    private TreeItem Line(TreeItem root, string text, Color colour, int line = 0)
    {
        var row = _said.CreateItem(root);
        row.SetText(0, text);
        row.SetCustomColor(0, colour);
        row.SetAutowrapMode(0, TextServer.AutowrapMode.WordSmart);
        row.SetTooltipText(0, line > 0 ? "Double-click to go to the line." : "");
        row.SetMetadata(0, line);
        return row;
    }

    private void Show(TrialReport report, PluginCatalog catalog, LuaCaller caller)
    {
        _said.Clear();
        var root = _said.CreateItem();
        if (Trigger?.Disabled == true)
            Line(root, "It's disabled, so in the game it never goes off.", Doubt);
        if (report.Unmet.Count > 0)
            Line(root, $"In {_tab.State.Game?.Name ?? "this game"} it wouldn't go off, as {string.Join(", and ", report.Unmet)}. It was run all the same.", Doubt);
        // A trigger may call others too, and its own ops are done in their places.
        foreach (var run in report.Ran)
        {
            var isThis = LuaFiles.IdOf(run.Op.File) == _writer!.File;
            var used = run.Used < LuaLimits.Slice ? $"under {LuaLimits.Slice:N0}" : $"{run.Used:N0}";
            Line(root, $"{(isThis ? "" : $"{run.Op.File} ")}{run.Op.Handler} {(run.Problem is null ? $"ran{(run.Value is { } value ? $", and came to {value}, which {(value == 1 ? "is so" : value == 0 ? "isn't so" : "is for its Between to say")}" : "")}" : "was stopped, and changed nothing")}. It took {used} of the {LuaLimits.Budget:N0} instructions it may.",
                run.Problem is null ? Good : Failed);
            if (run.Problem is { } problem)
                Line(root, $"    {(run.Line is { } line ? $"Line {line}: " : "")}{problem}", Failed, isThis ? run.Line ?? 0 : 0);
            foreach (var asked in run.Asked)
                Line(root, $"    It asked for: {asked}", Colors.White);
        }
        foreach (var printed in report.Printed)
            Line(root, $"    It printed: {printed}", Colors.White);
        foreach (var shown in report.Shown)
            Line(root, $"The player sees: {shown}", Colors.White);
        foreach (var did in report.Did)
            Line(root, $"{char.ToUpperInvariant(did[0])}{did[1..]}", Colors.White);
        foreach (var warning in report.Warnings)
            Line(root, $"It couldn't be done: {warning}", Doubt);
        if (report.TakesOver is { } next)
            Line(root, $"And then: {next}", Colors.White);
        if (report.Ran.Count == 0)
            Line(root, $"{RecordNames.Of(catalog, caller.Record)} didn't come to it.", Doubt);
        else if (report.Did.Count == 0 && report.Shown.Count == 0 && report.TakesOver is null && report.Ran.All(r => r.Problem is null && r.Asked.Count == 0))
            Line(root, "It changed nothing.", Dim);
    }
}
