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
    private readonly MenuSceneViews _scenes;
    private readonly bool _ownsModels;
    private Models? _models;
    // Whether the screen is only this menu's, and is as the menu says.
    private bool _isAlone;
    // What it's drawn on, in order, where that isn't all this one: those in use, and then any that were.
    private readonly List<MenuSheet> _sheets = [];
    private readonly MenuPictures _pictures = new();

    /// <param name="model">What the menu shows, whose kind says which menu it is.</param>
    /// <param name="menu">The menu, or null for the one the game uses for that kind.</param>
    /// <param name="style">The style that's picked, or null for the first there is.</param>
    /// <param name="keepsPlaces">Whether <see cref="Places"/> is wanted, as the editor does.</param>
    /// <param name="prompts">Which buttons its texts show, or null for the keyboard's by default.</param>
    /// <param name="models">What makes its 3D scenes, or null for one of its own if it has any.</param>
    public MenuView(PluginSet plugins, IMenuModel model, MenuRecord? menu = null, MenuStyleRecord? style = null, bool keepsPlaces = false, ButtonPrompts? prompts = null, Models? models = null)
    {
        (_plugins, _keepsPlaces) = (plugins, keepsPlaces);
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = $"{model.Kind} menu";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        (_models, _ownsModels) = (models, models is null);
        _scenes = new MenuSceneViews(this, plugins, () => _models ??= new Models(plugins), PixelsOfAUnit, () => Menu!.Scale);
        Menu = new MenuRun(plugins, model, menu, style, keepsPlaces, prompts) { Scenes = _scenes };
    }

    /// <summary>How many of the screen's pixels one of the menu's units is, across and down.</summary>
    private Vector2 PixelsOfAUnit() => GetViewport() is SubViewport ? (GetViewportTransform() * GetGlobalTransform()).Scale : Vector2.One;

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
            Menu = new MenuRun(_plugins, value, Menu.Menu, Menu.Picked, _keepsPlaces, Menu.Prompts) { Scenes = _scenes };
            Fit();
            QueueRedraw();
        }
    }

    /// <summary>Whether the menu is drawn at the window's own pixels, which its record says, so that it goes on a screen that's native (<see cref="UiScreen.IsNative"/>).</summary>
    public bool IsNative => Menu.Menu?.Resolution == MenuResolution.Native;

    /// <summary>The screen it's on.</summary>
    public UiScreen? Screen { get; internal set; }

    /// <summary>Whether its screen is only its own, and is as tall and drawn as it says (<see cref="PutAloneOn"/>).</summary>
    public bool IsAlone => _isAlone;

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
        foreach (var tab in _hosted.Values.OfType<MenuTab>())
            tab.Restyle(picked);
        Settle();
        Fit();
        QueueRedraw();
    }

    /// <summary>Shows it as another record of the same kind has it, from where it was (<see cref="MenuRun.Reshape"/>).</summary>
    /// <param name="scrolled">Where its lists are to be, or null for where they are.</param>
    public void Reshape(MenuRecord menu, IReadOnlyList<MenuScrolled>? scrolled = null)
    {
        Menu.Reshape(menu, scrolled);
        Settle();
        Fit();
        QueueRedraw();
    }

    /// <summary>Goes on with what another view of the same menu shows, from where that is, which is to have another model next.</summary>
    public void TakeOver(MenuView other)
    {
        Menu = other.Menu;
        Menu.Scenes = _scenes;
        Fit();
        QueueRedraw();
    }

    private void Settle()
    {
        if (_isAlone)
            (Screen!.IsNative, Screen.Lines) = (IsNative || _hosted.Values.OfType<MenuTab>().Any(t => t.IsNative), Menu.Height);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete && _ownsModels)
            _models?.Dispose();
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
        DrawWaiting();
        CatchUp();
        if (_pictures.IsWaiting)
            QueueRedraw();
    }

    /// <summary>Reads its 3D scenes now, where the first draw of each would halt the game for as long as that takes.</summary>
    public void LoadScenes()
    {
        foreach (var scene in Menu.ScenesUsed)
            (_models ??= new Models(_plugins)).Instantiate(scene)?.Free();
    }

    /// <summary>A point of the window, as a mouse event gives it, in the menu's own units, wherever on its screen it is and however large.</summary>
    public Vector2 FromWindow(Vector2 point) => GetGlobalTransform().AffineInverse() * Screen!.ToCanvas(point);

    /// <summary>The row of one of the menu's lists that's under a point of it, or null.</summary>
    public MenuRowPlace? RowAt(Vector2 at)
    {
        CatchUp();
        return Menu.RowAt(at.X, at.Y);
    }

    /// <summary>Whether a row of a list's is anywhere in it (<see cref="MenuRun.Has"/>).</summary>
    public bool Has(string list, int row)
    {
        CatchUp();
        return Menu.Has(list, row);
    }

    /// <summary>What a press on a point of it asks for, or null.</summary>
    public MenuPress? PressAt(Vector2 at)
    {
        CatchUp();
        return Menu.PressAt(at.X, at.Y);
    }

    /// <summary>Turns the wheel over a point of it (<see cref="MenuRun.Turn"/>). Whether a list went anywhere, whether there's one there that scrolls, and where that has its cursor go.</summary>
    public bool Turn(Vector2 at, int notches, out bool isList, out MenuCarried? carried)
    {
        CatchUp();
        isList = Menu.ScrollsAt(at.X, at.Y);
        if (!Menu.Turn(at.X, at.Y, notches, out carried))
            return false;
        // It has been laid out again for that.
        _scenes.LetGo(Menu.Pieces);
        QueueRedraw();
        return true;
    }

    /// <summary>Turns the list that the cursor moves in, with no pointer on it (<see cref="MenuRun.TurnUsed"/>).</summary>
    public bool TurnUsed(int notches, out MenuCarried? carried)
    {
        CatchUp();
        return Menu.TurnUsed(notches, out carried);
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
        if (!Menu.Update())
            return;
        _scenes.LetGo(Menu.Pieces);
        QueueRedraw();
    }

    // The sheets are put up as it's drawn, since they can't be as it goes into the tree, which is when it's first told its size.
    public override void _Draw()
    {
        // One in another's screen is given its size as that's drawn, after this was last laid out.
        if (Menu.Update())
            _scenes.LetGo(Menu.Pieces);
        if (_isAlone)
            Screen!.Beyond = Behind();
        _pictures.Look(Menu);
        foreach (var image in _pictures.Left)
            _ui.Images.Forget(image);
        if (!Arrange())
            DrawPieces(_on, 0, Menu.Pieces.Count, Menu.Opacity);
    }

    /// <summary>Has what's drawn on as many sheets as it takes, or on none where this one will do. Whether it takes any.</summary>
    private bool Arrange()
    {
        var isSplit = Menu.Opacity > 0 && (_hosted.Count > 0 || Menu.Pieces.Any(p => p.Group is not null));
        var used = 0;
        for (var from = 0; isSplit && from < Menu.Pieces.Count;)
        {
            var group = Menu.Pieces[from].Group;
            var to = from + 1;
            while (to < Menu.Pieces.Count && Menu.Pieces[to].Group == group)
                to++;
            if (used == _sheets.Count)
            {
                _sheets.Add(new MenuSheet(this));
                AddChild(_sheets[used]);
            }
            _sheets[used++].Take(from, to, group);
            from = to;
        }
        for (; used < _sheets.Count; used++)
            _sheets[used].Visible = false;
        return isSplit;
    }

    /// <summary>Draws some of the menu's pieces.</summary>
    /// <param name="opacity">How solid they are, but for their own.</param>
    internal void DrawPieces(UiCanvas on, int from, int to, float opacity)
    {
        for (var i = from; i < Math.Min(to, Menu.Pieces.Count); i++)
        {
            var piece = Menu.Pieces[i];
            ref readonly var now = ref Menu.DrawnOf(i);
            on.Opacity = opacity * now.Opacity;
            if (on.Opacity <= 0)
                continue;
            if (piece.Look?.Box is { } box)
                _ui.Box(on, now.Fill is { } filled ? box with { Fill = filled } : box, Rect(now.Box), clip: Cut(now.Clip));
            else if (now.Fill is { } fill)
                UiPainter.Fill(on, Rect(now.Box), fill, Cut(now.Clip));
            else if (piece.Look?.Slices is { } slices)
                _ui.Slices(on, slices, Rect(now.Box), clip: Cut(now.Clip), scale: Menu.Scale);
            var clip = Cut(now.ClipInside);
            if (piece.Image is { } image)
            {
                var isRead = image.Namespace == RecordId.EngineNamespace;
                if (isRead && _pictures.Has(image))
                    _ui.Images.Know(image, Menu.Model.FileOf(image));
                if (!isRead || _pictures.Has(image))
                    _ui.Picture(on, piece.Look?.Picture, image, Rect(now.Image), now.Tint, clip, Menu.Scale, now.Turn);
            }
            if (piece.Scene is { } scene && _scenes.Of(scene) is { } view)
                on.Port(view.Port.GetTexture(), new Rect2(now.Inside.Left + view.Shift, now.Inside.Top, view.Size), clip is { } cut ? cut.Intersection(Rect(now.Inside)) : null);
            if (piece.Screen is { } screen)
                StandIn(on, screen, now.Inside, clip);
            foreach (var part in MenuRun.MapOf(piece))
                _ui.Picture(on, null, part.Image, Rect(part.Place), part.Color, Cut(now.ClipInside is { } within ? within.Within(now.Inside) : now.Inside), Menu.Scale);
            if (piece.Text is { } text)
                Text(on, piece, text, new Vector2(now.Inside.Left, now.Inside.Top), clip);
        }
    }

    /// <summary>A piece's text from a corner, which goes on whole pixels of the menus', or with a native menu's on those of the window that are nearest.</summary>
    private void Text(UiCanvas on, MenuPiece piece, TextRun text, Vector2 at, Rect2? clip)
    {
        var whole = (Vector2I)at.Floor();
        var past = IsNative ? at - whole : Vector2.Zero;
        if (past != Vector2.Zero)
        {
            on.SetTransform(past);
            clip = clip is { } cut ? cut with { Position = cut.Position - past } : null;
        }
        var color = Menu.ColorOf(piece);
        if (piece.Look?.Shadow is { } shadow)
            _ui.Text(on, _ui.Font(piece.Font, piece.FontScale), text, whole.X + shadow.X, whole.Y + shadow.Y, shadow.Color with { A = (byte)(shadow.Color.A * color.A / 255) }, clip, isPlain: true);
        _ui.Text(on, _ui.Font(piece.Font, piece.FontScale), text, whole.X, whole.Y, color, clip);
        for (var i = 0; i < text.Insets.Count; i++)
            Button(on, piece.Buttons[text.Insets[i].Inset], whole.X + text.Insets[i].X, whole.Y + text.Insets[i].Y, color, clip);
        if (past != Vector2.Zero)
            on.SetTransform(Vector2.Zero);
    }

    /// <summary>A button in a text of a colour, as solid as that is.</summary>
    private void Button(UiCanvas on, MenuButton button, int x, int y, Rgba color, Rect2? clip)
    {
        var rect = new Rect2(x, y, button.Width, button.Height);
        if (button.Image is { } image)
        {
            _ui.Picture(on, null, image, rect, new Rgba(255, 255, 255, color.A), clip);
            return;
        }
        var name = button.Color is { } own ? own with { A = (byte)(own.A * color.A / 255) } : color;
        if (button.Cap?.Box is { } box)
            _ui.Box(on, box, rect, color.A / 255f, clip);
        else if (button.Cap?.Slices is { } slices)
            _ui.Slices(on, slices, rect, new Rgba(255, 255, 255, color.A), clip, Menu.Scale);
        else if (button.Cap is null)
            _ui.Box(on, button.PlainBox(name), rect, clip: clip);
        if (button.Text is { } text)
            _ui.Text(on, _ui.Font(button.Font, button.FontScale), text, x + button.TextX, y + button.TextY, name, clip);
    }

    private static Rect2 Rect(MenuRect r) => new(r.Left, r.Top, r.Width, r.Height);

    private static Rect2? Cut(MenuRect? clip) => clip is { } c ? new Rect2(c.Left, c.Top, Math.Max(c.Width, 0), Math.Max(c.Height, 0)) : null;
}
