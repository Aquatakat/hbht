using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Plugins.Tests;

/// <summary>Whole elements of a menu, with what's in them: copied, put elsewhere, called something else and taken out (docs/systems/editor.md#editing-a-menu-by-sight).</summary>
public sealed class MenuPiecesTests
{
    private static JsonObject Menu() => JsonNode.Parse("""
        { "kind": "Conversation", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" }, "aidyn:menustyle/smaller": { "height": 360, "root": "box" }, "aidyn:menustyle/smallest": { "height": 480, "root": "other" } },
          "elements": {
            "box": { "at": [0.5, 1], "stack": "Column" },
            "line": { "parent": "box", "text": "{line}", "nonsense": 4 },
            "list": { "parent": "box", "order": 1, "stack": "Column", "rows": { "bind": "choices", "as": "choice" } },
            "choice": { "parent": "list", "x": 3, "text": "{choice.text}" },
            "choice2": { "parent": "list" },
            "other": { "x": { "bind": "speaking", "stops": [[0, 10], [1, 20]] }, "y": -1, "width": "50%", "height": 30, "padding": { "left": 1, "top": 2 }, "orbit": { "angle": 90, "radius": 4 }, "scale": 2 } } }
        """)!.AsObject();

    private static JsonObject Of(JsonObject menu, string name) => menu["elements"]![name]!.AsObject();

    [Fact]
    public void AnotherIsPutAfterItWithAllThatsInItUnderNamesOfTheirOwn()
    {
        var menu = Menu();
        Assert.Equal("list2", MenuPieces.Duplicate(menu, "list", 4));
        Assert.Equal(["box", "line", "list", "choice", "choice2", "other", "list2", "choice3", "choice4"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Equal(("box", "list2", "list2"), ((string?)Of(menu, "list2")["parent"], (string?)Of(menu, "choice3")["parent"], (string?)Of(menu, "choice4")["parent"]));
        // A stack places it, and what's in it is as it was. What can't be read comes along.
        Assert.Null(Of(menu, "list2")["x"]);
        Assert.Equal(3, (int)Of(menu, "choice3")["x"]!);
        Assert.Equal(4, (int)Of(menu, MenuPieces.Duplicate(menu, "line", 4))["nonsense"]!);
        // Anywhere else it's a little way off, where its place is its own to say.
        var other = Of(menu, MenuPieces.Duplicate(menu, "other", 4));
        Assert.Equal((3, "speaking"), ((int)other["y"]!, (string?)other["x"]!["bind"]));
    }

    [Fact]
    public void PastedInAMenuOfAnotherHeightItsAsLargeOnTheScreen()
    {
        var copy = MenuPieces.Copy(Menu(), "other", 240);
        var into = Menu();
        Assert.Equal("other2", MenuPieces.Paste(into, copy, null, 1080));
        var made = Of(into, "other2");
        Assert.Equal("""{"x":{"bind":"speaking","stops":[[0,45],[1,90]]},"y":-5,"width":"50%","height":135,"padding":{"left":5,"top":9},"orbit":{"angle":90,"radius":18},"scale":2}""", made.ToJsonString());
        // A line a unit wide is still one in a smaller menu.
        Assert.Equal(-1, (int)Of(into, MenuPieces.Paste(into, copy with { Height = 1080 }, null, 240))["y"]!);
        // In a stack it has no place of its own, but for one that goes by a value.
        var stacked = Of(into, MenuPieces.Paste(into, copy, "box", 240));
        Assert.Equal(("box", null, "speaking"), ((string?)stacked["parent"], stacked["y"], (string?)stacked["x"]!["bind"]));
        Assert.Throws<ModEditException>(() => MenuPieces.Paste(into, MenuPieces.Copy(into, "list", 240), "choice", 240));
        Assert.Throws<ModEditException>(() => MenuPieces.Paste(into, copy, "nothing", 240));
    }

    [Fact]
    public void AnotherNameIsWhatEverythingThatNamedItSays()
    {
        var menu = Menu();
        MenuPieces.Rename(menu, "box", "band");
        Assert.Equal(["band", "line", "list", "choice", "choice2", "other"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Equal(["band", "band", "other"], menu["styles"]!.AsObject().Select(s => (string?)s.Value!["root"]));
        Assert.Equal(["band", "band"], new[] { "line", "list" }.Select(n => (string?)Of(menu, n)["parent"]));
        foreach (var (to, why) in new[] { ("line", "already"), ("2nd", "starting with a letter"), ("a b", "letters"), ("", "letters") })
            Assert.Contains(why, Assert.Throws<ModEditException>(() => MenuPieces.Rename(menu, "band", to)).Message);
    }

    [Fact]
    public void WhatsInItIsTakenOutWithItButNotWhatAStyleShows()
    {
        var menu = Menu();
        MenuPieces.TakeOut(menu, "list");
        Assert.Equal(["box", "line", "other"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Contains("root", Assert.Throws<ModEditException>(() => MenuPieces.TakeOut(menu, "box")).Message);
    }
}
