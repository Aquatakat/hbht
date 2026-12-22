namespace HBHT.Plugins.Editing;

// The disk: reading the mod's files, finding them changed, and writing them.
public sealed partial class ModProject
{
    /// <summary>The files <see cref="Save"/> would write, add or take away, from the mod's folder.</summary>
    public IReadOnlyList<string> Unsaved => [.. _files.Keys.Union(_disk.Keys, StringComparer.OrdinalIgnoreCase)
        .Where(f => !Equal(_files.GetValueOrDefault(f), _disk.GetValueOrDefault(f))).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Writes every file that changed: the new texts are written beside the old ones, and only once they all are does each take its place. If any of them
    /// is no longer as it was read, or can't be written, none is changed. Returns the files written. The steps can still be undone, and saved again.
    /// </summary>
    /// <exception cref="ModEditException">
    /// With <see cref="ModEditException.ChangedOnDisk"/>, the files something else has changed, which <see cref="Refresh"/> leaves to the author too.
    /// </exception>
    public IReadOnlyList<string> Save()
    {
        if (_step is not null)
            throw new InvalidOperationException("Edits are being made together.");
        var files = Unsaved;
        if (files.Count == 0)
            return files;
        CheckIsThere();
        var changed = files.Where(f => !Equal(OnDisk(f), _disk.GetValueOrDefault(f))).ToList();
        if (changed.Count > 0)
            throw new ModEditException($"Nothing was saved, as something else has changed {string.Join(", ", changed)} since {(changed.Count == 1 ? "it was" : "they were")} read.", changed);

        var (written, made, beside) = (new List<string>(), new List<string>(), new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        try
        {
            foreach (var file in files.Where(_files.ContainsKey))
            {
                var path = PathOf(file);
                MakeFolder(Path.GetDirectoryName(path)!, made);
                beside[file] = $"{path}.{Guid.NewGuid():N}.tmp";
                Write(beside[file], _files[file]);
            }
            foreach (var file in files)
            {
                written.Add(file);
                Patiently(() =>
                {
                    if (beside.TryGetValue(file, out var temporary))
                        File.Move(temporary, PathOf(file), overwrite: true);
                    else
                        File.Delete(PathOf(file));
                });
            }
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            var left = written.Where(f => !Restore(f)).ToList();
            foreach (var temporary in beside.Values)
                Try(() => File.Delete(temporary));
            foreach (var directory in Enumerable.Reverse(made))
                Try(() => System.IO.Directory.Delete(directory));
            throw new ModEditException(left.Count == 0 ? $"Nothing was saved: {e.Message}"
                : $"Saving stopped partway ({e.Message}), and {string.Join(", ", left)} couldn't be put back as {(left.Count == 1 ? "it was" : "they were")}. The edits are still here: save again.", e);
        }
        foreach (var file in files)
            Note(file, _files.GetValueOrDefault(file));
        return files;
    }

    /// <summary>
    /// Reads again every file that something else changed, added or took away, as one step to undo, but for those with edits that aren't saved, which are returned:
    /// the author has to choose between the two (<see cref="Settle"/>).
    /// </summary>
    /// <remarks>
    /// Files that can't be read, as one that's still being written can't, are left as they were here, and so is a <c>plugin.json</c> that says nothing any more or is another
    /// mod's. Once the rest are read, that's a <see cref="ModEditException"/>. With the mod's folder gone, so is everything: nothing is taken away here.
    /// </remarks>
    public IReadOnlyList<string> Refresh()
    {
        var unsaved = Unsaved.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (conflicts, taken) = (new List<string>(), new List<(string File, byte[]? Text)>());
        ModEditException? unread = null;
        CheckIsThere();
        foreach (var file in NamesOnDisk().Union(_disk.Keys, StringComparer.OrdinalIgnoreCase).ToList())
        {
            try
            {
                var text = OnDisk(file);
                if (Equal(text, _disk.GetValueOrDefault(file)))
                    continue;
                if (file == PluginManifest.FileName)
                    CheckManifestReads(text);
                if (unsaved.Contains(file) && !Equal(text, _files.GetValueOrDefault(file)))
                    conflicts.Add(file);
                else
                    taken.Add((file, text));
            }
            catch (ModEditException e)
            {
                unread ??= e;
            }
        }
        // Reading them took a moment, in which the whole folder may have gone.
        CheckIsThere();
        TakeDisks(taken);
        return unread is null ? conflicts : throw unread;
    }

    /// <summary>
    /// Settles files that <see cref="Refresh"/> returned, changed both here and on disk: with <paramref name="keepEdits"/>, <see cref="Save"/>
    /// writes the edits over what's on disk now, else the disk's are read in place of the edits, as one step, which undone brings the edits back.
    /// </summary>
    public void Settle(IEnumerable<string> files, bool keepEdits)
    {
        var texts = files.Select(f => (File: f, Text: OnDisk(f))).ToList();
        foreach (var (_, text) in texts.Where(t => !keepEdits && t.File == PluginManifest.FileName))
            CheckManifestReads(text);
        if (!keepEdits)
        {
            TakeDisks(texts);
            return;
        }
        foreach (var (file, text) in texts)
            Note(file, text);
    }

    /// <summary>What a step that read files something else had changed is called, until whoever asked for it knows what came of it (<see cref="Call"/>).</summary>
    internal const string Outside = "Files changed outside";

    /// <summary>Takes the disk's texts of files, as one step.</summary>
    private void TakeDisks(IReadOnlyList<(string File, byte[]? Text)> files)
    {
        foreach (var (file, text) in files)
            Note(file, text);
        Step(Outside, () =>
        {
            foreach (var (file, text) in files)
                Put(file, text);
        });
    }

    /// <summary>The files the last step changed, which tell one step from another too; null with none.</summary>
    internal IReadOnlyCollection<string>? LastStep => _done.LastOrDefault()?.Files.Keys;

    /// <summary>Gives the last step another name.</summary>
    internal void Call(string what) => _done[^1] = _done[^1] with { What = what };

    /// <summary>Refuses to go by a folder that has gone, as while it's renamed or another branch is checked out, or the mod would be taken to have nothing in it.</summary>
    private void CheckIsThere()
    {
        if (_disk.ContainsKey(PluginManifest.FileName) && !File.Exists(PathOf(PluginManifest.FileName)))
            throw new ModEditException(System.IO.Directory.Exists(Directory) ? $"{Directory} has no {PluginManifest.FileName} any more. The mod is still here as it was: put the file back to go on."
                : $"The mod's folder has gone: {Directory}. The mod is still here as it was: put the folder back to go on.");
    }

    /// <summary>Reads every file again and forgets every edit that isn't saved.</summary>
    public void Reload()
    {
        var texts = NamesOnDisk().Distinct(StringComparer.OrdinalIgnoreCase).Select(f => (File: f, Text: OnDisk(f))).Where(f => f.Text is not null).ToList();
        CheckManifestReads(texts.FirstOrDefault(f => f.File == PluginManifest.FileName).Text);
        _files.Clear();
        _disk.Clear();
        _done.Clear();
        _undone.Clear();
        foreach (var (file, text) in texts)
        {
            Note(file, text);
            Take(file, text);
        }
    }

    /// <summary>Refuses to read the mod again without a <c>plugin.json</c> of its own, as everything goes by it.</summary>
    private void CheckManifestReads(byte[]? text)
    {
        try
        {
            if (text is not null && ReadManifest(text) is { } manifest && (_files.Count == 0 || manifest.Id == Id))
                return;
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new ModEditException($"The mod can't be read again, as its {PluginManifest.FileName} can't be: {PluginSet.ReasonAndLine(e)}", e);
        }
        throw new ModEditException($"The mod can't be read again, as its {PluginManifest.FileName} is gone or is another mod's.");
    }

    private string PathOf(string file) => Path.Combine(Directory, file);

    private void Note(string file, byte[]? text)
    {
        if (text is null)
            _disk.Remove(file);
        else
            _disk[file] = text;
    }

    private byte[]? OnDisk(string file)
    {
        try
        {
            return File.ReadAllBytes(PathOf(file));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            throw new ModEditException($"{file} can't be read: {e.Message}", e);
        }
    }

    private List<string> NamesOnDisk()
    {
        try
        {
            return [.. FilesOnDisk()];
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            throw new ModEditException($"The mod's folder can't be read: {e.Message}", e);
        }
    }

    /// <summary>The files a project edits: the manifest, the records, the Lua and the assets.</summary>
    private IEnumerable<string> FilesOnDisk()
    {
        var lua = Path.Combine(Directory, LuaFiles.Folder);
        return [PluginManifest.FileName, .. ModFile.Names(Directory), .. System.IO.Directory.Exists(lua)
            ? System.IO.Directory.EnumerateFiles(lua, "*.lua", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Directory, f).Replace('\\', '/')) : [], .. ModPaths.AssetNames(Directory)];
    }

    private static void Write(string path, byte[] text)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        stream.Write(text);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Does something to a file again for a moment where it can't be done, as Windows refuses to replace one that a virus scanner is still reading.</summary>
    private static void Patiently(Action action)
    {
        for (var wait = 10; ; wait *= 2)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (IsUnreadable(e) && wait < 500)
            {
                Thread.Sleep(wait);
            }
        }
    }

    /// <summary>Makes a folder and those it's in, noting each one made.</summary>
    private static void MakeFolder(string directory, List<string> made)
    {
        if (System.IO.Directory.Exists(directory))
            return;
        if (Path.GetDirectoryName(directory) is { } parent)
            MakeFolder(parent, made);
        System.IO.Directory.CreateDirectory(directory);
        made.Add(directory);
    }

    /// <summary>Puts a file back as it was before a save that failed, if it was changed.</summary>
    private bool Restore(string file) => Try(() =>
    {
        var was = _disk.GetValueOrDefault(file);
        if (Equal(OnDisk(file), was))
            return;
        if (was is null)
            File.Delete(PathOf(file));
        else
            File.WriteAllBytes(PathOf(file), was);
    });

    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (IsUnreadable(e) || e is ModEditException)
        {
            return false;
        }
    }
}
