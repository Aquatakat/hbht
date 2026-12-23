using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Lua;
using HBHT.Core.Physics;
using HBHT.Core.Scenes;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Events;

/// <summary>What an event is to be about, for a trigger that's tried: each only on the events that have it (<see cref="LuaFacts"/>).</summary>
/// <param name="Subject">What it's about: who died, the script that ended.</param>
/// <param name="Side">Which side whom it's about fights on.</param>
/// <param name="Round">The battle's round.</param>
/// <param name="Outcome">How the battle ended, where the event leaves that open.</param>
/// <param name="HitsTaken">How many blows have hurt whom it's about.</param>
/// <param name="Damage">What a blow about to land takes.</param>
/// <param name="Spell">The spell the blow is of, or null for an attack.</param>
/// <param name="Text">The name that was typed.</param>
public sealed record TrialFacts(RecordId? Subject = null, BattleSide Side = BattleSide.Enemies, int Round = 1, BattleOutcome Outcome = BattleOutcome.Won, int HitsTaken = 0, int Damage = 5, RecordId? Spell = null, string? Text = null);

/// <summary>A handler that ran as something was tried.</summary>
/// <param name="Op">The op that called it.</param>
/// <param name="Value">What it came to as a condition, or null for one that isn't.</param>
/// <param name="Asked">What it asked for, in words.</param>
/// <param name="Problem">What stopped it, or null.</param>
/// <param name="Line">The line of its file where that was, or null where it can't be said.</param>
/// <param name="Used">The instructions it took of <see cref="LuaLimits.Budget"/>, to the thousand below (<see cref="LuaLimits.Slice"/>), with what's charged besides.</param>
public sealed record TrialRun(ScriptOp.Lua Op, int? Value, IReadOnlyList<string> Asked, string? Problem, int? Line, long Used);

/// <summary>What came of trying a trigger, or a node's Lua.</summary>
/// <param name="WentOff">Whether its ops were done.</param>
/// <param name="Unmet">Why it wouldn't go off in this game, each of its conditions that doesn't hold, in words; none where it would.</param>
/// <param name="Ran">The handlers that ran, in order.</param>
/// <param name="Printed">What they printed.</param>
/// <param name="Shown">The messages the player would see.</param>
/// <param name="Did">What's changed in the game, in words.</param>
/// <param name="Warnings">What couldn't be done.</param>
/// <param name="TakesOver">What takes over from the game after it, in words, or null.</param>
public sealed record TrialReport(bool WentOff, IReadOnlyList<string> Unmet, IReadOnlyList<TrialRun> Ran, IReadOnlyList<string> Printed, IReadOnlyList<string> Shown, IReadOnlyList<string> Did, IReadOnlyList<string> Warnings, string? TakesOver);

/// <summary>
/// Tries one trigger by itself, or one node's Lua, on a game that's handed to it, and says what came of it (docs/systems/lua.md#trying-a-handler): the event is fired with what it's to be about,
/// and no other trigger is there to go off with it. An event inside a battle is fired inside one, begun for it with the game's party, so that a handler finds who's in it and can do to it what the
/// event allows. It changes the game: hand it a copy.
/// </summary>
public static partial class Trial
{
    // ---- What the event is about -----------------------------------------------------------------------------------------

    /// <summary>What a trigger's event is about with no other say: what its conditions ask for, then what the handlers it calls name, then whatever there is.</summary>
    public static TrialFacts Sensible(PluginCatalog catalog, TriggerRecord trigger, GameState game)
    {
        var plugins = catalog.Plugins;
        T? Asked<T>() where T : ScriptOp.Check => trigger.If?.OfType<T>().FirstOrDefault();
        var facts = new TrialFacts
        {
            Round = Math.Max(1, Least(Asked<ScriptOp.CheckRound>()?.Between, 1)), HitsTaken = Least(Asked<ScriptOp.CheckHitsTaken>()?.Between, 0), Damage = Math.Max(1, Least(Asked<ScriptOp.CheckDamage>()?.Between, 5)),
            Outcome = Asked<ScriptOp.CheckOutcome>()?.Outcome is { } ended and not BattleOutcome.None ? ended : BattleOutcome.Won, Text = Asked<ScriptOp.CheckName>()?.Text,
            Side = Asked<ScriptOp.CheckSubjectSide>() is { } side ? side.Between is { } none && !none.Holds(1) ? Other(side.Side) : side.Side : BattleSide.Enemies,
        };
        var about = TriggerEvents.Of(trigger.On)?.About ?? [];
        RecordId? subject = trigger.Subject;
        if (subject is null && about.Count > 0)
        {
            subject = about[0] switch
            {
                RecordTypes.Entity => facts.Side == BattleSide.Party ? game.Party.Leader?.Entity : SomeEnemy(catalog, trigger, game),
                // Most battles have no flag of their own.
                RecordTypes.Flag => Asked<ScriptOp.CheckEncounter>()?.Flag,
                RecordTypes.Chunk => GameStart.For(game) is var at && ChunkRecord.CellOf(at.Chunk) is { } cell ? plugins.ChunkAt(at.Set.Id, cell.Row, cell.Column)?.Id : null,
                RecordTypes.Item when Asked<ScriptOp.CheckSubjectKind>() is { } kind => plugins.All<ItemRecord>(RecordTypes.Item).FirstOrDefault(i => i.Kind == kind.Kind)?.Id,
                // The mod's own before the game's.
                var type => catalog.Entries.Where(e => e.HasRecord && e.Id.Type == type).OrderBy(e => e.Id.Namespace == trigger.Id.Namespace ? 0 : 1).FirstOrDefault()?.Id,
            };
        }
        return facts with { Subject = subject };

        static int Least(ScriptRange? between, int otherwise) => between?.Min ?? otherwise;
        static BattleSide Other(BattleSide side) => side == BattleSide.Party ? BattleSide.Enemies : BattleSide.Party;
    }

    /// <summary>Someone for the party to fight: whom the trigger, its ops or its handlers' files name, or else the first there is who's at level 1.</summary>
    private static RecordId? SomeEnemy(PluginCatalog catalog, TriggerRecord trigger, GameState game)
    {
        var plugins = catalog.Plugins;
        var calls = LuaCaller.In(plugins, trigger.Id).ToList();
        var named = (trigger.If ?? []).OfType<ScriptOp.CheckEnemy>().Select(c => c.Entity)
            .Concat(calls.SelectMany(c => c.Writes.Concat(c.Reads)))
            .Concat(calls.Select(c => c.File).Distinct().Select(f => LuaFiles.IdOf(f) is { } id ? plugins.Lua.SourceOf(id) : null).OfType<string>()
                .SelectMany(source => LuaSource.Of(source).Strings.Select(s => RecordId.TryParse(s.Value, out var id) ? id : (RecordId?)null).OfType<RecordId>()));
        return named.Where(id => id.Type == RecordTypes.Entity && game.Party.Get(id) is null).Cast<RecordId?>().FirstOrDefault(id => Fights(plugins, id!.Value) is not null)
            ?? plugins.IdsOf(RecordTypes.Entity).Cast<RecordId?>().FirstOrDefault(id => game.Party.Get(id!.Value) is null && Fights(plugins, id.Value) is { Level: 1 });
    }

    /// <summary>The sheet of someone who can take the field against the party, or null for one who can't.</summary>
    private static EntitySheet? Fights(PluginSet plugins, RecordId entity) => plugins.TryGet<EntityRecord>(entity) is { } record && record.Combat is not ({ Bystander: true } or { FightsForParty: true }) ? record.Sheet : null;

    // ---- Trying ----------------------------------------------------------------------------------------------------------

    /// <summary>Fires a trigger's event for it alone.</summary>
    /// <param name="anyway">Whether it goes off though its conditions don't hold, which are then said all the same.</param>
    /// <exception cref="InvalidOperationException">The event can't come about as it's to be, as with someone on the party's side who isn't in it. What's wrong is in words.</exception>
    public static TrialReport Fire(GameState game, PluginCatalog catalog, TriggerRecord trigger, TrialFacts facts, bool anyway = false)
    {
        if (!GameEvents.All.Contains(trigger.On))
            throw new InvalidOperationException($"The game has no event {(trigger.On.Length == 0 ? "for it: pick one" : trigger.On)}.");
        // Only this one, so that what comes of it is its own. The battle begins with none, as its own events go off then.
        game.UseTriggers(new Triggers([]));
        (Battle Battle, RecordId? Subject, Combatant? About)? stage = BattleEvents.All.Contains(trigger.On) ? Begin(game, catalog, trigger, facts) : null;
        var with = Outcome(trigger.On, facts);
        var text = trigger.On == GameEvents.CheatEntered ? facts.Text ?? "" : null;
        return Watch(game, catalog, stage?.Battle, watch =>
        {
            var unmet = new List<string>();
            if (trigger.Subject is { } about && about != facts.Subject)
                unmet.Add($"it's only for {RecordNames.Of(catalog, about)}");
            game.UseTriggers(new Triggers([trigger with { Disabled = false }]));
            RecordId? subject = stage is not null ? stage.Value.Subject : facts.Subject;
            unmet.AddRange(Triggers.Unmet(game, trigger, trigger.On, subject, with, text, stage?.Battle, stage?.About).Select(c => Why(catalog, c)));
            if (unmet.Count > 0 && !anyway)
                return (false, unmet, null);
            game.UseTriggers(new Triggers([trigger with { Disabled = false, Subject = null, If = null }]));
            var takesOver = game.Triggers.Try(game, trigger.On, subject, text, watch.Warnings.Add, watch.Shown.Add, with,
                place => watch.Did.Add($"came back at {RecordNames.Of(catalog, place.Place)}"), stage?.Battle, stage?.About);
            return (true, unmet, takesOver);
        });
    }

    /// <summary>Runs the Lua that a node calls, as the script would have it at that node.</summary>
    /// <param name="place">What it runs as there: its setup, its condition or its effect.</param>
    public static TrialReport Run(GameState game, PluginCatalog catalog, ScriptOp.Lua op, OpUse place, RecordId script, int node) => Watch(game, catalog, null, watch =>
    {
        // Who's in the party has their places, as where the script starts now.
        if (op.With(ScriptCast.Of(game).Places) is not ScriptOp.Lua placed)
            return (false, [$"{RecordNames.Of(catalog, op.NamedByPlace!.Value)} is no one here, so the script passes it over"], null);
        var ops = new ScriptOps(game.Flags, game, game.Random.World, game.StateFlagsRecord.RandomSkillChecks, null);
        foreach (var asked in game.Lua.Run(placed, new LuaCall(place, Script: script, Node: node)).Ops.Where(ScriptOps.ChangesState))
            ops.Effect(asked);
        return (true, [], null);
    });

    private sealed class Watched
    {
        public List<TrialRun> Ran { get; } = [];
        public List<string> Printed { get; } = [];
        public List<string> Shown { get; } = [];
        public List<string> Did { get; } = [];
        public List<string> Warnings { get; } = [];
    }

    private static TrialReport Watch(GameState game, PluginCatalog catalog, Battle? battle, Func<Watched, (bool WentOff, List<string> Unmet, ScriptOp? TakesOver)> does)
    {
        var watch = new Watched();
        game.Flags.Process();
        var (before, fighting, blow) = (GameMoment.Of(game), Fighting(battle), battle?.Blow?.Damage);
        game.Lua.Output = watch.Printed.Add;
        game.Lua.Watch = (op, call, result) => watch.Ran.Add(new TrialRun(op, result.Completed && call.Place == OpUse.Condition ? result.Value : null, [.. result.Ops.Select(o => Words(catalog, o))],
            result.Problem is { } problem ? Bare(problem, op) : null, result.Problem is { } at && LineOf(at, op) is { } line ? line : null, result.Used));
        try
        {
            var (wentOff, unmet, takesOver) = does(watch);
            game.Flags.Process();
            watch.Did.AddRange(GameMoment.Of(game).Since(before, catalog));
            foreach (var (who, hp) in Fighting(battle).Where(f => fighting.TryGetValue(f.Key, out var was) && was != f.Value && !game.Party.Members.Any(m => m == f.Key.Sheet)))
                watch.Did.Add($"{who.Sheet.Name}'s hit points {fighting[who]} → {hp}");
            if (battle?.Blow is { } landing && landing.Damage != blow)
                watch.Did.Add($"the blow takes {landing.Damage}, not {blow}");
            watch.Warnings.AddRange(battle?.Problems ?? []);
            return new TrialReport(wentOff, unmet, watch.Ran, watch.Printed, watch.Shown, watch.Did, watch.Warnings, takesOver is null ? null : Words(catalog, takesOver));
        }
        finally
        {
            (game.Lua.Output, game.Lua.Watch) = (null, null);
        }
    }

    private static Dictionary<Combatant, int> Fighting(Battle? battle) => battle?.Combatants.ToDictionary(c => c, c => c.Sheet.Hp) ?? [];

    /// <summary>Why a condition doesn't hold: "Maren asked for her bow isn't set".</summary>
    private static string Why(PluginCatalog catalog, ScriptOp condition)
    {
        string Name(RecordId id) => RecordNames.Of(catalog, id);
        // One that's to be 0 is asked the other way round.
        var isNot = condition is ScriptOp.Check { Between: { } range } && range.Holds(0) && !range.Holds(1);
        return condition switch
        {
            ScriptOp.CheckFlag flag => $"{Name(flag.Flag)} {(isNot ? "is" : "isn't")} set",
            ScriptOp.CheckItem item => $"the party {(isNot ? "has" : "hasn't")} {Name(item.Item)}",
            ScriptOp.CheckMember member => $"{Name(member.Entity)} {(isNot ? "is" : "isn't")} in the party",
            ScriptOp.CheckSubjectSide side => $"who it's about {(isNot ? "is" : "isn't")} on {(side.Side == BattleSide.Party ? "the party's" : "the enemies'")} side",
            _ => $"this isn't so: {Words(catalog, condition)}",
        };
    }

    /// <summary>An op in words, as a form says it: "Give gold: 4".</summary>
    private static string Words(PluginCatalog catalog, ScriptOp op) => new ValueWords(catalog).Of(JsonSerializer.SerializeToNode(op, PluginJson.Options) as JsonObject, FieldType.Of(typeof(ScriptOp)));

    /// <summary>A handler's problem without what everything the host says of it starts with: the plugin, the file and the function, and the line's place in the file.</summary>
    private static string Bare(string problem, ScriptOp.Lua op)
    {
        var start = $"{op.File} {op.Handler}: ";
        var at = problem.IndexOf(start, StringComparison.Ordinal);
        return Place().Replace(at < 0 ? problem : problem[(at + start.Length)..], "", 1);
    }

    private static int? LineOf(string problem, ScriptOp.Lua op) => LuaFiles.TryParse(op.File, out var plugin, out var path)
        && Regex.Match(problem, $@"{Regex.Escape($"{plugin}/{LuaFiles.Folder}/{path}")}:(\d+):", RegexOptions.CultureInvariant) is { Success: true } found ? int.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"^[\w/\-]+\.lua:\d+: ")]
    private static partial Regex Place();

    // ---- A battle for it -------------------------------------------------------------------------------------------------

    private static BattleOutcome Outcome(string on, TrialFacts facts) => on switch
    {
        BattleEvents.Won => BattleOutcome.Won,
        BattleEvents.Lost => BattleOutcome.Lost,
        BattleEvents.Fled => BattleOutcome.Fled,
        BattleEvents.Ending or GameEvents.BattleEnded => facts.Outcome,
        _ => BattleOutcome.None,
    };

    /// <summary>Begins a battle in which an event comes about as it's to be, with whom it's about among those fighting.</summary>
    private static (Battle Battle, RecordId? Subject, Combatant? About) Begin(GameState game, PluginCatalog catalog, TriggerRecord trigger, TrialFacts facts)
    {
        var plugins = game.Plugins;
        var isAboutSomeone = TriggerEvents.Of(trigger.On)!.About.Contains(RecordTypes.Entity);
        var isTheirs = isAboutSomeone && (facts.Side == BattleSide.Enemies || trigger.On == BattleEvents.Joining);
        if (isAboutSomeone && facts.Subject is null)
            throw new InvalidOperationException("Say whom it's about.");
        if (isTheirs && Fights(plugins, facts.Subject!.Value) is null)
            throw new InvalidOperationException($"{RecordNames.Of(catalog, facts.Subject!.Value)} never takes the field against the party, so nothing in a battle can be about them there.");
        if (isAboutSomeone && !isTheirs && game.Party.Get(facts.Subject!.Value) is not { IsDead: false })
            throw new InvalidOperationException($"{RecordNames.Of(catalog, facts.Subject!.Value)} isn't in the party of this game, to fight on its side.");
        var enemies = new List<RecordId>();
        if (isTheirs)
            enemies.Add(facts.Subject!.Value);
        enemies.AddRange((trigger.If ?? []).OfType<ScriptOp.CheckEnemy>().Select(c => c.Entity));
        if (enemies.Count == 0 && SomeEnemy(catalog, trigger, game) is { } someone)
            enemies.Add(someone);
        var arena = plugins.ChunksIn(Arena.MapSet).Select(c => Arena.For(plugins, c.Id)).FirstOrDefault(a => a is not null) ?? throw new InvalidOperationException("There's no arena to fight in.");
        var chunks = new ChunkStreamer(plugins, game, new CollisionWorld(), plugins.Get<MapSetRecord>(Arena.MapSet), new VisibleWorld());
        chunks.Update(arena.Origin + Battle.ZonePoint);
        var setup = new BattleSetup(BattleSource.Wanderer, null, null, null, [.. enemies.Distinct().Select(e => new PartyEnemy(e, 1, 1))], arena.Chunk.Id, Ambush: false, CutScene: false, isAboutSomeone ? null : facts.Subject);
        var battle = Battle.Begin(game, setup, arena, chunks.World);
        var about = isAboutSomeone ? battle.Combatants.FirstOrDefault(c => c.Hostile == isTheirs && c.Entity == facts.Subject) ?? throw new InvalidOperationException($"{facts.Subject} took no part in the battle.")
            : null;
        battle.Stage(trigger.On, about, facts.Round, facts.HitsTaken, facts.Damage, facts.Spell);
        return (battle, isAboutSomeone ? facts.Subject : setup.EncounterFlag, trigger.On == BattleEvents.Joining ? null : about);
    }
}
