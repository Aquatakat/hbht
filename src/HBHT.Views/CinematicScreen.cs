using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A cinematic's picture, as the game shows it and the editor's timeline does: the shot (<see cref="CinematicView"/>), the caption box on a UI screen of its own, and the fade over both, as the
/// original draws them (<c>Cinematic.DrawShot</c>, <c>0x80053d94</c>, then <c>Cinematic.StepFades</c>). All three are framed to the cinematic's aspect ratio, 4:3 for the original's, with black
/// beside or above and below, since the sets end beyond the console's screen.
/// </summary>
public partial class CinematicScreen : Control
{
    private readonly CinematicView _view;
    private readonly UiScreen _screen = new();
    private readonly CaptionView _captions;
    private readonly ColorRect _fade = new() { Name = "Fade", Color = Colors.Transparent, MouseFilter = MouseFilterEnum.Ignore };
    private readonly AspectRatioContainer _frame = new()
    {
        Name = "Frame",
        StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    /// <param name="isSmoothed">Whether the camera is smoothed between ticks, as in play. Where any tick may come after any other, it stands on each.</param>
    public CinematicScreen(PluginSet plugins, Models models, bool isSmoothed = true)
    {
        Name = "Screen";
        MouseFilter = MouseFilterEnum.Ignore;
        var backdrop = new ColorRect { Name = "Backdrop", Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);
        _frame.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_frame);
        // The container sizes only its own children, so the shot, captions and fade fill one that it sizes.
        var picture = new Control { Name = "Picture", MouseFilter = MouseFilterEnum.Ignore };
        _frame.AddChild(picture);
        _view = new CinematicView(models) { IsSmoothed = isSmoothed };
        _view.SetAnchorsPreset(LayoutPreset.FullRect);
        picture.AddChild(_view);
        _screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _screen.MouseFilter = MouseFilterEnum.Ignore;
        picture.AddChild(_screen);
        _captions = new CaptionView(plugins);
        _captions.SetAnchorsPreset(LayoutPreset.FullRect);
        _screen.Canvas.AddChild(_captions);
        _fade.SetAnchorsPreset(LayoutPreset.FullRect);
        picture.AddChild(_fade);
    }

    /// <summary>The UI screen the captions are on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _screen;

    /// <summary>The 3D view, whose antialiasing the game sets.</summary>
    public SubViewport Viewport => _view.Viewport;

    /// <summary>What it's framed to, width over height.</summary>
    public float Aspect
    {
        get => _frame.Ratio;
        set => _frame.Ratio = value;
    }

    /// <summary>Shows a shot's scene, from its first tick, or none.</summary>
    public void Show(CinematicShot? shot)
    {
        if (shot is null)
            _view.Clear();
        else
            _view.Show(shot);
    }

    /// <summary>Poses the shot at its time, from 1, with its caption and the fade over it.</summary>
    public void Pose(int time, string? caption, Rgba fade)
    {
        _view.Pose(time);
        SetOver(caption, fade);
    }

    /// <summary>What's over the shot, or nothing.</summary>
    public void SetOver(string? caption, Rgba fade)
    {
        _captions.Caption = caption;
        _fade.Color = Color.Color8(fade.R, fade.G, fade.B, fade.A);
    }

    /// <summary>The caption box (<see cref="CaptionBox"/>) and its caption, in the main font.</summary>
    private sealed partial class CaptionView : Control
    {
        private readonly UiPainter _ui;
        private string? _caption;

        public CaptionView(PluginSet plugins)
        {
            _ui = new UiPainter(plugins);
            Name = "Captions";
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public string? Caption
        {
            get => _caption;
            set
            {
                if (_caption == value)
                    return;
                _caption = value;
                QueueRedraw();
            }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationResized)
                QueueRedraw();
        }

        public override void _Draw()
        {
            if (_caption is null)
                return;
            var layout = CaptionBox.Layout(_ui.Main.Layout, _caption, (int)Size.X, (int)Size.Y);
            _ui.Images.DrawPanel(this, layout.Panel);
            var text = layout.Text;
            _ui.Text(this, _ui.Main, text.Text, text.X, text.Y, text.Bounds, CaptionBox.TextColor);
        }
    }
}
