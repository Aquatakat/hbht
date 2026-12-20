using System.Diagnostics;
using System.Text;
using HBHT.Plugins;

namespace HBHT.Core.Playtest;

/// <summary>Something the game said as it was played: a warning of a script's or a Lua handler's, or an error.</summary>
public sealed record PlaytestMessage(string Text, bool IsError);

/// <summary>
/// The game being played from a <see cref="PlaytestFolder"/>, in a process and a window of its own, for as long as whoever started it runs. Its folder goes as it ends
/// (<see cref="HasEnded"/>) or is closed (<see cref="Dispose"/>).
/// </summary>
public sealed class PlaytestRun : IDisposable
{
    private readonly Process _process;
    private readonly PlaytestFolder _folder;
    private readonly PlaytestLog _log = new();
    private long _read;
    private bool _gone;

    private PlaytestRun(Process process, PlaytestFolder folder) => (_process, _folder) = (process, folder);

    /// <summary>Starts it. A program that can't be started throws as <see cref="Process.Start(ProcessStartInfo)"/> does, and the folder is deleted.</summary>
    /// <param name="program">HBHT's program, or in development Godot.</param>
    /// <param name="first">What Godot takes before the game's options: in development, the project.</param>
    public static PlaytestRun Start(string program, IEnumerable<string> first, PlaytestFolder folder)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            foreach (var argument in (IEnumerable<string>)[.. first, .. ArgumentsFor(folder)])
                start.ArgumentList.Add(argument);
            start.Environment[DataPaths.Variable] = folder.Path;
            return new PlaytestRun(Process.Start(start)!, folder);
        }
        catch
        {
            folder.Delete();
            throw;
        }
    }

    /// <summary>The program's arguments for a folder: Godot's own log there, then the game's options. The folder itself goes in the environment, as <see cref="DataPaths.Variable"/>.</summary>
    public static IReadOnlyList<string> ArgumentsFor(PlaytestFolder folder) => ["--log-file", folder.Log, .. folder.Options];

    /// <summary>Whether the game has ended, by itself or as the player closed it.</summary>
    public bool HasEnded => _gone || _process.HasExited;

    /// <summary>What it ended with, once it has (<see cref="HasEnded"/>).</summary>
    public int ExitCode => _gone || !_process.HasExited ? 0 : _process.ExitCode;

    /// <summary>Whether it ended otherwise than by being closed.</summary>
    public bool Failed => ExitCode != 0;

    /// <summary>What the game has said since this was last asked, off its log. Once it has ended, ask once more, and then dispose of this.</summary>
    public IReadOnlyList<PlaytestMessage> Read()
    {
        if (_gone || !File.Exists(_folder.Log))
            return [];
        try
        {
            using var file = new FileStream(_folder.Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length <= _read)
                return [];
            file.Position = _read;
            var bytes = new byte[file.Length - _read];
            file.ReadExactly(bytes);
            // Whole lines: the rest of one that's being written comes next time.
            var whole = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            _read += whole;
            return _log.Take(Encoding.UTF8.GetString(bytes, 0, whole));
        }
        catch (IOException)
        {
            return [];
        }
    }

    /// <summary>Closes the game, if it's still open, and deletes its folder.</summary>
    public void Dispose()
    {
        if (_gone)
            return;
        _gone = true;
        try
        {
            // Not asked to quit, which can take it seconds: nothing it has is to be kept.
            _process.Kill();
            _process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has ended.
        }
        _process.Dispose();
        _folder.Delete();
    }
}
