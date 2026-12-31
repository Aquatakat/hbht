using System.Text.Json.Serialization;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// The menu style the player picked, as the settings keep it: which it is, and how large it was, which another is found by once a mod that had it is gone.
/// </summary>
/// <param name="Id">The style's record, or null for whichever is of that size, as with <c>--ui-lines</c>.</param>
/// <param name="Lines">Its <see cref="MenuStyleRecord.Lines"/>.</param>
public readonly record struct PickedMenuStyle([property: JsonPropertyName("style")] RecordId? Id, int Lines)
{
    /// <summary>The game's own three, which were the Menu Size setting before styles were records.</summary>
    public static readonly PickedMenuStyle Original = Named("original", 240), Smaller = Named("smaller", 360), Smallest = Named("smallest", 480);

    /// <summary>What an older setting's number of lines comes to.</summary>
    public static PickedMenuStyle OfLines(int lines) =>
        lines == Original.Lines ? Original : lines == Smaller.Lines ? Smaller : lines == Smallest.Lines ? Smallest : new PickedMenuStyle(null, Math.Max(lines, 1));

    private static PickedMenuStyle Named(string name, int lines) => new(RecordId.Named(RecordTypes.MenuStyle, name), lines);
}

/// <summary>
/// The menu styles that there are to pick (docs/systems/menus.md#styles), and which of a menu's own answers to one it hasn't got. The options, the views and the editor all go by this.
/// </summary>
public sealed class MenuStyles
{
    // Before the rest, which are sorted by it.
    /// <summary>The order that styles are listed in, and that the first of several is the first by.</summary>
    public static IComparer<MenuStyleRecord> InOrder { get; } = Comparer<MenuStyleRecord>.Create((a, b) =>
        (a.Order ?? int.MaxValue).CompareTo(b.Order ?? int.MaxValue) is var by and not 0 ? by : string.CompareOrdinal(a.Id.ToString(), b.Id.ToString()));

    /// <summary>The game's three, for where no plugin has any.</summary>
    public static readonly MenuStyles TheGames = new([Of("Original", PickedMenuStyle.Original, 1), Of("Smaller", PickedMenuStyle.Smaller, 2), Of("Smallest", PickedMenuStyle.Smallest, 3)]);

    /// <param name="offered">The styles to pick among, in any order.</param>
    public MenuStyles(IEnumerable<MenuStyleRecord> offered) => Offered = offered.OrderBy(s => s, InOrder).ToList() is { Count: > 0 } some ? some : TheGames.Offered;

    /// <summary>What the options list, in order: at least one.</summary>
    public IReadOnlyList<MenuStyleRecord> Offered { get; }

    /// <summary>
    /// The styles that do something: those a menu that's used names, and those that replace looks. While some of the game's menus aren't records, as the pause menu isn't, those answer to
    /// the game's three.
    /// </summary>
    /// <param name="isEveryMenuARecord">Whether there are no such menus left.</param>
    public static MenuStyles For(PluginSet plugins, bool isEveryMenuARecord = false)
    {
        var named = Enum.GetValues<MenuKind>().SelectMany(k => MenuPlan.Used(plugins, k)?.Styles?.Keys ?? []).ToHashSet();
        if (!isEveryMenuARecord)
            named.UnionWith(TheGames.Offered.Select(s => s.Id));
        return new MenuStyles(plugins.All<MenuStyleRecord>().Where(s => named.Contains(s.Id) || s.Looks is { Count: > 0 }));
    }

    /// <summary>The style that the player's setting comes to: that one, or if it isn't there to be picked, the one that's like it.</summary>
    public MenuStyleRecord Of(PickedMenuStyle picked) => Match(Offered, picked.Id, picked.Lines)!;

    /// <summary>A style as the settings keep it.</summary>
    public static PickedMenuStyle Pick(MenuStyleRecord style) => new(style.Id, style.Lines);

    /// <summary>The one after this in the list, and after the last the first.</summary>
    public MenuStyleRecord After(PickedMenuStyle picked) => Offered[(Offered.ToList().IndexOf(Of(picked)) + 1) % Offered.Count];

    /// <summary>
    /// Which of some styles answers to one: itself, or the first of the same size, or the nearest in size, larger or smaller. Of two as near, it's the one with fewer lines, which is larger on the screen.
    /// Null for none at all.
    /// </summary>
    public static MenuStyleRecord? Match(IEnumerable<MenuStyleRecord> styles, RecordId? id, int lines) =>
        styles.OrderByDescending(s => s.Id == id).ThenBy(s => Math.Abs((long)s.Lines - lines)).ThenBy(s => s.Lines).ThenBy(s => s, InOrder).FirstOrDefault();

    /// <summary>
    /// What a menu is while a style is picked: its own entry for that, or for the style of its own that answers to it. Null for a menu with none that can be had, which is refused, and which only the editor shows.
    /// </summary>
    public static (MenuStyleRecord Style, MenuInStyle Its)? In(PluginSet plugins, MenuRecord menu, MenuStyleRecord picked)
    {
        var there = (menu.Styles ?? new Dictionary<RecordId, MenuInStyle>()).Where(s => s.Value is not null && s.Key.Type == RecordTypes.MenuStyle).Select(s => s.Key)
            .Select(id => id == picked.Id ? picked : plugins.TryGet<MenuStyleRecord>(id)).OfType<MenuStyleRecord>();
        return Match(there, picked.Id, picked.Lines) is { } style ? (style, menu.Styles![style.Id]) : null;
    }

    /// <summary>The look that's drawn where a menu names one, while a style is picked: that, or what the style has in its place, and so on from there.</summary>
    public static RecordId LookFor(RecordId look, MenuStyleRecord picked)
    {
        var at = look;
        // A ring of them, which only the editor lets this far, replaces nothing.
        for (var i = picked.Looks?.Count ?? 0; i >= 0; i--)
        {
            if (picked.Looks?.TryGetValue(at, out var next) != true)
                return at;
            at = next;
        }
        return look;
    }

    private static MenuStyleRecord Of(string name, PickedMenuStyle style, int order) => new(style.Id!.Value, name, style.Lines, order);
}
