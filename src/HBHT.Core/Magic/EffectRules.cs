using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Magic;

/// <summary>Whom effects land on: a character, its combatant if it's in a battle, and the battle.</summary>
internal readonly record struct EffectTarget(Character Sheet, Combatant? Combatant, IMagicHost? Host);

/// <summary>
/// What each effect type does as it starts, each round it lasts and as it ends: the original's switches by spell kind in
/// <c>Entity.AddEffect</c> (<c>0x800702F0</c>), <c>Entity.AgeEffects</c> (<c>0x80070A3C</c>) and <c>Entity.UndoEffect</c>
/// (<c>0x800707EC</c>), with the kinds that share code made one type (ADR 0020).
/// </summary>
internal static class EffectRules
{
    /// <summary>
    /// Whether an effect leaves something on its target that lasts, so a spell or potion with a duration leaves a record for it.
    /// The others happen once, as the cast lands.
    /// </summary>
    public static bool Lasting(Effect effect) => effect is StatEffect or SkillEffect or ProtectionEffect or WardEffect
        or DamagePerRoundEffect or PoisonEffect or HealPerRoundEffect or ImmobiliseEffect or CharmEffect or FieldRadiusEffect
        or MoraleEffect or StaminaEffect or WeatherEffect or PartOfDayEffect or CheatDeathEffect or ReflectEffect or DrainStatEffect;

    /// <summary>Whether an effect at <paramref name="power"/> is a debuff (the record's <c>+0x04</c>, by kind in <c>0x800702F0</c>).</summary>
    public static bool Harmful(Effect effect, int power) => effect switch
    {
        StatEffect s => s.Amount.At(power) < 0,
        FieldRadiusEffect r => r.Amount.At(power) < 0,
        MoraleEffect m => m.Amount.At(power) < 0,
        StaminaEffect s => !s.TargetsCaster && s.Amount.At(power) < 0,
        ProtectionEffect p => p.Amount.At(power) < 0,
        CharmEffect or ImmobiliseEffect or DamagePerRoundEffect or PoisonEffect or DrainStatEffect => true,
        _ => false,
    };

    /// <summary>
    /// Whether the effect refuses its target, so nothing goes on (<c>0x800702F0</c> returns <c>0xFFFF</c>): the Shadow held, and a morale
    /// effect on one with no morale, a party member or anyone out of a battle.
    /// </summary>
    public static bool Refuses(Effect effect, EffectTarget target) => effect switch
    {
        ImmobiliseEffect { Immune: { } immune } => target.Combatant is not null && immune.Contains(target.Sheet.Entity),
        MoraleEffect => target.Combatant?.Morale is null,
        _ => false,
    };

    /// <summary>
    /// What a Cheat Death heals as it saves its target (<c>Character.TakeDamage</c>, <c>0x8006EB8C</c>): its amount at the level and so
    /// much a point of the margin, which is signed; <see cref="Character.Heal"/> takes 16 bits of it, which is what 1.0's
    /// <c>(margin &amp; 0x7FFF) &lt;&lt; 1</c> comes to.
    /// </summary>
    public static int Saves(CheatDeathEffect effect, ActiveEffect record) => (effect.Amount?.At(record.Power) ?? 0) + effect.PerMargin * record.Margin;

    /// <summary>
    /// What one combatant takes of a burst's dice (<c>Combatant.FlaskExplosion</c>, <c>0x800652F8</c>): them over the squared distance,
    /// kept in a byte and at least 1, as the original's, or over the distance, or whole; 0 past its reach.
    /// </summary>
    /// <param name="squared">How far off it is, in cells, squared.</param>
    public static int Share(int whole, int squared, BurstFalloff falloff, int? reach)
    {
        if (reach is { } cells && squared > cells * cells)
            return 0;
        return whole / Math.Max(1, falloff switch
        {
            BurstFalloff.Square => (byte)squared,
            BurstFalloff.Distance => (int)MathF.Sqrt(squared),
            _ => 1,
        });
    }

    /// <summary>An effect starting on its target, at the record's power.</summary>
    public static void Start(ActiveEffect record, int index, EffectTarget target, IRandom random)
    {
        var sheet = target.Sheet;
        var power = record.Power;
        switch (record.Effects[index])
        {
            case StatEffect s:
                sheet.AddStat(Stat.Of(s.Stat), s.Amount.At(power));
                break;
            case SkillEffect s:
                sheet.Skills.Modify(SkillId.Of(s.Skill), s.Amount.At(power));
                break;
            // A potion's, the Defence potion's or Acid's corrosion, isn't on the sheet: the total adds it (Character.PotionProtection).
            case ProtectionEffect p when !record.IsPotion:
                sheet.Protection = (byte)(sheet.Protection + p.Amount.At(power));
                break;
            case ImmobiliseEffect when target.Combatant is { } held:
                held.Flags &= ~CombatantFlags.Active;
                break;
            case CharmEffect when target.Combatant is { } charmed:
                charmed.Flags ^= CombatantFlags.Hostile;
                break;
            case MoraleEffect m when target.Combatant is { Morale: { } morale } shaken:
            {
                // The AI record's +6, by no more than it has; the record keeps what it took (+1).
                var amount = m.Amount.At(power);
                var taken = amount < 0 ? -Math.Min(-amount, morale) : amount;
                shaken.Morale = morale + taken;
                shaken.MoraleCheckDue = true;
                record.Amounts[index] = taken;
                break;
            }
            case StaminaEffect s:
                StartStamina(s, power, sheet);
                break;
            case WeatherEffect { During: { } during } when target.Host is { } weatherHost:
                weatherHost.HoldWeatherClass(during);
                break;
            case PartOfDayEffect d when target.Host is { } host:
                // Entity.SetLight: the records that hold another part come off everyone, then the part of the day is held.
                foreach (var combatant in host.Combatants)
                {
                    foreach (var other in combatant.Sheet.Effects.Where(e => e.Effects.OfType<PartOfDayEffect>().Any(o => o.Part != d.Part)).ToList())
                        combatant.Sheet.RemoveEffect(other, combatant, host);
                }
                host.HoldPartOfDay(d.Part);
                break;
            case ReflectEffect r when target.Combatant is { } mirrored:
                mirrored.Mirror = (byte)(mirrored.Mirror + r.Amount.At(power));
                break;
            case DrainStatEffect d:
            {
                // 0x80071B0C: a stat drawn, then the dice, off the base and modified values, unbounded.
                var stat = Stat.Of(d.Stats[(int)random.RollD(1, d.Stats.Count) - 1]);
                var amount = (byte)(random.RollD(d.Dice.Count, d.Dice.Sides) + d.Dice.Flat);
                sheet.Stats.ChangeBase(stat, -amount);
                record.Amounts[index] = amount;
                record.DrainedStat = stat;
                // 1.0 keeps the stat's number as the margin, which dispelling and curing then weigh; a mod's is its place in the rules.
                record.Margin = sheet.Rules.IndexOf(stat);
                break;
            }
        }
    }

    // Tap Stamina's halves (0x800702F0's case 33, Entity.AddStaminaEffect 0x80072158), Wind's gain and the Stamina potion.
    private static void StartStamina(StaminaEffect s, int power, Character sheet)
    {
        var amount = s.Amount.At(power);
        if (s.RaisesMaximum)
        {
            sheet.AddStat(Stat.Stamina, amount);
        }
        else if (s.RestoresFully)
        {
            sheet.RestoreStamina();
        }
        else if (amount < 0)
        {
            sheet.Stats.ChangeCurrent(Stat.Stamina, -Math.Min(-amount, sheet.Stats.Modified(Stat.Stamina)));
        }
        else
        {
            var room = sheet.Stats.Base(Stat.Stamina) - sheet.Stats.Modified(Stat.Stamina);
            sheet.Stats.ChangeCurrent(Stat.Stamina, Math.Min(amount, room));
        }
    }

    /// <summary>An effect ending, undoing what it did (<c>Entity.UndoEffect</c>, <c>0x800707EC</c>).</summary>
    public static void End(ActiveEffect record, int index, EffectTarget target)
    {
        var sheet = target.Sheet;
        var power = record.Power;
        switch (record.Effects[index])
        {
            case StatEffect s:
                sheet.SubStat(Stat.Of(s.Stat), s.Amount.At(power));
                break;
            case SkillEffect s:
                sheet.Skills.Modify(SkillId.Of(s.Skill), -s.Amount.At(power));
                break;
            case ProtectionEffect p when !record.IsPotion:
                sheet.Protection = (byte)(sheet.Protection - p.Amount.At(power) + (p.Leaves?.At(power) ?? 0));
                break;
            case ImmobiliseEffect when target.Combatant is { } held:
                held.Flags |= CombatantFlags.Active;
                break;
            case CharmEffect when target.Combatant is { } charmed:
                charmed.Flags = charmed.Flags.HasFlag(CombatantFlags.FromEnemyList)
                    ? charmed.Flags | CombatantFlags.Hostile
                    : charmed.Flags & ~CombatantFlags.Hostile;
                break;
            case MoraleEffect when target.Combatant is { Morale: { } morale } shaken:
                shaken.Morale = morale - record.Amounts[index];
                break;
            case WeatherEffect w:
                target.Host?.ReleaseWeatherClass(w.During is not null, w.AtEnd);
                break;
            case PartOfDayEffect:
                target.Host?.ReleasePartOfDay();
                break;
            case DrainStatEffect:
                sheet.SubStat(record.DrainedStat, -record.Amounts[index]);
                break;
        }
    }

    /// <summary>
    /// What an effect does each round it lasts, and each time trek ages it (<c>Entity.AgeEffects</c>): its damage and healing are
    /// added to <paramref name="damage"/> and <paramref name="healed"/>.
    /// </summary>
    /// <returns>False if the effect ended its record: a web escaped.</returns>
    public static bool Round(ActiveEffect record, int index, EffectTarget target, PartOfDay partOfDay, IRandom random,
        ref int damage, ref int healed)
    {
        var sheet = target.Sheet;
        switch (record.Effects[index])
        {
            case DamagePerRoundEffect d:
            {
                var amount = random.RollD(d.Dice.Count, d.Dice.Sides) + d.Dice.Flat;
                // No more than its hit points, so it can't kill by overshooting.
                if (amount != 0 && amount <= sheet.Hp)
                {
                    sheet.TakeDamage(amount, target.Combatant);
                    damage += amount;
                }
                break;
            }
            case PoisonEffect p:
            {
                var amount = Math.Min(p.Amount.At(record.Power), sheet.Stats.Modified(Stat.Endurance));
                if (sheet.Hp < amount)
                    break;
                damage += amount;
                sheet.Stats.ChangeCurrent(Stat.Endurance, -amount);
                break;
            }
            case HealPerRoundEffect h:
            {
                // The battle's part of the day (World+2), which Darkness holds, or in trek the clock's.
                if (h.DayOnly && partOfDay == PartOfDay.Night)
                    break;
                // Healed by the margin as a byte (Entity.AgeEffects, kind 0x2E), counted as it's signed.
                var amount = h.Amount?.At(record.Power) ?? 0;
                sheet.Heal(amount + h.PerMargin * (byte)record.Margin);
                healed += amount + h.PerMargin * record.Margin;
                break;
            }
            case ImmobiliseEffect { Escape: > 0 } i:
            {
                var strength = i.Escape * sheet.Stats.Modified(Stat.Strength);
                var roll = random.RollD(1, 100);
                if (roll < strength && sheet.Rules.Checks.Step((short)(strength - roll)) != 0)
                    return false;
                break;
            }
        }
        return true;
    }
}
