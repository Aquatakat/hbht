using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>
/// The pause menu's frame (<c>BigAssMenu</c>, docs/systems/menus.md#the-pause-menu): its scroll, a part that any menu can hold, and the menu that has the tabs on it, slides them and darkens the world behind.
/// </summary>
/// <remarks>
/// 1.0 plays the scroll's actor, <c>0x0E6B</c>, by requests: 10 has it rise from below the screen and 22 has it unroll to past its sides, whose last and first nine frames are the same, and 11 and 19 are those two
/// backwards, near enough. So all four are one line here, the track <c>unroll</c>: from 1, below the screen, by 45, shut at its middle, to 84. 1.0 cuts its tabs off by columns it counts
/// (<c>PauseMenu.OpenStep</c>, <c>0x8002f1d0</c>); here they're cut off at the rollers, which go on past the frame's edges on a wider screen (docs/systems/pause-menu.md).
/// </remarks>
public static class PauseMenus
{
    public static readonly RecordId Scroll = RecordId.Named(RecordTypes.Menu, "scroll"), Pause = RecordId.Named(RecordTypes.Menu, "pause");

    internal static readonly RecordId Shade = RecordId.Named(RecordTypes.MenuLook, "pause_darkness");

    /// <summary>The scroll's actor, and what its record calls the parts of it: each roller, and the shadow the left one casts on the paper.</summary>
    internal const int ScrollActor = 0x0E6B;

    internal static IReadOnlyDictionary<string, string> ScrollParts { get; } = new Dictionary<string, string>
    {
        ["left_roller"] = SceneNames.Transform(5), ["right_roller"] = SceneNames.Transform(4), ["shadow"] = SceneNames.Transform(6),
    };

    private const string Unroll = "unroll", Below = "below", Shut = "shut", Beside = "beside", Open = "open", Position = "position", OpensRight = "opens_right", Holder = "scroll";

    private static MenuValue<MenuSize> All => MenuSize.Percent(100);

    /// <summary>Black over the world, as much as multiplying it by half.</summary>
    public static IReadOnlyList<MenuLookRecord> Looks { get; } = [new(Shade, "The world, darkened behind the pause menu", Box: new BoxStyle(new Rgba(0, 0, 0, 255)))];

    /// <summary>The scroll: what's in its slot shows between its rollers.</summary>
    public static MenuRecord ScrollPart { get; } = new(Scroll, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        // As one picture, it fades in as it rises, and out as it drops, or as it's shut at the screen's side.
        ["whole"] = new(Width: All, Height: All, Group: true, Opacity: new MenuValue<float>(Unroll, null, [new(2, 1 / 12f), new(13, 1)], new Dictionary<string, IReadOnlyList<MenuStop<float>>>
        {
            [Below] = [new(0, 0), new(12, 1)], [Shut] = [new(44, 0), new(54, 1)],
        })),
        ["paper"] = new("whole", Width: All, Height: All, Slot: true, Clip: new MenuClipping(Follow: new MenuClipFollow("left_end.left_roller", Right: "right_end.right_roller")),
            Opacity: new MenuValue<float>(Unroll, null, [new(37, 0), new(38, 1)], new Dictionary<string, IReadOnlyList<MenuStop<float>>> { [Below] = [new(39, 0), new(40, 1)] })),
        // Each end is a scene of its own, as one can be held while the other goes on. A roller is as far out as it's seen on its own tab, and from there it goes with the tabs: 320 pixels for the scene's 27 or 26.
        ["left_end"] = End(1, ["left_roller", "shadow"], new MenuCameraFollow("left_roller", Left: -10.14934f, Scale: 320 / 27f)),
        ["right_end"] = End(2, ["right_roller"], new MenuCameraFollow("right_roller", Right: 11.11145f, Scale: 320 / 26f), new MenuHold(Beside, new MenuGate(OpensRight, Inverted: true))),
    }, "The pause menu's scroll", Parameters: new Dictionary<string, MenuParameter>
    {
        [Position] = new(MenuValueKind.Measure, "Where it's along the tabs: 0 is the first, on its left end, 1 is its middle, and 2 is its right end", 1, Moves: true),
        [OpensRight] = new(MenuValueKind.Flag, "Whether it opens all the way on its right. Where there's nothing past what's in its middle, that end stays beside it", true),
    }, Tracks: new Dictionary<string, MenuTrack>
    {
        // 11's frame n is where 22's 40 − n is.
        [Unroll] = new(new Dictionary<string, int> { [Below] = 1, [Shut] = 45, [Beside] = 55, [Open] = 84 }, [new(1, Requests.Id(10)), new(45, Requests.Id(22))], [new(83, Requests.Id(11)), new(45, Requests.Id(19), From: 9)]),
    });

    private static MenuElement End(int order, IReadOnlyList<string> parts, MenuCameraFollow follow, MenuHold? holds = null) => new("whole", order, Width: All, Height: All, Scene: new MenuScene(
        RecordId.Hex(RecordTypes.Actor, ScrollActor), parts, Unroll, holds, X: new MenuValue<float>(Position, null, [new(0, 27), new(1, 0), new(2, -26)]),
        Camera: new MenuCamera(new(0, 27, 0), Tall: 240, Follow: follow), Light: new MenuLight(Own: true)));

    /// <summary>
    /// The pause menu. It takes presses 38 ticks after the world has darkened on the System and World tabs, and 54 on the Party tab, as 1.0's does once its actor's animation has ended, though the Party tab's scroll is
    /// still on its way out past a wider screen's sides then.
    /// </summary>
    public static MenuRecord PauseMenu => new(Pause, MenuKind.Pause, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["pause"] = new(Width: All, Height: All),
        ["darkness"] = new("pause", Width: All, Height: All, Look: Shade, Opacity: new MenuValue<float>(MenuModels.Dark, null, [new(0, 0), new(1, 1 - 128 / 255f)])),
        // The journal comes up in place of the rest.
        ["menu"] = new("pause", 1, Width: All, Height: All, Visible: new MenuGate(MenuModels.PauseShown), Opacity: new MenuValue<float>(MenuModels.Journal, null, [new(0, 1), new(1, 0)])),
        [Holder] = new("menu", Width: All, Height: All, Menu: Scroll, With: new Dictionary<string, MenuValue<MenuGiven>>
        {
            [Position] = new(MenuModels.FramePosition, null), [OpensRight] = new(MenuModels.TabWorld, null),
        }),
        ["tabs"] = new(Holder, Width: All, Height: All, Shift: new MenuShift(new MenuValue<float>(MenuModels.TabPosition, null, [new(0, 0), new(2, -640)]))),
        ["system_tab"] = TabOf(0, "system", MenuModels.TabSystem),
        ["party_tab"] = TabOf(1, "party", MenuModels.TabParty),
        ["world_tab"] = TabOf(2, "world", MenuModels.TabWorld),
        ["journal"] = new("pause", 2, Width: All, Height: All, Visible: new MenuGate(MenuModels.PauseShown), Screen: new MenuScreen("journal")),
    }, "The pause menu", Styles: Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "pause")), Transitions: new Dictionary<string, MenuTransition>
    {
        ["opening_system"] = Opening(Shut, Open, 38), ["opening_party"] = Opening(Below, Open, 54), ["opening_world"] = Opening(Shut, Open, 38), ["opening_alone"] = Opening(Below, Beside, 54),
        ["closing_system"] = Closing(Shut, Open), ["closing_party"] = Closing(Below), ["closing_world"] = Closing(Shut, Open), ["closing_alone"] = Closing(Below),
    });

    /// <summary>A tab, 320 past the one before it, with what's on it faded into its paper by as much as it's away from the middle.</summary>
    private static MenuElement TabOf(int tab, string screen, string there)
    {
        List<MenuStop<float>> veil = [new(tab, 0), new(tab + 1, 0.6f)];
        if (tab > 0)
            veil.Insert(0, new(tab - 1, 0.6f));
        return new("tabs", tab, X: 320 * tab, Width: All, Height: All, Visible: new MenuGate(there), Screen: new MenuScreen(screen, new MenuValue<float>(MenuModels.TabPosition, null, veil)));
    }

    private static MenuTransition Opening(string from, string to, int input) => new([new($"{Holder}.{Unroll}", to, from, Wait: 1)], input);

    // Closed as soon as it takes presses on the System or World tab, its ends are two ticks short of where they were going, off the screen.
    private static MenuTransition Closing(string to, string? from = null) => new([new($"{Holder}.{Unroll}", to, from)]);
}
