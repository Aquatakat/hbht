namespace HBHT.Plugins.Editing;

/// <summary>An edit to a mod, or a save of one, that was refused. The message is worded for the mod's author, and nothing was changed.</summary>
public sealed class ModEditException : Exception
{
    public ModEditException(string message, Exception? inner = null) : base(message, inner)
    {
    }

    public ModEditException(string message, IReadOnlyList<string> changedOnDisk) : base(message) => ChangedOnDisk = changedOnDisk;

    /// <summary>
    /// For an edit that the writer got wrong, found as it checked what it had made: a mistake of the program's, not the author's, who's told of it like any other refusal
    /// rather than left with nothing happening.
    /// </summary>
    internal static ModEditException Writers(string what) =>
        new($"{what} didn't come out as it was to be, so nothing was changed. That's a mistake in this program, not in the mod: change the file by hand instead.") { IsWriters = true };

    /// <summary>Whether it's the writer's own mistake (<see cref="Writers"/>), which a test isn't to take for a refusal.</summary>
    internal bool IsWriters { get; private init; }

    /// <summary>For a save refused because they're no longer as they were read: the files, from the mod's folder.</summary>
    public IReadOnlyList<string> ChangedOnDisk { get; } = [];
}
