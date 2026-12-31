using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The sample mod in <c>mods/sample</c> (docs/modding.md) over NA 1.0's base plugin: Maren, a trainer it adds to the Overworld's I08,
/// her quest for the bow in a chest it adds to K08, her bounty on beasts in Lua with the ledger and the tally that show it, and its rebalanced Dragon Flames. The quest plays as a
/// player would play it, through her conversation, the chest and her training, and lives on through a save; the bounty is paid in a battle.
/// <c>hbht-cli playthrough run --goal flag:sample:flag/returned</c> plays the same quest in trek, with the mod installed.
/// </summary>
public sealed class SampleModTests(Na10Import fixture)
{
    private static readonly RecordId Maren = RecordId.Parse("sample:entity/maren");
    private static readonly RecordId Talk = RecordId.Parse("sample:script/maren");
    private static readonly RecordId Bow = RecordId.Parse("sample:item/marens_bow");
    private static readonly RecordId Asked = RecordId.Parse("sample:flag/asked");
    private static readonly RecordId Returned = RecordId.Parse("sample:flag/returned");
    private static readonly RecordId ChestId = RecordId.Parse("aidyn:mapobject/0/K08/sample:chest");

    private static string ModFolder => Path.Combine(TestRoms.RepoRoot(), "mods", "sample");

    private PluginSet Load() => PluginSet.Load([fixture.Data.Dir, ModFolder]);

    [Fact]
    public void TheSampleModLoadsCleanOverTheBaseGame()
    {
        var set = Load();
        var report = set.Validate(unread: false);
        Assert.True(report.IsClean, report.Describe());
        Assert.Empty(set.Conflicts);

        // Its objects follow each chunk's own, by their names.
        var i08 = set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08"));
        var maren = Assert.IsType<NpcObject>(i08.Object(RecordId.Parse("aidyn:mapobject/0/I08/sample:maren")));
        Assert.Equal((Maren, Talk), (maren.Entity, maren.Script));
        Assert.True(maren.Index >= fixture.Data.Chunk(i08.Id).Objects.Count);
        var k08 = set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/K08"));
        Assert.Equal(Bow, Assert.IsType<ContainerObject>(k08.Object(ChestId)).Item);
    }

    /// <summary>The quest atlas sees the mod's trigger: what it checks and what its Lua declares.</summary>
    [Fact]
    public void TheAtlasSeesTheBountysFlags()
    {
        var index = QuestIndex.Build(Load());
        var bounty = RecordId.Parse("sample:trigger/bounty");
        Assert.Contains(new FlagUse(Returned, bounty, FlagAccess.Read, FlagRole.TriggerOp), index.UsesOf(Returned));
        Assert.Contains(new FlagUse(RecordId.Parse("sample:flag/hunted"), bounty, FlagAccess.Set, FlagRole.Lua), index.UsesBy(bounty));
    }

    [Fact]
    public void MarensQuestPlaysFromHerFirstWordsToHerLessons()
    {
        var set = Load();
        var game = GameState.NewGame(set);
        var log = new CueLog();
        var gold = game.Party.Gold;

        // Meeting her: she asks for the bow, and the journal says so.
        var first = ToMenu(TalkTo(game, log));
        Assert.Equal("Would you look for it?", first.Page!.Line.Text);
        first.Choose(0);
        Finish(first);
        Assert.True(game.Flags.IsSet(Asked));
        Assert.True(game.Flags.Lists(RecordId.Parse("sample:journal/asked")));

        // Without it she sends the party on.
        var again = TalkTo(game, log);
        Assert.Contains("Look on past the Mirari houses", again.Page!.Line.Text, StringComparison.Ordinal);
        Finish(again);

        // The chest in K08 is there now that she's asked, and holds the bow.
        var host = new RecordingMapObjectHost();
        var use = new MapObjectUse(game, MenuText.From(set), host);
        var k08 = LoadedMap.Activate(set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/K08")), Worlds.Chunk(), game.Flags, game.Memory,
            Kinds.Container, game.Party, new Lcg());
        var chest = (ContainerObject)k08[ChestId]!;
        Assert.True(k08.IsActive(chest.Index));
        use.Use(k08, chest);
        Assert.True(game.Flags.IsSet(RecordId.Parse("sample:flag/chest_opened")));
        Assert.Contains(host.Loots[^1].Loot.Stacks, s => s.Item.Id == Bow);
        Assert.True(game.Party.Inventory.Add(Bow));

        // Showing it to her: she lets the party keep it, pays them and offers her lessons.
        var experience = game.Party.Leader!.TotalExp;
        var back = ToMenu(TalkTo(game, log));
        Assert.Equal("Shall we begin a lesson?", back.Page!.Line.Text);
        Assert.True(game.Flags.IsSet(Returned));
        Assert.True(game.Flags.Lists(RecordId.Parse("sample:journal/returned")));
        Assert.True(game.Party.HasItem(Bow));
        Assert.Equal(gold + 50, game.Party.Gold);
        // 150, by the progression record's award, as every award is.
        Assert.Equal(experience + (uint)(150 * game.Rules.Progression.ExperienceAward), game.Party.Leader.TotalExp);

        // Her lessons: the conversation ends in training, with her as the trainer, teaching from her own sheet.
        back.Choose(0);
        Finish(back);
        Assert.Equal((ScriptEndKind.Train, Maren), (back.Ending!.Kind, back.Ending.Speaker));
        Assert.IsType<Transition.OpenTraining>(Assert.Single(Transition.AfterScript(game, back.Ending, Maren)));
        var trainer = Trainer.Of(set.Get<EntityRecord>(Maren), game.Rules, set)!;
        Assert.False(trainer.Free);
        Assert.Equal([SkillId.Of(RecordIds.Skill(2)), SkillId.Of(RecordIds.Skill(6)), SkillId.Of(RecordIds.Skill(7)), SkillId.WeaponSkill(4), SkillId.WeaponSkill(9)],
            trainer.SkillsOffered);

        // A save keeps the mod's flags, journal and item, and loads with the mod. The journal takes its entries as the flags come up
        // to date, which each tick does.
        game.Flags.Process();
        Assert.Equal([RecordId.Parse("sample:journal/asked"), RecordId.Parse("sample:journal/returned")], game.Flags.JournalOrder);
        var loaded = GameState.Load(set, game.Save());
        Assert.True(loaded.Flags.IsSet(Returned));
        Assert.True(loaded.Party.HasItem(Bow));
        Assert.Equal(game.Flags.JournalOrder, loaded.Flags.JournalOrder);
    }

    [Fact]
    public void HerBountyIsPaidInLuaForEachRatThePartyKillsOnceSheHasHerBow()
    {
        var set = Load();
        var hunted = RecordId.Parse("sample:flag/hunted");

        // Before the bow is back, no bounty: the trigger's if holds the handler back.
        var before = TestBattles.Plain(set);
        var gold = before.Game.Party.Gold;
        TestBattles.Turn(before, TestBattles.Zone(before), _ => true);
        Assert.True(before.Battle.ForceWin());
        Assert.Equal(gold, before.Game.Party.Gold);
        Assert.False(before.Game.Flags.IsSet(hunted));
        Assert.False(before.Game.Lua.Started);

        // After, each giant rat killed in the first round pays twice its 2 gold, says so in the battle's log and, the first time, sets the
        // flag whose journal entry tells of it.
        var after = TestBattles.Plain(set);
        after.Game.Flags.Set(Returned, true);
        gold = after.Game.Party.Gold;
        TestBattles.Turn(after, TestBattles.Zone(after), _ => true);
        Assert.Equal(1, after.Battle.Round);
        Assert.True(after.Battle.ForceWin());
        var rats = after.Battle.Combatants.Count(c => c.Hostile && c.Sheet.IsDead);
        Assert.True(rats > 0);
        Assert.Equal(gold + (uint)(4 * rats), after.Game.Party.Gold);
        // The log notes a line as it changes, so one line for the lot.
        Assert.Contains("Maren's bounty: 4 gold for the giant rat.", after.Battle.Log);
        Assert.True(after.Game.Flags.IsSet(hunted));
        Assert.True(after.Game.Flags.IsSet(Bagged("rat")));
        Assert.False(after.Game.Flags.IsSet(Bagged("tomb_rat")));
        after.Game.Flags.Process();
        Assert.True(after.Game.Flags.Lists(RecordId.Parse("sample:journal/hunted")));
        Assert.Empty(after.Game.Lua.Problems);
        Assert.Empty(after.Battle.Problems);
    }

    private static RecordId Bagged(string beast) => RecordId.Parse($"sample:flag/bagged_{beast}");

    /// <summary>Asked how the hunt goes, she shows her ledger once the talk's over: every beast she pays for, a mark by those that have been brought down, and a page on the one that's picked.</summary>
    [Fact]
    public void HerLedgerSaysHowTheHuntGoes()
    {
        var set = Load();
        var host = Play(set);
        var game = host.Session.Game;
        foreach (var flag in new[] { Returned, Bagged("rat"), Bagged("bear") })
            game.Flags.Set(flag, true);
        var talk = ToMenu(TalkTo(game, new CueLog()));
        Assert.Equal(["Yes, teach me.", "How does the hunt go?", "Another time."], talk.Page!.Choices.Select(c => c.Text));
        talk.Choose(1);
        Finish(talk);
        Run(host, 2);
        var ledger = host.Session.Menus.Top!;
        Assert.Equal((9, 2), (ledger.RowsOf("beasts"), ledger.Value("count")));

        var run = Show(set, new CustomModel(ledger, TrekHudModel.For(host.Session.Trek)), ledger.Record);
        Assert.Equal((9, 2), (run.Pieces.Count(p => p.Element == "name"), run.Pieces.Count(p => p.Element == "marked")));
        var pages = new List<string>();
        for (var beast = 0; beast < 9; beast++)
        {
            run.Update();
            pages.Add(About());
            // All that she says of it is on the page.
            Assert.True(Assert.Single(run.Pieces, p => p.Element == "about_says").Box.Bottom <= Assert.Single(run.Pieces, p => p.Element == "right").Inside.Bottom, pages[^1]);
            host.Press(MenuAction.Down);
            Run(host, 12);
        }
        Assert.Equal(["Giant rat", "Tomb rat", "Giant bat", "Wolf", "Boar", "Dire wolf", "Giant boar", "Bear", "Cave bear"], pages);
        host.Press(MenuAction.Back);
        Run(host, 30);
        Assert.Null(host.Session.Menus.Top);
        Assert.Equal(GameMode.Trek, host.Session.Mode);
        Assert.Empty(host.Warnings);

        string About() => (string)ledger.Value("beasts", Assert.Single(run.Pieces, p => p.Element == "about_name").Row, "name")!;
    }

    /// <summary>Her tally is beside the HUD once she has her bow, counts what's been brought down, and goes at the player's switch.</summary>
    [Fact]
    public void HerTallyIsBesideTheHudUntilItsSwitchedOff()
    {
        var set = Load();
        var (host, settings) = (Play(set), new Settings());
        settings.Controls.Offer(ModSettings.For(set).Controls);
        Assert.Equal(["Key:B"], settings.Controls.Get("setting.sample:tally"));
        var prompts = new ButtonPrompts(() => settings.Controls);
        prompts.Ties.Switches = new PlayerSwitches(set, () => settings);
        var run = Show(set, TrekHudModel.For(host.Session.Trek), Assert.Single(HudsAlongside.Of(set, MenuKind.TrekHud)), prompts);
        Step();
        Assert.Empty(run.Pieces);

        host.Session.Game.Flags.Set(Returned, true);
        Step();
        Assert.Contains(run.Pieces, p => p.Element == "says");
        Assert.DoesNotContain(run.Pieces, p => p.Element == "bar");
        foreach (var beast in new[] { "rat", "wolf", "cave_bear" })
            host.Session.Game.Flags.Set(Bagged(beast), true);
        Step();
        Assert.Equal(3, run.Told.Value("count"));
        Assert.Equal(Width("track") / 3, Width("bar"), 1f);

        var setting = ModSettings.For(set).ByControl("setting.sample:tally")!;
        ModSettings.Set(setting, settings, ModSettings.At(setting, settings) + 1);
        settings.Notify();
        Step();
        Assert.Empty(run.Pieces);
        Assert.Null(run.LuaProblem);

        float Width(string element) => Assert.Single(run.Pieces, p => p.Element == element).Box is var box ? box.Right - box.Left : 0;

        void Step()
        {
            Run(host, 2);
            run.Update();
        }
    }

    /// <summary>The game in trek, with nothing that it brings up closed by itself.</summary>
    private static HeadlessHost Play(PluginSet set)
    {
        var host = HeadlessHost.From(StorySaves.Game(set, 'C'), HeadlessOptions.Default with { LeavesMenus = false }, opening: false);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        return host;
    }

    private static void Run(HeadlessHost host, int ticks)
    {
        for (var i = 0; i < ticks; i++)
            host.Step();
    }

    private static MenuRun Show(PluginSet set, IMenuModel model, MenuRecord menu, ButtonPrompts? prompts = null)
    {
        var run = new MenuRun(set, model, menu, prompts: prompts);
        run.Resize(1920, 1080);
        run.Update();
        return run;
    }

    [Fact]
    public void DragonFlamesCostsLessAndBurnsHotterWithRankAndKeepsTheRestOfItsRecord()
    {
        var id = RecordId.Hex(RecordTypes.Spell, 0x0303);
        var before = fixture.Data.Set.Get<SpellRecord>(id);
        var after = Load().Get<SpellRecord>(id);
        Assert.Equal((10, 7), (before.Stamina, after.Stamina));
        var flames = Assert.IsType<DamageEffect>(Assert.Single(after.Effects!));
        Assert.Equal([2, 2, 3, 7], new[] { 0, 1, 2, 10 }.Select(flames.DiceCount.At));
        Assert.Equal(Assert.IsType<DamageEffect>(Assert.Single(before.Effects!)).Elements, flames.Elements);
        Assert.Equal(before with { Stamina = 7, Description = after.Description, Effects = after.Effects }, after);
    }

    /// <summary>Starts her conversation, at its first page.</summary>
    private static ScriptRunner TalkTo(GameState game, CueLog log)
    {
        var runner = game.RunScript(game.Plugins.Get<ScriptRecord>(Talk), log);
        runner.Start();
        return runner;
    }

    /// <summary>Goes on to the conversation's next menu.</summary>
    private static ScriptRunner ToMenu(ScriptRunner runner)
    {
        for (var i = 0; i < 50 && runner.Page is { Choices.Count: 0 }; i++)
            runner.Continue();
        return runner;
    }

    private static void Finish(ScriptRunner runner)
    {
        for (var i = 0; i < 50 && runner.Status != ScriptStatus.Ended; i++)
            runner.Continue();
        Assert.Equal(ScriptStatus.Ended, runner.Status);
    }
}
