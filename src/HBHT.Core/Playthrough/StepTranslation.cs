using HBHT.Core.Characters;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Playthrough;

/// <summary>
/// A planner's action as the run plays it: the pilot's step (none for an event, which the host plays by running until the player has
/// the controls), whether its route may pick locks, and its code gates sorted by whether the party meets them now.
/// </summary>
/// <param name="Step">The pilot's step; null for an event, or where no map object stands for the action's place.</param>
/// <param name="PickLocks">Whether the route may take locked doors, which the party's thief picks (<see cref="RouteOptions.PickLocks"/>).</param>
/// <param name="Unmet">Code gates the party doesn't meet as it stands: gold, stats, a lock its thief can't pick, a shop's purchase.</param>
/// <param name="Rolls">Code gates left to a roll or the battle: skill checks, traps, loot's chances, winning.</param>
/// <param name="Notes">What the translation couldn't carry over, such as a choice no menu of the script offers.</param>
public sealed record TranslatedStep(PlayerAction Action, PilotStep? Step, bool PickLocks, IReadOnlyList<CodeGate> Unmet, IReadOnlyList<CodeGate> Rolls,
    IReadOnlyList<string> Notes)
{
    public bool IsEvent => Action.Kind == ActionKind.Event;
}

/// <summary>
/// Turns the planner's actions into the pilot's steps (docs/systems/playthrough.md, "The run"): the action's place becomes the map object
/// to use (for a chunk, one to walk up to in it), its kind how it's used, its choices the pages' choices wanted, and its effects what the
/// step should leave so.
/// </summary>
public static class StepTranslation
{
    /// <summary>How the pilot uses an action's object.</summary>
    public static UseKind UseOf(ActionKind kind) => kind switch
    {
        ActionKind.Talk or ActionKind.Fight => UseKind.Talk,
        ActionKind.Open or ActionKind.FindSecret or ActionKind.Disarm or ActionKind.PickLock or ActionKind.Spring => UseKind.Press,
        ActionKind.Enter => UseKind.Arrive,
        ActionKind.Camp => UseKind.Camp,
        _ => UseKind.Auto,
    };

    public static TranslatedStep Translate(PlayerAction action, QuestModel model, GameState game, WorldGraph graph, WorldReach? reach = null)
    {
        var notes = new List<string>();
        var gates = action.Gates.Distinct().ToList();
        var unmet = gates.Where(g => CodeGates.Meets(g, game) == false).ToList();
        var rolls = gates.Where(g => CodeGates.Meets(g, game) is null).ToList();
        if (action.Kind == ActionKind.Event || action.Place is not { } place)
            return new TranslatedStep(action, null, false, unmet, rolls, notes);

        RecordId target;
        if (place.Type == RecordTypes.Chunk)
        {
            if (InChunk(model.Plugins, game, place) is not { } inside)
            {
                notes.Add($"{place} has no map object the pilot can walk up to");
                return new TranslatedStep(action, null, false, unmet, rolls, notes);
            }
            target = inside;
        }
        else
        {
            target = place;
        }
        var choices = Choices(action, model.Plugins, notes);
        var expect = Expect(action, model, game);
        var picks = reach?.Picks(place) == true || PicksOnTheWay(graph, game, target);
        var step = new PilotStep(target, UseOf(action.Kind), choices, expect)
        {
            // A way with no choices of its own may stand for others that take some: the female dryads' fight (0x03FA) is node 7's choice
            // 13 before flag 229 is set, and no choice after.
            Ways = action.Script is { } script && (action.Choices.Count > 0 || action.OtherChoices.Count > 0)
                ? (script, [action.Choices, .. action.OtherChoices]) : null,
            Disarms = action.Kind switch
            {
                ActionKind.Spring => false,
                ActionKind.Open or ActionKind.Disarm => true,
                _ => null,
            },
        };
        return new TranslatedStep(action, step, picks, unmet, rolls, notes);
    }

    /// <summary>
    /// Whether the way to a map object is shut only by locks the party's thief picks, so the route must take them: the route without
    /// picking is refused for closed gates that are all such locks.
    /// </summary>
    private static bool PicksOnTheWay(WorldGraph graph, GameState game, RecordId target)
    {
        if (!graph.Portals.Any(p => p.Gates.Any(g => g.Kind == GateKind.Locked && g.Closed(game.Flags))))
            return false;
        var plain = graph.Route(game, target);
        return plain.Refusal is { Kind: RefusalKind.Gated } refusal
            && refusal.Blockers.All(g => g.Kind == GateKind.Locked && WorldReach.CanPick(game.Party, g.Level));
    }

    /// <summary>
    /// A map object to walk up to in a chunk, to enter it: the nearest its middle of those the player uses by standing near that walking
    /// up to sets off nothing (no tangible object, no npc or encounter), and whose own gates are open.
    /// </summary>
    private static RecordId? InChunk(PluginSet plugins, GameState game, RecordId chunkId)
    {
        if (plugins.TryGet<ChunkRecord>(chunkId) is not { } chunk)
            return null;
        var size = plugins.Get<MapSetRecord>(chunk.MapSet).CellSize;
        var middle = new System.Numerics.Vector3(size / 2, 0, size / 2);
        return chunk.Objects
            .Where(o => !o.Tangible && o is not PartyObject && WorldGraph.UseRange(o) is not null
                && WorldGraph.ObjectGates(chunk.ObjectId(o.Index), o).All(g => !g.Closed(game.Flags)))
            .OrderBy(o => System.Numerics.Vector3.Distance(o.Position with { Y = 0 }, middle))
            .Select(o => (RecordId?)chunk.ObjectId(o.Index))
            .FirstOrDefault();
    }

    /// <summary>
    /// The choices an action takes, as the pages that offer them: each choice's node is found among the links of the script's menus
    /// and cases, or of those it runs, the first that offers it. One no menu offers is noted and left out.
    /// </summary>
    public static IReadOnlyList<ChoiceWanted> Choices(PlayerAction action, PluginSet plugins, List<string> notes)
    {
        if (action.Choices.Count == 0)
            return [];
        if (action.Script is not { } scriptId || plugins.TryGet<ScriptRecord>(scriptId) is not { } script)
        {
            notes.Add($"choices {string.Join(" ", action.Choices)} with no script to offer them");
            return [];
        }
        var scripts = new List<ScriptRecord> { script };
        for (var i = 0; i < scripts.Count; i++)
        {
            scripts.AddRange(scripts[i].Nodes.SelectMany(n => n.Effect switch
            {
                ScriptOp.ScriptCall call => [call.Script],
                ScriptOp.ScriptFarewell asks => new[] { Who.Is(asks.Entity) ? null : plugins.TryGet<EntityRecord>(asks.Entity)?.Farewell, asks.Otherwise }.OfType<RecordId>(),
                _ => (IEnumerable<RecordId>)[],
            }).Distinct().Select(plugins.TryGet<ScriptRecord>).OfType<ScriptRecord>().Where(s => !scripts.Exists(k => k.Id == s.Id)).ToList());
        }
        var wanted = new List<ChoiceWanted>();
        foreach (var choice in action.Choices)
        {
            var menu = scripts.SelectMany(s => s.Nodes.Where(n => n.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case && (n.Links ?? []).Contains(choice))
                .Select(n => new ChoiceWanted(s.Id, n.Index, choice))).FirstOrDefault();
            if (menu is null)
                notes.Add($"choice {choice}: no menu of {scriptId} offers it");
            else
                wanted.Add(menu);
        }
        return wanted;
    }

    /// <summary>
    /// What an action should leave so, by its effects' last word on each flag, member and item: the plain flags it sets and clears,
    /// who joins (while the party has room) and leaves, and the items it gives and takes, less those a roll or a shop decides.
    /// </summary>
    public static IReadOnlyList<ExpectedEffect> Expect(PlayerAction action, QuestModel model, GameState game)
    {
        var chancy = action.Gates.Where(g => g.Check is { Kind: CodeCheckKind.Chance or CodeCheckKind.Buy }).Select(g => g.Check!.A).ToHashSet();
        var expect = new Dictionary<(EffectKind, RecordId), bool>();
        var room = Party.MaxSize - game.Party.Members.Count(m => !m.IsDead);
        foreach (var effect in action.Effects)
        {
            switch (effect)
            {
                case SetFlag set when model.Flags.TryHandle(set.Flag, out var h) && model.Flags.Kind(h) == FlagKind.Plain:
                    expect[(EffectKind.Flag, set.Flag)] = set.Value;
                    break;
                case Join join when !game.Party.Contains(join.Entity):
                    if (room-- > 0)
                        expect[(EffectKind.Member, join.Entity)] = true;
                    break;
                case Leave leave:
                    expect[(EffectKind.Member, leave.Entity)] = false;
                    break;
                case Gain gain when !chancy.Contains(gain.Item):
                    expect[(EffectKind.Item, gain.Item)] = true;
                    break;
                case Lose lose:
                    expect[(EffectKind.Item, lose.Item)] = false;
                    break;
            }
        }
        // An item it leaves in the loot window isn't held after: the loot policy didn't take it.
        if (action.Leaves is { } left)
            expect[(EffectKind.Item, left)] = false;
        return [.. expect.Select(e => new ExpectedEffect(e.Key.Item1, e.Key.Item2, e.Value))];
    }
}

/// <summary>What the run makes of the planner's code gates, weighed against the party as it stands.</summary>
public static class CodeGates
{
    /// <summary>
    /// Whether the party meets a code gate now: gold, stats and locks are read off the game; a skill check, a trap, a drop's chance, a
    /// battle and the merge are a roll or the battle's (null); a shop's purchase the run doesn't make (false).
    /// </summary>
    public static bool? Meets(CodeGate gate, GameState game)
    {
        if (gate.Check is not { } check)
            return null;
        bool In(int value) => value >= check.Lo && value <= check.Hi;
        RecordId? Stat(RecordId? stat) => stat is { } s && Characters.Stat.TryOf(s) is not null ? s : null;
        return check.Kind switch
        {
            CodeCheckKind.Gold => In((int)Math.Min(game.Party.Gold, 0xFFFF)),
            CodeCheckKind.BestStat when Stat(check.A) is { } s => In(((IScriptWorld)game).BestStat(s) & 0xFFFF),
            CodeCheckKind.WorstStat when Stat(check.A) is { } s => In(((IScriptWorld)game).WorstStat(s) & 0xFFFF),
            CodeCheckKind.MemberStat when Stat(check.B) is { } s => In(((IScriptWorld)game).MemberStat(check.A, s) & 0xFFFF),
            CodeCheckKind.Number when check.Reads is { } reads => In(ScriptOps.Number(reads, game)),
            CodeCheckKind.Lock => WorldReach.CanPick(game.Party, check.Lo),
            CodeCheckKind.Trap => DisarmChance(game.Party, check.Lo) > 0 ? null : false,
            // A trap the party disarms every time never goes off.
            CodeCheckKind.Spring => DisarmChance(game.Party, check.Lo) < 1 ? null : false,
            CodeCheckKind.Buy => check.A is { } item && game.Party.Gold >= MostPrice(game, item, check.B) ? null : false,
            CodeCheckKind.Skill when check.Lo > 0 && check.A is { } skill && SkillId.TryOf(skill) is { IsSkill: true } id
                => CanRoll(game, id.Record, check.Lo, check.Hi) ? null : false,
            _ => null,
        };
    }

    /// <summary>
    /// The most a shop asks for an item (<see cref="Items.Shop.BuyPrice"/>): its price, times each of the keeper's stock slots' multipliers
    /// for it (<see cref="Items.Shop.Open"/> applies each to the stack), and the barter factor's share again with nobody bartering, the
    /// keeper's level times the step (<see cref="Items.Shop.BarterFactor"/>). A member who barters only brings it down. With no keeper
    /// known, the item's price.
    /// </summary>
    public static double MostPrice(GameState game, RecordId item, RecordId? keeper)
    {
        var catalog = game.Party.Inventory.Catalog;
        double price = catalog[item].Price;
        if (keeper is not { } k || game.Plugins.TryGet<EntityRecord>(k) is not { } record
            || game.Plugins.ShopOf(k) is not { } shop)
            return price;
        foreach (var slot in shop.Stock.Where(s => s.Item == item))
            price *= slot.PriceMultiplier;
        var level = game.Rules.Checks.For(CheckUse.Barter) is var (skill, _) ? Items.Shop.KeepersLevel(record, skill) : 0;
        return price * (1 + level * catalog.Rules.MerchantStep);
    }

    /// <summary>
    /// The chance the party disarms a trap of <paramref name="level"/> (<see cref="Items.Containers.Disarm"/>): its disarmer, in 1.0 the
    /// member with the highest Mechanic above 0 who has the Stamina it costs, rolls d100 under the trap check's total (Intelligence × 4 +
    /// Mechanic × 10), and the step that leaves must reach the level. A trap the party has no chance at is a gate not met, so the step isn't played: a trap that goes off
    /// destroys its container, and its Opened and Used flags never come.
    /// </summary>
    public static double DisarmChance(Party party, int level)
    {
        if (level == 0)
            return 1;
        if (Items.Containers.Disarmer(party) is not var (mechanic, skill, check))
            return 0;
        var checks = party.Checks!;
        var total = SkillCheckRules.Total(mechanic, skill, check);
        var passes = 0;
        for (var roll = 1; roll <= 100; roll++)
        {
            var step = check.Inverted ? checks.Step((short)(roll - total)) : roll < total ? checks.Step((short)(total - roll)) : 0;
            if (step != 0 && step >= level)
                passes++;
        }
        return passes / 100.0;
    }

    /// <summary>
    /// Whether the party's check of a skill can come out in a range at all: some of many rolls does. A Troubadour check with no one who
    /// has the skill is always 0, so a way that wants 2 or more never comes.
    /// </summary>
    public static bool CanRoll(GameState game, RecordId skill, int lo, int hi) => RollChance(game, skill, lo, hi) > 0;

    /// <summary>
    /// How often the party's check of a skill comes out in a range, over 400 rolls of a fixed stream: Pandara's Troubadour check at
    /// Overworld G12/16 (<c>0x03FB</c>), which wants 2 or more, passes 8% of the time for Alaron with Troubadour 1 and Dexterity 11.
    /// </summary>
    public static double RollChance(GameState game, RecordId skill, int lo, int hi)
    {
        const int rolls = 400;
        var random = new Rng.Lcg(0x5EED);
        var passes = 0;
        for (var i = 0; i < rolls; i++)
        {
            var step = ((Scripts.IScriptWorld)game).SkillCheck(skill, random) & 0xFF;
            if (step >= lo && step <= hi)
                passes++;
        }
        return passes / (double)rolls;
    }
}
