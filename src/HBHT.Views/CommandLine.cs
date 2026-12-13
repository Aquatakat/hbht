using System.Globalization;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The options the program takes: <c>--name value</c> pairs (<see cref="Parse"/>), with or without Godot's
/// <c>--</c> before them (<see cref="Args"/>), and the screenshot run the runtime and the editor share, which waits for
/// the frames to draw, saves the window and quits, giving up after a minute so a hang can't block a script.
/// </summary>
public static class CommandLine
{
    /// <summary>
    /// The arguments the options are read from: those Godot didn't take as its own, then those after <c>--</c>, which win.
    /// The <c>--</c> is needed only for <c>--import</c>, which the Godot editor's binary, in development, takes as its own (it
    /// imports the project and quits); the export template has no such option. PowerShell drops the <c>--</c> on the way to
    /// <c>tools/godot.ps1</c>, so a script that imports starts the binary itself (<c>tools/godot.ps1 -ExePath</c>).
    /// </summary>
    public static string[] Args() => [.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()];

    /// <summary>
    /// The <c>--name value</c> pairs in the arguments, and a <c>--name</c> followed by another or by nothing, such as <c>--edit</c>, with
    /// an empty value. Anything else is skipped.
    /// </summary>
    public static Dictionary<string, string> Parse(string[] args)
    {
        var options = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!IsName(args[i]))
                continue;
            if (i + 1 < args.Length && !IsName(args[i + 1]))
                options[args[i][2..]] = args[++i];
            else
                options[args[i][2..]] = "";
        }
        return options;
    }

    private static bool IsName(string arg) => arg.StartsWith("--", StringComparison.Ordinal);

    /// <summary>A list of numbers joined with commas, such as <c>16,62</c>.</summary>
    public static float[] Floats(string text) =>
        [.. text.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture))];

    /// <summary>In screenshot mode, quits with an error if the screenshot hasn't been taken within <paramref name="seconds"/>.</summary>
    public static void Watchdog(SceneTree tree, double seconds) =>
        tree.CreateTimer(seconds).Timeout += () =>
        {
            GD.PrintErr("Timed out before the screenshot.");
            tree.Quit(2);
        };

    /// <summary>Waits for <paramref name="count"/> frames to be drawn.</summary>
    public static async Task Frames(GodotObject waiter, int count)
    {
        for (var i = 0; i < count; i++)
            await waiter.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }

    /// <summary>Saves an image as a PNG and says whether it could.</summary>
    public static Error Save(Image image, string path)
    {
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"Saved {path}" : $"Couldn't save {path}: {error}");
        return error;
    }
}
