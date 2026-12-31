using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu with a height of its own (docs/systems/menus.md#units): what it says is in its units, and a font and a picture are as large on the screen as at its style's lines.</summary>
public sealed class MenuUnitsTests : IDisposable
{
    private static readonly RecordId Style = RecordId.Parse("m:menustyle/a"), Sheet = RecordId.Parse("m:menulook/sheet"), Runes = RecordId.Parse("m:menulook/runes"), Sized = RecordId.Parse("m:menulook/sized"),
        Picture = RecordId.Hex(RecordTypes.Image, 1);

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public MenuUnitsTests()
    {
        // The sheet's 'a' is 5 wide and 'b' 6, in cells 9 tall. The outline's 'a' is 5.5 at its size, and it hasn't got a 'b'.
        var dir = _temp.Add("aidyn", null, ("a.json", """
            [{ "id": "aidyn:font/0", "sheet": { "image": "aidyn:image/0x001C", "rows": 4, "columns": 1, "cellWidth": 8, "cellHeight": 9, "widths": [3, 5, 6, 7], "glyphs": { " ": 0, "a": 1, "b": 2 } } }]
            """));
        var mod = _temp.Mod("m", """
            [{ "id": "m:font/runes", "outline": { "file": "m:typeface/runes", "size": 10, "lineHeight": 12 }, "fallback": "aidyn:font/0" },
             { "id": "m:menulook/sheet", "font": "aidyn:font/0", "color": [255, 255, 255, 255] }, { "id": "m:menulook/runes", "font": "m:font/runes", "color": [255, 255, 255, 255] },
             { "id": "m:menulook/sized", "font": "m:font/runes", "size": 25, "color": [255, 255, 255, 255] }, { "id": "m:menustyle/a", "name": "A", "lines": 240 }]
            """);
        _temp.AddRaw("aidyn", """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        Put(dir, "aidyn/image/0x0001.png", TestArt.Png(40, 30, 0xFFFFFFFF));
        Put(dir, "aidyn/image/0x001C.png", TestArt.Png(8, 36, 0xFFFFFFFF));
        Put(mod, "m/typeface/runes.ttf", TestFont.Make([(' ', 250), ('a', 550)]));
        _set = PluginSet.Load([dir, mod]);

        static void Put(string plugin, string name, byte[] content)
        {
            var path = Path.Combine(plugin, "assets", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }
    }

    public void Dispose() => _temp.Dispose();

    private Dictionary<string, MenuPiece> Pieces(int height, params (string Name, MenuElement Element)[] elements)
    {
        var all = elements.ToDictionary(e => e.Name, e => e.Element with { Parent = "all" });
        all["all"] = new(Width: MenuSize.Percent(100), Height: MenuSize.Percent(100));
        var menu = new MenuRecord(RecordId.Named(RecordTypes.Menu, "test"), MenuKind.Conversation, MenuResolution.Native, all, Styles: new Dictionary<RecordId, MenuInStyle> { [Style] = new(height, "all") });
        var run = new MenuRun(_set, new TestModel(), menu, _set.Get<MenuStyleRecord>(Style));
        run.Update();
        Assert.Equal(height / 240f, run.Scale);
        return run.Pieces.ToDictionary(p => p.Element);
    }

    private static (int W, int H) Size(MenuPiece p) => (p.Box.Right - p.Box.Left, p.Box.Bottom - p.Box.Top);

    [Theory]
    [InlineData(240, 40, 30)]
    [InlineData(1080, 180, 135)]
    [InlineData(490, 82, 61)] // 81.7 and 61.25.
    public void APictureWithNoSizeIsAsLargeOnTheScreenWhateverTheMenusHeight(int height, int wide, int tall)
    {
        var pieces = Pieces(height, ("own", new(Image: new MenuValue<RecordId>(null, Picture))), ("said", new(Image: new MenuValue<RecordId>(null, Picture), Width: MenuSize.Pixels(50), Height: MenuSize.Pixels(20), X: 7)));
        Assert.Equal((wide, tall), Size(pieces["own"]));
        // What the menu says is in its own units.
        Assert.Equal(((50, 20), 7), (Size(pieces["said"]), pieces["said"].Box.Left));
    }

    [Fact]
    public void AFontIsAsLargeAndItsLettersStandInTheMenusFinerUnits()
    {
        var plain = Pieces(240, ("t", new(Text: "ab\nb", Look: Sheet)))["t"];
        Assert.Equal((1f, (11, 22)), (plain.FontScale, Size(plain)));
        var fine = Pieces(1080, ("t", new(Text: "ab\nb", Look: Sheet)))["t"];
        // 22.5 and 27 across, and lines of 11 are 49.5 apart: each rounded by itself.
        Assert.Equal((4.5f, (23 + 27, 2 * 50)), (fine.FontScale, Size(fine)));
        Assert.Equal([(0, 0, 23, 41), (23, 0, 27, 41), (0, 50, 27, 41)], fine.Text!.Glyphs.Select(g => (g.X, g.Y, g.Width, g.Height)));
        Assert.Equal([1, 2, 2], fine.Text.Glyphs.Select(g => g.Glyph));
        // The outline's 5.5 is 6 in the game's pixels, and 24.75 is 25 here, so words are nearer their true width.
        Assert.Equal(12, Size(Pieces(240, ("t", new(Text: "aa", Look: Runes)))["t"]).W);
        Assert.Equal(50, Size(Pieces(1080, ("t", new(Text: "aa", Look: Runes)))["t"]).W);
    }

    [Fact]
    public void ALooksSizeIsInTheMenusUnitsWhateverItsHeight()
    {
        foreach (var height in new[] { 240, 1080 })
        {
            var piece = Pieces(height, ("t", new(Text: "aab", Look: Sized)))["t"];
            // 13.75 each, and what fills in for the font is so much larger with it: 6 is 15.
            Assert.Equal((2.5f, (14 + 14 + 15, 30)), (piece.FontScale, Size(piece)));
        }
    }

    [Fact]
    public void AScaledFontsMeasuresEachRoundByThemselves()
    {
        var face = _set.Faces(RecordId.Parse("m:font/runes"))[0];
        Assert.Same(face, face.At(1));
        var large = face.At(2.5f);
        Assert.Equal((25, 5, 20, 2.5f), (large.Height, large.Gap, large.Baseline, large.Scale));
        Assert.Equal((14, 13.75f), (large.WidthOf(2), large.TrueWidthOf(2)));
        Assert.Equal((1, 0), (face.At(0.01f).Height, face.At(0.01f).Gap));
    }

    /// <summary>A text cut at its box's edge is cut in its glyph's own place, which is what's drawn larger.</summary>
    [Fact]
    public void AGlyphIsCutWhereItsPlaceIs()
    {
        var layout = TextLayout.Of(_set, RecordId.Decimal(RecordTypes.Font, 0), 4.5f);
        var glyph = Assert.Single(layout.Print("a", 0, 0, new ScreenRect(4, 10, 20, 30), new Rgba(255, 255, 255, 255)).Glyphs);
        Assert.Equal((4, 10, 4, 10, 16, 20, 1), (glyph.X, glyph.Y, glyph.SourceX, glyph.SourceY, glyph.Width, glyph.Height, glyph.Glyph));
    }
}
