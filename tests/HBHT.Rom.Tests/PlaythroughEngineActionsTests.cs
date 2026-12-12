using HBHT.Core;
using HBHT.Core.Flags;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The playthrough bot's actions for what the original's code does rather than a map object (docs/systems/playthrough.md, "What the
/// planner doesn't model"), on NA 1.0's data: a camp scene played by camping in its chunk, a container's trap let go off, the help menu
/// read from the System tab, a key item bought in a shop, and the clock waited for, by a cover run at its end and by the pilot for an npc
/// only the night brings out.
/// </summary>
public sealed class PlaythroughEngineActionsTests(Na10Import fixture, ITestOutputHelper output) : IDisposable
{
    private Na10Import.Loaded Data => fixture.Data;

    private static readonly Lock Shared = new();
    private static (PluginSet Set, QuestModel Model, WorldGraph Graph)? _built;

    private readonly string _saves = Path.Combine(Path.GetTempPath(), "hbht-playthrough-engine-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_saves))
            Directory.Delete(_saves, recursive: true);
    }

    /// <summary>The model and the world graph, built once for the class, the graphs from the cache the world graph's tests keep.</summary>
    private (QuestModel Model, WorldGraph Graph) Built
    {
        get
        {
            lock (Shared)
            {
                if (_built is not { } built || built.Set != Data.Set)
                    _built = built = (Data.Set, QuestModel.Build(Data.Set), new WorldGraph(Data.Set, Path.Combine(Path.GetTempPath(), "hbht-playthrough-cache")));
                return (built.Model, built.Graph);
            }
        }
    }

    private Playthrough Run(PlaythroughHost host, Goal goal, RunOptions? options = null)
    {
        var (model, graph) = Built;
        return new Playthrough(host, model.ForRun(), graph, goal, (options ?? RunOptions.Default) with { Saves = _saves }) { Progress = output.WriteLine };
    }

    /// <summary>A new game with the player set down a little way from a map object, its opening not played.</summary>
    private PlaythroughHost Near(RecordId mapObject, Action<GameState>? setUp = null, float off = 4)
    {
        var chunk = Data.Set.Get<ChunkRecord>(ChunkRecord.ChunkOf(mapObject));
        var o = chunk.Object(ChunkRecord.IndexOf(mapObject))!;
        var start = new GameStart(Data.Set.Get<MapSetRecord>(chunk.MapSet), chunk.Name, o.Position + new System.Numerics.Vector3(off, 2, 0),
            new System.Numerics.Vector2(-1, 0), SetDown: true);
        var game = GameState.NewGame(Data.Set);
        setUp?.Invoke(game);
        var host = PlaythroughHost.From(game, start: start, opening: false);
        Assert.Equal(HostRun.Done, host.RunUntilControl(600));
        return host;
    }

    [Fact]
    public void TheTargetsTakeInTheCampScenesTheTrapsTheHelpAndTheClock()
    {
        var (model, _) = Built;
        var game = GameState.NewGame(Data.Set);
        var state = PlanState.From(model, game);
        var targets = CoverGoal.StaticTargets(model, state, game).ToHashSet();
        // The camp south of the goblin camp (Overworld B07/0, 0x03CC) plays as the party camps in its chunk: its scene's flag (5056, over
        // the check flag 4240) and its done flag (146) are targets, and so is the check flag, which the camp sets and clears again.
        Assert.Contains(Ids.Flag(5056), targets);
        Assert.Contains(Ids.Flag(146), targets);
        Assert.Contains(Ids.Flag(4240), targets);
        var camp = model.Actions.Single(a => a.Place == Ids.MapObject(0, "B07", 0));
        Assert.Equal(ActionKind.Camp, camp.Kind);
        Assert.Equal(UseKind.Camp, StepTranslation.UseOf(camp.Kind));
        Assert.Contains(new FlagIs(Ids.Flag(145), true), camp.Presence);
        Assert.Contains(new FlagIs(Ids.Flag(154), false), camp.Presence);
        Assert.Equal([new SetFlag(Ids.Flag(4240), true), new SetFlag(Ids.Flag(146), true), new SetFlag(Ids.Flag(4240), false)], camp.Effects);
        Assert.Contains(camp.Requires, r => r is CodeGate { Check.Kind: CodeCheckKind.Ambush });

        // A trapped chest's exploded flag: Overworld I12/41's (a trap of 2), which a trap going off sets.
        var chest = Assert.IsType<ContainerObject>(Data.Objects[Ids.MapObject(0, "I12", 41)]);
        Assert.Contains(chest.Exploded!.Value, targets);
        var spring = model.Actions.Single(a => a.Place == Ids.MapObject(0, "I12", 41) && a.Kind == ActionKind.Spring);
        Assert.Equal([new SetFlag(chest.Exploded!.Value, true)], spring.Effects);
        // Alaron alone has no Mechanic, so the trap always goes off for him; one he always disarms would never go off.
        Assert.Null(CodeGates.Meets(spring.Requires.OfType<CodeGate>().Single(), game));

        // The help menu's done flag (3759), which only the System tab's Help sets.
        Assert.Contains(Ids.Flag(3759), targets);
        Assert.Single(model.Actions, a => a.Kind == ActionKind.Help);

        // The clock's: night (5283), which a new game's noon doesn't hold, and the Burial Chamber's door, which night opens (5022); with
        // no game given, the planner's either-way engine flags make neither a target.
        Assert.Contains(Ids.Flag(5283), targets);
        Assert.Contains(Ids.Flag(5022), targets);
        Assert.DoesNotContain(Ids.Flag(5284), targets);
        Assert.DoesNotContain(Ids.Flag(5283), CoverGoal.StaticTargets(model, state));
        Assert.Equal(Core.Calendar.GameClock.Day, model.Flags.Horizon(model.Flags.Handle(Ids.Flag(5283))));
        Assert.Equal(4 * Core.Calendar.GameClock.Week, model.Flags.Horizon(model.Flags.Handle(Ids.Flag(5276))));
        // The letters in Shamsuk's Tower read the party's best Loremaster (5330), which no waiting raises.
        Assert.Equal(0u, model.Flags.Horizon(model.Flags.Handle(Ids.Flag(5330))));
    }

    [Fact]
    public void ACoverRunWithOnlyTheSeasonLeftCampsThroughTheMonths()
    {
        // A new game starts in week 6 of the first season; the second is some twelve days on, which a cover run passes by camping where the
        // player stands, eight hours a camp, rather than standing through them. No flag of the base game's reads the season, so a mod's does.
        using var temp = new TempPlugins();
        var mod = temp.Add("seasons", ["aidyn"], ("flags.json", """
            [ { "id": "seasons:flag/second", "formula": { "kind": "Check", "op": "Equal", "operand": 1, "check": { "op": "check.world", "value": "Season" } } } ]
            """));
        var set = PluginSet.Load([Data.Dir, mod]);
        Assert.True(set.Validate().IsClean);
        var second = RecordId.Parse("seasons:flag/second");
        var model = QuestModel.Build(set);
        Assert.Equal(Core.Calendar.GameClock.Year - 1, model.Flags.Horizon(model.Flags.Handle(second)));
        var host = PlaythroughHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(60 * 60 * 5));
        Assert.False(host.Game.Flags.Get(second));
        var start = host.Clock.Ticks;
        // The mod changes no ground, so the base game's graph, whose cached file the class shares, is its too.
        var run = new Playthrough(host, model, Built.Graph, new CoverGoal([second]),
            RunOptions.Default with { WriteSaves = false, Saves = _saves }) { Progress = output.WriteLine };
        run.Run();
        var cover = run.Coverage!;
        output.WriteLine(cover.ToString());
        Assert.All(cover.Targets, t => Assert.True(t.State == TargetState.Covered, $"{t.Flag}: {t.State}, {t.Why}"));
        Assert.Empty(run.Played);
        Assert.InRange(run.Resting.Camps, 30, 50);
        Assert.InRange(host.Clock.Ticks - start, 1, 2 * Core.Calendar.GameClock.Day / Core.Calendar.GameClock.DaySpeed);
    }

    [Fact]
    public void CampingInTheChunkOfACampScenePlaysIt()
    {
        // Told to fight the goblins (145), Kitarak alive: the camp at Overworld B07 plays 0x03CC as the party camps there. Alaron alone,
        // with fewer than two of Abrecan, Godric and Rheda, is never ambushed.
        var (model, _) = Built;
        var place = Ids.MapObject(0, "B07", 0);
        var host = Near(place, g => g.Flags.Set(Ids.Flag(145), true), off: 20);
        var run = Run(host, new FlagGoal(Ids.Flag(146)));
        var camp = model.Actions.Single(a => a.Place == place);
        var step = run.Play(camp, run.Goal);
        output.WriteLine(run.Report.ToText());

        Assert.True(step.Done, step.Summary);
        Assert.True(host.Game.Flags.IsSet(Ids.Flag(146)));
        Assert.False(host.Game.Flags.IsSet(Ids.Flag(4240)));
        Assert.Equal(1, run.Resting.Camps);
        Assert.True(host.PlayerHasControl);
    }

    [Fact]
    public void ATrapLetGoOffDestroysItsChestAndSetsItsExplodedFlag()
    {
        var (model, _) = Built;
        var place = Ids.MapObject(0, "I12", 41);
        var chest = Assert.IsType<ContainerObject>(Data.Objects[place]);
        var host = Near(place, off: 1.5f);
        var run = Run(host, new FlagGoal(chest.Exploded!.Value));
        var spring = model.Actions.Single(a => a.Place == place && a.Kind == ActionKind.Spring);
        var step = run.Play(spring, run.Goal);
        output.WriteLine(run.Report.ToText());

        Assert.True(step.Done, step.Summary);
        Assert.True(host.Game.Flags.IsSet(chest.Exploded!.Value));
        Assert.False(host.Game.Flags.IsSet(chest.Opened!.Value));
        // Destroyed, it can't be opened, nor go off again.
        var state = PlanState.From(model, host.Game);
        Assert.All(model.Actions.Where(a => a.Place == place), a => Assert.False(state.CanDo(a)));
    }

    [Theory]
    [InlineData(ActionKind.Spring)]
    [InlineData(ActionKind.Open)]
    public void ATrapTheMechanicSometimesDisarmsComesOutAsTheStepWantsOnItsFirstPlay(ActionKind kind)
    {
        // Brenna as she joins (Mechanic 1) disarms I12/41's trap of 2 some of the time. The pilot chooses Disarm only when the roll the
        // trap's menu holds still comes out as the step wants, and otherwise backs out and saves and loads: the step is done on its
        // first play, never played again from the save before it. Stage 9 stood 17 ticks between tries, which moved nothing.
        var (model, _) = Built;
        var place = Ids.MapObject(0, "I12", 41);
        var chest = Assert.IsType<ContainerObject>(Data.Objects[place]);
        var host = Near(place, g => Assert.True(g.AddMember(Ids.Entity(0x0243))), off: 1.5f);
        var chance = CodeGates.DisarmChance(host.Game.Party, chest.TrapLevel);
        Assert.InRange(chance, 0.01, 0.99);
        var action = model.Actions.Single(a => a.Place == place && a.Kind == kind);
        var run = Run(host, new FlagGoal(kind == ActionKind.Spring ? chest.Exploded!.Value : chest.Opened!.Value));
        var step = run.Play(action, run.Goal);
        output.WriteLine($"disarms {chance:P0}; {step.Summary}");

        Assert.True(step.Done, step.Summary);
        Assert.False(step.Again);
        Assert.Equal(kind == ActionKind.Spring, host.Game.Flags.IsSet(chest.Exploded!.Value));
        Assert.Equal(kind == ActionKind.Open, host.Game.Flags.IsSet(chest.Opened!.Value));
    }

    [Fact]
    public void TheTriesAtATrapSpendNoneOfThePilotsReplans()
    {
        // Each try backs out of the trap's menu and saves and loads, and the route is asked for again; stage 10's jobs at 2076's chest
        // failed stuck after 40 tries for the replans those spent. With one replan allowed, the tries still go on until the trap goes off.
        var (_, graph) = Built;
        var place = Ids.MapObject(0, "I12", 41);
        var chest = Assert.IsType<ContainerObject>(Data.Objects[place]);
        var host = Near(place, g => Assert.True(g.AddMember(Ids.Entity(0x0243))), off: 1.5f);
        var step = new PilotStep(place, UseKind.Press, Expect: [ExpectedEffect.FlagSet(chest.Exploded!.Value)]) { Disarms = false };

        var outcome = new Pilot(graph, PilotOptions.Default with { MaxReplans = 1 }).Run(host, step, 60 * 60 * 5);
        output.WriteLine($"{outcome.Failure} {outcome.Reason}; tried {outcome.TrapTries + 1} times, {outcome.Replans} replans");

        Assert.True(outcome.Done, outcome.Reason);
        Assert.InRange(outcome.TrapTries, 2, Pilot.MostTrapTries);
        Assert.True(host.Game.Flags.IsSet(chest.Exploded!.Value));
    }

    [Fact]
    public void MechanicWaitsWhileAJobStillMeansToLetATrapGoOffThePartyCanLetGoOff()
    {
        // Brenna as she joins (Mechanic 1) disarms I12/41's trap of 2 some of the time. While a cover job means to let it go off, a
        // Mechanic raise waits, since the Rogue's tiers would take her to where she always disarms it (stage 10's 2076); other picks don't.
        var place = Ids.MapObject(0, "I12", 41);
        var chest = Assert.IsType<ContainerObject>(Data.Objects[place]);
        var host = Near(place, g => Assert.True(g.AddMember(Ids.Entity(0x0243))), off: 1.5f);
        var run = Run(host, new CoverGoal([chest.Exploded!.Value]), RunOptions.Default with { WriteSaves = false });
        run.StartCover((CoverGoal)run.Goal);
        var brenna = host.Game.Party.Members.Single(m => m.Entity == Ids.Entity(0x0243));
        BuildPick Raise(Core.Characters.Skill skill) => new(null!, null, (Core.Characters.SkillId)skill, null, default);

        Assert.True(run.HoldsMechanic(brenna, Raise(Core.Characters.Skill.Mechanic)));
        Assert.False(run.HoldsMechanic(brenna, Raise(Core.Characters.Skill.Thief)));
        // A run whose own goal is the trap's flag holds it too.
        Assert.True(Run(host, new FlagGoal(chest.Exploded!.Value)).HoldsMechanic(brenna, Raise(Core.Characters.Skill.Mechanic)));
        // Once the target's covered, or the party always disarms the trap, nothing waits.
        brenna.Skills.Train(Core.Characters.Skill.Mechanic, 9);
        Assert.Equal(1, CodeGates.DisarmChance(host.Game.Party, chest.TrapLevel));
        Assert.False(run.HoldsMechanic(brenna, Raise(Core.Characters.Skill.Mechanic)));
    }

    [Fact]
    public void APartyHurtWhereItCantCampGoesOutToCamp()
    {
        // A house in map set 6 (E07), where no ground lets a party camp, whose door (E07/0) leads out to Overworld L08, where it can. Damage
        // comes off Stamina first, so a battle can leave a thief with none to pick a lock, as stage 10's left Brenna in Maxxen, where no
        // chunk lets a party camp; a party hurt so walks out through the nearest door whose far side lets it camp, and camps.
        var host = Near(Ids.MapObject(6, "E07", 0));
        var alaron = host.Game.Party.Members.Single();
        alaron.Stats.ChangeCurrent(Core.Characters.Stat.Stamina, -alaron.Stats.Modified(Core.Characters.Stat.Stamina));
        var run = Run(host, new FlagGoal(Ids.Flag(1110)), RunOptions.Default with { WriteSaves = false });
        Assert.True(run.Resting.Hurt(host.Game.Party));

        run.GoRest();
        output.WriteLine($"camps {run.Resting.Camps}, Alaron {alaron.Hp}/{alaron.MaxHp}, Stamina {alaron.Stats.Modified(Core.Characters.Stat.Stamina)}");

        Assert.Equal(1, run.RestTrips);
        Assert.InRange(run.Resting.Camps, 1, 4);
        Assert.True(alaron.Stats.Modified(Core.Characters.Stat.Stamina) > 0);
        Assert.Equal(RecordId.Decimal(RecordTypes.MapSet, 0), host.Session.Trek.Chunks.MapSet.Id);
    }

    [Fact]
    public void SavingAndLoadingWhereThePlayerStandsMovesTheWorldsRandomStream()
    {
        // The chunks load again and he's set down afresh, each drawing on it: the roll a trap's menu holds next isn't the one before.
        var host = Near(Ids.MapObject(0, "I12", 41));
        for (var i = 0; i < 3; i++)
        {
            var seed = host.Game.Random.World.Seed;
            Assert.True(host.SaveAndLoad());
            Assert.Equal(HostRun.Done, host.RunUntilControl(600));
            Assert.NotEqual(seed, host.Game.Random.World.Seed);
        }
    }

    [Fact]
    public void TheHelpMenuIsReadFromTheSystemTab()
    {
        var host = PlaythroughHost.NewGame(Data.Set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(60 * 60 * 5));
        var run = Run(host, new FlagGoal(Ids.Flag(3759)));
        var help = run.Model.Actions.Single(a => a.Kind == ActionKind.Help);
        Assert.False(host.Game.Flags.IsSet(Ids.Flag(3759)));
        var step = run.Play(help, run.Goal);
        output.WriteLine($"{step.Summary}; pages {host.Pages.Count}");

        Assert.True(step.Done, step.Summary);
        Assert.True(host.Game.Flags.IsSet(Ids.Flag(3759)));
        Assert.Contains(host.Pages, p => p.Script == Core.Ui.SystemMenu.HelpScript);
        Assert.True(host.PlayerHasControl);
    }

    [Fact]
    public void AStepsKeyItemIsBoughtFirstWhateverItGains()
    {
        // Map 7 (0x010A), which only Talewok's shop sells (JundarInteriors I05/2, 0x03EC): a party with less gold than its price doesn't
        // meet the buying step's gate, and one with more leaves it to the shop.
        var (model, graph) = Built;
        var map = RecordId.Hex(RecordTypes.Item, 0x010A);
        var gate = model.Actions.First(a => a.Buys == map).Requires.OfType<CodeGate>().Single(g => g.Check?.Kind == CodeCheckKind.Buy);
        var poor = GameState.NewGame(Data.Set);
        poor.Party.Gold = 0;
        Assert.False(CodeGates.Meets(gate, poor));
        poor.Party.Gold = 50_000;
        Assert.Null(CodeGates.Meets(gate, poor));

        // Before Rooughah, in Terminor, at the fighters' shop (STTE02, 8/A07/2): the item a step is to buy comes first, though it gains
        // the party least of the stock; then what's better.
        var host = PlaythroughHost.From(AtStorySave('D'));
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        var outfitting = new Outfitting();
        host.Menus = new Levelling(outfitting);
        host.Game.Party.Gold = 50_000;
        var keeper = Ids.MapObject(8, "A07", 2);
        var npc = Assert.IsType<NpcObject>(Data.Objects[keeper]);
        var catalog = host.Game.Party.Inventory.Catalog;
        RecordId? wanted = Core.Items.Shop.For(Data.Set.All<ShopRecord>(RecordTypes.Shop), npc.Entity)!.Stock.Select(s => s.Item)
            .Where(i => !host.Game.Party.HasItem(i) && catalog[i].Price <= 1_000).MinBy(i => outfitting.Gain(host.Game.Party, catalog[i]));
        Assert.NotNull(wanted);
        var state = PlanState.From(model, host.Game);
        var shop = model.Actions.First(a => a.Place == keeper && a.Kind == ActionKind.Talk && a.Way?.End == Core.Scripts.ScriptEndKind.Shop && state.CanDo(a));
        var step = StepTranslation.Translate(shop, model, host.Game, graph).Step!;
        (outfitting.Shopping, outfitting.Buy) = (true, wanted);
        var outcome = new Pilot(graph).Run(host, step with { Expect = [] }, 30_000);
        foreach (var b in outfitting.Bought)
            output.WriteLine(b);
        Assert.True(outcome.Done, outcome.Reason);
        Assert.True(host.Game.Party.HasItem(wanted.Value));
        Assert.Contains($" {catalog[wanted.Value].Name} for ", outfitting.Bought[0]);
    }

    /// <summary>The game at one of the story pak's saves (<see cref="StorySaves"/>), loaded as the runtime loads a save.</summary>
    private GameState AtStorySave(char slot) => StorySaves.Game(Data.Set, slot);

    [Fact]
    public void ACoverRunWithOnlyTheClockLeftWaitsForIt()
    {
        // After the opening it's a little past noon: night (5283) comes in about nine
        // hours, which a cover run waits for where the player stands once nothing else is live.
        var host = PlaythroughHost.NewGame(Data.Set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(60 * 60 * 5));
        Assert.False(host.Game.Flags.Get(Ids.Flag(5283)));
        var start = host.Clock.Ticks;
        var run = Run(host, new CoverGoal([Ids.Flag(5283)]), RunOptions.Default with { WriteSaves = false });
        run.Run();
        var cover = run.Coverage!;
        output.WriteLine(cover.ToString());
        Assert.All(cover.Targets, t => Assert.True(t.State == TargetState.Covered, $"{t.Flag}: {t.State}, {t.Why}"));
        Assert.Empty(run.Played);
        Assert.InRange(host.Clock.Ticks - start, 1, Core.Calendar.GameClock.Day / Core.Calendar.GameClock.DaySpeed);
    }

    [Fact]
    public void AGoodEnoughLoremasterReadsTheLettersToShamsuk()
    {
        // The three letters in Shamsuk's Tower (EhudUnder G03) want the party's best Loremaster above 4 (the Jester's) or 5 (the Emperor's
        // and Fyrsil's), which 1.0 never writes into its flags, so it never shows them. The port does.
        var (model, _) = Built;
        foreach (var (index, least) in new[] { (3, 5), (2, 6), (1, 6) })
        {
            var letter = Ids.MapObject(12, "G03", index);
            var read = Data.Set.Get<ScriptRecord>(((ScriptObject)Data.Objects[letter]).Plays).DoneFlag!.Value;
            foreach (var level in new[] { least - 1, least })
            {
                var host = Near(letter, game => Raise(game, level), off: 0);
                var run = Run(host, new FlagGoal(read));
                var step = run.Play(model.Actions.First(a => a.Place == letter), run.Goal);
                output.WriteLine(step.Summary);
                Assert.Equal(level == least, host.Game.Flags.IsSet(read));
            }
        }

        static void Raise(GameState game, int level)
        {
            var alaron = game.Party.Members.First();
            alaron.Skills.Modify(Core.Characters.Skill.Loremaster, level - alaron.Skills.Modified(Core.Characters.Skill.Loremaster));
            Assert.Equal(level, game.Party.BestSkill(Core.Characters.Skill.Loremaster));
        }
    }

    [Fact]
    public void ThePilotWaitsForTheNightToBringAnNpcOut()
    {
        // Overworld H13/18 is there only at night (5283). From a new game's noon set down by it, the step to talk to it waits where he stands
        // an hour at a time; once night comes, trek's world is built again, as after a backdrop, so the npc is there, and he talks to it.
        var (model, _) = Built;
        var npc = Ids.MapObject(0, "H13", 18);
        var host = Near(npc, off: 6);
        Assert.False(host.Game.Flags.Get(Ids.Flag(5283)));
        var run = Run(host, new FlagGoal(Ids.Flag(5283)));
        var talk = model.Actions.First(a => a.Place == npc && a.Kind == ActionKind.Talk);
        var step = run.Play(talk, run.Goal);
        output.WriteLine(run.Report.ToText());

        Assert.True(step.Outcome!.Used, step.Summary);
        Assert.True(host.Game.Flags.Get(Ids.Flag(5283)));
    }
}
