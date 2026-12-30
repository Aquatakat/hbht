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

    /// <summary>The guide's examples, in order: the colours, a name over the box, and a whole box.</summary>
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

    private static readonly RecordId Trahern = RecordId.Hex(RecordTypes.Entity, 0x0239);

    private static readonly ScriptPage Page = new(new ScriptLine(0, Trahern, "Well met."), [new ScriptLine(1, null, "And you."), new ScriptLine(2, null, "Who are you?")]);

    private static MenuRun Show(PluginSet set)
    {
        var box = new DialogueBox(() => null);
        box.Show(Page);
        for (var i = 0; i < 60; i++)
            box.Step();
        var run = new MenuRun(set, new ConversationModel(box, set));
        run.Update();
        return run;
    }

    [Fact]
    public void AStylesPatchRecoloursItAndMovesNothing()
    {
        var set = Load(Mod("mymod", Examples[0]));
        var (was, run) = (Show(fixture.Data.Set), Show(set));
        Assert.Equal(was.Pieces.Select(p => (p.Element, p.Row, p.Box)), run.Pieces.Select(p => (p.Element, p.Row, p.Box)));
        // The box keeps its feather.
        Assert.Equal((new Rgba(20, 30, 70, 200), new BoxSides(16, 10, 16, 12)), (run.Pieces[0].Style!.Box!.Fill, run.Pieces[0].Style!.Box!.Feather!.Value));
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
        // Each of the base's styles is in one of them.
        Assert.All(Menus.Styles, s => Assert.Contains(MenuSituations.With(fixture.Data.Set, Menus.ConversationMenu, s.Id).Key, new[] { "choices" }));
    }
}
