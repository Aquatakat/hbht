using System.Globalization;
using System.Numerics;
using System.Text;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

/// <summary>
/// <c>camera plan</c>'s openings (docs/systems/battle-camera.md, section 11): a line for each party member's turn opening, a battle's first
/// turn and a turn straight into another's among them, with the cut or that it was kept, the turn from the view before, the look's angle
/// from the nearest living enemy's bearing, the eye's distance from the character and its pitch, the enemies framed, how far the
/// character is from the middle, the view's turn in the second after with the character standing (up to the tick an aim takes the
/// picture, if one does), and in the second after the character first moves, how far the aim moves against them across their travel
/// (which the follow camera's lead along it doesn't explain) and how much the eye's distance from them changes; and the tape's totals.
/// </summary>
internal static partial class PlanReport
{
    private sealed partial class Planner
    {
        private sealed class Opening
        {
            public long Session;
            public int Tick, Framed, Enemies;
            public string Who = "";
            public string? Why;
            public bool Cut, Chained, First, Seen, NearestFramed, Nearer, Unseen;
            public bool? SameSide;
            public string? NearestHid;
            // With no enemy on the field, the spawn the opening looked to, where a reserve will stand, how far off its bearing and away.
            public string? Reserve;
            public float? OffReserve, ReserveFar;
            public string Terms = "";
            public float Turn, OffMiddle, Yaw, Eye, Pitch, AimMoved, DistanceWas, PitchWas;
            public float? OffNearest, NearestFar, After, AimedAt;
            public Vector3 At;
            public Combatant? Body;
            public object? Live;
            // The second after the character first moves: the tick, the aim's offset from them and the eye's distance then, and the most
            // the aim moved across their travel and the eye's distance changed.
            public int? MovedAt;
            public Vector3 Offset;
            public float EyeAtMove, Across, Along, EyeChange;
            public bool MoveDone;
        }

        private readonly List<Opening> _openings = [];
        private object? _liveWas;
        private object? _battleWas;
        private bool _chainPending;
        private Shot? _shownWas;
        private int _cutsWas;

        private void OpeningTick(BattleDrawing drawing, BattleTimeline tl, long offset, bool shown)
        {
            var c = drawing.Composer;
            var cam = drawing.Director.Camera;
            var pose = Shown(drawing);
            var cut = cam.Cuts != _cutsWas;
            var first = !ReferenceEquals(_battleWas, drawing.Battle);
            if (first)
                (_battleWas, _liveWas, _chainPending, _firstPending) = (drawing.Battle, null, false, true);
            if (c.Live is { } liveNow && !ReferenceEquals(liveNow, _liveWas))
                _chainPending = _liveWas is not null;
            var opener = c.Live?.Current ?? (drawing.Director.Driver.Log!.Openings is { Count: > 0 } dl && Math.Abs(dl[^1].Tick - tl.Now) <= 2 ? dl[^1].Who : null);
            if (cam.Opened is { First: true } && opener is { } who && _shownWas is { } before && pose is { } now)
            {
                var field = Field(drawing);
                var bodies = field.BodiesAt(tl.Now);
                var placed = cam.Camera;
                var drawn = Shot.Of(placed.Position, placed.Aim, now.Yaw);
                var o = new Opening
                {
                    Session = tl.Now + offset, Tick = tl.Now, Who = who.Sheet.Name, Cut = cut, Chained = _chainPending, Live = c.Live,
                    First = _firstPending,
                    Turn = MathF.Abs(Shot.Wrap(now.Yaw - before.Yaw)) * 180 / MathF.PI, Yaw = now.Yaw, Body = who,
                    AimMoved = Vector3.Distance(now.Aim, before.Aim), DistanceWas = before.Distance, PitchWas = before.Pitch * 180 / MathF.PI,
                };
                _firstPending = false;
                _chainPending = false;
                if (drawing.Director.Driver.Log!.Openings is { Count: > 0 } chosen && chosen[^1].Who == who && chosen[^1].Choice is { } ch)
                    {
                    (o.Nearer, o.Unseen, o.Why) = (ch.Nearer || ch.Outside, ch.Unseen, ch.Why);
                    o.Terms = string.Join("+", ch.Judgement.Terms.Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Name} {x.Cost:F2}")));
                }
                if (bodies.FirstOrDefault(x => x.Body == who) is { Body: not null } me)
                {
                    var arena = field.Arena;
                    o.Seen = arena.Sees(drawn, me.Sphere, bodies) is null;
                    o.OffMiddle = ShotFraming.OnScreen(drawn, me.At, arena.Lens) is var (x, y, _) ? MathF.Max(MathF.Abs(x), MathF.Abs(y)) : 0;
                    o.Eye = Vector3.Distance(drawn.Eye, me.At);
                    o.Pitch = drawn.Pitch * 180 / MathF.PI;
                    var enemies = bodies.Where(x => x.Body.Hostile && !x.Body.Sheet.IsDead && !x.Body.Freed)
                        .OrderBy(x => Vector2.Distance(new(x.At.X, x.At.Z), new(me.At.X, me.At.Z))).ToList();
                    if (enemies.Count > 0)
                    {
                        var to = new Vector2(enemies[0].At.X - me.At.X, enemies[0].At.Z - me.At.Z);
                        o.NearestFar = to.Length();
                        if (to.Length() > 1e-3f)
                            o.OffNearest = MathF.Abs(Shot.Wrap(drawn.Yaw - Shot.YawOf(Vector2.Normalize(to)))) * 180 / MathF.PI;
                        o.NearestFramed = arena.Framed(drawn, enemies[0].Sphere);
                        if (to.Length() > 1e-3f)
                        {
                            var bearing = Shot.YawOf(Vector2.Normalize(to));
                            o.SameSide = MathF.Sign(Shot.Wrap(drawn.Yaw - bearing)) == MathF.Sign(Shot.Wrap(before.Yaw - bearing));
                        }
                        o.NearestHid = arena.Sees(drawn, enemies[0].Sphere, bodies)?.ToString();
                    }
                    if (enemies.Count == 0 && drawing.Director.Driver.Log!.Openings is { Count: > 0 } looked && looked[^1].Who == who
                        && looked[^1].Choice is { Reserve: { } spawn, ReserveAt: { } spot })
                    {
                        var to = new Vector2(spot.At.X - me.At.X, spot.At.Z - me.At.Z);
                        (o.Reserve, o.ReserveFar, o.NearestFramed) = (spawn, to.Length(), arena.Framed(drawn, spot));
                        if (to.Length() > 1e-3f)
                            o.OffReserve = MathF.Abs(Shot.Wrap(drawn.Yaw - Shot.YawOf(Vector2.Normalize(to)))) * 180 / MathF.PI;
                    }
                    o.Framed = enemies.Count(x => arena.Framed(drawn, x.Sphere));
                    o.Enemies = enemies.Count;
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
                // The second after the character first moves, while the turn is still theirs and no aim has the picture.
                foreach (var o in _openings.Where(o => !o.MoveDone && tl.Now > o.Tick))
                {
                    if (!ReferenceEquals(o, _openings[^1]) || drawing.Director.Driver.Active || drawing.Director.Aim.Active || o.Body is null)
                    {
                        o.MoveDone = true;
                        continue;
                    }
                    var bodies = Field(drawing).BodiesAt(tl.Now);
                    if (bodies.FirstOrDefault(x => x.Body == o.Body) is not { Body: not null } me)
                        continue;
                    var shot = Shot.Of(drawing.Director.Camera.Camera.Position, drawing.Director.Camera.Camera.Aim, p.Yaw);
                    if (o.MovedAt is null)
                    {
                        if (Vector2.Distance(new(me.At.X, me.At.Z), new(o.At.X, o.At.Z)) > 0.05f)
                            (o.MovedAt, o.Offset, o.EyeAtMove) = (tl.Now, shot.Aim - me.At, Vector3.Distance(shot.Eye, me.At));
                        else if (tl.Now > o.Tick + 1200)
                            o.MoveDone = true;
                        continue;
                    }
                    var way = new Vector2(me.At.X - o.At.X, me.At.Z - o.At.Z);
                    var change = shot.Aim - me.At - o.Offset;
                    var along = way.Length() > 1e-3f ? Vector2.Dot(new Vector2(change.X, change.Z), Vector2.Normalize(way)) : 0;
                    var across = MathF.Sqrt(MathF.Max(0, change.LengthSquared() - along * along));
                    o.Across = MathF.Max(o.Across, across);
                    o.Along = MathF.Max(o.Along, MathF.Abs(along));
                    o.EyeChange = MathF.Max(o.EyeChange, MathF.Abs(Vector3.Distance(shot.Eye, me.At) - o.EyeAtMove));
                    if (tl.Now >= o.MovedAt + 60)
                        o.MoveDone = true;
                }
            }
            if (Environment.GetEnvironmentVariable("HBHT_OPEN_TRACE") is { } tr && tr.Split('-') is [var a0, var a1] && tl.Now + offset >= long.Parse(a0) && tl.Now + offset <= long.Parse(a1) && _openings.Count > 0 && _openings[^1].Body is { } tb
                && Field(drawing).BodiesAt(tl.Now).FirstOrDefault(x => x.Body == tb) is { Body: not null } tm)
            {
                var sh = Shot.Of(cam.Camera.Position, cam.Camera.Aim, pose?.Yaw ?? 0);
                var off = sh.Aim - tm.At;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"trace {tl.Now + offset}: at {tm.At.X:F2},{tm.At.Z:F2} aim-me {off.X:F2},{off.Y:F2},{off.Z:F2} eye-me {Vector3.Distance(sh.Eye, tm.At):F2} yaw {sh.Yaw * 180 / MathF.PI:F1} pitch {sh.Pitch * 180 / MathF.PI:F1} follow {drawing.Director.Follow.Active} kind {cam.Kind} state {c.Live is null}"));
            }
            if (shown && _openings.Count > 0 && _openings[^1].Tick == tl.Now)
                Console.WriteLine("  " + Line(_openings[^1]));
            (_liveWas, _shownWas, _cutsWas) = (c.Live, pose, cam.Cuts);
        }

        private bool _firstPending = true;

        private static string Line(Opening o) => string.Create(CultureInfo.InvariantCulture,
            $"opened {o.Session} (drawn {o.Tick}) {o.Who}{(o.First ? " first turn" : o.Chained ? " from another's turn" : "")}: {(o.Cut ? "cut" : "kept")} {o.Turn:F0}° (aim {o.AimMoved:F1}, from {o.DistanceWas:F1} at {o.PitchWas:F0}°), "
            + $"{Toward(o)}{(o.NearestFramed ? ", framed" : "")}{(o.NearestHid is { } nh ? ", nearest " + nh : "")}{(o.SameSide is { } ss ? ss ? ", side kept" : ", side changed" : "")}{(o.Terms == "" ? "" : ", costs " + o.Terms)}), eye {o.Eye:F1} at {o.Pitch:F0}°{(o.Nearer ? $" FELL BACK to {o.OffNearest:F0} off, {o.Eye:F1} ({o.Why})" : "")}{(o.Unseen ? " NO POSE SEES THEM" : "")}, "
            + $"{(o.Seen ? "seen" : "UNSEEN")} {o.OffMiddle:F2} off middle, enemies framed {o.Framed} of {o.Enemies}");

        // The opening's look: off the nearest enemy, or with none on the field, off the spawn where a reserve will stand.
        private static string Toward(Opening o) => o.Reserve is { } spawn
            ? string.Create(CultureInfo.InvariantCulture, $"no enemy on the field, off {spawn} where a reserve will stand {o.OffReserve:F0}° ({o.ReserveFar:F1} off")
            : string.Create(CultureInfo.InvariantCulture, $"off nearest {(o.OffNearest is { } a ? a.ToString("F0", CultureInfo.InvariantCulture) + "°" : "-")} ({o.NearestFar:F1} off");

        private static string MoveText(Opening o) => o.MovedAt is { } m
            ? string.Create(CultureInfo.InvariantCulture, $"first moved {m - o.Tick} ticks on: aim across {o.Across:F2}, along {o.Along:F2}, eye distance {o.EyeChange:F2}")
            : "never moved";

        private string AfterText(Opening o) => o.After is { } a ? a < 0 ? "the character moved" : string.Create(CultureInfo.InvariantCulture, $"{a:F0}°") : "-";

        private void OpeningSummary(StringBuilder sb)
        {
            if (_openings.Count == 0)
                return;
            var cut = _openings.Where(o => o.Cut).ToList();
            var standing = _openings.Where(o => o.After is >= 0).ToList();
            var moved = _openings.Where(o => o.MovedAt is not null && o.MoveDone).ToList();
            var offs = _openings.Where(o => o.OffNearest is not null).Select(o => o.OffNearest!.Value).ToList();
            var eyes = _openings.Select(o => o.Eye).Order().ToList();
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"openings {_openings.Count} ({_openings.Count(o => o.First)} first turns, {_openings.Count(o => o.Chained)} straight from another's turn), cut {cut.Count} (under 20° {cut.Count(o => o.Turn < 20)}, barely changing the picture, the aim under 3 and the distance changing under 3: {cut.Count(o => o.Turn < 20 && o.AimMoved < 3 && MathF.Abs(o.DistanceWas - o.Eye) < 3)}), kept {_openings.Count - cut.Count}; "
                + $"off nearest >30° {offs.Count(x => x > 30.5f)}, >90° {offs.Count(x => x > 90)}, most {(offs.Count == 0 ? 0 : offs.Max()):F0}°; "
                + $"eye median {eyes[eyes.Count / 2]:F1}, 90th {eyes[Math.Min(eyes.Count - 1, eyes.Count * 9 / 10)]:F1}, least {eyes[0]:F1}, most {eyes[^1]:F1}; brought nearer {_openings.Count(o => o.Nearer)}, none seeing {_openings.Count(o => o.Unseen)}; "
                + $"pitch least {_openings.Min(o => o.Pitch):F0}°, most {_openings.Max(o => o.Pitch):F0}°; "
                + $"character unseen {_openings.Count(o => !o.Seen)}, off middle most {_openings.Max(o => o.OffMiddle):F2}; "
                + $"a second on, standing: turned ≥10° {standing.Count(o => o.After >= 10)} of {standing.Count}, median {Median(standing.Select(o => o.After!.Value).ToList()):F0}°; "
                + $"the second after first moving ({moved.Count}): aim across most {(moved.Count == 0 ? 0 : moved.Max(o => o.Across)):F2}, median {Median(moved.Select(o => o.Across).ToList()):F2}; eye distance change most {(moved.Count == 0 ? 0 : moved.Max(o => o.EyeChange)):F2}, median {Median(moved.Select(o => o.EyeChange).ToList()):F2}"));
            foreach (var o in _openings)
                sb.AppendLine("  " + Line(o) + "; a second on " + AfterText(o) + "; " + MoveText(o));
        }
    }
}
