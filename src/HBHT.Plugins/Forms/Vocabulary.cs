using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A word a field may be (<see cref="OneOfAttribute"/>): what the JSON says, what a person would, and what it means.</summary>
public sealed record Word(string Value, string Label, string? Description);

/// <summary>The words that text in some fields is one of, by what the field says they are.</summary>
public static class Vocabulary
{
    /// <summary>The words there are, or an <see cref="ArgumentException"/> for a vocabulary there isn't.</summary>
    public static IReadOnlyList<Word> Of(string words) => words switch
    {
        "event" => [.. TriggerEvents.All.Select(e => new Word(e.Name, e.Label, e.When))],
        "effect" => [.. RecordSchema.DerivedTypes(typeof(Effect)).Select(e => new Word(e.Discriminator, FieldWords.Label(e.Discriminator), FieldWords.Plain(RecordSchema.Description(e.Type))))],
        "menuScreen" => [.. MenuModels.Screens.Select(s => new Word(s.Name, FieldWords.Label(s.Name), s.Description))],
        "menuList" => [.. MenuModels.All.SelectMany(m => m.Lists).Select(l => new Word(l.Name, FieldWords.Label(l.Name), l.Description))],
        // A command of several kinds of menu is one word.
        "menuCommand" => [.. MenuModels.All.SelectMany(m => m.Commands).GroupBy(c => c.Name).Select(c => new Word(c.Key, FieldWords.Label(c.Key), string.Join(" ", c.Select(k => k.Description).Distinct())))],
        _ => throw new ArgumentException($"There are no words called {words}.", nameof(words)),
    };
}

/// <summary>An event a trigger goes off on, as someone making one reads it: what the core fires is <c>GameEvents.All</c>, and a test holds the two together.</summary>
/// <param name="Name">What a trigger's <c>on</c> says.</param>
/// <param name="Label">What happens, in a few words.</param>
/// <param name="When">When it's fired, and what it's about.</param>
/// <param name="About">The record types what it's about may be, which a trigger's subject narrows it to; empty for an event about nothing.</param>
public sealed record TriggerEvent(string Name, string Label, string When, params IReadOnlyList<string> About);

/// <summary>Every event a trigger can go off on (docs/systems/events.md#the-events).</summary>
public static class TriggerEvents
{
    public static IReadOnlyList<TriggerEvent> All { get; } =
    [
        new("game.started", "A new game starts", "As a new game begins, before the player can move. It's about nothing."),
        new("script.ended", "A cut-scene ends", "As a cut-scene ends, once its flag is set. A conversation's end isn't one. It's about the script.", RecordTypes.Script),
        new("cinematic.ended", "A cinematic ends", "As a cinematic ends in the story, not one watched from the Theatre. It's about the cinematic.", RecordTypes.Cinematic),
        new("battle.ended", "A battle is over", "After a battle, however it ended (an outcome condition asks how), before the windows that follow it. It's about the battle's encounter flag.", RecordTypes.Flag),
        new("camp.started", "The party camps", "As the party makes camp, not ambushed, and is healed. It's about the chunk they stand in.", RecordTypes.Chunk),
        new("cheat.entered", "A cheat code is entered", "As a name typed into the Options' Rename is a code some trigger looks for with a name condition. It's about nothing."),
        new("spell.trained", "A spell is learned from a trainer", "As a member learns a spell new to them from a trainer, in the training window. It's about the spell.", RecordTypes.Spell),
        new("item.gained", "An item is bought or looted", "As the party takes an item in a shop's or a loot window. It's about the item.", RecordTypes.Item),
        new("item.used", "An item is used from the inventory", "As a member drinks a potion, reads a scroll, or is asked to use something that can't be worn, out of a battle. It's about the item.", RecordTypes.Item),
        new("journal.added", "A journal entry is added", "As the game tells of a new journal entry. It's about the entry, the newest of them.", RecordTypes.Journal),
        new(BattleEvents.Started, "A battle starts", "Before a battle's first turn, with everyone in place. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.RoundEnded, "A round has ended", "Between two rounds of a battle, the next one's order settled. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.BlowLanding, "A blow is about to land", "As an attack or a spell's damage is about to hurt someone, while it can still be changed. It's about who is struck.", RecordTypes.Entity),
        new(BattleEvents.CombatantDied, "Someone dies in a battle", "As a combatant on either side dies (a side condition asks which). It's about who died.", RecordTypes.Entity),
        new(BattleEvents.Won, "A battle is won", "As the last enemy falls, before the victory's line. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.Lost, "A battle is lost", "As the party falls, while it can still be spared. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.Fled, "The party flees a battle", "As the party flees. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.Joining, "An enemy joins a battle", "As an enemy is about to take the field, at the start or as a reserve, while their sheet can still be changed. It's about the enemy.", RecordTypes.Entity),
        new(BattleEvents.RoundEnding, "A round is ending", "As a round of a battle ends, before its effects age and its reserves come in. It's about the battle's encounter flag.", RecordTypes.Flag),
        new(BattleEvents.Touching, "A combatant reaches the one they touch", "As a combatant's body reaches the one their entity says it touches. It's about the toucher.", RecordTypes.Entity),
        new(BattleEvents.AuraOverwhelming, "An aura would kill someone", "Before an aura's hurt that would take all of someone's hit points, while the battle can still end instead. It's about whose aura it is.", RecordTypes.Entity),
        new(BattleEvents.Ending, "A battle is leaving", "In a battle's last moment, however it ends, with everyone still there. It's about the battle's encounter flag.", RecordTypes.Flag),
    ];

    public static TriggerEvent? Of(string? name) => All.FirstOrDefault(e => e.Name == name);
}
