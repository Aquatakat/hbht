using System.ComponentModel;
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
    /// <summary>
    /// What a run ends with: it did it and the mod has no problems; it was refused, and nothing changed; it did it, and the mod has problems, or what was tried went wrong; or the command itself
    /// went wrong, which is HBHT's mistake.
    /// </summary>
    public const int Fine = 0, Refused = 1, HasProblems = 2, Broke = 3;

    /// <summary>The environment variable that names the mod to work on.</summary>
    public const string ModVariable = "HBHT_MOD";

    private const int MostProblems = 25;

    private static readonly JsonSerializerOptions AsJson = new(PluginJson.Options) { WriteIndented = false };

    private readonly TextReader _in;
    // What's said, which is held until it's done, or goes straight to whoever reads it (SayAsItComes).
    private TextWriter _out;
    private readonly TextWriter _reader;
    private readonly string _folder;
    private string _plugins;
    private string? _mod;
    private ModSession? _session;
    private ValueWords? _words;
    private bool _json;
    // Whether what's wrong with a mod is looked for in its sounds too, which takes a while.
    private bool _hears;
    // What was tried failed: a handler, a conversation or the game.
    private bool _failed;
    private bool _isOneOfMany;

    private ModTool(TextReader input, TextWriter output, string? plugins, string? folder) =>
        (_in, _reader, _out, _plugins, _folder) = (input, output, new StringWriter { NewLine = output.NewLine }, plugins ?? DataPaths.Plugins, folder ?? Environment.CurrentDirectory);

    /// <summary>Runs a command, such as <c>["set", "aidyn:spell/0x0303", "stamina=7", "--mod", "sample"]</c>.</summary>
    /// <param name="plugins">The plugins folder, or the data folder's.</param>
    /// <param name="folder">The folder it's run in, which picks the mod where that's in one.</param>
    public static int Run(IReadOnlyList<string> args, TextReader input, TextWriter output, TextWriter error, string? plugins = null, string? folder = null)
    {
        var tool = new ModTool(input, output, plugins, folder);
        try
        {
            var ended = tool.Run(new ModArgs(args));
            // Said once it's done: of what's refused only why is, as what it had said by then, "Place Maren", isn't so.
            tool.SayAsItComes();
            return ended;
        }
        catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException or Win32Exception)
        {
            // The last is a program, the game's or the editor's, that can't be started.
            error.WriteLine(e.Message);
            return Refused;
        }
        catch (Exception e)
        {
            error.WriteLine($"This went wrong in a way it shouldn't, which is a mistake of HBHT's own: {e.GetType().Name}, {string.Join(' ', e.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))}");
            return Broke;
        }
    }

    /// <summary>Says what's been said so far, and the rest as it comes.</summary>
    private void SayAsItComes()
    {
        if (_out == _reader)
            return;
        _reader.Write(_out);
        _reader.Flush();
        _out = _reader;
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
        return _failed ? HasProblems : Fine;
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

    /// <summary>
    /// Says what's wrong with the mod, or where none is named and there are several, with each in turn, and then which changes to menus aren't seen beside the other mods that are installed.
    /// </summary>
    private void Check()
    {
        IReadOnlyList<string> mods = _mod is not null ? [_mod] : [.. ModSession.ModsIn(_plugins).Select(m => m.Id)];
        if (mods.Count == 0)
            Opened();
        var (asked, first) = (_mod, true);
        foreach (var mod in mods)
        {
            (_mod, _session, _hears) = (mod, null, true);
            if (asked is null && !_json)
                _out.WriteLine($"{(first ? "" : "\n")}{mod}:");
            _failed |= !SayProblems();
            first = false;
        }
        (_mod, _session, _hears) = (asked, null, false);
        // Each was checked over what it needs alone, and this is of all that are installed together.
        var unseen = MenusUnseen.In(PluginSet.LoadInstalledWithProblems(_plugins)).Where(u => asked is null || u.Plugin == asked || u.By == asked).ToList();
        if (_json)
            Json(unseen.Select(u => (JsonNode)new JsonObject { ["plugin"] = u.Plugin, ["record"] = u.Menu.ToString(), ["path"] = "", ["message"] = u.ToString(), ["isNote"] = true }));
        else if (unseen.Count > 0)
            _out.WriteLine($"{(asked is null ? "\n" : "")}With all that's installed:\n{string.Join("\n", unseen.Select(u => $"  {u}"))}");
    }

    /// <summary>Says what's wrong with the mod, or that nothing is. Returns whether it's clean.</summary>
    private bool SayProblems()
    {
        var (report, lua) = (Session.CheckRest().Report, LuaCheck.OfMod(Session));
        if (_json)
        {
            Json(report.All.Select(p => (JsonNode)new JsonObject
            {
                ["plugin"] = p.Plugin, ["file"] = p.File, ["line"] = p.Line, ["record"] = p.About?.ToString(), ["path"] = p is RecordProblem r ? r.Path : ((LoadProblem)p).Path, ["message"] = p.Message,
            }));
            Json(lua.Select(l => (JsonNode)new JsonObject { ["plugin"] = _mod, ["file"] = $"{LuaFiles.Folder}/{l.File.Key}", ["line"] = l.Line, ["record"] = l.File.ToString(), ["path"] = "", ["message"] = l.Message }));
            Json(ModNotes.Of(Session, hears: _hears).Select(n => (JsonNode)new JsonObject { ["plugin"] = _mod, ["record"] = n.Record.ToString(), ["path"] = n.Path, ["message"] = n.Says, ["isNote"] = true }));
            return report.IsClean && lua.Count == 0;
        }
        if (report.IsClean && lua.Count == 0)
        {
            _out.WriteLine("No problems.");
            SayNotes();
            return true;
        }
        SayNotes();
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

    private void SayNotes()
    {
        var notes = ModNotes.Of(Session, hears: _hears);
        if (notes.Count == 0)
            return;
        _out.WriteLine("Worth a look, though the game starts with it:");
        foreach (var (record, path, says) in notes.Take(MostProblems))
            _out.WriteLine($"  {$"{record} {path}".TrimEnd()}: {says}");
        if (notes.Count > MostProblems)
            _out.WriteLine($"  and {notes.Count - MostProblems} more.");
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

    /// <summary>What a command is handed in a file, or on standard input for <c>-</c> or nothing, without the mark that some programs put first to say it's in UTF-8.</summary>
    private string Text(string? file) => (file is null or "-" ? _in.ReadToEnd() : File.ReadAllText(Path.Combine(_folder, file))).TrimStart('\uFEFF');

    /// <summary>A form over a record that's there, or a refusal for what has no fields: a file of Lua, or an asset.</summary>
    private RecordForm FormOver(RecordId id) => id.Type == RecordTypes.Lua ? throw new ModEditException($"{id} is a file of Lua, which has no fields. {ByLua(id)}")
        : id.Type != RecordTypes.MapObject && RecordTypes.ClassOf(id.Type) is null ? throw new ModEditException($"{id} is an asset, a file with no fields: mod bring takes another in its place.") : new RecordForm(Session, id);

    /// <summary>How a Lua file is written and taken out.</summary>
    private static string ByLua(RecordId file) => $"mod lua {file.Key} writes it, and mod lua {file.Key} --remove takes it out.";
}
