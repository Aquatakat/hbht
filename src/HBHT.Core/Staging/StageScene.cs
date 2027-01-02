using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core.Actors;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Movement;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>
/// A cut-scene's stage to draw a film on: its chunks, lights and sky as they are when it begins, over a copy of the game of its own, so that the film can go on being made meanwhile. Making it reads
/// the chunks, so it's for another thread, and then it's the one's that draws it.
/// </summary>
public sealed class StageScene
{
    /// <param name="particles">Where the stage's emitters and those of its actors are, or null for none.</param>
    public StageScene(StageGiven given, StageStart start, ParticleHead? particles = null)
    {
        Given = given;
        Start = start;
        var game = GameState.Load(given.Plugins, given.Game);
        Zone = Set(game, start, particles);
        Stage = CutSceneStage.For(given.Plugins, start.Stage, Zone.World)!;
        Zone.Camera = Camera;
    }

    public StageGiven Given { get; }

    public StageStart Start { get; }

    public CutSceneStage Stage { get; }

    public ZoneEngine Zone { get; }

    /// <summary>The camera of the frame that's shown.</summary>
    public FollowCamera Camera { get; } = new(Vector3.Zero, Vector2.UnitX);

    /// <summary>What the stage's chunks draw, for what's hidden behind it from somewhere. Reading it takes a while the first time, so it's to be asked for on another thread first.</summary>
    public VisibleWorld Drawn
    {
        get
        {
            if (field is not null)
                return field;
            var (drawn, surfaces) = (new VisibleWorld(), new ChunkSurfaces(Given.Plugins));
            foreach (var (chunk, map) in Zone.Chunks.All)
                drawn.Add(map.Key, surfaces.For(chunk, map, Zone.Chunks.Undrawn(chunk)), Zone.Chunks.Origin(chunk));
            return field = drawn;
        }
    }

    /// <summary>
    /// Where to look at the stage while there's nobody on it and no camera: a spot that was picked for it, what starts it, or the middle of its chunk, on the ground there.
    /// </summary>
    /// <param name="spot">In the stage's chunk, or null for none.</param>
    public Vector3 Middle(Vector3? spot = null)
    {
        var half = Stage.Set.CellSize / 2;
        var at = Stage.Origin + (spot ?? (Start.By is { } by && ChunkRecord.ChunkOf(by) == Start.Stage ? ChunkRecord.Find(Given.Plugins, by)?.Position : null) ?? new Vector3(half, 0, half));
        // With no height to go by it's the top that's meant, and not a cellar.
        return at with { Y = (spot is null && Start.By is null ? MapGround.FloorsAt(Zone.World, at).FirstOrDefault()?.Height : FloorBy(at)) ?? at.Y };
    }

    /// <summary>The floor that a place is on or over, or if it's under the ground, the lowest that's over it. Null where there's none.</summary>
    public float? FloorBy(Vector3 at)
    {
        const float Into = 0.5f;
        var floors = MapGround.FloorsAt(Zone.World, at);
        return floors.Count == 0 ? null : (floors.Find(f => f.Height <= at.Y + Into) ?? floors[^1]).Height;
    }

    /// <summary>Whether someone brought in at a place has ground to be set down on, a little to the side of it if need be, as the game tries. What it rolls for that may come out otherwise by a hair.</summary>
    public bool HasGround(Vector3 at) => Body.SetDown(Zone.World, at, 0.4f, new Lcg(1)).Grounded;

    /// <summary>A stage as <see cref="GameSession"/> sets it for a cut-scene that begins.</summary>
    internal static ZoneEngine Set(GameState game, StageStart start, ParticleHead? particles)
    {
        var plugins = game.Plugins;
        var world = new CollisionWorld();
        var stage = CutSceneStage.For(plugins, start.Stage, world) ?? throw new InvalidDataException($"{start.Script} plays in {start.Stage}, a chunk no plugin has.");
        var zone = new ZoneEngine(game, new ChunkStreamer(plugins, game, world, stage.Set, particles is null ? null : new VisibleWorld()), particles: particles);
        zone.Chunks.Update(stage.Origin + new Vector3(stage.Set.CellSize / 2, 0, stage.Set.CellSize / 2));
        zone.EnterRegion(stage.Chunk);
        zone.Sky.Enter(stage.Chunk);
        zone.Sky.CutScene = true;
        zone.Sky.Apply();
        return zone;
    }

    /// <summary>
    /// Whether another looks the same: the same chunks with the same things in them, under the same sky. What a script checks can be set without the stage being any other, and a view of one
    /// takes a while to make.
    /// </summary>
    public bool IsLike(StageScene other)
    {
        if (Start.Stage != other.Start.Stage || Zone.Sky.TimeOfDay != other.Zone.Sky.TimeOfDay || Zone.Sky.Weather.WantsRainSky != other.Zone.Sky.Weather.WantsRainSky)
            return false;
        var (mine, theirs) = (Zone.Chunks.All.ToList(), other.Zone.Chunks.All.ToDictionary(c => c.Map.Key));
        return mine.Count == theirs.Count && mine.TrueForAll(c => theirs.TryGetValue(c.Map.Key, out var there) && LooksLike(there.Chunk, other.Given.Plugins, c.Chunk, Given.Plugins)
            && c.Chunk.Objects.OfType<SceneObject>().All(o => c.Map.IsActive(o.Index) == there.Map.IsActive(o.Index) && c.Map.Look(o.Index) == there.Map.Look(o.Index)));
    }

    /// <summary>Whether a chunk is as it was but for what's not to be seen of it, such as a mark that was moved.</summary>
    private static bool LooksLike(ChunkRecord one, PluginSet of, ChunkRecord other, PluginSet its)
    {
        return ReferenceEquals(one, other) || one.Id == other.Id && of.GetJson(one.Id) is { } a && its.GetJson(other.Id) is { } b
            && a.Count == b.Count && a.All(f => f.Key == "objects" || JsonNode.DeepEquals(f.Value, b[f.Key])) && Seen(a) is var was && Seen(b) is var now && was.Count == now.Count && was.Zip(now).All(o => JsonNode.DeepEquals(o.First, o.Second));

        static List<JsonNode?> Seen(JsonObject chunk) => [.. (chunk["objects"] as JsonArray ?? []).Where(o => o?["type"]?.ToString() is not ("referencePoint" or "wanderNode" or "script" or "npc" or "encounter"))];
    }

    /// <summary>Puts the camera where it is in a frame. One the script hasn't placed yet is left where it was.</summary>
    public void Show(StageFrame frame)
    {
        Camera.PlaceAt(frame.Eye);
        Camera.AimAt(frame.Aim);
    }
}

/// <summary>The actors of a film as a view draws them, each a body put where a frame has it, with a motion that's only posed.</summary>
public sealed class StageCast(PluginSet plugins)
{
    private readonly List<(CutSceneActor Actor, ActorMotion? Motion)> _all = [];
    private readonly Lcg _rolls = new(1);
    private StageFilm? _film;

    /// <summary>Those that have come in by the frame shown, in the film's order.</summary>
    public IReadOnlyList<(CutSceneActor Actor, ActorMotion? Motion)> All => _all;

    /// <summary>How far some of them are from where the film has them, by their places in it, as while they're dragged. Null for none.</summary>
    public IReadOnlyDictionary<int, Vector3>? Shifted { get; set; }

    /// <summary>Has one that the camera looks out of the eyes of seen, by whoever looks on.</summary>
    public void Unhide(int actor) => _all[actor].Actor.Hidden = false;

    /// <summary>Puts everyone where a frame has them. Whoever isn't there by then is let go of, and so is everyone where it's another film with another cast.</summary>
    public void Show(StageFilm film, int frame)
    {
        var bodies = film.Frames[frame].Bodies;
        if (!ReferenceEquals(_film, film))
        {
            _film = film;
            for (var i = 0; i < _all.Count; i++)
            {
                if (i < film.Actors.Count && film.Actors[i] is var now && now.Entity == _all[i].Actor.Entity && now.Look == _all[i].Actor.Look)
                    continue;
                _all.RemoveRange(i, _all.Count - i);
            }
        }
        if (_all.Count > bodies.Length)
            _all.RemoveRange(bodies.Length, _all.Count - bodies.Length);
        for (var i = 0; i < bodies.Length; i++)
        {
            if (i == _all.Count)
            {
                var (entity, look) = (film.Actors[i].Entity, film.Actors[i].Look);
                _all.Add((new CutSceneActor(entity, look, new Body(bodies[i].Position, look.Radius, look.Scale) { HeadScale = look.HeadScale ?? 1, HeldScale = look.HeldScale ?? 1 }) { Number = i },
                    plugins.TryGet<ActorRecord>(look.Actor) is { } record ? ActorMotion.AsDrawn(plugins, record, _rolls) : null));
            }
            var (actor, at) = (_all[i].Actor, bodies[i]);
            actor.Body.Sphere.Position = at.Position + (Shifted?.GetValueOrDefault(i) ?? Vector3.Zero);
            actor.Body.Heading = at.Heading;
            (actor.Hidden, actor.Held, actor.HeldScale, actor.Alpha, actor.Gaze, actor.Shows.Now, actor.Age) = (at.IsHidden, at.Held, at.HeldScale, at.Alpha, at.Gaze, at.Shows, at.Age);
        }
    }
}
