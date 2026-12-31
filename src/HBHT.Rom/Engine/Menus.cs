using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>
/// The game's own menus as records (docs/systems/menus.md). 1.0 has their layouts only as immediates in the code that builds their widgets, so these are facts, each with where
/// it's from.
/// </summary>
public static class Menus
{
    /// <summary>The conversation box (<c>Dialogue.CreateWidgets</c>, <c>0x80046920</c>, and <c>Dialogue.Layout</c>, <c>0x80046B08</c>).</summary>
    public static readonly RecordId Conversation = RecordId.Named(RecordTypes.Menu, "conversation");

    /// <summary>Trek's HUD (<c>draw_hud_elements</c>, <c>0x80020bd4</c>).</summary>
    public static readonly RecordId TrekHud = RecordId.Named(RecordTypes.Menu, "trek_hud");

    /// <summary>A popup's (<c>TextPopup.New</c>, <c>0x80044C80</c>, <c>TrapMenu.Damage</c>, <c>0x80056430</c>, and <c>ChoicePopup.Create</c>, <c>0x800457F4</c>).</summary>
    public static readonly RecordId Popup = RecordId.Named(RecordTypes.Menu, "popup");

    /// <summary>The Theatre's (<c>Theatre.Build</c>, <c>0x80044444</c>).</summary>
    public static readonly RecordId Theatre = RecordId.Named(RecordTypes.Menu, "theatre");

    private static readonly RecordId Film = Look("theatre_film");

    private static readonly RecordId Ring = Look("hud_ring"), Moon = Look("hud_moon"), Sun = Look("hud_sun"), Letter = Look("hud_letter"), Member = Look("hud_portrait"), Minimap = Look("hud_minimap");

    private static readonly RecordId Line = Look("conversation_line"), Choice = Look("conversation_choice");

    internal static readonly RecordId Box = Look("conversation_box"), Portrait = Look("conversation_portrait");

    private static readonly RecordId Panel = Look("popup_box"), Message = Look("popup_message"), Damage = Look("popup_damage"), Question = Look("popup_question"), Answer = Look("popup_answer"), Asked = Look("popup_asked"), Option = Look("popup_option"),
        SaveOption = Look("popup_save_option");

    // Before what's made with it.
    private static readonly Vector2 Bottom = new(0.5f, 1);

    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    /// <summary>The menu used for each kind, which the game record names.</summary>
    public static IReadOnlyDictionary<MenuKind, RecordId> Used { get; } = new Dictionary<MenuKind, RecordId>
    {
        [MenuKind.Conversation] = Conversation, [MenuKind.TrekHud] = TrekHud, [MenuKind.Popup] = Popup, [MenuKind.Theatre] = Theatre, [MenuKind.Pause] = PauseMenus.Pause,
        [MenuKind.World] = WorldMenus.World, [MenuKind.Journal] = WorldMenus.Journal, [MenuKind.Backdrop] = WorldMenus.Backdrop,
        [MenuKind.Battle] = BattleMenus.Battle, [MenuKind.BattleMenu] = BattleMenus.Held,
        [MenuKind.System] = SystemMenus.System, [MenuKind.Options] = SystemMenus.Options, [MenuKind.Saves] = SystemMenus.Saves, [MenuKind.Naming] = SystemMenus.Naming, [MenuKind.Title] = SystemMenus.Title,
        [MenuKind.ShortPause] = SystemMenus.ShortPause,
    }.Concat(PartyMenus.Used).ToDictionary();

    /// <summary>
    /// The styles the player picks among: the original's screen, and two on which its art, drawn for a small television, is smaller (docs/systems/menus.md#styles).
    /// </summary>
    public static IReadOnlyList<MenuStyleRecord> Styles { get; } =
    [
        new(RecordId.Named(RecordTypes.MenuStyle, "original"), "Original", 240, 1),
        new(RecordId.Named(RecordTypes.MenuStyle, "smaller"), "Smaller", 360, 2),
        new(RecordId.Named(RecordTypes.MenuStyle, "smallest"), "Smallest", 480, 3),
    ];

    /// <summary>
    /// The conversation's looks: its box is the popups' black, floating with its feather where 1.0's overscan bars were (the user's choice), 10 above it as 1.0's gradient is; the
    /// line is (200, 200, 200) and the choices tan (<c>COLOR_TAN</c>), the cursor's pulsing toward (50, 45, 25, 63) and back in 92 ticks, as long as 1.0's takes, which goes by 24ths of the way, one each of its frames of 2 ticks, and turns back a step short
    /// (<c>WidgetScrollMenu.Step</c>, <c>0x800b01c0</c>); and the portrait's border is a picture (<c>BORG8_PortraitHighlight</c>).
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> Looks { get; } =
    [
        new(Box, "The conversation's box", Box: BoxStyle.Popup with { Feather = new BoxSides(16, 10, 16, 12) }),
        new(Line, "What's said in a conversation", Color: new Rgba(200, 200, 200, 255)),
        new(Choice, "A conversation's choices", Color: new Rgba(200, 180, 100, 255), Chosen: new MenuChosen(Pulse: new ColorPulse(new Rgba(50, 45, 25, 63), 92))),
        new(Portrait, "A conversation's portrait frame", Slices: new NineSlice(MenuImages.PortraitBorder)),
        .. HudLooks,
        .. PopupLooks,
        new(Film, "The Theatre's titles", Color: new Rgba(103, 70, 60, 255), Chosen: new MenuChosen(new Rgba(103, 64, 64, 255), new ColorPulse(new Rgba(197, 174, 176, 255), 28))),
        .. PauseMenus.Looks,
        .. SystemMenus.Looks,
        .. PartyMenus.Looks,
        .. BattleMenus.Looks,
        .. WorldMenus.Looks,
        .. WorldMenus.OtherLooks,
    ];

    /// <summary>
    /// The popups' looks: their feathered black box (<c>WidgetChoiceDia::SetImages</c>), a message in off-white (<c>COLOR_OFFWHITE</c>), what a trap did in white, and its question and answers in pale green
    /// (<c>TrapMenu::InitMenu</c>), the cursor's from grey toward white and back in 76 ticks, as long as 1.0's takes, which goes by 20ths of the way, one each of its frames of 2 ticks, and turns back a step short
    /// (<c>WidgetScrollMenu.Step</c>, <c>0x800b01c0</c>). In the pause menu a question is white over tan answers (<c>COLOR_TAN</c>, <c>WidgetBarter::BFunc</c>), but the save screens', which is off-white over off-white, and
    /// the cursor's goes twice as fast, a step each of its frames of a tick.
    /// </summary>
    private static IReadOnlyList<MenuLookRecord> PopupLooks =>
    [
        new(Panel, "A popup's box", Box: BoxStyle.Popup),
        new(Message, "A popup's message", Color: new Rgba(225, 225, 225, 255)),
        new(Damage, "What a trap did, in a popup", Color: White),
        new(Question, "A popup's question", Color: new Rgba(225, 255, 225, 255)),
        new(Answer, "The answers to a popup's question", Color: new Rgba(225, 255, 225, 255), Chosen: new MenuChosen(new Rgba(100, 100, 100, 100), new ColorPulse(White, 76))),
        new(Asked, "A question in the pause menu, and what must be taken", Color: White),
        new(Option, "The answers to a question in the pause menu", Color: new Rgba(200, 180, 100, 255), Chosen: InMenus),
        new(SaveOption, "The answers to the save and load screens' question", Color: new Rgba(225, 225, 225, 255), Chosen: InMenus),
    ];

    /// <summary>The trek HUD's looks, which are all what its pictures are multiplied by. The sun's and the rays' own colour goes by the hour, so theirs is plain.</summary>
    private static IReadOnlyList<MenuLookRecord> HudLooks =>
    [
        new(Ring, "The ring of the sundial and the compass", Picture: new PictureStyle(Tint: White with { A = 80 })),
        new(Moon, "The moon on the sundial", Picture: new PictureStyle(Tint: new Rgba(160, 160, 220, 160))),
        new(Sun, "The sun and the rays on the sundial", Picture: new PictureStyle(Tint: White)),
        new(Letter, "The compass's letters", Picture: new PictureStyle(Tint: new Rgba(160, 160, 220, 255))),
        new(Member, "The party's portraits and their frames", Picture: new PictureStyle(Tint: White with { A = 128 })),
        new(Minimap, "The minimap's box and its dark edges", Picture: new PictureStyle(Tint: new Rgba(0, 0, 0, 255))),
    ];

    /// <summary>One of 1.0's pulses, which goes toward a colour by whole parts of a step, so it turns back a little short of it (<c>WidgetScrollMenu.Step</c>).</summary>
    /// <param name="steps">How many steps it would take to be there.</param>
    /// <param name="turn">The step it turns back at.</param>
    /// <param name="stepsATick">How many it goes in one of its frames, which the port has a tick for.</param>
    internal static ColorPulse Reaching(Rgba from, Rgba to, int steps, int turn, int stepsATick = 1)
    {
        return new(new Rgba(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B), Part(from.A, to.A)), 2 * turn / stepsATick);

        byte Part(byte a, byte b) => (byte)(a + (b - a) / steps * turn);
    }

    private static MenuChosen InMenus => new(new Rgba(100, 100, 100, 100), new ColorPulse(White, 38));

    private static Rgba White => new(255, 255, 255, 255);

    /// <summary>
    /// Trek's HUD, in the corners of whatever the screen is: the sundial (<c>Sundial::Draw</c>, <c>0x800248a4</c>), the party's portraits (<c>Portraits::Draw</c>, <c>0x8002583c</c>), and the minimap
    /// (<c>MiniMap::Render</c>), or else the compass (<c>Compass::Draw</c>, <c>0x800240b8</c>) under an open sky.
    /// </summary>
    /// <remarks>
    /// The sun goes round 25 from the middle twice a day, a glow by day and a dot by night, and it and the rays are peach by day and blue by night, going from one to the other from 5 to 7 and from 21 to
    /// 23. The compass's letters are brightest at the top and dimmest at the foot. The portraits come up from under the screen, and the minimap grows, in 28 ticks: 14 of 1.0's frames.
    /// </remarks>
    public static MenuRecord TrekHudMenu { get; } = new(TrekHud, MenuKind.TrekHud, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["hud"] = new(Width: MenuSize.Fill, Height: MenuSize.Fill),
        ["sundial"] = new("hud", At: new Vector2(0, 1), X: 19, Y: -11, Look: Ring, Image: Of(MenuImages.SundialRing)),
        ["moon"] = new("sundial", At: Middle, Look: Moon, Image: new MenuValue<RecordId>(MenuModels.MoonPicture, null), Visible: new MenuGate(MenuModels.Sky)),
        ["rays"] = new("sundial", 1, At: Middle, Look: Sun, Image: Of(MenuImages.SundialRays), Tint: ByHour(80, 80)),
        ["sun"] = Orbiting("sundial", 2, MenuImages.SunGlow, MenuModels.Hour, new(0, 0), new(24, 720)) with { Look = Sun, Tint = ByHour(0, 160), Visible = new MenuGate(MenuModels.Sky) },
        ["sun_by_night"] = Orbiting("sundial", 3, MenuImages.SunDot, MenuModels.Hour, new(0, 0), new(24, 720)) with { Look = Sun, Tint = ByHour(160, 0), Visible = new MenuGate(MenuModels.Sky) },
        ["party"] = new("hud", 1, At: Bottom, Y: Raised<int>(42, -14), Glide: Slide, Stack: MenuStack.Row, Rows: new MenuRows(MenuModels.Party, "member")),
        // 38 from one to the next, over whose edge its frame goes. A place with no one in it keeps its frame.
        ["frame"] = new("party", Margin: new MenuSides(Right: -4), Look: Member, Image: Of(MenuImages.PortraitBorder), Scale: 0.8f),
        ["portrait"] = new("frame", X: 6, Y: 6, Width: MenuSize.Pixels(30), Height: MenuSize.Pixels(30), Look: Member,
            Image: new MenuValue<RecordId>($"member.{MenuModels.MemberPortrait}", null)),
        ["no_minimap"] = new("hud", 2, Width: MenuSize.Fill, Height: MenuSize.Fill, Visible: new MenuGate(MenuModels.Minimap, Inverted: true)),
        ["compass"] = new("no_minimap", At: new Vector2(1, 1), X: -19, Y: -11, Look: Ring, Image: Of(MenuImages.SundialRing), Visible: new MenuGate(MenuModels.Outdoors)),
        ["north"] = LetterAt(0, MenuImages.CompassNorth, MenuModels.HeadingNorth, 0),
        ["south"] = LetterAt(1, MenuImages.CompassSouth, MenuModels.HeadingSouth, 180),
        ["west"] = LetterAt(2, MenuImages.CompassWest, MenuModels.HeadingWest, 270),
        ["east"] = LetterAt(3, MenuImages.CompassEast, MenuModels.HeadingEast, 90),
        ["minimap"] = new("hud", 3, At: new Vector2(1, 1), X: Raised<int>(-15, -7), Y: Raised<int>(-9, -52), Width: Raised(MenuSize.Pixels(76), MenuSize.Pixels(152)),
            Height: Raised(MenuSize.Pixels(76), MenuSize.Pixels(152)), Glide: Slide, Look: Minimap, Image: Of(MenuImages.MinimapBox), Visible: new MenuGate(MenuModels.Minimap)),
        ["plan"] = new("minimap", X: Raised<int>(8, 16), Y: Raised<int>(8, 16), Width: Plan, Height: Plan, Glide: Slide, Map: new MenuMap(new MenuValue<bool>(MenuModels.Raised, null))),
        ["plan_edges"] = new("plan", Width: Plan, Height: Plan, Glide: Slide, Look: Minimap, Image: Of(MenuImages.MinimapVignette)),
    }, "The trek HUD", Styles: Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "hud")));

    /// <summary>How long the portraits and the minimap take to come and go.</summary>
    private const int Slide = 28;

    private static Vector2 Middle => new(0.5f, 0.5f);

    /// <summary>The room for the plan of the minimap, in its box: a pixel more each way than 1.0's rectangle says, whose last row and column are in it.</summary>
    private static MenuValue<MenuSize> Plan => Raised(MenuSize.Pixels(61), MenuSize.Pixels(121));

    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);

    /// <summary>One thing with the portraits down, and another with them up.</summary>
    private static MenuValue<T> Raised<T>(T down, T up) where T : struct => new(MenuModels.Raised, null, [new(0, down), new(1, up)]);

    /// <summary>The sun's colour by the hour, so solid by night and by day.</summary>
    private static MenuValue<Rgba> ByHour(byte night, byte day)
    {
        var (blue, peach) = (new Rgba(120, 100, 190, night), new Rgba(255, 190, 150, day));
        return new(MenuModels.Hour, null, [new(5, blue), new(7, peach), new(21, peach), new(23, blue)]);
    }

    /// <summary>A picture that goes round 25 from the middle of what it's in, by a value.</summary>
    private static MenuElement Orbiting(string parent, int order, RecordId image, string by, MenuStop<float> from, MenuStop<float> to) =>
        new(parent, order, At: Middle, Orbit: new MenuOrbit(new MenuValue<float>(by, null, [from, to]), 25), Image: Of(image));

    /// <summary>A letter of the compass, which is as far round it from the top as its way is from the way that the camera looks.</summary>
    /// <param name="bearing">Its way, in degrees clockwise from north.</param>
    private static MenuElement LetterAt(int order, RecordId image, string toward, int bearing) => Orbiting("compass", order, image, MenuModels.Heading, new(0, bearing), new(360, bearing - 360)) with
    {
        Look = Letter, Tint = new MenuValue<Rgba>(toward, null, [new(-1, White with { A = 65 }), new(1, White)]),
    };

    /// <summary>
    /// A popup, in the middle of the screen: a message with its text 4 inside a box that's 5 taller than it (<c>TextBox_Centered</c>); what a trap did in one 16 wider, and as tall as its lines are 2 apart
    /// from one another more than they're drawn (<c>TrapMenu::TakeDamage</c>); and a question 10 above its answers in a box as wide as it can be (<c>WidgetChoiceDia::Update</c>).
    /// </summary>
    /// <remarks>
    /// 1.0 has a message's middle 4 left of its box's, and a question's box an odd number tall half a pixel lower rather than higher. It's as solid as it gets in 4 ticks and gone in 4, which is when the game
    /// has it take presses and drops it (<c>TrekPopup</c>).
    /// </remarks>
    public static MenuRecord PopupMenu { get; } = new(Popup, MenuKind.Popup, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["popup"] = new(Width: MenuSize.Fill, Height: MenuSize.Fill),
        ["notice"] = new("popup", Width: MenuSize.Fill, Height: MenuSize.Fill, Visible: new MenuGate(MenuModels.Choices, Inverted: true)),
        ["message"] = new("notice", At: Middle, X: 4, Padding: new MenuSides(4, 4, 4, 1), Look: Panel, Visible: About(PopupAbout.Anything)),
        ["message_text"] = new("message", MaxWidth: new MenuValue<int>(MenuModels.PopupRoom, null), Look: Message, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["damage"] = new("notice", 1, At: Middle, X: 4, Stack: MenuStack.Column, Padding: new MenuSides(4, 4, 20), Look: Panel, Visible: About(PopupAbout.Trap)),
        ["damage_text"] = new("damage", Margin: new MenuSides(Bottom: -4), Look: Damage, Text: $"{{{MenuModels.PopupText}}}"),
        ["damage_room"] = new("damage", 1, Height: new MenuValue<MenuSize>(MenuModels.PopupLines, null, [new(0, MenuSize.Pixels(0)), new(100, MenuSize.Pixels(200))])),
        // 16 wider and 5 taller than its text comes to in its room, which only gives the box its size, as the text itself wraps in all of that.
        ["made"] = new("notice", 2, At: Middle, X: 4, Padding: new MenuSides(4, 4, 4, 6), Look: Panel, Visible: About(PopupAbout.Making)),
        ["made_size"] = new("made", MaxWidth: new MenuValue<int>(MenuModels.PopupRoom, null), Margin: new MenuSides(Right: 16), Opacity: 0, Look: Message, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["made_text"] = new("made", 1, MaxWidth: 166, Look: Message, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["must_take"] = new("notice", 3, At: Middle, X: 4, Width: MenuSize.Pixels(163), Height: MenuSize.Pixels(40), Padding: new MenuSides(4, 4, 4), Look: Panel, Visible: About(PopupAbout.MustTake)),
        ["must_take_text"] = new("must_take", Width: MenuSize.Fill, Look: Asked, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["asking"] = new("popup", 1, Width: MenuSize.Fill, Height: MenuSize.Fill, Visible: new MenuGate(MenuModels.Choices)),
        ["question"] = new("asking", 1, At: Middle, Width: new MenuValue<MenuSize>(MenuModels.PopupRoom, null), Stack: MenuStack.Column, Gap: 10, Margin: new MenuSides(Top: 1), Look: Panel,
            Visible: About(PopupAbout.Anything)),
        ["question_text"] = new("question", Width: MenuSize.Fill, Look: Question, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["answers"] = new("question", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "answer")),
        ["answer"] = new("answers", Width: MenuSize.Fill, Margin: new MenuSides(Left: -1, Right: -1), Look: Answer, Text: $"{{answer.{MenuModels.ChoiceText}}}", Wrap: true),
        // The pause menu's questions: a warning is 8 over its answers, and the others are right on theirs.
        ["ask"] = new("asking", 2, At: Middle, Width: new MenuValue<MenuSize>(MenuModels.PopupRoom, null), Stack: MenuStack.Column, Margin: new MenuSides(Top: 1), Look: Panel,
            Visible: About(PopupAbout.Question, PopupAbout.Warning)),
        ["ask_text"] = new("ask", Width: MenuSize.Fill, Look: Asked, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["ask_gap"] = new("ask", 1, Height: MenuSize.Pixels(8), Visible: About(PopupAbout.Warning)),
        ["options"] = new("ask", 2, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "answer")),
        ["option"] = new("options", Width: MenuSize.Fill, Margin: new MenuSides(Left: -1, Right: -1), Look: Option, Text: $"{{answer.{MenuModels.ChoiceText}}}", Wrap: true),
        ["save"] = new("asking", 3, At: Middle, Width: new MenuValue<MenuSize>(MenuModels.PopupRoom, null), Stack: MenuStack.Column, Margin: new MenuSides(Top: 1), Look: Panel, Visible: About(PopupAbout.Save)),
        ["save_text"] = new("save", Width: MenuSize.Fill, Look: Message, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["save_options"] = new("save", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "answer")),
        ["save_option"] = new("save_options", Width: MenuSize.Fill, Margin: new MenuSides(Left: -1, Right: -1), Look: SaveOption, Text: $"{{answer.{MenuModels.ChoiceText}}}", Wrap: true),
        // How many to sell or drop: 4 beyond its text above and below.
        ["amount"] = new("asking", 4, At: Middle, Width: new MenuValue<MenuSize>(MenuModels.PopupRoom, null), Stack: MenuStack.Column, Gap: 8, Padding: new MenuSides(Top: 4, Bottom: 4), Look: Panel,
            Visible: About(PopupAbout.Amount)),
        ["amount_text"] = new("amount", Width: MenuSize.Fill, Look: Asked, Text: $"{{{MenuModels.PopupText}}}", Wrap: true),
        ["amounts"] = new("amount", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "answer")),
        ["amount_option"] = new("amounts", Width: MenuSize.Fill, Look: Option, Text: $"{{answer.{MenuModels.ChoiceText}}}", Wrap: true),
    }, "A popup", FadeIn: 4, FadeOut: 4, Styles: Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "popup")));

    private static MenuGate About(params PopupAbout[] about) => new(MenuModels.PopupSubject, Is: [.. about.Select(a => a.ToString())]);

    /// <summary>
    /// The Theatre's page of the System tab, in the original's 320 × 240 frame in the middle of the screen: its title's picture at y 50, and its rows 16 apart from y 90, each centred on x 160 with the space the DB ends it with.
    /// 1.0's four are all there is room for besides three more, so any after those scroll, with the arrows of the pause menu's lists to say so: the port's, as only a mod has so many.
    /// </summary>
    public static MenuRecord TheatreMenu { get; } = new(Theatre, MenuKind.Theatre, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["page"] = new(At: Middle, Width: MenuSize.Pixels(320), Height: MenuSize.Pixels(240)),
        ["title"] = new("page", X: 1, Y: 50, At: new Vector2(0.5f, 0), Image: Of(MenuImages.TheatreTitle)),
        ["films"] = new("page", 1, X: 90, Y: 90, Width: MenuSize.Pixels(141), MaxHeight: 107, Stack: MenuStack.Column, Gap: 5, Rows: new MenuRows(MenuModels.Films, "film"),
            Scroll: new MenuScroll(8, Step: 16), Ease: MenuEase.Out),
        ["film"] = new("films", At: new Vector2(0.5f, 0), Look: Film, Text: $"{{film.{MenuModels.FilmText}}}", Ellipsis: true),
        ["above"] = new("page", 2, X: 238, Y: 91, Image: Of(MenuImages.SliderRight), Turn: -90, Tint: new Rgba(103, 70, 60, 255), Visible: new MenuGate($"{MenuModels.Films}.{MenuModels.Above}")),
        ["below"] = new("page", 3, At: new Vector2(0, 1), X: 238, Y: -46, Image: Of(MenuImages.SliderRight), Turn: 90, Tint: new Rgba(103, 70, 60, 255), Visible: new MenuGate($"{MenuModels.Films}.{MenuModels.Below}")),
    }, "The Theatre", FadeIn: 4.25f, FadeOut: 4.25f, Styles: Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "page")));

    /// <summary>
    /// The conversation box, in 1.0's 320 × 240 frame at the bottom of the screen: the band from 16 to 304 and down to 228, where the overscan bars cut it; the portrait's border at
    /// x 20 with the portrait 6 inside it; the line from 78 to 294, 4 below the box's top and ending 2 above what's under it; and the choices from 88, 4 apart, ending at 228. The box
    /// is never less than 48 tall. It fades as the menus' widgets do, 60 of 255 a tick, which 1.0's doesn't (the user's choice).
    /// </summary>
    /// <remarks>
    /// With the choices up alone, 1.0 leaves the portrait where the line put it, whatever size the box is by then (<c>Dialogue.Layout</c> doesn't move it on that path). Every line
    /// of the game's that shows so is short enough to sit in the least of the box, so that's at the box's foot, where <c>chooser</c> is.
    /// </remarks>
    public static MenuRecord ConversationMenu { get; } = new(Conversation, MenuKind.Conversation, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["box"] = new(At: Bottom, Y: -12, Width: MenuSize.Pixels(288), Look: Box),
        ["portrait"] = Face("box", 0) with { Visible = new MenuGate(MenuModels.Speaking) },
        ["words"] = new("box", 1, X: 62, Width: MenuSize.Pixels(216), MinHeight: 48, MaxHeight: 228, Stack: MenuStack.Column, Gap: 4, Align: new Vector2(0, 1)),
        // 4 below what's over it, with its last pixels, which no letter has, over 2 of what's under it.
        ["line"] = new("words", Width: MenuSize.Fill, Height: MenuSize.Fill, Margin: new MenuSides(Top: 4, Bottom: -2), Look: Line, Text: $"{{{MenuModels.Line}}}", Wrap: true,
            Visible: new MenuGate(MenuModels.Speaking)),
        ["choices"] = new("words", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Gap: 4, Margin: new MenuSides(Left: 10), Rows: new MenuRows(MenuModels.Choices, "choice"),
            Visible: new MenuGate(MenuModels.Choices)),
        ["choice"] = new("choices", Width: MenuSize.Fill, Look: Choice, Text: $"{{choice.{MenuModels.ChoiceText}}}", Wrap: true),
        ["chooser"] = Face("box", 2) with { At = new Vector2(0, 1), Visible = new MenuGate(MenuModels.Speaking, Inverted: true) },
    }, "The conversation box", FadeIn: 4.25f, FadeOut: 4.25f, Styles: Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "box")));

    /// <summary>Whoever is shown, or with no portrait of their own, <c>BORG8_PortraitNPCMale1</c>. The border hangs 4 below the box.</summary>
    private static MenuElement Face(string parent, int order) => new(parent, order, X: 4, Padding: new MenuSides(6, 6, 6, 6), Margin: new MenuSides(Bottom: -4), Look: Portrait,
        Image: new MenuValue<RecordId>(MenuModels.SpeakerPortrait, MenuImages.NoPortrait));
}
