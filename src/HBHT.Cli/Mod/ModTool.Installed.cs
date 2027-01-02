using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Installed;

namespace HBHT.Cli.Mod;

// What's installed: the player's choices, and mods in a file (docs/systems/mods.md).
internal sealed partial class ModTool
{
    private void List()
    {
        var library = new ModLibrary(_plugins);
        _out.WriteLine(library.Mods.Count == 0 ? $"There are no mods in {_plugins} yet." : $"In {_plugins}, in the order they load:");
        foreach (var mod in library.Mods)
            _out.WriteLine($"  {mod.Folder}  {(mod.Error is { } error ? error : $"{mod.Name}, {mod.Version}{(mod.Needs.Count > 0 ? $", needs {string.Join(", ", mod.Needs)}" : "")}")}{(mod.IsOn ? "" : "  (off)")}");
    }

    private void Install(ModArgs args)
    {
        var mod = new ModLibrary(_plugins).Install(Path.Combine(_folder, args.Need("a .hbhp or a .zip")), args.Has("replace"));
        _out.WriteLine($"Installed {mod.Folder}: {mod.Name}, {mod.Version}{(mod.IsOn ? "" : ", which is off as it was")}.");
        if (new ModLibrary(_plugins).Lacks(mod.Folder) is { Count: > 0 } lacks)
            _out.WriteLine($"It needs {string.Join(", ", lacks)}, which {(lacks.Count == 1 ? "isn't" : "aren't")} installed: the game won't start with it on until {(lacks.Count == 1 ? "that is" : "they are")}.");
    }

    private void Uninstall(ModArgs args)
    {
        var (library, id) = (new ModLibrary(_plugins), args.Need("a mod's ID"));
        var others = library.NeededBy(id);
        library.Remove(id);
        _out.WriteLine($"Deleted {id}.{With("Turned off", others)}");
    }

    private void Turn(ModArgs args, bool on)
    {
        var id = args.Need("a mod's ID");
        var others = new ModLibrary(_plugins).Turn(id, on);
        _out.WriteLine($"{id} is {(on ? "on" : "off")}.{With(on ? "Turned on" : "Turned off", others)}");
    }

    private static string With(string what, IReadOnlyList<InstalledMod> others) => others.Count == 0 ? "" : $" {what} with it: {string.Join(", ", others.Select(m => m.Folder))}.";

    private void Order(ModArgs args)
    {
        var (library, id, places) = (new ModLibrary(_plugins), args.Need("a mod's ID"), args.Need("how many places later, or earlier with a number below 0"));
        if (!int.TryParse(places, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var by) || by == 0)
            throw new ModEditException($"How many places is a whole number, such as 1 or -1, not {places}.");
        for (var i = 0; i < Math.Abs((long)by) && (i == 0 || library.WhyNotMove(id, by) is null); i++)
            library.Move(id, by);
        List();
    }

    private void Package(ModArgs args)
    {
        var mod = Opened().Mod!;
        var to = Path.GetFullPath(Path.Combine(_folder, args.Next() ?? ModPackage.NameFor(mod.Manifest)));
        if (!SayProblems())
        {
            _failed = true;
            _out.WriteLine("It isn't packaged, as the game won't start with a mod that has problems.");
            return;
        }
        var package = ModPackage.Write(mod.Directory, to);
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Packaged {mod.Id} {mod.Manifest.Version} as {package.Path}: {package.Files} {(package.Files == 1 ? "file" : "files")}, {package.Bytes / 1048576.0:0.00} MB."));
        if (package.LeftOut.Count > 0)
            _out.WriteLine($"Left out: {string.Join(", ", package.LeftOut.Take(20))}{(package.LeftOut.Count > 20 ? $" and {package.LeftOut.Count - 20} more" : "")}.");
    }
}
