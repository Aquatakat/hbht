using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <content>The game's own screens in a menu (<see cref="MenuScreen"/>, docs/systems/menus.md#screens): nodes that it's handed, and puts where its record has them.</content>
public partial class MenuView
{
    private readonly Dictionary<string, Control> _hosted = new(StringComparer.Ordinal);

    /// <summary>Hands it one of the game's own screens to show wherever its menu has that, from now on. The menu's owns the node, and says where it is, how large, and how far it's veiled (<see cref="IPauseTab.Veil"/>).</summary>
    /// <param name="screen">Which it is (<see cref="MenuModels.Screens"/>).</param>
    public void Host(string screen, Control view)
    {
        _hosted[screen] = view;
        view.SetAnchorsPreset(LayoutPreset.TopLeft);
        if (view is MenuTab tab)
        {
            tab.Screen = Screen;
            tab.Restyle(Menu.Picked);
        }
        Settle();
        if (_waiting is null)
            AddChild(_waiting = new Control { Modulate = Colors.Transparent, MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore });
        view.GetParent()?.RemoveChild(view);
        _waiting.AddChild(view);
        _isWaitingNew = true;
        QueueRedraw();
    }

    // A screen is drawn once, unseen, as it's handed over. What it draws the first time takes a while to load, which would show as a halt were it first drawn as its paper came into sight.
    private Control? _waiting;
    private bool _isWaitingNew;

    private void DrawWaiting()
    {
        _waiting?.Visible = _isWaitingNew;
        _isWaitingNew = false;
    }

    /// <summary>The screen in one of the menu's pieces that it has been handed, or null.</summary>
    internal Control? HostedIn(int piece) => Menu.Pieces[piece].Screen is { } screen ? _hosted.GetValueOrDefault(screen.Show) : null;

    /// <summary>Whether what it's in is being faded as one picture, in which none of its own can be: its groups' pieces then fade each by itself, as in a group of one menu's that's in another.</summary>
    internal bool IsInOne
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            QueueRedraw();
        }
    }

    /// <summary>Puts a screen in a frame that cuts it off, where its piece is now.</summary>
    /// <param name="isInOne">Whether the frame is in what's being faded as one picture.</param>
    internal void Place(Control view, int piece, Control frame, float opacity, bool isInOne)
    {
        ref readonly var now = ref Menu.DrawnOf(piece);
        var room = Rect(now.Inside);
        var seen = new Rect2(Vector2.Zero, Size).Intersection(Cut(now.ClipInside) is { } clip ? room.Intersection(clip) : room);
        opacity *= now.Opacity;
        // It's in the middle, and may have nothing in its element's sides, which are as wide as the screen's.
        var middle = room.GetCenter().X;
        var half = UiFrame.Width * Menu.Scale / 2;
        frame.Visible = opacity > 0 && seen.HasArea() && middle + half > seen.Position.X && middle - half < seen.End.X;
        if (view.GetParent() != frame)
        {
            view.GetParent()?.RemoveChild(view);
            frame.AddChild(view);
        }
        if (!frame.Visible)
            return;
        (frame.Position, frame.Size, frame.Modulate) = (seen.Position, seen.Size, new Color(1, 1, 1, opacity));
        // It has the game's own pixels, however many of the menu's units one of those is.
        var at = room.Position - seen.Position;
        (view.Position, view.Scale, view.Size) = (IsNative ? at : at.Round(), new Vector2(Menu.Scale, Menu.Scale), (room.Size / Menu.Scale).Round());
        if (view is MenuTab { } menus)
            (menus.Lines, menus.IsInOne) = (Menu.Height / Menu.Scale, isInOne);
        if (view is IPauseTab tab)
            tab.Veil = Menu.Pieces[piece].Screen!.Veil;
    }

    /// <summary>What's drawn for a screen that it hasn't been handed, as in the editor: the paper that it's on, or nothing for the journal while it isn't up.</summary>
    private void StandIn(UiCanvas on, MenuShownScreen screen, MenuRect room, Rect2? clip)
    {
        if (_hosted.ContainsKey(screen.Show) || PaperOf(screen.Show) is not { } paper)
            return;
        var size = new Vector2(UiFrame.Width, UiFrame.Height) * Menu.Scale;
        var at = new Vector2(room.Left, room.Top) + (new Vector2(room.Width, room.Height) - size) / 2;
        _ui.Picture(on, null, paper, new Rect2(IsNative ? at : at.Floor(), size), new Rgba(255, 255, 255, 255), clip, Menu.Scale);
    }

    private RecordId? PaperOf(string screen) => screen switch
    {
        "system" when Model.Kind is MenuKind.Pause or MenuKind.Part => MenuImages.SystemTab,
        "party" => MenuImages.PartyTab,
        "world" => MenuImages.WorldTab,
        "journal" when Model.Kind == MenuKind.Pause && Model.Moving(MenuModels.Journal) > 0 => MenuImages.Book,
        _ => null,
    };

    /// <summary>
    /// The plain colour that's over the whole of its screen, under all the rest, as the pause menu's is over the darkened world. A window that's narrower than the screen has the same past the screen's edges
    /// (<see cref="UiScreen.Beyond"/>).
    /// </summary>
    private Color Behind()
    {
        if (Menu.Opacity <= 0 || Menu.Pieces is not [{ Look.Box: { Fill: { } fill } box }, ..] || box.Corners is not null || box.Feather is not null)
            return Colors.Transparent;
        ref readonly var now = ref Menu.DrawnOf(0);
        if (now.Clip is not null || now.Box.Left > 0 || now.Box.Top > 0 || now.Box.Right < Size.X || now.Box.Bottom < Size.Y)
            return Colors.Transparent;
        var color = UiPainter.Color8(fill);
        return color with { A = color.A * now.Opacity * Menu.Opacity };
    }
}
