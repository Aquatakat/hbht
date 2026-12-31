using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Fonts from a TTF or an OTF (docs/formats/text.md#a-font-from-a-ttf-or-an-otf): what the reader takes from the file, that no file brings it down, and bringing one in.</summary>
public sealed class OutlineFontTests : IDisposable
{
    private static readonly (char, int)[] Letters = [(' ', 250), ('A', 700), ('b', 550), ('é', 500)];

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string Problem(byte[] file) => Assert.Throws<InvalidDataException>(() => OutlineFont.Parse(file)).Message;

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(3)]
    public void EachCharacterHasItsGlyphAndItsWidth(int format)
    {
        var font = OutlineFont.Parse(TestFont.Make(Letters, format));
        Assert.Equal((1000, 800, 200, 5), (font.Em, font.Ascent, font.Descent, font.Glyphs));
        Assert.Equal([1, 2, 3, 4], " Abé".Select(c => font.GlyphOf(c)));
        Assert.Equal([250, 700, 550, 500], Enumerable.Range(1, 4).Select(font.WidthOf));
        Assert.All("Bz\n\u007F\uD83D", c => Assert.Null(font.GlyphOf(c)));
        Assert.False(font.IsVariable || font.IsRestricted);
    }

    [Fact]
    public void AMacFontHasAPlainKeyboardsCharacters()
    {
        var font = OutlineFont.Parse(TestFont.Make([('A', 700), ('\u007F', 500), ('é', 600)], 0));
        Assert.Equal(1, font.GlyphOf('A'));
        // Past a plain keyboard's its characters are others than Unicode's.
        Assert.Null(font.GlyphOf('é'));
    }

    [Fact]
    public void TheControllersButtonsAreNeverAnOutlines()
    {
        var font = OutlineFont.Parse(TestFont.Make([('A', 700), ('\u007F', 500), ('\u0083', 500), ('\u00A0', 250)]));
        Assert.Null(font.GlyphOf('\u007F'));
        Assert.Null(font.GlyphOf('\u0083'));
        Assert.Equal(4, font.GlyphOf('\u00A0'));
    }

    [Fact]
    public void TheLastWidthIsThatOfEveryGlyphAfterIt()
    {
        var font = OutlineFont.Parse(TestFont.Make(Letters, 4, ("hhea", TestFont.Bytes([0, 1, 800, -200, 0, .. new int[12], 2])), ("hmtx", TestFont.Bytes(500, 0, 600, 0, 0, 0, 0))));
        Assert.Equal([500, 600, 600, 600], Enumerable.Range(0, 4).Select(font.WidthOf));
    }

    [Fact]
    public void WhatCantBeUsedSaysWhy()
    {
        Assert.Equal("The file is empty.", Problem([]));
        Assert.Equal("It isn't a TTF or an OTF.", Problem("not a font"u8.ToArray()));
        Assert.Contains("several fonts in one file", Problem("ttcf\0\0\0\0"u8.ToArray()), StringComparison.Ordinal);
        Assert.Contains("WOFF", Problem("wOF2\0\0\0\0"u8.ToArray()), StringComparison.Ordinal);
        Assert.Contains("damaged", Problem(TestFont.Make(Letters)[..^40]), StringComparison.Ordinal);
        Assert.Contains("damaged", Problem(TestFont.Make(Letters, 4, ("hmtx", null))), StringComparison.Ordinal);
        Assert.Contains("only pictures", Problem(TestFont.Make(Letters, 4, ("glyf", null))), StringComparison.Ordinal);
        Assert.Contains("no glyphs", Problem(TestFont.Make(Letters, 4, ("maxp", new byte[32]))), StringComparison.Ordinal);
        Assert.Contains("which character", Problem(TestFont.Make(Letters, 4, ("cmap", TestFont.Bytes(0, 0)))), StringComparison.Ordinal);
    }

    [Fact]
    public void ADamagedFileIsNeverMoreThanRefused()
    {
        var random = new Random(7);
        foreach (var format in new[] { 0, 3, 4, 6, 12 })
        {
            var good = TestFont.Make([.. Enumerable.Range('A', 20).Select(c => ((char)c, 400 + c))], format, ("OS/2", new byte[96]));
            for (var length = 0; length < good.Length; length++)
                Try(good[..length]);
            for (var n = 0; n < 4000; n++)
            {
                var broken = (byte[])good.Clone();
                for (var i = random.Next(1, 6); i > 0; i--)
                    broken[random.Next(broken.Length)] = random.Next(3) switch { 0 => 0xFF, 1 => 0, _ => (byte)random.Next(256) };
                Try(broken);
            }
        }

        static void Try(byte[] file)
        {
            OutlineFont font;
            try
            {
                font = OutlineFont.Parse(file);
            }
            catch (InvalidDataException)
            {
                return;
            }
            // Whatever it took, it can be laid out by.
            for (var c = 0; c <= char.MaxValue; c += 13)
            {
                if (font.GlyphOf((char)c) is { } glyph)
                    Assert.InRange(font.WidthOf(glyph), 0, font.Em * 8);
            }
            Assert.InRange(FontFace.SizeFor(font, 9), 1, int.MaxValue);
        }
    }

    [Fact]
    public void ManySegmentsOverAllTheCharactersAreGoneOverOnce()
    {
        // 32,000 segments, each of every character, and as many groups, are 2 billion characters to a reader that takes them at their word.
        const int Many = 32000;
        int[] all = [.. Enumerable.Repeat(0xFFFE, Many)], none = new int[Many];
        var segments = TestFont.Bytes([0, 1, 3, 1, 0, 12, 4, 0, 0, Many * 2, 0, 0, 0, .. all, 0, .. none, .. none, .. none]);
        byte[] groups = [.. TestFont.Bytes(0, 1, 3, 10, 0, 12, 12, 0), .. TestFont.Long(0), .. TestFont.Long(0), .. TestFont.Long(Many),
            .. Enumerable.Range(0, Many).SelectMany(_ => (byte[])[.. TestFont.Long(0), .. TestFont.Long(0xFFFE), .. TestFont.Long(1)])];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        OutlineFont.Parse(TestFont.Make(Letters, 4, ("cmap", segments)));
        OutlineFont.Parse(TestFont.Make(Letters, 4, ("cmap", groups)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"It took {watch.Elapsed}.");
    }

    // ---- In a mod ---------------------------------------------------------------------------------------------------------

    private const string Font = """{ "id": "mymod:font/runes", "outline": { "file": "mymod:typeface/runes", "size": 10, "lineHeight": 12 } }""";

    private PluginSet With(string records, byte[]? file = null, string name = "runes.ttf", bool held = true)
    {
        var game = _temp.Add(BasePlugin.Folder, null, ("a.json", """
            [{ "id": "aidyn:font/0", "sheet": { "image": "aidyn:image/0x001C", "rows": 1, "columns": 2, "cellWidth": 4, "cellHeight": 4, "widths": [4, 3], "glyphs": { "a": 0, "\u007F": 1, "<": 1 } } },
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
        Put(game, "aidyn/image/0x001C.png", TestArt.Png(8, 4, 0xFFFFFFFF));
        var mod = _temp.Mod("mymod", records);
        if (file is not null)
            Put(mod, $"mymod/typeface/{name}", file);
        return PluginSet.LoadWithProblems(held ? [game, mod] : [game]);
    }

    private static void Put(string plugin, string name, byte[] content)
    {
        var path = Path.Combine(plugin, "assets", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    private static IEnumerable<string> Problems(PluginSet set) => set.ValidateHeld().Problems.Select(p => $"{p.Path}: {p.Message}");

    [Fact]
    public void AnOutlineIsMeasuredInTheMenusPixels()
    {
        var id = RecordId.Parse("mymod:font/runes");
        var set = With(Font, TestFont.Make(Letters));
        Assert.Empty(set.ValidateHeld().Problems);
        var face = Assert.Single(set.Faces(id));
        // 250 of 1,000 at 10 pixels is 2.5, which goes up.
        Assert.Equal([3, 7, 6, 5], " Abé".Select(c => face.WidthOf(face.GlyphOf(c)!.Value)));
        Assert.Equal(5.5f, face.TrueWidthOf(3));
        // A place 10 tall, of which 8 are above the line.
        Assert.Equal((10, 8), (face.Height, face.Baseline));
        Assert.Contains("mymod:font/runes", ModNotes.OfFont(set, id)!.Record.ToString(), StringComparison.Ordinal);
        Assert.Equal("outline.file", ModNotes.OfFont(set, id)!.Path);
    }

    [Fact]
    public void AnotherFontFillsInWhatItHasnt()
    {
        var id = RecordId.Parse("mymod:font/runes");
        var set = With(Font.Replace("\"lineHeight\": 12 }", "\"lineHeight\": 12, \"without\": \"<A\" }, \"fallback\": \"aidyn:font/0\"", StringComparison.Ordinal), TestFont.Make([.. Letters, ('<', 500)]));
        Assert.Empty(set.ValidateHeld().Problems);
        var faces = set.Faces(id);
        Assert.Equal(["mymod:font/runes", "aidyn:font/0"], faces.Select(f => f.Record.Id.ToString()));
        Assert.Null(faces[0].GlyphOf('<'));
        Assert.All("ba<\u007F", c => Assert.True(FontFace.Draws(faces, c)));
        Assert.False(FontFace.Draws(faces, 'A'));
    }

    [Fact]
    public void AFontWithNothingToDrawIsTheGamesOwn()
    {
        // The file is damaged, so it's left out, which is said, and there's still something to read.
        var set = With(Font, TestFont.Make(Letters)[..^40]);
        Assert.Contains(set.LoadProblems, p => p.Message.Contains("damaged", StringComparison.Ordinal));
        Assert.Equal("aidyn:font/0", Assert.Single(set.Faces(RecordId.Parse("mymod:font/runes"))).Record.Id.ToString());
    }

    [Fact]
    public void WhatAnOutlineCantBeIsRefused()
    {
        Assert.Single(With(Font).Validate().Problems, p => p is { Path: "outline.file", Kind: ProblemKind.Dangling });
        var file = TestFont.Make(Letters);
        Assert.Equal(["outline.size: It's from 1 to 100 of the menus' pixels."], Problems(With(Font.Replace("10,", "0,", StringComparison.Ordinal), file)));
        Assert.Equal(["outline.lineHeight: It's from 3 to 100 of the menus' pixels."], Problems(With(Font.Replace("12 ", "2 ", StringComparison.Ordinal), file)));
        Assert.Contains("not both", Assert.Single(Problems(With(Font.Replace("\"outline\"", """
            "sheet": { "image": "aidyn:image/0x001C", "rows": 1, "columns": 1, "cellWidth": 4, "cellHeight": 4, "widths": [4], "glyphs": { "a": 0 } }, "outline"
            """, StringComparison.Ordinal), file))), StringComparison.Ordinal);
        Assert.Contains("can't fill in for itself", Assert.Single(Problems(With(Font[..^1] + ", \"fallback\": \"mymod:font/runes\" }", file))), StringComparison.Ordinal);
        var ring = $$"""[{{Font[..^1]}}, "fallback": "mymod:font/other" }, {{Font.Replace("font/runes", "font/other", StringComparison.Ordinal)[..^1]}}, "fallback": "mymod:font/runes" }]""";
        Assert.All(Problems(With(ring, file)), p => Assert.Contains("comes back to this one", p, StringComparison.Ordinal));
        Assert.Contains(With(Font, file, "runes.woff").LoadProblems, p => p.Message.Contains("a .ttf or an .otf", StringComparison.Ordinal));
    }

    [Fact]
    public void BroughtInItComesWithAFontThatFitsTheMenus()
    {
        With("[]", held: false);
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        var file = Path.Combine(_temp.Root, "Old Runes.ttf");
        File.WriteAllBytes(file, TestFont.Make(Letters));
        var brought = BringIn.BringAll(session, [file]);
        Assert.Equal(["mm:typeface/old_runes", "mm:font/old_runes"], brought.Made.Select(m => m.ToString()));
        var font = session.Plugins.Get<FontRecord>(brought.Made[1]);
        Assert.Equal(("Old Runes", 9, 11, "aidyn:font/0"), (font.Label, font.Outline!.Size, font.Outline.LineHeight, font.Fallback.ToString()));
        Assert.Empty(session.Plugins.ValidateHeld().Problems);

        // What was changed of it is kept when the file is brought in again, which is an OTF now and leaves no TTF behind.
        session.Edit("Size", mod =>
        {
            var json = (JsonObject)mod.GetJson(font.Id)!.DeepClone();
            json["outline"]!["size"] = 16;
            mod.Set(font.Id, json);
        });
        var otf = Path.Combine(_temp.Root, "other.otf");
        File.WriteAllBytes(otf, [.. "OTTO"u8, .. TestFont.Make(Letters, 4, ("CFF ", new byte[8]))[4..]]);
        Assert.Single(BringIn.Bring(session, otf, brought.Made[0]).Made);
        Assert.Equal(16, session.Plugins.Get<FontRecord>(font.Id).Outline!.Size);
        Assert.EndsWith(".otf", session.Plugins.FindTypeface(brought.Made[0]), StringComparison.Ordinal);
        Assert.Equal(["assets/mm/typeface/old_runes.otf"], session.Mod!.Assets);

        File.WriteAllBytes(file, "no"u8.ToArray());
        Assert.Contains("isn't a TTF", Assert.Throws<ModEditException>(() => BringIn.BringAll(session, [file])).Message, StringComparison.Ordinal);
        Assert.Contains("WOFF", OutlineProblem("wOFF"), StringComparison.Ordinal);
        Assert.Contains("isn't a TTF or an OTF", Assert.Throws<ModEditException>(() => BringIn.TypesFor("runes.woff2")).Message, StringComparison.Ordinal);

        static string OutlineProblem(string start) => AssetCheck.Of(RecordTypes.Typeface, System.Text.Encoding.ASCII.GetBytes(start)).Problem!;
    }
}
