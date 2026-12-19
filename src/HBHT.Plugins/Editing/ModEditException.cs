namespace HBHT.Plugins.Editing;

/// <summary>An edit to a mod, or a save of one, that was refused. The message is worded for the mod's author, and nothing was changed.</summary>
public sealed class ModEditException : Exception
{
    public ModEditException(string message, Exception? inner = null) : base(message, inner)
    {
    }

    public ModEditException(string message, IReadOnlyList<string> changedOnDisk) : base(message) => ChangedOnDisk = changedOnDisk;

    /// <summary>For a save refused because they're no longer as they were read: the files, from the mod's folder.</summary>
    public IReadOnlyList<string> ChangedOnDisk { get; } = [];
}
