using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins;

namespace HBHT.Core.Ui;

/// <summary>What a portrait's entry is (<c>CombatGui.Portraits</c>' <c>+0x0B</c>).</summary>
public enum PortraitState : byte
{
    /// <summary>Not in play yet: a reserve, or a combatant before its body is made.</summary>
    Waiting,

    /// <summary>Out of the fight: a party member dead, an enemy swapped out of its slot, or a reserve that fled as it came.</summary>
    Gone,

    /// <summary>A party member in play.</summary>
    Party,

    /// <summary>An enemy in play.</summary>
    Enemy,

    /// <summary>An enemy dead or fled, under its skull until a reserve takes its slot.</summary>
    Fallen,

    /// <summary>A spare with no one in it yet, for whoever is in neither list (a summons, Sholeh fighting with the party).</summary>
    Placeholder,
}

/// <summary>
/// A place of a side's a portrait can have (<c>CombatGui.Bars</c>, in their order): the party's, one a member and then the two spares, or
/// the enemies', one for each of their list, the first <see cref="Battle.OnField"/> for those on the field and the rest for the reserves.
/// </summary>
/// <param name="Party">Whether it's on the party's side.</param>
/// <param name="Index">Which of the side's it is, from 0.</param>
public readonly record struct CombatPlace(bool Party, int Index)
{
    /// <summary>Whether it's one of the reserves' places.</summary>
    public bool Reserve => !Party && Index >= Battle.OnField;
}

/// <summary>A place a portrait took, and when, by the battle screen's ticks (<see cref="CombatGui.Ticks"/>).</summary>
public readonly record struct PortraitMove(CombatPlace Place, int At);

/// <summary>A combatant's hit points, and the most it can have.</summary>
public readonly record struct CombatHealth(int Now, int Most);

/// <summary>
/// A portrait's entry (<c>CombatGui.Portraits</c>, 0x18 bytes each): whose it is, which combatant's slot it follows, how that one
/// stands, and the places it has had since when. Where on the screen that puts it, and how it looks there, are the battle's menu's
/// (<see cref="Menus.BattleModel"/>).
/// </summary>
/// <param name="Index">Which of the battle's portraits it is, the same on every tick: what tells a slot's fallen portrait from its present occupant's.</param>
/// <param name="Entity">Whose portrait it is, or none for a placeholder not used yet (<c>+0x08</c>).</param>
/// <param name="Party">Which side it was made for (<c>+0x0C</c>): the party's members and the placeholders, else the enemy list's.</param>
public readonly record struct CombatPortrait(int Index, RecordId? Entity, bool Party, PortraitState State)
{
    /// <summary>Whether it was made as a placeholder.</summary>
    public bool Spare { get; init; }

    /// <summary>The combatant's slot it follows, once in play (<c>+0x0A</c>). A fallen or fled portrait keeps it, so a slot a reserve has taken has two.</summary>
    public int? Slot { get; init; }

    /// <summary>The places it has had, the one it has now last; none before it's given one.</summary>
    public IReadOnlyList<PortraitMove> Moves { get; init; } = [];

    /// <summary>When its combatant died or left (<see cref="CombatGui.Ticks"/>), or null.</summary>
    public int? DownAt { get; init; }

    /// <summary>Whether it left by fleeing, rather than died (<c>+0x14</c>).</summary>
    public bool Fled { get; init; }

    /// <summary>Whether the AI has it fleeing, still in play.</summary>
    public bool Fleeing { get; init; }

    /// <summary>
    /// What the target sets say of it while it's in play. A set's selected is there only for a candidate, while a target is chosen from that
    /// set: A's as an attack or a flask is aimed (states 9 and 18), B's as a spell or its area is (10 and 11).
    /// </summary>
    public TargetMarks Marks { get; init; }

    /// <summary>Its combatant's hit points, or null out of play.</summary>
    public CombatHealth? Health { get; init; }

    /// <summary>The spells and potions working on it while it's in play.</summary>
    public IReadOnlyList<RecordId> Effects { get; init; } = [];

    /// <summary>Whether Sense Aura has told the player its hit points (<see cref="CombatGui.Reveal"/>).</summary>
    public bool Known { get; init; }

    /// <summary>Whether its combatant is in play (not waiting, fallen, fled or gone), the one portrait of its slot that is.</summary>
    public bool InPlay => State is PortraitState.Party or PortraitState.Enemy;

    /// <summary>The place it has, or null before it's given one.</summary>
    public CombatPlace? Place => Moves.Count > 0 ? Moves[^1].Place : null;

    /// <summary>A <see cref="DownAt"/> for one that went down so long ago that nothing still marks it.</summary>
    public const int LongAgo = -1_000_000;
}

/// <summary>How many places each side has: the party's, the spares under it that are taken, and the enemies'.</summary>
public readonly record struct CombatPlaces(int Party, int Spares, int Enemies);

/// <summary>
/// What the battle screen says (<c>combatgui.cpp</c>, <c>0x80085A80</c>–<c>0x80087C60</c> in 1.0): whose portrait has which place, how each
/// one stands, whose line the log box has, and who's on the radar. The battle holds it (<see cref="Battle.Gui"/>), tells it who joins
/// and leaves and steps it each tick; a battle's recording keeps <see cref="Snapshot"/>. It knows no pixel, colour or ease: what's drawn of
/// it is a menu's (<see cref="Menus.BattleModel"/>). See docs/systems/ui.md's battle screen.
/// </summary>
/// <remarks>
/// C-left toggles a flag in the original (<c>CombatGui.Shown</c>, <c>0x800E3140</c>) that nothing reads, so it hides
/// nothing, and the port has no flag.
/// </remarks>
public sealed class CombatGui
{
    /// <summary>The spare places under the party's.</summary>
    public const int Spares = 2;

    private readonly CombatPortrait[] _portraits;
    private readonly int _party, _enemies;

    // The places taken. One is never given back, so the first free is the next of its side's.
    private int _partyTaken, _sparesTaken, _enemiesTaken;

    private CombatPortrait[]? _kept;

    /// <summary>The portraits' entries, in the original's order: the party's members, the two placeholders, then the enemy list.</summary>
    public IReadOnlyList<CombatPortrait> Portraits => _portraits;

    /// <summary>How many places each side has now.</summary>
    public CombatPlaces Places => new(_party, _sparesTaken, _enemies);

    /// <summary>How many times it has been stepped, the clock its moments are by.</summary>
    public int Ticks { get; private set; }

    /// <summary>The entity the log box's portrait is for (<c>0x800E3164</c>), the current combatant's.</summary>
    public RecordId? LogPortrait { get; private set; }

    /// <summary>
    /// The screen for a battle with <paramref name="party"/>'s members and <paramref name="enemies"/> (<c>CombatGui.Create</c>,
    /// <c>0x80085B80</c>): an entry for each member, two placeholders and an entry for each of the list, reserves too, all
    /// waiting; and a place (<c>CreateBars</c>, <c>0x800864F4</c>) for each member, two spares under them, and one for each of the list.
    /// </summary>
    public CombatGui(IReadOnlyList<RecordId> party, IReadOnlyList<RecordId> enemies)
    {
        (_party, _enemies) = (party.Count, enemies.Count);
        _portraits = new CombatPortrait[_party + Spares + _enemies];
        for (var i = 0; i < _portraits.Length; i++)
        {
            _portraits[i] = i < _party ? new CombatPortrait(i, party[i], true, PortraitState.Waiting)
                : i < _party + Spares ? new CombatPortrait(i, null, true, PortraitState.Placeholder) { Spare = true }
                : new CombatPortrait(i, enemies[i - _party - Spares], false, PortraitState.Waiting);
        }
    }

    /// <summary>
    /// The screen for <paramref name="battle"/>: its party's members (or, with no game, its party's combatants), its enemy
    /// list, and every combatant's portrait given its place in slot order, as each one's body is made
    /// (<c>Combat.CreateBody</c>, <c>0x8005C474</c>).
    /// </summary>
    public static CombatGui For(Battle battle)
    {
        var party = battle.Game is { } game
            ? game.Party.Slots.OfType<Characters.Character>().Select(m => m.Entity).ToList()
            : battle.Combatants.Where(c => c.Slot < battle.PartySize).Select(c => c.Entity).ToList();
        var gui = new CombatGui(party, battle.Enemies);
        foreach (var combatant in battle.Combatants)
            gui.Assign(combatant.Entity, combatant.Slot, enemy: combatant.Slot >= battle.PartySize);
        return gui;
    }

    /// <summary>
    /// A combatant's body is made, or a reserve joins (<c>CombatGui.AssignPortrait</c>, <c>0x80085FC8</c>): the first
    /// waiting entry of its entity takes its slot and the first free place of its side. With none free, a
    /// joining enemy swaps places with the first dead or fled one, which goes out of the fight into the joiner's.
    /// An entity in neither list takes a placeholder and the first spare place under the party.
    /// </summary>
    public void Assign(RecordId entity, int slot, bool enemy)
    {
        var state = enemy ? PortraitState.Enemy : PortraitState.Party;
        if (Find(p => p.State == PortraitState.Waiting && p.Entity == entity) is >= 0 and var i)
        {
            _portraits[i] = _portraits[i] with { State = state, Slot = slot };
            if (TakeFree(enemy) is { } free)
            {
                Put(i, free);
            }
            else if (enemy && Find(p => p.State == PortraitState.Fallen) is >= 0 and var fallen && _portraits[fallen].Place is { } theirs)
            {
                _portraits[fallen] = _portraits[fallen] with { State = PortraitState.Gone };
                if (_portraits[i].Place is { } mine)
                    Put(fallen, mine);
                Put(i, theirs);
            }
            return;
        }
        if (Find(p => p.State == PortraitState.Placeholder) is >= 0 and var spare)
        {
            _portraits[spare] = _portraits[spare] with { Entity = entity, Slot = slot, State = state };
            if (_sparesTaken < Spares)
                Put(spare, new CombatPlace(true, _party + _sparesTaken++));
        }
    }

    private int Find(Predicate<CombatPortrait> of) => Array.FindIndex(_portraits, of);

    /// <summary>The first free place of a side, taken (<c>CombatGui.FindFreeBar</c>, <c>0x80086984</c>), or null.</summary>
    private CombatPlace? TakeFree(bool enemy) =>
        enemy ? _enemiesTaken < _enemies ? new CombatPlace(false, _enemiesTaken++) : null
        : _partyTaken < _party ? new CombatPlace(true, _partyTaken++) : null;

    /// <summary>Gives a portrait a place, from now (<c>CombatGui.PlaceInBar</c>, <c>0x800869F4</c>).</summary>
    private void Put(int i, CombatPlace place) => _portraits[i] = _portraits[i] with { Moves = [.. _portraits[i].Moves, new PortraitMove(place, Ticks)] };

    /// <summary>
    /// A combatant's body has gone, dead (<c>CombatGui.MarkDead</c>, <c>0x80086208</c>, as <c>Combat.FreeBody</c> frees
    /// it) or fled (<c>MarkFled</c>, <c>0x80086230</c>, as <c>Combatant.Leave</c> ends its flight): its portrait is down from now, and
    /// stays in its place; an enemy's is fallen, and a party member's is gone.
    /// </summary>
    public void MarkGone(int slot, bool fled = false)
    {
        // CombatGui.MarkGone, 0x80086258.
        if (Find(p => p.Slot == slot && p.InPlay) is not (>= 0 and var i))
            return;
        var enemy = _portraits[i].State == PortraitState.Enemy;
        _portraits[i] = _portraits[i] with { State = enemy ? PortraitState.Fallen : PortraitState.Gone, Fled = enemy && fled, DownAt = Ticks, Health = null };
    }

    /// <summary>
    /// A reserve fled as it came (<c>CombatGui.MarkReserveFled</c>, <c>0x80086338</c>): it's down, and out of the fight, in the
    /// reserves' place it had.
    /// </summary>
    public void MarkReserveFled(RecordId entity)
    {
        if (Find(p => p.State == PortraitState.Waiting && p.Entity == entity) is >= 0 and var i)
            _portraits[i] = _portraits[i] with { State = PortraitState.Gone, Fled = true, DownAt = Ticks };
    }

    /// <summary>The player has been told a combatant's hit points, by Sense Aura.</summary>
    public void Reveal(int slot)
    {
        if (Find(p => p.Slot == slot && p.InPlay) is >= 0 and var i)
            _portraits[i] = _portraits[i] with { Known = true };
    }

    /// <summary>
    /// A tick (<c>CombatGui.Draw</c>, <c>0x80085F64</c>): the first gives the reserves their places in the list's
    /// order; then the log box's portrait follows whose turn it is, and each portrait has what the target sets and the AI say of its
    /// combatant (<c>CombatGui.TintAll</c>, <c>0x8008713C</c>; <c>TintByState</c>, <c>0x80086EB4</c>).
    /// </summary>
    public void Tick(Battle battle)
    {
        if (Ticks == 0)
        {
            // CombatGui.AssignBarsFirstDraw, 0x80086C84.
            for (var i = 0; i < _portraits.Length; i++)
            {
                if (_portraits[i] is { Place: null, State: not PortraitState.Placeholder } entry && TakeFree(enemy: !entry.Party) is { } place)
                    Put(i, place);
            }
        }
        Ticks++;
        if (battle.Lines.Locked)
            LogPortrait = battle.Lines.LockedPortrait ?? LogPortrait;
        else if (battle.Current is { } current)
            LogPortrait = current.Entity;
        for (var i = 0; i < _portraits.Length; i++)
        {
            ref var entry = ref _portraits[i];
            var slot = entry.InPlay ? entry.Slot : null;
            var fleeing = slot is { } at && battle.Slots[at] is { Fleeing: true };
            var marks = slot is { } of ? Marked(battle.Marks(of), battle.State) : 0;
            if (entry.Fleeing != fleeing || entry.Marks != marks)
                entry = entry with { Fleeing = fleeing, Marks = marks };
        }
    }

    /// <summary>A slot's marks as its portrait has them (<see cref="CombatPortrait.Marks"/>).</summary>
    private static TargetMarks Marked(TargetMarks marks, CombatState state)
    {
        if (!marks.HasFlag(TargetMarks.AttackCandidate) || state is not (CombatState.TargetAttack or CombatState.TargetThrown))
            marks &= ~TargetMarks.AttackSelected;
        if (!marks.HasFlag(TargetMarks.SpellCandidate) || state is not (CombatState.TargetSpell or CombatState.PlaceArea))
            marks &= ~TargetMarks.SpellSelected;
        return marks;
    }

    /// <summary>
    /// What the screen says now, which a battle's recording keeps each tick (<see cref="BattleFrame.Gui"/>), with the hit points as they
    /// are. While no portrait changes, the snapshots share the portraits.
    /// </summary>
    public CombatGuiFrame Snapshot(Battle battle)
    {
        for (var i = 0; i < _portraits.Length; i++)
        {
            ref var entry = ref _portraits[i];
            var combatant = entry is { InPlay: true, Slot: { } slot } ? battle.Slots[slot] : null;
            CombatHealth? health = combatant is null ? null : new CombatHealth(combatant.Sheet.Hp, combatant.Sheet.MaxHp);
            var effects = combatant?.Sheet.InForce(entry.Effects) ?? [];
            if (entry.Health != health || entry.Effects != effects)
                entry = entry with { Health = health, Effects = effects };
        }
        if (_kept is null || !_portraits.AsSpan().SequenceEqual(_kept))
            _kept = [.. _portraits];
        return new CombatGuiFrame(Ticks, battle.Lines.Text, LogPortrait, Places, _kept, CombatRadarEntries.Of(battle, Ticks)) { Next = battle.Order.Next(battle) };
    }
}

/// <summary>
/// What the battle screen says on one tick (<see cref="CombatGui.Snapshot"/>), with nothing of where any of it is drawn: the log's line and
/// whose portrait is beside it, the places each side has, the portraits, and the radar. Its menu shows it (<see cref="Menus.BattleModel"/>).
/// </summary>
/// <param name="Ticks">The screen's clock on the tick, which the portraits' moments are by.</param>
/// <param name="Portraits">In the battle's order (<see cref="CombatPortrait.Index"/>).</param>
/// <param name="Radar">What's on the radar, or none without a body for its middle.</param>
public sealed record CombatGuiFrame(
    int Ticks,
    string Log,
    RecordId? LogPortrait,
    CombatPlaces Places,
    IReadOnlyList<CombatPortrait> Portraits,
    CombatRadarEntries? Radar)
{
    /// <summary>The slot whose turn is next in the round, or null at its end (<see cref="TurnOrder.Next"/>).</summary>
    public int? Next { get; init; }

    /// <summary>The portrait of a slot's combatant in play, or null.</summary>
    public CombatPortrait? InPlay(int slot)
    {
        for (var i = 0; i < Portraits.Count; i++)
        {
            if (Portraits[i] is { InPlay: true } p && p.Slot == slot)
                return p;
        }
        return null;
    }
}

/// <summary>Whose a body on the radar is.</summary>
public enum RadarSide : byte
{
    /// <summary>The camera's owner, in the middle.</summary>
    Owner,
    Party,
    Others,
}

/// <summary>A body on the radar: its slot, where it stands, whose it is, and whether a spell being aimed would take it.</summary>
public readonly record struct CombatRadarEntry(int Slot, Vector3 Centre, RadarSide Side, bool Targeted);

/// <summary>
/// What's on the battle's radar (<c>CombatRadar.Draw</c>, <c>0x8008DF04</c>): every body on the field, about the camera's owner.
/// </summary>
/// <param name="Owner">The slot of the camera's owner (<see cref="Battle.CameraOwner"/>), or of whose turn it is without one.</param>
/// <param name="Centre">Where it stands.</param>
/// <param name="Look">Which way the camera looks, in X and Z, which is up the radar.</param>
/// <param name="Aiming">Whether a spell, its area or a flask is being aimed (states 10, 11 and 18), when those not targeted are dimmed.</param>
/// <param name="Ticks">The screen's clock on the tick (<see cref="CombatGui.Ticks"/>), which the targeted throb by.</param>
public sealed record CombatRadarEntries(int Owner, Vector3 Centre, Vector2 Look, bool Aiming, int Ticks, IReadOnlyList<CombatRadarEntry> Bodies)
{
    /// <summary>What's on a battle's radar now, or null without a body for its middle.</summary>
    internal static CombatRadarEntries? Of(Battle battle, int ticks)
    {
        if ((battle.CameraOwner is { Freed: false } o ? o : battle.Current) is not { } owner)
            return null;
        var look = battle.CombatCamera is { } camera ? camera.Shown.LookXZ : Vector2.UnitX;
        var aiming = battle.State is CombatState.TargetSpell or CombatState.PlaceArea or CombatState.TargetThrown;
        var slots = battle.Slots;
        var count = 0;
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i] is { Freed: false })
                count++;
        }
        var bodies = new CombatRadarEntry[count];
        for (var (i, n) = (0, 0); i < slots.Count; i++)
        {
            if (slots[i] is not { Freed: false } c)
                continue;
            var side = c == owner ? RadarSide.Owner : c.Slot < battle.PartySize ? RadarSide.Party : RadarSide.Others;
            bodies[n++] = new CombatRadarEntry(c.Slot, c.Body.Sphere.Position, side, aiming && battle.Marks(c.Slot).HasFlag(TargetMarks.SpellSelected));
        }
        return new CombatRadarEntries(owner.Slot, owner.Body.Sphere.Position, look, aiming, ticks, bodies);
    }
}
