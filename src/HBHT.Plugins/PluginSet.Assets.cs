using System.Collections.Concurrent;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

// The plugins' asset files (docs/systems/plugins.md#a-mods-assets).
public sealed partial class PluginSet
{
    // By asset, the files of the plugins after the base that provide it, in load order. The base's own are found where they are, and listed only for who asks.
    private readonly Dictionary<(RecordId Id, string Extension), IReadOnlyList<AssetFile>> _modAssets = [];
    private Dictionary<(RecordId, string), AssetFile>? _assetFiles;
    private HashSet<RecordId>? _assetIds, _lastAssetIds;
    private ReplacedTextures? _replacedTextures;
    private Dictionary<RecordId, (int, int)>? _slots;
    private Dictionary<RecordId, List<RecordId>>? _clipsOf;
    private readonly ConcurrentDictionary<RecordId, (int Width, int Height)> _imageSizes = new();

    // ---- Loading ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Takes a mod's asset files, each of which replaces an earlier plugin's or is a new one in the mod's namespace. One that's neither, or that can't be
    /// drawn, is reported and left out, so that what it was to replace stays.
    /// </summary>
    private void AddAssets(Plugin plugin, HashSet<string> loaded)
    {
        var mod = plugin.Manifest.Id;
        if (mod == RecordId.BaseNamespace)
            return;
        foreach (var (name, path) in plugin.AssetFiles())
        {
            if (Unfit(name, path, out var id, out var extension) is { } problem)
            {
                Report(plugin, new LoadProblem(mod, problem, id) { File = name }, follows: id is { } of && _lost.IsBroken(of.Namespace));
                if (id is { } lost && !IsThere(lost, extension))
                    _lost.Add(lost);
                continue;
            }
            var key = (id!.Value, extension);
            _modAssets[key] = [.. _modAssets.GetValueOrDefault(key) ?? [], new AssetFile(id.Value, extension, path, mod)];
        }

        string? Unfit(string name, string path, out RecordId? id, out string extension)
        {
            // assets/<namespace>/<type>/<key>.<extension>
            var parts = name.Split('/')[1..];
            extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            id = null;
            if (parts.Length < 3)
                return $"The game doesn't look for a file here. An image of the mod's own goes in assets/{mod}/image, and one of the game's in assets/aidyn/image by its ID.";
            var text = $"{parts[0]}:{parts[1]}/{string.Join('/', [.. parts[2..^1], Path.GetFileNameWithoutExtension(parts[^1])])}";
            if (!RecordId.TryParse(text, out var parsed, out var error))
                return $"Its place and name aren't an asset's ID, {text}: {error}. A model of the mod's own is assets/{mod}/scene/<name>.glb, its name in small letters, digits and _.";
            id = parsed;
            if (AssetCheck.ExtensionsOf(parsed.Type) is not [var wanted, ..] all)
                return $"{FirstUpper(parsed.Type)} records have no file of their own.";
            if (!all.Contains(extension))
            {
                id = null;
                if (parsed.Type == RecordTypes.Sequence)
                    return $"A sound is an .ogg or a .wav, and this is .{extension}. {RecordingFile.SaveAs}";
                if (parsed.Type == RecordTypes.Typeface)
                    return $"A font's outlines are a .ttf or an .otf, and this is .{extension}.";
                return $"{FirstUpper(parsed.Type)} files are .{wanted}, and this is .{extension}.{(parsed.Type == RecordTypes.Scene ? " Export it as glTF Binary, or bring it in with the editor or mod bring." : extension is "jpg" or "jpeg" ? " Save it as a PNG." : "")}";
            }
            var its = extension;
            if (all.FirstOrDefault(e => e != its && _modAssets.GetValueOrDefault((parsed, e))?[^1].Plugin == mod) is { } other)
                return $"The mod has a .{other} for {parsed} as well, and only one of them can be used: take out the other.";
            if (parsed.Namespace != mod && !all.Any(e => IsThere(parsed, e)))
            {
                if (parsed is { Type: RecordTypes.Animation, Namespace: RecordId.BaseNamespace })
                    return AssetCheck.GamesAnimation;
                return parsed.Namespace == RecordId.BaseNamespace || loaded.Contains(parsed.Namespace)
                    ? $"There's no {parsed} to replace. A new one of the mod's goes in assets/{mod}/{parsed.Type}."
                    : $"There's no {parsed} to replace, as {parsed.Namespace} {(_loadIndex.ContainsKey(parsed.Namespace) ? "loads after this mod: add it to loadAfter or the dependencies" : "isn't installed")}.";
            }
            return AssetCheck.IsReady(parsed.Type) ? AssetCheck.Problem(parsed.Type, path) : null;
        }

        static string FirstUpper(string type) => char.ToUpperInvariant(type[0]) + type[1..];
    }

    /// <summary>Whether a plugin loaded so far has an asset.</summary>
    private bool IsThere(RecordId id, string extension) => _modAssets.ContainsKey((id, extension)) || InBase(id, extension) is not null;

    // ---- Finding ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The file that provides <paramref name="id"/>'s asset, from the last plugin that has one:
    /// <c>assets/&lt;namespace&gt;/&lt;type&gt;/&lt;key&gt;.&lt;extension&gt;</c>. A scene's is read by <see cref="OrdinaryModel.ReadFile"/>, as it may be a mod's.
    /// </summary>
    public string? FindAsset(RecordId id, string extension)
    {
        SetReads.Now?.Named.Add(id);
        return _modAssets.TryGetValue((id, extension), out var files) ? files[^1].Path : InBase(id, extension);
    }

    /// <summary>
    /// The recording, a WAV or an OGG, that's played for a sequence in place of its notes (docs/systems/audio.md#a-mods-own-sounds), or null for one that plays its notes. The last plugin loaded that has a file of
    /// either kind has its way.
    /// </summary>
    public string? FindRecording(RecordId id)
    {
        return LastOf(id) is { Extension: not "dcm" } last ? last.Path : null;
    }

    /// <summary>The last loaded of the mods' files for an asset whose file may be of several kinds.</summary>
    private AssetFile? LastOf(RecordId id)
    {
        SetReads.Now?.Named.Add(id);
        if (_modAssets.Count == 0)
            return null;
        AssetFile? last = null;
        foreach (var extension in AssetCheck.ExtensionsOf(id.Type))
        {
            if (_modAssets.TryGetValue((id, extension), out var files) && (last is null || LoadIndex(files[^1].Plugin) > LoadIndex(last.Plugin)))
                last = files[^1];
        }
        return last;
    }

    /// <summary>Whether a mod's file for an asset was left out as it can't be used, which is told where that was found.</summary>
    internal bool IsLeftOut(RecordId id) => _lost.Has(id);

    /// <summary>The sequences that mods have files for and no plugin has a record of, each with the mod.</summary>
    private IEnumerable<(RecordId, string)> RecordlessSounds => _modAssets.Where(a => a.Key.Id.Type == RecordTypes.Sequence && !Contains(a.Key.Id)).Select(a => (a.Key.Id, a.Value[^1].Plugin));

    /// <summary>The mods' recordings, by the sequence each is for.</summary>
    public IEnumerable<(RecordId Id, string Path)> Recordings() =>
        _modAssets.Keys.Select(k => k.Id).Where(i => i.Type == RecordTypes.Sequence).Distinct().Select(i => (i, FindRecording(i)!)).Where(r => r.Item2 is not null);

    private string? InBase(RecordId id, string extension)
    {
        foreach (var plugin in Plugins)
        {
            if (plugin.Manifest.Id != RecordId.BaseNamespace)
                continue;
            var path = Path.Combine([plugin.Directory, "assets", id.Namespace, id.Type, .. id.Key.Split('/')]) + "." + extension;
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    /// <summary>
    /// Every asset file, from the plugin that <see cref="FindAsset"/> would take it from. Files whose
    /// path isn't a record ID are left out.
    /// </summary>
    public IEnumerable<AssetFile> Assets()
    {
        SetReads.Now?.NoteEverything();
        return AssetFiles.Values;
    }

    // Listed once: a set is what it was when it loaded.
    private Dictionary<(RecordId, string), AssetFile> AssetFiles => LazyInitializer.EnsureInitialized(ref _assetFiles, ListAssets);

    /// <summary>The IDs with an asset, or for a set with one more plugin (<see cref="With"/>), those that plugin has one for.</summary>
    internal HashSet<RecordId> AssetIds => LazyInitializer.EnsureInitialized(ref _assetIds, () => [.. _below is null ? AssetFiles.Values.Select(a => a.Id) : LastAssets.Select(a => a.Id)]);

    /// <summary>The last plugin's asset files.</summary>
    private IEnumerable<AssetFile> LastAssets => _modAssets.Values.Select(f => f[^1]).Where(f => f.Plugin == Plugins[^1].Manifest.Id);

    /// <summary>What the last plugin has a file for.</summary>
    internal IReadOnlyCollection<RecordId> LastAssetIds => LazyInitializer.EnsureInitialized(ref _lastAssetIds, () => [.. LastAssets.Select(a => a.Id)]);

    private bool HasAsset(RecordId id) => AssetIds.Contains(id) || _below?.HasAsset(id) == true;

    private Dictionary<(RecordId, string), AssetFile> ListAssets()
    {
        var found = _below is { } below ? new Dictionary<(RecordId, string), AssetFile>(below.AssetFiles) : [];
        foreach (var plugin in _below is null ? Plugins.Where(p => p.Manifest.Id == RecordId.BaseNamespace) : [])
        {
            var root = Path.Combine(plugin.Directory, "assets");
            if (!Directory.Exists(root))
                continue;
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                // assets/<namespace>/<type>/<key>.<extension>, with nested keys as folders.
                var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var extension = Path.GetExtension(path);
                if (parts.Length < 3 || extension.Length < 2)
                    continue;
                parts[^1] = Path.GetFileNameWithoutExtension(parts[^1]);
                if (!RecordId.TryParse($"{parts[0]}:{parts[1]}/{string.Join('/', parts[2..])}", out var id))
                    continue;
                found[(id, extension[1..])] = new AssetFile(id, extension[1..], path, plugin.Manifest.Id);
            }
        }
        foreach (var (key, files) in _modAssets)
            found[key] = files[^1];
        return found;
    }

    /// <summary>The assets of the last plugin's that came, went or are another file than in a set with it over the same plugins, as it was before some edits.</summary>
    private IEnumerable<RecordId> AssetsSince(PluginSet before)
    {
        var (now, was) = (Hashes(this), Hashes(before));
        return now.Keys.Union(was.Keys).Where(id => now.GetValueOrDefault(id) != was.GetValueOrDefault(id));

        static Dictionary<RecordId, string> Hashes(PluginSet set)
        {
            var hashes = set.Plugins[^1].Assets?.Values.DistinctBy(a => a.Path).ToDictionary(a => a.Path, a => a.Hash);
            return set.LastAssets.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => string.Join(' ', g.Select(a => hashes?.GetValueOrDefault(a.Path) ?? "there")));
        }
    }

    /// <summary>The assets whose file more than one plugin has, besides one in its own namespace: the last one's is what's drawn.</summary>
    private IEnumerable<FieldConflict> AssetConflicts => _modAssets.GroupBy(a => a.Key.Id)
        // A sequence's may be of several kinds, of which one is played.
        .Select(g => g.SelectMany(a => a.Value).OrderBy(f => LoadIndex(f.Plugin)).ToList()).Select(files => new FieldConflict(files[0].Id, FieldConflict.File, [.. files.Select(f => f.Plugin).Where(p => p != files[0].Id.Namespace)]));

    // ---- Scenes and mods' animations -------------------------------------------------------------------------------------

    /// <summary>
    /// A scene's file with the animations of mods' own that a record plays on it: an actor's state, a cinematic's shot, a thing's in a composed shot or the title's (docs/formats/animation.md#a-mods-animations). Null where no plugin has
    /// the scene.
    /// </summary>
    /// <param name="and">One more to put in, for showing one that nothing plays yet.</param>
    public SceneFile? SceneFile(RecordId scene, RecordId? and = null)
    {
        if (FindAsset(scene, "glb") is not { } path)
            return null;
        IEnumerable<RecordId> clips = ClipsOf.GetValueOrDefault(scene) ?? [];
        if (and is { } more)
            clips = clips.Append(more).Distinct();
        return new SceneFile(scene, path) { Clips = [.. clips.OrderBy(c => c.ToString(), StringComparer.Ordinal).Select(c => (c, FindAsset(c, "glb")!)).Where(c => c.Item2 is not null)] };
    }

    /// <summary>The mods' animations that records play on each scene. Only what mods say can name one, so the game's own records needn't be read.</summary>
    private Dictionary<RecordId, List<RecordId>> ClipsOf => LazyInitializer.EnsureInitialized(ref _clipsOf, () =>
    {
        var clips = new Dictionary<RecordId, List<RecordId>>();
        if (!_modAssets.Keys.Any(k => k.Id.Type == RecordTypes.Animation))
            return clips;
        foreach (var id in _sources.Keys.Where(i => i.Type is RecordTypes.Actor or RecordTypes.Cinematic or RecordTypes.Shot or RecordTypes.Title))
            Look(Peek(id), null);
        return clips;

        // An actor names its scene once and an animation in each of its states; a shot and a fly-through name both, and a thing in a composed shot its model.
        void Look(System.Text.Json.Nodes.JsonNode? node, RecordId? scene)
        {
            if (node is System.Text.Json.Nodes.JsonArray list)
            {
                foreach (var element in list)
                    Look(element, scene);
            }
            else if (node is System.Text.Json.Nodes.JsonObject o)
            {
                scene = IdIn(o, "scene") ?? (IdIn(o, "model") is { Type: RecordTypes.Scene } model ? model : scene);
                if (scene is { } of && IdIn(o, "animation") is { Type: RecordTypes.Animation } clip && clip.Namespace != RecordId.BaseNamespace)
                {
                    if (!clips.TryGetValue(of, out var has))
                        clips[of] = has = [];
                    if (!has.Contains(clip))
                        has.Add(clip);
                }
                foreach (var (_, value) in o)
                    Look(value, scene);
            }
        }

        static RecordId? IdIn(System.Text.Json.Nodes.JsonObject o, string name) =>
            o[name] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string? text) && RecordId.TryParse(text, out var id) ? id : null;
    });

    // ---- Textures and images ---------------------------------------------------------------------------------------------

    /// <summary>
    /// The files that mods have in place of the base game's textures, by the number the base's models name each by (<see cref="SceneNames.Image"/>): its models have their
    /// textures inside them, and take these instead as they're loaded.
    /// </summary>
    public ReplacedTextures ReplacedTextures => LazyInitializer.EnsureInitialized(ref _replacedTextures, () => new ReplacedTextures(_modAssets
        .Where(a => a.Key.Id is { Type: RecordTypes.Texture, Namespace: RecordId.BaseNamespace }).ToDictionary(a => a.Key.Id.HexValue, a => a.Value[^1].Path)));

    /// <summary>
    /// How large an image is drawn, in the original's pixels; 0 × 0 if no plugin has it. It's what its PNG's header says, read once, but for a mod's, which may have more
    /// pixels than its place: one that replaces another is drawn at the size of the one it replaces, and a new portrait or icon at the size of the game's own.
    /// </summary>
    public (int Width, int Height) ImageSize(RecordId image)
    {
        SetReads.Now?.Named.Add(image);
        // Looked up before it's added: the sky asks every frame, and the factory is a new delegate each call.
        return _imageSizes.TryGetValue(image, out var known) ? known : _imageSizes.GetOrAdd(image, id =>
        {
            // What it was first, before any mod's: the base's, or a mod's own that another replaces.
            var first = InBase(id, "png") ?? (_modAssets.TryGetValue((id, "png"), out var files) ? files[0].Path : null);
            if (first is null || PngHeader.Size(first) is not { } size)
                return (0, 0);
            return id.Namespace != RecordId.BaseNamespace && Slots.TryGetValue(id, out var slot) ? slot : size;
        });
    }

    /// <summary>The size of the place that each image named by a mod's record as a portrait or an icon goes in, which every one of the base game's fills.</summary>
    private Dictionary<RecordId, (int, int)> Slots => LazyInitializer.EnsureInitialized(ref _slots, () =>
    {
        var slots = new Dictionary<RecordId, (int, int)>();
        // Only what mods say can name a mod's image.
        foreach (var id in _sources.Keys)
        {
            var (named, side) = id.Type switch
            {
                RecordTypes.Entity => ("portrait", 40),
                RecordTypes.Item => ("icon", 16),
                RecordTypes.Spell or RecordTypes.School or RecordTypes.Aspect or RecordTypes.Skill or RecordTypes.WeaponSkill => ("icon", 10),
                _ => ("", 0),
            };
            if (side > 0 && Peek(id)?[named] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string? text) && RecordId.TryParse(text, out var image))
                slots.TryAdd(image, (side, side));
        }
        return slots;
    });
}
