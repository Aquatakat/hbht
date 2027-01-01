using System.Numerics;
using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.Movement;
using HBHT.Core.Playthrough;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The farewells and the talk of Lodin's sword that the restored content has (docs/systems/restored-mod.md), and the bugfix mod's people who are met again (docs/systems/bugfix-mod.md#people-met-again), over NA 1.0's import.</summary>
public sealed class FixesFarewellsTests(Na10Import fixture, ITestOutputHelper output)
{
    private static readonly RecordId Brenna = Entity(0x0243), Rheda = Entity(0x024C), Arturo = Entity(0x0240), Sholeh = Entity(0x024D), Keelin = Entity(0x0249), Godric = Entity(0x0248), Baird = Entity(0x0241),
        Donovan = Entity(0x0246), Abrecan = Entity(0x023E), Dougal = Entity(0x0247), Lugash = Entity(0x0262);

    private static readonly RecordId MetLugash = RecordId.Parse("fixes:flag/met_lugash"), Street = RecordId.Parse("aidyn:chunk/0/C15"), KeelinAsks = RecordId.Parse("fixes:flag/keelin_asks_to_be_met"),
        ForDougal = RecordId.Parse("fixes:flag/asked_for_dougal"), HerFarewell = RecordId.Parse("restored:flag/rheda_has_a_farewell");

    private PluginSet Original => fixture.Data.Set;

    private PluginSet Plugins => fixture.Data.Fixed;

    private static List<int> Scenes(HeadlessHost host) =>
        [.. host.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().Select(s => Convert.ToInt32(s.Scene.Runner.Script.Id.Key, 16))];

    private static HeadlessHost Start(PluginSet set)
    {
        var host = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        return host;
    }

    private static void Cue(HeadlessHost host, int script, string stage, int marks) =>
        host.Session.Cue(host.Game.Plugins.Get<ScriptRecord>(Script(script)), new ScriptStart(marks), RecordId.Parse(stage));

    // ---- The farewells ----------------------------------------------------------------------------------------------------

    private List<int> Ending(PluginSet set, RecordId[] with, RecordId[] left, RecordId[]? dead = null)
    {
        var host = Start(set);
        foreach (var friend in left)
        {
            Assert.True(host.Game.AddMember(friend));
            host.Game.RemoveMember(friend);
        }
        foreach (var friend in with)
            Assert.True(host.Game.AddMember(friend));
        foreach (var friend in dead ?? [])
            host.Game.Flags.Set(set.Get<EntityRecord>(friend).Member!.Died, true);
        host.Session.Trek.Peaceful = true;
        var before = Scenes(host).Count;
        var mark = host.Transitions.Count;
        Cue(host, 0x04FE, "aidyn:chunk/4/A01", 128);
        // The film and whoever comes follow by themselves, and then the credits, which end the game.
        Assert.Equal(HostRun.Ended, host.RunUntil(_ => false, 400_000));
        Assert.Equal(HostEnd.GameOver, host.End);
        Assert.Empty(host.Warnings);
        var after = host.Transitions.Skip(mark).Select(t => t.Transition).ToList();
        // No trek between them. The film is straight after the last scene, and the credits are last of all.
        Assert.DoesNotContain(after, t => t is Transition.ResumeTrek);
        Assert.Equal(RecordId.Parse("aidyn:cinematic/3"), Assert.Single(after.OfType<Transition.PlayCinematic>()).Cinematic.Id);
        Assert.Equal(0, after[after.FindIndex(t => t is Transition.PlayCinematic)..].OfType<Transition.StartCutScene>().Count(s => s.Scene.Runner.Script.Id == Script(0x04FE)));
        Assert.Single(after[..after.FindIndex(t => t is Transition.PlayCinematic)].OfType<Transition.StartCutScene>());
        Assert.True(after.FindIndex(t => t is Transition.PlayCredits) > after.FindLastIndex(t => t is Transition.EndCutScene));
        Assert.True(Assert.Single(after.OfType<Transition.PlayCredits>()).Ending);
        foreach (var scene in after.OfType<Transition.EndCutScene>())
        {
            Assert.Null(scene.Scene!.Runner.Ending!.Fault);
            Assert.Empty(scene.Scene.Problems);
        }
        var scenes = Scenes(host)[before..];
        output.WriteLine(string.Join(' ', scenes.Select(s => $"0x{s:X4}")));
        return scenes;
    }

    /// <summary>With no one to say farewell, the credits follow the film, as the original has it whoever's there.</summary>
    [Fact]
    public void TheFilmFollowsTheLastSceneAloneWithNoOneToSayFarewell()
    {
        Assert.Equal([0x04FE], Ending(Plugins, [], []));
        Assert.Equal([0x04FE], Ending(Original, [Brenna, Rheda, Godric], [Arturo]));
    }

    /// <summary>All eight play, one after another, whether they're with Alaron or have left him, and then the credits.</summary>
    [Fact]
    public void EveryoneSaysFarewellAfterTheFilm() =>
        Assert.Equal([0x04FE, 0x04FF, 0x0502, 0x0501, 0x0508, 0x0505, 0x0506, 0x0507, 0x0503], Ending(Plugins, [Brenna, Donovan, Keelin], [Rheda, Arturo, Sholeh, Godric, Baird]));

    /// <summary>The dead and the never met don't come, whoever is the last of those who do.</summary>
    [Fact]
    public void OnlyThoseWhoLiveAndHaveTravelledWithAlaronCome()
    {
        Assert.Equal([0x04FE, 0x04FF, 0x0503], Ending(Plugins, [Brenna, Godric, Sholeh], [Arturo], [Arturo, Sholeh]));
        Assert.Equal([0x04FE, 0x0506], Ending(Plugins, [Baird], [Rheda], [Rheda]));
    }

    /// <summary>The farewells are only to be had after the last scene: no one walking the castle before it sets one off.</summary>
    [Fact]
    public void NoFarewellPlaysBeforeTheLastScene()
    {
        var game = GameState.NewGame(Plugins);
        Assert.True(game.AddMember(Rheda));
        Assert.True(game.Flags.IsSet(HerFarewell));
        Assert.False(game.Flags.IsSet(Flag(5204)));
        game.Flags.Set(Flag(599), true);
        Assert.True(game.Flags.IsSet(Flag(5204)));
        // And where trek would start again, were a mod to take the chain away, is somewhere to stand, among the farewells.
        var back = Plugins.Get<TriggerRecord>(RecordId.Parse("restored:trigger/farewells")).Do.OfType<ScriptOp.TrekReturnTo>().Single();
        var chunk = Plugins.Get<ChunkRecord>(back.Place);
        var set = Plugins.Get<MapSetRecord>(chunk.MapSet);
        var at = set.Origin(chunk) + back.Position;
        Assert.True(new Footing(Plugins, set).Under(at, at.Y).Holds);
        Assert.All(chunk.Objects.OfType<ScriptObject>().Where(o => o.Label.EndsWith("farewell", StringComparison.Ordinal)), o => Assert.True(Vector3.Distance(o.Position, back.Position) < o.Radius));
    }

    /// <summary>Brenna and Keelin speak of love only to an Alaron who has had the scenes it follows from, and of the rest to any.</summary>
    [Theory]
    [InlineData(0x04FF, new int[0], new[] { 13, 22 })]
    [InlineData(0x04FF, new[] { 329 }, new[] { 13, 22 })]
    [InlineData(0x04FF, new[] { 206, 329 }, new[] { 13, 22, 33 })]
    [InlineData(0x0505, new[] { 333, 486, 557 }, new[] { 9, 18 })]
    [InlineData(0x0505, new[] { 354 }, new[] { 9, 18, 32 })]
    public void LoveIsOnlySpokenOfWhereThereWasSome(int script, int[] flags, int[] offered)
    {
        var game = GameState.NewGame(Plugins);
        foreach (var flag in flags)
            game.Flags.Set(Flag(flag), true);
        List<IReadOnlyList<int>> menus = [];
        Play(game.RunScript(Plugins.Get<ScriptRecord>(Script(script)), new CueLog()), (_, choices) =>
        {
            if (choices.Count > 0)
                menus.Add(choices);
            return 0;
        });
        Assert.Equal(offered, Assert.Single(menus));
    }

    /// <summary>Rheda's talking takes her toward Alaron, by more or less with how fast her lines are read, and she goes back unseen, so that she's never in him.</summary>
    [Theory]
    [InlineData(15)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(150)]
    public void RhedaDoesntWalkIntoAlaronAsTheyTalk(int ticks)
    {
        var host = HeadlessHost.From(GameState.NewGame(Plugins), HeadlessOptions.Default, null, opening: false);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        host.Conversations = new Reads(ticks);
        var placed = Plugins.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/4/A01")).Objects.OfType<ScriptObject>().Single(o => o.Plays == Script(0x0502));
        host.Session.Cue(Plugins.Get<ScriptRecord>(Script(0x0502)), new ScriptStart(placed.Marks), placed.Stage!.Value);
        var (least, last) = (float.MaxValue, 0);
        host.RunUntil(h =>
        {
            if (h.Session.Scene is { Actors: [var alaron, var rheda], Runner.Page.Line: { } line })
            {
                var apart = rheda.Body.Sphere.Position - alaron.Body.Sphere.Position;
                (least, last) = (MathF.Min(least, new System.Numerics.Vector2(apart.X, apart.Z).Length()), line.Node);
            }
            return last > 0 && h.PlayerHasControl;
        }, 100_000);
        Assert.Equal(24, last);
        Assert.True(least > 0.35f, $"{least} apart");
    }

    private sealed class Reads(int ticks) : IConversationPolicy
    {
        public int ReadTicks => ticks;

        public int Choose(ChoiceContext page) => 0;
    }

    /// <summary>The bot's planner finds the way to the ending through the farewells, from a party that has some to say.</summary>
    [Fact]
    public void TheBotFindsTheEnding()
    {
        var model = QuestModel.Build(Plugins);
        var game = StorySaves.Game(Plugins, 'A');
        var start = PlanState.From(model, game);
        Assert.True(new QuestPlanner(model).Plan(start, new EndingGoal()).Found);
        Assert.True(new QuestPlanner(model).Plan(PlanState.From(model, GameState.NewGame(Plugins)), new EndingGoal()).Found);
    }

    // ---- Lugash -----------------------------------------------------------------------------------------------------------

    /// <summary>Runs from the first fight it can.</summary>
    private sealed class RunsAway : IBattlePolicy
    {
        public PlayerInput Tick(HeadlessHost host, Battle battle)
        {
            if (battle.CanFlee && battle.Pause())
                battle.Unpause(flee: true);
            return new PlayerInput(Vector2.Zero);
        }
    }

    private (HeadlessHost Host, List<int> Scenes) RunFromLugash(PluginSet set, Action<GameState>? with, params RecordId[] companions)
    {
        var host = Start(set);
        foreach (var companion in companions)
            Assert.True(host.Game.AddMember(companion));
        with?.Invoke(host.Game);
        host.Battles = new RunsAway();
        var before = Scenes(host).Count;
        Cue(host, 0x04D1, "aidyn:chunk/9/G03", 128);
        Assert.Equal(HostRun.Done, host.RunUntil(h => h.BattlesFought.Count > 0 && h.PlayerHasControl, 100_000));
        Assert.Empty(host.Warnings);
        return (host, Scenes(host)[before..]);
    }

    /// <summary>Having run from Lugash, the party talks of the sword, where Baird is there to, and only until they have it.</summary>
    [Fact]
    public void ThePartyTalksOfTheSwordAfterRunningFromLugash()
    {
        Assert.Equal([0x04D1, 0x04D0], RunFromLugash(Plugins, null, Baird, Abrecan, Godric).Scenes);
        Assert.Equal([0x04D1, 0x04D0], RunFromLugash(Plugins, null, Baird).Scenes);
        Assert.Equal([0x04D1], RunFromLugash(Plugins, null, Abrecan, Godric).Scenes);
        Assert.Equal([0x04D1], RunFromLugash(Plugins, g => g.Flags.Set(Flag(531), true), Baird).Scenes);
        Assert.Equal([0x04D1], RunFromLugash(Original, null, Baird, Abrecan, Godric).Scenes);
    }

    /// <summary>In his own room: the scene plays as the party walks in, they run, talk, and are put out where the original puts them, and he's there to meet again.</summary>
    [Fact]
    public void AfterTheTalkThePartyIsPutOutOfLugashsRoom()
    {
        var game = GameState.NewGame(Plugins);
        Assert.True(game.AddMember(Baird));
        // Oriana's hut's and the opening's scenes are behind them, and the dragon has had its offering.
        foreach (var flag in new[] { 5, 458, 518, 4279 })
            game.Flags.Set(Flag(flag), true);
        var room = Plugins.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/9/G03"));
        var host = HeadlessHost.From(game, start: new GameStart(Plugins.Get<MapSetRecord>(room.MapSet), room.Name, new Vector3(20, 2, 9), new Vector2(0, -1), SetDown: true), opening: false);
        host.Battles = new RunsAway();
        Assert.Equal(HostRun.Done, host.RunUntil(h => h.BattlesFought.Count > 0 && h.PlayerHasControl && !game.Flags.IsSet(Flag(532)), 100_000));
        Assert.Equal([0x04D1, 0x04D0], Scenes(host));
        Assert.Equal("G01", host.Session.Trek.Chunks.ChunkAt(host.Session.Trek.Player.Sphere.Position)!.Name);
        Assert.True(game.Flags.IsSet(Flag(5250)));
        Assert.Empty(host.Warnings);
    }

    /// <summary>Only those who are there speak, and someone names Maxxen whoever is.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void WhoIsThereSpeaksOfTheSword(bool abrecan, bool godric)
    {
        var game = GameState.NewGame(Plugins);
        Assert.True(game.AddMember(Baird));
        Assert.True(!abrecan || game.AddMember(Abrecan));
        Assert.True(!godric || game.AddMember(Godric));
        var script = Plugins.Get<ScriptRecord>(Script(0x04D0));
        var runner = game.RunScript(script, new CueLog());
        List<RecordId> speakers = [];
        var maxxen = false;
        Play(runner, (line, _) =>
        {
            speakers.Add(line.Speaker!.Value);
            maxxen |= line.Text == "Maxxen.";
            return 0;
        });
        Assert.True(maxxen);
        Assert.Equal((abrecan, godric), (speakers.Contains(Abrecan), speakers.Contains(Godric)));
    }

    /// <summary>Lugash greets Alaron as one who returns, each time but the first, with the sword and without.</summary>
    [Fact]
    public void LugashRemembersAlaron()
    {
        var game = GameState.NewGame(Plugins);
        static bool Returns(IReadOnlyList<(int, string Text)> said) => said.Any(l => l.Text.StartsWith("Human... You return", StringComparison.Ordinal));
        Assert.False(Returns(Say(game, Script(0x04D1))));
        Assert.True(game.Flags.IsSet(MetLugash));
        // His room's tripwire clears the original's flag as the party is put out of it.
        game.Flags.Set(Flag(532), false);
        var again = Say(game, Script(0x04D1));
        Assert.True(Returns(again));
        Assert.DoesNotContain(again, l => l.Node == 29);
        game.Flags.Set(Flag(532), false);
        Assert.True(Returns(Say(game, Script(0x04D6))));
        // With the sword from the start, he has never seen Alaron.
        Assert.False(Returns(Say(GameState.NewGame(Plugins), Script(0x04D6))));

        var was = GameState.NewGame(Original);
        Say(was, Script(0x04D1));
        was.Flags.Set(Flag(532), false);
        Assert.False(Returns(Say(was, Script(0x04D6))));
    }

    // ---- Dougal -----------------------------------------------------------------------------------------------------------

    /// <summary>Dougal can be asked along from when Shamsuk is beaten, before the Horn and after, and his end at Yeraza's door waits for the Horn.</summary>
    [Fact]
    public void DougalWaitsFromWhenShamsukIsBeaten()
    {
        var game = GameState.NewGame(Plugins);
        Assert.False(game.Flags.IsSet(Flag(5414)));
        game.Flags.Set(Flag(458), true);
        Assert.True(game.Flags.IsSet(Flag(5414)));
        Assert.True(game.AddMember(Dougal));
        Assert.False(game.Flags.IsSet(Flag(5414)));
        Assert.False(game.Flags.IsSet(Flag(5194)));
        game.Flags.Set(Flag(551), true);
        Assert.True(game.Flags.IsSet(Flag(5194)));
        game.RemoveMember(Dougal);
        Assert.True(game.Flags.IsSet(Flag(5414)));
        Assert.False(game.Flags.IsSet(Flag(5194)));

        var was = GameState.NewGame(Original);
        was.Flags.Set(Flag(458), true);
        Assert.False(was.Flags.IsSet(Flag(5414)));
    }

    /// <summary>The party is asked to make room for someone to play the Horn only once Zaratas has spoken of it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHornIsSpokenOfOnceItsKnownOf(bool met)
    {
        var game = GameState.NewGame(Plugins);
        game.Flags.Set(Flag(458), true);
        game.Flags.Set(Flag(518), met);
        game.Flags.Set(Flag(573), true);
        foreach (var companion in new[] { Arturo, Rheda, Godric })
            Assert.True(game.AddMember(companion));
        var script = Plugins.Get<ScriptRecord>(Script(0x04EA));
        var runner = game.RunScript(script, new CueLog());
        List<string> said = [];
        Play(runner, (line, choices) =>
        {
            said.Add(line.Text);
            if (runner.Playing.Id != script.Id)
                return choices.Count - 1;
            return Math.Max(0, choices.ToList().FindIndex(c => c is 36 or 41));
        });
        foreach (var line in said)
            output.WriteLine(line);
        Assert.Equal(met, said.Any(t => t.Contains("play the Horn", StringComparison.Ordinal)));
        Assert.Contains(said, t => t.Contains("no one is leaving", StringComparison.Ordinal));
        Assert.False(game.Flags.IsSet(ForDougal));
    }

    // ---- Keelin -----------------------------------------------------------------------------------------------------------

    /// <summary>Keelin is in the street from when she's seen on the bridge until she's promised, met or to be found in Terminor.</summary>
    [Fact]
    public void KeelinIsInPortSaiidUntilShesPromisedMetOrInTerminor()
    {
        foreach (var gone in new[] { 248, 263, 265, 363 })
        {
            var game = GameState.NewGame(Plugins);
            Assert.False(game.Flags.IsSet(KeelinAsks));
            game.Flags.Set(Flag(245), true);
            Assert.True(game.Flags.IsSet(KeelinAsks));
            game.Flags.Set(Flag(gone), true);
            Assert.False(game.Flags.IsSet(KeelinAsks), $"{gone}");
        }
    }

    /// <summary>Promised, she says where she'll be if she's asked again, and at the inn that Alaron has come after all.</summary>
    [Fact]
    public void KeelinAsksToBeMetAndIsGladOfIt()
    {
        var talk = Plugins.Get<ChunkRecord>(Street).Objects.OfType<NpcObject>().Single(n => n.Entity == Keelin).Script!;
        static bool Came(IReadOnlyList<(int Node, string)> said) => said.Any(l => l.Node == 42);
        var game = GameState.NewGame(Plugins);
        game.Flags.Set(Flag(245), true);
        Assert.Equal(2, Say(game, talk, 0).Count);
        Assert.False(game.Flags.IsSet(Flag(248)));
        Assert.False(Came(Say(GameState.NewGame(Plugins), Script(0x0410), 0)));
        Assert.Contains(Say(game, talk, 1, 1), l => l.Node == 12);
        Assert.True(game.Flags.IsSet(Flag(248)));
        Assert.Single(Say(game, talk));
        Assert.True(Came(Say(game, Script(0x0410), 0)));
    }

    /// <summary>She has floor under her, room about her, and the shops' doors and those who walk there are clear of her.</summary>
    [Fact]
    public void KeelinHasAPlaceToStand()
    {
        var chunk = Plugins.Get<ChunkRecord>(Street);
        var keelin = chunk.Objects.OfType<NpcObject>().Single(n => n.Entity == Keelin);
        Assert.All(chunk.Objects.Where(o => o is NpcObject or TeleporterObject && o != keelin), o => Assert.True(Vector3.Distance(o.Position, keelin.Position) > 4, $"{o.Index}"));
        var set = Plugins.Get<MapSetRecord>(chunk.MapSet);
        var at = set.Origin(chunk) + keelin.Position;
        Assert.True(new Footing(Plugins, set).Under(at, at.Y).Holds);
        Assert.Contains(chunk.Objects.OfType<WanderNodeObject>(), n => chunk.ObjectId(n.Index) == keelin.Home && n.Position == keelin.Position);
    }

    // ---- Playing a script -------------------------------------------------------------------------------------------------

    private static void Play(ScriptRunner runner, Func<ScriptLine, IReadOnlyList<int>, int> choose)
    {
        runner.Start();
        for (var pages = 0; runner.Status != ScriptStatus.Ended; pages++)
        {
            Assert.True(pages < 500, "It doesn't end.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                if (runner.Wait == ScriptWait.Timer)
                    runner.Step(int.MaxValue);
                else
                    runner.Resume();
                continue;
            }
            var page = runner.Page!;
            var choice = choose(page.Line, [.. page.Choices.Select(c => c.Node)]);
            if (page.Choices.Count == 0)
                runner.Continue();
            else
                runner.Choose(choice);
        }
        Assert.Null(runner.Ending!.Fault);
    }

    /// <summary>What's said in a script, by the nodes, its done flag set as it ends. The choices are taken in turn, and the last over again, or the first of each where none are given.</summary>
    private static List<(int Node, string Text)> Say(GameState game, RecordId id, params int[] choices)
    {
        var script = game.Plugins.Get<ScriptRecord>(id);
        List<(int, string)> said = [];
        var menus = 0;
        Play(game.RunScript(script, new CueLog()), (line, offered) =>
        {
            said.Add((line.Node, line.Text));
            return offered.Count == 0 || choices.Length == 0 ? 0 : choices[Math.Min(menus++, choices.Length - 1)];
        });
        if (script.Done is { } done)
            game.Flags.Set(done, true);
        return said;
    }
}
