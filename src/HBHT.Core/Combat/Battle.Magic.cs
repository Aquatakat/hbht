using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Movement;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// Spells in a battle (docs/systems/magic.md): the battle as the effects' host, a cast at its targets (Combatant.CastCurrentSpell,
// 0x80065C08), a weapon's spell as it strikes, and a round's ageing. Sessions 3, 5 and 9 call these from the states.
public sealed partial class Battle : IMagicHost
{
    private const int CastsLine = 0x6C, CastOnLine = 0x70, ResistsLine = 0x68, FailsToCastLine = 0x64, MissingComponentLine = 0x5C,
        NotEnoughStaminaLine = 0x60, UnavailableLine = 0x58, DispelFailsLine = 0xE4, BanishedLine = 0xE8, FleesLine = 0x78;

    private MagicRules Magic => Game.Rules.Magic;

    private int _weatherHolds, _heldWeatherClass;
    private int? _weatherClassSet;

    /// <summary>
    /// Combat's class of bad weather (<c>World+4</c>: 0 none, 1 fog, 2 storm), which a throw's chance reads: what an effect holds
    /// while it lasts (Wind on an ally, none), else what one set as it ended, else the weather's own, as it rolls each turn.
    /// </summary>
    public int WeatherClass => _weatherHolds > 0 ? _heldWeatherClass : _weatherClassSet ?? (int)Game.Weather.Kind;

    /// <summary>Whether an effect holds the battle's weather clear, so the drawn fog lifts.</summary>
    public bool FogLifted => _weatherHolds > 0 && _heldWeatherClass == 0;

    /// <summary>Whether Detect Moon Phase or Detect Sun Phase was cast: the HUD shows the moon's or the sun's phase.</summary>
    public (bool Moon, bool Sun) PhasesShown { get; private set; }

    /// <summary>The combatant whose details Sense Aura shows, at the cast's level; session 9 draws the popup.</summary>
    public (Combatant Target, int Level)? AuraShown { get; private set; }

    IEnumerable<Combatant> IMagicHost.Combatants => Combatants;

    /// <summary>
    /// The battle's part of the day (<c>World+2</c>): the one the weather last saw, which Darkness or Light holds
    /// (<see cref="Weather.LockPartOfDay"/>), or the clock's before it's seen.
    /// </summary>
    public PartOfDay PartOfDay => Game.Weather.PartOfDay ?? Game.Clock.Date.PartOfDay;

    /// <summary>The part of the day as the battle began (<c>Combat+0x00</c>, from <c>World+2</c> in <c>Combat.Setup</c>).</summary>
    public PartOfDay StartPartOfDay { get; internal set; }

    void IMagicHost.HoldPartOfDay(PartOfDay partOfDay) => Game.Weather.LockPartOfDay(partOfDay);

    /// <summary>
    /// A Darkness or Light record ends (<c>EffectRules.End</c>, <c>0x80070958</c>): one hold less, and the part of the day the
    /// weather saw is the battle's start's again, even while another record holds it. So once the last hold is down, the
    /// weather rolls at the next turn if the clock's part isn't the one the battle began in.
    /// </summary>
    void IMagicHost.ReleasePartOfDay()
    {
        Game.Weather.UnlockPartOfDay();
        Game.Weather.PartOfDay = StartPartOfDay;
    }

    /// <summary>Whether Darkness or Light holds the part of the day (<c>World+5</c>), so it doesn't change and the weather doesn't roll.</summary>
    public bool PartOfDayHeld => Game.Weather.PartOfDayLocks > 0;

    int IMagicHost.MoonPhase => Game.Clock.Moon.Phase;

    void IMagicHost.HoldWeatherClass(int weatherClass)
    {
        _weatherHolds++;
        _heldWeatherClass = weatherClass;
    }

    void IMagicHost.ReleaseWeatherClass(bool held, int? atEnd)
    {
        if (held && _weatherHolds > 0)
            _weatherHolds--;
        if (atEnd is { } weatherClass)
            _weatherClassSet = weatherClass;
    }

    /// <summary>The Troubadour's bonus (<c>+0x13</c>), which session 9 sets: the performance's level, its check's step.</summary>
    public int TroubadourBonus { get; internal set; }

    /// <summary>The performance in play (docs/systems/characters.md#skill-actions), whose scales the bonus works through; null with none.</summary>
    public PerformanceEffect? Performance { get; internal set; }

    /// <summary>What the performance in play says, its action's (<see cref="ActionText.Continues"/> on the performer's turns); null with none.</summary>
    public ActionText? PerformanceText { get; internal set; }

    bool IMagicHost.ReservesLeft => NextReserve < Enemies.Count;

    Combatant? IMagicHost.CombatantOf(Character sheet) => Combatants.FirstOrDefault(c => c.Sheet == sheet);

    bool IMagicHost.Flee(Combatant combatant)
    {
        if (!CanFlee)
            return false;
        // Combatant.Leave (0x80061480): it leaves as a fleeing enemy does, a party member too, its body fading and emptied at once.
        Leave(combatant);
        return true;
    }

    /// <summary>
    /// Teleportation's move (<c>Entity.Teleport</c>, <c>0x80071978</c>, as the spell lands, before the caster's cast and its visual):
    /// with the caster's footprint free at the placed point, truncated (<c>ArenaGrid.IsOccupied</c>, its own cells still taken), the
    /// combatant stands at the point (<c>Combatant.SetPosition</c>), its field goes (<c>TurnOrder.StopBody</c>), and its body is put
    /// at the point plus its scaled radius across and set down there (<c>Combatant.PlaceBody</c>, <c>0x8005FE04</c>). Its facing
    /// stays, and the grid isn't touched: the next read of the body takes its footprint from the point and puts it where the body
    /// stands, and the cells it left stay taken until a path is found.
    /// </summary>
    bool IMagicHost.Teleport(Combatant caster)
    {
        var point = _placed ?? AimCentre(caster);
        if (!TeleportLands(caster, point))
            return false;
        if (_deferTeleport)
            _teleportTo = point;
        else
            MoveTo(caster, point);
        return true;
    }

    /// <summary>Teleportation's move, as <c>Entity.Teleport</c> makes it once the point is free.</summary>
    private void MoveTo(Combatant caster, Vector2 point)
    {
        caster.Cell = point;
        if (!caster.Sheet.IsDead && !caster.Gone && !caster.Freed)
            caster.Body.Field = null;
        var body = caster.Body;
        var at = Origin + new Vector3(point.X + body.ScaledRadius, body.Sphere.Position.Y, point.Y + body.ScaledRadius);
        body.Sphere.Position = Body.SetDown(World, at, body.Sphere.Radius, Game.Random.Combat).Position;
        body.Sphere.Velocity = Vector3.Zero;
        body.Stop();
    }

    /// <summary>
    /// What bars any of these effects (<see cref="EntityCombat.Bars"/>), of the combatants whose bodies haven't gone, or null: the Shadow
    /// bars Teleportation, and healing, so potions drunk heal nothing (<c>Entity.HealPercent</c>, <c>0x800715DC</c>) and a skill's action
    /// that heals is refused (<c>Party.LayOnHands</c>, <c>Party.HealWithHerbs</c>, docs/systems/characters.md#skill-actions). The pause
    /// menu's Party tab, game mode 3, isn't barred.
    /// </summary>
    public EffectBar? Barring(IReadOnlyList<Effect>? effects) => effects is not { Count: > 0 } ? null
        : Combatants.Where(c => !c.Freed).Select(c => c.Sheet.Record.Combat?.Bars)
            .FirstOrDefault(bar => bar is not null && effects.Any(e => Effect.TypeOf(e) is { } type && bar.Effects.Contains(type)));

    bool IMagicHost.Bars(Effect effect) => Barring([effect]) is not null;

    void IMagicHost.SenseAura(Combatant target, int level, SenseAuraEffect shows)
    {
        AuraShown = (target, level);
        ShowAura(target, level, shows);
    }

    void IMagicHost.RevealPhase(bool sun) => PhasesShown = sun ? PhasesShown with { Sun = true } : PhasesShown with { Moon = true };

    void IMagicHost.Log(string line) => Write(line);

    /// <summary>The point <see cref="Cast"/> was given, for a cast outside the states; theirs is the aim's (<see cref="AimCentre"/>).</summary>
    private Vector2? _placed;

    /// <summary>
    /// A combatant casts a spell at its targets (<c>Combatant.CastCurrentSpell</c>, <c>0x80065C08</c>, each through
    /// <c>Combatant.CastSpell</c>, <c>0x800648CC</c>): for each, the spell must be available against it; the first target the
    /// cast reaches prepares it, taking the reagent and the Stamina and rolling, or spending an item's charge (a failed roll leaves
    /// the next target to try again, with another reagent, as the original does); then the target may resist, and the spell
    /// takes effect. Damage isn't dealt: the outcome holds it, for the state that shows the numbers to deal it.
    /// </summary>
    /// <param name="placed">The cell a placed area or Teleportation was put at (state 11).</param>
    public IReadOnlyList<CastOutcome> Cast(Combatant caster, SpellSource source, IReadOnlyList<Combatant> targets, Vector2? placed = null)
    {
        _placed = placed;
        var outcomes = new List<CastOutcome>();
        var prepared = false;
        var castMargin = -1;
        foreach (var target in targets)
            outcomes.Add(CastAt(caster, source, target, ref prepared, ref castMargin));
        _placed = null;
        return outcomes;
    }

    /// <summary>
    /// A weapon's spell as it strikes (<c>Combatant.WeaponSpellProc</c>, <c>0x800627D0</c>), after a hit: if the spell may be cast at
    /// the target, it is, as an item's spell at the enchantment's level, with a margin of a d100's step. Its damage adds to the hit's.
    /// </summary>
    public CastOutcome? Strike(Combatant attacker, Combatant target)
    {
        if (attacker.Sheet.Equipment.Weapon is not { } weapon || weapon.Item.Bonuses.Enchantment is not { } enchantment
            || Magic.Spell(enchantment.Spell) is not { } spell || !Casting.CanTarget(attacker, spell, target))
            return null;
        // Combatant.WeaponSpellProc (0x800627D0) casts it as any spell: PrepareCast (0x8006406C) keeps its margin on the attacker
        // (+0x3C, 0x80064184), unless the attacker has already acted this turn.
        var prepared = attacker.Flags.HasFlag(CombatantFlags.Acted);
        var castMargin = prepared ? attacker.CastMargin : -1;
        var outcome = CastAt(attacker, new SpellSource(spell, Item: weapon, ItemLevel: enchantment.Level) { Proc = true }, target, ref prepared, ref castMargin);
        attacker.CastMargin = castMargin;
        return outcome;
    }

    /// <summary>
    /// A round's end for every combatant's effects (<c>TurnOrder.EndRound</c>, <c>0x8006A62C</c>, through <c>Entity.Age</c>): each
    /// combatant in play ages its effects a round. <see cref="EndRound"/> calls it; session 5 deals with any who died of them.
    /// </summary>
    public IReadOnlyList<(Combatant Combatant, EffectAgeing Ageing)> AgeEffects()
    {
        var aged = new List<(Combatant, EffectAgeing)>();
        foreach (var combatant in Combatants.Where(c => !c.Flags.HasFlag(CombatantFlags.Gone)))
            aged.Add((combatant, AgeEffects(combatant)));
        return aged;
    }

    /// <summary>
    /// One combatant's effects age a round (<c>Character.AgeEffects</c>, <c>0x80071444</c>), Photosynthesis healing by the battle's part
    /// of the day (<c>World+2</c>, which Darkness and Light hold), not the clock's.
    /// </summary>
    internal EffectAgeing AgeEffects(Combatant combatant)
    {
        var ageing = combatant.Sheet.AgeRound(combatant, this, PartOfDay, Game.Random.Combat);
        // Combatant.Death (0x80062080) takes off what holds it; the rest of a death is session 5's.
        if (ageing.Died)
        {
            foreach (var held in combatant.Sheet.Effects.Where(e => e.Effects.Any(x => x is ImmobiliseEffect)).ToList())
                combatant.Sheet.RemoveEffect(held, combatant, this);
        }
        return ageing;
    }

    private CastOutcome CastAt(Combatant caster, SpellSource source, Combatant target, ref bool prepared, ref int castMargin)
    {
        var spell = source.Spell;
        var sheet = caster.Sheet;
        var level = Casting.Level(sheet, source);
        // Combatant.CheckSpellAvailable (0x800635B8).
        if (spell.Targeting.Kind == SpellTargetType.Field)
        {
            SayBoth(UnavailableLine);
            return new(target, CastResult.NotCast, CastRefusal.Unavailable);
        }
        var refusal = Casting.Requirement(spell, target.Sheet);
        if (refusal == CastRefusal.None && !Casting.TimeAllows(spell, PartOfDay))
            refusal = CastRefusal.WrongTime;
        if (refusal != CastRefusal.None)
        {
            // Combatant.LogMissingComponent (0x800638C8): "%s" with the requirement's line, for a player's cast.
            if (!caster.Controlled)
                SayBoth(SpellRequirementLine, refusal == CastRefusal.NeedsAspect
                    ? Game.Rules.AspectOf(spell.NeedsAspect)?.Needed ?? CommonText(CastMessagesLine + RequirementMessage(refusal))
                    : CommonText(CastMessagesLine + RequirementMessage(refusal)));
            return new(target, CastResult.NotCast, refusal);
        }
        if (!prepared)
        {
            refusal = source.IsItem ? PrepareItem(caster, source, ref castMargin) : PrepareKnown(caster, source, level, ref castMargin);
            if (refusal != CastRefusal.None)
                return new(target, CastResult.NotCast, refusal);
            prepared = true;
            caster.Flags |= CombatantFlags.Acted;
        }
        // Combatant.ResistRoll (0x80064298): Teleportation fails while the Shadow is here.
        if (Barring(spell.Effects) is not null)
        {
            SayBoth(FailsToCastLine, sheet.Name);
            return new(target, CastResult.Resisted, CastRefusal.Barred);
        }
        var margin = castMargin & 0xFF;
        if (Casting.Resistable(spell, caster, target))
        {
            if (Casting.Resist(caster, spell, target, castMargin, margin, Magic.Record.Resist, Game.Random.Combat) is not { } left)
            {
                Say(CastsLine, sheet.Name, spell.Name);
                SayQueued(ResistsLine, target.Sheet.Name);
                return new(target, CastResult.Resisted, Margin: margin);
            }
            margin = left;
        }
        var result = Apply(caster, spell, level, margin, target);
        if (result < 0)
            return new(target, CastResult.Effect, Margin: margin);
        // (margin + the dice) d6, through the resistances.
        var dice = Game.Random.Combat.RollD((margin + result) & 0xFF, 6);
        var elements = spell.Effects?.OfType<DamageEffect>().SelectMany(d => d.Elements).ToList() ?? [];
        var multiplier = Casting.ResistanceMultiplier(spell, elements, target.Sheet);
        var damage = Casting.Damage(dice, multiplier);
        HitByWeakness(target, multiplier);
        return new(target, CastResult.Damage, Damage: damage, Margin: margin);
    }

    // AttemptCast (0x80063F7C): the reagent, the cost, the chance and the roll (ResolveCastRoll, 0x80063DF4).
    private CastRefusal PrepareKnown(Combatant caster, SpellSource source, int level, ref int castMargin)
    {
        var spell = source.Spell;
        var sheet = caster.Sheet;
        var random = Game.Random.Combat;
        // CheckReagent (0x80063BFC): the party's own pay one from the inventory.
        var reagent = spell.Reagent;
        var pays = !caster.Flags.HasFlag(CombatantFlags.FromEnemyList) && !caster.Controlled && reagent is not null;
        if (pays && !Game.Party.Inventory.Take(reagent!.Value))
        {
            SayBoth(MissingComponentLine);
            return CastRefusal.NoReagent;
        }
        if (!sheet.Equipment.PayStamina(Casting.Cost(spell, level, Magic.Record.Cost)))
        {
            SayBoth(NotEnoughStaminaLine);
            return CastRefusal.NoStamina;
        }
        var chance = Casting.Chance(sheet, level, Magic.Record.Casting, PartOfDay, ((IMagicHost)this).MoonPhase, TroubadourBonus, caster.Hostile, Performance,
            spell.ByPartOfDay);
        var roll = HitFormulas.Turn(random.RollD(1, 100), chance, Magic.Record.Casting.Critical, sheet, random);
        var known = source.Known!;
        var success = roll < chance;
        if (success)
        {
            castMargin = Game.Rules.Checks.Step((short)(chance - roll));
        }
        else
        {
            if (pays)
                Game.Party.Inventory.Add(reagent!.Value);
            SayBoth(FailsToCastLine, sheet.Name);
            castMargin = -1;
        }
        // The spell may rise a level, cast or not.
        if (random.RollD(1, 100) <= Magic.Record.Improvement.Chance(known.Level, success))
            known.Level = Math.Min(known.Level + 1, Magic.Record.MaxLevel);
        return success ? CastRefusal.None : CastRefusal.Failed;
    }

    // PrepareCast's item spells (0x8006406C): a charge, if it spends them (1.0's wands and scrolls), and a d100's step.
    private CastRefusal PrepareItem(Combatant caster, SpellSource source, ref int castMargin)
    {
        var item = source.Item!;
        if (!source.Proc)
        {
            if (item.Charges is not > 0)
            {
                SayBoth(FailsToCastLine, caster.Sheet.Name);
                castMargin = -2;
                return CastRefusal.NoCharges;
            }
            if (item.Item.Bonuses.Spell?.SpendsCharges == true)
                item.Charges--;
        }
        castMargin = Game.Rules.Checks.Step((short)Game.Random.Combat.RollD(1, 100));
        return CastRefusal.None;
    }

    // Combatant.ApplySpellEffect (0x800646E0): -1 for an effect, or the dice over the margin for damage. The effects for the target's
    // side land through EffectLanding, as a potion's and a flask's do; the lines are the spell's.
    private int Apply(Combatant caster, SpellRecord spell, int level, int margin, Combatant target)
    {
        var sameSide = caster.Hostile == target.Hostile;
        var effects = (spell.Effects ?? []).Where(e => e.For switch
        {
            EffectFor.Allies => sameSide,
            EffectFor.Opponents => !sameSide,
            _ => true,
        }).ToList();
        if (effects.Any(e => e is CharmEffect or ImmobiliseEffect) && TooManyDisabled(caster))
        {
            // The resists line, and 0 for the dice: the original's blocked charm or hold still rolls the margin's d6.
            Say(CastsLine, caster.Sheet.Name, spell.Name);
            SayQueued(ResistsLine, target.Sheet.Name);
            return 0;
        }
        var landing = new Landing(spell.Id, spell.School, level, margin, new EffectTarget(caster.Sheet, caster, this),
            new EffectTarget(target.Sheet, target, this), Game.Random.Combat);
        var result = EffectLanding.Land(effects, spell.Duration, landing);
        if (result.Banished)
        {
            SayCasts(caster, spell, target);
            // QueueLog2: the third line, which takes the queued one's place as it's shown.
            var banished = Format(CombatText(BanishedLine), [target.Sheet.Name]);
            Lines.QueueThird(banished);
        }
        else if (result.Dispels > 0 && result.Dispelled == 0)
        {
            Say(CastsLine, caster.Sheet.Name, spell.Name);
            SayQueued(DispelFailsLine, spell.Name);
        }
        else
        {
            SayCasts(caster, spell, target);
        }
        // A heal shows as the helped number as the blow lands (Land).
        if (result.Healed > 0)
            target.Healed = result.Healed;
        return result.Dice ?? -1;
    }

    // Combatant.CheckDisableLimit (0x80063A00): the party's side may not charm or hold another while more than the most are, and
    // reserves are still to come. The enemies' side has no limit.
    private bool TooManyDisabled(Combatant caster)
    {
        if (caster.Hostile || !((IMagicHost)this).ReservesLeft)
            return false;
        var disabled = Slots.Skip(PartySize).OfType<Combatant>().Count(c => !c.Sheet.IsDead && (!c.Hostile || c.IsImmobilised));
        return disabled > Magic.Record.MostDisabled;
    }

    // Combatant.LogCasts (0x80063718): "%s casts %s" shown, then "%s cast on %s" queued, which shows as the action's state ends.
    private void SayCasts(Combatant caster, SpellRecord spell, Combatant target)
    {
        Say(CastsLine, caster.Sheet.Name, spell.Name);
        SayQueued(CastOnLine, spell.Name, target.Sheet.Name);
    }

    // The requirement refusals' place in Spell.CastMessages (Casting.Requirement's codes, 0x800712C0, and TimeAllows', 0x80071260).
    // The aspects' two, 9 and 10, are the aspect records' own (AspectRecord.Needed).
    private static int RequirementMessage(CastRefusal refusal) => refusal switch
    {
        CastRefusal.NeedsTrueName => 7,
        CastRefusal.TooLarge => 8,
        CastRefusal.WrongTime => 3,
        _ => 1,
    };

    private void Say(int offset, params string[] values) => Write(Format(CombatText(offset), values));
}
