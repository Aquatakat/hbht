using System.Globalization;
using System.Numerics;
using System.Text;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

/// <summary>
/// <c>camera plan</c>'s aims (docs/systems/battle-camera.md, section 12): a line for each targeting menu a party member opens, with its
/// kind, the turn into it, and at the last tick it's open the view's round from behind the one aiming at the body the cursor is on, how
/// far apart they stand, whether each is seen (the one sight test), the pose's pitch and distance, and whether the sequence after it
/// opens on a cut; whichever camera plays.
/// </summary>
internal static partial class PlanReport
{
    private sealed partial class Planner
    {
        private sealed class AimLine
        {
            public long Session;
            public int Ticks;
            public string Kind = "", Who = "", At = "", End = "";
            public float Turn, Round, Apart, Pitch, Distance, FromActor, FromTarget;
            public bool ActorSeen, TargetSeen, Cut, Reached;
            public string Pose = "", Visited = "";
            public int CutsWas, NotesWas, Closed = -1, ReachedAt = -1;
            public float Peak;
            public Shot? Was;
            public string? ActorHid, TargetHid;
            public Shot? Before;
        }

        private readonly List<AimLine> _aims = [];
        private AimLine? _aimOpen;
        private CombatState _aimStateWas;

        private static bool Targeting(CombatState s) => s is CombatState.TargetAttack or CombatState.TargetSpell or CombatState.TargetThrown or CombatState.PlaceArea;

        private static string AimKind(Battle b) => b.State switch
        {
            CombatState.TargetSpell => b.TargetsB.Most < 2 ? "spell on one" : "spell on several",
            CombatState.PlaceArea => "area",
            CombatState.TargetThrown => "throw",
            _ when b.Current is { } c && Battle.WeaponOf(c) is { } w && (w.Range > 0 || w.Missile is not null) && c.Action is CombatAction.Ranged or CombatAction.MeleeOrRanged => "ranged",
            _ => "blow",
        };

        private static Combatant? AimedAt(Battle b)
        {
            if (b.State == CombatState.TargetThrown)
            {
                foreach (var slot in b.TargetsA.SelectedSlots.Reverse())
                {
                    if (b.Slots[slot] is { } on)
                        return on;
                }
                return null;
            }
            return b.State == CombatState.PlaceArea ? null : b.CameraOwner;
        }

        private void AimTick(BattleDrawing drawing, BattleTimeline tl, long offset)
        {
            var b = drawing.Battle;
            var cam = drawing.Director.Camera;
            var pose = Shown(drawing);
            var state = b.State;
            var mine = b.Current is { Controlled: false };
            if (_aimOpen is { } closing && !(Targeting(state) && state == _aimStateWas))
            {
                closing.End = state.ToString();
                closing.Closed = tl.Now;
                _aimOpen = null;
            }
            if (Targeting(state) && mine && _aimOpen is null && pose is { } p0)
            {
                _aimOpen = new AimLine { Session = tl.Now + offset, Kind = AimKind(b), Who = b.Current!.Sheet.Name, Before = _shownWas ?? p0 };
                _aims.Add(_aimOpen);
            }
            if (_aimOpen is { } a && pose is { } now)
            {
                a.Ticks++;
                var placed = cam.Camera;
                var drawn = Shot.Of(placed.Position, placed.Aim, now.Yaw);
                if (a.Was is { } was)
                    a.Peak = MathF.Max(a.Peak, MathF.Abs(Shot.Wrap(now.Yaw - was.Yaw)) * 60 * 180 / MathF.PI);
                a.Was = now;
                if (a.Before is { } before)
                    a.Turn = MathF.Abs(Shot.Wrap(now.Yaw - before.Yaw)) * 180 / MathF.PI;
                var field = Field(drawing);
                var bodies = field.BodiesAt(tl.Now);
                if (AimedAt(b) is { } cursorOn && (cursorOn == b.Current && b.State == CombatState.TargetSpell
                    ? b.TargetsB.SelectedSlots.Select(i => b.Slots[i]).FirstOrDefault(x => x is not null && x != b.Current) ?? cursorOn : cursorOn) is { } target && bodies.FirstOrDefault(x => x.Body == b.Current) is { Body: not null } me
                    && bodies.FirstOrDefault(x => x.Body == target) is { Body: not null } them)
                {
                    a.At = target.Sheet.Name;
                    a.Apart = Vector2.Distance(new(me.At.X, me.At.Z), new(them.At.X, them.At.Z));
                    a.Round = target == b.Current ? 0 : CameraAim.RoundOf(drawn, me.At, them.At);
                    a.Pitch = drawn.Pitch * 180 / MathF.PI;
                    a.Distance = drawn.Distance;
                    a.FromActor = Vector3.Distance(drawn.Eye, me.At);
                    a.FromTarget = Vector3.Distance(drawn.Eye, them.At);
                    a.ActorHid = field.Arena.Sees(drawn, me.Sphere, bodies)?.ToString();
                    a.TargetHid = target == b.Current ? a.ActorHid : field.Arena.Sees(drawn, them.Sphere, bodies)?.ToString();
                    (a.ActorSeen, a.TargetSeen) = (a.ActorHid is null, a.TargetHid is null);
                    var chosenText = b.State == CombatState.TargetSpell ? "{" + string.Join("+", b.TargetsB.SelectedSlots.Select(i => b.Slots[i]?.Sheet.Name)) + "}" : "";
                    if (!a.Visited.EndsWith(cursorOn.Sheet.Name + chosenText, StringComparison.Ordinal))
                        a.Visited += (a.Visited == "" ? "" : ">") + cursorOn.Sheet.Name + chosenText;
                    var aim = drawing.Director.Aim;
                    a.Pose = "";
                    a.Reached = false;
                    if (aim.Active && aim.Choice?.Poses.TryGetValue(cursorOn, out var cp) == true)
                    {
                        var ps = cp.Pose;
                        a.Reached = Vector3.Distance(ps.Aim, now.Aim) < 0.05f && MathF.Abs(Shot.Wrap(ps.Yaw - now.Yaw)) < 0.01f;
                        if (a.Reached && a.ReachedAt < 0)
                            a.ReachedAt = a.Ticks;
                        a.Pose = string.Create(CultureInfo.InvariantCulture, $"pose {cp.Round:F0}° {ps.Pitch * 180 / MathF.PI:F0}° {ps.Distance:F1} back, eye {Vector3.Distance(ps.Eye, me.At):F1}/{Vector3.Distance(ps.Eye, them.At):F1}, {(field.Arena.Sees(ps, me.Sphere, bodies) is null ? "seen" : "HIDDEN")}/{(field.Arena.Sees(ps, them.Sphere, bodies) is null ? "seen" : "HIDDEN")}, shows {field.Arena.Showing(ps, me.Sphere, bodies).Shows * 7:F0}/7 and {field.Arena.Showing(ps, them.Sphere, bodies).Shows * 7:F0}/7, bystanders {string.Join("+", bodies.Where(x => x.Body != me.Body && x.Body != them.Body).Select(x => CameraScorer.Clutter(field.Arena.ShareOfPicture(ps, x), field.Arena.Tuning)).Where(c => c > 0.05f).OrderByDescending(c => c).Select(c => c.ToString("F1", CultureInfo.InvariantCulture)))}{(a.Reached ? ", reached" : ", short of it")}");
                    }
                    else if (aim.Active)
                        a.Pose = "no pose (held)";
                }
                (a.CutsWas, a.NotesWas) = (cam.Cuts, drawing.Director.Driver.Log!.Cuts.Count);
            }
            // A committed aim: the sequence's first 90 ticks after it, a cut among them.
            foreach (var done in _aims.Where(x => x.Closed >= 0 && tl.Now > x.Closed && tl.Now <= x.Closed + 90 && x.End != nameof(CombatState.Turn)))
            {
                if (cam.Cuts != done.CutsWas || drawing.Director.Driver.Log!.Cuts.Count != done.NotesWas)
                    done.Cut = true;
                (done.CutsWas, done.NotesWas) = (cam.Cuts, drawing.Director.Driver.Log!.Cuts.Count);
            }
            _aimStateWas = state;
        }

        private static string AimText(AimLine a) => string.Create(CultureInfo.InvariantCulture,
            $"aim {a.Session}+{a.Ticks} {a.Kind} {a.Who} at {(a.At == "" ? "-" : a.At)} ({a.Apart:F1} apart): turn {a.Turn:F1}° in {(a.ReachedAt < 0 ? "-" : a.ReachedAt.ToString(CultureInfo.InvariantCulture))} ticks at most {a.Peak:F0}°/s, round {a.Round:F0}°, pitch {a.Pitch:F0}°, {a.Distance:F1} back, eye {a.FromActor:F1} from {a.Who} and {a.FromTarget:F1} from the target; {a.Who} {(a.ActorSeen ? "seen" : "HIDDEN by " + a.ActorHid)}, target {(a.TargetSeen ? "seen" : "HIDDEN by " + a.TargetHid)}; [{a.Visited}] {a.Pose}; {(a.End == nameof(CombatState.Turn) ? "backed out" : "committed" + (a.Cut ? ", the sequence opening on a CUT" : ""))}");

        private void AimSummary(StringBuilder sb)
        {
            if (_aims.Count == 0)
                return;
            foreach (var kind in _aims.GroupBy(a => a.Kind))
            {
                var turns = kind.Select(a => a.Turn).Order().ToList();
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"aims, {kind.Key}: {kind.Count()}; turn median {turns[turns.Count / 2]:F0}°; actor hidden {kind.Count(a => a.At != "" && !a.ActorSeen)}, target hidden {kind.Count(a => a.At != "" && !a.TargetSeen)}; committed {kind.Count(a => a.End != nameof(CombatState.Turn))}, on a cut {kind.Count(a => a.Cut)}"));
            }
            foreach (var a in _aims)
                sb.AppendLine("  " + AimText(a));
        }
    }
}
