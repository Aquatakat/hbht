using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>A conversation's model with whatever a test puts in it.</summary>
internal sealed class TestModel : IMenuModel
{
    public MenuKind Kind => MenuKind.Conversation;
    public int Ticks { get; set; }
    public bool Shown { get; set; } = true;
    public int ShownFrom { get; set; }
    public int StartedFrom { get; set; }
    public int Version { get; set; } = 1;
    public int CursorOn { get; set; }
    public string Line { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Speaking { get; set; }
    public RecordId? Portrait { get; set; }
    public string[] Choices { get; set; } = [];

    public object? Value(string name) => name switch
    {
        MenuModels.Line => Line, MenuModels.Speaking => Speaking, MenuModels.SpeakerName => Name, MenuModels.SpeakerPortrait => Portrait, _ => throw new ArgumentException(name),
    };

    public int Rows(string list) => Choices.Length;
    public int Cursor(string list) => CursorOn;
    public object? Value(string list, int row, string name) => name == MenuModels.ChoiceText ? Choices[row] : row + 1;
}

/// <summary>
/// A base plugin with little in it for menus to be laid out over: the test font as <c>aidyn:font/0</c> ('a' 5 wide, 'b' 6, 'c' 4, 'd' 8, ' ' 3, a line 11), a slimmer one ('a' 3 wide) as the game's slim one, the look
/// <c>aidyn:menulook/slim</c>, which is in it, <c>fitting</c>, which is where it has to be, <c>aidyn:menulook/conversation_line</c>, which is white text in a box, <c>aidyn:menulook/slow</c>, whose pulse hardly shows, and the pictures <c>aidyn:image/0x0001</c>, 40 × 30, and <c>0x0002</c>, 8 × 8.
/// </summary>
public sealed class MenuWorld : IDisposable
{
    public static readonly RecordId Look = RecordId.Named(RecordTypes.MenuLook, "conversation_line"), Slow = RecordId.Named(RecordTypes.MenuLook, "slow"),
        Big = RecordId.Hex(RecordTypes.Image, 1), Small = RecordId.Hex(RecordTypes.Image, 2);

    private readonly TempPlugins _temp = new();

    public MenuWorld()
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", $$$"""
            [{ "id": "aidyn:font/0", "sheet": { "image": "aidyn:image/0x001C", "rows": 4, "columns": 2, "cellWidth": 8, "cellHeight": 9, "widths": [3, 5, 6, 7, 1, 4, 1, 8],
                "glyphs": { " ": 0, "a": 1, "b": 2, "\u007F": 3, "c": 5, "d": 7 }, "buttonColors": { "\u007F": [0, 0, 164, 255] } } },
             { "id": "aidyn:font/1", "sheet": { "image": "aidyn:image/0x001C", "rows": 4, "columns": 2, "cellWidth": 8, "cellHeight": 9, "widths": [2, 3, 4, 5, 1, 2, 1, 6],
                "glyphs": { " ": 0, "a": 1, "b": 2, "\u007F": 3, "c": 5, "d": 7 }, "buttonColors": { "\u007F": [0, 0, 164, 255] } } },
             { "id": "aidyn:game/0", "menus": {{{SmallMenus.Named}}}, "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/1", "memory": { "slots": 19, "lines": 10, "checks": 10, "opened": 10, "beaten": 3, "putOut": 16 } },
             { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line" }] },
             {{{SmallMenus.Records(MenuKind.Conversation)}}},
             { "id": "aidyn:menulook/slim", "color": [255, 255, 255, 255], "slim": "Always" },
             { "id": "aidyn:menulook/fitting", "color": [255, 255, 255, 255], "slim": "TooWide" },
             { "id": "aidyn:menulook/conversation_line", "color": [255, 255, 255, 255], "box": { "fill": [0, 0, 0, 128] }, "chosen": { "pulse": { "color": [0, 0, 0, 255], "ticks": 10 } } },
             { "id": "aidyn:menulook/slow", "color": [100, 100, 100, 255], "chosen": { "pulse": { "color": [104, 104, 104, 255], "ticks": 40 } } },
             { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
             { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": { "text": "a", "look": "aidyn:menulook/conversation_line" } } }]
            """));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        foreach (var (id, width, height) in new[] { ("0x0001", 40, 30), ("0x0002", 8, 8), ("0x001C", 16, 36) })
        {
            var path = Path.Combine(dir, "assets", "aidyn", "image", id + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, TestArt.Png(width, height, 0xFFFFFFFF));
        }
        Set = PluginSet.Load([dir]);
        Folder = dir;
    }

    /// <summary>The plugin's folder, to load it with a mod.</summary>
    public string Folder { get; }

    public PluginSet Set { get; }

    public void Dispose() => _temp.Dispose();

    public static MenuRecord Menu(params (string Name, MenuElement Element)[] elements) =>
        new(RecordId.Named(RecordTypes.Menu, "test"), MenuKind.Conversation, MenuResolution.Lines, elements.ToDictionary(e => e.Name, e => e.Element));

    internal MenuRun Run(IMenuModel model, MenuRecord menu, int width = 320, int height = 240)
    {
        var run = new MenuRun(Set, model, menu);
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>Where each piece is, by its element and row, as left, top, width and height.</summary>
    internal Dictionary<string, (int X, int Y, int W, int H)> Places(MenuRecord menu, TestModel? model = null, int width = 320, int height = 240) =>
        Run(model ?? new TestModel(), menu, width, height).Pieces.ToDictionary(p => p.Row < 0 ? p.Element : $"{p.Element}{p.Row}",
            p => (p.Box.Left, p.Box.Top, p.Box.Right - p.Box.Left, p.Box.Bottom - p.Box.Top));
}
