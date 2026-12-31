using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Plays a script beside its graph, with the core's <see cref="ScriptRunner"/> against the editor's flags and a party of the core's characters: the loaded checkpoint's, or a new game's. Skill checks
/// roll as the original's do, or can be fixed to explore a branch. Items are the party's: carried in its inventory, which starts as the checkpoint's, or equipped. It starts from any node, and goes
/// on from where it was as the script's changed under it. While it isn't playing, its screen shows the line that's being written.
/// </summary>
public partial class ScriptPlayer : VBoxContainer
{
    private static readonly Color Dim = new(0.65f, 0.65f, 0.65f);
    private readonly Action<RecordId> _open;
    private readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly VBoxContainer _page = new();
    private readonly VBoxContainer _answers = new();
    private readonly ItemList _log = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 130) };
    private readonly Label _party = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private Dictionary<RecordId, CheckBox> _members = [], _held = [], _flags = [];
    private Dictionary<RecordId, Button> _derived = [];
    private readonly Button _play = new() { Text = "▶ Play", TooltipText = "Play the script from its start with the game's own rules, against the editor's game: its flags and party (Shift+F5)." };
    private readonly Button _here = new() { Text = "Play from here", TooltipText = "Play from the line that's chosen (F5)." };
    private readonly Button _stop = new() { Text = "Stop", TooltipText = "End it, and show the line that's chosen again." };
    private PluginCatalog _catalog = null!;
    private EditorGame? _game;
    private ScriptRecord? _script;
    private EditorWorld? _world;
    private SpinBox? _gold;
    private ScriptPage? _shown;
    private ScriptRunner? _runner;
    // Its own box, which a script that's played and a line that's written show in, and the game's menu for it.
    private DialogueBox _box = new(() => null);
    private MenuView? _conversation;
    // The box of a scene that's played on its stage, while it is.
    private DialogueBox? _scenes;
    private Dictionary<string, int> _places = [];
    private Dictionary<int, string> _keys = [];
    private bool[]? _before;
    /// <summary>How many of what went wrong beside the script have been said.</summary>
    private int _told;
    private ScriptStart _start = new();

    /// <param name="open">Goes to a record.</param>
    public ScriptPlayer(Action<RecordId> open)
    {
        _open = open;
        AddThemeConstantOverride("separation", 6);
        var bar = new HFlowContainer();
        foreach (var button in new[] { _play, _here, _stop })
            bar.AddChild(button);
        _play.Pressed += () => Play(null);
        _here.Pressed += () => HereWanted?.Invoke();
        _stop.Pressed += () =>
        {
            Stopped?.Invoke();
            Stop();
        };
        AddChild(bar);
        AddChild(_status);
        AddChild(_page);
        AddChild(new HSeparator());
        AddChild(Dimmed("What the script checks, answered here:"));
        var reset = new Button
        {
            Text = "Reset party", SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TooltipText = "Back to the party the game was loaded with: a checkpoint's or a save's, or a new game's leader alone.",
        };
        reset.Pressed += () =>
        {
            _game?.ResetParty();
            ShowGame();
            Log("The party is reset");
        };
        var row = new HBoxContainer();
        _party.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(_party);
        row.AddChild(reset);
        AddChild(row);
        _answers.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_answers);
        AddChild(new HSeparator());
        AddChild(Dimmed("What it did:"));
        AddChild(_log);
    }

    /// <summary>The screen the game's box is drawn on, for whoever holds this to place.</summary>
    public UiScreen Screen { get; } = new() { IsEven = true, Backdrop = new Color(0.22f, 0.25f, 0.3f) };

    /// <summary>The menu style the box is shown in, or null for the first there is.</summary>
    public MenuStyleRecord? Style
    {
        get;
        set
        {
            field = value;
            if (value is not null)
                _conversation?.Restyle(value);
        }
    }

    /// <summary>It's come to another node, by its key, or to none.</summary>
    public event Action<string?>? CameTo;

    /// <summary>Play from what's chosen was pressed.</summary>
    public event Action? HereWanted;

    /// <summary>Plays a cut-scene on its stage instead, from a line or the start, where it has one. Whether it does.</summary>
    public Func<string?, bool>? OnStage { get; set; }

    /// <summary>What the script checks may come to something else: the game was changed, or a skill check was fixed.</summary>
    public event Action? Answers;

    /// <summary>Stop was pressed.</summary>
    public event Action? Stopped;

    /// <summary>What a skill check comes to, for those that are fixed.</summary>
    public IReadOnlyDictionary<RecordId, int> FixedChecks => _world?.FixedChecks ?? [];

    /// <summary>
    /// Has the menu show the box of a scene that's played on its stage, which the scene brings up, takes down and moves the cursor of, or with none, its own again.
    /// </summary>
    public void ShowBoxOf(DialogueBox? scenes)
    {
        if (_conversation is null || _scenes == scenes)
            return;
        _scenes = scenes;
        _conversation.Model = ModelOf(scenes ?? _box);
        if (scenes is not null)
            _conversation.Visible = true;
    }

    private ConversationModel ModelOf(DialogueBox box) => new(box, _catalog.Plugins, () => _game?.Game.PlayerName);

    /// <summary>Its own box fades and pulses by the tick, as the game's do.</summary>
    public override void _PhysicsProcess(double delta) => _box.Step();

    /// <summary>Whether it's been played and hasn't been stopped.</summary>
    public bool IsPlaying => _runner is not null;

    /// <summary>Whether its box is coming or going, which is all that moves by itself: the rest waits to be answered.</summary>
    public bool IsMoving => IsPlaying && _conversation is { } box && IsInstanceValid(box) && box.Menu.IsFading;

    /// <summary>
    /// Shows a script as it is now, over the editor's game as it is now. One that's being played goes on from the line it's at, as that now reads.
    /// </summary>
    /// <param name="script">The script, or null for one the game can't read.</param>
    public void Show(PluginCatalog catalog, EditorGame? game, ScriptRecord? script)
    {
        var was = _runner;
        var keys = _keys;
        if (_catalog != catalog || _game != game)
        {
            // A mod may have broken them.
            _conversation?.QueueFree();
            _conversation = null;
            if (UiPainter.HasFonts(catalog.Plugins))
            {
                _box = new DialogueBox(() => game is null ? catalog.Plugins.TrySingleton<NewGameRecord>()?.Leader : game.Game.Leader);
                (_catalog, _game, _scenes) = (catalog, game, null);
                _conversation = new MenuView(catalog.Plugins, ModelOf(_box), style: Style) { Visible = false };
                _conversation.PutAloneOn(Screen);
            }
        }
        var isOther = _script?.Id != script?.Id;
        (_catalog, _game, _script) = (catalog, game, script);
        _keys = (script?.Nodes ?? []).DistinctBy(n => n.Index).ToDictionary(n => n.Index, n => PositionalLists.NameOf(n) ?? n.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _places = _keys.ToDictionary(k => k.Value, k => k.Key);
        _start = new ScriptStart(About: script is null ? null : ScriptForm.AboutOf(catalog, script.Id), IsCalled: script is not null && ScriptForm.CallersOf(catalog, script.Id).Count > 0);
        _world = game is null ? null : new EditorWorld(game, Log, NameOf) { FixedChecks = isOther ? [] : _world?.FixedChecks ?? [] };
        BuildAnswers();
        ShowGame();
        if (was is null || isOther)
            Stop();
        else
            GoOn(was, keys);
        foreach (var button in new[] { _play, _here })
            button.Disabled = game is null || script is null;
    }

    /// <summary>Goes on in the script as it's been changed, from the line that was showing.</summary>
    private void GoOn(ScriptRunner was, Dictionary<int, string> keys)
    {
        if (was.Status == ScriptStatus.Ended)
            return;
        int? Now(int at) => keys.TryGetValue(at, out var key) && _places.TryGetValue(key, out var now) ? now : null;
        var isThere = false;
        if (_game is not null && _world is not null && _script is not null)
        {
            _told = 0;
            _runner = _game.Game.RunScript(_script, new Host(cue => Log(Told(cue))), _start, _world);
            Act(() => isThere = _runner.GoOnFrom(was, Now));
        }
        if (isThere)
            return;
        Stop();
        _status.Text = "It stopped, as the line it was at has gone.";
    }

    /// <summary>Plays from a node, by its key, or from the start.</summary>
    public void Play(string? from)
    {
        if (_game is null || _world is null || _script is null)
            return;
        _log.Clear();
        if (OnStage?.Invoke(from) == true)
        {
            _stop.Disabled = false;
            _status.Text = "Playing on its stage, over a copy of the game, which is left as it is.";
            return;
        }
        Run(from);
    }

    private void Run(string? from)
    {
        if (_game is null || _world is null || _script is null)
            return;
        _told = 0;
        // By itself a side track's line ends where the track would, as one that's run by another script does.
        _runner = _game.Game.RunScript(_script, new Host(cue => Log(Told(cue))), from is not null && IsBeside?.Invoke(from) == true ? _start with { IsCalled = true } : _start, _world);
        Act(from is not null && _places.TryGetValue(from, out var node) ? () => _runner.StartAt(node, lastMenu: Over?.Invoke(from) is { } menu && _places.TryGetValue(menu, out var at) ? at : null) : _runner.Start);
    }

    /// <summary>The menu that a line with no link goes back to, for one that's played from after it.</summary>
    public Func<string, string?>? Over { get; set; }

    /// <summary>Whether a line is a side track's.</summary>
    public Func<string, bool>? IsBeside { get; set; }

    /// <summary>Stops, so that the screen's for what's being written.</summary>
    public void Stop()
    {
        _runner = null;
        _shown = null;
        foreach (var child in _page.GetChildren())
            child.QueueFree();
        _conversation?.Visible = false;
        _stop.Disabled = true;
        _status.Text = _game is null ? "These plugins are too old for a game, so it can't play." : _script is null ? "The game can't read it as it is, so it can't play." : $"Play runs it against {_game.Name}.";
        CameTo?.Invoke(null);
    }

    /// <summary>Presses A on what's being played, or takes one of its choices, from 0.</summary>
    public void Press(int? choice = null)
    {
        if (_runner is not { Status: not ScriptStatus.Ended } runner)
            return;
        if (runner.Status == ScriptStatus.Waiting)
            Act(runner.FinishWait);
        else if (choice is { } taken && runner.Page is { } page && taken < page.Choices.Count)
            Act(() => runner.Choose(taken));
        else if (choice is null)
            Act(() => PressA(runner));
    }

    /// <summary>A on the page: brings up the choices behind a line that shows alone first, or goes on from it.</summary>
    private void PressA(ScriptRunner runner)
    {
        // Waiting for A with nothing on the box, as where it's played from an animation that no one's there for.
        if (_conversation is not null && runner.Page is not null)
            _box.Accept(runner);
        else if (!DialogueBox.PicksChoice(runner))
            runner.Continue();
    }

    /// <summary>Shows a line in the game's box as it's written, while nothing's being played.</summary>
    /// <param name="choice">Which of its choices the cursor's on.</param>
    public void Preview(ScriptPage? page, int? choice = null)
    {
        if (IsPlaying || _conversation is null)
            return;
        if (page is null)
        {
            _conversation.Visible = false;
            return;
        }
        var name = _world?.PlayerName;
        var cast = _world is null ? null : ScriptCast.Of(_world, _start.About);
        ShowPage(new ScriptPage(Filled(page.Line), [.. page.Choices.Select(Filled)]));
        if (choice is { } on)
        {
            // A line of whoever has the choices shows alone, and the choices once it's been read.
            if (_box.ShowsLineBeforeChoices)
                _box.ShowChoices();
            Point(on);
        }

        // A place that no one has now is left as it's written.
        ScriptLine Filled(ScriptLine line)
        {
            var text = name is null ? line.Text : ScriptRunner.Named(line.Text, name);
            return cast is null ? line with { Text = text } : line with { Text = cast.NamesNoOne(text) ? text : cast.Named(text), Speaker = line.Speaker is { } who ? cast.At(who) ?? who : null };
        }
    }

    private void ShowPage(ScriptPage page)
    {
        _box.Show(page);
        _conversation?.Visible = true;
    }

    private void Point(int choice) => _box.MoveCursor(choice - _box.Highlight);

    /// <summary>Makes a number of moves as a player might: moves on, takes the first choice, or finishes a wait (<c>--play</c>).</summary>
    public void Play(int moves)
    {
        _log.Clear();
        Run(null);
        for (var i = 0; i < moves && _runner is { Status: not ScriptStatus.Ended } runner; i++)
        {
            if (runner.Status == ScriptStatus.Waiting)
                Act(runner.FinishWait);
            else if (DialogueBox.PicksChoice(runner))
                Act(() => runner.Choose(0));
            else
                Act(runner.Continue);
        }
    }

    private LinkButton Link(RecordId id, string prefix = "")
    {
        var button = new LinkButton { Text = prefix + NameOf(id), TooltipText = $"{id}\n{_catalog.Find(id)?.Summary}", Underline = LinkButton.UnderlineMode.OnHover };
        button.Pressed += () => _open(id);
        return button;
    }

    /// <summary>A record's name or label where it has one, else its key.</summary>
    private string NameOf(RecordId id)
    {
        var summary = _catalog.Find(id)?.Summary;
        return id.Type switch
        {
            RecordTypes.Flag => summary is { Length: > 0 } s ? $"flag {id.ShortName} ({PluginCatalog.Truncate(s, 40)})" : $"flag {id.ShortName}",
            RecordTypes.Script => $"script {id.ShortName}",
            _ => summary is { Length: > 0 } name ? name : id.ShortName,
        };
    }

    private static Label Dimmed(string text)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeColorOverride("font_color", Dim);
        return label;
    }

    /// <summary>The nodes that playing the script can come to: its own, and those of the scripts it runs.</summary>
    private List<ScriptNode> Played()
    {
        var scripts = _script is null ? [] : new List<ScriptRecord> { _script };
        for (var i = 0; i < scripts.Count; i++)
        {
            var runs = scripts[i].Nodes.SelectMany(n => n.Ops).SelectMany(op => op switch { ScriptOp.ScriptCall call => call.Scripts, ScriptOp.TrackStart { Script: { } beside } => [beside], _ => [] }).ToList();
            scripts.AddRange(runs.Distinct().Where(r => !scripts.Exists(s => s.Id == r)).Select(r => _catalog.Plugins.TryGet<ScriptRecord>(r)).OfType<ScriptRecord>());
        }
        return [.. scripts.SelectMany(s => s.Nodes)];
    }

    /// <summary>The card of the script's that playing it is at: in a script that it runs, the one that runs that.</summary>
    private string? At(ScriptRunner runner, int node) => _keys.GetValueOrDefault(runner.Frames[0].Calling ?? node);

    /// <summary>A control for each thing the script checks.</summary>
    private void BuildAnswers()
    {
        foreach (var child in _answers.GetChildren())
            child.QueueFree();
        (_gold, _members, _held, _flags, _derived) = (null, [], [], [], []);
        var nodes = Played();
        var ops = nodes.SelectMany(n => n.Ops).ToList();
        // One that goes by the companions' places asks of whoever can have them.
        var hasPlaces = nodes.Any(n => IsCompanion(n.Speaker) || Who.Tokens.Any(t => IsCompanion(t.Who) && n.Text.Contains(t.Token, StringComparison.Ordinal)) || n.Ops.Any(o => IsCompanion(o.NamedByPlace)));
        static bool IsCompanion(RecordId? who) => who is { } id && Who.Is(id) && id != Who.Leader && id != Who.Subject;
        var members = ops.OfType<ScriptOp.CheckMember>().Select(o => o.Entity).Where(e => !Who.Is(e))
            .Concat(hasPlaces ? _catalog.Plugins.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null && e.Id != _game?.Game.Leader).Select(e => e.Id) : []);
        foreach (var member in members.Distinct())
        {
            var box = new CheckBox { Text = $"{NameOf(member)} is in the party", TooltipText = hasPlaces ? "Who has which place among the companions is settled as the script starts, in the order they joined." : "" };
            box.Toggled += on =>
            {
                if (_world is null)
                    return;
                if (!on)
                    _world.Party.Remove(member);
                else if (!_world.Join(member))
                    Log($"{NameOf(member)} can't join: the party is full, or there's no character record");
                Answered();
            };
            _members[member] = box;
            _answers.AddChild(box);
        }
        foreach (var item in ops.OfType<ScriptOp.CheckItem>().Select(o => o.Item).Distinct())
            _answers.AddChild(_held[item] = HeldItem(item));
        foreach (var flag in ops.OfType<ScriptOp.CheckFlag>().Select(o => o.Flag).Distinct())
            AddFlag(flag);
        foreach (var skill in ops.OfType<ScriptOp.CheckSkill>().Select(o => SkillId.TryOf(o.Skill)).OfType<SkillId>()
                     .Select(s => s.Record).Distinct())
            _answers.AddChild(FixedCheck(skill));
        if (ops.Any(o => o is ScriptOp.CheckGold or ScriptOp.PartyTakeGold))
        {
            var row = new HBoxContainer();
            _gold = new SpinBox { MinValue = 0, MaxValue = 10_000_000, Step = 1 };
            _gold.ValueChanged += v =>
            {
                _world?.Party.Gold = (uint)v;
                ShowGame();
            };
            row.AddChild(new Label { Text = "Gold", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            row.AddChild(_gold);
            _answers.AddChild(row);
        }
        if (_answers.GetChildren().All(c => c.IsQueuedForDeletion()))
            _answers.AddChild(Dimmed("Nothing that can be set here."));
    }

    /// <summary>A flag the script tests, to tick as on its own page (<see cref="FlagPanel"/>), or for a derived one, what it's worked out from, which opens that page.</summary>
    private void AddFlag(RecordId flag)
    {
        var record = _catalog.Plugins.TryGet<FlagRecord>(flag);
        var name = record?.Label ?? NameOf(flag);
        if (_game is null || !_game.Network.TryHandle(flag, out _))
        {
            _answers.AddChild(Dimmed($"{name}: the game hasn't this flag, so it's never set."));
            return;
        }
        var isPlain = _game.Network.IsWritable(flag);
        var box = isPlain ? FlagPanel.Tick(_game, flag, name, this, ShowGame) : new CheckBox { Text = name, Disabled = true };
        (box.AutowrapMode, box.TooltipText) = (TextServer.AutowrapMode.WordSmart, $"Whether the flag {flag} is set{(isPlain ? "" : ". It can't be set by hand")}.");
        _flags[flag] = box;
        _answers.AddChild(box);
        if (record?.Formula is null)
            return;
        var from = _derived[flag] = new Button { Flat = true, Alignment = HorizontalAlignment.Left, AutowrapMode = TextServer.AutowrapMode.WordSmart, TooltipText = "Open it, for the flags it's worked out from, which can be set." };
        from.AddThemeColorOverride("font_color", Dim);
        from.Pressed += () => _open(flag);
        _answers.AddChild(from);
    }

    /// <summary>Something was answered by hand: what follows from it is shown, here and on the other pages.</summary>
    private void Answered()
    {
        // A key item sets or clears its flags, and so does who's in the party.
        _game?.Network.Process();
        _game?.Edited(this);
        ShowGame();
    }

    /// <summary>A skill check's result: rolled with the party's skills as the original rolls it, or fixed to see a branch.</summary>
    private HBoxContainer FixedCheck(RecordId skill)
    {
        var row = new HBoxContainer();
        var choice = new OptionButton { TooltipText = "Roll it with the party's skills, as the original does, or fix the step it gives (0–21)." };
        choice.AddItem("Rolled", -1);
        for (var step = 0; step <= 21; step++)
            choice.AddItem($"Fixed at {step}", step);
        if (_world?.FixedChecks.TryGetValue(skill, out var fixedAt) == true)
            choice.Select(choice.GetItemIndex(fixedAt));
        choice.ItemSelected += i =>
        {
            if (_world is null)
                return;
            if (choice.GetItemId((int)i) is var step and >= 0)
                _world.FixedChecks[skill] = step;
            else
                _world.FixedChecks.Remove(skill);
            Answers?.Invoke();
        };
        row.AddChild(new Label { Text = $"{SkillName(_catalog.Plugins, skill)} check", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        row.AddChild(choice);
        return row;
    }

    private static string SkillName(PluginSet plugins, RecordId skill) => plugins.TryGet<SkillRecord>(skill)?.Name ?? skill.ToString();

    /// <summary>Shows the party, its gold and what the script checks as the game now has them, after it, the answers or another page change them.</summary>
    public void ShowGame()
    {
        if (_world is null)
        {
            _party.Text = "These plugins are too old for a game, so there's no party. Import the ROM again.";
            return;
        }
        var party = _world.Party;
        var members = party.Members.Select(m => $"{m.Name} ({m.Level}, {m.Hp}/{m.MaxHp} HP)").ToList();
        var text = $"The game's party, by level and hit points: {(members.Count == 0 ? "no one" : string.Join(", ", members))}. {party.Gold:N0} gold.";
        var stats = Played().SelectMany(n => n.Ops)
            .Select(o => o switch
            {
                ScriptOp.CheckBestStat best => best.Stat,
                ScriptOp.CheckWorstStat worst => worst.Stat,
                ScriptOp.CheckStat of => of.Stat,
                _ => (RecordId?)null,
            })
            .OfType<RecordId>().Select(Stat.TryOf).OfType<Stat>().Distinct().OrderBy(s => _world.Game.Rules.IndexOf(s));
        foreach (var stat in stats)
            text += $" {_world.Game.Rules.TryGet(stat)?.Name ?? stat.ToString()}: best {party.BestStat(stat)}, worst {party.WorstStat(stat)}.";
        var inventory = party.Inventory;
        text += $" It carries {inventory.Stacks.Count:N0} kind{(inventory.Stacks.Count == 1 ? "" : "s")} of item.";
        _party.TooltipText = string.Join('\n', inventory.Stacks.Select(s => s.ToString()));
        _party.Text = text;
        foreach (var (member, box) in _members)
            box.SetPressedNoSignal(party.Contains(member));
        foreach (var (item, box) in _held)
            box.SetPressedNoSignal(party.HasItem(item));
        _gold?.SetValueNoSignal(party.Gold);
        foreach (var (flag, box) in _flags)
            box.SetPressedNoSignal(_world.Game.Flags.IsSet(flag));
        foreach (var (flag, from) in _derived)
            from.Text = FlagPanel.Derived(_world.Game.Flags, _catalog.Plugins.TryGet<FlagRecord>(flag)!.Formula!);
        Answers?.Invoke();
    }

    /// <summary>
    /// Whether the party has an item the script asks about, carried or equipped. Checking it gives the
    /// party one; clearing it takes every one, from the inventory and then from whoever wears it.
    /// </summary>
    private CheckBox HeldItem(RecordId item)
    {
        var box = new CheckBox { Text = $"The party has {NameOf(item)}" };
        box.Toggled += on =>
        {
            if (_world?.Party is not { } party)
                return;
            if (on)
                party.Inventory.Add(item);
            else
            {
                while (party.TakeItem(item))
                {
                }
            }
            Answered();
        };
        return box;
    }

    /// <summary>Makes a move, then logs the flags it changed and shows where the script is.</summary>
    private void Act(Action move)
    {
        if (_game is null || _runner is null)
            return;
        var network = _game.Network;
        // The game may have been another's since, with more flags or fewer.
        if (_before?.Length != network.Count)
            _before = new bool[network.Count];
        for (var h = 0; h < network.Count; h++)
            _before[h] = network.Peek(h);
        var beside = _runner.Tracks.ToList();
        move();
        // With no stage to say when a side track's walks and moves are done, each is by the player's next.
        if (beside.Count > 0)
            _runner.PassBeside();
        foreach (var (track, isNew) in _runner.Tracks.Except(beside).Select(t => (t, true)).Concat(beside.Except(_runner.Tracks).Select(t => (t, false))))
            Log($"The side track {track.Name} {(isNew ? "is running" : "is done")}");
        for (; _told < _runner.Problems.Count; _told++)
            Log(_runner.Problems[_told]);
        _stop.Disabled = false;
        network.Process();
        ShowGame();
        var changed = Enumerable.Range(2, network.Count - 2).Where(h => !network.IsDerived(h) && network.Peek(h) != _before[h]).ToList();
        foreach (var h in changed)
            Log($"Flag {network.Id(h).ShortName} {(network.Peek(h) ? "set" : "cleared")}: {NameOf(network.Id(h))}");
        if (changed.Count > 0)
            _game.Edited(this);
        ShowPage();
    }

    private void ShowPage()
    {
        foreach (var child in _page.GetChildren())
        {
            _page.RemoveChild(child);
            child.QueueFree();
        }
        if (_runner is not { } runner)
            return;

        if (runner.Status != ScriptStatus.Showing && _conversation is not null)
        {
            _conversation.Visible = false;
            _shown = null;
        }
        switch (runner.Status)
        {
            case ScriptStatus.Ended:
                CameTo?.Invoke(null);
                var ending = runner.Ending!;
                _status.Text = ending.Kind switch
                {
                    ScriptEndKind.Shop => "Ended, opening the speaker's shop",
                    ScriptEndKind.Train => "Ended, opening the speaker's training",
                    ScriptEndKind.Battle => "Ended, starting a battle",
                    ScriptEndKind.Camp => "Ended with the party healed",
                    _ => "Ended",
                } + (ending.RestHours(_game!.Game.Camping) is > 0 and var hours ? $"; {hours} hours pass" : "")
                    + (ending.PartnerJoined ? ", and the one talking leaves to join" : "") + (ending.Fault is { } fault ? $". {fault}" : ".");
                // Where it leads, as the runtime decides it (Transition.AfterScript), without the hours passing here. The keeper is
                // the speaker at the end; in the game, one who wanders keeps the shop or training instead, which a script alone
                // doesn't know, so only a shop the speaker keeps is shown.
                foreach (var next in Transition.AfterScript(_game!.Game, ending, ending.Speaker))
                {
                    switch (next)
                    {
                        case Transition.OpenShop shop:
                            _page.AddChild(Link(shop.Shop.Record.Id, $"{NameOf(shop.Shop.Record.Shopkeeper)}'s shop: "));
                            break;
                        case Transition.StartBattle { Setup: var battle }:
                            _page.AddChild(Dimmed($"Battle in arena {battle.Arena} against {string.Join(", ", battle.Enemies.Select(e => NameOf(e.Entity)))}" +
                                $"{(_game.Game.Plugins.TrySingleton<CombatRecord>() is { } combat && !battle.CanFleeBy(combat.Fleeing) ? ", no fleeing" : "")}."));
                            break;
                    }
                }
                return;
            case ScriptStatus.Waiting:
                _status.Text = $"Waiting: {runner.Wait}.";
                CameTo?.Invoke(runner.WaitingNode is { } waits ? At(runner, waits) : null);
                var resume = new Button { Text = runner.Wait == ScriptWait.Timer ? "Let the time pass" : $"{runner.Wait} done" };
                resume.Pressed += () => Act(runner.FinishWait);
                _page.AddChild(resume);
                return;
        }

        if (runner.Page is not { } page)
        {
            _conversation?.Visible = false;
            _shown = null;
            _status.Text = "Waiting for A, with nothing showing.";
            CameTo?.Invoke(runner.WaitingNode is { } on ? At(runner, on) : null);
            AddNext();
            return;
        }
        if (!ReferenceEquals(page, _shown))
        {
            _shown = page;
            ShowPage(page);
        }
        // A line from the speaker of the choices under it shows alone first, and A brings them up.
        var lineFirst = _conversation is not null && _box.ShowsLineBeforeChoices;
        CameTo?.Invoke(At(runner, page.Line.Node));
        _status.Text = (runner.Wait == ScriptWait.Player ? "Waiting for A" : "Playing") + (runner.Playing.Id != runner.Script.Id ? $", in {NameOf(runner.Playing.Id)}, which this one runs." : ".") + (runner.Tracks.Count > 0 ? $" Beside it: {string.Join(", ", runner.Tracks.Select(t => t.Name))}." : "");
        _page.AddChild(Dimmed(page.Line.Speaker is { } speaker ? NameOf(speaker) : "No speaker"));
        _page.AddChild(new Label { Text = page.Line.Text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (DialogueBox.PicksChoice(runner) && !lineFirst)
        {
            for (var i = 0; i < page.Choices.Count; i++)
            {
                var choice = i;
                var button = new Button
                {
                    Text = page.Choices[i].Text,
                    Alignment = HorizontalAlignment.Left,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                };
                button.Pressed += () => Act(() => runner.Choose(choice));
                button.MouseEntered += () => Point(choice);
                button.FocusEntered += () => Point(choice);
                _page.AddChild(button);
            }
        }
        else
        {
            AddNext();
        }

        void AddNext()
        {
            var next = new Button { Text = "Continue (A)" };
            next.Pressed += () => Act(() => PressA(runner));
            _page.AddChild(next);
        }
    }

    public void Log(string line) => _log.AddItem(line);

    private string Told(ScriptCue cue) => cue.Track is { } track ? $"Beside, {track.Name}: {Describe(cue)}" : Describe(cue);

    private string Describe(ScriptCue cue) => cue switch
    {
        GoRoundCue g => $"Camera goes round{(g.Mark is { } m ? $" mark {m}" : $" {Named(g.Actor)}")}{(g.And is { } and ? $" and {NameOf(and)}" : "")}, by {g.Degrees:0.#}° in {g.Ticks} ticks{(g.Loops ? ", on and on" : "")}",
        TrackStopCue t => $"The side track {t.Stopped.Name} is stopped",
        CameraCue c => $"Camera {c.Shot}{(c.Steady ? ", steady," : "")}" + (c.Mark is { } p ? $" mark {p}" : "") + (c.Actor is { } a ? $" {NameOf(a)}" : "") + (c.And is { } and ? $" and {NameOf(and)}" : "") + $", {c.Ticks} ticks",
        FaceCue f => $"{Named(f.Actor)} faces mark {f.Mark}",
        LookCue l when l.At is null && l.Mark is null && l.By == default => $"{Named(l.Actor)} stops looking",
        ExpressCue e when e.Expression is null => $"{Named(e.Actor)}'s face goes back to as it was, over {e.Ticks} ticks",
        ExpressCue e => $"{Named(e.Actor)}'s face: {NameOf(e.Expression!.Value)}{(e.Strength == 1 ? "" : $", {e.Strength:0.##} of it")}, over {e.Ticks} ticks",
        LookCue l => $"{Named(l.Actor)} looks{(l.EyesOnly ? ", with their eyes alone," : "")}{(l.At is { } at ? $" at {NameOf(at)}" : l.Mark is { } mark ? $" at mark {mark}" : "")}{(l.By == default ? "" : $", turned {l.By.Turn:0.#}°, nodding {l.By.Nod:0.#}°, tilted {l.By.Tilt:0.#}°")}, over {l.Ticks} ticks",
        SpawnCue s => $"{Named(s.Actor)} spawns at mark {s.Mark}",
        MoveCue m => $"{Named(m.Actor)} {(m.Run ? "runs" : "walks")} to mark {m.Mark}",
        AnimateCue a => a.Actor is { } actor ? $"{NameOf(actor)} plays animation {a.Request}" : $"Animation {a.Request} with no actor: nothing plays",
        HoldCue h => h.Item is { } item ? $"{Named(h.Actor)} holds {NameOf(item)}{(h.Scale == 1 ? "" : $", at {h.Scale:0.##} times its size")}" : $"{Named(h.Actor)} puts it away",
        FadeCue f => $"{Named(f.Actor)} fades to {f.Alpha} of 255{(f.Ticks > 0 ? $" over {f.Ticks} ticks" : " at once")}",
        SoundCue s => s.Named is { } named ? $"Sound {named}" : $"Sound: {s.Sound}",
        FadeOutCue => "Fade out",
        _ => cue.ToString(),
    };

    private string Named(RecordId? actor) => actor is { } id ? NameOf(id) : "No one";

    private sealed class Host(Action<ScriptCue> log) : IScriptHost
    {
        public void Cue(ScriptCue cue) => log(cue);
    }

    /// <summary>
    /// The editor's game as scripts see it (the core's <see cref="GameState"/>, which the editor can
    /// load anew, so it's looked up each time), with what the script does logged, and skill checks
    /// fixed by hand where asked.
    /// </summary>
    private sealed class EditorWorld(EditorGame editor, Action<string> log, Func<RecordId, string> name) : IScriptWorld
    {
        public GameState Game => editor.Game;
        private IScriptWorld World => editor.Game;

        public Party Party => Game.Party;
        /// <summary>Skill checks fixed by hand, by skill; the rest roll.</summary>
        public Dictionary<RecordId, int> FixedChecks { get; init; } = [];
        public int PartySize => World.PartySize;
        public string? PlayerName => World.PlayerName;
        public IReadOnlyList<RecordId> Members => World.Members;
        public string? NameOf(RecordId entity) => World.NameOf(entity);

        public uint Gold
        {
            get => World.Gold;
            set => World.Gold = value;
        }

        public bool InParty(RecordId entity) => World.InParty(entity);
        public bool HasItem(RecordId item) => World.HasItem(item);
        public int ItemCount(RecordId item) => World.ItemCount(item);
        public int BestStat(RecordId stat) => World.BestStat(stat);
        public int WorstStat(RecordId stat) => World.WorstStat(stat);
        public int BestSkill(RecordId skill) => World.BestSkill(skill);
        public int WorldNumber(WorldValue value) => World.WorldNumber(value);
        public bool OnTerrain(RecordId terrain) => World.OnTerrain(terrain);
        public int MemberStat(RecordId? member, RecordId stat) => World.MemberStat(member, stat);
        public Character? Member(RecordId? entity) => World.Member(entity);
        public SpellRecord? Spell(RecordId spell) => World.Spell(spell);
        public bool TryRecall(Memory memory, out int value) => World.TryRecall(memory, out value);
        public void Remember(Memory memory, int value) => World.Remember(memory, value);
        public bool RemembersSkillCheck(RecordId skill) => World.RemembersSkillCheck(skill);

        public int SkillCheck(RecordId skill, IRandom random)
        {
            if (FixedChecks.TryGetValue(skill, out var step))
            {
                log($"{SkillName(Game.Plugins, skill)} check: fixed at {step}");
                return step;
            }
            var result = World.SkillCheck(skill, random);
            log($"{SkillName(Game.Plugins, skill)} check: rolled {result}");
            return result;
        }

        public void CampHeal(float heal, int hours)
        {
            World.CampHeal(heal, hours);
            log("The party is healed");
        }

        public void Regate() => log("The loaded chunks' map objects would be gated again");

        public void AddItem(RecordId item)
        {
            if (Game.Items.TryGet(item) is null)
            {
                log($"{name(item)} would be added, but no plugin has it");
                return;
            }
            // As the game's world adds one, to say whether it fit.
            log(Party.Inventory.Add(item) ? $"{name(item)} added" : $"{name(item)} isn't added: the inventory is full");
        }

        public bool TakeItem(RecordId item)
        {
            var taken = World.TakeItem(item);
            log(taken ? $"{name(item)} taken" : $"{name(item)} isn't held, so nothing is taken");
            return taken;
        }

        public bool AddMember(RecordId entity)
        {
            var already = Party.Contains(entity);
            var kept = Party.Kept.ContainsKey(entity);
            var joined = Join(entity);
            log(!joined ? $"{name(entity)} can't join: " + (Party.Count == Party.MaxSize ? "the party is full" : "there's no character record")
                : already ? $"{name(entity)} is already in the party, so isn't added again"
                : kept ? $"{name(entity)} rejoins as they were when they left"
                : $"{name(entity)} joins");
            return joined;
        }

        public void RemoveMember(RecordId entity)
        {
            var member = Party.Contains(entity);
            World.RemoveMember(entity);
            log(member ? $"{name(entity)} leaves, and what they wore goes to the inventory" + (Party.Kept.ContainsKey(entity) ? "; their sheet is kept" : "")
                : $"{name(entity)} isn't in the party, so no one leaves");
        }

        /// <summary>Adds a member as the game does (<see cref="GameState.AddMember"/>). False if the party is full.</summary>
        public bool Join(RecordId entity) => World.AddMember(entity);

        public bool AddExp(RecordId member, int amount)
        {
            if (Party.Get(member) is not { } character)
            {
                log($"{name(member)} would gain {amount} experience, but isn't in the party");
                return false;
            }
            var (level, before) = (character.Level, character.TotalExp);
            World.AddExp(member, amount);
            log($"{name(member)} gains {character.TotalExp - before:N0} experience" + (character.Level > level ? $" and reaches level {character.Level}" : ""));
            return true;
        }
    }
}
