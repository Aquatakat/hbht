using System.Collections.Concurrent;
using System.Text.RegularExpressions;

using HBHT.Plugins.Forms;

using Lua;
using Lua.Runtime;

namespace HBHT.Plugins;

/// <summary>
/// The plugins' Lua files (ADR 0008's layer 4, docs/systems/lua.md), each compiled once for the plugin set and shared by every game
/// played over it: the bot's threads, the editor's game and each loaded save run their own Lua states over the same compiled code.
/// A <c>lua</c> op names a file as its plugin's ID, a colon and its path in the plugin's <c>lua/</c> folder: <c>sample:maren.lua</c>.
/// </summary>
/// <remarks>
/// The plugins compile a file as <see cref="PluginSet.Validate"/> reaches an op that names it, so a syntax error stops the load with the
/// plugin's name, as a record's mistake does. The core runs the code (<c>HBHT.Core.Lua.LuaHost</c>); nothing here runs it.
/// </remarks>
public sealed partial class LuaFiles(PluginSet set)
{
    /// <summary>The folder in a plugin that holds its Lua.</summary>
    public const string Folder = "lua";

    private readonly ConcurrentDictionary<string, Lazy<LuaFile>> _files = new(StringComparer.Ordinal);

    /// <summary>
    /// A file's compiled code, or why there's none. <see cref="Code"/> is shared: each run closes it over an environment of its own
    /// (<c>new LuaClosure(state, code, environment)</c>), and nothing writes to it.
    /// </summary>
    /// <param name="Name">As the op names it: <c>sample:maren.lua</c>.</param>
    /// <param name="Plugin">The plugin it's in, which a problem with it blames.</param>
    /// <param name="Chunk">Its chunk name as Lua's messages give it: <c>sample/lua/maren.lua</c>.</param>
    public sealed record LuaFile(string Name, string Plugin, string Chunk, Prototype? Code, string? Problem);

    /// <summary>
    /// The file an op names, compiled on first asking, once for the set however many threads ask. A name that isn't one, a plugin
    /// that isn't loaded, a file that isn't there and one that doesn't compile all come back with their <see cref="LuaFile.Problem"/>.
    /// </summary>
    public LuaFile Get(string name)
    {
        SetReads.Now?.Lua.Add(name);
        // A file of a plugin beneath the last is compiled once for every set over them.
        return set.Below is { } below && !(TryParse(name, out var plugin, out _) && plugin == set.Plugins[^1].Manifest.Id) ? below.Lua.Get(name)
            : _files.GetOrAdd(name, n => new Lazy<LuaFile>(() => Compile(n))).Value;
    }

    /// <summary>
    /// Splits a file's name into its plugin and its path in the plugin's <c>lua/</c> folder: <c>sample:maren.lua</c>, or a path in a folder
    /// of it, <c>sample:quests/maren.lua</c>, of letters, digits, <c>_</c> and <c>-</c>, ending <c>.lua</c>.
    /// </summary>
    public static bool TryParse(string? name, out string plugin, out string path)
    {
        plugin = path = "";
        if (name is null || NamePattern().Match(name) is not { Success: true } match)
            return false;
        plugin = match.Groups[1].Value;
        path = match.Groups[2].Value;
        return true;
    }

    /// <summary>The file an op names <c>sample:bounty.lua</c> as the catalog lists it, <c>sample:lua/bounty.lua</c>, or null for a name that isn't one.</summary>
    public static RecordId? IdOf(string? name) => TryIdOf(name, out var id) ? id : null;

    /// <inheritdoc cref="IdOf"/>
    internal static bool TryIdOf(string? name, out RecordId id)
    {
        id = default;
        return TryParse(name, out var plugin, out var path) && RecordId.TryParse($"{plugin}:{RecordTypes.Lua}/{path}", out id);
    }

    /// <summary>What an op names the file of a catalog's ID: <c>sample:bounty.lua</c>.</summary>
    public static string NameOf(RecordId file) => file.Type == RecordTypes.Lua ? $"{file.Namespace}:{file.Key}" : throw new ArgumentException($"{file} isn't a Lua file.", nameof(file));

    /// <summary>Whether a path in a <c>lua/</c> folder is one an op can name.</summary>
    public static bool IsPath(string path) => TryParse($"m:{path}", out _, out _);

    /// <summary>The plugins' Lua files that an op can name, as the catalog lists them.</summary>
    internal IEnumerable<AssetFile> All => set.Plugins.SelectMany(p => p.LuaFiles().Select(f => (Plugin: p, Id: IdOf($"{p.Manifest.Id}:{f}"), File: f))).Where(f => f.Id is not null)
        .Select(f => new AssetFile(f.Id!.Value, "lua", Path.Combine(f.Plugin.Directory, Folder, f.File.Replace('/', Path.DirectorySeparatorChar)), f.Plugin.Manifest.Id));

    /// <summary>A file's text as it is now, saved or not, or null if it isn't there.</summary>
    public string? SourceOf(RecordId file)
    {
        var name = NameOf(file);
        SetReads.Now?.Lua.Add(name);
        return TryParse(name, out var pluginId, out var path) ? set.Plugins.FirstOrDefault(p => p.Manifest.Id == pluginId)?.ReadText($"{Folder}/{path}") : null;
    }

    /// <summary>Whether a handler's name is one Lua can define as a function: a name, not a keyword.</summary>
    public static bool IsHandlerName(string? name) =>
        name is not null && HandlerPattern().IsMatch(name) && !Keywords.Contains(name);

    private static readonly HashSet<string> Keywords =
    [
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or",
        "repeat", "return", "then", "true", "until", "while",
    ];

    [GeneratedRegex(@"^([a-z0-9_]+):((?:[A-Za-z0-9_\-]+/)*[A-Za-z0-9_\-]+\.lua)$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex HandlerPattern();

    private LuaFile Compile(string name)
    {
        if (!TryParse(name, out var pluginId, out var path))
            return new LuaFile(name, "", name, null,
                $"\"{name}\" isn't a Lua file's name: the plugin's ID, a colon and the file's path in its lua folder, such as \"mymod:quest.lua\".");
        var chunk = $"{pluginId}/{Folder}/{path}";
        var plugin = set.Plugins.FirstOrDefault(p => p.Manifest.Id == pluginId);
        if (plugin is null)
            return new LuaFile(name, pluginId, chunk, null, $"{name} is in plugin {pluginId}, which isn't loaded.");
        if (plugin.ReadText($"{Folder}/{path}") is not { } source)
            return new LuaFile(name, pluginId, chunk, null, $"{name} isn't there: {pluginId} has no {Folder}/{path}.");
        try
        {
            return new LuaFile(name, pluginId, chunk, Compile(source, chunk), null);
        }
        catch (Exception e) when (e is LuaCompileException or LuaParseException)
        {
            // In the words the editor has for it, at the place it's put right.
            var said = LuaSource.Of(source) is var read && LuaSyntax.Wrong(read) is var (at, _, why) ? $"{chunk}:{read.LineOf(at)}: {why}" : Message(e);
            return new LuaFile(name, pluginId, chunk, null, said);
        }
    }

    /// <summary>Compiles Lua source under a chunk name, as <c>sample/lua/maren.lua</c>, which its messages start with.</summary>
    public static Prototype Compile(string source, string chunk)
    {
        // A state only to compile in: the code it makes belongs to no state.
        using var state = LuaState.Create();
        return state.Load(source.AsSpan(), "@" + chunk, null!).Proto;
    }

    /// <summary>An exception's message without the interpreter's name in front of it.</summary>
    public static string Message(Exception e)
    {
        const string prefix = "Lua-CSharp: ";
        var message = e.Message;
        return message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..] : message;
    }
}
