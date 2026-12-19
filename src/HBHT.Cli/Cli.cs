/// <summary>What the <c>hbht</c> commands share: the usage text, and failing with a message.</summary>
internal static class Cli
{
    public const string Usage = $"""
    Usage:
      hbht identify <rom>
      hbht import <rom> [--out <dir>] [--keep-mushroom] [--keep-seams]
                                           the ROM as the base plugin the game loads (ADR 0001);
                                           default dir: aidyn.base in the data folder (HBHT_DATA);
                                           --keep-mushroom leaves the Roog Cave's mushroom where the ROM has it,
                                           in the way, rather than moving it aside;
                                           --keep-seams leaves the cracks between meshes
                                           unwelded, as the ROM has them
      hbht borg summary <rom>
      hbht borg dump <rom> [--out <dir>]     default dir: out/<version>/borg
      hbht db dump <rom> [--out <dir>]       default dir: out/<version>/db
      hbht textures <rom> [--out <dir>]      Borg1 and Borg8 as PNG; default dir: out/<version>/textures
      hbht scenes <rom> [<index>...] [--out <dir>]
                                           Borg5 scenes as glTF, with the Borg6s that animate them
                                           (all, or the given archive indices); default dir: out/<version>/scenes
      hbht dialogue <rom> [<index>...] [--out <dir>]
                                           Borg13 scripts as text (all, or the given archive indices);
                                           default dir: out/<version>/dialogue
      hbht audio <rom> [<index>...] [--plays <n>] [--out <dir>]
                                           Borg11 samples as WAV, and Borg12 sequences rendered to WAV
                                           (all, or the given archive indices), each played n times
                                           (default 1); default dir: out/<version>/audio
      hbht flag <flag>...                    what sets, clears and reads each flag, in the installed plugins: a base
                                           flag by its number, a mod's by its ID (sample:flag/asked)
      hbht conflicts                         the fields more than one installed plugin patches, and which wins (ADR 0005)
    {ReachReport.Usage}
    {CompareReport.Usage}
    {PlaythroughReport.Usage}
    {ReplayReport.Usage}
      hbht schema <dir>                      a JSON Schema per record type, for records (<type>.schema.json) and for
                                           patches to them (<type>.patch.schema.json), which editors validate mods by
      hbht strings <rom> <table>             one string table, numbered by line
      hbht strings <rom> [--out <dir>]       every string table as text, a file each;
                                           default dir: out/<version>/strings
      hbht save new [<save>]                 a new game as a save, with the installed plugins;
                                           default: new-game.json in the data folder's saves
      hbht save from <checkpoint> [<save>]   an ares checkpoint as a save; default: <its label>.json
                                           in the data folder's saves
      hbht save show <save>                  what the game makes of a save, loaded with the installed plugins
      hbht save pak <rom> [--pak <pak>]      the original's saves in a Controller Pak; default pak: the one ares
                                           keeps beside the ROM (<rom basename>.pak)
      hbht save to-pak <rom> <save> [<slot>] [--pak <pak>]
                                           a save as the original's, in a slot of the pak (A to P, default A),
                                           replacing the save there; a pak that isn't there is made, and one
                                           that is is kept first as <pak>.<time>.bak. Close ares first: it
                                           writes its pak back as it closes
      hbht save from-pak <rom> [<slot>] [--pak <pak>] [--out <save>]
                                           the original's save in a slot (default A) as a save; default:
                                           pak-<slot>.json in the data folder's saves
    """;

    public static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
