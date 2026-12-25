using System.Globalization;
using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// The sounds that are put in a cinematic, on a lane of their own, and which of what its composed shots are heard to do by themselves are silent (docs/systems/editor.md#a-cinematics-sounds). What each edit does is CinematicEdits'.
public sealed partial class TimelineView
{
    // How much louder or softer a press has one be, and how long one comes in and dies away over.
    private const float Louder = 0.1f;
    private const int Swells = 60;

    private (ModSession Of, PluginCatalog Catalog, IReadOnlyList<CinematicSoundChoice> All, Dictionary<RecordId, CinematicSoundChoice> By)? _soundChoices;
    private SoundHandle _trying;

    /// <summary>The sound that's chosen, or null.</summary>
    private CinematicSound? SoundHere => Here is { Lane: CinematicLane.Sounds } pick && _timeline is { } timeline && CinematicEdits.Has(timeline.Cinematic, pick) ? timeline.Cinematic.Shots[pick.Shot].Sounds![pick.At] : null;

    private (IReadOnlyList<CinematicSoundChoice> All, Dictionary<RecordId, CinematicSoundChoice> By) SoundChoices(bool isFresh)
    {
        var (session, catalog) = (_of!.Session, _tab.State.Catalog);
        // Their names are the same after most edits, and what's in every place takes a moment to read.
        if (_soundChoices is not { } were || were.Of != session || isFresh && were.Catalog != catalog)
        {
            WarmSounds();
            var isFirst = _soundsComing!.Value.All is { } coming && _soundChoices?.Of != session && _soundsComing.Value.Catalog == catalog;
            var all = isFirst ? _soundsComing.Value.All.Result : CinematicSoundChoices.Of(catalog, LengthOf);
            _soundChoices = were = (session, catalog, all, all.ToDictionary(c => c.Sound));
        }
        return (were.All, were.By);
    }

    private (ModSession Of, PluginCatalog Catalog, Task<IReadOnlyList<CinematicSoundChoice>> All)? _soundsComing;

    /// <summary>Reads what the sounds are called on another thread, once for a session, as all the game's places are looked through for it.</summary>
    private void WarmSounds()
    {
        if (_soundsComing?.Of == _of!.Session)
            return;
        var catalog = _tab.State.Catalog;
        _soundsComing = (_of.Session, catalog, Task.Run(() => CinematicSoundChoices.Of(catalog, CinematicSounds.LengthsOf(new SoundBank(catalog.Plugins)))));
        _ = BackgroundTask.Report(NameSoundsAsync(_soundsComing.Value.All));
    }

    private async Task NameSoundsAsync(Task coming)
    {
        await coming;
        // They've been drawn by their numbers till now.
        if (IsInstanceValid(this) && _soundsComing?.All == coming && _canvas.Lanes.Sounds.Count > 0)
        {
            _canvas.QueueRedraw();
            Say();
        }
    }

    /// <summary>What a sound is called.</summary>
    private string NameOfSound(RecordId sound) => _soundChoices?.Of == _of?.Session || _soundsComing is { All.IsCompletedSuccessfully: true } ? SoundChoices(false).By.GetValueOrDefault(sound)?.Name ?? RecordName(sound) : RecordName(sound);

    private string RecordName(RecordId id) => HBHT.Plugins.Forms.RecordNames.Of(_tab.State.Catalog, id);

    /// <summary>What a sound is, when, for how long, how loud and from where, in words.</summary>
    internal string SaysSound(CinematicPick pick)
    {
        // As it's drawn, which may be where it's held.
        if (_canvas.Lanes.Timeline is not { } timeline || !CinematicEdits.Has(timeline.Cinematic, pick) || timeline.Cinematic.Shots[pick.Shot].Sounds![pick.At] is not { } sound)
            return "";
        var natural = LengthOf(sound.Sound) ?? 0;
        var says = $"{NameOfSound(sound.Sound)} at {CinematicTimeline.Seconds(sound.Start)} of shot {pick.Shot + 1}, {(sound.Length is not { } length ? $"once, over {CinematicTimeline.Seconds(natural)}" : length > natural ? $"over and over for {CinematicTimeline.Seconds(length)}" : $"for {CinematicTimeline.Seconds(length)}")}, ";
        says += sound.Volume is { } volume and < 1 ? $"at {volume.ToString("0.##", CultureInfo.InvariantCulture)} of its loudness" : "as loud as it is";
        if (sound.FadeIn > 0 || sound.FadeOut > 0)
            says += sound is { FadeIn: > 0, FadeOut: > 0 } ? ", coming in and dying away" : sound.FadeIn > 0 ? ", coming in" : ", dying away";
        return $"{says}{(sound.On is { } on ? $", from {NameOf(on)}" : sound.Position is not null ? ", from where it's put" : "")}.";
    }

    /// <summary>The line under the lanes for the one that's chosen, and whether something's wrong with it.</summary>
    private (string Text, bool IsWrong)? SaysChosenSound()
    {
        if (SoundHere is not { } sound || Here is not { } pick)
            return null;
        var says = SaysSound(pick);
        if (LengthOf(sound.Sound) is null)
            return ($"There's no sound {sound.Sound}.", true);
        return _canvas.Lanes.BarOf(pick) switch
        {
            { Fault: CinematicFault.Never } => ($"{says} It's never heard, as it's after its shot's last picture.", true),
            { Fault: CinematicFault.Cut } => ($"{says} The cinematic is over first.", false),
            _ => ($"{says} Up and Down have it be louder or softer · 1 has it be once, 2 go on to the shot's end, 3 come in and die away · Y picks another{(ComposedAt(pick.Shot) is null ? "" : " · B has it come from where you look, H from someone")} · drag it or its ends · , and . nudge it", false),
        };
    }

    // ---- Picking one ------------------------------------------------------------------------------------------------------------------------

    /// <summary>Offers every sound there is to put in at the playhead, each played as the list comes to it.</summary>
    private void PickSound()
    {
        if (!CanChange() || Spot() is not { } spot)
            return;
        Hold();
        OfferSounds(null, choice =>
        {
            var left = _timeline!.Shots[spot.Shot].End - _tick;
            // What the game plays over and over goes on till the shot's over.
            if (Do(() => _of!.AddSound(spot.Shot, new CinematicSound(choice.Sound, spot.Start, choice.GoesOn ? Math.Max(left, 1) : null), choice.Name)))
                _tab.Say($"{(Here is { } put ? SaysSound(put) : "")} Ctrl+Z takes it back.");
        });
    }

    /// <summary>Offers another sound for the one that's chosen to be.</summary>
    private void ChangeSound()
    {
        if (SoundHere is not { } sound || Here is not { } pick || !CanChange())
            return;
        Hold();
        GoTo(pick);
        OfferSounds(sound, choice => Do(() =>
        {
            _of!.ChangeSound(pick, choice.Sound, choice.Name, sound.Length ?? (choice.GoesOn ? Math.Max(1, _timeline!.Shots[pick.Shot].End - _timeline.TickAt(pick.Shot, sound.Start)) : null));
            return pick;
        }));
    }

    private void OfferSounds(CinematicSound? was, Action<CinematicSoundChoice> picked)
    {
        var (choices, by) = SoundChoices(true);
        var items = choices.Select(c => new PickItem(c.Sound.ToString(), c.Name, c.Says)).ToList();
        CinematicSoundChoice Of(string key) => by[RecordId.Parse(key)];
        _picks.Offer(new PickOffer("What's heard: rain, a step on wood, a chest, somebody's voice", text => WordEditor.Match(items, text), key =>
        {
            picked(Of(key));
            _canvas.GrabFocus();
        })
        {
            Current = was?.Sound.ToString(),
            Shown = key => TrySound(key is null ? null : Of(key), was?.Volume ?? 1),
        }, _sound);
    }

    /// <summary>Has one be heard by itself, in place of the last; or with null, none. The page's sound button has none be.</summary>
    private void TrySound(CinematicSoundChoice? choice, float volume)
    {
        if (_audio is { } last)
            last.Stop(_trying);
        if (choice is null || !_isHeard || _isPlaying)
        {
            if (!_isPlaying)
                Silence();
            return;
        }
        MakeAudio();
        _trying = _audio!.Start(choice.Sound, AudioLevels.Volume(volume, 1, _audio.SoundVolume), 0x80, loop: false);
        Tried = choice.Sound;
    }

    /// <summary>The last sound that a list played, for a script to tell.</summary>
    internal RecordId? Tried { get; private set; }

    /// <summary>How many sounds are playing beside the music, for a script to tell.</summary>
    internal int Heard => _mixer?.Playing ?? 0;

    // ---- What's done to one ------------------------------------------------------------------------------------------------------------------

    private void EditSound(Action<CinematicPick, CinematicSound> edit)
    {
        if (SoundHere is { } sound && Here is { } pick)
            Do(() =>
            {
                edit(pick, sound);
                return pick;
            });
    }

    private void StepVolume(int steps) => EditSound((pick, sound) => _of!.SetVolume(pick, (sound.Volume ?? 1) + steps * Louder));

    private void SetSoundGoesOn(bool goesOn) => EditSound((pick, sound) =>
        _of!.Retime(pick, new CinematicTiming(pick.Shot, sound.Start, goesOn ? Math.Max(1, _timeline!.Shots[pick.Shot].End - _timeline.TickAt(pick.Shot, sound.Start)) : 0)));

    private void TurnFades() => EditSound((pick, sound) =>
    {
        // No more than half of it each.
        var over = sound is { FadeIn: 0, FadeOut: 0 } ? Math.Min(Swells, Math.Max(1, (sound.Length ?? LengthOf(sound.Sound) ?? 2) / 2)) : 0;
        _of!.SetSoundFades(pick, over, over);
    });

    /// <summary>Has the one that's chosen be heard from the middle of the view.</summary>
    private void PutSoundHere()
    {
        if (SoundHere is null || Here is not { } pick || !CanChange())
            return;
        Hold();
        if (_now is not { } now || now.Shot != pick.Shot || SpotNow() is not var (spot, _))
        {
            _tab.Say(ComposedAt(pick.Shot) is null ? "One of the game's own shots has no place for it to come from: it's heard everywhere the same." : "Have the playhead in its shot, and look at some ground for it to come from.");
            return;
        }
        var at = spot - now.Play.Stage.Origin;
        EditSound((p, _) => _of!.SetFrom(p, null, new System.Numerics.Vector3(MathF.Round(at.X, 2), MathF.Round(at.Y, 2), MathF.Round(at.Z, 2)), "from a place"));
    }

    private void OfferSoundWho()
    {
        if (SoundHere is null || Here is not { } pick || !CanChange())
            return;
        if (ComposedAt(pick.Shot) is null)
        {
            _tab.Say("One of the game's own shots has nobody for it to come from: it's heard everywhere the same.");
            return;
        }
        var (menu, acts) = (new PopupMenu(), new List<Action>());
        AddSoundFrom((text, act, _, _) =>
        {
            menu.AddItem(text, acts.Count);
            acts.Add(act);
        }, menu);
        menu.IdPressed += i => acts[(int)i]();
        PopUp(menu, _canvas.GetScreenPosition() + new Vector2(Math.Max(0, _canvas.Lanes.X(_tick)), _canvas.Lanes.TopOf(CinematicLane.Sounds) + CinematicLanes.SoundHigh));
    }

    /// <summary>Whom it may be heard from, of its shot's cast, or everywhere the same.</summary>
    private void AddSoundFrom(Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (SoundHere is not { } sound || Here is not { } pick || ComposedAt(pick.Shot) is not { } shot || _tab.State.Plugins.TryGet<ShotRecord>(shot) is not { } record)
            return;
        Line("Hear it everywhere the same", null, sound is { On: null, Position: null });
        foreach (var member in record.Cast)
            Line($"Hear it from {NameOf(member.Key)}", member.Key, sound.On == member.Key);

        void Line(string text, string? who, bool isNow)
        {
            add(text, () => EditSound((p, _) => _of!.SetFrom(p, who, null, who is null ? "everywhere the same" : $"from {NameOf(who)}")), Key.None, 0);
            menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
            menu.SetItemChecked(menu.ItemCount - 1, isNow);
        }
    }

    private void AddSoundLines(Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (SoundHere is not { } sound || Here is not { } pick)
            return;
        add("Have it be another sound…", ChangeSound, Key.Y, 0);
        menu.AddSeparator();
        add("Louder", () => StepVolume(1), Key.Up, 0);
        add("Softer", () => StepVolume(-1), Key.Down, 0);
        foreach (var (goesOn, says, press) in new[] { (false, "Play it once", Key.Key1), (true, "Have it go on to the shot's end", Key.Key2) })
        {
            add(says, () => SetSoundGoesOn(goesOn), press, 0);
            menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
            menu.SetItemChecked(menu.ItemCount - 1, sound.Length is not null == goesOn);
        }
        add("Have it come in and die away", TurnFades, Key.Key3, 0);
        menu.SetItemAsCheckable(menu.ItemCount - 1, true);
        menu.SetItemChecked(menu.ItemCount - 1, sound.FadeIn > 0 || sound.FadeOut > 0);
        menu.AddSeparator();
        if (ComposedAt(pick.Shot) is not null)
        {
            AddSoundFrom(add, menu);
            add("Hear it from the middle of the view", PutSoundHere, Key.B, 0);
            menu.AddSeparator();
        }
        add("Have it start at the playhead", () => StartHere(pick), Key.None, 0);
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    private void CopySound(CinematicPick pick)
    {
        if (Spot() is { } spot && CanChange())
            Do(() => _of!.CopySound(pick, spot.Shot, spot.Start));
    }

    private void GoAlongSounds(int way)
    {
        Hold();
        var all = _canvas.Lanes.Bars.Where(b => b.Pick.Lane == CinematicLane.Sounds).OrderBy(b => b.First).ThenBy(b => b.Row).Select(b => b.Pick).ToList();
        if (all.ElementAtOrDefault(all.IndexOf(Here!.Value) + way) is not { Lane: CinematicLane.Sounds } next)
            return;
        Choose(next);
        GoTo(next);
    }

    /// <summary>A key of the keyboard that's for the sounds. Whether it was.</summary>
    private bool OnSoundKey(InputEventKey key)
    {
        if (key.CtrlPressed)
            return false;
        if (key is { Keycode: Key.X, Echo: false })
        {
            if (key.ShiftPressed)
                OfferSilence();
            else
                PickSound();
            return true;
        }
        if (Here is not { Lane: CinematicLane.Sounds })
            return false;
        switch (key.Keycode)
        {
            case Key.Bracketleft or Key.Bracketright:
                GoAlongSounds(key.Keycode == Key.Bracketleft ? -1 : 1);
                return true;
            case Key.Up or Key.Down:
                StepVolume(key.Keycode == Key.Up ? 1 : -1);
                return true;
            case Key.Key1 or Key.Key2 when !key.Echo:
                SetSoundGoesOn(key.Keycode == Key.Key2);
                return true;
            case Key.Key3 when !key.Echo:
                TurnFades();
                return true;
            case Key.B when !key.Echo:
                PutSoundHere();
                return true;
            case Key.H when !key.Echo:
                OfferSoundWho();
                return true;
            case Key.Y when !key.Echo:
                ChangeSound();
                return true;
            default:
                return false;
        }
    }

    // ---- What a composed shot is heard to do by itself --------------------------------------------------------------------------------------------

    /// <summary>Offers what the composed shot at the playhead, or that's chosen, is heard to do by itself, each to be silent or heard.</summary>
    private void OfferSilence()
    {
        if (!CanChange())
            return;
        if (_canvas.Lanes.Camera is not { } camera)
        {
            _tab.Say("One of the game's own shots is heard to do nothing by itself. X puts a sound in it.");
            return;
        }
        Hold();
        var menu = new PopupMenu();
        var silent = camera.Record.Silent ?? new ShotSilence();
        foreach (var (kind, i) in ShotHeardKind.All.Select((k, i) => (k, i)))
        {
            menu.AddCheckItem(kind.Name, i);
            menu.SetItemChecked(i, !kind.IsSilent(silent));
        }
        menu.IdPressed += i => EditKeys(camera.Shot, e =>
        {
            var kind = ShotHeardKind.All[(int)i];
            e.SetSilent(kind, !kind.IsSilent(silent));
            return Here;
        });
        PopUp(menu, _canvas.GetScreenPosition() + new Vector2(Math.Max(0, _canvas.Lanes.X(_tick)), _canvas.Lanes.TopOf(CinematicLane.Camera)));
    }

    /// <summary>Has one of the cast make no sound, or make theirs again.</summary>
    private void AddSilentLine(string who, Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        if (_canvas.Lanes.Camera is not { } camera || camera.Record.Cast.FirstOrDefault(m => m.Key == who) is not { } member)
            return;
        add("Hear their steps, voice and weapon", () => EditKeys(camera.Shot, e =>
        {
            e.SetSilent(who, !member.Silent);
            return Here;
        }), Key.None, 0);
        menu.SetItemAsCheckable(menu.ItemCount - 1, true);
        menu.SetItemChecked(menu.ItemCount - 1, !member.Silent);
    }
}
