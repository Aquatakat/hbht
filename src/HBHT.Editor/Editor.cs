using System.Globalization;
using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The editor (roadmap 0.6, ADR 0010): the installed plugins in <see cref="MainView"/>.
/// </summary>
/// <remarks>
/// Its command-line options, after <c>--</c>, are listed in docs/systems/editor.md#the-command-line; <see cref="StartAsync"/>
/// reads them. The program starts the editor with <c>--edit</c>, and with no current import shows it as the import page
/// alone (<see cref="ImportPage"/>), ending with Play (<see cref="Play"/>).
/// </remarks>
public partial class Editor : Control
{
    private readonly MainView _main = new() { Name = "Main" };
    private string? _uiShot;

    /// <summary>
    /// Set when the game has no current import and shows the import page alone: what its Play does once it has imported, which is to
    /// start the game in the same window. The editor then never goes on to the record browser.
    /// </summary>
    public Action? Play { get; init; }

    public override void _Ready()
    {
        // The editor moves what it draws as frames come, not in physics ticks, which the program interpolates for the game.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        // The whole window: the program's boot node makes the editor by code, under a plain Node, so nothing else lays it out.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        GD.Print(JitReport.Line());
        // The editor keeps linear light, so its own overlays draw as they are: no on-screen framebuffer (N64Material.OnScreenFramebuffer). But for Compatibility, which puts what's drawn on the
        // screen as it is.
        N64Material.OnScreenFramebuffer = RenderingServer.GetRenderingDevice() is null;
        _main.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_main);
        if (Play is null)
        {
            // Closing the window asks first about what isn't saved.
            GetTree().AutoAcceptQuit = false;
            // Tabs tear off into windows of their own, so menus and questions are windows too. The game draws its own inside its one, as does the import page in it.
            GetTree().Root.GuiEmbedSubwindows = false;
            // For what's in this, and for the windows over it.
            Theme = GetTree().Root.Theme = EditorTheme.Make();
        }
        _ = BackgroundTask.Report(StartAsync(CommandLine.Parse(CommandLine.Args())));
    }

    public override void _Notification(int what)
    {
        // Afterwards, as the notice goes on to every window there is, the question's among them if it's asked at once.
        if (what == NotificationWMCloseRequest && Play is null)
            Callable.From(() => { _ = BackgroundTask.Report(QuitAsync()); }).CallDeferred();
    }

    private async Task QuitAsync()
    {
        if (_main.Visible)
        {
            if (!await _main.MayLeaveAsync(GetWindow()))
                return;
            _main.Leave();
        }
        GetTree().Quit();
    }

    private async Task StartAsync(Dictionary<string, string> args)
    {
        var png = args.GetValueOrDefault("screenshot");
        _uiShot = args.GetValueOrDefault("ui-screenshot");
        // An import takes a few minutes.
        if (png is not null)
            CommandLine.Watchdog(GetTree(), args.GetValueOrDefault("import") == "1" ? 900 : 60);

        // A run that a script asks something of shows just that.
        _main.RemembersLayout = png is null && !args.ContainsKey("record");
        if (args.TryGetValue("tab", out var tab))
            _main.SelectTab(tab);
        var plugins = args.GetValueOrDefault("data") ?? DataPaths.Plugins;
        if (BasePlugin.Diagnose(plugins) is not null && !await ImportFirstAsync(plugins, args, png))
            return;
        await _main.LoadAsync(plugins, args.GetValueOrDefault("mod"));
        // Opening one closes the panels, or opens the one it needs.
        if (tab is not null)
            _main.SelectTab(tab);
        // A bad checkpoint or save shouldn't stop the record opening, or a script waits for the watchdog.
        if (args.TryGetValue("checkpoint", out var checkpoint))
        {
            try
            {
                _main.LoadCheckpoint(checkpoint);
            }
            catch (Exception e)
            {
                GD.PrintErr($"Couldn't load the checkpoint {checkpoint}: {e.Message}");
            }
        }
        if (args.TryGetValue("save", out var save))
        {
            try
            {
                _main.LoadSave(save);
            }
            catch (Exception e)
            {
                GD.PrintErr($"Couldn't load the save {save}: {e.Message}");
            }
        }
        if (png is not null && args.TryGetValue("sheet", out var sheet))
        {
            await Screenshot(png, await _main.ShowSheetAsync([.. sheet.Split(',').Select(RecordId.Parse)]));
            return;
        }
        if (args.TryGetValue("record", out var record))
            await _main.OpenAsync(RecordId.Parse(record));
        if (args.TryGetValue("drop", out var dropped))
            await _main.DropAsync(dropped.Split(','));
        if (args.TryGetValue("field", out var field))
            _main.Workspace.Active?.Page?.PointAt(field);
        if (_main.Page<GraphPage>()?.Script is { } script)
        {
            if (args.TryGetValue("line", out var line))
                script.ChooseLine(line);
            if (args.TryGetValue("view", out var view))
                script.Stage.SetOutside(view == "outside");
            if (args.GetValueOrDefault("stage-only") == "1")
                script.Stage.FillWindow(view == "outside");
            if (args.TryGetValue("hand", out var steps))
            {
                await _main.SettledAsync();
                await new StageHand(script, _main).DoAsync(steps);
            }
        }
        if (_main.Page<TimelinePage>()?.View is { } timeline)
        {
            if (args.TryGetValue("tick", out var tick))
                timeline.GoToTick(int.Parse(tick, CultureInfo.InvariantCulture));
            if (args.TryGetValue("hand", out var moved))
            {
                await _main.SettledAsync();
                await new TimelineHand(timeline, _main).DoAsync(moved);
            }
        }
        if (_main.Page<SoundPage>() is { } sound && args.TryGetValue("hand", out var heard))
        {
            await _main.SettledAsync();
            await new SoundHand(sound, _main).DoAsync(heard);
        }
        if (_main.Page<MenuPage>() is { } menu)
        {
            if (args.TryGetValue("situation", out var situation) && !menu.Situate(situation))
                GD.PrintErr($"--situation: \"{situation}\" isn't one that this menu has.");
            if (args.TryGetValue("hand", out var worked))
            {
                await _main.SettledAsync();
                await new MenuHand(menu, _main).DoAsync(worked);
            }
            if (args.TryGetValue("set", out var madeUp) && !menu.Set(madeUp))
                GD.PrintErr($"--set: {madeUp} can't all be.");
            if (args.ContainsKey("pad"))
                menu.ShowPad();
            // The ticks are counted from when it came up, but for one that goes on to something else.
            var goesOn = args.ContainsKey("then") || args.ContainsKey("then-row") || args.ContainsKey("row");
            // The menu is what a picture's of, and the fields' own page is there for them.
            if (png is not null && args.ContainsKey("page-only"))
                menu.FillWindow(goesOn ? null : Whole("ticks"));
            int? Whole(string name) => args.TryGetValue(name, out var said) ? int.Parse(said, CultureInfo.InvariantCulture) : null;
            if (Whole("row") is { } cursor && !menu.PutCursor(cursor))
                GD.PrintErr("--row: it has no list with a cursor.");
            if (goesOn && (args.ContainsKey("then") || Whole("then-row") is not null || Whole("ticks") is not null))
            {
                await _main.SettledAsync();
                if (!menu.GoTo(args.GetValueOrDefault("then"), Whole("ticks") ?? 0, Whole("then-row")))
                    GD.PrintErr($"--then: \"{args.GetValueOrDefault("then")}\" isn't one that this menu has.");
            }
        }
        if (_main.Workspace.Active?.Page is FieldsPage fields && field is not null && args.TryGetValue("hand", out var dialled))
        {
            await _main.SettledAsync();
            await new ShareHand(fields, field, _main).DoAsync(dialled);
        }
        // Played on its stage from the line that's chosen, with A pressed so many times, a second or so apart.
        if (args.TryGetValue("play-line", out var plays) && _main.Page<GraphPage>()?.Script is { Stage.IsStaged: true } played)
        {
            await _main.SettledAsync();
            played.PlayFromHere();
            for (var left = int.Parse(plays, CultureInfo.InvariantCulture); left > 0; left--)
            {
                await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
                played.Stage.Press();
            }
        }
        if (args.TryGetValue("play", out var moves))
            _main.PlayScript(int.Parse(moves, CultureInfo.InvariantCulture));
        if (args.GetValueOrDefault("roll") == "1")
            _main.Roll();
        _main.SetUiScreen(args.TryGetValue("zoom", out var zoom) ? int.Parse(zoom, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("ui-filter", out var filter) ? Enum.Parse<HBHT.Core.Ui.UiFilter>(filter, ignoreCase: true) : null,
            args.TryGetValue("aspect", out var aspect) ? aspect == "16:9" : null,
            args.TryGetValue("menu-style", out var style) ? RecordId.Parse(style) : null,
            args.TryGetValue("ui-lines", out var lines) ? int.Parse(lines, CultureInfo.InvariantCulture) : null);
        _main.ShowPartyTab(args.TryGetValue("member", out var member) ? int.Parse(member, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("list", out var list) ? Enum.Parse<HBHT.Core.Ui.PartyList>(list, ignoreCase: true) : null,
            args.TryGetValue("row", out var row) ? int.Parse(row, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("details", out var details) ? details == "1" : null);
        if (args.TryGetValue("press", out var presses))
            _main.PressWindow(presses.Split(','));
        if (_main.Page<ModelPage>()?.View is { } model)
        {
            if (args.TryGetValue("drive", out var request))
                model.Drive(int.Parse(request, CultureInfo.InvariantCulture));
            if (args.TryGetValue("holding", out var held))
                model.PutInHand(RecordId.Parse(held));
            if (args.ContainsKey("face") || args.ContainsKey("looks"))
                model.TryFace(args.GetValueOrDefault("face"), args.TryGetValue("looks", out var looks) ? int.Parse(looks, CultureInfo.InvariantCulture) : 0);
            if (args.GetValueOrDefault("close-up") == "1")
                model.CloseUp();
            model.SetWireframe(args.GetValueOrDefault("wireframe") == "1");
            model.SetSceneCamera(args.GetValueOrDefault("scene-camera") == "1");
        }
        if (args.TryGetValue("collision", out var collision))
            _main.Page<MapPage>()?.View.SetCollision(collision);
        var asked = args.TryGetValue("rename", out var name) ? _main.StartRename(name) : null;
        if (args.TryGetValue("wait", out var wait))
            await ToSignal(GetTree().CreateTimer(double.Parse(wait, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
        if (args.GetValueOrDefault("look") == "1")
            _main.Page<MapPage>()?.View.LookThrough();
        if (args.TryGetValue("at", out var at) && CommandLine.Floats(at) is [var across, var height, var along])
            _main.Page<MapPage>()?.View.LookAt(RecordId.Parse(record ?? ""), new Vector3(across, height, along));
        if (png is not null)
        {
            await _main.SettledAsync();
            await Screenshot(png, args.ContainsKey("page-only") ? _main.Workspace.Active?.Page : null, asked);
        }
    }

    /// <summary>
    /// With no current import, the import page in the browser's place (editor.md#the-import-page): true once it's imported and the
    /// editor is to go on, false if it stays on the page, as it does for the game's first run (<see cref="Play"/> ends it) or once a
    /// screenshot was taken.
    /// <c>--rom</c>, <c>--keep-mushroom 1</c>, <c>--keep-seams 1</c>, <c>--no-fixes 1</c>, <c>--no-restored 1</c> and <c>--import 1</c> fill it in and press Import, for scripts.
    /// </summary>
    private async Task<bool> ImportFirstAsync(string plugins, Dictionary<string, string> args, string? png)
    {
        var page = new ImportPage(plugins, Play);
        var center = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        center.AddChild(page);
        // In a window that it doesn't fit in, it scrolls, so that Import can be reached.
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.SetAnchorsPreset(LayoutPreset.FullRect);
        scroll.AddChild(center);
        _main.Visible = false;
        AddChild(scroll);
        var imported = new TaskCompletionSource();
        page.Imported += () => imported.TrySetResult();
        if (args.TryGetValue("rom", out var rom))
            page.RomPath = rom;
        if (args.GetValueOrDefault("keep-mushroom") == "1")
            page.FixMushroom = false;
        if (args.GetValueOrDefault("keep-seams") == "1")
            page.WeldSeams = false;
        if (args.GetValueOrDefault("no-fixes") == "1")
            page.BugfixMod = false;
        if (args.GetValueOrDefault("no-restored") == "1")
            page.RestoredMod = false;
        if (args.GetValueOrDefault("import") == "1")
            await page.ImportAsync();
        if (png is not null && !imported.Task.IsCompleted)
        {
            if (args.TryGetValue("wait", out var wait))
                await ToSignal(GetTree().CreateTimer(double.Parse(wait, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
            await Screenshot(png);
            return false;
        }
        await imported.Task;
        scroll.QueueFree();
        _main.Visible = true;
        return true;
    }

    /// <param name="only">What to cut the picture to, or null for the whole window.</param>
    /// <param name="window">What to take the picture of, or null for the main window.</param>
    private async Task Screenshot(string path, Control? only = null, Window? window = null)
    {
        // A few frames for the layout to settle and the preview to draw.
        await CommandLine.Frames(this, 5);
        var image = (window ?? GetViewport()).GetTexture().GetImage();
        if (only is not null && new Rect2I(Vector2I.Zero, image.GetSize()).Intersection((Rect2I)only.GetGlobalRect()) is { Size: { X: > 0, Y: > 0 } } part)
            image = image.GetRegion(part);
        var error = CommandLine.Save(image, path);
        if (_uiShot is { } ui && Descendants(this).OfType<UiScreen>().FirstOrDefault(s => s.IsVisibleInTree()) is { } screen)
            CommandLine.Save(screen.Capture(), ui);
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    private static IEnumerable<Node> Descendants(Node node) => node.GetChildren().SelectMany(c => Descendants(c).Prepend(c));
}
