using System.Text;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A field of what a handler is given: <c>e.round</c>.</summary>
/// <param name="Is">What it is, to follow "is": "the battle's round, from 1".</param>
/// <param name="Values">The texts it may be, where it's one of a few.</param>
/// <param name="Targets">The types of record it's the ID of, where it's one.</param>
/// <param name="IsNumber">Whether it's a number. With no values or targets and this false, it's any text, or a table.</param>
public sealed record LuaFact(string Name, string Is, IReadOnlyList<string> Values, IReadOnlyList<string> Targets, bool IsNumber = false);

/// <summary>
/// What a handler is given, its one argument, by where the op that calls it runs (docs/systems/lua.md#what-a-handler-is-given). The core makes it (<c>LuaHost.Argument</c>); a test fires every
/// event and holds the two together.
/// </summary>
public static class LuaFacts
{
    private static readonly string[] Sides = [nameof(BattleSide.Party), nameof(BattleSide.Enemies)];

    // The events about a combatant who's there to ask about, and those that say how the battle ended.
    private static readonly string[] OfCombatant = [BattleEvents.BlowLanding, BattleEvents.CombatantDied, BattleEvents.Touching, BattleEvents.AuraOverwhelming, BattleEvents.Lost],
        OfOutcome = [GameEnded, BattleEvents.Won, BattleEvents.Lost, BattleEvents.Fled, BattleEvents.Ending];

    private const string GameEnded = "battle.ended", Cheat = "cheat.entered";

    /// <summary>Every name there is, on whatever event.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["place", "event", "subject", "round", "outcome", "side", "hitsTaken", "striker", "strikerSide", "damage", "spell", "text", "script", "node", "menu", "command", "row", "values", "share", "args"];

    /// <summary>Those that say which op is calling, for a handler that serves several to tell them apart by.</summary>
    public static IReadOnlyList<string> OfCaller { get; } = ["place", "event", "args", "script", "node", "menu", "command"];

    /// <summary>Those that are a record's ID.</summary>
    public static IReadOnlyList<string> Ids { get; } =
        [.. TriggerEvents.All.SelectMany(e => For(OpUse.Trigger, e.Name)).Concat(For(OpUse.Effect, null)).Where(f => f.Targets.Count > 0).Select(f => f.Name).Distinct()];

    /// <summary>What one caller gives.</summary>
    public static IReadOnlyList<LuaFact> For(LuaCaller caller) => caller.Record.Type != RecordTypes.Menu ? For(caller.Place, caller.Event, caller.Args.Count > 0) : OfMenu(caller);

    /// <summary>What a command of a menu's gives, or what runs as it opens.</summary>
    private static IReadOnlyList<LuaFact> OfMenu(LuaCaller caller)
    {
        List<LuaFact> facts = [new("place", "where it's called from", ["trigger", "condition"], []), new("menu", "the menu", [], [RecordTypes.Menu])];
        if (caller.Op.Text.StartsWith("commands.", StringComparison.Ordinal))
        {
            facts.Add(new("command", "the menu's command, by its name", [], []));
            facts.Add(new("row", "the row it's asked with, from 1, for a command that takes a row", [], [], IsNumber: true));
            facts.Add(new("values", "what that row has, by name", [], []));
            facts.Add(new("share", "how far across it was pressed, from 0 to 1, for a command that takes a share", [], [], IsNumber: true));
        }
        if (caller.Args.Count > 0)
            facts.Add(new("args", "what the op's Args say, by their names", [], []));
        return facts;
    }

    /// <param name="hasArgs">Whether the op has <c>args</c>.</param>
    public static IReadOnlyList<LuaFact> For(OpUse place, string? on, bool hasArgs = false)
    {
        var facts = new List<LuaFact> { new("place", "where it's called from", ["trigger", "condition", "setup", "effect"], []) };
        var inBattle = on is not null && BattleEvents.All.Contains(on);
        if (on is null && (place & (OpUse.Trigger | OpUse.EventCondition)) == 0)
        {
            facts.Add(new("script", "the conversation or cut-scene it's called from", [], [RecordTypes.Script]));
            facts.Add(new("node", "the number of the node it's called from", [], [], IsNumber: true));
        }
        else
        {
            var said = TriggerEvents.Of(on);
            facts.Add(new("event", "the event's name", [.. TriggerEvents.All.Select(e => e.Name)], []));
            if (said is { About.Count: > 0 })
                facts.Add(new("subject", AboutOf(said), [], said.About));
            if (inBattle)
                facts.Add(new("round", "the battle's round, from 1", [], [], IsNumber: true));
            if (OfOutcome.Contains(on))
                facts.Add(new("outcome", "how the battle ended", [.. Enum.GetNames<BattleOutcome>().Where(n => n != nameof(BattleOutcome.None))], []));
            if (OfCombatant.Contains(on))
            {
                facts.Add(new("side", on == BattleEvents.Lost ? "'Party' where the leader's death lost it, and else nil" : "the side they fight on", Sides, []));
                facts.Add(new("hitsTaken", "how many blows have hurt them in this battle", [], [], IsNumber: true));
            }
            if (on == BattleEvents.BlowLanding)
            {
                facts.Add(new("striker", "who strikes", [], [RecordTypes.Entity]));
                facts.Add(new("strikerSide", "the side the striker fights on", Sides, []));
                facts.Add(new("damage", "the hit points the blow takes", [], [], IsNumber: true));
                facts.Add(new("spell", "the spell whose damage it is, or nil for an attack", [], [RecordTypes.Spell]));
            }
            if (on == Cheat)
                facts.Add(new("text", "the name that was typed", [], []));
        }
        if (hasArgs)
            facts.Add(new("args", "what the op's Args say, by their names", [], []));
        return facts;
    }

    /// <summary>What an event is about, to follow "is": "who died".</summary>
    private static string AboutOf(TriggerEvent on)
    {
        const string About = "It's about ";
        var at = on.When.IndexOf(About, StringComparison.Ordinal);
        return on.When[(at + About.Length)..].TrimEnd('.');
    }

    /// <summary>What a handler is for and given, in a comment's lines, for one that's being made.</summary>
    internal static IReadOnlyList<string> Introduce(LuaCaller caller, string parameter)
    {
        var when = caller.Event is { } on ? $"As {Lower(TriggerEvents.Of(on)?.Label ?? on)}" : $"For {caller.Record}{(caller.Node is null ? "" : $", node {caller.Node}")}";
        var said = new StringBuilder((caller.Place & OpUse.Condition) != 0 ? $"{when}: whether {(caller.Event is null ? "to go on" : "to do anything")}, by what it returns." : $"{when}.");
        // Which op calls it is said already.
        foreach (var fact in For(caller).Where(f => f.Name is not ("place" or "event" or "script" or "node")))
            said.Append($" {parameter}.{fact.Name} is {fact.Is}{(fact.Values.Count == 2 && !fact.Is.Contains('\'', StringComparison.Ordinal) ? $", '{fact.Values[0]}' or '{fact.Values[1]}'" : "")}.");
        return Wrap(said.ToString(), 120);
    }

    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        while (text.Length > width && text.LastIndexOf(' ', width) is > 0 and var at)
        {
            lines.Add(text[..at]);
            text = text[(at + 1)..];
        }
        lines.Add(text);
        return lines;
    }
}
