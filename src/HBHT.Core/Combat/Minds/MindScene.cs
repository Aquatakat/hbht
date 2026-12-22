using System.Numerics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>
/// What anyone can see of a combatant (docs/systems/combat-minds.md#what-it-knows): all a mind is ever given of someone else. It holds no
/// combatant and no sheet, so nothing of a party member's spells, numbers or potions can reach the scoring but by
/// <see cref="Knowledge"/>. Places are the arena chunk's, across the ground.
/// </summary>
/// <param name="Name">For the telling alone (<see cref="Thought"/>).</param>
/// <param name="Foe">Whether it's on the other side from whoever looks.</param>
/// <param name="Reach">How far apart, centre to centre, the two could strike each other.</param>
/// <param name="Health">How much of its life it looks to have left, to an eighth, as its bar shows.</param>
/// <param name="Held">It can't act: bound by a spell, or spent.</param>
/// <param name="Engaged">Someone is at it, or it at someone.</param>
/// <param name="Leads">It leads the looker's own side.</param>
/// <param name="Weapon">What's in its hand.</param>
public sealed record Seen(int Slot, string Name, bool Foe, Vector2 At, Vector2 Facing, float Reach, float Size, float Health, bool Held, bool Engaged,
    int Moves, bool Moved, bool Leads, WeaponStats? Weapon);

/// <summary>What a combatant knows of itself: its own sheet's, which is no secret from it.</summary>
/// <param name="Side">Which side it's on (<see cref="Combatant.Hostile"/>).</param>
/// <param name="Life">Its hit points when whole.</param>
/// <param name="Stride">How far it can go this turn: 1 while someone is at it.</param>
/// <param name="Strikes">Its weapon in hand strikes in reach.</param>
/// <param name="Shoots">Its weapon in hand shoots, out to <paramref name="Range"/>.</param>
/// <param name="SpareStrikes">Its spare weapon strikes where the one in hand doesn't.</param>
/// <param name="SpareShoots">Its spare shoots where the one in hand doesn't.</param>
/// <param name="Boss">Someone the game names among its bosses.</param>
public sealed record MindSelf(int Slot, bool Side, Vector2 At, float Size, int Life, int Hp, int Level, float Stride, bool Engaged, bool Strikes, bool Shoots, int Range,
    bool SpareStrikes, bool SpareShoots, int SpareRange, int Morale, bool Fearless, bool Boss);

/// <summary>Somewhere it can get to this turn.</summary>
/// <param name="Way">Which of the reachable places it is (<see cref="Reachable"/>), or −1 for where it stands.</param>
/// <param name="Walk">How far the way there costs it.</param>
public readonly record struct Spot(int Way, Vector2 At, float Walk);

/// <summary>What a spell of its own is good for, as a mind weighs it.</summary>
public enum SpellUse
{
    /// <summary>It hurts, by <see cref="SpellMeans.Strength"/> hit points a target.</summary>
    Harm,

    /// <summary>It holds someone still.</summary>
    Bind,

    /// <summary>It weakens or slows a foe.</summary>
    Hinder,

    /// <summary>It protects its own side.</summary>
    Shield,

    /// <summary>It wards its own side against a school, which is worth something once a foe has cast from it.</summary>
    Ward,

    /// <summary>It lets its own side go farther or fight better.</summary>
    Rouse,

    /// <summary>It heals its own side over time.</summary>
    Mend,

    /// <summary>It lifts a school's spells, worth something while its own side is under one.</summary>
    Lift,

    /// <summary>It changes the light, worth something while the light is against it.</summary>
    Light,
}

/// <summary>A spell it can cast now.</summary>
/// <param name="Choice">Which of its spells.</param>
/// <param name="Chance">How likely the cast is to come off.</param>
/// <param name="Strength">A <see cref="SpellUse.Harm"/>'s hit points a target, by its own dice.</param>
/// <param name="Reach">How far it reaches, or for a placed one how far its centre may be.</param>
/// <param name="Radius">A placed one's radius.</param>
/// <param name="Targets">How many it takes.</param>
/// <param name="Cost">The hit points it costs, as a share of its life.</param>
/// <param name="Needed">Whether its own side is under what it lifts, or the light is against it.</param>
public sealed record SpellMeans(SpellChoice Choice, string Name, SpellUse Use, RecordId School, float Chance, float Strength, float Reach, float Radius, int Targets,
    bool Placed, bool SelfOnly, float Cost, bool Needed);

/// <summary>How far a turn's walk toward someone gets.</summary>
/// <param name="Leg">The walk, or null where it can't set off.</param>
/// <param name="Left">How much farther it is after it.</param>
/// <param name="Arrives">Whether there's any way to within reach of them at all.</param>
public sealed record Lead(Way? Leg, float Left, bool Arrives);

/// <summary>What a mind may ask of the ground and of its own hand, answered from the arena, its own sheet and what's in plain sight.</summary>
public interface IMindGround
{
    /// <summary>Whether it would have a clear line from a place to someone, for its weapon or, for <paramref name="cast"/>, a spell.</summary>
    bool Sees(Vector2 from, int slot, bool cast);

    /// <summary>Whether a place would be in someone's sight.</summary>
    bool SeenBy(int slot, Vector2 at);

    /// <summary>Whether a spell may be cast at someone at all, wherever they stand.</summary>
    bool Takes(SpellMeans spell, int slot);

    /// <summary>Its own chance to hit someone no quicker nor better shielded than itself.</summary>
    float Chance(Seen target, bool ranged, bool behind, float distance);

    /// <summary>The hit points a blow of its own takes from someone armoured as itself.</summary>
    float Blow(bool ranged, bool behind);

    /// <summary>This turn's walk toward coming within <paramref name="within"/> of someone.</summary>
    Lead Toward(int slot, float within);
}

/// <summary>All that a mind decides by: itself, whom it sees, what it knows, where it can go.</summary>
/// <param name="Places">Where it can get to, the first where it stands.</param>
/// <param name="MayHold">Whether its side can spare its turn (docs/systems/combat-minds.md#the-guards).</param>
/// <param name="Chance">The mind's own stream, for the blur of a dull judgement.</param>
public sealed record MindScene(MindSelf Self, Temper Temper, MindRules Rules, IReadOnlyList<Seen> Others, Knowledge Knows, IReadOnlyList<Spot> Places,
    IReadOnlyList<SpellMeans> Spells, IMindGround Ground, bool MayHold, IRandom Chance);

/// <summary>What someone is like, from its own sheet (docs/systems/combat-minds.md#temper), each from 0 to 1.</summary>
/// <param name="Wits">From its Intelligence: how much it notices, foresees and learns.</param>
/// <param name="Might">From its Strength and its hit points: how much it trusts to them.</param>
public sealed record Temper(float Wits, float Might)
{
    /// <summary>Whether it only knows what has happened to itself, and thinks no further than who's in front of it.</summary>
    public bool Dull => Wits < 0.3f;

    /// <summary>Whether it knows what all its side has seen, and draws conclusions.</summary>
    public bool Clever => Wits >= 0.65f;

    public static Temper Of(int intelligence, int strength, int life, MindRules rules) => new(
        Math.Clamp((float)(intelligence - rules.Dull) / (rules.Clever - rules.Dull), 0, 1),
        Math.Clamp(strength / 60f + life / 200f, 0, 1));
}
