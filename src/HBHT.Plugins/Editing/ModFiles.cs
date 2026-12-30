using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HBHT.Plugins.Editing;

/// <summary>One object of a record file: a record or a patch, or with neither ID, something the loader skips.</summary>
/// <param name="Span">Its text.</param>
/// <param name="Json">What it says, or null where it can't be read, such as with a field written twice.</param>
internal sealed record ModObject(JsonSpan Span, JsonObject? Json, RecordId? Id, bool IsPatch);

/// <summary>A record file as read: its objects in order, or why it can't be read.</summary>
internal sealed partial class ModFile
{
    private ModFile(byte[] text) => Text = text;

    public byte[] Text { get; }

    /// <summary>Why the file can't be read, as it isn't JSON or isn't UTF-8, or null.</summary>
    public string? Error { get; private init; }

    public JsonSpan? Root { get; private init; }

    /// <summary>Whether it holds a list of objects rather than one alone.</summary>
    public bool IsList => Root?.Kind == JsonTokenType.StartArray;

    public IReadOnlyList<ModObject> Objects { get; private init; } = [];

    public static ModFile Read(byte[] text)
    {
        JsonSpan root;
        try
        {
            PluginJson.CheckText(text);
            root = JsonSpan.Read(text);
        }
        catch (JsonException e)
        {
            return new ModFile(text) { Error = PluginSet.ReasonAndLine(e) };
        }
        var objects = root.Kind == JsonTokenType.StartArray ? root.Members.Select(m => m.Value) : [root];
        return new ModFile(text) { Root = root, Objects = [.. objects.Select(o => Object(text, o))] };
    }

    private static ModObject Object(byte[] text, JsonSpan span)
    {
        JsonObject? json = null;
        try
        {
            json = JsonNode.Parse(text.AsSpan(span.Start, span.End - span.Start), documentOptions: PluginJson.ModDocumentOptions) as JsonObject;
        }
        catch (JsonException)
        {
        }
        var isPatch = json?.ContainsKey("patch") == true;
        RecordId? id = json is not null && json.ContainsKey("id") != isPatch && json[isPatch ? "patch" : "id"] is JsonValue v && v.TryGetValue(out string? spelt)
            && RecordId.TryParse(spelt, out var parsed) ? parsed : null;
        return new ModObject(span, json, id, isPatch);
    }

    [GeneratedRegex("\"(id|patch)\"\\s*:\\s*\"([^\"\\\\]+)\"")]
    private static partial Regex Naming();

    /// <summary>Whether text that can't be read seems to define a record, or with <paramref name="patches"/> to patch it.</summary>
    public static bool Mentions(ReadOnlySpan<byte> text, RecordId id, bool patches) =>
        Naming().Matches(Encoding.UTF8.GetString(text)).Any(m => m.Groups[2].Value == id.ToString() && (patches || m.Groups[1].Value == "id"));

    /// <summary>The record files of a plugin's folder, by their names from it.</summary>
    public static IEnumerable<string> Names(string directory)
    {
        var records = Path.Combine(directory, ModPaths.Records);
        return Directory.Exists(records)
            ? Directory.EnumerateFiles(records, "*.json", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
            : [];
    }
}

/// <summary>The names of a mod's files, from its folder with forward slashes, and which can be one.</summary>
internal static class ModPaths
{
    public const string Records = "records", Assets = "assets";

    // What an asset is, and what an author may take to be one, which the loader then says something of. Other files, such as an image editor's, are the author's own.
    private static readonly string[] AssetExtensions = [".png", ".glb", ".wav", ".ogg", ".dcm", ".jpg", ".jpeg", ".gltf", ".mp3", ".flac", ".ttf", ".otf", ".ttc", ".woff", ".woff2"];

    /// <summary>Whether a file of a mod's, by its name, holds records.</summary>
    public static bool IsRecords(string file) => file.StartsWith(Records + "/", StringComparison.Ordinal);

    /// <summary>Whether a file of a mod's, by its name, is an asset.</summary>
    public static bool IsAsset(string file) => file.StartsWith(Assets + "/", StringComparison.Ordinal);

    /// <summary>The asset files of a plugin's folder, by their names from it.</summary>
    public static IEnumerable<string> AssetNames(string directory)
    {
        var assets = Path.Combine(directory, Assets);
        return Directory.Exists(assets)
            ? Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories).Where(f => AssetExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
            : [];
    }

    /// <summary>The loader's order of record files, which is the order their patches merge in.</summary>
    public static IComparer<string> LoadOrder { get; } = Comparer<string>.Create((a, b) =>
        string.CompareOrdinal(a.Replace('/', Path.DirectorySeparatorChar), b.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Whether the base plugin names a type's file for the type itself, where the others add an s: those there's one of, and what's plural already.</summary>
    private static bool KeepsName(RecordTypeInfo type) =>
        type.Singleton || type.Name.EndsWith('s') || type.Name is RecordTypes.Ai or RecordTypes.Loot or RecordTypes.Journal;

    /// <summary>Whether a type's records are a file each, as the base plugin's are, rather than all in one.</summary>
    public static bool HasFileEach(RecordId id) => RecordTypes.Info(id.Type).LazyFolder is not null;

    /// <summary>
    /// Where a record goes with no other say, as the base plugin has it: <c>records/flags.json</c> for most types, and
    /// <c>records/chunks/0/I08.json</c> for one with a file for each record. Another mod's record is in a folder by its namespace.
    /// </summary>
    public static string Default(RecordId id, string mod)
    {
        var type = RecordTypes.Info(id.Type);
        if (type.LazyFolder is not { } folder)
            return $"{Records}/{(KeepsName(type) ? type.Name : type.Name + "s")}.json";
        var owner = id.Namespace == mod || id.Namespace == RecordId.BaseNamespace ? "" : id.Namespace + "/";
        return $"{Records}/{folder}/{owner}{string.Join('/', id.Key.Split('/').Select(s => IsReserved(s) ? s + "_" : s))}.json";
    }

    /// <summary>A file's name as it's kept, or a <see cref="ModEditException"/> for one that isn't a file in <paramref name="folder"/> with that extension.</summary>
    public static string Check(string file, string folder, string extension)
    {
        var name = file.Replace('\\', '/');
        var parts = name.Split('/');
        if (parts.Length < 2 || parts[0] != folder || !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || parts[^1].Length <= extension.Length)
            throw new ModEditException($"\"{file}\" isn't a {extension} file in the mod's {folder} folder.");
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.StartsWith(' ') || part.Any(c => c < ' ' || "<>:\"|?*".Contains(c)) || IsReserved(part))
                throw new ModEditException($"\"{file}\" can't be a file's name on every system: \"{part}\" isn't allowed.");
        }
        return name;
    }

    /// <summary>Whether Windows keeps a name for a device, with any extension.</summary>
    public static bool IsReserved(string name)
    {
        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL"
            || stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(stem[3]);
    }
}
