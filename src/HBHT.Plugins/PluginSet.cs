using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>A plugin folder and its manifest.</summary>
public sealed record Plugin(string Directory, PluginManifest Manifest)
{
    public static Plugin Open(string directory)
    {
        var path = Path.Combine(directory, PluginManifest.FileName);
        var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllBytes(path), PluginJson.Options)
            ?? throw new InvalidDataException($"{path} is empty.");
        if (!RecordId.TryParse($"{manifest.Id}:flag/0", out _))
            throw new InvalidDataException($"{path}: \"{manifest.Id}\" isn't a valid plugin ID ([a-z0-9_]+).");
        return new Plugin(directory, manifest);
    }
}

/// <summary>
/// A field that more than one plugin patched, and which one won (ADR 0005's conflict report). The record's definer isn't
/// among them: the base plugin sets every field of its records, and one mod patching a field is a patch, not a conflict.
/// </summary>
/// <param name="Path">
/// A field, such as <c>damage</c>, one of a nested object, such as <c>weapon.hit</c>, or through a keyed list (<see cref="KeyedListAttribute"/>)
/// a keyed element or a field in one: <c>objects[12]</c>, <c>objects[12].position</c>, <c>chunks[9,8].music</c>. A nested object a patch
/// replaces, as it had none or changed its kind, is set as a whole.
/// </param>
/// <param name="Plugins">The plugins that patched it, in load order; the last one's value holds.</param>
public sealed record FieldConflict(RecordId Record, string Path, IReadOnlyList<string> Plugins)
{
    public string Winner => Plugins[^1];
}

/// <summary>
/// A record <see cref="PluginSet.Validate"/> couldn't read: what's wrong, where (a setter path, <see cref="FieldConflict.Path"/>,
/// or the whole record), the plugin that last set that, which is where to fix it, and what kind of problem it is.
/// </summary>
public sealed record RecordProblem(RecordId Record, string Path, string Plugin, string Message, ProblemKind Kind = ProblemKind.Read)
{
    public override string ToString() => $"{Record}{(Path.Length > 0 ? " " + Path : "")}: {Message}";
}

/// <summary>What kind of problem <see cref="PluginSet.Validate"/> found.</summary>
public enum ProblemKind
{
    /// <summary>The record can't be read as its type: a field it lacks, a kind no discriminator names, a missing field, two elements of one key.</summary>
    Read,
    /// <summary>An ID of a type its field doesn't refer to (<see cref="RefersToAttribute"/>).</summary>
    Reference,
    /// <summary>An ID of a type its field refers to, which no plugin has.</summary>
    Dangling,
    /// <summary>Fields that can't go together, or a value the core can't play (<c>PluginSet.Rules</c> and the rule classes), or a cell two chunks claim.</summary>
    Rule,
}

/// <summary>What <see cref="PluginSet.Validate"/> found: every record it couldn't read, by plugin, in record ID order.</summary>
public sealed class ValidationReport
{
    public ValidationReport(IReadOnlyList<RecordProblem> problems) => Problems = problems;

    public IReadOnlyList<RecordProblem> Problems { get; }

    public bool IsClean => Problems.Count == 0;

    /// <summary>
    /// The report worded for the player, as <see cref="BasePlugin.Diagnose"/> words an import's: a line per problem under its
    /// plugin, up to <paramref name="limit"/> of them, and how many more there are.
    /// </summary>
    public string Describe(int limit = int.MaxValue)
    {
        if (IsClean)
            return "Every record reads.";
        var lines = new List<string> { $"{Problems.Count} {(Problems.Count == 1 ? "record can't" : "records can't")} be read. Fix or remove the plugin:" };
        var shown = 0;
        foreach (var byPlugin in Problems.GroupBy(p => p.Plugin))
        {
            if (shown >= limit)
                break;
            lines.Add($"{byPlugin.Key}:");
            foreach (var problem in byPlugin)
            {
                if (shown++ >= limit)
                    break;
                lines.Add("  " + problem);
            }
        }
        if (Problems.Count > limit)
            lines.Add($"  … and {Problems.Count - limit} more.");
        return string.Join('\n', lines);
    }

    public override string ToString() => Describe();
}

/// <summary>A record's asset file: the one <see cref="PluginSet.FindAsset"/> picks.</summary>
/// <param name="Plugin">The ID of the plugin it comes from.</param>
public sealed record AssetFile(RecordId Id, string Extension, string Path, string Plugin);

/// <summary>
/// The records and assets of plugins loaded in order, merged field by field (ADR 0005).
/// </summary>
/// <remarks>
/// A record file under <c>records/</c> holds one object or an array of them. An object with an
/// <c>id</c> is a new record in its plugin's namespace; one with a <c>patch</c> merges into an
/// earlier plugin's record as a JSON Merge Patch (RFC 7386), except that a keyed list merges element by element
/// (<see cref="MergePatch"/>). An object's <c>$schema</c>, for editors, is ignored. The base plugin's records of a type with a
/// <see cref="RecordTypeInfo.LazyFolder"/>, a file each named for its key, are indexed by their path and read when first asked for
/// (docs/systems/plugins.md#lazy-loading).
/// </remarks>
public sealed class PluginSet
{
    // The records read: every plugin's but the base plugin's lazily indexed ones (_lazy) until each is first asked for.
    private readonly ConcurrentDictionary<RecordId, JsonObject> _records = [];
    // The base plugin's records a file each, by ID, read on first use (docs/systems/plugins.md#lazy-loading). Fixed once the set has loaded.
    private readonly Dictionary<RecordId, string> _lazy = [];
    private readonly Lock _lazyLock = new();
    // By record, then setter path (FieldConflict.Path), the plugins that set it, in load order.
    private readonly Dictionary<RecordId, Dictionary<string, List<string>>> _setters = [];
    private readonly Dictionary<RecordId, string> _definedBy = [];
    // By record, its lists as last written whole, which later plugins' list operations anchor to (ListOps). Used only while loading.
    private readonly Dictionary<RecordId, ListOps.Layouts> _layouts = [];
    private readonly Dictionary<string, int> _loadIndex;

    /// <summary>An editor's pointer at the schema, allowed on any record object and ignored.</summary>
    public const string SchemaField = "$schema";

    // Records read as types, once each and after the merge: nothing changes the merged JSON once the set has loaded.
    // The runtime's audio thread and the editor's loading tasks read records as well as the main thread.
    private readonly ConcurrentDictionary<(RecordId, Type), object> _typed = new();
    private readonly ConcurrentDictionary<(string Type, Type), object> _typedAll = new();

    private PluginSet(IReadOnlyList<Plugin> plugins)
    {
        Plugins = plugins;
        _loadIndex = plugins.Select((p, i) => (p.Manifest.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
    }

    /// <summary>In load order.</summary>
    public IReadOnlyList<Plugin> Plugins { get; }

    /// <summary>
    /// Every record's ID, read or not. The lazy index comes whole first, then the records read that aren't in it: the lazy index
    /// never changes after loading, while another thread may read one of its records at any moment, which listing the read records
    /// first and then the lazy ones not yet read let fall out of both.
    /// </summary>
    public IEnumerable<RecordId> Ids => _lazy.Keys.Concat(_records.Keys.Where(id => !_lazy.ContainsKey(id)));

    /// <summary>
    /// Every field that more than one plugin patched, by record then path (ADR 0005's conflict report): a field, at any depth of
    /// nested objects (<c>weapon.hit</c>), or a keyed list's element or a field in one. The record's definer doesn't count.
    /// </summary>
    public IEnumerable<FieldConflict> Conflicts => _setters
        .SelectMany(r => r.Value.Where(s => !s.Key.EndsWith(ListOps.SetterSuffix, StringComparison.Ordinal)).Select(s => new FieldConflict(r.Key, s.Key,
            ConflictingSetters(r.Value, s.Key, s.Value.Where(p => p != _definedBy.GetValueOrDefault(r.Key))))))
        .Where(c => c.Plugins.Count > 1)
        .OrderBy(c => c.Record.ToString(), StringComparer.Ordinal).ThenBy(c => c.Path, StringComparer.Ordinal);

    // A list replaced whole beside another plugin's operations on it conflicts with them; operations alone never do (ListOps).
    private List<string> ConflictingSetters(Dictionary<string, List<string>> paths, string path, IEnumerable<string> setters)
    {
        var plugins = setters.ToList();
        if (plugins.Count > 0 && paths.TryGetValue(path + ListOps.SetterSuffix, out var operators))
            return InLoadOrder(plugins.Union(operators, StringComparer.Ordinal));
        return plugins;
    }

    /// <summary>Loads plugin folders in the order given.</summary>
    public static PluginSet Load(IEnumerable<string> directories) => Load([.. directories.Select(Plugin.Open)]);

    private static PluginSet Load(IReadOnlyList<Plugin> plugins)
    {
        var set = new PluginSet(plugins);
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plugin in set.Plugins)
        {
            foreach (var dependency in plugin.Manifest.Dependencies ?? [])
            {
                if (!loaded.Contains(dependency))
                    throw new InvalidDataException($"Plugin {plugin.Manifest.Id} needs {dependency} to load before it.");
            }
            if (!loaded.Add(plugin.Manifest.Id))
                throw new InvalidDataException($"Plugin {plugin.Manifest.Id} is loaded twice.");
            set.AddRecords(plugin);
        }
        return set;
    }

    /// <summary>
    /// Loads the base plugin and every other plugin in <paramref name="pluginsDirectory"/>: the base first, then the rest in
    /// <see cref="LoadOrder"/>. A plugin's folder must be named for its ID, as the ID is also its namespace; only the base
    /// plugin's, <see cref="BasePlugin.Folder"/>, differs (it holds <c>aidyn</c>).
    /// </summary>
    public static PluginSet LoadInstalled(string pluginsDirectory)
    {
        var baseDir = Path.Combine(pluginsDirectory, BasePlugin.Folder);
        var others = Directory.EnumerateDirectories(pluginsDirectory)
            .Where(d => !string.Equals(Path.GetFileName(d), BasePlugin.Folder, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(d, PluginManifest.FileName)))
            .Select(Plugin.Open)
            .ToList();
        foreach (var plugin in others)
        {
            var folder = Path.GetFileName(plugin.Directory.TrimEnd('/', '\\'));
            if (!string.Equals(folder, plugin.Manifest.Id, StringComparison.Ordinal))
                throw new InvalidDataException($"The plugin in folder \"{folder}\" says its ID is \"{plugin.Manifest.Id}\"; a plugin's folder must be named for its ID.");
        }
        var basePlugin = Plugin.Open(baseDir);
        return Load([basePlugin, .. LoadOrder(others, basePlugin.Manifest.Id)]);
    }

    /// <summary>
    /// <see cref="LoadInstalled"/> after <see cref="BasePlugin.Require"/>, then <see cref="Validate"/> of every record but the base
    /// plugin's lazily indexed ones that nothing has read (docs/systems/plugins.md#lazy-loading), which are the importer's own, read back as the import ends
    /// (<c>BaseImporter</c>): it throws an <see cref="IOException"/> saying to import if the base plugin isn't there, or was written by
    /// an importer other than the current one, and an <see cref="InvalidDataException"/> with the <see cref="ValidationReport"/> if a
    /// record can't be read. The runtime and the CLI load by it, so a mod's mistake stops the game with its name rather than being
    /// played around: every mod's record is read, and so is every base record a mod patches.
    /// </summary>
    public static PluginSet LoadInstalledChecked(string pluginsDirectory)
    {
        BasePlugin.Require(pluginsDirectory);
        var set = LoadInstalled(pluginsDirectory);
        var report = set.Validate(unread: false);
        return report.IsClean ? set : throw new InvalidDataException(report.Describe());
    }

    /// <summary>
    /// Reads every record of a type with a class (<see cref="RecordTypes.ClassOf"/>) strictly (<see cref="PluginJson.Strict"/>),
    /// once, and reports every one that can't be read, blaming the plugin that last set the field at fault: a field the type
    /// lacks, a kind no discriminator names, a null or a missing field the type doesn't allow, a value of the wrong shape, and
    /// a keyed list with two elements of one key. The records that read are kept, so later reads of them are what this read;
    /// the base plugin's 8,900 records take under a second. A problem is a problem whichever plugin has it: an unknown field or
    /// kind in a mod is never what its author meant, and is an error rather than a warning so that it's found and not played
    /// around.
    /// </summary>
    /// <param name="unread">
    /// Whether to read and check the base plugin's lazily indexed records that nothing has read yet (docs/systems/plugins.md#lazy-loading), as the editor and
    /// the import do; without, as the runtime starts, they're left unread.
    /// </param>
    public ValidationReport Validate(bool unread = true)
    {
        var problems = new List<RecordProblem>();
        var targets = new ReferenceTargets(this);
        foreach (var id in Ids.Where(id => unread || _records.ContainsKey(id)).OrderBy(r => r.ToString(), StringComparer.Ordinal))
        {
            if (RecordTypes.ClassOf(id.Type) is not { } type)
                continue;
            JsonObject json;
            try
            {
                json = Json(id)!;
            }
            catch (InvalidDataException e)
            {
                problems.Add(new RecordProblem(id, "", Blame(id, ""), e.Message));
                continue;
            }
            object? record = null;
            var readable = PositionalLists.Resolve(json, type, LoadIndex, out var names);
            try
            {
                // Read strictly even if a lenient read (TryGet, or a rule over an earlier record) has kept the record already,
                // which a GetOrAdd alone would hand back unchecked; the record kept is still the first one read.
                record = _typed.GetOrAdd((id, type), PositionalLists.Name(readable.Deserialize(type, PluginJson.Strict)!, names));
            }
            catch (JsonException e)
            {
                // The serializer's path is into the list as it's read, in order of position: a named element's key is its name again.
                var path = PositionalLists.Rename(SetterPath(readable, type, e.Path, out var at, out var value), names);
                problems.Add(new RecordProblem(id, path, Blame(id, path), EnumMessage(at, value) ?? TrimMessage(e.Message)));
            }
            CheckShape(id, json, type, "", problems);
            CheckKeys(id, json, type, problems);
            // A base record no other plugin set was checked as the import ended (docs/systems/plugins.md#references).
            if (unread || _setters.TryGetValue(id, out var set) && set.Values.Any(p => p.Any(plugin => plugin != RecordId.BaseNamespace)))
            {
                foreach (var (path, message, kind) in targets.Problems(json, type))
                    problems.Add(new RecordProblem(id, path, Blame(id, path), message, kind));
            }
            foreach (var (path, message) in Rules(record, this).Concat(AiRules.Problems(record, this)).Concat(WandererRules.Problems(record, this))
                .Concat(BattleNumberRules.Problems(record, this)).Concat(BattleSetupRules.Problems(record, this)).Concat(CombatVisualRules.Problems(record, this)).Concat(SheetRules.Problems(record)).Concat(MagicKindRules.Problems(record, this))
                .Concat(TradeRules.Problems(record, this)).Concat(WorldRules.Problems(record, this)).Concat(SkillUseRules.Problems(record)))
                problems.Add(new RecordProblem(id, path, Blame(id, path), message, ProblemKind.Rule));
        }
        // docs/formats/maps.md#chunks-in-the-base-plugin: one chunk to a cell, the later plugin's claim the problem.
        foreach (var (chunk, holder) in ChunkIndex.For(this).Clashes)
            problems.Add(new RecordProblem(chunk, "", Blame(chunk, ""), $"It claims the cell {holder} already has.", ProblemKind.Rule));
        return new ValidationReport(problems.OrderBy(p => p.Record.ToString(), StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// What a record's references name, for <see cref="Validate"/> (docs/systems/plugins.md#references): an ID of a type its field allows
    /// (<see cref="RefersToAttribute"/>), and one some plugin has. A type with a class is had as a record; a map object as an element of its
    /// chunk's objects; an asset (a scene, texture, image, sample, collision or fill) as a file under a plugin's <c>assets/</c>, of any
    /// extension; an animation, a clip in its scene's glTF with no file of its own, by its type alone, since finding it means reading its scene.
    /// A mod's own animation is refused: the engine finds a clip by its number (<c>SceneNames.Animation</c>), which a mod's key isn't.
    /// </summary>
    private sealed class ReferenceTargets(PluginSet set)
    {
        // A chunk's objects as they're keyed in JSON: a number or a plugin's name, as an ID's last segment spells it.
        private static readonly RecordSchema.KeyedList KeyedObjects = RecordSchema.Properties(typeof(ChunkRecord))["objects"].Keyed!;

        private HashSet<RecordId>? _assets;
        private readonly Dictionary<RecordId, HashSet<string>?> _objects = [];

        public IEnumerable<(string Path, string Message, ProblemKind Kind)> Problems(JsonObject json, Type type)
        {
            foreach (var reference in RecordSchema.References(json, type))
            {
                // Strict reading refuses what isn't an ID.
                if (!RecordId.TryParse(reference.Text, out var to) || reference.Property.Targets is not { } allowed)
                    continue;
                if (!allowed.Contains(to.Type))
                    yield return (reference.Path, $"{to} is {Article(to.Type)}, where {reference.Property.Name} names {Either(allowed)}.", ProblemKind.Reference);
                else if (to.Type == RecordTypes.Animation && to.Namespace != RecordId.BaseNamespace)
                    yield return (reference.Path, $"{to} names a mod's own animation, which the engine can't play yet: an actor plays the base game's clips, aidyn:animation/0xHHHH, by their numbers.", ProblemKind.Dangling);
                else if (!Has(to))
                    yield return (reference.Path, $"{to} names {(RecordTypes.Info(to.Type).Class is null && to.Type != RecordTypes.MapObject ? "an asset" : "a record")} no plugin has.", ProblemKind.Dangling);
            }
        }

        private bool Has(RecordId id)
        {
            if (RecordTypes.ClassOf(id.Type) is not null)
                return set.Contains(id);
            if (id.Type == RecordTypes.MapObject)
            {
                var chunk = ChunkRecord.ChunkOf(id);
                if (!_objects.TryGetValue(chunk, out var indexes))
                {
                    indexes = null;
                    try
                    {
                        if (set.Json(chunk)?["objects"] is JsonArray objects)
                            indexes = [.. objects.Select(KeyedObjects.KeyOf).OfType<string>()];
                    }
                    catch (InvalidDataException)
                    {
                        // Its chunk's file is at fault, which Validate reports where it reads it.
                    }
                    _objects[chunk] = indexes;
                }
                return indexes?.Contains(ChunkRecord.KeyOf(id)) == true;
            }
            if (id.Type == RecordTypes.Animation)
                return true;
            _assets ??= [.. set.Assets().Select(a => a.Id)];
            return _assets.Contains(id);
        }

        private static string Article(string type) => ("aeiou".Contains(type[0], StringComparison.Ordinal) ? "an " : "a ") + type;

        private static string Either(IReadOnlyList<string> types) => types.Count == 1 ? Article(types[0])
            : string.Join(", ", types.Take(types.Count - 1).Select(Article)) + " or " + Article(types[^1]);
    }

    /// <summary>
    /// What a skill's actions ask of their fields together (docs/systems/characters.md#skill-actions): a place to be offered, a target or a craft but
    /// not both, a check the user makes, Stamina of their own paid first, effects to land, a performance its user's alone in the battle,
    /// and a stat to restore chosen only in the Party tab.
    /// </summary>
    private static IEnumerable<(string Path, string Message)> SkillActionRules(SkillRecord skill)
    {
        var actions = skill.Actions ?? [];
        foreach (var action in actions)
        {
            var at = $"actions[{action.Key}]";
            var effects = action.Effects ?? [];
            if (action.Places == SkillActionPlaces.None)
                yield return ($"{at}.in", "An action is offered in the Party tab (Menu), the battle (Battle) or both.");
            if (action.Craft is not null)
            {
                if (action.Places != SkillActionPlaces.Menu)
                    yield return ($"{at}.in", "A craft is offered in the Party tab alone.");
                if (action.Target is not null || effects.Count > 0 || action.Check is not null || action.Uses is not null
                    || action.Stamina is not null || action.Offered is not null)
                    yield return ($"{at}.craft", "A craft makes its skill's recipes by the skill's craft check: it has no target, effects, check, uses or Stamina of its own.");
                continue;
            }
            if (action.Target is null)
                yield return ($"{at}.target", "An action that isn't a craft is used at someone.");
            if (effects.Count == 0)
                yield return ($"{at}.effects", "An action that isn't a craft does something: it has effects.");
            if (action.Check is { } check)
            {
                if (check.Who != SkillCheckWho.Chosen)
                    yield return ($"{at}.check.who", "An action's check is made by the member who uses it: Chosen.");
                if (check.Summed || check.Inverted || check.SecondRoll is not null || check.Forgotten)
                    yield return ($"{at}.check", "An action's check is the user's roll against their total: not summed, inverted, rolled twice or forgotten.");
            }
            if (action.Stamina is { Paid: StaminaPaid.OnPass })
                yield return ($"{at}.stamina.paid", "An action's own Stamina is paid before its check (First); its check's may be paid on a pass.");
            var performance = effects.OfType<PerformanceEffect>().Any();
            if (performance && (action.Target != ActionTarget.Self || action.Places != SkillActionPlaces.Battle || effects.Count > 1))
                yield return ($"{at}.effects", "A performance is a battle action's alone, used on its user, with no other effect.");
            if (!performance && action.Target == ActionTarget.Self)
                yield return ($"{at}.target", "Only a performance is used on its user; an action that heals is used at an ally.");
            if (effects.OfType<RestoreStatEffect>().Any(r => r.Stats.Count != 1) && action.Places.HasFlag(SkillActionPlaces.Battle))
                yield return ($"{at}.in", "The battle can't ask which stat to restore: an action that chooses one is the Party tab's alone.");
        }
    }

    /// <summary>
    /// What a record's type asks of its fields together, which their shapes alone can't say: a weapon's own fields on a weapon alone
    /// (docs/systems/items.md#the-records), an entity's combat traits and free training only with a sheet and training as another only without one (docs/systems/characters.md#the-records),
    /// each script or trigger op where it can run, a camera move with one target, and a range only on a trigger's condition
    /// (docs/systems/scripts.md#the-format), a check flag's check one a formula can read (ADR 0046), a step table that rises from 0 and no Stamina or summed levels on a check the party makes together (docs/systems/characters.md#skill-checks),
    /// skill actions the core can carry out (docs/systems/characters.md#skill-actions), and hitting formulas it can evaluate, with a stat's tiers rising (docs/systems/combat-actions.md#an-attack).
    /// An AI record's, and an AI named where it's named, are <see cref="AiRules"/>' (docs/systems/combat-ai.md#the-ai-record).
    /// A wanderers record's, and the wanderers an npc or encounter plays by, are <see cref="WandererRules"/>' (docs/systems/wanderers.md#wandering-noticing-and-chasing).
    /// A lock check's levels and a skill action's words are <see cref="SkillUseRules"/>' (docs/systems/characters.md#skill-actions).
    /// A battle's numbers, on the combat, stat, magic, skill and loot records, are <see cref="BattleNumberRules"/>' (docs/systems/combat.md#a-turn).
    /// A battle's visuals, a flask's skill and the weapon skills that strike in melee are <see cref="CombatVisualRules"/>' (docs/systems/combat-actions.md#what-the-bodies-hold).
    /// Containers', items' charges and batteries, and shops' numbers are <see cref="TradeRules"/>' (docs/systems/items.md).
    /// The calendar's, a new game's date, a camp's hours, the title's, the help script's and the thunder's are <see cref="WorldRules"/>' (docs/systems/weather.md#the-calendar).
    /// A new game's leader is an entity who can fight and walk the world (ADR 0049), and the player's sphere has a size (docs/systems/movement.md).
    /// </summary>
    private static IEnumerable<(string Path, string Message)> Rules(object? record, PluginSet set)
    {
        if (record is EntityRecord { Body.TrekRadius: not > 0 })
            yield return ("body.trekRadius", "The player's sphere needs a size: a trek radius is above 0.");
        switch (record)
        {
            case FlagRecord { Formula: { } formula }:
                if (formula.Kind != FlagFormulaKind.Check)
                {
                    if (formula.Check is not null)
                        yield return ("formula.check", $"Only a formula of the kind Check has a check, and this is a {formula.Kind}.");
                    break;
                }
                if (formula.Operation is not (FlagOperation.Equal or FlagOperation.Greater or FlagOperation.Less or FlagOperation.NotEqual))
                    yield return ("formula.op", $"A check is compared with the operand, and {formula.Operation} compares nothing.");
                if (formula.Inputs.Count > 0)
                    yield return ("formula.inputs", "A check flag reads its check alone, so it has no inputs.");
                if (formula.Check is not { } reads)
                {
                    yield return ("formula.check", "A formula of the kind Check needs its check.");
                    break;
                }
                foreach (var problem in OpRules(reads, OpUse.Formula, "a flag's formula"))
                    yield return ("formula.check", problem);
                if (reads is ScriptOp.Check { Between: not null })
                    yield return ("formula.check", "Only a trigger's condition has a between; a formula compares with its operand.");
                break;
            case MapSetRecord { MinPlayerRadius: not null and not > 0 }:
                yield return ("minPlayerRadius", "The smallest the player's sphere can be is above 0; leave it out for no floor.");
                break;
            case ItemRecord { Kind: ItemKind.Weapon, Weapon: null }:
                yield return ("weapon", "A weapon needs its weapon fields.");
                break;
            case ItemRecord { Weapon: not null } item when item.Kind != ItemKind.Weapon:
                yield return ("weapon", $"Only a weapon has weapon fields, and this is a {item.Kind}.");
                break;
            case EntityRecord { Sheet: null } entity:
                if (entity.Combat is not null)
                    yield return ("combat", "An entity with no sheet can't fight, so it has no combat traits.");
                if (entity.TrainsFree)
                    yield return ("trainsFree", "An entity with no sheet can't train anyone.");
                if (entity.Member is not null)
                    yield return ("member", "An entity with no sheet can't join the party.");
                break;
            case NewGameRecord start:
                if (start.Leader.Type == RecordTypes.Entity && set.TryGet<EntityRecord>(start.Leader) is { } leader && (leader.Sheet is null || leader.Body is null))
                    yield return ("leader", $"The party's leader fights and walks the world, so {start.Leader} needs a sheet and a body.");
                break;
            case EntityRecord { Sheet: not null, TrainsAs: not null }:
                yield return ("trainsAs", "An entity with a sheet teaches from its own, so it trains as no one else.");
                break;
            case ScriptRecord script:
                if (script.Nodes.Count > 0 && !script.Nodes.Any(n => n.Index == 0))
                    yield return ("nodes", "A script starts at node 0, and this one has none.");
                foreach (var node in script.Nodes)
                {
                    var at = $"nodes[{node.Index}]";
                    for (var i = 0; i < (node.Setup?.Count ?? 0); i++)
                    {
                        foreach (var problem in OpRules(node.Setup![i], OpUse.Setup, "a node's setup"))
                            yield return ($"{at}.setup[{i}]", problem);
                    }
                    if (node.Condition is { } condition)
                    {
                        foreach (var problem in OpRules(condition, OpUse.Condition, "a node's condition"))
                            yield return ($"{at}.condition", problem);
                        if (condition is ScriptOp.Check { Between: not null })
                            yield return ($"{at}.condition", "Only a trigger's condition has a between; a Case's links select by theirs.");
                    }
                    if (node.Effect is { } effect)
                    {
                        foreach (var problem in OpRules(effect, OpUse.Effect, "a node's effect"))
                            yield return ($"{at}.effect", problem);
                    }
                }
                break;
            case ChunkRecord chunk:
                if (ChunkRecord.PlaceOf(chunk.Id) is { } place && place != (chunk.MapSet, chunk.Row, chunk.Column))
                    yield return ("", $"A base chunk's ID names its cell, and this one's names {place.MapSet} {ChunkRecord.NameOf(place.Row, place.Column)}.");
                foreach (var o in chunk.Objects)
                {
                    if (o is TeleporterObject { Destination: null, Arrival: null })
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}]", "A teleporter needs a destination or an arrival.");
                    else if (o is TeleporterObject { Destination: { } to, Arrival: { } arrival } && ChunkRecord.ChunkOf(arrival) != to)
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}]", $"The teleporter's arrival is in {ChunkRecord.ChunkOf(arrival)}, not its destination {to}.");
                    if (o.Unlisted && o.Cells is not null)
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}].cells", "An object listed in no cell has no cells.");
                    else if (o.Cells is { } cells && (chunk.Grid is not { } grid || cells.Any(c => c < 0 || c >= grid.Columns * grid.Rows)))
                        yield return ($"objects[{ChunkRecord.KeyOf(o)}].cells",
                            chunk.Grid is null ? "A chunk without a grid has no cells." : $"The grid's cells are 0 to {chunk.Grid.Columns * chunk.Grid.Rows - 1}.");
                }
                break;
            case CombatRecord { Hitting: null }:
                yield return ("hitting", "A battle needs the hitting rules: each attack's chance and damage, the shield defence and protection.");
                break;
            case CombatRecord { Hitting: { } hitting }:
                foreach (var problem in HittingRules.Problems(hitting))
                    yield return problem;
                break;
            case StatRecord { Tiers: { } tiers } when tiers.Zip(tiers.Skip(1)).Any(p => p.First >= p.Second):
                yield return ("tiers", "A stat's tiers rise, each above the one before.");
                break;
            case ProgressionRecord progression when progression.Steps is not [0, ..]
                || progression.Steps.Zip(progression.Steps.Skip(1)).Any(p => p.First >= p.Second):
                yield return ("steps", "The step table rises from a margin of 0, each step's least margin above the one before.");
                break;
            case SkillRecord skill:
                foreach (var (use, check) in new[]
                {
                    ("script", skill.Checks?.Script), ("lock", skill.Checks?.Lock), ("trap", skill.Checks?.Trap),
                    ("harvest", skill.Checks?.Harvest), ("secretDoor", skill.Checks?.SecretDoor), ("craft", skill.Checks?.Craft),
                    ("ambush", skill.Checks?.Ambush), ("barter", skill.Checks?.Barter), ("appraise", skill.Checks?.Appraise),
                })
                {
                    if (check is { Who: SkillCheckWho.Party, Stamina: not null })
                        yield return ($"checks.{use}.stamina", "The party together pays no Stamina: only a member who makes a check does.");
                    if (check is { Summed: true } && check.Who != SkillCheckWho.Party)
                        yield return ($"checks.{use}.summed", "Only the party together sums its levels.");
                }
                foreach (var (path, message) in SkillActionRules(skill))
                    yield return (path, message);
                break;
            case TriggerRecord trigger:
                for (var i = 0; i < (trigger.If?.Count ?? 0); i++)
                {
                    foreach (var problem in OpRules(trigger.If![i], OpUse.Condition | OpUse.EventCondition, "a trigger's if"))
                        yield return ($"if[{i}]", problem);
                }
                for (var i = 0; i < trigger.Do.Count; i++)
                {
                    foreach (var problem in OpRules(trigger.Do[i], OpUse.Trigger, "a trigger's do"))
                        yield return ($"do[{i}]", problem);
                    if ((trigger.Do[i].Use & OpUse.Trigger) != 0 && (trigger.Do[i].Use & OpUse.InBattle) == 0 && BattleEvents.All.Contains(trigger.On))
                        yield return ($"do[{i}]", $"{trigger.Do[i].Name} can't run on {trigger.On}, inside a battle: only an op that changes nothing the battle plays with can.");
                }
                break;
        }
    }

    /// <summary>What's wrong with an op where it is: it can't run there, or a camera move doesn't say where to.</summary>
    private static IEnumerable<string> OpRules(ScriptOp op, OpUse place, string where)
    {
        if (op.Use == OpUse.None)
            yield return $"{where} has an op this build doesn't know, which does nothing.";
        else if ((op.Use & place) == 0)
            yield return $"{op.Name} can't run in {where}" + ((op.Use & OpUse.Trigger) == 0 && place == OpUse.Trigger
                ? ": it needs a stage, an actor or a running script." : ".");
        if (op is ScriptOp.CameraMove move && (move.Mark is null) == (move.Entity is null))
            yield return $"{op.Name} needs a mark or an entity, and not both.";
    }

    /// <summary>The plugin that last set <paramref name="path"/> or what encloses it, else the record's definer.</summary>
    private string Blame(RecordId id, string path) =>
        Setters(id, path) is { Count: > 0 } setters ? setters[^1] : _definedBy.GetValueOrDefault(id) ?? "?";

    /// <summary>
    /// The setter path (<see cref="FieldConflict.Path"/>) that a serializer's path, such as <c>$.objects[3].reach</c>, falls
    /// in: a keyed list's position becomes its element's key, so that the setters of that element are found; an unkeyed
    /// list's position stays, and the setters of the list are.
    /// </summary>
    private static string SetterPath(JsonObject record, Type type, string? jsonPath, out RecordSchema.Property? at, out JsonNode? value)
    {
        var path = "";
        JsonNode? node = record;
        Type? current = type;
        RecordSchema.Property? property = null;
        var rest = jsonPath is { Length: > 1 } && jsonPath.StartsWith('$') ? jsonPath.AsSpan(1) : [];
        while (rest.Length > 0)
        {
            if (rest[0] == '.')
            {
                var end = rest[1..].IndexOfAny(".[");
                var field = end < 0 ? rest[1..].ToString() : rest[1..(end + 1)].ToString();
                rest = end < 0 ? [] : rest[(end + 1)..];
                path = path.Length == 0 ? field : path + "." + field;
                property = RecordSchema.Find(current, field);
                node = (node as JsonObject)?[field];
                current = property is null ? null : node is JsonObject o ? RecordSchema.Concrete(property.Type, o) : property.Type;
            }
            else if (rest[0] == '[')
            {
                var close = rest.IndexOf(']');
                if (close < 0 || !int.TryParse(rest[1..close], CultureInfo.InvariantCulture, out var position))
                    break;
                rest = rest[(close + 1)..];
                var list = node as JsonArray;
                node = list is not null && position < list.Count ? list[position] : null;
                var elementType = current is null ? null : RecordSchema.ElementType(current);
                path += $"[{(property?.Keyed?.KeyOf(node) ?? position.ToString(CultureInfo.InvariantCulture))}]";
                current = elementType is null ? null : node is JsonObject element ? RecordSchema.Concrete(elementType, element) : elementType;
                property = null;
            }
            else
            {
                break;
            }
        }
        (at, value) = (property, node);
        return path;
    }

    /// <summary>What's wrong with a name an enum's field has that isn't one of its members, which the serializer says only of the field's object.</summary>
    private static string? EnumMessage(RecordSchema.Property? at, JsonNode? value)
    {
        if (at is null || (Nullable.GetUnderlyingType(at.Type) ?? at.Type) is not { IsEnum: true } type
            || value is not JsonValue v || !v.TryGetValue(out string? text))
            return null;
        var names = string.Join(", ", Enum.GetNames(type));
        return type.IsDefined(typeof(FlagsAttribute), false)
            ? $"\"{text}\" isn't {type.Name}' members, separated by commas: {names}."
            : $"\"{text}\" isn't one of {type.Name}' members: {names}.";
    }

    private static string TrimMessage(string message)
    {
        var cut = message.IndexOf(" Path: $", StringComparison.Ordinal);
        if (cut >= 0)
            message = message[..cut];
        return message.Replace("HBHT.Plugins.Records.", "", StringComparison.Ordinal)
            .Replace(" Consider updating its nullability annotation.", "", StringComparison.Ordinal);
    }

    /// <summary>
    /// What's wrong with the keys of a record's positional lists (<see cref="PositionalLists"/>): an element named in a namespace other than
    /// the plugin's that added it, and a key written to name an element that isn't there, which names the plugin that removed it, if one did.
    /// </summary>
    private void CheckKeys(RecordId id, JsonObject json, Type type, List<RecordProblem> problems)
    {
        var concrete = RecordSchema.Concrete(type, json);
        var lists = PositionalLists.Lists(concrete).ToList();
        if (lists.Count == 0)
            return;
        var exact = _setters.GetValueOrDefault(id);
        var refs = PositionalLists.Refs(json, concrete);
        foreach (var list in lists)
        {
            var keyed = list.Keyed!;
            var keys = new HashSet<string>(((json[list.Name] as JsonArray) ?? []).Select(keyed.KeyOf).OfType<string>(), StringComparer.Ordinal);
            foreach (var r in refs.Where(r => r.List == list.Name))
            {
                if (r.Value is not JsonValue value)
                    continue;
                var key = value.TryGetValue(out string? text) ? text : value.ToJsonString();
                if (text is not null && !PositionalLists.IsName(text, out _))
                {
                    problems.Add(new RecordProblem(id, r.Path, Blame(id, r.Path), $"\"{text}\" isn't a name for one of {list.Name}: a plugin's ID, a colon and a name, such as \"mymod:offerWork\"."));
                    continue;
                }
                if (r.IsOwnKey)
                {
                    // The plugin that added it names it: the definer, or the first to patch it in.
                    var adder = exact?.GetValueOrDefault($"{list.Name}[{key}]") is [var first, ..] && first != _definedBy.GetValueOrDefault(id) ? first : _definedBy.GetValueOrDefault(id);
                    if (text is not null && PositionalLists.IsName(text, out var owner) && adder is not null && owner != adder)
                        problems.Add(new RecordProblem(id, r.Path, adder, $"{adder} names one of its {list.Name} in {owner}'s namespace; it names its own \"{adder}:…\"."));
                    continue;
                }
                if (keys.Contains(key))
                    continue;
                var writer = Blame(id, r.Path);
                var remover = exact?.GetValueOrDefault($"{list.Name}[{key}]") is { Count: > 0 } touched ? touched[^1] : null;
                if (remover is null)
                {
                    problems.Add(new RecordProblem(id, r.Path, writer, $"It names {list.Name}[{key}], which isn't there.", ProblemKind.Rule));
                    continue;
                }
                var blamed = LoadIndex(remover) > LoadIndex(writer) ? remover : writer;
                problems.Add(new RecordProblem(id, r.Path, blamed,
                    $"It names {list.Name}[{key}], which {remover} removed, and {writer} {(writer == remover ? "still names it" : "names it")}.", ProblemKind.Rule));
            }
        }
    }

    /// <summary>
    /// What strict reading lets through: an object of a polymorphic type without its discriminator, which reads as the base
    /// kind, and a keyed list with two elements of one key. <paramref name="type"/> is the declared type, before the discriminator.
    /// </summary>
    private void CheckShape(RecordId id, JsonObject json, Type type, string prefix, List<RecordProblem> problems)
    {
        var kinds = RecordSchema.DerivedTypes(type);
        if (kinds.Count > 0 && json[RecordSchema.DiscriminatorField(type)!] is null)
        {
            var path = prefix.TrimEnd('.');
            problems.Add(new RecordProblem(id, path, Blame(id, path), $"{(path.Length == 0 ? "The record" : path)} lacks its type: one of {string.Join(", ", kinds.Select(k => k.Discriminator))}."));
        }
        type = RecordSchema.Concrete(type, json);
        foreach (var (field, value) in json)
        {
            if (RecordSchema.Find(type, field) is not { } property)
                continue;
            if (value is JsonArray elements && RecordSchema.ElementType(property.Type) is { } elementType)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < elements.Count; i++)
                {
                    var key = property.Keyed?.KeyOf(elements[i]);
                    var path = $"{prefix}{field}[{key ?? i.ToString(CultureInfo.InvariantCulture)}]";
                    if (key is not null && !seen.Add(key))
                        problems.Add(new RecordProblem(id, path, Blame(id, path), $"Two elements of {prefix}{field} are keyed {key}."));
                    else if (elements[i] is JsonObject o)
                        CheckShape(id, o, elementType, path + ".", problems);
                }
            }
            else if (value is JsonObject nested)
            {
                CheckShape(id, nested, property.Type, $"{prefix}{field}.", problems);
            }
        }
    }

    /// <summary>
    /// Puts plugins in the order they load: each after its <see cref="PluginManifest.Dependencies"/> and, when the plugin is
    /// present, its <see cref="PluginManifest.LoadAfter"/>, and otherwise by ID, so the order doesn't depend on the folders'
    /// names. A dependency that isn't among the plugins is left for <see cref="Load(IEnumerable{string})"/> to refuse, and a
    /// <c>LoadAfter</c> that isn't is ignored. The base plugin loads before all of them, so it's named by
    /// <paramref name="loadedFirst"/> rather than ordered. A cycle is an <see cref="InvalidDataException"/> naming the
    /// plugins in it.
    /// </summary>
    public static IReadOnlyList<Plugin> LoadOrder(IEnumerable<Plugin> plugins, string? loadedFirst = null)
    {
        var byId = new SortedDictionary<string, Plugin>(StringComparer.Ordinal);
        foreach (var plugin in plugins)
        {
            if (plugin.Manifest.Id == loadedFirst || !byId.TryAdd(plugin.Manifest.Id, plugin))
                throw new InvalidDataException($"Plugin {plugin.Manifest.Id} is loaded twice.");
        }

        // after[x] holds the plugins x loads after.
        var after = byId.ToDictionary(p => p.Key, p => new SortedSet<string>(
            (p.Value.Manifest.Dependencies ?? []).Concat(p.Value.Manifest.LoadAfter ?? []).Where(byId.ContainsKey),
            StringComparer.Ordinal), StringComparer.Ordinal);

        var ordered = new List<Plugin>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        while (ordered.Count < byId.Count)
        {
            // byId is sorted by ID, so the first plugin that's ready is the least ID of those that are.
            var next = byId.Keys.FirstOrDefault(id => !placed.Contains(id) && after[id].All(placed.Contains));
            if (next is null)
            {
                var stuck = new SortedSet<string>(byId.Keys.Where(id => !placed.Contains(id)), StringComparer.Ordinal);
                // What nothing stuck comes after is only after a cycle, not in one.
                for (var changed = true; changed;)
                {
                    var wanted = stuck.SelectMany(o => after[o]).ToHashSet(StringComparer.Ordinal);
                    changed = stuck.RemoveWhere(id => !wanted.Contains(id)) > 0;
                }
                throw new InvalidDataException($"These plugins depend on or load after each other in a cycle: {string.Join(", ", stuck)}.");
            }
            placed.Add(next);
            ordered.Add(byId[next]);
        }
        return ordered;
    }

    public bool Contains(RecordId id) => _records.ContainsKey(id) || _lazy.ContainsKey(id);

    /// <summary>Whether the record has been read: every record but the base plugin's lazily indexed ones, until each is asked for (docs/systems/plugins.md#lazy-loading).</summary>
    public bool IsRead(RecordId id) => _records.ContainsKey(id);

    /// <summary>The ID of the plugin that defines the record, or null if none does.</summary>
    public string? DefinedBy(RecordId id) => _definedBy.GetValueOrDefault(id);

    /// <summary>
    /// The plugins that set a field of the record, in load order, the definer among them. The last one's value holds.
    /// <paramref name="path"/> is a field, at any depth, or through a keyed list an element or a field in one, as
    /// <see cref="FieldConflict.Path"/> spells them; what set an enclosing path counts too, so <c>objects[12].position</c>
    /// lists whoever set the position, added or removed object 12, or replaced the list.
    /// </summary>
    public IReadOnlyList<string> Setters(RecordId id, string path)
    {
        if (!_setters.TryGetValue(id, out var paths))
        {
            // A lazily indexed record no plugin patched: its definer set every field it has, and the whole record where it
            // can't be read (Validate blames a file that holds another record on it).
            if (!_lazy.ContainsKey(id))
                return [];
            try
            {
                return Json(id) is { } json && json.ContainsKey(TopField(path)) ? [_definedBy[id]] : [];
            }
            catch (InvalidDataException)
            {
                return path.Length == 0 ? [_definedBy[id]] : [];
            }
        }
        var plugins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ancestor in Ancestors(path))
        {
            foreach (var plugin in (paths.GetValueOrDefault(ancestor) ?? []).Concat(paths.GetValueOrDefault(ancestor + ListOps.SetterSuffix) ?? []))
                plugins.Add(plugin);
        }
        return InLoadOrder(plugins);
    }

    /// <summary>The plugins other than the record's definer that patched any of its fields, in load order.</summary>
    public IReadOnlyList<string> Patchers(RecordId id)
    {
        if (!_setters.TryGetValue(id, out var paths))
            return [];
        var definer = _definedBy.GetValueOrDefault(id);
        return InLoadOrder(paths.Values.SelectMany(p => p).Where(p => p != definer).ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>A setter path's top-level field: <c>objects</c> of <c>objects[12].position</c>.</summary>
    private static string TopField(string path)
    {
        var end = path.AsSpan().IndexOfAny('.', '[');
        return end < 0 ? path : path[..end];
    }

    /// <summary>Where a plugin stands in the load order, from 0, the base plugin's; past the end for a plugin that isn't loaded.</summary>
    public int LoadIndex(string plugin) => _loadIndex.GetValueOrDefault(plugin, int.MaxValue);

    /// <summary>
    /// Records in the order a list shows them: by their plugins' load order, the base game's first, then by key, by number
    /// where a key is one (a decimal or a base record's <c>0xHHHH</c>) and by name after those. A mod's keys are names
    /// (<see cref="RecordId"/>), so nothing may read one as a number.
    /// </summary>
    public IEnumerable<T> InOrder<T>(IEnumerable<T> records, Func<T, RecordId> id) => records
        .OrderBy(r => LoadIndex(id(r).Namespace))
        .ThenBy(r => KeyNumber(id(r).Key) is null ? 1 : 0)
        .ThenBy(r => KeyNumber(id(r).Key) ?? 0)
        .ThenBy(r => id(r).Key, StringComparer.Ordinal);

    private static long? KeyNumber(string key) =>
        long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n
        : key.StartsWith("0x", StringComparison.Ordinal) && long.TryParse(key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n) ? n
        : null;

    private List<string> InLoadOrder(IEnumerable<string> plugins) => [.. plugins.OrderBy(p => _loadIndex.GetValueOrDefault(p, int.MaxValue))];

    /// <summary>
    /// A path and the paths that enclose it: <c>objects[12].position</c> is in <c>objects[12]</c>, which is in <c>objects</c>;
    /// <c>grid.origin</c> is in <c>grid</c>, where only <c>grid</c> is ever set.
    /// </summary>
    private static IEnumerable<string> Ancestors(string path)
    {
        var depth = 0;
        for (var i = 0; i < path.Length; i++)
        {
            switch (path[i])
            {
                case '[':
                    if (depth++ == 0)
                        yield return path[..i];
                    break;
                case ']':
                    if (--depth == 0 && i + 1 < path.Length)
                        yield return path[..(i + 1)];
                    break;
                case '.' when depth == 0 && i > 0 && path[i - 1] != ']':
                    yield return path[..i];
                    break;
            }
        }
        yield return path;
    }

    /// <summary>
    /// Every asset file, from the plugin that <see cref="FindAsset"/> would take it from. Files whose
    /// path isn't a record ID are left out.
    /// </summary>
    public IEnumerable<AssetFile> Assets()
    {
        var found = new Dictionary<(RecordId, string), AssetFile>();
        foreach (var plugin in Plugins)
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
        return found.Values;
    }

    /// <summary>The merged record as JSON, read now if it hadn't been. It's the set's own: read it, don't change it.</summary>
    public JsonObject? GetJson(RecordId id) => Json(id);

    /// <summary>
    /// The record's JSON: read already, or one of the base plugin's lazily indexed records, read now, once, under a lock, from
    /// whichever thread asks first (docs/systems/plugins.md#lazy-loading). A file that holds another record than its path names is an
    /// <see cref="InvalidDataException"/>.
    /// </summary>
    private JsonObject? Json(RecordId id)
    {
        if (_records.TryGetValue(id, out var json))
            return json;
        if (!_lazy.TryGetValue(id, out var file))
            return null;
        lock (_lazyLock)
        {
            if (_records.TryGetValue(id, out json))
                return json;
            var node = JsonNode.Parse(File.ReadAllBytes(file), documentOptions: PluginJson.DocumentOptions) as JsonObject
                ?? throw new InvalidDataException($"{file}: a file of the base plugin's {id.Type} records holds one object, {id}.");
            node.Remove(SchemaField);
            if (node["id"] is not JsonValue value || !value.TryGetValue(out string? text) || text != id.ToString())
                throw new InvalidDataException($"{file}: its path names {id}, so it holds that record and no other.");
            _records[id] = node;
            return node;
        }
    }

    /// <summary>
    /// A top-level string field of a record, such as a chunk's <c>borg</c>, without reading the record if it hasn't been: a lazily
    /// indexed record's file is scanned for the field and not kept (docs/systems/plugins.md#lazy-loading). Null if the record or the field isn't there, or
    /// the field isn't a string.
    /// </summary>
    public string? PeekString(RecordId id, string field)
    {
        if (_records.TryGetValue(id, out var json))
            return json[field] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        if (!_lazy.TryGetValue(id, out var file))
            return null;
        var reader = new Utf8JsonReader(File.ReadAllBytes(file),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            return null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var found = reader.ValueTextEquals(field);
            reader.Read();
            if (found)
                return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            reader.Skip();
        }
        return null;
    }

    /// <summary>The merged record, read as <typeparamref name="T"/>, which must be its type's class or a view of it (<see cref="RecordTypeInfo.Reads"/>).</summary>
    public T Get<T>(RecordId id) where T : class =>
        TryGet<T>(id) ?? throw new KeyNotFoundException($"No record {id}.");

    /// <summary>
    /// The merged record, read as <typeparamref name="T"/>, or null if no plugin has it. It's read once: every call for
    /// the same record and type returns the same object, which <see cref="All{T}(string)"/> holds too. A
    /// <typeparamref name="T"/> that the record's type doesn't read as, such as a weather record asked of the combat ID, is
    /// an <see cref="ArgumentException"/>, whether or not the record exists.
    /// </summary>
    public T? TryGet<T>(RecordId id) where T : class
    {
        CheckReads<T>(id.Type);
        return Json(id) is { } json
            ? (T)_typed.GetOrAdd((id, typeof(T)), static (key, state) => state.set.Read<T>(state.json, RecordTypes.ClassOf(key.Item1.Type)), (set: this, json))
            : null;
    }

    /// <summary>
    /// A record's merged JSON read as <typeparamref name="T"/>: its positional lists' names turned into positions
    /// (<see cref="PositionalLists.Resolve(JsonObject, Type, Func{string, int})"/>), and the elements a plugin named knowing their names.
    /// </summary>
    private T Read<T>(JsonObject json, Type? type) where T : class
    {
        if (type is null)
            return json.Deserialize<T>(PluginJson.Options)!;
        var readable = PositionalLists.Resolve(json, type, LoadIndex, out var names);
        return PositionalLists.Name(readable.Deserialize<T>(PluginJson.Options)!, names);
    }

    /// <summary>Every merged record of a type, in the order of their IDs' spelling, each the object <see cref="TryGet{T}"/> returns.</summary>
    public IReadOnlyList<T> All<T>(string type) where T : class
    {
        CheckReads<T>(type);
        return (IReadOnlyList<T>)_typedAll.GetOrAdd((type, typeof(T)), static (key, set) => set.IdsOf(key.Type)
            .Select(id => set.TryGet<T>(id)!).ToList().AsReadOnly(), this);
    }

    /// <summary>The IDs of every record of a type, read or not, in the order of their spelling.</summary>
    public IReadOnlyList<RecordId> IdsOf(string type) =>
        [.. Ids.Where(id => id.Type == type).OrderBy(id => id.ToString(), StringComparer.Ordinal)];

    /// <summary>Every merged record of the one type whose class is <typeparamref name="T"/> (<see cref="RecordTypes.Of{T}"/>).</summary>
    public IReadOnlyList<T> All<T>() where T : class => All<T>(RecordTypes.Of<T>().Name);

    /// <summary>
    /// The record of a type there's only one of, <c>aidyn:&lt;type&gt;/0</c>, such as <c>aidyn:camping/0</c>, the type being
    /// the one whose class is <typeparamref name="T"/> (<see cref="RecordTypes.SingletonOf{T}"/>). Plugins patch it rather
    /// than add another.
    /// </summary>
    public T Singleton<T>() where T : class => Get<T>(RecordTypes.SingletonOf<T>().SingletonId);

    /// <summary>As <see cref="Singleton{T}"/>, or null if no plugin has it.</summary>
    public T? TrySingleton<T>() where T : class => TryGet<T>(RecordTypes.SingletonOf<T>().SingletonId);

    private static void CheckReads<T>(string type)
    {
        if (!RecordTypes.Info(type).Reads(typeof(T)))
            throw new ArgumentException($"A {type} record doesn't read as {typeof(T).Name}.", nameof(T));
    }

    /// <summary>
    /// The file that provides <paramref name="id"/>'s asset, from the last plugin that has one:
    /// <c>assets/&lt;namespace&gt;/&lt;type&gt;/&lt;key&gt;.&lt;extension&gt;</c>.
    /// </summary>
    public string? FindAsset(RecordId id, string extension)
    {
        var relative = Path.Combine([id.Namespace, id.Type, .. id.Key.Split('/')]) + "." + extension;
        for (var i = Plugins.Count - 1; i >= 0; i--)
        {
            var path = Path.Combine(Plugins[i].Directory, "assets", relative);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    private readonly ConcurrentDictionary<RecordId, (int Width, int Height)> _imageSizes = new();

    /// <summary>
    /// An image asset's width and height in pixels, from its PNG's header, read once; 0 × 0 if no plugin has it. The
    /// core places sprites and centres the minimap's pieces by it.
    /// </summary>
    public (int Width, int Height) ImageSize(RecordId image) =>
        // Looked up before it's added: the sky asks every frame, and the factory is a new delegate each call.
        _imageSizes.TryGetValue(image, out var known) ? known
            : _imageSizes.GetOrAdd(image, id => FindAsset(id, "png") is { } png && HBHT.Plugins.Assets.PngHeader.Size(png) is { } size ? size : (0, 0));

    private void AddRecords(Plugin plugin)
    {
        var records = Path.Combine(plugin.Directory, "records");
        if (!Directory.Exists(records))
            return;
        var files = Directory.EnumerateFiles(records, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (plugin.Manifest.Id == RecordId.BaseNamespace && LazyId(records, file) is { } lazy)
            {
                if (_records.ContainsKey(lazy) || !_lazy.TryAdd(lazy, file))
                    throw new InvalidDataException($"{file}: {lazy} is defined twice.");
                _definedBy[lazy] = plugin.Manifest.Id;
                continue;
            }
            var node = JsonNode.Parse(File.ReadAllBytes(file), documentOptions: PluginJson.DocumentOptions);
            var objects = node switch
            {
                JsonArray array => array.Select(n => n as JsonObject),
                JsonObject o => [o],
                _ => [null],
            };
            foreach (var o in objects)
            {
                if (o is null)
                    throw new InvalidDataException($"{file}: a record file holds objects, or an array of them.");
                Add(plugin.Manifest.Id, file, o);
            }
        }
    }

    /// <summary>
    /// The ID a base plugin's file names by its path, where it's in a type's <see cref="RecordTypeInfo.LazyFolder"/>
    /// (<c>records/chunks/8/C05.json</c> is <c>aidyn:chunk/8/C05</c>), or null for a file read as any other.
    /// </summary>
    private static RecordId? LazyId(string records, string file)
    {
        var parts = Path.GetRelativePath(records, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Length < 2 || RecordTypes.Registry.FirstOrDefault(t => t.LazyFolder == parts[0]) is not { } type)
            return null;
        parts[^1] = Path.GetFileNameWithoutExtension(parts[^1]);
        return RecordId.TryParse($"{RecordId.BaseNamespace}:{type.Name}/{string.Join('/', parts[1..])}", out var id) ? id : null;
    }

    private void Add(string pluginId, string file, JsonObject o)
    {
        o.Remove(SchemaField);
        if (o["id"] is JsonValue idValue && o["patch"] is null)
        {
            var id = ParseId(file, idValue);
            if (id.Namespace != pluginId)
                throw new InvalidDataException($"{file}: {pluginId} can only add records in its own namespace, not {id}. Patch it instead.");
            if (_lazy.ContainsKey(id) || !_records.TryAdd(id, (JsonObject)o.DeepClone()))
                throw new InvalidDataException($"{file}: {id} is defined twice.");
            _definedBy[id] = pluginId;
            foreach (var (field, _) in o)
            {
                if (field != "id")
                    AddSetter(id, field, pluginId);
            }
        }
        else if (o["patch"] is JsonValue patchValue && o["id"] is null)
        {
            var id = ParseId(file, patchValue);
            // A patch reads a lazily indexed record as it loads, so that it merges and the conflict report sees it (docs/systems/plugins.md#lazy-loading).
            if (!_records.ContainsKey(id) && _lazy.ContainsKey(id) && Json(id) is { } read)
            {
                foreach (var (field, _) in read)
                {
                    if (field != "id")
                        AddSetter(id, field, _definedBy[id]);
                }
            }
            if (!_records.TryGetValue(id, out var target))
                throw new InvalidDataException($"{file}: patches {id}, which no earlier plugin defines.");
            o.Remove("patch");
            try
            {
                if (!_layouts.TryGetValue(id, out var layouts))
                    _layouts[id] = layouts = new ListOps.Layouts();
                MergePatch.Apply(target, o, RecordTypes.ClassOf(id.Type), path => AddSetter(id, path, pluginId), pluginId, layouts);
            }
            catch (InvalidDataException e)
            {
                throw new InvalidDataException($"{file}: patching {id}: {e.Message}", e);
            }
        }
        else
        {
            throw new InvalidDataException($"{file}: each object needs exactly one of \"id\" and \"patch\".");
        }
    }

    private void AddSetter(RecordId id, string path, string pluginId)
    {
        if (!_setters.TryGetValue(id, out var paths))
            _setters[id] = paths = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!paths.TryGetValue(path, out var list))
            paths[path] = list = [];
        if (list.Count == 0 || list[^1] != pluginId)
            list.Add(pluginId);
    }

    private static RecordId ParseId(string file, JsonValue value) =>
        value.TryGetValue(out string? text) && RecordId.TryParse(text, out var id, out var error)
            ? id
            : throw new InvalidDataException($"{file}: \"{value}\" isn't a record ID.");
}

/// <summary>
/// How a patch merges into a record (ADR 0005): JSON Merge Patch (RFC 7386), where a scalar or a list replaces the old
/// value, an object merges field by field and <c>null</c> removes a field, except that an object whose discriminator the patch changes
/// (<c>type</c>, <c>op</c>) is replaced by the patch's, as its old kind's fields mean nothing to the new; a plain list given an object
/// of operations rather than a list is edited by them (<see cref="ListOps"/>); and a keyed list
/// (<see cref="KeyedListAttribute"/>) merges element by element. Each element of the patch's list names its element by
/// the key fields: one the record has merges into it as an object does, one it lacks is added at the end, and one with
/// <c>"$remove": true</c> is removed. In a positional list (a script's nodes) an element a patch adds is keyed by a name in the patching
/// plugin's namespace, never a number (<see cref="PositionalLists"/>). A record that lacks the list has it empty
/// (docs/systems/plugins.md#how-records-are-written), so the patch's elements are added to an empty one. A keyed list patched with
/// something other than a list is replaced like any other value.
/// </summary>
public static class MergePatch
{
    /// <summary>The field that removes a keyed list's element: <c>{ "index": 12, "$remove": true }</c>.</summary>
    public const string RemoveField = "$remove";

    /// <summary>
    /// Merges every field of <paramref name="patch"/> into <paramref name="target"/>, a record of class <paramref name="type"/>
    /// (null for a type without one, which merges as plain JSON), and tells <paramref name="touched"/> each path set: a
    /// field at any depth of nested objects, a keyed element added or removed, or a field in one (<see cref="FieldConflict.Path"/>), and
    /// a list's operations under its path and <see cref="ListOps.SetterSuffix"/>.
    /// </summary>
    /// <param name="plugin">The patching plugin, whose namespace an element it adds to a positional list is named in; null checks none.</param>
    /// <param name="layouts">The record's lists as last written whole, which list operations anchor to; null for this patch alone.</param>
    public static void Apply(JsonObject target, JsonObject patch, Type? type, Action<string> touched, string? plugin = null, ListOps.Layouts? layouts = null) =>
        new Merger(touched, plugin, layouts ?? new ListOps.Layouts()).Apply(target, patch, type, "", null);

    private sealed class Merger(Action<string> touched, string? plugin, ListOps.Layouts layouts)
    {
        public void Apply(JsonObject target, JsonObject patch, Type? type, string prefix, IReadOnlyList<string>? skip)
        {
            foreach (var (field, value) in patch)
            {
                if (skip?.Contains(field) == true)
                    continue;
                var path = prefix + field;
                var property = RecordSchema.Find(type, field);
                if (property?.Keyed is { } keyed && value is JsonObject)
                    throw new InvalidDataException($"{path} is a list keyed by {keyed.Describe}: a patch names its elements in a list, and list operations are for plain lists.");
                if (property is not null && value is JsonObject map && RecordSchema.DictionaryTypes(Nullable.GetUnderlyingType(property.Type) ?? property.Type) is not null
                    && map.FirstOrDefault(f => f.Key.StartsWith('$')).Key is { } operation)
                    throw new InvalidDataException($"{path} is a map, which a patch merges key by key: \"{operation}\" is a list operation, and it isn't a list.");
                if (property?.Keyed is { } keyedList && value is JsonArray elements && (target[field] ?? (target[field] = new JsonArray())) is JsonArray existing)
                {
                    foreach (var element in elements)
                        ApplyElement(existing, element, keyedList, path);
                }
                else if (property is not null && RecordSchema.IsPlainList(property) && value is JsonObject operations)
                {
                    ListOps.Apply(target, field, operations, path, layouts);
                    touched(path + ListOps.SetterSuffix);
                }
                else if (value is JsonObject nested && target[field] is JsonObject into && property is not null && !Rekinds(property.Type, into, nested))
                {
                    // Field by field, each path its own setter's (docs/systems/plugins.md).
                    Apply(into, nested, RecordSchema.Concrete(property.Type, into), path + ".", null);
                }
                else
                {
                    if (value is JsonObject replacing && property is not null && target[field] is JsonObject)
                        target[field] = Replacement(replacing, property.Type);
                    else
                        Merge(target, field, value);
                    layouts.Forget(path);
                    touched(path);
                }
            }
        }

        private void ApplyElement(JsonArray existing, JsonNode? element, RecordSchema.KeyedList keyed, string path)
        {
            if (element is not JsonObject o || keyed.KeyOf(o) is not { } key)
                throw new InvalidDataException($"{path} is a list keyed by {keyed.Describe}: each element of a patch is an object with {(keyed.Keys.Count == 1 ? "it" : "them")}.");
            var elementPath = $"{path}[{key}]";
            var at = -1;
            for (var i = 0; i < existing.Count && at < 0; i++)
            {
                if (keyed.KeyOf(existing[i]) == key)
                    at = i;
            }
            var remove = o[RemoveField] is JsonValue flag && flag.TryGetValue(out bool wanted) && wanted;
            if (keyed.Positional)
                PositionalLists.CheckPatchKey((JsonValue)o[keyed.Keys[0]]!, exists: at >= 0, remove, plugin, elementPath);
            if (remove)
            {
                if (at >= 0)
                    existing.RemoveAt(at);
            }
            else if (at < 0)
            {
                var added = (JsonObject)o.DeepClone();
                added.Remove(RemoveField);
                existing.Add(added);
            }
            else if (Rekinds(keyed.ElementType, (JsonObject)existing[at]!, o))
            {
                existing[at] = Replacement(o, keyed.ElementType);
            }
            else
            {
                var current = (JsonObject)existing[at]!;
                Apply(current, o, RecordSchema.Concrete(keyed.ElementType, current), elementPath + ".", [.. keyed.Keys, RemoveField]);
                return;
            }
            layouts.Forget(elementPath);
            touched(elementPath);
        }
    }

    /// <summary>
    /// Whether a patch changes a polymorphic object's kind: its discriminator names another, so it replaces the object rather than merging
    /// into the old kind's fields.
    /// </summary>
    private static bool Rekinds(Type type, JsonObject current, JsonObject patch) =>
        RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type) is { } field && patch[field] is JsonValue kind
            && !JsonNode.DeepEquals(kind, current[field]);

    /// <summary>A patch's object as the whole new value, its nulls left out and its discriminator first, where the serializer reads it.</summary>
    private static JsonObject Replacement(JsonObject patch, Type type)
    {
        var replaced = new JsonObject();
        var discriminator = RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type);
        foreach (var (field, value) in patch.OrderBy(f => f.Key == discriminator ? 0 : 1))
        {
            if (field != RemoveField)
                Merge(replaced, field, value);
        }
        return replaced;
    }

    /// <summary>JSON Merge Patch of one field: <c>null</c> removes it, an object merges into an object, anything else replaces.</summary>
    private static void Merge(JsonObject target, string field, JsonNode? patch)
    {
        if (patch is null)
        {
            target.Remove(field);
        }
        else if (patch is JsonObject patchObject)
        {
            if (target[field] is not JsonObject existing)
                target[field] = existing = [];
            foreach (var (key, value) in patchObject)
                Merge(existing, key, value);
        }
        else
        {
            target[field] = patch.DeepClone();
        }
    }
}
