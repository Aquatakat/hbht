using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// The rules <see cref="PluginSet.Validate"/> checks each record by, in the order it reports them: these, then each type group's own.
/// </summary>
internal static class RecordRules
{
    /// <summary>Every rule class's <c>Problems</c>, in the order their problems are reported.</summary>
    public static readonly Func<object?, PluginSet, IEnumerable<(string Path, string Message)>>[] All =
    [
        Problems, AiRules.Problems, WandererRules.Problems, BattleNumberRules.Problems, BattleSetupRules.Problems,
        CombatVisualRules.Problems, SheetRules.Problems, MagicKindRules.Problems, TradeRules.Problems, WorldRules.Problems,
        SkillUseRules.Problems, AnimationRules.Problems, HandRules.Problems, HeadRules.Problems, FaceRules.Problems, ShotRules.Problems, SequenceRules.Problems, ReplacedRules.Problems, FontRules.Problems, MenuRules.Problems, SettingRules.Problems,
    ];

    /// <summary>
    /// What a skill's actions ask of their fields together (docs/systems/characters.md#skill-actions): a place to be offered, a target or a craft but
    /// not both, a check the user makes, Stamina of their own paid first, effects to land, a performance its user's alone in the battle,
    /// and a stat to restore chosen only in the Party tab.
    /// </summary>
    private static IEnumerable<(string Path, string Message)> SkillActionRules(SkillRecord skill)
    {
        var actions = skill.Actions ?? [];
        foreach (var action in actions)
        {
            var at = $"actions[{action.Key}]";
            var effects = action.Effects ?? [];
            if (action.Places == SkillActionPlaces.None)
                yield return ($"{at}.in", "An action is offered in the Party tab (Menu), the battle (Battle) or both.");
            if (action.Craft is not null)
            {
                if (action.Places != SkillActionPlaces.Menu)
                    yield return ($"{at}.in", "A craft is offered in the Party tab alone.");
                if (action.Target is not null || effects.Count > 0 || action.Check is not null || action.Uses is not null
                    || action.Stamina is not null || action.Offered is not null)
                    yield return ($"{at}.craft", "A craft makes its skill's recipes by the skill's craft check: it has no target, effects, check, uses or Stamina of its own.");
                continue;
            }
            if (action.Target is null)
                yield return ($"{at}.target", "An action that isn't a craft is used at someone.");
            if (effects.Count == 0)
                yield return ($"{at}.effects", "An action that isn't a craft does something: it has effects.");
            if (action.Check is { } check)
            {
                if (check.Who != SkillCheckWho.Chosen)
                    yield return ($"{at}.check.who", "An action's check is made by the member who uses it: Chosen.");
                if (check.Summed || check.Inverted || check.SecondRoll is not null || check.Forgotten)
                    yield return ($"{at}.check", "An action's check is the user's roll against their total: not summed, inverted, rolled twice or forgotten.");
            }
            if (action.Stamina is { Paid: StaminaPaid.OnPass })
                yield return ($"{at}.stamina.paid", "An action's own Stamina is paid before its check (First); its check's may be paid on a pass.");
            var performance = effects.OfType<PerformanceEffect>().Any();
            if (performance && (action.Target != ActionTarget.Self || action.Places != SkillActionPlaces.Battle || effects.Count > 1))
                yield return ($"{at}.effects", "A performance is a battle action's alone, used on its user, with no other effect.");
            if (!performance && action.Target == ActionTarget.Self)
                yield return ($"{at}.target", "Only a performance is used on its user; an action that heals is used at an ally.");
            if (effects.OfType<RestoreStatEffect>().Any(r => r.Stats.Count != 1) && action.Places.HasFlag(SkillActionPlaces.Battle))
                yield return ($"{at}.in", "The battle can't ask which stat to restore: an action that chooses one is the Party tab's alone.");
        }
    }

    /// <summary>
    /// What a record's type asks of its fields together, which their shapes alone can't say: a weapon's own fields on a weapon alone
    /// (docs/systems/items.md#the-records), an entity's combat traits and free training only with a sheet and training as another only without one (docs/systems/characters.md#the-records),
    /// each script or trigger op where it can run, a camera move with one target, and a range only on a trigger's condition
    /// (docs/systems/scripts.md#the-format), a check flag's check one a formula can read (ADR 0046), a step table that rises from 0 and no Stamina or summed levels on a check the party makes together (docs/systems/characters.md#skill-checks),
    /// skill actions the core can carry out (docs/systems/characters.md#skill-actions), and hitting formulas it can evaluate, with a stat's tiers rising (docs/systems/combat-actions.md#an-attack).
    /// An AI record's, and an AI named where it's named, are <see cref="AiRules"/>' (docs/systems/combat-ai.md#the-ai-record).
    /// A wanderers record's, and the wanderers an npc or encounter plays by, are <see cref="WandererRules"/>' (docs/systems/wanderers.md#wandering-noticing-and-chasing).
    /// A lock check's levels and a skill action's words are <see cref="SkillUseRules"/>' (docs/systems/characters.md#skill-actions).
    /// A battle's numbers, on the combat, stat, magic, skill and loot records, are <see cref="BattleNumberRules"/>' (docs/systems/combat.md#a-turn).
    /// A battle's visuals, a flask's skill and the weapon skills that strike in melee are <see cref="CombatVisualRules"/>' (docs/systems/combat-actions.md#what-the-bodies-hold).
    /// Containers', items' charges and batteries, and shops' numbers are <see cref="TradeRules"/>' (docs/systems/items.md).
    /// The calendar's, a new game's date, a camp's hours, the title's, the help script's and the thunder's are <see cref="WorldRules"/>' (docs/systems/weather.md#the-calendar).
    /// A cinematic's shot has the music go on only from a shot before it, with none of its own (docs/systems/cinematics.md#music-across-cuts).
    /// A composed shot's, and a cinematic's that plays one, are <see cref="ShotRules"/>' (docs/systems/cinematics.md#composed-shots).
    /// A menu's elements and styles, a menu style's looks, a menu look's numbers and the menus the game record names are <see cref="MenuRules"/>' (docs/systems/menus.md#what-validation-refuses).
    /// A mod's own sound's file, volume and loop are <see cref="SequenceRules"/>' (docs/systems/audio.md#a-mods-own-sounds).
    /// A new game's leader is an entity who can fight and walk the world (ADR 0049), and the player's sphere has a size (docs/systems/movement.md).
    /// </summary>
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        if (record is EntityRecord { Body.TrekRadius: not > 0 })
            yield return ("body.trekRadius", "The player's sphere needs a size: a trek radius is above 0.");
        if (record is EntityRecord { Body: { } body })
        {
            if (body.HeadScale is not (null or > 0))
                yield return ("body.headScale", "A head is more than 0 times its own size.");
            if (body.HeldScale is not (null or > 0))
                yield return ("body.heldScale", ScriptOp.ActorHold.NoSize);
        }
        switch (record)
        {
            case FlagRecord { Formula: { } formula }:
                if (formula.Kind != FlagFormulaKind.Check)
                {
                    if (formula.Check is not null)
                        yield return ("formula.check", $"Only a formula of the kind Check has a check, and this is a {formula.Kind}.");
                    break;
                }
                if (formula.Operation is not (FlagOperation.Equal or FlagOperation.Greater or FlagOperation.Less or FlagOperation.NotEqual))
                    yield return ("formula.op", $"A check is compared with the operand, and {formula.Operation} compares nothing.");
                if (formula.Inputs.Count > 0)
                    yield return ("formula.inputs", "A check flag reads its check alone, so it has no inputs.");
                if (formula.Check is not { } reads)
                {
                    yield return ("formula.check", "A formula of the kind Check needs its check.");
                    break;
                }
                foreach (var problem in OpRules(reads, OpUse.Formula, "a flag's formula"))
                    yield return ("formula.check", problem);
                if (reads is ScriptOp.Check { Between: not null })
                    yield return ("formula.check", "A formula's condition has no between, as it compares with its operand.");
                break;
            case MapSetRecord { MinPlayerRadius: not null and not > 0 }:
                yield return ("minPlayerRadius", "The smallest the player's sphere can be is above 0; leave it out for no floor.");
                break;
            case ItemRecord { Kind: ItemKind.Weapon, Weapon: null }:
                yield return ("weapon", "A weapon needs its weapon fields.");
                break;
            case ItemRecord { Weapon: not null } item when item.Kind != ItemKind.Weapon:
                yield return ("weapon", $"Only a weapon has weapon fields, and this is a {item.Kind}.");
                break;
            case EntityRecord { Sheet: null } entity:
                if (entity.Combat is not null)
                    yield return ("combat", "An entity with no sheet can't fight, so it has no combat traits.");
                if (entity.TrainsFree)
                    yield return ("trainsFree", "An entity with no sheet can't train anyone.");
                if (entity.Member is not null)
                    yield return ("member", "An entity with no sheet can't join the party.");
                break;
            case NewGameRecord start:
                if (start.Leader.Type == RecordTypes.Entity && set.TryGet<EntityRecord>(start.Leader) is { } leader && (leader.Sheet is null || leader.Body is null))
                    yield return ("leader", $"The party's leader fights and walks the world, so {start.Leader} needs a sheet and a body.");
                break;
            case EntityRecord { Sheet: not null, TrainsAs: not null }:
                yield return ("trainsAs", "An entity with a sheet teaches from its own, so it trains as no one else.");
                break;
            case ScriptRecord script:
                if (script.Nodes.Count > 0 && !script.Nodes.Any(n => n.Index == 0))
                    yield return ("nodes", "A script starts at node 0, and this one has none.");
                foreach (var node in script.Nodes)
                {
                    var at = $"nodes[{PositionalLists.NameOf(node) ?? node.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)}]";
                    for (var i = 0; i < (node.Setup?.Count ?? 0); i++)
                    {
                        foreach (var problem in OpRules(node.Setup![i], OpUse.Setup, "a node's setup").Concat(LuaRules(node.Setup[i], set, false)))
                            yield return ($"{at}.setup[{i}]", problem);
                    }
                    if (node.Condition is { } condition)
                    {
                        foreach (var problem in OpRules(condition, OpUse.Condition, "a node's condition").Concat(LuaRules(condition, set, true)))
                            yield return ($"{at}.condition", problem);
                        if (node.Kind != ScriptNodeKind.If && condition is ScriptOp.Check { Between: not null })
                            yield return ($"{at}.condition", "Only a test, a trigger's condition and what stops a call have a between; a Case's links select by theirs.");
                    }
                    if (node.Effect is { } effect)
                    {
                        foreach (var problem in OpRules(effect, OpUse.Effect, "a node's effect").Concat(LuaRules(effect, set, false)))
                            yield return ($"{at}.effect", problem);
                        if (effect is ScriptOp.CharacterRaiseStat { Stat: var stat } && stat == Level)
                            yield return ($"{at}.effect", LevelRaised);
                        foreach (var (field, problem) in CallRules(script, node, effect, set))
                            yield return ($"{at}.effect{field}", problem);
                    }
                }
                foreach (var problem in TrackRules.Of(script, set))
                    yield return problem;
                break;
            case ChunkRecord chunk:
                if (ChunkRecord.PlaceOf(chunk.Id) is { } place && place != (chunk.MapSet, chunk.Row, chunk.Column))
                    yield return ("", $"A base chunk's ID names its cell, and this one's names {place.MapSet} {ChunkRecord.NameOf(place.Row, place.Column)}.");
                foreach (var o in chunk.Objects)
                {
                    if (o is TeleporterObject { Destination: null, Arrival: null })
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}]", "A teleporter needs a destination or an arrival.");
                    else if (o is TeleporterObject { Destination: { } to, Arrival: { } arrival } && ChunkRecord.ChunkOf(arrival) != to)
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}]", $"The teleporter's arrival is in {ChunkRecord.ChunkOf(arrival)}, not its destination {to}.");
                    if (o is NpcObject { Pose: { } pose })
                    {
                        foreach (var (name, share) in new[] { ("start", pose.Start), ("stop", pose.Stop) })
                        {
                            if (share is < 0 or > 1 || share is { } s && !float.IsFinite(s))
                                yield return ($"objects[{ChunkRecord.KeyOf(o)}].pose.{name}", "It's a share of the animation, from 0, its start, to 1, its end.");
                        }
                        if (pose.Stop <= pose.From)
                            yield return ($"objects[{ChunkRecord.KeyOf(o)}].pose.stop", $"It has to be after the start, {pose.From.ToString(System.Globalization.CultureInfo.InvariantCulture)}. To hold them still, leave it out.");
                    }
                    if (o.Unlisted && o.Cells is not null)
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}].cells", "An object listed in no cell has no cells.");
                    else if (o.Cells is { } cells && (chunk.Grid is not { } grid || cells.Any(c => c < 0 || c >= grid.Columns * grid.Rows)))
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}].cells",
                            chunk.Grid is null ? "A chunk without a grid has no cells." : $"The grid's cells are 0 to {chunk.Grid.Columns * chunk.Grid.Rows - 1}.");
                }
                break;
            case CinematicRecord cinematic:
                for (var i = 0; i < cinematic.Shots.Count; i++)
                {
                    if (!cinematic.Shots[i].MusicGoesOn)
                        continue;
                    if (i == 0)
                        yield return ("shots[0].musicGoesOn", "The first shot has none before it whose music could go on.");
                    if (cinematic.Shots[i].Music is not null)
                        yield return ($"shots[{i}].musicGoesOn", "A shot starts music of its own or has the last shot's go on, not both.");
                }
                break;
            case CombatRecord { Hitting: null }:
                yield return ("hitting", "A battle needs the hitting rules: each attack's chance and damage, the shield defence and protection.");
                break;
            case CombatRecord { Hitting: { } hitting }:
                foreach (var problem in HittingRules.Problems(hitting))
                    yield return problem;
                break;
            case StatRecord { Tiers: { } tiers } when tiers.Zip(tiers.Skip(1)).Any(p => p.First >= p.Second):
                yield return ("tiers", "A stat's tiers rise, each above the one before.");
                break;
            case ProgressionRecord progression when progression.Steps is not [0, ..]
                || progression.Steps.Zip(progression.Steps.Skip(1)).Any(p => p.First >= p.Second):
                yield return ("steps", "The step table rises from a margin of 0, each step's least margin above the one before.");
                break;
            case SkillRecord skill:
                foreach (var (use, check) in new[]
                {
                    ("script", skill.Checks?.Script), ("lock", skill.Checks?.Lock), ("trap", skill.Checks?.Trap),
                    ("harvest", skill.Checks?.Harvest), ("secretDoor", skill.Checks?.SecretDoor), ("craft", skill.Checks?.Craft),
                    ("ambush", skill.Checks?.Ambush), ("barter", skill.Checks?.Barter), ("appraise", skill.Checks?.Appraise),
                })
                {
                    if (check is { Who: SkillCheckWho.Party, Stamina: not null })
                        yield return ($"checks.{use}.stamina", "The party together pays no Stamina: only a member who makes a check does.");
                    if (check is { Summed: true } && check.Who != SkillCheckWho.Party)
                        yield return ($"checks.{use}.summed", "Only the party together sums its levels.");
                }
                foreach (var (path, message) in SkillActionRules(skill))
                    yield return (path, message);
                break;
            case TriggerRecord trigger:
                for (var i = 0; i < (trigger.If?.Count ?? 0); i++)
                {
                    foreach (var problem in OpRules(trigger.If![i], OpUse.Condition | OpUse.EventCondition, "a trigger's if").Concat(LuaRules(trigger.If[i], set, true)))
                        yield return ($"if[{i}]", problem);
                }
                for (var i = 0; i < trigger.Do.Count; i++)
                {
                    foreach (var problem in OpRules(trigger.Do[i], OpUse.Trigger, "a trigger's do").Concat(LuaRules(trigger.Do[i], set, false)))
                        yield return ($"do[{i}]", problem);
                    if ((trigger.Do[i].Use & OpUse.Trigger) != 0 && (trigger.Do[i].Use & OpUse.InBattle) == 0 && BattleEvents.All.Contains(trigger.On))
                        yield return ($"do[{i}]", $"{trigger.Do[i].Name} can't run on {trigger.On}, inside a battle: only an op that changes nothing the battle plays with can.");
                    if (BattleEvents.Refuses(trigger.Do[i], trigger.On) is { } refused)
                        yield return ($"do[{i}]", refused);
                    if (trigger.Do[i] is ScriptOp.BodySize { Problem: { } size })
                        yield return ($"do[{i}]", size);
                    if (trigger.Do[i] is ScriptOp.CharacterRaiseStat { Stat: var stat } && stat == Level && trigger.On != BattleEvents.Joining)
                        yield return ($"do[{i}]", LevelRaised);
                }
                break;
        }
    }

    /// <summary>
    /// What's wrong with a <c>lua</c> op (docs/systems/lua.md): a file that isn't named as one, isn't there or doesn't compile, a handler
    /// that isn't a name, and a range outside a trigger's condition. What the handler touches is checked as it runs, against the
    /// op's reads and writes, whose records the references' check finds.
    /// </summary>
    /// <param name="condition">Whether the op is a condition, where a trigger's may have a range.</param>
    internal static IEnumerable<string> LuaRules(ScriptOp op, PluginSet set, bool condition)
    {
        if (op is not ScriptOp.Lua lua)
            yield break;
        // One that's still to be given either has one thing to say, not two.
        if (lua.File.Length == 0 || lua.Handler.Length == 0)
            yield return $"It doesn't say which {(lua.File.Length == 0 ? "file's function" : "function")} it calls.";
        if (lua.File.Length > 0 && set.Lua.Get(lua.File).Problem is { } problem)
            yield return problem;
        if (lua.Handler.Length > 0 && !LuaFiles.IsHandlerName(lua.Handler))
            yield return $"\"{lua.Handler}\" isn't a name a Lua file can give a function.";
        if (lua.Between is not null && !condition)
            yield return "Only a condition has a between.";
    }

    /// <summary>
    /// What's wrong with a node's call of another script (docs/systems/scripts.md#calling-a-script): on anything but a line, as a menu's and a case's effect runs before they show and a test's
    /// before it asks, or of a script that can't play where this one does.
    /// </summary>
    private static IEnumerable<(string Field, string Problem)> CallRules(ScriptRecord script, ScriptNode node, ScriptOp effect, PluginSet set)
    {
        if (effect is not ScriptOp.ScriptCall call)
            yield break;
        if (node.Kind != ScriptNodeKind.Line)
            yield return ("", $"Only a line runs another script, as it's left, and this is {(node.Kind == ScriptNodeKind.If ? "a test" : $"a {node.Kind.ToString().ToLowerInvariant()}")}: put a line before it that does.");
        for (var i = 0; i < call.Scripts.Count; i++)
        {
            if (call.Scripts[i] is { Type: RecordTypes.Script } id && set.TryGet<ScriptRecord>(id) is { } called && !ScriptRecord.CanCall(script.Mode, called.Mode))
                yield return ($".scripts[{i}]", $"A {Named(script.Mode)} can't run a {Named(called.Mode)}, which {id} is: only one of its own kind{(script.Mode == ScriptMode.Cutscene ? ", or a conversation" : "")}.");
        }
        if (call.StopWhen is not { } stop)
            yield break;
        foreach (var problem in OpRules(stop, OpUse.Condition, "a call's stopWhen").Concat(LuaRules(stop, set, true)))
            yield return (".stopWhen", problem);
    }

    internal static string Named(ScriptMode mode) => mode switch { ScriptMode.Cutscene => "cut-scene", ScriptMode.Help => "help menu", _ => mode.ToString().ToLowerInvariant() };

    /// <summary>The Level's stat record.</summary>
    private static readonly RecordId Level = RecordId.Decimal(RecordTypes.Stat, 6);

    private const string LevelRaised = "A member's Level follows their experience, so party.addExperience raises it; character.raiseStat raises only a joining enemy's.";

    /// <summary>What's wrong with an op where it is: it can't run there, or a camera move doesn't say where to.</summary>
    internal static IEnumerable<string> OpRules(ScriptOp op, OpUse place, string where)
    {
        if (op.Use == OpUse.None)
            yield return $"{where} has an op this build doesn't know, which does nothing.";
        else if ((op.Use & place) == 0)
            yield return $"{op.Name} can't run in {where}" + ((op.Use & OpUse.Trigger) == 0 && place == OpUse.Trigger
                ? ": it needs a stage, an actor or a running script." : ".");
        if (place != OpUse.Setup && place != OpUse.Condition && place != OpUse.Effect && op.NamedByPlace is { } who)
            yield return $"{who} is someone's place in a script, which {where} has none of: name an entity.";
        if (op is ScriptOp.CameraMove move && (move.Mark is null) == (move.Entity is null))
            yield return $"{op.Name} needs a mark or an entity, and not both.";
        switch (op)
        {
            case ScriptOp.MenuSet { Value: null or "" }:
                yield return "It doesn't say which of the menu's values it sets.";
                break;
            case ScriptOp.MenuSet { To: not null, Rows: not null }:
                yield return $"{op.Name} sets a value to something, or a list to its rows, and not both.";
                break;
            case ScriptOp.BattleSpare { Wakes: < 0 or >= 24 }:
                yield return "The party wakes at an hour of the day, 0 to 23.";
                break;
            case ScriptOp.BattleHold { Frames: < 0 }:
                yield return "A battle holds its field 0 frames or more.";
                break;
            case ScriptOp.BattleHeal { Amount: < 1 }:
                yield return "A heal is of 1 hit point or more, or with no amount in full.";
                break;
            case ScriptOp.BattleDamage { Amount: < 1 or > 255 }:
                yield return "A blow takes 1 to 255 hit points.";
                break;
            case ScriptOp.BattleInterrupt { Frames: < 0 }:
                yield return "A battle holds its field 0 frames or more.";
                break;
            case ScriptOp.BattleInterrupt { Text: not null, Frames: null }:
                yield return "With no frames the battle leaves at once, so its text would never be seen.";
                break;
            case ScriptOp.CharacterRaise raise when (raise.By is null) == (raise.To is null):
                yield return $"{op.Name} needs a by or a to, and not both.";
                break;
            case ScriptOp.CharacterRaise { By: < 1 or > 255 } or ScriptOp.CharacterRaise { To: < 1 or > 255 }:
                yield return $"{op.Name} raises by, or to, 1 to 255.";
                break;
        }
    }
}
