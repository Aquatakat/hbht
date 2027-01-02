using HBHT.Core.Movement;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Changing the scene on its stage (docs/systems/editor.md#changing-it-there): the camera set from the view, what's dragged there, and a mark that's missing made. What each does is StageEdits'.
public partial class StagePane
{
    private readonly HBoxContainer _changes = new();
    private readonly Button _use = new() { Text = "Use this view", TooltipText = "Have the line's camera be where you're looking from (F4). It's aimed at whoever is in the middle, and otherwise at the spot, as it is with Shift", FocusMode = FocusModeEnum.None };
    // A line each, whatever they say, so that nothing under them moves as the view does.
    private readonly Label _aim = new() { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, ClipText = true, MouseFilter = MouseFilterEnum.Stop };
    private readonly Label _held = new() { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, ClipText = true, MouseFilter = MouseFilterEnum.Stop };
    private readonly Button _makeIt = new() { FocusMode = FocusModeEnum.None };
    private ModSession? _session;
    private MapGround? _ground;
    private int? _missing;
    // The shot that was set last, to be seen once the scene has been played with it.
    private (string Key, ShotWay Way, Vector3 Eye, Vector3 At)? _set;
    private bool _isOwn;

    /// <summary>The view from outside, for a script that drives the editor.</summary>
    internal StageOutside Outside => _outside;

    /// <summary>What changes the scene on the stage that it's shown on, or null while there's none.</summary>
    internal StageEdits? Edits => _session is { } session && _script is { } script && _look is { Film: { } film, Span: var span }
        ? new StageEdits(session, script.Id, film.Stage.Chunk.Id, span.Marks) : null;

    /// <summary>Something to say along the bottom of the window.</summary>
    public event Action<string>? Said;

    /// <summary>Makes an edit as the page makes its own, and says why where it's refused. Whether it was made.</summary>
    public Func<Action, bool> Does { get; set; } = act =>
    {
        act();
        return true;
    };

    private void MakeChanges()
    {
        _changes.AddChild(_use);
        _changes.AddChild(_aim);
        _changes.AddChild(_makeIt);
        _aim.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _outside.Told += (aim, held, colour) =>
        {
            (_aim.Text, _aim.TooltipText, _held.Text, _held.TooltipText) = (aim, aim, held, held);
            _held.AddThemeColorOverride("font_color", colour ?? ScriptCards.Dim);
        };
        _use.Pressed += () => UseView(Input.IsKeyPressed(Key.Shift));
        _makeIt.Pressed += MakeMissing;
        _outside.Ground = () =>
        {
            if (_catalog is not { } catalog || _look?.Film is not { Stage: var stage })
                return null;
            if (_ground?.Set.Id != stage.Set.Id)
                _ground = new MapGround(catalog.Plugins, stage.Set);
            _ground.Follow(catalog.Plugins);
            _ground.AddAbout(stage.Origin + new System.Numerics.Vector3(stage.Set.CellSize, 0, stage.Set.CellSize) / 2);
            return _ground;
        };
        _outside.Moved += (held, to) => _ = BackgroundTask.Report(MoveAsync(held, to));
        _outside.Said += text => Said?.Invoke(text);
    }

    /// <summary>Has the view from outside do what it can to the line that's shown, or nothing while that's being worked out.</summary>
    private void Equip()
    {
        StageHandles? tools = null;
        if (!IsPlaying && _drawn is { } drawn && _look is { IsWorking: false, Film: { } film } && drawn.Film == film && _session is { } session && _script is { } script && _key is { } key)
        {
            tools = _outside.Tools is { } now && now.Film == film && now.Key == key ? now : new StageHandles(session, script, key, film, _look.Span, drawn.Diagram);
            _outside.WhyNot = tools.Edits.WhyNot;
        }
        _outside.Tools = tools;
        ShowChanges();
    }

    private void ShowChanges()
    {
        var missing = _key is { } key ? _missingAt[key].Select(m => (int?)m).FirstOrDefault() : null;
        _missing = IsPlaying ? null : missing;
        _makeIt.Visible = IsStaged && _missing is not null;
        _makeIt.Text = _isOutside ? $"Make mark {_missing} here" : $"Make mark {_missing}…";
        _makeIt.TooltipText = "Where you're looking from outside: at what's in the middle, or for a camera, where you're looking from";
        _use.Visible = IsStaged && _isOutside && !IsPlaying;
        _aim.Visible = _held.Visible = _use.Visible;
        _changes.Visible = _use.Visible || _makeIt.Visible;
    }

    private ILookup<string, int> _missingAt = Enumerable.Empty<string>().ToLookup(n => n, _ => 0);

    /// <summary>What can be done to the line, or null with why not said.</summary>
    private StageHandles? Tools()
    {
        if (IsPlaying)
            Said?.Invoke("It's playing: Escape stops it.");
        else if (_outside.Tools is not { } tools)
            Said?.Invoke(_look is { Why: { } why } ? why : "It's still being worked out.");
        else if (_outside.WhyNot is { } not)
            Said?.Invoke(not);
        else
            return tools;
        return null;
    }

    /// <summary>Has the line's camera be the view from outside.</summary>
    /// <param name="spot">Whether it's aimed at the spot, whoever is there.</param>
    public void UseView(bool spot)
    {
        if (!IsStaged)
            return;
        if (!_isOutside)
        {
            Swap();
            Said?.Invoke("Fly to where the camera's to be, and then F4 uses the view.");
            return;
        }
        _outside.FinishNudging();
        if (Tools() is { } tools)
            _ = BackgroundTask.Report(UseAsync(tools, _outside.Aim(spot), _outside.Camera.GlobalPosition));
    }

    private async Task UseAsync(StageHandles tools, ShotAim aim, Vector3 eye)
    {
        if (await SharedAsync(tools.Edits.ShotOthers(tools.Plan, aim, eye.ToNumerics(), _outside.HasGround), hasOwn: true, isCamera: true) is not { } shared)
            return;
        StageDone? done = null;
        var plan = tools.Plan;
        if (Do(() => done = tools.Edits.SetCamera(plan, eye.ToNumerics(), aim, shared), (tools.Key, plan.Way, eye, aim.At.ToGodot())))
            Say($"The camera is set{(plan.Way == ShotWay.Round ? "" : $", {_outside.Says(aim)}")}", done!);
    }

    /// <summary>Offers the shots that the line could have, as pictures, and gives it the one that's picked.</summary>
    public void PickShot()
    {
        if (!IsStaged)
        {
            Said?.Invoke(_script is { Mode: ScriptMode.Conversation } ? "A conversation has no stage: people talk where they are, and the game frames them." : "The scene needs a place first: pick a spot on the map.");
            return;
        }
        if (_standsOn is not { } scene || Tools() is not { } tools)
        {
            if (_standsOn is null)
                Said?.Invoke("It's still being worked out.");
            return;
        }
        var (film, span, script) = (tools.Film, _look!.Span, _script!);
        var node = script.NodeAt(StageDirector.NodeOf(_catalog!.Plugins, script.Id, tools.Key) ?? -1);
        var speaker = node?.Speaker is { } named ? film.CastAt(script.Id, node.Index)?.At(named) ?? named : (RecordId?)null;
        var form = new ScriptForm(_session!, script.Id);
        // What a choice shows is its menu's, and a move that's still going is the step's that began it.
        var on = tools.Plan.Line == tools.Key ? "" : $", on {form.Says(tools.Plan.Line)}, which has the camera here";
        // The 180° line is set where the shot is, and holds at it as the film comes there.
        var at = script.NodeAt(StageDirector.NodeOf(_catalog.Plugins, script.Id, tools.Plan.Line) ?? -1)?.Index ?? -1;
        var of = film.Find(script.Id, at) ?? span;
        var before = StageSides.At(_catalog.Plugins, film, of, script.Id, at, hasOwn: false);
        var asked = new ShotsAsked(form.Says(tools.Key), _catalog, _models!, RangeOf(_settings), scene, film, span, tools.Targets, speaker)
        {
            Sides = StageSides.At(_catalog.Plugins, film, of, script.Id, at),
            Before = before,
            SaysWhere = s => s.Script != script.Id ? $"a line of {RecordNames.Of(_catalog, s.Script)}" : s.Node == at ? "this line" : form.Says(StageDirector.KeyOf(script.NodeAt(s.Node)!)),
            // Where it's what would hold anyway, the line needn't say so.
            SetSides = two => Do(() => form.SetLineOfAction(tools.Plan.Line, two is var (left, right) ? left.Entity == before?.Left && right.Entity == before.Right ? null : new LineOfAction(Name(left), Name(right))
                : before is null ? null : new LineOfAction(Off: true))),
        };
        // As the script calls them, so that it's still whoever has that place in the party.
        static RecordId Name(StagePerson who) => who.Aim?.Who ?? who.Entity;
        new ShotGallery(asked, shot =>
        {
            StageDone? done = null;
            if (Do(() => done = tools.Edits.SetShot(tools.Plan, shot.Eye, shot.Aim, shot.Motion), (tools.Key, shot.Motion is null ? ShotWay.Cut : ShotWay.Round, (shot.Motion?.Eye ?? shot.Eye).ToGodot(), shot.Aim.At.ToGodot())))
                Say($"The shot is set{on}", done!);
        }).Ask(GetWindow());
    }

    private async Task MoveAsync(StageHandle held, System.Numerics.Vector3 to)
    {
        if (_outside.Tools is not { } tools)
        {
            _outside.PutBack();
            return;
        }
        var shared = await SharedAsync(tools.Others(held, to, _outside.HasGround), held.Mine.Count > 0, held.Mine.Count > 0 && held.Mine.All(u => u.Use.Who is null));
        StageDone? done = null;
        if (shared is not { } how || !Do(() => done = tools.Edits.MoveMark(held.Mark, to, held.Mine, how, $"Move {held.Name} in {RecordNames.Of(_catalog!, _script!.Id)}")))
        {
            _outside.PutBack();
            return;
        }
        if (held.Actor is null && done!.Made is [var made])
            _outside.PickMark(made);
        Say($"{held.Name} is moved", done!);
    }

    private void MakeMissing()
    {
        if (_missing is not { } mark || _script is not { } script)
            return;
        if (!_isOutside)
        {
            Swap();
            Said?.Invoke($"Look at where mark {mark} is to be, and then make it there.");
            return;
        }
        if (Tools() is not { } tools)
            return;
        // A camera is where it's seen from, and anything else is what's looked at.
        var isCamera = StageMarks.Of(script).FirstOrDefault(m => m.Mark == mark && StageDirector.KeyOf(script.NodeAt(m.Node)!) == tools.Key).Use == MarkUse.Camera;
        var isAim = StageMarks.Of(script).Any(m => m.Mark == mark && m.Use is MarkUse.Aim && StageDirector.KeyOf(script.NodeAt(m.Node)!) == tools.Key);
        var at = isCamera ? _outside.Camera.GlobalPosition : isAim ? _outside.Aim(spot: true).At.ToGodot() : _outside.Middle;
        if (at is not { } there)
        {
            Said?.Invoke("There's nothing in the middle of the view to make it on.");
            return;
        }
        StageDone? done = null;
        if (Do(() => done = tools.Edits.MakeMark(mark, there.ToNumerics())))
            Said?.Invoke($"Mark {mark} is there now.{(Elsewhere(done!) is { } more ? $" {more}" : "")} Ctrl+Z takes it out again.");
    }

    /// <summary>Asks what's to be done with a mark that others use. Null where it's to be left as it is.</summary>
    /// <param name="others">Who does, in words, or null for no one, and it isn't asked.</param>
    /// <param name="hasOwn">Whether the line can have one of its own, and <paramref name="isCamera"/> whether that's for its camera alone.</param>
    private async Task<SharedMark?> SharedAsync(string? others, bool hasOwn, bool isCamera = false)
    {
        if (others is null)
            return SharedMark.Ask;
        const string All = "Move it for all of them", Leave = "Leave it";
        var own = isCamera ? "Give the camera its own mark" : "One of its own for this line";
        var answer = await ModDialogs.Ask(GetWindow(), "Others use that mark", $"{others} {(hasOwn ? isCamera ? "With a mark of its own for the camera, the rest stays as it is." : "This line can have one of its own, and the rest stay as they are." : "Moving it moves it for all of them.")}", hasOwn ? [own, All, Leave] : [All, Leave]);
        return answer == All ? SharedMark.Move : answer == own ? SharedMark.New : null;
    }

    private bool Do(Action act, (string, ShotWay, Vector3, Vector3)? set = null)
    {
        (_isOwn, _set) = (true, set);
        var isDone = Does(act);
        if (!isDone)
            (_isOwn, _set) = (false, null);
        return isDone;
    }

    private void Say(string what, StageDone done) =>
        Said?.Invoke($"{what}{(done.Words.Length > 0 ? $", by {done.Words}" : "")}.{(Elsewhere(done) is { } more ? $" {more}" : "")} Ctrl+Z takes it back.");

    /// <summary>What to do about its other stages, each of which has marks of its own, or null for nothing.</summary>
    private string? Elsewhere(StageDone done) => _elsewhere = done.SaysWithout(_session!.Plugins) is { } says ? $"{says}: pick that stage under the picture, and make {(done.Made.Count == 1 ? "it" : "them")} there." : null;

    private string? _elsewhere;

    /// <summary>The scene has been played with the shot that was set: the view is it, to the last hair, or something else in the line has the camera by the time it's shown, which is said.</summary>
    private void SeeSet()
    {
        if (_look is not { IsWorking: false } look)
            return;
        _isOwn = false;
        if (_set is not var (key, way, eye, at) || key != _key)
            return;
        _set = null;
        if (look.Film is not { } film)
            return;
        // One that goes round is there as it begins.
        if (way == ShotWay.Round)
            ShowFrame(look.Span.First, follows: false);
        if (Frame is not { } frame)
            return;
        // It looks at what it goes round, whatever the view was of.
        var isIt = frame.Eye.ToGodot().DistanceTo(eye) < 0.3f && (way == ShotWay.Round || (frame.Aim - frame.Eye).ToGodot().Normalized().Dot((at - eye).Normalized()) > 0.99f);
        if (isIt)
            _outside.LookFrom(frame.Eye.ToGodot(), frame.Aim.ToGodot());
        else
            Said?.Invoke($"The camera is set, and something else has it by the time the line is shown: a later part of the line, a side track, or a choice that sets it as it's offered.{(_elsewhere is { } more ? $" {more}" : "")}");
    }
}
