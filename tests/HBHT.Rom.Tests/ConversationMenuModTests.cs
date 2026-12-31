using System.Text.RegularExpressions;
using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>Mods of the conversation box over NA 1.0's import (docs/systems/menus.md): docs/modding.md's three as it has them, two that change it together, and a broken one.</summary>
public sealed partial class ConversationMenuModTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    [GeneratedRegex("```jsonc?\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex JsonBlock();

    private static string Guide()
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("\n## Menus\n", StringComparison.Ordinal);
        return guide[from..guide.IndexOf("\n## ", from + 1, StringComparison.Ordinal)];
    }

    /// <summary>The guide's examples, in order: the colours, a name over the box, a whole box, what follows the game's three sizes in that, a menu 1,080 units tall and its looks, and a palette.</summary>
    private static string[] Examples => [.. JsonBlock().Matches(Guide()).Select(m => m.Groups[1].Value)];

    private string Mod(string id, string records)
    {
        var mod = _temp.Mod(id, records.Replace("mymod:", id + ":", StringComparison.Ordinal));
        var font = Path.Combine(mod, "assets", id, "typeface", "story.ttf");
        Directory.CreateDirectory(Path.GetDirectoryName(font)!);
        File.WriteAllBytes(font, TestFont.Make([.. Enumerable.Range(32, 95).Select(c => ((char)c, 500))]));
        return mod;
    }

    private PluginSet Load(params string[] mods)
    {
        var set = PluginSet.Load([fixture.Data.Dir, .. mods]);
        Assert.Empty(set.Validate().Problems);
        return set;
    }

    /// <summary>The guide's part, held twice and told other things: each has in it what's in the element that holds it.</summary>
    [Fact]
    public void TheGuidesPlateIsRoundTwoThings()
    {
        var run = Show(Load(Mod("mymod", Examples.Single(e => e.Contains("menu/plate", StringComparison.Ordinal)))));
        var by = run.Pieces.Where(p => p.Row < 0).ToDictionary(p => p.Element);
        Assert.True(by["who.title"].Text!.Glyphs.Count > by["note.title"].Text!.Glyphs.Count);
        Assert.Equal((1, 0.6f), (by["who.plate"].Group!.Opacity, by["note.plate"].Group!.Opacity));
        foreach (var (plate, inside) in new[] { ("who.plate", "who_face"), ("note.plate", "note_text") })
        {
            var (outer, inner) = (by[plate].Box, by[inside].Box);
            Assert.True(inner.Left >= outer.Left + 4 && inner.Top >= outer.Top + 4 && inner.Right <= outer.Right - 4 && inner.Bottom <= outer.Bottom - 4, $"{inside} is at {inner}, and its plate at {outer}");
            Assert.Same(by[plate].Group, by[inside].Group);
            Assert.True(outer.Bottom < by["box"].Box.Top);
        }
    }

    /// <summary>The guide's figure walks, and what's round him opens in a third of a second.</summary>
    [Fact]
    public void TheGuidesFigureWalksBetweenDoorsThatOpen()
    {
        var set = Load(Mod("mymod", Examples.Single(e => e.Contains("\"doors\"", StringComparison.Ordinal))));
        var box = new DialogueBox(() => null);
        box.Show(Page);
        var run = new MenuRun(set, new ConversationModel(box, set));
        run.Update();
        var at = run.Pieces.ToList().FindIndex(p => p.Scene is not null);
        var walks = set.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, 0x25F9));
        Assert.Equal(walks.StateAt(walks.StateFor(2)!.Value)!.Animation, run.Pieces[at].Scene!.Animation);
        Assert.Equal(0, run.DrawnOf(at).Clip!.Value.Width);
        for (var i = 0; i < 20; i++)
        {
            box.Step();
            run.Update();
        }
        Assert.Equal(70, run.DrawnOf(at).Clip!.Value.Width);
        Assert.Equal(21, run.Pieces[at].Scene!.Frame);
    }

    private static readonly RecordId Trahern = RecordId.Hex(RecordTypes.Entity, 0x0239);

    private static readonly ScriptPage Page = new(new ScriptLine(0, Trahern, "Well met."), [new ScriptLine(1, null, "And you."), new ScriptLine(2, null, "Who are you?")]);

    private static MenuRun Show(PluginSet set, MenuStyleRecord? style = null)
    {
        var box = new DialogueBox(() => null);
        box.Show(Page);
        for (var i = 0; i < 60; i++)
            box.Step();
        var run = new MenuRun(set, new ConversationModel(box, set), style: style);
        run.Update();
        return run;
    }

    [Fact]
    public void ALooksPatchRecoloursItAndMovesNothing()
    {
        var set = Load(Mod("mymod", Examples[0]));
        var (was, run) = (Show(fixture.Data.Set), Show(set));
        Assert.Equal(was.Pieces.Select(p => (p.Element, p.Row, p.Box)), run.Pieces.Select(p => (p.Element, p.Row, p.Box)));
        // The box keeps its feather.
        Assert.Equal((new Rgba(20, 30, 70, 200), new BoxSides(16, 10, 16, 12)), (run.Pieces[0].Look!.Box!.Fill, run.Pieces[0].Look!.Box!.Feather!.Value));
        Assert.Equal([new Rgba(225, 235, 255, 255), new(255, 255, 255, 255), new(120, 200, 255, 255)], run.Pieces.Where(p => p.Text is not null).Select(run.ColorOf));
    }

    [Fact]
    public void TwoModsThatEachChangeAnElementAreBothSeen()
    {
        var set = Load(Mod("mymod", Examples[1]), Mod("wide", """{ "patch": "aidyn:menu/conversation", "elements": { "box": { "width": 296 }, "words": { "width": 224 } } }"""));
        Assert.DoesNotContain(set.Conflicts, c => c.Record.Type == RecordTypes.Menu);
        var run = Show(set);
        var box = run.Pieces.Single(p => p.Element == "box").Box;
        Assert.Equal((12, 308, 216), (box.Left, box.Right, box.Bottom));
        var name = run.Pieces.Single(p => p.Element == "name");
        Assert.Equal((box.Left + 62, box.Top), (name.Box.Left, name.Box.Bottom));
        Assert.Equal("Trahern".Length, name.Text!.Glyphs.Count);
    }

    [Fact]
    public void AWholeReplacementIsTheMenuTheGameUses()
    {
        var set = Load(Mod("mymod", Examples[2]));
        var run = Show(set);
        Assert.Equal((RecordId.Parse("mymod:menu/talk"), MenuResolution.Native), (run.Menu!.Id, run.Menu.Resolution));
        var (frame, portrait, plate) = (Piece("frame"), Piece("portrait"), Piece("plate"));
        Assert.Equal((8, 312, 226), (frame.Left, frame.Right, frame.Bottom));
        Assert.Equal(frame.Right - 8, portrait.Right);
        // The plate's middle is on the frame's top edge.
        Assert.InRange(frame.Top - (plate.Top + plate.Bottom) / 2f, 0, 1);
        Assert.Equal([0, 1], run.Rows.Select(r => r.Row));
        Assert.Equal(1, run.RowAt(run.Rows[1].Place.Left + 5, run.Rows[1].Place.Top + 5)?.Row);
        Assert.Equal(set.TryGet<DbRecord>(Trahern)!.Portrait, run.Pieces.Single(p => p.Image is not null).Image);

        ScreenRect Piece(string element) => run.Pieces.Single(p => p.Element == element).Box;
    }

    // ---- Styles -----------------------------------------------------------------------------------------------------------

    /// <summary>With every one of the game's menus replaced by one in the same one style, there's nothing to pick, and the options have no row for it.</summary>
    [Fact]
    public void WithEveryMenuInOneStyleTheOptionsHaveNoMenuStyle()
    {
        var game = fixture.Data.Set.Singleton<GameRecord>();
        var records = new List<string> { """{ "id": "mymod:menustyle/plain", "name": "Plain", "lines": 240 }""" };
        foreach (var (kind, used) in game.Menus!)
        {
            var json = fixture.Data.Set.GetJson(used)!;
            json["id"] = $"mymod:menu/{kind.ToString().ToLowerInvariant()}";
            json["styles"] = new System.Text.Json.Nodes.JsonObject { ["mymod:menustyle/plain"] = json["styles"]!["aidyn:menustyle/original"]!.DeepClone() };
            records.Add(json.ToJsonString());
        }
        records.Add($"{{ \"patch\": \"aidyn:game/0\", \"menus\": {{ {string.Join(", ", game.Menus.Keys.Select(k => $"\"{k}\": \"mymod:menu/{k.ToString().ToLowerInvariant()}\""))} }} }}");
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", $"[{string.Join(",\n", records)}]")]);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        Assert.Equal(["Plain"], MenuStyles.For(set).Offered.Select(s => s.Name));
        Assert.DoesNotContain(Options(set).Rows.Rows, r => r.Label == HBHT.Core.Ui.OptionsMenu.MenuStyleLabel);
        Assert.Contains(Options(fixture.Data.Set).Rows.Rows, r => r.Label == HBHT.Core.Ui.OptionsMenu.MenuStyleLabel);

        static HBHT.Core.Ui.OptionsMenu Options(PluginSet set)
        {
            var options = new HBHT.Core.Ui.OptionsMenu(new HBHT.Core.Settings(), inGame: true, styles: MenuStyles.For(set));
            options.Show(OptionsPage.Enhancements, HBHT.Core.Ui.OptionsMenu.PresetLabel);
            return options;
        }
    }

    private static MenuStyleRecord Style(PluginSet set, string id) => MenuStyles.For(set).Offered.Single(s => s.Id.ToString() == id);

    /// <summary>What the core has for the game's three styles, before there are plugins to read and as the settings have them, is what the importer writes.</summary>
    [Fact]
    public void TheGamesStylesAreTheSettingsOwn()
    {
        Assert.Equal(MenuStyles.TheGames.Offered, MenuStyles.For(fixture.Data.Set).Offered);
        Assert.Equal(MenuStyles.TheGames.Offered, Menus.Styles);
    }

    /// <summary>One style is all a menu needs: it's as that has it whichever is picked, its own at the end of the options' list among them.</summary>
    [Fact]
    public void AMenuInOneStyleIsAsItIsInThatWhateversPicked()
    {
        var set = Load(Mod("mymod", Examples[2]));
        var offered = MenuStyles.For(set).Offered;
        Assert.Equal(["Original", "Smaller", "Smallest", "Framed"], offered.Select(s => s.Name));
        var framed = Show(set, offered[^1]);
        Assert.All(offered, s =>
        {
            var run = Show(set, s);
            Assert.Equal(("Framed", 240), (run.Style.Name, run.Height));
            Assert.Equal(framed.Pieces.Select(p => (p.Element, p.Box)), run.Pieces.Select(p => (p.Element, p.Box)));
        });
    }

    [Fact]
    public void AMenuCanHaveAnotherLayoutAtTheSmallest()
    {
        var set = Load(Mod("mymod", Examples[2]), _temp.Mod("sizes", $$"""{ "patch": "mymod:menu/talk", {{Examples[3].Replace("\"styles\": {", "\"styles\": { \"mymod:menustyle/framed\": null,")}} }"""));
        Assert.Equal(["Original", "Smaller", "Smallest"], MenuStyles.For(set).Offered.Select(s => s.Name));
        Assert.Equal((240, "frame"), At("original"));
        Assert.Equal((360, "frame"), At("smaller"));
        Assert.Equal((480, "strip"), At("smallest"));

        (int, string) At(string name)
        {
            var run = Show(set, Style(set, $"aidyn:menustyle/{name}"));
            Assert.Equal(name != "smallest", run.Pieces.Any(p => p.Image is not null));
            Assert.Equal(run.Height, run.Pieces[0].Box.Bottom + (name == "smallest" ? 0 : 14));
            return (run.Height, run.Pieces[0].Element);
        }
    }

    /// <summary>A menu that's 1,080 units tall has its portrait as large on the screen as the game's, and its text as large as it says, in its units.</summary>
    [Fact]
    public void AMenuCanHaveFinerUnitsThanTheGames()
    {
        var set = Load(Mod("mymod", Examples[2]), _temp.Mod("fine", $$"""
            [{{Examples[4].TrimEnd().Replace("mymod:menu/", "fine:menu/", StringComparison.Ordinal)}}, {{Examples[5].Trim()[1..^1].Replace("\"mymod:menulook/fine", "\"fine:menulook/fine", StringComparison.Ordinal)}},
             { "patch": "aidyn:game/0", "menus": { "Conversation": "fine:menu/fine" } }]
            """.Replace("\"look\": \"mymod:", "\"look\": \"fine:", StringComparison.Ordinal)));
        var run = Show(set);
        Assert.Equal((1080, 4.5f), (run.Height, run.Scale));
        var portrait = run.Pieces.Single(p => p.Element == "portrait").Box;
        var natural = set.ImageSize(run.Pieces.Single(p => p.Element == "portrait").Image!.Value);
        Assert.Equal((natural.Width * 4.5f, natural.Height * 4.5f), (portrait.Right - portrait.Left, portrait.Bottom - portrait.Top));
        // 34 for the font's own 9, whose lines are 12 apart.
        var line = run.Pieces.Single(p => p.Element == "line");
        Assert.Equal((34 / 9f, 45), (line.FontScale, line.Text!.Height));
        Assert.Equal(1440 / 2, (run.Pieces[0].Box.Left + run.Pieces[0].Box.Right) / 2);
    }

    /// <summary>A palette changes the looks alone, over the base's box, and over another mod's whose looks it names.</summary>
    [Fact]
    public void APaletteIsLooksInPlaceOfOthers()
    {
        var set = Load(Mod("mymod", Examples[6]));
        var (was, night) = (Show(set, Style(set, "aidyn:menustyle/smaller")), Show(set, Style(set, "mymod:menustyle/night")));
        Assert.Equal(was.Pieces.Select(p => (p.Element, p.Row, p.Box)), night.Pieces.Select(p => (p.Element, p.Row, p.Box)));
        Assert.Equal(["mymod:menulook/night_box", "aidyn:menulook/conversation_portrait", "mymod:menulook/night_line", "aidyn:menulook/conversation_choice", "aidyn:menulook/conversation_choice"], night.Pieces.Select(p => p.Look!.Id.ToString()));
        Assert.All(was.Pieces, p => Assert.Equal(RecordId.BaseNamespace, p.Look!.Id.Namespace));

        var both = Load(Mod("mymod", Examples[2]), _temp.Mod("dusk", """
            [{ "id": "dusk:menulook/frame", "box": { "fill": [60, 20, 20, 235] } }, { "id": "dusk:menustyle/dusk", "name": "Dusk", "lines": 480, "looks": { "mymod:menulook/frame": "dusk:menulook/frame" } }]
            """));
        var dusk = Show(both, Style(both, "dusk:menustyle/dusk"));
        // The menu's only style is another, and the palette is over it all the same.
        Assert.Equal(("Framed", new Rgba(60, 20, 20, 235)), (dusk.Style.Name, dusk.Pieces.Single(p => p.Element == "frame").Look!.Box!.Fill));
    }

    /// <summary>The guide's three mistakes, made in its own menu, are said as it has them.</summary>
    [Fact]
    public void ABrokenMenuSaysWhereAndWhatToDo()
    {
        var broken = Examples[2].Replace("\"line\": { \"parent\": \"words\"", "\"line\": { \"parent\": \"wrods\"").Replace("{choice.text}", "{choice.txt}")
            .Replace("\"portrait\": { \"parent\": \"frame\",", "\"portrait\": { \"parent\": \"frame\", \"at\": [1, 0],");
        var problems = PluginSet.Load([fixture.Data.Dir, Mod("mymod", broken)]).Validate().Problems.Where(p => p.Plugin == "mymod").Select(p => $"{p.Path}: {p.Message}");
        var said = Guide().Split("```\n")[^2].TrimEnd('\n').Split('\n');
        Assert.Equal(said.Order(), problems.Order());
    }

    /// <summary>In the editor, which goes on past it, a menu of the wrong kind of thing gives way to the base game's.</summary>
    [Fact]
    public void WhereTheGamesMenuCantBeReadTheBasesIsShown()
    {
        var set = PluginSet.LoadWithProblems([fixture.Data.Dir, _temp.Mod("mymod", """{ "patch": "aidyn:game/0", "menus": { "Conversation": "mymod:menu/gone" } }""")]);
        Assert.Contains(set.Validate().Problems, p => p.Path == "menus.Conversation");
        Assert.Equal(Engine.Menus.Conversation, Show(set).Menu!.Id);
    }

    /// <summary>What the editor shows the base's menu and the guide's with has each of their elements in it somewhere, someone with a face, and nothing past the screen.</summary>
    [Fact]
    public void WhatTheEditorShowsAMenuWithHasAllOfItInSight()
    {
        var guides = Load(Mod("mymod", Examples[2]));
        foreach (var (set, id) in new[] { (fixture.Data.Set, Menus.Conversation), (guides, RecordId.Parse("mymod:menu/talk")) })
        {
            var menu = MenuRecord.WhatReads(set.GetJson(id)!)!;
            var seen = new HashSet<string>();
            foreach (var situation in MenuSituations.Of(menu.Kind))
            {
                var run = new MenuRun(set, situation.Make(set), menu, keepsPlaces: true);
                run.Update();
                seen.UnionWith(run.Places.Select(p => p.Element));
                Assert.All(run.Places, p => Assert.True(p.Box is { Left: >= 0, Top: >= 0, Right: <= 320, Bottom: <= 240 }, $"{id} {situation.Key}: {p}"));
                Assert.Equal(situation.Key is "no-portrait" or "sign", Assert.Single(run.Pieces, p => p.Image is not null).Image == MenuImages.NoPortrait);
            }
            Assert.Equal(menu.Elements.Keys.Order(), seen.Order());
        }
        // Each of the base's looks is in one of them.
        Assert.All(Menus.Looks, s => Assert.Contains(MenuSituations.With(fixture.Data.Set, Menus.ConversationMenu, s.Id).Key, new[] { "choices" }));
    }
}
