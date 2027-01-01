using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>The battle screen and the held menus over it as records (<c>combatgui.cpp</c>, <c>0x80085A80</c>–<c>0x80089780</c>; docs/systems/ui.md#the-battle-screen), in the original's 320 × 240 frame.</summary>
/// <remarks>
/// On a wider screen the enemies' column stays at the left, the party's and the radar go to the right, and the log floats in the middle of the foot as the conversation box does (the user's choice). 1.0 has the log and the
/// radar in one box across the whole of it.
/// </remarks>
public static class BattleMenus
{
    public static readonly RecordId Battle = RecordId.Named(RecordTypes.Menu, "battle"), Held = RecordId.Named(RecordTypes.Menu, "battle_menu");

    private static readonly RecordId Log = Look("battle_log"), Ring = Look("battle_radar"), Panel = Look("battle_menu_box"), Row = Look("battle_menu_row");

    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    private static readonly Rgba White = new(255, 255, 255, 255), Black = new(0, 0, 0, 255);

    private static readonly Vector2 TopRight = new(1, 0), Middle = new(0.5f, 0.5f);

    /// <summary>
    /// The log's line, (225, 225, 225, 200); the radar's ring; the held menus' box, whose feathered pieces are each a pixel larger than their images (<c>ChoicePopup.CreatePanel</c>, <c>0x80045F24</c>); and their rows,
    /// the cursor's from grey (<c>WidgetScrollMenu.Create</c>) to its own colour and back in 38 ticks (<c>WidgetPulseMenu.Step</c>, <c>0x80027C98</c>).
    /// </summary>
    internal static IReadOnlyList<MenuLookRecord> Looks { get; } =
    [
        new(Log, "The battle's log", Color: new Rgba(225, 225, 225, 200)),
        new(Ring, "The ring of the battle's radar", Picture: new PictureStyle(Tint: White with { A = RadarAlpha })),
        new(Panel, "A battle's held menu's box", Box: BoxStyle.Popup with { Feather = new BoxSides(17, 17, 17, 17) }),
        new(Row, "A battle's held menu's rows", Color: White, Chosen: new MenuChosen(new Rgba(100, 100, 100, 100), new ColorPulse(null, 38))),
    ];

    /// <summary>The ticks a portrait takes to slide into its frame, and the skull to fade in (<c>0x800D43E4</c>, 60.0).</summary>
    private const int Slide = 60;

    /// <summary>The radar's and its dots' alpha.</summary>
    private const byte RadarAlpha = 164;

    /// <summary>
    /// The battle's screen: the log's box and its portrait (<c>CombatGui.LogBoxCreate</c>, <c>0x80087A78</c>), the radar (<c>CombatRadar</c>, <c>0x8008DD30</c>–<c>0x8008E3C0</c>), and over them both sides' frames
    /// (<c>CombatGui.CreateBars</c>, <c>0x800864F4</c>), portraits and bars, all of each before the next, as 1.0 draws them.
    /// </summary>
    /// <remarks>
    /// A portrait slides in from the middle of the screen, 40 square or 32 for a guest's, slow at both ends (<c>CombatGui.PlaceInBar</c>, <c>0x800869F4</c>, which has another ease for each way). A bar is at its frame from the
    /// first, and never under a pixel (<c>CombatGui.DrawHpBars</c>, <c>0x80087168</c>). An enemy's guest has theirs on the right in the party's column too.
    /// </remarks>
    public static MenuRecord BattleMenu => new(Battle, MenuKind.Battle, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["battle"] = new(Width: MenuSize.Fill, Height: MenuSize.Fill),

        ["log"] = new("battle", At: new Vector2(0.5f, 1), Y: -12, Width: Px(288), Height: Px(48), Look: Menus.Box),
        ["speaker_frame"] = new("log", X: 4, Width: Px(52), Height: Px(52), Look: Menus.Portrait),
        ["speaker"] = new("speaker_frame", X: 6, Y: 6, Image: new MenuValue<RecordId>(MenuModels.SpeakerPortrait, MenuImages.NoPortrait), Visible: new MenuGate(MenuModels.Speaking)),
        ["line"] = new("log", 1, X: 60, Y: 10, Width: Px(165), Height: Px(40), Look: Log, Text: $"{{{MenuModels.Line}}}", Wrap: true),

        // Half a pixel a unit, held at 20 from the middle, which is on the ring.
        ["radar"] = new("battle", 1, At: Vector2.One, X: -15, Y: -10, Width: Px(60), Height: Px(60), Look: Ring, Image: Of(MenuImages.SundialRing)),
        ["dots"] = new("radar", Width: MenuSize.Fill, Height: MenuSize.Fill, Rows: new MenuRows(MenuModels.Bodies, "body")),
        ["dot"] = new("dots", At: Middle, Width: Px(2), Height: Px(2), Orbit: new MenuOrbit(new MenuValue<float>($"body.{MenuModels.BodyBearing}", null), new MenuValue<float>($"body.{MenuModels.BodyDistance}", null, [new(0, 0), new(40, 20)])),
            Fill: new MenuValue<Rgba>($"body.{MenuModels.BodySide}", null,
            [
                new(nameof(BattleBody.Middle), new Rgba(150, 150, 0, RadarAlpha)), new(nameof(BattleBody.Party), new Rgba(0, 150, 0, RadarAlpha)), new(nameof(BattleBody.Others), new Rgba(150, 0, 0, RadarAlpha)),
            ]),
            Opacity: new MenuValue<float>($"body.{MenuModels.BodyAimedAt}", null, [new(nameof(BattleAimedAt.Unaimed), 1), new(nameof(BattleAimedAt.Passed), 0.5f), new(nameof(BattleAimedAt.Taken), 1)])),
        // Over those that a spell takes, which darken and brighten by it.
        ["dot_taken"] = new("dot", Width: MenuSize.Fill, Height: MenuSize.Fill, Fill: Black, Opacity: new MenuValue<float>(Beat, null, [new(0, 0), new(76, 1), new(152, 0)]),
            Visible: new MenuGate($"body.{MenuModels.BodyAimedAt}", Is: [nameof(BattleAimedAt.Taken)])),

        ["party_frames"] = Column(MenuModels.Party, 2),
        ["party_frame"] = new("party_frames", X: 270, Y: Down("ally", 18), Image: Of(MenuImages.LargeFrame), Tint: Marked("ally")),
        ["enemy_frames"] = Column(MenuModels.Enemies, 3),
        ["enemy_frame"] = new("enemy_frames", X: 21, Y: Down("enemy", 18), Image: Of(MenuImages.LargeFrame), Tint: Marked("enemy"), Visible: new MenuGate($"enemy.{MenuModels.FighterReserve}", Inverted: true)),
        ["reserve_frame"] = new("enemy_frames", 1, X: new MenuValue<int>(EnemyNumber, null, [new(8, 21), new(9, 35)]), Y: new MenuValue<int>(EnemyNumber, null, Reserves(130)), Image: Of(MenuImages.SmallFrame), Tint: Marked("enemy"),
            Visible: new MenuGate($"enemy.{MenuModels.FighterReserve}")),

        ["party_portraits"] = Column(MenuModels.Party, 4),
        ["party_portrait"] = Portrait("party_portraits", "ally") with { X = 274, Y = Down("ally", 20), Width = Px(23), Height = Px(23) },
        ["party_skull"] = Skull("party_portrait", "ally") with { Width = Px(23), Height = Px(23) },
        ["enemy_portraits"] = Column(MenuModels.Enemies, 5),
        ["enemy_portrait"] = Portrait("enemy_portraits", "enemy") with { X = new MenuValue<int>(EnemyNumber, null, [new(4, 23), new(5, 22), new(8, 22), new(9, 36)]),
            Y = new MenuValue<int>(EnemyNumber, null, [new(1, 20), new(4, 20 + 3 * 28), .. Reserves(131)]), Width = Reserve(23, 11), Height = Reserve(23, 10) },
        ["enemy_skull"] = Skull("enemy_portrait", "enemy") with { Width = Reserve(23, 11), Height = Reserve(23, 10) },

        ["party_bars"] = Column(MenuModels.Party, 6),
        ["party_bar"] = Bar("party_bars", "ally") with { X = new MenuValue<int>($"ally.{MenuModels.FighterHostile}", null, [new(0, 270), new(1, 298)]), Y = Down("ally", 20), Height = Px(23) },
        ["party_health"] = Health("party_bar", "ally"),
        ["enemy_bars"] = Column(MenuModels.Enemies, 7),
        ["enemy_bar"] = Bar("enemy_bars", "enemy") with { X = 47, Y = Down("enemy", 20), Height = Px(23) },
        ["enemy_health"] = Health("enemy_bar", "enemy"),
    }, "The battle screen", Styles: Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "battle")),
        Tracks: new Dictionary<string, MenuTrack> { [Beat] = new(Round: 152) });

    /// <summary>The track that what a spell takes throbs by on the radar (<c>CombatRadar.Step</c>, <c>0x8008DE44</c>).</summary>
    private const string Beat = "beat";

    private const string EnemyNumber = $"enemy.{MenuModels.MemberNumber}";

    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);

    /// <summary>What draws one of a side's lists over the others: the original's frame against the side's edge, in which each of its rows has a place of its own.</summary>
    private static MenuElement Column(string list, int order) => new("battle", order, At: list == MenuModels.Party ? TopRight : null, Width: Px(320), Height: Px(240),
        Rows: new MenuRows(list, list == MenuModels.Party ? "ally" : "enemy"));

    /// <summary>A side's places one under another, 28 apart, with the first so far down.</summary>
    private static MenuValue<int> Down(string row, int first) => new($"{row}.{MenuModels.MemberNumber}", null, From: first - 28, Each: 28);

    /// <summary>The reserves' places, 12 apart in two columns of four, as a battle has 12 enemies at the most (<see cref="EnemyCounts"/>).</summary>
    private static MenuStop<int>[] Reserves(int first) => [new(5, first), new(8, first + 3 * 12), new(9, first), new(12, first + 3 * 12)];

    private static MenuValue<MenuSize> Reserve(int large, int small) => new($"enemy.{MenuModels.FighterReserve}", null, [new(0, MenuSize.Pixels(large)), new(1, MenuSize.Pixels(small))]);

    /// <summary>
    /// A frame's colour (<c>CombatGui.TintAll</c>, <c>0x8008713C</c>): orange for one that has fled or is fleeing, dim green for what could be attacked, dim red for what a spell could be cast at, and bright for those chosen.
    /// </summary>
    private static MenuValue<Rgba> Marked(string row) => new($"{row}.{MenuModels.FighterMark}", null,
    [
        new(nameof(BattleMark.Nothing), Black with { A = 200 }), new(nameof(BattleMark.Fleeing), new Rgba(200, 164, 0, 255)), new(nameof(BattleMark.CanAttack), new Rgba(0, 200, 0, 150)),
        new(nameof(BattleMark.CanCast), new Rgba(200, 0, 0, 150)), new(nameof(BattleMark.Attacked), new Rgba(0, 255, 0, 255)), new(nameof(BattleMark.Cast), new Rgba(255, 0, 0, 255)),
    ]);

    private static MenuElement Portrait(string parent, string row)
    {
        return new(parent, Glide: Slide, Ease: MenuEase.InOut, Enter: new MenuEnter(160, 120, Large(row), Large(row)), Visible: new MenuGate($"{row}.{MenuModels.MemberThere}"),
            Image: new MenuValue<RecordId>($"{row}.{MenuModels.MemberPortrait}", MenuImages.NoPortrait));
    }

    /// <summary>How large a portrait is where it comes from.</summary>
    private static MenuValue<int> Large(string row) => new($"{row}.{MenuModels.FighterGuest}", null, [new(0, 40), new(1, 32)]);

    /// <summary>
    /// The skull over the dead and the fled, as large as the portrait it's over as that slides (<c>CombatGui.AddSkull</c>, <c>0x800873F0</c>). It's over everyone, and clear until they fall, so that it's on its way with the portrait
    /// of one whose place is taken as they do.
    /// </summary>
    private static MenuElement Skull(string parent, string row) => new(parent, Glide: Slide, Ease: MenuEase.InOut, Enter: new MenuEnter(Width: Large(row), Height: Large(row)), Image: Of(MenuImages.Skull),
        Opacity: new MenuValue<float>($"{row}.{MenuModels.FighterDownFor}", null, [new(0, 0), new(Slide, 1)]));

    private static MenuElement Bar(string parent, string row) => new(parent, Width: Px(3), Fill: Black, Visible: new MenuGate($"{row}.{MenuModels.FighterFighting}"));

    /// <summary>What's left of someone's health, up from the foot of the bar, from red to green (<c>CombatGui.HpColour</c>, <c>0x80085A80</c>).</summary>
    private static MenuElement Health(string parent, string row)
    {
        var health = $"{row}.{MenuModels.MemberHealth}";
        return new(parent, At: new Vector2(0, 1), Width: MenuSize.Fill, Height: new MenuValue<MenuSize>(health, null, [new(0, MenuSize.Percent(0)), new(1, MenuSize.Percent(100))]), MinHeight: 1,
            Fill: new MenuValue<Rgba>(health, null, [new(0, new Rgba(255, 0, 0, 255)), new(1, new Rgba(0, 255, 0, 255))]));
    }

    /// <summary>
    /// A held menu (<c>CombatMenu</c>, <c>0x80087C60</c>–<c>0x80089780</c>): rows 3 apart in a list as tall as they are, up to 95, in the middle of the screen. It's 140 wide, which every name has room in, where 1.0's is 120.
    /// The skills' rows are blue, the spells' red, the potions' green and the items' spells' yellow, their text past the lute's 10 or the flask's 16 (<c>CombatMenu.MakeEntry</c>, <c>0x80088714</c>).
    /// </summary>
    public static MenuRecord HeldMenu => new(Held, MenuKind.BattleMenu, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["menu"] = new(At: Middle, Width: Px(140), Look: Panel),
        ["rows"] = new("menu", Width: MenuSize.Fill, MaxHeight: 95, Stack: MenuStack.Column, Gap: 3, Rows: new MenuRows(MenuModels.HeldRows, "row"), Scroll: new MenuScroll(8, CarriesCursor: true), Ease: MenuEase.Out),
        ["row"] = new("rows", Width: MenuSize.Fill),
        ["picture"] = new("row", Image: new MenuValue<RecordId>($"row.{MenuModels.HeldPicture}", null)),
        ["name"] = new("row", 1, X: new MenuValue<int>(MenuModels.HeldItems, null, [new(0, 15), new(1, 21)]), Y: new MenuValue<int>(MenuModels.HeldItems, null, [new(0, 0), new(1, 3)]), Look: Row,
            Text: $"{{row.{MenuModels.HeldText}}}", Ink: new MenuInk(new MenuValue<Rgba>($"row.{MenuModels.HeldKind}", null,
            [
                new("Skill", new Rgba(0, 128, 225, 225)), new("Spell", new Rgba(225, 80, 80, 225)), new("Potion", new Rgba(0, 200, 0, 225)), new("ItemSpell", new Rgba(200, 200, 0, 225)),
            ]))),
        ["above"] = Arrow(MenuImages.ScrollUp, MenuModels.Above) with { Y = -10 },
        ["below"] = Arrow(MenuImages.ScrollDown, MenuModels.Below) with { At = new Vector2(0, 1), Y = 10 },
    }, "A battle's held menu", Styles: Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "menu")));

    /// <summary>An arrow for more rows than are in sight, which comes and goes 20 of 255 a tick (<c>ScrollArrows.Create</c>, <c>0x800B1640</c>).</summary>
    private static MenuElement Arrow(RecordId image, string more) => new("menu", 1, X: -9, Image: Of(image), Glide: 13, Enter: new MenuEnter(Opacity: 0),
        Opacity: new MenuValue<float>($"{MenuModels.HeldRows}.{more}", null, [new(0, 0), new(1, 1)]));
}
