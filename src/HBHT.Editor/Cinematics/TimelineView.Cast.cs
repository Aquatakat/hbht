using System.Globalization;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// A composed shot's cast (docs/systems/editor.md#a-composed-shots-cast): putting them in, their rows, and what they're sent to and have to do. What each does is ShotGo's, ShotCues' and ShotEdits'.
public sealed partial class TimelineView
{
    private readonly Button _someone = Act("+ Someone", "Put in someone, or one of the party, on the ground in the middle of the view (Shift+Insert)"),
        _thing = Act("+ Thing", "Put in a thing, on the ground in the middle of the view (Ctrl+Insert)"),
        _send = Act("Send there", "Have whoever's chosen set off at the playhead for the middle of the view, at their own walk (B; Ctrl+B has them there by the playhead)"),
        _putThere = Act("Put there", "Have whoever's chosen be in the middle of the view at once, from the playhead on (Shift+B)"),
        _does = Act("Do…", "Pick what they do from the playhead on, or of a cue that's chosen, what it is (Y)"),
        _holds = Act("Hold…", "Pick what they hold from the playhead on, or None to have them put it away (H)"),
        _atWalk = Act("", "Have this way take as long as it takes them at their own walk, with what they do after it as much sooner or later (4)"),
        _atRun = Act("", "Have this way take as long as it takes them at their own run, with what they do after it as much sooner or later (5)");
    private readonly HBoxContainer _naming = new() { Visible = false };
    private readonly LineEdit _called = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "What the shot calls them, which its camera aims at them by (F2)" };

    // Who's chosen beside the one whose lane is open, to be moved with them.
    private readonly List<string> _others = [];
    // What the actors' scenes are read from: the same while no file has changed, so that an edit reads none again.
    private PluginSet? _assets;
    private IReadOnlyList<ShotGoPlan> _goes = [];
    private (System.Numerics.Vector3 Spot, System.Numerics.Vector3 Eye)? _spot;
    private MapGround? _ground;
    private Preview_? _shows;

    /// <summary>Something that someone might do, being shown over and over.</summary>
    private sealed record Preview_(int From, int Length, ShotView? Through)
    {
        public double Clock { get; set; }
    }

    private static Button Act(string text, string tooltip) => new() { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None };

    private void MakeCast()
    {
        foreach (var (button, act) in new (Button, Action)[]
        {
            (_someone, () => PickSomeone(isThing: false)), (_thing, () => PickSomeone(isThing: true)), (_send, () => Send(ShotGoWay.SetOff)), (_putThere, () => Send(ShotGoWay.AtOnce)), (_does, PickCue), (_holds, PickHold),
            (_atWalk, () => SetPace(isRun: false)), (_atRun, () => SetPace(isRun: true)),
        })
        {
            // The view's keys stay its own.
            button.Pressed += act;
            _cameraBar.AddChild(button);
        }
        _naming.AddChild(new Label { Text = "Called" });
        _naming.AddChild(_called);
        _side.AddChild(_naming);
        _called.TextSubmitted += _ =>
        {
            Rename();
            _canvas.GrabFocus();
        };
        _called.FocusExited += Rename;
        _called.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape })
                return;
            _called.Text = ShortOf(Here?.Who ?? "");
            _canvas.GrabFocus();
            _called.AcceptEvent();
        };
        _fields.ElementRenamed += now =>
        {
            // It's chosen still, under its new name or tick.
            if (_canvas.Lanes.Cast is not { } cast)
                return;
            if (now.Parent?.Text == "cast")
                Choose(CinematicPick.Of(cast.Shot, now.Name));
            else if (now.Parent?.Text == "effects")
                Choose(CinematicPick.EffectOf(cast.Shot, now.Name));
            else if (int.TryParse(now.Name, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var tick) && now.Parent is { } list)
                Choose(list.Text == "camera.shakes" ? new CinematicPick(CinematicLane.Shakes, cast.Shot, tick) : list.Text == "camera.path" ? new CinematicPick(CinematicLane.Camera, cast.Shot, tick)
                    : list.Text is "weather.path" or "weather.lightning" ? CinematicPick.AirOf(cast.Shot, tick, list.Name == "lightning")
                    : list is { Name: not ("looks" or "expressions"), Parent: { Parent.Text: "cast" } of } ? new CinematicPick(CinematicLane.Cast, cast.Shot, tick, of.Name, list.Name switch { "path" => ShotCastPart.Mark, "cues" => ShotCastPart.Cue, _ => ShotCastPart.Hold }) : Here);
        };

        _names.MouseFilter = MouseFilterEnum.Stop;
        _names.GuiInput += OnNames;
        _pane.PersonPicked += PickPerson;
        var outside = _pane.Outside;
        outside.PersonPicked += PickPerson;
        outside.GroundOf = GroundFor;
        outside.MovedWith = MarksWith;
        outside.MarkPicked += (who, tick, adds) =>
        {
            if (adds)
                PickPerson(who, true);
            else if (_now is { } now)
                Choose(new CinematicPick(CinematicLane.Cast, now.Shot, tick, who, ShotCastPart.Mark));
        };
        outside.Said += text => _tab.Say(text);
        outside.CastHeld += puts => TryCast(puts is null ? null : r => ShotEdits.Put(r, puts));
        outside.CastMoved += puts => EditCast(e =>
        {
            e.Put(puts);
            return Here;
        });
        outside.CastTurning += turn => TryCast(turn is not { } to ? null : r => ShotEdits.Turn(r, [to]));
        outside.CastTurned += turn => EditCast(e =>
        {
            e.Turn([turn]);
            return Here;
        });
    }

    // ---- Who's worked on ---------------------------------------------------------------------------------------------------------------

    /// <summary>Whose rows are chosen, the one that's open first.</summary>
    internal IReadOnlyList<string> Chosen => Here is { Lane: CinematicLane.Cast, Who: { } who } ? [who, .. _others.Where(o => o != who)] : [];

    /// <summary>Whether something that's chosen is of a composed shot itself.</summary>
    private static bool IsOfShot(CinematicPick pick) => pick.Lane is CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Cast;

    /// <summary>The party of the editor's game.</summary>
    private ScriptCast Party
    {
        get
        {
            var game = _tab.State.Game?.Game;
            if (_party.Cast is null || _party.Of != game)
                _party = (game, ScriptCast.Of(game ?? GameState.NewGame(_tab.State.Plugins)));
            return _party.Cast;
        }
    }

    /// <summary>The cast's rows for the shot whose keys the camera's lane has.</summary>
    private ShotCast? CastFor(ShotKeys? keys)
    {
        if (keys is null)
            return null;
        _assets ??= _tab.State.Plugins;
        return new ShotCast(_tab.State.Plugins, keys.Record, keys.Shot, keys.Last, Party, _assets, _canvas.Lanes.Cast);
    }

    /// <summary>How many the largest cast of the cinematic's shots has.</summary>
    private int MostOf(CinematicTimeline timeline) => timeline.Cinematic.Shots.Select(s => s.Shot).OfType<RecordId>().Distinct().Select(s => _tab.State.Plugins.TryGet<ShotRecord>(s)?.Cast.Count ?? 0).DefaultIfEmpty().Max();

    private string NameOfAny(RecordId id) => RecordNames.Of(_tab.State.Catalog, id);

    /// <summary>What someone's called without the mod's own name before it.</summary>
    private static string ShortOf(string key) => key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..];

    private void PickPerson(string who, bool adds)
    {
        if (_now is { } now)
            Choose(now.Shot, who, adds);
    }

    /// <summary>Chooses someone, or with those that are already, or lets go of them again.</summary>
    private void Choose(int shot, string who, bool adds)
    {
        if (!adds || Chosen is not [var first, ..] || Here!.Value.Shot != shot)
        {
            _others.Clear();
            Choose(CinematicPick.Of(shot, who));
            ShowChosen();
            return;
        }
        if (who == first)
        {
            // The next of them has the open row.
            if (_others.Count == 0)
                return;
            var next = _others[0];
            var rest = _others.Skip(1).ToList();
            Choose(CinematicPick.Of(shot, next));
            _others.AddRange(rest);
        }
        else if (!_others.Remove(who))
        {
            _others.Add(who);
        }
        ShowChosen();
    }

    /// <summary>Has those that are chosen be seen to be, wherever they are.</summary>
    private void ShowChosen()
    {
        _canvas.Also = _others;
        _names.QueueRedraw();
        ShowPicked();
        ShowPlan();
        Say();
    }

    private void ChooseEveryone()
    {
        if (_canvas.Lanes.Cast is not { Lanes.Count: > 0 } cast)
            return;
        var first = Here is { Lane: CinematicLane.Cast, Who: { } who } ? who : cast.Lanes[0].Key;
        Choose(cast.Shot, first, adds: false);
        _others.AddRange(cast.Lanes.Select(l => l.Key).Where(k => k != first));
        ShowChosen();
    }

    /// <summary>Goes on to the next of the cast, or with Shift takes them in as well.</summary>
    private void GoToNext(bool adds)
    {
        if (_canvas.Lanes.Cast is not { Lanes: { Count: > 0 } lanes } cast)
        {
            _tab.Say("There's no one in the shot yet: + Someone puts them in.");
            return;
        }
        var at = Here is { Lane: CinematicLane.Cast, Who: { } who } ? lanes.ToList().FindIndex(l => l.Key == who) : -1;
        if (!adds)
        {
            Choose(cast.Shot, lanes[(at + 1) % lanes.Count].Key, adds: false);
            return;
        }
        if (Enumerable.Range(1, lanes.Count).Select(i => lanes[(at + i) % lanes.Count].Key).FirstOrDefault(k => !Chosen.Contains(k)) is { } next)
            Choose(cast.Shot, next, adds: true);
    }

    /// <summary>The next thing on the open row, or the one before, and goes to it.</summary>
    private void GoAlong(int way)
    {
        Hold();
        if (_canvas.Lanes is not { Cast: { } cast, Timeline: { } timeline } || Here is not { Who: { } who } here || cast.Of(who) is not { } lane)
            return;
        var all = lane.All.ToList();
        var from = here.Part == ShotCastPart.Member ? -1 : all.IndexOf((here.Part, here.At));
        var next = from >= 0 ? from + way : way > 0 ? all.FindIndex(k => k.Tick >= _tick - timeline.Shots[cast.Shot].First + 1) : all.FindLastIndex(k => k.Tick < _tick - timeline.Shots[cast.Shot].First + 1);
        if (next < 0 || next >= all.Count)
            return;
        var pick = new CinematicPick(CinematicLane.Cast, cast.Shot, all[next].Tick, who, all[next].Part);
        Choose(pick);
        GoTo(pick);
    }

    // ---- The names beside the lanes --------------------------------------------------------------------------------------------------------

    private void DrawCastNames()
    {
        if (_canvas.Lanes is not { HasCamera: true } lanes)
            return;
        var font = GetThemeDefaultFont();
        var wide = _names.Size.X - 4;
        if (lanes.Cast is not { Lanes.Count: > 0 } cast)
        {
            _names.DrawString(font, new Vector2(2, lanes.TopOf(CinematicLane.Cast) + 14), "Cast", HorizontalAlignment.Left, wide, 12, Dim);
            return;
        }
        foreach (var row in lanes.Rows)
        {
            var isChosen = Chosen.Contains(row.Who);
            if (isChosen)
                _names.DrawRect(new Rect2(0, row.Y, _names.Size.X, row.High - 1), new Color(0.55f, 0.76f, 1, row.IsOpen ? 0.3f : 0.2f));
            else if (row.IsOpen)
                _names.DrawRect(new Rect2(0, row.Y, _names.Size.X, row.High - 1), new Color(1, 1, 1, 0.06f));
            var isThere = cast.Lanes[row.At].IsThere;
            _names.DrawString(font, new Vector2(4, row.Y + 13), NameOf(row.Who), HorizontalAlignment.Left, wide - 4, 12, !isThere ? Dim with { A = 0.4f } : isChosen ? Colors.White : Dim with { A = 0.85f });
            if (!row.IsOpen)
                continue;
            _names.DrawString(font, new Vector2(10, row.Y + CinematicLanes.MarksHigh + 12), isThere ? "does" : "isn't there", HorizontalAlignment.Left, wide - 10, 10, Dim);
            if (isThere)
                _names.DrawString(font, new Vector2(10, row.Y + CinematicLanes.MarksHigh + CinematicLanes.CuesHigh + 10), "holds", HorizontalAlignment.Left, wide - 10, 10, Dim);
        }
        // How many there are past those in sight.
        var (over, under) = lanes.Hidden;
        var top = lanes.TopOf(CinematicLane.Cast);
        foreach (var (many, y, says) in new[] { (over, top + 13, "▲"), (under, top + lanes.HeightOf(CinematicLane.Cast) - 5, "▼") })
        {
            if (many > 0)
                _names.DrawString(font, new Vector2(0, y), string.Create(CultureInfo.InvariantCulture, $"{says}{many}"), HorizontalAlignment.Right, wide, 11, Lit);
        }
    }

    private void OnNames(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } press || _canvas.Lanes is not { Cast: { } cast } lanes)
            return;
        switch (press.ButtonIndex)
        {
            case MouseButton.WheelUp or MouseButton.WheelDown:
                if (lanes.ScrollCast(press.ButtonIndex == MouseButton.WheelUp ? -1 : 1))
                {
                    _canvas.Moved();
                    _names.QueueRedraw();
                }
                break;
            case MouseButton.Left or MouseButton.Right when lanes.At(0, press.Position.Y).Who is { } who:
                _canvas.GrabFocus();
                if (press.ButtonIndex == MouseButton.Left || !Chosen.Contains(who))
                    Choose(cast.Shot, who, press.ShiftPressed || press.CtrlPressed);
                if (press.ButtonIndex == MouseButton.Right)
                    ShowMenu(new CinematicHit(CinematicLane.Cast, CinematicPart.None, null, _tick, who), press.Position - new Vector2(_names.Size.X, 0));
                else if (press.DoubleClick)
                    FocusName();
                break;
            default:
                return;
        }
        _names.AcceptEvent();
    }

    // ---- What there is to do ----------------------------------------------------------------------------------------------------------------

    /// <summary>Where on the ground the large view looks, and from where.</summary>
    private (System.Numerics.Vector3, System.Numerics.Vector3)? SpotNow()
    {
        if (_now is not { } now || _waitsFor is not null || _pane.ViewOf(now.Play, now.Tick) is not { } view)
            return null;
        // In a scene by itself, which has no ground, it's level with whoever's chosen or else who's there.
        var by = now.Play.Cast.FirstOrDefault(a => a.Key == Chosen.FirstOrDefault()) ?? now.Play.Cast.FirstOrDefault(a => a.IsThere);
        return ShotGo.SpotOf(now.Play.Stage, view.Eye, view.Aim - view.Eye, by?.At(now.Tick).Feet.Y ?? now.Play.Stage.Origin.Y) is { } spot ? (spot, view.Eye) : null;
    }

    private int LastOf(int shot) => _canvas.Lanes.Timeline!.Shots[shot].Drawn;

    /// <summary>What sending those that are chosen would do, in words, for the line under the picture; or null where that's for the camera.</summary>
    private string? ShowGoing(bool canChange)
    {
        (_goes, _spot) = ([], null);
        var isHere = _now is { } at && Here is { Lane: CinematicLane.Cast } here && here.Shot == at.Shot && Chosen.All(c => at.Play.Cast.Any(a => a.Key == c));
        _someone.Visible = _thing.Visible = canChange && _now is not null;
        foreach (var button in new[] { _send, _putThere, _does, _holds })
            button.Visible = canChange && isHere;
        var walk = canChange && isHere && Here is { Part: ShotCastPart.Mark } mark ? _canvas.Lanes.Cast?.Of(mark.Who)?.Mark(mark.At)?.Walk : null;
        (_atWalk.Visible, _atRun.Visible) = (walk is { Walk: > 0 }, walk is { HasRun: true });
        if (walk is not null)
            (_atWalk.Text, _atRun.Text) = ($"Walk it, {CinematicTimeline.Seconds(walk.Walk > 0 ? walk.TicksAt(walk.Walk) : 0)}", $"Run it, {CinematicTimeline.Seconds(walk.Run > 0 ? walk.TicksAt(walk.Run) : 0)}");
        if (!isHere)
        {
            _pane.Spot = null;
            return ShowEffectGoing(canChange);
        }
        ShowEffectGoing(canChange);
        _spot = SpotNow();
        _pane.Spot = _spot?.Spot;
        if (_spot is not var (spot, _))
            return "There's no ground in the middle of the view for them to go to.";
        var now = _now!.Value;
        _goes = ShotGo.PlanOf(now.Play, Chosen, now.Tick, spot, ShotGoWay.SetOff, LastOf(now.Shot));
        if (!_goes.Any(g => g.IsChange))
            return $"{SaysOf(_goes)}. Look somewhere else, and B sends them there.";
        return SaysOfAll("B", _goes) + SaysOfAll(" Shift+B", ShotGo.PlanOf(now.Play, Chosen, now.Tick, spot, ShotGoWay.AtOnce, LastOf(now.Shot)));

        string SaysOfAll(string key, IReadOnlyList<ShotGoPlan> plans) => $"{key}: {SaysOf(plans)}.";
    }

    private string SaysOf(IReadOnlyList<ShotGoPlan> plans)
    {
        if (plans.Count == 1)
            return plans[0].Says(NameOf(plans[0].Who));
        var at = CinematicTimeline.Seconds(plans[0].Tick);
        return plans[0].Way == ShotGoWay.AtOnce ? $"the {plans.Count} of them are there at {at}, as they stand now" : $"the {plans.Count} of them go there from {at}, as they stand now, the last by {CinematicTimeline.Seconds(plans.Max(p => p.Mark))}";
    }

    /// <summary>Sends those that are chosen to the middle of the view, or puts them there.</summary>
    private void Send(ShotGoWay way)
    {
        if (!CanChange())
            return;
        Hold();
        _pane.Outside.FinishNudging();
        if (Chosen.Count == 0)
        {
            _tab.Say("Choose someone first: N goes from one of the cast to the next, and a click on them does it.");
            return;
        }
        if (!IsHere())
            return;
        if (SpotNow() is not var (spot, _))
        {
            _tab.Say("There's no ground in the middle of the view for them to go to.");
            return;
        }
        var now = _now!.Value;
        var plans = ShotGo.PlanOf(now.Play, Chosen, now.Tick, spot, way, LastOf(now.Shot));
        var says = SaysOf(plans);
        if (!plans.Any(p => p.IsChange))
        {
            _tab.Say($"{says}.");
            return;
        }
        EditCast(e =>
        {
            e.Go(plans);
            return new CinematicPick(CinematicLane.Cast, now.Shot, plans[0].Mark, plans[0].Who, ShotCastPart.Mark);
        }, () => _tab.Say($"{char.ToUpperInvariant(says[0])}{says[1..]}. Ctrl+Z takes it back."));
    }

    /// <summary>Whether the picture's of the shot whose cast is chosen; where it isn't, the playhead goes there.</summary>
    private bool IsHere()
    {
        if (_waitsFor is not null)
        {
            _tab.Say("The shot is still being read.");
            return false;
        }
        if (_now is { } now && Here is { } here && now.Shot == here.Shot && Chosen.All(c => now.Play.Cast.Any(a => a.Key == c)))
            return true;
        if (Here is { } other && _timeline is { } timeline && other.Shot < timeline.Shots.Count)
        {
            GoToTick(timeline.Shots[other.Shot].First);
            _tab.Say("The playhead was in another shot, and is in this one now.");
        }
        return false;
    }

    /// <summary>Makes an edit to the cast of the shot whose lanes are shown.</summary>
    private void EditCast(Func<ShotEdits, CinematicPick?> edit, Action? then = null)
    {
        if (_canvas.Lanes.Cast is { } cast)
            EditKeys(cast.Shot, edit, then);
    }

    /// <summary>Has the picture and the lanes show the shot with something done to it that isn't yet, or with null, as it is.</summary>
    private void TryCast(Action<System.Text.Json.Nodes.JsonObject>? change)
    {
        Hold();
        _tried = change is not null && _now is { } now && new ShotEdits(_of!.Session, now.Id).TryAll(change) is { } record ? (now.Id, record) : null;
        Redraw(_timeline, Here);
        ShowTick();
    }

    // ---- Putting someone in, and taking them out ------------------------------------------------------------------------------------------------

    private void PickSomeone(bool isThing)
    {
        if (!CanChange())
            return;
        Hold();
        if (_now is not { } now || _waitsFor is not null)
        {
            _tab.Say(_waitsFor is not null ? "The shot is still being read." : "The shot at the playhead has its cast in its animation. A new one of your own, by + Shot, has one that's made here.");
            return;
        }
        if (SpotNow() is null)
        {
            _tab.Say("There's no ground in the middle of the view to put them on. Look at some first.");
            return;
        }
        var (plugins, button) = (_tab.State.Plugins, isThing ? _thing : _someone);
        // The party and whoever the cinematic has already come first.
        List<RecordId> first = isThing ? [] : [.. Who.All.Where(w => w != Who.Subject)];
        first.AddRange(_timeline!.Cinematic.Shots.Select(s => s.Shot).OfType<RecordId>().Distinct().SelectMany(s => plugins.TryGet<ShotRecord>(s)?.Cast ?? []).Select(m => isThing ? m.Model : m.Entity).OfType<RecordId>().Where(id => !first.Contains(id)).Distinct());
        List<RecordId> only = isThing ? [.. _tab.State.Catalog.Entries.Select(e => e.Id).Where(id => id.Type is RecordTypes.Scene or RecordTypes.Actor)]
            : [.. Who.All.Where(w => w != Who.Subject), .. plugins.IdsOf(RecordTypes.Entity).Where(id => plugins.TryGet<DbRecord>(id)?.Body is not null)];
        _picks.Link(isThing ? [RecordTypes.Scene, RecordTypes.Actor] : [RecordTypes.Entity, RecordTypes.Who], button, pick => _ = BackgroundTask.Report(AddAsync(now.Id, pick.Id)), "", null, null, first: first, only: only);
    }

    /// <summary>Puts someone in, once their models have been read, which is for another thread.</summary>
    private async Task AddAsync(RecordId shot, RecordId what)
    {
        var (plugins, models, assets, id) = (_tab.State.Plugins, _models!, _assets ?? _tab.State.Plugins, _warmings);
        var look = RecordTypes.Entity == what.Type || Who.Is(what) ? Party.At(what) is { } who ? plugins.TryGet<DbRecord>(who)?.Body?.Actor : null : what;
        _tab.Say("Reading how they look…");
        await Task.Run(() =>
        {
            if (look is not { } its)
                return;
            models.Warm(its);
            ShotCast.Warm(assets, its);
        });
        if (!IsInstanceValid(this) || id != _warmings || _now is not { } now || now.Id != shot || SpotNow() is not var (spot, eye))
            return;
        var at = ShotGo.ClearOf(now.Play, now.Tick, spot, eye);
        var (origin, name) = (now.Play.Stage.Origin, "");
        EditKeys(now.Shot, e =>
        {
            name = e.Add(what, at - origin, new System.Numerics.Vector2(eye.X - at.X, eye.Z - at.Z));
            _others.Clear();
            return CinematicPick.Of(now.Shot, name);
        }, () =>
        {
            _pane.Take();
            _tab.Say($"{NameOf(name)} is in the shot from its start, called {ShortOf(name)}. F2 calls them something else, B sends them where you look, Y has them do something.");
        });
    }

    private void TakeOutChosen()
    {
        if (!IsHere())
            return;
        var (now, whos) = (_now!.Value, Chosen);
        var aimed = whos.Select(w => (Who: w, At: ShotCast.AimedAt(now.Play.Shot.Camera, w))).Where(a => a.At is not null).ToList();
        var names = string.Join(", ", whos.Select(NameOf));
        var says = aimed.Count == 0 ? "" : $" The camera was aimed at {string.Join(", and at ", aimed.Select(a => $"{NameOf(a.Who)} at {a.At}"))}: it looks at where they were instead.";
        if (now.Play.Shot.Effects?.Any(e => e.On is { } on && whos.Contains(on)) == true)
            says += " What burned on them is where they were as it began.";
        EditCast(e =>
        {
            e.TakeOut(whos, (who, tick) => now.Play.Cast.First(a => a.Key == who).AimAt(tick) - now.Play.Stage.Origin,
                key => now.Play.Particles.Effects.First(b => b.Effect.Key == key) is var burst ? burst.PlaceAt(Math.Max(1, burst.Effect.Tick)).At - now.Play.Stage.Origin : default);
            return null;
        }, () =>
        {
            Choose(null);
            _tab.Say($"{names} {(whos.Count == 1 ? "is" : "are")} out of the shot.{says} Ctrl+Z takes it back.");
        });
    }

    private void FocusName()
    {
        if (!_naming.Visible || !CanChange())
            return;
        _called.GrabFocus();
        _called.SelectAll();
    }

    private void Rename()
    {
        if (_isFilling || _isDoing || Here is not { Lane: CinematicLane.Cast, Who: { } who } here || !_naming.Visible || _called.Text == ShortOf(who))
            return;
        var typed = _called.Text;
        _called.Text = ShortOf(who);
        EditCast(e => here with { Who = e.Rename(who, typed) });
    }

    // ---- What they do and hold -------------------------------------------------------------------------------------------------------------------

    /// <summary>Whom a cue or something to hold is for, and on which tick: that of the one that's chosen, or the playhead's.</summary>
    private (ShotCastLane Lane, int Tick)? For(ShotCastPart part)
    {
        if (!CanChange())
            return null;
        Hold();
        if (Here is not { Lane: CinematicLane.Cast, Who: { } who } here)
        {
            _tab.Say("Choose someone first: N goes from one of the cast to the next, and a click on them does it.");
            return null;
        }
        if (here.Part == part)
            GoTo(here);
        if (!IsHere() || _canvas.Lanes.Cast?.Of(who) is not { } lane)
            return null;
        return (lane, here.Part == part ? here.At : _now!.Value.Tick);
    }

    /// <summary>Offers all that someone can do, each seen in the picture as the list comes to it.</summary>
    private void PickCue()
    {
        if (For(ShotCastPart.Cue) is not var (lane, tick))
            return;
        var choices = ShotCues.Of(_tab.State.Catalog, lane);
        var name = NameOf(lane.Key);
        if (choices.Count == 0)
        {
            _tab.Say(lane.IsThere ? $"{name} has no animations." : $"{name} isn't in this party, so there's no telling what they can do. Try the shot with another party, or name the animation in the fields.");
            return;
        }
        var items = choices.Select(c => new PickItem(c.Id.ToString(), c.Name, ShotCues.Says(c))).ToList();
        var was = lane.Cue(tick);
        var (isInSight, before) = (_pane.IsInSight(lane.Key), _now!.Value.Play);
        _picks.Offer(new PickOffer($"What {name} does at {CinematicTimeline.Seconds(tick)}", text => WordEditor.Match(items, text), key =>
        {
            var choice = choices.First(c => c.Id.ToString() == key);
            EditCast(e =>
            {
                e.SetCue(lane.Key, tick, choice.Id, was is not null && (was.Cue.Request ?? was.Cue.Animation) == choice.Id ? was.Cue.Mode : choice.Mode);
                return new CinematicPick(CinematicLane.Cast, _canvas.Lanes.Cast!.Shot, tick, lane.Key, ShotCastPart.Cue);
            });
        })
        {
            Current = (was?.Cue.Request ?? was?.Cue.Animation)?.ToString(),
            Shown = key => Show(key is null ? null : choices.First(c => c.Id.ToString() == key)),
        }, _does);

        void Show(ShotCueChoice? choice)
        {
            _shows = null;
            SetProcess(_isPlaying);
            if (choice is null)
            {
                TryCast(null);
                return;
            }
            // All of it, whatever comes after.
            TryCast(r =>
            {
                ShotEdits.SetCue(r, lane.Key, tick, choice.Id, choice.Mode);
                foreach (var later in lane.Cues.Where(c => c.Tick > tick))
                    ShotEdits.TakeOff(r, lane.Key, ShotCastPart.Cue, later.Tick);
            });
            _shows = new Preview_(tick, Math.Max(1, choice.Length), isInSight ? null : ShotCues.InFront(before, lane.Key, tick, choice.Goes ?? 0));
            SetProcess(true);
        }
    }

    /// <summary>Goes on with what's being shown, over and over with a rest between.</summary>
    private void StepShown(double delta)
    {
        const int Rest = 25;
        if (_shows is not { } shows || _now is null || _screen?.Composed is not { } view)
            return;
        shows.Clock = (shows.Clock + Math.Min(delta, 0.1) * 60) % (shows.Length + Rest);
        view.Pose(shows.From + (int)shows.Clock, shows.Through ?? _pane.Flight?.View);
    }

    private void PickHold()
    {
        if (For(ShotCastPart.Hold) is not var (lane, tick))
            return;
        if (lane.Member.Entity is null)
        {
            _tab.Say("A thing has no hands to hold with.");
            return;
        }
        var plugins = _tab.State.Plugins;
        List<RecordId> only = [.. plugins.IdsOf(RecordTypes.Item).Where(id => plugins.TryGet<ItemRecord>(id)?.Model is not null)];
        _picks.Link([RecordTypes.Item], _holds, pick => Set(pick.Id), "", lane.Hold(tick)?.Hold.Item?.ToString(), () => Set(null), only: only);

        void Set(RecordId? item) => EditCast(e =>
        {
            e.SetHold(lane.Key, tick, item);
            return new CinematicPick(CinematicLane.Cast, _canvas.Lanes.Cast!.Shot, tick, lane.Key, ShotCastPart.Hold);
        });
    }

    // ---- Changing what's on a row ----------------------------------------------------------------------------------------------------------------

    /// <summary>Has a cue carry them over the ground or be played where they stand, whichever it doesn't do. What it does by itself isn't said.</summary>
    private void SwitchCarry()
    {
        if (Here is not { Who: { } who } here || _canvas.Lanes.Cast?.Of(who) is not { } lane || lane.Cue(here.At) is not { Length: > 0, Cue: { Request: not null } cue })
            return;
        var isCarried = lane.IsCarriedBy(cue);
        ShotCarries? want = isCarried ? ShotCarries.Never : ShotCarries.Always;
        if (!isCarried && !lane.IsCarriedBy(cue with { Carries = want }))
        {
            _tab.Say($"It goes nowhere, so there's nothing to carry {NameOf(who)} by.");
            return;
        }
        if (lane.IsCarriedBy(cue with { Carries = null }) != isCarried)
            want = null;
        EditCast(e =>
        {
            e.SetCarries(who, here.At, want);
            return here;
        });
    }

    private void SetPace(bool isRun)
    {
        if (Here is { Lane: CinematicLane.Cast, Part: ShotCastPart.Cue } && !isRun)
        {
            SwitchCarry();
            return;
        }
        if (Here is not { Lane: CinematicLane.Cast, Part: ShotCastPart.Mark, Who: { } who } here || _canvas.Lanes.Cast?.Of(who)?.Mark(here.At)?.Walk is not { } walk)
        {
            _tab.Say("Choose a mark that someone walks to first: [ and ] go from one to the next.");
            return;
        }
        var pace = isRun ? walk.Run : walk.Walk;
        if (pace <= 0)
        {
            _tab.Say($"{NameOf(who)} has no {(isRun ? "run" : "walk")}.");
            return;
        }
        EditCast(e => here with { At = e.SetPace(who, walk, pace) });
    }

    /// <summary>Has a cue go on, stay or end, or someone come to a mark another way.</summary>
    private void SetCastWay(int way)
    {
        if (Here is not { Lane: CinematicLane.Cast, Who: { } who } here || here.Part is not (ShotCastPart.Mark or ShotCastPart.Cue))
        {
            _tab.Say("Choose one of their marks or cues first: [ and ] go from one to the next.");
            return;
        }
        if (here.Part == ShotCastPart.Mark && way == 1 && _canvas.Lanes.Cast?.Of(who)?.OnFoot == true)
        {
            _tab.Say("On foot they walk or run to it, as fast as its time has them. 4 and 5 set the time by their own walk or run.");
            return;
        }
        EditCast(e =>
        {
            if (here.Part == ShotCastPart.Mark)
                e.SetWay(who, here.At, way switch { 0 => ShotKeyWay.Eased, 1 => ShotKeyWay.Even, _ => ShotKeyWay.Cut });
            else
                e.SetMode(who, here.At, way switch { 0 => ShotCueMode.Once, 1 => ShotCueMode.Repeated, _ => ShotCueMode.Held });
            return here;
        });
    }

    /// <summary>Turns those that are chosen, by the mark that's chosen or else from the playhead on.</summary>
    private void TurnThem(float degrees)
    {
        if (!CanChange() || Chosen.Count == 0 || !IsHere())
            return;
        Hold();
        var (now, here) = (_now!.Value, Here!.Value);
        var tick = here.Part == ShotCastPart.Mark ? here.At : now.Tick;
        var turns = Chosen.Select(who => now.Play.Cast.First(a => a.Key == who)).Select(a => new ShotTurn(a.Key, tick == 1 && a.Member.Path.All(k => k.Tick != 1) && a.Member.Path.Any(k => k.Tick == 0) ? 0 : tick,
            ShotCastMove.Turned(a.Member.Path.FirstOrDefault(k => k.Tick == tick)?.Facing is { } f ? new System.Numerics.Vector2(f.X, f.Z) : a.At(tick).Heading, degrees))).ToList();
        EditCast(e =>
        {
            e.Turn(turns);
            return here;
        });
    }

    private void CopyCast(CinematicPick pick)
    {
        if (pick.Part == ShotCastPart.Member || !IsHere())
            return;
        var tick = _now!.Value.Tick;
        if (_canvas.Lanes.Cast?.Of(pick.Who)?.TicksOf(pick.Part).Contains(tick) != false)
        {
            _tab.Say($"Put the playhead where the copy's to be, where there's no {ShotEdits.WordOf(pick.Part)} of theirs yet.");
            return;
        }
        EditCast(e =>
        {
            e.Copy(pick.Who!, pick.Part, pick.At, tick);
            return pick with { At = tick };
        });
    }

    private void AddCastLines(CinematicPick pick, Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (_canvas.Lanes.Cast?.Of(pick.Who) is not { } lane)
            return;
        var name = NameOf(lane.Key);
        void Ways(params (string Says, Key Key, bool IsNow)[] ways)
        {
            foreach (var ((says, key, isNow), i) in ways.Select((w, i) => (w, i)))
            {
                add(says, () => SetCastWay(key == Key.Key3 ? 2 : i), key, 0);
                menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
                menu.SetItemChecked(menu.ItemCount - 1, isNow);
            }
        }
        if (lane.Mark(pick.At) is { } mark && pick.Part == ShotCastPart.Mark)
        {
            if (lane.OnFoot)
                Ways(("Go there on foot", Key.Key1, !mark.Key.Cut), ("Be there at once", Key.Key3, mark.Key.Cut));
            else
                Ways(("Ease to it", Key.Key1, !mark.Key.Cut && mark.Key.Easing == ShotEasing.Smooth), ("Come to it with no easing", Key.Key2, mark.Key.Easing == ShotEasing.None), ("Be there at once", Key.Key3, mark.Key.Cut));
            if (mark.Walk is { Walk: > 0 } walked)
                add($"At {name}'s own walk, {CinematicTimeline.Seconds(walked.TicksAt(walked.Walk))}", () => SetPace(isRun: false), Key.Key4, 0);
            if (mark.Walk is { HasRun: true } run)
                add($"At {name}'s own run, {CinematicTimeline.Seconds(run.TicksAt(run.Run))}", () => SetPace(isRun: true), Key.Key5, 0);
        }
        else if (lane.Cue(pick.At) is { } cue && pick.Part == ShotCastPart.Cue)
        {
            Ways(("Do it once", Key.Key1, cue.Cue.Mode == ShotCueMode.Once), ("Do it over and over", Key.Key2, cue.Cue.Mode == ShotCueMode.Repeated), ("Stay as it ends", Key.Key3, cue.Cue.Mode == ShotCueMode.Held));
            if (cue is { Length: > 0, Cue.Request: not null })
                add(lane.IsCarriedBy(cue.Cue) ? "Play it where they stand" : "Have it carry them", SwitchCarry, Key.Key4, 0);
            add("Pick another…", PickCue, Key.Y, 0);
        }
        else if (pick.Part == ShotCastPart.Hold)
        {
            add("Pick something else…", PickHold, Key.H, 0);
        }
        else
        {
            add($"Send {name} to the middle of the view", () => Send(ShotGoWay.SetOff), Key.B, 0);
            add("Have them there by the playhead", () => Send(ShotGoWay.ThereBy), Key.B, KeyModifierMask.MaskCtrl);
            add("Put them there at once", () => Send(ShotGoWay.AtOnce), Key.B, KeyModifierMask.MaskShift);
            add("Have them do something…", PickCue, Key.Y, 0);
            add("Have them hold something…", PickHold, Key.H, 0);
            add("Call them something else", FocusName, Key.F2, 0);
            AddSilentLine(lane.Key, add, menu);
            return;
        }
        menu.AddSeparator();
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    /// <summary>A key of the keyboard that's for the cast. Whether it was.</summary>
    private bool OnCastKey(InputEventKey key)
    {
        if (!_canvas.Lanes.HasCamera)
            return false;
        var isCast = Here is { Lane: CinematicLane.Cast };
        switch (key.Keycode)
        {
            case Key.Insert when !key.Echo && (key.ShiftPressed || key.CtrlPressed):
                PickSomeone(key.CtrlPressed);
                return true;
            case Key.A when key.CtrlPressed && !key.Echo:
                ChooseEveryone();
                return true;
            case Key.B when !key.Echo:
                Send(key.CtrlPressed ? ShotGoWay.ThereBy : key.ShiftPressed ? ShotGoWay.AtOnce : ShotGoWay.SetOff);
                return true;
        }
        if (key.CtrlPressed)
            return false;
        switch (key.Keycode)
        {
            case Key.N:
                GoToNext(key.ShiftPressed);
                return true;
            case Key.Y when !key.Echo:
                PickCue();
                return true;
            case Key.H when !key.Echo:
                PickHold();
                return true;
            case Key.U or Key.O when isCast:
                TurnThem((key.Keycode == Key.U ? 1 : -1) * (key.ShiftPressed ? 1 : 15));
                return true;
            case Key.Bracketleft or Key.Bracketright when isCast:
                GoAlong(key.Keycode == Key.Bracketleft ? -1 : 1);
                return true;
            case Key.Key1 or Key.Key2 or Key.Key3 when isCast && !key.Echo:
                SetCastWay((int)(key.Keycode - Key.Key1));
                return true;
            case Key.Key4 or Key.Key5 when !key.Echo:
                SetPace(key.Keycode == Key.Key5);
                return true;
            case Key.Enter or Key.KpEnter or Key.F2 when isCast && !key.Echo && (Here!.Value.Part == ShotCastPart.Member || key.Keycode == Key.F2):
                FocusName();
                return true;
            case Key.Escape when _others.Count > 0 && !_isPlaying:
                _others.Clear();
                ShowChosen();
                return true;
            default:
                return false;
        }
    }

    // ---- From outside -----------------------------------------------------------------------------------------------------------------------------

    /// <summary>The mark that someone's moved by: the one that's chosen, or the one that has them where they are at the playhead.</summary>
    private int? MarkOf(string who) => Here is { Lane: CinematicLane.Cast, Part: ShotCastPart.Mark } mark && mark.Who == who && _canvas.Lanes.Cast?.Of(who)?.Mark(mark.At)?.Key.Position is not null ? mark.At
        : _now is { } now ? _canvas.Lanes.Cast?.Of(who)?.MarkAt(now.Tick)?.Tick : null;

    /// <summary>What goes with a mark that's moved (<see cref="ShotCast.MovedWith"/>).</summary>
    private IReadOnlyList<(string Who, int Tick)> MarksWith(string held, int tick) => _canvas.Lanes.Cast?.MovedWith(held, tick, Chosen) ?? [];

    /// <summary>The ground about somewhere in the shot's map set, or null in a scene by itself.</summary>
    private MapGround? GroundFor(System.Numerics.Vector3 at)
    {
        if (_now?.Play.Stage.Zone?.Chunks.MapSet is not { } set)
            return null;
        if (_ground is null || _ground.Set.Id != set.Id)
            _ground = new MapGround(_tab.State.Plugins, set);
        else
            _ground.Follow(_tab.State.Plugins);
        _ground.AddAbout(at);
        return _ground;
    }
}
