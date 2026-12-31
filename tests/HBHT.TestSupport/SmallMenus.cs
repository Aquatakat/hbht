using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>A menu of nothing for every kind that the game needs one of, for tests' small games. A new kind is in all of them by being in <see cref="MenuKind"/>.</summary>
public static class SmallMenus
{
    /// <summary>Every kind that the game needs a menu of, in order.</summary>
    public static IReadOnlyList<MenuKind> Kinds { get; } = [.. Enum.GetValues<MenuKind>().Where(k => k is not (MenuKind.Part or MenuKind.Custom))];

    /// <summary>The menus as records with commas between them, <c>aidyn:menu/trek_hud</c> for <see cref="MenuKind.TrekHud"/>, but for kinds that the test has its own of.</summary>
    public static string Records(params MenuKind[] but) => string.Join(",\n", Kinds.Except(but).Select(k =>
        $$$"""{ "id": "{{{Id(k)}}}", "kind": "{{{k}}}", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } }, "elements": { "all": {} } }"""));

    /// <summary>The game record's <c>menus</c>, which names them.</summary>
    public static string Named { get; } = "{ " + string.Join(", ", Kinds.Select(k => $"\"{k}\": \"{Id(k)}\"")) + " }";

    private static string Id(MenuKind kind) => "aidyn:menu/" + System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString());
}
