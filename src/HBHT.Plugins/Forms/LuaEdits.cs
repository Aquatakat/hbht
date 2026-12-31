using System.Text;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Each gesture on a mod's Lua files, as a step of the session's: a file typed in, made, renamed and taken out, a handler made for an op that has none or given another name, and an op made to say
/// what its handler touches. What names a file or a handler follows in the same step. What can't be done is a <see cref="ModEditException"/>.
/// </summary>
public static class LuaEdits
{
    /// <summary>What lines end with in a file that's being made.</summary>
    public const string NewLine = "\n";

    /// <summary>Makes a file what's typed, every byte of what wasn't touched as it was (<see cref="Keeping"/>).</summary>
    /// <param name="typed">The text with lines ended <c>\n</c>, as a text box has it, or as it's to be.</param>
    public static SessionChange Write(ModSession session, RecordId file, string typed)
    {
        Own(session, file);
        return session.Edit($"Change {file.Key}", mod => mod.SetLua(file.Key, Keeping(mod.Lua(file.Key), typed)));
    }

    /// <summary>
    /// The text that's typed, with the file's own ends of lines: a text box gives every line the same, which would change each of them in a file that ends them otherwise. A line that's as it was
    /// keeps its own, and a new one gets what most of the file has.
    /// </summary>
    public static string Keeping(string? was, string typed)
    {
        if (was is null || !was.Contains('\r'))
            return typed;
        var (old, now) = (Lines(was), Lines(typed));
        var most = old.Count(l => l.End == "\r\n") * 2 >= old.Count(l => l.End.Length > 0) ? "\r\n" : "\n";
        // What's the same from the top and from the bottom is what wasn't touched, but for a few lines between where it was changed.
        var top = 0;
        while (top < old.Count && top < now.Count && old[top].Text == now[top].Text)
            top++;
        var bottom = 0;
        while (bottom < old.Count - top && bottom < now.Count - top && old[^(bottom + 1)].Text == now[^(bottom + 1)].Text)
            bottom++;
        var made = new StringBuilder();
        for (var i = 0; i < now.Count; i++)
        {
            var kept = i < top ? old[i].End : i >= now.Count - bottom ? old[old.Count - now.Count + i].End : "";
            made.Append(now[i].Text).Append(now[i].End.Length == 0 ? "" : kept.Length > 0 ? kept : most);
        }
        return made.ToString();

        static List<(string Text, string End)> Lines(string text)
        {
            var lines = new List<(string, string)>();
            for (var at = 0; ;)
            {
                var end = text.AsSpan(at).IndexOfAny('\r', '\n') is >= 0 and var found ? at + found : text.Length;
                var ends = end == text.Length ? 0 : text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1;
                lines.Add((text[at..end], text[end..(end + ends)]));
                if (ends == 0)
                    return lines;
                at = end + ends;
            }
        }
    }

    // ---- Files -----------------------------------------------------------------------------------------------------------

    /// <summary>A file's path as it's typed, <c>bounty</c>, <c>quests/bounty.lua</c>, as one an op can name.</summary>
    public static string PathOf(string typed)
    {
        var path = Spelt(typed);
        return LuaFiles.IsPath(path) ? path : throw new ModEditException(typed.Trim().Length == 0 ? "Give the file a name." : $"{path} can't be a Lua file's name: it has letters, digits, _ and -, and / for folders.");
    }

    private static string Spelt(string typed)
    {
        var path = typed.Trim().Replace('\\', '/').Replace(' ', '_');
        path = path.StartsWith(LuaFiles.Folder + "/", StringComparison.OrdinalIgnoreCase) ? path[(LuaFiles.Folder.Length + 1)..] : path;
        return path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) ? path[..^4] + ".lua" : path + ".lua";
    }

    /// <summary>The path of a new file, by what's typed or with nothing typed by the record it's for (<see cref="FileNamedFor"/>), with a number where there's one by that already. Empty for what no name can be made of.</summary>
    public static string PathFor(ModSession session, string typed, RecordId of)
    {
        var path = typed.Trim().Length == 0 ? FileNamedFor(of) : Spelt(typed);
        if (!LuaFiles.IsPath(path))
            path = ModSession.IdFor(typed) is { Length: > 0 } plain ? $"{plain}.lua" : "";
        var free = path;
        for (var n = 2; free.Length > 0 && IsTaken(session, free); n++)
            free = $"{path[..^4]}_{n}.lua";
        return free;
    }

    private static bool IsTaken(ModSession session, string path) => session.Catalog.Find(FileOf(session, path)) is not null || Mod(session).Files.Contains($"{LuaFiles.Folder}/{path}", StringComparer.OrdinalIgnoreCase);

    /// <summary>The ID of a file of the mod's, there or not, by its path.</summary>
    public static RecordId FileOf(ModSession session, string path) => LuaFiles.IdOf($"{Mod(session).Id}:{path}") ?? throw new ModEditException($"{path} can't be a Lua file's name.");

    private const string Bare = $"-- A trigger or a conversation calls the functions here, by a \"Call Lua\" that names this file and one of them.{NewLine}";

    /// <summary>
    /// Makes a file for an op to call, in a step with the op that names it: with the function the op names in it, as <see cref="MakeHandler"/> makes one, or where it names none yet, nothing but a word on
    /// what it's for.
    /// </summary>
    /// <param name="op">Where the op is in the form's record.</param>
    public static RecordId MakeFor(RecordForm form, FieldPath op, string path)
    {
        var file = Free(form.Session, path);
        if ((op.In(form.Json) as JsonObject)?["handler"]?.ToString() is { Length: > 0 } handler)
            return MakeHandler(form, op, handler, path);
        form.Session.Edit($"Add {path}", mod =>
        {
            mod.Change(form.Record, record => (op.In(record) as JsonObject ?? throw new ModEditException($"There's no op at {op}."))["file"] = LuaFiles.NameOf(file));
            mod.SetLua(path, Bare);
        });
        return file;
    }

    /// <summary>Makes a file, with nothing in it but a word on what it's for, or as a copy of another.</summary>
    public static RecordId Make(ModSession session, string path, RecordId? from = null)
    {
        var file = Free(session, path);
        var source = from is { } copied ? session.Plugins.Lua.SourceOf(copied) ?? throw new ModEditException($"There's no {copied}.")
            : Bare;
        session.Edit($"Add {path}", mod => mod.SetLua(path, source));
        return file;
    }

    private static RecordId Free(ModSession session, string path)
    {
        var file = FileOf(session, path);
        return IsTaken(session, path) ? throw new ModEditException($"There's already a {path}.") : file;
    }

    /// <summary>Gives a file another name or folder, and has every op and menu that names it name that.</summary>
    /// <returns>What it's called now.</returns>
    public static RecordId Rename(ModSession session, RecordId file, string path)
    {
        Own(session, file);
        if (path == file.Key)
            return file;
        if (WhyNotCalled(session, file, path) is { } why)
            throw new ModEditException(why);
        var now = FileOf(session, path);
        var (callers, menus) = (LuaCaller.Of(session.Catalog, file), MenuLuaUses.Of(session.Catalog, file).Select(m => m.Id).ToList());
        session.Edit($"Rename {file.Key} to {path}", mod =>
        {
            mod.RenameLua(file.Key, path);
            foreach (var by in callers.GroupBy(c => c.Record))
                mod.Change(by.Key, record => Each(record, by, op => op["file"] = LuaFiles.NameOf(now)));
            foreach (var menu in menus)
                mod.Change(menu, record => record["lua"]!["file"] = LuaFiles.NameOf(now));
        });
        return now;
    }

    /// <summary>Why a file can't have a path that a name can make, or null where it can.</summary>
    internal static string? WhyNotCalled(ModSession session, RecordId file, string path) => path == file.Key ? null
        // One whose letters are only larger or smaller is refused for what it is, rather than as there already.
        : string.Equals(path, file.Key, StringComparison.OrdinalIgnoreCase) ? ModProject.OneToWindows($"{LuaFiles.Folder}/{file.Key}", $"{LuaFiles.Folder}/{path}")
        : IsTaken(session, path) ? $"There's already a {path}." : null;

    private static void Each(JsonObject record, IEnumerable<LuaCaller> callers, Action<JsonObject> change)
    {
        foreach (var caller in callers)
            change(caller.Op.In(record) as JsonObject ?? throw new ModEditException($"{caller.Op} of {caller.Record} isn't there any more."));
    }

    // ---- Handlers --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Makes the function that an op calls, in a step with the op that names it: at the end of a file of the mod's, made if there's none, with what it's given in a comment.
    /// </summary>
    /// <param name="op">Where the op is in the form's record.</param>
    /// <param name="path">The file's path, or null for one named for the record.</param>
    /// <returns>The file.</returns>
    public static RecordId MakeHandler(RecordForm form, FieldPath op, string name, string? path = null)
    {
        var session = form.Session;
        if (!LuaFiles.IsHandlerName(name))
            throw new ModEditException(name.Trim().Length == 0 ? "Give the function a name." : $"“{name}” can't be a function's name: it has letters, digits and _, starts with a letter, and isn't a word of Lua's.");
        path ??= FileNamedFor(form.Record);
        var file = FileOf(session, path);
        var was = Mod(session).Lua(path);
        if (was is not null && LuaSource.Of(was) is var there && there.Has(name) != false)
        {
            throw new ModEditException(there.Has(name) == true ? $"{path} has a {name} already." : there.Handlers is null ? $"What {path} hands back can't be seen, so a function has to be added to it by hand."
                : $"{path} may have a {name} already, made in a way that can't be followed, so a function has to be added to it by hand.");
        }
        var caller = Json(session, form.Record, op);
        var now = With(was?.Replace("\r\n", NewLine, StringComparison.Ordinal) ?? "", name, caller);
        // As where a local has the name, which it would be given to.
        if (LuaSource.Of(now).Has(name) != true || was is not null && LuaSyntax.Wrong(LuaSource.Of(was)) is null && LuaSyntax.Wrong(LuaSource.Of(now)) is not null)
            throw new ModEditException($"There's no place in {path} where a {name} would be one an op can call, so it has to be added by hand.");
        session.Edit($"Make {name} in {path}", mod =>
        {
            mod.Change(form.Record, record =>
            {
                var json = op.In(record) as JsonObject ?? throw new ModEditException($"There's no op at {op}.");
                (json["file"], json["handler"]) = (LuaFiles.NameOf(file), name);
            });
            mod.SetLua(path, Keeping(was, now));
        });
        return file;
    }

    /// <summary>The file a record's handlers go in with no other say: <c>bounty.lua</c> for <c>sample:trigger/bounty</c>.</summary>
    public static string FileNamedFor(RecordId record) => $"{(record.Namespace == RecordId.BaseNamespace ? $"{record.Type}_" : "")}{record.Key.Split('/', ':')[^1]}.lua";

    private static LuaCaller Json(ModSession session, RecordId record, FieldPath op) => LuaCaller.In(session.Plugins, record).FirstOrDefault(c => c.Op.Equals(op)) ?? throw new ModEditException($"There's no call of Lua at {op}.");

    /// <summary>A file's text with a function added that a caller names.</summary>
    internal static string With(string source, string name, LuaCaller caller)
    {
        var parameter = "e";
        var said = new StringBuilder();
        foreach (var line in LuaFacts.Introduce(caller, parameter))
            said.Append("-- ").Append(line).Append(NewLine);
        var body = (caller.Place & OpUse.Condition) != 0 ? $"  return true{NewLine}" : $"  {NewLine}";
        var returned = source.Length == 0 ? null : LuaSource.Of(source);
        // A file that hands back a table has its functions in that, before it does.
        if (returned?.Returned is LuaName { Local: { } module } handed)
        {
            var at = returned.Tokens.Last(t => t.Is("return") && t.Start < handed.Start).Start;
            var line = returned.LineStart(at);
            // Over the line it's on, or between it and what's before it there.
            var isFirst = source[line..at].All(char.IsWhiteSpace);
            at = isFirst ? line : at;
            return $"{source[..at]}{(isFirst ? "" : NewLine)}{said}function {module.Name}.{name}({parameter}){NewLine}{body}end{NewLine}{NewLine}{source[at..]}";
        }
        if (returned?.Returned is LuaTableOf table)
        {
            var at = table.End - 1;
            // After the last word before the bracket, which a comment may come after.
            var last = returned.Tokens.Last(t => t.End <= at);
            var before = source[..last.End] + (last.Is(",") || last.Is(";") || last.Is("{") ? "" : ",") + source[last.End..at].TrimEnd();
            return $"{before}{NewLine}{said}  {name} = function({parameter}){NewLine}{body}  end,{NewLine}{source[at..]}";
        }
        var gap = source.Length == 0 ? "" : source.EndsWith('\n') ? NewLine : NewLine + NewLine;
        return $"{source}{gap}{said}function {name}({parameter}){NewLine}{body}end{NewLine}";
    }

    /// <summary>Gives a function another name, where the file and the ops use it.</summary>
    public static SessionChange RenameHandler(ModSession session, RecordId file, string name, string now)
    {
        Own(session, file);
        var text = Mod(session).Lua(file.Key) ?? throw new ModEditException($"There's no {file.Key}.");
        var source = LuaSource.Of(text);
        if (source.Handlers?.ContainsKey(name) != true)
            throw new ModEditException($"{file.Key} has no {name}.");
        if (!LuaFiles.IsHandlerName(now))
            throw new ModEditException($"“{now}” can't be a function's name: it has letters, digits and _, starts with a letter, and isn't a word of Lua's.");
        if (source.Handlers.ContainsKey(now) || source.Names.Any(n => n.Name == now))
            throw new ModEditException($"{file.Key} has a {now} already.");
        if (source.Unclear.Contains(now))
            throw new ModEditException($"{file.Key} may have a {now} already, made in a way that can't be followed.");
        // A global by the name of a local that's in sight where it's used would be that local.
        if (source.Returned is null && PlacesOf(source, name).Select(at => source.VisibleAt(at).FirstOrDefault(v => v.Name == now)).FirstOrDefault(v => v is not null) is { } hidden)
            throw new ModEditException($"{name} is used where {now} is something else, on line {source.LineOf(hidden.Start)}.");
        var made = new StringBuilder(text);
        foreach (var at in PlacesOf(source, name).Distinct().OrderDescending())
            made.Remove(at, name.Length).Insert(at, now);
        var callers = LuaCaller.Of(session.Catalog, file).Where(c => c.Handler == name).ToList();
        return session.Edit($"Rename {name} to {now} in {file.Key}", mod =>
        {
            mod.SetLua(file.Key, made.ToString());
            foreach (var by in callers.GroupBy(c => c.Record))
                mod.Change(by.Key, record => Each(record, by, op => op["handler"] = now));
        });
    }

    /// <summary>Whether what's written at a place is the name of a handler, and not of something else that's called the same.</summary>
    public static bool IsName(LuaSource source, string name, int at) => PlacesOf(source, name).Contains(at);

    /// <summary>Where a handler's name is written in its file.</summary>
    internal static IEnumerable<int> PlacesOf(LuaSource source, string name)
    {
        if (source.Returned is null)
            return source.Names.Where(n => n.Local is null && n.Name == name).Select(n => n.Start);
        var module = (source.Returned as LuaName)?.Local;
        var table = (module?.Value ?? source.Returned) as LuaTableOf;
        return (table?.Fields.Where(f => f.Name == name).Select(f => f.NameAt) ?? [])
            .Concat(source.Fields.Where(f => module is not null && f.Name == name && f.Of is LuaName of && of.Local == module).Select(f => f.NameAt + (f.Key is null ? 0 : 1)));
    }

    // ---- What an op says of its handler ----------------------------------------------------------------------------------

    /// <summary>Has an op say that its handler reads or changes some records, which it's refused without.</summary>
    public static SessionChange Declare(ModSession session, LuaCaller caller, IReadOnlyCollection<(RecordId Record, bool Writes)> touched)
    {
        var names = string.Join(", ", touched.Select(t => RecordNames.Of(session.Catalog, t.Record)).Distinct());
        return session.Edit($"Say that {caller.Handler} {(touched.All(t => t.Writes) ? "changes" : "reads")} {PluginCatalog.Truncate(names, 60)}", mod => mod.Change(caller.Record, record => Each(record, [caller], op =>
        {
            foreach (var (id, writes) in touched)
            {
                var (list, other) = writes ? ("writes", "reads") : ("reads", "writes");
                if (Has(op, list, id) || !writes && Has(op, other, id))
                    continue;
                // What it changes it may read as well.
                if (writes && op[other] is JsonArray reads && reads.FirstOrDefault(r => r?.ToString() == id.ToString()) is { } read)
                {
                    reads.Remove(read);
                    if (reads.Count == 0)
                        op.Remove(other);
                }
                if (op[list] is not JsonArray ids)
                    op[list] = ids = [];
                ids.Add(id.ToString());
            }
        })));

        static bool Has(JsonObject op, string list, RecordId id) => op[list] is JsonArray ids && ids.Any(i => i?.ToString() == id.ToString());
    }

    /// <summary>Has an op call another function.</summary>
    public static SessionChange Call(ModSession session, LuaCaller caller, string handler) =>
        session.Edit($"Call {handler}", mod => mod.Change(caller.Record, record => Each(record, [caller], op => op["handler"] = handler)));

    private static ModProject Mod(ModSession session) => session.Mod ?? throw new ModEditException("Open a mod, or make one, to change this.");

    private static void Own(ModSession session, RecordId file)
    {
        if (file.Type != RecordTypes.Lua || file.Namespace != Mod(session).Id)
            throw new ModEditException($"{file.Key} is {file.Namespace}'s own, which no other mod can change: copy it into yours, and have what calls it call the copy.");
    }
}
