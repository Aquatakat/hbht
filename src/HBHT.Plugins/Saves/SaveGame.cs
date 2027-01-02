using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Saves;

/// <summary>
/// A saved game, in the port's own format (roadmap 2.8): JSON, like plugin source, with records
/// named by their IDs, so a save can be read, diffed and edited by hand. It holds what the original's
/// save holds (<c>SaveDatStruct</c>, <c>QuestData::Save</c>), and the rules rebuild the rest on loading,
/// as the original's do: see <c>HBHT.Core.GameState</c>.
/// </summary>
/// <remarks>
/// What isn't kept, and why: docs/systems/saves.md#the-format.
/// </remarks>
public sealed record SaveGame
{
    /// <summary>
    /// The format's version, raised when it changes in a way older readers can't follow. 3 since the mods' own stats and skills
    /// (ADR 0037); a format-1 or 2 save is brought up as it's read (<see cref="SaveUpconverter"/>).
    /// </summary>
    public const int CurrentFormat = 3;

    public int Format { get; init; } = CurrentFormat;

    /// <summary>
    /// What reading brought up from an older format, if it was written in one (ADR 0037), with what it left out, which
    /// <c>GameState.Load</c> lists in its problems. Not saved: the save is the current format once read.
    /// </summary>
    [JsonIgnore]
    public SaveUpconversion? Upconverted { get; init; }

    /// <summary>A name for it, such as the checkpoint it was made from.</summary>
    public string? Label { get; init; }

    /// <summary>The plugins it was saved with, in load order, so loading can say what's changed.</summary>
    public IReadOnlyList<SavedPlugin> Plugins { get; init; } = [];

    /// <summary>Time played, in 60 Hz ticks (<c>TerrainStruct.PlayTime</c>).</summary>
    public uint PlayTime { get; init; }

    /// <summary>The in-game clock (<c>TerrainStruct.InGameTime</c>), in 60ths of an in-game second.</summary>
    public uint Time { get; init; }

    /// <summary>Where the player is. None starts where a new game does.</summary>
    public SavePlace? Place { get; init; }

    /// <summary>
    /// The plain flags that are set, but for 1, which always is. Derived flags are evaluated from
    /// them on loading.
    /// </summary>
    public IReadOnlyList<RecordId> Flags { get; init; } = [];

    /// <summary>
    /// The journal's entries in the order they were added, which the original doesn't keep. An entry whose flag is
    /// set and isn't listed comes before those listed.
    /// </summary>
    public IReadOnlyList<RecordId> Journal { get; init; } = [];

    public SaveParty Party { get; init; } = new();

    /// <summary>What map objects remember (the original's <c>VoxelChart</c>), in the order it was remembered.</summary>
    public IReadOnlyList<SaveMemory> Memories { get; init; } = [];

    /// <summary>The random streams' states (ADR 0006). None seeds them as a new game does.</summary>
    public SaveRandom? Random { get; init; }

    /// <summary>The weather. None starts it as a new game does: clear, with a new game's wind.</summary>
    public SaveWeather? Weather { get; init; }

    /// <summary>Who's another size than their own (<see cref="ScriptOp.BodySize"/>), or null for no one.</summary>
    public IReadOnlyList<SaveSize>? Sizes { get; init; }

    /// <summary>Whether the player jumps (<see cref="ScriptOp.PlayerJump"/>), or null where they don't.</summary>
    public bool? Jumps { get; init; }

    /// <summary>
    /// The minimaps' pieces the party has seen (<c>MiniMap_Save</c>), for each minimap where they're not as it starts.
    /// </summary>
    public IReadOnlyList<SaveMinimap> Minimaps { get; init; } = [];
}

/// <summary>How many times their own size someone is, their head and what they hold, or everyone with no <paramref name="Entity"/>.</summary>
public sealed record SaveSize(RecordId? Entity, float Scale, float Head, float Held);

/// <summary>A minimap's seen pieces, by their place in its record.</summary>
public sealed record SaveMinimap(RecordId MapSet, IReadOnlyList<int> Seen);

public sealed record SavedPlugin(string Id, string Version);

/// <summary>Where the player stands (<c>mapFloatDat</c>).</summary>
/// <param name="MapSet">The map set (<c>mapDatA</c>).</param>
/// <param name="Chunk">The chunk by name, such as <c>I08</c> (<c>MapShort1</c> and <c>MapShort2</c>).</param>
/// <param name="Position">The centre of the player's sphere, in the chunk's coordinates (<c>playerVec3</c>).</param>
/// <param name="Heading">
/// The way the player faces, in X and Z. The original keeps the opposite (<c>playerVec2</c>, <c>facing</c>).
/// </param>
public sealed record SavePlace(RecordId MapSet, string Chunk, Vector3 Position, Vector2 Heading);

public sealed record SaveParty
{
    public uint Gold { get; init; }

    /// <summary>The members in slot order, Alaron first.</summary>
    public IReadOnlyList<SaveCharacter> Members { get; init; } = [];

    /// <summary>
    /// The sheets kept for members who left, which they rejoin with (<c>SaveEntity</c>'s slots 4 to 8).
    /// The original keeps a copy for those in the party too, which the port has no need of.
    /// </summary>
    public IReadOnlyList<SaveCharacter> Kept { get; init; } = [];

    /// <summary>The inventory's stacks, in the order they were gained.</summary>
    public IReadOnlyList<SaveStack> Inventory { get; init; } = [];
}

/// <summary>
/// A character sheet as the original saves one (<c>SaveParty::SaveCharSheet</c>): experience, the
/// trained and current stats, base skill levels, what's worn and the spells. Loading starts from
/// the entity's record and puts what's worn on, which gives the modified values. The aspect, school,
/// protection and damage come from the record.
/// </summary>
public sealed record SaveCharacter(RecordId Entity)
{
    /// <summary>
    /// A name the player gave the character in place of the record's: the original lets Alaron be renamed, and
    /// saves his name (<c>SaveParty::SaveAlaron</c>). None keeps the record's.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Whether the character knows its True Name. The original's comes back from the record and Alaron's flag (590), but a
    /// plugin's trigger can give anyone theirs, so the port saves it. None, as in a save from before it did, takes it from
    /// the record and the flags.
    /// </summary>
    public bool? TrueName { get; init; }

    public uint TotalExp { get; init; }

    public uint SpendableExp { get; init; }

    /// <summary>The stats as trained, the level among them (<c>CharStats_s.Base</c>), by record: the original's and a mod's.</summary>
    public required IReadOnlyDictionary<RecordId, int> Trained { get; init; }

    /// <summary>Trained less damage (<c>CharStats_s.health</c>), by record.</summary>
    public required IReadOnlyDictionary<RecordId, int> Current { get; init; }

    /// <summary>
    /// Base levels of the skills, weapon skills and the shield, by record, leaving out those it can't learn. One the entity can never learn stays
    /// so, whatever this says.
    /// </summary>
    public IReadOnlyDictionary<RecordId, int> Skills { get; init; } = new Dictionary<RecordId, int>();

    public SaveItem? Weapon { get; init; }

    public SaveItem? Armor { get; init; }

    public SaveItem? Shield { get; init; }

    /// <summary>The gear worn. Loading puts each on in the first free slot, as the original does.</summary>
    public IReadOnlyList<SaveItem> Gear { get; init; } = [];

    /// <summary>The spellbook. Loading puts it in the original's order: see <c>GameState</c>.</summary>
    public IReadOnlyList<KnownSpell> Spells { get; init; } = [];

    /// <summary>The potions working on the character, which loading applies again (<c>SaveParty::SavePotionEffect</c>).</summary>
    public IReadOnlyList<SavePotion> Potions { get; init; } = [];
}

/// <summary>A potion working on a character.</summary>
/// <param name="Potion">The potion's item record.</param>
/// <param name="Timer">What's left, in the game clock's ticks.</param>
public sealed record SavePotion(RecordId Potion, uint Timer)
{
    /// <summary>A byte the original keeps, which nothing reads.</summary>
    public int Power { get; init; }
}

/// <summary>The original's stats as a save keys them.</summary>
public static class SaveStats
{
    /// <summary>The original's seven, Intelligence to Level (<c>aidyn:stat/0</c>–<c>6</c>), by record, from their values in 1.0's order.</summary>
    public static IReadOnlyDictionary<RecordId, int> From(IReadOnlyList<int> values) =>
        values.Count == 7 ? values.Select((v, i) => (Id: RecordId.Decimal(RecordTypes.Stat, i), v)).ToDictionary(p => p.Id, p => p.v)
            : throw new ArgumentException("The original has seven stats, Intelligence to Level.", nameof(values));

    /// <summary>The original's seven in 1.0's order, 0 for one the save leaves out.</summary>
    public static int[] Original(IReadOnlyDictionary<RecordId, int> stats) =>
        [.. Enumerable.Range(0, 7).Select(i => stats.GetValueOrDefault(RecordId.Decimal(RecordTypes.Stat, i)))];
}

/// <summary>An item as one is held: what's left in its battery and its spell's charges, if it has them.</summary>
public sealed record SaveItem(RecordId Item)
{
    public int? Battery { get; init; }

    public int? Charges { get; init; }
}

/// <summary>A stack in the inventory, which shares one battery and one spell's charges.</summary>
public sealed record SaveStack(RecordId Item, int Quantity)
{
    public int? Battery { get; init; }

    public int? Charges { get; init; }
}

/// <summary>A memory a map object holds (<c>VoxelChartEntry</c>).</summary>
/// <param name="Kind">
/// <c>RandomLine</c>, <c>SkillCheck</c>, <c>Opened</c> or <c>Beaten</c>, as <c>HBHT.Core.MapObjects.MemoryKind</c> names them.
/// </param>
/// <param name="Value">A random line's roll (0–100) or a skill check's step.</param>
/// <param name="Lifetime">Map loads it lasts.</param>
public sealed record SaveMemory(RecordId MapObject, string Kind, int Value, int Lifetime)
{
    /// <summary>For a skill check, the skill's record (<c>aidyn:skill/n</c>, or a mod's).</summary>
    public RecordId? Skill { get; init; }
}

/// <summary>The states of the random streams (ADR 0006).</summary>
public sealed record SaveRandom(uint Combat, uint Loot, uint World, uint Wander, uint Cosmetic)
{
    /// <summary>The stars' twinkle's stream, the port's own. None starts it as a new game does.</summary>
    public uint? Twinkle { get; init; }

    /// <summary>The stream Lua's <c>math.random</c> draws on, the port's own. None starts it as a new game does.</summary>
    public uint? Lua { get; init; }
}

/// <summary>
/// The weather, as the roll left it and as it's drawn (<c>HBHT.Core.Calendar.Weather</c>).
/// </summary>
/// <param name="Kind">Clear, Fog or Precipitation.</param>
/// <param name="Precipitation">None, Rain or Snow: what falls, which the rain flags hold.</param>
/// <param name="Intensity">How hard it falls, 0 to 1.</param>
/// <param name="Fog">How thick the fog is, 0 to 1.</param>
/// <param name="Storm">How stormy the rain is, up to its intensity.</param>
/// <param name="Wind">The wind, a tick's distance.</param>
/// <param name="Falling">What's falling now, as it sets in or dies away.</param>
/// <param name="FallIntensity">How hard it's falling now.</param>
/// <param name="FogTime">How thick the fog is now.</param>
public sealed record SaveWeather(string Kind, string Precipitation, float Intensity, float Fog, float Storm, Vector3 Wind,
    string Falling, float FallIntensity, float FogTime);

/// <summary>Reads and writes saves.</summary>
public static class SaveFile
{
    public const string Extension = ".json";

    /// <summary>The files in a folder that may be saves, by their names, whether or not they read as one.</summary>
    public static IEnumerable<string> In(string folder) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + Extension) : [];

    /// <summary>Reads a save, bringing one of an older format up as <see cref="Parse"/> does.</summary>
    public static SaveGame Read(string path, PluginSet? plugins = null) => Parse(File.ReadAllText(path), plugins);

    /// <summary>
    /// Reads a save. One of an older format, or with no format, which only format 1's writers left out, is brought up to the current
    /// format first, a format at a time and silently (ADR 0037), a format-1 save finding its map objects' chunks in <paramref name="plugins"/>;
    /// what that leaves out is in <see cref="SaveGame.Upconverted"/>. A save of format 2 or later doesn't need the plugins. A newer format than
    /// this version's is refused.
    /// </summary>
    public static SaveGame Parse(string json, PluginSet? plugins = null)
    {
        if (JsonNode.Parse(json, documentOptions: PluginJson.DocumentOptions) is not JsonObject node)
            throw new JsonException("The save isn't a JSON object.");
        var format = node["format"] is JsonValue value && value.TryGetValue(out int f) ? f : 1;
        if (format > SaveGame.CurrentFormat)
            throw new InvalidDataException($"The save's format is {format}, newer than this version reads ({SaveGame.CurrentFormat}).");
        if (format < 1)
            throw new InvalidDataException($"The save's format is {format}, which no version wrote.");
        SaveUpconversion? upconverted = null;
        if (format < SaveGame.CurrentFormat)
        {
            var dropped = new List<string>();
            if (format == 1)
                dropped.AddRange(SaveUpconverter.FromFormat1(node, plugins));
            if (format <= 2)
                dropped.AddRange(SaveUpconverter.FromFormat2(node));
            upconverted = new SaveUpconversion(format, dropped);
        }
        var save = node.Deserialize<SaveGame>(PluginJson.Options) ?? throw new JsonException("The save is empty.");
        return upconverted is null ? save : save with { Upconverted = upconverted };
    }

    /// <summary>A save of a game that goes on over records which have been renamed, naming them as they're called now. It's for the editor's own game: a rename leaves the player's saves alone.</summary>
    public static SaveGame Renamed(SaveGame save, Editing.NewIds ids)
    {
        var json = JsonSerializer.SerializeToNode(save, PluginJson.Options)!;
        ids.Rename(json, null);
        return json.Deserialize<SaveGame>(PluginJson.Options)!;
    }

    public static string Serialize(SaveGame save) => JsonSerializer.Serialize(save, PluginJson.Options);

    /// <summary>Writes a save, making its folder if need be.</summary>
    public static void Write(string path, SaveGame save)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder)
            Directory.CreateDirectory(folder);
        File.WriteAllText(path, Serialize(save) + "\n");
    }
}
