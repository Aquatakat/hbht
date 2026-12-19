using System.Globalization;
using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The editor (roadmap 0.6, ADR 0010): the installed plugins in <see cref="RecordBrowser"/>.
/// </summary>
/// <remarks>
/// Its command-line options, after <c>--</c>, are listed in docs/systems/editor.md#the-command-line; <see cref="StartAsync"/>
/// reads them. The program starts the editor with <c>--edit</c>, and with no current import shows it as the import page
/// alone (<see cref="ImportPage"/>), ending with Play (<see cref="Play"/>).
/// </remarks>
public partial class Editor : Control
{
    private readonly RecordBrowser _records = new() { Name = "Plugins" };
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
        // The editor keeps linear light, so its own overlays draw as they are: no on-screen framebuffer (N64Material.OnScreenFramebuffer).
        _records.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_records);
        // Closing the window asks first about what isn't saved.
        if (Play is null)
            GetTree().AutoAcceptQuit = false;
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
        if (!_records.Visible || await _records.MayLeaveAsync())
            GetTree().Quit();
    }

    private async Task StartAsync(Dictionary<string, string> args)
    {
        var png = args.GetValueOrDefault("screenshot");
        _uiShot = args.GetValueOrDefault("ui-screenshot");
        // An import takes a few minutes.
        if (png is not null)
            CommandLine.Watchdog(GetTree(), args.GetValueOrDefault("import") == "1" ? 900 : 60);

        if (args.TryGetValue("tab", out var tab))
            _records.SelectTab(tab);
        var plugins = args.GetValueOrDefault("data") ?? DataPaths.Plugins;
        if (BasePlugin.Diagnose(plugins) is not null && !await ImportFirstAsync(plugins, args, png))
            return;
        await _records.LoadAsync(plugins, args.GetValueOrDefault("mod"));
        // A bad checkpoint or save shouldn't stop the record opening, or a script waits for the watchdog.
        if (args.TryGetValue("checkpoint", out var checkpoint))
        {
            try
            {
                _records.LoadCheckpoint(checkpoint);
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
                _records.LoadSave(save);
            }
            catch (Exception e)
            {
                GD.PrintErr($"Couldn't load the save {save}: {e.Message}");
            }
        }
        if (args.TryGetValue("record", out var record))
            await _records.OpenAsync(RecordId.Parse(record));
        if (args.TryGetValue("play", out var moves))
            _records.PlayScript(int.Parse(moves, CultureInfo.InvariantCulture));
        if (args.GetValueOrDefault("roll") == "1")
            _records.Roll();
        _records.SetUiScreen(args.TryGetValue("zoom", out var zoom) ? int.Parse(zoom, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("ui-filter", out var filter) ? Enum.Parse<HBHT.Core.Ui.UiFilter>(filter, ignoreCase: true) : null,
            args.TryGetValue("aspect", out var aspect) ? aspect == "16:9" : null,
            args.TryGetValue("ui-lines", out var lines) ? int.Parse(lines, CultureInfo.InvariantCulture) : null);
        _records.ShowPartyTab(args.TryGetValue("member", out var member) ? int.Parse(member, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("list", out var list) ? Enum.Parse<HBHT.Core.Ui.PartyList>(list, ignoreCase: true) : null,
            args.TryGetValue("row", out var row) ? int.Parse(row, CultureInfo.InvariantCulture) : null,
            args.TryGetValue("details", out var details) ? details == "1" : null);
        if (args.TryGetValue("press", out var presses))
            _records.PressPartyTab(presses.Split(','));
        if (args.TryGetValue("drive", out var request))
            _records.Model.Drive(int.Parse(request, CultureInfo.InvariantCulture));
        _records.Model.SetWireframe(args.GetValueOrDefault("wireframe") == "1");
        _records.Model.SetSceneCamera(args.GetValueOrDefault("scene-camera") == "1");
        if (args.TryGetValue("collision", out var collision))
            _records.Map.SetCollision(collision);
        if (args.TryGetValue("wait", out var wait))
            await ToSignal(GetTree().CreateTimer(double.Parse(wait, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
        if (args.GetValueOrDefault("look") == "1")
            _records.Map.LookThrough();
        if (png is not null)
        {
            await _records.SettledAsync();
            await Screenshot(png);
        }
    }

    /// <summary>
    /// With no current import, the import page in the browser's place (editor.md#the-import-page): true once it's imported and the
    /// editor is to go on, false if it stays on the page, as it does for the game's first run (<see cref="Play"/> ends it) or once a
    /// screenshot was taken.
    /// <c>--rom</c>, <c>--keep-mushroom 1</c>, <c>--keep-seams 1</c> and <c>--import 1</c> fill it in and press Import, for scripts.
    /// </summary>
    private async Task<bool> ImportFirstAsync(string plugins, Dictionary<string, string> args, string? png)
    {
        var page = new ImportPage(plugins, Play);
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        center.AddChild(page);
        _records.Visible = false;
        AddChild(center);
        var imported = new TaskCompletionSource();
        page.Imported += () => imported.TrySetResult();
        if (args.TryGetValue("rom", out var rom))
            page.RomPath = rom;
        if (args.GetValueOrDefault("keep-mushroom") == "1")
            page.FixMushroom = false;
        if (args.GetValueOrDefault("keep-seams") == "1")
            page.WeldSeams = false;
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
        center.QueueFree();
        _records.Visible = true;
        return true;
    }

    private async Task Screenshot(string path)
    {
        // A few frames for the layout to settle and the preview to draw.
        await CommandLine.Frames(this, 5);
        var error = CommandLine.Save(GetViewport().GetTexture().GetImage(), path);
        if (_uiShot is { } ui && Descendants(this).OfType<UiScreen>().FirstOrDefault(s => s.IsVisibleInTree()) is { } screen)
            CommandLine.Save(screen.Capture(), ui);
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    private static IEnumerable<Node> Descendants(Node node) => node.GetChildren().SelectMany(c => Descendants(c).Prepend(c));
}
