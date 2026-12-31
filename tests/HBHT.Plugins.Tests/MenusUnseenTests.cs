using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Which patches of menus aren't seen beside another mod's menu (<see cref="MenusUnseen"/>).</summary>
public sealed class MenusUnseenTests : IDisposable
{
    private const string Style = """ "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } } """,
        Moved = """{ "patch": "aidyn:menu/conversation", "elements": { "a": { "x": 4 } } }""";

    private readonly TempPlugins _temp = new();
    private readonly string _base;

    public MenusUnseenTests() => _base = _temp.Add(RecordId.BaseNamespace, null, ("a.json", $$"""
        [{ "id": "aidyn:game/0", "menus": {{SmallMenus.Named}}, "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/0" },
         {{SmallMenus.Records(MenuKind.Conversation, MenuKind.Popup)}},
         { "id": "aidyn:menu/conversation", "kind": "Conversation", {{Style}}, "elements": { "a": {}, "b": { "parent": "a", "menu": "aidyn:menu/frame" } } },
         { "id": "aidyn:menu/popup", "kind": "Popup", {{Style}}, "elements": { "a": { "menu": "aidyn:menu/shared" } } },
         { "id": "aidyn:menu/frame", "kind": "Part", "resolution": "Lines", "elements": { "a": {}, "b": { "parent": "a", "menu": "aidyn:menu/shared" } } },
         { "id": "aidyn:menu/shared", "kind": "Part", "resolution": "Lines", "elements": { "a": {} } }]
        """));

    public void Dispose() => _temp.Dispose();

    private static string Talk(string mod, string elements = """ "a": {} """) => $$"""
        [{ "id": "{{mod}}:menu/talk", "kind": "Conversation", {{Style}}, "elements": { {{elements}} } }, { "patch": "aidyn:game/0", "menus": { "Conversation": "{{mod}}:menu/talk" } }]
        """;

    private string[] In(params (string Id, string Records)[] mods) =>
        [.. MenusUnseen.In(PluginSet.Load([_base, .. mods.Select(m => _temp.Mod(m.Id, m.Records))])).Select(u => $"{u.Plugin} {u.Menu.Key} {u.By} {u.Used}")];

    [Fact]
    public void APatchOfAMenuThatAnotherModReplacesIsntSeen()
    {
        Assert.Equal(["p conversation t t:menu/talk"], In(("t", Talk("t")), ("p", Moved)));
        // Seen with nothing in its place, and where the mod replaced it itself it knows.
        Assert.Empty(In(("p2", Moved)));
        Assert.Empty(In(("t2", Talk("t2").TrimEnd()[..^1] + $", {Moved}]")));
    }

    [Fact]
    public void APartIsSeenForAsLongAsSomethingThatsUsedHasIt()
    {
        static string Part(string key) => $$"""{ "patch": "aidyn:menu/{{key}}", "elements": { "a": { "x": 4 } } }""";
        // The popup still has the shared one.
        Assert.Equal(["p frame t t:menu/talk"], In(("t", Talk("t")), ("p", $"[{Part("frame")}, {Part("shared")}]")));
        Assert.Empty(In(("t3", Talk("t3", """ "a": { "menu": "aidyn:menu/frame" } """)), ("p3", Part("frame"))));
    }

    [Fact]
    public void OneAlongsideOrOfAModsOwnIsAlwaysSeen()
    {
        const string Own = """
            [{ "id": "o:menu/hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": {} } },
             { "id": "o:menu/board", "kind": "Custom", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": {} } },
             { "patch": "aidyn:game/0", "menus": { "Conversation": "aidyn:menu/conversation" }, "alongside": { "o:menu/hud": {} } }]
            """;
        Assert.Empty(In(("o", Own), ("p", """[{ "patch": "o:menu/hud", "elements": { "a": { "x": 1 } } }, { "patch": "o:menu/board", "elements": { "a": { "x": 1 } } }]""")));
    }
}
