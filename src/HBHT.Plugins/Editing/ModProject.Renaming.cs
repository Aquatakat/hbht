using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Editing;

// Renaming (docs/systems/mod-writer.md#renaming): a record's or an asset's ID, with everything in the mod that names it.
public sealed partial class ModProject
{
    /// <summary>
    /// Gives records and assets of the mod's own other IDs, as one step, and has everything in the mod that names them name them by those: its records and patches, a map's keys among them, its Lua, comments
    /// included, and its animations, which say what scene they're for. Only the text of the IDs changes. An asset's file goes by its new name, byte for byte, and so does a record's where it's the one that
    /// <see cref="ModPaths.Default"/> gives it and there's nothing else in it.
    /// </summary>
    /// <remarks>
    /// Of a chunk's object, only what names it is changed: what the chunk calls it is the caller's to change, in the same step. A file that can't be read stays as it is, and so does Lua that isn't UTF-8.
    /// </remarks>
    /// <exception cref="ModEditException">One of them isn't the mod's, isn't there, or has a name that's taken, and nothing changed.</exception>
    public void Rename(NewIds ids, string? what = null)
    {
        var renamed = ids.All.Where(i => i.Key.Type != RecordTypes.MapObject).ToDictionary(i => i.Key, i => i.Value);
        foreach (var (was, now) in ids.All)
        {
            if (was.Type != now.Type || was.Namespace != now.Namespace && was.Type != RecordTypes.MapObject || was.Type == RecordTypes.Lua)
                throw new ArgumentException($"{was} can't become {now}.", nameof(ids));
        }
        if (ids.All.Values.Distinct().Count() < ids.All.Count)
            throw new ModEditException("Two of them would have one ID.");
        foreach (var (was, now) in renamed)
            CheckRename(was, now, isLeaving: renamed.ContainsKey(now));
        var before = renamed.Keys.ToDictionary(id => id, id => RecordTypes.ClassOf(id.Type) is null ? null : Look(id));
        Step(what ?? $"Rename {string.Join(", ", ids.All.Select(i => $"{i.Key} to {i.Value}"))}", () =>
        {
            _names = NewIds.Joined(_names, ids);
            foreach (var file in _files.Keys.Where(IsRecords).ToList())
            {
                var read = Parse(file);
                if (ids.In(read) is var (text, changes))
                    PutChecked(file, read, text, changes, added: null);
            }
            foreach (var (file, source) in LuaSources().ToList())
            {
                if (ids.InLua(source) is var now && now != source)
                    Put(file, [.. _files[file][..JsonSpan.Mark(_files[file])], .. Encoding.UTF8.GetBytes(now)]);
            }
            if (ids.All.Keys.Any(i => i.Type == RecordTypes.Scene))
            {
                foreach (var file in _files.Keys.Where(f => IsAnimation(f)).ToList())
                {
                    if (WithScene(_files[file], ids) is { } clip)
                        Put(file, clip);
                }
            }
            MoveFiles([.. renamed.SelectMany(i => AssetFilesOf(i.Key).Select(f => (f, RenamedAsset(f, i.Value))))]);

            // A record's own file, but where what it says would come of another order of files.
            foreach (var (was, now) in renamed.Where(i => RecordTypes.ClassOf(i.Key.Type) is not null && ModPaths.HasFileEach(i.Key)))
            {
                if (OwnFile(was, now) is not { } move || _files.ContainsKey(Named(move.To)) || _disk.Keys.Any(f => f != move.To && string.Equals(f, move.To, StringComparison.OrdinalIgnoreCase)))
                    continue;
                MoveFiles([move]);
                if (!IsAsWas(was, now))
                    MoveFiles([(move.To, move.From)]);
            }
            foreach (var (was, now) in renamed.Where(i => before[i.Key] is not null))
            {
                if (!IsAsWas(was, now))
                    throw ModEditException.Writers(was.ToString());
            }
        });

        bool IsAsWas(RecordId was, RecordId now)
        {
            var (old, look) = (before[was]!, Look(now));
            var want = (JsonObject?)old.Current?.DeepClone();
            ids.Rename(want, RecordTypes.ClassOf(was.Type) is { } type ? Forms.FieldType.Of(type) : null);
            return look.Live.Count == old.Live.Count && RecordJson.Identical(look.Current, want);
        }
    }

    private void CheckRename(RecordId was, RecordId now, bool isLeaving)
    {
        if (was.Namespace != Id)
            throw new ModEditException($"{was} is {was.Namespace}'s, so its ID can't be changed here.");
        if (!Has(was))
            throw new ModEditException(NotThere(was));
        CheckLost(was);
        CheckLost(now);
        if (isLeaving)
            return;
        if (ObjectsFor(now) is [var there, ..])
            throw new ModEditException($"There's already a {now}{(there.Object.IsPatch ? $", which {there.File} changes" : "")}.");
        if (AssetFilesOf(now) is [var file, ..])
            throw new ModEditException($"There's already a {now}: {file}.");
    }

    /// <summary>Every file of an asset by its name, whatever kind it is, one that the loader has something to say of among them.</summary>
    private List<string> AssetFilesOf(RecordId id)
    {
        var stem = $"{ModPaths.Assets}/{id.Namespace}/{id.Type}/{id.Key}";
        return [.. _files.Keys.Where(f => ModPaths.IsAsset(f) && f.Length > stem.Length && f[stem.Length] == '.' && f.LastIndexOf('.') == stem.Length && f.StartsWith(stem, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Whether the mod's files have a record or a patch to it, or a file for an asset, by an ID.</summary>
    internal bool Has(RecordId id) => ObjectsFor(id).Count > 0 || AssetFilesOf(id).Count > 0;

    private static string RenamedAsset(string file, RecordId now) => $"{ModPaths.Assets}/{now.Namespace}/{now.Type}/{now.Key}{file[file.LastIndexOf('.')..]}";

    /// <summary>Gives files other names, all at once, so that one may have the name that another had.</summary>
    private void MoveFiles(IReadOnlyList<(string From, string To)> moves)
    {
        var texts = moves.Select(m => (m.From, To: ModPaths.Check(m.To, m.To.Split('/')[0], Path.GetExtension(m.To)), Text: _files[Named(m.From)])).ToList();
        foreach (var (from, _, _) in texts)
            Put(from, null);
        foreach (var (_, to, text) in texts)
        {
            CheckCase(to);
            Put(to, text);
        }
    }

    /// <summary>The file that a record has to itself by its ID, and what that is by its new one; null where it's in one that its author named, or with others.</summary>
    private (string From, string To)? OwnFile(RecordId was, RecordId now)
    {
        var file = Named(ModPaths.Default(was, Id));
        return _files.ContainsKey(file) && Parse(file).Objects is [{ } only] && only.Id == now ? (file, ModPaths.Default(now, Id)) : null;
    }

    /// <summary>The mod's Lua files that are UTF-8, by their names from its folder.</summary>
    internal IEnumerable<(string File, string Source)> LuaSources() => _files.Where(f => IsLuaFile(f.Key) && PluginJson.LineNotUtf8(f.Value) is null)
        .Select(f => (f.Key, Encoding.UTF8.GetString(f.Value.AsSpan(JsonSpan.Mark(f.Value)))));

    private static bool IsLuaFile(string file) => file.StartsWith(LuaFiles.Folder + "/", StringComparison.Ordinal);

    private static bool IsAnimation(string file) => ModPaths.IsAsset(file) && file.Split('/') is [_, _, RecordTypes.Animation, ..] && file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The files that name an ID, as bytes: the records and the Lua. Later edits don't change it, so another thread may have it.
    /// </summary>
    internal IReadOnlyDictionary<string, byte[]> Texts() => _files.Where(f => IsRecords(f.Key) || IsLuaFile(f.Key)).ToDictionary(f => f.Key, f => f.Value);

    /// <summary>The folders of the plugins beside the mod, but for the base game's, with what each is called.</summary>
    internal IReadOnlyList<(string Name, string Directory)> Others => [.. _others.Where(p => p.Manifest.Id != RecordId.BaseNamespace).Select(p => (p.Manifest.Name, p.Directory))];

    /// <summary>An animation's file with the new ID of the scene it was made for, the first of its nodes' name (<see cref="ModClip"/>), or null where that's as it was or it's no such file.</summary>
    private static byte[]? WithScene(byte[] glb, NewIds ids)
    {
        // The JSON is the first part of the file, after a header: the file's length is at 8, the part's at 12, and it starts at 20.
        const int LengthAt = 8, PartAt = 12, Start = 20;
        if (glb.Length < Start || BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(PartAt)) is not (> 0 and var length) || length > glb.Length - Start)
            return null;
        var json = glb.AsSpan(Start, length).TrimEnd((byte)' ').ToArray();
        JsonSpan root;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o || !ModClip.IsClip(o))
                return null;
            root = JsonSpan.Read(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
        if (root.Members.FirstOrDefault(m => m.Name == "nodes").Value is not { Members: [{ Value: var first }, ..] } || first.Members.FirstOrDefault(m => m.Name == "name").Value is not { } name
            || ids.For(Encoding.UTF8.GetString(json, name.Start + 1, Math.Max(0, name.End - name.Start - 2))) is not { } now)
            return null;
        byte[] said = [.. json[..name.Start], .. Encoding.UTF8.GetBytes(JsonLayout.Name(now)), .. json[name.End..]];
        // It's filled up to a multiple of four with spaces.
        said = [.. said, .. Enumerable.Repeat((byte)' ', (4 - said.Length % 4) % 4)];
        byte[] file = [.. glb[..Start], .. said, .. glb[(Start + length)..]];
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(LengthAt), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(PartAt), said.Length);
        return file;
    }

    // ---- The steps that did ----------------------------------------------------------------------------------------------

    // The IDs that the step being made has changed so far.
    private NewIds? _names;

    /// <summary>What the last edit renamed, or null where it renamed nothing.</summary>
    internal NewIds? Renamed => _done.LastOrDefault()?.Names;

    /// <summary>What undoing the last edit that was undone gave back its old ID.</summary>
    internal NewIds? RenamedBack => _undone.LastOrDefault()?.Names?.Back();
}
