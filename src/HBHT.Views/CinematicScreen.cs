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
/// <remarks>
/// While a shot dissolves into the next, both are there, each with a picture of its own, and the one that's going is drawn over the other, fainter each tick (docs/systems/cinematics.md#dissolves).
/// </remarks>
public partial class CinematicScreen : Control
{
    private readonly CinematicView _view;
    private readonly Control _picture;
    private readonly ComposedShots _shots;
    private readonly Models _models;
    // The baked shots' scenes it has had parsed ahead.
    private readonly HashSet<RecordId> _warmed = [];
    // The composed shots that are made and hidden. One may be there twice, for a shot that dissolves into itself.
    private readonly List<(RecordId Of, ComposedView View)> _ready = [];
    // A second baked shot's view, there from the first time that two are seen at once, and which of the two are used.
    private CinematicView? _second;
    private On? _on, _leaving;
    // How many composed shots it keeps, hidden, once they've been shown.
    private readonly int _keeps;
    private readonly UiScreen _screen = new();
    private readonly CaptionView _captions;
    private readonly ColorRect _fade = new() { Name = "Fade", Color = Colors.Transparent, MouseFilter = MouseFilterEnum.Ignore };
    private readonly AspectRatioContainer _frame = Framed("Frame"), _over = Framed("Over");
    private readonly TextureRect _held = new() { Name = "The game as it was", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore, Visible = false };

    private static AspectRatioContainer Framed(string name) => new() { Name = name, StretchMode = AspectRatioContainer.StretchModeEnum.Fit, MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>A shot that's in the picture, with what draws it, of which there's one or for a shot that can't be shown, none.</summary>
    private sealed class On(CinematicShot shot, CinematicView? baked, ComposedView? composed)
    {
        public CinematicShot Shot => shot;
        public CinematicView? Baked => baked;
        public ComposedView? Composed => composed;
        public Control? View => baked is not null ? baked : composed;

        /// <summary>Whether it was made from what has since changed.</summary>
        public bool IsStale { get; set; }

        /// <summary>Whether it's drawn as another shot is.</summary>
        public bool Is(CinematicShot other) => (shot.Scene, shot.Animation, shot.Near, shot.Far, shot.Shot) == (other.Scene, other.Animation, other.Near, other.Far, other.Shot);

        public void Pose(int time, ShotView? through)
        {
            composed?.Pose(time - 1, through);
            baked?.Pose(time);
        }
    }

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
        foreach (var control in new Control[] { _frame, _held, _over })
        {
            control.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(control);
        }
        // The container sizes only its own children, so the shot fills one that it sizes, and so do the captions and the fade.
        _shots = new ComposedShots(now, models, isSmoothed) { Game = game };
        var picture = _picture = new Control { Name = "Picture", MouseFilter = MouseFilterEnum.Ignore };
        _frame.AddChild(picture);
        _view = new CinematicView(models) { IsSmoothed = isSmoothed, Visible = false };
        _view.SetAnchorsPreset(LayoutPreset.FullRect);
        picture.AddChild(_view);
        var over = new Control { Name = "Over the picture", MouseFilter = MouseFilterEnum.Ignore };
        _over.AddChild(over);
        _screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _screen.MouseFilter = MouseFilterEnum.Ignore;
        over.AddChild(_screen);
        _captions = new CaptionView(plugins);
        _captions.SetAnchorsPreset(LayoutPreset.FullRect);
        _screen.Canvas.AddChild(_captions);
        _fade.SetAnchorsPreset(LayoutPreset.FullRect);
        over.AddChild(_fade);
    }

    /// <summary>The UI screen the captions are on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _screen;

    /// <summary>The 3D view, whose antialiasing the game sets.</summary>
    public SubViewport Viewport => _view.Viewport;

    /// <summary>What it's framed to, width over height.</summary>
    public float Aspect
    {
        get => _frame.Ratio;
        set => _frame.Ratio = _over.Ratio = value;
    }

    /// <summary>The composed shots it has been asked to make ready.</summary>
    public ComposedShots Shots => _shots;

    /// <summary>The composed shot that's on, or null for a baked one or none.</summary>
    public ComposedView? Composed => _on?.Composed;

    /// <summary>The composed shot that the one that's on is dissolving in from, or null for a baked one or none.</summary>
    public ComposedView? ComposedLeaving => _leaving?.Composed;

    /// <summary>A composed shot as it's played, one that's hidden among them, or null for one that isn't made or has been let go of.</summary>
    public ShotPlay? PlayOf(RecordId shot) =>
        new[] { _on, _leaving }.FirstOrDefault(o => o is { IsStale: false, Composed: not null } && o.Shot.Shot == shot)?.Composed!.Play ?? _ready.Find(r => r.Of == shot).View?.Play;

    /// <summary>
    /// The game's picture as it was, over the whole of this, which the cinematic's first shot may dissolve in from, or null for none, and then it does from black. It's let go of once it isn't seen any more.
    /// </summary>
    public Texture2D? Held
    {
        get => _held.Texture;
        set => (_held.Texture, _held.Visible) = (value, value is not null);
    }

    /// <summary>What a composed shot that's on is seen through in place of its own camera, as while that's being set, or null for its own.</summary>
    public ShotView? Through { get; set; }

    /// <summary>Shows a shot, from its first tick, or none.</summary>
    /// <param name="leaving">The shot that it's dissolving in from, which goes on beside it, as when it was the one that was on.</param>
    public void Show(CinematicShot? shot, CinematicShot? leaving = null)
    {
        var were = new[] { _leaving, _on }.OfType<On>().ToList();
        // In the game a shot that starts is another, though it's the one before it over again; elsewhere any that's there will do.
        var goes = leaving is null ? null : Kept(leaving);
        var comes = shot is null ? null : _keeps > 0 ? Kept(shot) : null;
        foreach (var gone in were)
            Hide(gone);
        (_leaving, _on) = (goes, comes);
        if (leaving is not null)
            _leaving ??= Make(leaving);
        if (shot is not null)
            _on ??= Make(shot);
        Arrange();
        if (shot is null)
        {
            Held = null;
            Forget();
        }

        On? Kept(CinematicShot wanted)
        {
            if (were.FindLast(w => !w.IsStale && w.Is(wanted)) is not { } found)
                return null;
            were.Remove(found);
            return found;
        }
    }

    /// <summary>Lets go of the shot that was dissolved from, as there's nothing of it to be seen any more.</summary>
    private void Leave()
    {
        if (_leaving is not { } gone)
            return;
        _leaving = null;
        Hide(gone);
        Arrange();
    }

    /// <summary>The one that's going is over the one that's coming, which is whole under it, so that the two are never seen through to what's behind them.</summary>
    private void Arrange()
    {
        if (_on?.View is { } on)
        {
            _picture.MoveChild(on, 0);
            on.Modulate = Colors.White;
        }
        if (_leaving?.View is { } leaving)
            _picture.MoveChild(leaving, -1);
        // The usual sky is the one's that's worked on, so that what's looked at from outside has it.
        var isWorked = _leaving?.Composed is not null && IsWorkedOnLeaving;
        _leaving?.Composed?.IsOther = !isWorked;
        _on?.Composed?.IsOther = isWorked;
    }

    /// <summary>Whether the shot that's being dissolved from is the one that's worked on, which <see cref="Through"/> is for, and not the one that's coming.</summary>
    public bool IsWorkedOnLeaving
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Arrange();
        }
    }

    private On Make(CinematicShot shot)
    {
        if (shot.Shot is { } its)
        {
            var view = _ready.FindIndex(r => r.Of == its) is >= 0 and var at ? _ready[at].View : Add(its);
            _ready.RemoveAll(r => r.View == view);
            view?.Begin();
            return new On(shot, null, view);
        }
        // Whichever of the two isn't the other's.
        var baked = _view;
        if (_leaving?.Baked == _view || _on?.Baked == _view)
        {
            if (_second is null)
            {
                _second = new CinematicView(_models) { IsSmoothed = _view.IsSmoothed, Visible = false };
                _second.SetAnchorsPreset(LayoutPreset.FullRect);
                _picture.AddChild(_second);
            }
            baked = _second;
        }
        Match(baked.Viewport);
        baked.Visible = true;
        baked.Show(shot);
        return new On(shot, baked, null);
    }

    private void Hide(On gone)
    {
        gone.View?.Visible = false;
        gone.View?.Modulate = Colors.White;
        gone.Baked?.Clear();
        if (gone.Composed is not { } view)
            return;
        view.IsOther = false;
        if (gone.IsStale || _ready.Count >= _keeps)
            view.QueueFree();
        else
            _ready.Add((gone.Shot.Shot!.Value, view));
    }

    /// <summary>Lets go of every composed shot but those that are on, which are let go of once others are, as when what they're made from has changed.</summary>
    public void Forget()
    {
        foreach (var (_, view) in _ready)
            view.QueueFree();
        _ready.Clear();
        _shots.Clear();
        _on?.IsStale = _on.Composed is not null;
        _leaving?.IsStale = _leaving.Composed is not null;
    }

    /// <summary>Whether a composed shot can be shown at once.</summary>
    public bool IsReady(RecordId shot) => _ready.Exists(r => r.Of == shot) || _shots.IsMade(shot);

    /// <summary>Whether the composed ones among these can all be shown at once together: those that aren't what's on now are ready. One that's there twice needs two.</summary>
    public bool AreReady(params ReadOnlySpan<CinematicShot?> shots)
    {
        var there = _ready.Select(r => r.Of).Concat(new[] { _on, _leaving }.Where(o => o is { IsStale: false, Composed: not null }).Select(o => o!.Shot.Shot!.Value)).ToList();
        foreach (var shot in shots)
        {
            if (shot?.Shot is { } its && !there.Remove(its) && !_shots.IsMade(its))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Has the shots after one that's on made ready, once a tick: the next two are started on, and the next, once it's made, is drawn out of sight, so that its cut costs next to nothing.
    /// </summary>
    /// <param name="shot">Which of the cinematic's is on, or −1 before the first.</param>
    public void MakeReady(CinematicRecord cinematic, int shot)
    {
        foreach (var next in cinematic.Shots.Skip(shot + 1).Take(2))
            Prepare(next);
        // Not while there are two to draw already.
        if (shot >= 0 && shot + 1 < cinematic.Shots.Count && _leaving is null)
            DrawAhead(cinematic.Shots[shot + 1]);
    }

    /// <summary>Starts making a composed shot, which is to come, on another thread, or a baked one's scene.</summary>
    private void Prepare(CinematicShot shot)
    {
        if (shot.Scene is { } scene && _warmed.Add(scene))
            Task.Run(() => _models.Warm(scene));
        if (shot.Shot is { } its && !HasFor(shot))
            _shots.Prepare(its);
    }

    /// <summary>Whether there's a view for a shot that's to come: one that's hidden, or where they're kept, the one that's on, unless they're to be seen together.</summary>
    private bool HasFor(CinematicShot shot) => _ready.Exists(r => r.Of == shot.Shot) || _keeps > 0 && shot.Dissolve == 0 && _on?.Shot.Shot == shot.Shot;

    private void DrawAhead(CinematicShot shot)
    {
        if (shot.Shot is not { } its || HasFor(shot) || !_shots.IsMade(its) || Add(its) is not { } view)
            return;
        _ready.Add((its, view));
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
    /// <param name="leaving">The shot it's dissolving in from, or null once that's gone.</param>
    /// <param name="gameSeen">How much of the picture is <see cref="Held"/>'s, from 1 to 0.</param>
    public void Pose(int time, string? caption, Rgba fade, CinematicLeaving? leaving = null, float gameSeen = 0)
    {
        foreach (var on in new[] { _on, _leaving })
        {
            if (on?.Composed is { } composed)
                Match(composed.Viewport);
        }
        if (leaving is { } goes && _leaving is { } going)
        {
            going.Pose(goes.Time, IsWorkedOnLeaving ? Through : null);
            // What's worked on is seen by itself, as it couldn't be told from the other.
            var seen = Through is null ? goes.Seen : IsWorkedOnLeaving ? 1 : 0;
            going.View?.Modulate = new Color(1, 1, 1, seen);
        }
        else
        {
            Leave();
        }
        _on?.Pose(time, IsWorkedOnLeaving && _leaving is not null ? null : Through);
        // From black, where there's nothing of the game's to be seen.
        _held.Modulate = new Color(1, 1, 1, gameSeen);
        _frame.Modulate = Held is null && Through is null && gameSeen > 0 ? new Color(1 - gameSeen, 1 - gameSeen, 1 - gameSeen) : Colors.White;
        if (gameSeen <= 0)
            Held = null;
        SetOver(caption, fade);
    }

    /// <summary>What's over the shot, or nothing.</summary>
    public void SetOver(string? caption, Rgba fade)
    {
        _captions.Caption = caption;
        _fade.Color = Color.Color8(fade.R, fade.G, fade.B, fade.A);
    }

    /// <summary>The caption box (<see cref="CaptionBox"/>) and its caption, by the menu look <c>caption</c>.</summary>
    private sealed partial class CaptionView : Control
    {
        private readonly UiPainter _ui;
        private readonly PluginSet _plugins;
        private readonly UiCanvas _on;
        private string? _caption;

        public CaptionView(PluginSet plugins)
        {
            (_ui, _plugins) = (UiPainter.For(plugins), plugins);
            _on = new UiCanvas(this);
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
            var look = _plugins.TryGet<MenuLookRecord>(MenuLooks.Caption) ?? new MenuLookRecord(MenuLooks.Caption);
            var (band, text) = CaptionBox.Layout(_ui.Font(look).Layout, _caption, (int)Size.X, (int)Size.Y);
            var box = new Rect2(band.Left, band.Top, band.Right - band.Left, band.Bottom - band.Top);
            if (look.Box is { } style)
                _ui.Box(_on, style, box);
            else if (look.Slices is { } slices)
                _ui.Slices(_on, slices, box);
            _ui.Words(_on, look, text.Text, text.X, text.Y, bounds: text.Bounds);
        }
    }
}
