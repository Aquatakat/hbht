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
        var shots = _finder.Find(framed, focus, _sides is var (left, right) ? new ShotSides(left.Eyes, right.Eyes) : null, _crosses.ButtonPressed);
        foreach (var old in _groups.GetChildren())
            old.QueueFree();
        _cells.Clear();
        if (shots.Count == 0)
        {
            _groups.AddChild(new Label
            {
                Text = _people.Count == 0 ? "There's nobody on the stage at this line yet." : focus.Count == 0 ? "Tick who the shot is to focus on."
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
            See(shot);
            _name.Text = name;
        };
        cell.MouseExited += () =>
        {
            if (!_cover.Visible)
                ShowNow();
        };
        cell.Pressed += () =>
        {
            Hide();
            QueueFree();
            _picked(shot);
        };
        _cells.Add(cell);
        return cell;
    }

    /// <summary>Has the large picture be of a shot.</summary>
    private void See(FoundShot shot) => _screen!.Show(_of.Film, _of.Span.Moment, _of.Film.Frames[_of.Span.Moment] with { Eye = shot.Eye, Aim = shot.Aim.At, Brightness = 1, Middle = null });

    /// <summary>Has it be what the line shows now.</summary>
    private void ShowNow()
    {
        _screen!.Show(_of.Film, _of.Span.Moment);
        _name.Text = "The line's shot now. Point at a picture to see it here.";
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
