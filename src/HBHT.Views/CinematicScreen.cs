using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A cinematic's picture, as the game shows it and the editor's timeline does: the shot (<see cref="CinematicView"/> for a baked one, <see cref="ComposedView"/> for a composed), the caption box on a UI screen of its own, and the fade over both, as the
/// original draws them (<c>Cinematic.DrawShot</c>, <c>0x80053d94</c>, then <c>Cinematic.StepFades</c>). All three are framed to the cinematic's aspect ratio, 4:3 for the original's, with black
/// beside or above and below, since the sets end beyond the console's screen.
/// </summary>
public partial class CinematicScreen : Control
{
    private readonly CinematicView _view;
    private readonly Control _picture;
    private readonly ComposedShots _shots;
    private readonly Models _models;
    // The baked shots' scenes it has had parsed ahead.
    private readonly HashSet<RecordId> _warmed = [];
    private readonly Dictionary<RecordId, ComposedView> _ready = [];
    private ComposedView? _composed;
    private RecordId? _composedOf;
    // Whether the one that's on was made from what has since changed.
    private bool _isStale;
    // How many composed shots it keeps, hidden, once they've been shown.
    private readonly int _keeps;
    private readonly UiScreen _screen = new();
    private readonly CaptionView _captions;
    private readonly ColorRect _fade = new() { Name = "Fade", Color = Colors.Transparent, MouseFilter = MouseFilterEnum.Ignore };
    private readonly AspectRatioContainer _frame = new()
    {
        Name = "Frame",
        StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    /// <param name="game">The game that composed shots are shown in, as it is when they're made.</param>
    /// <param name="now">The plugins that composed shots are made from, as they are by then.</param>
    /// <param name="isSmoothed">Whether the camera is smoothed between ticks, as in play. Where any tick may come after any other, it stands on each, and composed shots are kept to be gone back to.</param>
    public CinematicScreen(Func<PluginSet> now, Models models, Func<SaveGame> game, bool isSmoothed = true)
    {
        Name = "Screen";
        var plugins = now();
        _models = models;
        _keeps = isSmoothed ? 0 : 4;
        MouseFilter = MouseFilterEnum.Ignore;
        var backdrop = new ColorRect { Name = "Backdrop", Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);
        _frame.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_frame);
        // The container sizes only its own children, so the shot, captions and fade fill one that it sizes.
        _shots = new ComposedShots(now, models, isSmoothed) { Game = game };
        var picture = _picture = new Control { Name = "Picture", MouseFilter = MouseFilterEnum.Ignore };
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

    /// <summary>The composed shots it has been asked to make ready.</summary>
    public ComposedShots Shots => _shots;

    /// <summary>The composed shot that's on, or null for a baked one or none.</summary>
    public ComposedView? Composed => _composed;

    /// <summary>What a composed shot that's on is seen through in place of its own camera, as while that's being set, or null for its own.</summary>
    public ShotView? Through { get; set; }

    /// <summary>Shows a shot, from its first tick, or none.</summary>
    public void Show(CinematicShot? shot)
    {
        var (old, oldOf) = (_composed, _composedOf);
        (_composed, _composedOf) = (null, shot?.Shot);
        if (shot?.Shot is { } its)
        {
            _view.Clear();
            _view.Visible = false;
            if (!_ready.Remove(its, out _composed))
                _composed = Add(its);
            _composed?.Begin();
        }
        else
        {
            _view.Visible = true;
            if (shot is null)
                _view.Clear();
            else
                _view.Show(shot);
        }
        old?.Visible = false;
        var isStale = _isStale || oldOf == _composedOf;
        _isStale = false;
        if (old is not null && (shot is null || isStale || _ready.Count >= _keeps || !_ready.TryAdd(oldOf!.Value, old)))
            old.QueueFree();
        if (shot is null)
            Forget();
    }

    /// <summary>Lets go of every composed shot but the one that's on, which is let go of once another is, as when what they're made from has changed.</summary>
    public void Forget()
    {
        foreach (var view in _ready.Values)
            view.QueueFree();
        _ready.Clear();
        _shots.Clear();
        _isStale = _composed is not null;
    }

    /// <summary>Whether a composed shot can be shown at once.</summary>
    public bool IsReady(RecordId shot) => _ready.ContainsKey(shot) || _shots.IsMade(shot);

    /// <summary>
    /// Has the shots after one that's on made ready, once a tick: the next two are started on, and the next, once it's made, is drawn out of sight, so that its cut costs next to nothing.
    /// </summary>
    /// <param name="shot">Which of the cinematic's is on, or −1 before the first.</param>
    public void MakeReady(CinematicRecord cinematic, int shot)
    {
        foreach (var next in cinematic.Shots.Skip(shot + 1).Take(2))
            Prepare(next);
        if (shot >= 0 && shot + 1 < cinematic.Shots.Count)
            DrawAhead(cinematic.Shots[shot + 1]);
    }

    /// <summary>Starts making a composed shot, which is to come, on another thread, or a baked one's scene.</summary>
    private void Prepare(CinematicShot shot)
    {
        if (shot.Scene is { } scene && _warmed.Add(scene))
            Task.Run(() => _models.Warm(scene));
        if (shot.Shot is { } its && !_ready.ContainsKey(its) && !(_keeps > 0 && _composedOf == its))
            _shots.Prepare(its);
    }

    private void DrawAhead(CinematicShot shot)
    {
        if (shot.Shot is not { } its || _ready.ContainsKey(its) || !_shots.IsMade(its) || _keeps > 0 && _composedOf == its || Add(its) is not { } view)
            return;
        _ready[its] = view;
        view.DrawAhead();
    }

    private ComposedView? Add(RecordId shot)
    {
        if (_shots.Take(shot) is not { } view)
            return null;
        view.Visible = false;
        Match(view.Viewport);
        _picture.AddChild(view);
        _picture.MoveChild(view, 0);
        return view;
    }

    /// <summary>Has a composed shot's view drawn as the game or the editor has <see cref="Viewport"/> be.</summary>
    private void Match(SubViewport view)
    {
        if (view.Msaa3D != Viewport.Msaa3D)
            view.Msaa3D = Viewport.Msaa3D;
        if (view.Scaling3DScale != Viewport.Scaling3DScale)
            view.Scaling3DScale = Viewport.Scaling3DScale;
    }

    /// <summary>Nothing goes on being made once it has gone.</summary>
    public override void _ExitTree() => _shots.Dispose();

    /// <summary>Poses the shot at its time, from 1, with its caption and the fade over it. A composed shot's ticks are those its captions and fades go by, one behind.</summary>
    public void Pose(int time, string? caption, Rgba fade)
    {
        if (_composed is not null)
        {
            Match(_composed.Viewport);
            _composed.Pose(time - 1, Through);
        }
        else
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
