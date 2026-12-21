using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

// The mod's files changed by something else while it's open: a text editor, the command line, git. They're read as they change, whatever window is in front, as a step that undoes
// as any other does. Where a file has edits here that aren't saved too, the author is asked which to keep, but never over what they're typing.
public partial class MainView
{
    // How often the files are looked at, and how often one that couldn't be read is tried again.
    private const double LookEvery = 0.3;
    private const int MostTries = 10;

    private readonly Button _both = new() { Name = "Both", Text = "Choose…", Visible = false, FocusMode = FocusModeEnum.None, Modulate = new Color(1, 0.8f, 0.4f) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private ModWatch? _watch;
    private ModSession? _watched;
    private Task<bool>? _looking;
    private double _sinceLook;
    private bool _changedOutside;
    private int _tries;
    // What was said of files that couldn't be read, while they can't be.
    private string? _unread;
    // The files changed both here and outside that the author hasn't chosen between.
    private IReadOnlyList<string> _undecided = [];
    // Those of them that have been asked about, and left so.
    private IReadOnlyList<string> _asked = [];

    /// <summary>Looks, now and then and off the main thread, whether the mod's files have changed, and reads them once they've stopped.</summary>
    private void LookAtFiles(double delta)
    {
        if (_state?.Session != _watched)
        {
            _watched = _state?.Session;
            _watch = _watched?.Mod is { } mod ? new ModWatch(mod.Directory) : null;
            (_looking, _changedOutside, _tries) = (null, false, 0);
            Undecided([]);
        }
        if (_watch is not { } watch)
            return;
        if (_looking is { IsCompleted: true } looked)
        {
            _changedOutside |= looked.IsCompletedSuccessfully && looked.Result;
            _looking = null;
        }
        _sinceLook += delta;
        if (_sinceLook < LookEvery)
            return;
        _sinceLook = 0;
        // Not under a question, whose answer is about the files as they were.
        if (_changedOutside && !_asking)
        {
            _changedOutside = false;
            ReadFiles();
        }
        var now = _clock.Elapsed;
        _looking ??= Task.Run(() => watch.Look(now));
    }

    /// <summary>Reads what changed. Returns false where something couldn't be, which is said.</summary>
    private bool ReadFiles()
    {
        if (_watched is not { Mod: not null } session)
            return true;
        // What's typed in a Lua file is an edit of the mod's like any other, which what's read isn't to go under.
        Workspace.TakeLua();
        try
        {
            Undecided(session.Refresh());
            // What was wrong isn't any more, as with a folder that's back, though nothing in it may have changed.
            if (_unread is not null && _message.Text == _unread)
                Say("The mod's files can be read again.");
            (_unread, _tries) = (null, 0);
            return true;
        }
        catch (ModEditException e)
        {
            Say(e.Message);
            _unread = _message.Text;
            // Something may have it open for a moment.
            _changedOutside = ++_tries < MostTries;
            return false;
        }
    }

    private void Undecided(IReadOnlyList<string> files)
    {
        _undecided = files;
        _asked = [.. _asked.Intersect(files)];
        _both.Visible = files.Count > 0;
        if (files.Count == 0)
            return;
        _both.Text = $"{(files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} files")} changed here and outside: choose…";
        _both.TooltipText = $"{string.Join("\n", files)}\n{(files.Count == 1 ? "It has" : "They have")} been changed by something else, and {(files.Count == 1 ? "has" : "have")} changes here that aren't saved.";
    }

    private void AskOfBoth()
    {
        if (!_asking)
            _ = Report(CheckFilesAsync());
    }

    /// <summary>Reads what something else changed in the mod's folder, and where a file has edits here too, has the author choose. Returns whether nothing is left undecided.</summary>
    private async Task<bool> CheckFilesAsync()
    {
        if (_watched is not { Mod: not null } session || !ReadFiles())
            return _watched?.Mod is null;
        if (_undecided is not { Count: > 0 } both)
            return true;
        _asked = both;
        var answer = await AskAsync(null, "Changed outside the editor",
            $"{string.Join(", ", both)} {(both.Count == 1 ? "has" : "have")} been changed by something else, and {(both.Count == 1 ? "has" : "have")} changes here that aren't saved. "
            + "Keeping yours writes over the other ones when you save. Taking the other ones puts them in place of yours, which Undo brings back.",
            "Keep my changes", "Take the other ones");
        if (answer is null || _state?.Session != session)
            return false;
        try
        {
            session.Settle(both, keepEdits: answer == "Keep my changes");
            Undecided([]);
            return true;
        }
        catch (ModEditException e)
        {
            Say(e.Message);
            return false;
        }
    }

    /// <summary>The window came back to the front: what's changed is read at once, and there's nothing being typed to ask over, unless it's been asked.</summary>
    private void OnFocusIn()
    {
        if (_asking)
            return;
        ReadFiles();
        if (_undecided.Except(_asked).Any())
            AskOfBoth();
    }
}
