using System.Globalization;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// What burns and bursts in a composed shot, and its weather, on lanes of their own (docs/systems/editor.md#a-shots-effects-and-weather). What each edit does is ShotEdits'.
public sealed partial class TimelineView
{
    // How long something that goes on by itself is put in for, how long a weather takes to come to another, and how high over someone's feet what's made for their head is.
    private const int Goes = 180, Comes = 180;
    private const float HeadHigh = 1.6f;

    private readonly Button _effect = Act("+ Effect", "Put in a fire, a burst or a spell's effect at the playhead, on the ground in the middle of the view, or on whoever's chosen (J)"),
        _shake = Act("Shake", "Have the camera shake: as if held by hand, on a ship, or as the ground does (K)"),
        _air = Act("Weather", "Have the weather or the wind come to something from the playhead on, or lightning strike there (L)"),
        _effectHere = Act("Put it there", "Have the effect that's chosen be in the middle of the view (B)"),
        _effectOn = Act("On…", "Have the effect that's chosen be on someone of the cast and go with them, or at a place (H)");

    private (ModSession Of, PluginCatalog Catalog, IReadOnlyList<ShotEffectChoice> All)? _choices;
    private ShotEffectTimes? _times;

    private void MakeAir()
    {
        foreach (var (button, act) in new (Button, Action)[] { (_effect, PickEffect), (_air, () => OfferAir(_air)), (_shake, () => OfferShakes(_shake)), (_effectHere, PutEffectHere), (_effectOn, () => OfferCast(_effectOn, isToward: false)) })
        {
            button.Pressed += act;
            _cameraBar.AddChild(button);
        }
        var outside = _pane.Outside;
        outside.EffectName = NameOfEffect;
        outside.EffectPicked += key =>
        {
            if (_now is { } now)
                Choose(CinematicPick.EffectOf(now.Shot, key));
        };
        outside.EffectHeld += (key, to) => TryCast(to is { } at ? r => ShotEdits.PutEffect(r, key, at) : null);
        outside.EffectMoved += (key, to) => EditCast(e =>
        {
            e.PutEffect(key, to);
            return Here;
        });
    }

    /// <summary>The effect that's chosen, or null.</summary>
    private ShotEffect? EffectHere => Here is { Lane: CinematicLane.Effects, Who: { } key } ? _canvas.Lanes.Camera?.Record.Effects?.FirstOrDefault(e => e.Key == key) : null;

    /// <summary>The key of the weather's that's chosen, or null.</summary>
    private ShotWeatherKey? AirHere => Here is { Lane: CinematicLane.Weather, IsLightning: false } pick ? _canvas.Lanes.Camera?.Record.Weather?.Path.FirstOrDefault(k => k.Tick == pick.At) : null;

    /// <summary>Which of the lanes there are, by all of the cinematic's shots as they are.</summary>
    private CinematicExtras ExtrasOf(CinematicTimeline timeline)
    {
        var plugins = _tab.State.Plugins;
        _times ??= new ShotEffectTimes(_assets ??= plugins);
        return CinematicExtras.Of(timeline.Cinematic.Shots.Select(s => s.Shot).OfType<RecordId>().Distinct().Select(s => plugins.TryGet<ShotRecord>(s)).OfType<ShotRecord>(), e => _times.EndOf(plugins, e));
    }

    /// <summary>The weather of the shot whose lanes are shown, for its lane.</summary>
    private ShotAir? AirOf(ShotKeys? keys) => keys?.Record is { Weather: not null } shot ? new ShotAir(_tab.State.Plugins.Singleton<WeatherRecord>(), _tab.State.Plugins.Singleton<NewGameRecord>().Wind, shot) : null;

    // ---- What there is to say of them ----------------------------------------------------------------------------------------------------

    private IReadOnlyList<ShotEffectChoice> Choices(bool isFresh)
    {
        var (session, catalog) = (_of!.Session, _tab.State.Catalog);
        // Their names are the same after most edits, and reading every actor takes a moment.
        if (_choices is not { } were || were.Of != session || isFresh && were.Catalog != catalog)
            _choices = (session, catalog, ShotEffects.Of(_tab.State.Plugins));
        return _choices.Value.All;
    }

    private string NameOfEffect(ShotEffect effect) => ShotEffects.For(Choices(false), effect)?.Name ?? ShortOf(effect.Key);

    /// <summary>What an effect is, where and for how long, in words.</summary>
    internal string SaysEffect(ShotEffect effect)
    {
        var lasts = CinematicTimeline.Seconds(Math.Max(0, _canvas.Lanes.Extras.EndOf(effect) - effect.Tick));
        return $"{NameOfEffect(effect)} at {CinematicTimeline.Seconds(effect.Tick)}, {(effect.Length is null ? $"once, over {lasts}" : $"going on for {lasts}")}{(effect.On is { } on ? $", on {NameOf(on)}" : "")}{(effect.Toward is { } to ? $", going to {NameOf(to)}" : "")}{(effect.Scale is { } scale ? $", {scale.ToString("0.##", CultureInfo.InvariantCulture)} times its size" : "")}.";
    }

    internal string SaysAir(CinematicPick pick) => pick.IsLightning ? $"Lightning strikes at {CinematicTimeline.Seconds(pick.At)}."
        : _canvas.Lanes.Camera?.Record.Weather?.Path.FirstOrDefault(k => k.Tick == pick.At) is { } key ? $"By {CinematicTimeline.Seconds(pick.At)}{(key.Cut ? ", all at once" : "")}: {ShotAirKind.Says(key)}." : "";

    /// <summary>The line under the lanes for one that's chosen, and whether something's wrong with it; or null for anything else.</summary>
    private (string Text, bool IsWrong)? SaysChosen()
    {
        if (EffectHere is { } effect)
        {
            if (effect.On is { } on && _canvas.Lanes.Cast?.Of(on) is not { IsThere: true })
                return ($"{SaysEffect(effect)} None of it is seen, as {NameOf(on)} isn't there with this party.", true);
            return _canvas.Lanes.BarOf(Here!.Value) is { Fault: CinematicFault.Never } ? ($"{SaysEffect(effect)} None of it is seen, as it's {(effect.Tick < 1 ? "over before the shot's first picture" : "after the shot's last picture")}.", true)
                : ($"{SaysEffect(effect)} B puts it where you look, H on someone · Up and Down have it be larger or smaller · 1 has it be once, 2 go on to the end · Y picks another · drag it or its ends", false);
        }
        if (Here is not { Lane: CinematicLane.Weather } pick)
            return null;
        var says = SaysAir(pick);
        if (_canvas.Lanes.BarOf(pick) is { Fault: CinematicFault.Never })
            return ($"{says} It's after the shot's last picture.", true);
        return (pick.IsLightning ? $"{says} It lights things up for a moment · drag it, or , and . nudge it" : $"{says}{(AirHere?.Cut == true ? "" : " It comes to that evenly from the key before.")} Up and Down have more or less of it · 1 has it come over time, 3 all at once · , and . nudge it", false);
    }

    /// <summary>What the line under the picture says while an effect is chosen, or null for anything else.</summary>
    private string? ShowEffectGoing(bool canChange)
    {
        var isHere = canChange && _now is { } now && Here is { Lane: CinematicLane.Effects } here && here.Shot == now.Shot && EffectHere is not null;
        _effect.Visible = _air.Visible = _shake.Visible = canChange && _now is not null;
        _effectHere.Visible = _effectOn.Visible = isHere;
        if (!isHere)
            return null;
        _pane.Spot = SpotNow()?.Item1;
        return _pane.Spot is null ? "There's no ground in the middle of the view for it to go to." : $"B: {NameOfEffect(EffectHere!)} is in the middle of the view{(EffectHere!.On is { } on ? $", and not on {NameOf(on)} any more" : "")}. H has it be on someone.";
    }

    // ---- Effects ----------------------------------------------------------------------------------------------------------------------------

    /// <summary>Whether there's a composed shot at the playhead to put something in, which is said where there isn't.</summary>
    private bool IsComposedHere(string what)
    {
        if (!CanChange())
            return false;
        Hold();
        if (_now is not null && _waitsFor is null)
            return true;
        _tab.Say(_waitsFor is not null ? "The shot is still being read." : $"The shot at the playhead has {what} in its animation. A new one of your own, by + Shot, has what's put in here.");
        return false;
    }

    /// <summary>Offers all there is to put in at the playhead, each played in the picture as the list comes to it.</summary>
    private void PickEffect()
    {
        if (!IsComposedHere("all that burns in it"))
            return;
        var now = _now!.Value;
        var on = Here is { Lane: CinematicLane.Cast } here && here.Shot == now.Shot && now.Play.Cast.FirstOrDefault(a => a.Key == Chosen[0]) is { IsThere: true } who ? who.Key : null;
        if (on is null && SpotNow() is null)
        {
            _tab.Say("There's no ground in the middle of the view to put it on. Look at some first, or choose someone for it to be on.");
            return;
        }
        // Where the view looks now, whatever the list has it do.
        var spot = on is null ? SpotNow()!.Value.Item1 - now.Play.Stage.Origin : default;
        Offer(null, choice => (new ShotEffect("", choice.Effect, now.Tick, IsGoingOn(choice) ? Goes : null, choice.Part, PositionOf(choice, spot, on), on), _effect),
            (choice, effect) => EditCast(e => CinematicPick.EffectOf(now.Shot, e.AddEffect(effect, choice.Name)), () =>
                _tab.Say($"{(EffectHere is { } put ? SaysEffect(put) : "")}{(choice.GoesToAnother && now.Play.Cast.Count(a => a.IsThere) > 1 ? " Some of it goes to another: its menu has whom." : "")} Ctrl+Z takes it back.")));
    }

    private static bool IsGoingOn(ShotEffectChoice choice) => choice.Part == ShotEffectPart.Fire || choice.Kind == ShotEffects.Own;

    private static System.Numerics.Vector3? PositionOf(ShotEffectChoice choice, System.Numerics.Vector3 spot, string? on)
    {
        var at = spot + new System.Numerics.Vector3(0, choice.IsHeadHigh ? HeadHigh : 0, 0);
        return on is not null && !choice.IsHeadHigh ? null : at;
    }

    /// <summary>Offers something else for the one that's chosen to be, where and when it is.</summary>
    private void ChangeEffect()
    {
        if (EffectHere is not { } effect || !IsComposedHere("all that burns in it"))
            return;
        GoTo(Here!.Value);
        if (_now is null)
            return;
        Offer(effect, choice => (effect with { Effect = choice.Effect, Part = choice.Part, Length = effect.Length is null && !IsGoingOn(choice) ? null : effect.Length ?? Goes }, _effect), (choice, changed) => EditCast(e =>
        {
            e.ChangeEffect(effect.Key, choice.Effect, choice.Part, changed.Length);
            return Here;
        }));
    }

    private void Offer(ShotEffect? was, Func<ShotEffectChoice, (ShotEffect Effect, Control Under)> of, Action<ShotEffectChoice, ShotEffect> picked)
    {
        var choices = Choices(true);
        var items = choices.Select((c, i) => new PickItem(i.ToString(CultureInfo.InvariantCulture), c.Name, $"{c.Kind.ToLowerInvariant()} · {c.Looks}")).ToList();
        ShotEffectChoice Of(string key) => choices[int.Parse(key, CultureInfo.InvariantCulture)];
        _picks.Offer(new PickOffer("What burns, bursts or glows", text => WordEditor.Match(items, text), key => picked(Of(key), of(Of(key)).Effect))
        {
            Current = was is not null && ShotEffects.For(choices, was) is { } current ? choices.ToList().IndexOf(current).ToString(CultureInfo.InvariantCulture) : null,
            Shown = key => ShowEffect(key is null ? null : of(Of(key)).Effect, was),
        }, _effect);
    }

    /// <summary>Has one be played over and over in the picture, in place of another, or with null, no more.</summary>
    private void ShowEffect(ShotEffect? effect, ShotEffect? was)
    {
        const string Trying = "hbht:trying";
        const int Dies = 60;
        _shows = null;
        SetProcess(_isPlaying);
        if (effect is null)
        {
            TryCast(null);
            return;
        }
        TryCast(r =>
        {
            if (was is not null)
                ShotEdits.TakeEffect(r, was.Key);
            ShotEdits.AddEffect(r, effect with { Key = Trying });
        });
        var lasts = effect.Length ?? (_times?.EndOf(_tab.State.Plugins, effect) - effect.Tick ?? 60);
        _shows = new Preview_(Math.Max(1, effect.Tick), Math.Clamp(lasts, 1, 600) + Dies, null);
        SetProcess(true);
    }

    /// <summary>Has the one that's chosen be in the middle of the view.</summary>
    private void PutEffectHere()
    {
        if (EffectHere is not { } effect || !CanChange() || _now is not { } now || now.Shot != Here!.Value.Shot)
            return;
        Hold();
        _pane.Outside.FinishNudging();
        if (SpotNow() is not var (spot, _))
        {
            _tab.Say("There's no ground in the middle of the view for it to go to.");
            return;
        }
        // As high over the ground as it was made to be.
        var isHigh = ShotEffects.For(Choices(false), effect)?.IsHeadHigh == true;
        var at = spot - now.Play.Stage.Origin + new System.Numerics.Vector3(0, isHigh ? HeadHigh : 0, 0);
        EditCast(e =>
        {
            if (effect.On is null)
                e.PutEffect(effect.Key, at);
            else
                e.GiveEffect(effect.Key, null, at);
            return Here;
        });
    }

    /// <summary>Offers the cast, for the one that's chosen to be on or to go to, or none of them.</summary>
    private void OfferCast(Control under, bool isToward)
    {
        if (EffectHere is null || !CanChange())
            return;
        var (menu, acts) = (new PopupMenu(), new List<Action>());
        AddWhoLines((text, act, _, _) =>
        {
            menu.AddItem(text, acts.Count);
            acts.Add(act);
        }, menu, isToward);
        menu.IdPressed += i => acts[(int)i]();
        PopUp(menu, under == _canvas ? _canvas.GetScreenPosition() + new Vector2(Math.Max(0, _canvas.Lanes.X(_tick)), _canvas.Lanes.TopOf(CinematicLane.Effects) + CinematicLanes.EffectHigh) : under.GetScreenPosition() + new Vector2(0, under.Size.Y));
    }

    private void AddWhoLines(Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu, bool isToward)
    {
        if (EffectHere is not { } effect || _canvas.Lanes.Camera?.Record.Cast is not { } cast)
            return;
        var is_ = isToward ? effect.Toward : effect.On;
        Line(isToward ? "Have it go to no one" : "Have it be at a place", null);
        foreach (var member in cast)
            Line(isToward ? $"Have it go to {NameOf(member.Key)}" : $"Have it be on {NameOf(member.Key)}", member.Key);

        void Line(string text, string? who)
        {
            add(text, () => GiveEffect(effect, who, isToward), Key.None, 0);
            menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
            menu.SetItemChecked(menu.ItemCount - 1, is_ == who);
        }
    }

    private void GiveEffect(ShotEffect effect, string? who, bool isToward)
    {
        if (isToward)
        {
            EditEffect(e => e.SendEffect(effect.Key, who));
            return;
        }
        // Off someone, it stays where it is as it begins.
        var place = who is null && _now is { } now && now.Play.Particles.Effects.FirstOrDefault(b => b.Effect.Key == effect.Key) is { } burst ? burst.PlaceAt(Math.Max(1, effect.Tick)).At - now.Play.Stage.Origin : (System.Numerics.Vector3?)null;
        var isHigh = who is not null && ShotEffects.For(Choices(false), effect)?.IsHeadHigh == true;
        EditEffect(e => e.GiveEffect(effect.Key, who, isHigh ? new System.Numerics.Vector3(0, HeadHigh, 0) : place));
    }

    /// <summary>Makes an edit to the one that's chosen, which stays so.</summary>
    private void EditEffect(Action<ShotEdits> edit)
    {
        if (Here is not { } pick)
            return;
        EditKeys(pick.Shot, e =>
        {
            edit(e);
            return pick;
        });
    }

    private void TimeEffect(CinematicPick pick, int to, int? length) => EditKeys(pick.Shot, e =>
    {
        e.TimeEffect(pick.Who!, to, length);
        return pick;
    });

    private void SetGoesOn(bool goesOn)
    {
        if (EffectHere is { } effect && _canvas.Lanes.Camera is { } camera)
            TimeEffect(Here!.Value, effect.Tick, goesOn ? Math.Max(1, camera.Last + 1 - effect.Tick) : null);
    }

    private void AddEffectLines(Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (EffectHere is not { } effect)
            return;
        add("Have it be something else…", ChangeEffect, Key.Y, 0);
        add("Put it in the middle of the view", PutEffectHere, Key.B, 0);
        menu.AddSeparator();
        AddWhoLines(add, menu, isToward: false);
        if (ShotEffects.For(Choices(false), effect)?.GoesToAnother == true || effect.Toward is not null)
        {
            menu.AddSeparator();
            AddWhoLines(add, menu, isToward: true);
        }
        menu.AddSeparator();
        add("Play it once", () => SetGoesOn(false), Key.Key1, 0);
        add("Have it go on to the shot's end", () => SetGoesOn(true), Key.Key2, 0);
        add("Larger", () => StepEffect(1), Key.Up, 0);
        add("Smaller", () => StepEffect(-1), Key.Down, 0);
        menu.AddSeparator();
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    private void StepEffect(int steps)
    {
        if (EffectHere is { } effect)
            EditEffect(e => e.ScaleEffect(effect.Key, (effect.Scale ?? 1) * MathF.Pow(1.2f, steps)));
    }

    // ---- Weather, wind and lightning -------------------------------------------------------------------------------------------------------------

    /// <summary>Offers what the weather and the wind may come to from the playhead, and lightning.</summary>
    private void OfferAir(Control under)
    {
        if (!IsComposedHere("its weather"))
            return;
        var (menu, acts) = (new PopupMenu(), new List<Action>());
        AddAirLines(menu, (text, act) =>
        {
            menu.AddItem(text, acts.Count);
            acts.Add(act);
        });
        menu.IdPressed += i => acts[(int)i]();
        PopUp(menu, under == _canvas ? _canvas.GetScreenPosition() + new Vector2(Math.Max(0, _canvas.Lanes.X(_tick)), _canvas.Lanes.TopOf(CinematicLane.Weather) + CinematicLanes.WeatherHigh) : under.GetScreenPosition() + new Vector2(0, under.Size.Y));
    }

    private void AddAirLines(PopupMenu menu, Action<string, Action> add)
    {
        add("Lightning strikes", AddLightning);
        menu.AddSeparator();
        var isWind = false;
        foreach (var kind in ShotAirKind.All)
        {
            if (kind.IsWind && !isWind)
                menu.AddSeparator();
            isWind = kind.IsWind;
            add(SaysAirKind(kind), () => TurnAir(kind));
        }
    }

    private string SaysAirKind(ShotAirKind kind) => $"{kind.Name}{(kind.Wind > 0 ? ", the way you look" : "")}{(_now is { Tick: > 1 } ? "" : ", from the start")}";

    /// <summary>Has the weather come to something from the playhead over three seconds, or be so from the shot's start.</summary>
    private void TurnAir(ShotAirKind kind)
    {
        if (!IsComposedHere("its weather"))
            return;
        var now = _now!.Value;
        System.Numerics.Vector3? toward = null;
        if (kind.Wind > 0 && _pane.ViewOf(now.Play, now.Tick) is { } view && (view.Aim - view.Eye) with { Y = 0 } is var way && way.Length() > 1e-3f)
        {
            way = System.Numerics.Vector3.Normalize(way);
            toward = new System.Numerics.Vector3(MathF.Round(way.X, 2), 0, MathF.Round(way.Z, 2));
        }
        // As long as there is to come, where that's less.
        var over = Math.Clamp(LastOf(now.Shot) - now.Tick, 0, Comes);
        EditCast(e => CinematicPick.AirOf(now.Shot, e.TurnAir(now.Tick, kind, over < 10 ? 0 : over, now.Play.Air, toward), false),
            () => _tab.Say($"{(Here is { Lane: CinematicLane.Weather } put ? SaysAir(put) : "")}{(now.Tick > 1 && over >= 10 ? $" It begins to at {CinematicTimeline.Seconds(now.Tick)}: drag the first key for when, and this one for how long it takes." : "")} Ctrl+Z takes it back."));
    }

    private void AddLightning()
    {
        if (!IsComposedHere("its weather"))
            return;
        var now = _now!.Value;
        if (now.Play.Shot.Weather?.Lightning?.Any(s => s.Tick == now.Tick) == true)
        {
            _tab.Say("Lightning strikes there already.");
            return;
        }
        EditCast(e =>
        {
            e.AddLightning(now.Tick);
            return CinematicPick.AirOf(now.Shot, now.Tick, true);
        });
    }

    private void SetAirCut(bool isCut)
    {
        if (AirHere is { } key)
            EditEffect(e => e.SetAirCut(key.Tick, isCut));
    }

    private void StepAir(int steps)
    {
        if (AirHere is { } key)
            EditEffect(e => e.StepAir(key.Tick, steps));
    }

    private void AddAirLines(CinematicPick pick, Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (AirHere is { } key)
        {
            foreach (var (isCut, says, press) in new[] { (false, "Come to it evenly from the key before", Key.Key1), (true, "Be so all at once", Key.Key3) })
            {
                add(says, () => SetAirCut(isCut), press, 0);
                menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
                menu.SetItemChecked(menu.ItemCount - 1, key.Cut == isCut);
            }
            add("More of it", () => StepAir(1), Key.Up, 0);
            add("Less of it", () => StepAir(-1), Key.Down, 0);
            menu.AddSeparator();
        }
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    // ---- Both ------------------------------------------------------------------------------------------------------------------------------------

    private void DropAir(CinematicDrag drag)
    {
        var pick = drag.Bar.Pick;
        if (pick.Lane == CinematicLane.Effects)
            TimeEffect(pick, drag.KeyTick, drag.EffectLength);
        else
            MoveAir(pick, drag.KeyTick);
    }

    private void MoveAir(CinematicPick pick, int to) => EditKeys(pick.Shot, e =>
    {
        e.MoveAir(pick.At, to, pick.IsLightning);
        return pick with { At = to };
    });

    private void NudgeAir(CinematicPick pick, int by)
    {
        if (_canvas.Lanes.Camera is not { } camera)
            return;
        if (EffectHere is { } effect)
        {
            if (effect.Tick + by <= camera.Last && _canvas.Lanes.Extras.EndOf(effect) + by > 1)
                TimeEffect(pick, effect.Tick + by, effect.Length);
            return;
        }
        if (camera.Record.Weather is not { } weather)
            return;
        var others = pick.IsLightning ? weather.Lightning!.Select(s => s.Tick) : weather.Path.Select(k => k.Tick);
        var to = pick.At + by;
        while (others.Contains(to) && to != pick.At)
            to += Math.Sign(by);
        if (to >= 1 && to <= camera.Last)
            MoveAir(pick, to);
    }

    private void CopyAir(CinematicPick pick)
    {
        if (_now is not { } now || now.Shot != pick.Shot || pick.Lane == CinematicLane.Weather && _canvas.Lanes.BarOf(pick with { At = now.Tick }) is not null)
        {
            _tab.Say("Put the playhead where the copy's to be, in the same shot and where there's none yet.");
            return;
        }
        EditKeys(pick.Shot, e =>
        {
            if (pick.Lane == CinematicLane.Effects)
                return CinematicPick.EffectOf(pick.Shot, e.CopyEffect(pick.Who!, now.Tick));
            e.CopyAir(pick.At, now.Tick, pick.IsLightning);
            return pick with { At = now.Tick };
        });
    }

    private void RemoveAir(CinematicPick pick) => EditKeys(pick.Shot, e =>
    {
        if (pick.Lane == CinematicLane.Effects)
            e.RemoveEffect(pick.Who!);
        else
            e.RemoveAir(pick.At, pick.IsLightning);
        return null;
    }, () => Choose(null));

    /// <summary>The next on the lane of the one that's chosen, or the one before, and goes to it.</summary>
    private void GoAlongAir(int way)
    {
        Hold();
        var all = _canvas.Lanes.Bars.Where(b => b.Pick.Lane == Here!.Value.Lane).OrderBy(b => b.First).Select(b => b.Pick).ToList();
        if (all.ElementAtOrDefault(all.IndexOf(Here!.Value) + way) is not { Lane: CinematicLane.Effects or CinematicLane.Weather } next)
            return;
        Choose(next);
        GoTo(next);
    }

    /// <summary>A key of the keyboard that's for the effects or the weather. Whether it was.</summary>
    private bool OnAirKey(InputEventKey key)
    {
        if (!_canvas.Lanes.HasCamera || key.CtrlPressed)
            return false;
        switch (key.Keycode)
        {
            case Key.J when !key.Echo:
                PickEffect();
                return true;
            case Key.L when !key.Echo:
                OfferAir(_canvas);
                return true;
        }
        if (Here is not { Lane: CinematicLane.Effects or CinematicLane.Weather } here)
            return false;
        var isEffect = here.Lane == CinematicLane.Effects;
        switch (key.Keycode)
        {
            case Key.Bracketleft or Key.Bracketright:
                GoAlongAir(key.Keycode == Key.Bracketleft ? -1 : 1);
                return true;
            case Key.Up or Key.Down when !here.IsLightning:
                var steps = key.Keycode == Key.Up ? 1 : -1;
                if (isEffect)
                    StepEffect(steps);
                else
                    StepAir(steps);
                return true;
            case Key.Key1 or Key.Key2 or Key.Key3 when !key.Echo:
                if (isEffect && key.Keycode != Key.Key3)
                    SetGoesOn(key.Keycode == Key.Key2);
                else if (!isEffect && key.Keycode != Key.Key2)
                    SetAirCut(key.Keycode == Key.Key3);
                return true;
            case Key.B when isEffect && !key.Echo:
                PutEffectHere();
                return true;
            case Key.H when isEffect && !key.Echo:
                OfferCast(_canvas, isToward: false);
                return true;
            case Key.Y when isEffect && !key.Echo:
                ChangeEffect();
                return true;
            default:
                return false;
        }
    }
}
