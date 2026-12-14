using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;
using HBHT.TestSupport;
using CharacterParty = HBHT.Core.Characters.Party;

namespace HBHT.Rom.Tests;

/// <summary>
/// Trek's wanderers by the base plugin's wanderers record (docs/systems/wanderers.md#wandering-noticing-and-chasing) against the port's code for them before they came out of it, kept
/// here as <see cref="Original"/>: what the party's Stealth leaves over many parties, and whole runs of <c>WanderTick</c> for hunters and
/// talkers of many perceptions, leashes and homes with the player moving about them, running, walking, sneaking and standing in changing
/// fog, every decision and draw compared to the bit; the record's numbers against 1.0's code; and each npc's and encounter's
/// <c>hunts</c> against 1.0's move type.
/// </summary>
public sealed class WandererParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private WanderersRecord Record => Set.Get<WanderersRecord>(WanderersRecord.Default);

    [Fact]
    public void TheImportedWanderersAre1Point0sAndMatchTheRomsNumbers()
    {
        // The core's tests' hand-made copy is the import's.
        Assert.Equal(JsonSerializer.Serialize(WandererData.Wanderers, PluginJson.Options), JsonSerializer.Serialize(Record, PluginJson.Options));
        Assert.True(Set.Validate().IsClean);

        var rom = TestRoms.Get(RomVersionId.Na10);
        double Double(uint address) => System.Buffers.Binary.BinaryPrimitives.ReadDoubleBigEndian(CodeSegment.At(rom, address));
        float Single(uint address) => Be.F32(CodeSegment.At(rom, address), 0);
        var w = Record;
        // Wanderer.Tick's doubles, which the port has as the nearest singles.
        Assert.Equal((float)Double(0x800CD988), w.Notice.Ahead);
        Assert.Equal((float)Double(0x800CD990), w.Notice.Fog);
        Assert.Equal(1.0, Double(0x800CD998));
        Assert.Equal((float)Double(0x800CD9A0), w.Notice.Ranges.Single(r => r.Request == Requests.Id(Body.Run)).Times);
        Assert.Equal((float)Double(0x800CD9A8), w.Notice.Ranges.Single(r => r.Request == Requests.Id(Body.Sneak)).Times);
        Assert.Equal((float)Double(0x800CD9B0), w.Notice.Otherwise.Times);
        // Its floats.
        Assert.Equal(Single(0x800CD9B8), w.Chase.Beyond);
        Assert.Equal(Single(0x800CD9BC), w.Face);
        Assert.Equal(Single(0x800CD9C0), w.Chase.Ambush);
        // The sneak value's: its argument and its full level.
        Assert.Equal(Single(0x800CD980), w.Sneak.Most);
        Assert.Equal(Single(0x800CD950), w.Sneak.Full);
        Assert.Equal(1f, Single(0x800CD954));
        // The immediates: 300 (addiu at 0x8000FA44) and 2.0's top half (lui at 0x8000FC18).
        Assert.Equal(0x2402012Cu, Be.U32(CodeSegment.At(rom, 0x8000FA44), 0));
        Assert.Equal(0x3C074000u, Be.U32(CodeSegment.At(rom, 0x8000FC18), 0));
        Assert.Equal((300, 2f), (w.Chase.Stands, w.Chase.Within));
        // The ambush's sight: 1.0 above each centre (0x800CD9C4), under 3 apart in height either way (0x800CD9C8, 0x800CD9CC), and a
        // sphere of 0.5 (lui a3, 0x3F00 at 0x8000FCFC).
        Assert.Equal((Single(0x800CD9C4), Single(0x800CD9C8), Single(0x800CD9CC)), (w.Chase.Sight.Above, w.Chase.Sight.Height, w.Chase.Sight.Height));
        Assert.Equal(0x3C073F00u, Be.U32(CodeSegment.At(rom, 0x8000FCFC), 0));
        Assert.Equal(0.5f, w.Chase.Sight.Radius);
    }

    [Fact]
    public void EveryEncounterHuntsAndNoNpcDoesAsIn1Point0sMoveType()
    {
        var parties = fixture.Data.Of<PartyObject>().ToList();
        Assert.Equal(1079, parties.Count);
        Assert.All(parties, p => Assert.Equal(p.Object is EncounterObject, p.Object.Hunts));
        Assert.All(parties, p => Assert.Null(p.Object.Wanderers));
    }

    [Fact]
    public void WhatTheBestStealthLeavesIsTheOldCodesOverManyParties()
    {
        var rules = new WanderRules(Record);
        Assert.Equal(Original.SneakFor(null), rules.SneakFor(null));
        var random = new Random(45);
        var cases = 0;
        for (var i = 0; i < 400; i++)
        {
            var game = GameState.NewGame(Set);
            foreach (var member in game.Party.Members.ToList())
            {
                member.Skills.Train(Skill.Stealth, random.Next(0, 12));
                member.Skills.Modify(Skill.Stealth, random.Next(-3, 6));
            }
            Assert.Equal(BitConverter.SingleToInt32Bits(Original.SneakFor(game.Party)), BitConverter.SingleToInt32Bits(rules.SneakFor(game.Party)));
            cases++;
        }
        Assert.Equal(400, cases);
    }

    private static readonly RecordId ChunkId = Chunk(0, "K11");

    private static RecordId Voxel(int index) => ChunkRecord.ObjectId(ChunkId, index);

    private const int PartyIndex = 10;

    [Fact]
    public void WholeRunsOfWanderTickAreTheOldCodesToTheBit()
    {
        var rules = new WanderRules(Record);
        var random = new Random(4501);
        var seen = new HashSet<string>();
        var game = GameState.NewGame(Set);
        var party = game.Party;
        for (var run = 0; run < 600; run++)
        {
            var hunts = run % 3 != 2;
            var leash = random.Next(4, 31);
            var perception = run % 5 switch { 0 => 0, 1 => 10, _ => random.Next(1, 21) };
            var nodeAt = new Vector3(random.Next(-8, 9), 0, random.Next(-8, 9));
            RecordId[] next = random.Next(2) == 0 ? [] : [Voxel(1)];
            var period = random.Next(20, 120);
            WanderNodeObject[] nodes =
            [
                new(0, nodeAt, 0, null, random.Next(1, 4), random.Next(0, 3), 0.5f, random.Next(1, 400), WanderFlags.Move, next),
                new(1, nodeAt + new Vector3(6, 0, 3), 0, null, 1, 1, 0.5f, random.Next(1, 400), WanderFlags.Move, [Voxel(0)]),
            ];
            PartyObject partyObject = hunts
                ? new EncounterObject(PartyIndex, Vector3.Zero, leash, null, RecordId.Hex(RecordTypes.Entity, 0x300), Voxel(0), PartyFlags.Walks, [], null, 0, 0) { Hunts = true }
                : new NpcObject(PartyIndex, Vector3.Zero, leash, null, RecordId.Hex(RecordTypes.Entity, 0x300), Voxel(0), PartyFlags.Walks, RecordId.Hex(RecordTypes.Script, 1));
            var map = LoadedMap.Activate(TestChunk.Of(ChunkId, [.. nodes, partyObject]), Worlds.Chunk(0), game.Flags, new MapObjectMemory(BattleData.Memory), Kinds.Container,
                party, new Lcg());
            // Some with a wall, which can stand between a hunter and the player: the ambush's sight.
            var walled = run % 4 == 1;
            var world = walled ? new CollisionWorld() : Worlds.Flat();
            if (walled)
            {
                world.Add(Worlds.Chunk(90), Worlds.Floor(0, -50, 60, -50, 60), Vector3.Zero);
                // Both faces, as a sweep is stopped only by a face it meets.
                var (wallX, wallHeight) = (random.Next(-6, 7), 2 + random.NextSingle());
                world.Add(Worlds.Chunk(91), Worlds.Wall(wallX, wallHeight), Vector3.Zero);
                world.Add(Worlds.Chunk(92), Worlds.Wall(wallX, wallHeight).Select(t => Worlds.Triangle(t.C, t.B, t.A)), Vector3.Zero);
            }
            var start = new Vector3(0, 0.5f, 0);
            var heading = Vector2.Normalize(new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) + new Vector2(1e-3f, 0));
            var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 1), 0.5f, 1, 2);
            var now = new Wanderer(map, partyObject, look, new Body(start, 0.5f) { Heading = heading }, perception, rules);
            var old = new Original(map, partyObject, new Body(start, 0.5f) { Heading = heading }, perception);
            now.Take((WanderNodeObject)map[0]!);
            now.Resume();
            old.Take((WanderNodeObject)map[0]!);
            old.Resume();
            var (nowRandom, oldRandom) = (new Lcg((uint)run), new Lcg((uint)run));
            var motion = new SteadyMotion(0.04f + random.Next(4) * 0.02f);
            var player = new Vector3(random.Next(-25, 26), 0.5f, random.Next(-25, 26));
            var withParty = run % 4 != 3;
            foreach (var member in party.Members)
                member.Skills.Modify(Skill.Stealth, random.Next(-2, 4));
            for (var tick = 0; tick < 1200; tick++)
            {
                // The player wanders, now and then jumping, and rises and falls past the ambush's height.
                player += new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 0.4f;
                if (random.Next(150) == 0)
                    player = new Vector3(random.Next(-30, 31), 0.5f, random.Next(-30, 31));
                player.Y = random.Next(40) == 0 ? 0.5f + random.Next(0, 5) : player.Y;
                var request = new[] { Body.Idle, 1, Body.Walk, Body.Run, 4, Body.Sneak }[tick / period % 6];
                var fog = (tick / 300 % 4) switch { 0 => 0, 1 => 0.3f, 2 => 1, _ => random.NextSingle() };
                var p = withParty ? party : null;
                var caught = now.Tick(new WanderTick(world, player, request, r => r.SneakFor(p), fog, nowRandom));
                var oldCaught = old.Tick(world, player, request, Original.SneakFor(p), fog, oldRandom);
                Assert.Equal(oldCaught, caught);
                Same(old, now, $"run {run} tick {tick}");
                Assert.Equal(oldRandom.Seed, nowRandom.Seed);
                seen.Add($"caught {caught}");
                if (walled && hunts && now.Chasing && !caught && Vector3.Distance(now.Body.Sphere.Position, player) < 6
                    && MathF.Abs(now.Body.Sphere.Position.Y - player.Y) < 2)
                    seen.Add("blocked");
                seen.Add($"chasing {now.Chasing} hunts {hunts}");
                seen.Add($"ranges {now.Ranges is not null} sneak {now.Ranges?.Sneak > 0}");
                seen.Add($"goes back {now.GoesBack}");
                seen.Add($"request {request} noticed {now.Noticed}");
                now.Body.Step(world, motion);
                old.Body.Step(world, motion);
                if (caught)
                    break;
            }
        }
        // Every branch both ways.
        foreach (var expected in new[]
        {
            "caught True", "caught False", "blocked", "chasing True hunts True", "chasing False hunts True", "chasing False hunts False",
            "ranges True sneak True", "ranges True sneak False", "ranges False sneak False", "goes back True", "goes back False",
            $"request {Body.Run} noticed True", $"request {Body.Walk} noticed True", $"request {Body.Sneak} noticed True",
            $"request {Body.Idle} noticed True", "request 4 noticed True", $"request {Body.Sneak} noticed False",
        })
            Assert.Contains(expected, seen);
    }

    private static void Same(Original old, Wanderer now, string at)
    {
        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
        static string Of(Body b) => $"{Bits(b.Sphere.Position.X)} {Bits(b.Sphere.Position.Y)} {Bits(b.Sphere.Position.Z)} {Bits(b.Heading.X)} {Bits(b.Heading.Y)} "
            + $"{b.Moving} {b.Turning} {b.Walks} {Bits(b.Goal.X)} {Bits(b.Goal.Y)} {Bits(b.GoalRadius)} {b.Request}";
        Assert.True(Of(old.Body) == Of(now.Body), $"{at}: body {Of(old.Body)} against {Of(now.Body)}");
        var o = (old.Timer, old.Chasing, old.GoesBack, old.Hunts, old.Noticed, old.Calmed, old.Ranges is { } r ? (Bits(r.Walking), Bits(r.Sneak)) : ((int, int)?)null,
            Bits(old.Goal.X), Bits(old.Goal.Y), old.Node?.Index);
        var n = (now.Timer, now.Chasing, now.GoesBack, now.Hunts, now.Noticed, now.Calmed, now.Ranges is { } q ? (Bits(q.Walking), Bits(q.Sneak)) : ((int, int)?)null,
            Bits(now.Goal.X), Bits(now.Goal.Y), now.Node?.Index);
        Assert.True(o == n, $"{at}: {o} against {n}");
        if (old.Ranges is { } or && now.Ranges is { } nr)
        {
            foreach (var request in new[] { Body.Idle, 1, Body.Walk, Body.Run, 4, Body.Sneak, 60 })
                Assert.Equal(Bits(or.For(request)), Bits(nr.For(request)));
            Assert.Equal(Bits(or.Most), Bits(nr.Most));
        }
    }

    /// <summary>
    /// The port's wanderer before docs/systems/wanderers.md#wandering-noticing-and-chasing, for <c>WanderTick</c>: its constants and <c>NoticeRanges</c> as they were, with the node
    /// code it calls, which didn't change.
    /// </summary>
    private sealed class Original(LoadedMap map, PartyObject party, Body body, int perception)
    {
        public const int GiveUpTicks = 300;
        public const float AmbushDistance = 7;
        public const float FaceDistance = 3;
        private const float AmbushSweepRadius = 0.5f;

        public Body Body { get; } = body;
        public bool Hunts { get; private set; } = party is EncounterObject;
        private Vector2 Home { get; } = new Vector2(party.Position.X, party.Position.Z) + new Vector2(map.Origin.X, map.Origin.Z);
        private float Leash => party.Radius;
        public WanderNodeObject? Node { get; private set; }
        public Vector2 Goal { get; private set; }
        public ushort Timer { get; private set; }
        public bool GoesBack { get; private set; }
        public bool Chasing { get; private set; }
        public bool Calmed { get; set; }
        public bool Noticed { get; private set; }
        public Ranges? Ranges { get; private set; }

        public static float SneakFor(CharacterParty? party) =>
            party?.MostSkilled(Skill.Stealth) is { } best ? 1 - MathF.Min(best.Skills.Modified(Skill.Stealth) / 10f, 1) * 0.8f : 0;

        public void Take(WanderNodeObject node)
        {
            Node = node;
            Timer = (ushort)node.Wait;
            GoesBack = false;
            Goal = new Vector2(node.Position.X + map.Origin.X, node.Position.Z + map.Origin.Z);
            if ((node.Flags & WanderFlags.Rotate) != 0)
                Goal = Vector2.Normalize(new Vector2(Body.Sphere.Position.X, Body.Sphere.Position.Z) - Goal);
        }

        private void Choose(IRandom random)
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
            var next = link is { } id ? map[ChunkRecord.NumberOf(id)!.Value] as WanderNodeObject ?? node : node;
            Take(next);
            if ((next.Flags & WanderFlags.Move) == 0)
                return;
            var angle = random.Float(2 * MathF.PI);
            var length = random.Float(next.Scatter);
            Goal += new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * length;
        }

        public void Resume()
        {
            Calmed = false;
            if (Node is not { } node)
                return;
            if ((node.Flags & WanderFlags.Move) != 0
                && Vector2.Distance(new Vector2(Body.Sphere.Position.X, Body.Sphere.Position.Z), Goal) > node.WanderRadius)
                Body.GoTo(Goal, node.WanderRadius, (party.Flags & PartyFlags.Walks) != 0);
            if ((node.Flags & WanderFlags.Rotate) != 0)
                Body.Face(-Goal);
        }

        public bool Tick(CollisionWorld world, Vector3 player, int playerRequest, float sneak, float fogTime, IRandom random)
        {
            Timer--;
            var at = Body.Sphere.Position;
            var playerProx = Vector3.Distance(at, player);
            var ahead = at + new Vector3(Body.Heading.X, 0, Body.Heading.Y) * (perception * 0.3f);
            var perceived = Vector3.Distance(ahead, player);
            var bodyOut = Vector2.Distance(Home, new Vector2(at.X, at.Z));
            var playerOut = Vector2.Distance(Home, new Vector2(player.X, player.Z));

            if (perceived <= 2 * perception && Ranges is null)
                Ranges = new Ranges(perception * (1 - fogTime * 0.75f), sneak);
            var most = Ranges?.Most ?? 0;

            var bothOut = Leash <= bodyOut && Leash <= playerOut;
            if (((most <= perceived || bothOut) && Chasing) || (2 * perception <= perceived && Ranges is not null))
            {
                if (bothOut)
                {
                    Body.Stop();
                    Timer = GiveUpTicks;
                    GoesBack = true;
                }
                else if (Chasing)
                {
                    Resume();
                }
                Ranges = null;
                if (most <= perceived || Leash + 2 <= bodyOut)
                    Chasing = false;
            }

            var noticed = Hunts && bodyOut <= Leash && !Calmed && perceived <= (Ranges ?? default).For(playerRequest);
            Noticed = noticed;

            if (!Hunts && playerProx < FaceDistance)
            {
                Body.Request = Body.Idle;
                Body.Face(new Vector2(player.X - at.X, player.Z - at.Z));
            }

            if (!noticed && !Chasing)
            {
                if (!Body.Moving && !Body.Turning && !Body.Held && (short)Timer <= 0)
                {
                    if (GoesBack)
                        GoesBack = false;
                    else
                        Choose(random);
                    Resume();
                }
                return false;
            }

            Chasing = true;
            if (!Hunts)
                return false;
            Body.GoTo(new Vector2(player.X, player.Z), 2, walk: false);
            if (playerProx >= AmbushDistance)
                return false;
            var from = at with { Y = at.Y + 1 };
            var to = player with { Y = player.Y + 1 };
            if (MathF.Abs(from.Y - to.Y) >= Crowd.Height
                || SpherePhysics.Sweep(world, from, to, AmbushSweepRadius, skipSeeThrough: false, out _, out _))
                return false;
            Hunts = false;
            Body.Stop();
            return true;
        }
    }

    /// <summary>The old <c>NoticeRanges</c>.</summary>
    private readonly record struct Ranges(float Walking, float Sneak)
    {
        public float Running => Walking * 1.5f;
        public float Most => Walking * 2;
        public float Sneaking => Walking * 0.6f * Sneak;
        public float Other => Walking * 0.55f * Sneak;

        public float For(int request) => request switch
        {
            Body.Run => Running,
            Body.Walk => Walking,
            Body.Sneak => Sneaking,
            _ => Other,
        };
    }
}
