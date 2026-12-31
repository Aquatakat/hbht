using HBHT.Core.Characters;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Events;

/// <summary>
/// The core's named events (roadmap 2.10, ADR 0008): what <see cref="TriggerRecord.On"/> names. Each is fired where the
/// original's engine code does what the base plugin's triggers carry, and is public mod surface, the base game's too.
/// docs/systems/events.md says what each is about and where it's fired. A battle's own are <see cref="BattleEvents"/>, in the plugins
/// so validation can see them; <see cref="All"/> takes them in.
/// </summary>
public static class GameEvents
{
    /// <summary>A new game begins, before trek's first tick (<c>Title.Leave</c>'s New Game). About nothing.</summary>
    public const string GameStarted = "game.started";

    /// <summary>A cut-scene's script has ended, its done flag set and its stage gone (the cut-scene's end, <c>0x80051f4c</c>). About the script.</summary>
    public const string ScriptEnded = "script.ended";

    /// <summary>A cinematic has ended in the story, its done flag set (<c>Cinematic.EndCase</c>), but not from the Theatre. About the cinematic.</summary>
    public const string CinematicEnded = "cinematic.ended";

    /// <summary>
    /// A member has learnt a spell new to them at a trainer (<c>WidgetSpellTrain::Purchase</c>); raising a spell they know, or
    /// reading a scroll, doesn't fire it. About the spell. Fired in the training window, where nothing can take over.
    /// </summary>
    public const string SpellTrained = "spell.trained";

    /// <summary>
    /// The party has gained an item in a shop or loot window, bought or taken (<c>WidgetBarter::AFunc</c>); a script's or the
    /// Party tab's doesn't fire it. About the item. Fired in the window, where nothing can take over.
    /// </summary>
    public const string ItemGained = "item.gained";

    /// <summary>
    /// Trek tells the player of a new journal entry (<c>NewJournalEntryPopup</c>), its flag cleared: on the first tick with
    /// nothing up after an entry is added, once however many were. About the newest entry. Nothing can take over.
    /// </summary>
    public const string JournalAdded = "journal.added";

    /// <summary>
    /// A battle is over, its arena gone (<c>Combat.Exit</c>, <c>0x80023060</c>), before what follows it: the post-battle windows, the game
    /// over, trek. About the battle's encounter flag (<see cref="Combat.BattleSetup.EncounterFlag"/>), as the original keys a battle's own
    /// rules, or nothing; <see cref="ScriptOp.CheckOutcome"/> asks how it ended. What takes over after a win waits for its windows to close.
    /// </summary>
    public const string BattleEnded = "battle.ended";

    /// <summary>
    /// The party camps, unambushed and healed (<c>dialoug_ref_obj_func</c>, <c>0x80004b0c</c>), with the camping record's check flag set,
    /// which the camp scenes' flags read. About the chunk the player stands in. The one op that can take over is <c>script.start</c>,
    /// which trek fades into; with none, the Campsite's script plays.
    /// </summary>
    public const string CampStarted = "camp.started";

    /// <summary>
    /// A cheat code is typed as Alaron's name in the game's name entry, the Options' Rename (<c>Cheats.Check</c>, <c>0x8003E940</c>): a name
    /// some trigger on it checks for (<see cref="ScriptOp.CheckName"/>), which isn't taken as the name. About nothing. Fired in the
    /// menu, where nothing can take over; at the title's name entry the game hasn't begun, and it isn't fired.
    /// </summary>
    public const string CheatEntered = "cheat.entered";

    /// <summary>
    /// A member has used an item in the Party tab's inventory, out of a battle: drunk a potion, read a scroll, or been asked to use one that can't be worn, which does nothing without a trigger here.
    /// The port's own. About the item. Fired in the menu, where nothing can take over; a menu of a mod's own that it opens has the pause menu close for it.
    /// </summary>
    public const string ItemUsed = "item.used";

    /// <summary>Every event the core fires.</summary>
    public static IReadOnlyList<string> All { get; } = [GameStarted, ScriptEnded, CinematicEnded, BattleEnded, CampStarted, CheatEntered, SpellTrained, ItemGained, ItemUsed, JournalAdded,
        .. BattleEvents.All];

    /// <summary>The events after which trek comes back, its world built again, so a trigger can say where (<see cref="ScriptOp.TrekReturnTo"/>).</summary>
    public static IReadOnlyList<string> ReturnToTrek { get; } = [ScriptEnded, CinematicEnded, BattleEnded];

    /// <summary>The events fired where nothing can take over from what's showing: a window's, and trek's notice.</summary>
    public static IReadOnlyList<string> InPlace { get; } = [SpellTrained, ItemGained, ItemUsed, JournalAdded, CheatEntered];

    /// <summary>
    /// The events fired inside a battle as it's played (<see cref="BattleEvents"/>): nothing can take over, and only the ops marked
    /// <see cref="OpUse.InBattle"/> run.
    /// </summary>
    public static IReadOnlyList<string> InBattle => BattleEvents.All;
}

/// <summary>
/// Fires one of the core's events where nothing can take over (<see cref="GameEvents.InPlace"/>), about
/// <paramref name="subject"/>: a <c>message.show</c>'s text goes to <paramref name="show"/>. A window is given one by whoever
/// opens it, and fires nothing without one.
/// </summary>
public delegate void FireEvent(string name, RecordId? subject, Action<string> show);

/// <summary>
/// The installed plugins' triggers, by event, and their firing: each whose event and subject match and whose conditions
/// hold does its ops in order, those on the game's state at once. An op that takes over from trek (a cinematic, a
/// script, the credits, the game over) ends the firing and is handed back for <see cref="GameSession"/> to carry out.
/// Conditions and ops run as a script's do (<see cref="ScriptOps"/>, docs/systems/scripts.md#the-format), but with no map object to keep a skill check.
/// </summary>
public sealed class Triggers
{
    private readonly ILookup<string, TriggerRecord> _byEvent;
    private readonly List<string> _problems = [];

    public Triggers(PluginSet plugins)
        : this(plugins.All<TriggerRecord>(RecordTypes.Trigger), plugins.LoadIndex)
    {
    }

    /// <param name="triggers">The triggers.</param>
    /// <param name="loadIndex">Where a plugin stands in the load order, by its ID; null takes the triggers' order as it.</param>
    public Triggers(IEnumerable<TriggerRecord> triggers, Func<string, int>? loadIndex = null)
    {
        // Higher priority first, then the definers' load order, then the IDs (TriggerRecord.Priority). A plugin's own records are in its namespace.
        var given = triggers.ToList();
        var all = given.Where(t => !t.Disabled)
            .OrderByDescending(t => t.Priority)
            .ThenBy(t => loadIndex?.Invoke(t.Id.Namespace) ?? 0)
            .ThenBy(t => loadIndex is null ? given.IndexOf(t) : 0)
            .ThenBy(t => t.Id.ToString(), StringComparer.Ordinal)
            .ToList();
        foreach (var trigger in all)
        {
            if (!GameEvents.All.Contains(trigger.On))
                _problems.Add($"{trigger.Id} is on {trigger.On}, which the core never fires.");
            foreach (var condition in trigger.If ?? [])
            {
                if (condition is not ScriptOp.Check)
                    _problems.Add($"{trigger.Id} has a condition that isn't a check, which never holds.");
            }
            foreach (var op in trigger.Do)
            {
                if (op.Use == OpUse.None)
                    _problems.Add($"{trigger.Id} has an op of a type this build doesn't know, which does nothing.");
                else if ((op.Use & OpUse.Trigger) == 0)
                    _problems.Add($"{trigger.Id} has {op.Name}, which a trigger can't run: it needs a stage, an actor or a running script.");
                else if (TakesOver(op) && (GameEvents.InPlace.Contains(trigger.On) || GameEvents.InBattle.Contains(trigger.On)))
                    _problems.Add($"{trigger.Id} has {op.Name} on {trigger.On}, where nothing can take over, so it's passed over.");
                else if (TakesOver(op) && op is not ScriptOp.StartScript && trigger.On == GameEvents.CampStarted)
                    _problems.Add($"{trigger.Id} has {op.Name} on {trigger.On}, where only script.start can take over, so it's passed over.");
                else if (op is ScriptOp.TrekReturnTo && !GameEvents.ReturnToTrek.Contains(trigger.On))
                    _problems.Add($"{trigger.Id} has {op.Name} on {trigger.On}, after which trek doesn't come back, so it's passed over.");
                else if ((op.Use & OpUse.InBattle) == 0 && GameEvents.InBattle.Contains(trigger.On))
                    _problems.Add($"{trigger.Id} has {op.Name} on {trigger.On}, inside a battle, where it would change what the battle plays with, so it's passed over.");
                else if (BattleEvents.Refuses(op, trigger.On) is { } refused)
                    _problems.Add($"{trigger.Id}: {refused} It's passed over.");
            }
        }
        _byEvent = all.ToLookup(t => t.On);
    }

    /// <summary>What's wrong with the installed triggers: an event never fired, an op no build knows or a trigger can't run.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The triggers on an event that aren't switched off, in the order they go off (<see cref="TriggerRecord.Priority"/>).</summary>
    public IEnumerable<TriggerRecord> On(string name) => _byEvent[name];

    /// <summary>
    /// Fires an event about <paramref name="subject"/>: every trigger on it, about that subject or any, whose conditions hold,
    /// does its ops in turn, until one takes over from trek, which is returned and ends the firing.
    /// </summary>
    /// <param name="warn">Where an op that can't be carried out says so.</param>
    /// <param name="host">Where the ops' sounds go, as a script's do: the gold's and the experience's. None plays nothing.</param>
    /// <param name="show">Where a <c>message.show</c>'s text goes. None shows nothing, and says so.</param>
    /// <param name="outcome">How the battle ended, on <see cref="GameEvents.BattleEnded"/>, for <see cref="ScriptOp.CheckOutcome"/>.</param>
    /// <param name="returnTo">Where a <c>trek.returnTo</c> goes, where trek comes back after the event. None passes over it, and says so.</param>
    /// <param name="battle">
    /// The battle an event inside one is fired in (<see cref="GameEvents.InBattle"/>), which <c>check.round</c> and <c>check.enemy</c> read,
    /// and the battle's own ops act on (<see cref="ScriptOp.OnlyOn"/>).
    /// </param>
    /// <param name="combatant">The combatant the event is about, which <c>check.subjectSide</c> reads.</param>
    public ScriptOp? Fire(GameState game, string name, RecordId? subject, Action<string> warn, IScriptHost? host = null,
        Action<string>? show = null, BattleOutcome outcome = BattleOutcome.None, Action<ScriptOp.TrekReturnTo>? returnTo = null,
        Combat.Battle? battle = null, Combat.Combatant? combatant = null) =>
        Run(game, name, subject, null, warn, host, show, outcome, returnTo, battle, combatant).TakeOver;

    /// <summary><see cref="Fire"/> with a name typed as well, for a <see cref="Trial"/>, which has one trigger alone.</summary>
    internal ScriptOp? Try(GameState game, string name, RecordId? subject, string? text, Action<string> warn, Action<string> show, BattleOutcome outcome, Action<ScriptOp.TrekReturnTo> returnTo,
        Combat.Battle? battle, Combat.Combatant? combatant) => Run(game, name, subject, text, warn, null, show, outcome, returnTo, battle, combatant).TakeOver;

    /// <summary>Which of a trigger's conditions don't hold for an event, for a <see cref="Trial"/> to say.</summary>
    internal static IReadOnlyList<ScriptOp> Unmet(GameState game, TriggerRecord trigger, string name, RecordId? subject, BattleOutcome outcome, string? text, Combat.Battle? battle, Combat.Combatant? combatant)
    {
        var ops = new ScriptOps(game.Flags, game, game.Random.World, game.StateFlagsRecord.RandomSkillChecks, null);
        var call = CallOf(name, subject, outcome, text, battle, combatant);
        return [.. (trigger.If ?? []).Where(c => !Holds(game, ops, subject, outcome, text, battle, combatant, c, call))];
    }

    /// <summary>What a lua op on an event runs on: the event, as the trigger's own conditions read it.</summary>
    private static Lua.LuaCall CallOf(string name, RecordId? subject, BattleOutcome outcome, string? text, Combat.Battle? battle, Combat.Combatant? combatant)
    {
        var blow = battle?.Blow;
        return new Lua.LuaCall(OpUse.Trigger, name, subject, battle?.Round, outcome, Side(combatant), text)
        {
            HitsTaken = combatant?.HitsTaken,
            Striker = blow?.Striker.Entity,
            StrikerSide = Side(blow?.Striker),
            Damage = blow?.Damage,
            Spell = blow?.Spell,
            Battle = battle,
            About = combatant,
        };
    }

    /// <summary>Whether any trigger is on the event, so that firing it can do anything: an event no trigger is on costs nothing.</summary>
    public bool Heard(string name) => _byEvent.Contains(name);

    /// <summary>
    /// Whether an event, were it fired now, would go on to a cinematic that dissolves in from what's on the screen (<see cref="CinematicShot.Dissolve"/>), so that whatever is ending leaves that there. Nothing is done and no random
    /// number drawn; where only a Lua handler could say, it's no.
    /// </summary>
    public bool GoesOnToDissolve(GameState game, string name, RecordId? subject)
    {
        var on = _byEvent[name].Where(t => t.Subject is not { } about || about == subject).ToList();
        if (!on.Any(t => t.Do.Any(Dissolves)))
            return false;
        var seed = game.Random.World.Seed;
        try
        {
            foreach (var trigger in on)
            {
                if ((trigger.If ?? []).Any(c => c is ScriptOp.Lua) || Unmet(game, trigger, name, subject, BattleOutcome.None, null, null, null).Count > 0)
                    continue;
                if (trigger.Do.FirstOrDefault(TakesOver) is { } op)
                    return Dissolves(op);
            }
            return false;
        }
        finally
        {
            game.Random.World.Seed = seed;
        }

        bool Dissolves(ScriptOp op) => op is ScriptOp.CinematicPlay { Cinematic: var id } && game.Plugins.TryGet<CinematicRecord>(id) is { Shots: [{ Dissolve: > 0 }, ..] };
    }

    /// <summary>Whether a name typed into the name entry is a cheat code: a trigger on <see cref="GameEvents.CheatEntered"/> checks for it.</summary>
    public bool IsCode(string name) =>
        _byEvent[GameEvents.CheatEntered].Any(t => t.If?.OfType<ScriptOp.CheckName>().Any(c => c.Text == name) == true);

    /// <summary>
    /// Fires <see cref="GameEvents.CheatEntered"/> about the code typed: whether any trigger went off, so it was accepted
    /// (<c>Cheats.Check</c>'s handler returning 1), or none did, as <c>!cheater</c> a second time, and it was rejected. Its ops play
    /// no sounds of their own; a <c>message.show</c>'s text goes to <paramref name="show"/>.
    /// </summary>
    public bool Cheat(GameState game, string code, Action<string> warn, Action<string> show) =>
        Run(game, GameEvents.CheatEntered, null, code, warn, null, show, BattleOutcome.None, null, null, null).WentOff > 0;

    private (ScriptOp? TakeOver, int WentOff) Run(GameState game, string name, RecordId? subject, string? text, Action<string> warn,
        IScriptHost? host, Action<string>? show, BattleOutcome outcome, Action<ScriptOp.TrekReturnTo>? returnTo, Combat.Battle? battle,
        Combat.Combatant? combatant)
    {
        // An event no trigger is on does nothing at all: no ops made, no random number drawn (the battle's events are fired every round).
        if (!_byEvent.Contains(name))
            return (null, 0);
        // Skill checks roll from the world stream as a script's do, and honour the random flag, but none is kept.
        var ops = new ScriptOps(game.Flags, game, game.Random.World, game.StateFlagsRecord.RandomSkillChecks, host);
        var inBattle = GameEvents.InBattle.Contains(name);
        var inPlace = inBattle || GameEvents.InPlace.Contains(name);
        var blow = battle?.Blow;
        var call = CallOf(name, subject, outcome, text, battle, combatant);
        var wentOff = 0;
        foreach (var trigger in _byEvent[name])
        {
            if (trigger.Subject is { } about && about != subject)
                continue;
            // A loss an earlier trigger has spared reads as spared to the rest.
            var now = name == BattleEvents.Lost && battle is { Spared: true } ? BattleOutcome.Spared : outcome;
            // And a blow's damage as an earlier trigger left it.
            call = call with { Outcome = now, Damage = blow?.Damage };
            if (trigger.If is { } conditions && !conditions.All(c => Holds(game, ops, subject, now, text, battle, combatant, c, call)))
                continue;
            wentOff++;
            foreach (var op in trigger.Do)
            {
                // A handler's ops are carried out as the trigger's own, in its place among them.
                IReadOnlyList<ScriptOp> asked = op is ScriptOp.Lua lua ? game.Lua.Run(lua, call).Ops : [op];
                foreach (var one in asked)
                {
                    if (TakesOver(one))
                    {
                        if (!inPlace)
                            return (one, wentOff);
                        warn($"{trigger.Id}: {one.Name} can't take over on {name}, and is passed over.");
                        continue;
                    }
                    if (inBattle && (one.Use & OpUse.InBattle) == 0)
                    {
                        warn($"{trigger.Id}: {one.Name ?? "an op this build doesn't know"} can't run on {name}, inside a battle, and is passed over.");
                        continue;
                    }
                    if (BattleEvents.Refuses(one, name) is { } refused)
                    {
                        warn($"{trigger.Id}: {refused} It's passed over.");
                        continue;
                    }
                    Apply(game, ops, trigger.Id.ToString(), trigger.On, one, warn, show, returnTo, battle);
                }
            }
        }
        return (null, wentOff);
    }


    /// <summary>
    /// Does ops that no event is behind, a menu's of a mod's own, as a trigger's are done, where its conditions hold: up to one that takes over from trek, which is handed back.
    /// </summary>
    /// <param name="who">Whose they are, for what can't be done to be said of.</param>
    /// <returns>What takes over, whether any of it couldn't be done, and whether the conditions held.</returns>
    public (ScriptOp? TakeOver, bool IsWrong, bool IsMet) Do(GameState game, string who, IReadOnlyList<ScriptOp>? conditions, IReadOnlyList<ScriptOp> todo, Lua.LuaCall call, Action<string> warn, IScriptHost? host,
        Action<string>? show)
    {
        var ops = new ScriptOps(game.Flags, game, game.Random.World, game.StateFlagsRecord.RandomSkillChecks, host);
        var isWrong = false;
        if (conditions is not null && !conditions.All(c => Holds(game, ops, null, BattleOutcome.None, null, null, null, c, call)))
            return (null, false, false);
        foreach (var op in todo)
        {
            IReadOnlyList<ScriptOp> asked = [op];
            if (op is ScriptOp.Lua lua)
            {
                var ran = game.Lua.Run(lua, call);
                (asked, isWrong) = (ran.Ops, isWrong || !ran.Completed);
            }
            foreach (var one in asked)
            {
                if (TakesOver(one))
                    return (one, isWrong, true);
                if (BattleEvents.Refuses(one, null) is { } refused)
                    Warn($"{who}: {refused} It's passed over.");
                else
                    Apply(game, ops, who, "a menu's command", one, Warn, show, null, null);
            }
        }
        return (null, isWrong, true);

        void Warn(string text)
        {
            isWrong = true;
            warn(text);
        }
    }

    /// <summary>
    /// A <see cref="FireEvent"/> on <paramref name="game"/>'s triggers, for a window or trek's notice: the ops' sounds go to
    /// <paramref name="host"/>, and what can't be done to <paramref name="warn"/>.
    /// </summary>
    public FireEvent InPlace(GameState game, Action<string> warn, IScriptHost? host = null) =>
        (name, subject, show) => Fire(game, name, subject, warn, host, show);

    private static BattleSide? Side(Combat.Combatant? c) => c is null ? null : c.Hostile ? BattleSide.Enemies : BattleSide.Party;

    /// <summary>Whether an op takes over from trek, so <see cref="GameSession"/> carries it out.</summary>
    public static bool TakesOver(ScriptOp op) =>
        op is ScriptOp.CinematicPlay or ScriptOp.StartScript or ScriptOp.CreditsRoll or ScriptOp.GameOver;

    /// <summary>
    /// Evaluates a condition as a script's If or Case does (<see cref="ScriptOps.Condition"/>): it holds when the value is in
    /// its range, or exactly 1. A check of what the event is about looks at <paramref name="subject"/>, and a battle's outcome at
    /// <paramref name="outcome"/>. Anything but a check never holds.
    /// </summary>
    private static bool Holds(GameState game, ScriptOps ops, RecordId? subject, BattleOutcome outcome, string? text, Combat.Battle? battle,
        Combat.Combatant? combatant, ScriptOp condition, Lua.LuaCall call)
    {
        if (condition is not ScriptOp.Check check)
            return false;
        var value = check switch
        {
            // A handler's problems are the Lua host's to report (LuaHost.Warn).
            ScriptOp.Lua lua => game.Lua.Run(lua, call with { Place = OpUse.Condition }).Value,
            ScriptOp.CheckSubjectKind kind =>
                subject is { } id && game.Plugins.TryGet<ItemRecord>(id) is { } item && item.Kind == kind.Kind ? 1 : 0,
            ScriptOp.CheckOutcome ended => outcome != BattleOutcome.None && ended.Outcome == outcome ? 1 : 0,
            ScriptOp.CheckName typed => text is not null && typed.Text == text ? 1 : 0,
            ScriptOp.CheckRound => battle?.Round ?? 0,
            ScriptOp.CheckSubjectSide side => combatant is { } c && c.Hostile == (side.Side == BattleSide.Enemies) ? 1 : 0,
            ScriptOp.CheckEnemy enemy => battle?.Combatants.Count(c => c.Hostile && c.Entity == enemy.Entity && !c.Sheet.IsDead && !c.Gone && !c.Freed) ?? 0,
            ScriptOp.CheckEncounter encounter => battle is not null && battle.Setup.EncounterFlag == encounter.Flag ? 1 : 0,
            ScriptOp.CheckDamage => battle?.Blow?.Damage ?? 0,
            ScriptOp.CheckStriker striker => battle?.Blow is { } landing && landing.Striker.Entity == striker.Entity ? 1 : 0,
            ScriptOp.CheckHitsTaken => combatant?.HitsTaken ?? 0,
            _ => ops.Condition(check),
        };
        return check.Holds(value);
    }

    /// <summary>
    /// Does an op on the game's state: one a node's effect runs (<see cref="ScriptOps.Effect"/>), or a True Name, which the
    /// member's sheet keeps and a save with it, a member's heal or stat put back, a message, shown where the event was fired, where
    /// trek comes back, handed to <paramref name="returnTo"/>, or what the battle the event is fired in is asked
    /// (<paramref name="battle"/>), which it reads as the firing returns.
    /// </summary>
    private static void Apply(GameState game, ScriptOps ops, string who, string on, ScriptOp op, Action<string> warn, Action<string>? show,
        Action<ScriptOp.TrekReturnTo>? returnTo, Combat.Battle? battle)
    {
        switch (op)
        {
            case ScriptOp.PartyAddExperience { Member: null } each:
                // Each member, as !cheater gives it (Cheats.Cheater, 0x8003EE28, Character.AddExp on each slot).
                foreach (var member in game.Party.Members.ToList())
                    ops.Effect(each with { Member = member.Entity });
                break;
            case ScriptOp.CharacterRaise raise when battle?.Joining is { } joining:
                if (raise.Entity is { } named && named != joining.Entity)
                    warn($"{who}: {op.Name} on {on} raises only the enemy joining, {joining.Entity}, not {named}, and is passed over.");
                else if (joining.Raise(raise, game.Plugins.TryGet<SpellRecord>) is { } wrong)
                    warn($"{who}: {wrong}, and is passed over.");
                break;
            case ScriptOp.CharacterRaise raise when ScriptOps.RaisesLevel(raise):
                warn($"{who}: a member's Level follows their experience, so {op.Name} of it is passed over.");
                break;
            case ScriptOp.CharacterRaise raise:
                // Nothing for someone not in the party, as party.addExperience.
                if (((IScriptWorld)game).Member(raise.Entity)?.Raise(raise, game.Plugins.TryGet<SpellRecord>) is { } problem)
                    warn($"{who}: {problem}, and is passed over.");
                break;
            case var _ when ScriptOps.ChangesState(op):
                ops.Effect(op);
                break;
            case ScriptOp.PartyLearnTrueName name:
                if (game.Party.Get(name.Member) is { } character)
                    character.TrueName = true;
                break;
            case ScriptOp.PartyHeal heal:
                if (game.Party.Get(heal.Member) is { } healed)
                    healed.Heal(healed.MaxHp - healed.Hp);
                break;
            case ScriptOp.PartyRestoreStat restore:
                if (Stat.TryOf(restore.Stat) is not { } stat)
                    warn($"{who}: party.restoreStat names {restore.Stat}, which isn't a stat the core plays.");
                else if ((restore.Member is { } member ? game.Party.Get(member) : game.Party.Leader) is { } restored)
                    restored.Stats.ChangeCurrent(stat, restored.Stats.RawBase(stat) - restored.Stats.Current(stat));
                break;
            case ScriptOp.TrekReturnTo place:
                if (returnTo is not null)
                    returnTo(place);
                else
                    warn($"{who}: trek.returnTo on {on}, after which trek doesn't come back, is passed over.");
                break;
            case ScriptOp.MessageShow message:
                if (show is not null)
                    show(message.Text);
                else
                    warn($"{who}: message.show has nowhere to show its text on {on}.");
                break;
            case ScriptOp.BattleHeal or ScriptOp.BattleLockLine or ScriptOp.BattleVictoryLine or ScriptOp.BattleSpare or ScriptOp.BattleHold
                or ScriptOp.BattleDamage or ScriptOp.BattleKeelOver or ScriptOp.BattleAura or ScriptOp.BattleInterrupt
                or ScriptOp.BattleSeek when battle is null:
                warn($"{who}: {op.Name} on {on} has no battle to act on, and is passed over.");
                break;
            case ScriptOp.BattleDamage or ScriptOp.BattleKeelOver when battle!.Blow is null:
                warn($"{who}: {op.Name} on {on} has no blow about to land to act on, and is passed over.");
                break;
            case ScriptOp.BattleDamage { Amount: < 1 or > 255 } damage:
                warn($"{who}: battle.damage of {damage.Amount} isn't 1 to 255 hit points, and is passed over.");
                break;
            case ScriptOp.BattleDamage damage:
                battle!.Blow!.SetDamage(damage.Amount);
                break;
            case ScriptOp.BattleKeelOver:
                battle!.Blow!.KeelsOver = true;
                break;
            case ScriptOp.BattleHeal heal:
                if (!battle!.Heal(heal.Member, heal.Amount))
                    warn($"{who}: battle.heal finds {heal.Member?.ToString() ?? "the party's leader"} fallen or not fighting, and heals no one.");
                break;
            case ScriptOp.BattleLockLine line:
                battle!.LockLine(line.Text, line.Speaker);
                break;
            case ScriptOp.BattleVictoryLine victory:
                battle!.SetVictoryLine(victory.Text);
                break;
            case ScriptOp.BattleSpare spare:
                battle!.Spare(spare.Wakes);
                break;
            case ScriptOp.BattleHold hold:
                battle!.HoldFor(hold.Frames);
                break;
            case ScriptOp.BattleAura aura:
                if (!battle!.AskAura(aura.Entity, aura.Squared))
                    warn($"{who}: battle.aura finds no {aura.Entity} with an aura standing in the battle, and hurts no one.");
                break;
            case ScriptOp.BattleInterrupt { Frames: < 0 } end:
                warn($"{who}: battle.interrupt holds {end.Frames} frames, which isn't 0 or more, and is passed over.");
                break;
            case ScriptOp.BattleInterrupt end:
                if (!battle!.AskEnd(end))
                    warn($"{who}: battle.interrupt finds no {end.Entity} in the battle, and is passed over.");
                break;
            case ScriptOp.BattleSeek seek:
                if (!battle!.SeekJoining(seek.Target))
                    warn($"{who}: battle.seek has no enemy joining to set walking, and is passed over.");
                break;
            default:
                warn($"{who}: {op.Name ?? "an op this build doesn't know"} isn't an op a trigger can run.");
                break;
        }
    }
}
