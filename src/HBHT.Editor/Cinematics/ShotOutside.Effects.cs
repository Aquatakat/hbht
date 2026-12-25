using HBHT.Core.Cinematics;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// A composed shot's effects from outside (docs/systems/editor.md#a-shots-effects-and-weather): where each is at the playhead, and the one that's chosen as a handle to move and raise.
public sealed partial class ShotOutside
{
    internal static readonly Color EffectColour = new(1, 0.6f, 0.3f);

    /// <summary>The effect that's held.</summary>
    private sealed class EffectHold(ShotBurst held, int tick, Vector2 pressed, Vector2 offset, bool lifts)
    {
        public string Key { get; } = held.Effect.Key;
        public ShotKeyMove Move { get; } = new(held.PlaceAt(tick).At);
        public Vector2 Pressed { get; } = pressed;
        public Vector2 Offset => offset;
        public bool Lifts => lifts;
        public bool IsMoving { get; set; }
        public Vector2 Last { get; set; } = pressed;

        /// <summary>Where the record would have it.</summary>
        public System.Numerics.Vector3 To => held.PositionFor(Move.At, tick);
    }

    private EffectHold? _effectHold, _effectNudged;

    /// <summary>The key of the effect that's chosen, or null.</summary>
    public string? PickedEffect
    {
        get;
        set
        {
            if (field == value)
                return;
            if (_effectNudged is not null)
                FinishNudging();
            field = value;
            _over.QueueRedraw();
        }
    }

    public Func<ShotEffect, string> EffectName { get; set; } = e => e.Key;

    public event Action<string>? EffectPicked;

    /// <summary>One is held somewhere else, by its record's own position, or with null, isn't any more.</summary>
    public event Action<string, System.Numerics.Vector3?>? EffectHeld;

    public event Action<string, System.Numerics.Vector3>? EffectMoved;

    private IEnumerable<ShotBurst> Bursts => _of?.Play.Particles.Effects.Where(b => b.IsThere) ?? [];

    private ShotBurst? PickedBurst => PickedEffect is { } key ? Bursts.FirstOrDefault(b => b.Effect.Key == key) : null;

    private Vector2? SeenEffect(ShotBurst burst) => Seen(burst.PlaceAt(_tick).At) is { } on ? new Vector2(on.X, on.Y) : null;

    /// <summary>The dot over the one that's chosen, which raises it.</summary>
    private Vector2? EffectTip => PickedBurst is { } burst && SeenEffect(burst) is { } on ? on - new Vector2(0, Tall) : null;

    private ShotBurst? EffectAt(Vector2 point) => Bursts.Select(b => (Burst: b, Off: SeenEffect(b)?.DistanceTo(point) ?? float.MaxValue)).Where(b => b.Off < Grasp).OrderBy(b => b.Burst != PickedBurst).ThenBy(b => b.Off).FirstOrDefault().Burst;

    /// <summary>Takes hold of the one that's chosen. Whether it was pressed.</summary>
    private bool TakeEffect(Vector2 point)
    {
        if (PickedBurst is not { } burst || SeenEffect(burst) is not { } on)
            return false;
        var lifts = EffectTip is { } tip && tip.DistanceTo(point) < Grasp;
        if (!lifts && EffectAt(point) != burst || !CanChange())
            return false;
        _effectHold = new EffectHold(burst, _tick, point, point - on, lifts);
        return true;
    }

    private void DragEffect(EffectHold hold, Vector2 point)
    {
        if (!hold.IsMoving && point.DistanceTo(hold.Pressed) < Slack)
            return;
        hold.IsMoving = true;
        if (hold.Lifts || Input.IsKeyPressed(Key.Z))
            hold.Move.Lift((hold.Last.Y - point.Y) * PerPixel(hold.Move.At.ToGodot()));
        else
            hold.Move.Point(_camera.ProjectRayOrigin(point - hold.Offset).ToNumerics(), _camera.ProjectRayNormal(point - hold.Offset).ToNumerics());
        hold.Last = point;
        EffectHeld?.Invoke(hold.Key, hold.To);
    }

    private void LetGo(EffectHold hold)
    {
        if (hold.Move.HasMoved)
            EffectMoved?.Invoke(hold.Key, hold.To);
        else
            EffectHeld?.Invoke(hold.Key, null);
        _over.QueueRedraw();
    }

    /// <summary>A key of the keyboard for the one that's chosen. Whether it was.</summary>
    private bool TakeEffectKey(InputEventKey key)
    {
        if (PickedBurst is not { } burst)
            return false;
        var by = key.ShiftPressed ? 1 : 0.1f;
        var way = (-_camera.GlobalBasis.Z).ToNumerics();
        Action<ShotKeyMove>? nudge = key.Keycode switch
        {
            Key.Left or Key.Right => m => m.Across(way, key.Keycode == Key.Right ? by : -by, 0),
            Key.Up or Key.Down => m => m.Across(way, 0, key.Keycode == Key.Up ? by : -by),
            Key.Pageup or Key.Pagedown => m => m.Lift(key.Keycode == Key.Pageup ? by : -by),
            _ => null,
        };
        if (nudge is null)
            return false;
        if (!CanChange())
            return true;
        _effectNudged ??= new EffectHold(burst, _tick, default, default, false) { IsMoving = true };
        nudge(_effectNudged.Move);
        _sinceNudge = 0;
        EffectHeld?.Invoke(_effectNudged.Key, _effectNudged.To);
        return true;
    }

    /// <summary>Lets go of one that's held, leaving it where it was. Whether there was one.</summary>
    private bool PutEffectBack()
    {
        var held = _effectHold is { IsMoving: true } ? _effectHold : _effectNudged;
        (_effectHold, _effectNudged) = (null, null);
        if (held is null)
            return false;
        EffectHeld?.Invoke(held.Key, null);
        return true;
    }

    private bool PickEffect(Vector2 point)
    {
        if (EffectAt(point) is not { } burst)
            return false;
        EffectPicked?.Invoke(burst.Effect.Key);
        return true;
    }

    /// <summary>Where one is on the screen, or the dot over the one that's chosen, for whoever drives the editor.</summary>
    internal Vector2? ScreenOfEffect(string? key, bool isDot = false) => (isDot ? EffectTip : (key is null ? PickedBurst : Bursts.FirstOrDefault(b => b.Effect.Key == key)) is { } burst ? SeenEffect(burst) : null) is { } at ? GlobalPosition + at : null;

    private void DrawEffects(OverPlace over)
    {
        foreach (var burst in Bursts.OrderBy(b => b == PickedBurst))
        {
            var place = burst.PlaceAt(_tick).At.ToGodot();
            var isPicked = burst == PickedBurst;
            var isOn = _tick >= burst.Effect.Tick && _tick < burst.End;
            var colour = isPicked ? Loose : EffectColour with { A = isOn ? 1 : 0.55f };
            if (IsSmall)
            {
                over.Dot(place, 2.5f, colour);
                continue;
            }
            if (isPicked && _of!.Play.Stage.HitFrom(place.ToNumerics() + new System.Numerics.Vector3(0, 0.05f, 0), -System.Numerics.Vector3.UnitY) is { } under)
            {
                over.Line(place, place + Vector3.Down * (under - 0.05f), colour with { A = 0.6f }, 1.5f);
                over.Ring(place + Vector3.Down * (under - 0.07f), 0.2f, colour with { A = 0.6f }, 1.5f);
            }
            if (over.Seen(place) is not { } on || !new Rect2(Vector2.Zero, Size).Grow(20).HasPoint(on))
                continue;
            foreach (var (size, its) in new[] { (9f, OverPlace.Shadow), (6.5f, colour) })
                _over.DrawColoredPolygon(Star(on, size), its);
            over.Say(on + new Vector2(11, 4), EffectName(burst.Effect), colour, isPicked ? 14 : 12);
            if (isPicked && EffectTip is { } tip)
            {
                _over.DrawLine(tip, tip + new Vector2(0, Tall - 8), colour, 2, true);
                _over.DrawCircle(tip, 6.5f, OverPlace.Shadow);
                _over.DrawCircle(tip, 5, colour);
            }
        }
    }

    /// <summary>An effect's mark, a star of eight points.</summary>
    private static Vector2[] Star(Vector2 at, float size) => [.. Enumerable.Range(0, 16).Select(i => at + Vector2.FromAngle(i * Mathf.Pi / 8) * (i % 2 == 0 ? size : size * 0.55f))];
}
