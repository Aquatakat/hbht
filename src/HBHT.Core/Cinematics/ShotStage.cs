using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Cinematics;

/// <summary>
/// Where a composed shot is (docs/systems/cinematics.md#composed-shots): its chunk with those around it, their lights and the sky, as the shot supposes them, over a copy of the game of its own, so nothing that's done to show
/// it reaches the game. Making it reads the chunks, so it's for another thread, and then it's the one's that draws it.
/// </summary>
public sealed class ShotStage
{
    /// <summary>What everything here that rolls does so from, whatever the game has rolled, so that a shot is the same each time.</summary>
    private const uint Rolls = 1;

    private readonly FollowCamera _camera = new(Vector3.Zero, Vector2.UnitX);

    /// <param name="game">The game it's shown in, whose party and flags it has, but for what it supposes.</param>
    /// <exception cref="InvalidDataException">No plugin has its chunk, or it has none and no scene either.</exception>
    public ShotStage(PluginSet plugins, SaveGame game, ShotRecord shot)
    {
        Plugins = plugins;
        var place = shot.Place;
        // What was saved with what isn't said again: nothing of this is kept.
        Game = GameState.Load(plugins, game with { Plugins = [] });
        Game.Clock.ClearShownOffset();
        Game.Clock.SetDate(plugins.Singleton<NewGameRecord>().Date);
        Game.Clock.SetTimeOfDay(place.Hour ?? 12);
        foreach (var stream in new[] { Game.Random.World, Game.Random.Cosmetic, Game.Random.Twinkle, Game.Random.Wander })
            stream.Seed = Rolls;
        SetWeather(Game.Weather, place.Weather ?? ShotWeather.Clear, plugins.Singleton<NewGameRecord>().Wind);
        Game.Flags.MarkOutOfDate();
        Game.Flags.Suppose(shot.Supposes ?? new Dictionary<RecordId, bool>());
        Cast = ScriptCast.Of(Game);
        if (place.Chunk is not { } chunk)
        {
            Scene = place.Scene ?? throw new InvalidDataException($"{shot.Id} is nowhere: it has neither a chunk nor a scene.");
            return;
        }
        var world = new CollisionWorld();
        var stage = CutSceneStage.For(plugins, chunk, world) ?? throw new InvalidDataException($"{shot.Id} is in {chunk}, a chunk no plugin has.");
        Origin = stage.Origin;
        Zone = new ZoneEngine(Game, new ChunkStreamer(plugins, Game, world, stage.Set)) { Camera = _camera };
        Zone.Chunks.Update(Origin + new Vector3(stage.Set.CellSize / 2, 0, stage.Set.CellSize / 2));
        Zone.Sky.Enter(stage.Chunk);
        Zone.Sky.Apply();
        // Where it's to rain, what it's to land on takes a while to be read, so it's read here.
        if (Zone.Sky.Drawn && (ShotAir.Falls(place.Weather ?? ShotWeather.Clear) != Precipitation.None || shot.Weather?.Path.Any(k => k.Weather is { } its && ShotAir.Falls(its) != Precipitation.None) == true))
            _ = Visible;
    }

    /// <summary>What the chunks draw, which rain and snow land on, or null for a scene by itself. It's read as it's first asked for.</summary>
    internal VisibleWorld? Visible
    {
        get
        {
            if (field is not null || Zone is null)
                return field;
            var (visible, surfaces) = (new VisibleWorld(), new ChunkSurfaces(Plugins));
            foreach (var (chunk, map) in Zone.Chunks.All)
                visible.Add(map.Key, surfaces.For(chunk, map, Zone.Chunks.Undrawn(chunk)), Zone.Chunks.Origin(chunk));
            return field = visible;
        }
    }

    /// <summary>How many times the original's drops the rain and snow have, which is the player's to say (<see cref="Particles.WeatherParticles.Density"/>).</summary>
    public float RainDensity { get; set; } = 1;

    private readonly List<ShotBurning> _burning = [];

    /// <summary>What burns on the actors that the map places.</summary>
    internal IReadOnlyList<ShotBurning> Burning => _burning;

    /// <summary>Has what an actor's scene burns with go with it, which the map places, if there's anything.</summary>
    /// <param name="at">Where it stands in the map set, with its size and the way it's turned.</param>
    public void Burn(ActorRecord actor, ActorTape tape, Matrix4x4 at)
    {
        if (Plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(actor.Scene)) is { Emitters.Count: > 0 } emitters)
            _burning.Add(ShotBurning.Of(tape, emitters, at, (uint)(_burning.Count + 1) * 15487469, Zone?.World));
    }

    /// <summary>What it was made from.</summary>
    internal PluginSet Plugins { get; }

    /// <summary>The copy of the game.</summary>
    public GameState Game { get; }

    /// <summary>Who has each of the places in the party.</summary>
    public ScriptCast Cast { get; }

    /// <summary>The chunks with their lights and the sky, or null for a scene by itself.</summary>
    public ZoneEngine? Zone { get; }

    /// <summary>The scene it is by itself, or null for a chunk.</summary>
    public RecordId? Scene { get; }

    /// <summary>Where the chunk's coordinates start, which are the shot's.</summary>
    public Vector3 Origin { get; }

    private static void SetWeather(Weather weather, ShotWeather want, Vector3 wind)
    {
        var rules = weather.Rules;
        (weather.Precipitation, weather.Kind) = want switch
        {
            ShotWeather.Rain => (Precipitation.Rain, WeatherKind.Precipitation),
            ShotWeather.Snow => (Precipitation.Snow, WeatherKind.Precipitation),
            ShotWeather.Fog => (Precipitation.None, WeatherKind.Fog),
            _ => (Precipitation.None, WeatherKind.Clear),
        };
        // The middle of what a roll of it comes to.
        weather.Fog = weather.FogTime = want switch
        {
            ShotWeather.Clear => 0,
            ShotWeather.Fog => (rules.Fog.Min + rules.Fog.Max) / 2,
            _ => (rules.FallFog.Min + rules.FallFog.Max) / 2,
        };
        weather.Falling = weather.Precipitation;
        weather.Intensity = weather.FallIntensity = weather.Precipitation == Precipitation.None ? 0 : 1;
        weather.Storm = 0;
        weather.Wind = wind;
        // The sky it falls from is up from the first, till a tick is shown and has it as it is there.
        weather.ResumeDrawing();
    }

    /// <summary>
    /// The ground nearest a height at a place, or null where there's none or it's a scene by itself: as in a house, whose floor and roof are both over the ground, it's the height that says which.
    /// </summary>
    public float? GroundAt(Vector3 at)
    {
        if (Zone is null)
            return null;
        var floors = MapGround.FloorsAt(Zone.World, at);
        return floors.Count == 0 ? null : floors.MinBy(f => MathF.Abs(f.Height - at.Y))!.Height;
    }

    /// <summary>What the ground is made of nearest a height at a place, by its number, as steps on it are heard, or 0 where there's none.</summary>
    public int SurfaceAt(Vector3 at) => Zone is null || MapGround.FloorsAt(Zone.World, at) is not { Count: > 0 } floors ? 0 : floors.MinBy(f => MathF.Abs(f.Height - at.Y))!.Surface ?? 0;

    /// <summary>How far off the first thing is that a line meets, on the ground or whatever else there is, or null for nothing.</summary>
    public float? HitFrom(Vector3 eye, Vector3 way) =>
        Zone is not null && SpherePhysics.SweepNearest(Zone.World, eye, eye + Vector3.Normalize(way) * Far, 0.02f, false, -1, out var at, out _) ? Vector3.Distance(eye, at) : null;

    private const float Far = 500;

    /// <summary>Whether there's ground near enough under a place for a shadow to fall on.</summary>
    public bool HasGroundUnder(Vector3 feet) =>
        Zone is not null && MapGround.FloorsAt(Zone.World, feet).Any(f => f.Height <= feet.Y + 1 && f.Height >= feet.Y - BodyShadow.Reach);

    /// <summary>Has the sky and the lights as they are on a tick, seen from the camera there.</summary>
    internal void Show(int tick, ShotView view, ShotAir air)
    {
        if (Zone is null)
            return;
        _camera.PlaceAt(view.Eye);
        _camera.AimAt(view.Aim);
        Zone.Sky.ShowAt(Math.Max(0, tick), air);
        Zone.BeginLightFrameAt(Math.Max(0, tick));
    }

    /// <summary>Has bodies lit by what burns and bursts in the shot, beside the place's own lights.</summary>
    internal void Light(IEnumerable<Lights.PointLight> lights) => Zone?.Lights.Dynamic.Show(lights);
}
