using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;
using MenuButton = HBHT.Core.Menus.MenuButton;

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
    // Whether the screen is only this menu's, and is as the menu says.
    private bool _isAlone;

    /// <param name="model">What the menu shows, whose kind says which menu it is.</param>
    /// <param name="menu">The menu, or null for the one the game uses for that kind.</param>
    /// <param name="style">The style that's picked, or null for the first there is.</param>
    /// <param name="keepsPlaces">Whether <see cref="Places"/> is wanted, as the editor does.</param>
    /// <param name="prompts">Which buttons its texts show, or null for the keyboard's by default.</param>
    public MenuView(PluginSet plugins, IMenuModel model, MenuRecord? menu = null, MenuStyleRecord? style = null, bool keepsPlaces = false, ButtonPrompts? prompts = null)
    {
        (_plugins, _keepsPlaces) = (plugins, keepsPlaces);
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = $"{model.Kind} menu";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Menu = new MenuRun(plugins, model, menu, style, keepsPlaces, prompts);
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
            Menu = new MenuRun(_plugins, value, Menu.Menu, Menu.Picked, _keepsPlaces, Menu.Prompts);
            Fit();
            QueueRedraw();
        }
    }

    /// <summary>Whether the menu is drawn at the window's own pixels, which its record says, so that it goes on a screen that's native (<see cref="UiScreen.IsNative"/>).</summary>
    public bool IsNative => Menu.Menu?.Resolution == MenuResolution.Native;

    /// <summary>The screen it's on.</summary>
    public UiScreen? Screen { get; internal set; }

    /// <summary>What it's cut to, in its screen's pixels, by what it's shown in, or null.</summary>
    public Rect2? Within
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

    /// <summary>Puts the menu on a screen that has nothing else on it, as the editor's previews are, which is as tall and drawn as the menu says.</summary>
    public void PutAloneOn(UiScreen screen)
    {
        (Screen, _isAlone) = (screen, true);
        screen.Canvas.AddChild(this);
        Settle();
    }

    /// <summary>Shows it as another style has it. It goes on from where it was. One that's among others is put on its screen by them (<see cref="UiLayers.Restyle"/>).</summary>
    public void Restyle(MenuStyleRecord picked)
    {
        Menu.Restyle(picked);
        Settle();
        Fit();
        QueueRedraw();
    }

    /// <summary>Goes on with what another view of the same menu shows, from where that is, which is to have another model next.</summary>
    public void TakeOver(MenuView other)
    {
        Menu = other.Menu;
        Fit();
        QueueRedraw();
    }

    private void Settle()
    {
        if (_isAlone)
            (Screen!.IsNative, Screen.Lines) = (IsNative, Menu.Height);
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

    public override void _Process(double delta) => CatchUp();

    /// <summary>The row of one of the menu's lists that's under a point of its screen, or null.</summary>
    public MenuRowPlace? RowAt(Vector2 at)
    {
        CatchUp();
        return Menu.RowAt(at.X, at.Y);
    }

    /// <summary>What a press on a point of its screen asks for, or null.</summary>
    public MenuPress? PressAt(Vector2 at)
    {
        CatchUp();
        return Menu.PressAt(at.X, at.Y);
    }

    /// <summary>Turns the wheel over a point of its screen (<see cref="MenuRun.Turn"/>). Whether a list went anywhere, whether there's one there that scrolls, and where that has its cursor go.</summary>
    public bool Turn(Vector2 at, int notches, out bool isList, out MenuCarried? carried)
    {
        CatchUp();
        isList = Menu.ScrollsAt(at.X, at.Y);
        return Menu.Turn(at.X, at.Y, notches, out carried);
    }

    /// <summary>Turns a list by its name, with no pointer on it.</summary>
    public bool Turn(string list, int notches, out MenuCarried? carried)
    {
        CatchUp();
        return Menu.Turn(list, notches, out carried);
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
            ref readonly var now = ref Menu.DrawnOf(i);
            _on.Opacity = Menu.Opacity * now.Opacity;
            if (_on.Opacity <= 0)
                continue;
            if (piece.Look?.Box is { } box)
                _ui.Box(_on, box, Rect(now.Box), clip: Cut(now.Clip));
            else if (piece.Look?.Slices is { } slices)
                _ui.Slices(_on, slices, Rect(now.Box), clip: Cut(now.Clip), scale: Menu.Scale);
            var clip = Cut(now.ClipInside);
            if (piece.Image is { } image)
                _ui.Picture(_on, piece.Look?.Picture, image, Rect(now.Image), now.Tint, clip, Menu.Scale, now.Turn);
            foreach (var part in MenuRun.MapOf(piece))
                _ui.Picture(_on, null, part.Image, Rect(part.Place), part.Color, Cut(now.ClipInside is { } within ? within.Within(now.Inside) : now.Inside), Menu.Scale);
            if (piece.Text is { } text)
                Text(piece, text, new Vector2(now.Inside.Left, now.Inside.Top), clip);
        }
    }

    /// <summary>A piece's text from a corner, which goes on whole pixels of the menus', or with a native menu's on those of the window that are nearest.</summary>
    private void Text(MenuPiece piece, TextRun text, Vector2 at, Rect2? clip)
    {
        var whole = (Vector2I)at.Floor();
        var past = IsNative ? at - whole : Vector2.Zero;
        if (past != Vector2.Zero)
        {
            _on.SetTransform(past);
            clip = clip is { } cut ? cut with { Position = cut.Position - past } : null;
        }
        var color = Menu.ColorOf(piece);
        if (piece.Look?.Shadow is { } shadow)
            _ui.Text(_on, _ui.Font(piece.Font, piece.FontScale), text, whole.X + shadow.X, whole.Y + shadow.Y, shadow.Color with { A = (byte)(shadow.Color.A * color.A / 255) }, clip, isPlain: true);
        _ui.Text(_on, _ui.Font(piece.Font, piece.FontScale), text, whole.X, whole.Y, color, clip);
        for (var i = 0; i < text.Insets.Count; i++)
            Button(piece.Buttons[text.Insets[i].Inset], whole.X + text.Insets[i].X, whole.Y + text.Insets[i].Y, color, clip);
        if (past != Vector2.Zero)
            _on.SetTransform(Vector2.Zero);
    }

    /// <summary>A button in a text of a colour, as solid as that is.</summary>
    private void Button(MenuButton button, int x, int y, Rgba color, Rect2? clip)
    {
        var rect = new Rect2(x, y, button.Width, button.Height);
        if (button.Image is { } image)
        {
            _ui.Picture(_on, null, image, rect, new Rgba(255, 255, 255, color.A), clip);
            return;
        }
        var name = button.Color is { } own ? own with { A = (byte)(own.A * color.A / 255) } : color;
        if (button.Cap?.Box is { } box)
            _ui.Box(_on, box, rect, color.A / 255f, clip);
        else if (button.Cap?.Slices is { } slices)
            _ui.Slices(_on, slices, rect, new Rgba(255, 255, 255, color.A), clip, Menu.Scale);
        else if (button.Cap is null)
            _ui.Box(_on, button.PlainBox(name), rect, clip: clip);
        if (button.Text is { } text)
            _ui.Text(_on, _ui.Font(button.Font, button.FontScale), text, x + button.TextX, y + button.TextY, name, clip);
    }

    private static Rect2 Rect(MenuRect r) => new(r.Left, r.Top, r.Width, r.Height);

    private Rect2? Cut(MenuRect? clip)
    {
        if (clip is not { } c)
            return Within;
        var its = new Rect2(c.Left, c.Top, Math.Max(c.Width, 0), Math.Max(c.Height, 0));
        return Within is { } within ? its.Intersection(within) : its;
    }
}
