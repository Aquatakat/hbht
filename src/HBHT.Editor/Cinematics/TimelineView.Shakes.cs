using Godot;
using HBHT.Core.Cinematics;
using HBHT.Plugins.Records;

namespace HBHT.Editor;

// The shakes of a composed shot's camera, on a lane of their own (docs/systems/editor.md#a-cameras-shakes).
public sealed partial class TimelineView
{
    /// <summary>The shake that's chosen, or null.</summary>
    private ShotShake? ShakeHere => Here is { Lane: CinematicLane.Shakes } pick ? _canvas.Lanes.Camera?.Record.Camera.Shakes?.FirstOrDefault(s => s.Tick == pick.At) : null;

    /// <summary>What there is to say of a shake: when, for how long and how much.</summary>
    internal static string SaysShake(ShotShake shake) =>
        $"The camera shakes for {CinematicTimeline.Seconds(shake.Length)}, by {shake.Strength:0.##}° and {shake.Speed ?? ShotShaking.UsualSpeed:0.##} {(shake.Speed == 1 ? "time" : "times")} a second.";

    /// <summary>Has the shake that's chosen be of a kind, or puts one in at the playhead.</summary>
    private void SetShake(int which)
    {
        var kind = ShotShaking.Kinds[which];
        if (ShakeHere is { } shake)
        {
            EditShake(e => e.SetShake(shake.Tick, kind.Strength, kind.Speed));
            return;
        }
        AddShake(kind);
    }

    /// <summary>Puts a shake in: over all of the shot, or from the playhead for a second and a half.</summary>
    private void AddShake(ShotShakeKind kind)
    {
        if (_now is not { } now)
        {
            _tab.Say("The camera of a shot that's a scene's is its animation's. Only one of your own shots can be shaken.");
            return;
        }
        Hold();
        var last = Math.Max(1, _timeline!.Shots[now.Shot].Drawn);
        var (tick, length) = kind.IsThroughout ? ShotShaking.Throughout(last) : (now.Tick, 90);
        EditKeys(now.Shot, e => new CinematicPick(CinematicLane.Shakes, now.Shot, e.AddShake(new ShotShake(tick, length, kind.Strength, kind.Speed))),
            () => _tab.Say($"{(ShakeHere is { } put ? SaysShake(put) : "")} Ctrl+Z takes it back."));
    }

    /// <summary>Lists the kinds of shake, under a button or at the playhead.</summary>
    private void OfferShakes(Button? under = null)
    {
        if (!CanChange())
            return;
        var menu = new PopupMenu();
        foreach (var kind in ShotShaking.Kinds)
            menu.AddItem(SaysKind(kind));
        menu.IdPressed += i => AddShake(ShotShaking.Kinds[(int)i]);
        PopUp(menu, under is not null ? under.GetScreenPosition() + new Vector2(0, under.Size.Y) : _canvas.GetScreenPosition() + new Vector2(Math.Max(0, _canvas.Lanes.X(_tick)), _canvas.Lanes.TopOf(CinematicLane.Shakes) + CinematicLanes.ShakesHigh));
    }

    private static string SaysKind(ShotShakeKind kind) => $"{kind.Name}, {(kind.IsThroughout ? "all through the shot" : "for a moment")}";

    /// <summary>Those that can be put in, for a menu.</summary>
    private void AddShakeLines(Action<string, Action, Key, KeyModifierMask> add)
    {
        foreach (var kind in ShotShaking.Kinds)
            add($"Shake the camera: {char.ToLowerInvariant(kind.Name[0])}{SaysKind(kind)[1..]}", () => AddShake(kind), Key.None, 0);
    }

    /// <summary>What can be done with one that's chosen, for a menu.</summary>
    private void AddShakeLines(Action<string, Action, Key, KeyModifierMask> add, PopupMenu menu)
    {
        for (var i = 0; i < ShotShaking.Kinds.Count; i++)
        {
            var (which, kind) = (i, ShotShaking.Kinds[i]);
            add(kind.Name, () => SetShake(which), Key.Key1 + i, 0);
            menu.SetItemAsRadioCheckable(menu.ItemCount - 1, true);
            menu.SetItemChecked(menu.ItemCount - 1, ShakeHere is { } shake && (shake.Strength, shake.Speed) == (kind.Strength, kind.Speed));
        }
        menu.AddSeparator();
        add("Stronger", () => StepShake(1), Key.Up, 0);
        add("Weaker", () => StepShake(-1), Key.Down, 0);
        add("Copy it to the playhead", CopyShot, Key.D, KeyModifierMask.MaskCtrl);
    }

    private void StepShake(int steps)
    {
        if (ShakeHere is { } shake)
            EditShake(e => e.StepShake(shake.Tick, steps));
    }

    /// <summary>Makes an edit to the shake that's chosen, which stays so.</summary>
    private void EditShake(Action<ShotEdits> edit)
    {
        if (Here is not { } pick)
            return;
        EditKeys(pick.Shot, e =>
        {
            edit(e);
            return pick;
        });
    }

    /// <summary>Has one begin at another time and last so long.</summary>
    private void TimeShake(CinematicPick pick, int to, int length) => EditKeys(pick.Shot, e =>
    {
        e.TimeShake(pick.At, to, length);
        return pick with { At = to };
    });

    private void NudgeShake(CinematicPick pick, int by)
    {
        if (ShakeHere is not { } shake || _canvas.Lanes.Camera is not { Record.Camera.Shakes: { } all } camera)
            return;
        var to = pick.At + by;
        // Past any that's in its way.
        while (all.Any(s => s.Tick == to && s != shake))
            to += Math.Sign(by);
        if (to <= camera.Last && to + shake.Length > 1)
            TimeShake(pick, to, shake.Length);
    }

    private void CopyShake(CinematicPick pick)
    {
        if (_now is not { } now || now.Shot != pick.Shot || _canvas.Lanes.Camera?.Record.Camera.Shakes?.Any(s => s.Tick == now.Tick) == true)
        {
            _tab.Say("Put the playhead where the copy's to be, in the same shot and where no other shake begins.");
            return;
        }
        EditKeys(pick.Shot, e =>
        {
            e.CopyShake(pick.At, now.Tick);
            return pick with { At = now.Tick };
        });
    }

    /// <summary>A key of the keyboard that's for the shakes. Whether it was.</summary>
    private bool OnShakeKey(InputEventKey key)
    {
        if (key.Keycode == Key.K && !key.Echo)
        {
            OfferShakes();
            return true;
        }
        if (ShakeHere is null)
            return false;
        switch (key.Keycode)
        {
            case Key.Key1 or Key.Key2 or Key.Key3 when !key.Echo:
                SetShake((int)(key.Keycode - Key.Key1));
                return true;
            case Key.Up or Key.Down:
                StepShake(key.Keycode == Key.Up ? 1 : -1);
                return true;
            default:
                return false;
        }
    }
}
