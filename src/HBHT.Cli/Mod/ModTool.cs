using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

/// <summary>One of the <c>mod</c> commands.</summary>
/// <param name="Takes">What goes after its name.</param>
/// <param name="Does">What it does, in a line.</param>
/// <param name="More">What else there is to know of it, for <c>mod help &lt;command&gt;</c>.</param>
/// <param name="Edits">Whether it changes the mod, and so can be a line of <c>run</c>.</param>
internal sealed record ModVerb(string Name, string Takes, string Does, string More, Action<ModTool, ModArgs> Do, bool Edits = false);

/// <summary>
/// <c>hbht-cli mod</c> (docs/modding-by-command.md): finding, showing, changing, checking and trying what's in a mod, by the same session and forms the editor uses
/// (docs/systems/editor.md#the-command-line-for-mods), so that an AI or a script makes the edits a person does, with the same checks. Each run opens the mod, does one thing, or many with
/// <c>run</c>, saves and says what's wrong.
/// </summary>
internal sealed partial class ModTool
{
    /// <summary>What a run ends with: it did it and the mod has no problems; it was refused, and nothing changed; or it did it, and the mod has problems.</summary>
    public const int Fine = 0, Refused = 1, HasProblems = 2;

    /// <summary>The environment variable that names the mod to work on.</summary>
    public const string ModVariable = "HBHT_MOD";

    private const int MostProblems = 25;

    private static readonly JsonSerializerOptions AsJson = new(PluginJson.Options) { WriteIndented = false };

    private readonly TextReader _in;
    private readonly TextWriter _out;
    private readonly string _folder;
    private string _plugins;
    private string? _mod;
    private ModSession? _session;
    private ValueWords? _words;
    private bool _json;
    private bool _wantsCheck;
    // A handler that was tried failed.
    private bool _failed;
    private bool _isOneOfMany;

    private ModTool(TextReader input, TextWriter output, string? plugins, string? folder) =>
        (_in, _out, _plugins, _folder) = (input, output, plugins ?? DataPaths.Plugins, folder ?? Environment.CurrentDirectory);

    /// <summary>Runs a command, such as <c>["set", "aidyn:spell/0x0303", "stamina=7", "--mod", "sample"]</c>.</summary>
    /// <param name="plugins">The plugins folder, or the data folder's.</param>
    /// <param name="folder">The folder it's run in, which picks the mod where that's in one.</param>
    public static int Run(IReadOnlyList<string> args, TextReader input, TextWriter output, TextWriter error, string? plugins = null, string? folder = null)
    {
        var tool = new ModTool(input, output, plugins, folder);
        try
        {
            return tool.Run(new ModArgs(args));
        }
        catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException)
        {
            error.WriteLine(e.Message);
            return Refused;
        }
    }

    private int Run(ModArgs args)
    {
        _json = args.Has("json");
        _plugins = args.Get("data") ?? _plugins;
        _mod = args.Get("mod") ?? (Environment.GetEnvironmentVariable(ModVariable) is { Length: > 0 } named ? named : ModOf(_folder));
        var name = args.Next() ?? "help";
        var verb = Find(name);
        if (verb.Name is not "help")
            BasePlugin.Require(_plugins);
        if (verb.Edits)
            return Edit(verb, args);
        verb.Do(this, args);
        args.Done();
        if (!_wantsCheck)
            return _failed ? HasProblems : Fine;
        return SayProblems() ? Fine : HasProblems;
    }

    private static ModVerb Find(string name) => Verbs.FirstOrDefault(v => v.Name == name)
        ?? throw new ModEditException($"There's no mod command {name}.{TypedPath.Likely(name, [.. Verbs.Select(v => v.Name)])}");

    /// <summary>The mod whose folder, in the plugins folder, this is or is in.</summary>
    private string? ModOf(string folder)
    {
        var inside = Path.GetRelativePath(Path.GetFullPath(_plugins), Path.GetFullPath(folder)).Split('/', '\\')[0];
        return inside is "." or ".." || Path.IsPathRooted(inside) || inside == BasePlugin.Folder ? null : inside;
    }

    // ---- What it works on ------------------------------------------------------------------------------------------------

    /// <summary>The mod, over what it needs; or with none, everything installed, to look at.</summary>
    private ModSession Session => _session ??= _mod is null ? ModSession.Browse(_plugins) : ModSession.Open(_plugins, _mod);

    private PluginCatalog Catalog => Session.Catalog;

    private PluginSet Plugins => Session.Plugins;

    private ValueWords Words => _words ??= new ValueWords(Catalog);

    private ModSession Opened() => _mod is not null ? Session : throw new ModEditException(
        $"Say which mod, with --mod <id>, the variable {ModVariable}, or by running this in the mod's folder. There {(ModSession.ModsIn(_plugins) is { Count: > 0 } mods ? $"are {string.Join(", ", mods.Select(m => m.Id))}" : "are none yet")}; mod new makes one.");

    /// <summary>A record by its ID, which has to be there. The short spellings of a place are taken too (<see cref="PlaceOf"/>).</summary>
    private RecordId There(string text)
    {
        var id = Id(text);
        return RecordNames.IsThere(Catalog, id) ? id : throw new ModEditException(Missing(id));
    }

    private static RecordId Id(string text) => RecordId.TryParse(text, out var id, out var error) ? id
        : throw new ModEditException($"{text} isn't a record's ID, such as aidyn:item/0x0701: {error}. mod find looks for one by name.");

    private string Missing(RecordId id)
    {
        var near = new LinkSearch(Catalog, [id.Type]).Find(id.Key.Replace('_', ' '), 3, out _);
        return $"There's no {id}{(_mod is null ? "" : $" in what {_mod} needs or has")}.{(near.Count == 0 ? "" : $" Did you mean {string.Join(" or ", near.Select(n => $"{n.Id} ({n.Name})"))}?")}";
    }

    /// <summary>What a record is called; and one with no name, such as a shop, by what it's of as well.</summary>
    private string NameOf(RecordId id)
    {
        if (RecordNames.Given(Catalog, id) is null && RecordTypes.ClassOf(id.Type) is { } type && FormEdits.AsksFirst(FieldType.Of(type)) is { } of && Plugins.PeekString(id, of.Name) is { } named
            && RecordId.TryParse(named, out var whose) && RecordNames.Given(Catalog, whose) is { } name)
            return $"{RecordNames.Of(Catalog, id)}, {name}'s";
        return RecordNames.Of(Catalog, id);
    }

    // ---- Editing ---------------------------------------------------------------------------------------------------------

    private int Edit(ModVerb verb, ModArgs args)
    {
        var dry = args.Has("dry");
        if (verb.Name != "new")
            Opened();
        verb.Do(this, args);
        args.Done();
        return Save(dry);
    }

    /// <summary>Saves what was done, all of it or nothing, and says what's wrong with the mod now.</summary>
    private int Save(bool dry)
    {
        var session = Session;
        if (!session.HasUnsaved)
        {
            _out.WriteLine("Nothing changed: it was so already.");
        }
        else if (dry)
        {
            _out.WriteLine($"Not saved, as --dry asks. It would change {string.Join(", ", session.Mod!.Unsaved)}.");
        }
        else
        {
            try
            {
                _out.WriteLine($"Saved {string.Join(", ", session.Save())}.");
            }
            catch (ModEditException e) when (e.ChangedOnDisk.Count > 0)
            {
                throw new ModEditException($"{e.Message} Run it again, and it goes by the files as they are now: look first at what changed, if what you're writing came from what was there.", e);
            }
        }
        return SayProblems() ? Fine : HasProblems;
    }

    /// <summary>Says what's wrong with the mod, or that nothing is. Returns whether it's clean.</summary>
    private bool SayProblems()
    {
        var (report, lua) = (Session.CheckRest().Report, WrongInLua());
        if (_json)
        {
            Json(report.All.Select(p => (JsonNode)new JsonObject
            {
                ["plugin"] = p.Plugin, ["file"] = p.File, ["line"] = p.Line, ["record"] = p.About?.ToString(), ["path"] = p is RecordProblem r ? r.Path : ((LoadProblem)p).Path, ["message"] = p.Message,
            }));
            Json(lua.Select(l => (JsonNode)new JsonObject { ["plugin"] = _mod, ["file"] = $"{LuaFiles.Folder}/{l.File.Key}", ["line"] = l.Line, ["record"] = l.File.ToString(), ["path"] = "", ["message"] = l.Message }));
            return report.IsClean && lua.Count == 0;
        }
        if (report.IsClean && lua.Count == 0)
        {
            _out.WriteLine("No problems.");
            return true;
        }
        if (lua.Count > 0)
        {
            _out.WriteLine($"{lua.Count} {(lua.Count == 1 ? "mistake" : "mistakes")} in the Lua:");
            foreach (var (file, line, message) in lua.Take(MostProblems))
                _out.WriteLine($"  {LuaFiles.Folder}/{file.Key}:{line}: {message}");
            if (lua.Count > MostProblems)
                _out.WriteLine($"  and {lua.Count - MostProblems} more.");
        }
        if (report.IsClean)
            return false;
        _out.WriteLine($"{report.Count} {(report.Count == 1 ? "problem" : "problems")}, with which the game won't start:");
        // One mistake is said once, however many places have it, as a record that isn't there does.
        var by = report.All.GroupBy(p => (p.Plugin, p.Message)).ToList();
        foreach (var same in by.Take(MostProblems))
            _out.WriteLine($"  {(same.Key.Plugin == _mod ? "" : $"{same.Key.Plugin}: ")}{same.First()}{Takes(same.First())}{(same.Count() > 1 ? $" So {(same.Count() == 2 ? "does" : "do")} {same.Count() - 1} more: {string.Join(", ", same.Skip(1).Take(3).Select(p => $"{p.About} {(p is RecordProblem r ? r.Path : "")}".TrimEnd()))}{(same.Count() > 4 ? "…" : "")}." : "")}");
        if (by.Count > MostProblems)
            _out.WriteLine($"  and {by.Count - MostProblems} more.");
        if (report.DescribeFollowing() is { } following)
            _out.WriteLine($"  {following}");
        return false;
    }

    /// <summary>What's wrong in the mod's own Lua that the game would only find as it runs, or a file that doesn't compile and that nothing calls yet.</summary>
    private List<(RecordId File, int Line, string Message)> WrongInLua()
    {
        var found = new List<(RecordId, int, string)>();
        foreach (var file in _mod is null ? [] : Catalog.Entries.Where(e => e.Id.Type == RecordTypes.Lua && e.Id.Namespace == _mod).Select(e => e.Id))
        {
            var (text, writer) = (Plugins.Lua.SourceOf(file) ?? "", new LuaWriter(Catalog, file));
            var (wrong, source) = (writer.Check(text), writer.Read(text));
            // One that doesn't compile is among the game's own problems where something calls it, in the interpreter's words: these say how to put it right.
            found.AddRange(wrong.Mistakes.Select(m => (file, source.LineOf(m.Start), m.Message)));
            found.AddRange(wrong.Lacks.Select(l => (file, 1, l.Message)));
        }
        return found;
    }

    /// <summary>For a value that can't be read, which the reader says in its own terms, what goes there.</summary>
    private string Takes(PluginProblem problem)
    {
        if (problem is not RecordProblem { Kind: ProblemKind.Read, Path.Length: > 0 } unread || RecordTypes.ClassOf(unread.Record.Type) is not { } type || Plugins.GetJson(unread.Record) is not { } record)
            return "";
        var path = FieldPath.Find(unread.Path, record, type);
        return FormEdits.TypeOf(record, FieldType.Of(type), path) is { } field ? $" It takes {TypeWords(field)}." : "";
    }

    /// <summary>Writes rows for a program: a line of JSON each.</summary>
    private void Json(IEnumerable<JsonNode> rows)
    {
        foreach (var row in rows)
            _out.WriteLine(row.ToJsonString(AsJson));
    }

    /// <summary>What a command is handed in a file, or on standard input for <c>-</c> or nothing.</summary>
    private string Text(string? file) => file is null or "-" ? _in.ReadToEnd() : File.ReadAllText(Path.Combine(_folder, file));
}
