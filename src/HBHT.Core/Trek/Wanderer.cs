using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// An npc's or encounter's body in the world, wandering from node to node (the original's <c>Wanderer</c>):
/// an NPC to talk to, or the leader of a group of enemies, which the player sees alone.
/// </summary>
public sealed partial class Wanderer
{
    internal Wanderer(LoadedMap map, PartyObject party, EntityBody look, Body body, int perception, WanderRules rules, BodyPose? pose = null)
    {
        Map = map;
        Party = party;
        Look = look;
        Body = body;
        Perception = perception;
        Rules = rules;
        Pose = pose;
        Hunts = party.Hunts && pose is null;
        Home = new Vector2(party.Position.X, party.Position.Z) + new Vector2(map.Origin.X, map.Origin.Z);
        var round = RoundOf(map, party.Home);
        _hasErrands = round.Exists(n => n.Errand is { Count: > 0 });
        if (party.Faces is not { } way)
            return;
        body.Heading = way;
        _onlyStands = OnlyStands(round);
    }

    /// <summary>
    /// Whether it has a way to face (<see cref="PartyObject.Faces"/>) and never leaves its home node, but for a turn to one other at most,
    /// which that takes the place of (docs/systems/wanderers.md#a-way-to-face).
    /// </summary>
    private readonly bool _onlyStands;

    /// <summary>
    /// Whether the nodes that lead on from a home are only itself and one to turn to at most, which is how the original has someone face
    /// a way. More than one to turn to is looking about, and another to walk to is going about. One to turn to with an errand is there to be turned to.
    /// </summary>
    private static bool OnlyStands(List<WanderNodeObject> round) =>
        round.Count == 1 || round.Count == 2 && (round[1].Flags & (WanderFlags.Move | WanderFlags.Rotate)) == WanderFlags.Rotate && round[1].Errand is not { Count: > 0 };

    /// <summary>The chunk it belongs to, which it stays in.</summary>
    public LoadedMap Map { get; }

    public PartyObject Party { get; }

    /// <summary>The party's entity's model and size.</summary>
    public EntityBody Look { get; private set; }

    /// <summary>Gives it how it looks now that sizes have changed (<see cref="Characters.Sizes"/>).</summary>
    internal void Fit(EntityBody look)
    {
        Look = look;
        Body.Fit(look);
    }

    /// <summary>What's on its face, while a conversation with it says (<see cref="Scripts.ExpressCue"/>).</summary>
    public Actors.FaceShown Shows { get; } = new();

    public Body Body { get; }

    private CollisionSphere? _lies;

    /// <summary>What others are pushed out of: its body's sphere, or for someone solid on the ground the middle of them (<see cref="BodyPose.InTheWay"/>), who never moves.</summary>
    internal CollisionSphere InTheWay => Pose is { Lies: true, Solid: true } pose ? _lies ??= pose.InTheWay(Body.Sphere, Body.Heading) : Body.Sphere;

    /// <summary>Its entity's footsteps and voice, if any.</summary>
    public BodySounds? Sounds { get; init; }

    /// <summary>The pose it's found in and keeps (docs/systems/wanderers.md#a-pose), or null for one who stands and wanders.</summary>
    public BodyPose? Pose { get; }

    /// <summary>What its sounds keep between ticks.</summary>
    public Audio.BodyAudio Audio { get; } = new();

    /// <summary>Whether it talks rather than fights: an npc.</summary>
    public bool Talks => Party is NpcObject;

    /// <summary>
    /// Whether it notices and chases the player (<c>moveType</c> 1): its party's <see cref="PartyObject.Hunts"/>, an encounter's in the base
    /// game, until it catches him. Otherwise (<c>moveType</c> 0) it turns to face him when he's near.
    /// </summary>
    public bool Hunts { get; private set; }

    /// <summary>
    /// How far it notices the player: its entity's perception, and 10 for an entity with no sheet (<c>EntityDB::GetPerception</c>), or
    /// the stat its rules name (<see cref="NoticeRules.Stat"/>).
    /// </summary>
    public int Perception { get; }

    /// <summary>How it notices, hunts and gives up: its party's wanderers record, or the default (docs/systems/wanderers.md#wandering-noticing-and-chasing).</summary>
    public WanderRules Rules { get; }

    /// <summary>The party's position, in the world's X and Z (<c>Wanderer.position</c>).</summary>
    public Vector2 Home { get; }

    /// <summary>How far it strays from <see cref="Home"/> after the player: the party's radius (<c>size</c>).</summary>
    public float Leash => Party.Radius;

    /// <summary>The node it's going to or turning to.</summary>
    public WanderNodeObject? Node { get; private set; }

    /// <summary>
    /// Where it's going, in the world's X and Z: the node, scattered on a visit after the first. For a
    /// node it turns to, the way from the node to the body instead (<c>start_position</c>).
    /// </summary>
    public Vector2 Goal { get; private set; }

    /// <summary>
    /// Ticks before it may move on, counting from when it chose its node or gave up a chase. It
    /// counts on below 0 (a u16 the original reads as signed).
    /// </summary>
    public ushort Timer { get; internal set; }

    /// <summary>
    /// Whether its next move goes back to <see cref="Node"/> rather than on: it gave up a chase
    /// (the node flags' 4 in <c>voxFlag</c>).
    /// </summary>
    public bool GoesBack { get; private set; }

    /// <summary>Whether it's after the player (<c>Wanderer+0x3E</c>).</summary>
    public bool Chasing { get; private set; }

    /// <summary>
    /// Whether it won't notice the player until it next sets off (the wanderer's flag 1,
    /// <c>setFlag1</c>), as after a conversation.
    /// </summary>
    public bool Calmed { get; set; }

    /// <summary>Whether it noticed the player in its last tick.</summary>
    internal bool Noticed { get; private set; }

    /// <summary>How far it notices the player doing each thing, set as he first comes near (<c>perceptionsSet</c>), or null.</summary>
    public NoticeRanges? Ranges { get; private set; }

    /// <summary>
    /// Takes the node's values (<c>WanderGetNextNode</c>): where it is, how near to come, the scatter,
    /// the chance of the second next node, the wait and what to do there. A node it turns to gives
    /// the way from the node to the body instead of a place.
    /// </summary>
    internal void Take(WanderNodeObject node)
    {
        Leave();
        Node = node;
        Timer = (ushort)node.Wait;
        GoesBack = false;
        Goal = new Vector2(node.Position.X + Map.Origin.X, node.Position.Z + Map.Origin.Z);
        if ((node.Flags & WanderFlags.Rotate) != 0)
            Goal = Vector2.Normalize(new Vector2(Body.Sphere.Position.X, Body.Sphere.Position.Z) - Goal);
    }

    /// <summary>
    /// Chooses the next node and where in it to go (<c>FUN_80012c58</c>, checked in 1.0's code): the
    /// second of this node's next nodes if a roll of 0 to 1 is under its chance, and the first
    /// otherwise; then, if it walks to the new node, a scatter of a random angle and a random length
    /// up to the new node's scatter. The first node, as the body appears, has none.
    /// </summary>
    internal void Choose(IRandom random)
    {
        if (Node is not { } node)
            return;
        var roll = random.Float(1);
        var link = node.Next.Count switch
        {
            0 => (RecordId?)null,
            1 => node.Next[0],
            _ => node.Next[roll < node.Chance ? 1 : 0],
        };
        // One who's to face a way and only stands there has no use for the node they'd turn to.
        var next = !_onlyStands && link is { } id ? Map[id] as WanderNodeObject ?? node : node;
        Take(next);
        if ((next.Flags & WanderFlags.Move) == 0)
            return;
        var angle = random.Float(2 * MathF.PI);
        var length = random.Float(next.Scatter);
        Goal += new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * length;
    }

    /// <summary>
    /// Sets off for its goal, or turns (<c>FUN_80012d44</c>): to a node it walks to, if it's further
    /// than the node's radius, walking if the party has <see cref="PartyFlags.Walks"/> and running
    /// otherwise; at a node it turns to, facing the node. It's no longer <see cref="Calmed"/>.
    /// </summary>
    internal void Resume()
    {
        Calmed = false;
        _again = true;
        if (Pose is not null || Node is not { } node)
            return;
        if ((node.Flags & WanderFlags.Move) != 0
            && Vector2.Distance(new Vector2(Body.Sphere.Position.X, Body.Sphere.Position.Z), Goal) > node.WanderRadius)
            Body.GoTo(Goal, node.WanderRadius, (Party.Flags & PartyFlags.Walks) != 0);
        // SetFacing(start_position), the way from the node to the body, in the original's reversed facing.
        if ((node.Flags & WanderFlags.Rotate) != 0 && !_onlyStands)
            Body.Face(-Goal);
    }

    /// <summary>
    /// Turns it back to the way it's to face, if it has one and has come to rest at its home node: with time left there, for one that
    /// goes on from it or turns to other nodes. The port's own (docs/systems/wanderers.md#a-way-to-face).
    /// </summary>
    private void TurnBack()
    {
        if (Party.Faces is not { } way || GoesBack || _keeps is not null || Node is not { } node || Turns(node) || Facing.Arrived(Body.Heading, way))
            return;
        if (Party.Home is not { } home || Map[home] != node || !_onlyStands && ((node.Flags & WanderFlags.Rotate) != 0 || (short)Timer <= 0))
            return;
        // Not where it was stopped on its way there, which it goes on from once its time is up.
        if (Vector2.Distance(new Vector2(Body.Sphere.Position.X, Body.Sphere.Position.Z), Goal) <= node.WanderRadius + Body.ScaledRadius)
            Body.Face(way);
    }

    /// <summary>
    /// One tick of <c>WanderTick</c> for this wanderer, checked in 1.0's code: its timer, noticing
    /// the player, giving up and ending a chase, turning to face him, moving on, and chasing, by its
    /// <see cref="Rules"/>. Returns whether it catches him: an encounter's ambush, or a hunting npc's
    /// talk, the port's own (docs/systems/wanderers.md#wandering-noticing-and-chasing).
    /// </summary>
    internal bool Tick(in WanderTick tick)
    {
        // It keeps to its place and its way, whoever comes.
        if (Pose is not null)
            return false;
        if (_first is { } first)
        {
            _first = null;
            foreach (var op in first)
                tick.Does?.Invoke(this, op);
        }
        var notice = Rules.Notice;
        var chase = Rules.Chase;
        Timer--;
        var at = Body.Sphere.Position;
        var playerProx = Vector3.Distance(at, tick.Player);
        // The original measures from 0.3 × perception behind its facing, which it keeps reversed.
        var ahead = at + new Vector3(Body.Heading.X, 0, Body.Heading.Y) * (Perception * notice.Ahead);
        var perceived = Vector3.Distance(ahead, tick.Player);
        var bodyOut = Vector2.Distance(Home, new Vector2(at.X, at.Z));
        // The original measures this from the party's position in its own chunk's coordinates to the
        // player's in his, so it was wrong for a wanderer in another chunk.
        var playerOut = Vector2.Distance(Home, new Vector2(tick.Player.X, tick.Player.Z));

        if (perceived <= notice.Watch * Perception && Ranges is null)
            Ranges = new NoticeRanges(Perception * (1 - tick.FogTime * notice.Fog), tick.Sneak(Rules), Rules);
        var most = Ranges?.Most ?? 0;

        // Giving up, and ending a chase. Both beyond the leash, it stands where it is for a while,
        // then goes back to its node; otherwise a chaser goes back at once.
        var bothOut = Leash <= bodyOut && Leash <= playerOut;
        if (((most <= perceived || bothOut) && Chasing) || (notice.Watch * Perception <= perceived && Ranges is not null))
        {
            // Someone who goes about an errand has no reason to stand still because the player has gone, as the original's talkers do past their leash.
            if (bothOut && (Hunts || !_hasErrands))
            {
                Body.Stop();
                Timer = (ushort)chase.Stands;
                GoesBack = true;
            }
            else if (Chasing)
            {
                Resume();
            }
            Ranges = null;
            if (most <= perceived || Leash + chase.Beyond <= bodyOut)
                Chasing = false;
        }

        // The original keeps one "noticed" for the whole loop, so every hunter after one that notices
        // the player chases him too; as the user chose, each notices for itself.
        var noticed = Hunts && !tick.Peaceful && bodyOut <= Leash && !Calmed && perceived <= (Ranges is { } ranges ? ranges.For(tick.PlayerRequest) : 0);
        Noticed = noticed;

        var faces = !Hunts && playerProx < Rules.Face && !IsBusy;
        if (faces)
        {
            Body.Request = Body.Idle;
            Body.Face(new Vector2(tick.Player.X - at.X, tick.Player.Z - at.Z));
        }

        if (!noticed && !Chasing)
        {
            if (RunErrand(tick, faces))
                return false;
            if (!Body.Moving && !Body.Turning && !Body.Held && (short)Timer <= 0)
            {
                if (GoesBack)
                    GoesBack = false;
                else
                    Choose(tick.Random);
                Resume();
            }
            if (!Body.Moving && !Body.Turning && !Body.Held)
                TurnBack();
            return false;
        }

        Chasing = true;
        if (!Hunts)
            return false;
        Body.GoTo(new Vector2(tick.Player.X, tick.Player.Z), chase.Within, walk: false);
        // The original also needs enemyHostileFlag, which nothing in 1.0 clears, and no dialogue, which
        // its hunters never have: a hunting npc would chase and never ambush. The port's catches the
        // player and talks to him (docs/systems/wanderers.md#wandering-noticing-and-chasing).
        if (playerProx >= chase.Ambush)
            return false;
        var sight = chase.Sight;
        var from = at with { Y = at.Y + sight.Above };
        var to = tick.Player with { Y = tick.Player.Y + sight.Above };
        if (MathF.Abs(from.Y - to.Y) >= sight.Height
            || SpherePhysics.Sweep(tick.World, from, to, sight.Radius, skipSeeThrough: false, out _, out _))
            return false;
        // The battle starts here, as an ambush (approach 2), and trek fades out into it; the party
        // stops where it is and no longer hunts. A hunting npc's talk starts instead.
        Hunts = false;
        Body.Stop();
        return true;
    }
}

/// <summary>
/// How far a wanderer notices the player, by what he's doing, set as he first comes within its watch, twice its perception in the
/// base game (<c>WanderTick</c>, from 1.0's code), by its rules' shares (<see cref="NoticeRules"/>).
/// </summary>
/// <param name="Walking">Its perception, less up to three quarters in fog in the base game: the range the others are shares of.</param>
/// <param name="Sneak">What the party's best Stealth leaves of the sneaking and standing ranges (<see cref="WanderRules.SneakFor"/>).</param>
/// <param name="Rules">The rules whose shares they are.</param>
public readonly record struct NoticeRanges(float Walking, float Sneak, WanderRules Rules)
{
    /// <summary>The furthest: beyond it a chase ends.</summary>
    public float Most => Walking * Rules.Notice.Lose;

    /// <summary>The range for what the player asks for: its row's share, times <see cref="Sneak"/> where the row says.</summary>
    public float For(int request)
    {
        foreach (var (asked, times, sneak) in Rules.Ranges)
        {
            if (asked == request)
                return sneak ? Walking * times * Sneak : Walking * times;
        }
        var otherwise = Rules.Notice.Otherwise;
        return otherwise.Hides ? Walking * otherwise.Times * Sneak : Walking * otherwise.Times;
    }
}

/// <summary>What <c>WanderTick</c> weighs each wanderer against, the same for all of them in a tick.</summary>
/// <param name="Player">The player's sphere's centre.</param>
/// <param name="PlayerRequest">What he's doing: the animation he asks for.</param>
/// <param name="Sneak">What the party's best skill at hiding leaves, by a wanderer's rules (<see cref="WanderRules.SneakFor"/>).</param>
/// <param name="FogTime">How thick the weather's fog is, 0 to 1.</param>
/// <param name="Aim">What the camera looks at, or null where every body steps.</param>
/// <param name="Reach">How far from it bodies step.</param>
/// <param name="Does">Carries out what an errand does beyond the body: its flags and sounds (<see cref="Wanderers.Does"/>).</param>
internal readonly record struct WanderTick(CollisionWorld World, Vector3 Player, int PlayerRequest, Func<WanderRules, float> Sneak, float FogTime, IRandom Random,
    bool Peaceful = false, Vector3? Aim = null, float Reach = Body.StepDistance, Action<Wanderer, ScriptOp>? Does = null)
{
    /// <summary>Whether a body steps this tick, which an errand waits for.</summary>
    public bool Near(Body body) => Aim is not { } aim || body.Near(aim, Reach);
}
