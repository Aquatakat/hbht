using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The credits over everything (game mode 0x13, <c>Credits.Frame</c>, <c>0x8001f648</c>): a black screen, and on it the
/// lines of <see cref="CreditsRoll"/>, each centred across, by the menu looks <c>credits_heading</c>, <c>credits_name</c> and <c>credits_end</c>. The session steps the roll a tick at a time
/// and carries out its end (<see cref="Core.GameSession.Credits"/>); this draws it.
/// </summary>
public partial class CreditsLayer : CanvasLayer
{
    private readonly UiScreen _screen = new();
    private readonly CreditsView _view;

    public CreditsLayer(PluginSet plugins)
    {
        Name = "Credits";
        Layer = PauseMenuView.MenuLayer + 1;
        Visible = false;
        var backdrop = new ColorRect { Name = "Backdrop", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _view = new CreditsView(plugins);
        _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _screen.Canvas.AddChild(_view);
    }

    /// <summary>The UI screen the credits are on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Shows the black screen the credits roll on.</summary>
    public void Play() => Visible = true;

    /// <summary>Draws the roll as the session's tick left it.</summary>
    public void Draw(CreditsRoll? roll)
    {
        _view.Roll = roll;
        _view.QueueRedraw();
    }

    /// <summary>The credits have ended: the layer hides.</summary>
    public void End()
    {
        _view.Roll = null;
        Visible = false;
    }

    private sealed partial class CreditsView : Control
    {
        private readonly UiPainter _ui;
        private readonly PluginSet _plugins;
        private readonly UiCanvas _on;

        public CreditsView(PluginSet plugins)
        {
            (_ui, _plugins) = (UiPainter.For(plugins), plugins);
            _on = new UiCanvas(this);
        }

        public CreditsRoll? Roll { get; set; }

        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            if (Roll is null)
                return;
            var width = (int)Size.X;
            foreach (var line in Roll.Lines)
            {
                var look = LookOf(line.Part);
                var font = _ui.Font(look);
                // The core has the lines as tall as 1.0's font. In a taller one a card is as much taller about its middle.
                var y = font.LineHeight == CreditsRoll.LineHeight ? line.Y : (int)MathF.Floor((line.Middle + (2 * line.Y - line.Middle) * (float)font.LineHeight / CreditsRoll.LineHeight) / 2);
                _ui.Words(_on, look, line.Text, (width - font.Width(line.Text)) / 2, y, line.Alpha / 255f);
            }
        }

        private MenuLookRecord LookOf(CreditsPart part)
        {
            var id = part switch { CreditsPart.Heading => MenuLooks.CreditsHeading, CreditsPart.Name => MenuLooks.CreditsName, _ => MenuLooks.CreditsEnd };
            return _plugins.TryGet<MenuLookRecord>(id) ?? new MenuLookRecord(id);
        }
    }
}
