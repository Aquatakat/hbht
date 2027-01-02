using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Characters;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// The wanderers of the loaded chunks (the original's <c>WanderManager</c>): each chunk's monster
/// parties get bodies as it loads, standing where the party is and setting off for its home node, and
/// lose them as it goes.
/// </summary>
public sealed class Wanderers(PluginSet plugins)
{
    /// <summary>
    /// How many the original has room for at once in trek (<c>WanderHead</c>). The port has no limit,
    /// as the user chose: mods will add their own, and memory isn't short.
    /// </summary>
    public const int OriginalLimit = 39;

    /// <summary>
    /// How far from what the camera looks at wanderers move and animate under Object Distance's 2× and 3×, the port's own,
    /// the user's choice: well past where they're drawn (<see cref="Scenes.ObjectDistance.Bodies"/>, 40 and 60), so one
    /// that comes into view is already wandering rather than standing where it stopped.
    /// </summary>
    public const float FarReach = 100;

    /// <summary>How far wanderers step under an Object Distance: the original's 30 (<see cref="Body.StepDistance"/>) at 1×, <see cref="FarReach"/> past it.</summary>
    public static float ReachFor(float objectDistance) => objectDistance > 1 ? FarReach : Body.StepDistance;

    /// <summary>How far from what the camera looks at they step (<see cref="SessionSettings.WanderReach"/>); a cut-scene's actors keep the original's.</summary>
    public float Reach { get; set; } = Body.StepDistance;

    /// <summary>How the wanderers move: the Movement setting (<see cref="SessionSettings.Movement"/>).</summary>
    public MovementMode Movement { get; set; }

    /// <summary>
    /// Carries out the ops of a node's errand that aren't the body's own (docs/systems/wanderers.md#errands): <see cref="ScriptOp.FlagSet"/>, <see cref="ScriptOp.FlagClear"/>,
    /// <see cref="ScriptOp.WorldRegate"/> and <see cref="ScriptOp.SoundPlay"/>, by whoever does them. Trek's.
    /// </summary>
    public Action<Wanderer, ScriptOp>? Does { get; set; }

    /// <summary>How someone looks at the size they are now (<see cref="Characters.Sizes.Of"/>); as their record has them, without.</summary>
    public Func<RecordId, EntityBody, EntityBody>? Sized { get; set; }

    /// <summary>Gives everyone how they look now that sizes have changed.</summary>
    internal void Fit()
    {
        foreach (var w in _all)
        {
            if (plugins.TryGet<DbRecord>(w.Party.Entity)?.Body is { } own)
                w.Fit(Sized?.Invoke(w.Party.Entity, own) ?? own);
        }
    }

    private readonly List<Wanderer> _all = [];
    private readonly List<CrowdMember?> _crowd = [];
    private readonly Dictionary<RecordId, WanderRules> _rules = [];

    /// <summary>The arenas' convention, whose paces a hunter notes (<see cref="SpawnRules.Paces"/>); none without a combat record.</summary>
    private readonly SpawnRules? _paces = plugins.TrySingleton<CombatRecord>()?.Spawns;

    /// <summary>The rules a wanderers record gives, made once (docs/systems/wanderers.md#wandering-noticing-and-chasing).</summary>
    public WanderRules RulesOf(RecordId wanderers)
    {
        if (!_rules.TryGetValue(wanderers, out var rules))
            _rules[wanderers] = rules = new WanderRules(plugins.Get<WanderersRecord>(wanderers));
        return rules;
    }

    public IReadOnlyList<Wanderer> All => _all;

    /// <summary>
    /// Gives the chunk's npcs and encounters their bodies (<c>look_for_monsterparties</c>, <c>AllocWanderer</c>):
    /// each that's active and not remembered as beaten, however many there are already. Its body stands at the
    /// party's position, set down on the ground near the party's height, and makes for its home node. It plays by the
    /// wanderers record its party names, or the default (<see cref="WanderersRecord.Default"/>, docs/systems/wanderers.md#wandering-noticing-and-chasing).
    /// The chunk's collision must be in <paramref name="world"/>.
    /// </summary>
    /// <returns>Those added.</returns>
    /// <param name="cellSize">The map set's chunks' size, which keeps the bodies inside their chunk.</param>
    /// <param name="random">What a set-down that finds no ground draws its tries to the side from.</param>
    public IReadOnlyList<Wanderer> Load(LoadedMap map, float cellSize, CollisionWorld world, MapObjectMemory memory, IRandom? random = null)
    {
        var added = new List<Wanderer>();
        foreach (var party in map.Objects.OfType<PartyObject>())
        {
            if (Load(map, party, cellSize, world, memory, random) is { } wanderer)
                added.Add(wanderer);
        }
        return added;
    }

    /// <summary>Gives one of a loaded chunk's npcs or encounters its body, as <see cref="Load(LoadedMap, float, CollisionWorld, MapObjectMemory, IRandom?)"/> does; null for one that gets none.</summary>
    public Wanderer? Load(LoadedMap map, PartyObject party, float cellSize, CollisionWorld world, MapObjectMemory memory, IRandom? random = null)
    {
        if (!map.IsActive(party.Index) || memory.Find(new Memory(map.Record.ObjectId(party), MemoryKind.Beaten)) is not null)
            return null;
        if (party.Home is not { } homeId || map[homeId] is not WanderNodeObject home || (home.Flags & WanderFlags.Move) == 0)
            return null;
        var record = plugins.TryGet<DbRecord>(party.Entity);
        if (record?.Body is not { } own)
            return null;
        var look = Sized?.Invoke(party.Entity, own) ?? own;
        var at = map.Origin + party.Position;
        // AllocWanderer sweeps from 1 above the party to 1 below, its sphere's centre there, or failing that from on high.
        var body = Body.Spawn(world, at, look, random, near: at.Y);
        body.Bounds = Body.ChunkBounds(map.Origin, cellSize);
        var rules = RulesOf(party.Wanderers ?? WanderersRecord.Default);
        var entity = plugins.TryGet<EntityRecord>(party.Entity);
        var perception = rules.Notice.Stat is { } stat && entity?.Sheet is { } sheet ? sheet.Attribute(stat)
            : entity?.Perception ?? EntityRecord.DialoguePerception;
        var wanderer = new Wanderer(map, party, look, body, perception, rules, BodyPose.Of(plugins, party)) { Sounds = record.Sounds, Plugins = plugins };
        wanderer.Take(home);
        wanderer.Resume();
        wanderer.Appear();
        _all.Add(wanderer);
        return wanderer;
    }

    /// <summary>
    /// Whether there's room for a party's body to appear where it stands with the player where he is. The two push apart, and he's
    /// moved at once by as much as they overlap (<see cref="Crowd.Push"/>): less than his own radius can't put him through a wall he
    /// stands against, and more could.
    /// </summary>
    public bool HasRoom(LoadedMap map, PartyObject party, CollisionSphere player)
    {
        var pose = BodyPose.Of(plugins, party);
        if (plugins.TryGet<DbRecord>(party.Entity)?.Body is not { } own || pose is { Lies: true, Solid: false })
            return true;
        var look = Sized?.Invoke(party.Entity, own) ?? own;
        var place = new CollisionSphere { Radius = look.Radius, Position = map.Origin + party.Position };
        var away = (pose?.InTheWay(place, party.Faces ?? Body.DefaultHeading) ?? place).Position - player.Position;
        return MathF.Abs(away.Y) > Crowd.Height || new Vector2(away.X, away.Z).Length() >= look.Radius * look.Scale;
    }

    /// <summary>
    /// Whether A reaches the player's nearest body (<c>0x80004480</c> in 1.0, the decomp's
    /// <c>FUN_80005d60</c>): it's a wanderer's, its party isn't silent, the distance between them across the
    /// ground is at most its scaled radius plus his plus 0.5, and they're less than 2 apart in height.
    /// </summary>
    /// <param name="nearest">The nearest body the push loop found, and how far across the ground (<see cref="Step"/>'s result).</param>
    /// <param name="player">The player's sphere, whose radius is his scaled radius.</param>
    public static bool Reaches(Wanderer nearest, float distance, CollisionSphere player) =>
        (nearest.Party.Flags & PartyFlags.Silent) == 0
        && distance <= nearest.Body.ScaledRadius + player.Radius + TalkMargin
        && MathF.Abs(player.Position.Y - nearest.Body.Sphere.Position.Y) < TalkHeight;

    /// <summary>What A's reach of a body adds to the two radii.</summary>
    public const float TalkMargin = 0.5f;

    /// <summary>How far apart in height A reaches a body.</summary>
    public const float TalkHeight = 2;

    /// <summary>The wanderer whose party this is, in that chunk, if it has a body.</summary>
    public Wanderer? Of(LoadedMap map, PartyObject party) => _all.FirstOrDefault(w => w.Map == map && w.Party == party);

    /// <summary>
    /// Takes away a wanderer's body, as when its party joins the player's (<c>Actor::FreePlayer</c>).
    /// It comes back as its chunk next loads, if its flags still let it.
    /// </summary>
    public void Free(Wanderer wanderer) => _all.Remove(wanderer);

    /// <summary>Takes away the bodies of a chunk that's gone (<c>FreeWandererFromZone</c>). Returns those taken.</summary>
    public IReadOnlyList<Wanderer> Unload(LoadedMap map)
    {
        var gone = _all.Where(w => w.Map == map).ToList();
        _all.RemoveAll(w => w.Map == map);
        return gone;
    }

    /// <summary>Takes away every body, as going to another map set does.</summary>
    public void Clear() => _all.Clear();

    /// <summary>
    /// What the wanderers decide in a tick of trek (<c>WanderTick</c>, checked in 1.0's code): each
    /// counts down its timer, hunters notice the player and chase him, give up and go back, and those
    /// that don't hunt turn to face him when he's near; and each moves on to its next node when its
    /// timer has run out and it's idle, each by its rules. The original skips it under a popup, the menu
    /// or a fade, and outside trek, and so must the caller. It doesn't care how far they are from the camera.
    /// </summary>
    /// <param name="player">The player's sphere's centre.</param>
    /// <param name="playerRequest">What he's doing: the animation he asks for.</param>
    /// <param name="party">The party, whose best Stealth hides him; null for none.</param>
    /// <param name="random">The wandering stream.</param>
    /// <param name="fogTime">How thick the weather's fog is, 0 to 1.</param>
    /// <param name="peaceful">No hunter notices him (<see cref="SessionSettings.Peaceful"/>).</param>
    /// <param name="aim">What the camera looks at, past <see cref="Reach"/> of which errands wait as bodies do, or null for none that do.</param>
    /// <returns>
    /// The hunters that catch the player: an encounter's ambush, starting a battle, or a hunting npc's talk (<see cref="PartyObject.Hunts"/>,
    /// the port's own).
    /// </returns>
    public IReadOnlyList<Wanderer> Tick(CollisionWorld world, Vector3 player, int playerRequest, Party? party, IRandom random, float fogTime = 0,
        bool peaceful = false, Vector3? aim = null)
    {
        var tick = new WanderTick(world, player, playerRequest, rules => rules.SneakFor(party), fogTime, random, peaceful, aim, Reach, Does);
        List<Wanderer>? ambushes = null;
        foreach (var w in _all)
        {
            var ambushed = w.Tick(tick);
            if (w.Noticed)
                NoticedAs = _paces?.PaceOf(playerRequest) ?? 0;
            if (ambushed)
                (ambushes ??= []).Add(w);
        }
        return ambushes ?? (IReadOnlyList<Wanderer>)[];
    }

    /// <summary>
    /// What the player was doing the last tick a hunter noticed him, for an ambush's spawn sets (<c>EncounterDat.aniByte</c>,
    /// <c>0x800D9480</c>, which <c>WanderTick</c> writes at <c>0x8000FAD4</c>–<c>0x8000FB78</c> as each hunter notices him, and not
    /// as it catches him), by the combat record's paces (<see cref="SpawnRules.Paces"/>): 3 running, 2 walking, 1 sneaking, else 0. Run at,
    /// then sneaking as they close, he's still caught running.
    /// </summary>
    public int NoticedAs { get; private set; }

    /// <summary>
    /// Steps the bodies after the player's own step, as <c>ProcessPlayers</c> does each tick: the
    /// player is pushed out of the bodies in his chunk, then each body within <see cref="Reach"/> of the
    /// camera's aim moves and is pushed out of the rest. Those further off stand still.
    /// </summary>
    /// <param name="player">The player's sphere.</param>
    /// <param name="playerStart">Where the player began the tick.</param>
    /// <param name="playerChunk">The chunk the player is in, by its map's key.</param>
    /// <param name="aim">What the camera looks at.</param>
    /// <param name="animation">Each body's animations.</param>
    /// <returns>The body nearest the player across the ground that he was weighed against, and how far, if any.</returns>
    public (Wanderer? Nearest, float Distance) Step(CollisionWorld world, CollisionSphere player, Vector3 playerStart, ChunkKey? playerChunk,
        Vector3 aim, Func<Wanderer, IRootMotion> animation)
    {
        _crowd.Clear();
        _crowd.Add(new CrowdMember(player, 1, playerChunk));
        foreach (var w in _all)
        {
            // A silent one who lies there is nothing to anyone, and mustn't be the nearest in place of whoever kneels by them.
            var unmet = w.Pose is { Lies: true } && (w.Party.Flags & PartyFlags.Silent) != 0;
            var lies = w.Pose is { Lies: true, Solid: false };
            _crowd.Add(lies && unmet ? null : new CrowdMember(w.InTheWay, w.Body.Scale, w.Map.Key, lies, unmet));
        }

        var (nearest, distance) = Crowd.Push(_crowd, 0, playerStart);
        for (var i = 0; i < _all.Count; i++)
        {
            var body = _all[i].Body;
            if (!body.Near(aim, Reach))
                continue;
            // One in a pose stays where it was set down: only one that goes on plays its animation, in place, whatever its root does.
            if (_all[i].Pose is { } pose)
            {
                if (pose.Plays)
                {
                    // A stretch may never come to the first tick, which is what tells the sounds what's played.
                    _all[i].Audio.Request = pose.Request;
                    animation(_all[i]).Tick(pose.Request);
                }
                continue;
            }
            var start = body.Sphere.Position;
            body.Movement = Movement;
            var motion = animation(_all[i]);
            body.Step(world, motion);
            _all[i].Stepped(motion);
            Crowd.Push(_crowd, i + 1, start);
        }
        return nearest > 0 ? (_all[nearest - 1], distance) : (null, distance);
    }
}
