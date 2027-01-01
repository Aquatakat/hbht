/// <summary>What the <c>hbht</c> commands share: the usage text, and failing with a message.</summary>
internal static class Cli
{
    public const string Usage = $"""
    Usage:
      hbht-cli mod <command>                 finding, changing, checking and trying what's in a mod, for an AI, a script or
                                           anyone who'd rather type; hbht-cli mod help tells how
      hbht-cli identify <rom>
      hbht-cli import <rom> [--out <dir>] [--keep-mushroom] [--keep-seams] [--no-fixes] [--no-restored]
                                           the ROM as the base plugin the game loads (ADR 0001);
                                           default dir: aidyn.base in the data folder (HBHT_DATA);
                                           --keep-mushroom leaves the Roog Cave's mushroom where the ROM has it,
                                           in the way, rather than moving it aside;
                                           --keep-seams leaves the cracks between meshes
                                           unwelded, as the ROM has them;
                                           --no-fixes leaves out the bugfix mod, which goes
                                           beside the base plugin in a folder called fixes;
                                           --no-restored leaves out the restored content, scenes the
                                           game has and never plays, in a folder called restored
      hbht-cli borg summary <rom>
      hbht-cli borg dump <rom> [--out <dir>] default dir: out/<version>/borg
      hbht-cli db dump <rom> [--out <dir>]   default dir: out/<version>/db
      hbht-cli textures <rom> [--out <dir>]  Borg1 and Borg8 as PNG; default dir: out/<version>/textures
      hbht-cli scenes <rom> [<index>...] [--out <dir>]
                                           Borg5 scenes as glTF, with the Borg6s that animate them
                                           (all, or the given archive indices); default dir: out/<version>/scenes
      hbht-cli dialogue <rom> [<index>...] [--out <dir>]
                                           Borg13 scripts as text (all, or the given archive indices);
                                           default dir: out/<version>/dialogue
      hbht-cli audio <rom> [<index>...] [--plays <n>] [--out <dir>]
                                           Borg11 samples as WAV, and Borg12 sequences rendered to WAV
                                           (all, or the given archive indices), each played n times
                                           (default 1); default dir: out/<version>/audio
      hbht-cli flag <flag>...                what sets, clears and reads each flag, in the installed plugins: a base
                                           flag by its number, a mod's by its ID (sample:flag/asked)
      hbht-cli conflicts                     the fields more than one installed plugin patches, and which wins (ADR 0005)
    {ReachReport.Usage}
    {CompareReport.Usage}
    {PlaythroughReport.Usage}
    {BattleReport.Usage}
    {ReplayReport.Usage}
      hbht-cli schema <dir>                  a JSON Schema per record type, for records (<type>.schema.json) and for
                                           patches to them (<type>.patch.schema.json), which editors validate mods by
      hbht-cli strings <rom> <table>         one string table, numbered by line
      hbht-cli strings <rom> [--out <dir>]   every string table as text, a file each;
                                           default dir: out/<version>/strings
      hbht-cli save new [<save>]             a new game as a save, with the installed plugins;
                                           default: new-game.json in the data folder's saves
      hbht-cli save from <checkpoint> [<save>]   an ares checkpoint as a save; default: <its label>.json
                                           in the data folder's saves
      hbht-cli save show <save>              what the game makes of a save, loaded with the installed plugins
      hbht-cli save pak <rom> [--pak <pak>]  the original's saves in a Controller Pak; default pak: the one ares
                                           keeps beside the ROM (<rom basename>.pak)
      hbht-cli save to-pak <rom> <save> [<slot>] [--pak <pak>]
                                           a save as the original's, in a slot of the pak (A to P, default A),
                                           replacing the save there; a pak that isn't there is made, and one
                                           that is is kept first as <pak>.<time>.bak. Close ares first: it
                                           writes its pak back as it closes
      hbht-cli save from-pak <rom> [<slot>] [--pak <pak>] [--out <save>]
                                           the original's save in a slot (default A) as a save; default:
                                           pak-<slot>.json in the data folder's saves
    """;

    public static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}

/// <summary>The program a release has this beside (docs/systems/releases.md#the-command-line).</summary>
internal static class ReleasedProgram
{
    /// <summary>The release's folder, with the program and its PCK in it, or null in development: this runs from its data folder.</summary>
    public static string? Folder { get; } = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)) is { } folder
        && File.Exists(Path.Combine(folder, Name)) && File.Exists(Path.Combine(folder, "hbht.pck")) ? folder : null;

    /// <summary>The program's file.</summary>
    public static string Name => HBHT.Plugins.Updates.Installation.ProgramFile(OperatingSystem.IsWindows());
}
