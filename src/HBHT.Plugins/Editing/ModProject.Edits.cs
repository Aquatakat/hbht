using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

// Editing: what's changed in the files as they're to be, each call a step that can be undone.
public sealed partial class ModProject
{
    internal static readonly JsonStyle DefaultStyle = new("\n", "  ");

    /// <summary>
    /// Makes a record <paramref name="record"/>: a new one of the mod's, if its ID is in the mod's namespace and there's none, else the fields
    /// of the mod's own that differ, or the smallest patch to another's, over the patches the mod already has. A field set back to what it is
    /// without the mod leaves the patch, and an empty patch goes. The mod's other objects, and the files' other text, stay as they are.
    /// </summary>
    /// <param name="record">
    /// The whole record, as <see cref="GetJson"/> gives it with what's to change changed. An element added to a script's nodes, a chunk's objects
    /// or an actor's states, where the record is another's, is named in the mod's namespace, <c>"mymod:shrine"</c>.
    /// </param>
    /// <param name="file">
    /// Where a record or patch the mod doesn't have yet goes, such as <c>records/quest.json</c>; null leaves it to the mod
    /// (docs/systems/mod-writer.md#where-it-goes). One it has stays where it is.
    /// </param>
    /// <exception cref="ModEditException">
    /// It can't be done, and nothing changed: no plugin the mod needs has the record, its file can't be read, or a patch can't say it.
    /// </exception>
    public RecordEdit Set(RecordId id, JsonObject record, string? file = null)
    {
        var want = RecordJson.Copy(record);
        want.Remove(PluginSet.SchemaField);
        if (want.ContainsKey("patch"))
            throw new ModEditException($"{id} is to be handed over as it should be, not as a patch.");
        if (want["id"] is { } named && (named is not JsonValue v || !v.TryGetValue(out string? spelt) || spelt != id.ToString()))
            throw new ModEditException($"The record's id is {named.ToJsonString()}, not {id}.");
        if (want["id"] is null)
        {
            want.Remove("id");
            want.Insert(0, "id", id.ToString());
        }
        if (RecordTypes.ClassOf(id.Type) is not { } type)
        {
            throw new ModEditException(id.Type == RecordTypes.MapObject ? $"{id} is one of its chunk's objects: change the chunk."
                : $"{id} names an asset, which has no record.");
        }
        file = file is null ? null : ModPaths.Check(file, ModPaths.Records, ".json");
        CheckLost(id);

        var look = Look(id);
        var own = id.Namespace == Id;
        if (!own && look.Before is null)
            throw new ModEditException(NotThere(id));
        var changed = false;
        var refused = ObjectsFor(id).Except(look.Live).Select(o => o.File).Distinct().ToList();
        Step($"Change {id}", () =>
        {
            if (look.Current is null)
            {
                AddObject(id, want, file);
                changed = true;
            }
            else if (look.Live.Count == 0)
            {
                var patch = new JsonObject();
                new PatchWriter(type, [patch], own: false, Id, look.Layouts).Write(look.Before!, look.Current, want);
                if (patch.Count > 0)
                {
                    patch.Insert(0, "patch", id.ToString());
                    AddObject(id, patch, file);
                    changed = true;
                }
            }
            else
            {
                changed = ChangeObjects(look, want, type, own);
            }
            if (changed && !RecordJson.Same(Look(id).Current, want, type))
            {
                // A patch of the mod's that couldn't merge over the record as it was may over the record as it is.
                if (refused.Count > 0)
                    throw new ModEditException($"{id} can't be made that while the mod has a patch to it that doesn't load, in {string.Join(", ", refused)}: put that right by hand first.");
                throw ModEditException.Writers(id.ToString());
            }
        });
        return new RecordEdit(id, changed, own ? [] : OrderNotKept(Look(id).Current!, want, type));
    }

    /// <summary>
    /// <see cref="Set(RecordId, JsonObject, string?)"/> with the record as its class, such as a spell <c>with { Stamina = 7 }</c>, which
    /// <see cref="TryGet"/> gave. What reading and writing it changes by itself (a number's last digits, a 0 written out, a field the class
    /// lacks) is left as the mod has it. A plugin's named elements go by the positions <see cref="TryGet"/> gave them; one added to another's
    /// record needs a name, which only JSON can give it.
    /// </summary>
    public RecordEdit Set<T>(RecordId id, T record, string? file = null) where T : class
    {
        if (RecordTypes.ClassOf(id.Type) != typeof(T))
            throw new ArgumentException($"A {id.Type} record isn't a {typeof(T).Name}.", nameof(record));
        var want = (JsonObject)JsonSerializer.SerializeToNode(record, PluginJson.Options)!;
        if (GetJson(id) is not { } raw)
            return Set(id, want, file);
        var canon = (JsonObject)JsonSerializer.SerializeToNode(Read<T>(raw, typeof(T), out var names), PluginJson.Options)!;
        Rename(canon);
        Rename(want);
        return Set(id, (JsonObject)RecordJson.Carry(raw, canon, want, typeof(T))!, file);

        // Positions as the names they were read from.
        void Rename(JsonObject json)
        {
            foreach (var r in PositionalLists.Refs(json, typeof(T)))
            {
                if (names?.GetValueOrDefault(r.List) is { } named && r.Value is JsonValue value && value.TryGetValue(out int position) && named.TryGetValue(position, out var name))
                    r.Set(JsonValue.Create(name));
            }
        }
    }

    /// <summary><see cref="Set(RecordId, JsonObject, string?)"/> with the record as it is, changed by <paramref name="change"/>: for a form that sets one field.</summary>
    public RecordEdit Change(RecordId id, Action<JsonObject> change)
    {
        var record = GetJson(id) ?? throw new ModEditException(NotThere(id));
        change(record);
        return Set(id, record);
    }

    /// <summary>
    /// Merges a patch into a record as the loader would, written as a mod's file has one (docs/systems/plugins.md) but for its <c>patch</c>, into the record as it is now: a list
    /// operation's places are those of the list <see cref="GetJson"/> gives. What can't merge is refused, all of it.
    /// </summary>
    /// <param name="file">Where the mod's patch goes if it has none to the record yet.</param>
    public RecordEdit Merge(RecordId id, JsonObject patch, string? file = null)
    {
        var record = GetJson(id) ?? throw new ModEditException(NotThere(id));
        var fields = Fields(patch);
        if (!MergePatch.TryApply(record, fields, RecordTypes.ClassOf(id.Type), _ => { }, Id, null, out var problems))
            throw new ModEditException($"{id}: {string.Join("\n", problems.Select(p => p.Message))}");
        return Set(id, record, file);
    }

    /// <summary>
    /// Takes a record of the mod's out, with the mod's patches to it, or every patch the mod has to another's record, which is then as it is
    /// without the mod: those that don't merge too, which would be left with nothing to be about. What names the record isn't changed:
    /// <see cref="PluginSet.Validate"/> finds it. Returns false if the mod doesn't have it.
    /// </summary>
    public bool Remove(RecordId id)
    {
        CheckLost(id);
        var objects = ObjectsFor(id);
        if (objects.Count == 0)
            return false;
        Step($"Remove {id}", () =>
        {
            foreach (var file in objects.GroupBy(l => l.File).ToList())
                Rewrite(file.Key, file.ToDictionary(l => l.Index, _ => (JsonObject?)null));
        });
        return true;
    }

    /// <summary>
    /// Changes the mod's name, version, author, description, dependencies and load-after, in the text of its <c>plugin.json</c>. A new ID is refused, as it's the
    /// namespace of every record the mod has and of every save that names one, and so is a new dependency that isn't installed or needs this mod.
    /// </summary>
    public void SetManifest(PluginManifest manifest)
    {
        CheckManifest(manifest, Manifest);
        var text = _files[PluginManifest.FileName];
        JsonObject old;
        try
        {
            old = (JsonObject)JsonNode.Parse(text.AsSpan(JsonSpan.Mark(text)), documentOptions: PluginJson.ModDocumentOptions)!;
        }
        catch (JsonException e)
        {
            // It reads, by the last of a field written twice, but which of them is meant isn't the writer's to say.
            throw new ModEditException($"{PluginManifest.FileName} has to be put right by hand before it's changed here: {PluginSet.ReasonAndLine(e)}", e);
        }
        Step("Change the mod's details", () =>
        {
            var want = RecordJson.Copy(old);
            foreach (var (name, value) in new (string, JsonNode?)[]
            {
                ("name", manifest.Name), ("version", manifest.Version), ("author", Said(manifest.Author)), ("description", Said(manifest.Description)), ("dependencies", List(manifest.Dependencies)), ("loadAfter", List(manifest.LoadAfter)),
            })
            {
                if (value is not null)
                    want[name] = value;
                else if (want[name] is not JsonArray { Count: 0 })
                    want.Remove(name);
            }
            var rewriter = new JsonRewriter(text, JsonStyle.Of(text, Style()));
            rewriter.Value(JsonSpan.Read(text), old, want);
            Put(PluginManifest.FileName, rewriter.Result());
        });

        static JsonNode? Said(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

        static JsonArray? List(IReadOnlyList<string>? ids) => ids is null or { Count: 0 } ? null : [.. ids.Select(i => (JsonNode)i)];
    }

    private void CheckManifest(PluginManifest manifest, PluginManifest? was)
    {
        if (was is not null && manifest.Id != was.Id)
            throw new ModEditException($"The mod's ID stays {was.Id}: it names every record the mod has, here, in other mods and in saves.");
        if (manifest.Import is not null)
            throw new ModEditException("Only what the importer writes is an import.");
        if (string.IsNullOrWhiteSpace(manifest.Name) || string.IsNullOrWhiteSpace(manifest.Version))
            throw new ModEditException("A mod has a name and a version.");
        foreach (var (ids, field) in new[] { (manifest.Dependencies, "dependencies"), (manifest.LoadAfter, "loadAfter") })
        {
            if (ids?.Any(i => !IsPluginId(i)) == true)
                throw new ModEditException($"\"{ids.First(i => !IsPluginId(i))}\" in {field} isn't a plugin's ID.");
            if (ids?.Contains(manifest.Id) == true)
                throw new ModEditException($"A mod can't be in its own {field}.");
        }
        foreach (var added in (manifest.Dependencies ?? []).Except(was?.Dependencies ?? []))
        {
            if (_others.FirstOrDefault(p => p.Manifest.Id == added) is not { } plugin)
                throw new ModEditException($"The mod can't need {added}, which isn't installed.");
            if (Needs(plugin.Manifest).Contains(manifest.Id))
                throw new ModEditException($"The mod can't need {added}, which needs it.");
        }
    }

    /// <summary>The text of one of the mod's Lua files, by its path in <c>lua/</c>, or null if there's none. What isn't UTF-8 in it is U+FFFD here, so it's to be shown and not edited.</summary>
    public string? Lua(string path) => _files.TryGetValue(LuaPath(path), out var text) ? Encoding.UTF8.GetString(text.AsSpan(JsonSpan.Mark(text))) : null;

    /// <summary>
    /// Makes a Lua file of the mod's, by its path in <c>lua/</c> (<c>bounty.lua</c>), <paramref name="source"/> as it is, or with null takes it out. One that isn't UTF-8 is
    /// left to the author, as what's made of the text <see cref="Lua"/> gives would have lost every accent in it.
    /// </summary>
    public void SetLua(string path, string? source)
    {
        var file = LuaPath(path);
        if (source is not null)
        {
            CheckCase(file);
            if (_files.TryGetValue(file, out var there) && PluginJson.LineNotUtf8(there) is { } line)
                throw new ModEditException($"{file} can't be changed here, as it isn't UTF-8 (line {line}). In your text editor, save the file as UTF-8.");
        }
        Step(source is null ? $"Remove {file}" : $"Change {file}", () =>
        {
            byte[] mark = _files.TryGetValue(file, out var was) ? was[..JsonSpan.Mark(was)] : [];
            Put(file, source is null ? null : [.. mark, .. Encoding.UTF8.GetBytes(source)]);
        });
    }

    /// <summary>Gives a Lua file of the mod's another path in <c>lua/</c>, byte for byte as it is.</summary>
    public void RenameLua(string path, string to)
    {
        var (file, now) = (LuaPath(path), LuaPath(to));
        if (!_files.TryGetValue(file, out var text))
            throw new ModEditException($"There's no {file}.");
        CheckCase(now);
        if (_files.ContainsKey(now))
            throw new ModEditException($"There's already a {now}.");
        Step($"Rename {file} to {now}", () =>
        {
            if (LuaFiles.IdOf($"{Id}:{path}") is { } was && LuaFiles.IdOf($"{Id}:{to}") is { } id)
                _names = NewIds.Joined(_names, new NewIds(new Dictionary<RecordId, RecordId> { [was] = id }));
            Put(file, null);
            Put(now, text);
        });
    }

    /// <summary>Refuses a file whose name differs from another's, here or still on disk, only by large and small letters, as either would be written over the other.</summary>
    private void CheckCase(string file)
    {
        if (_files.Keys.Concat(_disk.Keys).FirstOrDefault(f => f != file && string.Equals(f, file, StringComparison.OrdinalIgnoreCase)) is { } there)
            throw new ModEditException(OneToWindows(there, file));
    }

    internal static string OneToWindows(string there, string file) =>
        $"{there} and {file} are one file to Windows, which doesn't tell large letters from small. To change only those, give the file another name, save, and then give it this one.";

    private static string LuaPath(string path) => ModPaths.Check($"{LuaFiles.Folder}/{path}", LuaFiles.Folder, ".lua");

    // ---- The objects -----------------------------------------------------------------------------------------------------

    /// <summary>Why a record isn't there to change.</summary>
    private string NotThere(RecordId id) => id.Namespace == Id ? $"The mod has no {id}."
        : _others.Any(p => p.Manifest.Id == id.Namespace) && !Needs(Manifest).Contains(id.Namespace)
            ? $"{id} is {id.Namespace}'s, which the mod doesn't say it needs: add it to the mod's dependencies first."
            : $"No plugin the mod needs has {id}.";

    /// <summary>Refuses to write a record that a file or an object which can't be read seems to have, as there'd be two of it once that's put right.</summary>
    private void CheckLost(RecordId id)
    {
        if (WhyLost(id) is { } why)
            throw new ModEditException(why);
    }

    /// <summary>Why a record can't be written while a file that seems to have it can't be read, or null.</summary>
    internal string? WhyLost(RecordId id)
    {
        foreach (var file in _files.Keys.Where(IsRecords))
        {
            var read = Parse(file);
            if (read.Error is not null ? ModFile.Mentions(read.Text, id, patches: true)
                : read.Objects.Any(o => o.Json is null && ModFile.Mentions(read.Text.AsSpan(o.Span.Start, o.Span.End - o.Span.Start), id, patches: false)))
                return $"{file} has {id} in it but can't be read there, so it has to be put right by hand first{(read.Error is { } e ? $": {e}" : ".")}";
        }
        return null;
    }

    private bool ChangeObjects(Looked look, JsonObject want, Type type, bool own)
    {
        var sites = look.Live.Select(l => Fields(l.Object.Json!)).ToList();
        new PatchWriter(type, sites, own, Id, look.Layouts).Write(look.Before ?? [], look.Current!, want);
        var changed = false;
        foreach (var file in look.Live.Select((l, i) => (l.File, l.Index, l.Object, Site: sites[i])).GroupBy(l => l.File).ToList())
        {
            var changes = new Dictionary<int, JsonObject?>();
            foreach (var (_, index, was, site) in file)
            {
                // With what it has that isn't the record's: that it's a patch, and its schema.
                var now = (JsonObject)site.DeepClone();
                foreach (var (name, value) in was.Json!.Where(f => f.Key is "patch" or PluginSet.SchemaField))
                    now[name] = value?.DeepClone();
                now = RecordJson.Arrange(now, was.Json!, want);
                if (!RecordJson.Identical(was.Json, now))
                    changes[index] = was.IsPatch && site.Count == 0 ? null : now;
            }
            if (changes.Count > 0)
            {
                Rewrite(file.Key, changes);
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Changes objects of a file, or with null takes them out. A file left with no object goes, unless it has comments.</summary>
    private void Rewrite(string file, Dictionary<int, JsonObject?> changes)
    {
        var read = Parse(file);
        var rewriter = new JsonRewriter(read.Text, JsonStyle.Of(read.Text, Style()));
        if (read.IsList)
        {
            rewriter.File(read.Root!, [.. read.Objects.Select((o, i) => changes.TryGetValue(i, out var now) ? (Index: i, o.Json, Now: now, Stays: now is not null) : (i, null, null, true))
                .Where(o => o.Stays).Select(o => new JsonRewriter.Planned(o.Index, null, o.Json, o.Now))]);
        }
        else
        {
            rewriter.Value(read.Root!, read.Objects[0].Json, (JsonNode?)changes[0] ?? new JsonArray());
        }
        PutChecked(file, read, rewriter.Result(), changes, added: null);
    }

    private void AddObject(RecordId id, JsonObject o, string? file)
    {
        file = Named(file ?? FileFor(id));
        var read = _files.ContainsKey(file) ? Parse(file) : null;
        if (read?.Error is { } error)
            throw new ModEditException($"{file} can't be read, so nothing can be added to it: {error}");
        if (read is null || read.IsList && read.Objects.Count == 0 && !JsonSpan.HasComment(read.Text))
        {
            var style = Style();
            JsonNode root = read is null && ModPaths.HasFileEach(id) ? o : new JsonArray(o);
            Put(file, Encoding.UTF8.GetBytes(JsonLayout.Lines(root, style, "") + style.NewLine));
            return;
        }
        var rewriter = new JsonRewriter(read.Text, JsonStyle.Of(read.Text, Style()));
        if (read.IsList)
            rewriter.File(read.Root!, [.. read.Objects.Select((_, i) => new JsonRewriter.Planned(i, null, null, null)), new JsonRewriter.Planned(-1, null, null, o)]);
        else
            rewriter.Wrap(read.Root!, o);
        PutChecked(file, read, rewriter.Result(), [], o);
    }

    /// <summary>
    /// Where a new object goes when the caller doesn't say: the last file the mod keeps several objects in that has one of its type, unless
    /// it's of a type with a file for each record; else where the base plugin would have it (<see cref="ModPaths.Default"/>).
    /// </summary>
    private string FileFor(RecordId id)
    {
        if (!ModPaths.HasFileEach(id) && _files.Keys.Where(IsRecords).Order(ModPaths.LoadOrder)
            .LastOrDefault(f => Parse(f) is { IsList: true } read && read.Objects.Any(o => o.Id?.Type == id.Type)) is { } beside)
            return beside;
        var file = ModPaths.Default(id, Id);
        // Not in a file that can't be read, or that holds one object alone.
        for (var n = 2; _files.ContainsKey(file) && !Parse(file).IsList; n++)
            file = $"{ModPaths.Default(id, Id)[..^".json".Length]}_{n}.json";
        return file;
    }

    /// <summary>A file by the name the mod has it under, whatever case it's asked for in.</summary>
    private string Named(string file) => _files.Keys.FirstOrDefault(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase)) ?? file;

    /// <summary>The layout of the mod's other files, for a new one.</summary>
    private JsonStyle Style() => _files.Keys.Where(f => IsRecords(f) || f == PluginManifest.FileName).Order(ModPaths.LoadOrder)
        .Select(f => JsonStyle.Of(_files[f], DefaultStyle)).FirstOrDefault(DefaultStyle);

    /// <summary>Takes a file's new text once it's been read again and says what it's to and nothing else: every other object's text is the same.</summary>
    private void PutChecked(string file, ModFile was, byte[] text, Dictionary<int, JsonObject?> changes, JsonObject? added)
    {
        var now = ModFile.Read(text);
        var want = new List<(string? Text, JsonObject? Json)>();
        for (var i = 0; i < was.Objects.Count; i++)
        {
            if (!changes.TryGetValue(i, out var change))
                want.Add((TextOf(was, was.Objects[i]), null));
            else if (change is not null)
                want.Add((null, change));
        }
        if (added is not null)
            want.Add((null, added));
        if (now.Error is not null || now.Objects.Count != want.Count
            || now.Objects.Where((o, i) => want[i].Text is { } same ? TextOf(now, o) != same : !RecordJson.Identical(o.Json, want[i].Json)).Any())
            throw ModEditException.Writers(file);
        Put(file, want.Count == 0 && !JsonSpan.HasComment(text) ? null : text);

        static string TextOf(ModFile file, ModObject o) => Encoding.Latin1.GetString(file.Text, o.Span.Start, o.Span.End - o.Span.Start);
    }

    private static List<string> OrderNotKept(JsonObject now, JsonObject want, Type type) =>
        [.. RecordSchema.Properties(type).Values.Where(p => p.Keyed is { Positional: false } keyed && now[p.Name] is JsonArray a && want[p.Name] is JsonArray b
            && !a.Select(keyed.KeyOf).SequenceEqual(b.Select(keyed.KeyOf))).Select(p => p.Name)];

    // ---- Undoing ---------------------------------------------------------------------------------------------------------

    /// <param name="Names">The records and Lua files that it renamed, for whoever has them open.</param>
    private sealed record Done(string What, Dictionary<string, (byte[]? Was, byte[]? Now)> Files, NewIds? Names = null);

    private readonly List<Done> _done = [];
    private readonly List<Done> _undone = [];
    private Dictionary<string, (byte[]? Was, byte[]? Now)>? _step;

    /// <summary>What <see cref="Undo"/> would undo, in words, or null for nothing.</summary>
    public string? Undoable => _done.LastOrDefault()?.What;

    /// <summary>What <see cref="Redo"/> would do again, in words, or null for nothing.</summary>
    public string? Redoable => _undone.LastOrDefault()?.What;

    /// <summary>
    /// Makes several edits one to undo, such as a person and the post they stand at. If <paramref name="edits"/> throws, none of them is made.
    /// </summary>
    public void Together(string what, Action edits) => Step(what, edits);

    /// <summary>Undoes the last edit, saved or not; <see cref="Save"/> then writes the files as they were. Returns false with none.</summary>
    public bool Undo() => Move(_done, _undone, f => f.Was);

    /// <summary>Makes the last edit undone again. Returns false with none, as after another edit.</summary>
    public bool Redo() => Move(_undone, _done, f => f.Now);

    private bool Move(List<Done> from, List<Done> to, Func<(byte[]? Was, byte[]? Now), byte[]?> text)
    {
        if (_step is not null)
            throw new InvalidOperationException("Edits are being made together.");
        if (from.Count == 0)
            return false;
        var done = from[^1];
        from.RemoveAt(from.Count - 1);
        foreach (var (file, texts) in done.Files)
            Take(file, text(texts));
        to.Add(done);
        return true;
    }

    /// <summary>
    /// Notes the mod as it is, its files, what was read of the disk and the steps, and hands back what puts it all back: for a session, which can find only after a step that it
    /// can't be followed.
    /// </summary>
    internal Action Keep()
    {
        var (files, disk, done, undone) = (_files.ToList(), _disk.ToList(), _done.ToList(), _undone.ToList());
        return () =>
        {
            foreach (var (now, was) in new[] { (_files, files), (_disk, disk) })
            {
                now.Clear();
                foreach (var (file, text) in was)
                    now[file] = text;
            }
            foreach (var (now, was) in new[] { (_done, done), (_undone, undone) })
            {
                now.Clear();
                now.AddRange(was);
            }
            (_manifest, _byRecord) = (null, null);
        };
    }

    /// <summary>Makes edits as one step, or where they throw, none of them.</summary>
    private void Step(string what, Action edits)
    {
        var (outer, step) = (_step, new Dictionary<string, (byte[]? Was, byte[]? Now)>(StringComparer.OrdinalIgnoreCase));
        var names = _names;
        _step = step;
        try
        {
            edits();
        }
        catch
        {
            foreach (var (file, (was, _)) in step)
                Take(file, was);
            _names = names;
            throw;
        }
        finally
        {
            _step = outer;
        }
        foreach (var file in step.Where(f => Equal(f.Value.Was, f.Value.Now)).Select(f => f.Key).ToList())
            step.Remove(file);
        if (outer is null)
            (names, _names) = (_names, null);
        if (step.Count == 0)
            return;
        if (outer is null)
        {
            _done.Add(new Done(what, step, names));
            _undone.Clear();
            return;
        }
        foreach (var (file, (was, now)) in step)
            outer[file] = (outer.TryGetValue(file, out var before) ? before.Was : was, now);
    }

    /// <summary>Gives a file new text, or with null takes it out, as part of the step.</summary>
    private void Put(string file, byte[]? text)
    {
        file = Named(file);
        _step![file] = (_step.TryGetValue(file, out var before) ? before.Was : _files.GetValueOrDefault(file), text);
        Take(file, text);
    }

    private void Take(string file, byte[]? text)
    {
        if (text is null)
            _files.Remove(file);
        else
            _files[file] = text;
        _byRecord = null;
        if (file == PluginManifest.FileName)
            _manifest = null;
    }

    private static bool Equal(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && (ReferenceEquals(a, b) || a.AsSpan().SequenceEqual(b));
}
