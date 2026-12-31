using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class BackdropPageTests
{
    private static ScriptPage Node(string text, params string[] choices) =>
        new(new ScriptLine(0, null, text), [.. choices.Select((c, i) => new ScriptLine(i + 1, null, c))]);

    [Fact]
    public void TheCursorWrapsAndANewNodePutsItOnTheFirstChoice()
    {
        var page = new BackdropPage(null);
        page.Show(Node("a", "b", "c", "d"));
        page.MoveCursor(-1);
        Assert.Equal(2, page.Highlight);
        page.MoveCursor(1);
        Assert.Equal(0, page.Highlight);
        page.MoveCursor(1);

        page.Show(Node("e", "f", "g"));

        Assert.Equal(0, page.Highlight);
        Assert.Equal("e", page.Shown!.Line.Text);
    }

    [Fact]
    public void ThePageFadesInAndOutAtTheJournals60AFrame()
    {
        var page = new BackdropPage(null);
        page.Show(Node("a"));
        var alphas = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            page.Step();
            alphas.Add(page.Alpha);
        }
        Assert.Equal([60, 120, 180, 240, 255], alphas);

        page.Close();
        for (var i = 0; i < 4; i++)
            page.Step();
        Assert.False(page.Closed);
        page.Step();
        Assert.True(page.Closed);
    }

    [Fact]
    public void ItsModelHasTheLookItsScriptNamesAndTheBooksWhereThatNamesNone()
    {
        var stone = new BackdropRecord(RecordId.Decimal(RecordTypes.Backdrop, 10), RecordId.Hex(RecordTypes.Image, 0x3602), new Rgba(1, 2, 3, 255), new Rgba(4, 5, 6, 255), new Rgba(7, 8, 9, 255),
            new TextShadow(new Rgba(217, 209, 204, 177), 1, -1), Narrow: true);
        var page = new BackdropPage(stone, isHelp: true);
        page.Show(Node("a", "b", "c"));
        page.MoveCursor(1);
        var model = new BackdropModel(page);
        Assert.Equal((stone.Picture, stone.TextColor, stone.PulseFrom, stone.PulseTo), (model.Value(MenuModels.PagePicture), model.Value(MenuModels.PageColor), model.Value(MenuModels.PulseFrom), model.Value(MenuModels.PulseTo)));
        Assert.Equal((stone.Shadow!.Value.Color, 1, -1, true, true),
            (model.Value(MenuModels.PageShadow), model.Value(MenuModels.PageShadowX), model.Value(MenuModels.PageShadowY), model.Value(MenuModels.PageNarrow), model.Value(MenuModels.PageHelp)));
        Assert.Equal((2, 1, "c", 2), (model.Rows(MenuModels.Choices), model.Cursor(MenuModels.Choices), model.Value(MenuModels.Choices, 1, MenuModels.ChoiceText), model.Value(MenuModels.Choices, 1, MenuModels.ChoiceNumber)));

        var plain = new BackdropModel(new BackdropPage(null));
        Assert.Equal((MenuImages.Book, new Rgba(103, 70, 60, 255), MenuPulse.ScrollFrom, MenuPulse.ScrollTo), (plain.Value(MenuModels.PagePicture), plain.Value(MenuModels.PageColor), plain.Value(MenuModels.PulseFrom), plain.Value(MenuModels.PulseTo)));
        Assert.Null(plain.Value(MenuModels.PageShadow));
    }
}
