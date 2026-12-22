using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Magic;
using HBHT.Core.Movement;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// The enhanced AI's turn, in place of the styles (Battle.Styles, Battle.Casters): what a mind is shown of the battle, and what it decides
// carried out by the battle's own walks, attacks and casts. docs/systems/combat-minds.md.
public sealed partial class Battle
{
    /// <summary>The ticks one that holds back by choice stands once it's where it means to be, and the most while a gesture plays.</summary>
    private const int HoldTicks = 60, HoldMostTicks = 90;

    /// <summary>The ticks between one look and the next, and how far a body turns in a tick as it looks round, in radians.</summary>
    private const int LookTicks = 40;
    private const float LookTurn = 0.12f;

    /// <summary>The first requests of talking and of a gesture, which some actors have: calling to its friends.</summary>
    private const int TalkRequest = 4, GestureRequest = 6;

    /// <summary>What has been done in the battle, kept under either AI.</summary>
    internal Deeds Deeds { get; } = new();

    /// <summary>How many turns have ended.</summary>
    private int _turnsTaken;

    /// <summary>
    /// The minds' own chance, so nothing they weigh moves the battle's streams: from the combat stream's state as the first of them
    /// decides, which is the same each time the battle is played.
    /// </summary>
    private Lcg? _whims;

    /// <summary>The round the side's held turns are counted in, and how many by side: the party's side and the enemies'.</summary>
    private int _heldRound = -1;
    private readonly int[] _heldTurns = [0, 0];

    /// <summary>Where one that holds back looks, one place after another, and the ticks till the next.</summary>
    private readonly Queue<Vector2> _looks = new();
    private int _nextLook;

    /// <summary>Whether an AI decides by its mind: any but the bot's own party (<see cref="EnemyAI.KeepsToOriginal"/>) and one sent at another as it joined, as the Shadow is.</summary>
    private bool HasMind(EnemyAI ai) => AiMode == BattleAi.Enhanced && !ai.KeepsToOriginal && ai.Combatant.Seeks is null;

    // ---- The deeds ----

    /// <summary>An act done: who did it, to whom, and the hit points it took or will as it lands.</summary>
    private void Note(Combatant a, Combatant t, DeedKind kind, int harm, RecordId? school = null)
    {
        var near = 0;
        foreach (var c in Combatants)
        {
            if (!c.Freed && !c.Sheet.IsDead && c.Ai is { } ai && (ai.Rules.Mind ?? DefaultMind).Near is var far
                && (Vector2.Distance(c.Cell, a.Cell) <= far || Vector2.Distance(c.Cell, t.Cell) <= far))
                near |= 1 << c.Slot;
        }
        var felled = harm > 0 && t.Sheet.Hp <= harm;
        Deeds.Add(new Deed(_turnsTaken, a.Slot, t.Slot, kind, harm, (float)harm / Math.Max(1, t.Sheet.MaxHp), felled, felled && t.Hostile && t.Slot == LeaderSlot,
            a.Hostile != t.Hostile, t.Hostile, Vector2.Distance(a.Cell, t.Cell), false, school, near));
    }

    /// <summary>An action carried out at a target (<see cref="ExecuteAction"/>), but a flask's, which bursts later (<see cref="NoteBurst"/>).</summary>
    private void NoteAct(Combatant a, Combatant t, bool spell, int damage)
    {
        if (spell)
            Note(a, t, DeedKind.Cast, damage, _cast?.Spell.School);
        else if (a.Healing)
            Note(a, t, DeedKind.Helped, 0);
        else if (a.Action != CombatAction.Flask)
            Note(a, t, WeaponOf(a) is { Range: > 0 } && Vector2.Distance(a.Cell, t.Cell) > a.Reach(t, _rules) ? DeedKind.Shot : DeedKind.Struck, damage);
    }

    /// <summary>A flask has burst: what it took from each it caught, <paramref name="before"/> being everyone's hit points as it flew.</summary>
    private void NoteBurst(Combatant a, Combatant at, Dictionary<Combatant, int> before)
    {
        foreach (var (c, hp) in before)
        {
            var harm = hp - c.Sheet.Hp + (c == at ? c.Damage : 0);
            if (harm > 0)
                Note(a, c, DeedKind.Threw, harm);
        }
    }

    // ---- Deciding ----

    private static readonly MindRules DefaultMind = new();

    /// <summary>Decides an AI's turn by its mind and sets out on it (<see cref="Mind.Decide"/>).</summary>
    private void Think(EnemyAI ai)
    {
        var c = ai.Combatant;
        var ground = new MindGround(this, c);
        var scene = Look(ai, ground);
        var (chosen, plans, why) = ai.Mind.Decide(scene, _turnsTaken);
        Watch?.Thought(new Thought(c, scene.Temper, ai.Mind.Resolve, ai.Mind.Tells(scene), why, plans, chosen));
        ai.Mind.Plan = chosen;
        ai.Target = chosen.Target;
        if (chosen.Reason is { } reason)
        {
            if (chosen.Kind == PlanKind.Hold)
                _heldTurns[c.Hostile ? 1 : 0]++;
            Watch?.Noted(c, HeldNotes[(int)reason]);
            Write(HeldLine(scene.Rules.Says, reason).Replace("{name}", c.Sheet.Name, StringComparison.Ordinal), LineKind.Held);
        }
        else if (chosen.Kind == PlanKind.Approach)
        {
            Watch?.Noted(c, TurnNote.Approached);
        }
        var way = chosen.Leg ?? (chosen.Place.Way >= 0 ? Leg(c, ground.WayTo(chosen.Place.Way)) : null);
        if (way is { Points.Count: > 1 } && way.Length >= LeastWalk)
            StartWay(c, way);
        else
            Carry(ai, chosen);
    }

    private static readonly TurnNote[] HeldNotes =
        [TurnNote.Shaken, TurnNote.Wary, TurnNote.NoRoom, TurnNote.Dithers, TurnNote.Regroups, TurnNote.Bides, TurnNote.Reels];

    private static string HeldLine(MindLines lines, HeldReason reason) => reason switch
    {
        HeldReason.Shaken => lines.Shaken,
        HeldReason.Wary => lines.Wary,
        HeldReason.NoRoom => lines.NoRoom,
        HeldReason.Dithers => lines.Dithers,
        HeldReason.Regroups => lines.Regroups,
        HeldReason.Reels => lines.Reels,
        _ => lines.Bides,
    };

    /// <summary>
    /// The battle as one combatant has it: itself from its sheet, everyone else by <see cref="See"/> alone, and what it knows. Nothing else of
    /// the party goes in, which is what keeps the minds honest.
    /// </summary>
    private MindScene Look(EnemyAI ai, MindGround ground)
    {
        var c = ai.Combatant;
        var rules = ai.Rules.Mind ?? DefaultMind;
        var sheet = c.Sheet;
        var temper = Temper.Of(sheet.Stats.Base(Stat.Intelligence), sheet.Stats.Base(Stat.Strength), sheet.MaxHp, rules);
        var (weapon, spare) = (WeaponOf(c), ai.Spare?.Item.Weapon);
        bool strikes = weapon is not null && AllowsMelee(weapon), shoots = weapon is { Range: > 0 };
        var self = new MindSelf(c.Slot, c.Hostile, Local(c.Body.Sphere.Position), c.Body.ScaledRadius, Math.Max(1, sheet.MaxHp), sheet.Hp, sheet.Level, c.Radius, c.Engaged,
            strikes, shoots, weapon?.Range ?? 0, !strikes && spare is not null && AllowsMelee(spare), !shoots && spare is { Range: > 0 }, spare?.Range ?? 0,
            ai.Morale, (byte)ai.Morale >= ai.Rules.Morale.Fearless, sheet.Record.Combat?.Restyle is { Count: > 0 });
        var others = Combatants.Where(o => o != c && !o.Freed && !o.Gone && !o.Sheet.IsDead && o.Sheet.Record.Combat?.Untargetable != true)
            .Select(o => See(c, o)).ToList();
        if (_heldRound != Round)
        {
            _heldRound = Round;
            Array.Clear(_heldTurns);
        }
        var able = Combatants.Count(o => o.Hostile == c.Hostile && !o.Gone && !o.Sheet.IsDead && o.Active);
        _whims ??= new Lcg(Game.Random.Combat.Seed ^ 0x4D494E44);
        return new MindScene(self, temper, rules, others, new Knowledge(Deeds, c.Slot, temper, ai.Mind.LastTurn), ground.Places(c), ground.Spells(ai), ground,
            _heldTurns[c.Hostile ? 1 : 0] + 1 < able, _whims);
    }

    /// <summary>What <paramref name="c"/> can see of another: where it is, how it stands, what's in its hand and how hurt it looks.</summary>
    private Seen See(Combatant c, Combatant o) => new(o.Slot, o.Sheet.Name, o.Hostile != c.Hostile, Local(o.Body.Sphere.Position), o.Facing, c.Reach(o, _rules),
        o.Body.ScaledRadius, MathF.Ceiling(8f * o.Sheet.Hp / Math.Max(1, o.Sheet.MaxHp)) / 8, !o.Active || o.IsImmobilised, !FreeOfOpponents(o), o.Moves,
        o.Flags.HasFlag(CombatantFlags.Moved), o.Hostile == c.Hostile && o.Slot == LeaderSlot && !LeaderGone, WeaponOf(o));

    // ---- Carrying out ----

    /// <summary>
    /// What was decided, done from where its walk ended: it strikes, shoots or casts at whom it chose, or if something came between, at
    /// whoever else it now can; or it holds back, or rests.
    /// </summary>
    private void Carry(EnemyAI ai, Plan plan)
    {
        var c = ai.Combatant;
        c.SyncFromBody(this);
        switch (plan.Kind)
        {
            case PlanKind.Hold or PlanKind.Nothing when plan.Reason is not null:
                HoldBack(c, plan);
                return;
            case PlanKind.Swap:
                if (SwapWeapon(ai))
                {
                    c.Action = ActionFor(c);
                    return;
                }
                break;
            default:
                if (Take(ai, plan))
                    return;
                break;
        }
        Watch?.Noted(c, TargetsA.Candidates + TargetsB.Candidates > 0 ? TurnNote.CannotActOnTarget : TurnNote.NoTarget);
        foreach (var look in plan.Looks)
            Face(c, look);
        EnterRest();
    }

    /// <summary>What a combatant does with the weapon in its hand (<see cref="Combatant.SetDefaultAction"/>).</summary>
    private CombatAction ActionFor(Combatant c) => WeaponOf(c) switch
    {
        null => CombatAction.None,
        { Range: 0 } => CombatAction.Melee,
        { } w => AllowsMelee(w) ? CombatAction.MeleeOrRanged : CombatAction.Ranged,
    };

    /// <summary>Sets the battle's target sets for a plan and turns to its target. Whether there was anyone to act on.</summary>
    private bool Take(EnemyAI ai, Plan plan)
    {
        var c = ai.Combatant;
        c.Action = ActionFor(c);
        c.Spell = plan.Spell?.Choice ?? SpellChoice.None;
        if (plan.Spell is { Placed: true })
            AiAreaCentre = plan.Centre;
        if (plan.Target >= 0)
            c.LastTarget = plan.Target;
        RebuildTargets(c);
        if (plan.Kind == PlanKind.Cast && TargetsB.Selected > 0)
        {
            Target = ai.Target = plan.Target >= 0 && TargetsB.IsSelected(plan.Target) ? plan.Target : TargetsB.SelectedSlots.First();
            TargetsA.Clear();
        }
        else if (TargetsA.Candidates > 0)
        {
            Target = ai.Target = plan.Target >= 0 && TargetsA.IsCandidate(plan.Target) ? plan.Target : TargetsA.Cursor;
            TargetsA.ClearSelection();
            TargetsA.Select(Target);
            TargetsB.Clear();
        }
        else
        {
            return false;
        }
        FaceCombatant(c, _slots[Target]!);
        return true;
    }

    private void Face(Combatant c, Vector2 at)
    {
        c.Facing = SafeNormalize.Of(at - c.Cell, c.Facing);
        c.Direction = ArenaGrid.DirectionTo(0, 0, (int)MathF.Round(c.Facing.X * 8), (int)MathF.Round(c.Facing.Y * 8));
    }

    /// <summary>
    /// A turn held back: it stands a moment, turning to look where its reason has it look, one with friends to call to calling if its
    /// actor can. State 24, as any rest.
    /// </summary>
    private void HoldBack(Combatant c, Plan plan)
    {
        _looks.Clear();
        foreach (var look in plan.Looks)
            _looks.Enqueue(look);
        _nextLook = 0;
        EnterRest();
        _rest = Math.Max(HoldTicks, 20 + LookTicks * _looks.Count);
        if (plan.Reason is HeldReason.Regroups or HeldReason.NoRoom && c.Actor is { } actor)
        {
            var idle = actor.Machine.Actor.InitialState;
            int? call = Asks(actor, idle, TalkRequest) ? TalkRequest : Asks(actor, idle, GestureRequest) ? GestureRequest : null;
            if (call is { } request)
            {
                Animate(c, request);
                _rest = HoldMostTicks;
            }
        }
    }

    /// <summary>A tick of a held turn's looking round, in the rest (<see cref="StepRest"/>): the body turns a little at a time.</summary>
    private void StepLooks(Combatant c)
    {
        if (_looks.Count == 0 && _nextLook == 0)
            return;
        if (_nextLook == 0)
        {
            Face(c, _looks.Dequeue());
            _nextLook = LookTicks;
        }
        _nextLook--;
        var (from, to) = (c.Body.Heading, c.Facing);
        var angle = MathF.Atan2(from.X * to.Y - from.Y * to.X, Vector2.Dot(from, to));
        c.Body.Heading = MathF.Abs(angle) <= LookTurn ? to : Vector2.Normalize(Vector2.Transform(from, Matrix3x2.CreateRotation(MathF.CopySign(LookTurn, angle))));
    }

    /// <summary>
    /// What a mind may ask of the ground, of its own hand and of its own spells (<see cref="IMindGround"/>), for one decision. What it
    /// answers about another goes by where they stand and what's in plain sight; the chances and the damage are worked out against its own
    /// sheet, as it has no other to go by.
    /// </summary>
    private sealed class MindGround(Battle battle, Combatant c) : IMindGround
    {
        private readonly Dictionary<(Vector2, int, bool), bool> _sees = [];
        private readonly Dictionary<(bool, bool, int, bool, int, bool), float> _chances = [];
        private readonly Dictionary<(bool, bool), float> _blows = [];
        private readonly Dictionary<SpellChoice, SpellSource> _sources = [];
        private readonly float _floor = battle.HeightAt(battle.Local(c.Body.Sphere.Position));
        private Reachable? _reaches;

        public Way WayTo(int place) => _reaches!.WayTo(place);

        /// <summary>
        /// Where it can get to this turn, where it stands first: every half unit within a stride of a blow of anyone, and every unit
        /// beyond, but nowhere so near that it wouldn't be a walk.
        /// </summary>
        public List<Spot> Places(Combatant c)
        {
            var here = battle.Local(c.Body.Sphere.Position);
            var places = new List<Spot> { new(-1, here, 0) };
            if (c.Radius == 0 || Gait(c) is null)
                return places;
            var others = battle.Combatants.Where(o => o != c && o.Hostile != c.Hostile && !o.Freed && !o.Sheet.IsDead)
                .Select(o => (At: battle.Local(o.Body.Sphere.Position), Reach: c.Reach(o, battle._rules))).ToList();
            var (centre, radius) = c.Body.Field is var (at, r) ? (battle.Local(at), (float)r) : (c.TurnStart, c.Radius);
            // It would sooner go round out of anyone's reach than through it.
            var wary = Temper.Of(c.Sheet.Stats.Base(Stat.Intelligence), 0, 0, c.Ai!.Rules.Mind ?? DefaultMind).Wits * 0.6f;
            _reaches = battle.Paths.Reaches(battle.WalkerFor(c, wary == 0 ? null : p =>
            {
                foreach (var (there, reach) in others)
                {
                    if (Vector2.DistanceSquared(p, there) < reach * reach)
                        return wary;
                }
                return 0;
            }), centre, radius - FieldRoom);
            var level = battle.HeightAt(centre);
            for (var i = 0; i < _reaches.Count; i++)
            {
                var (p, cost) = _reaches[i];
                if (cost < LeastWalk)
                    continue;
                var (x, z) = ((int)MathF.Round(p.X / ArenaFloor.Step), (int)MathF.Round(p.Y / ArenaFloor.Step));
                if ((x & 1) != 0 || (z & 1) != 0 || ((x & 3) != 0 || (z & 3) != 0) && !others.Any(o => Vector2.Distance(p, o.At) < o.Reach + 1))
                    continue;
                // Too near to turn round and walk to.
                var off = p - here;
                if (off.Length() < LeastAway && Vector2.Dot(SafeNormalize.Of(off), c.Body.Heading) < 0.5f)
                    continue;
                // The field is a sphere, which reaches less far up or down a slope.
                var rise = battle.HeightAt(p) - level;
                if (Vector2.DistanceSquared(p, centre) + rise * rise > (radius - FieldRoom) * (radius - FieldRoom))
                    continue;
                places.Add(new Spot(i, p, cost));
            }
            return places;
        }

        /// <summary>The spells it could cast now, by what they do.</summary>
        public List<SpellMeans> Spells(EnemyAI ai)
        {
            var spells = new List<SpellMeans>();
            var magic = battle.Magic;
            for (var slot = 0; slot < EnemyAI.ActionSlots; slot++)
            {
                if (ai.Slots[slot] is null || c.SpellOf(SlotChoice(slot), battle.Game.Rules.Magic) is not { } source || !battle.AiCanCast(c, source))
                    continue;
                var (spell, level) = (source.Spell, Casting.Level(c.Sheet, source));
                var chance = source.IsItem ? 0.9f : Math.Clamp(Casting.Chance(c.Sheet, level, magic.Record.Casting, battle.PartOfDay, ((IMagicHost)battle).MoonPhase,
                    battle.TroubadourBonus, c.Hostile, battle.Performance, spell.ByPartOfDay), 0, 100) / 100f;
                if (UseOf(spell, level, chance) is not var (use, strength))
                    continue;
                var choice = SlotChoice(slot);
                _sources[choice] = source;
                var placed = spell.Targeting.Placed;
                spells.Add(new SpellMeans(choice, spell.Name, use, spell.Effects!.OfType<WardEffect>().FirstOrDefault()?.School
                        ?? spell.Effects!.OfType<DispelEffect>().FirstOrDefault()?.School ?? spell.School,
                    chance, strength, placed ? spell.Range * level : Casting.Reach(spell, level), Casting.Radius(spell, level), battle.SpellTargetCount(c, source), placed,
                    spell.Targeting.Targets == HBHT.Plugins.Records.SpellTargetCount.Self, source.IsItem ? 0 : (float)Casting.Cost(spell, level, magic.Record.Cost) / Math.Max(1, c.Sheet.MaxHp),
                    Needed(spell)));
            }
            return spells;
        }

        /// <summary>What a spell is for, by its first effect, and a harmful one's hit points a target; null for one with no use in a mind's eyes.</summary>
        private (SpellUse Use, float Strength)? UseOf(SpellRecord spell, int level, float chance)
        {
            var step = battle.Game.Rules.Checks.Step((short)(chance * 50));
            var foes = spell.Targeting.Kind is SpellTargetType.Enemy or SpellTargetType.Area;
            return spell.Effects is not [var first, ..] ? null : first switch
            {
                DamageEffect d => (SpellUse.Harm, 3.5f * (step + d.DiceCount.At(level))),
                StaminaEffect s when foes => (SpellUse.Harm, -s.Amount.At(level)),
                DamagePerRoundEffect d => (SpellUse.Harm, 2.5f * (d.Dice.Count * (d.Dice.Sides + 1) / 2f + d.Dice.Flat)),
                PoisonEffect or DrainStatEffect or MoraleEffect => (SpellUse.Hinder, 0),
                ImmobiliseEffect or CharmEffect or BanishEffect => (SpellUse.Bind, 0),
                StatEffect or FieldRadiusEffect => (foes ? SpellUse.Hinder : SpellUse.Rouse, 0),
                StaminaEffect or HealPerRoundEffect => (SpellUse.Mend, 0),
                ProtectionEffect or ReflectEffect or CheatDeathEffect => (SpellUse.Shield, 0),
                WardEffect => (SpellUse.Ward, 0),
                DispelEffect or CureEffect => (SpellUse.Lift, 0),
                PartOfDayEffect => (SpellUse.Light, 0),
                _ => null,
            };
        }

        /// <summary>
        /// Whether it or its own side, whose plight it may know, is under what a spell lifts; or the light a spell changes is against its
        /// own aspect.
        /// </summary>
        private bool Needed(SpellRecord spell) => spell.Effects is [var first, ..] && first switch
        {
            DispelEffect d => battle.Combatants.Any(o => o.Hostile == c.Hostile && !o.Freed && Vector2.Distance(o.Cell, c.Cell) < 6
                && o.Sheet.Effects.Any(e => e.Harmful && e.School == d.School && e.Timer != ActiveEffect.Never)),
            CureEffect cure => battle.Combatants.Any(o => o.Hostile == c.Hostile && !o.Freed && o.Sheet.Effects.Any(e => cure.Spells.Contains(e.Source))),
            PartOfDayEffect p => c.Sheet.Rules.AspectOf(c.Sheet.Aspect) is { } aspect && aspect.Opposed((int)battle.PartOfDay) && !aspect.Opposed((int)p.Part),
            _ => false,
        };

        public bool Sees(Vector2 from, int slot, bool cast)
        {
            if (battle._slots[slot] is not { } t)
                return false;
            if (t == c)
                return true;
            if (_sees.TryGetValue((from, slot, cast), out var sees))
                return sees;
            // Where it stands, the battle's own rule, which reads the bodies as they are.
            if (!cast && from == battle.Local(c.Body.Sphere.Position))
                return _sees[(from, slot, cast)] = battle.CanAttack(c, t, battle.ActionFor(c));
            var (x, z, tx, tz) = (ArenaGrid.CellOf(from.X), ArenaGrid.CellOf(from.Y), ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y));
            if (cast ? battle.Grid.WalkClear(x, z, tx, tz, c.Footprint) || (x, z) == (tx, tz) : battle.Grid.WalkClear(x, z, tx, tz, c.Footprint, ownTaken: true))
                return _sees[(from, slot, cast)] = true;
            var feet = c.Body.Sphere.Position.Y - c.Body.ScaledRadius + battle.HeightAt(from) - _floor;
            // A weapon looks from its head, a spell from two above the cell it's cast from, which its own body may stand in the way of
            // (Battle.CanAttack and CanCast).
            if (!cast)
                return _sees[(from, slot, cast)] = battle.HasSight(battle.Origin + new Vector3(from.X, feet + c.Tall - battle.Origin.Y, from.Y), Head(t), c.Slot, slot);
            var start = battle.Origin + new Vector3(x, feet + SightAboveFloor - battle.Origin.Y, z);
            var body = battle.Origin + new Vector3(from.X, feet + c.Body.ScaledRadius - battle.Origin.Y, from.Y);
            var way = Head(t) - start;
            var closest = start + way * (Vector3.Dot(way, body - start) / Math.Max(1e-6f, way.LengthSquared()));
            return _sees[(from, slot, cast)] = Vector3.Distance(closest, body) > c.Body.Sphere.Radius && battle.HasSight(start, Head(t), c.Slot, slot);
        }

        public bool SeenBy(int slot, Vector2 at)
        {
            if (battle._slots[slot] is not { } t)
                return false;
            var feet = c.Body.Sphere.Position.Y - c.Body.ScaledRadius + battle.HeightAt(at) - _floor;
            return battle.HasSight(Head(t), battle.Origin + new Vector3(at.X, feet + c.Tall - battle.Origin.Y, at.Y), slot, c.Slot);
        }

        public bool Takes(SpellMeans spell, int slot) => battle._slots[slot] is { } t && Casting.CanTarget(c, _sources[spell.Choice].Spell, t)
            && Casting.Requirement(_sources[spell.Choice].Spell, t.Sheet) == CastRefusal.None;

        public float Chance(Seen target, bool ranged, bool behind, float distance)
        {
            var cells = ranged ? (int)distance : 1;
            var key = (ranged, behind, cells, target.Held, target.Moves, target.Moved);
            if (_chances.TryGetValue(key, out var known))
                return known;
            var attack = ranged ? battle.Formulas.Rules.Ranged : battle.Formulas.Rules.Melee;
            var chance = battle.AspectScale(c.Sheet, battle.Formulas.Chance(attack.ToHit, Against(new HitSide(c.Sheet, target.Held, target.Moves, target.Moved), behind, cells)));
            chance = Casting.TroubadourScale((short)chance, battle.TroubadourBonus, c.Hostile, battle.Performance);
            return _chances[key] = Math.Clamp(Math.Max(attack.ToHit.Least, chance), 0, 100) / 100f;
        }

        private HitScene Against(HitSide target, bool behind, int cells, int step = 0) => new(HitSide.Of(c), target, behind, battle.PartOfDay == PartOfDay.Night,
            battle.WeatherClass, battle.Game.Weather.Intensity, 0, cells, step);

        public float Blow(bool ranged, bool behind)
        {
            if (_blows.TryGetValue((ranged, behind), out var known))
                return known;
            var attack = ranged ? battle.Formulas.Rules.Ranged : battle.Formulas.Rules.Melee;
            if (attack.Damage is not { } formula)
                return 0;
            var dice = new Lcg(1);
            var scene = Against(new HitSide(c.Sheet), behind && !formula.Frontal, 1, battle.Game.Rules.Checks.Step(25));
            var sum = 0;
            for (var i = 0; i < 12; i++)
                sum += battle.Formulas.Damage(formula, scene, dice);
            return _blows[(ranged, behind)] = sum / 12f;
        }

        public Lead Toward(int slot, float within)
        {
            if (c.Radius == 0 || Gait(c) is null || battle._slots[slot] is not { } t)
                return new Lead(null, 0, false);
            var at = battle.Local(t.Body.Sphere.Position);
            if (battle.Paths.ToReach(battle.WalkerFor(c), at, within) is not { } way)
                return new Lead(null, 0, false);
            var leg = battle.Leg(c, way);
            var left = way.Length - leg.Length + (way.Arrives ? 0 : Vector2.Distance(way.End, at));
            var walks = leg.Points.Count > 1 && leg.Length >= (SetsOffAway(c, leg) ? LeastAway : LeastWalk);
            return new Lead(walks ? leg : null, left, way.Arrives);
        }
    }
}
