using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The model of a book's page, a sign's that's a picture or the help menu's, from its state (<see cref="BackdropPage"/>) and the look its script's backdrop has (<see cref="BackdropRecord"/>).</summary>
/// <param name="page">The page, or null for none, which shows nothing.</param>
public sealed class BackdropModel(BackdropPage? page) : IMenuModel
{
    /// <summary>No page.</summary>
    public static BackdropModel None { get; } = new(null);

    /// <summary>What a page looks like whose script names no backdrop, which validation refuses: the journal's book, as <c>Backdrop.Widgets</c> makes the page before its picture dresses it.</summary>
    private static readonly BackdropRecord Book = new(RecordId.Decimal(RecordTypes.Backdrop, 0), MenuImages.Book, new Rgba(103, 70, 60, 255), MenuPulse.ScrollFrom, MenuPulse.ScrollTo);

    /// <summary>The page it's of.</summary>
    public BackdropPage? Page { get; } = page;

    private BackdropRecord Look => Page?.Look ?? Book;

    public MenuKind Kind => MenuKind.Backdrop;

    public int Ticks => Page?.Ticks ?? 0;

    public bool Shown => Page is { Closing: false };

    public int ShownFrom => Page is { Closing: true } its ? its.ClosedFrom : 0;

    // 1.0 makes the cursor's pulse once for the whole book.
    public int StartedFrom => 0;

    public int Version => Page?.Version ?? 0;

    public object? Value(string name) => name switch
    {
        MenuModels.PageText => Page?.Shown?.Line.Text ?? "",
        MenuModels.PagePicture => Look.Picture,
        MenuModels.PageColor => Look.TextColor,
        MenuModels.PulseFrom => Look.PulseFrom,
        MenuModels.PulseTo => Look.PulseTo,
        MenuModels.PageShadow => Look.Shadow?.Color,
        MenuModels.PageShadowX => Look.Shadow?.X ?? 0,
        MenuModels.PageShadowY => Look.Shadow?.Y ?? 0,
        MenuModels.PageNarrow => Look.Narrow,
        MenuModels.PageHelp => Page?.IsHelp ?? false,
        _ => throw new ArgumentException($"A book has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Choices ? Page?.Shown?.Choices.Count ?? 0 : throw new ArgumentException($"A book has no list called {list}.", nameof(list));

    public int Cursor(string list) => Page?.Highlight ?? 0;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Choices, MenuModels.ChoiceText) => Page!.Shown!.Choices[row].Text,
        (MenuModels.Choices, MenuModels.ChoiceNumber) => row + 1,
        _ => throw new ArgumentException($"A book has no {name} in {list}.", nameof(name)),
    };
}
