using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace HBHT.Cli.Mod;

/// <summary>
/// Runs a program with a window so that its window is in nobody's way: on Windows on a desktop of its own, which isn't shown. A window anywhere on the user's, even off its edge, takes the
/// keys from whatever they're typing in for the seconds it's there.
/// </summary>
internal static class UnseenProcess
{
    /// <summary>Runs it to its end, and returns whether it got there in time; stopped otherwise.</summary>
    public static bool Run(string program, IReadOnlyList<string> arguments, TimeSpan most)
    {
        if (OperatingSystem.IsWindows())
            return OnOwnDesktop(program, arguments, most);
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException($"{program} couldn't be started.");
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return Ends(process, most);
    }

    private static bool Ends(Process process, TimeSpan most)
    {
        if (process.WaitForExit(most))
            return true;
        process.Kill(entireProcessTree: true);
        return false;
    }

    [SupportedOSPlatform("windows")]
    private static bool OnOwnDesktop(string program, IReadOnlyList<string> arguments, TimeSpan most)
    {
        const uint All = 0x10000000, NoWindow = 0x08000000;
        var name = $"hbht-{Environment.ProcessId}";
        var desktop = CreateDesktopW(name, 0, 0, 0, All, 0);
        if (desktop == 0)
            throw new IOException($"The picture can't be drawn out of sight: {new Win32Exception().Message}");
        try
        {
            var line = new StringBuilder(Quoted(program));
            foreach (var argument in arguments)
                line.Append(' ').Append(Quoted(argument));
            var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = name };
            if (!CreateProcessW(null, line, 0, 0, false, NoWindow, 0, null, ref start, out var made))
                throw new IOException($"{program} couldn't be started: {new Win32Exception().Message}");
            try
            {
                using var process = Process.GetProcessById(made.Id);
                return Ends(process, most);
            }
            catch (ArgumentException)
            {
                // It has ended already.
                return true;
            }
            finally
            {
                CloseHandle(made.Process);
                CloseHandle(made.Thread);
            }
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    /// <summary>An argument as a Windows command line has it: quoted where it has to be, with the backslashes before a quote doubled.</summary>
    private static string Quoted(string argument)
    {
        if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
            return argument;
        var quoted = new StringBuilder("\"");
        var slashes = 0;
        foreach (var c in argument)
        {
            if (c == '"')
                quoted.Append('\\', slashes + 1);
            slashes = c == '\\' ? slashes + 1 : 0;
            quoted.Append(c);
        }
        return quoted.Append('\\', slashes).Append('"').ToString();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X, Y, Width, Height, CharsAcross, CharsDown, Fill, Flags;
        public short Show, ReservedSize;
        public nint ReservedBytes, Input, Output, Error;
    }

    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int Id, ThreadId;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(nint desktop);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string? program, StringBuilder line, nint security, nint threadSecurity, bool inherits, uint flags, nint environment, string? folder,
        ref StartupInfo start, out ProcessInfo made);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);
}
