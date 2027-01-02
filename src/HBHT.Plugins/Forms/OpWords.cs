using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What each op and effect is called, and what one does as a sentence with its fields' values in it: "Set flag: Maren asked for her bow". One that isn't here goes by
/// its name in the JSON and its fields in a row, so a new one reads too, only worse. And which ops can go where (<see cref="Allowed"/>).
/// </summary>
public static partial class OpWords
{
    // The name, then what the sentence goes on with: {field} is its value, and what's in [ ] is left out where a field in it has none.
    private static readonly FrozenDictionary<string, (string Name, string Goes)> Ops = new Dictionary<string, (string, string)>
    {
        ["camera.cutTo"] = ("Cut to", "[ mark {mark}][ {entity}'s eyes]"),
        ["camera.lookAt"] = ("Point the camera at", "[ mark {mark}][ {entity}][ and {and}][, {face}]"),
        ["camera.turnTo"] = ("Turn the camera to", "[ mark {mark}][ {entity}][ and {and}][, {face}][, over {ticks}]"),
        ["camera.moveTo"] = ("Move the camera to", "[ mark {mark}][ {entity}'s eyes][, over {ticks}]"),
        ["camera.follow"] = ("Follow with the camera", "[: {entity}]"),
        ["camera.goRound"] = ("Take the camera round", "[ mark {mark}][ {entity}][ and {and}][, by {degrees}°][, over {ticks}]"),
        ["camera.time"] = ("Set default camera move time", "[: {ticks}]"),
        ["camera.wait"] = ("Wait for the camera", ""),
        ["actor.spawn"] = ("Place actor", "[: {entity}][, at mark {mark}]"),
        ["actor.face"] = ("Turn actor", "[: {entity}][, to face mark {mark}]"),
        ["actor.fade"] = ("Fade actor", "[: {entity}][, to {alpha} of 255][, over {ticks}]"),
        ["actor.look"] = ("Make actor look", "[: {entity}][, at {at}][, at mark {mark}][, turned {turn}°][, nodding {nod}°][, tilted {tilt}°][, over {ticks}][, {eyesOnly}]"),
        ["actor.express"] = ("Change actor's face", "[: {entity}][, to {expression}][, {strength} of it][, over {ticks}]"),
        ["actor.walkTo"] = ("Walk actor", "[: {entity}][, to mark {mark}]"),
        ["actor.runTo"] = ("Run actor", "[: {entity}][, to mark {mark}]"),
        ["actor.animate"] = ("Animate actor", "[: {entity}][, {request}]"),
        ["actor.hold"] = ("Put an item in a hand", "[: {item}][, in {entity}'s][, at {scale} times its size]"),
        ["actor.putAway"] = ("Empty a hand", "[: {entity}'s]"),
        ["battle.addEnemy"] = ("Add an enemy to the battle", "[: {entity}]"),
        ["battle.arena"] = ("Choose the arena", "[: {arena}]"),
        ["battle.approach"] = ("Say how the battle is come to", "[: {approach}]"),
        ["battle.pace"] = ("Say the player's pace into the battle", "[: {pace}]"),
        ["battle.start"] = ("Start the battle", ""),
        ["battle.heal"] = ("Heal in the battle", "[: {member}][, by {amount}]"),
        ["battle.lockLine"] = ("Hold a line in the battle's log", "[: “{text}”]"),
        ["battle.victoryLine"] = ("Write the victory's line", "[: “{text}”]"),
        ["battle.spare"] = ("Spare the party", "[, who wake at {wakes}:00]"),
        ["battle.hold"] = ("Hold the field", "[ for {frames} frames]"),
        ["battle.damage"] = ("Change the blow", "[ to {amount} hit points]"),
        ["battle.keelOver"] = ("Have the struck keel over", ""),
        ["battle.aura"] = ("Work an aura", "[: {entity}'s]"),
        ["battle.interrupt"] = ("End the battle undecided", "[: “{text}”]"),
        ["battle.seek"] = ("Send the enemy after someone", "[: {target}]"),
        ["script.resetChoices"] = ("Offer every choice again", ""),
        ["script.end"] = ("End the script", ""),
        ["script.randomLine"] = ("Say a random line", "[ of {script}]"),
        ["script.call"] = ("Run script", "[: {scripts}][, about {about}]"),
        ["script.wait"] = ("Wait", "[ {ticks}]"),
        ["script.start"] = ("Start a cut-scene", "[: {scriptObject}]"),
        ["track.start"] = ("Start a side track", "[: “{track}”][, {script}]"),
        ["track.stop"] = ("Stop a side track", "[: “{track}”]"),
        ["track.signal"] = ("Give a signal", "[: “{signal}”]"),
        ["track.wait"] = ("Wait for", "[ the track “{track}”][ the signal “{signal}”]"),
        ["check.member"] = ("Is in the party", "[: {entity}]"),
        ["check.flag"] = ("Flag is set", "[: {flag}]"),
        ["check.skill"] = ("Skill check", "[: {skill}]"),
        ["check.item"] = ("The party has an item", "[: {item}]"),
        ["check.bestStat"] = ("The party's best stat", "[: {stat}]"),
        ["check.bestSkill"] = ("The party's best skill", "[: {skill}]"),
        ["check.world"] = ("Date, time or weather", "[: {value}]"),
        ["check.terrain"] = ("On a terrain", "[: {terrain}]"),
        ["check.worstStat"] = ("The party's worst stat", "[: {stat}]"),
        ["check.stat"] = ("A member's stat", "[: {member}'s][ {stat}]"),
        ["check.partySize"] = ("How many are in the party", ""),
        ["check.gold"] = ("The party's gold", ""),
        ["check.subjectKind"] = ("It's an item of a kind", "[: {kind}]"),
        ["check.outcome"] = ("How the battle ended", "[: {outcome}]"),
        ["check.name"] = ("The name typed", "[: “{text}”]"),
        ["check.round"] = ("The battle's round", ""),
        ["check.subjectSide"] = ("It's one of a side", "[: {side}]"),
        ["check.enemy"] = ("How many of an enemy stand", "[: {entity}]"),
        ["check.encounter"] = ("The battle's encounter flag", "[: {flag}]"),
        ["check.damage"] = ("What the blow takes", ""),
        ["check.striker"] = ("Who strikes the blow", "[: {entity}]"),
        ["check.hitsTaken"] = ("How many blows they've taken", ""),
        ["flag.set"] = ("Set flag", "[: {flag}]"),
        ["flag.clear"] = ("Clear flag", "[: {flag}]"),
        ["screen.dip"] = ("Dip to black and back", ""),
        ["party.addGold"] = ("Give gold", "[: {amount}]"),
        ["party.takeGold"] = ("Take gold", "[: {amount}]"),
        ["party.addItem"] = ("Give an item", "[: {item}]"),
        ["party.takeItem"] = ("Take an item", "[: {item}]"),
        ["party.addMember"] = ("Add a party member", "[: {entity}]"),
        ["party.removeMember"] = ("Remove a party member", "[: {entity}]"),
        ["party.campHeal"] = ("Camp", "[ for {hours} hours]"),
        ["party.addExperience"] = ("Give experience", "[: {amount}][, to {member}]"),
        ["party.learnTrueName"] = ("Learn a True Name", "[: {member}'s]"),
        ["party.heal"] = ("Heal in full", "[: {member}]"),
        ["party.restoreStat"] = ("Restore a stat", "[: {stat}][, {member}'s]"),
        ["sound.play"] = ("Play a sound", "[: {sound}]"),
        ["shop.open"] = ("Open a shop", "[: {keeper}'s]"),
        ["training.open"] = ("Open training", "[ with {trainer}]"),
        ["character.raiseStat"] = ("Raise a stat", "[: {stat}][, {entity}'s][, by {by}][, to {to}]"),
        ["character.raiseSkill"] = ("Raise a skill", "[: {skill}][, {entity}'s][, by {by}][, to {to}]"),
        ["character.raiseSpell"] = ("Raise a spell", "[: {spell}][, {entity}'s][, by {by}][, to {to}]"),
        ["character.raiseProtection"] = ("Raise protection", "[: {entity}'s][, by {by}][, to {to}]"),
        ["world.regate"] = ("Go by the flags again on the map", ""),
        ["world.showPlace"] = ("Show where the player is", ""),
        ["body.size"] = ("Change someone's size", "[: {entity}][, {scale} times][, head {head} times][, what they hold {held} times]"),
        ["player.jump"] = ("Let the player jump", ""),
        ["menu.open"] = ("Open a menu", "[: {menu}]"),
        ["menu.close"] = ("Close the menu", ""),
        ["menu.set"] = ("Set a menu's value", "[: {value}][ to {to}]"),
        ["cinematic.play"] = ("Play a cinematic", "[: {cinematic}]"),
        ["credits.roll"] = ("Roll the credits", ""),
        ["game.over"] = ("End the game", ""),
        ["message.show"] = ("Show a message", "[: “{text}”]"),
        ["trek.returnTo"] = ("Come back somewhere else", "[: {place}]"),
        ["lua"] = ("Call Lua", "[: {handler}][, in {file}]"),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, (string Name, string Goes)> Effects = new Dictionary<string, (string, string)>
    {
        ["stat"] = ("Change a stat", "[: {stat}][ by {amount}]"),
        ["skill"] = ("Change a skill", "[: {skill}][ by {amount}]"),
        ["protection"] = ("Change protection", "[ by {amount}]"),
        ["ward"] = ("Ward against a school", "[: {school}][, {amount}]"),
        ["aspect"] = ("Change aspect", "[: {becomes}]"),
        ["damage"] = ("Damage", "[: {elements}][, {diceCount} dice]"),
        ["damagePerRound"] = ("Damage each round", "[: {dice}]"),
        ["poison"] = ("Poison", "[: {amount} Endurance each round]"),
        ["healPerRound"] = ("Heal each round", "[: {amount}]"),
        ["heal"] = ("Heal", "[: {low} to {high}][: {amount}]"),
        ["immobilise"] = ("Immobilise", ""),
        ["charm"] = ("Charm", ""),
        ["fieldRadius"] = ("Change how far they can move", "[ by {amount}]"),
        ["morale"] = ("Change morale", "[ by {amount}]"),
        ["stamina"] = ("Change Stamina", "[ by {amount}]"),
        ["weather"] = ("Change the weather", ""),
        ["cure"] = ("End spells", "[: {spells}]"),
        ["dispel"] = ("Dispel a school", "[: {school}]"),
        ["partOfDay"] = ("Hold the time of day", "[: {part}]"),
        ["cheatDeath"] = ("Cheat death", "[: {amount}]"),
        ["reflect"] = ("Turn spells away", "[: {amount}]"),
        ["drainStat"] = ("Drain a stat", "[: {stats}][ by {dice}]"),
        ["banish"] = ("Banish", ""),
        ["flee"] = ("Leave the battle", ""),
        ["teleport"] = ("Teleport", ""),
        ["senseAura"] = ("Sense an aura", ""),
        ["revealPhase"] = ("Show the moon's or sun's phase", ""),
        ["blast"] = ("Burst", "[: {dice}]"),
        ["corrode"] = ("Corrode", "[: protection by {amount}][, {strength}]"),
        ["restoreStat"] = ("Restore stats", "[: {stats}][ by {amount}]"),
        ["performance"] = ("Perform", ""),
        ["lua"] = ("Call Lua", "[: {handler}]"),
    }.ToFrozenDictionary();

    /// <summary>An op's name in words: "Set flag" for <c>flag.set</c>.</summary>
    public static string Name(string op) => Ops.TryGetValue(op, out var words) ? words.Name
        : op.Split('.', 2) is [var of, var does] ? $"{FieldWords.Label(of)}: {FieldWords.Label(does).ToLowerInvariant()}" : FieldWords.Label(op);

    /// <summary>An effect's name in words: "Damage each round" for <c>damagePerRound</c>.</summary>
    public static string EffectName(string type) => Effects.TryGetValue(type, out var words) ? words.Name : FieldWords.Label(type);

    /// <summary>What an op or an effect does, by its fields' values in words, or null for one with no sentence here.</summary>
    internal static string? Sentence(Type type, string kind, Func<string, string?> field) => Of(type).TryGetValue(kind, out var words)
        ? words.Name + Parts().Replace(words.Goes, part =>
        {
            var missing = false;
            var said = Fields().Replace(part.Groups[1].Value, f =>
            {
                var value = field(f.Groups[1].Value);
                missing |= string.IsNullOrEmpty(value);
                return value ?? "";
            });
            return missing ? "" : said;
        })
        : null;

    // What a test that's either so or not asks, to follow "if". The rest are numbers, which a case goes by.
    private static readonly FrozenDictionary<string, string> Questions = new Dictionary<string, string>
    {
        ["check.flag"] = "{flag}",
        ["check.member"] = "{entity} is in the party",
        ["check.item"] = "the party has {item}",
        ["check.terrain"] = "the party is on {terrain}",
    }.ToFrozenDictionary();

    /// <summary>Whether a condition is either so or not, for a test to go by, or may be, as Lua's is. The others are numbers.</summary>
    public static bool IsQuestion(string op) => op == "lua" || Questions.ContainsKey(op);

    /// <summary>A condition that's either so or not as it would follow "if": "Maren asked for her bow" for a flag, which its name says. Null for one that's a number.</summary>
    public static string? Question(string op, Func<string, string?> field) =>
        Questions.TryGetValue(op, out var asks) ? Fields().Replace(asks, f => field(f.Groups[1].Value) ?? "nothing yet") : null;

    /// <summary>The fields each sentence asks for, for a test to look for them.</summary>
    internal static IEnumerable<(string Kind, string Field)> FieldsOf(Type type) =>
        Of(type).SelectMany(o => Fields().Matches(o.Value.Goes).Select(f => (o.Key, f.Groups[1].Value)));

    /// <summary>The ops or effects that have words here.</summary>
    internal static IEnumerable<string> Worded(Type type) => Of(type).Keys;

    private static FrozenDictionary<string, (string Name, string Goes)> Of(Type type) => type == typeof(ScriptOp) ? Ops : Effects;

    [GeneratedRegex(@"\[([^\]]*)\]")]
    private static partial Regex Parts();

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Fields();

    // ---- Which can go where ----------------------------------------------------------------------------------------------

    // One of each, with nothing in it: where it runs goes by its type alone.
    private static readonly FrozenDictionary<string, ScriptOp> Blank = RecordSchema.DerivedTypes(typeof(ScriptOp))
        .ToFrozenDictionary(d => d.Discriminator, d => (ScriptOp)RuntimeHelpers.GetUninitializedObject(d.Type));

    /// <summary>The ops that can go in a place, in the order the records list them.</summary>
    /// <param name="place">Where they'd run (<see cref="OpPlaceAttribute"/>).</param>
    /// <param name="on">The event, for a trigger's: an op that only some events allow is left out of the others'.</param>
    public static IReadOnlyList<string> Allowed(OpUse place, string? on = null) =>
        [.. RecordSchema.DerivedTypes(typeof(ScriptOp)).Select(d => d.Discriminator).Where(name => Refuses(name, place, on) is null)];

    /// <summary>Whether a side track can run an op (<see cref="ScriptOp.RunsBeside"/>). One no build knows does nothing either way.</summary>
    internal static bool RunsBeside(string op, OpUse place) => !Blank.TryGetValue(op, out var blank) || blank.RunsBeside(place);

    /// <summary>Why an op can't go in a place, or null where it can.</summary>
    public static string? Refuses(string op, OpUse place, string? on = null)
    {
        if (!Blank.TryGetValue(op, out var blank))
            return "It isn't an op the game knows.";
        if ((blank.Use & place) == 0)
            return $"“{Name(op)}” can't run here.";
        if ((place & (OpUse.Trigger | OpUse.EventCondition)) == 0 || on is null)
            return null;
        if ((place & OpUse.Trigger) != 0 && BattleEvents.All.Contains(on) && (blank.Use & OpUse.InBattle) == 0)
            return $"“{Name(op)}” can't run inside a battle.";
        return BattleEvents.Refuses(blank, on);
    }
}
