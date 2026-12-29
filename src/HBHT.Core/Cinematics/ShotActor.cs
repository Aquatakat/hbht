using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Someone or something in a composed shot on one tick of it.</summary>
/// <param name="Feet">Where they stand, in the map set, or where a thing is.</param>
/// <param name="Heading">The way they face, across the ground.</param>
/// <param name="State">The state of their actor's animations that its scene is posed by, and <paramref name="Clock"/> how far into it they are, from 1; or −1 for what has none.</param>
/// <param name="Held">The scene of what's in their hand, or null, and <paramref name="HeldScale"/> how many times its own size it is.</param>
/// <param name="Animation">For a scene, the animation that's playing on it, <paramref name="Clock"/> into it, or null at rest.</param>
public readonly record struct ShotPose(Vector3 Feet, Vector2 Heading, int State, int Clock, RecordId? Held = null, RecordId? Animation = null, float HeldScale = 1);

/// <summary>
/// One of a composed shot's cast (docs/systems/cinematics.md#composed-shots). Where they are, how they stand and what they're doing on a tick comes of all the ticks before it, as an actor's animations do, so the shot is played
/// for them from its first key to as far as is asked for, once, and kept: any tick is then the same whichever was shown before it.
/// </summary>
/// <remarks>
/// On foot their feet are kept from sliding by playing the walk by the way they go rather than by the clock: each tick it's moved on until its own steps have come as far. They take the walk or the run, whichever's own pace is
/// nearer what their keys ask, and their steps are made a little longer or shorter so that the last ends where they do. An animation that carries them is the other way about: it's played by the clock, and they go as it does.
/// </remarks>
public sealed partial class ShotActor
{
    /// <summary>How far they turn in a tick, in radians: 10°.</summary>
    private const float Turn = 10 * MathF.PI / 180;

    /// <summary>The least two places are apart to be walked between, rather than shifted.</summary>
    private const float Stride = 0.05f;

    /// <summary>How long they take to get up to their pace and to slow from it, in ticks, or a quarter of the way if that's less.</summary>
    internal const int Ease = 15;

    /// <summary>How steeply they take a step: this much up or down for each unit along, and a little besides. Anything higher than a step is a drop, which they're at the foot of at once.</summary>
    private const float Steepest = 1.5f, Least = 0.02f, Highest = 1;

    private readonly Func<Vector3, float?> _ground;
    private readonly Vector3 _origin;
    private readonly List<ShotPathKey> _places;
    private readonly List<ShotPathKey> _ways;
    private readonly ShotTrack _place, _way;
    private readonly ActorMotion? _motion;
    private readonly ActorClips? _clips;
    private readonly PluginSet _plugins, _assets;
    private readonly bool _onFoot;
    private readonly List<ShotPose> _played = [];
    private readonly int _first;

    // How it's going as far as it's been played.
    private Vector3 _feet;
    private Vector2 _heading;
    private float _due;
    private bool _isFresh = true, _isLast, _stopping;
    private float _stretch = 1;
    private ShotCue? _cue;
    private bool _isBegun, _isDone;

    /// <param name="cast">Who has the places in the party.</param>
    /// <param name="ground">The ground nearest a height at a place in the map set, or null for none.</param>
    /// <param name="origin">Where the shot's coordinates start in the map set.</param>
    /// <param name="assets">Where its scene is read from, which has been already: an edit gives the records a new set, and leaves the files. The same as <paramref name="plugins"/> where it's left out.</param>
    /// <param name="surface">What the ground is made of at a place, by its number, which their steps are heard by; null where nobody's to hear them.</param>
    internal ShotActor(PluginSet plugins, ShotMember member, ScriptCast cast, Func<Vector3, float?> ground, Vector3 origin, uint seed, PluginSet? assets = null, Func<Vector3, int>? surface = null)
    {
        (_plugins, Member, _ground, _origin, Seed, _assets) = (plugins, member, ground, origin, seed, assets ?? plugins);
        if (member.Entity is { } entity)
        {
            Entity = cast.At(entity);
            Look = Entity is { } who ? plugins.TryGet<DbRecord>(who)?.Body : null;
        }
        else if (member.Model is { Type: RecordTypes.Actor } actor)
        {
            // Nobody's: it has no shadow and nobody meets its eyes, so only what draws it is of any account.
            Look = new EntityBody(actor, 0.5f, 1, 1);
        }
        else
        {
            Scene = member.Model;
            _clips = Scene is { } scene ? ActorScenes.Of(_assets).Get(scene)?.Clips(0) : null;
        }
        if (Look is not null && plugins.TryGet<ActorRecord>(Look.Actor) is { } record)
        {
            _motion = ActorMotion.AsDrawn(_assets, record, new Lcg(seed));
            // What burns on them starts as their animations have it start, which is kept with the rest.
            if (_motion is not null && plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(record.Scene)) is { Emitters.Count: > 0 } emitters)
                (Emitters, _motion.Starts) = (emitters, Starts);
        }
        _onFoot = member is { Entity: not null, Flies: false };
        if (surface is not null && _motion is not null && Entity is { } heard)
            Hear(plugins, plugins.TryGet<DbRecord>(heard)?.Sounds, surface);
        _places = [.. member.Path.Where(k => k.Position is not null).OrderBy(k => k.Tick)];
        _ways = [.. member.Path.Where(k => k.Facing is { } f && new Vector2(f.X, f.Z).LengthSquared() > 1e-12f).OrderBy(k => k.Tick)];
        _place = new ShotTrack(_places.Select(k => new TrackKey(k.Tick, _origin + k.Position!.Value, k.Cut, k.Easing == ShotEasing.None)), Cuts());
        _way = new ShotTrack(Turns(), Cuts());
        _first = Math.Min(0, member.Path.Select(k => k.Tick).Concat((member.Cues ?? []).Select(c => c.Tick)).DefaultIfEmpty(0).Min());
    }

    /// <summary>What its record says.</summary>
    public ShotMember Member { get; }

    /// <summary>What its animations' branches roll from, and their eyes blink by.</summary>
    public uint Seed { get; }

    /// <summary>Whether they go over the ground, rather than wherever they're put.</summary>
    public bool OnFoot => _onFoot;

    public string Key => Member.Key;

    /// <summary>Who it is, whoever has the place in the party that it may be, or null for no one or a thing.</summary>
    public RecordId? Entity { get; }

    /// <summary>What an entity or an actor is drawn by, or null for a scene, or for someone who isn't there.</summary>
    public EntityBody? Look { get; }

    /// <summary>The scene it is, or null for an entity or an actor.</summary>
    public RecordId? Scene { get; }

    /// <summary>Whether there's anyone to be seen: not where it's a place in the party that no one has.</summary>
    public bool IsThere => Look is not null || Scene is not null;

    /// <summary>Whether someone or something of a shot is there to be seen, with the party as it is.</summary>
    public static bool IsThereIn(PluginSet plugins, ShotMember member, ScriptCast cast) =>
        member.Entity is { } entity ? cast.At(entity) is { } who && plugins.TryGet<DbRecord>(who)?.Body is not null : member.Model is not null;

    /// <summary>What its actor's animations are, for posing it by, or null for none.</summary>
    public ActorMotion? Motion => _motion;

    /// <summary>How many times its model's own size it's drawn.</summary>
    public float Scale => (Member.Scale ?? 1) * (Look?.Scale ?? 1);

    /// <summary>What the camera looks at to look at them: their eyes, or where a thing is. Someone who isn't there would have theirs at a man's height.</summary>
    public Vector3 AimAt(int tick) => At(tick).Feet + new Vector3(0, Member.Entity is null ? 0 : (Look is { } look ? look.Height * Scale : 1.7f) - CutSceneActor.EyeBelowTop, 0);

    /// <summary>What their scene's emitters are, or null where it has none.</summary>
    internal EmittersRecord? Emitters { get; }

    /// <summary>The first tick there is of them, from which they're played.</summary>
    internal int First => _first;

    private readonly List<(int Tick, int Request)> _starts = [];
    private int _now;

    private void Starts(int request) => _starts.Add((_now, request));

    /// <summary>The requests that they start emitters for after one tick and by another.</summary>
    internal IEnumerable<int> StartsIn(int after, int by)
    {
        At(by);
        // As they stood before the shot began they burnt already, over and over.
        if (after < _first && Before is { } before)
        {
            for (var tick = after + 1; tick <= Math.Min(by, _first - 1); tick++)
            {
                if ((_first - tick) % before.Every == 0)
                    yield return before.Request;
            }
        }
        for (var i = FirstAfter(after); i < _starts.Count && _starts[i].Tick <= by; i++)
            yield return _starts[i].Request;
    }

    private int FirstAfter(int tick)
    {
        var (from, to) = (0, _starts.Count);
        while (from < to)
        {
            var middle = (from + to) / 2;
            (from, to) = _starts[middle].Tick <= tick ? (middle + 1, to) : (from, middle);
        }
        return from;
    }

    /// <summary>What they started over and over before their first tick, had they been as they are on it, and how often; or null for nothing, as where they begin on something else.</summary>
    private (int Request, int Every)? Before
    {
        get
        {
            At(_first);
            if (CueAt(_first) is { Mode: not ShotCueMode.Repeated } || _starts is not [{ Request: var request } first, ..] || first.Tick != _first)
                return null;
            return _motion!.Machine.Actor.StateFor(request) is { } state ? (request, Math.Max(1, _motion.Machine.Length(state))) : null;
        }
    }

    /// <summary>Where one of their scene's locators is in the map set on a tick, as they're drawn, or null where it hasn't got it.</summary>
    internal Matrix4x4? Locator(int tick, int locator)
    {
        var pose = At(tick);
        return _motion?.LocatorAt(locator, pose.State, pose.Clock, Rig, GazeAt(tick)?.Head) is { } local ? local * Placed(pose) : null;
    }

    // ---- Its hands ---------------------------------------------------------------------------------------------------

    private ActorGrips? _grips;
    private bool _isGripped;

    /// <summary>How their fingers are on a tick on what they hold (docs/formats/actors.md#grips), or null for as what they're doing has them.</summary>
    public IReadOnlyList<GripLayer>? FingersAt(int tick)
    {
        if (!_isGripped)
            (_grips, _isGripped) = (Look is { } look && _assets.TryGet<ActorRecord>(look.Actor) is { } actor ? ActorGrips.For(_assets, actor) : null, true);
        if (_grips is not { } grips || Member.Holds is not { Count: > 0 })
            return null;
        var layers = new List<GripLayer>();
        foreach (var hand in grips.Hands)
            GripLayer.Add(layers, hand, ago => At(Math.Max(0, tick - ago)).Held is { } model && grips.InHand(model) is { } pose && pose.Hand == hand ? pose : null);
        return layers.Count == 0 ? null : layers;
    }

    // ---- Looking -----------------------------------------------------------------------------------------------------

    private HeadRig? _rig;
    private bool _isRigged;
    private (IReadOnlyList<HeadLook> Head, IReadOnlyList<HeadLook> Eyes)? _looks;
    private IReadOnlyList<ExpressionCue>? _faces;

    /// <summary>What's on their face on a tick (docs/formats/actors.md#expressions), or null for nothing.</summary>
    public FaceMix? ShowsAt(int tick) => Member.Expressions is not { Count: > 0 } expressions ? null
        : ExpressionCues.At(_faces ??= [.. expressions.OrderBy(e => e.Tick).Select(e => new ExpressionCue(e.Tick, Math.Max(0, e.Ticks ?? ExpressionCues.UsualTicks), e.Expression, e.Strength ?? 1))], tick);

    /// <summary>The cast they're of, to look at.</summary>
    internal IReadOnlyList<ShotActor> Among { get; set; } = [];

    /// <summary>What their head is, or null for none that can be told.</summary>
    public HeadRig? Rig
    {
        get
        {
            if (!_isRigged)
                (_rig, _isRigged) = (_motion is not null && Look is { } look ? HeadRig.For(_assets, look) : null, true);
            return _rig;
        }
    }

    /// <summary>
    /// Which way their head and their eyes are turned over what they're doing on a tick (docs/formats/actors.md#heads), or null for as that has it. Whoever they look at may change without them, so it's worked out as it's asked for and not kept.
    /// </summary>
    public Gaze? GazeAt(int tick)
    {
        if (Member.Looks is not { Count: > 0 } looks || Rig is not { } rig)
            return null;
        var (heads, eyes) = _looks ??= Told(looks);
        var pose = At(tick);
        return rig.Stand(pose.State, pose.Clock) is { } stand ? HeadLooks.At(heads, eyes, tick, rig, stand) : null;
    }

    private (IReadOnlyList<HeadLook>, IReadOnlyList<HeadLook>) Told(IReadOnlyList<ShotLook> looks)
    {
        var (heads, eyes) = (new List<HeadLook>(), new List<HeadLook>());
        foreach (var l in looks.OrderBy(l => l.Tick))
        {
            var look = new HeadLook(l.Tick, Math.Max(0, l.Ticks ?? HeadLooks.UsualTicks), PlaceOf(l), new HeadTurn(l.Turn, l.Nod, l.Tilt), l.EyesOnly);
            eyes.Add(HeadLooks.ForEyes(look, heads.Count > 0 ? heads[^1] : null));
            if (!l.EyesOnly)
                heads.Add(look);
        }
        return (heads, eyes);
    }

    private Func<int, Vector3?>? PlaceOf(ShotLook look)
    {
        if (look.Position is { } spot)
            return tick => InScene(tick, _origin + spot);
        // Whoever isn't there isn't looked at.
        return look.At is { } who ? tick => Among.FirstOrDefault(a => a.Key == who) is { IsThere: true } other ? InScene(tick, other.FaceAt(tick)) : null : null;
    }

    private Vector3? InScene(int tick, Vector3 place) => Matrix4x4.Invert(Placed(At(tick)), out var back) ? Vector3.Transform(place, back) : null;

    /// <summary>Where whoever looks at them looks: their eyes, as their animations have them.</summary>
    private Vector3 FaceAt(int tick)
    {
        var pose = At(tick);
        return Rig?.Stand(pose.State, pose.Clock) is { } stand ? Vector3.Transform(stand.Eyes, Placed(pose)) : AimAt(tick);
    }

    /// <summary>Where they're drawn: their size, the way they face, and where they are.</summary>
    private Matrix4x4 Placed(ShotPose pose) =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateRotationY(MathF.Atan2(pose.Heading.X, pose.Heading.Y)) * Matrix4x4.CreateTranslation(pose.Feet);

    public ShotPose At(int tick)
    {
        while (_played.Count <= Math.Max(0, tick - _first))
            _played.Add(Step(_first + _played.Count));
        return _played[Math.Max(0, tick - _first)];
    }

    /// <summary>How far a cut takes them on a tick, or nowhere on one that none is on.</summary>
    internal Vector3 JumpAt(int tick) => Member.Path.Any(k => k.Cut && k.Tick == tick) ? At(tick).Feet - At(tick - 1).Feet : Vector3.Zero;

    private IEnumerable<int> Cuts() => Member.Path.Where(k => k.Cut).Select(k => k.Tick);

    /// <summary>The ways it faces as angles, each the short way round from the last.</summary>
    private IEnumerable<TrackKey> Turns()
    {
        float? last = null;
        foreach (var key in _ways)
        {
            var angle = MathF.Atan2(key.Facing!.Value.X, key.Facing.Value.Z);
            if (last is { } from)
                angle = from + Wrap(angle - from);
            last = angle;
            yield return new TrackKey(key.Tick, new Vector3(angle, 0, 0), key.Cut, key.Easing == ShotEasing.None);
        }
    }

    private static float Wrap(float angle) => angle - 2 * MathF.PI * MathF.Round(angle / (2 * MathF.PI));

    private static Vector2 WayOf(float angle) => new(MathF.Sin(angle), MathF.Cos(angle));

    // ---- A tick ------------------------------------------------------------------------------------------------------

    private ShotPose Step(int tick)
    {
        var first = tick == _first;
        _now = tick;
        var cut = first || Member.Path.Any(k => k.Cut && k.Tick == tick);
        // What carries them says where they are, so it's played before that's known.
        var performs = _motion is not null && Performs(tick, first);
        var by = Carried(tick, performs);
        var (feet, walk) = _onFoot ? OverTheGround(tick, cut, by) : InTheAir(tick, by);
        var moved = first ? Vector2.Zero : new Vector2(feet.X - _feet.X, feet.Z - _feet.Z);
        _feet = feet;
        _heading = Face(tick, cut, _onFoot || first ? moved : _wayInTheAir, walk);
        Follow(tick, cut, walk);
        var (held, size) = HeldAt(tick);
        if (Scene is not null)
        {
            var (animation, into) = Animated(tick);
            return new ShotPose(_feet, _heading, -1, into, held, animation, size);
        }
        if (_motion is null)
            return new ShotPose(_feet, _heading, -1, 0, held, HeldScale: size);
        if (!performs)
            Animate(walk, cut ? 0 : moved.Length());
        var (state, clock) = _motion.Pose ?? (-1, 0);
        return new ShotPose(_feet, _heading, state, clock, held, HeldScale: size);
    }

    /// <summary>A way that's walked, from one place to the next.</summary>
    /// <param name="Left">How far it still is to where they stop, over this way and any that follow without a rest.</param>
    /// <param name="Pace">How far they go in a tick.</param>
    /// <param name="Gone">How far they've come from where they set off, and <paramref name="Length"/> how far it is from there.</param>
    /// <param name="From">The tick they set off, and <paramref name="To"/> the one they're to be there.</param>
    /// <param name="SetsOff">Whether they were at rest before it, and <paramref name="Stops"/> whether they are after.</param>
    private sealed record Walk(Vector2 Way, float Left, float Pace, float Gone, float Length, int From, int To, bool SetsOff, bool Stops);

    private float Length(int leg)
    {
        var way = _places[leg + 1].Position!.Value - _places[leg].Position!.Value;
        return new Vector2(way.X, way.Z).Length();
    }

    /// <summary>Whether two places are far enough apart to be walked between.</summary>
    internal static bool IsApart(Vector3 a, Vector3 b) => new Vector2(b.X - a.X, b.Z - a.Z).Length() >= Stride;

    /// <summary>Whether they walk from a place to the next.</summary>
    private bool IsWalked(int leg) => leg >= 0 && leg + 1 < _places.Count && !_places[leg + 1].Cut && Length(leg) >= Stride;

    /// <summary>Whether they set off on a way from rest, rather than go on from the one before.</summary>
    private bool SetsOff(int leg) => !IsWalked(leg - 1) || _places[leg].Cut;

    /// <summary>Whether they come to rest at the end of one.</summary>
    private bool Stops(int leg) => !IsWalked(leg + 1);

    /// <summary>The ways they walk or run, from one place to the next, in order. What flies or is a thing has none.</summary>
    public IReadOnlyList<ShotWalk> Walks => _walks ??= !_onFoot ? [] : MayBeCarried ? WalksPlayed() : [.. Enumerable.Range(0, Math.Max(0, _places.Count - 1)).Where(IsWalked)
        .Select(leg => new ShotWalk(_places[leg].Tick, _places[leg + 1].Tick, Length(leg), (SetsOff(leg) ? 1 : 0) + (Stops(leg) ? 1 : 0), Paces.Walk, Paces.Run))];

    private IReadOnlyList<ShotWalk>? _walks;

    /// <summary>How far they walk and run in a second at their own pace, 0 for what they can't or for someone who isn't there.</summary>
    public (float Walk, float Run) Paces => _motion is null ? (0, 0) : (OwnPace(ref _walk, Movement.Body.Walk) * Cadence.TicksPerSecond, OwnPace(ref _run, Movement.Body.Run) * Cadence.TicksPerSecond);

    /// <summary>
    /// The way they go, in the map set, as a line for each stretch between cuts: what flies as it curves, and on foot straight from place to place over the ground. It's worked out from the keys, without playing anything, but for
    /// someone who's carried, whose ways are those between.
    /// </summary>
    /// <param name="last">The tick of the shot's last picture.</param>
    public IReadOnlyList<IReadOnlyList<Vector3>> Ways(int last)
    {
        if (MayBeCarried)
            return WaysPlayed(last);
        const float Apart = 0.4f;
        const int Most = 40;
        var (ways, way) = (new List<IReadOnlyList<Vector3>>(), new List<Vector3>());
        for (var leg = 0; leg + 1 < _places.Count; leg++)
        {
            var (start, end) = (_origin + _places[leg].Position!.Value, _origin + _places[leg + 1].Position!.Value);
            if (_places[leg + 1].Cut)
            {
                End();
                continue;
            }
            var parts = Math.Clamp((int)(Vector3.Distance(start, end) / Apart), 1, Most);
            if (way.Count == 0)
                way.Add(_onFoot ? start with { Y = _ground(start) ?? start.Y } : start);
            for (var i = 1; i <= parts; i++)
            {
                var share = (float)i / parts;
                if (!_onFoot)
                {
                    way.Add(_place.At((int)MathF.Round(_places[leg].Tick + (_places[leg + 1].Tick - _places[leg].Tick) * share)));
                    continue;
                }
                var at = Vector3.Lerp(start, end, share);
                if (i < parts)
                    at.Y = way[^1].Y;
                way.Add(at with { Y = _ground(at) ?? at.Y });
            }
        }
        End();
        return ways;

        void End()
        {
            if (way.Count > 1 && way.Exists(p => Vector3.Distance(p, way[0]) > 0.01f))
                ways.Add(way);
            way = [];
        }
    }

    /// <summary>For a scene, the animations it has.</summary>
    internal IReadOnlyList<RecordId> Animations => Scene is { } scene ? ActorScenes.Of(_assets).Get(scene)?.Animations.ToList() ?? [] : [];

    /// <summary>How many ticks one of their cues plays for, once through: null for an animation they haven't got, and 0 for standing again.</summary>
    public int? LengthOf(ShotCue cue)
    {
        if (Scene is not null)
            return cue.Animation is { } animation && _clips?.Clip(animation) is { } clip ? Math.Max(1, clip.Length) : null;
        if (cue.Request is not { } request)
            return null;
        if (request == Requests.Id(0))
            return 0;
        return _motion?.Machine is { } machine && machine.Actor.StateFor(Requests.Number(request)) is { } state ? machine.Length(state) : null;
    }

    private (Vector3 Feet, Walk? Walk) Trodden(int tick, bool cut)
    {
        if (_places.Count == 0)
            return (_origin, null);
        var leg = _places.FindLastIndex(k => k.Tick <= tick);
        var from = _origin + _places[Math.Max(0, leg)].Position!.Value;
        if (leg < 0 || leg == _places.Count - 1 || _places[leg + 1].Cut)
            return (Grounded(from, tick == _places[Math.Max(0, leg)].Tick || cut, cut), null);
        var to = _origin + _places[leg + 1].Position!.Value;
        var ticks = _places[leg + 1].Tick - _places[leg].Tick;
        var along = tick - _places[leg].Tick;
        if (!IsWalked(leg))
            return (Grounded(Vector3.Lerp(from, to, (float)along / ticks), along == 0 || cut, cut), null);
        var after = 0f;
        for (var next = leg + 1; IsWalked(next); next++)
            after += Length(next);
        var (at, walk) = Along(from, to, Length(leg), _places[leg].Tick, _places[leg + 1].Tick, tick, SetsOff(leg), Stops(leg), after);
        // Which floor is by the height they've come at, as stairs don't climb as the crow flies.
        if (along > 0 && !cut && _played.Count > 0)
            at.Y = _feet.Y;
        return (Grounded(at, along == 0 || cut, cut), walk);
    }

    /// <summary>Where they are on a way from one place to another, from rest and to it over a few ticks, and as fast as makes up for them between.</summary>
    /// <param name="after">How far they go after it without a rest.</param>
    private static (Vector3 At, Walk Walk) Along(Vector3 from, Vector3 to, float length, int start, int end, int tick, bool setsOff, bool stops, float after)
    {
        var (ticks, along) = (end - start, tick - start);
        float up = setsOff ? Math.Min(Ease, ticks / 4) : 0, down = stops ? Math.Min(Ease, ticks / 4) : 0;
        var pace = length / (ticks - (up + down) / 2);
        var gone = along < up ? pace * along * along / (2 * up)
            : along <= ticks - down ? pace * (along - up / 2)
            : length - pace * (ticks - along) * (ticks - along) / (2 * down);
        var way = new Vector2(to.X - from.X, to.Z - from.Z) / length;
        return (Vector3.Lerp(from, to, Math.Clamp(gone / length, 0, 1)), new Walk(way, length - gone + after, pace, gone, length, start, end, setsOff, stops));
    }

    /// <summary>A place on the ground nearest its height. They step up or down to it no quicker than legs do, unless it's a cut.</summary>
    private Vector3 Grounded(Vector3 at, bool isKey, bool cut)
    {
        var y = _ground(at) ?? at.Y;
        if (cut || _played.Count == 0 || MathF.Abs(y - _feet.Y) > Highest)
            return at with { Y = y };
        var most = new Vector2(at.X - _feet.X, at.Z - _feet.Z).Length() * Steepest + (isKey ? 2 * Least : Least);
        return at with { Y = Math.Clamp(y, _feet.Y - most, _feet.Y + most) };
    }

    private Vector2 Face(int tick, bool cut, Vector2 moved, Walk? walk)
    {
        if (!_onFoot)
        {
            if (!_way.IsEmpty)
                return WayOf(_way.At(tick).X);
            if (Member.Flies && _places.Count > 1)
            {
                // The way it's going, or before it goes anywhere, the way it will. Less than this is only what's lost in rounding, as a map set's far places are thousands from its first.
                const float Stirs = 1e-6f;
                var ahead = _place.At(tick + 1) - _place.At(tick);
                var flat = moved.LengthSquared() > Stirs ? moved : new Vector2(ahead.X, ahead.Z);
                if (flat.LengthSquared() > Stirs)
                    return Vector2.Normalize(flat);
                return _played.Count > 0 ? _heading : Vector2.UnitY;
            }
            return Vector2.UnitY;
        }
        var want = walk?.Way ?? (IsHeldUp(tick) ? HeldUp(tick) : Standing(tick));
        if (cut || _played.Count == 0)
            return want;
        var (is_, to) = (MathF.Atan2(_heading.X, _heading.Y), MathF.Atan2(want.X, want.Y));
        return WayOf(is_ + Math.Clamp(Wrap(to - is_), -Turn, Turn));
    }

    /// <summary>The way someone who's standing is to face: as their last key since they came to stand here says, turning to the next, or else as they came.</summary>
    private Vector2 Standing(int tick)
    {
        // The rest they're in: since when, and until when.
        var (since, until) = (int.MinValue, int.MaxValue);
        Vector2? came = null, going = null;
        for (var leg = 0; leg < _places.Count - 1; leg++)
        {
            if (!IsWalked(leg))
                continue;
            var way = _places[leg + 1].Position!.Value - _places[leg].Position!.Value;
            if (_places[leg + 1].Tick <= tick && !MayBeCarried)
                (since, came) = (_places[leg + 1].Tick, Vector2.Normalize(new Vector2(way.X, way.Z)));
            else if (_places[leg].Tick >= tick && going is null)
                (until, going) = (_places[leg].Tick, Vector2.Normalize(new Vector2(way.X, way.Z)));
        }
        // Someone who's carried may not have gone as the keys have it.
        if (_came is var (at, theirs))
            (since, came) = (at, theirs);
        var last = _ways.FindLastIndex(k => k.Tick <= tick);
        var said = last >= 0 && _ways[last].Tick >= since ? _ways[last] : null;
        var next = last + 1 < _ways.Count && _ways[last + 1].Tick <= until ? _ways[last + 1] : null;
        if (said is not null && next is { Cut: false })
            return WayOf(_way.At(tick).X);
        if (said is not null)
            return Flat(said);
        // Nothing has said yet: as they came, or as they're first said to be, or as they'll go.
        return came ?? (next is not null ? Flat(next) : going ?? (_ways.Count > 0 ? Flat(_ways[0]) : Vector2.UnitY));

        static Vector2 Flat(ShotPathKey key) => Vector2.Normalize(new Vector2(key.Facing!.Value.X, key.Facing.Value.Z));
    }

    private (RecordId? Model, float Scale) HeldAt(int tick) =>
        (Member.Holds ?? []).Where(h => h.Tick <= tick).MaxBy(h => h.Tick) is { Item: { } item } hold ? (_plugins.TryGet<ItemRecord>(item)?.Model, hold.Scale ?? 1) : (null, 1);

    private ShotCue? CueAt(int tick) => (Member.Cues ?? []).Where(c => c.Tick <= tick).MaxBy(c => c.Tick);

    /// <summary>What plays on a scene, and how far into it, from 1.</summary>
    private (RecordId? Animation, int Clock) Animated(int tick)
    {
        if (CueAt(tick) is not { Animation: { } animation } cue || _clips?.Clip(animation) is not { } clip)
            return (null, 0);
        var (into, length) = (tick - cue.Tick, Math.Max(1, clip.Length));
        return cue.Mode switch
        {
            ShotCueMode.Repeated => (animation, into % length + 1),
            ShotCueMode.Held => (animation, Math.Min(into, length - 1) + 1),
            _ => into < length ? (animation, into + 1) : (null, 0),
        };
    }

    // ---- An actor's animations ---------------------------------------------------------------------------------------

    /// <summary>Plays the cue they're at on a tick, if there's one that isn't over. Whether there is.</summary>
    private bool Performs(int tick, bool first)
    {
        if (CueAt(tick) is not { Request: { } request } cue)
            return false;
        if (cue != _cue)
            (_cue, _isBegun, _isDone) = (cue, false, request == Requests.Id(0) || _motion!.Machine.Actor.StateFor(Requests.Number(request)) is null);
        // Being carried over and over is over once they've somewhere to go.
        if (cue.Mode == ShotCueMode.Repeated && _carrying?.Cue == cue && _motion!.Frame >= _motion.StateLength && IsDue(tick))
            _isDone = true;
        if (_isDone)
            return false;
        (_due, _isFresh, _stopping) = (0, true, false);
        Perform(cue, Requests.Number(request), first);
        return true;
    }

    private void Animate(Walk? walk, float moved)
    {
        if (walk is null || moved <= 0 || GaitFor(walk.Pace) is not { } gait)
        {
            (_due, _isFresh, _stopping, _stretch) = (0, true, false, 1);
            _motion!.TickMotion(0);
            Sound(0);
            return;
        }
        Tread(walk, moved, gait);
    }

    /// <summary>Plays a cue, from its first tick on the tick it's asked for: where the original would first end what they were doing, this breaks it off.</summary>
    private void Perform(ShotCue cue, int request, bool first)
    {
        var (motion, state) = (_motion!, _motion!.Machine.Actor.StateFor(request)!.Value);
        if (!_isBegun)
        {
            _isBegun = true;
            if (first && cue.Mode == ShotCueMode.Held)
            {
                motion.Strike(new BodyPose(request));
                return;
            }
            motion.TickMotion(request);
            if (!motion.Entered || motion.State == motion.Machine.Actor.InitialState)
                Enter(state, request);
            Sound(request);
        }
        else if (motion.Frame < motion.StateLength)
        {
            motion.TickMotion(request);
            Sound(request);
        }
        else if (cue.Mode == ShotCueMode.Repeated)
        {
            // Round again, by its own branch if it has one.
            if (motion.Machine.Actor.StateAt(motion.State)!.Branches.Any(b => b.Number == request))
                motion.TickMotion(request);
            else
                Enter(state, request);
            Sound(request);
        }
        _isDone = cue.Mode == ShotCueMode.Once && motion.Frame >= motion.StateLength;
    }

    /// <summary>Has their actor in a state that nothing of its own led to, and starts what burns with it, unless that has been already on this tick.</summary>
    private void Enter(int state, int request)
    {
        _motion!.Enter(state);
        if (Emitters is not null && (_starts.Count == 0 || _starts[^1] != (_now, request)))
            Starts(request);
    }

    /// <summary>The walk or the run, whichever goes at more nearly the pace, or null where they have neither.</summary>
    private (int Request, float Pace)? GaitFor(float pace)
    {
        var (walk, run) = (OwnPace(ref _walk, Movement.Body.Walk), OwnPace(ref _run, Movement.Body.Run));
        if (walk <= 0 && run <= 0)
            return null;
        return ShotWalk.Runs(walk, run, pace) ? (Movement.Body.Run, run) : (Movement.Body.Walk, walk);
    }

    private float? _walk, _run;

    // Each actor's paces at its own size, by the set its scene is from, as finding one plays it for a while and an edit in hand makes someone again at each move of the mouse.
    private static readonly ConditionalWeakTable<PluginSet, ConcurrentDictionary<(RecordId Actor, int Request), float>> Found = [];

    private float OwnPace(ref float? known, int request) =>
        known ??= Found.GetValue(_assets, _ => []).GetOrAdd((_motion!.Machine.Actor.Id, request), _ => PaceOf(_motion!, request)) * Scale;

    /// <summary>How far an actor of its own size goes in a tick of a request's animation, once it's well under way; 0 where it goes nowhere.</summary>
    private static float PaceOf(ActorMotion actor, int request)
    {
        if (actor.Machine.Actor.StateFor(request) is null)
            return 0;
        var motion = new ActorMotion(actor.Machine.Actor, actor.Clips, new Lcg(1));
        var (entered, ticks, gone) = (0, 0, 0f);
        for (var i = 0; i < 1200 && entered < 6; i++)
        {
            var from = motion.Root.Z;
            motion.TickMotion(request);
            if (motion.Entered)
                entered++;
            // Past what sets it off.
            else if (entered >= 2)
                (ticks, gone) = (ticks + 1, gone + motion.Root.Z - from);
        }
        return ticks == 0 ? 0 : MathF.Max(0, gone / ticks);
    }

    /// <summary>How far an entity walks and runs in a second at its actor's own pace, 0 where it can't, for whoever times someone's way.</summary>
    public static (float Walk, float Run) PacesOf(PluginSet plugins, RecordId entity)
    {
        if (plugins.TryGet<DbRecord>(entity)?.Body is not { } look || plugins.TryGet<ActorRecord>(look.Actor) is not { } record || ActorMotion.AsDrawn(plugins, record, new Lcg(1)) is not { } motion)
            return (0, 0);
        return (PaceOf(motion, Movement.Body.Walk) * look.Scale * Cadence.TicksPerSecond, PaceOf(motion, Movement.Body.Run) * look.Scale * Cadence.TicksPerSecond);
    }

    /// <summary>Moves the walk on by as much of it as goes as far as they've gone.</summary>
    private void Tread(Walk walk, float moved, (int Request, float Pace) gait)
    {
        const int Most = 8;
        var motion = _motion!;
        var actor = motion.Machine.Actor;
        _due += moved;
        for (var n = 0; n < Most && _due > 0; n++)
        {
            var left = walk.Left + _due;
            if (_isFresh)
                Plan(left, gait.Pace);
            var (from, clock) = (motion.Root.Z, motion.Frame);
            var ends = _stopping || _isLast && motion.Frame >= motion.StateLength;
            motion.TickMotion(ends ? 0 : gait.Request);
            if (motion.Entered || motion.Frame != clock)
                Sound(ends ? 0 : gait.Request);
            if (ends && motion.State == actor.InitialState)
            {
                // It has come to rest before they have.
                (_due, _isFresh) = (0, true);
                return;
            }
            if (motion.Entered && ends)
            {
                (_stopping, _isFresh) = (true, false);
                _stretch = Reach(motion.State) is > 0 and var reach ? Math.Clamp(left / reach, 0.25f, 2.5f) : 1;
            }
            else if (motion.Entered)
            {
                _isFresh = true;
            }
            var gone = motion.Entered ? gait.Pace : motion.Frame == clock ? 0 : (motion.Root.Z - from) * Scale;
            // A part of it that stands still, as one that sets off may, takes its time at the pace all the same.
            _due -= motion.Entered || motion.Frame != clock ? MathF.Max(gone, gait.Pace / 4) * _stretch : 0;
        }
        _due = MathF.Min(_due, 0);
    }

    /// <summary>
    /// As they start on a step: how many more there are to be, and how much longer or shorter than their own each is to be for the last to end where they stop, less what stopping takes. It's shared out over all of them,
    /// so over a few steps it's not to be seen.
    /// </summary>
    private void Plan(float left, float pace)
    {
        _isFresh = false;
        var motion = _motion!;
        var stop = motion.Machine.Actor.StateAt(motion.State)!.Branches.FirstOrDefault(b => b.Number is 0 or ActorStateMachine.AnyRequest);
        var step = pace * motion.StateLength;
        if (stop is null || motion.State == motion.Machine.Actor.InitialState || step <= 0)
        {
            (_isLast, _stretch) = (false, 1);
            return;
        }
        var way = MathF.Max(left - Reach(stop.State), 0);
        var steps = Math.Max(1, (int)MathF.Round(way / step));
        (_isLast, _stretch) = (steps == 1, Math.Clamp(way / (steps * step), 0.25f, 2.5f));
    }

    /// <summary>How far a state takes them from its start to its end.</summary>
    private float Reach(int state) =>
        _motion!.Machine.Actor.StateAt(state) is { } s && _motion.Clips.Clip(s.Animation)?.Root is { Count: > 1 } root ? (root[^2].Z - root[0].Z) * Scale : 0;
}
