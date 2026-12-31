using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>What happened in a <see cref="ModSession"/>.</summary>
public enum SessionEvent
{
    /// <summary>An edit was made.</summary>
    Edited,
    /// <summary>The last edit was undone.</summary>
    Undone,
    /// <summary>An edit undone was made again.</summary>
    Redone,
    /// <summary>Files changed on disk were read, or the author chose between them and the edits.</summary>
    Refreshed,
    /// <summary>The mod was saved. The records are as they were.</summary>
    Saved,
    /// <summary><see cref="ModSession.CatchUpAsync"/> brought the atlas up to date, or finished checking. The records are as they were.</summary>
    CaughtUp,
}

/// <summary>A change to a <see cref="ModSession"/>, which every view of it hears of.</summary>
/// <param name="What">The step, in words, such as "Change Flames (aidyn:spell/0x0303)"; null for what isn't one.</param>
/// <param name="Records">The records that aren't what they were, made and taken out among them, and the mod's Lua files by their entries' IDs, in the catalog's order. Every record may be another where <paramref name="Everything"/>.</param>
/// <param name="Assets">Whether the mod's assets changed.</param>
/// <param name="Everything">Whether the plugins beneath the mod are others, as its dependencies changed.</param>
public sealed record SessionChange(SessionEvent Event, string? What, IReadOnlyList<RecordId> Records, bool Assets = false, bool Everything = false)
{
    /// <summary>The records, assets, map objects and Lua files that have another ID, each with that, or null for none. Undoing gives them their old ones back. What has one of them open goes on with it.</summary>
    public NewIds? Renamed { get; init; }
}

/// <summary>What's known of the problems in a session's plugins.</summary>
/// <param name="Report">What's been found so far, what loading left out among it.</param>
/// <param name="Left">How many records haven't been checked yet. Only with none is a report without problems a clean one.</param>
public sealed record SessionCheck(ValidationReport Report, int Left)
{
    /// <summary>What checks have found so far, while other threads may be going on with them.</summary>
    internal static SessionCheck Of(PluginSet.SetChecks checks)
    {
        // How many are left first: what's checked between the two is then in the report and still counted as left, never the other way about.
        var left = checks.Left;
        return new SessionCheck(checks.Report(), left);
    }

    public bool IsWhole => Left == 0;

    /// <summary>Whether the game would take the plugins: everything was checked, and nothing's wrong.</summary>
    public bool IsClean => IsWhole && Report.IsClean;

    public override string ToString() => (Report.Count, IsWhole) switch
    {
        (0, true) => "No problems",
        (0, false) => "Not checked yet",
        (var n, true) => $"{n:N0} {(n == 1 ? "problem" : "problems")}",
        (var n, false) => $"{n:N0} {(n == 1 ? "problem" : "problems")} so far",
    };
}

/// <summary>
/// What an editor has open (docs/systems/editor.md#the-session): a mod being edited, over the plugins it needs and nothing else that's installed, or
/// with none, everything installed, to browse. It holds the plugins as the edits leave them, saved or not, with what's built over them, and
/// keeps all of it up as edits are made.
/// </summary>
/// <remarks>
/// It's one thread's, as <see cref="ModProject"/> is, but for what <see cref="Plugins"/>, <see cref="Catalog"/>, <see cref="Quests"/> and
/// <see cref="Check"/> hand out: each edit makes new ones and leaves those as they were, so any thread may go on reading them. Opening another mod is a new
/// session.
/// </remarks>
public sealed class ModSession
{
    // How many of the records an edit affects it checks before it returns, besides its own. The rest are left for CatchUpAsync.
    private const int MostAtOnce = 64;

    private PluginSet.SetChecks _checks;
    private bool _questsAreOld = true;
    private CancellationTokenSource? _catchingUp;
    private SessionCheck? _check;
    // What the mod makes of the records asked about since each last changed.
    private readonly Dictionary<RecordId, RecordChange?> _changes = [];

    private ModSession(string pluginsFolder, ModProject? mod, PluginSet plugins)
    {
        (PluginsFolder, Mod, Plugins) = (pluginsFolder, mod, plugins);
        Catalog = PluginCatalog.Build(plugins);
        _checks = new PluginSet.SetChecks(plugins);
        // What the mods say is checked at once, as that's where nearly every problem is.
        _checks.Check([.. plugins.Ids.Where(id => plugins.Sources(id).Count > 0)]);
    }

    // ---- Opening ---------------------------------------------------------------------------------------------------------

    /// <summary>Everything installed in a plugins folder, past any mistakes in the mods, with none open to edit. A base plugin that can't be read throws.</summary>
    public static ModSession Browse(string pluginsFolder) => new(pluginsFolder, null, PluginSet.LoadInstalledWithProblems(pluginsFolder));

    /// <summary>A new mod in a plugins folder, which isn't there until it's saved. One that can't be made is a <see cref="ModEditException"/>.</summary>
    public static ModSession New(string pluginsFolder, PluginManifest manifest) => Over(pluginsFolder, ModProject.Create(pluginsFolder, manifest));

    /// <summary>The mod <paramref name="id"/> in a plugins folder. One that can't be opened is a <see cref="ModEditException"/>.</summary>
    public static ModSession Open(string pluginsFolder, string id) => Over(pluginsFolder, ModProject.Open(pluginsFolder, id));

    internal static ModSession Over(string pluginsFolder, ModProject mod) => new(pluginsFolder, mod, mod.Beneath.With(mod.Snapshot()));

    /// <summary>The mods in a plugins folder that can be opened, by ID: every plugin but the base game's whose <c>plugin.json</c> reads.</summary>
    public static IReadOnlyList<PluginManifest> ModsIn(string pluginsFolder)
    {
        var mods = new List<PluginManifest>();
        foreach (var directory in Directory.Exists(pluginsFolder) ? Directory.EnumerateDirectories(pluginsFolder) : [])
        {
            try
            {
                if (File.Exists(Path.Combine(directory, PluginManifest.FileName)) && Plugin.Open(directory).Manifest is { Import: null } manifest && manifest.Id == Path.GetFileName(directory))
                    mods.Add(manifest);
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // The loader says what's wrong with it.
            }
        }
        return [.. mods.OrderBy(m => m.Id, StringComparer.Ordinal)];
    }

    /// <summary>An ID for a mod by its name, <c>the_hermits_isle</c> for "The Hermit's Isle", or an empty one for a name with no letter or digit to make it of.</summary>
    public static string IdFor(string name)
    {
        var id = new System.Text.StringBuilder();
        foreach (var c in name.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
                id.Append(c);
            else if ((char.IsWhiteSpace(c) || c is '_' or '-' or '.' or ':' or '/') && id.Length > 0 && id[^1] != '_')
                id.Append('_');
        }
        return id.ToString().TrimEnd('_');
    }

    // ---- What's open -----------------------------------------------------------------------------------------------------

    public string PluginsFolder { get; }

    /// <summary>The mod that's open, or null while everything installed is browsed. Change it by <see cref="Edit"/> and the rest here, so that the session follows.</summary>
    public ModProject? Mod { get; }

    /// <summary>The plugins, with the mod as it is now.</summary>
    public PluginSet Plugins { get; private set; }

    /// <summary>What's in <see cref="Plugins"/>.</summary>
    public PluginCatalog Catalog { get; private set; }

    /// <summary>The quest atlas, as <see cref="CatchUpAsync"/> last made it: after an edit it's a moment behind. Null before that, and where a mistake in a mod keeps it from being made.</summary>
    public QuestIndex? Quests { get; private set; }

    /// <summary>The problems in <see cref="Plugins"/>, as far as they've been checked.</summary>
    public SessionCheck Check => _check ??= SessionCheck.Of(_checks);

    /// <summary>Everything the mod says, saved or not, against what's beneath it, record by record (<see cref="ModChanges"/>). Empty with no mod open.</summary>
    public IReadOnlyList<RecordChange> Changes => [.. Touched.OrderBy(id => id, PluginCatalog.InOrder).Select(ChangeTo).OfType<RecordChange>()];

    /// <summary>The records the mod says anything of, its own and others', its Lua files and its assets, in no order.</summary>
    public IReadOnlyCollection<RecordId> Touched => Mod is null ? [] : [.. Plugins.Touched.Concat(Plugins.Lua.All.Where(f => f.Plugin == Mod.Id).Select(f => f.Id)).Concat(Plugins.LastAssetIds).Distinct()];

    /// <summary>What the mod makes of a record, or null for one it says nothing of. Its values are the plugins' own: read them, don't change them.</summary>
    public RecordChange? ChangeTo(RecordId id)
    {
        // A mod's Lua is all its own: nothing can say anything of another's.
        if (id.Type == RecordTypes.Lua)
            return id.Namespace == Mod?.Id && Catalog.Peek(id) is not null ? new RecordChange(id, ChangeKind.Added, []) : null;
        if (IsAsset(id))
            return Mod is not null && Plugins.LastAssetIds.Contains(id) ? new RecordChange(id, id.Namespace == Mod.Id ? ChangeKind.Added : ChangeKind.Changed, []) : null;
        var hasFile = HasFile(id) && Plugins.LastAssetIds.Contains(id);
        if (Mod is not { } mod || !hasFile && !Plugins.Sources(id).Any(s => s.Plugin.Manifest.Id == mod.Id) || Plugins.GetJson(id) is not { } now)
            return null;
        if (!_changes.TryGetValue(id, out var change))
            _changes[id] = change = ModChanges.Between(id, mod.Beneath.GetJson(id), now);
        return change;
    }

    /// <summary>Whether the mod has edits that aren't saved, as a new one has.</summary>
    public bool HasUnsaved => Mod?.Unsaved.Count > 0;

    /// <summary>Something changed. It comes on the thread that changed it, and from <see cref="CatchUpAsync"/> where its caller's is continued.</summary>
    public event Action<SessionChange>? Changed;

    // ---- Editing ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Makes edits to the mod, as one step to undo, named as a person would say it. A <see cref="ModEditException"/> from them is the caller's to show:
    /// nothing has changed then, nor has it where anything else is thrown.
    /// </summary>
    public SessionChange Edit(string what, Action<ModProject> edits)
    {
        var mod = Open();
        return Step(mod, SessionEvent.Edited, what, () => mod.Together(what, () => edits(mod)));
    }

    /// <summary>Undoes the last step, or returns null with none.</summary>
    public SessionChange? Undo() => Mod is { Undoable: { } what } mod ? Step(mod, SessionEvent.Undone, what, () => mod.Undo()) : null;

    /// <summary>Makes the last step undone again, or returns null with none.</summary>
    public SessionChange? Redo() => Mod is { Redoable: { } what } mod ? Step(mod, SessionEvent.Redone, what, () => mod.Redo()) : null;

    /// <summary>Writes the mod's files (<see cref="ModProject.Save"/>) and returns those written.</summary>
    public IReadOnlyList<string> Save()
    {
        var files = Open().Save();
        Changed?.Invoke(new SessionChange(SessionEvent.Saved, null, []));
        return files;
    }

    /// <summary>
    /// Reads what else has changed in the mod's folder, as one step to undo, named for what it came to, "Files changed outside: Maren, 2 flags". Returns the files it left alone,
    /// as they have edits that aren't saved too: <see cref="Settle"/> those as the author says. Where some can't be read, that's a <see cref="ModEditException"/>, and the rest are.
    /// <see cref="ModWatch"/> says when there's something to read.
    /// </summary>
    public IReadOnlyList<string> Refresh() => Mod is { } mod ? Read(mod, mod.Refresh) : [];

    /// <summary>
    /// Settles files changed both here and on disk: the edits stay and are to be saved over the disk's, or the disk's are read in their place, as a step that brings the edits back if
    /// it's undone.
    /// </summary>
    public void Settle(IReadOnlyList<string> files, bool keepEdits) => Read(Open(), () =>
    {
        Open().Settle(files, keepEdits);
        return files;
    });

    private IReadOnlyList<string> Read(ModProject mod, Func<IReadOnlyList<string>> read)
    {
        IReadOnlyList<string> left = [];
        ExceptionDispatchInfo? unread = null;
        Step(mod, SessionEvent.Refreshed, null, () =>
        {
            try
            {
                left = read();
            }
            catch (ModEditException e)
            {
                // The rest was read all the same.
                unread = ExceptionDispatchInfo.Capture(e);
            }
        });
        unread?.Throw();
        return left;
    }

    /// <summary>
    /// Changes the mod and brings everything up to it, but for what's left to <see cref="CatchUpAsync"/>, then tells of it. Where either can't be done, both are left as they
    /// were, so that a step that's said to have failed isn't there to be saved.
    /// </summary>
    private SessionChange Step(ModProject mod, SessionEvent why, string? what, Action change)
    {
        var (back, last) = (mod.Keep(), mod.LastStep);
        Func<SessionChange> take;
        try
        {
            change();
            // Reading files is a step too, named for what it came to.
            take = Follow(mod, why, what, why == SessionEvent.Refreshed && mod.LastStep != last ? mod.LastStep : null, why switch
            {
                SessionEvent.Edited => mod.LastStep != last ? mod.Renamed : null,
                SessionEvent.Undone => mod.RenamedBack,
                SessionEvent.Redone => mod.Renamed,
                _ => null,
            });
        }
        catch
        {
            back();
            throw;
        }
        return take();
    }

    /// <summary>What reading changed files came to, in words: the records by name, or so many of a type.</summary>
    private static string Outside(IReadOnlyList<RecordId> records, PluginCatalog was, PluginCatalog now, IReadOnlyCollection<string> files)
    {
        const int Most = 4;
        var parts = records.GroupBy(r => (r.Type, IsThere: r.Type == RecordTypes.Lua || IsAsset(r) ? now.Find(r) is not null : now.Plugins.Contains(r)))
            .Select(t => (t.Count() > 1 ? $"{t.Count()} {Forms.FieldWords.Many(Forms.FieldWords.TypeName(t.Key.Type))}" : Forms.RecordNames.Of(t.Key.IsThere ? now : was, t.First()))
                + (t.Key.IsThere ? "" : " taken out"))
            .Concat(files.Where(f => !ModPaths.IsRecords(f) && !IsLua(f) && !ModPaths.IsAsset(f)).Order(StringComparer.Ordinal)).ToList();
        if (parts.Count == 0)
            parts = [.. files.Order(StringComparer.Ordinal)];
        return $"{ModProject.Outside}: {string.Join(", ", parts.Take(parts.Count > Most ? Most - 1 : Most))}{(parts.Count > Most ? $" and {parts.Count - Most + 1} more" : "")}";
    }

    private static bool IsAsset(RecordId id) => RecordTypes.ClassOf(id.Type) is null && id.Type is not (RecordTypes.MapObject or RecordTypes.Lua);

    /// <summary>Whether what a record or an asset is may be a file of a mod's: a sequence is a record that may have one.</summary>
    private static bool HasFile(RecordId id) => IsAsset(id) || AssetCheck.ExtensionsOf(id.Type).Count > 0;

    private static bool IsLua(string file) => file.StartsWith(LuaFiles.Folder + "/", StringComparison.Ordinal) && LuaFiles.IsPath(file[(LuaFiles.Folder.Length + 1)..]);

    private ModProject Open() => Mod ?? throw new InvalidOperationException("No mod is open.");

    /// <summary>Works out what everything comes to with what the mod says now, and changes nothing here until what it returns is called, which doesn't fail.</summary>
    /// <param name="read">The files whose reading was a step, which is named for what it came to.</param>
    /// <param name="renamed">What has another ID by it.</param>
    private Func<SessionChange> Follow(ModProject mod, SessionEvent why, string? what, IReadOnlyCollection<string>? read, NewIds? renamed)
    {
        var plugins = mod.Beneath.With(mod.Snapshot());
        var written = SameFiles(plugins.Plugins[^1], Plugins.Plugins[^1]);
        if (plugins.Since(Plugins) is not { } change)
        {
            // Over other plugins than it was, so nothing that was worked out stands.
            var (built, afresh) = (PluginCatalog.Build(plugins), new PluginSet.SetChecks(plugins));
            afresh.Check([.. plugins.Ids.Where(id => plugins.Sources(id).Count > 0)]);
            Name([], built);
            return () =>
            {
                Take(built, afresh);
                _questsAreOld = true;
                _changes.Clear();
                return Tell(new SessionChange(why, what, [], Assets: true, Everything: true) { Renamed = renamed });
            };
        }
        var assets = change.Named.Any(HasFile);
        var nothing = change.Records.Count == 0 && change.Named.Count == 0 && change.Lua.Count == 0;
        if (nothing && written)
            return () => new SessionChange(why, what, []);
        plugins.Adopt(Plugins, change);
        var catalog = nothing ? Catalog.Over(plugins) : Catalog.Update(plugins, change);
        var checks = _checks.CarryTo(plugins, change, out var affected);
        // The mod's own records first. Where an edit affects very many others, as one to the battle rules might, they're left for later.
        checks.Check([.. affected.OrderBy(id => change.Records.Contains(id) ? 0 : 1).Take(change.Records.Count + MostAtOnce)]);
        var records = change.Records.Concat(change.LuaFiles).Concat(change.Named.Where(HasFile)).Distinct().OrderBy(id => id, PluginCatalog.InOrder).ToList();
        Name(records, catalog);
        return () =>
        {
            Take(catalog, checks);
            foreach (var id in change.Records)
                _changes.Remove(id);
            _questsAreOld |= !nothing;
            return Tell(new SessionChange(why, what, records, assets) { Renamed = renamed });
        };

        void Name(IReadOnlyList<RecordId> changed, PluginCatalog now)
        {
            if (read is not null)
                mod.Call(what = Outside(changed, Catalog, now, read));
        }

        void Take(PluginCatalog catalog, PluginSet.SetChecks checks)
        {
            _catchingUp?.Cancel();
            (Plugins, Catalog, _checks, _check) = (plugins, catalog, checks, null);
        }
    }

    private static bool SameFiles(Plugin a, Plugin b) =>
        Same(a.Files!, b.Files!, (x, y) => ReferenceEquals(x, y) || x.AsSpan().SequenceEqual(y)) && Same(a.Assets!, b.Assets!, (x, y) => x.Hash == y.Hash);

    private static bool Same<T>(IReadOnlyDictionary<string, T> a, IReadOnlyDictionary<string, T> b, Func<T, T, bool> same) =>
        a.Count == b.Count && a.All(f => b.TryGetValue(f.Key, out var other) && same(f.Value, other));

    private SessionChange Tell(SessionChange change)
    {
        Changed?.Invoke(change);
        return change;
    }

    /// <summary>
    /// Does on other threads what the last change left, the atlas and the records not checked yet, and tells of each as it's done. Call it after
    /// opening and after each change. A change made meanwhile stops it, which returns false: what it had checked by then, and the change didn't affect,
    /// is kept for the next.
    /// </summary>
    public async Task<bool> CatchUpAsync()
    {
        _catchingUp?.Cancel();
        var now = _catchingUp = new CancellationTokenSource();
        var (plugins, checks) = (Plugins, _checks);
        if (_questsAreOld)
        {
            var quests = await Task.Run(() => IndexOf(plugins));
            if (now.IsCancellationRequested)
                return false;
            (Quests, _questsAreOld) = (quests, false);
            Tell(new SessionChange(SessionEvent.CaughtUp, null, []));
        }
        if (!now.IsCancellationRequested && !Check.IsWhole)
        {
            try
            {
                await Task.Run(() => checks.CheckRest(now.Token));
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            if (now.IsCancellationRequested)
                return false;
            _check = null;
            Tell(new SessionChange(SessionEvent.CaughtUp, null, []));
        }
        return !now.IsCancellationRequested;
    }

    /// <summary>Checks at once every record that isn't yet, for whoever waits for the answer, as the command line does.</summary>
    public SessionCheck CheckRest()
    {
        if (!Check.IsWhole)
        {
            _checks.CheckRest();
            _check = null;
        }
        return Check;
    }

    private static QuestIndex? IndexOf(PluginSet plugins)
    {
        try
        {
            return QuestIndex.Build(plugins);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The atlas is a view over the records: a mod's mistake that it can't take costs the atlas, not the session, and the checks say what it is.
            return null;
        }
    }

    // ---- Records as JSON -------------------------------------------------------------------------------------------------

    /// <summary>
    /// A record as the mod leaves it, to change and hand to <see cref="SetJson"/>, or a map object, as its chunk has it. A copy, or null if there's
    /// none. With no mod open, it's as the plugins have it.
    /// </summary>
    public JsonObject? GetJson(RecordId id)
    {
        if (id.Type == RecordTypes.MapObject)
            return (JsonObject?)ObjectAt(GetJson(ChunkRecord.ChunkOf(id)), id)?.DeepClone();
        return RecordTypes.ClassOf(id.Type) is null ? null : Mod is { } mod ? mod.GetJson(id) : (JsonObject?)Plugins.GetJson(id)?.DeepClone();
    }

    /// <summary><see cref="GetJson"/> as text, laid out as the mod's files are.</summary>
    public string? GetText(RecordId id) => GetJson(id) is { } json ? JsonLayout.Lines(json, ModProject.DefaultStyle, "") : null;

    /// <summary>
    /// Makes a record of the mod's, as one step: a copy of another of its type, or one with only what a record of its type can't be without. What other plugins named in what it
    /// copies, a script's nodes say, is named for the mod.
    /// </summary>
    /// <param name="name">What it's called, or for a type with no name, what it says (<see cref="Forms.RecordNames.WordsOf"/>).</param>
    /// <param name="isBare">Whether a script is left with no line, for whoever adds its nodes by number, rather than with a first one to write in.</param>
    /// <param name="mode">What a script is to be, or null for what it starts as.</param>
    /// <param name="menu">What a menu begins with, or null for only the screen.</param>
    public SessionChange Create(RecordId id, RecordId? from = null, string? name = null, bool isBare = false, Records.ScriptMode? mode = null, Forms.MenuBeginning? menu = null)
    {
        var json = Starting(id, from, name, isBare);
        if (mode is { } kind)
            Forms.ScriptLimits.SetMode(json, kind, Forms.ScriptLimits.FirstBackdrop(Catalog));
        menu?.Write(json);
        return Edit($"Add {NameOf(id, json)}", mod => mod.Set(id, json));
    }

    /// <summary>The JSON <see cref="Create"/> makes a record with, for a step that makes one with something else. One that can't be made is a <see cref="ModEditException"/>.</summary>
    internal JsonObject Starting(RecordId id, RecordId? from, string? name, bool isBare = false)
    {
        if (Open().Contains(id))
            throw new ModEditException($"There's already a {id}.");
        if (id.Namespace != Open().Id)
            throw new ModEditException($"A new record of the mod's is in its namespace, {Open().Id}.");
        if (RecordTypes.ClassOf(id.Type) is not { } type)
            throw new ModEditException($"{id} names an asset, which is a file: bring one in.");
        JsonObject json;
        if (from is { } original)
        {
            if (original.Type != id.Type)
                throw new ModEditException($"{original} isn't a {id.Type}.");
            json = GetJson(original) ?? throw new ModEditException($"There's no {original} to copy.");
            foreach (var named in PositionalLists.Refs(json, type))
            {
                if (named.Value is JsonValue value && value.TryGetValue(out string? text) && PositionalLists.IsName(text, out var by) && by != id.Namespace)
                    named.Set($"{id.Namespace}:{text[(by.Length + 1)..]}");
            }
        }
        else
        {
            json = (JsonObject)Forms.FormEdits.Starting(Forms.FieldType.Of(type))!;
            // A script starts with its first line, to write what it says.
            if (type == typeof(Records.ScriptRecord) && !isBare)
                Forms.ScriptEdits.Begin(json);
            else if (type == typeof(Records.MenuRecord))
                Forms.MenuEdits.Begin(json);
            else if (type == typeof(Records.MenuStyleRecord))
                json["lines"] = Records.MenuStyleRecord.LeastLines;
        }
        json.Remove("id");
        json.Insert(0, "id", id.ToString());
        if (!string.IsNullOrWhiteSpace(name) && Forms.RecordNames.WordsOf(id.Type) is { } called)
            Forms.FormEdits.Set(json, Forms.FieldType.Of(type), Forms.FieldPath.Root.Field(called), called == "label" ? name.Trim() : Forms.GameText.Plain(name.Trim()));
        return json;
    }

    /// <summary>
    /// Makes a record what the text says, whole, as one step: the JSON of <see cref="GetJson"/>, changed by hand. Text that isn't JSON, like
    /// anything else that can't be done, is a <see cref="ModEditException"/>. What makes the record no use to the game isn't: <see cref="Check"/> says it.
    /// </summary>
    public SessionChange SetJson(RecordId id, string text)
    {
        var json = Parse(text);
        return Edit($"{(GetJson(id) is null ? "Add" : "Change")} {NameOf(id, json)}", mod =>
        {
            if (id.Type != RecordTypes.MapObject)
            {
                mod.Set(id, json);
                return;
            }
            mod.Change(ChunkRecord.ChunkOf(id), chunk =>
            {
                if (json["index"]?.ToJsonString() != ObjectAt(chunk, id)?["index"]?.ToJsonString())
                    throw new ModEditException(ObjectAt(chunk, id) is null ? $"There's no {id}." : "An object's index is what everything names it by, so it can't be changed here: rename the object.");
                var was = ObjectAt(chunk, id)!;
                var objects = (JsonArray)was.Parent!;
                objects[objects.IndexOf(was)] = json;
            });
        });
    }

    /// <summary>Takes a record of the mod's out, or the mod's changes to another's, as one step.</summary>
    public SessionChange Remove(RecordId id) => Edit(id.Namespace == Open().Id ? $"Remove {NameOf(id)}" : IsAsset(id) ? $"Take out the file for {id}" : $"Take out the changes to {NameOf(id)}", mod =>
    {
        if (id.Type == RecordTypes.Lua && id.Namespace == mod.Id)
        {
            mod.SetLua(id.Key, null);
            return;
        }
        if (IsAsset(id))
        {
            mod.SetAsset(id, null);
            return;
        }
        var hadFile = HasFile(id) && mod.Asset(id) is not null;
        if (hadFile)
            mod.SetAsset(id, null);
        if (!mod.Remove(id) && !hadFile)
            throw new ModEditException($"The mod doesn't touch {id}.");
    });

    /// <summary>
    /// Makes a field of a record, or an element of a keyed list, what it is without the mod, as one step (<see cref="ModChanges.SetBack"/>). The whole
    /// record goes back by <see cref="Remove"/>.
    /// </summary>
    public SessionChange SetBack(RecordId id, string path, Action<ModProject>? then = null) => Edit($"Set back {path} of {NameOf(id)}", mod =>
    {
        ModChanges.SetBack(mod, id, path);
        then?.Invoke(mod);
    });

    /// <summary>A record as a step's words name it: "Flames (aidyn:spell/0x0303)", or its ID alone.</summary>
    private string NameOf(RecordId id, JsonObject? json = null)
    {
        json ??= GetJson(id);
        var name = json?["name"] ?? json?["label"];
        return name is JsonValue value && value.TryGetValue(out string? text) && !string.IsNullOrWhiteSpace(text) ? $"{PluginCatalog.Truncate(text, 40)} ({id})" : id.ToString();
    }

    private static JsonObject? ObjectAt(JsonObject? chunk, RecordId id)
    {
        var key = ChunkRecord.KeyOf(id);
        return (chunk?["objects"] as JsonArray)?.OfType<JsonObject>()
            .FirstOrDefault(o => o["index"] is JsonValue v && (v.TryGetValue(out string? name) ? name : v.ToJsonString()) == key);
    }

    private static JsonObject Parse(string text)
    {
        JsonObject record;
        try
        {
            record = JsonNode.Parse(text, documentOptions: PluginJson.ModDocumentOptions with { CommentHandling = JsonCommentHandling.Disallow }) as JsonObject
                ?? throw new ModEditException("A record is one object, in { and }.");
        }
        catch (JsonException e)
        {
            if (HasComments(text))
                throw new ModEditException("Comments can't be kept here, as a patch says only what differs: write them in the mod's file.", e);
            var message = e.Message;
            foreach (var place in new[] { " Path: $", " LineNumber: " })
            {
                if (message.IndexOf(place, StringComparison.Ordinal) is >= 0 and var cut)
                    message = message[..cut];
            }
            throw new ModEditException($"{(e.LineNumber is { } line ? $"Line {line + 1}: " : "")}{message}", e);
        }
        try
        {
            PluginJson.CheckText(System.Text.Encoding.UTF8.GetBytes(text));
        }
        catch (JsonException e)
        {
            throw new ModEditException($"Line {e.LineNumber + 1}: {e.Message}", e);
        }
        return record;
    }

    private static bool HasComments(string text)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: PluginJson.ModDocumentOptions) is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
