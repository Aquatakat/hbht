using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws any menu that's a record (<see cref="MenuRun"/>, docs/systems/menus.md) on a <see cref="UiScreen"/> of the resolution it asks for, in the game and in the editor alike. It
/// says what the menu's pieces say, and holds nothing of what they mean.
/// </summary>
public partial class MenuView : Control
{
    private readonly PluginSet _plugins;
    private readonly UiPainter _ui;
    private readonly UiCanvas _on;
    private readonly bool _keepsPlaces;
    // The screen it can share, and its place there, and one of its own for as long as it isn't as that is.
    private UiScreen? _shared, _own, _only;
    private int _place;

    /// <param name="model">What the menu shows, whose kind says which menu it is.</param>
    /// <param name="menu">The menu, or null for the one the game uses for that kind.</param>
    /// <param name="style">The style that's picked, or null for the first there is.</param>
    /// <param name="keepsPlaces">Whether <see cref="Places"/> is wanted, as the editor does.</param>
    public MenuView(PluginSet plugins, IMenuModel model, MenuRecord? menu = null, MenuStyleRecord? style = null, bool keepsPlaces = false)
    {
        (_plugins, _keepsPlaces) = (plugins, keepsPlaces);
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = $"{model.Kind} menu";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Menu = new MenuRun(plugins, model, menu, style, keepsPlaces);
    }

    /// <summary>The menu, and what it shows.</summary>
    public MenuRun Menu { get; private set; }

    /// <summary>What the menu shows. Another starts the menu afresh, as solid as that one's would be by now.</summary>
    public IMenuModel Model
    {
        get => Menu.Model;
        set
        {
            if (ReferenceEquals(Menu.Model, value))
                return;
            Menu = new MenuRun(_plugins, value, Menu.Menu, Menu.Picked, _keepsPlaces);
            Fit();
            QueueRedraw();
        }
    }

    /// <summary>Whether the menu is drawn at the window's own pixels, which its record says, so that it goes on a screen that's native (<see cref="UiScreen.IsNative"/>).</summary>
    public bool IsNative => Menu.Menu?.Resolution == MenuResolution.Native;

    /// <summary>The screen it's on.</summary>
    public UiScreen? Screen => _own ?? _shared ?? _only;

    /// <summary>
    /// Puts the menu on a screen that it shares with others at the menus' lines. For as long as it's native, or is another height than that screen, it's on one of its own instead, straight over that one.
    /// </summary>
    public void PutOn(UiScreen shared)
    {
        (_shared, _place) = (shared, shared.Canvas.GetChildCount());
        Settle();
    }

    /// <summary>Puts the menu on a screen that has nothing else on it, as the editor's previews are, which is as tall and drawn as the menu says.</summary>
    public void PutAloneOn(UiScreen screen)
    {
        _only = screen;
        screen.Canvas.AddChild(this);
        Settle();
    }

    /// <summary>Shows it as another style has it, once the screen it shares is as that style and the settings have it. It goes on from where it was.</summary>
    public void Restyle(MenuStyleRecord picked)
    {
        Menu.Restyle(picked);
        Settle();
        Fit();
        QueueRedraw();
    }

    /// <summary>Puts it on the screen that it's to be on as it is now.</summary>
    private void Settle()
    {
        if (_only is not null)
            (_only.IsNative, _only.Lines) = (IsNative, Menu.Height);
        if (_shared is null)
            return;
        var needsOwn = IsNative || Menu.Height != _shared.Lines;
        if (needsOwn && _own is null)
        {
            _own = new UiScreen { Name = $"{Name} screen", MouseFilter = MouseFilterEnum.Ignore };
            _own.SetAnchorsPreset(LayoutPreset.FullRect);
            _shared.AddSibling(_own);
        }
        if (needsOwn)
            (_own!.IsNative, _own.Lines, _own.Filter) = (IsNative, Menu.Height, _shared.Filter);
        var on = needsOwn ? _own!.Canvas : _shared.Canvas;
        if (GetParent() != on)
        {
            GetParent()?.RemoveChild(this);
            on.AddChild(this);
            // Under what it was under.
            if (!needsOwn)
                on.MoveChild(this, Math.Min(_place, on.GetChildCount() - 1));
        }
        if (needsOwn)
            return;
        _own?.QueueFree();
        _own = null;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
        {
            Fit();
            QueueRedraw();
        }
    }

    private void Fit()
    {
        if (Size.X > 0 && Size.Y > 0)
            Menu.Resize((int)Size.X, (int)Size.Y);
    }

    public override void _Process(double delta)
    {
        CatchUp();
        _own?.IsResting = Menu.Opacity <= 0 || !Visible;
    }

    /// <summary>The row of one of the menu's lists that's under a point of its screen, or null.</summary>
    public MenuRowPlace? RowAt(Vector2 at)
    {
        CatchUp();
        return Menu.RowAt(at.X, at.Y);
    }

    /// <summary>Where every element is now (<see cref="MenuRun.Places"/>).</summary>
    public IReadOnlyList<MenuPlace> Places
    {
        get
        {
            CatchUp();
            return Menu.Places;
        }
    }

    /// <summary>What's asked of it before its next frame goes by what's there now, as a press since the last may have changed that.</summary>
    private void CatchUp()
    {
        if (Menu.Update())
            QueueRedraw();
    }

    public override void _Draw()
    {
        if (Menu.Opacity <= 0)
            return;
        for (var i = 0; i < Menu.Pieces.Count; i++)
        {
            var piece = Menu.Pieces[i];
            _on.Opacity = Menu.Opacity * piece.Opacity;
            if (piece.Look?.Box is { } box)
                _ui.Box(_on, box, Rect(piece.Box), clip: Cut(piece.Clip));
            else if (piece.Look?.Slices is { } slices)
                _ui.Slices(_on, slices, Rect(piece.Box), clip: Cut(piece.Clip), scale: Menu.Scale);
            var (inside, clip) = (piece.Inside, Cut(piece.ClipInside));
            if (piece.Image is { } image && inside.Right > inside.Left && inside.Bottom > inside.Top)
            {
                if (piece.Look?.Picture is { } picture)
                    _ui.Picture(_on, picture, image, Rect(inside), clip, Menu.Scale);
                else
                    _ui.Image(_on, image, inside.Left, inside.Top, new Vector2I(inside.Right - inside.Left, inside.Bottom - inside.Top), clip: clip, scale: Menu.Scale);
            }
            if (piece.Text is { } text)
                _ui.Text(_on, _ui.Font(piece.Font, piece.FontScale), text, inside.Left, inside.Top, Menu.ColorOf(piece), clip);
        }
    }

    private static Rect2 Rect(ScreenRect r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    private static Rect2I? Cut(ScreenRect? clip) => clip is { } c ? new Rect2I(c.Left, c.Top, Math.Max(c.Right - c.Left, 0), Math.Max(c.Bottom - c.Top, 0)) : null;
}
