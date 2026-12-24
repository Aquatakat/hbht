using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Editor;

/// <summary>A kind of page, which a tab makes one of at most.</summary>
public sealed record PageKind(Func<RecordPage> Make);

/// <summary>A page every record's tab has, by the name on it, and which kind of page that is for a record.</summary>
/// <param name="Option">What <c>--tab</c> calls it.</param>
/// <param name="KindFor">
/// The kind of page for a record, over the plugins as they are now. For a page of its own for some records, such as a form or an editor, pick it here.
/// </param>
/// <param name="Count">How many things are on it, for its name, or null for a page that doesn't say. It's worked out for every tab in sight, whatever page that's on.</param>
public sealed record PageSlot(string Title, string Option, Func<EditorState, RecordId, PageKind> KindFor, Func<EditorState, RecordId, int>? Count = null)
{
    /// <summary>The name on a record's tab: a script's first page is where it's written, not only looked at.</summary>
    public string TitleFor(RecordId record) => Option != "preview" ? Title : record.Type switch { RecordTypes.Script => "Script", RecordTypes.Cinematic => "Timeline", RecordTypes.Lua => "Lua", _ => Title };

    /// <summary>Whether a record's tab has the page: a Lua file is written on its own, and has no fields, JSON or atlas.</summary>
    public bool IsFor(RecordId record) => record.Type != RecordTypes.Lua || Option is "preview" or "used-by";

    /// <summary>Where in <see cref="All"/> each page is.</summary>
    public const int Preview = 0, Fields = 1, Json = 2, UsedBy = 3, Atlas = 4;

    private static readonly PageKind FieldsPage = new(() => new FieldsPage()), EntityPage = new(() => new EntityPage()), ShopPage = new(() => new ShopPage()), JsonPage = new(() => new JsonPage()), UsedByPage = new(() => new UsedByPage()),
        AtlasPage = new(() => new AtlasPage());

    /// <summary>Every page, in their order along the tab.</summary>
    public static IReadOnlyList<PageSlot> All { get; } =
    [
        new("Preview", "preview", PreviewKinds.For),
        new("Fields", "fields", (_, id) => id.Type switch { RecordTypes.Entity => EntityPage, RecordTypes.Shop => ShopPage, _ => FieldsPage }),
        new("JSON", "json", (_, _) => JsonPage),
        new("Used by", "used-by", (_, _) => UsedByPage, (state, id) => state.Catalog.ReferencesTo(id).Select(r => r.From).Distinct().Count() + (MenuImages.Of(id) is null ? 0 : 1)),
        new("Atlas", "atlas", (_, _) => AtlasPage, (state, id) => state.Session.Quests is { } quests ? AtlasView.CountOf(quests, AtlasView.KeysOf(state.Plugins, id)) : 0),
    ];
}
