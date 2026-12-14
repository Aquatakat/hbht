using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>
/// How a backdrop's page is dressed by its picture number (the script's <c>libraryType</c>): the picture, the text's colour and
/// shadow, the cursor's pulse and the narrowed text (docs/systems/ui.md#books-and-the-help-menu). 1.0 has them only as immediates:
/// <c>Backdrop.Widgets</c> (<c>0x80046db8</c>) makes the book's page, and <c>Backdrop.Page</c> (<c>0x80047930</c>) switches on the
/// number to dress it (its jump table at <c>0x800d1180</c>, cases 0–12), so these are facts with each case's address.
/// </summary>
public static class Backdrops
{
    /// <summary>
    /// The numbers with a record: each case of <c>Backdrop.Page</c>'s switch, 0–12, and the help menu's 14, which falls to its
    /// default. No script of 1.0's names 9 or 13 and up but help's 14.
    /// </summary>
    public static IReadOnlyList<int> Numbers { get; } = [.. Enumerable.Range(0, 13), HelpNumber];

    /// <summary>The help menu's picture number, as every script that isn't a backdrop has.</summary>
    public const int HelpNumber = 14;

    /// <summary>The journal's book (<c>0x0182</c>), the page's picture by default.</summary>
    private const int Book = 0x0182;

    private static readonly Rgba Black = new(0, 0, 0, 255);

    /// <summary>
    /// The book's page, as <c>Backdrop.Widgets</c> makes it: the text in (103, 70, 60) (<c>0x80046e40</c>), the cursor's choice pulsing
    /// between the scroll menu's own colours, no shadow.
    /// </summary>
    private static BackdropRecord Default(int number) => new(Id(number), Image(Book), new Rgba(103, 70, 60, 255),
        new Rgba(100, 100, 100, 100), new Rgba(255, 255, 255, 255));

    /// <summary>Picture <paramref name="number"/>'s record.</summary>
    public static BackdropRecord For(int number) => number switch
    {
        // 0x80047978: the leaf book, its text and the choices' (54, 64, 0), the pulse from black (0x80047b4c).
        1 => Default(number) with { Picture = Image(0x3606), TextColor = new Rgba(54, 64, 0, 255), PulseFrom = Black, PulseTo = new Rgba(189, 99, 205, 255) },
        // 0x80047a00: the white book.
        2 => Default(number) with { Picture = Image(0x3603), TextColor = new Rgba(0, 41, 68, 255), PulseFrom = Black, PulseTo = new Rgba(173, 162, 51, 255) },
        // 0x80047a88: the torn parchment, otherwise the book's page.
        3 => Default(number) with { Picture = Image(0x3605) },
        // 0x80047a90: the rolled scroll; Backdrop.Widgets narrows the text by 16 for 4 alone (0x80046ea0).
        4 => Default(number) with { Picture = Image(0x3608), Narrow = true },
        // 0x80047d40: the same scroll at the full width.
        9 => Default(number) with { Picture = Image(0x3608) },
        // 0x80047b78: the engraved stone, its text drawn as shadow text with a shadow at (1, −1).
        10 => Default(number) with
        {
            Picture = Image(0x3602), TextColor = new Rgba(30, 26, 0, 255), PulseFrom = new Rgba(14, 0, 61, 255), PulseTo = new Rgba(254, 254, 222, 255),
            Shadow = new TextShadow(new Rgba(217, 209, 204, 177), 1, -1),
        },
        // 0x80047c5c: the blue stone.
        11 => Default(number) with
        {
            Picture = Image(0x3607), TextColor = new Rgba(0, 0, 0, 255), PulseFrom = new Rgba(133, 13, 13, 255), PulseTo = new Rgba(226, 144, 63, 255),
            Shadow = new TextShadow(new Rgba(230, 225, 221, 177), 1, 1),
        },
        // 0x80047a98: the gold plaque.
        12 => Default(number) with
        {
            Picture = Image(0x3604), TextColor = new Rgba(65, 27, 0, 255), PulseFrom = Black, PulseTo = new Rgba(220, 128, 30, 255),
            Shadow = new TextShadow(new Rgba(255, 242, 166, 204), 1, 1),
        },
        // 0, 5–8 (0x80047d48) and 13 up, the default (0x80047d6c): the book.
        _ => Default(number),
    };

    /// <summary>Every picture's record, by <see cref="Numbers"/>.</summary>
    public static List<BackdropRecord> All() => [.. Numbers.Select(For)];

    /// <summary>A picture number's record ID.</summary>
    public static RecordId Id(int number) => RecordId.Decimal(RecordTypes.Backdrop, number);

    private static RecordId Image(int borg) => RecordId.Hex(RecordTypes.Image, borg);
}
