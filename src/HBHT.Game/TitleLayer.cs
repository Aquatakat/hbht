using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The title screen over the world (<see cref="TitleScreen"/>): the intro cards on black, then over the fly-through's scenery the logo
/// and PRESS START, and the menu, the System tab's pages on their feathered boxes (<see cref="SystemTabView"/> in the title's style).
/// All of it is drawn in the original's 320 × 240 frame at the centre of a UI screen of its own, so it shrinks with the Menu Style
/// setting as the menus do. The session steps the title; this draws what each tick left (<see cref="Draw"/>).
/// </summary>
public partial class TitleLayer : CanvasLayer
{
    private readonly UiScreen _screen = new() { ForwardsMouse = true };
    private readonly ColorRect _black = new() { Name = "Cards' black", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly ColorRect _fade = new() { Name = "Fade", Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly TitleView _view;
    private readonly SceneCardView _logo;
    private readonly Control _views = new() { Name = "Views", MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly MenusOver _over;
    private SystemTabView? _menu;
    private readonly PluginSet _plugins;

    public TitleLayer(PluginSet plugins, Models models, ButtonPrompts? prompts = null)
    {
        _plugins = plugins;
        Name = "Title";
        // Over the cinematic's and the credits' layers: nothing else shows while the title does.
        Layer = PauseMenuView.MenuLayer + 2;
        Visible = false;
        _black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_black);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        // The N64 logo's scene, over its caption.
        _logo = new SceneCardView(models) { Visible = false };
        _views.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _views.AddChild(_logo);
        _view = new TitleView(plugins);
        _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _views.AddChild(_view);
        _over = new MenusOver(plugins, _screen, _views, prompts);
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_fade);
    }

    /// <summary>The UI screen the title is on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Shows the title the session has started: its cards on black, or the title over the scenery.</summary>
    public void Show(TitleScreen title)
    {
        _view.Title = title;
        Visible = true;
        Draw(title);
    }

    /// <summary>Draws the tick the session stepped: the card at its alpha, or the logo, PRESS START and the menu, and the fade out as it ends.</summary>
    public void Draw(TitleScreen title)
    {
        _view.Title = title;
        _black.Visible = title.Phase == TitlePhase.Cards;
        var cards = title.Cards;
        var scene = cards?.Card as SceneCard;
        _logo.Visible = scene is not null;
        if (scene is not null)
            _logo.Pose(scene, cards!.SceneAngle, cards.Alpha, _view.Origin);
        if (title.Menu is { } menu)
        {
            if (_menu is null)
            {
                _menu = new SystemTabView(_plugins, menu);
                _views.AddChild(_menu);
            }
            _menu.Menu = menu;
            _menu.QueueRedraw();
        }
        _over.Show(title.Menu?.Popup);
        _fade.Color = new Color(0, 0, 0, 1 - title.Brightness);
        _view.QueueRedraw();
    }

    /// <summary>The title has ended: the layer hides, and the menu's view goes with this title's menu.</summary>
    public void End()
    {
        Visible = false;
        _view.Title = null;
        _logo.Visible = false;
        _menu?.QueueFree();
        _menu = null;
        _over.Show(null);
    }

    /// <summary>Shows its popups as another style has them, once the screen is as that and the settings have it.</summary>
    public void Restyle(MenuStyleRecord style) => _over.Restyle(style);

    /// <summary>Draws again at once what a press changed.</summary>
    public void Redraw()
    {
        _view.QueueRedraw();
        _menu?.QueueRedraw();
        _over.Show(_view.Title?.Menu?.Popup);
    }

    /// <summary>The cards and the logo, in the 320 × 240 frame at the screen's centre.</summary>
    private sealed partial class TitleView : Control
    {
        private const int FrameWidth = UiFrame.Width, FrameHeight = UiFrame.Height;

        private readonly PluginSet _plugins;
        private readonly UiPainter _ui;
        private readonly UiCanvas _on;

        public TitleView(PluginSet plugins)
        {
            _plugins = plugins;
            _ui = UiPainter.For(plugins);
            _on = new UiCanvas(this);
        }

        public TitleScreen? Title { get; set; }

        /// <summary>Where the frame's corner is on the screen.</summary>
        public Vector2I Origin => UiScreen.FrameOrigin((Vector2I)Size);

        public override void _Ready() => MouseFilter = MouseFilterEnum.Pass;

        public override void _Notification(int what)
        {
            if (what == NotificationResized)
                QueueRedraw();
        }

        /// <summary>
        /// A click on a card or on PRESS START is A (docs/systems/ui.md#input), which skips a card as it can be skipped and brings the list up; the
        /// list's own view, over this one, takes the clicks once it's up.
        /// </summary>
        public override void _GuiInput(InputEvent @event)
        {
            if (!UiPointer.Clicked(@event) || Title is not { Menu: null })
                return;
            UiPointer.Accept();
            AcceptEvent();
        }

        public override void _Draw()
        {
            if (Title is not { } title)
                return;
            _on.SetTransform(Origin);
            if (title.Cards is { Ended: false } cards)
                Card(cards);
            else if (title.LogoAlpha > 0)
                Logo(title);
        }

        /// <summary>
        /// A card at its fade: an image centred, white at the fade's alpha (<c>Title.DrawCardImage</c>, <c>0x8001b778</c>); a text's
        /// lines, every byte of their colour the alpha; or a scene's caption under it, the scene drawn by its own view.
        /// </summary>
        private void Card(IntroCards cards)
        {
            var a = (byte)cards.Alpha;
            if (a == 0)
                return;
            switch (cards.Card)
            {
                case ImageCard image:
                    Centred(image.Image, new Rgba(255, 255, 255, a));
                    break;
                case SceneCard { CaptionImage: { } caption }:
                    _ui.Image(_on, caption, FrameWidth / 2 - _ui.Size(caption).X / 2, IntroCards.CaptionTop, color: new Rgba(a, a, a, a));
                    break;
                case TextCard text:
                    Lines(text, new Rgba(a, a, a, a));
                    break;
            }
        }

        /// <summary>A text's lines (<c>Title.CardLegal</c>, <c>0x8001b9bc</c>), each centred, in paragraphs.</summary>
        private void Lines(TextCard text, Rgba color)
        {
            var lines = _plugins.TryGet<StringsRecord>(text.Strings)?.Lines ?? [];
            var y = IntroCards.TextTop;
            for (var i = 0; i < lines.Count; i++)
            {
                _ui.Text(_on, _ui.Slim, lines[i], (FrameWidth - _ui.Slim.Width(lines[i])) / 2, y, color);
                y += IntroCards.TextPitch + (text.GapsAfter?.Contains(i) == true ? IntroCards.TextGap : 0);
            }
        }

        /// <summary>The logo's shadow, the logo over it, and PRESS START while it blinks on, all at the logo's alpha.</summary>
        private void Logo(TitleScreen title)
        {
            var color = new Rgba(255, 255, 255, (byte)title.LogoAlpha);
            _ui.Image(_on, TitleScreen.LogoShadow, TitleScreen.LogoShadowAt.X, TitleScreen.LogoShadowAt.Y, color: color);
            _ui.Image(_on, TitleScreen.Logo, TitleScreen.LogoAt.X, TitleScreen.LogoAt.Y, color: color);
            if (title.PressStartShown && title.Menu is null)
                _ui.Image(_on, TitleScreen.PressStart, TitleScreen.PressStartAt.X, TitleScreen.PressStartAt.Y, color: color);
        }

        private void Centred(RecordId image, Rgba color)
        {
            var size = _ui.Size(image);
            _ui.Image(_on, image, (FrameWidth - size.X) / 2, (FrameHeight - size.Y) / 2, color: color);
        }
    }

    /// <summary>
    /// A scene's card, the N64 logo's (<c>Title.CardN64</c>, <c>0x8001bba8</c>): its scene in a world of its own, seen from a camera going
    /// round it, looking at its origin, with 1.0's 45° and planes of 1 and 256, tinted by the fade. It's drawn in
    /// the frame on the title's UI screen, so it shrinks with the menus.
    /// </summary>
    private sealed partial class SceneCardView : SubViewportContainer
    {
        private readonly SubViewport _viewport = new() { OwnWorld3D = true, HandleInputLocally = false, Size = new Vector2I(UiFrame.Width, UiFrame.Height) };
        private readonly Camera3D _camera = new() { Fov = 45, Near = 1, Far = 256 };
        private readonly Models _models;
        private Node3D? _scene;
        private RecordId? _shown;
        private OwnLights? _lights;

        public SceneCardView(Models models)
        {
            _models = models;
            Name = "Card's scene";
            Stretch = true;
            MouseFilter = MouseFilterEnum.Ignore;
            Size = new Vector2(UiFrame.Width, UiFrame.Height);
            var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black };
            OnScreenOutput.Apply(environment);
            _viewport.AddChild(new WorldEnvironment { Environment = environment });
            _viewport.AddChild(_camera);
            AddChild(_viewport);
        }

        /// <summary>The camera at its angle round the card's scene, the scene tinted by the card's alpha, and the view at the frame's corner.</summary>
        public void Pose(SceneCard card, float degrees, int alpha, Vector2I origin)
        {
            if (_shown != card.Scene)
            {
                _shown = card.Scene;
                _scene?.QueueFree();
                (_scene, _lights) = (_models.Instantiate(card.Scene), null);
                if (_scene is { } scene)
                {
                    _viewport.AddChild(scene);
                    if (_models.Glb(card.Scene) is { } glb)
                        _lights = new OwnLights(scene, glb.Extras);
                    _camera.MakeCurrent();
                }
            }
            var angle = Mathf.DegToRad(degrees);
            _camera.LookAtFromPosition(new Vector3(Mathf.Sin(angle) * card.Distance, card.Height, Mathf.Cos(angle) * card.Distance),
                Vector3.Zero, Vector3.Up);
            _lights?.Apply();
            var shade = alpha / 255f;
            Modulate = new Color(shade, shade, shade);
            Position = origin;
            Size = new Vector2(UiFrame.Width, UiFrame.Height);
        }
    }
}
