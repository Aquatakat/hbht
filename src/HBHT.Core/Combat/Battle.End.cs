using HBHT.Core.Characters;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>
/// A battle's end (<c>Combat.StateVictory</c>, <c>Combat.StateDefeat</c>, <c>Combat.StateDefeatWait</c> and <c>Combat.Exit</c>):
/// what a win or a loss does once the screen has faded, and what leaving does to the party. docs/systems/combat.md's "In and out".
/// </summary>
public sealed partial class Battle
{
    /// <summary>
    /// The battle's round, counted from 1: one more at each round's end, after <c>round.ended</c> (<see cref="EndRound"/>). What a trigger's
    /// <c>check.round</c> reads; the rules read none of it.
    /// </summary>
    public int Round { get; private set; } = 1;

    /// <summary>
    /// Fires one of the events inside a battle (<see cref="BattleEvents"/>) on the game's triggers, about <paramref name="subject"/>: a
    /// <c>message.show</c> takes the log box's line (<see cref="Write"/>), and what can't be done is one of the battle's problems. With no
    /// trigger on it, nothing at all happens, so the battle plays as it would with no events (<see cref="Events.Triggers.Heard"/>).
    /// </summary>
    private void Notify(string name, RecordId? subject, Combatant? about = null, BattleOutcome outcome = BattleOutcome.None)
    {
        if (Game is null || !Game.Triggers.Heard(name))
            return;
        Game.Triggers.Fire(Game, name, subject, _problems.Add, show: Write, outcome: outcome, battle: this, combatant: about);
    }

    /// <summary>The encounter flag, what the battle's events but a death are about, as <c>battle.ended</c> is.</summary>
    private RecordId? About => Setup.EncounterFlag;

    /// <summary>How the battle ended, once it has left.</summary>
    public BattleOutcome Outcome { get; private set; }

    /// <summary>The battle ends <paramref name="outcome"/>, leaving through <paramref name="state"/>, and says so (<see cref="BattleEnded"/>).</summary>
    private void EndAs(BattleOutcome outcome, CombatState state)
    {
        Outcome = outcome;
        State = state;
        Cue(new BattleEnded(outcome));
    }

    /// <summary>What a win gave, once the battle has left after it.</summary>
    public BattleSpoils? Spoils { get; private set; }

    /// <summary>The battle's own rules, from what started it (<see cref="BattleSetup.Rules"/>): the Goblin Ambush's.</summary>
    public BattleRules? Rule => Setup.Rules;

    /// <summary>Whether losing isn't the game's end (<c>Combat.NonLethal</c>, <c>0x800DA0DC</c>).</summary>
    public bool NonLethal => Rule is { NonLethal: true };

    /// <summary>Ticks in the non-lethal defeat's hold (<c>Combat.IdleFrames</c>).</summary>
    private int _defeatWait;

    /// <summary>
    /// The battle is lost (<c>Combat.Defeat</c>, <c>0x80023F98</c>): state 13 and the screen fading out, or in a non-lethal battle
    /// state 28, which holds a while first.
    /// </summary>
    private void Lose()
    {
        if (NonLethal)
        {
            State = CombatState.DefeatWait;
            _defeatWait = 0;
            return;
        }
        EnterDefeat();
    }

    /// <summary><c>battle.lost</c>, as the loss is decided: lost, or spared in a non-lethal battle.</summary>
    private void NotifyLost() => Notify(Events.GameEvents.BattleLost, About, outcome: NonLethal ? BattleOutcome.Spared : BattleOutcome.Lost);

    /// <summary><c>Combat.EnterDefeat</c> (<c>0x80023FD0</c>): state 13, and the screen fades out.</summary>
    private void EnterDefeat()
    {
        State = CombatState.Defeat;
        Fade.Out(FadeOutPerTick);
    }

    /// <summary>
    /// State 28 (<c>Combat.StateDefeatWait</c>, <c>0x80022998</c>): the field goes on being drawn for the battle's rules' frames
    /// (<see cref="BattleRules.SparedFrames"/>, the Goblin Ambush's 120), then the screen fades out (state 13).
    /// </summary>
    private void StepDefeatWait()
    {
        if (++_defeatWait >= Cadence.Frames(Rule!.SparedFrames))
            EnterDefeat();
    }

    /// <summary>
    /// State 12 once the screen has faded out (<c>Combat.StateVictory</c>, <c>0x80022450</c>): an npc's or encounter's battle sets its
    /// encounter flag, and if that can't hold, remembers the party beaten while its own gate still holds; the bosses' flags again;
    /// and the gold pool goes to the party at once (<c>PauseMenu.PrepareLoot</c>, <c>0x80048FF8</c>). Then the battle leaves, for
    /// the post-battle windows (game mode 6).
    /// </summary>
    /// <remarks>
    /// A party with no encounter flag fights under flag 0, which the original's <c>FlagNetwork.Set</c> (<c>0x8001FDA8</c>) ignores
    /// and its <c>FlagNetwork.Get</c> (<c>0x8001FD5C</c>) reads as 0, so it's remembered: a flagless party, as most wolves and
    /// bears are, stays away for three map loads rather than standing there again as trek comes back.
    /// </remarks>
    private void StepVictory()
    {
        if (Setup.Party is { } party)
        {
            if (Setup.EncounterFlag is { } flag)
                Game.Flags.TrySet(flag, true);
            if ((Setup.PartyGate is not { } gate || Game.Flags.Holds(gate))
                && !(Setup.EncounterFlag is { } set && Game.Flags.IsSet(set)))
                RememberBeaten(party);
        }
        SetKillFlags();
        Game.Party.Gold = (uint)(Game.Party.Gold + GoldPool);
        Spoils = new BattleSpoils(GoldPool, ExperiencePool, Loot!, [.. Levelled]);
        EndAs(BattleOutcome.Won, CombatState.Leave);
    }

    /// <summary>
    /// State 13 once the screen has faded out (<c>Combat.StateDefeat</c>, <c>0x80022590</c>). A loss that is the game's end heals
    /// the party's first member in full, whoever's death lost it (<see cref="CombatRecord.Loses"/>), and leaves for the game over script (<c>Combat.StartGameOverScript</c>, <c>0x8001F860</c>,
    /// then state 21). A non-lethal one sets the encounter flag, remembers the npc or encounter fought, whatever its gate, and the
    /// clock goes on to the next day's hour its rules wake at (<see cref="BattleRules.Wakes"/>, the Goblin Ambush's 6:00); then the
    /// battle leaves for trek.
    /// </summary>
    private void StepDefeat()
    {
        if (!NonLethal)
        {
            if (Game.Party.Leader is { } leader)
                leader.Heal(leader.MaxHp - leader.Hp);
            EndAs(BattleOutcome.Lost, CombatState.LeaveToScript);
            return;
        }
        if (Setup.EncounterFlag is { } flag)
            Game.Flags.TrySet(flag, true);
        if (Setup.Party is { } party)
            RememberBeaten(party);
        if (Rule!.Wakes is { } hour)
            Game.WakeNextDay(hour);
        EndAs(BattleOutcome.Spared, CombatState.Leave);
    }

    /// <summary>The npc or encounter fought stays away a while (<c>MapObjectMemory.Remember</c>, kind 5, <see cref="MemoryRules.Beaten"/> map loads, 1.0's three).</summary>
    private void RememberBeaten(Plugins.RecordId party)
    {
        var key = new Memory(party, MemoryKind.Beaten);
        if (Game.Memory.Find(key) is null)
            Game.Memory.Remember(key, 0);
    }

    /// <summary>
    /// The battle's end (<c>Combat.Exit</c>, <c>0x80023060</c>), however it ends, once <c>battle.ended</c>'s triggers have gone off (the
    /// Goblin Ambush's put its leader's Strength back, set its flag and heal Alaron, as <c>Combat.Exit</c>'s branch for it does first):
    /// every combatant's effects come off, the spells' and the potions' but Stealth's, and the worn enchantments go back on
    /// (<see cref="Character.EndBattleEffects"/>), hit points staying as they are; and the dead leave the party
    /// (<see cref="GameState.BringOutYourDead"/>). Its bodies and arena go with it.
    /// </summary>
    public void Leave()
    {
        // Combat.Exit frees the spells' visuals (CombatSpellFx.Free) before the effects come off.
        Fx.Free();
        foreach (var combatant in Combatants)
            combatant.Sheet.EndBattleEffects(this);
        Game.BringOutYourDead();
    }
    /// <summary>
    /// The runtime's debug key: every enemy on the field falls at once and no reserve comes, so the next turn's change wins the
    /// battle. Not the original's.
    /// </summary>
    public void Rout()
    {
        foreach (var enemy in Combatants.Where(c => c.Hostile && !c.Sheet.IsDead && !c.Freed).ToList())
            Fell(enemy);
        NextReserve = Enemies.Count;
    }

    /// <summary>
    /// The runtime's debug win, B held on a turn the player plays: the enemies are routed (<see cref="Rout"/>) and the turn
    /// ends, so its change wins the battle. Whether it was such a turn. Not the original's.
    /// </summary>
    /// <remarks>
    /// Not with the Shadow on the field: its battle ends in the merge or its vanishing, never a win, and felling it would skip both.
    /// </remarks>
    public bool ForceWin()
    {
        if (State != CombatState.Turn || Fade.Fading || Current is not { Controlled: false } current || Shadow is not null)
            return false;
        Rout();
        EndTurn(current);
        return true;
    }

    /// <summary>The runtime's debug key: the whole party falls at once, so the next turn's change loses the battle. Not the original's.</summary>
    public void Collapse()
    {
        foreach (var member in Combatants.Where(c => !c.Hostile && !c.Sheet.IsDead && !c.Freed).ToList())
            Fell(member);
    }

    private void Fell(Combatant c)
    {
        // However many Cheat Deaths it has (Lugash has one).
        while (!c.Sheet.IsDead)
            c.Sheet.TakeDamage(c.Sheet.Hp, c);
        Death(c);
        FreeBody(c);
    }
}
