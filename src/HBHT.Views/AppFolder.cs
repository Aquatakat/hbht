using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Where the program runs (docs/systems/runtime.md#the-data-folder): the folder a portable install keeps its data in.
/// </summary>
public static class AppFolder
{
    /// <summary>Whether this is the exported program, rather than the project run by the Godot editor's binary.</summary>
    public static bool Exported => OS.HasFeature("template");

    /// <summary>
    /// Hands <see cref="DataPaths"/> the folder the program runs from, when exported and not on macOS, so a portable install is found.
    /// The boot node calls it before anything reads a path.
    /// </summary>
    public static void Use()
    {
        if (Exported && !OS.HasFeature("macos"))
            DataPaths.UseAppFolder(Path.GetDirectoryName(OS.GetExecutablePath()));
    }
}
