using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// Potions, flasks and skills in a turn: drinking (Combatant.DrinkPotion), throwing a flask and its blast (ThrowFlask, FlaskExplosion),
// a skill's performance (StartTroubadour, states 25 and 26), a skill's action at an ally (ResolveHealer), both docs/systems/characters.md#skill-actions's, and
// Sense Aura's popup. docs/systems/combat-actions.md#spells-potions-and-skills-in-a-turn has the original's.
public sealed partial class Battle
{
    /// <summary>
    /// A flask's muzzle number and its spin a tick (<c>0x800D2B40</c>) as it flies, as the combat record's flask (<see cref="CombatVisuals.Flask"/>,
    /// <c>Combatant.LoadWeaponScene</c>).
    /// </summary>
    public const float FlaskMuzzle = 4, FlaskSpin = 8;

    /// <summary>How far a flask's free cursor may go from the thrower (<c>Combatant.WeaponReach</c>): the grid alone.</summary>
    public const float FlaskReach = 400;

    /// <summary>The throw's request, the thrower's body's.</summary>
    public const int ThrowRequest = EntityBody.ThrowRequest;

    private const int GainsLine = 0x14, GainsOneLine = 0x18, PotionOnLine = 0x3C, PotionAppliedLine = 0x40, PotionFailsLine = 0x44,
        FullStaminaLine = 0x48, ThrowMissesLine = 0x4C;

    /// <summary>The cell a flask lands at (<c>+0x5444</c>, <c>+0x5445</c>), its blast's centre; a miss leaves the last.</summary>
    public (int X, int Z) BlastCell { get; internal set; }

    /// <summary>
    /// The target of a flask landing (<see cref="FlaskExplosion"/>), and what the blast took from it (<see cref="IMagicHost.Burst"/>),
    /// which its blow shows and says with its own.
    /// </summary>
    private Combatant? _blastTarget;

    private int? _blastTaken;

    /// <summary>Sense Aura's popup (<c>+0x4FB8</c>), its lines, while it's up; any press closes it and ends the turn.</summary>
    public string? Aura { get; private set; }

    // ---- Potions and flasks ----

    /// <summary>
    /// A potion drunk or a flask thrown (<c>Combatant.ThrowFlask</c>, <c>0x80065600</c>): a potion is drunk (<see cref="DrinkPotion"/>);
    /// a flask's chance (<see cref="ThrowChance"/>) is rolled, Warrior turning the roll; a hit draws every flask's dice, shows and queues
    /// the attack, lands at the target's cell and keeps its damage on the thrower for the blast, and the combat record's flask skill (1.0's
    /// Thrown, <see cref="CombatRecord.FlaskSkill"/>) may train; a miss says so and trains on less; either way the body throws (request 15)
    /// and the flask is used up. No damage is the action's own. With no flask skill, nothing trains and no roll is drawn for it.
    /// </summary>
    private int ThrowFlask(Combatant a, Combatant t)
    {
        if (a.Potion is not { } potion)
            return 0;
        if (!Potions.IsFlask(potion))
        {
            DrinkPotion(a, potion);
            return 0;
        }
        var random = Game.Random.Combat;
        var chance = ThrowChance(a, t, CellsBetween(a, t));
        var roll = HitFormulas.Turn(random.RollD(1, 100), chance, Formulas.Rules.Thrown.Critical, a.Sheet, random);
        var trains = _rules.FlaskSkill is { } id ? SkillId.TryOf(id) : null;
        var skill = trains is { } s ? a.Sheet.Skills.Modified(s) : 0;
        if (chance <= roll)
        {
            // Combatant.ThrowMiss (0x80065120).
            if (trains is { } onMiss)
                GainExperience(a, skill, made: false, onMiss);
            Animate(a, ThrowRequest);
            ConsumeFlask(a, potion);
            Write(Line2(AttacksLine, a, t));
            Lines.Queue(Line(ThrowMissesLine, a));
            return 0;
        }
        var damage = FlaskDamage(potion.Id);
        ShowAndQueue(Line2(AttacksLine, a, t));
        BlastCell = (ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y));
        a.Damage = (byte)damage;
        if (trains is { } onHit)
            GainExperience(a, skill, made: true, onHit);
        Animate(a, ThrowRequest);
        ConsumeFlask(a, potion);
        return 0;
    }

    /// <summary>
    /// A flask's chance (<c>Combatant.ThrowChance</c>, <c>0x80064EFC</c>, with <c>Combat.WeatherPenalty</c>, <c>0x80062D78</c>), by the
    /// hitting record's thrown (<see cref="Chance"/>), from behind as <see cref="IsBehind"/> finds.
    /// </summary>
    public int ThrowChance(Combatant a, Combatant t, int distance) => Chance(Formulas.Rules.Thrown, a, t, IsBehind(a, t), distance);

    /// <summary>
    /// A flask's damage (<c>Combatant.FlaskDamage</c>, <c>0x80065270</c>): the original rolls every flask's dice, in their order, and
    /// takes its own, so the port rolls the blast of every potion that's thrown, in the records' order, and keeps this one's.
    /// </summary>
    private int FlaskDamage(RecordId potion)
    {
        var random = Game.Random.Combat;
        var mine = 0;
        foreach (var flask in Game.Rules.Magic.Potions.Where(Potions.IsFlask))
        {
            if (flask.Effects?.OfType<BlastEffect>().FirstOrDefault() is not { } blast)
                continue;
            var rolled = EffectLanding.Roll(blast.Dice, random);
            if (flask.Id == potion)
                mine = rolled;
        }
        return mine;
    }

    /// <summary>
    /// The flask used up (<c>Combatant.ConsumeFlask</c>, <c>0x80064AB0</c>): one from the party's inventory, unless the AI plays it. The
    /// original puts the action back at once, which empties the hand as the last of a stack is thrown, so it never flies or bursts; the
    /// port leaves it in hand until the turn's end puts it back (<see cref="EndTurn"/>), so the last one flies and bursts as the rest
    /// do: the user's choice.
    /// </summary>
    private void ConsumeFlask(Combatant a, Item potion)
    {
        if (a.Controlled)
            return;
        Game.Party.Inventory.Take(potion.Id);
    }

    /// <summary>
    /// A flask lands (<c>Combatant.FlaskExplosion</c>, <c>0x800652F8</c>): its effects land on the target through
    /// <see cref="EffectLanding"/> at <see cref="MagicRecord.PotionMargin"/>, its blast and corrosion bursting about the cell it landed at with the
    /// damage its throw rolled (<see cref="IMagicHost.Burst"/>), and any damage of its own adding to the target's share.
    /// The original's blast takes the target's share (from its hit points, or Sleep Gas's from its Stamina, which hit points count),
    /// keeps it as the blow's and says it; the blow takes it again as it lands (<c>Combat.EndCast</c>) and shows it, so a rat of 31 hit
    /// for 10 is left with 11 having shown 10. The port's fix, the user's choice: the damage is the
    /// original's, but the line and the blow's number say both. What the blast took, which <see cref="Land"/> shows with the blow's.
    /// </summary>
    internal int FlaskExplosion(Combatant a, Combatant t, int damage)
    {
        if (a.Potion is not { } potion || Game.Rules.Magic.Potion(potion.Id) is not { } record)
            return 0;
        var landing = Landing.OfPotion(record, Magic.Record.PotionMargin, new EffectTarget(a.Sheet, a, this),
            new EffectTarget(t.Sheet, t, this), Game.Random.Combat) with { Centre = BlastCell, Blast = damage };
        (_blastTarget, _blastTaken) = (t, null);
        var result = EffectLanding.Land(record.Effects ?? [], record.Duration, landing);
        _blastTarget = null;
        if (result.Dice is { } dice)
            t.Damage += Game.Random.Combat.RollD(dice & 0xFF, 6);
        if (_blastTaken is not { } taken)
            return 0;
        // The blast's line and death check, held until the blow's share is known: its share already taken, as the original's.
        LogHpLoss(t, taken + t.Damage);
        CheckDeath(t, t.Damage);
        return taken;
    }

    /// <summary>
    /// A blast bursts (<c>Combatant.FlaskExplosion</c>, <c>0x800652F8</c>): about the centre, each living combatant in play takes its share of the
    /// damage (<see cref="EffectRules.Share"/>, 1.0's over the squared distance) if that's 1 or more, from hit points, or Stamina with Sleep
    /// Gas, any but the target left with at least 1 (only the target's death has an action to fall in); the target's own loss is queued and its death checked; each it hit
    /// recoils, and the others' numbers show at once. A flask's target's line and death check wait for its blow
    /// (<see cref="FlaskExplosion"/>), which recoils it. Acid's corrosion draws its strength first, and those with a share of it lose that
    /// much protection while it lasts instead of taking damage.
    /// </summary>
    void IMagicHost.Burst(Combatant t, RecordId source, int damage, BlastEffect? blast, CorrodeEffect? corrode, uint timer, (int X, int Z)? centre)
    {
        var potion = Game.Rules.Magic.Potion(source);
        var strength = corrode is null ? 0 : (byte)(Game.Random.Combat.RollD(corrode.Strength.Count, corrode.Strength.Sides) + corrode.Strength.Flat);
        var (cx, cz) = centre ?? (ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y));
        for (var slot = 0; slot < InPlay; slot++)
        {
            if (_slots[slot] is not { } e || e.Sheet.IsDead)
                continue;
            var (ex, ez) = (ArenaGrid.CellOf(e.Cell.X), ArenaGrid.CellOf(e.Cell.Y));
            var squared = (ex - cx) * (ex - cx) + (ez - cz) * (ez - cz);
            if (corrode is not null && EffectRules.Share(strength, squared, corrode.Falloff, corrode.Reach) is > 0 and var share)
            {
                e.Sheet.AddEffect(source, [new ProtectionEffect(corrode.Amount)], share, CharacterRules.Unschooled, 0, timer, e, this, null);
                if (potion is not null)
                    AttachPotionVisual(e, potion);
                continue;
            }
            var n = blast is null ? 0 : EffectRules.Share(damage, squared, blast.Falloff, blast.Reach);
            if (n <= 0)
                continue;
            if (e == t && e != _blastTarget)
                LogHpLoss(t, n);
            if (blast!.HitsStamina)
            {
                if (e != t && e.Sheet.Stats.Modified(Stat.Stamina) <= n)
                    n = (short)(e.Sheet.Stats.Modified(Stat.Stamina) - 1);
                if (n >= 1)
                {
                    e.Sheet.DrainStamina(n);
                    if (potion is not null)
                        AttachPotionVisual(e, potion);
                }
            }
            else
            {
                if (e != t && e.Sheet.Hp <= n)
                    n = (short)(e.Sheet.Hp - 1);
                if (n > 0)
                {
                    e.Sheet.TakeDamage(n, e);
                    if (potion is not null)
                        AttachPotionVisual(e, potion);
                }
            }
            e.Damage = (byte)n;
            if (e == _blastTarget)
            {
                _blastTaken = n;
                continue;
            }
            if (e == t)
                CheckDeath(e, n);
            if (e.Freed)
                continue;
            Animate(e, HitRequest);
            if (e != t)
            {
                Numbers.Add(e, e.Damage, healing: false);
                e.Damage = 0;
            }
        }
    }

    /// <summary>
    /// A potion drunk in a battle (<c>Combatant.DrinkPotion</c>, <c>0x80064C84</c>), through <see cref="Potions.Drink"/>: a heal says what
    /// it gained, shown at once, or that it failed; Stamina says it's full; the rest that the potion took. Unless it failed, the
    /// potion's visual plays on the body, which plays the cast's request (<see cref="AttachPotionVisual"/>), and the action goes back
    /// to what it was. No number shows.
    /// </summary>
    private void DrinkPotion(Combatant a, Item item)
    {
        var effects = item.Record.Effects ?? [];
        var before = a.Sheet.Hp;
        var drunk = Potions.Drink(Game.Party, a.Sheet, item, Game.Random.Combat, a, this);
        a.RevertAction(Game.Party.Inventory, _rules);
        if (drunk != DrinkResult.Drunk)
        {
            SayBoth(PotionOnLine, a.Sheet.Name);
            return;
        }
        var record = Game.Rules.Magic.Potion(item.Id);
        if (effects.Any(e => e is HealEffect))
        {
            var gained = a.Sheet.Hp - before;
            if (gained <= 0)
            {
                SayBoth(PotionFailsLine, a.Sheet.Name);
                return;
            }
            // Combatant.HealByPotion: a heal that took shows the potion's visual (and the body's cast); one that failed shows nothing.
            if (record is not null)
                AttachPotionVisual(a, record);
            // LogHpGain, then FlushQueuedLog: shown and queued.
            ShowAndQueue(Gains(a, gained));
            return;
        }
        if (record is not null)
            AttachPotionVisual(a, record);
        SayBoth(effects.Any(e => e is StaminaEffect { RestoresFully: true }) ? FullStaminaLine : PotionAppliedLine, a.Sheet.Name);
    }

    /// <summary>"%s gains %d hit points", or "gains 1 hit point" (<c>Combatant.LogHpGain</c>, <c>0x8006723C</c>).</summary>
    private string Gains(Combatant t, int amount) => amount == 1
        ? Line(GainsOneLine, t)
        : Line(GainsLine, t).Replace("%d", amount.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    // ---- The Troubadour ----

    /// <summary>The action the Troubadour's prompt (state 25) starts: a skill's action used on its user, 1.0's Perform.</summary>
    private SkillActionChoice? _prompted;

    /// <summary>
    /// A in the Troubadour's prompt (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>), for the action it holds, a performance
    /// (<see cref="PerformanceEffect"/>, docs/systems/characters.md#skill-actions): with a performance in the battle already, or no Stamina, the line says so and the
    /// turn goes on. Its lines are the action's (<see cref="ActionText"/>). Else its check (<see cref="SkillActions.Attempt"/>; 1.0's (Troubadour × 5 + Intelligence) × 2 against a d100,
    /// passing at it): made, it performs: the battle's bonus is the step, at least 1, the performance's Stamina is spent and the skill
    /// may train; failed, it may train on half. Either way the body plays and the turn rests (state 26).
    /// </summary>
    internal void StartTroubadour(Combatant c)
    {
        var sheet = c.Sheet;
        if (_prompted is not { } choice || choice.Action.Effects?.OfType<PerformanceEffect>().FirstOrDefault() is not { } performance)
            return;
        var text = choice.Action.Text;
        if (TroubadourBonus != 0)
        {
            // One at a time: the line names the party's performer, or with none found says it fails.
            var performer = Enumerable.Range(0, Math.Min(4, SlotCount)).Select(i => _slots[i]).FirstOrDefault(p => p is { Performing: true });
            SayActionLine(performer is null ? text?.BattleFailed : text?.AlreadyPerforming, sheet.Name, performer: performer?.Sheet.Name);
            State = CombatState.Turn;
            return;
        }
        if (sheet.Stats.Modified(Stat.Stamina) == 0)
        {
            SayActionLine(text?.TooWeak, sheet.Name);
            State = CombatState.Turn;
            return;
        }
        var skill = sheet.Skills.Modified(choice.Skill);
        var step = SkillActions.Attempt(sheet, choice, Game.Random.Combat);
        if (step == 0)
        {
            SayActionLine(text?.BattleFailed, sheet.Name);
            GainPerformance(c, choice.Skill, performance.Improvement?.Chance(skill, made: false));
        }
        else
        {
            c.Flags |= CombatantFlags.Performing;
            c.SkillAction = null;
            TroubadourBonus = step < 2 ? 1 : step;
            Performance = performance;
            PerformanceText = text;
            c.HoldNotes(Visuals);
            sheet.DrainStamina(performance.Stamina);
            SayActionLine(text?.BattleDone, sheet.Name);
            GainPerformance(c, choice.Skill, performance.Improvement?.Chance(skill, made: true));
        }
        Animate(c, CastRequest);
        // Combat.EnterRestState (0x80023FEC): 120 ticks, then the turn ends.
        State = CombatState.Perform;
        _rest = RestTicks;
    }

    // An action's line (ActionText), shown and queued as the original's skill lines are; with none, nothing's said.
    private void SayActionLine(string? line, string user, string? target = null, string? performer = null)
    {
        if (line is null)
            return;
        Write(ActionText.Fill(line, user: user, target: target, performer: performer));
        Lines.Queue(Lines.Shown);
    }

    // Combatant.GainSmallExperience (0x8006620C): a d100 at or under the performance's chance (UseImprovement, docs/systems/combat.md#a-turn) trains the skill.
    private void GainPerformance(Combatant c, SkillId skill, int? chance)
    {
        if (chance is { } atMost && Game.Random.Combat.RollD(1, 100) <= atMost)
            c.Sheet.TrainSkill(skill, 1);
    }

    // ---- The Healer ----

    /// <summary>
    /// A skill's action at an ally (<c>Combatant.ResolveHealer</c>, <c>0x8006591C</c>, through the Party tab's own rules,
    /// <see cref="SkillActions.Use"/>: 1.0's Lay On Hands and Heal With Herbs): healed, the healer's body plays and the lines say who
    /// healed whom (the action's <see cref="ActionText.BattleDone"/>) and what it gained, the number waiting on the target as healing; barred
    /// (<see cref="Barring"/>), what the bar says, as the Shadow's that it prevents it; else that it failed (<see cref="ActionText.BattleFailed"/>).
    /// No damage.
    /// </summary>
    internal int ResolveHealer(Combatant a, Combatant t)
    {
        var before = t.Sheet.Hp;
        var bar = Barring(a.SkillAction?.Action.Effects);
        var result = a.SkillAction is { } held
            ? SkillActions.Use(Game.Party, a.Sheet, held, t.Sheet, Game.Random.Combat, barred: bar is not null, on: (a, t, this))
            : new HealResult(HealOutcome.Failed);
        var gained = t.Sheet.Hp - before;
        if (result.Outcome == HealOutcome.Healed && gained > 0)
        {
            Animate(a, CastRequest);
            SayActionLine(a.SkillAction?.Action.Text?.BattleDone, a.Sheet.Name, t.Sheet.Name);
            Lines.Queue(Gains(t, gained));
            t.Healed = (byte)gained;
        }
        else if (result.Outcome == HealOutcome.Barred && bar?.Says is { } says)
        {
            // Party.ShowHealResult shows the Common line, which 1.0's ResolveHealer overwrites at once with "fails to perform
            // healing"; the port keeps it, shown and queued, the user's choice.
            Write(says);
            Lines.Queue(Lines.Shown);
        }
        else
        {
            SayActionLine(a.SkillAction?.Action.Text?.BattleFailed, a.Sheet.Name, t.Sheet.Name);
        }
        t.Damage = 0;
        return 0;
    }

    // ---- The pause menu's Party tab ----

    /// <summary>
    /// Why a member may not put an item on or take it off now (<c>PartyMenu.InventoryA</c>, <c>0x80035FA0</c>): only the one whose turn
    /// it is may, and only from the turn's pause, whoever the menu shows; and body armor and shields stay as they are
    /// (<c>Party.TakeOffArmor</c>, <c>0x80076140</c>). <see cref="Characters.Party.Equip"/> and <see cref="Characters.Party.TakeOff"/> ask it of the battle the
    /// party is in, before what they need themselves.
    /// </summary>
    internal EquipRefusal Refuses(Character member, Item item)
    {
        if (State != CombatState.Pause || Current is not { Controlled: false } c || c.Sheet != member)
            return EquipRefusal.NotTheirTurn;
        return item.Kind is ItemKind.Body or ItemKind.Shield ? EquipRefusal.NotInBattle : EquipRefusal.None;
    }

    /// <summary>
    /// A member takes a flask in hand from the turn's pause (<c>Party.EquipFlaskInCombat</c>, <c>0x800753F0</c>): it's the action, and
    /// the turn ends as the menu closes (state 19). Refused out of their turn, for a potion that's drunk, or with none carried.
    /// </summary>
    public EquipRefusal HoldFlask(Character member, Item potion)
    {
        if (Refuses(member, potion) is var refusal and not EquipRefusal.None)
            return refusal;
        if (!Potions.IsFlask(potion))
            return EquipRefusal.DrunkInBattle;
        if (!Game.Party.Inventory.Has(potion.Id))
            return EquipRefusal.CantUse;
        Current!.HoldPotion(potion, this);
        NextState = CombatState.EndTurn;
        return EquipRefusal.None;
    }

    /// <summary>The flask or potion a member's combatant holds in hand (action 3), if any.</summary>
    public Item? InHand(Character member) => Combatants.FirstOrDefault(c => c.Sheet == member && c.Action == CombatAction.Flask)?.Potion;

    /// <summary>
    /// The weapon changed in the turn's pause (<c>Combatant.AfterEquipChange</c>, <c>0x800610C0</c>): a performance stops,
    /// healing is put away, the action is the weapon's, it has moved, and a spell of the weapon's is no longer selected; equipped, the
    /// turn ends as the menu closes (state 19). Taken off, the member is left without one, and the turn goes on.
    /// </summary>
    internal void WeaponChanged(bool endsTurn)
    {
        if (Current is not { } c)
            return;
        if (c.Performing)
            c.StopPerforming(this);
        c.SkillAction = null;
        c.SetDefaultAction(_rules, AllowsMelee);
        c.Potion = null;
        c.Moves = 1;
        if (c.Spell.Source == SpellSourceKind.Weapon)
            c.Spell = SpellChoice.None;
        if (endsTurn)
            NextState = CombatState.EndTurn;
    }

    // ---- Sense Aura ----

    /// <summary>
    /// Sense Aura's popup (<c>Entity.SenseAura</c>, <c>0x80070070</c>), by the cast's level: the target's name, then each detail from the
    /// level the effect shows it at (<see cref="SenseAuraEffect"/>): whether it leads the enemies; its maximum hit points; its Level; its
    /// resistances, immune, resistant or vulnerable; its protection. A line each, filled at its placeholders.
    /// </summary>
    private void ShowAura(Combatant target, int level, SenseAuraEffect shows)
    {
        var text = _rules.Text.Aura;
        var lines = new List<string> { target.Sheet.Name };
        if (level >= shows.Rank)
            lines.Add(target.Slot == LeaderSlot && !LeaderGone ? text.Leader : text.Follower);
        if (level >= shows.HitPoints)
        {
            Gui.Reveal(target.Slot);
            lines.Add(Fill(text.HitPoints, SenseAuraText.HitPointsName, target.Sheet.MaxHp));
        }
        if (level >= shows.Level)
            lines.Add(Fill(text.Level, SenseAuraText.LevelName, target.Sheet.Stats.Base(Stat.Level)));
        if (level >= shows.Resistances)
        {
            foreach (var (element, damage) in target.Sheet.Sheet.Resistances.Take(2))
            {
                var form = damage <= 0 ? text.Immune : damage < text.ResistantBelow ? text.Resistant : text.Vulnerable;
                var name = target.Sheet.Rules.Elements.GetValueOrDefault(element)?.Name ?? element.Key;
                lines.Add((form ?? "").Replace(SenseAuraText.ElementName, name, StringComparison.Ordinal));
            }
        }
        if (level >= shows.Protection)
            lines.Add(Fill(text.Protection, SenseAuraText.ProtectionName, Formulas.Protection(target.Sheet, behind: false)));
        Aura = string.Join('\n', lines);
    }

    // A popup line's number, at its placeholder.
    private static string Fill(string form, string placeholder, int value) =>
        form.Replace(placeholder, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>
    /// Any press while Sense Aura's popup is up (<c>Combat.DismissPopup</c>, <c>0x80083E30</c>, before every state's input): it closes,
    /// and the turn ends at once, cutting the action short. Whether there was one.
    /// </summary>
    public bool DismissAura()
    {
        if (Aura is null)
            return false;
        Aura = null;
        if (Current is { } c && State is CombatState.Action or CombatState.Result)
            EndTurn(c);
        return true;
    }
}
