using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What a composed shot's camera sees on a tick.</summary>
/// <param name="Eye">Where it is, in the map set.</param>
/// <param name="Aim">What it's aimed at.</param>
/// <param name="Fov">How much it sees from top to bottom, in degrees.</param>
/// <param name="Roll">How far it's leant over to its right, in degrees.</param>
public readonly record struct ShotView(Vector3 Eye, Vector3 Aim, float Fov, float Roll)
{
    // How far off what it looks at is said to be, where only the way it looks is known.
    private const float Ahead = 5;

    /// <summary>The way it looks, one long.</summary>
    private Vector3 Way => Vector3.Normalize(Aim - Eye);

    /// <summary>What's up to a camera with no lean that looks some way. Straight up or down there's no up to go by, so it's north, as the views have it.</summary>
    private static (Vector3 Right, Vector3 Up) Level(Vector3 way)
    {
        var right = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) > 0.9999f ? -Vector3.UnitZ : Vector3.UnitY));
        return (right, Vector3.Cross(right, way));
    }

    /// <summary>How it's turned, as a glTF's camera is, which looks along its −Z with its +Y up.</summary>
    public Quaternion Turn
    {
        get
        {
            var way = Way;
            var (right, up) = Level(way);
            var level = Quaternion.CreateFromRotationMatrix(new Matrix4x4(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, -way.X, -way.Y, -way.Z, 0, 0, 0, 0, 1));
            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(way, Roll * MathF.PI / 180) * level);
        }
    }

    /// <summary>What a camera sees that's turned some way (<see cref="Turn"/>).</summary>
    public static ShotView Of(Vector3 eye, Quaternion turn, float fov)
    {
        var aim = eye + Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, turn)) * Ahead;
        // By the way that's left once it's a place, as that's what it's drawn by.
        var view = new ShotView(eye, aim, fov, 0);
        var (right, up) = Level(view.Way);
        var top = Vector3.Transform(Vector3.UnitY, turn);
        return view with { Roll = MathF.Atan2(Vector3.Dot(top, right), Vector3.Dot(top, up)) * 180 / MathF.PI };
    }
}

/// <summary>
/// A composed shot on its stage (docs/systems/cinematics.md#composed-shots): where everyone is, what they're doing and what the camera sees on any tick, each by the tick alone, so that a tick that's gone straight to is as
/// playing to it has it.
/// </summary>
public sealed class ShotPlay
{
    /// <summary>What a camera sees from top to bottom where no key says, as every camera of the game's does.</summary>
    public const float UsualFov = 45;

    /// <summary>How near the camera sees, and how far: as far as trek's, and nearer than it, for somebody's face.</summary>
    public const float Near = 0.1f, Far = Sky.SkyDirector.TrekFar;

    private readonly ShotTrack _eye, _aim, _fov, _roll;
    private readonly PluginSet _plugins;

    public ShotPlay(PluginSet plugins, ShotStage stage, ShotRecord shot)
        : this(plugins, stage, shot, [.. shot.Cast.Select((m, i) => Make(plugins, stage, m, i))], null)
    {
    }

    private static ShotActor Make(PluginSet plugins, ShotStage stage, ShotMember member, int place) => new(plugins, member, stage.Cast, stage.GroundAt, stage.Origin, SeedOf(place), stage.Plugins, stage.SurfaceAt);

    /// <summary>What someone's animations roll from, by their place in the cast.</summary>
    internal static uint SeedOf(int place) => (uint)(place + 1) * 104729;

    private ShotPlay(PluginSet plugins, ShotStage stage, ShotRecord shot, IReadOnlyList<ShotActor> cast, ShotPlay? before)
    {
        (_plugins, Stage, Shot, Cast) = (plugins, stage, shot, cast);
        foreach (var actor in cast)
            actor.Among = cast;
        Move = MoveOf(plugins, shot.Camera);
        MoveStart = shot.Camera.MoveStart ?? Move?.Begins ?? 0;
        var keys = FollowedOf([.. shot.Camera.Path.OrderBy(k => k.Tick)], who => Cast.FirstOrDefault(a => a.Key == who)?.IsThere != false);
        Followed = keys;
        var cuts = keys.Where(k => k.Cut).Select(k => k.Tick).ToList();
        _eye = Track(k => k.Position is { } at ? _ => stage.Origin + at : null);
        _aim = Track(AimOf);
        _fov = Track(k => (k.Fov ?? Before(k, c => c.Fov, UsualFov)) is { } fov ? _ => new Vector3(fov, 0, 0) : null);
        _roll = Track(k => (k.Roll ?? Before(k, c => c.Roll, 0)) is { } roll ? _ => new Vector3(roll, 0, 0) : null);

        // What the first key has of what nothing says till after a cut: as it usually is, as what comes after a cut says nothing of what's before it.
        float? Before(ShotCameraKey key, Func<ShotCameraKey, float?> of, float usual) =>
            key == keys[0] && keys.FindIndex(k => of(k) is not null) is > 0 and var said && keys.Take(said + 1).Any(k => k.Cut) ? usual : null;

        Air = before is not null && ShotAir.IsSame(before.Shot, shot) ? before.Air : new ShotAir(stage.Game.Weather.Rules, plugins.Singleton<NewGameRecord>().Wind, shot);
        Particles = new ShotParticles(this, plugins, before?.Particles);
        Sounds = new ShotSounds(this, plugins);

        ShotTrack Track(Func<ShotCameraKey, Func<int, Vector3>?> of) =>
            new(keys.Select(k => (Key: k, Value: of(k))).Where(k => k.Value is not null).Select(k => new TrackKey(k.Key.Tick, k.Value!, k.Key.Cut, k.Key.Easing == ShotEasing.None)), cuts);
    }

    public ShotStage Stage { get; }

    public ShotRecord Shot { get; }

    /// <summary>The cast, in the record's order, those among them who aren't there.</summary>
    public IReadOnlyList<ShotActor> Cast { get; }

    /// <summary>Its weather, wind and lightning, by the tick.</summary>
    public ShotAir Air { get; }

    /// <summary>What burns, bursts and falls in it.</summary>
    public ShotParticles Particles { get; }

    /// <summary>What's heard of it by itself.</summary>
    public ShotSounds Sounds { get; }

    /// <summary>The move the camera goes by in place of its keys, or null where it has none.</summary>
    public CameraMove? Move { get; }

    /// <summary>The tick its move begins on.</summary>
    public int MoveStart { get; }

    private static CameraMove? MoveOf(PluginSet plugins, ShotCamera camera) => camera.Move is { } id ? CameraMove.For(plugins, id) : null;

    /// <summary>Whether it's just what a record is, with the plugins as they are now: a move is a file, which may be another under the same name.</summary>
    public bool IsOf(PluginSet plugins, ShotRecord shot) => Shot == shot && Move == MoveOf(plugins, shot.Camera);

    /// <summary>The keys the camera goes by, in the order of their ticks, or would but for its move.</summary>
    public IReadOnlyList<ShotCameraKey> Followed { get; }

    /// <summary>The same shot on the same stage, with the same cast as far as they've been played, seen through another camera: it takes no time, where another shot has all of that to make.</summary>
    public ShotPlay WithCamera(ShotCamera camera) => new(_plugins, Stage, Shot with { Camera = camera }, Cast, this);

    /// <summary>
    /// The shot as its record is now, on the same stage: only those of the cast who are otherwise are made again, and the rest are as far as they've been played. It's what the shot made afresh is, so long as where it is and
    /// what it supposes are the same.
    /// </summary>
    /// <param name="plugins">The plugins as they are now. The files of the actors' scenes are those the stage was made from.</param>
    public ShotPlay With(PluginSet plugins, ShotRecord shot)
    {
        var cast = shot.Cast.Select((m, i) => Cast.FirstOrDefault(a => a.Key == m.Key) is { } was && was.Seed == SeedOf(i) && ShotCast.IsSame(was.Member, m) ? was : Make(plugins, Stage, m, i)).ToList();
        return new ShotPlay(plugins, Stage, shot, cast.Count == Cast.Count && cast.Zip(Cast).All(p => p.First == p.Second) ? Cast : cast, this);
    }

    /// <summary>
    /// The keys a camera goes by: those that are aimed at someone who isn't there are passed over whole, cuts among them, so a shot of a party of one has no look at an empty place. Where that leaves nothing to look
    /// at or nowhere to look from, they're all kept, and it looks where they'd be.
    /// </summary>
    /// <param name="isThere">Whether one of the cast is there, by their key.</param>
    internal static List<ShotCameraKey> FollowedOf(List<ShotCameraKey> keys, Func<string, bool> isThere)
    {
        var kept = keys.Where(k => k.AimAt is not { } who || isThere(who)).ToList();
        return kept.Exists(k => k.Position is not null) && kept.Exists(k => k.Aim is not null || k.AimAt is not null) ? kept : keys;
    }

    private Func<int, Vector3>? AimOf(ShotCameraKey key)
    {
        if (key.Aim is { } spot)
            return _ => Stage.Origin + spot;
        return key.AimAt is { } who && Cast.FirstOrDefault(a => a.Key == who) is { } actor ? actor.AimAt : null;
    }

    /// <summary>Where the camera is on a tick, for whoever asks no more: whom it's aimed at may have a long way to be played.</summary>
    internal Vector3 EyeAt(int tick) => Move is { } move ? Stage.Origin + move.At(tick - MoveStart).Place : _eye.IsEmpty ? Stage.Origin : _eye.At(tick);

    // How far it's moved for each degree it's turned, and how near to a wall or the ground that may take it.
    private const float ShiftOfDegree = 0.01f, Clear = 0.15f;

    /// <summary>What's seen on a tick: what the camera does (<see cref="ViewAt"/>), with its shakes over that.</summary>
    public ShotView SeenAt(int tick)
    {
        var view = ViewAt(tick);
        var turn = ShotShaking.At(Shot.Camera.Shakes, tick);
        if (turn == Vector3.Zero)
            return view;
        var (was, by) = (view.Turn, turn * (MathF.PI / 180));
        // It's moved a little the way it's turned, as what's held or stands on something that shakes is.
        var shift = Vector3.Transform(new Vector3(-turn.Y, turn.X, 0) * ShiftOfDegree, was);
        var far = shift.Length();
        if (far > 1e-6f && Stage.HitFrom(view.Eye, shift) is { } hit && hit < far + Clear)
            shift *= Math.Max(0, hit - Clear) / far;
        return ShotView.Of(view.Eye + shift, Quaternion.Normalize(was * Quaternion.CreateFromYawPitchRoll(by.Y, by.X, by.Z)), view.Fov);
    }

    /// <summary>What the camera does on a tick, without its shakes: what it's set by, and what's written out of it, which would shake twice with them.</summary>
    public ShotView ViewAt(int tick)
    {
        if (Move is { } move)
        {
            var sample = move.At(tick - MoveStart);
            return ShotView.Of(Stage.Origin + sample.Place, sample.Turn, sample.Fov);
        }
        var eye = EyeAt(tick);
        var aim = _aim.IsEmpty ? eye + Vector3.UnitZ : _aim.At(tick);
        // From right where it looks there's no way to look.
        if (Vector3.DistanceSquared(eye, aim) < 1e-8f)
            aim = eye + Vector3.UnitZ;
        return new ShotView(eye, aim, _fov.IsEmpty ? UsualFov : _fov.At(tick).X, _roll.IsEmpty ? 0 : _roll.At(tick).X);
    }

    /// <summary>The ticks on which the camera is all at once elsewhere.</summary>
    internal IEnumerable<int> CameraCuts => Move is { } move ? move.Cuts.Select(c => c + MoveStart) : Shot.Camera.Path.Where(k => k.Cut).Select(k => k.Tick);

    /// <summary>Whether the camera jumps on a tick, so that nothing drawn between it and the one before is to be made up out of the two.</summary>
    public bool CutsAt(int tick) => CameraCuts.Contains(tick) || Cast.Any(a => a.Member.Path.Any(k => k.Cut && k.Tick == tick));

    /// <summary>Has the stage's sky and lights, and what burns and falls, as they are on a tick, and says what the camera sees.</summary>
    /// <param name="through">What it's seen through in place of the shot's camera, as while that's being set, or null for the shot's.</param>
    public ShotView Show(int tick, ShotView? through = null)
    {
        var view = through ?? SeenAt(tick);
        Stage.Show(tick, view, Air);
        Particles.Show(tick, through);
        Stage.Light(Particles.LightsAt(tick));
        return view;
    }
}
