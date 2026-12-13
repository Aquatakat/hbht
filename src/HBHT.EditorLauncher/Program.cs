using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HBHT.EditorLauncher;

/// <summary>
/// <c>hbht-editor</c>: HBHT is one program (docs/systems/releases.md#one-program), and this starts it beside itself as the editor,
/// <c>hbht --edit</c> on Forward+ with this run's arguments after, and waits for it, ending with its exit code.
/// </summary>
/// <remarks>
/// Forward+ whatever renderer the player chose for the game: under Compatibility the editor, which keeps linear light, draws dark.
/// Godot still falls back to OpenGL where Vulkan can't start, and an argument given after goes over it.
/// </remarks>
internal static partial class Program
{
    /// <summary>The program's option for the editor (<c>Boot.EditOption</c>), and Godot's for the renderer, Forward+.</summary>
    private static readonly string[] Editor = ["--edit", "--rendering-method", "forward_plus"];

    private static int Main(string[] args)
    {
        var folder = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var program = Path.Combine(folder, OperatingSystem.IsWindows() ? "hbht.exe" : "hbht");
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (var arg in Editor)
            start.ArgumentList.Add(arg);
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start)!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception e)
        {
            Show($"Couldn't start {program}: {e.Message}");
            return 1;
        }
    }

    /// <summary>Says what went wrong: in a message box on Windows, where there's no console, on the error stream elsewhere.</summary>
    private static void Show(string message)
    {
        if (OperatingSystem.IsWindows())
            MessageBox(0, message, "HBHT Editor", 0x10);
        else
            Console.Error.WriteLine(message);
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string caption, uint type);
}
