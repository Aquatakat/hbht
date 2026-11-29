using System.Globalization;
using System.Numerics;
using System.Text;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

/// <summary>
/// <c>camera plan</c>'s openings (docs/battle-camera-design.md, section 11): a line for each party member's turn opening, a turn straight
/// into another's among them, with the cut or that it was kept, the enemies framed, how far the character is from the middle, and the
/// view's turn in the second after with the character standing (up to the tick an aim takes the picture, if one does); and the tape's totals.
/// </summary>
internal static partial class PlanReport
{
    private sealed partial class Planner
    {
        private sealed class Opening
        {
            public long Session;
            public int Tick, Framed;
            public string Who = "";
            public bool Cut, Chained, Seen, NearestWithin, NearestFramed;
            public float Turn, OffMiddle, Yaw;
            public float? After, AimedAt;
            public Vector3 At;
            public Combatant? Body;
        }

        private readonly List<Opening> _openings = [];
        private object? _liveWas;
        private Shot? _shownWas;
        private int _cutsWas;

        private void OpeningTick(BattleDrawing drawing, BattleTimeline tl, long offset, bool shown)
        {
            var c = drawing.Composer;
            var cam = drawing.Director.Camera;
            var pose = Shown(drawing);
            var cut = cam.Cuts != _cutsWas;
            if (c.Live is { Current: { } who } live && !ReferenceEquals(live, _liveWas) && _shownWas is { } before && pose is { } now)
            {
                var field = Field(drawing);
                var bodies = field.BodiesAt(tl.Now);
                var placed = cam.Camera;
                var drawn = Shot.Of(placed.Position, placed.Aim, now.Yaw);
                var o = new Opening
                {
                    Session = tl.Now + offset, Tick = tl.Now, Who = who.Sheet.Name, Cut = cut, Chained = _liveWas is not null,
                    Turn = MathF.Abs(Shot.Wrap(now.Yaw - before.Yaw)) * 180 / MathF.PI, Yaw = now.Yaw, Body = who,
                };
                if (bodies.FirstOrDefault(x => x.Body == who) is { Body: not null } me)
                {
                    var arena = field.Arena;
                    o.Seen = arena.Sees(drawn, me.Sphere, bodies) is null;
                    o.OffMiddle = ShotFraming.OnScreen(drawn, me.At, arena.Lens) is var (x, y, _) ? MathF.Max(MathF.Abs(x), MathF.Abs(y)) : 0;
                    var enemies = bodies.Where(x => x.Body.Hostile && !x.Body.Sheet.IsDead && !x.Body.Freed)
                        .OrderBy(x => Vector2.Distance(new(x.At.X, x.At.Z), new(me.At.X, me.At.Z))).ToList();
                    if (enemies.Count > 0 && Vector2.Distance(new(enemies[0].At.X, enemies[0].At.Z), new(me.At.X, me.At.Z)) < arena.Tuning.PlannerOpenFall)
                        (o.NearestWithin, o.NearestFramed) = (true, arena.Framed(drawn, enemies[0].Sphere));
                    o.Framed = enemies.Count(x => arena.Framed(drawn, x.Sphere));
                    o.At = me.At;
                }
                _openings.Add(o);
            }
            if (pose is { } p)
            {
                // The ticks an aim has the picture aren't the turn's: a player opening targeting within the second is measured to the
                // tick before the aim took it (its entry pan isn't a swing).
                if (drawing.Director.Aim.Active && _shownWas is { } was)
                {
                    foreach (var o in _openings.Where(o => o.After is null && o.AimedAt is null && tl.Now > o.Tick && tl.Now <= o.Tick + 60))
                        o.AimedAt = was.Yaw;
                }
                foreach (var o in _openings.Where(o => o.After is null && tl.Now == o.Tick + 60))
                {
                    var moved = o.Body is { } b && c.BodyAt(b, tl.Now) is { } at ? Vector2.Distance(new(at.X, at.Z), new(o.At.X, o.At.Z)) : 0;
                    o.After = moved > 0.05f ? -1 : MathF.Abs(Shot.Wrap((o.AimedAt ?? p.Yaw) - o.Yaw)) * 180 / MathF.PI;
                }
            }
            if (shown && _openings.Count > 0 && _openings[^1].Tick == tl.Now)
                Console.WriteLine("  " + Line(_openings[^1]));
            (_liveWas, _shownWas, _cutsWas) = (c.Live, pose, cam.Cuts);
        }

        private static string Line(Opening o) => string.Create(CultureInfo.InvariantCulture,
            $"opened {o.Session} (drawn {o.Tick}) {o.Who}{(o.Chained ? " from another's turn" : "")}: {(o.Cut ? "cut" : "kept")} {o.Turn:F0}°, {(o.Seen ? "seen" : "UNSEEN")} {o.OffMiddle:F2} off middle, enemies framed {o.Framed}{(o.NearestWithin ? o.NearestFramed ? ", nearest framed" : ", NEAREST UNFRAMED" : "")}");

        private string AfterText(Opening o) => o.After is { } a ? a < 0 ? "the character moved" : string.Create(CultureInfo.InvariantCulture, $"{a:F0}°") : "-";

        private void OpeningSummary(StringBuilder sb)
        {
            if (_openings.Count == 0)
                return;
            var cut = _openings.Where(o => o.Cut).ToList();
            var standing = _openings.Where(o => o.After is >= 0).ToList();
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"openings {_openings.Count} ({_openings.Count(o => o.Chained)} straight from another's turn), cut {cut.Count}: <30° {cut.Count(o => o.Turn < 30)}, 30–60° {cut.Count(o => o.Turn is >= 30 and < 60)}, ≥60° {cut.Count(o => o.Turn >= 60)} (from watching {cut.Count(o => o.Turn >= 60 && !o.Chained)}, from another's turn {cut.Count(o => o.Turn >= 60 && o.Chained)}); "
                + $"character unseen {_openings.Count(o => !o.Seen)}; nearest within reach unframed {_openings.Count(o => o.NearestWithin && !o.NearestFramed)}; "
                + $"a second on, standing: turned ≥10° {standing.Count(o => o.After >= 10)} of {standing.Count}, median {Median(standing.Select(o => o.After!.Value).ToList()):F0}°"));
            foreach (var o in _openings)
                sb.AppendLine("  " + Line(o) + "; a second on " + AfterText(o));
        }
    }
}
