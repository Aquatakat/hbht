using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The title screen over the world (<see cref="TitleScreen"/>): the menu used for it (docs/systems/menus.md#the-title-and-the-short-pause), which has the logo and PRESS START over the fly-through's scenery, and in that the
/// intro cards on black, which are the game's own (<see cref="CardsView"/>), and the System tab's menus (<see cref="SystemMenusView"/>). The session steps the title; this draws what each tick left (<see cref="Draw"/>).
/// </summary>
public partial class TitleLayer : CanvasLayer
{
    private readonly UiScreen _screen = new() { ForwardsMouse = true };
    private readonly ColorRect _black = new() { Name = "Cards' black", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly ColorRect _fade = new() { Name = "Fade", Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly MenuView _frame;
    private readonly CardsView _cards;
    private readonly SystemMenusView _system;
    private readonly MenusOver _over;

    public TitleLayer(PluginSet plugins, Models models, ButtonPrompts prompts)
    {
        Name = "Title";
        // Over the cinematic's and the credits' layers: nothing else shows while the title does.
        Layer = PauseMenuView.MenuLayer + 2;
        Visible = false;
        _black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_black);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _frame = new MenuView(plugins, TitleModel.None, prompts: prompts);
        _frame.PutAloneOn(_screen);
        _frame.Host("cards", _cards = new CardsView(plugins, models));
        _system = new SystemMenusView(plugins, prompts);
        _frame.Host("system", _system.Tab);
        _screen.Canvas.AddChild(new Clicks(_frame));
        _over = new MenusOver(plugins, _screen, _frame, prompts);
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_fade);
    }

    /// <summary>The UI screen the title is on.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Shows the title the session has started: its cards on black, or the title over the scenery.</summary>
    public void Show(TitleScreen title)
    {
        _frame.Model = new TitleModel(title);
        Visible = true;
        Draw(title);
    }

    /// <summary>Draws the tick the session stepped: the card at its alpha, or the logo, PRESS START and the menu, and the fade out as it ends.</summary>
    public void Draw(TitleScreen title)
    {
        _black.Visible = title.Phase == TitlePhase.Cards;
        _fade.Color = new Color(0, 0, 0, 1 - title.Brightness);
        Redraw();
    }

    /// <summary>The title has ended: the layer hides, and shows nothing of it.</summary>
    public void End()
    {
        Visible = false;
        _frame.Model = TitleModel.None;
        Redraw();
    }

    /// <summary>Has it be as another style has it.</summary>
    public void Restyle(MenuStyleRecord style, UiFilter filter)
    {
        _screen.Filter = filter;
        _over.Restyle(style);
    }

    /// <summary>Draws again at once what a press changed.</summary>
    public void Redraw()
    {
        var title = ((TitleModel)_frame.Model).Title;
        _cards.Show(title?.Cards);
        _system.Show(title?.Menu);
        _over.Show(title?.Menu?.Popup);
    }

    /// <summary>
    /// What takes the mouse until the menu is up (docs/systems/ui.md#input): a click is what the title's menu says, or A, which skips a card as it can be skipped and brings the list up.
    /// </summary>
    private sealed partial class Clicks : Control
    {
        private readonly MenuView _title;

        public Clicks(MenuView title)
        {
            (_title, MouseFilter) = (title, MouseFilterEnum.Pass);
            SetAnchorsPreset(LayoutPreset.FullRect);
        }

        // It's under the menu's own, which is only there once this has nothing to take.
        public override bool _HasPoint(Vector2 point) => ((TitleModel)_title.Model).Title is { Menu: null };

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is not InputEventMouse mouse)
                return;
            var at = (InputEventMouse)mouse.Duplicate();
            at.Position = _title.Screen!.ToWindow(mouse.Position);
            if (MenuPointer.For(_title, _ => Pointed.Row).Take(_title, at))
                AcceptEvent();
        }
    }

    /// <summary>
    /// The cards before the title, in the 320 × 240 frame at the screen's centre. They're the game's own, as one is a scene that a camera goes round.
    /// </summary>
    private sealed partial class CardsView : Control
    {
        private const int FrameWidth = UiFrame.Width, FrameHeight = UiFrame.Height;

        private readonly PluginSet _plugins;
        private readonly UiPainter _ui;
        private readonly UiCanvas _on;
        private readonly SceneCardView _scene;
        private IntroCards? _shown;

        public CardsView(PluginSet plugins, Models models)
        {
            (_plugins, _ui, _on, MouseFilter) = (plugins, UiPainter.For(plugins), new UiCanvas(this), MouseFilterEnum.Ignore);
            // The N64 logo's scene, under its caption.
            AddChild(_scene = new SceneCardView(models) { Visible = false, ShowBehindParent = true });
        }

        public void Show(IntroCards? cards)
        {
            if (cards is null && _shown is null)
                return;
            _shown = cards;
            var scene = cards?.Card as SceneCard;
            _scene.Visible = scene is not null;
            if (scene is not null)
                _scene.Pose(scene, cards!.SceneAngle, cards.Alpha, UiScreen.FrameOrigin((Vector2I)Size));
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationResized)
                QueueRedraw();
        }

        public override void _Draw()
        {
            if (_shown is not { Ended: false } cards)
                return;
            _on.SetTransform(UiScreen.FrameOrigin((Vector2I)Size));
            Card(cards);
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
