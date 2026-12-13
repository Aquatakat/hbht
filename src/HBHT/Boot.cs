using System.Runtime.CompilerServices;
using HBHT.Plugins;
using HBHT.Views;
using Godot;
using EditorNode = HBHT.Editor.Editor;
using GameNode = HBHT.Game.Game;

namespace HBHT;

/// <summary>
/// The program's main node (docs/systems/releases.md#one-program): HBHT is one program, which starts as the game, as the editor
/// with <c>--edit</c> (which <c>hbht-editor</c> passes), or on the editor's import page when there's no current import, whose Play
/// starts the game in the same window (runtime.md#with-no-import).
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

    public override void _Ready()
    {
        if (CommandLine.Parse(CommandLine.Args()).ContainsKey(EditOption))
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
    private void StartGame() => AddChild(new GameNode());

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartEditor()
    {
        var window = GetWindow();
        window.Title = "HBHT Editor";
        // At most the screen's usable area, in its middle.
        var screen = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
        var size = new Vector2I(Math.Min(EditorWindow.X, screen.Size.X), Math.Min(EditorWindow.Y, screen.Size.Y));
        if (screen.Size.X > 0 && window.Mode == Window.ModeEnum.Windowed)
        {
            window.Size = size;
            window.Position = screen.Position + (screen.Size - size) / 2;
        }
        AddChild(new EditorNode());
    }

    /// <summary>The import page alone, in the game's window, whose Play starts the game once it has imported.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartImport() => AddChild(new EditorNode { Play = () => GetTree().ReloadCurrentScene() });
}
