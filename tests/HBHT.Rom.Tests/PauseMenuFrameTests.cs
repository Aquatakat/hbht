using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The pause menu's frame as the importer writes it, <c>aidyn:menu/pause</c> and its scroll: when it takes presses and has closed, by the tick with nothing drawing it, and what it draws where (docs/systems/menus.md#the-pause-menu).</summary>
public sealed class PauseMenuFrameTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    private Na10Import.Loaded Data => fixture.Data;

    public void Dispose() => _temp.Dispose();

    private PluginSet Load(string patch) => PluginSet.LoadWithProblems([Data.Dir, _temp.Mod("m", $"[{patch}]")]);

    private static int Until(PauseFrame frame, PausePhase phase)
    {
        for (var ticks = 0; ; ticks++)
        {
            if (frame.Phase == phase)
                return ticks;
            Assert.True(ticks < 2000, $"It's still {frame.Phase}, and not {phase}.");
            frame.Step();
        }
    }

    /// <summary>What 1.0's actor took: its animations' lengths, 37 and 53 ticks to open and 39 and 53 to close, with the world's 13 before and after, and the Party tab's closing 30 of the others' first.</summary>
    [Theory]
    [InlineData(PauseTab.System, PauseTab.System, false, true, 0, 52, 53)]
    [InlineData(PauseTab.System, PauseTab.System, false, true, 300, 52, 53)]
    [InlineData(PauseTab.World, PauseTab.World, false, true, 300, 52, 53)]
    [InlineData(PauseTab.System, PauseTab.Party, false, true, 300, 52, 97)]
    [InlineData(PauseTab.Party, PauseTab.Party, false, true, 300, 68, 97)]
    [InlineData(PauseTab.Party, PauseTab.World, false, true, 300, 68, 53)]
    // Closed at once, and partway out to a wider screen's sides, it turns back from there.
    [InlineData(PauseTab.Party, PauseTab.Party, false, true, 0, 68, 67)]
    [InlineData(PauseTab.Party, PauseTab.Party, false, true, 20, 68, 87)]
    // Training's, barter's, whose world is bright again at once, and the System tab's in a battle off a turn.
    [InlineData(PauseTab.Party, PauseTab.Party, true, true, 300, 68, 68)]
    [InlineData(PauseTab.Party, PauseTab.Party, true, false, 300, 68, 55)]
    [InlineData(PauseTab.System, PauseTab.System, true, true, 0, 68, 67)]
    public void ItTakesPressesAndHasClosedAfterAsLongAsItsActorTook(PauseTab on, PauseTab from, bool isAlone, bool brightens, int stays, int opens, int closes)
    {
        var frame = new PauseFrame(Data.Set, Data.Set.Get<MenuRecord>(Engine.PauseMenus.Pause), on, isAlone, brightens);
        Assert.Equal(opens, Until(frame, PausePhase.Open));
        for (var i = 0; i < stays; i++)
            frame.Step();
        frame.Close(from);
        Assert.Equal(closes, Until(frame, PausePhase.Closed));
        Assert.Equal(255, frame.Tint);
    }

    /// <summary>Whatever a mod's record says of its transitions, the menu can be opened and closed.</summary>
    [Theory]
    [InlineData("""{ "patch": "aidyn:menu/pause", "transitions": null }""", 14, 14)]
    [InlineData("""{ "patch": "aidyn:menu/pause", "elements": { "scroll": { "menu": null } } }""", 68, 14)]
    [InlineData("""{ "patch": "aidyn:menu/scroll", "tracks": { "unroll": { "stops": { "open": 3600 } } } }""", 614, 614)]
    [InlineData("""{ "patch": "aidyn:menu/pause", "transitions": { "opening_party": { "input": 999999 } } }""", 614, 97)]
    [InlineData("""{ "patch": "aidyn:menu/pause", "transitions": { "opening_party": { "input": -5, "moves": [{ "track": "nothing", "to": "nowhere" }] }, "closing_party": { "moves": [{ "track": "scroll.unroll", "to": "nowhere" }] } } }""", 14, 14)]
    [InlineData("""{ "patch": "aidyn:menu/pause", "transitions": { "opening_party": { "meanwhile": true }, "closing_party": { "meanwhile": true } } }""", 55, 85)]
    public void ABrokenOrAbsurdTransitionStillEnds(string patch, int most, int mostToClose)
    {
        var set = Load(patch);
        var frame = new PauseFrame(set, set.Get<MenuRecord>(Engine.PauseMenus.Pause), PauseTab.Party);
        Assert.InRange(Until(frame, PausePhase.Open), 1, most);
        for (var i = 0; i < 40; i++)
            frame.Step();
        frame.Close(PauseTab.Party);
        Assert.InRange(Until(frame, PausePhase.Closed), 1, mostToClose);
    }

    /// <summary>The guide's two pause menus load with nothing wrong. The one without a scroll comes up in less time than the world takes to darken, and its tabs fade.</summary>
    [Fact]
    public void TheGuidesPauseMenusOpenAndClose()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "HBHT.slnx")))
            root = Path.GetDirectoryName(root)!;
        var examples = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, "docs", "modding.md")), @"```jsonc\r?\n(.*?)```", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value).Where(e => e.Contains("aidyn:menu/scroll\"", StringComparison.Ordinal) || e.Contains("\"kind\": \"Pause\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, examples.Count);
        foreach (var example in examples)
        {
            using var temp = new TempPlugins();
            var set = PluginSet.LoadWithProblems([Data.Dir, temp.Mod("mymod", example)]);
            Assert.Empty(set.ValidateHeld().Problems);
            var isOwn = example.Contains("mymod:menu/pause", StringComparison.Ordinal);
            var frame = new PauseFrame(set, set.Get<MenuRecord>(set.Singleton<GameRecord>().Menus![MenuKind.Pause]), PauseTab.Party);
            Assert.Equal(isOwn ? 11 : 68, Until(frame, PausePhase.Open));
            frame.Close(PauseTab.Party);
            Until(frame, PausePhase.Closed);
            var sample = MenuSituations.Find(MenuKind.Pause, "party")!.Make(set);
            var run = new MenuRun(set, sample);
            for (var i = 0; i < 90; i++)
                sample.Step(false);
            run.Update();
            Assert.Equal(isOwn ? 0 : 1, run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Screen?.Show == "system")).Opacity);
            Assert.Equal(1, run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Screen?.Show == "party")).Opacity);
        }
    }

    /// <summary>With the rollers where a view would have them, the paper is cut off at them; the tabs are side by side and faded beside the one that's open; and at rest nothing's laid out or drawn again.</summary>
    [Fact]
    public void TheTabsAreCutAtTheRollersAndSlideByATab()
    {
        var sample = MenuSituations.Find(MenuKind.Pause, "sliding")!.Make(Data.Set);
        var run = new MenuRun(Data.Set, sample) { Scenes = new Rollers(200, 220) };
        run.Resize(427, 240);
        run.Update();
        Go(12);
        Assert.Equal((new MenuRect(200, 0, 220, 240), 1f), (run.DrawnOf(Of("system_tab")).ClipInside, run.DrawnOf(Of("system_tab")).Opacity));
        Go(60);
        Assert.Equal((0f, 0.6f), (run.DrawnOf(Of("system_tab")).Inside.Left, run.Pieces[Of("party_tab")].Screen!.Veil));
        var (layouts, changes) = (run.Layouts, run.Changes);
        Go(10);
        Assert.Equal((layouts, changes), (run.Layouts, run.Changes));
        Go(120 - 16 - 82);
        Assert.Equal((-160f, 160f), (run.DrawnOf(Of("system_tab")).Inside.Left, run.DrawnOf(Of("party_tab")).Inside.Left));
        Assert.Equal(0.3f, run.Pieces[Of("party_tab")].Screen!.Veil, 0.001f);
        Assert.Equal(["darkness", "system_tab", "party_tab", "world_tab", "scroll.left_end", "scroll.right_end", "journal"], run.Pieces.Select(p => p.Element));

        int Of(string element) => run.Pieces.ToList().FindIndex(p => p.Element == element);

        void Go(int ticks)
        {
            for (; ticks > 0; ticks--)
            {
                sample.Step(run.IsFading);
                run.Update();
            }
        }
    }

    private sealed class Rollers(float left, float right) : IMenuScenes
    {
        public Vector2? PlaceOf(MenuShownScene scene, string part) => new(scene.PartOf(part) == "transform 5" ? left : right, 120);
    }

    /// <summary>A battle on a turn has no World tab, and the right roller stays beside the Party tab while the left one goes on.</summary>
    [Fact]
    public void WithNoWorldTabTheRightEndStaysBesideTheParty()
    {
        var sample = MenuSituations.Find(MenuKind.Pause, "battle")!.Make(Data.Set);
        var run = new MenuRun(Data.Set, sample);
        for (var i = 0; i < 120; i++)
            sample.Step(false);
        run.Update();
        var ends = run.Pieces.Where(p => p.Scene is not null).Select(p => p.Scene!).ToDictionary(s => s.Element);
        Assert.Equal((40f, 11f), (ends["scroll.left_end"].Frame, ends["scroll.right_end"].Frame));
        Assert.DoesNotContain(run.Pieces, p => p.Element == "world_tab");
    }
}
