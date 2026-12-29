using System.Numerics;
using HBHT.Core.Physics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cameras;

/// <summary>A talker as the conversation camera sees it: its sphere and its eyes.</summary>
public readonly record struct TalkingBody(Vector3 Centre, float Radius, Vector3 Eyes)
{
    /// <summary>Alaron's eyes above his feet, for a body with no look (<c>CutSceneActor.Eyes</c>' formula gives about this).</summary>
    public const float DefaultEyeHeight = 1.62f;

    /// <summary>A body whose sphere's centre is <paramref name="at"/>, its scaled radius <paramref name="radius"/>, facing <paramref name="heading"/>.</summary>
    public static TalkingBody At(Vector3 at, float radius, Vector2 heading, EntityBody? look)
    {
        var height = look is { } l ? l.Height * l.Scale - Scripts.CutSceneActor.EyeBelowTop - radius : DefaultEyeHeight - radius;
        var forward = heading * Scripts.CutSceneActor.EyeForward;
        return new TalkingBody(at, radius, new Vector3(at.X + forward.X, at.Y + height, at.Z + forward.Y));
    }

    /// <summary>Someone who lies on the ground about where their sphere is (<see cref="Actors.BodyPose.Lies"/>), so it's the sphere's centre the shots look at.</summary>
    public static TalkingBody Lying(Vector3 at, float radius) => new(at, radius, at);
}

/// <summary>What a conversation's shots are fitted against: the collision, the drawn world if the host has one, the two talkers and anyone else nearby.</summary>
public sealed record DialogueScene(CollisionWorld World, VisibleWorld? Visible, TalkingBody Player, TalkingBody Npc, IReadOnlyList<ShotSubject> Others)
{
    public TalkingBody Of(Talker talker) => talker == Talker.Player ? Player : Npc;

    /// <summary>The point between their eyes, which every shot's way is tested from.</summary>
    public Vector3 Focus => (Player.Eyes + Npc.Eyes) / 2;
}

/// <summary>
/// The enhanced conversation camera (Camera: Enhanced, docs/systems/cameras.md): in place of the original's framing
/// (<see cref="FollowCamera.Frame"/>), it chooses a shot a page at a time (<see cref="DialoguePlanner"/>), places it on the side of
/// the line between the two talkers chosen as the conversation starts, tests it against the world and the bodies, falling down a
/// ladder to the original's framing, cuts to it, unless it's the one that's shown (<see cref="Same"/>), and lets it drift in
/// slowly. It writes the follow camera's eye and aim, so everything that reads the camera reads it.
/// </summary>
public sealed class DialogueCamera(DialoguePlanner planner, DialogueTuning? tuning = null)
{
    private readonly DialogueTuning _t = tuning ?? DialogueTuning.Default;

    public DialoguePlanner Planner { get; } = planner;

    /// <summary>The side of the line of action, +1 or −1 of its perpendicular (<see cref="Across"/>), or 0 before the first tick.</summary>
    public int Side { get; private set; }

    /// <summary>The shot the planner chose for the page showing.</summary>
    public DialogueShot Wanted { get; private set; }

    /// <summary>The shot that fitted and is shown: <see cref="Wanted"/>, or a step down the ladder.</summary>
    public DialogueShot Shown { get; private set; }

    /// <summary>Where the shot shown stands before its drift, or null for the original's framing.</summary>
    public Shot? Base { get; private set; }

    private long _tick, _shownAt;
    private object? _page;
    private bool _started;

    /// <summary>
    /// One tick: a new page (told by <paramref name="key"/> changing, the line shown, by value) is planned, and a new shot fitted and cut to;
    /// then the shot is drifted and written into <paramref name="camera"/>.
    /// </summary>
    public void Step(FollowCamera camera, DialogueScene scene, DialoguePage? page, object? key)
    {
        _tick++;
        if (Side == 0)
            Side = ChooseSide(scene, camera.Position, _t, Planner.Wants, Planner.FlipsSide);
        var wanted = Wanted;
        if (page is { } p && !Equals(key, _page))
        {
            _page = key;
            wanted = Planner.Next(p, _tick);
        }
        else if (!_started)
        {
            wanted = DialogueShot.TwoShot;
        }
        if (!_started || wanted != Wanted || Planner.Opening && Opening is null && page is not null)
        {
            var (shown, at) = (Shown, Base);
            Wanted = wanted;
            if (Planner.Opening && Opening is null)
                Open(scene);
            else
                (Shown, Base) = Fit(scene, Side, wanted, _t, Planner.Style);
            if (_started && Same(at, Base, _t))
            {
                (Shown, Base) = (shown, at);
                Planner.Keep(_shownAt);
            }
            else
            {
                _started = true;
                _shownAt = _tick;
                camera.Cut();
            }
        }
        if (Base is not { } shot)
        {
            camera.Frame(scene.World, scene.Player.Centre, scene.Npc.Centre);
            return;
        }
        var drift = MathF.Min(MathF.Min((_tick - _shownAt) / 60f * _t.DriftSpeed, _t.DriftMost), MathF.Max(shot.Distance - 1.5f, 0));
        camera.PlaceAt(shot.Eye + shot.Forward * drift);
        camera.AimAt(shot.Aim);
        camera.Orient();
    }

    /// <summary>
    /// Whether two shots are the same to look at, each where it stands before its drift, or both the original's framing (null). A shot
    /// wanted often falls down its ladder to the one that's shown, and a cut to that is a jump of the little they differ by and the
    /// drift so far, as an error looks.
    /// </summary>
    public static bool Same(Shot? a, Shot? b, DialogueTuning t) => a is { } x && b is { } y
        ? Vector3.Distance(x.Eye, y.Eye) <= t.SameEye && Vector3.Distance(x.Aim, y.Aim) <= t.SameAim
            && Vector3.Dot(x.Forward, y.Forward) >= MathF.Cos(Degrees.ToRadians(t.SameLook))
        : a is null && b is null;

    /// <summary>How this conversation opened, as shown, once its first page has: what the next conversation doesn't repeat.</summary>
    public DialogueOpening? Opening { get; private set; }

    /// <summary>
    /// The first page's shot: the planner's openings in order, the first that fits and isn't shown as the last conversation's was, or
    /// the first that fits if every one is.
    /// </summary>
    private void Open(DialogueScene scene)
    {
        (DialogueShot, Shot?, DialogueOpening, DialogueOpening)? first = null;
        foreach (var o in Planner.Openings)
        {
            var (shown, at, opening) = FitAt(scene, Side, o.Shot, _t, Planner.Style with { Turn = o.Turn });
            first ??= (shown, at, opening, o);
            if (opening != Planner.Last)
            {
                first = (shown, at, opening, o);
                break;
            }
        }
        var (s, a, op, planned) = first!.Value;
        if (planned != Planner.Openings[0])
        {
            Planner.Open(planned);
            Wanted = planned.Shot;
        }
        (Shown, Base, Opening) = (s, a, op);
    }

    /// <summary>The perpendicular of the line from Alaron to the npc, across the ground, a unit long.</summary>
    public static Vector3 Across(DialogueScene scene)
    {
        var u = Flat(scene.Npc.Eyes - scene.Player.Eyes);
        u = u.LengthSquared() > 1e-6f ? Vector3.Normalize(u) : Vector3.UnitX;
        return new Vector3(-u.Z, 0, u.X);
    }

    /// <summary>Which side of the line a point is on, +1 or −1.</summary>
    public static int SideOf(DialogueScene scene, Vector3 point) => Vector3.Dot(Flat(point - scene.Focus), Across(scene)) < 0 ? -1 : 1;

    /// <summary>
    /// The side of the line, chosen once as the conversation starts: the side where more of the shots the script will want fit
    /// (<paramref name="wants"/>, <see cref="DialoguePlanner.WantsOf"/>); on a tie, the side the camera is on, unless the other has
    /// clearly more room (<see cref="DialogueTuning.SideMargin"/> more, looked along to <see cref="DialogueTuning.SideReach"/>).
    /// </summary>
    /// <param name="flip">Whether, on a tie where the other side has about the same room (within <see cref="DialogueTuning.SideMargin"/>), the other side is taken: the seed's (<see cref="DialoguePlanner.FlipsSide"/>).</param>
    public static int ChooseSide(DialogueScene scene, Vector3 camera, DialogueTuning t, IReadOnlyCollection<DialogueShotKind>? wants = null,
        bool flip = false)
    {
        var side = SideOf(scene, camera);
        if (wants is not null)
        {
            var (here, there) = (Fitting(scene, side, t, wants), Fitting(scene, -side, t, wants));
            if (here != there)
                return there > here ? -side : side;
        }
        var room = Room(scene, side, t.SideReach);
        var other = Room(scene, -side, t.SideReach);
        if (other >= room + t.SideMargin)
            return -side;
        return flip && other > room - t.SideMargin ? -side : side;
    }

    /// <summary>How many of the shots wanted fit on a side, each of the kinds at either talker that has one.</summary>
    public static int Fitting(DialogueScene scene, int side, DialogueTuning t, IReadOnlyCollection<DialogueShotKind> wants)
    {
        var count = 0;
        foreach (var kind in wants)
        {
            if (kind is DialogueShotKind.OverShoulder or DialogueShotKind.Single or DialogueShotKind.Punch)
            {
                count += TryPlace(scene, side, new DialogueShot(kind, Talker.Npc), t, out _) ? 1 : 0;
                count += TryPlace(scene, side, new DialogueShot(kind, Talker.Player), t, out _) ? 1 : 0;
            }
            else
                count += TryPlace(scene, side, new DialogueShot(kind), t, out _) ? 1 : 0;
        }
        return count;
    }

    /// <summary>How far from the focus the way to one side is open, to <paramref name="reach"/>, tested from both ends and against the drawn world.</summary>
    public static float Room(DialogueScene scene, int side, float reach)
    {
        var from = scene.Focus;
        var to = from + Across(scene) * side * reach;
        var room = reach;
        if (SpherePhysics.Sweep(scene.World, from, to, 0.2f, skipSeeThrough: true, out var hit, out _))
            room = MathF.Min(room, Vector3.Distance(from, hit));
        if (SpherePhysics.Sweep(scene.World, to, from, 0.2f, skipSeeThrough: true, out hit, out _))
            room = MathF.Min(room, MathF.Max(0, Vector3.Distance(from, hit) - 0.4f));
        if (scene.Visible?.Raycast(from, to, out hit, out _, out _) == true)
            room = MathF.Min(room, Vector3.Distance(from, hit));
        return room;
    }

    /// <summary>The ladder a shot falls down when it doesn't fit, ending at the original's framing.</summary>
    public static IEnumerable<DialogueShot> Ladder(DialogueShot shot)
    {
        yield return shot;
        if (shot.Kind == DialogueShotKind.OverShoulder)
            yield return shot with { Kind = DialogueShotKind.Single };
        if (shot.Kind == DialogueShotKind.Punch)
            yield return shot with { Kind = DialogueShotKind.Single };
        // A single that can't be clean is honestly an over-the-shoulder.
        if (shot.Kind is DialogueShotKind.Single or DialogueShotKind.Punch)
            yield return shot with { Kind = DialogueShotKind.OverShoulder };
        if (shot.Kind != DialogueShotKind.TwoShot)
            yield return DialogueShot.TwoShot;
        if (shot.Kind != DialogueShotKind.Wide)
            yield return DialogueShot.Wide;
    }

    /// <summary>The first shot down <paramref name="wanted"/>'s ladder that fits, or the original's framing (a null shot).</summary>
    public static (DialogueShot Shown, Shot? At) Fit(DialogueScene scene, int side, DialogueShot wanted, DialogueTuning t,
        DialogueStyle style = default)
    {
        var (shown, at, _) = FitAt(scene, side, wanted, t, style);
        return (shown, at);
    }

    /// <summary>As <see cref="Fit"/>, and how it opened a conversation, if it did: the shot shown and the turn it stood at.</summary>
    public static (DialogueShot Shown, Shot? At, DialogueOpening Opening) FitAt(DialogueScene scene, int side, DialogueShot wanted,
        DialogueTuning t, DialogueStyle style = default)
    {
        foreach (var shot in Ladder(wanted))
        {
            // A shouted line's punch-in fallen to over the shoulder still pushes in: its nearer placings first.
            var nearFirst = wanted.Kind == DialogueShotKind.Punch && shot.Kind == DialogueShotKind.OverShoulder;
            if (TryPlace(scene, side, shot, t, out var at, out var placing, style, nearFirst))
            {
                var turns = Turns(t, style);
                var turn = shot.Kind is DialogueShotKind.TwoShot or DialogueShotKind.Wide && placing < turns.Count ? turns[placing] : 0;
                return (shot, at, new DialogueOpening(shot, turn));
            }
        }
        var original = new DialogueShot(DialogueShotKind.Original);
        return (original, null, new DialogueOpening(original));
    }

    /// <summary>The turns round the line a two-shot or a wide is tried at, in order: the style's first, then the rest of <see cref="DialogueTuning.AcrossYaws"/>.</summary>
    public static List<float> Turns(DialogueTuning t, DialogueStyle style)
    {
        var turns = t.AcrossYaws.ToList();
        if (turns.Remove(style.Turn))
            turns.Insert(0, style.Turn);
        return turns;
    }

    /// <summary>Whether <paramref name="shot"/> fits on <paramref name="side"/> in one of its placings, and where.</summary>
    public static bool TryPlace(DialogueScene scene, int side, DialogueShot shot, DialogueTuning t, out Shot at) =>
        TryPlace(scene, side, shot, t, out at, out _);

    /// <summary>As <see cref="TryPlace(DialogueScene, int, DialogueShot, DialogueTuning, out Shot)"/>, and which of its placings, counted from 0.</summary>
    /// <param name="nearFirst">For over the shoulder, its placings tight, snug, roomy and then nearer still: a punch-in's fallback.</param>
    public static bool TryPlace(DialogueScene scene, int side, DialogueShot shot, DialogueTuning t, out Shot at, out int placing,
        DialogueStyle style = default, bool nearFirst = false)
    {
        placing = 0;
        foreach (var (candidate, shows, foreground) in Placings(scene, side, shot, t, style, nearFirst))
        {
            if (Fits(scene, side, candidate, shows, foreground, t)
                && (shot.Kind is not (DialogueShotKind.Single or DialogueShotKind.Punch) || ListenerCover(scene, candidate, Other(shot.Subject), t, t.CleanAspect) <= t.SingleSliver))
            {
                at = candidate;
                return true;
            }
            placing++;
        }
        at = default;
        return false;
    }

    /// <summary>
    /// The share of the frame's width a talker's body covers in a shot: its head and chest (the two-shot's spheres) and its shoulders
    /// (<see cref="DialogueTuning.ShoulderPadOut"/>) projected across the screen (the
    /// whole lens, not its margins), their union clipped to the frame. 0 when it's out of the frame or behind the eye.
    /// </summary>
    /// <param name="aspect">The frame's width over its height: 4:3, the shots' safe area, unless given.</param>
    public static float ListenerCover(DialogueScene scene, Shot shot, Talker who, DialogueTuning t, float aspect = 4f / 3)
    {
        var body = scene.Of(who);
        var lens = new Lens(t.FieldOfView, aspect, 1);
        var spans = new List<(float From, float To)>();
        // The head, the chest, and a shoulder each side reaching past the body's sphere, as a pauldron or a cloak's shoulder does: the
        // talkers face each other, so their shoulders lie along the line's perpendicular.
        var shoulder = body.Eyes - Vector3.UnitY * t.ShoulderPadDrop;
        var aside = Across(scene) * t.ShoulderPadOut;
        foreach (var (at, r) in new[] { (body.Eyes, t.HeadRadius), (body.Eyes - Vector3.UnitY * t.ChestDrop, t.ChestRadius),
            (shoulder + aside, t.ShoulderPadRadius), (shoulder - aside, t.ShoulderPadRadius) })
        {
            var v = at - shot.Eye;
            var depth = Vector3.Dot(v, shot.Forward);
            if (depth <= 0.05f)
                continue;
            var y = Vector3.Dot(v, shot.Up) / (depth * lens.TanV);
            if (MathF.Abs(y) - r / (depth * lens.TanV) > 1)
                continue;
            var x = Vector3.Dot(v, shot.Right) / (depth * lens.TanH);
            var w = r / (depth * lens.TanH);
            var (from, to) = (MathF.Max(x - w, -1), MathF.Min(x + w, 1));
            if (to > from)
                spans.Add((from, to));
        }
        if (spans.Count == 0)
            return 0;
        spans.Sort();
        float covered = 0, start = spans[0].From, end = spans[0].To;
        foreach (var (from, to) in spans.Skip(1))
        {
            if (from > end)
            {
                covered += end - start;
                (start, end) = (from, to);
            }
            else
                end = MathF.Max(end, to);
        }
        return (covered + end - start) / 2;
    }

    /// <summary>
    /// How a single or a punch-in looks at its subject: how far round from the line to the listener the camera stands, in degrees (0
    /// behind the listener, 90 a profile); where the subject's eyes sit across the frame, as a share of the half-width, signed toward
    /// the listener's side (above 0, his nose toward the near edge, the room behind him); and the listener's cover in the widest frame
    /// drawn (<see cref="DialogueTuning.CleanAspect"/>).
    /// </summary>
    public static (float Angle, float Toward, float Cover) Measure(DialogueScene scene, DialogueShot shot, Shot at, DialogueTuning t)
    {
        var (x, l) = (scene.Of(shot.Subject), scene.Of(Other(shot.Subject)));
        var (toCamera, toListener) = (Flat(at.Eye - x.Eyes), Flat(l.Eyes - x.Eyes));
        var angle = toCamera.LengthSquared() < 1e-6f || toListener.LengthSquared() < 1e-6f ? 0
            : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(toCamera), Vector3.Normalize(toListener)), -1, 1)) * 180 / MathF.PI;
        var lens = new Lens(t.FieldOfView, t.CleanAspect, 1);
        var v = x.Eyes - at.Eye;
        var across = Vector3.Dot(v, at.Right) / (Vector3.Dot(v, at.Forward) * lens.TanH);
        var listenerSide = MathF.Sign(Vector3.Dot(l.Eyes - at.Eye, at.Right));
        return (angle, across * listenerSide, ListenerCover(scene, at, Other(shot.Subject), t, t.CleanAspect));
    }

    /// <summary>Where a shot may stand, best first: the talkers it must show, and the one whose shoulder is in front, if any.</summary>
    public static IEnumerable<(Shot Shot, Talker[] Shows, Talker Foreground)> Placings(DialogueScene scene, int side, DialogueShot shot,
        DialogueTuning t, DialogueStyle style = default, bool nearFirst = false)
    {
        var n = Across(scene) * side;
        var up = Vector3.UnitY;
        Talker[] both = [Talker.Player, Talker.Npc];
        switch (shot.Kind)
        {
            case DialogueShotKind.TwoShot or DialogueShotKind.Wide:
            {
                var wide = shot.Kind == DialogueShotKind.Wide;
                var subjects = new List<ShotSubject>();
                foreach (var b in new[] { scene.Player, scene.Npc })
                {
                    subjects.Add(new ShotSubject(b.Eyes, t.HeadRadius));
                    subjects.Add(new ShotSubject(b.Eyes - up * t.ChestDrop, t.ChestRadius));
                    if (wide)
                        subjects.Add(new ShotSubject(b.Centre, b.Radius));
                }
                var aim = ShotFraming.Middle(subjects) - up * t.AimDrop;
                var pitch = Degrees.ToRadians((wide ? t.WidePitch : t.TwoShotPitch) + style.Pitch);
                foreach (var turn in Turns(t, style))
                {
                    var (s, c) = MathF.SinCos(Degrees.ToRadians(turn));
                    var back = new Vector3(n.X * c + n.Z * s, 0, -n.X * s + n.Z * c);
                    var yaw = MathF.Atan2(back.X, back.Z);
                    var hold = ShotFraming.DistanceToHold(subjects, aim, yaw, pitch, t.Lens);
                    var distance = wide ? MathF.Max(hold * t.WideScale, t.WideNearest) : MathF.Max(hold, t.TwoShotNearest);
                    yield return (new Shot(aim, yaw, pitch, distance), both, Talker.None);
                }
                break;
            }
            case DialogueShotKind.OverShoulder:
            {
                var (x, l) = (scene.Of(shot.Subject), scene.Of(Other(shot.Subject)));
                var toL = Way(x.Eyes, l.Eyes, n);
                var aim = x.Eyes - up * t.AimDrop;
                // The roomy placing, then the snug and the tight, then nearer still, as rooms have space for; for a punch-in's
                // fallback, the tight, the snug and the roomy, then nearer still.
                (float, float, float) roomy = (t.ShoulderBack + style.Back, t.ShoulderSide + style.Side, t.ShoulderRise + style.Rise),
                    snug = (t.SnugShoulderBack, t.SnugShoulderSide, t.SnugShoulderRise),
                    tight = (t.TightShoulderBack, t.TightShoulderSide, t.TightShoulderRise);
                foreach (var (back, across, rise) in new[] { nearFirst ? tight : roomy, snug, nearFirst ? roomy : tight,
                    (t.TightShoulderBack * 0.75f, t.TightShoulderSide * 1.2f, t.TightShoulderRise),
                    (t.TightShoulderBack * 0.5f, t.TightShoulderSide * 1.4f, t.TightShoulderRise) })
                {
                    var eye = l.Eyes + toL * back + n * across + up * rise;
                    yield return (Shot.Of(eye, aim), [shot.Subject], Other(shot.Subject));
                }
                break;
            }
            case DialogueShotKind.Single or DialogueShotKind.Punch:
            {
                var (x, l) = (scene.Of(shot.Subject), scene.Of(Other(shot.Subject)));
                var toL = Way(x.Eyes, l.Eyes, n);
                var aim = x.Eyes - up * t.AimDrop;
                // The inside single: the camera beside the listener, or a little ahead of them toward the subject, out on the camera's
                // side of the line, so the listener is beside or behind the lens and the subject is seen from the front three-quarter,
                // no further round than SingleAngleMost. The view may turn toward the listener, giving the room in front of the
                // subject's face; never away. A punch-in stands nearer the subject.
                var gap = Vector3.Distance(Flat(x.Eyes), Flat(l.Eyes));
                var nearer = shot.Kind == DialogueShotKind.Punch ? t.PunchAhead : 0;
                foreach (var ahead in t.SingleAheads)
                foreach (var outward in t.SingleOuts)
                {
                    var along = gap - ahead - nearer;
                    if (along <= 0.1f)
                        continue;
                    var angle = MathF.Atan2(outward, along) * 180 / MathF.PI;
                    var distance = MathF.Sqrt(along * along + outward * outward);
                    if (angle > t.SingleAngleMost || distance < t.SingleNearest || distance > t.SingleFurthest)
                        continue;
                    var eye = x.Eyes + toL * along + n * outward + up * t.SingleRise;
                    foreach (var lead in t.SingleLeads)
                        yield return (Lead(Shot.Of(eye, aim), aim, l.Eyes, -MathF.Abs(lead), t), [shot.Subject], Talker.None);
                }
                break;
            }
        }
    }

    /// <summary>
    /// Whether a shot fits: on its side of the line; its eye reached from the focus without crossing the collision, from either side,
    /// or the drawn world; out of every body; each talker it shows within the lens, in sight of the collision and the drawn world, and
    /// no body in the way (the foreground shoulder taken at half its size).
    /// </summary>
    public static bool Fits(DialogueScene scene, int side, Shot shot, IReadOnlyList<Talker> shows, Talker foreground, DialogueTuning t)
    {
        var eye = shot.Eye;
        var focus = scene.Focus;
        if (Vector3.Dot(Flat(eye - focus), Across(scene) * side) <= 0.05f)
            return false;
        if (SpherePhysics.Blocked(scene.World, focus, eye, t.EyeRadius, skipSeeThrough: true)
            || SpherePhysics.Blocked(scene.World, eye, focus, t.EyeRadius, skipSeeThrough: true)
            || scene.Visible?.Raycast(focus, eye, out _, out _, out _) == true)
            return false;
        foreach (var b in scene.Others)
        {
            if (Vector3.Distance(eye, b.At) < b.Radius + 0.3f)
                return false;
        }
        foreach (var b in new[] { scene.Player, scene.Npc })
        {
            if (Vector3.Distance(eye, b.Centre) < b.Radius + 0.15f)
                return false;
        }
        var lens = t.Lens;
        var sight = new SightLines(null);
        sight.Bodies.AddRange(scene.Others);
        foreach (var who in shows)
        {
            var body = scene.Of(who);
            var other = scene.Of(Other(who));
            if (!ShotFraming.Holds(shot, new ShotSubject(body.Eyes, t.HeadRadius * 0.8f), lens))
                return false;
            if (SpherePhysics.Blocked(scene.World, eye, body.Eyes, 0.05f, skipSeeThrough: true)
                || SpherePhysics.Blocked(scene.World, body.Eyes, eye, 0.05f, skipSeeThrough: true)
                || scene.Visible?.Raycast(eye, body.Eyes, out _, out _, out _) == true)
                return false;
            var head = new ShotSubject(body.Eyes, 0.2f);
            if (sight.HiddenByBody(eye, head))
                return false;
            // The other talker hides this one's face only where it stands squarely across it: the shoulder in front of an over the
            // shoulder shot is taken at half its size.
            var scale = Other(who) == foreground ? 0.5f : 1f;
            var line = body.Eyes - eye;
            var along = Vector3.Dot(other.Centre + Vector3.UnitY * other.Radius - eye, line) / line.LengthSquared();
            var top = other.Centre + Vector3.UnitY * other.Radius;
            if (along is > 0 and < 1 && Vector3.Distance(eye + line * along, top) < other.Radius * scale)
                return false;
        }
        return true;
    }

    /// <summary>A shot's view turned away from the listener's side of the frame by <paramref name="lead"/> of the half-width, so the subject sits off-centre on the listener's side and the listener nearer the edge.</summary>
    private static Shot Lead(Shot straight, Vector3 aim, Vector3 listener, float lead, DialogueTuning t)
    {
        if (lead == 0)
            return straight;
        var listenerSide = MathF.Sign(Vector3.Dot(listener - straight.Eye, straight.Right));
        var turned = aim - straight.Right * listenerSide * lead * Vector3.Distance(straight.Eye, aim) * MathF.Tan(t.FieldOfView * MathF.PI / 360) * 4f / 3;
        return Shot.Of(straight.Eye, turned);
    }

    private static Talker Other(Talker t) => t == Talker.Player ? Talker.Npc : Talker.Player;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

    /// <summary>The way across the ground from <paramref name="from"/> to <paramref name="to"/>, or along the line's perpendicular if they're on top of each other.</summary>
    private static Vector3 Way(Vector3 from, Vector3 to, Vector3 fallback)
    {
        var w = Flat(to - from);
        return w.LengthSquared() > 1e-6f ? Vector3.Normalize(w) : new Vector3(fallback.Z, 0, -fallback.X);
    }
}
