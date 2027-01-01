using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Godot;

namespace HBHT;

/// <summary>
/// The icon on the program's window (docs/systems/releases.md#the-icons): the game's, or the editor's in its place, as they're one program.
/// </summary>
/// <remarks>
/// Godot would have Windows stretch one picture for both of a window's icons, the title bar's and the taskbar's. This hands it the frames
/// that the .ico has at just those sizes, which the display's scale decides.
/// </remarks>
internal static class WindowIcon
{
    /// <summary>The game's, <c>icon.ico</c>, and for other systems <c>icon.png</c>, which is the project's own.</summary>
    public const string Game = "icon";

    /// <summary>The editor's, <c>editor.ico</c> and <c>editor.png</c>.</summary>
    public const string Editor = "editor";

    private static string? _used;

    /// <summary>Puts an icon on the main window, for the rest of the run or until another.</summary>
    public static void Use(string name)
    {
        if (_used == name)
            return;
        _used = name;
        if (OperatingSystem.IsWindows())
            UseFrames($"res://{name}.ico");
        else if (DisplayServer.HasFeature(DisplayServer.Feature.Icon))
            DisplayServer.SetIcon(GD.Load<Texture2D>($"res://{name}.png").GetImage());
    }

    [SupportedOSPlatform("windows")]
    private static void UseFrames(string file)
    {
        const int SmallMetric = 49, LargeMetric = 11;     // SM_CXSMICON and SM_CXICON
        const uint SetIcon = 0x80;                        // WM_SETICON, of ICON_SMALL (0) or ICON_BIG (1)
        var window = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (window == 0)
            return;
        var ico = Godot.FileAccess.GetFileAsBytes(file);
        var dpi = GetDpiForWindow(window);
        foreach (var (which, metric) in new[] { (0, SmallMetric), (1, LargeMetric) })
        {
            var size = GetSystemMetricsForDpi(metric, dpi);
            var frame = Frame(ico, size);
            // The window has it until the program ends, and Windows takes it back then.
            if (CreateIconFromResourceEx(frame, (uint)frame.Length, true, 0x00030000, size, size, 0) is var icon and not 0)
                SendMessageW(window, SetIcon, which, icon);
        }
    }

    /// <summary>The frame of an .ico file for a size: the smallest that's as large, or else the largest.</summary>
    private static byte[] Frame(byte[] ico, int size)
    {
        // The header is 6 bytes, its last two the count; then 16 for each frame: its width first, 0 for 256, and its length and place last.
        var frames = Enumerable.Range(0, BitConverter.ToUInt16(ico, 4)).Select(i => 6 + 16 * i)
            .Select(at => (Width: ico[at] is 0 ? 256 : ico[at], Length: BitConverter.ToInt32(ico, at + 8), Start: BitConverter.ToInt32(ico, at + 12)))
            .OrderBy(f => f.Width).ToList();
        var (_, length, start) = frames.Find(f => f.Width >= size) is { Length: > 0 } fits ? fits : frames[^1];
        return ico[start..(start + length)];
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int metric, uint dpi);

    [DllImport("user32.dll")]
    private static extern nint CreateIconFromResourceEx(byte[] bits, uint length, bool icon, uint version, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint which, nint icon);
}
