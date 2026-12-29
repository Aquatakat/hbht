using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Where the game's people hold things (docs/formats/actors.md#hands), over NA 1.0's import.</summary>
public sealed class HandTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    private PluginSet Set => fixture.Data.Set;

    public void Dispose() => _temp.Dispose();

    private static RecordId ActorId(int number) => RecordId.Hex(RecordTypes.Actor, number);

    private static SceneJoints Joints(PluginSet set, RecordId actor) => SceneJoints.For(set, set.Get<ActorRecord>(actor).Scene)!;

    private SceneHands Hands(int actor) => Joints(Set, ActorId(actor)).Hands;

    /// <summary>Everyone with arms whose model marks no hand, with the transforms that are theirs, each looked at with a sword in it.</summary>
    [Theory]
    [InlineData(0x2729, 21, 20)] // Bowden
    [InlineData(0x2772, 12, 14)] // Townswomen
    [InlineData(0x2787, 12, 14)]
    [InlineData(0x27B0, 17, 18)] // Townsmen
    [InlineData(0x27C4, 17, 18)]
    [InlineData(0x27E6, 17, 18)]
    [InlineData(0x2808, 16, null)] // Cradawgh, whose left is one with the forearm
    [InlineData(0x2831, 20, 19)] // Damek
    [InlineData(0x284E, 11, 12)] // Darmath
    [InlineData(0x2859, 23, 22)] // Devlin
    [InlineData(0x28DC, 23, 22)] // Dryads
    [InlineData(0x28E9, 21, 20)]
    [InlineData(0x296D, 15, 14)] // Fyrsil
    [InlineData(0x2978, 17, 18)] // Gabrion
    [InlineData(0x29A8, 22, 21)] // Gechina
    [InlineData(0x2A43, 22, 23)] // Gotzone
    [InlineData(0x2AB9, 26, 25)] // Jundar
    [InlineData(0x2AD3, 22, 21)]
    [InlineData(0x2AEC, 22, 21)]
    [InlineData(0x2B41, 15, 13)] // Mago
    [InlineData(0x2B75, 32, 30)] // The Marquis
    [InlineData(0x2CA3, 22, 21)] // Mirari
    [InlineData(0x2CC0, 19, 18)]
    [InlineData(0x2D03, 23, 22)] // Zaratas
    [InlineData(0x2D27, 20, 19)] // Zurene
    [InlineData(0x2F8D, 21, 20)] // Earth elemental
    [InlineData(0x3009, 21, 22)] // Stone golem
    [InlineData(0x3224, 20, 19)] // Minotaur
    [InlineData(0x33AD, 18, 19)] // Troll
    public void AHandIsFoundWhereNoneIsMarked(int actor, int right, int? left)
    {
        var hands = Hands(actor);
        Assert.Null(hands.Marked(SceneHands.Right));
        Assert.Equal(right, hands.Found(SceneHands.Right)?.Transform);
        Assert.Equal(left, hands.Found(SceneHands.Left)?.Transform);
    }

    /// <summary>On every person whose hand the original marks, the mark is on a hand that would have been found, or on what's in it.</summary>
    [Fact]
    public void WhatIsFoundIsWhatTheOriginalMarks()
    {
        // The town guards, the companions and everyone else of the people's models, which are together in the archive (0x25C8 to 0x2D27).
        var people = Set.All<DbRecord>(RecordTypes.Entity).Select(e => e.Body?.Actor).OfType<RecordId>().Distinct().Where(a => a.HexValue is >= 0x25C8 and <= 0x2D27).ToList();
        var marked = 0;
        foreach (var actor in people)
        {
            var joints = Joints(Set, actor);
            if (joints.Hands.Marked(SceneHands.Right) is not { } mark)
                continue;
            marked++;
            var found = new[] { joints.Hands.Found(SceneHands.Right), joints.Hands.Found(SceneHands.Left) }.OfType<HandPlace>().Select(h => h.Transform).ToList();
            Assert.True(found.Contains(mark.Transform) || joints.All[mark.Transform].Parent is { } parent && found.Contains(parent), $"{actor}'s is on {mark.Transform}, and {string.Join(" and ", found)} were found.");
        }
        Assert.Equal(30, marked);
    }

    [Theory]
    [InlineData(0x3148)] // Cow
    [InlineData(0x3402)] // Wolf
    [InlineData(0x2EF2)] // Chicken
    [InlineData(0x32CC)] // Giant rat
    public void ABeastHasNone(int actor)
    {
        Assert.Null(Hands(actor).Found(SceneHands.Right));
        Assert.Null(Hands(actor).Found(SceneHands.Left));
    }

    /// <summary>Nothing of the base game's shows that 1.0 doesn't: every hold in its scripts is of someone with the mark, and nothing in it hangs or says its hands, or has an errand.</summary>
    [Fact]
    public void NothingOfTheBaseGamesChanges()
    {
        var holds = Set.All<ScriptRecord>(RecordTypes.Script).SelectMany(s => s.Nodes).SelectMany(n => n.Ops).OfType<ScriptOp.ActorHold>().ToList();
        Assert.NotEmpty(holds);
        Assert.All(holds, h => Assert.NotNull(Joints(Set, Set.Get<DbRecord>(h.Entity).Body!.Actor).Hands.Marked(SceneHands.Right)));
        Assert.DoesNotContain(Set.All<ItemRecord>(RecordTypes.Item), i => i.Hangs);
        foreach (var actor in Set.All<ActorRecord>(RecordTypes.Actor))
        {
            Assert.Null(actor.Hands);
            if (SceneJoints.For(Set, actor.Scene) is not { } joints)
                continue;
            // A battle's, and anyone's with a mark, are where the scene has them.
            foreach (var hand in new[] { SceneHands.Right, SceneHands.Left })
            {
                Assert.Null(SceneHands.For(actor, joints, hand, finds: false));
                Assert.True(joints.Hands.Marked(hand) is null || SceneHands.For(actor, joints, hand) is null);
            }
        }
    }

    /// <summary>In a battle, a mod's own townsman shows the sword he fights with. Zaratas, let fight by a mod, doesn't, till it says which his hand is, and neither of the party's hands is found: with a bow Brenna shows her arrow alone, as in 1.0.</summary>
    [Fact]
    public void AModsOwnFighterShowsItsWeapon()
    {
        var man = Set.GetJson(RecordId.Parse("aidyn:entity/0x023C"))!.DeepClone();
        man["id"] = "town:entity/man";
        man["combat"]!["bystander"] = false;
        man["body"]!["actor"] = "aidyn:actor/0x27B0";
        var town = _temp.Add("town", ["aidyn"], ("man.json", man.ToJsonString()), ("zaratas.json", """{ "patch": "aidyn:entity/0x023C", "combat": { "bystander": false } }"""));
        var said = _temp.Add("said", ["aidyn"], ("hand.json", """{ "patch": "aidyn:actor/0x2D03", "hands": { "right": { "turn": [0, 0, 90] } } }"""));
        var set = PluginSet.Load([fixture.Data.Dir, town]);

        var mans = Fighter(set, "town:entity/man");
        Assert.Equal(17, mans.Held[Combatant.HandSlot]!.Value.Place!.Value.Transform);
        // At his side, as he stands, and not at his middle.
        var hand = mans.HandAt!.Value.Translation - mans.Body.Sphere.Position;
        Assert.InRange(new Vector2(hand.X, hand.Z).Length(), 0.2f, 0.7f);

        var zaratas = Fighter(set, "aidyn:entity/0x023C");
        Assert.NotNull(zaratas.Held[Combatant.HandSlot]);
        Assert.Null(zaratas.Held[Combatant.HandSlot]!.Value.Place);
        Assert.Null(zaratas.HandAt);
        Assert.All(TestBattles.Plain(set).Battle.Combatants, c => Assert.Equal((null, null), c.Places));
        Assert.Equal(23, Fighter(PluginSet.Load([fixture.Data.Dir, town, said]), "aidyn:entity/0x023C").Held[Combatant.HandSlot]!.Value.Place!.Value.Transform);
    }

    private static Combatant Fighter(PluginSet set, string entity) => TestBattles.Plain(set, enemies: [new PartyEnemy(RecordId.Parse(entity), 1, 1)]).Battle.Combatants.Single(c => c.Hostile);

    /// <summary>What an actor's record says goes before what its model does, field by field.</summary>
    [Fact]
    public void AnActorsRecordSaysWhereItsHandsAre()
    {
        var blue = Set.Get<ActorRecord>(ActorId(0x279C));
        var joints = Joints(Set, blue.Id);
        var mark = joints.Hands.Marked(SceneHands.Right)!.Value;
        Assert.Null(SceneHands.For(blue, joints, SceneHands.Right));

        var nudged = Said(new ActorHand(Offset: new Vector3(0, 0.1f, 0)));
        Assert.Equal((mark.Transform, mark.Rotation), (nudged.Transform, nudged.Rotation));
        Assert.Equal(0.1f, Vector3.Distance(mark.Position, nudged.Position), 1e-4f);
        Assert.Equal(1, Vector3.Dot(Vector3.Normalize(nudged.Position - mark.Position), Vector3.Transform(Vector3.UnitY, mark.Rotation)), 1e-4f);

        // Turned about its front by a quarter, its up is where its side was, the other way.
        var turned = Said(new ActorHand(Turn: new Vector3(0, 0, 90)));
        Assert.Equal(1, Vector3.Dot(Vector3.Transform(Vector3.UnitY, turned.Rotation), -Vector3.Transform(Vector3.UnitX, mark.Rotation)), 1e-4f);

        // The other hand, by its name, as she'd have it if it weren't marked.
        Assert.Equal(joints.Hands.Found(SceneHands.Right), Said(new ActorHand("transform 12")));

        HandPlace Said(ActorHand hand) => SceneHands.For(blue with { Hands = new ActorHands(hand) }, joints, SceneHands.Right)!.Value;
    }

    [Fact]
    public void AJointTheModelHasntGotIsRefusedWithThoseItHas()
    {
        var mod = _temp.Add("wrong", ["aidyn"], ("hands.json", """
            [ { "patch": "aidyn:actor/0x27B0", "hands": { "right": { "joint": "hand.R" } } },
              { "patch": "aidyn:actor/0x3148", "hands": { "left": { "offset": [0, 0.1, 0] } } } ]
            """));
        var says = PluginSet.LoadWithProblems([fixture.Data.Dir, mod]).ValidateHeld(unread: false).Describe();
        Assert.Contains("The model has no part called hand.R. aidyn:scene/0x279F's are transform 3, transform 4", says, StringComparison.Ordinal);
        Assert.Contains("This model's left hand can't be told", says, StringComparison.Ordinal);
    }

    /// <summary>A person walking has what's found at their side the whole way, and the core's place for it is on their hand.</summary>
    [Fact]
    public void ItGoesWithTheHandAsTheyWalk()
    {
        var actor = Set.Get<ActorRecord>(ActorId(0x27B0));
        var place = SceneHands.For(actor, Joints(Set, actor.Id), SceneHands.Right)!.Value;
        var motion = ActorMotion.AsDrawn(Set, actor, new Lcg(0))!;
        var ahead = new List<float>();
        for (var i = 0; i < 120; i++)
        {
            motion.Tick(2);
            var at = motion.At(place)!.Value.Translation;
            Assert.InRange(at.X, -0.6f, 0);
            Assert.InRange(at.Y, 0.6f, 1.2f);
            ahead.Add(at.Z);
        }
        // Back and forth with the arm.
        Assert.True(ahead.Max() - ahead.Min() > 0.4f);
    }

    /// <summary>How each of the game's things is held (docs/formats/actors.md#grips), by what it is and how its model lies about the hand, with nothing said of any.</summary>
    [Theory]
    [InlineData(0x0725, "hilt")] // Broadsword
    [InlineData(0x0721, "haft")] // Staff
    [InlineData(0x0720, "haft")] // Spear
    [InlineData(0x0726, "dagger")] // Dagger
    [InlineData(0x0718, "bow")] // Great Bow
    [InlineData(0x0612, "shield")] // Small Shield
    public void AnItemIsHeldByWhatItIs(int item, string grip) => Assert.Equal(grip, Grips.For(Set, Set.Get<ItemRecord>(RecordId.Hex(RecordTypes.Item, item)).Model!.Value).Key);

    /// <summary>None of the game's own models has fingers, so whatever they hold, their hands are as they were.</summary>
    [Fact]
    public void NoneOfTheGamesOwnHasFingers() => Assert.All(Set.All<ActorRecord>(RecordTypes.Actor), a => Assert.Null(ActorGrips.For(Set, a)));
}
