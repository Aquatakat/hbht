using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws the pause menu's Party tab (<see cref="PartyMenu"/>) on a <see cref="UiScreen"/>'s canvas, as the
/// original lays it out, in its 320 × 240 frame at the screen's centre, on the tab's image, <c>0x00D9</c>. It draws its
/// <see cref="Window"/>: the tab itself, the menu's barter state, the loot window or a shop (see <c>PartyTabView.Barter.cs</c>),
/// or its training state (<c>PartyTabView.Training.cs</c>), each with the header and lists of the <see cref="PartyMenu"/>
/// under it. A further window is drawn by a case in <see cref="_Draw"/> and <see cref="Hover"/>, and takes its presses
/// through <see cref="IPartyWindow"/>.
/// </summary>
public partial class PartyTabView : Control, IPauseTab<IPartyWindow>
{
    IPartyWindow IPauseTab<IPartyWindow>.Model { set => Window = value; }

    void IPauseTab.Activate(bool showing) => IPauseTab.Activate(this, showing);

    /// <summary>The original's frame.</summary>
    private const int FrameWidth = UiFrame.Width, FrameHeight = UiFrame.Height;

    // The blocks, as pieces of 0x00D9 and what's drawn on them relative to each piece.

    /// <summary>The portraits' frames. DollMenuPortraits puts each portrait 2 inside its frame.</summary>
    private static readonly Rect2I PortraitPiece = new(18, 22, 134, 46);

    private static readonly Vector2I ShownPortrait = new(4, 4), NameAt = new(51, 6), IconsAt = new(4, 48);
    private static readonly Vector2I[] OtherPortraits = [new(49, 17), new(78, 17), new(107, 17)];
    private const int ShownSize = 40, OtherSize = 24;

    /// <summary>The hit points, level and gold labels and the bar's frame (WidgetHealthGold).</summary>
    private static readonly Rect2I HealthPiece = new(160, 22, 140, 58);

    private static readonly Vector2I HealthBarAt = new(60, 5), HealthBarSize = new(80, 10);
    private static readonly Vector2I HpAt = new(63, 19), MaxHpAt = new(95, 19), LevelAt = new(63, 33), GoldAt = new(63, 47);

    /// <summary>
    /// The silhouette and its slots' frames (DollEquipmentMenu::SetSlotCoords). The shield's is level with the first
    /// scroll's, as its frame painted into <c>0x00D9</c> is and the original shows.
    /// </summary>
    private static readonly Rect2I SilhouettePiece = new(18, 72, 114, 142);

    private static readonly Vector2I[] Slots =
    [
        new(10, 47), new(10, 66), new(10, 85), new(40, 2), new(40, 24), new(30, 43), new(50, 43), new(40, 62),
        new(40, 120), new(70, 47), new(70, 66), new(70, 85), new(90, 47), new(90, 66), new(90, 85),
    ];

    private const int SlotSize = 16;

    // DollMenuLists and WidgetTrainShop: the list's bounds (PartyMenu.Layout); its title's centre is 70 into them and its
    // top 20 above, and the arrow under the knotwork.
    /// <summary>
    /// What a list and its title are cut to as they slide: the list's bounds across, x 160 to 300, and from under the
    /// gold to the list's foot. The original cuts the rows to the bounds and the title to x 170 to 300.
    /// </summary>
    private static readonly Rect2I ListClip = new(160, 78, 140, 128);
    private static readonly Vector2I SliderAt = new(126, 207);

    // WidgetItemDetail: the parchment, and its text's left and right edges and top.
    private static readonly Vector2I ClassicParchment = new(0, 58);
    private static readonly ScreenRect ClassicDetails = new(23, 70, 149, 218);
    private const int DetailsIndent = 16;

    // WidgetCrafting (CraftingMenu): the title centred on the details' parchment, its list under it. A member's row is its portrait's 25 in the original, so
    // the portraits touch and the next name overlaps the health by 2; the port leaves 3 between them, as the user asked.
    private const int MemberPortrait = 25;

    /// <summary>
    /// What's painted into <c>0x00D9</c>, covered by plain parchment from the list's side, which the veil is drawn from so
    /// it fades the painted layout with the widgets: the portraits' frames, the silhouette and its slots in nine pieces,
    /// the bar's frame, the labels, the two rules over the list, the knotwork in three, and "Details". Each piece's
    /// source was picked for grain like the parchment round it, and nothing painted or torn is in it or a pixel round it.
    /// </summary>
    private static readonly PlainImage.Patch[] PlainPatches =
    [
        new(new(64, 35, 153, 67), 214, 140), new(new(18, 22, 66, 70), 181, 148),
        new(new(23, 70, 59, 118), 282, 143), new(new(59, 70, 94, 118), 277, 128), new(new(94, 70, 129, 118), 171, 164),
        new(new(23, 118, 59, 166), 282, 134), new(new(59, 118, 94, 166), 248, 132), new(new(94, 118, 129, 166), 167, 160),
        new(new(23, 166, 59, 213), 169, 164), new(new(59, 166, 94, 213), 184, 122), new(new(94, 166, 129, 213), 273, 155),
        new(new(218, 23, 300, 54), 236, 155), new(new(159, 29, 219, 80), 258, 135),
        new(new(153, 83, 237, 90), 189, 139), new(new(237, 83, 320, 90), 172, 155), new(new(168, 93, 311, 101), 169, 157),
        new(new(139, 97, 161, 135), 274, 153), new(new(139, 135, 161, 174), 167, 168), new(new(139, 174, 161, 212), 275, 154),
        new(new(239, 207, 295, 221), 246, 186),
    ];

    private readonly UiPainter _ui;
    /// <summary>Where the tab's list was last drawn, which the mouse is tested against: a list sliding in is drawn off its place.</summary>
    private ListLayout _listLayout = PartyMenu.Layout(PartyList.Inventory);
    private Vector2I _origin;
    /// <summary>What's being drawn on: the tab, or one of its layers.</summary>
    private CanvasItem _canvas;

    /// <summary>The Party tab's list, cut to <see cref="ListClip"/>, over the tab's image and header.</summary>
    private readonly Control _listClip = new() { Name = "List", ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _listLayer = new() { MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>
    /// The Party tab's skill popup and, over it, C-down's details, each over the list on a layer of its own, whose
    /// modulate is its fade's alpha (<see cref="PopupFade"/>), so the alpha multiplies every colour drawn on it.
    /// </summary>
    private readonly Control _craftingLayer = new() { Name = "Crafting", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _detailsLayer = new() { Name = "Details", MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>
    /// A window's own parts over the header, the barter, training and post-battle states' lists, parchment and lines, on a layer
    /// whose modulate is <see cref="WindowAlpha"/>, so the post-battle window fades out and the loot window in with the header
    /// staying (<c>PauseMenu.CloseFade</c>, <c>OpenFade</c>).
    /// </summary>
    private readonly Control _windowLayer = new() { Name = "Window", MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>
    /// Training's parchment and lines over the member's list (<see cref="DrawTraining"/>), and on it the trainer's list, cut to
    /// its bounds as it slides (<see cref="DrawTrainer"/>).
    /// </summary>
    private readonly Control _trainingLayer = new() { Name = "Training", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _trainerClip = new() { Name = "Trainer", ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _trainerLayer = new() { MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>What's drawn over those: the veil and the messages.</summary>
    private readonly Control _overlay = new() { Name = "Overlay", MouseFilter = MouseFilterEnum.Ignore };

    public PartyTabView(PluginSet plugins, IPartyWindow window)
    {
        _ui = new UiPainter(plugins);
        _canvas = this;
        Window = window;
        Name = "Party tab";
        MouseFilter = MouseFilterEnum.Pass;
        SetAnchorsPreset(LayoutPreset.FullRect);
        _windowLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_windowLayer);
        _windowLayer.Draw += DrawWindow;
        _listClip.AddChild(_listLayer);
        AddChild(_listClip);
        _listLayer.Draw += DrawLists;
        _trainingLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_trainingLayer);
        _trainingLayer.Draw += DrawTraining;
        _trainerClip.AddChild(_trainerLayer);
        _trainingLayer.AddChild(_trainerClip);
        _trainerLayer.Draw += DrawTrainer;
        foreach (var layer in new[] { _craftingLayer, _detailsLayer, _overlay })
        {
            layer.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(layer);
        }
        _craftingLayer.Draw += DrawCrafting;
        _detailsLayer.Draw += DrawDetails;
        _overlay.Draw += DrawOverlay;
        // The veil's image is made now, as the menu first opens, rather than as a tab is first slid from.
        _ui.Images.Plain(MenuImages.PartyTab, PlainPatches);
    }

    /// <summary>What the tab shows and takes the presses: the tab, the barter state or the training state, which the runtime's menu starts afresh each time it opens.</summary>
    public IPartyWindow Window
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    }

    /// <summary>The header and the lists the window is built on: the tab's own state, or that of the barter or training state.</summary>
    public PartyMenu Menu => Window.Menu;

    /// <summary>Whether the window is the tab itself, whose list is drawn on its own layer, with its silhouette and skill popup.</summary>
    public bool OwnTab => ReferenceEquals(Window, Menu);

    /// <summary>
    /// Whether C-down is held: pressing it opens the details of the window, which fade out once they're open and it's let
    /// go (<see cref="DetailsPane"/>, <see cref="IPartyWindow.Press"/>).
    /// </summary>
    public bool DetailsOpen => Window.DetailsPane.Held;

    /// <summary>How opaque the window's own parts and lists are, from 0 to 1, as the post-battle windows fade (<see cref="_windowLayer"/>).</summary>
    public float WindowAlpha { get; set; } = 1;

    /// <summary>
    /// How far the widgets are faded into the parchment, from 0 to 1: the pause menu fades a tab
    /// beside the one showing, whose edge shows on a screen wider than the frame.
    /// </summary>
    public float Veil { get; set; }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }

    /// <summary>
    /// Whether this view steps its window each tick: the editor's panels', which have no menu to step it; in the game the
    /// core's menu steps the window of the tab showing (<see cref="Core.Ui.PauseMenu.Step"/>).
    /// </summary>
    public bool StepsWindow { get; set; } = true;

    public override void _PhysicsProcess(double delta)
    {
        if (StepsWindow)
            Window.Step();
        QueueRedraw();
    }

    /// <summary>
    /// The mouse (docs/systems/ui.md#input): hovering a row puts the cursor on it; the wheel scrolls the list under it, or the one the window
    /// works in, and the cursor goes to the row then under the pointer; a click on a row, a question's choice or a message
    /// takes it as A would (<see cref="UiPointer"/>). A click on nothing does nothing.
    /// </summary>
    public override void _GuiInput(InputEvent @event)
    {
        // The game tracks it for the menus' events (Game.TrackPointer); the editor's panels have only this.
        if (!UiPointer.HostTracks)
        {
            UiPointer.Watch(@event);
            UiPointer.Track(@event);
        }
        if (@event is InputEventMouseMotion motion)
        {
            if (UiPointer.Still || !Hover(motion.Position))
                return;
        }
        else if (UiPointer.Wheel(@event) is var turn and not 0 && @event is InputEventMouseButton wheel)
        {
            // A question's choices don't scroll: the wheel steps them, as the stick does.
            if (Window.Overlay.Choice is not null || Window is BarterMenu { Confirm: not null })
                Window.MoveCursor(turn);
            else if (ListUnder(wheel.Position - (Vector2)_origin)?.ScrollBy(turn) == true)
                Hover(wheel.Position);
        }
        else if (UiPointer.Clicked(@event) && @event is InputEventMouseButton click)
        {
            if (!Click(click.Position))
                return;
        }
        else
            return;
        QueueRedraw();
        AcceptEvent();
    }

    /// <summary>
    /// A click: on a popup's choice, the choice taken; on a message or the help, closing it; on a row, the row taken. Each puts
    /// the cursor there and presses A. Whether it was on something.
    /// </summary>
    private bool Click(Vector2 point)
    {
        var overlay = Window.Overlay;
        if (Window is BarterMenu { Confirm: not null } || overlay.Choice is not null)
        {
            if (!Hover(point))
                return false;
        }
        else if (overlay.Message is null && overlay.Help is null && !Hover(point))
            return Header(point - _origin);
        UiPointer.Accept();
        return true;
    }

    /// <summary>
    /// What a click in the frame does off the rows: a small portrait shows that member in one change; the list's title, its left
    /// or right half, steps the list as the stick's left or right does; the red arrow under the knotwork, its left or right half,
    /// or the tab beside, changes tab. Whether it was one of them.
    /// </summary>
    private bool Header(Vector2 at)
    {
        if (Window.HasPopup)
            return false;
        if (PortraitAt(at) is { } steps)
            UiPointer.ShowMember(steps);
        else if (TitleSide(at) is { } side)
            UiPointer.Press(side < 0 ? MenuAction.Left : MenuAction.Right);
        else if (TabSide(at) is { } tab)
            UiPointer.Press(tab < 0 ? MenuAction.TabPrevious : MenuAction.TabNext);
        else
            return false;
        return true;
    }

    /// <summary>The small portrait under a point in the frame, as how far round the party from the member shown it is.</summary>
    private int? PortraitAt(Vector2 at)
    {
        var members = Menu.PortraitOrder.Count;
        for (var i = 1; i < members && i <= OtherPortraits.Length; i++)
        {
            if (new Rect2(PortraitPiece.Position + OtherPortraits[i - 1], OtherSize, OtherSize).HasPoint(at))
                return i;
        }
        return null;
    }

    /// <summary>
    /// Which way a click on the list's title or its arrows steps the list, −1 or 1, as the stick's left or right does: the left
    /// arrow or the title's left half, or the right arrow or its right half. Only where the stick changes the lists: on the tab,
    /// after a battle and in training.
    /// </summary>
    private int? TitleSide(Vector2 at)
    {
        if (!ListsStep)
            return null;
        var (left, right) = ListArrows();
        if (left.Grow(2).HasPoint(at))
            return -1;
        if (right.Grow(2).HasPoint(at))
            return 1;
        var rect = TitlePlace();
        if (!rect.Grow(2).HasPoint(at))
            return null;
        return at.X < rect.GetCenter().X ? -1 : 1;
    }

    /// <summary>Whether the window's lists step by the stick's left and right now, with no popup up.</summary>
    private bool ListsStep => Window is PartyMenu or PostBattleMenu or TrainingMenu && !Window.HasPopup;

    /// <summary>Where the list's title is drawn in the frame.</summary>
    private Rect2 TitlePlace()
    {
        var b = PartyMenu.Layout(Menu.List).Bounds;
        var size = _ui.Size(TitleOf(Menu.List));
        return new Rect2(b.Left + 70 - size.X / 2, b.Top - 20, size);
    }

    /// <summary>The gap between the list's scroll arrows and the arrows that step it, outside them.</summary>
    private const int ListArrowGap = 3;

    /// <summary>
    /// Where the arrows that step the list are, in the frame: the scroll arrows' images turned a quarter to point left and right,
    /// just outside the places the scroll arrows show (<see cref="ListLayout.UpArrow"/>), and level with them. They're the same
    /// arrowheads as the title's own ornament's.
    /// </summary>
    private (Rect2 Left, Rect2 Right) ListArrows()
    {
        var layout = PartyMenu.Layout(Menu.List);
        var up = _ui.Size(MenuImages.ScrollUp);
        var down = _ui.Size(MenuImages.ScrollDown);
        // Turned, each is as wide as it was tall.
        var left = new Rect2(layout.UpArrow.X - ListArrowGap - up.Y, layout.UpArrow.Y + (up.Y - up.X) / 2, up.Y, up.X);
        var right = new Rect2(layout.DownArrow.X + down.X + ListArrowGap, layout.DownArrow.Y + (down.Y - down.X) / 2, down.Y, down.X);
        return (left, right);
    }

    /// <summary>The arrows that step the list (<see cref="ListArrows"/>), while the mouse is used (<see cref="UiPointer.InUse"/>).</summary>
    private void DrawListArrows()
    {
        var (left, right) = ListArrows();
        Turned(MenuImages.ScrollUp, left);
        Turned(MenuImages.ScrollDown, right);

        // A quarter turn back: the image's top edge to its left side, so up points left and down right.
        void Turned(RecordId image, Rect2 place)
        {
            var width = _ui.Size(image).X;
            _overlay.DrawSetTransform(_origin + place.Position + new Vector2(0, width), -Mathf.Pi / 2);
            _ui.Image(_overlay, image, 0, 0, color: UiPainter.ArrowColor);
        }
        _overlay.DrawSetTransform(_origin);
    }

    /// <summary>
    /// Which way a click in the frame changes tab, if it does: the red arrow under the knotwork, its left half or its right (left
    /// only in combat), or the tabs either side, beyond the frame on a wider screen.
    /// </summary>
    private int? TabSide(Vector2 at)
    {
        var combat = Menu.Combat is not null;
        var arrow = new Rect2(SliderAt, _ui.Size(combat ? MenuImages.SliderLeft : MenuImages.SliderBoth)).GrowIndividual(2, 3, 2, 3);
        if (arrow.HasPoint(at))
            return combat || at.X < arrow.GetCenter().X ? -1 : 1;
        return UiPointer.TabBeside(at);
    }

    /// <summary>The list under a point in the frame, or else the one the window works in, which the wheel scrolls.</summary>
    private IScrollingList? ListUnder(Vector2 at)
    {
        switch (Window)
        {
            case BarterMenu barter:
                if (BarterMenu.PileLayout.RowAt(barter.Pile, at.X, at.Y) is not null)
                    return barter.Pile;
                if (PartyMenu.Layout(PartyList.Inventory).RowAt(Menu.Inventory, at.X, at.Y) is not null)
                    return Menu.Inventory;
                return barter.OnPile ? barter.Pile : Menu.Inventory;
            case TrainingMenu training:
                return training.OnSpells ? training.Spells : training.Skills;
            case PartyMenu menu:
                return TabList(menu);
            case PostBattleMenu postBattle:
                return TabList(postBattle.Party);
            default:
                return null;
        }
    }

    /// <summary>The tab's list showing, or its crafting popup's while it's open.</summary>
    private static IScrollingList TabList(PartyMenu menu) => menu.Crafting is { } crafting ? crafting.Rows : menu.List switch
    {
        PartyList.Inventory => menu.Inventory,
        PartyList.Stats => menu.Stats,
        PartyList.Skills => menu.Skills,
        _ => menu.Spells,
    };

    /// <summary>
    /// Puts the window's cursor on the row under a point, as hovering does: the pile's or the party's list in the barter
    /// state, the trainer's in training, and the tab's list or its crafting popup's. True if there was a row, and no popup
    /// took the presses.
    /// </summary>
    private bool Hover(Vector2 point)
    {
        // A question up over the window: its choice under the pointer.
        if (Window is BarterMenu { Confirm: { } confirm })
        {
            if (ConfirmAt(confirm, point) is not { } option)
                return false;
            confirm.Options.Point(option);
            return true;
        }
        if (Window.Overlay.Choice is { } choice)
        {
            if (_ui.ChoiceAt((Vector2I)Size, choice, point) is not { } picked)
                return false;
            choice.Choices.Point(picked);
            return true;
        }
        var at = point - (Vector2)_origin;
        switch (Window)
        {
            case BarterMenu { HasPopup: false } barter:
                if (BarterMenu.PileLayout.RowAt(barter.Pile, at.X, at.Y) is { } pile)
                    barter.Point(true, pile);
                else if (PartyMenu.Layout(PartyList.Inventory).RowAt(Menu.Inventory, at.X, at.Y) is { } party)
                    barter.Point(false, party);
                else
                    return false;
                return true;
            case TrainingMenu { HasPopup: false } training:
                if ((training.OnSpells ? TrainingMenu.Layout.RowAt(training.Spells, at.X, at.Y) : TrainingMenu.Layout.RowAt(training.Skills, at.X, at.Y)) is not { } trainer)
                    return false;
                training.Point(trainer);
                return true;
            case PartyMenu { Message: null } menu:
                if (TabRowAt(menu, at) is not { } row)
                    return false;
                menu.Point(row);
                return true;
            case PostBattleMenu { HasPopup: false } postBattle:
                if (TabRowAt(postBattle.Party, at) is not { } listed)
                    return false;
                postBattle.Party.Point(listed);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The tab's list row under a point in the frame, if any: the crafting popup's while it's open.</summary>
    private int? TabRowAt(PartyMenu menu, Vector2 at)
    {
        if (menu.Crafting is { } crafting)
            return crafting.Layout.RowAt(crafting.Rows, at.X, at.Y);
        return menu.List switch
        {
            PartyList.Inventory => _listLayout.RowAt(menu.Inventory, at.X, at.Y),
            PartyList.Stats => _listLayout.RowAt(menu.Stats, at.X, at.Y),
            PartyList.Skills => _listLayout.RowAt(menu.Skills, at.X, at.Y),
            _ => _listLayout.RowAt(menu.Spells, at.X, at.Y),
        };
    }

    /// <summary>
    /// The tab's image and what's on it, but for the Party tab's own list, which <see cref="DrawLists"/> draws over it,
    /// and what <see cref="DrawOverlay"/> draws over that.
    /// </summary>
    public override void _Draw()
    {
        _listLayer.QueueRedraw();
        _craftingLayer.Modulate = Faded(OwnTab ? Menu.Crafting?.Fade.Alpha ?? 0 : 0);
        _detailsLayer.Modulate = Faded(Window.DetailsPane.Alpha);
        _craftingLayer.QueueRedraw();
        _detailsLayer.QueueRedraw();
        _overlay.QueueRedraw();
        if (Menu.Shown is null)
            return;
        _origin = UiScreen.FrameOrigin((Vector2I)Size);
        _listClip.Position = _origin + ListClip.Position;
        _listClip.Size = ListClip.Size;
        _listLayer.Position = -ListClip.Position;
        _listLayer.Size = new Vector2(FrameWidth, FrameHeight);
        var trainer = TrainingMenu.Layout.Bounds;
        _trainingLayer.Visible = Window is TrainingMenu;
        _trainingLayer.Modulate = new Color(1, 1, 1, WindowAlpha);
        _trainingLayer.QueueRedraw();
        // Cut across alone, as the original cuts the list's arrows, which are above its rows (PartyMenu.ListBaseStep, 0x80030888).
        var trainerTop = trainer.Top - ListLayout.ArrowRise;
        _trainerClip.Position = _origin + new Vector2I(trainer.Left, trainerTop);
        _trainerClip.Size = new Vector2(trainer.Right - trainer.Left, trainer.Bottom - trainerTop);
        _trainerLayer.Position = new Vector2(-trainer.Left, -trainerTop);
        _trainerLayer.Size = new Vector2(FrameWidth, FrameHeight);
        _trainerLayer.QueueRedraw();
        _canvas = this;
        DrawSetTransform(_origin);
        _windowLayer.Modulate = new Color(1, 1, 1, WindowAlpha);
        _listClip.Modulate = new Color(1, 1, 1, OwnTab ? 1 : WindowAlpha);
        _windowLayer.QueueRedraw();
        if (Window is PartyMenu)
        {
            DrawTab();
            return;
        }
        // The barter, training and post-battle states: the header here, and the window's own parts on their layer (DrawWindow).
        _ui.Image(_canvas, MenuImages.PartyTab, 0, 0);
        Portraits(PortraitPiece.Position);
        Health(HealthPiece.Position, _ui.Main);
    }

    /// <summary>The barter, training or post-battle state's own parts, over the header, as their fade has them.</summary>
    private void DrawWindow()
    {
        if (Menu.Shown is null || OwnTab)
            return;
        _canvas = _windowLayer;
        _windowLayer.DrawSetTransform(_origin);
        switch (Window)
        {
            case BarterMenu barter:
                DrawBarter(barter);
                break;
            case TrainingMenu:
                // On its own layer, over the member's list (DrawTraining).
                break;
            case PostBattleMenu postBattle:
                DrawPostBattle(postBattle);
                break;
            default:
                throw new NotSupportedException($"The Party tab has no drawing for a {Window.GetType().Name}.");
        }
    }

    /// <summary>
    /// The Party tab's list, or as the stick changes it, the list it left sliding out and the new one sliding in after it,
    /// both the same way, a list's width over <see cref="PartyMenu.ListFrames"/> frames (<c>PartyMenu.ListsSlide</c>,
    /// <c>0x80031620</c>): to the right, the new list from x 20 and the old to 300; to the left, from 300 and to 20.
    /// </summary>
    private void DrawLists()
    {
        if (Menu.Shown is null || !OwnTab && Window is not (PostBattleMenu or TrainingMenu))
            return;
        _canvas = _listLayer;
        // Training's member's list pulses on the trainer's row, and is plain when the member hasn't it.
        var cursor = Window is TrainingMenu training ? MemberCursor(training) : (Rgba?)null;
        if (Menu.Slide is not { } slide)
        {
            List(0, _ui.Slim, cursor);
            return;
        }
        var left = PartyMenu.ClassicList.Left;
        var by = slide.Direction * PartyMenu.ListDistance;
        List(MenuTween.Value(left, left + by, Menu.ListChange) - left, _ui.Slim, cursor, slide.From);
        List(MenuTween.Value(left - by, left, Menu.ListChange) - left, _ui.Slim, cursor);
    }

    /// <summary>A layer's modulate for a fade's alpha.</summary>
    private static Color Faded(int alpha) => new(1, 1, 1, alpha / 255f);

    /// <summary>The Party tab's skill popup, as it fades.</summary>
    private void DrawCrafting()
    {
        if (Menu.Shown is null || !OwnTab || Menu.Crafting is not { } crafting)
            return;
        _canvas = _craftingLayer;
        _craftingLayer.DrawSetTransform(_origin);
        Crafting(crafting);
    }

    /// <summary>
    /// C-down's details on the parchment over the silhouette, as they fade: over the barter state's pile, the trainer's
    /// list, or the tab and its skill popup (<c>WidgetItemDetail</c>).
    /// </summary>
    private void DrawDetails()
    {
        if (Menu.Shown is null || !Window.DetailsPane.Showing)
            return;
        var details = Window.Details();
        if (details is null)
            return;
        _canvas = _detailsLayer;
        _detailsLayer.DrawSetTransform(_origin);
        _ui.Parchment(_canvas, ClassicParchment.X, ClassicParchment.Y);
        Details(details, ClassicDetails, _ui.Slim);
    }

    /// <summary>
    /// Over the popup and the details: the veil, and the messages and popups at the screen's centre. The veil is the tab's own image with its painted layout covered by plain parchment (<see cref="PlainPatches"/>),
    /// over everything on the tab, so the widgets and the layout fade into the parchment alike. Drawing the image itself
    /// left what's painted into it as strong as ever.
    /// </summary>
    private void DrawOverlay()
    {
        if (Menu.Shown is null)
            return;
        _canvas = _overlay;
        _overlay.DrawSetTransform(_origin);
        // Training's help covers the trainer's list, which is on a layer of its own over the window's.
        if (Window is TrainingMenu { Help: { } help } && !OwnTab)
            Help(help);
        if (UiPointer.InUse && ListsStep)
            DrawListArrows();
        if (Veil > 0)
            _ui.Plain(_canvas, MenuImages.PartyTab, PlainPatches, 0, 0, new Rgba(255, 255, 255, (byte)(Veil * 255)));
        _overlay.DrawSetTransform(Vector2.Zero);
        Popups();
    }

    private void DrawTab()
    {
        _ui.Image(_canvas, MenuImages.PartyTab, 0, 0);
        Portraits(PortraitPiece.Position);
        Health(HealthPiece.Position, _ui.Main);
        Silhouette(SilhouettePiece.Position);
        // Combat's pause turns the arrow under the knotwork to point left only.
        _ui.Image(_canvas, Menu.Combat is not null ? MenuImages.SliderLeft : MenuImages.SliderBoth, SliderAt.X, SliderAt.Y, color: PartyMenu.TextColor);
    }

    /// <summary>
    /// A skill's popup (<c>WidgetCrafting</c>, <c>WidgetMenuPopup</c>) on the details' parchment at its own
    /// place: its title centred above a list in the slim font, of recipes, tasks, attributes, or members
    /// with their portraits, names and health.
    /// </summary>
    private void Crafting(CraftingMenu crafting)
    {
        var font = _ui.Slim;
        _ui.Parchment(_canvas, ClassicParchment.X, ClassicParchment.Y);
        // The original measures the title as it builds the popup, in the main font, and draws it in the slim one.
        var titleWidth = _ui.Main.Width(crafting.Title);
        var bounds = crafting.Layout.Bounds;
        var x = bounds.Left;
        var titleX = Math.Max(x, CraftingMenu.TitleCentre - titleWidth / 2);
        _ui.Text(_canvas, font, font.Layout.Fit(crafting.Title, ClassicDetails.Right - titleX), titleX, CraftingMenu.TitleTop, PartyMenu.TextColor);
        _ui.List(crafting.Rows, crafting.Layout, PartyMenu.TextColor, Menu.HighlightNow, (row, y, color) =>
        {
            if (row.Member is { } slot && Menu.Party.Slots.ElementAtOrDefault(slot) is { } member)
            {
                // WidgetMenuHealer::ShowHealedMember: the portrait, the name 2 after it, and the health under the name.
                if (Menu.Portrait(member.Entity) is { } portrait)
                    _ui.Image(_canvas, portrait, x, y, new Vector2I(MemberPortrait, MemberPortrait));
                _ui.Text(_canvas, font, row.Text, x + MemberPortrait + 2, y, bounds, color);
                _ui.Text(_canvas, font, row.Health ?? "", x + MemberPortrait, y + font.LineHeight + 5, bounds, color);
            }
            else
            {
                _ui.Text(_canvas, font, font.Layout.Fit(row.Text, ClassicDetails.Right - x), x, y, bounds, color);
            }
        });
    }

    /// <summary>
    /// The popups over the window, centred on the screen: the barter state's drop question, then the window's own question
    /// and its message, which is off-white over a feathered black box (<c>TextBox_Centered</c>): as wide as its text up to
    /// 150, and as tall as it wraps, plus 5; a crafting popup's result has 16 more across and 5 more down
    /// (<c>WidgetCrafting::TextPopup</c>).
    /// </summary>
    private void Popups()
    {
        var screen = (Vector2I)Size;
        if (Window is BarterMenu barter)
        {
            var fade = barter.ConfirmFade;
            if (fade.Leaving is { } leaving)
                _ui.Faded(fade.LeavingAlpha, () => Confirm(leaving, barter.PopupHighlight));
            if (fade.Up is { } confirm)
                _ui.Faded(fade.Alpha, () => Confirm(confirm, barter.PopupHighlight));
        }
        _ui.Overlay(_canvas, screen, Window.Overlay);
    }

    /// <summary>
    /// The portraits from the member shown round, their name, and their aspect's and school's icons. As the member
    /// changes (<c>PartyMenu.PortraitsChange</c>, <c>0x8003b3cc</c>), each portrait moves and resizes from its old place
    /// to its new one, through the frames painted into the tab, which stay, drawn in the party's order as the
    /// original's widgets are. The name crossfades, and the icons where they change.
    /// </summary>
    private void Portraits(Vector2I at)
    {
        var shown = Menu.Shown!;
        var order = Menu.PortraitOrder.ToList();
        var previous = Menu.Previous is null ? null : Menu.PreviousOrder.ToList();
        var change = Menu.MemberChange;
        foreach (var slot in order.Order())
        {
            if (Menu.Portrait(Menu.Party.Slots[slot]!.Entity) is not { } portrait)
                continue;
            var (to, toSize) = PortraitPlace(order.IndexOf(slot));
            var was = previous?.IndexOf(slot) ?? -1;
            var (from, fromSize) = was >= 0 ? PortraitPlace(was) : (to, toSize);
            var size = MenuTween.Value(fromSize, toSize, change);
            _ui.Image(_canvas, portrait, at.X + MenuTween.Value(from.X, to.X, change), at.Y + MenuTween.Value(from.Y, to.Y, change),
                new Vector2I(size, size));
        }
        if (Menu.Previous is { } before)
            _ui.Text(_canvas, _ui.Slim, before.Name, at.X + NameAt.X, at.Y + NameAt.Y, FadingOut(PartyMenu.TextColor, change));
        _ui.Text(_canvas, _ui.Slim, shown.Name, at.X + NameAt.X, at.Y + NameAt.Y, FadingIn(PartyMenu.TextColor, change));
        var icons = Icons(shown);
        var old = Menu.Previous is { } member ? Icons(member) : icons;
        foreach (var (icon, x) in old.Except(icons))
            _ui.Image(_canvas, icon, at.X + x, at.Y + IconsAt.Y, color: FadingOut(White, change));
        foreach (var (icon, x) in icons)
            _ui.Image(_canvas, icon, at.X + x, at.Y + IconsAt.Y, color: old.Contains((icon, x)) ? null : FadingIn(White, change));
    }

    /// <summary>Where the portrait so far round the party from the member shown goes, from the frames' corner, and how big it is.</summary>
    private static (Vector2I At, int Size) PortraitPlace(int i) =>
        i == 0 ? (ShownPortrait, ShownSize) : (OtherPortraits[Math.Min(i - 1, OtherPortraits.Length - 1)], OtherSize);

    /// <summary>A member's aspect's and school's icons under the large portrait, 2 apart, and where they go across.</summary>
    private List<(RecordId Icon, int X)> Icons(Core.Characters.Character member)
    {
        var icons = new List<(RecordId, int)>();
        var x = IconsAt.X;
        if (member.Rules.AspectIcon(member.Aspect) is { } aspect)
        {
            icons.Add((aspect, x));
            x += _ui.Size(aspect).X + 2;
        }
        if (member.Rules.SchoolIcon(member.School) is { } school)
            icons.Add((school, x));
        return icons;
    }

    private static readonly Rgba White = new(255, 255, 255, 255);

    /// <summary>A colour as it fades in, its alpha tweened from 0 (<c>Tween.CreateByte</c>).</summary>
    private static Rgba FadingIn(Rgba color, float ease) => color with { A = (byte)MenuTween.Value(0, color.A, ease) };

    /// <summary>A colour as it fades out, its alpha tweened to 0.</summary>
    private static Rgba FadingOut(Rgba color, float ease) => color with { A = (byte)MenuTween.Value(color.A, 0, ease) };

    /// <summary>
    /// The hit points bar, cut to the share left, and the hit points, level and gold. As the member changes, or a potion,
    /// the equipment, a skill or training changes the member shown (<c>PartyMenu.HealthGoldChange</c>, <c>0x8003be5c</c>),
    /// the bar's width tweens to the new share, and the hit points, their maximum and the level crossfade, even where
    /// they're the same; the gold stays.
    /// </summary>
    private void Health(Vector2I at, UiFont font)
    {
        var shown = Menu.Shown!;
        var bar = at + HealthBarAt;
        var change = Menu.NumbersChange;
        var width = Menu.HealthBar(HealthBarSize.X);
        if (Menu.PreviousNumbers is { } before)
        {
            width = MenuTween.Value(before.Bar(HealthBarSize.X), width, change);
            var fading = FadingOut(PartyMenu.TextColor, change);
            Number(font, before.Hp, at + HpAt, fading);
            Number(font, before.MaxHp, at + MaxHpAt, fading);
            Number(font, before.Level, at + LevelAt, fading);
        }
        _ui.ImageTo(_canvas, MenuImages.HealthBar, bar.X, bar.Y, HealthBarSize, bar.X + width);
        var color = FadingIn(PartyMenu.TextColor, change);
        Number(font, shown.Hp, at + HpAt, color);
        Number(font, shown.MaxHp, at + MaxHpAt, color);
        Number(font, shown.Level, at + LevelAt, color);
        Number(font, Menu.Party.Gold, at + GoldAt);
    }

    /// <summary>
    /// The silhouette's slots: what's worn, or each empty slot's image. As the member changes, or an item is put on or
    /// taken off, the slots the core says crossfade (<see cref="PartyMenu.SlotCrossfades"/>) fade from what they showed.
    /// </summary>
    private void Silhouette(Vector2I at)
    {
        var change = Menu.SlotsChange;
        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            var x = at.X + Slots[(int)slot].X;
            var y = at.Y + Slots[(int)slot].Y;
            var size = new Vector2I(SlotSize, SlotSize);
            if (Menu.PreviousSlots is { } before && Menu.SlotCrossfades(slot))
            {
                _ui.Image(_canvas, before[(int)slot] ?? MenuImages.EmptySlots[(int)slot], x, y, size, FadingOut(White, change));
                _ui.Image(_canvas, Menu.SlotImage(slot), x, y, size, FadingIn(White, change));
            }
            else
            {
                _ui.Image(_canvas, Menu.SlotImage(slot), x, y, size);
            }
        }
    }

    private void Number(UiFont font, long value, Vector2I at, Rgba? color = null) =>
        _ui.Text(_canvas, font, value.ToString(System.Globalization.CultureInfo.InvariantCulture), at.X, at.Y, color ?? PartyMenu.TextColor);

    /// <summary>
    /// Where a list's columns go, from its left edge: the original's (<c>SMIItem</c>,
    /// <c>SMStatItem</c>, <c>WidgetSkillInfo</c>, <c>WidgetSpellEntry</c>).
    /// </summary>
    private static class Columns
    {
        public const int Quantity = 26, Name = 42, NameNoQuantity = 30, SkillName = 12, Value = 79, Change = 100, SkillChange = 95, Rank = 36,
            SpellName = 50;
    }

    /// <summary>A list's title image: the inventory's is barter's own in a shop.</summary>
    private RecordId TitleOf(PartyList list) => list switch
    {
        PartyList.Inventory => (Window as BarterMenu)?.PartyTitle ?? MenuImages.InventoryTitle,
        PartyList.Stats => MenuImages.StatsTitle,
        PartyList.Skills => MenuImages.SkillsTitle,
        _ => MenuImages.SpellsTitle,
    };

    /// <summary>
    /// A list, by default the one showing, <paramref name="shift"/> across from its place (<see cref="PartyMenu.Layout"/>), under its
    /// title, with its arrows and its rows in <paramref name="font"/>, the cursor's in <paramref name="cursor"/>, or pulsing
    /// if none is given.
    /// </summary>
    private void List(int shift, UiFont font, Rgba? cursor = null, PartyList? which = null)
    {
        var shown = which ?? Menu.List;
        var layout = PartyMenu.Layout(shown).Shifted(shift);
        var b = layout.Bounds;
        if (shown == Menu.List)
            _listLayout = layout;
        var title = TitleOf(shown);
        _ui.Image(_canvas, title, b.Left + 70 - _ui.Size(title).X / 2, b.Top - 20);
        var x = b.Left;
        var highlight = cursor ?? Menu.HighlightNow;
        var color = PartyMenu.TextColor;
        switch (shown)
        {
            case PartyList.Inventory:
                Items(Menu.Inventory, layout, font, highlight);
                break;
            case PartyList.Stats:
                _ui.List(Menu.Stats, layout, color, highlight, (row, top, c) =>
                    ValueRow(layout, font, row.Name, 0, row.Value, row.Change, Columns.Change, top, c));
                _ui.Arrows(_canvas, Menu.Stats, layout);
                if (Menu.Experience is { } exp)
                {
                    // Below the rows, the values lined up after the first label.
                    var lineY = PartyMenu.ExperienceTop;
                    var lines = b with { Bottom = PartyMenu.ClassicList.Bottom };
                    var valueX = x + font.Width(exp.RemainingLabel) + 4;
                    foreach (var (label, value) in new[] { (exp.RemainingLabel, exp.Remaining), (exp.TotalLabel, exp.Total), (exp.NextLevelLabel, exp.NextLevel) })
                    {
                        _ui.Text(_canvas, font, label, x, lineY, lines, color);
                        _ui.Text(_canvas, font, value, valueX, lineY, lines, color);
                        lineY += font.LineHeight;
                    }
                }
                break;
            case PartyList.Skills:
                SkillRows(Menu.Skills, layout, font, highlight);
                break;
            default:
                SpellRows(Menu.Spells, layout, font, highlight);
                break;
        }
    }

    /// <summary>
    /// A skills list's rows (<c>WidgetSkillInfo</c>), 13 apart, with their arrows: the icon, the name 12 after
    /// it, the level, and the difference gear makes when it isn't 0.
    /// </summary>
    private void SkillRows(MenuList<SkillRow> list, ListLayout layout, UiFont font, Rgba highlight)
    {
        var b = layout.Bounds;
        var x = b.Left;
        _ui.List(list, layout, PartyMenu.TextColor, highlight, (row, top, c) =>
        {
            if (row.Icon is { } icon)
                _ui.Image(_canvas, icon, x, top);
            ValueRow(layout, font, row.Name, Columns.SkillName, row.Value, row.Change, Columns.SkillChange, top, c);
        });
        _ui.Arrows(_canvas, list, layout);
    }

    /// <summary>
    /// A stat's or skill's name, its value and, when it isn't 0, the difference gear and spells make. A name too long for its column
    /// moves the numbers right of theirs, and is cut short where there's no more room (<see cref="ListLayout.Row"/>).
    /// </summary>
    private void ValueRow(ListLayout layout, UiFont font, string name, int nameAt, int value, int change, int changeAt, int top, Rgba color)
    {
        var b = layout.Bounds;
        var difference = change != 0 ? Change(change) : "";
        var width = change != 0 ? changeAt - Columns.Value + font.Width(difference) : font.Width(Num(value));
        var (text, shift) = layout.Row(font.Layout, name, nameAt, Columns.Value, width);
        _ui.Text(_canvas, font, text, b.Left + nameAt, top, b, color);
        _ui.Text(_canvas, font, Num(value), b.Left + Columns.Value + shift, top, b, PartyMenu.TextColor);
        if (change != 0)
            _ui.Text(_canvas, font, difference, b.Left + changeAt + shift, top, b, change < 0 ? MenuDetailsBuilder.Loss : MenuDetailsBuilder.Gain);
    }

    /// <summary>
    /// A spells list's rows (<c>WidgetSpellEntry</c>), 13 apart, with their arrows: the aspect's, school's and
    /// spell's icons, the rank and the name.
    /// </summary>
    private void SpellRows(MenuList<SpellRow> list, ListLayout layout, UiFont font, Rgba highlight)
    {
        var b = layout.Bounds;
        var x = b.Left;
        var color = PartyMenu.TextColor;
        _ui.List(list, layout, color, highlight, (row, top, c) =>
        {
            foreach (var (icon, dx) in new[] { (row.Aspect, 0), (row.School, 12), (row.Symbol, 24) })
            {
                if (icon is { } i)
                    _ui.Image(_canvas, i, x + dx, top);
            }
            _ui.Text(_canvas, font, Num(row.Rank), x + Columns.Rank, top, b, color);
            _ui.Text(_canvas, font, font.Layout.Fit(row.Name, b.Right - x - Columns.SpellName), x + Columns.SpellName, top, b, c);
        });
        _ui.Arrows(_canvas, list, layout);
    }

    /// <summary>
    /// An inventory's or a pile's rows (<c>SMIItem</c>), 13 apart, with the arrows 15 in from each side and 13
    /// above: the wearer's portrait and the item's icon at 12 square, then the count and the name.
    /// </summary>
    private void Items(MenuList<InventoryRow> list, ListLayout layout, UiFont font, Rgba cursor)
    {
        var b = layout.Bounds;
        var x = b.Left;
        _ui.List(list, layout, PartyMenu.TextColor, cursor, (row, top, c) =>
        {
            if (row.Wearer is { } wearer && Menu.Party.Slots[wearer] is { } who && Menu.Portrait(who.Entity) is { } portrait)
                _ui.Image(_canvas, portrait, x, top, new Vector2I(12, 12));
            _ui.Image(_canvas, row.Item.Icon, x + 13, top, new Vector2I(12, 12));
            if (row.Quantity != 0)
                _ui.Text(_canvas, font, Num(row.Quantity), x + Columns.Quantity, top, b, PartyMenu.TextColor);
            var nameAt = x + (row.Quantity != 0 ? Columns.Name : Columns.NameNoQuantity);
            _ui.Text(_canvas, font, font.Layout.Fit(row.Item.Name, b.Right - nameAt), nameAt, top, b, c);
        });
        _ui.Arrows(_canvas, list, layout);
    }

    /// <summary>
    /// C-down's details (<c>WidgetItemDetail</c>) in an area: a heading, the lines, and the footer, pinned where
    /// the original pins it.
    /// </summary>
    private void Details(MenuDetails details, ScreenRect area, UiFont font)
    {
        var y = area.Top;
        if (details.Icon is { } icon)
        {
            // The icon, and the name level with its foot.
            var size = _ui.Size(icon);
            _ui.Image(_canvas, icon, area.Left, y);
            y += size.Y + 2;
            if (details.Title is { } title)
                _ui.Text(_canvas, font, font.Layout.Fit(title, area.Right - area.Left - size.X - 2), area.Left + size.X + 2, y - font.LineHeight,
                    PartyMenu.TextColor);
            y += 4;
        }
        foreach (var line in details.Lines)
            y += Line(line, y);

        var footerHeight = details.Footer.Count * font.LineHeight;
        var footerTop = details.FooterTop ?? (details.FooterBottom is { } bottom ? bottom - footerHeight : y);
        foreach (var line in details.Footer)
            footerTop += Line(line, footerTop);

        int Line(DetailLine line, int top)
        {
            var height = font.LineHeight;
            var x = area.Left + (line.Indent ? DetailsIndent : 0);
            var rightWidth = line.Right.OfType<DetailText>().Sum(t => font.Width(t.Text));
            foreach (var piece in line.Left)
            {
                switch (piece)
                {
                    case DetailText text when line.Wrap:
                        height = _ui.Text(_canvas, font, text.Text, x, top, new ScreenRect(area.Left, 0, area.Right, (int)Size.Y), text.Color);
                        break;
                    case DetailText text:
                        // A mod's long stat or skill stops short of its number.
                        var label = line.Right is [DetailText, ..] ? font.Layout.Fit(text.Text, area.Right - x - rightWidth - ListLayout.NameGap) : text.Text;
                        _ui.Text(_canvas, font, label, x, top, text.Color);
                        x += font.Width(label);
                        break;
                    case DetailImage image:
                        var size = image.Size is { } s ? new Vector2I(s, s) : _ui.Size(image.Image);
                        _ui.Image(_canvas, image.Image, x, top, size);
                        x += size.X + 2;
                        break;
                }
            }
            var right = area.Right;
            foreach (var piece in line.Right.Reverse())
            {
                switch (piece)
                {
                    case DetailText text:
                        right -= font.Width(text.Text);
                        _ui.Text(_canvas, font, text.Text, right, top, text.Color);
                        break;
                    case DetailImage image:
                        // An aspect's icon sits 2 higher, and its line is as tall as it is, plus 1.
                        var size = _ui.Size(image.Image);
                        right -= size.X;
                        _ui.Image(_canvas, image.Image, right, top - 2);
                        height = size.Y + 1;
                        break;
                }
            }
            return height;
        }
    }

    private static string Num(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Change(int change) => change < 0 ? $"({Num(change)})" : $"(+{Num(change)})";
}
