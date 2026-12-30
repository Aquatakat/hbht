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
        Game.Triggers.Fire(Game, name, subject, _problems.Add, show: line => Write(line), outcome: outcome, battle: this, combatant: about);
    }

    /// <summary>The encounter flag, what the battle's events but a death are about, as <c>battle.ended</c> is.</summary>
    private RecordId? About => Setup.EncounterFlag;

    /// <summary>How the battle ended, once it has left.</summary>
    public BattleOutcome Outcome { get; private set; }

    /// <summary>
    /// The battle ends <paramref name="outcome"/>, leaving through <paramref name="state"/>: <c>battle.ending</c> first, the last of its events, with
    /// every sheet as it stands, then it says so (<see cref="BattleEnded"/>).
    /// </summary>
    private void EndAs(BattleOutcome outcome, CombatState state)
    {
        Notify(BattleEvents.Ending, About, outcome: outcome);
        Outcome = outcome;
        State = state;
        Cue(new BattleEnded(outcome));
    }

    /// <summary>What a win gave, once the battle has left after it.</summary>
    public BattleSpoils? Spoils { get; private set; }

    /// <summary>The battle's own rules, from what started it (<see cref="BattleSetup.Rules"/>): the Goblin Ambush's.</summary>
    public BattleRules? Rule => Setup.Rules;

    /// <summary>
    /// Whether the loss isn't the game's end, a trigger on <c>battle.lost</c> having spared it (<see cref="ScriptOp.BattleSpare"/>, as 1.0
    /// does the Goblin Ambush's, <c>Combat.NonLethal</c>, <c>0x800DA0DC</c>).
    /// </summary>
    public bool Spared { get; private set; }

    /// <summary>The frames a loss holds the field before the fade (<see cref="ScriptOp.BattleHold"/>): none unless a trigger on <c>battle.lost</c> asks.</summary>
    public int HoldFrames { get; private set; }

    /// <summary>Ticks in the loss's hold (<c>Combat.IdleFrames</c>).</summary>
    private int _defeatWait;

    /// <summary>
    /// The battle is lost (<c>Combat.Defeat</c>, <c>0x80023F98</c>), once <c>battle.lost</c>'s triggers have had their say: state 13 and the
    /// screen fading out, or with a hold asked for state 28, which holds a while first.
    /// </summary>
    private void Lose()
    {
        if (HoldFrames > 0)
        {
            State = CombatState.DefeatWait;
            _defeatWait = 0;
            return;
        }
        EnterDefeat();
    }

    /// <summary>
    /// <c>battle.lost</c>, as the loss is decided, where its triggers may still spare it and hold the field (<see cref="Lose"/> after): about
    /// the leader's combatant, <paramref name="leader"/>, where his death lost it, and none where the party fell.
    /// </summary>
    private void NotifyLost(Combatant? leader = null) => Notify(BattleEvents.Lost, About, leader, outcome: BattleOutcome.Lost);

    /// <summary><c>Combat.EnterDefeat</c> (<c>0x80023FD0</c>): state 13, and the screen fades out.</summary>
    private void EnterDefeat()
    {
        State = CombatState.Defeat;
        Fade.Out(FadePerTick);
    }

    /// <summary>
    /// State 28 (<c>Combat.StateDefeatWait</c>, <c>0x80022998</c>): the field goes on being drawn for the hold's frames (<see cref="HoldFrames"/>,
    /// the Goblin Ambush's 120), then the screen fades out (state 13).
    /// </summary>
    private void StepDefeatWait()
    {
        if (++_defeatWait >= Cadence.Frames(HoldFrames))
            EnterDefeat();
    }

    // ---- What a trigger on one of the battle's events asks of it (docs/systems/events.md#inside-a-battle) -------------------------------

    /// <summary>
    /// A party member fighting in the battle is healed, in full or by <paramref name="amount"/> (<see cref="ScriptOp.BattleHeal"/>): the
    /// party's leader with no <paramref name="member"/>. Whether one was: one who has fallen, or isn't on the field, isn't.
    /// </summary>
    internal bool Heal(RecordId? member, int? amount)
    {
        var who = member ?? Game.Party.Leader?.Entity;
        if (Combatants.FirstOrDefault(c => !c.Hostile && c.Entity == who) is not { } c || c.Sheet.IsDead || c.Gone || c.Freed)
            return false;
        c.Sheet.Heal(amount ?? c.Sheet.MaxHp - c.Sheet.Hp);
        return true;
    }

    /// <summary>The log box shows <paramref name="text"/> for the rest of the battle under <paramref name="speaker"/>'s portrait (<see cref="ScriptOp.BattleLockLine"/>).</summary>
    internal void LockLine(string text, RecordId? speaker) => Lines.Lock(text, speaker);

    /// <summary>What the win writes in its victory line's place, as <c>battle.won</c>'s triggers say (<see cref="ScriptOp.BattleVictoryLine"/>): none for nothing.</summary>
    internal void SetVictoryLine(string? text) => _victoryLine = text;

    private string? _victoryLine;

    /// <summary>The loss isn't the game's end, and the party wakes at <paramref name="wakes"/> the next day if it says (<see cref="ScriptOp.BattleSpare"/>).</summary>
    internal void Spare(int? wakes)
    {
        Spared = true;
        _wakes = wakes;
    }

    /// <summary>The hour of the next day a spared loss moves the clock on to as it leaves (<see cref="ScriptOp.BattleSpare.Wakes"/>).</summary>
    private int? _wakes;

    /// <summary>The loss holds the field <paramref name="frames"/> before the fade (<see cref="ScriptOp.BattleHold"/>).</summary>
    internal void HoldFor(int frames) => HoldFrames = frames;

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
    /// then state 21). A spared one (<see cref="Spared"/>) sets the encounter flag, remembers the npc or encounter fought, whatever its
    /// gate, and the clock goes on to the hour of the next day it wakes at, if it says (<see cref="ScriptOp.BattleSpare.Wakes"/>, the Goblin
    /// Ambush's 6:00); then the battle leaves for trek.
    /// </summary>
    private void StepDefeat()
    {
        if (!Spared)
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
        if (_wakes is { } hour)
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
        Game.Party.Battle = null;
        Game.BringOutYourDead();
    }
}
