using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// A composed shot's camera (docs/systems/editor.md#a-composed-shots-camera): making a shot, its keys' lane, and setting the camera from a view of its place. What each does is ShotSight's and ShotEdits'.
public sealed partial class TimelineView
{
    private static readonly Color Lit = new(1, 0.82f, 0.35f);

    private readonly ShotPane _pane = new();

    /// <summary>The picture and the shot from outside, for a script that drives the editor.</summary>
    internal ShotPane Pane => _pane;

    /// <summary>Where the shot at the playhead has its coordinates start, for the same.</summary>
    internal System.Numerics.Vector3 Origin => _now!.Value.Play.Stage.Origin;
    private readonly HFlowContainer _cameraBar = new() { Visible = false };
    // A line whatever it says, so that nothing under it moves as the view does.
    private readonly Label _plan = new() { Visible = false, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, ClipText = true, MouseFilter = MouseFilterEnum.Stop };
    private readonly HBoxContainer _sharedBar = new() { Visible = false }, _which = new() { Visible = false };
    private readonly Label _shared = new() { Modulate = new Color(1, 0.85f, 0.6f), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Stop };
    private readonly VBoxContainer _side = new();
    private readonly Button _set = new() { Text = "Set the camera", FocusMode = FocusModeEnum.None, TooltipText = "Have the shot's camera at the playhead be what's seen in the large view (F4): a new key, or a change to the one there. Fly the picture first: drag, or W, A, S, D, Q and E" };
    private readonly Button _back = new() { Text = "Back", FocusMode = FocusModeEnum.None, TooltipText = "Leave the camera as it is, and see through it again (Escape or C in the picture)" };
    private readonly Button _swap = new() { FocusMode = FocusModeEnum.None }, _frameIt = new() { Text = "Frame", FocusMode = FocusModeEnum.None, TooltipText = "Have the camera, its keys and the cast in view from outside" };
    private readonly OptionButton _aim = new() { FocusMode = FocusModeEnum.None, FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(200, 0), TooltipText = "What setting the camera has it aimed at: whoever's in the middle of the view or else the spot, always the spot, or one of the cast (G goes through them; Shift+F4 sets it aimed at the spot)" };
    private readonly SpinBox _lens = Number("Lens", 1, 170, "How much it sees from top to bottom, in degrees: 45 is the game's own (Z and X in the picture, or Ctrl with the wheel)"),
        _lean = Number("Lean", -180, 180, "How far it's leant over to its right, in degrees (R and T in the picture, or Shift with the wheel)");
    private readonly Button _ofCinematic = Which("In the cinematic", "How long it is here, with its music, captions and fades"), _ofShot = Which("The shot", "Its place, hour and weather, what it supposes of flags, and its cast (P)");

    // What a shot would be with what's held let go of.
    private (RecordId Shot, ShotRecord Record)? _tried;
    private ShotAimChoice _aimChoice;
    private bool _showsShot;
    // The composed shot whose picture it is, with its place in the cinematic and the tick of it, or null while there's none.
    private (int Shot, RecordId Id, ShotPlay Play, int Tick)? _now;
    private ShotKeyPlan? _plans;
    private (ShotPlay Play, int Shot, int Last, ShotDiagram Diagram)? _diagram;
    private int _flownIn = -1;
    // The shared shots that the author has said to change for all that play them.
    private readonly HashSet<RecordId> _forAll = [];
    private (GameState? Of, ScriptCast? Cast) _party;

    private static SpinBox Number(string prefix, float least, float most, string tooltip) => new() { Prefix = prefix, Suffix = "°", MinValue = least, MaxValue = most, Step = 0.1, TooltipText = tooltip, CustomArrowStep = 1, SelectAllOnFocus = true, CustomMinimumSize = new Vector2(116, 0) };

    private static Button Which(string text, string tooltip) => new() { Text = text, TooltipText = tooltip, ToggleMode = true, FocusMode = FocusModeEnum.None };

    private void MakeCamera()
    {
        foreach (var control in new Control[] { _set, _aim, _lens, _lean, _back, _swap, _frameIt, _blender })
            _cameraBar.AddChild(control);
        MakeMove();
        _set.Pressed += () => SetCamera(Input.IsKeyPressed(Key.Shift));
        _back.Pressed += () => _pane.Return();
        _swap.Pressed += () =>
        {
            _pane.Swap();
            _pane.Take();
        };
        _frameIt.Pressed += _pane.Outside.Frame;
        _aim.ItemSelected += i =>
        {
            _aimChoice = i switch { 0 => default, 1 => new ShotAimChoice(IsSpot: true), _ => new ShotAimChoice(Who: _aims[(int)i - 2]) };
            ShowTick();
        };
        _lens.ValueChanged += to => Turn(f => f.SetLens((float)to));
        _lean.ValueChanged += to => Turn(f => f.SetLean((float)to));
        foreach (var box in new[] { _lens, _lean })
            box.GetLineEdit().TextSubmitted += _ => Callable.From(_pane.Take).CallDeferred();
        void Turn(Action<ShotFlight> by)
        {
            if (!_isFilling)
                _pane.Fly(by);
        }

        _sharedBar.AddChild(_shared);
        var own = new Button { Text = "Give this one its own", TooltipText = "Makes a copy of the shot for this cinematic, so that what's changed here changes nothing there", FocusMode = FocusModeEnum.None };
        own.Pressed += () => Press(MakeOwn);
        _sharedBar.AddChild(own);

        _which.AddChild(_ofCinematic);
        _which.AddChild(_ofShot);
        _ofCinematic.Pressed += () => ShowPart(false);
        _ofShot.Pressed += () => ShowPart(true);
        ShowPressed();

        _pane.Flown += () => ShowTick();
        _pane.Swapped += () => ShowTick();
        _pane.KeyPressed = OnKey;
        var outside = _pane.Outside;
        outside.KeyPressed = OnKey;
        outside.NameOf = NameOf;
        outside.CanChange = CanChange;
        outside.Flown += ShowPlan;
        outside.KeyPicked += tick => Choose(tick is { } at && _now is { } now ? new CinematicPick(CinematicLane.Camera, now.Shot, at) : null);
        outside.Held += (tick, to) =>
        {
            Hold();
            _tried = to is { } at && _now is { } now && new ShotEdits(_of!.Session, now.Id).Try(r => ShotEdits.Put(r, tick, at - now.Play.Stage.Origin)) is { } camera && _tab.State.Plugins.TryGet<ShotRecord>(now.Id) is { } its ? (now.Id, its with { Camera = camera }) : null;
            ShowTick();
        };
        outside.Moved += (tick, to) =>
        {
            if (_now is not { } now)
                return;
            EditKeys(now.Shot, e =>
            {
                e.Put(tick, to - now.Play.Stage.Origin);
                return new CinematicPick(CinematicLane.Camera, now.Shot, tick);
            });
        };
    }

    // ---- What's worked on -------------------------------------------------------------------------------------------------------------

    /// <summary>The composed shot that one of the cinematic's is, or null for a baked one.</summary>
    private RecordId? ComposedAt(int shot) => _timeline is { } timeline && shot >= 0 && shot < timeline.Cinematic.Shots.Count ? timeline.Cinematic.Shots[shot].Shot : null;

    /// <summary>Whether a composed shot is one of the cinematic's, or a move is what one of them has its camera go by.</summary>
    public bool Plays(RecordId shot) => _timeline?.Cinematic.Shots.Any(s => s.Shot == shot || shot.Type == RecordTypes.CameraMove && s.Shot is { } its && _tab.State.Plugins.TryGet<ShotRecord>(its)?.Camera.Move == shot) == true;

    private bool Has(CinematicPick pick)
    {
        if (_timeline is not { } timeline)
            return false;
        if (!IsOfShot(pick))
            return CinematicEdits.Has(timeline.Cinematic, pick);
        if (ComposedAt(pick.Shot) is not { } shot || _tab.State.Plugins.TryGet<ShotRecord>(shot) is not { } record)
            return false;
        if (pick.IsMove)
            return record.Camera.Move is not null;
        if (pick.Lane == CinematicLane.Shakes)
            return record.Camera.Shakes?.Any(s => s.Tick == pick.At) == true;
        if (pick.Lane == CinematicLane.Effects)
            return record.Effects?.Any(e => e.Key == pick.Who) == true;
        if (pick.Lane == CinematicLane.Weather)
            return pick.IsLightning ? record.Weather?.Lightning?.Any(l => l.Tick == pick.At) == true : record.Weather?.Path.Any(k => k.Tick == pick.At) == true;
        if (pick.Lane == CinematicLane.Camera)
            return record.Camera.Move is null && record.Camera.Path.Any(k => k.Tick == pick.At);
        return record.Cast.FirstOrDefault(m => m.Key == pick.Who) is { } member && pick.Part switch
        {
            ShotCastPart.Mark => member.Path.Any(k => k.Tick == pick.At),
            ShotCastPart.Cue => member.Cues?.Any(k => k.Tick == pick.At) == true,
            ShotCastPart.Hold => member.Holds?.Any(k => k.Tick == pick.At) == true,
            _ => true,
        };
    }

    /// <summary>Which of the shots the camera's and the cast's lanes are of: the composed one that's chosen, or else the one at the playhead.</summary>
    private int ShotOfLanes(CinematicTimeline timeline, CinematicPick? here) =>
        here is { Lane: CinematicLane.Shots or CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Cast } chosen && ComposedAt(chosen.Shot) is not null ? chosen.Shot : timeline.ShotAt(_tick);

    private void ShowLanes(CinematicTimeline timeline, CinematicPick? here)
    {
        var keys = KeysFor(timeline, here);
        _canvas.Show(timeline, here, keys, CastFor(keys), MostOf(timeline), ExtrasOf(timeline), CinematicSounds.SpotsOf(timeline, LengthOf));
        _canvas.Air = AirOf(keys);
        ShowNames();
        KeepInSight();
    }

    /// <summary>The keys that the camera's lane has: those of the composed shot that's chosen, or else at the playhead.</summary>
    private ShotKeys? KeysFor(CinematicTimeline timeline, CinematicPick? here)
    {
        var shot = ShotOfLanes(timeline, here);
        return shot < 0 || shot >= timeline.Cinematic.Shots.Count || timeline.Cinematic.Shots[shot].Shot is not { } id || _tab.State.Plugins.TryGet<ShotRecord>(id) is not { } record ? null
            : new ShotKeys(_tried is { } tried && tried.Shot == id ? tried.Record : record, shot, timeline.Shots[shot].Drawn, who => record.Cast.FirstOrDefault(m => m.Key == who) is not { } member || IsThere(member), record.Camera.Move is { } move ? CameraMove.For(_tab.State.Plugins, move) : null);
    }

    /// <summary>Has the lane be another shot's, as what's chosen or the playhead has gone to one.</summary>
    private void FollowLane()
    {
        if (_canvas.Lanes.Timeline is not { } timeline || !_canvas.Lanes.HasCamera)
            return;
        var shot = ShotOfLanes(timeline, Here);
        var now = ComposedAt(shot) is null ? -1 : shot;
        if ((_canvas.Lanes.Camera?.Shot ?? -1) == now)
            return;
        ShowLanes(timeline, Here);
        _names.QueueRedraw();
        ShowShared();
    }

    /// <summary>Whether one of a cast is there, with the party of the editor's game.</summary>
    private bool IsThere(ShotMember member) => ShotActor.IsThereIn(_tab.State.Plugins, member, Party);

    /// <summary>What one of the cast of the shot that's worked on is called.</summary>
    private string NameOf(string key) => ShotCast.NameOf(_tab.State.Catalog, (_canvas.Lanes.Camera?.Record ?? _now?.Play.Shot)?.Cast ?? [], key);

    /// <summary>Has the picture's camera and cast be the record's, or what it's tried as, before it's posed.</summary>
    private void BeforePose(CinematicTimeline timeline, CinematicMoment now, int shot)
    {
        if (_flownIn != shot)
            _pane.Return(isTold: false);
        _flownIn = shot;
        Set(_screen!.Composed, now.Shot);
        if (now.Leaving is { } leaving)
            Set(_screen.ComposedLeaving, leaving.Shot);
        (_screen.IsWorkedOnLeaving, _screen.Through) = (now.Leaving?.Shot == shot, _pane.Flight?.View);

        void Set(ComposedView? view, int which)
        {
            if (view is not null && timeline.Cinematic.Shots[which].Shot is { } id)
                view.Set(_tab.State.Plugins, _tried is { } tried && tried.Shot == id ? tried.Record : _tab.State.Plugins.TryGet<ShotRecord>(id) ?? view.Play.Shot);
        }
    }

    /// <summary>Shows what there is to do to the camera of the shot at the playhead, and it from outside.</summary>
    private void ShowCamera(CinematicTimeline? timeline, int shot)
    {
        if (timeline is null || (_screen?.IsWorkedOnLeaving == true ? _screen.ComposedLeaving : _screen?.Composed) is not { } view || ComposedAt(shot) is not { } id)
        {
            _now = null;
            _pane.Show(null, null, default, 0);
            ShowPlan();
            return;
        }
        var tick = Math.Clamp((timeline.PosedAt(shot, _tick) ?? 1) - 1, 1, Math.Max(1, timeline.Shots[shot].Drawn));
        _now = (shot, id, view.Play, tick);
        if (_diagram is not { } was || was.Play != view.Play || was.Shot != shot || was.Last != timeline.Shots[shot].Drawn)
        {
            var keys = new ShotKeys(view.Play.Shot, shot, timeline.Shots[shot].Drawn, who => view.Play.Cast.FirstOrDefault(a => a.Key == who)?.IsThere != false, view.Play.Move);
            _diagram = (view.Play, shot, timeline.Shots[shot].Drawn, new ShotDiagram(view.Play, keys));
        }
        ShowPicked();
        _pane.Show(view, _diagram.Value.Diagram, view.Play.ViewAt(tick), tick);
        ShowPlan();
    }

    /// <summary>Has the key or whoever's chosen be picked from outside too.</summary>
    private void ShowPicked()
    {
        var isHere = Here is { } here && here.Shot == _now?.Shot;
        _pane.Outside.Picked = isHere && Here is { Lane: CinematicLane.Camera, IsMove: false } key ? key.At : null;
        _pane.Outside.PickedEffect = isHere && Here is { Lane: CinematicLane.Effects, Who: { } effect } ? effect : null;
        _pane.Outside.Choose(isHere ? Chosen : [], isHere && Here is { Lane: CinematicLane.Cast, Who: { } who } && MarkOf(who) is { } mark ? (who, mark) : null);
    }

    private List<string> _aims = [];

    /// <summary>Says what setting the camera now would do, and what it would have it aimed at.</summary>
    private ShotAimed Plan(ShotPlay play, int tick, ShotView view)
    {
        if (_aimChoice.Who is { } who && play.Cast.All(a => a.Key != who || !a.IsThere))
            _aimChoice = default;
        var aimed = ShotSight.Aimed(play, tick, view, _aimChoice);
        _plans = ShotSight.PlanOf(play, tick, view, aimed);
        return aimed;
    }

    private void ShowPlan()
    {
        var canChange = _of?.WhyNot is null;
        var aimed = default(ShotAimed);
        _plans = null;
        // While a shot's still being made, the picture is another's.
        if (_now is { } now && _waitsFor is null && _pane.ViewOf(now.Play, now.Tick) is { } view)
        {
            // A move has no keys to plan any of.
            if (now.Play.Shot.Camera.Move is null)
                aimed = Plan(now.Play, now.Tick, view);
            _isFilling = true;
            (_lens.Value, _lean.Value) = (view.Fov, view.Roll);
            _isFilling = false;
            _lens.Editable = _lean.Editable = !_pane.IsOutside;
            FillAims(now.Play);
        }
        _cameraBar.Visible = _plan.Visible = _canvas.Lanes.HasCamera && !_isPlaying;
        var going = _isPlaying ? null : ShowGoing(canChange);
        // What there is to do to the cast has the room of the camera's boxes while one of them's chosen.
        foreach (var control in new Control[] { _set, _aim, _lens, _lean })
            control.Visible = canChange && _plans is not null && (going is null || control == _set);
        _back.Visible = _pane.Flight is not null && !_pane.IsOutside;
        _swap.Visible = _blender.Visible = _now is not null;
        _frameIt.Visible = _pane.IsOutside;
        (_swap.Text, _swap.TooltipText) = _pane.IsOutside ? ("Its picture", "What the shot shows, large (F6)") : ("From outside", "The place from outside, large, with the way the camera goes and its keys to move (F6)");
        var isFlown = _pane.Flight is not null || _pane.IsOutside;
        var text = _plans is not { } plan ? ComposedAt(_canvas.Lanes.Timeline?.ShotAt(_tick) ?? -1) is null ? "This shot's camera is its animation's, and can't be set."
                : going ?? (MoveHere is not { } move ? "" : isFlown && canChange ? ShotEdits.WhyNoKeys(move.Id) : $"The camera goes by {ShotEdits.NameOf(move.Id)}, made in Blender. Blender… writes the shot out again, brings in a newer one, or goes back to keys.")
            : !canChange ? _of!.WhyNot!
            : going is not null ? going
            : isFlown ? $"F4: {Lower(plan.Says(NameOf))}"
            : "Drag the picture, or V and then W, A, S, D, to fly from here. F4 sets the camera to what's seen.";
        (_plan.Text, _plan.TooltipText) = (text, text);
        _plan.AddThemeColorOverride("font_color", (isFlown || going is not null) && canChange ? Lit : Dim);
        _pane.Aimed = aimed;

        static string Lower(string says) => char.ToLowerInvariant(says[0]) + says[1..];
    }

    private void FillAims(ShotPlay play)
    {
        var aims = play.Cast.Select(a => a.Key).ToList();
        if (!aims.SequenceEqual(_aims) || _aim.ItemCount != aims.Count + 2)
        {
            _aims = aims;
            _aim.Clear();
            _aim.AddItem("Aim at who's there");
            _aim.AddItem("Aim at the spot");
            foreach (var actor in play.Cast)
                _aim.AddItem("");
        }
        for (var i = 0; i < play.Cast.Count; i++)
        {
            _aim.SetItemText(i + 2, $"Aim at {NameOf(play.Cast[i].Key)}{(play.Cast[i].IsThere ? "" : ", who isn't there")}");
            _aim.SetItemDisabled(i + 2, !play.Cast[i].IsThere);
        }
        _aim.Select(_aimChoice.IsSpot ? 1 : _aimChoice.Who is { } who ? _aims.IndexOf(who) + 2 : 0);
    }

    // ---- Changing it -------------------------------------------------------------------------------------------------------------------

    /// <summary>Has the shot's camera at the playhead be what's seen in the large view.</summary>
    /// <param name="spot">Whether it's aimed at the spot, whoever is there.</param>
    public void SetCamera(bool spot = false)
    {
        if (!CanChange())
            return;
        if (HasNoKeys())
            return;
        Hold();
        _pane.Outside.FinishNudging();
        if (_now is not { } now || _waitsFor is not null || _pane.ViewOf(now.Play, now.Tick) is not { } view)
        {
            _tab.Say(_waitsFor is not null ? "The shot is still being read." : "The shot at the playhead has its camera in its animation. A new one of your own, by + Shot, has one that's set here.");
            return;
        }
        var plan = ShotSight.PlanOf(now.Play, now.Tick, view, ShotSight.Aimed(now.Play, now.Tick, view, spot ? new ShotAimChoice(IsSpot: true) : _aimChoice));
        if (!plan.IsChange)
        {
            _tab.Say($"{plan.Says(NameOf)}.");
            _pane.Return();
            return;
        }
        var says = plan.Says(NameOf);
        EditKeys(now.Shot, e =>
        {
            e.Set(plan);
            return new CinematicPick(CinematicLane.Camera, now.Shot, plan.Tick);
        }, () =>
        {
            _pane.Return();
            _tab.Say($"{says}. Ctrl+Z takes it back.");
        });
    }

    /// <summary>Makes an edit to a composed shot's camera, having asked first where something else plays the shot.</summary>
    /// <param name="edit">The edit, which says what's chosen after.</param>
    /// <param name="then">What's done once it's made.</param>
    private void EditKeys(int shot, Func<ShotEdits, CinematicPick?> edit, Action? then = null) => _ = BackgroundTask.Report(EditKeysAsync(shot, edit, then));

    private async Task EditKeysAsync(int shot, Func<ShotEdits, CinematicPick?> edit, Action? then)
    {
        if (!CanChange() || ComposedAt(shot) is not { } id)
        {
            PutBack();
            return;
        }
        var (cinematic, session) = (_of!.Cinematic, _of.Session);
        var here = new ShotUse(cinematic, shot);
        ShotUse? own = null;
        if (!_forAll.Contains(id) && ShotEdits.Others(session.Catalog, id, here) is { } others)
        {
            const string Own = "Give this one its own", All = "Change it for all", Leave = "Leave it";
            var answer = await ModDialogs.Ask(GetWindow(), "Something else plays this shot", $"{char.ToUpperInvariant(others[0])}{others[1..]} plays it too. This one can have a copy of its own, and the rest stay as they are.", Own, All, Leave);
            // Another cinematic may be shown by then, or the shot gone.
            if (!IsInstanceValid(this) || _of is null || _of.Cinematic != cinematic || _of.Session != session || ComposedAt(shot) != id)
                return;
            if (answer is null or Leave)
            {
                PutBack();
                return;
            }
            if (answer == All)
                _forAll.Add(id);
            else
                own = here;
        }
        if (Do(() => edit(new ShotEdits(session, id, own))))
            then?.Invoke();
    }

    /// <summary>What was held is where the record has it.</summary>
    private void PutBack()
    {
        (_tried, _held) = (null, null);
        Redraw(_timeline, Here is { } here && Has(here) ? here : null);
        ShowTick();
    }

    private void DropKey(CinematicDrag drag)
    {
        if (drag.Bar.Pick.IsMove)
            DropMove(drag);
        else
            MoveKey(drag);
    }

    private void MoveKey(CinematicDrag drag) => EditKeys(drag.Bar.Pick.Shot, e =>
    {
        e.Move(drag.Bar.Pick.At, drag.KeyTick);
        return drag.Bar.Pick with { At = drag.KeyTick };
    });

    private void CopyKey(CinematicPick key)
    {
        if (HasNoKeys())
            return;
        if (_now is not { } now || now.Shot != key.Shot || ShotKeys.KeyAt(now.Play.Shot.Camera.Path, now.Tick) is not null)
        {
            _tab.Say("Put the playhead where the copy's to be, in the same shot and where there's no key yet.");
            return;
        }
        EditKeys(key.Shot, e =>
        {
            e.Copy(key.At, now.Tick);
            return key with { At = now.Tick };
        });
    }

    private void SetWay(ShotKeyWay way)
    {
        if (HasNoKeys())
            return;
        if (Here is not { Lane: CinematicLane.Camera } key)
        {
            _tab.Say("Choose one of the camera's keys first: [ and ] go from one to the next.");
            return;
        }
        EditKeys(key.Shot, e =>
        {
            e.SetWay(key.At, way);
            return key;
        });
    }

    /// <summary>Chooses the camera's next key, or the one before, and goes to it.</summary>
    private void GoToKey(int way)
    {
        Hold();
        if (_canvas.Lanes is not { Camera: { } camera, Timeline: { } timeline })
            return;
        // The one thing there is to go to.
        if (camera.Move is not null)
        {
            var its = CinematicPick.MoveOf(camera.Shot);
            Choose(its);
            GoTo(its);
            return;
        }
        var from = Here is { Lane: CinematicLane.Camera } key ? key.At : _tick - timeline.Shots[camera.Shot].First + 1;
        if (camera.Beside(from, way) is not { } next)
            return;
        var pick = new CinematicPick(CinematicLane.Camera, camera.Shot, next.Tick);
        Choose(pick);
        GoTo(pick);
    }

    private void AddKeyLines(CinematicPick key, Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (key.IsMove)
            AddMoveLines(key.Shot, add);
        if (key.IsMove || _canvas.Lanes.Camera?.At(key.At) is not { } mark)
            return;
        foreach (var (way, says, press) in new[] { (ShotKeyWay.Eased, "Come to it gently", Key.Key1), (ShotKeyWay.Steady, "Come to it at a steady speed", Key.Key2), (ShotKeyWay.Cut, "Cut to it", Key.Key3) })
        {
            add(says, () => SetWay(way), press, 0);
            menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
            menu.SetItemChecked(menu.ItemCount - 1, mark.Way == way);
        }
        menu.AddSeparator();
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    /// <summary>A key of the keyboard that's for the camera. Whether it was.</summary>
    private bool OnCameraKey(InputEventKey key)
    {
        if (!_canvas.Lanes.HasCamera)
            return false;
        if (OnShakeKey(key))
            return true;
        switch (key.Keycode)
        {
            case Key.F4 when !key.Echo:
                SetCamera(key.ShiftPressed);
                return true;
            case Key.F6 when !key.Echo && _now is not null:
                _pane.Swap();
                _pane.Take();
                return true;
            case Key.V when !key.Echo && _now is not null:
                Hold();
                _pane.Take();
                return true;
            case Key.G when !key.Echo && _now is not null:
                var next = _aim.Selected;
                do
                    next = (next + 1) % _aim.ItemCount;
                while (_aim.IsItemDisabled(next));
                _aim.Select(next);
                _aim.EmitSignal(OptionButton.SignalName.ItemSelected, next);
                return true;
            case Key.P when !key.Echo:
                ShowPlace();
                return true;
            case Key.Bracketleft:
                GoToKey(-1);
                return true;
            case Key.Bracketright:
                GoToKey(1);
                return true;
            case Key.Key1 or Key.Key2 or Key.Key3 when !key.Echo:
                SetWay(key.Keycode switch { Key.Key1 => ShotKeyWay.Eased, Key.Key2 => ShotKeyWay.Steady, _ => ShotKeyWay.Cut });
                return true;
            // From the views back to the lanes, once they've nothing of their own to let go of.
            case Key.Escape when _pane.HasKeys && !_isPlaying:
                _canvas.GrabFocus();
                return true;
            default:
                return false;
        }
    }

    // ---- One that others play ------------------------------------------------------------------------------------------------------------

    /// <summary>Says where else the shot that's worked on is played, before anything's changed in it.</summary>
    private void ShowShared()
    {
        var others = _of is { WhyNot: null } && _canvas.Lanes.Camera is { } camera && ComposedAt(camera.Shot) is { } shot ? ShotEdits.Others(_tab.State.Catalog, shot, new ShotUse(_of.Cinematic, camera.Shot)) : null;
        _sharedBar.Visible = others is not null;
        if (others is not null)
            _shared.Text = _shared.TooltipText = $"{char.ToUpperInvariant(others[0])}{others[1..]} plays this shot too, so what's changed in it changes there.";
    }

    private void MakeOwn()
    {
        if (_canvas.Lanes.Camera is not { Shot: var shot } || ComposedAt(shot) is not { } id || _of is null)
            return;
        Do(() =>
        {
            new ShotEdits(_of.Session, id, new ShotUse(_of.Cinematic, shot)).MakeOwn();
            return new CinematicPick(CinematicLane.Shots, shot);
        });
    }

    // ---- Its own fields, and a new one ------------------------------------------------------------------------------------------------------

    private void ShowPart(bool ofShot)
    {
        _showsShot = ofShot;
        ShowPressed();
        ShowFields();
    }

    private void ShowPressed()
    {
        _ofShot.SetPressedNoSignal(_showsShot);
        _ofCinematic.SetPressedNoSignal(!_showsShot);
    }

    /// <summary>Has the fields be the composed shot's own: its place, hour, weather and the rest.</summary>
    private void ShowPlace()
    {
        if (_canvas.Lanes.Camera is not { Shot: var shot })
        {
            _tab.Say("The shot at the playhead has its place in its animation.");
            return;
        }
        Choose(new CinematicPick(CinematicLane.Shots, shot));
        ShowPart(true);
    }

    /// <summary>Offers every chunk and scene for a new shot to be in, those that the cinematic's other shots are in first.</summary>
    private void PickPlace(int at, Control under)
    {
        var catalog = _tab.State.Catalog;
        var search = new LinkSearch(catalog, [RecordTypes.Chunk, RecordTypes.Scene]);
        var first = (_timeline?.Cinematic.Shots ?? []).Select(s => s.Shot).OfType<RecordId>().Select(s => catalog.Plugins.TryGet<ShotRecord>(s)?.Place).Select(p => p?.Chunk ?? p?.Scene).OfType<RecordId>().Distinct().ToList();
        Callable.From(() => new PickList(new PickOffer("Where it is: a chunk of the map, or a scene by itself", typed =>
        {
            var found = search.Find(typed, PickList.Most(typed), out var count);
            if (typed.Trim().Length == 0)
                found = [.. first.Select(id => new LinkChoice(id, RecordNames.Of(catalog, id), $"where another of its shots is · {id}")), .. found.Where(c => !first.Contains(c.Id))];
            return ([.. found.Select(c => new PickItem(c.Id.ToString(), c.Name, c.Detail))], count);
        }, place => Callable.From(() =>
        {
            var id = RecordId.Parse(place);
            _showsShot = true;
            ShowPressed();
            Do(() => new CinematicPick(CinematicLane.Shots, _of!.NewShot(at, id, ShotOpening.Of(_tab.State.Plugins, id)).At));
            if (Here is { Lane: CinematicLane.Shots } shot)
                GoTo(shot);
            _canvas.GrabFocus();
        }).CallDeferred()), _ => null).Open(under)).CallDeferred();
    }
}
