namespace HBHT.Core.Ui;

/// <summary>
/// What the pointer is on, as a view says it to the game (<see cref="GameSession.Point"/>, docs/systems/ui.md#input): a part of a menu and
/// a number in it, never where on the screen, so a tape of the pointer plays the same whatever drew the menu. A tape keeps each by
/// its name (<see cref="Recording.TapeEventKind.Point"/>), so a name here is never changed.
/// </summary>
public enum Pointed
{
    /// <summary>A choice in a conversation's or a cut-scene's box.</summary>
    Box,

    /// <summary>A choice of the question in trek's popup.</summary>
    Popup,

    /// <summary>A choice on a backdrop's page.</summary>
    Backdrop,

    /// <summary>A row of a battle's held menu.</summary>
    BattleMenu,

    /// <summary>
    /// The wheel over a battle's held menu, by rows, on a tape from before the view kept how far the list is scrolled. The view now says
    /// only the row the cursor is left on (<see cref="BattleMenu"/>), and a replay works that out for an older tape's
    /// (<see cref="Headless.HeadlessHost.ReplayTape"/>).
    /// </summary>
    BattleScroll,

    /// <summary>A choice of the question up over a menu.</summary>
    Choice,

    /// <summary>A row of the list the menu showing works in: a tab's, a trainer's, a crafting popup's, the options', a save's actions, or Camp and Journal.</summary>
    Row,

    /// <summary>The wheel over that list, by rows. The cursor stays on its row.</summary>
    Scroll,

    /// <summary>A row of the loot's or the shop's list, which the window then works in.</summary>
    Pile,

    /// <summary>The wheel over the loot's or the shop's list, by rows.</summary>
    PileScroll,

    /// <summary>A row of the party's list beside the loot or the shop, which the window then works in.</summary>
    Carried,

    /// <summary>The wheel over the party's list beside the loot or the shop, by rows.</summary>
    CarriedScroll,

    /// <summary>A key of the name entry.</summary>
    Key,

    /// <summary>A save to show on the save or load screen, by its slot.</summary>
    Save,

    /// <summary>The first line in view of an options page, which holds there until the stick or a key moves the cursor.</summary>
    View,

    /// <summary>A place along the bar of the volume the cursor is on, as the volume it stands for.</summary>
    Volume,

    /// <summary>A row of a list of a mod's own menu's, whose name goes with it.</summary>
    Custom,
}
