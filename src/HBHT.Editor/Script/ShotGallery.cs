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
internal sealed record ShotsAsked(string Line, PluginCatalog Catalog, Models Models, ObjectDistance Range, StageScene Scene, StageFilm Film, StageSpan Span, IReadOnlyList<ShotAim> Targets, RecordId? Speaker);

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
                Show();
            };
            focus.Toggled += on =>
            {
                if (on)
                    framed.SetPressedNoSignal(true);
                Show();
            };
            grid.AddChild(new Label { Text = NameOf(who.Actor), ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            grid.AddChild(framed);
            grid.AddChild(focus);
        }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        scroll.AddChild(grid);
        return scroll;

        void Show() => Taken = BackgroundTask.Report(ShowAsync());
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
        var shots = _finder.Find(framed, focus);
        foreach (var old in _groups.GetChildren())
            old.QueueFree();
        _cells.Clear();
        if (shots.Count == 0)
        {
            _groups.AddChild(new Label
            {
                Text = _people.Count == 0 ? "There's nobody on the stage at this line yet." : focus.Count == 0 ? "Tick who the shot is to focus on."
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
                flow.AddChild(Cell(shot, $"{title.Text}{Says(shot.Angle)}"));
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
