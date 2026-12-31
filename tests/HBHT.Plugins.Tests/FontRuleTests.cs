using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A mod's own font (docs/formats/text.md#a-mods-own-font): what's refused and in what words, what's worth a look, and making one in the form.</summary>
public sealed class FontRuleTests : IDisposable
{
    private const string Good = """
        "rows": 2, "columns": 2, "cellWidth": 8, "cellHeight": 10, "widths": [3, 8, 0], "glyphs": { " ": 0, "A": 1, "é": 1, ".": 2, "[": 2 }, "buttonColors": { "\u007F": [1, 2, 3, 255] }
        """;

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Base()
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", """
            [{ "id": "aidyn:font/0", "sheet": { "image": "aidyn:image/0x001C", "rows": 1, "columns": 1, "cellWidth": 4, "cellHeight": 4, "widths": [4], "glyphs": { "a": 0 } } },
             { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
             { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": { "box": {} } },
             { "id": "aidyn:menu/trek_hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "hud" } }, "elements": { "hud": {} } },
             { "id": "aidyn:menu/popup", "kind": "Popup", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "popup" } }, "elements": { "popup": {} } },
             { "id": "aidyn:menu/theatre", "kind": "Theatre", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "theatre" } }, "elements": { "theatre": {} } },
             { "id": "aidyn:menu/pause", "kind": "Pause", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "pause" } }, "elements": { "pause": {} } },
             { "id": "aidyn:game/0", "menus": { "Conversation": "aidyn:menu/conversation", "TrekHud": "aidyn:menu/trek_hud", "Popup": "aidyn:menu/popup", "Theatre": "aidyn:menu/theatre", "Pause": "aidyn:menu/pause" }, "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/0",
               "memory": { "slots": 19, "lines": 10, "checks": 10, "opened": 10, "beaten": 3, "putOut": 16 } },
             { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line" }] }]
            """));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        Picture(dir, "aidyn/image/0x001C.png", 4, 4);
        return dir;
    }

    private static void Picture(string plugin, string name, int width, int height)
    {
        var path = Path.Combine(plugin, "assets", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestArt.Png(width, height, 0xFFFFFFFF));
    }

    private PluginSet With(string sheet, int width = 16, int height = 20)
    {
        var (game, mod) = (Base(), _temp.Mod("mymod", $$"""
            [{ "id": "mymod:font/runes", "label": "Runes", "sheet": { "image": "mymod:image/runes", {{sheet}} } }, { "patch": "aidyn:game/0", "mainFont": "mymod:font/runes" }]
            """));
        Picture(mod, "mymod/image/runes.png", width, height);
        return PluginSet.Load([game, mod]);
    }

    private IEnumerable<string> Problems(string sheet, int width = 16, int height = 20) =>
        With(sheet, width, height).ValidateHeld().Problems.Select(p => $"{p.Record} {p.Path}: {p.Message}").Order(StringComparer.Ordinal);

    [Fact]
    public void AModsFontIsTheMenusWhereItsNamed()
    {
        var set = With(Good);
        Assert.Empty(set.ValidateHeld().Problems);
        var font = set.Get<FontRecord>(set.Singleton<GameRecord>().MainFont);
        Assert.Equal("Runes", font.Label);
        Assert.Equal((16, 20), set.ImageSize(font.Sheet!.Image));
        Assert.True(FontFace.Draws(set.Faces(font.Id), 'é'));
        Assert.False(FontFace.Draws(set.Faces(font.Id), 'a'));
        // What a text is said to lose goes by the font the game writes in.
        Assert.Null(GameText.Unshown(set, "é"));
        Assert.Contains("no ü,", GameText.Unshown(set, "Aü"), StringComparison.Ordinal);
        // A larger picture than its cells is fine.
        Assert.Empty(Problems(Good, 64, 64));
    }

    [Fact]
    public void WhatCantBeDrawnIsRefused()
    {
        string But(string was, string now) => Good.Replace(was, now, StringComparison.Ordinal);
        const string At = "mymod:font/runes sheet.";
        Assert.Equal([$"{At}image: The picture is 16 × 19 pixels, too small for its cells: 2 across by 2 down, each 8 × 10, take 16 × 20."], Problems(Good, 16, 19));
        Assert.Equal([$"{At}cellHeight: It's at least 1.", $"{At}rows: It's at least 1."], Problems(But("\"rows\": 2", "\"rows\": 0").Replace("\"cellHeight\": 10", "\"cellHeight\": -1", StringComparison.Ordinal)));
        Assert.Equal([$"{At}widths: There are 5 widths, and only 4 cells for glyphs to be in."], Problems(But("[3, 8, 0]", "[3, 8, 0, 1, 1]")));
        Assert.Equal([$"{At}widths[1]: A glyph is from 0 to 8 pixels wide, as its cell is."], Problems(But("[3, 8, 0]", "[3, 9, 0]")));
        Assert.Equal([$"{At}glyphs.A: A has glyph 3, which isn't there: there are 3 widths, so glyphs go from 0 to 2."], Problems(But("\"A\": 1", "\"A\": 3")));
        Assert.Contains(@": \u0080 has glyph 7,", Assert.Single(Problems(But("\"A\": 1", "\"\\u0080\": 7"))), StringComparison.Ordinal);
        Assert.Equal([$"{At}glyphs.AB: It's one character."], Problems(But("\"A\"", "\"AB\"")));
        Assert.Equal([$"{At}glyphs.\n: A new line or another control character isn't drawn, so it has no glyph."], Problems(But("\"A\"", "\"\\n\"")));
        Assert.Contains("emoji among them", Assert.Single(Problems(But("\"A\"", "\"🙂\""))), StringComparison.Ordinal);
        Assert.StartsWith($"{At}glyphs: No character has a glyph", Assert.Single(Problems("""
            "rows": 2, "columns": 2, "cellWidth": 8, "cellHeight": 10, "widths": [], "glyphs": {}
            """)), StringComparison.Ordinal);
        Assert.StartsWith($"{At}buttonColors.A: Only a character past", Assert.Single(Problems(But("\\u007F", "A"))), StringComparison.Ordinal);

        var none = PluginSet.Load([Base(), _temp.Mod("other", """{ "id": "other:font/none" }""")]).ValidateHeld().Problems;
        Assert.Equal(("other:font/none", "sheet"), (Assert.Single(none).Record.ToString(), none[0].Path));
        // One that the game is to write in and no plugin has.
        var gone = PluginSet.Load([Base(), _temp.Mod("third", """{ "patch": "aidyn:game/0", "slimFont": "third:font/none" }""")]).Validate().Problems;
        Assert.Contains(gone, p => p is { Path: "slimFont", Kind: ProblemKind.Dangling });
    }

    [Fact]
    public void AFontWithNoSpaceOrLettersIsWorthALook()
    {
        Assert.Null(ModNotes.OfFont(With(Good), RecordId.Parse("mymod:font/none")));
        var says = ModNotes.OfFont(With(Good.Replace("\" \": 0, ", "", StringComparison.Ordinal)), RecordId.Parse("mymod:font/runes"))!.Says;
        Assert.StartsWith("It has nothing for the space, so words run together and text is never broken into lines. It has nothing for 0 1 2", says, StringComparison.Ordinal);
        Assert.DoesNotContain(" A ", says, StringComparison.Ordinal);
    }

    [Fact]
    public void OneIsMadeInTheFormFromAPicture()
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        var file = Path.Combine(_temp.Root, "runes.png");
        File.WriteAllBytes(file, TestArt.Png(16, 20, 0xFFFFFFFF));
        var picture = BringIn.BringAll(session, [file]).Made[0];
        Assert.Equal("mm:image/runes", picture.ToString());

        var id = RecordId.Parse("mm:font/runes");
        session.Edit("Copy", mod =>
        {
            var copy = (JsonObject)mod.GetJson(RecordId.Parse("aidyn:font/0"))!.DeepClone();
            copy["id"] = id.ToString();
            mod.Set(id, copy);
        });
        var form = new RecordForm(session, id);
        FieldPath At(string path) => FieldPath.Find(path, form.Json!, form.Type.Type);
        form.Link(At("sheet.image"), picture);
        Assert.Empty(form.Problems);
        form.Write(At("sheet.rows"), "3");
        form.Write(At("sheet.cellHeight"), "10");
        Assert.Contains("too small for its cells", Assert.Single(form.ProblemsAt(At("sheet.image"))), StringComparison.Ordinal);
        form.Write(At("sheet.rows"), "2");
        // Characters a path has other uses for are keys like any other.
        foreach (var character in new[] { ".", "[", "A" })
            form.Set(form.AddEntry(At("sheet.glyphs"), character), 0);
        Assert.Empty(form.Problems);
        Assert.Equal(["a", ".", "[", "A"], session.Plugins.Get<FontRecord>(id).Sheet!.Glyphs.Keys);
    }
}
