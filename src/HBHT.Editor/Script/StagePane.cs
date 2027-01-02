using HBHT.Core;
using HBHT.Core.Particles;
using HBHT.Core.Scenes;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The picture beside a cut-scene's script (docs/systems/editor.md#a-cut-scene-on-its-stage): the scene at the line that's chosen, through its own camera with the conversation box over it, and from
/// outside, one of them large and the other small in its corner. Under it, in <see cref="Strip"/>, are the time within the line and what's to be said of it. It can be played from there.
/// </summary>
public partial class StagePane : Control
{
    // How much of the width and height the small one has.
    private const float Small = 0.36f;

    private static bool _wasOutside;

    private readonly UiScreen _ui;
    private readonly Action<string> _log;
    private readonly StageDirector _director = new();
    private readonly Control _through = new() { MouseFilter = MouseFilterEnum.Stop, ClipContents = true };
    private readonly StageOutside _outside = new();
    private readonly Panel _edge = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Button _play = new() { Text = "▶", TooltipText = "Play it on its stage from this line (F5), or from the start (Shift+F5)", FocusMode = FocusModeEnum.None };
    private readonly HSlider _time = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None, Step = 1, CustomMinimumSize = new Vector2(60, 0) };
    private readonly Label _clock = new() { HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(84, 0) };
    private readonly Button _swap = new() { FocusMode = FocusModeEnum.None }, _frameIt = new() { Text = "Frame", TooltipText = "Have all that the line's about in view from outside", FocusMode = FocusModeEnum.None },
        _shots = new() { Text = "Shots…", TooltipText = "Pick the line's shot from pictures of ones that fit it", FocusMode = FocusModeEnum.None };
    private readonly Label _says = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly OptionButton _stages = new() { FocusMode = FocusModeEnum.None, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "What starts it, and so which chunk it plays in and what its marks count from" };
    private readonly HBoxContainer _where = new();

    private PluginCatalog? _catalog;
    private EditorGame? _game;
    private Models? _models;
    private ScriptRecord? _script;
    private IReadOnlyList<StageStart> _starts = [];
    private IReadOnlyDictionary<RecordId, int> _checks = new Dictionary<RecordId, int>();
    private Settings _settings = new();
    private StageScreen? _screen;
    private StageScene? _standsOn, _making;
    private string? _key;
    private StageLook? _look;
    private int _frame;
    private (StageFilm Film, StageSpan Span, StageDiagram Diagram)? _drawn;
    private bool _isFilling, _isOutside = _wasOutside;

    public StagePane(UiScreen ui, Action<string> log)
    {
        (_ui, _log) = (ui, log);
        ClipContents = true;
        AddChild(_through);
        AddChild(_outside);
        _edge.AddThemeStyleboxOverride("panel", new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(0, 0, 0, 0.8f), BorderWidthBottom = 2, BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2 });
        AddChild(_edge);
        _through.AddChild(ui);
        ui.SetAnchorsPreset(LayoutPreset.FullRect);
        _through.GuiInput += e =>
        {
            if (_isOutside && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                Swap();
        };
        _outside.Wanted += Swap;
        _outside.KeyPressed += key => KeyPressed?.Invoke(key);
        _outside.Resized += ShowEmpty;
        var row = new HBoxContainer();
        foreach (var control in new Control[] { _play, _time, _clock, _shots, _frameIt, _swap })
            row.AddChild(control);
        Strip.AddChild(row);
        MakeChanges();
        Strip.AddChild(_changes);
        Strip.AddChild(_held);
        Strip.AddChild(_says);
        _where.AddChild(_stages);
        _startHere.Pressed += StartHere;
        _where.AddChild(_startHere);
        Strip.AddChild(_where);
        MakeEmpty();
        _play.Pressed += () =>
        {
            if (IsPlaying)
                Stop();
            else
                PlayWanted?.Invoke();
        };
        _frameIt.Pressed += _outside.Frame;
        _swap.Pressed += Swap;
        _shots.Pressed += PickShot;
        _time.ValueChanged += at =>
        {
            if (!_isFilling && !IsPlaying)
                ShowFrame((int)at, follows: false);
        };
        _stages.ItemSelected += PickStage;
        _director.Changed += () => Callable.From(Refresh).CallDeferred();
        Resized += Arrange;
        VisibilityChanged += OnSeen;
        ShowStaged();
    }

    public StagePane() : this(new UiScreen(), _ => { })
    {
    }

    /// <summary>What goes under the picture.</summary>
    public VBoxContainer Strip { get; } = new() { Visible = false };

    /// <summary>Whether it's a cut-scene's script, which has a stage to be on, or one that a cut-scene runs, which is on the cut-scene's.</summary>
    public bool IsCutScene => _script is { Mode: ScriptMode.Cutscene } || _starts.Count > 0;

    /// <summary>Whether there's a stage to see it on.</summary>
    public bool IsStaged { get; private set; }

    /// <summary>The chunk that it's on.</summary>
    public RecordId? On => _director.Start?.Stage;

    /// <summary>Whether what's shown is still being worked out, or drawn for the first time. Out of sight, nothing is.</summary>
    public bool IsWorking => IsStaged && !_isBehind && _key is not null && (_look is null or { IsWorking: true } || _making is not null || _screen is null && _look.Film is not null);

    /// <summary>The frame that's shown, whose page is what the box has.</summary>
    public StageFrame? Frame => (_run?.Film ?? _look?.Film) is { } film && _frame < film.Frames.Count ? film.Frames[_frame] : null;

    /// <summary>Another frame is shown, by the line or by hand.</summary>
    public event Action? Shown;

    /// <summary>Its stage has come or gone, so the picture is of another shape.</summary>
    public event Action? Staged;

    /// <summary>What's wrong with the script on its stage, by the node's key, was found out.</summary>
    public event Action<ILookup<string, string>>? Judged;

    public event Action? PlayWanted;

    /// <summary>A key that the view from outside has no use for.</summary>
    public event Action<InputEventKey>? KeyPressed;

    /// <summary>What to call an op of the script, for what's supposed, by its node's key.</summary>
    public Func<string, string?> Asks { get; set; } = _ => null;

    // ---- What it's of ------------------------------------------------------------------------------------------------------------

    /// <summary>Shows a script as it is now, or another, over the game as it is.</summary>
    /// <param name="checks">What a skill check comes to, for those that are fixed.</param>
    public void Follow(EditorState state, ScriptRecord? script, IReadOnlyDictionary<RecordId, int> checks)
    {
        var isOther = _script?.Id != script?.Id;
        var from = IsPlaying && !isOther ? _playing : null;
        if (IsPlaying)
            Stop();
        if (isOther)
        {
            (_look, _key) = (null, null);
            _settings = Settings.Load(DataPaths.Settings);
        }
        if (_models != state.Models)
            Unmake();
        (_catalog, _session, _game, _models, _script, _checks) = (state.Catalog, state.Session, state.Game, state.Models, script, checks);
        _spots = state.Spots;
        FindStarts();
        FillStages();
        FollowGame();
        if (from is not null)
            _ = BackgroundTask.Report(PlayAsync(from));
    }

    /// <summary>Whatever starts the script, with the spot that it's tried at.</summary>
    private void FindStarts()
    {
        if (_catalog is not { } catalog || _script is not { } script || _game is null)
        {
            _starts = [];
            return;
        }
        _starts = StageStart.Of(catalog, script.Id);
        // A conversation is on a stage only where a cut-scene runs it.
        if (script.Mode != ScriptMode.Cutscene)
            return;
        if (_spots[script.Id] is { } spot && ChunkPlace.Of(catalog.Plugins, spot.Chunk) is not null && !_starts.Any(s => s.Stage == spot.Chunk))
        {
            var tried = new StageStart(script.Id, new ScriptStart(), spot.Chunk, null);
            // One that was picked another day gives way to what has come to start it since.
            _starts = spot.IsFresh ? [tried, .. _starts] : [.. _starts, tried];
        }
        else if (_starts.Count == 0 && StageStart.Guess(catalog.Plugins, script, _session!.Touched.Where(t => t.Type == RecordTypes.Chunk)) is { } guess)
        {
            _starts = [guess];
        }
    }

    private StageSpots _spots = new(null);

    /// <summary>The game has other flags, another party, or a check is fixed: the scene may go another way.</summary>
    public void FollowGame(IReadOnlyDictionary<RecordId, int>? checks = null)
    {
        _checks = checks ?? _checks;
        var start = _starts.Count == 0 ? null : _starts[Math.Clamp(_stages.Selected, 0, _starts.Count - 1)];
        var wasStaged = IsStaged;
        IsStaged = start is not null;
        if (wasStaged != IsStaged)
        {
            ShowStaged();
            Staged?.Invoke();
        }
        // Out of sight it's left as it is till it's seen.
        if (!IsVisibleInTree())
        {
            _isBehind = true;
            return;
        }
        _isBehind = false;
        if (start is not null && _game is not null)
            _director.Follow(new StageGiven(_game.Plugins, _game.Game.Save() with { Plugins = [] }, new Dictionary<RecordId, int>(_checks), _settings.Movement), start);
        else
            _director.Follow(new StageGiven(PluginSet.Load([]), new HBHT.Plugins.Saves.SaveGame(), _checks), null);
        if (_key is { } key)
            Look(key);
    }

    private bool _isBehind;

    private void OnSeen()
    {
        if (IsVisibleInTree() && _isBehind)
            FollowGame();
    }

    private void FillStages()
    {
        var was = _stages.Selected >= 0 && _stages.Selected < _shownStarts.Count ? _shownStarts[_stages.Selected] : null;
        _shownStarts = _starts;
        _stages.Clear();
        foreach (var start in _starts)
        {
            _stages.AddItem($"{ChunkPlace.Of(_catalog!.Plugins, start.Stage)?.ToString() ?? start.Stage.ToString()}{(start.By is { } by ? $", as {MapEdits.NameOf(_catalog, by)} starts it" : _spots[_script!.Id] is not null ? ", at the spot you picked" : ", to try it there")}" +
                (start.Script != _script!.Id ? $" by {RecordNames.Of(_catalog, start.Script)}" : ""));
        }
        if (_starts.Count == 0)
            _stages.AddItem("It has no place yet");
        _stages.AddItem(_starts.Count == 0 ? "Pick a spot on the map…" : "Try it somewhere else on the map…");
        _stages.Select(was is not null && _starts.ToList().IndexOf(was) is var at and >= 0 ? at : 0);
        Strip.Visible = _game is not null && _script is not null;
        _where.Visible = IsCutScene;
        Say();
        ShowEmpty();
    }

    private IReadOnlyList<StageStart> _shownStarts = [];

    private void PickStage(long index)
    {
        if (index < _starts.Count)
        {
            FollowGame();
            return;
        }
        if (index < _stages.ItemCount - 1)
            return;
        _stages.Select(0);
        // Once the list has closed.
        Callable.From(PickSpot).CallDeferred();
    }

    // ---- The line that's shown -----------------------------------------------------------------------------------------------------

    /// <summary>Shows a line, by its node's key, at the moment that shows it best.</summary>
    public void Look(string key)
    {
        _key = key;
        // Out of sight, it's worked out once it's seen.
        if (!IsStaged || _isBehind || IsPlaying || _script is not { } script)
            return;
        var before = _look;
        _look = _director.Look(script.Id, key);
        // Till there's something, what was there stays, and it's said that it's old.
        if (_look is { Film: null, IsWorking: true } && before?.Film is not null)
            _look = before with { IsWorking = true };
        Make();
        if (_look.Film is { } film)
        {
            var span = _look.Span;
            if (_drawn is not { } drawn || drawn.Film != film || drawn.Span != span)
            {
                var plugins = _director.Given?.Plugins ?? _catalog!.Plugins;
                _drawn = (film, span, StageDiagram.Of(film, span, plugins, script, StageDirector.NodeOf(plugins, script.Id, key) ?? 0));
            }
            FillTime(span, span.Moment);
            // What was done by hand here leaves the view where it was.
            ShowFrame(span.Moment, follows: !_isOwn);
            SeeSet();
        }
        else
        {
            Shown?.Invoke();
        }
        Equip();
        Say();
    }

    private void FillTime(StageSpan span, int at)
    {
        _isFilling = true;
        (_time.MinValue, _time.MaxValue) = (span.First, Math.Max(span.Last, span.First + 1));
        _time.SetValueNoSignal(at);
        _time.Editable = span.Last > span.First;
        _isFilling = false;
    }

    private void ShowFrame(int at, bool follows)
    {
        if ((_run?.Film ?? _look?.Film) is not { } film || film.Frames.Count == 0)
            return;
        _frame = Math.Clamp(at, 0, film.Frames.Count - 1);
        if (_screen is not null)
        {
            _outside.Spot = SpotOn(film.Stage.Chunk.Id);
            _screen.Show(film, _frame);
            _outside.Show(_catalog!, film, _frame, _drawn is { } drawn && (drawn.Film == film || IsPlaying) ? drawn.Diagram : null, follows);
        }
        ShowEmpty();
        _clock.Text = IsPlaying ? $"{_frame / 60f:0.0} s" : $"{(_frame - _look!.Span.First) / 60f:0.0} of {(_look.Span.Last - _look.Span.First) / 60f:0.0} s";
        Shown?.Invoke();
    }

    /// <summary>There's more to see than there was.</summary>
    private void Refresh()
    {
        if (!IsInstanceValid(this) || !IsInsideTree())
            return;
        if (_key is { } key && !IsPlaying && (_look is null or { IsWorking: true } or { Film: null } || _screen is null))
            Look(key);
        Make();
        Judge();
    }

    private void Judge()
    {
        if (_script is not { } script || _director.Start is not { } start || _director.Given is not { } given || _catalog is not { } catalog)
            return;
        // Those of a script that others run count from what they do.
        var films = _director.Films;
        var marks = start.Script == script.Id ? start.Start.Marks : films.SelectMany(f => f.Events.ToList()).Where(e => e.Script == script.Id).Select(e => (int?)e.Marks).FirstOrDefault();
        if (marks is not { } from || StageStart.Read(given.Plugins, script.Id) is not { } read)
            return;
        var place = ChunkPlace.Of(catalog.Plugins, start.Stage)?.ToString() ?? start.Stage.ToString();
        var notes = StageNote.Of(given.Plugins, read, start.Stage, from, films).Where(n => read.NodeAt(n.Node) is not null).ToList();
        _missingAt = notes.Where(n => n is { Fault: StageFault.NoMark, Mark: not null }).ToLookup(n => StageDirector.KeyOf(read.NodeAt(n.Node)!), n => n.Mark!.Value);
        _notes = notes.ToLookup(n => StageDirector.KeyOf(read.NodeAt(n.Node)!), n => n.Words(catalog, place));
        Judged?.Invoke(_notes);
        ShowChanges();
        Say();
    }

    private ILookup<string, string> _notes = Enumerable.Empty<string>().ToLookup(n => n);

    private void Say()
    {
        var (text, colour) = ("", ScriptCards.Dim);
        if (!IsStaged)
            // What a scene with no place is to do is said over the picture.
            text = _script is { Mode: ScriptMode.Conversation } ? "A conversation has no stage: people talk where they are." : "";
        else if (IsPlaying)
            text = _run is null ? "Getting to the line…" : "Playing. Space goes on, 1 to 9 take a choice, Escape stops.";
        else if (_look is { Why: { } why })
            (text, colour) = (why, ScriptCards.Asks);
        else if (_look is { Film: null } || _screen is null)
            text = "Working it out…";
        else if (_look is { IsWorking: true })
            text = "Working out what's changed…";
        else if (_key is { } key && _notes[key].Any())
            (text, colour) = (string.Join(". ", _notes[key]) + ".", ScriptCards.Wrong);
        else if (_look is { Film: { } fallen, Span.Moment: var moment } && fallen.Misplaced.ToList().Where(m => m.Falls && m.First <= moment && m.Actor < fallen.Frames[moment].Bodies.Length).Select(m => (StageMisplaced?)m).FirstOrDefault() is { } gone)
            // Whoever fell at a line before isn't to be seen, and it's asked why.
            (text, colour) = ($"{RecordNames.Of(_catalog!, fallen.Actors[gone.Actor].Entity)} has fallen out of the world by now: there's no ground {(gone.By.ComesIn ? "under" : "on the way to")} mark {gone.By.Mark - gone.By.Marks & 0xFFFF}.", ScriptCards.Wrong);
        else if (_look is { Film: { } film, Span: var span } && film.SupposedBy(span) is { Count: > 0 } all)
        {
            var plugins = _director.Given!.Plugins;
            var supposed = all.Select(s => StageStart.Read(plugins, s.Script)?.NodeAt(s.Node) is { } node && s.Script == _script!.Id ? Supposed(node, s.Value) : null)
                .Select(s => s ?? "a test in another script of the scene goes another way").Distinct().ToList();
            (text, colour) = ($"To come here it's supposed that {string.Join(", and that ", supposed.Take(3))}{(supposed.Count > 3 ? $", and {supposed.Count - 3} more" : "")}.", ScriptCards.Asks);
        }
        else if (_look is { Span.Track: { } track })
            text = $"On the side track “{track}”, beside what the player reads.";
        _says.Text = text;
        _says.Visible = text.Length > 0;
        (_says.TooltipText, _says.MouseFilter) = IsStaged || text.Length == 0 ? ("", MouseFilterEnum.Ignore) : (NoStage, MouseFilterEnum.Stop);
        _says.AddThemeColorOverride("font_color", colour);

        string? Supposed(ScriptNode node, int value) => Asks(StageDirector.KeyOf(node)) is not { } asks ? null : node.Effect is ScriptOp.ScriptCall { StopWhen: ScriptOp.Check stop } ? stop.Holds(value) ? asks : $"it isn't so that {asks}" : node.Kind == ScriptNodeKind.Case ? $"{asks} comes to {value}" : value == 1 ? asks : $"it isn't so that {asks}";
    }

    // ---- The two views ---------------------------------------------------------------------------------------------------------------

    /// <summary>Stands the views on the stage as it is. Its scenery is made on another thread, and what's there stays till then.</summary>
    private void Make()
    {
        if (!IsStaged || _director.Scene is not { } scene || scene == _standsOn || scene == _making || _models is not { } models)
            return;
        _making = scene;
        var range = RangeOf(_settings);
        var plugins = scene.Given.Plugins;
        var shadow = plugins.FindAsset(RecordId.Hex(RecordTypes.Texture, 0x0003), "png") is { } png ? Png.Texture(png) : null;
        var particles = new ParticlesView(plugins, new ParticleHead());
        _ = BackgroundTask.Report(MakeAsync());

        async Task MakeAsync()
        {
            StageWorld? inside = null, outside = null;
            try
            {
                await Task.Run(() =>
                {
                    inside = new StageWorld(plugins, models, scene, shadow, false, range, particles);
                    outside = new StageWorld(plugins, models, scene, shadow, true, range);
                });
            }
            finally
            {
                if (outside is null)
                    inside?.Free();
            }
            // Another may be wanted by now, or no one's there to see it.
            if (!IsInstanceValid(this) || _making != scene)
            {
                inside!.Free();
                outside!.Free();
                return;
            }
            (_making, _standsOn) = (null, scene);
            _screen?.QueueFree();
            _screen = new StageScreen(plugins, scene, inside!);
            _screen.SetAnchorsPreset(LayoutPreset.FullRect);
            _through.AddChild(_screen);
            _through.MoveChild(_screen, 0);
            _outside.Stand(scene, outside!);
            ShowStaged();
            if (_key is { } key && !IsPlaying)
                Look(key);
        }
    }

    private static ObjectDistance RangeOf(Settings settings) => new(settings.ObjectDistance == 0 ? 1 : settings.ObjectDistance, settings.NearestDetail);

    private void Unmake()
    {
        (_making, _standsOn) = (null, null);
        _screen?.QueueFree();
        _screen = null;
    }

    private void Swap()
    {
        _wasOutside = _isOutside = !_isOutside;
        Arrange();
    }

    /// <summary>Has the view from outside the large one, or not.</summary>
    public void SetOutside(bool isOutside)
    {
        if (_isOutside != isOutside)
            Swap();
    }

    /// <summary>Has one of the views have the whole window to itself, for a picture of it.</summary>
    public void FillWindow(bool isOutside)
    {
        (TopLevel, ZIndex, _isAlone) = (true, 100, true);
        _isOutside = isOutside;
        (Position, Size) = (Vector2.Zero, GetViewportRect().Size);
        Arrange();
        if (_key is { } key)
            Look(key);
    }

    private bool _isAlone;

    /// <summary>Which is large, the other way about.</summary>
    public void Turn() => Swap();

    private void ShowStaged()
    {
        foreach (var control in new Control[] { _play, _time, _clock, _shots, _swap, _frameIt })
            control.Visible = IsStaged;
        // The box is over the scene, or over a plain colour with none.
        _ui.Backdrop = IsStaged ? Colors.Transparent : Plain;
        Arrange();
        ShowEmpty();
        Say();
    }

    private void Arrange()
    {
        var (big, small) = _isOutside && IsStaged ? ((Control)_outside, (Control)_through) : (_through, _outside);
        (big.Position, big.Size) = (Vector2.Zero, Size);
        // At the top, as the box is along the bottom.
        var size = (Size * Small).Round();
        (small.Position, small.Size) = (new Vector2(Size.X - size.X - 6, 6), size);
        (_edge.Position, _edge.Size) = (small.Position - Vector2.One, size + new Vector2(2, 2));
        small.Visible = _edge.Visible = IsStaged && !_isAlone;
        big.Visible = true;
        MoveChild(small, 1);
        MoveChild(_edge, 2);
        _outside.IsSmall = !_isOutside;
        _through.MouseDefaultCursorShape = _isOutside ? CursorShape.PointingHand : CursorShape.Arrow;
        (_swap.Text, _swap.TooltipText) = _isOutside ? ("Its camera", "What the player sees, large (F6)") : ("From outside", "The stage from outside, large, to fly round (F6)");
        _frameIt.Visible = _isOutside && IsStaged;
        ShowChanges();
        ShowEmpty();
    }

    // ---- Playing it --------------------------------------------------------------------------------------------------------------------

    private StageRun? _run;
    private string? _playing;
    private bool _isPlaying;
    private double _ticks;
    private bool[]? _flags;
    private int _problems, _events;
    private int _playId;

    /// <summary>Whether it's being played, or got to where that's to begin.</summary>
    public bool IsPlaying => _isPlaying;

    /// <summary>The scene that's played, once it's there.</summary>
    public StageRun? Run => _run;

    /// <summary>It's come to a node of the script, by its key, or null once it's over.</summary>
    public event Action<string?>? CameTo;

    /// <summary>Plays it from a line, as the player would come to it, or from the start.</summary>
    public void Play(string? from)
    {
        if (IsStaged && _director.Given is not null)
            _ = BackgroundTask.Report(PlayAsync(from));
    }

    private async Task PlayAsync(string? from)
    {
        Stop();
        var id = ++_playId;
        (_isPlaying, _playing, _play.Text, _time.Editable) = (true, from, "■", false);
        Equip();
        Say();
        // A line that hasn't been worked out is, first.
        StageLook? look = null;
        while (from is not null && _script is { } script && (look = _director.Look(script.Id, from)).IsWorking)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (id != _playId || !IsInstanceValid(this))
                return;
        }
        if (_director.Given is not { } given || _director.Start is not { } start || from is not null && look?.Film is null)
        {
            Stop();
            return;
        }
        var run = await Task.Run(() => look?.Film is { } film ? StageDirector.Again(given, film, look.Span.First) : new StageRun(given, start, StageRoute.Natural) { IsPlayed = true });
        if (id != _playId || !IsInstanceValid(this))
            return;
        (_run, _ticks, _problems, _events) = (run, 0, run.Film.Problems.Count, run.Film.Events.Count);
        _flags = [.. Enumerable.Range(0, run.Game.Flags.Count).Select(run.Game.Flags.Peek)];
        if (run.Film.Frames.Count == 0)
            run.Step();
        Say();
        ShowPlayed();
    }

    public void Stop()
    {
        if (!_isPlaying)
            return;
        _playId++;
        (_isPlaying, _run, _playing, _play.Text) = (false, null, null, "▶");
        CameTo?.Invoke(null);
        if (_key is { } key)
            Look(key);
        Say();
    }

    /// <summary>The player's A, or a choice by its place.</summary>
    public void Press(int? choice = null)
    {
        if (_run is not { } run)
            return;
        if (choice is { } at)
            run.Choose(at);
        else
            run.Press(MenuAction.Accept);
    }

    public override void _Process(double delta)
    {
        if (_run is not { } run || !IsVisibleInTree())
            return;
        _ticks = Math.Min(_ticks + delta * 60, 6);
        if (_ticks < 1)
            return;
        for (; _ticks >= 1 && !run.IsOver; _ticks--)
        {
            run.Step();
            _screen?.Step();
        }
        ShowPlayed();
        if (!run.IsOver)
            return;
        _log("It's over");
        Stop();
    }

    private void ShowPlayed()
    {
        var run = _run!;
        var film = run.Film;
        for (; _events < film.Events.Count; _events++)
        {
            if (film.Events[_events] is not { Track: null, Kind: StageEventKind.Came or StageEventKind.Chosen } e)
                continue;
            // In one that it runs, it's still at the line that does.
            if (e.Script == _script?.Id && _script.NodeAt(e.Node) is { } node)
            {
                _playing = StageDirector.KeyOf(node);
                CameTo?.Invoke(_playing);
            }
            Tell(run);
        }
        for (; _problems < film.Problems.Count; _problems++)
            _log(film.Problems[_problems].What);
        // The line's own ways are drawn as they come.
        var last = film.Frames.Count - 1;
        if (_script is { } script && film.At(last) is { } at && film.Find(at.Script, at.Node) is { } span)
        {
            if (_drawn is not { } drawn || drawn.Film != film || drawn.Span.First != span.First || last % 15 == 0)
                _drawn = (film, span, StageDiagram.Of(film, span with { Last = last }, run.Game.Plugins, script, at.Script == script.Id ? at.Node : -1));
            _isFilling = true;
            (_time.MinValue, _time.MaxValue) = (0, Math.Max(_look?.Film?.Frames.Count ?? 0, last + 1));
            _time.SetValueNoSignal(last);
            _isFilling = false;
        }
        ShowFrame(last, follows: true);
    }

    /// <summary>Says which flags it has set since it was last asked.</summary>
    private void Tell(StageRun run)
    {
        var flags = run.Game.Flags;
        for (var i = 2; i < flags.Count; i++)
        {
            if (flags.IsDerived(i) || flags.Peek(i) == _flags![i])
                continue;
            _flags[i] = flags.Peek(i);
            _log($"{(_flags[i] ? "Set" : "Cleared")}: {RecordNames.Of(_catalog!, flags.Id(i))}");
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete)
            _director.Dispose();
    }
}
