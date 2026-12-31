using System.Text;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Plugins.Forms;

/// <summary>What a typed name makes of an ID: what it's to be, or why it can't be.</summary>
public readonly record struct TypedId(RecordId? Now, string? WhyNot);

/// <summary>What a rename changes besides what's renamed, and what it can't change, in words.</summary>
/// <param name="Records">How many of the mod's records and patches name it.</param>
/// <param name="LuaFiles">How many of the mod's Lua files name it.</param>
/// <param name="LeftBehind">What goes on naming it by its old ID, a sentence each. Empty where nothing does.</param>
public sealed record RenameFacts(int Records, int LuaFiles, IReadOnlyList<string> LeftBehind)
{
    /// <summary>What names it and is to be changed with it, as a sentence.</summary>
    public string Follows => Records + LuaFiles == 0 ? "Nothing else in the mod names it." : $"{Naming} in the mod {(Records + LuaFiles == 1 ? "names" : "name")} it and will be changed too.";

    /// <summary>The same once it's done.</summary>
    public string Changed => Records + LuaFiles == 0 ? "Nothing else in the mod named it." : $"{Naming} that named it {(Records + LuaFiles == 1 ? "was" : "were")} changed too.";

    private string Naming => LuaFiles == 0 ? Some(Records, "record") : Records == 0 ? Some(LuaFiles, "Lua file") : $"{Some(Records, "record")} and {Some(LuaFiles, "Lua file")}";

    internal static string Some(int count, string what) => $"{count:N0} {(count == 1 ? what : what + "s")}";
}

/// <summary>What a rename did.</summary>
/// <param name="Renamed">Everything that has another ID, what was asked for first.</param>
/// <param name="Facts">As they were before it.</param>
public sealed record RenameDone(RecordId Now, IReadOnlyList<(RecordId Was, RecordId Now)> Renamed, RenameFacts Facts);

/// <summary>
/// Giving one of the mod's own records, assets, map objects or Lua files another ID (docs/systems/editor.md#renaming): what a typed name would make it, what goes with it, what follows and what's left behind,
/// and the edit. It's of the session as it is when it's made.
/// </summary>
public sealed class RecordRename
{
    private readonly ModSession _session;
    // How each of what's renamed together is called by the first one's new key.
    private readonly List<(RecordId Was, Func<string, string> Key)> _family = [];
    private readonly IReadOnlyDictionary<string, byte[]> _texts;
    private readonly IReadOnlyList<(string Name, string Directory)> _others;
    private readonly PluginCatalog _catalog;
    private readonly Lazy<RenameFacts> _facts;

    /// <param name="id">What's to be renamed. Whatever it is, this can be made of it: <see cref="WhyNot"/> says where it can't be.</param>
    public RecordRename(ModSession session, RecordId id)
    {
        (_session, Id, _catalog) = (session, id, session.Catalog);
        (_texts, _others) = (session.Mod?.Texts() ?? new Dictionary<string, byte[]>(), session.Mod?.Others ?? []);
        _facts = new Lazy<RenameFacts>(FindFacts);
        _family.Add((id, k => k));
        WhyNot = WhyNever();
        if (WhyNot is null)
            AddFamily();
    }

    public RecordId Id { get; }

    /// <summary>The catalog of the session as it was when this was made.</summary>
    public PluginCatalog Of => _catalog;

    /// <summary>Why it can't be renamed whatever is typed, as a sentence, or null.</summary>
    public string? WhyNot { get; }

    /// <summary>What's renamed with it, as they go by one name: a moving model's actor and animations, a song's samples.</summary>
    public IReadOnlyList<RecordId> Together => [.. _family.Skip(1).Select(f => f.Was)];

    /// <summary>The part of the ID that stays: <c>mymod:flag/</c>. For an object in another's chunk, the mod's namespace is in it too.</summary>
    public string Stays => Id.ToString()[..^Key.Length];

    /// <summary>The part that can be typed.</summary>
    public string Key => Id.Type == RecordTypes.MapObject && ChunkRecord.KeyOf(Id) is var key ? key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..] : Id.Key;

    /// <summary>Whether it's the mod's own, so that there may be renaming it. It's quick, where <see cref="WhyNot"/> has the whole answer.</summary>
    public static bool IsFor(ModSession session, RecordId id) => session.Mod is { } mod && (id.Namespace == mod.Id || id.Type == RecordTypes.MapObject && MapEdits.IsOwn(mod.Id, id)) && RecordNames.IsThere(session.Catalog, id);

    // ---- What can be ------------------------------------------------------------------------------------------------------

    private string? WhyNever()
    {
        if (_session.Mod is not { } mod)
            return "Open a mod to rename one of its records.";
        if (Id.Type == RecordTypes.MapObject)
        {
            if (!RecordNames.IsThere(_catalog, Id))
                return $"There's no {Id}.";
            return new RecordForm(_session, ChunkRecord.ChunkOf(Id)).WhyCantRename(MapEdits.PathOf(Id));
        }
        if (Id.Namespace == RecordId.EngineNamespace)
            return $"{Id} is part of HBHT itself, so it can't be renamed.";
        if (Id.Namespace != mod.Id)
            return $"{Id} is {(Id.Namespace == RecordId.BaseNamespace ? "the base game's" : $"{Id.Namespace}'s")}, so it can't be renamed. Only what {mod.Id} adds can be.";
        if (Id.Type == RecordTypes.Lua)
            return mod.Lua(Id.Key) is null ? $"The mod has no {Id}." : null;
        if (RecordTypes.Info(Id.Type).Singleton)
            return $"There is only one {FieldWords.TypeName(Id.Type)} record, so it can't be renamed.";
        if (mod.WhyLost(Id) is { } lost)
            return lost;
        if (!mod.Has(Id))
            return $"The mod has no {Id}.";
        if (Id.Type == RecordTypes.Animation && SceneOf(Id) is { } scene && Id.Key.StartsWith(PrefixOf(scene), StringComparison.Ordinal))
            return $"{Id} is one of the animations of {scene} and is named after it. Rename {scene} instead.";
        if (Id.Type == RecordTypes.Sample && Songs(mod).FirstOrDefault(s => SamplesOf(mod, s).Contains(Id)) is { Type: not null } song)
            return $"{Id} is one of the samples of {song} and is named after it. Rename {song} instead.";
        return null;
    }

    private static string PrefixOf(RecordId scene) => $"{scene.Key.Replace('/', '_')}_";

    /// <summary>The mod's own scene that an animation was brought in with or made for.</summary>
    private RecordId? SceneOf(RecordId animation) => ModClip.For(_session.Plugins, animation)?.Scene is { } scene && scene.Namespace == animation.Namespace && _session.Mod!.Asset(scene) is not null ? scene : null;

    private static IEnumerable<RecordId> Songs(ModProject mod) => mod.Records.Where(r => r.Type == RecordTypes.Sequence && r.Namespace == mod.Id);

    private static List<RecordId> SamplesOf(ModProject mod, RecordId song)
    {
        var named = mod.GetJson(song)?["instruments"] as System.Text.Json.Nodes.JsonArray ?? [];
        return [.. named.Select(i => RecordId.TryParse((i as System.Text.Json.Nodes.JsonObject)?["sample"]?.ToString(), out var id) ? id : (RecordId?)null).OfType<RecordId>().Distinct()
            .Where(s => s.Type == RecordTypes.Sample && s.Namespace == mod.Id && s.Key.StartsWith(ModuleSong.Prefix(song), StringComparison.Ordinal) && mod.Asset(s) is not null)];
    }

    /// <summary>What bringing a model or a song in again, or the game, finds by the first one's key (<see cref="BringIn.ActorOf"/>, <see cref="EmittersRecord.IdOf"/>).</summary>
    private void AddFamily()
    {
        var mod = _session.Mod!;
        if (Id.Type is RecordTypes.Scene or RecordTypes.Actor or RecordTypes.Emitters)
        {
            var scene = RecordId.Parse($"{Id.Namespace}:{RecordTypes.Scene}/{Id.Key}");
            var actor = BringIn.ActorOf(scene);
            var hasActor = mod.Has(actor) && mod.GetJson(actor)?["scene"]?.ToString() == scene.ToString();
            if (mod.Asset(scene) is null || Id == actor && !hasActor)
                return;
            foreach (var its in new[] { scene, hasActor ? actor : scene, EmittersRecord.IdOf(scene) }.Distinct().Where(i => i != Id && mod.Has(i)))
                _family.Add((its, k => k));
            var animations = _session.Plugins.LastAssetIds.Where(a => a.Type == RecordTypes.Animation && a.Namespace == mod.Id && a.Key.StartsWith(PrefixOf(scene), StringComparison.Ordinal) && SceneOf(a) == scene)
                .Distinct().OrderBy(a => a.Key, StringComparer.Ordinal);
            foreach (var animation in animations)
                _family.Add((animation, k => $"{k}_{animation.Key[PrefixOf(scene).Length..]}"));
        }
        else if (Id.Type == RecordTypes.Sequence)
        {
            foreach (var sample in SamplesOf(mod, Id))
                _family.Add((sample, k => $"{k}_{sample.Key[ModuleSong.Prefix(Id).Length..]}"));
        }
    }

    /// <summary>What it would be called by a name as it's typed: a key, or a whole ID of its type and the mod's namespace. It's quick, so that it can be asked at each key.</summary>
    public TypedId Called(string typed)
    {
        if (WhyNot is { } why)
            return new TypedId(null, why);
        try
        {
            var now = Read(typed.Trim());
            return now == Id ? new TypedId(null, "That is what it's called now.") : Taken(now) is { } taken ? new TypedId(null, taken) : new TypedId(now, null);
        }
        catch (ModEditException e)
        {
            return new TypedId(null, e.Message);
        }
    }

    private RecordId Read(string typed)
    {
        if (Id.Type == RecordTypes.Lua)
        {
            var its = $"{Id.Namespace}:{RecordTypes.Lua}/";
            var path = LuaEdits.PathOf(typed.StartsWith(its, StringComparison.Ordinal) ? typed[its.Length..] : typed);
            return LuaEdits.WhyNotCalled(_session, Id, path) is { } why ? throw new ModEditException(why) : LuaEdits.FileOf(_session, path);
        }
        if (Id.Type == RecordTypes.MapObject)
        {
            var chunk = ChunkRecord.ChunkOf(Id);
            var before = ChunkRecord.ObjectId(chunk, "0").ToString()[..^1];
            typed = typed.StartsWith(before, StringComparison.Ordinal) ? typed[before.Length..] : typed;
            // One that has a name keeps the mod's before it, where only a number was typed too.
            if (ChunkRecord.KeyOf(Id).Contains(':', StringComparison.Ordinal) && !typed.Contains(':', StringComparison.Ordinal) && ModSession.IdFor(typed) is { Length: > 0 } called)
                typed = $"{_session.Mod!.Id}:{called}";
            return ChunkRecord.ObjectId(chunk, new RecordForm(_session, chunk).KeyFor(MapEdits.PathOf(Id), typed));
        }
        var key = typed;
        if (typed.Contains(':', StringComparison.Ordinal))
        {
            var (colon, slash) = (typed.IndexOf(':', StringComparison.Ordinal), typed.IndexOf('/', StringComparison.Ordinal));
            if (slash < colon)
                throw new ModEditException($"Type a name, or a whole ID such as {Stays}{Key}.");
            var (space, type) = (typed[..colon].Trim(), typed[(colon + 1)..slash].Trim());
            if (space != Id.Namespace)
                throw new ModEditException($"It has to stay in the mod's namespace, {Id.Namespace}.");
            if (type != Id.Type)
                throw new ModEditException($"It's {FieldWords.A(FieldWords.TypeName(Id.Type))}, so its ID has to begin with {Stays}.");
            key = typed[(slash + 1)..];
        }
        key = ModSession.IdFor(key);
        if (key.Length == 0)
            throw new ModEditException("Type a name with a letter or a digit in it.");
        if (AssetCheck.ExtensionsOf(Id.Type).Count > 0 && ModPaths.IsReserved(key))
            throw new ModEditException($"Windows doesn't allow a file called {key}.");
        return RecordId.TryParse(Stays + key, out var now) ? now : throw new ModEditException($"{Stays}{key} can't be an ID.");
    }

    private string? Taken(RecordId now)
    {
        if (Id.Type is RecordTypes.MapObject or RecordTypes.Lua)
            return null;
        var (mod, ids) = (_session.Mod!, New(now));
        foreach (var its in ids.Values.Where(i => !ids.ContainsKey(i)))
        {
            if (mod.Has(its) || _catalog.Find(its) is not null)
                return $"There's already a {its}.";
            if (mod.WhyLost(its) is { } lost)
                return lost;
        }
        // Emitters go by their scene's key alone.
        if (Id.Type == RecordTypes.Scene && !ids.ContainsKey(EmittersRecord.IdOf(now)) && mod.Has(EmittersRecord.IdOf(now)))
            return $"There's already a {EmittersRecord.IdOf(now)}, which would become this model's.";
        return null;
    }

    private Dictionary<RecordId, RecordId> New(RecordId now) => _family.ToDictionary(f => f.Was, f => f.Was == Id ? now : RecordId.Parse($"{f.Was.Namespace}:{f.Was.Type}/{f.Key(now.Key)}"));

    // ---- What comes of it ------------------------------------------------------------------------------------------------

    /// <summary>
    /// What names it, and what will go on doing so by its old ID, whatever its new one is. It's worked out once, by reading the other mods and the player's saves, which may take a moment: any thread may ask
    /// for it, while the session goes on.
    /// </summary>
    public RenameFacts Facts => _facts.Value;

    private RenameFacts FindFacts()
    {
        if (WhyNot is not null)
            return new RenameFacts(0, 0, []);
        // Only an op names a Lua file, by a name that isn't its ID, and nothing keeps it.
        if (Id.Type == RecordTypes.Lua)
        {
            var file = HBHT.Plugins.LuaFiles.NameOf(Id);
            return new RenameFacts(LuaCaller.Of(_catalog, Id).Select(c => c.Record).Concat(MenuLuaUses.Of(_catalog, Id).Select(m => m.Id)).Distinct().Count(), 0, [.. InOthers(t => t.Contains($"\"{file}\"", StringComparison.Ordinal))]);
        }
        // Anything it could be called shows what's changed.
        var ids = new NewIds(_family.ToDictionary(f => f.Was, f => RecordId.Parse(Unused(f.Was))));
        var (naming, lua, left) = (new HashSet<RecordId>(), 0, new List<string>());
        var (unread, said, pieces) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var (file, bytes) in _texts.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var text = Encoding.UTF8.GetString(bytes);
            if (!ModPaths.IsRecords(file))
            {
                if (PluginJson.LineNotUtf8(bytes) is not null)
                {
                    if (ids.AreIn(text))
                        unread.Add(file);
                    continue;
                }
                var now = ids.InLua(text);
                if (now != text)
                    lua++;
                pieces.AddRange(ids.PutTogether(text).Select(p => $"{file}:{LineOf(text, p.At)}"));
                continue;
            }
            var read = ModFile.Read(bytes);
            if (read.Error is not null || read.Objects.Any(o => o.Json is null && ids.AreIn(Encoding.UTF8.GetString(bytes, o.Span.Start, o.Span.End - o.Span.Start))))
            {
                if (ids.AreIn(text))
                    unread.Add(file);
                if (read.Error is not null)
                    continue;
            }
            if (ids.In(read) is var (renamed, changes))
            {
                naming.UnionWith(changes.Keys.Select(i => read.Objects[i].Id).OfType<RecordId>());
                text = Encoding.UTF8.GetString(renamed);
            }
            // What's still there is a comment's, or what a field says in words.
            if (!unread.Contains(file))
                said.AddRange(ids.In(text).Select(at => $"{file}:{LineOf(text, at)}"));
        }
        naming.ExceptWith(_family.Select(f => f.Was));
        if (unread.Count > 0)
            left.Add($"{List(unread)} can't be read, so the old ID stays there.");
        if (pieces.Count > 0)
            left.Add($"Lua that seems to put the ID together from parts isn't changed: {List([.. pieces.Distinct()])}.");
        if (said.Count > 0)
            left.Add($"The old ID stays in {(said.Count == 1 ? "a comment or a text" : "comments or texts")}: {List([.. said.Distinct()])}.");
        left.AddRange(InOthers(ids.AreIn));
        var saves = SaveFile.In(Path.Combine(DataPaths.Beside(_session.PluginsFolder), "saves")).Count(s => ReadText(s) is { } text && ids.AreIn(text));
        if (saves > 0)
            left.Add($"{RenameFacts.Some(saves, "saved game")} {(saves == 1 ? "has" : "have")} the old ID and {(saves == 1 ? "isn't" : "aren't")} changed, so {(saves == 1 ? "it" : "they")} won't find it by the new one.");
        return new RenameFacts(naming.Count, lua, left);
    }

    private IEnumerable<string> InOthers(Func<string, bool> names)
    {
        var mods = _others.Where(o => TextsOf(o.Directory).Any(names)).Select(o => o.Name).ToList();
        if (mods.Count > 0)
            yield return $"{(mods.Count == 1 ? "Another installed mod names" : "Other installed mods name")} it and {(mods.Count == 1 ? "isn't" : "aren't")} changed: {List(mods)}.";
    }

    private static string Unused(RecordId id) => id.Type != RecordTypes.MapObject ? $"{id}_x"
        : ChunkRecord.KeyOf(id) is var key && key.Contains(':', StringComparison.Ordinal) ? $"{id}_x" : $"{id}0000";

    private static int LineOf(string text, int at) => text.AsSpan(0, at).Count('\n') + 1;

    private static string List(IReadOnlyList<string> what)
    {
        const int Most = 6;
        return what.Count <= Most ? string.Join(", ", what) : $"{string.Join(", ", what.Take(Most - 1))} and {what.Count - Most + 1} more";
    }

    /// <summary>The records and the Lua of a plugin's folder, as text, but for what can't be read.</summary>
    private static IEnumerable<string> TextsOf(string directory)
    {
        foreach (var (folder, pattern) in new[] { (ModPaths.Records, "*.json"), (HBHT.Plugins.LuaFiles.Folder, "*.lua") })
        {
            List<string> files;
            try
            {
                var path = Path.Combine(directory, folder);
                files = Directory.Exists(path) ? [.. Directory.EnumerateFiles(path, pattern, SearchOption.AllDirectories)] : [];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var file in files)
            {
                if (ReadText(file) is { } text)
                    yield return text;
            }
        }
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---- The edit --------------------------------------------------------------------------------------------------------

    /// <summary>Renames it by a name as it's typed, as one step. What can't be done is a <see cref="ModEditException"/>, and nothing changed.</summary>
    public RenameDone Do(string typed)
    {
        if (Called(typed) is not { Now: { } now } called)
            throw new ModEditException(Called(typed).WhyNot!);
        var facts = Facts;
        if (Id.Type == RecordTypes.Lua)
            LuaEdits.Rename(_session, Id, now.Key);
        else if (Id.Type == RecordTypes.MapObject)
            new RecordForm(_session, ChunkRecord.ChunkOf(Id)).Rename(MapEdits.PathOf(Id), ChunkRecord.KeyOf(now));
        else
            _session.Edit($"Rename {Id} to {now.Key}", mod => mod.Rename(new NewIds(New(now))));
        return new RenameDone(now, [.. New(now).Select(n => (n.Key, n.Value))], facts);
    }
}
