using System.Globalization;
using HBHT.Core.Cameras;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;
using HBHT.TestSupport;

namespace HBHT.Rom.Tests;

/// <summary>
/// The backdrops' pictures and colours (docs/systems/ui.md#books-and-the-help-menu) and the terrains' cameras
/// (docs/systems/cameras.md#which-mode) as the importer writes them, against the port's code for them before they came out of it, which
/// this keeps a copy of: every backdrop and the help menu dresses its page as it did, and every chunk gets the camera it did.
/// </summary>
public sealed class BackdropAndInteriorParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    // ---- The code as it was ----

    private static readonly Rgba Black = new(0, 0, 0, 255);

    private static RecordId Image(int id) => RecordId.Hex(RecordTypes.Image, id);

    private static readonly BackdropStyle OldBook = new(MenuImages.Book, new Rgba(103, 70, 60, 255), MenuPulse.ScrollFrom, MenuPulse.ScrollTo,
        null, BackdropPage.Right);

    /// <summary><c>BackdropStyle.For</c> as it was, by the script's picture number.</summary>
    private static BackdropStyle OldFor(int? picture) => picture switch
    {
        1 => OldBook with { Picture = Image(0x3606), Text = new Rgba(54, 64, 0, 255), PulseFrom = Black, PulseTo = new Rgba(189, 99, 205, 255) },
        2 => OldBook with { Picture = Image(0x3603), Text = new Rgba(0, 41, 68, 255), PulseFrom = Black, PulseTo = new Rgba(173, 162, 51, 255) },
        3 => OldBook with { Picture = Image(0x3605) },
        4 => OldBook with { Picture = Image(0x3608), TextRight = BackdropPage.NarrowRight },
        9 => OldBook with { Picture = Image(0x3608) },
        10 => OldBook with
        {
            Picture = Image(0x3602), Text = new Rgba(30, 26, 0, 255), PulseFrom = new Rgba(14, 0, 61, 255), PulseTo = new Rgba(254, 254, 222, 255),
            Shadow = new TextShadow(new Rgba(217, 209, 204, 177), 1, -1),
        },
        11 => OldBook with
        {
            Picture = Image(0x3607), Text = new Rgba(0, 0, 0, 255), PulseFrom = new Rgba(133, 13, 13, 255), PulseTo = new Rgba(226, 144, 63, 255),
            Shadow = new TextShadow(new Rgba(230, 225, 221, 177), 1, 1),
        },
        12 => OldBook with
        {
            Picture = Image(0x3604), Text = new Rgba(65, 27, 0, 255), PulseFrom = Black, PulseTo = new Rgba(220, 128, 30, 255),
            Shadow = new TextShadow(new Rgba(255, 242, 166, 204), 1, 1),
        },
        _ => OldBook,
    };

    /// <summary><c>FollowCamera.ModeFor</c> as it was: the interiors' camera where the chunk's terrain doesn't draw the sky.</summary>
    private static CameraMode OldModeFor(PluginSet plugins, ChunkRecord chunk) =>
        plugins.TryGet<TerrainRecord>(chunk.Terrain) is { SkyDrawn: false } ? CameraMode.Interior : CameraMode.Outdoor;

    // ---- The records against it ----

    [Fact]
    public void EveryBackdropAndTheHelpMenuDressesItsPageAsTheOldCodeDid()
    {
        var scripts = Set.All<ScriptRecord>(RecordTypes.Script).Where(s => s.Mode is ScriptMode.Backdrop or ScriptMode.Help).ToList();
        Assert.Equal(79, scripts.Count);
        foreach (var script in scripts)
        {
            // The base plugin's backdrop is keyed by the picture number the old code was handed.
            var number = int.Parse(script.Backdrop!.Value.Key, CultureInfo.InvariantCulture);
            Assert.True(OldFor(number) == BackdropStyle.For(Set, script.Backdrop), $"{script.Id}, picture {number}");
        }
        foreach (var number in Backdrops.Numbers)
            Assert.True(OldFor(number) == BackdropStyle.For(Set, Backdrops.Id(number)), $"picture {number}");
    }

    [Fact]
    public void EveryChunkGetsTheCameraTheOldRuleGaveIt()
    {
        var chunks = Set.All<ChunkRecord>(RecordTypes.Chunk).ToList();
        Assert.NotEmpty(chunks);
        Assert.Contains(chunks, c => FollowCamera.ModeFor(Set, c) == CameraMode.Interior);
        foreach (var chunk in chunks)
            Assert.True(OldModeFor(Set, chunk) == FollowCamera.ModeFor(Set, chunk), chunk.Id.ToString());

        // Trek's enhanced camera and the censuses ask the same of a terrain.
        foreach (var terrain in Set.All<TerrainRecord>(RecordTypes.Terrain))
            Assert.True(!terrain.SkyDrawn == (terrain.Camera == TerrainCamera.Interior), terrain.Id.ToString());
    }
}
