using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Where a cinematic is put together (docs/systems/editor.md#a-cinematics-timeline): the game's own picture of it at the playhead, its shots, captions and fades under that along the clock with its music, and the fields of what's
/// chosen beside them. What it knows of time and what each gesture does are <see cref="CinematicTimeline"/>'s, <see cref="CinematicLanes"/>'s and <see cref="CinematicEdits"/>'s.
/// </summary>
public sealed partial class TimelineView : VBoxContainer
{
    // Narrower than this, the fields are under the timeline. Then how wide they are at least, and how tall.
    private const float Narrow = 760, FieldsWide = 300, FieldsHigh = 170, NamesWide = 62;

    private static readonly Color Dim = new(1, 1, 1, 0.6f), Wrong = new(1, 0.6f, 0.5f);

    private readonly RecordTab _tab;
    private readonly SplitContainer _all = new() { Vertical = true, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly HSplitContainer _top = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Control _stage = new() { ClipContents = true, CustomMinimumSize = new Vector2(160, 120), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Label _waits = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly VBoxContainer _under = new();
    private readonly HFlowContainer _bar = new();
    private readonly HFlowContainer _lacks = new();
    private readonly HBoxContainer _lanes = new();
    private readonly Control _names = new() { CustomMinimumSize = new Vector2(NamesWide, 0), MouseFilter = MouseFilterEnum.Ignore };
    private readonly TimelineCanvas _canvas = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly HScrollBar _scroll = new() { Step = 0 };
    private readonly Label _clock = new() { CustomMinimumSize = new Vector2(250, 0), VerticalAlignment = VerticalAlignment.Center }, _says = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Stop };
    private readonly FormView _fields;
    private readonly Button _play, _addShot, _addCaption, _addFade, _sound, _addDissolve, _copy, _takeOut, _makeFlag, _firstShot;
    private readonly List<Button> _edits = [];

    private CinematicEdits? _of;
    private CinematicTimeline? _timeline;
    private (System.Text.Json.Nodes.JsonObject? Json, PluginCatalog Catalog, SessionCheck Check) _shown;
    private string _leader = "";
    private int _tick;
    private bool _isFilling, _isDoing;

    public TimelineView(RecordTab tab)
    {
        _tab = tab;
        // What one of a cast is called is over their fields.
        _fields = new FormView { CustomMinimumSize = new Vector2(200, 80), Without = field => field.Name == "key" && field.Path.Parent?.Parent?.Text == "cast" && _of?.WhyNot is null };
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        AddThemeConstantOverride("separation", 4);
        _waits.SetAnchorsPreset(LayoutPreset.FullRect);
        var black = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        black.SetAnchorsPreset(LayoutPreset.FullRect);
        _stage.AddChild(black);
        _pane.SetAnchorsPreset(LayoutPreset.FullRect);
        _stage.AddChild(_pane);
        _stage.AddChild(_waits);
        _top.AddChild(_stage);
        _all.AddChild(_top);
        _all.AddChild(_under);
        AddChild(_lacks);
        AddChild(_all);

        IconButton(Icons.ShotBack, "To where the shot starts, or the one before (Page Up)", () => GoToShot(-1));
        IconButton(Icons.TickBack, "Back a tick (Left; ten with Shift)", () => Step(-1));
        _play = IconButton(Icons.Play, "Play from the playhead, or hold it (Space)", TurnPlay);
        IconButton(Icons.TickOn, "On a tick (Right; ten with Shift)", () => Step(1));
        IconButton(Icons.ShotOn, "To where the next shot starts (Page Down)", () => GoToShot(1));
        _bar.AddChild(_clock);
        _addShot = Edits("+ Shot", "Put in a shot, a new one or one there is, after the one at the playhead (Insert)", () => PickShot());
        _addCaption = Edits("+ Caption", "Write a caption at the playhead (C)", WriteNew);
        _addFade = Edits("+ Fade", "Put a fade at the playhead (F)", () => OfferFades(_addFade!));
        _sound = Edits("+ Sound", "Put in a sound at the playhead, from a list that plays each (X)", PickSound);
        _addDissolve = Edits("Dissolve", "Have the shot that's chosen, or the one that starts nearest the playhead, dissolve in from the one before it, or cut in again (D)", TurnDissolve);
        _copy = Edits("Copy", "Put a copy of the shot after it (Ctrl+D)", CopyShot);
        _takeOut = Edits("Take out", "Take out what's chosen (Delete)", TakeOut);
        var snap = new Button { Icon = Icons.Snap, ToggleMode = true, ButtonPressed = true, TooltipText = "Have what's dragged go to the playhead and to what's near it (S; Alt turns it about while it's held)", FocusMode = FocusModeEnum.None };
        snap.Toggled += on => _canvas.Snaps = on;
        _snap = snap;
        _bar.AddChild(snap);
        var sound = new Button { Icon = Icons.Sound, ToggleMode = true, ButtonPressed = true, TooltipText = "Hear its music and its sounds as it's played", FocusMode = FocusModeEnum.None };
        sound.Toggled += on =>
        {
            _isHeard = on;
            Hear();
        };
        _bar.AddChild(sound);
        IconButton(Icons.Far, "Further off (-, or Ctrl with the wheel)", () => Zoom(0.7));
        IconButton(Icons.All, "All of it (Ctrl+0)", Fit);
        IconButton(Icons.Near, "Nearer (+, or Ctrl with the wheel)", () => Zoom(1.4));

        _lacks.AddChild(_lacking = new Label { Modulate = new Color(1, 0.85f, 0.6f) });
        _lacks.AddChild(_makeFlag = new Button { Text = "Make its flag", TooltipText = "Makes a flag that's set once the cinematic has been seen, which is how the story and the Theatre know, and has the cinematic set it.", FocusMode = FocusModeEnum.None });
        _lacks.AddChild(_firstShot = new Button { Text = "Pick its first shot…", FocusMode = FocusModeEnum.None });
        _makeFlag.Pressed += () => Do(() =>
        {
            _of!.MakeFlag();
            return _canvas.Here;
        });
        _firstShot.Pressed += () => PickShot(under: _firstShot);

        _picks = new RecordPicks(() => new RecordForm(_of!.Session, _of.Cinematic), _ => null, text => _tab.Say(text));
        _names.Draw += DrawNames;
        _lanes.AddThemeConstantOverride("separation", 0);
        _lanes.AddChild(_names);
        _lanes.AddChild(_canvas);
        _lanes.SizeFlagsVertical = SizeFlags.ExpandFill;
        MakeCamera();
        MakeCast();
        MakeAir();
        foreach (var control in new Control[] { _cameraBar, _plan, _sharedBar, _bar, _lanes, _scroll, _says })
            _under.AddChild(control);
        ListenToCanvas();

        _fields.Opened += id => _tab.Open(id);
        _fields.OpenedAt += (file, function) => _tab.OpenAt(file, function);
        _fields.ModWanted += isNew => _tab.Press(isNew ? ModBar.Command.New : ModBar.Command.Open);
        _fields.UndoPressed += undo => _tab.PressUndo(undo);
        _fields.Said += text => _tab.Say(text);
        _fields.Done += () => Callable.From(() => _canvas.GrabFocus()).CallDeferred();
        _side.AddChild(_which);
        _side.AddChild(_fields);
        _top.AddChild(_side);
        Resized += Arrange;
        // Their buttons take another line, or one less, as someone's chosen.
        foreach (var bar in new Control[] { _cameraBar, _bar, _sharedBar })
            bar.MinimumSizeChanged += () => Callable.From(() =>
            {
                if (IsInstanceValid(this) && _canvas.Lanes.Timeline is not null)
                    KeepInSight();
            }).CallDeferred();
        SetProcess(false);
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
                Hold();
        };
    }

    public TimelineView() : this(null!)
    {
    }

    private readonly RecordPicks _picks;
    private readonly Button _snap;
    private readonly Label _lacking;

    private Button IconButton(Texture2D icon, string tooltip, Action act)
    {
        var button = new Button { Icon = icon, TooltipText = tooltip, FocusMode = FocusModeEnum.None };
        button.Pressed += () => Press(act);
        _bar.AddChild(button);
        return button;
    }

    /// <summary>The keys are the timeline's once any of its buttons has been pressed.</summary>
    private void Press(Action act)
    {
        _canvas.GrabFocus();
        act();
    }

    private Button Edits(string text, string tooltip, Action act)
    {
        var button = new Button { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None };
        button.Pressed += () => Press(act);
        _bar.AddChild(button);
        _edits.Add(button);
        return button;
    }

    /// <summary>The fields beside the picture where there's room, and else under the timeline.</summary>
    private void Arrange()
    {
        var isNarrow = Size.X < Narrow;
        Node to = isNarrow ? _all : _top;
        if (_side.GetParent() != to)
        {
            _fields.CommitTyping();
            _side.GetParent().RemoveChild(_side);
            to.AddChild(_side);
        }
        ShowNames();
        Split();
        if (_canvas.Lanes.Timeline is not null)
            KeepInSight();
    }

    /// <summary>Has the cast's rows leave the lanes under them in sight, with a picture that's still to be made out.</summary>
    private void KeepInSight()
    {
        var others = _under.GetCombinedMinimumSize().Y - _canvas.Lanes.HeightOf(CinematicLane.Cast);
        var fields = _side.GetParent() == _all ? FieldsHigh : 0;
        if (Size.Y < 1 || !_canvas.Lanes.SetCastRoom(Size.Y - others - fields - _stage.CustomMinimumSize.Y - (_lacks.Visible ? _lacks.Size.Y : 0) - 24))
            return;
        _canvas.Grown();
        _names.QueueRedraw();
    }

    /// <summary>The lanes' names are beside them where there's room, or someone among them who's told by theirs.</summary>
    private void ShowNames()
    {
        var hasCast = _canvas.Lanes.HasCamera;
        _names.Visible = Size.X >= Narrow || hasCast;
        _names.CustomMinimumSize = new Vector2(hasCast ? Size.X >= Narrow ? 118 : 92 : NamesWide, 0);
    }

    /// <summary>The picture has what the rest leaves, and where the splits are dragged to stays.</summary>
    private void Split()
    {
        var isBeside = _side.GetParent() == _top;
        _side.SizeFlagsHorizontal = SizeFlags.Fill;
        _side.SizeFlagsVertical = isBeside ? SizeFlags.ExpandFill : SizeFlags.Fill;
        _side.CustomMinimumSize = isBeside ? new Vector2(FieldsWide, 80) : new Vector2(200, FieldsHigh);
        _fields.SizeFlagsVertical = SizeFlags.ExpandFill;
        if (_isBeside == isBeside)
            return;
        _isBeside = isBeside;
        _top.SplitOffsets = [0];
        _all.SplitOffsets = [.. Enumerable.Repeat(0, _all.GetChildCount() - 1)];
    }

    private bool? _isBeside;

    private void DrawNames()
    {
        foreach (var lane in Enum.GetValues<CinematicLane>().Where(l => l is not (CinematicLane.Ruler or CinematicLane.Cast) && _canvas.Lanes.HeightOf(l) > 0))
            _names.DrawString(GetThemeDefaultFont(), new Vector2(2, _canvas.Lanes.TopOf(lane) + 16), lane.ToString(), HorizontalAlignment.Left, NamesWide - 4, 12, Dim);
        DrawCastNames();
    }

    // ---- Showing it -----------------------------------------------------------------------------------------------------------------

    /// <summary>What's chosen.</summary>
    public CinematicPick? Here => _canvas.Here;

    internal TimelineCanvas Canvas => _canvas;

    /// <summary>The tick that's shown.</summary>
    public int Tick => _tick;

    /// <summary>Shows a cinematic, or the one that's shown as it is now, with the playhead and what's chosen left where they were.</summary>
    public void Show(RecordId cinematic)
    {
        var state = _tab.State;
        var isOther = _of is null || _of.Cinematic != cinematic || _of.Session != state.Session;
        if (isOther)
        {
            Hold();
            Leave();
            _of = new CinematicEdits(state.Session, cinematic);
            (_shown, _tick, _tried, _aimChoice, _showsShot) = (default, 0, null, default, false);
            _pane.Return();
            _others.Clear();
            _canvas.Choose(null);
            _canvas.Lanes.Fit();
        }
        MakeScreen(state);
        WarmSounds();
        _fields.Typed = _tab.TypedFields;
        // Whose name the captions say.
        var leader = state.Game?.Game.PlayerName ?? "";
        var now = (_of!.Json, state.Catalog, state.Session.Check);
        var isSame = _shown.Json == now.Json && _leader == leader && _timeline is not null;
        if (_shown == now && _leader == leader && _canvas.Lanes.Timeline == _timeline)
            return;
        (_shown, _leader) = (now, leader);
        // An edit to one of its shots leaves the cinematic's own record as it is.
        if (!isSame && CinematicEdits.Read(_of.Json) is { } record)
            _timeline = new CinematicTimeline(record, leader);
        _tick = Math.Clamp(_tick, 0, Math.Max(0, (_timeline?.Length ?? 1) - 1));
        var here = _canvas.Here is { } was && Has(was) ? _canvas.Here : null;
        ForgetChanged(_timeline);
        Redraw(_timeline, here);
        _screen!.Aspect = _timeline?.Cinematic.Aspect is > 0 and var aspect ? aspect : CinematicRecord.ConsoleAspect;
        var canChange = _of.WhyNot is null;
        foreach (var button in _edits)
            button.Visible = canChange;
        ShowShared();
        ShowLacks(canChange);
        ShowFields();
        WarmAll();
        WantPictures();
        ShowTick();
    }

    /// <summary>Has the lanes and what's under them show a cinematic, as it is or as it would be.</summary>
    private void Redraw(CinematicTimeline? timeline, CinematicPick? here)
    {
        if (timeline is null)
            return;
        ShowLanes(timeline, here);
        _canvas.Playhead = _tick;
        _names.QueueRedraw();
        _saysOf = [.. timeline.Cinematic.Shots.Select(s => s.Captions.Count > 0 ? $"“{s.Captions[0].Text.Trim()}”" : "")];
        Say();
    }

    private IReadOnlyList<string> _saysOf = [];

    private void ShowLacks(bool canChange)
    {
        var (flag, shots) = (_of!.Json?["done"] is null, _timeline?.Cinematic.Shots.Count == 0);
        _lacks.Visible = canChange && (flag || shots);
        (_makeFlag.Visible, _firstShot.Visible) = (flag, shots);
        _lacking.Text = flag ? "It needs a flag to set once it's been seen." : "It has no shots yet.";
    }

    /// <summary>The fields of what's chosen, or the cinematic's own.</summary>
    private void ShowFields()
    {
        if (_of is null)
            return;
        _isFilling = true;
        var composed = _canvas.Here is { Lane: CinematicLane.Shots or CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Cast } of ? ComposedAt(of.Shot) : null;
        _which.Visible = _canvas.Here is { Lane: CinematicLane.Shots, IsDissolve: false } && composed is not null;
        var (record, part) = _canvas.Here switch
        {
            null => (_of.Cinematic, null),
            { IsDissolve: true } into => (_of.Cinematic, CinematicEdits.PathOf(into)),
            { IsMove: true } when composed is { } its => (its, FieldPath.Root.Field("camera")),
            { Lane: CinematicLane.Camera } key when composed is { } its => (its, ShotEdits.PathOf(key.At)),
            { Lane: CinematicLane.Shakes } one when composed is { } its => (its, ShotEdits.PathOfShake(one.At)),
            { Lane: CinematicLane.Effects } one when composed is { } its => (its, ShotEdits.PathOfEffect(one.Who!)),
            { Lane: CinematicLane.Weather } one when composed is { } its => (its, ShotEdits.PathOfAir(one.At, one.IsLightning)),
            { Lane: CinematicLane.Cast } one when composed is { } its => (its, ShotEdits.PathOf(one.Who!, one.Part, one.At)),
            { Lane: CinematicLane.Shots } when composed is { } its && _showsShot => (its, null),
            { } here => (_of.Cinematic, CinematicEdits.PathOf(here)),
        };
        _fields.HasSearch = part is null;
        _fields.Show(_of.Session, record, part);
        _naming.Visible = _canvas.Here is { Lane: CinematicLane.Cast, Part: ShotCastPart.Member } && _of.WhyNot is null;
        if (_naming.Visible)
            _called.Text = ShortOf(_canvas.Here!.Value.Who!);
        _isFilling = false;
        _copy.Disabled = _canvas.Here is { IsDissolve: true } or not ({ Lane: CinematicLane.Shots or CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Sounds } or { Lane: CinematicLane.Cast, Part: not ShotCastPart.Member });
        _takeOut.Disabled = _canvas.Here is null;
    }

    /// <summary>What there is to say of what's chosen, or of the cinematic.</summary>
    private void Say()
    {
        var (text, colour) = ("", Dim);
        if (_canvas.Lanes.Timeline is { } timeline)
        {
            var wrong = timeline.Captions.Concat(timeline.Fades).Count(m => m.Fault == CinematicFault.Never) + _canvas.Lanes.Sounds.Count(s => s.Fault == CinematicFault.Never);
            if (_canvas.Here is { Lane: CinematicLane.Captions or CinematicLane.Fades } here && timeline.Says(here) is { } says)
                (text, colour) = (says, Wrong);
            else if (_canvas.Here is { IsDissolve: true } into)
                (text, colour) = ($"{SaysDissolve(timeline, into.Shot)} Drag either end to have it be longer or shorter, or , and . do by a tick · Delete has it be a cut", Dim);
            else if (ShakeHere is { } shake)
                (text, colour) = _canvas.Lanes.BarOf(_canvas.Here!.Value) is { Fault: CinematicFault.Never } ? ($"{SaysShake(shake)} None of it is seen, as it's {(shake.Tick < 1 ? "over before the shot's first picture" : "after the shot's last picture")}.", Wrong)
                    : ($"{SaysShake(shake)} Up and Down have it be stronger or weaker · 1, 2 and 3 have it be by hand, a ship's or the ground's · drag it or its ends · , and . nudge it", Dim);
            else if ((SaysChosenSound() ?? SaysChosen()) is var (chosen, isBad))
                (text, colour) = (chosen, isBad ? Wrong : Dim);
            else if (_canvas.Here is { IsMove: true } && _canvas.Lanes.Camera is { Move: { } move } of_)
                (text, colour) = ($"{char.ToUpperInvariant(move.Says(of_.Last)[0])}{move.Says(of_.Last)[1..]} Drag it to another time, or , and . nudge it · Delete goes back to keys", move.Length == 0 || move.Start > of_.Last ? Wrong : Dim);
            else if (_canvas.Here is { Lane: CinematicLane.Camera } key && _canvas.Lanes.Camera is { } camera && camera.At(key.At) is { } mark)
            {
                (text, colour) = (camera.Why(key.At, NameOf) is { } why ? ($"{why} It says: {ShotKeys.Says(mark.Key, NameOf)}.", Wrong)
                    : ($"The camera at {CinematicTimeline.Seconds(key.At)}: {ShotKeys.Says(mark.Key, NameOf)}. {TimelineCanvas.SaysWay(mark)} 1, 2 and 3 have it come gently, steadily or by a cut · , and . nudge it · [ and ] go to the keys beside it", Dim));
            }
            else if (_canvas.Here is { Lane: CinematicLane.Cast } one && _canvas.Lanes.Cast?.Of(one.Who) is { } lane)
            {
                var (of, isWrong) = lane.Says(one.Part, one.At, NameOf(one.Who!), NameOfAny);
                var keys = one.Part switch
                {
                    ShotCastPart.Mark => lane.Mark(one.At)?.Walk is null ? "U and O turn them · , and . nudge it · [ and ] go to what's beside it" : "4 and 5 set its time by their walk or run · , and . nudge it · [ and ] go to what's beside it",
                    ShotCastPart.Cue => $"1, 2 and 3 have it be once, over and over, or stay as it ends{(lane.Cue(one.At) is { Length: > 0, Cue.Request: not null } cue ? cue.Carry is null ? " · 4 has it carry them" : " · 4 has it be on the spot" : "")} · Y picks another",
                    ShotCastPart.Hold => "H picks something else",
                    _ => "B sends them where you look, Y has them do something, H hold something · U and O turn them · N goes to the next, with Shift as well",
                };
                (text, colour) = (_others.Count > 0 && one.Part == ShotCastPart.Member ? $"{_others.Count + 1} chosen. B sends them together, and from outside they're moved together. Escape lets go of the rest." : of.Length == 0 ? keys : isWrong ? of : $"{of} {keys}", isWrong ? Wrong : Dim);
            }
            else if (!timeline.IsWhole)
                (text, colour) = ("It's over an hour long, so not all of it is here.", Wrong);
            else if (_canvas.Here is null && wrong > 0)
                (text, colour) = (wrong == 1 ? "One thing in it never comes on, in red." : $"{wrong} things in it never come on, in red.", Wrong);
            else
                text = _of?.WhyNot is not null ? "Space plays · the arrows step by a tick · Page Up and Page Down by a shot"
                    : $"Space plays · arrows step, Page Up and Down by shots · C writes a caption, F adds a fade, D a dissolve, Insert a shot, M picks its music, X puts in a sound{(_canvas.Lanes.HasCamera ? ", F4 sets the camera, K shakes it, J puts in a fire or a burst, L sets the weather, N goes through the cast" : "")} · , and . nudge what's chosen";
        }
        (_says.Text, _says.TooltipText) = (text, text);
        _says.AddThemeColorOverride("font_color", colour);
    }

    /// <summary>Goes to a field of it, by its path: what has it is chosen, with the playhead at it.</summary>
    public void PointAt(string path)
    {
        if (_of?.Json is not { } json)
            return;
        var at = FieldPath.Find(path, json, typeof(CinematicRecord));
        if (CinematicEdits.PickOf(at) is { } pick && Has(pick))
        {
            Choose(pick);
            GoTo(pick);
        }
        else
        {
            Choose(null);
        }
        _fields.PointAt(path);
    }

    private void ListenToCanvas()
    {
        _canvas.PictureOf = shot => PlaceOf(shot) is { } scene ? Pictures.For(this)?.Of(scene, PictureSizes.Small).Picture : null;
        _canvas.SaysOf = shot => shot < _saysOf.Count ? _saysOf[shot] : "";
        _canvas.CanChange = CanChange;
        _canvas.MusicOf = id => RecordNames.Of(_tab.State.Catalog, id);
        _canvas.CutPressed += cut => Do(() =>
        {
            _of!.SetGoesOn(cut.Shot, !cut.GoesOn);
            return Here;
        });
        _canvas.MeetPressed += shot => SetDissolve(shot, CinematicEdits.DissolveLength);
        _canvas.Scrubbed += tick =>
        {
            Hold();
            Leave();
            GoToTick(tick);
        };
        _canvas.Picked += pick =>
        {
            Leave();
            Choose(pick);
        };
        _canvas.Entered += pick =>
        {
            Hold();
            GoTo(pick);
            if (pick.Lane == CinematicLane.Captions)
                Write(pick);
            else if (pick.Lane == CinematicLane.Music)
                PickMusic(pick.Shot);
            else if (pick.Lane == CinematicLane.Sounds)
                ChangeSound();
        };
        _canvas.Dragged += Preview;
        _canvas.EffectName = NameOfEffect;
        _canvas.SoundName = NameOfSound;
        _canvas.SaysSound = SaysSound;
        _canvas.SaysEffect = SaysEffect;
        _canvas.SaysAir = SaysAir;
        _canvas.CastOf = NameOf;
        _canvas.NameOfAny = NameOfAny;
        _canvas.RowPicked += Choose;
        _canvas.Dropped += drag =>
        {
            if (drag.Bar.Pick.Lane == CinematicLane.Camera)
                DropKey(drag);
            else if (drag.Bar.Pick.Lane == CinematicLane.Shakes)
                TimeShake(drag.Bar.Pick, drag.KeyTick, drag.Length);
            else if (drag.Bar.Pick.Lane is CinematicLane.Effects or CinematicLane.Weather)
                DropAir(drag);
            else if (drag.Bar.Pick is { Lane: CinematicLane.Cast } one)
                EditCast(e =>
                {
                    e.Move(one.Who!, one.Part, one.At, drag.KeyTick);
                    return one with { At = drag.KeyTick };
                });
            else
                Drop(drag);
        };
        void Drop(CinematicDrag drag) => Do(() => drag.Bar.Pick.IsDissolve ? Dissolved(drag.Bar.Pick.Shot, drag.Dissolve) : drag.Bar.Pick.Lane == CinematicLane.Shots ? new CinematicPick(CinematicLane.Shots, MoveShot(drag.Bar.Pick.Shot, drag.Before)) : _of!.Retime(drag.Bar.Pick, drag.Timing));
        _canvas.MenuWanted += ShowMenu;
        _canvas.KeyPressed = OnKey;
        _canvas.Scrolled += () =>
        {
            var lanes = _canvas.Lanes;
            var all = Math.Max(lanes.Width, (lanes.Timeline?.Length ?? 0) * lanes.Zoom + 60);
            (_scroll.MaxValue, _scroll.Page) = (all, lanes.Width);
            _scroll.SetValueNoSignal(lanes.Scroll * lanes.Zoom);
            _scroll.Visible = all > lanes.Width + 1;
            PlaceText();
        };
        _scroll.ValueChanged += value =>
        {
            _canvas.Lanes.SetScroll(value / _canvas.Lanes.Zoom);
            _canvas.Moved();
        };
        _canvas.Text.TextSubmitted += _ => Leave();
        _canvas.Text.FocusExited += () => Callable.From(() =>
        {
            if (IsInstanceValid(this) && IsInsideTree() && !_canvas.Text.HasFocus())
                Leave(keepsFocus: false);
        }).CallDeferred();
        _canvas.Text.TextChanged += _ => PreviewText();
        _canvas.Text.GuiInput += OnTextKey;
    }

    /// <summary>A shot moved, with what that costs said where the shots are another's.</summary>
    private int MoveShot(int shot, int before)
    {
        var cost = _of!.CostOfMoving(shot);
        var to = _of.MoveShot(shot, before);
        if (cost is not null)
            _tab.Say(cost);
        return to;
    }

    private CinematicPick? _held;

    /// <summary>What's held is seen where it would go, over the picture too.</summary>
    private void Preview(CinematicDrag? drag)
    {
        if (drag is null)
        {
            _tried = null;
            Redraw(_timeline, _held ?? _canvas.Here);
            _held = null;
            ShowTick();
            return;
        }
        // Where it would go it may be another by its place, which it isn't yet.
        _held = drag.Bar.Pick;
        if (drag.Bar.Pick is { Lane: CinematicLane.Shots, IsDissolve: false })
            return;
        var pick = drag.Bar.Pick;
        if (IsOfShot(pick))
        {
            if (ComposedAt(pick.Shot) is not { } shot || _tab.State.Plugins.TryGet<ShotRecord>(shot) is not { } was)
                return;
            var edits = new ShotEdits(_of!.Session, shot);
            var tried = pick.Lane is CinematicLane.Effects or CinematicLane.Weather ? edits.TryAll(r =>
            {
                if (pick.Lane == CinematicLane.Effects)
                    ShotEdits.TimeEffect(r, pick.Who!, drag.KeyTick, drag.EffectLength);
                else
                    ShotEdits.MoveAir(r, pick.At, drag.KeyTick, pick.IsLightning);
            }) : pick.Lane == CinematicLane.Cast ? edits.TryAll(r => ShotEdits.Move(r, pick.Who!, pick.Part, pick.At, drag.KeyTick)) : edits.Try(r =>
            {
                if (pick.IsMove)
                    ShotEdits.StartMove(r, drag.KeyTick);
                else if (pick.Lane == CinematicLane.Shakes)
                    ShotEdits.TimeShake(r, pick.At, drag.KeyTick, drag.Length);
                else
                    ShotEdits.Move(r, pick.At, drag.KeyTick);
            }) is { } camera ? was with { Camera = camera } : null;
            if (tried is null)
                return;
            _tried = (shot, tried);
            Redraw(_timeline, pick.IsMove || pick.Lane == CinematicLane.Effects ? pick : pick with { At = drag.KeyTick });
            if (drag.IsBeside)
                (_says.Text, _says.TooltipText) = ("There's one there already, and there can be only one on a tick: it goes beside it.", "");
            ShowTick();
            return;
        }
        if (_of!.Try(r =>
        {
            if (pick.IsDissolve)
                CinematicEdits.SetDissolve(r, pick.Shot, drag.Dissolve);
            else
                pick = CinematicEdits.Retime(r, pick, drag.Timing);
        }) is not { } record)
            return;
        Redraw(new CinematicTimeline(record, _leader), pick);
        ShowTick();
    }

    // ---- Choosing and going about ------------------------------------------------------------------------------------------------------

    public void Choose(CinematicPick? pick)
    {
        if (_canvas.Here == pick)
            return;
        // Whoever's chosen with someone is let go of with them.
        if (pick is not { Lane: CinematicLane.Cast } now || Here is not { Lane: CinematicLane.Cast } was || (now.Shot, now.Who) != (was.Shot, was.Who) && !_isDoing)
            _others.Clear();
        _canvas.Also = _others;
        _canvas.Choose(pick);
        FollowLane();
        _names.QueueRedraw();
        ShowPicked();
        // Of two in the picture it's the chosen one that's worked on.
        if (!_isDoing && _canvas.Lanes.Timeline?.At(_tick)?.Leaving is not null)
            ShowTick();
        ShowFields();
        Say();
        ShowPlan();
    }

    /// <summary>Goes to a tick by hand, which stops it playing.</summary>
    public void GoToTick(int tick)
    {
        _tick = Math.Clamp(tick, 0, Math.Max(0, (_canvas.Lanes.Timeline?.Length ?? 1) - 1));
        _canvas.Playhead = _tick;
        if (!_canvas.IsDragging)
            _canvas.Bring(_tick);
        FollowLane();
        ShowTick();
    }

    /// <summary>Goes to where something comes on.</summary>
    private void GoTo(CinematicPick pick)
    {
        // A key past its shot's end is as near as the shot comes to it.
        if (_canvas.Lanes.BarOf(pick) is { } bar)
            GoToTick(IsOfShot(pick) ? Math.Min(bar.First, _canvas.Lanes.Timeline!.Shots[pick.Shot] is var span ? span.First + Math.Max(0, span.Drawn - 1) : 0) : bar.First);
    }

    private void Step(int ticks)
    {
        Hold();
        GoToTick(_tick + ticks);
    }

    /// <summary>To the start of the shot that's shown, or from there of the one before, or of the next.</summary>
    private void GoToShot(int way)
    {
        Hold();
        if (_timeline is not { Shots.Count: > 0 } timeline)
            return;
        GoToTick(way > 0 ? timeline.Shots.Select(s => s.First).Where(f => f > _tick).DefaultIfEmpty(timeline.Length - 1).First() : timeline.Shots.Select(s => s.First).Where(f => f < _tick).DefaultIfEmpty(0).Last());
    }

    private void Zoom(double factor)
    {
        // About the playhead while that's in sight.
        var x = _canvas.Lanes.X(_tick);
        _canvas.Lanes.ZoomBy(factor, x >= 0 && x <= _canvas.Size.X ? x : _canvas.Size.X / 2);
        _canvas.Moved();
    }

    private void Fit()
    {
        _canvas.Lanes.Fit();
        _canvas.Moved();
    }

    /// <summary>A key on the timeline. Whether it was one of this page's.</summary>
    private bool OnKey(InputEventKey key)
    {
        if (key.AltPressed || key.MetaPressed)
            return false;
        var by = key.ShiftPressed ? 10 : 1;
        if (OnSoundKey(key) || OnAirKey(key) || OnCastKey(key))
            return true;
        if (key.CtrlPressed)
        {
            switch (key.Keycode)
            {
                case Key.D when !key.Echo && !key.ShiftPressed:
                    CopyShot();
                    return true;
                case Key.Key0 or Key.Kp0:
                    Fit();
                    return true;
                default:
                    return false;
            }
        }
        if (OnCameraKey(key))
            return true;
        switch (key.Keycode)
        {
            case Key.Space or Key.F5 when !key.Echo:
                if (key is { Keycode: Key.F5, ShiftPressed: true })
                {
                    Hold();
                    GoToTick(0);
                }
                TurnPlay();
                break;
            case Key.Left:
                Step(-by);
                break;
            case Key.Right:
                Step(by);
                break;
            case Key.Pageup or Key.Up:
                GoToShot(-1);
                break;
            case Key.Pagedown or Key.Down:
                GoToShot(1);
                break;
            case Key.Home:
                Step(-_tick);
                break;
            case Key.End:
                Step(int.MaxValue / 2);
                break;
            case Key.Comma:
                Nudge(-by);
                break;
            case Key.Period:
                Nudge(by);
                break;
            case Key.Plus or Key.Equal or Key.KpAdd:
                Zoom(1.4);
                break;
            case Key.Minus or Key.KpSubtract:
                Zoom(0.7);
                break;
            case Key.S when !key.Echo:
                _snap.ButtonPressed = !_snap.ButtonPressed;
                break;
            case Key.Insert when !key.Echo:
                PickShot();
                break;
            case Key.C when !key.Echo:
                WriteNew();
                break;
            case Key.M when !key.Echo:
                if (key.ShiftPressed)
                    TurnMusic();
                else
                    PickMusic();
                break;
            case Key.F when !key.Echo:
                OfferFades(_canvas);
                break;
            case Key.D when !key.Echo:
                TurnDissolve();
                break;
            case Key.Delete when !key.Echo:
                TakeOut();
                break;
            case Key.Enter or Key.KpEnter or Key.F2 when !key.Echo:
                if (Here is { Lane: CinematicLane.Captions } caption)
                    Write(caption);
                else if (Here is { } other)
                    GoTo(other);
                break;
            case Key.Escape:
                if (_isPlaying)
                    Hold();
                else
                    Choose(null);
                break;
            default:
                return false;
        }
        return true;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        // Done in the fields, so back to the timeline.
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is { } at && _fields.IsAncestorOf(at))
        {
            _canvas.GrabFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---- Changing it ----------------------------------------------------------------------------------------------------------------------

    private bool CanChange()
    {
        if (_of?.WhyNot is not { } why)
            return _of is not null;
        _tab.Say(why);
        return false;
    }

    /// <summary>Makes an edit, and chooses what it says. What's refused is said along the bottom.</summary>
    private bool Do(Func<CinematicPick?> edit)
    {
        if (!CanChange() || _isDoing)
            return false;
        Leave();
        _isDoing = true;
        try
        {
            var pick = edit();
            _tried = null;
            Show(_of!.Cinematic);
            if (pick is { } at && Has(at))
            {
                Choose(at);
                ShowFields();
            }
            return true;
        }
        catch (ModEditException e)
        {
            _tab.Say(e.Message);
            _tried = null;
            Redraw(_timeline, _held ?? _canvas.Here);
            ShowTick();
            return false;
        }
        finally
        {
            (_isDoing, _held) = (false, null);
        }
    }

    /// <summary>Where something new goes: the shot at the playhead, and its time there.</summary>
    private (int Shot, int Start)? Spot()
    {
        if (_timeline is not { Shots.Count: > 0 } timeline)
        {
            _tab.Say("It has no shot to put that in yet.");
            return null;
        }
        var shot = timeline.ShotAt(_tick);
        return (shot, timeline.TimeAt(shot, _tick));
    }

    private void CopyShot()
    {
        if (Here is { Lane: CinematicLane.Camera } key)
            CopyKey(key);
        else if (Here is { Lane: CinematicLane.Shakes } shake)
            CopyShake(shake);
        else if (Here is { Lane: CinematicLane.Effects or CinematicLane.Weather } air)
            CopyAir(air);
        else if (Here is { Lane: CinematicLane.Sounds } sound)
            CopySound(sound);
        else if (Here is { Lane: CinematicLane.Cast } one)
            CopyCast(one);
        else if (Here is { Lane: CinematicLane.Shots, IsDissolve: false } shot)
            Do(() => new CinematicPick(CinematicLane.Shots, _of!.CopyShot(shot.Shot)));
    }

    private void TakeOut()
    {
        if (Here is { Lane: CinematicLane.Music } piece)
        {
            if (Do(() =>
                {
                    _of!.SetMusic(piece.Shot, null);
                    return null;
                }))
                Choose(null);
        }
        else if (Here is { IsMove: true } move)
        {
            BackToKeys(move.Shot);
        }
        else if (Here is { Lane: CinematicLane.Camera } key)
        {
            EditKeys(key.Shot, e =>
            {
                e.Remove(key.At);
                return null;
            }, () => Choose(null));
        }
        else if (Here is { Lane: CinematicLane.Shakes } shake)
        {
            EditKeys(shake.Shot, e =>
            {
                e.RemoveShake(shake.At);
                return null;
            }, () => Choose(null));
        }
        else if (Here is { Lane: CinematicLane.Effects or CinematicLane.Weather } air)
        {
            RemoveAir(air);
        }
        else if (Here is { Lane: CinematicLane.Cast } one)
        {
            if (one.Part == ShotCastPart.Member)
                TakeOutChosen();
            else
                EditCast(e =>
                {
                    e.Remove(one.Who!, one.Part, one.At);
                    return CinematicPick.Of(one.Shot, one.Who!);
                });
        }
        else if (Here is { } pick)
        {
            var isOut = Do(() =>
            {
                _of!.Remove(pick);
                return null;
            });
            if (isOut)
                Choose(null);
        }
    }

    /// <summary>Moves what's chosen by a tick or more, or a shot past the one beside it.</summary>
    private void Nudge(int by)
    {
        if (Here is not { } pick || _timeline is not { } timeline || !CanChange())
            return;
        if (pick.IsDissolve)
        {
            // By its start, as its end is the other shot's.
            var ticks = timeline.Shots[pick.Shot].Dissolve - by;
            if (ticks > 0)
                SetDissolve(pick.Shot, ticks);
            return;
        }
        if (pick.Lane == CinematicLane.Shots)
        {
            Do(() => new CinematicPick(CinematicLane.Shots, MoveShot(pick.Shot, by < 0 ? Math.Max(0, pick.Shot - 1) : Math.Min(timeline.Shots.Count, pick.Shot + 2))));
            return;
        }
        if (pick.IsMove)
        {
            NudgeMove(pick, by);
            return;
        }
        if (pick.Lane == CinematicLane.Shakes)
        {
            NudgeShake(pick, by);
            return;
        }
        if (pick.Lane is CinematicLane.Effects or CinematicLane.Weather)
        {
            NudgeAir(pick, by);
            return;
        }
        if (pick.Lane == CinematicLane.Camera && _canvas.Lanes.Camera is { } camera && camera.Nudged(pick.At, by) is var to && to != pick.At)
        {
            EditKeys(pick.Shot, e =>
            {
                e.Move(pick.At, to);
                return pick with { At = to };
            });
        }
        if (pick is { Lane: CinematicLane.Cast, Part: not ShotCastPart.Member } && _canvas.Lanes.Cast?.Of(pick.Who)?.Nudged(pick.Part, pick.At, by) is { } on && on != pick.At)
        {
            EditCast(e =>
            {
                e.Move(pick.Who!, pick.Part, pick.At, on);
                return pick with { At = on };
            });
        }
        if (pick.Lane is not (CinematicLane.Captions or CinematicLane.Fades or CinematicLane.Sounds))
            return;
        // By its own shot's clock, which it stays in.
        var timing = CinematicEdits.TimingOf(timeline.Cinematic, pick);
        Do(() => _of!.Retime(pick, timing with { Start = Math.Max(0, timing.Start + by) }));
    }

    // ---- Dissolves ----------------------------------------------------------------------------------------------------------------------

    /// <summary>What a dissolve is, in words.</summary>
    private static string SaysDissolve(CinematicTimeline timeline, int shot) => $"Shot {shot + 1} dissolves in from {(shot == 0 ? "the game as it was, which is black here," : $"shot {shot}")} over {CinematicTimeline.Seconds(timeline.Shots[shot].Dissolve)}.";

    private CinematicPick? Dissolved(int shot, int ticks) => _of!.SetDissolve(shot, ticks) > 0 ? CinematicPick.DissolveInto(shot) : new CinematicPick(CinematicLane.Shots, shot);

    /// <summary>Has a shot dissolve in over so many ticks, with what's shown staying the same place in its shot.</summary>
    private void SetDissolve(int shot, int ticks)
    {
        var had = 0;
        if (!Do(() =>
        {
            var pick = Dissolved(shot, ticks);
            had = _timeline!.Shots[shot].First;
            return pick;
        }))
            return;
        if (_timeline is { } timeline && _tick >= had)
            GoToTick(_tick + timeline.Shots[shot].First - had);
    }

    /// <summary>Has the shot that's chosen dissolve in, or the one that starts nearest the playhead, or cut in where it dissolves already.</summary>
    private void TurnDissolve()
    {
        if (!CanChange() || _timeline is not { Shots.Count: > 0 } timeline)
            return;
        Hold();
        var shot = Here is { Lane: CinematicLane.Shots } chosen ? chosen.Shot : Enumerable.Range(1, timeline.Shots.Count - 1).DefaultIfEmpty(0).MinBy(i => Math.Abs(timeline.Shots[i].First - _tick));
        SetDissolve(shot, timeline.Shots[shot].Dissolve > 0 ? 0 : CinematicEdits.DissolveLength);
        if (_timeline!.Shots[shot].Dissolve > 0)
            _tab.Say($"{SaysDissolve(_timeline, shot)} Ctrl+Z takes it back.");
    }

    /// <summary>Offers every shot there is, as pictures, to put one in: after the one at the playhead, or where it's said.</summary>
    private void PickShot(int? before = null, Control? under = null)
    {
        if (!CanChange())
            return;
        Hold();
        var at = before ?? (_timeline is { Shots.Count: > 0 } timeline ? (Here is { Lane: CinematicLane.Shots } chosen ? chosen.Shot : timeline.ShotAt(_tick)) + 1 : 0);
        var sources = CinematicEdits.Sources(_tab.State.Catalog);
        const string New = "new";
        (PickItem Item, string Words) made = (new PickItem(New, "A new shot…", "") { IsNamed = true, Use = new AssetUse("Somewhere in the game, with a camera you set", 0, "") }, "a new shot of your own composed");
        var items = sources.Select((s, i) =>
        {
            var said = s.Said is { } words ? $", “{words.Trim()}”" : "";
            return (Item: new PickItem(i.ToString(System.Globalization.CultureInfo.InvariantCulture), s.Name, said, PlaceOf(s.Record)) { IsNamed = true, Use = new AssetUse($"{CinematicTimeline.Seconds(s.Record.Length)}{said}", 0, "") },
                Words: $"{s.Name} {string.Join(' ', s.Record.Captions.Select(c => c.Text))} {s.Record.Shot ?? s.Record.Scene}");
        }).Prepend(made).ToList();
        Callable.From(() => new PickList(new PickOffer("Find a shot by its cinematic or by what's said in it", typed =>
        {
            var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var found = items.Where(i => words.All(w => i.Words.Contains(w, StringComparison.OrdinalIgnoreCase))).Select(i => i.Item).ToList();
            return (found, found.Count);
        }, key => Callable.From(() =>
        {
            if (key == New)
            {
                PickPlace(at, under ?? _addShot);
                return;
            }
            Do(() => new CinematicPick(CinematicLane.Shots, _of!.AddShot(at, sources[int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)])));
            if (Here is { } shot)
                GoTo(shot);
            _canvas.GrabFocus();
        }).CallDeferred()) { IsPictures = true }, _ => null).Open(under ?? _addShot)).CallDeferred();
    }

    /// <summary>The shot that music is for: the one that's chosen, or at the playhead.</summary>
    private int ShotForMusic => Here is { Lane: CinematicLane.Shots or CinematicLane.Music } chosen ? chosen.Shot : _timeline?.ShotAt(_tick) ?? -1;

    /// <summary>Offers every piece of music there is, those of the cinematics first, for a shot to start.</summary>
    private void PickMusic(int? shot = null)
    {
        if (!CanChange() || (shot ?? ShotForMusic) is not (>= 0 and var of) || _timeline is not { } timeline)
            return;
        Hold();
        var first = CinematicEdits.Sources(_tab.State.Catalog).Select(s => s.Record.Music).OfType<RecordId>().Distinct().ToList();
        // Under the lane, at the shot.
        var at = new Control { Position = new Vector2(Math.Clamp(_canvas.Lanes.X(timeline.Shots[of].First), 0, _canvas.Size.X - 40), _canvas.Lanes.TopOf(CinematicLane.Music)), Size = new Vector2(40, CinematicLanes.MusicHigh), MouseFilter = MouseFilterEnum.Ignore };
        _canvas.AddChild(at);
        _picks.Link([RecordTypes.Sequence], at, pick => Set(pick.Id), "", timeline.Cinematic.Shots[of].Music?.ToString(), () => Set(null), first: first);
        if (_picks.Up is { } list)
            list.TreeExited += at.QueueFree;

        void Set(RecordId? music)
        {
            Do(() =>
            {
                _of!.SetMusic(of, music);
                return Here;
            });
            _canvas.GrabFocus();
        }
    }

    /// <summary>Has the music go on into the shot, or not.</summary>
    private void TurnMusic(int? shot = null)
    {
        if (_timeline is { } timeline && (shot ?? ShotForMusic) is >= 0 and var of)
        {
            Do(() =>
            {
                _of!.SetGoesOn(of, !timeline.Cinematic.Shots[of].MusicGoesOn);
                return Here;
            });
        }
    }

    private static readonly CinematicFadeColor[] Colours = [CinematicFadeColor.Clear, CinematicFadeColor.Black, CinematicFadeColor.White, CinematicFadeColor.Red];

    /// <summary>Offers the kinds of fade, to put one at the playhead.</summary>
    private void OfferFades(Control under)
    {
        if (!CanChange() || Spot() is not { } spot)
            return;
        Hold();
        var menu = new PopupMenu();
        foreach (var colour in Colours)
            menu.AddItem(TimelineCanvas.NameOf(colour));
        menu.IdPressed += i => Do(() => _of!.AddFade(spot.Shot, spot.Start, Colours[i]));
        PopUp(menu, under == _canvas ? _canvas.GetScreenPosition() + new Vector2(_canvas.Lanes.X(_tick), _canvas.Lanes.TopOf(CinematicLane.Fades)) : under.GetScreenPosition() + new Vector2(0, under.Size.Y));
    }

    private void PopUp(PopupMenu menu, Vector2 at)
    {
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I((Vector2I)at, Vector2I.Zero));
    }

    private void ShowMenu(CinematicHit hit, Vector2 at)
    {
        var (menu, acts) = (new PopupMenu(), new List<Action>());
        var canChange = _of?.WhyNot is null;
        if (canChange && hit.Lane == CinematicLane.Music && _timeline is { Shots.Count: > 0 } heard)
        {
            // Of the shot that was pointed at, which may have none or go on with another's.
            var of = heard.ShotAt(Math.Max(0, hit.Tick));
            Add($"Pick the music that shot {of + 1} starts…", () => PickMusic(of), Key.M);
            if (of > 0)
            {
                Add("Have it go on from the shot before", () => TurnMusic(of), Key.M, KeyModifierMask.MaskShift);
                menu.SetItemAsCheckable(menu.ItemCount - 1, true);
                menu.SetItemChecked(menu.ItemCount - 1, heard.Cinematic.Shots[of].MusicGoesOn);
            }
            Add($"No music in shot {of + 1}", () => Do(() =>
            {
                _of!.SetMusic(of, null);
                return null;
            }));
            menu.AddSeparator();
        }
        else if (canChange && hit.Bar is { Pick: var pick })
        {
            switch (pick.Lane)
            {
                case CinematicLane.Shots when pick.IsDissolve:
                    foreach (var ticks in new[] { 30, 60, 120, 180 })
                        Add($"Over {CinematicTimeline.Seconds(ticks)}", () => SetDissolve(pick.Shot, ticks));
                    break;
                case CinematicLane.Shots:
                    Add(pick.Shot == 0 ? "Dissolve in from the game as it was" : $"Dissolve in from shot {pick.Shot}", TurnDissolve, Key.D);
                    menu.SetItemAsCheckable(menu.ItemCount - 1, true);
                    menu.SetItemChecked(menu.ItemCount - 1, _timeline!.Shots[pick.Shot].Dissolve > 0);
                    Add("Put a shot before it…", () => PickShot(pick.Shot));
                    Add("Put a shot after it…", () => PickShot(pick.Shot + 1), Key.Insert);
                    Add("Copy", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
                    if (ComposedAt(pick.Shot) is not null)
                    {
                        Add("Its place, hour and weather", ShowPlace, Key.P);
                        Add("What's heard of it by itself…", OfferSilence, Key.X, KeyModifierMask.MaskShift);
                    }
                    Add("Move it earlier", () => Nudge(-1), Key.Comma);
                    Add("Move it later", () => Nudge(1), Key.Period);
                    Add("Pick its music…", () => PickMusic(pick.Shot), Key.M);
                    break;
                case CinematicLane.Camera:
                    AddKeyLines(pick, Add, menu);
                    break;
                case CinematicLane.Shakes:
                    AddShakeLines(Add, menu);
                    break;
                case CinematicLane.Effects:
                    AddEffectLines(Add, menu);
                    break;
                case CinematicLane.Weather:
                    AddAirLines(pick, Add, menu);
                    break;
                case CinematicLane.Cast:
                    AddCastLines(pick, Add, menu);
                    break;
                case CinematicLane.Sounds:
                    AddSoundLines(Add, menu);
                    break;
                case CinematicLane.Captions:
                    Add("Write in it", () => Write(pick), Key.Enter);
                    Add("Have it start at the playhead", () => StartHere(pick));
                    break;
                case CinematicLane.Fades:
                    var now = _timeline!.Cinematic.Shots[pick.Shot].Fades[pick.At].Color;
                    foreach (var colour in Colours)
                    {
                        Add(TimelineCanvas.NameOf(colour), () => Do(() =>
                        {
                            _of!.SetColor(pick, colour);
                            return pick;
                        }));
                        menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
                        menu.SetItemChecked(menu.ItemCount - 1, colour == now);
                    }
                    menu.AddSeparator();
                    Add("Have it start at the playhead", () => StartHere(pick));
                    break;
            }
            Add(pick.IsDissolve ? "Have it be a cut" : "Take out", TakeOut, Key.Delete);
            menu.AddSeparator();
        }
        else if (canChange && hit is { Lane: CinematicLane.Cast, Who: { } who } && _canvas.Lanes.Cast is { } cast)
        {
            AddCastLines(CinematicPick.Of(cast.Shot, who), Add, menu);
            Add("Take out of the shot", TakeOut, Key.Delete);
            menu.AddSeparator();
        }
        else if (canChange && _timeline is { Shots.Count: > 0 } timeline)
        {
            // Where the click was, as that's what was pointed at.
            var tick = Math.Clamp(hit.Tick, 0, timeline.Length - 1);
            Add("Write a caption here", () => At(tick, WriteNew), Key.C);
            foreach (var colour in Colours)
                Add($"{TimelineCanvas.NameOf(colour)} here", () => At(tick, () => Do(() => Spot() is { } spot ? _of!.AddFade(spot.Shot, spot.Start, colour) : null)));
            Add("Put in a sound…", () => At(tick, PickSound), Key.X);
            if (ComposedAt(timeline.ShotAt(tick)) is not null)
            {
                Add("Set the camera here", () => At(tick, () => SetCamera()), Key.F4);
                AddShakeLines((text, act, press, with) => Add(text, () => At(tick, act), press, with));
                Add("Put in a fire, a burst or an effect…", () => At(tick, PickEffect), Key.J);
                Add("Weather, wind and lightning…", () => At(tick, () => OfferAir(_canvas)), Key.L);
                Add("Put someone in…", () => At(tick, () => PickSomeone(isThing: false)), Key.Insert, KeyModifierMask.MaskShift);
                Add("Put a thing in…", () => At(tick, () => PickSomeone(isThing: true)), Key.Insert, KeyModifierMask.MaskCtrl);
            }
            Add("Put a shot here…", () => PickShot(_canvas.Lanes.GapAt(at.X)));
            menu.AddSeparator();
        }
        if (hit.Bar is { } bar)
            Add("Go to where it starts", () => GoTo(bar.Pick));
        Add("Play from here", () =>
        {
            GoToTick(Math.Max(0, hit.Tick));
            Play();
        }, Key.Space);
        menu.IdPressed += i => acts[(int)i]();
        PopUp(menu, _canvas.GetScreenPosition() + at);

        void At(int tick, Action act)
        {
            GoToTick(tick);
            act();
        }

        // The keys are only to be read here: the timeline's own hears them.
        void Add(string text, Action act, Key keys = Key.None, KeyModifierMask with = 0)
        {
            menu.AddItem(text, acts.Count, (Key)((KeyModifierMask)keys | with));
            acts.Add(act);
        }
    }

    private void StartHere(CinematicPick pick)
    {
        if (Spot() is { } spot)
            Do(() => _of!.Retime(pick, CinematicEdits.TimingOf(_timeline!.Cinematic, pick) with { Shot = spot.Shot, Start = spot.Start }));
    }

    // ---- Writing a caption -------------------------------------------------------------------------------------------------------------------

    // What's being written: a caption there is, or a new one, by where it's to come.
    private (CinematicPick? Is, int Shot, int Start)? _writing;
    private bool _isLeaving;
    private string _began = "";

    /// <summary>What's being written is the record's, as leaving it would have it.</summary>
    public void CommitTyping()
    {
        Leave(keepsFocus: false);
        _pane.Outside.FinishNudging();
        _fields.CommitTyping();
    }

    private void Write(CinematicPick caption)
    {
        if (!CanChange() || _timeline is not { } timeline || !CinematicEdits.Has(timeline.Cinematic, caption))
            return;
        Leave();
        Choose(caption);
        Hold();
        // It's seen in its box as it's written.
        if (_canvas.Lanes.BarOf(caption) is { } bar && (_tick < bar.First || _tick >= bar.End))
            GoToTick(bar.First);
        Begin((caption, caption.Shot, 0), timeline.Cinematic.Shots[caption.Shot].Captions[caption.At].Text);
    }

    private void WriteNew()
    {
        if (!CanChange() || Spot() is not { } spot)
            return;
        Leave();
        Hold();
        Begin((null, spot.Shot, spot.Start), "");
    }

    private void Begin((CinematicPick?, int, int) writing, string text)
    {
        _writing = writing;
        _canvas.Text.Text = _began = text;
        _canvas.Text.PlaceholderText = "What it says";
        _canvas.Text.Visible = true;
        PlaceText();
        _canvas.Text.GrabFocus();
        _canvas.Text.SelectAll();
    }

    /// <summary>The box is over the caption, and as wide as a line of talk however short that is.</summary>
    private void PlaceText()
    {
        if (_writing is not var (caption, shot, start) || _timeline is not { } timeline)
            return;
        var lanes = _canvas.Lanes;
        var bar = caption is { } pick ? lanes.BarOf(pick) : null;
        var (x, y, width, _) = bar is { } on ? lanes.PlaceOf(on) : (lanes.X(timeline.TickAt(shot, start)), lanes.TopOf(CinematicLane.Captions), 0, 0);
        width = Math.Min(Math.Max(width, 360), _canvas.Size.X);
        _canvas.Text.Position = new Vector2(Math.Clamp(x, 0, _canvas.Size.X - width), y - 2);
        _canvas.Text.Size = new Vector2(width, CinematicLanes.RowHigh + 2);
    }

    /// <summary>What's being written is over the picture as it'll be.</summary>
    private void PreviewText()
    {
        if (_writing is not var (caption, shot, start) || _of is null)
            return;
        var text = GameText.Plain(_canvas.Text.Text);
        var record = text.Trim().Length == 0 ? _timeline?.Cinematic : _of.Try(r =>
        {
            if (caption is { } pick)
                r["shots"]![pick.Shot]!["captions"]![pick.At]!["text"] = text;
            else
                CinematicEdits.AddCaption(r, shot, start, text);
        });
        if (record is null)
            return;
        ShowTick(new CinematicTimeline(record, _leader));
    }

    private void OnTextKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key)
            return;
        switch (key.Keycode)
        {
            case Key.Escape:
                Leave(takes: false);
                break;
            case Key.Tab:
                // On to the next one, or back, wherever that is.
                var from = _writing?.Is;
                Leave();
                if (from is { } was && _timeline is { } timeline)
                {
                    var all = timeline.Captions.Select(c => new CinematicPick(CinematicLane.Captions, c.Shot, c.At)).ToList();
                    if (all.ElementAtOrDefault(all.IndexOf(was) + (key.ShiftPressed ? -1 : 1)) is { Lane: CinematicLane.Captions } next)
                        Write(next);
                }
                break;
            default:
                return;
        }
        _canvas.Text.AcceptEvent();
    }

    /// <summary>Is done writing, and takes what was written, or leaves the caption as it was. A new one with nothing in it never was.</summary>
    private void Leave(bool takes = true, bool keepsFocus = true)
    {
        if (_writing is not var (caption, shot, start) || _isLeaving)
            return;
        _isLeaving = true;
        try
        {
            var text = _canvas.Text.Text;
            _writing = null;
            var had = _canvas.Text.HasFocus();
            _canvas.Text.Visible = false;
            if (had && keepsFocus)
                _canvas.GrabFocus();
            // One that's left as it was is no edit, though the game's own have spaces that wouldn't be typed.
            if (text == _began)
                takes = false;
            if (takes && caption is { } pick)
            {
                Do(() =>
                {
                    _of!.SetText(pick, text);
                    return pick;
                });
            }
            else if (takes && text.Trim().Length > 0)
            {
                Do(() => _of!.AddCaption(shot, start, text));
            }
            ShowTick();
        }
        finally
        {
            _isLeaving = false;
        }
    }
}
