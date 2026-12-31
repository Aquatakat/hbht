using HBHT.Core;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding-menus.md's list that scrolls, line that fades, cross to click and battle screen, as it has them.</summary>
public sealed class MenuGuideTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The import with the so-many-eth example of the section.</summary>
    private PluginSet With(int example, string heading = "Long lists, and things to click")
    {
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", GuideText.Example(heading, example - 1))]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    /// <summary>Every example that's a record or more loads, but for the art and the other examples that some of them name.</summary>
    [Fact]
    public void EveryExampleLoads()
    {
        var examples = GuideText.Examples(GuideText.Whole("modding-menus.md"));
        var ids = examples.SelectMany(e => System.Text.RegularExpressions.Regex.Matches(e, "\"id\": \"([^\"]+)\"").Select(m => m.Groups[1].Value)).ToHashSet();
        var loaded = 0;
        for (var i = 0; i < examples.Count; i++)
        {
            // Two are only what goes in a menu.
            if (examples[i][0] is not ('[' or '{'))
                continue;
            loaded++;
            var set = PluginSet.LoadWithProblems([fixture.Data.Dir, _temp.Mod($"mymod{i}", examples[i])]);
            Assert.All(set.ValidateHeld().Problems, p => Assert.True(ids.Any(id => p.Message.Contains(id, StringComparison.Ordinal)) || p.Message.Contains("mymod:image/", StringComparison.Ordinal)
                || p.Message.Contains("mymod:typeface/", StringComparison.Ordinal) || p.Message.Contains("mymod:font/", StringComparison.Ordinal) || p.Message.Contains(".lua", StringComparison.Ordinal), $"Example {i}, {examples[i][..Math.Min(80, examples[i].Length)]}: {p}"));
        }
        Assert.True(loaded >= 25, $"{loaded} loaded");
    }

    private static MenuRun Show(PluginSet set, IMenuModel model)
    {
        var run = new MenuRun(set, model);
        run.Resize(320, 240);
        run.Update();
        return run;
    }

    private static MenuSample Sample(PluginSet set, string situation) => MenuSituations.Find(MenuKind.Conversation, situation)!.Make(set);

    [Fact]
    public void ItsChoicesScrollAndSayWhereThereAreMore()
    {
        var set = With(1);
        var sample = Sample(set, "most-choices");
        var run = Show(set, sample);
        Assert.InRange(run.Rows.Count, 3, 7);
        Assert.Contains(run.Pieces, p => p.Element == "more");
        var at = run.Rows[0].Place;
        Assert.True(sample.PointAt(MenuSample.MostRows));
        for (var i = 0; i < 60; i++)
        {
            sample.Step(run.IsFading);
            run.Update();
        }
        Assert.DoesNotContain(run.Pieces, p => p.Element == "more");
        Assert.Contains(sample.Rows(MenuModels.Choices) - 1, Enumerable.Range(0, 240).Select(y => run.RowAt(at.Left + 1, y)?.Row ?? -1));
    }

    [Fact]
    public void ItsLineFadesInOverTheLast()
    {
        var set = With(1);
        var sample = Sample(set, "short-line");
        var run = Show(set, sample);
        for (var i = 0; i < 20; i++)
            sample.Step(false);
        run.Update();
        sample.Become(Sample(set, "long-line"));
        run.Update();
        for (var i = 0; i < 5; i++)
            sample.Step(false);
        run.Update();
        var lines = Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == "line").Select(i => run.DrawnOf(i).Opacity).ToList();
        Assert.Equal([0.5f, 0.5f], lines.Select(o => MathF.Round(o, 3)));
    }

    /// <summary>The battle screen is all on the screen at either shape, with no two of its parts over one another, and says an enemy's hit points only once the player has been told them.</summary>
    [Fact]
    public void ItsBattleScreenFitsAndKeepsWhatsHidden()
    {
        Assert.Equal(60, With(1, "A battle's screen").Get<MenuRecord>(RecordId.Named(RecordTypes.Menu, "battle")).Elements["log"].Height!.Value.Given!.Value.Value);
        var set = With(2, "A battle's screen");
        foreach (var situation in MenuSituations.Of(MenuKind.Battle).Where(s => s.Key != "guest"))
        {
            foreach (var width in new[] { 1440, 1920 })
            {
                var sample = situation.Make(set);
                var run = new MenuRun(set, sample);
                run.Resize(width, 1080);
                run.Update();
                for (var i = 0; i < 100; i++)
                    sample.Step(false);
                run.Update();
                Assert.All(run.Pieces, p => Assert.True(p.Box is { Left: >= 0, Top: >= 0, Bottom: <= 1080 } && p.Box.Right <= width, $"{situation.Key}: {p.Element} is at {p.Box}"));
                var parts = run.Pieces.Where(p => p.Element is "ally" or "enemy" or "waits" or "log" or "radar").ToList();
                Assert.All(parts, a => Assert.DoesNotContain(parts, b => a != b && a.Box.Left < b.Box.Right && b.Box.Left < a.Box.Right && a.Box.Top < b.Box.Bottom && b.Box.Top < a.Box.Bottom));
                Assert.Equal(situation.Key == "one-fleeing" ? 3 : 4, run.Pieces.Count(p => p.Element == "enemy"));
                Assert.Equal([0], run.Pieces.Where(p => p.Element == "enemy_points").Select(p => p.Row));
            }
        }
    }

    [Fact]
    public void ItsCrossAsksToClose()
    {
        var set = With(2);
        var popup = TrekPopup.Message("There's nothing in it.");
        var run = Show(set, new PopupModel(popup));
        var cross = run.Pieces.Single(p => p.Element == "cross").Box;
        Assert.Equal((MenuModels.Back, 0), (run.PressAt(cross.Left + 1, cross.Top + 1)!.Value.Command, run.PressAt(cross.Left + 1, cross.Top + 1)!.Value.Number));
        Assert.Null(run.PressAt(cross.Left - 5, cross.Top + 1));
    }

    [Theory]
    [InlineData("buying")]
    [InlineData("loot")]
    public void ItsShopHasALargerPictureOfWhatsChosen(string situation)
    {
        var set = With(1, "The Party tab, and shops");
        var sample = MenuSituations.Find(MenuKind.Barter, situation)!.Make(set);
        var run = Show(set, sample);
        var picture = run.Pieces.Single(p => p.Element == "chosen_picture");
        Assert.Equal(sample.Value(MenuModels.About + MenuModels.AboutIcon), picture.Image);
        // The cursor is in one list or the other, on what the picture is of.
        Assert.Equal(picture.Image, run.Pieces.Single(p => p.IsChosen && p.Row >= 0 && p.Element.EndsWith("icon", StringComparison.Ordinal) && p.Image is not null).Image);
        Assert.Equal((32, 32), (picture.Box.Right - picture.Box.Left, picture.Box.Bottom - picture.Box.Top));
        Assert.NotEmpty(run.Pieces.Single(p => p.Element == "chosen_name").Text!.Glyphs);
        // It's on the page, under the line that's there.
        Assert.True(run.Pieces.Where(p => p.Element.StartsWith("chosen_", StringComparison.Ordinal)).All(p => p.Box.Bottom <= 240), "It goes off the page.");
    }

    [Fact]
    public void ItsPartyTabHasEveryoneWithWhatTheyWear()
    {
        var set = With(2, "The Party tab, and shops");
        var party = StorySaves.Game(set, 'A').Party;
        var menu = PartyMenu.From(set, party);
        var run = new MenuRun(set, new PartyModel(menu, new PartySurround()));
        run.Resize(1440, 1080);
        run.Update();
        Assert.Equal("mymod:menu/company", run.Menu!.Id.ToString());
        var members = party.Members.ToList();
        Assert.Equal(members.Count, run.Pieces.Count(p => p.Element == "one_portrait"));
        foreach (var (row, member) in members.Index())
        {
            var worn = Enum.GetValues<EquipmentSlot>().Select(s => menu.WornIcon(s, member)).OfType<RecordId>().Select(i => i.ToString()).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(worn, run.Pieces.Where(p => p.Row == row && p.Element.EndsWith(".icon", StringComparison.Ordinal) && p.Image is not null).Select(p => p.Image!.Value.ToString()).Order(StringComparer.Ordinal));
        }
        Assert.Equal(0, run.Pieces.Single(p => p.Element == "one_shown").Row);
        // A click on the third shows them.
        var third = run.Pieces.Single(p => p.Element == "one" && p.Row == 2).Box;
        Assert.Equal((MenuModels.ShowsMember, 2), run.PressAt(third.Left + 5, third.Top + 5) is { } press ? (press.Command, press.Number) : default);
        menu.ChangeMember(2);
        run.Update();
        Assert.Equal(2, run.Pieces.Single(p => p.Element == "one_shown").Row);
        foreach (var list in Enum.GetValues<PartyList>())
        {
            menu.ShowList(list);
            run.Update();
            Assert.NotEmpty(run.Rows);
        }
    }
}
