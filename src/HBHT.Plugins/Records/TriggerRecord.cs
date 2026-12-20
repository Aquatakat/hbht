namespace HBHT.Plugins.Records;

/// <summary>
/// A trigger (ADR 0008's layer 2, roadmap 2.10): <i>on</i> one of the core's named events, <i>if</i> its conditions hold,
/// <i>do</i> its ops, in order. The base plugin's carry what the original's engine code does at an event's place, such
/// as a cinematic after a script's end (<c>aidyn:trigger/0</c> on); a plugin adds its own or patches these like any record.
/// Conditions and ops are scripts' (docs/systems/scripts.md#the-format): a trigger runs the ops whose <see cref="ScriptOp.Use"/> has
/// <see cref="OpUse.Trigger"/>, the ones that need no stage, actor or running script, and a few of its own, such as
/// <see cref="ScriptOp.CinematicPlay"/>. docs/systems/events.md lists the events, and docs/systems/scripts.md the ops.
/// </summary>
/// <param name="On">The event's name, as <c>GameEvents</c> in the core names it: <c>script.ended</c>, <c>cinematic.ended</c>…</param>
/// <param name="Subject">
/// What the event must be about for the trigger to go off: the script that ended, the cinematic that ended. Null for any,
/// and for an event about nothing, such as <c>game.started</c>.
/// </param>
/// <param name="If">
/// Every one must hold: condition ops (<see cref="ScriptOp.Check"/>), each holding at exactly 1, or in its range. None
/// always holds.
/// </param>
/// <param name="Do">
/// What it does, in order. An op that takes over from trek (a cinematic, a script, the credits, the game over) ends the list,
/// and the firing: the triggers after it on the event don't go off.
/// </param>
/// <param name="Priority">
/// When it goes among the triggers on its event: higher first, and those of one priority in the load order of the plugins that define
/// them, then by ID. Left out for 0, as every base trigger's is, so a plugin's trigger with a priority above 0 goes before them all, and
/// before one that takes over.
/// </param>
/// <param name="Disabled">
/// It never goes off. A plugin switches another's trigger off by patching this in, which leaves the rest of it to any other plugin
/// that patches it. Left out when false.
/// </param>
public sealed record TriggerRecord(
    RecordId Id,
    [property: OneOf("event")] string On,
    [property: RefersTo(RecordTypes.Cinematic, RecordTypes.Script, RecordTypes.Spell, RecordTypes.Item, RecordTypes.Flag, RecordTypes.Chunk, RecordTypes.Journal, RecordTypes.Entity)] RecordId? Subject,
    [property: OpPlace(OpUse.Condition | OpUse.EventCondition)] IReadOnlyList<ScriptOp>? If,
    [property: OpPlace(OpUse.Trigger)] IReadOnlyList<ScriptOp> Do,
    int Priority = 0,
    bool Disabled = false);

/// <summary>
/// The events the core fires inside a battle, while it's being played (docs/systems/events.md#inside-a-battle). A trigger on one runs only
/// the ops marked <see cref="OpUse.InBattle"/>, and nothing can take over. Most of those change nothing the battle then does; the battle's
/// own (<see cref="ScriptOp.OnlyOn"/>: a heal, a held line, a blow's damage, a keel-over, a quiet win, a spared loss, an ending) act on it, each fired where it still can.
/// Here, not in the core's <c>GameEvents</c>, so that <see cref="PluginSet.Validate"/> can refuse the rest.
/// </summary>
public static class BattleEvents
{
    /// <summary>The battle is set up, its combatants on their spawns and its first round's order built, before the first turn. About its encounter flag.</summary>
    public const string Started = "battle.started";

    /// <summary>A round has ended: its effects aged, its reserves in, the next round's order built. About the battle's encounter flag.</summary>
    public const string RoundEnded = "round.ended";

    /// <summary>
    /// A blow is about to land: an attack that hits, or a spell's damage at one of its targets, its damage settled but nothing taken, shown
    /// or written of a death yet, so it may still be changed (<see cref="ScriptOp.BattleDamage"/>, <see cref="ScriptOp.BattleKeelOver"/>).
    /// About the struck combatant's entity.
    /// </summary>
    public const string BlowLanding = "blow.landing";

    /// <summary>A combatant has died, on either side. About its entity.</summary>
    public const string CombatantDied = "combatant.died";

    /// <summary>
    /// The last enemy has fallen and the battle is won, its rewards tallied, as the screen begins to fade, before the victory line is
    /// written (<see cref="ScriptOp.BattleVictoryLine"/>). About its encounter flag.
    /// </summary>
    public const string Won = "battle.won";

    /// <summary>
    /// The party has fallen, or its leader where the battle hangs on him, and the battle is lost: after the party's line, before the hold
    /// and the fade, so it may still be spared (<see cref="ScriptOp.BattleSpare"/>, <see cref="ScriptOp.BattleHold"/>). About its encounter flag.
    /// </summary>
    public const string Lost = "battle.lost";

    /// <summary>The party has fled, from the pause menu or by Escape. About its encounter flag.</summary>
    public const string Fled = "battle.fled";

    /// <summary>
    /// An enemy from the list is joining the battle: its sheet made and armed, before its combatant is placed (and, for those on the field
    /// as it begins, before the first round's order is built), so it may still be changed (<see cref="ScriptOp.CharacterRaise"/>,
    /// <see cref="ScriptOp.BattleSeek"/>). Those on the field as it begins, and each reserve as it comes in. About its entity.
    /// </summary>
    public const string Joining = "combatant.joining";

    /// <summary>
    /// A round is ending, first of all (<c>TurnOrder.EndRound</c>, where 1.0 works the Shadow's aura): before the performers pay, the
    /// moves are forgotten, the effects age and the reserves come in. An aura hurts here (<see cref="ScriptOp.BattleAura"/>), and the
    /// battle may end (<see cref="ScriptOp.BattleInterrupt"/>), when the round's end goes no further.
    /// About the battle's encounter flag.
    /// </summary>
    public const string RoundEnding = "round.ending";

    /// <summary>
    /// A combatant's body has reached the one its entity <see cref="EntityCombat.Touches"/> names (as 1.0's Shadow's reaching Alaron's,
    /// <c>Combat.CheckShadowMerge</c>, <c>0x80023884</c>): tested at each tick's end, but while the battle is paused or ending, and fired
    /// once as they touch, again only once they've parted. About the toucher's entity.
    /// </summary>
    public const string Touching = "combatant.touching";

    /// <summary>
    /// An aura's hurt (<see cref="ScriptOp.BattleAura"/>) would take all of a combatant's hit points (as 1.0's Shadow's ends its battle,
    /// <c>Combat.ShadowAura</c>, <c>0x80023AD0</c>): before it's dealt, so a trigger may end the battle instead. About the aura's entity.
    /// </summary>
    public const string AuraOverwhelming = "aura.overwhelming";

    /// <summary>
    /// The battle is leaving, however it ends (<see cref="ScriptOp.CheckOutcome"/> asks how): its last tick, everything it does but leave done
    /// (a win's flags set and gold given, a loss faded), with its combatants still there, whose sheets a handler may read, as 1.0 gives
    /// Alaron what the Shadow's gives him as they merge (<c>Combat.StateShadowMerge</c>, <c>0x800226F8</c>). Nothing more is played, so a member's
    /// sheet may be raised (<see cref="ScriptOp.CharacterRaise"/>). After it the arena goes, and <c>battle.ended</c> is fired. About the battle's
    /// encounter flag.
    /// </summary>
    public const string Ending = "battle.ending";

    /// <summary>Every one.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Started, RoundEnded, BlowLanding, CombatantDied, Won, Lost, Fled, Joining, RoundEnding, Touching, AuraOverwhelming, Ending];

    /// <summary>
    /// Why an op can't run on the event <paramref name="on"/>, for one that acts on what only some events are in the middle of
    /// (<see cref="ScriptOp.OnlyOn"/>) or, inside a battle, only on some (<see cref="ScriptOp.InBattleOnlyOn"/>), or null: what validation says, and what firing warns of as it passes over it.
    /// </summary>
    public static string? Refuses(ScriptOp op, string? on)
    {
        if (on is not null && op.InBattleOnlyOn is { } safe && All.Contains(on) && !safe.Contains(on))
            return $"{op.Name} runs inside a battle only on {string.Join(" and ", safe)}, where nothing plays with the sheet, not on {on}.";
        if (op.OnlyOn is not { } only || on is not null && only.Contains(on))
            return null;
        return only.Count == All.Count && only.All(All.Contains)
            ? $"{op.Name} acts on the battle an event inside one is fired in, and {on ?? "a script"} isn't one."
            : $"{op.Name} runs only on {string.Join(" and ", only)}, where the battle can still do as it says, not on {on ?? "a script"}.";
    }
}
