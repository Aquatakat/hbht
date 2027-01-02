using HBHT.Core;
using HBHT.Core.Movement;
using HBHT.Core.Particles;
using HBHT.Core.Scenes;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What a gallery is of: a line of a scene, as it was played.</summary>
/// <param name="Models">What the scene's drawn by, and <paramref name="Range"/> how far off things are.</param>
/// <param name="Speaker">Who says the line, or null for no one.</param>
internal sealed record ShotsAsked(string Line, PluginCatalog Catalog, Models Models, ObjectDistance Range, StageScene Scene, StageFilm Film, StageSpan Span, IReadOnlyList<ShotAim> Targets, RecordId? Speaker)
{
    /// <summary>The 180° line that holds at the line, and the one that would if the line said nothing of it. Null for none.</summary>
    public StageSides? Sides { get; init; }

    public StageSides? Before { get; init; }

    /// <summary>What the line that set one says, to name it by.</summary>
    public required Func<StageSides, string> SaysWhere { get; init; }

    /// <summary>Has the line set one, or with null have none hold from there on. Whether it was done.</summary>
    public required Func<(StagePerson Left, StagePerson Right)?, bool> SetSides { get; init; }
}

/// <summary>
/// The shots that a line could have, as pictures of the scene itself (docs/systems/editor.md#the-shots-a-line-could-have): who's to be in it and whom it's about are ticked, and a click on a picture
/// gives the line that shot.
/// </summary>
internal sealed partial class ShotGallery : AcceptDialog
{
    private static readonly Vector2I Thumb = new(208, 117), Large = new(448, 252);

    // Whom it was told to leave out, for the next line that's looked at.
    private static readonly HashSet<RecordId> LeftOut = [];

    private readonly ShotsAsked _of;
    private readonly IReadOnlyList<StagePerson> _people;
    private readonly Action<FoundShot> _picked;
    private readonly Dictionary<int, (CheckBox Framed, CheckBox Focus)> _ticks = [];
    private readonly Control _stage = new() { CustomMinimumSize = Large, ClipContents = true };
    private readonly ColorRect _cover = new() { Color = new Color(0.1f, 0.1f, 0.11f) };
    private readonly Label _name = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private readonly VBoxContainer _groups = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
    private readonly List<Button> _cells = [];
    private readonly OptionButton _left = new() { ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None },
        _right = new() { ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
    private readonly Button _swap = new() { Text = "⇄", TooltipText = "Keep the camera on the other side of them", FocusMode = Control.FocusModeEnum.None };
    private readonly CheckBox _crosses = new() { Text = "Show shots that cross it", FocusMode = Control.FocusModeEnum.None };
    private readonly Label _sidesSay = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Large.X, 0), Modulate = EditorTheme.Name };
    private (StagePerson Left, StagePerson Right)? _sides;

    private static readonly (ShotMove Move, string Name)[] Moves = [(ShotMove.Still, "Still"), (ShotMove.PushIn, "Slow push in"), (ShotMove.PullOut, "Slow pull out"), (ShotMove.Drift, "Sideways drift"), (ShotMove.Orbit, "Slow orbit")];

    // What was picked last, for the next line.
    private static int _lastMove;
    private static double _lastSeconds = 8;

    private readonly OptionButton _move = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
    private readonly SpinBox _seconds = new() { MinValue = 1, MaxValue = 60, Step = 0.5, Suffix = "s", CustomMinimumSize = new Vector2(92, 0), TooltipText = "How long the move takes" };
    // How high and how far off they're to be, for the next line too. With no height set, they're of all sorts.
    private static ShotWish _wish = new();

    // Whether they're aimed at a mark, for the next line too.
    private static bool _atMark;
    private readonly OptionButton _aim = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };

    private readonly HSlider _pitch = new() { MinValue = -40, MaxValue = 70, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None },
        _far = new() { MinValue = 0.5, MaxValue = 2, Step = 0.05, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
    private readonly Label _pitchSays = new() { CustomMinimumSize = new Vector2(92, 0) }, _farSays = new() { CustomMinimumSize = new Vector2(92, 0) };
    private readonly Button _asFound = new() { Text = "Reset", TooltipText = "Have the heights and distances be as suggested", FocusMode = Control.FocusModeEnum.None };
    private double _soon;
    private FoundShot? _over;
    private double _played;
    private StageScreen? _screen;
    private ShotFinder? _finder;
    private int _round;

    public ShotGallery(ShotsAsked of, Action<FoundShot> picked)
    {
        (_of, _picked) = (of, picked);
        _people = ShotFinder.People(of.Film, of.Span, of.Targets);
        (Title, OkButtonText, Exclusive) = ($"Shots for {of.Line}", "Close", true);
        var side = new VBoxContainer();
        _stage.AddChild(_cover);
        _cover.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var wait = new Label { Text = "Taking the pictures…", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        wait.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _cover.AddChild(wait);
        side.AddChild(_stage);
        side.AddChild(_name);
        side.AddChild(new HSeparator());
        side.AddChild(MakeMove());
        side.AddChild(MakeAim());
        side.AddChild(MakeWish());
        side.AddChild(new HSeparator());
        side.AddChild(MakePeople());
        side.AddChild(new HSeparator());
        side.AddChild(MakeSides());
        var all = new HBoxContainer();
        all.AddThemeConstantOverride("separation", 12);
        all.AddChild(side);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        scroll.AddChild(_groups);
        all.AddChild(scroll);
        AddChild(all);
        Confirmed += QueueFree;
        Canceled += QueueFree;
    }

    /// <summary>When its pictures are all there, for a script that drives the editor.</summary>
    internal Task Taken { get; private set; } = Task.CompletedTask;

    /// <summary>The pictures, in order.</summary>
    internal IReadOnlyList<Button> Cells => _cells;

    /// <summary>Ticks or unticks someone, by name, as a click would.</summary>
    internal void Tick(string name, bool isFocus)
    {
        var (framed, focus) = _ticks[_people.First(p => NameOf(p.Actor) == name).Actor];
        var box = isFocus ? focus : framed;
        box.ButtonPressed = !box.ButtonPressed;
    }

    /// <summary>Has the 180° line be between two, by name, as picking them would, or with no one, none.</summary>
    internal void Keep(string? left, string? right)
    {
        int At(string? name) => name is null ? 0 : _people.ToList().FindIndex(p => NameOf(p.Actor) == name) + 1;
        SetSides(At(left), At(right));
    }

    internal CheckBox Crosses => _crosses;

    /// <summary>Picks what the shots do, by its place in the list.</summary>
    internal void Move(int at, double seconds)
    {
        _seconds.SetValueNoSignal(_lastSeconds = seconds);
        _move.Select(at);
        _move.EmitSignal(OptionButton.SignalName.ItemSelected, at);
    }

    private string NameOf(int actor)
    {
        var entity = _of.Film.Actors[actor].Entity;
        var (name, same) = (RecordNames.Of(_of.Catalog, entity), _people.Where(p => p.Entity == entity).ToList());
        return same.Count > 1 ? $"{name} {same.FindIndex(p => p.Actor == actor) + 1}" : name;
    }

    /// <summary>A row for each, with whether they're in the shot and whether it's about them.</summary>
    private ScrollContainer MakePeople()
    {
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        grid.AddChild(new Label { Text = "In frame", TooltipText = "Who may be seen. The wider shots have all of them, and no shot has anyone who isn't ticked", MouseFilter = Control.MouseFilterEnum.Stop });
        grid.AddChild(new Label { Text = "Focus on", TooltipText = "Who the shot is about. Tick one for close-ups and shots over a shoulder, or two for shots of them together", MouseFilter = Control.MouseFilterEnum.Stop });
        var about = _people.LastOrDefault(p => p.Entity == _of.Speaker) ?? _people.FirstOrDefault();
        foreach (var who in _people)
        {
            // Whoever is a long way off would have everyone be small.
            var isIn = who == about || !LeftOut.Contains(who.Entity) && System.Numerics.Vector3.Distance(who.Eyes, about!.Eyes) < 15;
            var (framed, focus) = (new CheckBox { ButtonPressed = isIn }, new CheckBox { ButtonPressed = who == about });
            _ticks[who.Actor] = (framed, focus);
            framed.Toggled += on =>
            {
                if (on)
                    LeftOut.Remove(who.Entity);
                else
                    LeftOut.Add(who.Entity);
                if (!on)
                    focus.SetPressedNoSignal(false);
                TakeAgain();
            };
            focus.Toggled += on =>
            {
                if (on)
                    framed.SetPressedNoSignal(true);
                TakeAgain();
            };
            grid.AddChild(new Label { Text = NameOf(who.Actor), ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            grid.AddChild(framed);
            grid.AddChild(focus);
        }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        scroll.AddChild(grid);
        return scroll;
    }

    private HBoxContainer MakeMove()
    {
        var row = new HBoxContainer();
        row.AddChild(new Label
        {
            Text = "Movement", MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = "What the camera does while the line is read. A shot that moves goes on a side track, so the player can read on.\nPoint at a picture to see it move.",
        });
        foreach (var (_, name) in Moves)
            _move.AddItem(name);
        _move.Select(_lastMove);
        _seconds.SetValueNoSignal(_lastSeconds);
        _seconds.Visible = _lastMove > 0;
        _move.ItemSelected += at =>
        {
            _lastMove = (int)at;
            _seconds.Visible = at > 0;
            TakeAgain();
        };
        // How long it takes changes nothing of where it goes, so the pictures stay.
        _seconds.ValueChanged += to => _lastSeconds = to;
        row.AddChild(_move);
        row.AddChild(_seconds);
        return row;
    }

    private HBoxContainer MakeAim()
    {
        var row = new HBoxContainer();
        row.AddChild(new Label
        {
            Text = "Point at", MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = "The person: wherever they are as the line starts. A push, a pull or an orbit then goes with them as they walk.\nA mark: where they are in these pictures, whoever is there. Use it for someone who walks into the shot.",
        });
        _aim.AddItem("The person");
        _aim.AddItem("A new mark where they are");
        _aim.Select(_atMark ? 1 : 0);
        _aim.ItemSelected += at =>
        {
            _atMark = at == 1;
            TakeAgain();
        };
        row.AddChild(_aim);
        return row;
    }

    /// <summary>Has them be aimed at a mark or at whoever they're of, as picking it would.</summary>
    internal void Aim(bool atMark)
    {
        _aim.Select(atMark ? 1 : 0);
        _aim.EmitSignal(OptionButton.SignalName.ItemSelected, _aim.Selected);
    }

    private GridContainer MakeWish()
    {
        var rows = new GridContainer { Columns = 4 };
        rows.AddChild(new Label { Text = "Angle", MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = "How far above or below the camera is, for all of the shots.\nUntil you set it, there are some of each." });
        rows.AddChild(_pitch);
        rows.AddChild(_pitchSays);
        rows.AddChild(_asFound);
        rows.AddChild(new Label { Text = "Distance", MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = "How far off the camera is, for all of the shots: 2× is twice as far as suggested." });
        rows.AddChild(_far);
        rows.AddChild(_farSays);
        ShowWish();
        _pitch.ValueChanged += to => Wishes(_wish with { Pitch = (float)to });
        _far.ValueChanged += to => Wishes(_wish with { Far = (float)to });
        _asFound.Pressed += () => Wishes(new ShotWish());
        return rows;

        // Once the slider's still for a moment, as each picture takes a frame.
        void Wishes(ShotWish wish)
        {
            _wish = wish;
            ShowWish();
            _soon = 0.25;
        }
    }

    private void ShowWish()
    {
        _pitch.SetValueNoSignal(_wish.Pitch ?? 0);
        _far.SetValueNoSignal(_wish.Far);
        _pitchSays.Text = _wish.Pitch switch { null => "Mixed", 0 => "Level", > 0 and var up => $"{up:0}° above", { } down => $"{-down:0}° below" };
        _farSays.Text = _wish.Far == 1 ? "As suggested" : $"{_wish.Far:0.##}×";
        _asFound.Disabled = _wish == new ShotWish();
    }

    /// <summary>Has the shots be so high and so far off, as the sliders would.</summary>
    internal void Wish(float? pitch, float far)
    {
        _wish = new ShotWish(pitch, far);
        ShowWish();
        TakeAgain();
    }

    private void TakeAgain() => Taken = BackgroundTask.Report(ShowAsync());

    // ---- The 180° line -----------------------------------------------------------------------------------------------------

    private VBoxContainer MakeSides()
    {
        var box = new VBoxContainer();
        box.AddChild(new Label
        {
            Text = "180° line", MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = "Keeps the camera on one side of two people, so that each stays on the same side of the picture from shot to shot.\nIt holds from this line until another changes it. Only this window goes by it, not the game.",
        });
        var row = new GridContainer { Columns = 3 };
        foreach (var heading in new[] { "On the left", "", "On the right" })
            row.AddChild(new Label { Text = heading, Modulate = EditorTheme.Name });
        foreach (var control in new Control[] { _left, _swap, _right })
            row.AddChild(control);
        box.AddChild(row);
        box.AddChild(_sidesSay);
        box.AddChild(_crosses);
        foreach (var pick in new[] { _left, _right })
        {
            pick.AddItem("No one");
            foreach (var who in _people)
                pick.AddItem(NameOf(who.Actor));
        }
        if (_of.Sides is { } sides && _people.LastOrDefault(p => p.Entity == sides.Left) is { } left && _people.LastOrDefault(p => p.Entity == sides.Right) is { } right)
            _sides = (left, right);
        _left.ItemSelected += at => SetSides((int)at, _right.Selected, isLeft: true);
        _right.ItemSelected += at => SetSides(_left.Selected, (int)at, isLeft: false);
        _swap.Pressed += () => SetSides(_right.Selected, _left.Selected);
        _crosses.Toggled += _ => TakeAgain();
        SaySides(_of.Sides);
        return box;
    }

    /// <summary>Has the 180° line go by what's picked, by their places in the lists, 0 for no one.</summary>
    /// <param name="isLeft">Which was picked just now, and so has its way. Null for both.</param>
    private void SetSides(int left, int right, bool? isLeft = null)
    {
        // With no one on one side there's no line, unless one was only now begun, and then the other is the nearest to them.
        if (isLeft is { } picked && (picked ? left : right) is var now and > 0 && _people.Count > 1)
        {
            var other = picked ? right : left;
            if (other == now)
                other = _sides is var (l, r) ? IndexOf(picked ? l : r) : 0;
            if (other == 0 || other == now)
                other = IndexOf(_people.Where(p => p != _people[now - 1]).MinBy(p => System.Numerics.Vector3.Distance(p.Eyes, _people[now - 1].Eyes))!);
            (left, right) = picked ? (now, other) : (other, now);
        }
        (StagePerson, StagePerson)? wanted = left > 0 && right > 0 && left != right ? (_people[left - 1], _people[right - 1]) : null;
        if (wanted != _sides && _of.SetSides(wanted))
        {
            _sides = wanted;
            var isBefore = _sides is var (a, b) ? _of.Before is { } before && before.Left == a.Entity && before.Right == b.Entity : _of.Before is null;
            SaySides(isBefore ? _of.Before : null, isSet: !isBefore);
            TakeAgain();
            return;
        }
        SaySides(null, isSet: null);
    }

    private int IndexOf(StagePerson who) => _people.ToList().IndexOf(who) + 1;

    /// <param name="from">Where the one that holds was set, or null for none or for here.</param>
    /// <param name="isSet">Whether it was set here just now. Null leaves what's said of it as it is.</param>
    private void SaySides(StageSides? from, bool? isSet = false)
    {
        _left.Select(_sides is { } one ? IndexOf(one.Left) : 0);
        _right.Select(_sides is { } two ? IndexOf(two.Right) : 0);
        _swap.Disabled = _sides is null;
        _crosses.Visible = _sides is not null;
        if (isSet is null)
            return;
        _sidesSay.Text = isSet == true ? _sides is null ? "It ends at this line." : "Set at this line. It holds until another line changes it."
            : from is null ? "Pick two people to keep the camera on one side of them."
            : _sides is null ? $"{RecordNames.Of(_of.Catalog, from.Left)} and {RecordNames.Of(_of.Catalog, from.Right)} have one from {_of.SaysWhere(from)}, but aren't both here."
            : $"Set at {_of.SaysWhere(from)}, and it still holds.";
    }

    public void Ask(Window over)
    {
        over.AddChild(this);
        var room = over.Size - new Vector2I(60, 60);
        ModDialogs.PopUp(this, over, new Vector2I(Math.Clamp(room.X, 900, 1360), Math.Clamp(room.Y, 560, 900)));
        Taken = BackgroundTask.Report(BeginAsync());
    }

    private async Task BeginAsync()
    {
        _name.Text = "Setting the stage…";
        var (plugins, scene) = (_of.Scene.Given.Plugins, _of.Scene);
        var shadow = plugins.FindAsset(RecordId.Hex(RecordTypes.Texture, 0x0003), "png") is { } png ? Png.Texture(png) : null;
        var particles = new ParticlesView(plugins, new ParticleHead());
        StageScene? own = null;
        StageWorld? world = null;
        // A stage of its own, so that what's asked of it and how it's lit are nothing to the one behind.
        await Task.Run(() =>
        {
            own = new StageScene(scene.Given, scene.Start);
            _ = own.Drawn;
            world = new StageWorld(plugins, _of.Models, own, shadow, false, _of.Range, particles);
        });
        if (!IsInstanceValid(this) || IsQueuedForDeletion())
        {
            world!.Free();
            return;
        }
        _screen = new StageScreen(plugins, own!, world!);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _stage.AddChild(_screen);
        _stage.MoveChild(_screen, 0);
        _finder = new ShotFinder(_people, own!.Zone.World, own.Drawn, _of.Film.Frames[_of.Span.Moment].Page is not null);
        await ShowAsync();
    }

    /// <summary>Finds the shots of whoever is ticked, and takes a picture of each.</summary>
    private async Task ShowAsync()
    {
        if (_finder is null || _screen is null)
            return;
        var round = ++_round;
        List<int> framed = [.. _ticks.Where(t => t.Value.Framed.ButtonPressed).Select(t => t.Key)], focus = [.. _ticks.Where(t => t.Value.Focus.ButtonPressed).Select(t => t.Key)];
        var shots = _finder.Find(framed, focus, _sides is var (left, right) ? new ShotSides(left.Eyes, right.Eyes) : null, _crosses.ButtonPressed, Moves[_lastMove].Move, wish: _wish, atSpot: _atMark);
        foreach (var old in _groups.GetChildren())
            old.QueueFree();
        _cells.Clear();
        if (shots.Count == 0)
        {
            _groups.AddChild(new Label
            {
                Text = _people.Count == 0 ? "There's nobody on the stage at this line yet." : focus.Count == 0 ? "Tick who the shot is to focus on."
                    : _lastMove > 0 && _finder.Find(framed, focus, _sides is var (l, r) ? new ShotSides(l.Eyes, r.Eyes) : null, _crosses.ButtonPressed, wish: _wish, atSpot: _atMark).Count > 0 ? "Nothing that moves this way has a clear view all the way. Pick another movement, or Still."
                    : _wish != new ShotWish() && _finder.Find(framed, focus, _sides is var (a, b) ? new ShotSides(a.Eyes, b.Eyes) : null, _crosses.ButtonPressed, Moves[_lastMove].Move).Count > 0 ? "Nothing fits from that angle and distance. Move the sliders, or press Reset."
                    : _sides is not null && !_crosses.ButtonPressed ? "No shot on this side of the 180° line has all of them in it with nothing in the way. Show shots that cross it, or untick someone under In frame."
                    : "No shot has all of them in it with nothing in the way. Untick someone under In frame, or focus on fewer.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            });
        }
        foreach (var group in shots.GroupBy(s => (s.Size, s.Over)))
        {
            var title = new Label { Text = Says(group.Key.Size, group.Key.Over, framed.Count, focus) };
            title.AddThemeFontSizeOverride("font_size", EditorTheme.TitleSize);
            _groups.AddChild(title);
            var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (var shot in group)
                flow.AddChild(Cell(shot, $"{title.Text}{Says(shot.Angle)}{(shot.IsCrossing ? ". Crosses the 180° line" : "")}"));
            _groups.AddChild(flow);
        }
        _cover.Visible = true;
        foreach (var (cell, shot) in _cells.Zip(shots).ToList())
        {
            See(shot);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (round != _round || !IsInstanceValid(this) || IsQueuedForDeletion())
                return;
            var picture = _screen.Picture();
            picture.Resize(Thumb.X * 2, Thumb.Y * 2);
            cell.Icon = ImageTexture.CreateFromImage(picture);
            if (shot.IsCrossing)
                cell.AddChild(new Label { Text = "✕ crosses", Position = new Vector2(8, 4), Modulate = ScriptCards.Asks, MouseFilter = Control.MouseFilterEnum.Ignore });
        }
        _cover.Visible = false;
        ShowNow();
    }

    private Button Cell(FoundShot shot, string name)
    {
        var cell = new Button { CustomMinimumSize = Thumb + new Vector2I(8, 8), ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, TooltipText = "Use this shot", FocusMode = Control.FocusModeEnum.None };
        cell.MouseEntered += () =>
        {
            if (_cover.Visible)
                return;
            (_over, _played) = (shot, 0);
            See(shot);
            _name.Text = name;
        };
        cell.MouseExited += () =>
        {
            _over = null;
            if (!_cover.Visible)
                ShowNow();
        };
        cell.Pressed += () =>
        {
            Hide();
            QueueFree();
            _picked(Timed(shot));
        };
        _cells.Add(cell);
        return cell;
    }

    /// <summary>A shot as long as it's to be.</summary>
    private static FoundShot Timed(FoundShot shot) => shot.Motion is { } motion ? shot with { Motion = motion with { Ticks = (int)Math.Round(_lastSeconds * 60) } } : shot;

    /// <summary>Has the large picture be of a shot: where it is, or while it's played, where it has got to.</summary>
    private void See(FoundShot shot, float? tick = null)
    {
        var (eye, aim) = tick is { } at && Timed(shot).Motion is { } motion ? motion.At(Math.Min(at, motion.Ticks)) : (shot.Eye, shot.Aim.At);
        _screen!.Show(_of.Film, _of.Span.Moment, _of.Film.Frames[_of.Span.Moment] with { Eye = eye, Aim = aim, Brightness = 1, Middle = null });
    }

    /// <summary>Plays the one that's pointed at, over and over, with a second's rest at its end.</summary>
    public override void _Process(double delta)
    {
        if (_soon > 0 && (_soon -= delta) <= 0)
            TakeAgain();
        if (_over is not { Motion: not null } shot || _cover.Visible)
            return;
        _played = (_played + delta * 60) % (_lastSeconds * 60 + 60);
        See(shot, (float)_played);
    }

    /// <summary>Has it be what the line shows now.</summary>
    private void ShowNow()
    {
        _screen!.Show(_of.Film, _of.Span.Moment);
        _name.Text = _lastMove > 0 ? "The line's shot now. Point at a picture to see it move." : "The line's shot now. Point at a picture to see it here.";
    }

    private string Says(ShotSize size, int? over, int framed, IReadOnlyList<int> focus) => size switch
    {
        ShotSize.Close => $"Close-ups of {NameOf(focus[0])}",
        ShotSize.Medium => $"{NameOf(focus[0])} from the waist up",
        ShotSize.Shoulder => $"Over {NameOf(over!.Value)}'s shoulder",
        ShotSize.Full => $"{NameOf(focus[0])} from head to foot",
        ShotSize.Together => framed == 2 ? "Both in frame" : "All in frame",
        _ => framed == 2 ? "Both, wider" : "All, wider",
    };

    private static string Says(ShotAngle angle) => angle switch { ShotAngle.Side => ", from the side", ShotAngle.Above => ", from above", ShotAngle.Below => ", from below", _ => "" };
}
