using System.Text.Json;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Installed;

/// <summary>A mod in the plugins folder, whether it's on or off.</summary>
/// <param name="Folder">Its folder's name, which is its ID unless <paramref name="Error"/> says otherwise.</param>
/// <param name="Manifest">What it says of itself, or null where that can't be read.</param>
/// <param name="Error">Why it can't be loaded at all, or null. What's wrong inside it only loading finds.</param>
public sealed record InstalledMod(string Folder, PluginManifest? Manifest, string? Error, bool IsOn)
{
    public string Name => Manifest?.Name ?? Folder;

    public string Version => Manifest?.Version ?? "";

    /// <summary>Whether it's one the importer writes (<see cref="ImporterMods"/>), which importing again brings back.</summary>
    public bool IsImporters => Manifest?.Import is not null;

    /// <summary>The mods it needs, the base game aside.</summary>
    public IReadOnlyList<string> Needs => [.. (Manifest?.Dependencies ?? []).Where(d => d != RecordId.BaseNamespace)];

    /// <summary>Whether it has to load after another: it needs it, or asks to come after it.</summary>
    internal bool IsAfter(string id) => Manifest is { } m && ((m.Dependencies ?? []).Contains(id) || (m.LoadAfter ?? []).Contains(id));
}

/// <summary>
/// The mods in a plugins folder, to turn on and off, put in order, install and remove (docs/systems/mods.md): what the mods page and <c>hbht-cli mod</c> both work on.
/// A change is kept at once, and what has loaded the plugins already goes on with them as they were. What can't be done is a <see cref="ModEditException"/>, and nothing has changed then.
/// </summary>
public sealed class ModLibrary
{
    // Where an archive is unpacked before its folder goes in place. The loader takes a folder with a plugin.json for a plugin, and this has none itself.
    private const string Installing = ".installing";

    private ModChoices _choices = ModChoices.None;

    public ModLibrary(string pluginsDirectory)
    {
        Directory = pluginsDirectory;
        Read();
    }

    public string Directory { get; }

    /// <summary>Every mod, in the order they load, those that are off where they'd be. The ones whose <c>plugin.json</c> can't be used come last.</summary>
    public IReadOnlyList<InstalledMod> Mods { get; private set; } = [];

    public InstalledMod? Find(string folder) => Mods.FirstOrDefault(m => m.Folder == folder);

    private InstalledMod Need(string folder) => Find(folder) ?? throw new ModEditException($"There's no mod {folder} in {Directory}.");

    /// <summary>Reads the folder again, as something else may have changed it.</summary>
    public void Read()
    {
        _choices = ModChoices.Read(Directory);
        var (good, bad) = (new Dictionary<string, Plugin>(StringComparer.Ordinal), new List<InstalledMod>());
        foreach (var directory in System.IO.Directory.Exists(Directory) ? System.IO.Directory.GetDirectories(Directory).Order(StringComparer.Ordinal).ToArray() : [])
        {
            var folder = Path.GetFileName(directory);
            if (string.Equals(folder, BasePlugin.Folder, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(directory, PluginManifest.FileName)))
                continue;
            try
            {
                var plugin = Plugin.Open(directory);
                if (plugin.Manifest.Id == folder && folder != RecordId.BaseNamespace)
                    good.Add(folder, plugin);
                else
                    bad.Add(new InstalledMod(folder, plugin.Manifest, $"Its folder has to be named for its ID, {plugin.Manifest.Id}.", _choices.IsOn(folder)));
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                bad.Add(new InstalledMod(folder, null, $"Its {PluginManifest.FileName} can't be read: {PluginSet.ReasonAndLine(e)}", _choices.IsOn(folder)));
            }
        }
        Mods = [.. PluginSet.LoadOrder([.. good.Values], [], new LostRecords(), _choices.Order).Select(p => new InstalledMod(p.Manifest.Id, p.Manifest, null, _choices.IsOn(p.Manifest.Id))), .. bad];
    }

    // ---- On and off ------------------------------------------------------------------------------------------------------

    /// <summary>The mods that are on and need this one, however indirectly, which go off with it.</summary>
    public IReadOnlyList<InstalledMod> NeededBy(string folder)
    {
        var gone = new HashSet<string>(StringComparer.Ordinal) { folder };
        for (var before = 0; before != gone.Count;)
        {
            before = gone.Count;
            gone.UnionWith(Mods.Where(m => m.IsOn && m.Needs.Any(gone.Contains)).Select(m => m.Folder));
        }
        return [.. Mods.Where(m => m.Folder != folder && gone.Contains(m.Folder))];
    }

    /// <summary>The mods that are off and this one needs, however indirectly, which go on with it.</summary>
    public IReadOnlyList<InstalledMod> NeedsOn(string folder)
    {
        var (seen, left) = (new HashSet<string>(StringComparer.Ordinal), new Queue<string>([folder]));
        while (left.TryDequeue(out var next))
        {
            if (seen.Add(next))
                foreach (var need in Find(next)?.Needs ?? [])
                    left.Enqueue(need);
        }
        return [.. Mods.Where(m => m.Folder != folder && !m.IsOn && seen.Contains(m.Folder))];
    }

    /// <summary>What a mod needs that isn't installed.</summary>
    public IReadOnlyList<string> Lacks(string folder) => [.. Need(folder).Needs.Where(n => Find(n) is null)];

    /// <summary>Turns a mod on, with those it needs, or off, with those that need it. Returns the others that went with it.</summary>
    public IReadOnlyList<InstalledMod> Turn(string folder, bool on)
    {
        Need(folder);
        var others = on ? NeedsOn(folder) : NeededBy(folder);
        var changed = others.Select(m => m.Folder).Append(folder).ToHashSet(StringComparer.Ordinal);
        Keep(_choices with { Off = [.. _choices.Off.Where(f => !changed.Contains(f)), .. on ? [] : changed.Order(StringComparer.Ordinal).ToArray()] });
        return others;
    }

    // ---- The order -------------------------------------------------------------------------------------------------------

    /// <summary>Why a mod can't go a place later, or with -1 a place earlier, in words, or null where it can.</summary>
    public string? WhyNotMove(string folder, int by)
    {
        var mod = Need(folder);
        if (mod.Error is not null)
            return "It can't be loaded.";
        var ordered = Mods.Where(m => m.Error is null).ToList();
        var at = ordered.IndexOf(mod) + Math.Sign(by);
        if (at < 0 || at >= ordered.Count)
            return by < 0 ? "It's the first already." : "It's the last already.";
        var (first, second) = by < 0 ? (ordered[at], mod) : (mod, ordered[at]);
        return second.IsAfter(first.Folder) ? $"{second.Name} has to load after {first.Name}." : null;
    }

    /// <summary>Has a mod load one place later, or with -1 one earlier. Of two that change the same thing, the later has its way.</summary>
    public void Move(string folder, int by)
    {
        if (WhyNotMove(folder, by) is { } why)
            throw new ModEditException(why);
        var order = Mods.Where(m => m.Error is null).Select(m => m.Folder).ToList();
        var at = order.IndexOf(folder);
        var to = at + Math.Sign(by);
        (order[at], order[to]) = (order[to], order[at]);
        Keep(_choices with { Order = order });
    }

    private void Keep(ModChoices choices)
    {
        choices.Write(Directory);
        Read();
    }

    // ---- Installing ------------------------------------------------------------------------------------------------------

    /// <summary>The archives put in the plugins folder whose mods aren't installed, or are in another version: for a player with a controller, whom a system's file window is no use to.</summary>
    public IReadOnlyList<ModArchive> Waiting()
    {
        var waiting = new List<ModArchive>();
        foreach (var file in System.IO.Directory.Exists(Directory) ? System.IO.Directory.GetFiles(Directory).Where(ModArchive.IsNamedOne).Order(StringComparer.Ordinal).ToArray() : [])
        {
            try
            {
                var archive = ModArchive.Open(file);
                if (Find(archive.Manifest.Id)?.Version != archive.Manifest.Version)
                    waiting.Add(archive);
            }
            catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException)
            {
                // Nothing to offer. Picked by hand, it says why.
            }
        }
        return waiting;
    }

    /// <summary>
    /// Installs an archive's mod, and turns it on. One that's installed already is replaced, whatever its version, if <paramref name="replace"/> says to, and is as on or off as it was:
    /// it's set aside until the new one is in place, and comes back if it can't be.
    /// </summary>
    /// <param name="discard">What becomes of the folder that's replaced, such as the recycle bin. Without it, it's deleted.</param>
    public InstalledMod Install(string archive, bool replace = false, Action<string>? discard = null)
    {
        var from = ModArchive.Open(archive);
        var id = from.Manifest.Id;
        var target = Path.Combine(Directory, id);
        var isThere = System.IO.Directory.Exists(target);
        if (isThere && !replace)
            throw new ModEditException($"{from.Manifest.Name} {Find(id)?.Version} is installed already.");
        var work = Path.Combine(Directory, Installing, Guid.NewGuid().ToString("N"));
        var (made, old) = (Path.Combine(work, "new", id), Path.Combine(work, "old", id));
        System.IO.Directory.CreateDirectory(made);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        try
        {
            from.Unpack(made);
            if (isThere)
                System.IO.Directory.Move(target, old);
            try
            {
                System.IO.Directory.Move(made, target);
            }
            catch when (isThere)
            {
                System.IO.Directory.Move(old, target);
                throw;
            }
            if (isThere)
                discard?.Invoke(old);
        }
        finally
        {
            Clear(work);
        }
        if (!isThere && !_choices.IsOn(id))
            Keep(_choices with { Off = [.. _choices.Off.Where(f => f != id)] });
        else
            Read();
        return Need(id);
    }

    /// <summary>Takes a mod's folder away, and turns off those that need it. The importer's stay, as they're turned off or left out of an import instead.</summary>
    /// <param name="discard">What becomes of the folder, such as the recycle bin, which has to take it. Without it, it's deleted.</param>
    public void Remove(string folder, Action<string>? discard = null)
    {
        var mod = Need(folder);
        if (mod.IsImporters)
            throw new ModEditException($"{mod.Name} comes with your import. Turn it off instead, or import again without it.");
        var others = NeededBy(folder).Select(m => m.Folder).ToList();
        var directory = Path.Combine(Directory, folder);
        if (discard is not null)
            discard(directory);
        else
            System.IO.Directory.Delete(directory, recursive: true);
        Keep(new ModChoices([.. _choices.Order.Where(f => f != folder)], [.. _choices.Off.Where(f => f != folder).Union(others)]));
    }

    private void Clear(string work)
    {
        try
        {
            System.IO.Directory.Delete(work, recursive: true);
            if (!System.IO.Directory.EnumerateFileSystemEntries(Path.Combine(Directory, Installing)).Any())
                System.IO.Directory.Delete(Path.Combine(Directory, Installing));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Something has a file of it open. It's never loaded from there.
        }
    }
}
