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

    private static readonly RecordId Box = Style("conversation_box"), Line = Style("conversation_line"), Choice = Style("conversation_choice"), Portrait = Style("conversation_portrait");

    // Before what's made with it.
    private static readonly Vector2 Bottom = new(0.5f, 1);

    private static RecordId Style(string name) => RecordId.Named(RecordTypes.MenuStyle, name);

    /// <summary>The menu used for each kind, which the game record names.</summary>
    public static IReadOnlyDictionary<MenuKind, RecordId> Used { get; } = new Dictionary<MenuKind, RecordId> { [MenuKind.Conversation] = Conversation };

    /// <summary>
    /// The conversation's styles: its box is the popups' black, floating with its feather where 1.0's overscan bars were (the user's choice), 10 above it as 1.0's gradient is; the
    /// line is (200, 200, 200) and the choices tan (<c>COLOR_TAN</c>), the cursor's pulsing toward (50, 45, 25, 63) over 24 of 1.0's frames, each 2 ticks (<c>WidgetScrollMenu.Step</c>,
    /// <c>0x800b01c0</c>); and the portrait's border is a picture (<c>BORG8_PortraitHighlight</c>).
    /// </summary>
    public static IReadOnlyList<MenuStyleRecord> Styles { get; } =
    [
        new(Box, "The conversation's box", Box: BoxStyle.Popup with { Feather = new BoxSides(16, 10, 16, 12) }),
        new(Line, "What's said in a conversation", Color: new Rgba(200, 200, 200, 255)),
        new(Choice, "A conversation's choices", Color: new Rgba(200, 180, 100, 255), Chosen: new MenuChosen(Pulse: new ColorPulse(new Rgba(50, 45, 25, 63), Steps: 24, StepTicks: 2))),
        new(Portrait, "A conversation's portrait frame", Slices: new NineSlice(MenuImages.PortraitBorder)),
    ];

    /// <summary>
    /// The conversation box, in 1.0's 320 × 240 frame at the bottom of the screen: the band from 16 to 304 and down to 228, where the overscan bars cut it; the portrait's border at
    /// x 20 with the portrait 6 inside it; the line from 78 to 294, 4 below the box's top and ending 2 above what's under it; and the choices from 88, 4 apart, ending at 228. The box
    /// is never less than 48 tall. It fades as the menus' widgets do, 60 of 255 a tick, which 1.0's doesn't (the user's choice).
    /// </summary>
    /// <remarks>
    /// With the choices up alone, 1.0 leaves the portrait where the line put it, whatever size the box is by then (<c>Dialogue.Layout</c> doesn't move it on that path), so <c>said</c>
    /// is the line, laid out and not drawn, to hold its place for <c>asker</c>.
    /// </remarks>
    public static MenuRecord ConversationMenu { get; } = new(Conversation, MenuKind.Conversation, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["box"] = new(At: Bottom, Y: -12, Width: MenuSize.Pixels(288), Style: Box),
        ["portrait"] = Face("box", 0) with { Visible = new MenuGate(MenuModels.Speaking) },
        ["words"] = new("box", 1, X: 62, Width: MenuSize.Pixels(216), MinHeight: 48, MaxHeight: 228, Stack: MenuStack.Column, Gap: 4, Align: new Vector2(0, 1)),
        ["line"] = Said("words") with { Width = MenuSize.Fill, Height = MenuSize.Fill, Visible = new MenuGate(MenuModels.Speaking) },
        ["choices"] = new("words", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Gap: 4, Margin: new MenuSides(Left: 10), Rows: new MenuRows(MenuModels.Choices, "choice"),
            Visible: new MenuGate(MenuModels.Choices)),
        ["choice"] = new("choices", Width: MenuSize.Fill, Style: Choice, Text: $"{{choice.{MenuModels.ChoiceText}}}", Wrap: true),
        ["waiting"] = new(Order: 1, At: Bottom, Y: -12, Width: MenuSize.Pixels(288), MinHeight: 48, MaxHeight: 228, Visible: new MenuGate(MenuModels.Speaking, Inverted: true)),
        ["said"] = Said("waiting") with { Width = MenuSize.Pixels(216), Opacity = 0 },
        ["asker"] = Face("waiting", 1),
    }, "The conversation box", FadeIn: 4.25f, FadeOut: 4.25f);

    /// <summary>The line, 4 below what's over it, with its last pixels, which no letter has, over 2 of what's under it.</summary>
    private static MenuElement Said(string parent) => new(parent, Margin: new MenuSides(Top: 4, Bottom: -2), Style: Line, Text: $"{{{MenuModels.Line}}}", Wrap: true);

    /// <summary>Whoever is shown, or with no portrait of their own, <c>BORG8_PortraitNPCMale1</c>. The border hangs 4 below the box.</summary>
    private static MenuElement Face(string parent, int order) => new(parent, order, X: 4, Padding: new MenuSides(6, 6, 6, 6), Margin: new MenuSides(Bottom: -4), Style: Portrait,
        Image: new MenuValue<RecordId>(MenuModels.SpeakerPortrait, MenuImages.NoPortrait));
}
