using System.Diagnostics;
using System.Runtime.CompilerServices;
using HBHT.Core.Playtest;
using HBHT.Plugins;
using HBHT.Plugins.Updates;
using HBHT.Views;
using Godot;
using EditorNode = HBHT.Editor.Editor;
using GameNode = HBHT.Game.Game;

namespace HBHT;

/// <summary>
/// The program's main node (docs/systems/releases.md#one-program): HBHT is one program, which starts as the game, as the editor
/// with <c>--edit</c> (which <c>hbht-editor</c> passes), or on the editor's import page when there's no current import, whose Play
/// starts the game in the same window (runtime.md#with-no-import). The title menu's Update brings it back to show the update page, and
/// <c>--finish-update</c> is a folder install's new program putting itself in place (updates.md).
/// </summary>
/// <remarks>
/// Each start is a method of its own, so a run loads only its own assemblies: the game's never loads the editor's or
/// <c>HBHT.Rom</c>, which .NET loads only when code that names them is first compiled. A scene reload, as the game's when a save
/// loads or it goes back to the title, comes back through here and decides again.
/// </remarks>
public partial class Boot : Node
{
    /// <summary>The option that starts the editor, with no value.</summary>
    public const string EditOption = "edit";

    /// <summary>The editor's window: larger and wider than the game's, as it was as a program of its own.</summary>
    private static readonly Vector2I EditorWindow = new(1600, 900);

    /// <summary>A portable install's data folder is found before anything reads a path.</summary>
    static Boot() => AppFolder.Use();

    /// <summary>The title menu's Update has reloaded the scene, for the update page.</summary>
    private static bool _updating;

    /// <summary>Whether this run has cleared what an update left beside the program.</summary>
    private static bool _cleaned;

    /// <summary>Whether a play test is waiting for whoever started it to end.</summary>
    private static bool _watching;

    public override void _Ready()
    {
        var args = CommandLine.Parse(CommandLine.Args());
        if (args.TryGetValue(Installation.FinishOption, out var oldProcess))
        {
            FinishUpdate(oldProcess);
            return;
        }
        if (PlaytestFolder.At(DataPaths.Root) is { } test)
        {
            StartTest(test);
            return;
        }
        if (!_cleaned && ProgramUpdates.AppFolder is { } app)
        {
            _cleaned = true;
            Installation.CleanUp(app);
        }
        if (_updating && ProgramUpdates.Newer is { } release && ProgramUpdates.AppFolder is { } folder)
            StartUpdate(release, folder);
        else if (args.ContainsKey(EditOption))
            StartEditor();
        else if (BasePlugin.Diagnose(DataPaths.Plugins) is { } problem)
        {
            GD.Print($"{problem}\nShowing the import page.");
            StartImport();
        }
        else
            StartGame();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartGame()
    {
        WindowIcon.Use(WindowIcon.Game);
        AddChild(new GameNode
        {
            Update = () =>
            {
                _updating = true;
                GetTree().ReloadCurrentScene();
            },
        });
    }

    /// <summary>
    /// The game as the editor plays a mod (docs/systems/runtime.md#a-play-test): over the plugins it's handed, with no import to look for, and only for as long as the program that
    /// started it runs.
    /// </summary>
    private void StartTest(PlaytestFolder test)
    {
        GetWindow().Title = $"{test.Name} - HBHT";
        if (!_watching)
        {
            _watching = true;
            // For good, so on a thread of its own rather than one of the pool's.
            new Thread(() =>
            {
                Installation.WaitForExit(test.Owner, Timeout.InfiniteTimeSpan);
                Callable.From(() => ((SceneTree)Engine.GetMainLoop()).Quit()).CallDeferred();
            }) { IsBackground = true, Name = "The editor's end" }.Start();
        }
        StartGame();
    }

    /// <summary>The update page in the game's place, whose Back starts the game again (updates.md#the-update-page).</summary>
    private void StartUpdate(Release release, string app)
    {
        _updating = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        center.AddChild(new UpdatePage(release, ProgramUpdates.Kind, app, () => GetTree().ReloadCurrentScene()));
        var layer = new CanvasLayer();
        layer.AddChild(center);
        AddChild(layer);
        // --screenshot, as the import page takes it: the page after --wait seconds (2 by default), then the program quits.
        var args = CommandLine.Parse(CommandLine.Args());
        if (args.TryGetValue("screenshot", out var png))
            _ = Screenshot(png, args.TryGetValue("wait", out var wait) ? double.Parse(wait, System.Globalization.CultureInfo.InvariantCulture) : 2);
    }

    private async Task Screenshot(string path, double seconds)
    {
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        await CommandLine.Frames(this, 2);
        var error = CommandLine.Save(GetViewport().GetTexture().GetImage(), path);
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    /// <summary>
    /// A Windows folder install's update, run as the new program, unpacked in the old one's <c>update\new</c>, without a window
    /// (updates.md#replacing-the-files): once the old program has quit, its files are set aside and this one's copied in their place, and
    /// the updated program starts. If they can't be, the old ones are put back and it starts as it was. Either way this one then quits.
    /// </summary>
    private void FinishUpdate(string oldProcess)
    {
        var package = Path.GetDirectoryName(OS.GetExecutablePath())!;
        var update = Path.GetDirectoryName(package);
        var app = update is null ? null : Path.GetDirectoryName(update);
        var program = Installation.ProgramFile(OperatingSystem.IsWindows());
        if (app is null || !File.Exists(Path.Combine(app, program)) || !string.Equals(Path.GetFileName(update), Installation.UpdateFolder,
            StringComparison.OrdinalIgnoreCase))
        {
            GD.PrintErr($"--{Installation.FinishOption} runs from an install's {Installation.UpdateFolder}/{Installation.NewFolder}, not {package}.");
            GetTree().Quit(1);
            return;
        }
        if (int.TryParse(oldProcess, out var id) && !Installation.WaitForExit(id, TimeSpan.FromMinutes(1)))
            GD.PrintErr($"The old program, process {id}, is still running; trying anyway.");
        try
        {
            Installation.Apply(package, app, Path.Combine(update!, Installation.OldFolder), copy: true);
            GD.Print($"Updated {app} to {ProgramUpdates.Name}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"The update couldn't replace the files in {app}, which are as they were: {e}");
        }
        Process.Start(new ProcessStartInfo(Path.Combine(app, program)) { UseShellExecute = false, WorkingDirectory = app })?.Dispose();
        GetTree().Quit();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartEditor()
    {
        var window = GetWindow();
        window.Title = "HBHT Editor";
        WindowIcon.Use(WindowIcon.Editor);
        // At most the screen's usable area, in its middle.
        var args = CommandLine.Parse(CommandLine.Args());
        var wanted = args.TryGetValue("window", out var typed) && typed.Split('x') is [var across, var down] && int.TryParse(across, out var x) && int.TryParse(down, out var y) ? new Vector2I(x, y) : EditorWindow;
        var screen = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
        var size = new Vector2I(Math.Min(wanted.X, screen.Size.X), Math.Min(wanted.Y, screen.Size.Y));
        if (screen.Size.X > 0 && window.Mode == Window.ModeEnum.Windowed)
        {
            window.Size = size;
            window.Position = screen.Position + (screen.Size - size) / 2;
        }
        AddChild(new EditorNode());
    }

    /// <summary>The import page alone, in the game's window, whose Play starts the game once it has imported.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartImport()
    {
        WindowIcon.Use(WindowIcon.Game);
        AddChild(new EditorNode { Play = () => GetTree().ReloadCurrentScene() });
    }
}
