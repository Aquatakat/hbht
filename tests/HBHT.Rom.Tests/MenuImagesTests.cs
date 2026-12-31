using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;

namespace HBHT.Rom.Tests;

/// <summary>What the editor says of the images that no record names (<see cref="MenuImages"/>, docs/formats/code-tables.md#assets-the-code-names).</summary>
public sealed class MenuImagesTests(Na10Import fixture)
{
    /// <summary>Each image of the game's is something's: a record's, the code's by what it's said to be, or one of these, which nothing draws.</summary>
    [Fact]
    public void EveryImageIsSomethingsOrUnused()
    {
        var catalog = PluginCatalog.Build(fixture.Data.Set);
        var uses = AssetUses.Of(catalog);
        var images = catalog.Entries.Where(e => e.Id.Type == RecordTypes.Image).Select(e => e.Id).ToList();
        // The game's 560, and the Party tab's page with nothing painted on it.
        Assert.Equal(561, images.Count);
        Assert.All(images, i => Assert.NotEqual("", uses[i].What));
        // "Controller Pak Menu" and the consoles' other warnings, the titles Pause, Level Up and Rituals, a calendar, frames, and the pieces of the
        // popups' boxes, which are drawn without pictures (docs/systems/ui.md#boxes).
        Assert.Equal(["0x0043", "0x007F", "0x00DB", "0x00E1", "0x00E3", "0x00E5", "0x00E8", "0x00EA", "0x00F4", "0x00F7", "0x00FB", "0x00FC", "0x00FE", "0x0105", "0x0197", "0x01BC", "0x01BD", "0x01BE", "0x01BF", "0x01C0", "0x01C1", "0x01C2", "0x01C3", "0x01C4", "0x01C5", "0x01C8", "0x35C1", "0x3759",
            "0x375A", "0x375B", "0x37C3"], images.Where(i => uses[i] == AssetUse.Unused).Select(i => i.Key));
        // The menus that are records name the rest of the code's: the portrait's border, ten of the HUD's, and those of the System and Party tabs, the Theatre, the title and the battle's screen.
        Assert.Equal(12, images.Count(i => MenuImages.Of(i) is not null && catalog.ReferencesTo(i).Count == 0));
        Assert.All(MenuImages.All, i => Assert.Contains(i, images));
        // Two that look alike are told apart.
        Assert.Equal(MenuImages.All.Count, MenuImages.All.Select(MenuImages.Of).Distinct().Count());
        Assert.Equal("helmet's empty slot", uses[RecordId.Parse("aidyn:image/0x35F9")].Line);
        Assert.Equal(["0x38D0"], new LinkSearch(catalog, [RecordTypes.Image]).Find("scroll-up arrow", 10, out _).Select(c => c.Id.Key));
    }

    /// <summary>The code draws no image but by <see cref="MenuImages"/>, so that each has its words.</summary>
    [Fact]
    public void NoOtherCodeNamesAnImage()
    {
        var root = TestRoms.RepoRoot();
        foreach (var project in new[] { "HBHT.Core", "HBHT.Views", "HBHT.Game", "HBHT.Editor", "HBHT.Plugins" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.cs", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "MenuImages.cs"))
            {
                var code = File.ReadAllText(file);
                Assert.False(code.Contains("RecordId.Hex(RecordTypes.Image", StringComparison.Ordinal) || code.Contains("\"aidyn:image/", StringComparison.Ordinal), $"{file} names an image, which is for MenuImages to do.");
            }
        }
    }
}
