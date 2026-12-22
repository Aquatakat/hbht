using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The enhanced AI's minds (docs/systems/combat-minds.md) in made-up spots: a bare floor, whoever a test sets on it, and what they've been
/// seen to do. Enemies are slots from 4 up.
/// </summary>
public sealed class MindTests
{
    private static readonly WeaponStats Blade = new(RecordId.Parse("aidyn:weaponskill/0"), 4, 0, 0, RecordId.Parse("aidyn:request/12"));
    private static readonly WeaponStats Bow = Blade with { Range = 20 };
    private static readonly RecordId Star = RecordId.Parse("aidyn:school/1");

    private static readonly SpellMeans Bolt = new(new SpellChoice(SpellSourceKind.Known), "Bolt", SpellUse.Harm, Star, 0.8f, 14, 12, 0, 1, false, false, 0.03f, false);
    private static readonly SpellMeans Web = Bolt with { Choice = new(SpellSourceKind.Known, 1), Name = "Web", Use = SpellUse.Bind, Strength = 0 };
    private static readonly SpellMeans Fire = Bolt with { Choice = new(SpellSourceKind.Known, 2), Name = "Fire", Placed = true, Radius = 4, Targets = 8 };

    /// <summary>The levers these spots were made with, and no blur, so tuning the port's defaults doesn't move them.</summary>
    private static readonly MindRules Steady = new(Resolve: 0.2f, ResolvePerMorale: 0.05f, Exposure: 12, Unsteady: 1.5f, Crowd: 0.8f, Spent: 3, Recovery: 0.5f, Hurt: 1,
        FriendFelled: 0.15f, LeaderFelled: 0.35f, Craft: 1, Blur: 0);

    /// <summary>A bare floor: everyone's in sight but over <see cref="Hidden"/>.</summary>
    private sealed class Floor(Spotted s) : IMindGround
    {
        public Func<Vector2, int, bool> Hidden { get; init; } = (_, _) => false;

        public bool Sees(Vector2 from, int slot, bool cast) => !Hidden(from, slot);

        public bool SeenBy(int slot, Vector2 at) => !Hidden(at, slot);

        public bool Takes(SpellMeans spell, int slot) => spell.Use is SpellUse.Harm or SpellUse.Bind or SpellUse.Hinder == s.Others.Any(o => o.Slot == slot && o.Foe);

        public float Chance(Seen target, bool ranged, bool behind, float distance) => behind || target.Held ? 0.8f : 0.6f;

        public float Blow(bool ranged, bool behind) => s.Harm * (behind ? 1.5f : 1);

        public Lead Toward(int slot, float within)
        {
            var at = s.Others.First(o => o.Slot == slot).At;
            var way = Vector2.Distance(at, s.At) - within;
            var leg = Math.Min(way, s.Stride);
            return leg < 0.5f ? new Lead(null, 0, true) : new Lead(new Way([s.At, s.At + Vector2.Normalize(at - s.At) * leg], true), way - leg, true);
        }
    }

    /// <summary>One about to decide, and who's round it.</summary>
    private sealed record Spotted(int Intelligence, int Strength)
    {
        public Vector2 At { get; init; } = new(50, 50);
        public int Life { get; init; } = 60;
        public int Hp { get; init; } = 60;
        public int Morale { get; init; } = 9;
        public float Harm { get; init; } = 14;
        public float Stride { get; init; } = 8;
        public bool Engaged { get; init; }
        public WeaponStats? Weapon { get; init; } = Blade;
        public WeaponStats? Spare { get; init; }
        public IReadOnlyList<Seen> Others { get; init; } = [];
        public IReadOnlyList<SpellMeans> Spells { get; init; } = [];
        public Deeds Deeds { get; init; } = new();
        public Mind Mind { get; init; } = new();
        public MindRules Rules { get; init; } = Steady;
        public bool MayHold { get; init; } = true;
        public Func<Vector2, int, bool> Hidden { get; init; } = (_, _) => false;
        public int Turn { get; init; } = 1;

        public MindScene Scene()
        {
            var temper = Temper.Of(Intelligence, Strength, Life, Rules);
            var spots = new List<Spot> { new(-1, At, 0) };
            for (var x = -8; x <= 8; x++)
            {
                for (var z = -8; z <= 8; z++)
                {
                    var off = new Vector2(x, z);
                    if (!Engaged && off.Length() >= 1 && off.Length() <= Stride && Others.All(o => Vector2.Distance(o.At, At + off) > 1.5f))
                        spots.Add(new Spot(spots.Count, At + off, off.Length()));
                }
            }
            var self = new MindSelf(4, true, At, 0.75f, Life, Hp, 8, Engaged ? 1 : Stride, Engaged, Weapon is { Range: 0 }, Weapon is { Range: > 0 }, Weapon?.Range ?? 0,
                Spare is { Range: 0 } && Weapon is not { Range: 0 }, Spare is { Range: > 0 } && Weapon is not { Range: > 0 }, Spare?.Range ?? 0, Morale, Morale >= 12, false);
            return new MindScene(self, temper, Rules, Others, new Knowledge(Deeds, 4, temper, Mind.LastTurn), spots, Spells, new Floor(this) { Hidden = Hidden }, MayHold,
                new Lcg(1));
        }

        public Plan Decide() => Mind.Decide(Scene(), Turn).Chosen;

        /// <summary>Its resolve as it decides.</summary>
        public float Resolve()
        {
            Mind.Decide(Scene(), Turn);
            return Mind.Resolve;
        }
    }

    private static Seen Foe(int slot, float x, float z, float health = 1, bool held = false, bool engaged = false, WeaponStats? weapon = null) =>
        new(slot, $"foe {slot}", true, new Vector2(x, z), -Vector2.UnitY, 2.5f, 0.75f, health, held, engaged, 0, false, false, weapon ?? Blade);

    private static Seen Friend(int slot, float x, float z, bool leads = false) => Foe(slot, x, z) with { Name = $"friend {slot}", Foe = false, Leads = leads };

    /// <summary>A deed everyone was near enough to see.</summary>
    private static Deed Did(int actor, int target, int harm, DeedKind kind = DeedKind.Struck, float distance = 2, bool felled = false, bool leader = false, bool hostile = true,
        int near = -1, int turn = 1) =>
        new(turn, actor, target, kind, harm, harm / 60f, felled, leader, hostile, target >= 4, distance, false, kind == DeedKind.Cast ? Star : null, near);

    private static Deeds All(params Deed[] deeds)
    {
        var all = new Deeds();
        foreach (var d in deeds)
            all.Add(d);
        return all;
    }

    // ---- The kinds ----

    [Fact]
    public void TheBullGoesForWhoeverHurtItLastAndNeverMindsTheOdds()
    {
        // Strong and dull: whoever is nearest, or whoever stuck it, wherever the others are and however many.
        var bull = new Spotted(5, 28) { Morale = 10, Others = [Foe(0, 50, 46), Foe(1, 57, 55, health: 0.5f), Foe(2, 56, 56)] };
        Assert.Equal(PlanKind.Strike, bull.Decide().Kind);
        var stuck = bull with { Mind = new(), Deeds = All(Did(2, 4, 6)) };
        var plan = stuck.Decide();
        Assert.Equal((PlanKind.Strike, 2), (plan.Kind, plan.Target));
    }

    [Fact]
    public void TheDuellistComesFromBehindAndGoesForTheHealer()
    {
        // Strong and clever. The foes face away from +z.
        var captain = new Spotted(24, 28) { Morale = 11, MayHold = false, Others = [Foe(0, 50, 45), Foe(1, 53, 45)] };
        Assert.True(captain.Decide() is { Kind: PlanKind.Strike, Behind: true });
        var knows = captain with { Mind = new(), Others = [Foe(0, 47, 46), Foe(1, 53, 46)], Deeds = All(Did(1, 0, 0, DeedKind.Helped, hostile: false)) };
        Assert.Equal(1, knows.Decide().Target);
        var other = knows with { Mind = new(), Deeds = All(Did(0, 1, 0, DeedKind.Helped, hostile: false)) };
        Assert.Equal(0, other.Decide().Target);
    }

    [Fact]
    public void ThePestHangsBackAloneAndJoinsAFightItsFriendsHaveStarted()
    {
        var pest = new Spotted(5, 5) { Life = 20, Hp = 20, Morale = 5, Harm = 4, Others = [Foe(0, 50, 43), Foe(1, 52, 43)] };
        Assert.Equal(PlanKind.Hold, pest.Decide().Kind);
        // Two foes as far off and as whole, and it goes for the one with its hands full.
        var joins = pest with { Mind = new(), MayHold = false, Others = [Foe(0, 47, 45), Foe(1, 53, 45, engaged: true), Friend(5, 53, 43)] };
        Assert.Equal((PlanKind.Strike, 1), (joins.Decide().Kind, joins.Decide().Target));
    }

    [Fact]
    public void TheArcherKeepsItsDistanceAndWontShootIntoItsFriendsFight()
    {
        var archer = new Spotted(18, 12) { Weapon = Bow, Morale = 8, Others = [Foe(0, 50, 38), Friend(5, 60, 50)] };
        var shot = archer.Decide();
        Assert.Equal(PlanKind.Shoot, shot.Kind);
        Assert.True(Vector2.Distance(shot.Place.At, new(50, 38)) >= 9, $"shot from {shot.Place.At}");
        var melee = archer with { Mind = new(), Others = [Foe(0, 50, 38, engaged: true), Friend(5, 48, 38), Friend(6, 52, 38)] };
        Assert.Equal(HeldReason.Bides, melee.Decide().Reason);
    }

    [Fact]
    public void TheCleverCasterCatchesSeveralAndTheDullOneThrowsAtWhoeversNearest()
    {
        Seen[] foes = [Foe(0, 50, 42), Foe(1, 58, 36), Foe(2, 60, 37), Foe(3, 59, 38)];
        var clever = new Spotted(26, 8) { Weapon = null, Morale = 12, Others = foes, Spells = [Bolt, Fire with { Reach = 20 }] };
        var plan = clever.Decide();
        Assert.Equal((PlanKind.Cast, "Fire"), (plan.Kind, plan.Spell?.Name));
        Assert.All(foes[1..], f => Assert.True(Vector2.Distance(f.At, plan.Centre) <= 4.75f));
        var dull = new Spotted(8, 8) { Weapon = null, Morale = 12, Others = foes, Spells = [Bolt] };
        Assert.Equal((PlanKind.Cast, 0), (dull.Decide().Kind, dull.Decide().Target));
    }

    [Fact]
    public void ACasterDrawsBreathAfterAHarmfulSpell()
    {
        var caster = new Spotted(24, 10) { Weapon = null, Others = [Foe(0, 50, 40), Friend(5, 52, 50)], Spells = [Bolt] };
        Assert.Equal(PlanKind.Cast, caster.Decide().Kind);
        Assert.Equal(HeldReason.Bides, (caster with { Turn = 2 }).Decide().Reason);
    }

    // ---- What it knows ----

    [Fact]
    public void WhatItKnowsGoesByItsWits()
    {
        var deeds = All(Did(0, 5, 20, near: 0), Did(1, 5, 10), Did(2, 4, 5));
        Knowledge Of(int intelligence) => new(deeds, 4, Temper.Of(intelligence, 10, 60, Steady), -1);
        Assert.Equal([2], Of(5).Known.Select(d => d.Actor));
        Assert.Equal([1, 2], Of(14).Known.Select(d => d.Actor));
        Assert.Equal([0, 1, 2], Of(24).Known.Select(d => d.Actor));
    }

    [Fact]
    public void AReserveInAFallenOnesPlaceIsntTakenForIt()
    {
        var deeds = All(Did(0, 5, 20), Did(5, 0, 9));
        deeds.Taken(5);
        var knows = new Knowledge(deeds, 5, new Temper(0.5f, 0.5f), -1);
        Assert.Empty(knows.Known);
    }

    // ---- Causes a player can use ----

    /// <summary>One of middling wits and nerve, two friends by it and two foes a walk off.</summary>
    private static Spotted Middling => new(14, 20) { Morale = 10, Others = [Foe(0, 50, 42), Friend(5, 47, 51), Friend(6, 53, 51)] };

    [Fact]
    public void AHeavyBlowDrivesItBack()
    {
        var calm = Middling;
        Assert.Equal(PlanKind.Strike, calm.Decide().Kind);
        var hit = Middling with { Deeds = All(Did(0, 4, 30)) };
        Assert.Equal(HeldReason.Shaken, hit.Decide().Reason);
        Assert.True(hit.Mind.Resolve < calm.Mind.Resolve - 0.4f);
        // It comes to itself in a turn or two of peace.
        Assert.True((hit with { Turn = 2 }).Resolve() > calm.Mind.Resolve - 0.3f);
    }

    [Fact]
    public void FellingItsFriendTellsAndFellingTheLeaderTellsMore()
    {
        var calm = Middling.Resolve();
        var friend = (Middling with { Deeds = All(Did(0, 7, 30, felled: true)) }).Resolve();
        var far = (Middling with { Deeds = All(Did(0, 7, 30, felled: true, near: 0)) }).Resolve();
        var leader = Middling with { Deeds = All(Did(0, 7, 30, felled: true, leader: true, near: 0)) };
        Assert.Equal(calm, far, 3);
        Assert.InRange(calm - friend, 0.1f, 0.2f);
        Assert.InRange(calm - leader.Resolve(), 0.3f, 0.4f);
        Assert.Equal(HeldReason.Shaken, (leader with { Mind = new() }).Decide().Reason);
    }

    [Fact]
    public void WhatFellBeforeItJoinedIsNoNewsToAReserve()
    {
        var newcomer = Middling with { Deeds = All(Did(0, 7, 30, felled: true, leader: true)), Turn = 5 };
        newcomer.Mind.Joins(4);
        Assert.Equal(Middling.Resolve(), newcomer.Resolve(), 3);
    }

    [Fact]
    public void AGreatSpellAwesItOnce()
    {
        var calm = Middling.Resolve();
        var awed = Middling with { Deeds = All(Did(0, 5, 25, DeedKind.Cast, 9)) };
        Assert.InRange(calm - awed.Resolve(), 0.2f, 0.3f);
        awed.Deeds.Add(Did(0, 6, 25, DeedKind.Cast, 9, turn: 2));
        Assert.True((awed with { Turn = 2 }).Resolve() > calm - 0.2f);
    }

    [Fact]
    public void AFriendBesideItGivesItHeartAndTheFearlessNeverLoseIt()
    {
        var two = Middling.Resolve();
        var alone = Middling with { Mind = Middling.Mind };
        alone.Resolve();
        var left = alone with { Others = [alone.Others[0]], Turn = 2 };
        Assert.True(left.Resolve() < two - 0.15f);
        var dead = Middling with { Morale = 12 };
        Assert.True((dead with { Mind = new(), Deeds = All(Did(0, 4, 30), Did(0, 5, 30, felled: true)) }).Resolve() >= dead.Resolve() - 0.001f);
    }

    [Fact]
    public void OneBlowOfItsOwnThatLandsGivesHeart()
    {
        // The blow is done in the turn it decided on, and heartens it in the next.
        var lands = Middling with { Mind = new(), Deeds = new() };
        var before = lands.Resolve();
        lands.Deeds.Add(Did(4, 0, 10));
        Assert.True((lands with { Turn = 2 }).Resolve() > before + 0.03f);
    }

    // ---- Held turns, and the guards ----

    [Fact]
    public void ADullOneCantChooseBetweenTwoAndDoesntDitherTwice()
    {
        var torn = new Spotted(4, 20) { Others = [Foe(0, 42, 50), Foe(1, 58, 50)], };
        var plan = torn.Decide();
        Assert.Equal(HeldReason.Dithers, plan.Reason);
        Assert.Equal(3, plan.Looks.Count);
        Assert.NotEqual(HeldReason.Dithers, (torn with { Turn = 2 }).Decide().Reason);
    }

    [Fact]
    public void AThirdWaitsBehindTheTwoAlreadyAtSomeone()
    {
        var third = new Spotted(14, 14) { Others = [Foe(0, 50, 43, engaged: true), Friend(5, 48.2f, 43), Friend(6, 51.8f, 43)] };
        var plan = third.Decide();
        Assert.Equal(HeldReason.NoRoom, plan.Reason);
        Assert.True(Vector2.Distance(plan.Place.At, new(50, 43)) > 2.5f);
    }

    [Fact]
    public void OneAloneGoesBackToItsFriends()
    {
        var alone = new Spotted(14, 14) { Morale = 5, Others = [Foe(0, 50, 43), Foe(1, 53, 43), Friend(5, 50, 62)] };
        var plan = alone.Decide();
        Assert.Equal(HeldReason.Regroups, plan.Reason);
        Assert.True(plan.Place.At.Y > 52);
    }

    [Fact]
    public void AWaryOneStopsAtTheEdgeOfTheirReach()
    {
        var wary = new Spotted(20, 10) { Morale = 4, Others = [Foe(0, 50, 40), Foe(1, 53, 40), Friend(5, 52, 52)], Stride = 9 };
        var plan = wary.Decide();
        Assert.Equal(HeldReason.Wary, plan.Reason);
        Assert.True(Vector2.Distance(plan.Place.At, new(50, 40)) > 8);
    }

    [Fact]
    public void NobodyHoldsBackAtGripsOrPastTheTurnsAllowedOrWithoutLeave()
    {
        var shaken = Middling with { Morale = 0, Deeds = All(Did(0, 4, 40)) };
        Assert.Equal(PlanKind.Hold, shaken.Decide().Kind);
        shaken.Deeds.Add(Did(0, 4, 10, turn: 2));
        Assert.Equal(PlanKind.Hold, (shaken with { Turn = 2 }).Decide().Kind);
        shaken.Deeds.Add(Did(0, 4, 10, turn: 3));
        Assert.Equal(PlanKind.Strike, (shaken with { Turn = 3 }).Decide().Kind);
        Assert.Equal(PlanKind.Strike, (Middling with { Morale = 0, Deeds = All(Did(0, 4, 40)), MayHold = false }).Decide().Kind);
        // At grips it fights on however low its resolve, but for a heavy blow (below).
        var grips = Middling with { Morale = 0, Deeds = All(Did(0, 4, 6), Did(1, 4, 6), Did(2, 4, 6)), Engaged = true, Others = [Foe(0, 50, 48)] };
        Assert.Equal(PlanKind.Strike, grips.Decide().Kind);
    }

    /// <summary>One of middling wits and nerve at grips with one foe, two friends by it.</summary>
    private static Spotted AtGrips => Middling with { Engaged = true, Others = [Foe(0, 50, 48), Friend(5, 47, 51), Friend(6, 53, 51)] };

    [Fact]
    public void AHeavyBlowAtGripsMakesItReelOnceWhereItStands()
    {
        var hit = AtGrips with { Deeds = All(Did(0, 4, 27)) };
        var plan = hit.Decide();
        Assert.Equal((PlanKind.Hold, HeldReason.Reels, 0), (plan.Kind, plan.Reason, plan.Target));
        Assert.Equal(hit.At, plan.Place.At);
        Assert.Equal([new(50, 48)], plan.Looks);
        // Never two turns running, however hard it's hit.
        hit.Deeds.Add(Did(0, 4, 27, turn: 2));
        Assert.Equal(PlanKind.Strike, (hit with { Turn = 2 }).Decide().Kind);
        // As much in small blows doesn't do it.
        var worn = AtGrips with { Deeds = All(Did(0, 4, 9), Did(1, 4, 9), Did(2, 4, 9)) };
        Assert.Equal(PlanKind.Strike, worn.Decide().Kind);
    }

    [Fact]
    public void TheStrongAndTheFearlessFightOnThroughWhatStaggersAnother()
    {
        var hit = AtGrips with { Deeds = All(Did(0, 4, 27)) };
        Assert.Equal(PlanKind.Strike, (hit with { Mind = new(), Strength = 45 }).Decide().Kind);
        Assert.Equal(PlanKind.Strike, (hit with { Mind = new(), Morale = 12 }).Decide().Kind);
        Assert.Equal(HeldReason.Reels, (hit with { Mind = new(), Strength = 5 }).Decide().Reason);
    }

    [Fact]
    public void ItsLeadersFallStaggersOneAtGripsAndABlowEvenTheLastOfItsSide()
    {
        var bereft = AtGrips with { Strength = 10, Deeds = All(Did(1, 7, 30, felled: true, leader: true, near: 0)) };
        bereft = bereft with { Others = [.. bereft.Others, Foe(1, 60, 50)] };
        var plan = bereft.Decide();
        Assert.Equal((HeldReason.Reels, 1), (plan.Reason, plan.Target));
        // Not all of a side at once, but a blow staggers whomever it's dealt.
        Assert.Equal(PlanKind.Strike, (bereft with { Mind = new(), MayHold = false }).Decide().Kind);
        var last = AtGrips with { MayHold = false, Deeds = All(Did(0, 4, 27)) };
        Assert.Equal(HeldReason.Reels, last.Decide().Reason);
    }

    [Fact]
    public void OneAtGripsWithNobodyItCanGetAtSaysItWaits()
    {
        var blocked = AtGrips with { Hidden = (_, _) => true };
        var plan = blocked.Decide();
        Assert.Equal((PlanKind.Nothing, HeldReason.NoRoom), (plan.Kind, plan.Reason));
    }

    [Fact]
    public void OneShotFromAfarTakesCoverOrGoesForTheArcher()
    {
        var shot = Middling with { Morale = 0, Others = [Foe(0, 50, 30, weapon: Bow), Foe(1, 54, 42), Friend(5, 47, 51)], Deeds = All(Did(0, 4, 20, DeedKind.Shot, 20)) };
        var open = shot.Decide();
        Assert.NotEqual(PlanKind.Hold, open.Kind);
        // A wall east of x = 52 hides whoever's behind it.
        var walled = shot with { Mind = new(), Hidden = (at, slot) => slot == 0 && at.X > 52 };
        var cover = walled.Decide();
        Assert.Equal(HeldReason.Shaken, cover.Reason);
        Assert.True(cover.Place.At.X > 52);
    }
}
