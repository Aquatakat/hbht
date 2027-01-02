using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Core.Cinematics;
using HBHT.Plugins.Assets;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

// Changing the mod. Each of these is made in the session alone: what's saved, and whether it is, is the run's to say (Save).
internal sealed partial class ModTool
{
    // ---- The mod ---------------------------------------------------------------------------------------------------------

    private void New(ModArgs args)
    {
        var (id, name) = (args.Need("the new mod's ID, such as my_mod"), args.Need("the new mod's name"));
        _session = ModSession.New(_plugins, new PluginManifest(id, name, args.Get("version") ?? "1.0.0", [RecordId.BaseNamespace, .. args.Many("needs")]));
        _mod = id;
        _out.WriteLine($"Made {id} in {_session.Mod!.Directory}.");
    }

    private void About(ModArgs args)
    {
        var mod = Opened().Mod!;
        var (name, version, needs, author, description) = (args.Get("name"), args.Get("version"), args.Get("needs"), args.Get("author"), args.Get("description"));
        if (name is not null || version is not null || needs is not null || author is not null || description is not null)
        {
            List<string>? all = needs is null ? null : [RecordId.BaseNamespace, .. args.Many("needs").Where(n => n is not "none" and not RecordId.BaseNamespace)];
            Session.Edit("Change the mod's details", m => m.SetManifest(m.Manifest with { Author = author ?? m.Manifest.Author, Description = description ?? m.Manifest.Description, Name = name ?? m.Manifest.Name, Version = version ?? m.Manifest.Version, Dependencies = all ?? m.Manifest.Dependencies }));
            Renewed();
        }
        var now = mod.Manifest;
        _out.WriteLine($"{now.Id}: {now.Name}, {now.Version}{(now.Author is { } by ? $", by {by}" : "")}{(now.Description is { } does ? $"\n{does}" : "")}\nNeeds {string.Join(", ", now.Dependencies ?? [])}{(now.LoadAfter is { Count: > 0 } after ? $"\nLoads after {string.Join(", ", after)}" : "")}\nIn {mod.Directory}: {string.Join(", ", mod.Files)}");
    }

    /// <summary>Says what an edit did. One of many says only what whoever wrote them can't know, such as the number something was given.</summary>
    private void Say(string line, bool matters = false)
    {
        if (!_isOneOfMany || matters)
            _out.WriteLine(line);
    }

    /// <summary>The session's catalog may be another now.</summary>
    private void Renewed() => _words = null;

    /// <summary>Says what the last step was, and where what it made is.</summary>
    private void Did(string? made = null)
    {
        Renewed();
        Say($"{Session.Mod!.Undoable}.{(made is null ? "" : $" It's {made}.")}");
    }

    // ---- JSON ------------------------------------------------------------------------------------------------------------

    private void Write(ModArgs args)
    {
        var (file, to) = (args.Next(), args.Get("to"));
        JsonNode? json;
        try
        {
            json = JsonNode.Parse(Text(file), documentOptions: PluginJson.ModDocumentOptions);
        }
        catch (JsonException e)
        {
            throw new ModEditException($"It can't be read, so nothing was changed. Line {e.LineNumber + 1}, column {e.BytePositionInLine + 1}: {e.Message}", e);
        }
        var objects = json is JsonArray list ? [.. list] : new List<JsonNode?> { json };
        var (said, unordered) = (new List<string>(), new List<string>());
        var what = $"Write {objects.Count} {(objects.Count == 1 ? "record" : "records")}";
        Opened().Edit(what, mod =>
        {
            foreach (var (node, i) in objects.Select((o, i) => (o, i)))
            {
                var which = objects.Count == 1 ? "It" : $"The {Nth(i + 1)} object";
                if (node is not JsonObject o || o["id"] is null == o["patch"] is null)
                    throw new ModEditException($"{which} isn't a record, with an \"id\", or a patch to one, with a \"patch\". Nothing was changed.");
                var id = o["patch"] is { } patched ? Id(patched.ToString()) : Id(o["id"]!.ToString());
                try
                {
                    if (o["id"] is not null && id.Namespace != mod.Id)
                        throw new ModEditException($"{id} isn't the mod's: a new record's ID starts with {mod.Id}:, and to change someone else's, say \"patch\" where this says \"id\".");
                    var isNew = !mod.Contains(id);
                    var edit = o["patch"] is not null ? mod.Merge(id, o, to) : mod.Set(id, o[CopyField] is { } from ? CopyOf(mod, id, There(from.ToString()), o) : o, to);
                    said.Add($"{(isNew ? "+" : edit.Changed ? "~" : "=")} {id}{(edit.Changed ? "" : ", as it was")}");
                    unordered.AddRange(edit.OrderNotKept.Select(l => $"{id} {l}"));
                }
                catch (ModEditException e)
                {
                    throw new ModEditException($"{which}: {e.Message} Nothing was changed.", e);
                }
            }
        });
        Renewed();
        foreach (var line in said)
            _out.WriteLine(line);
        foreach (var list2 in unordered)
            _out.WriteLine($"{list2} is in another order than was given: a patch adds to the end of someone else's list that's found by its keys.");
    }

    /// <summary>What an object handed to <c>write</c> names the record it starts as a copy of by. It's this command's own: the mod's files have no such thing.</summary>
    private const string CopyField = "$from";

    private JsonObject CopyOf(ModProject mod, RecordId id, RecordId from, JsonObject o)
    {
        if (mod.Contains(id))
            throw new ModEditException($"There's already a {id}: patch it, or leave out \"{CopyField}\".");
        var copy = Session.Starting(id, from, null);
        var rest = (JsonObject)o.DeepClone();
        rest.Remove(CopyField);
        rest.Remove("id");
        return MergePatch.TryApply(copy, rest, RecordTypes.ClassOf(id.Type), _ => { }, mod.Id, null, out var problems) ? copy : throw new ModEditException(string.Join('\n', problems.Select(p => p.Message)));
    }

    private static string Nth(int n) => $"{n}{(n % 100 is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })}";

    // ---- Records ---------------------------------------------------------------------------------------------------------

    private void Make(ModArgs args)
    {
        var id = Id(args.Need("the new record's ID, such as my_mod:flag/met"));
        var from = args.Get("from") is { } original ? There(original) : (RecordId?)null;
        var words = args.Rest();
        var name = words.Count > 0 && Pair(words[0]) is null ? words[0] : null;
        Opened().Create(id, from, name, isBare: true);
        Renewed();
        SetAll(new RecordForm(Session, id), FieldPath.Root, words.Skip(name is null ? 0 : 1));
        Say($"Made {id}{(name is null ? "" : $", {name}")}{(from is null ? "" : $", a copy of {NameOf(from.Value)}")}.");
    }

    private void Set(ModArgs args)
    {
        var form = FormOf(args);
        var words = args.Rest();
        if (words.Count == 0)
            throw new ModEditException("It needs a field and its value, such as stamina=7. mod fields lists a record's fields.");
        // A path and its value apart are taken too.
        if (words.Count == 2 && Pair(words[0]) is null)
            words = [$"{words[0]}={words[1]}"];
        foreach (var said in SetAll(form, form.Part, words))
            Say(said);
    }

    private RecordForm FormOf(ModArgs args)
    {
        Opened();
        var form = FormOver(There(args.Need("a record's ID")));
        return form.WhyNot is { } why ? throw new ModEditException(why) : form;
    }

    /// <summary>Sets fields of a part of a record, each a path from it and a value with = between.</summary>
    private List<string> SetAll(RecordForm form, FieldPath part, IEnumerable<string> pairs)
    {
        var said = new List<string>();
        foreach (var word in pairs)
        {
            var (typed, text) = Pair(word) ?? throw new ModEditException($"{word} isn't a field and its value, such as stamina=7. A value with spaces in it goes in quotes.");
            var (path, type) = TypedPath.Read(part.IsRoot ? typed : $"{part}.{typed}", form.Json, form.Type);
            if (form.IsKey(path))
                throw new ModEditException($"{path} is what the element is found by: mod rename changes it.");
            var was = form.At(path)?.Value;
            var value = Trying(path, () => TypedPath.Value(text, type));
            if (value is null)
                form.Remove(path);
            else
                form.Set(path, value);
            Renewed();
            var now = form.At(path)?.Value;
            said.Add($"{path}: {Said(was, type)} → {Said(now, type)}{(now is not null && form.Broken(form.At(path)!) is { } broken ? $". {broken}" : "")}");
        }
        return said;

        string Said(JsonNode? value, FieldType type) => value is null ? "not set" : type.LinkOf(value) is not null ? $"{value} ({Words.Of(value, type)})" : PluginCatalog.Truncate(type.IsNest ? Words.Of(value, type) : FieldText.Of(value, type), 100);
    }

    /// <summary>Does something with what was typed for a field, whose name goes with a refusal.</summary>
    private static T Trying<T>(FieldPath path, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (ModEditException e)
        {
            throw new ModEditException($"{path}: {e.Message}", e);
        }
    }

    /// <summary>A field's path and the value after its =, or null for a word that isn't one.</summary>
    private static (string Path, string Value)? Pair(string word) => Pairs().Match(word) is { Success: true } m ? (m.Groups[1].Value, word[m.Length..]) : null;

    [GeneratedRegex(@"^([A-Za-z][\w.:/\[\]]*)=")]
    private static partial Regex Pairs();

    private void Add(ModArgs args)
    {
        var form = FormOf(args);
        var (list, of) = PathIn(form, args.Need("a list in it, such as nodes"));
        var after = args.Get("after");
        var words = args.Rest().ToList();
        var first = words.Count > 0 && Pair(words[0]) is null ? words[0] : null;
        if (first is not null)
            words.RemoveAt(0);
        if (of.Kind == FieldKind.Map)
        {
            // A key and its value in one, as a map has them.
            var (key, value) = first is not null ? (first, null) : Pair(words.FirstOrDefault() ?? "") is { } pair ? pair : throw new ModEditException($"{list} is a map: say a key, {TypeWords(of.Key!)}.");
            var entry = form.AddEntry(list, key);
            if (value is not null)
                form.Set(entry, Trying(entry, () => TypedPath.Value(value, of.Element!)) ?? throw new ModEditException($"{entry} needs a value."));
            Did(entry.Text);
            return;
        }
        if (of.Kind == FieldKind.Numbers || of.Kind != FieldKind.List || of.Element is not { } element)
            throw new ModEditException(of.Kind == FieldKind.Numbers ? $"{list} is a list of numbers, which mod set gives whole." : $"{list} isn't a list: mod set changes it.");

        FieldPath at;
        if (element.Kind != FieldKind.Object)
        {
            var value = first ?? throw new ModEditException($"Say what to add to {list}: {TypeWords(element)}.");
            var read = Trying(list, () => FieldText.Read(value, element)) ?? throw new ModEditException($"Say what to add to {list}.");
            at = element.Kind == FieldKind.Link ? form.Add(list, link: (RecordId?)Id(value) is { } named ? new LinkPick(named) : null) : form.Add(list);
            if (element.Kind != FieldKind.Link)
                form.Set(at, read);
        }
        else
        {
            at = AddObject(form, list, of, element, first, words);
        }
        if (after is not null)
            at = MoveAfter(form, list, at, after, of);
        Renewed();
        Say($"Added {at}: {Words.Of(form.At(at)!.Value, element)}", matters: of.Keyed is { } keyed && words.All(w => Pair(w)?.Path != keyed.Keys[0]));
    }

    private FieldPath AddObject(RecordForm form, FieldPath list, FieldType of, FieldType element, string? first, List<string> words)
    {
        var whole = first?.TrimStart().StartsWith('{') == true ? (JsonObject)Trying(list, () => TypedPath.Value(first, element))! : null;
        var kind = whole is null ? element.KindField is null ? null : first : whole[element.KindField ?? ""]?.ToString();
        if (element.KindField is not null)
        {
            var kinds = form.KindsFor(element);
            if (kind is null || kinds.All(k => k.Value != kind))
            {
                throw new ModEditException(kind is null ? $"Say which kind to add to {list}: {string.Join(", ", kinds.Select(k => k.Value))}."
                    : element.Kinds.Any(k => k.Discriminator == kind) ? $"{kind} can't run there. mod fields {form.Record} {list} lists what can." : $"There's no {kind}.{TypedPath.Likely(kind, [.. kinds.Select(k => k.Value)])}");
            }
        }
        // What it can't be without, or what names it, is asked for before it's made.
        var asked = FormEdits.AsksFirst(element, kind);
        var linked = asked is null ? null : whole is not null ? whole[asked.Name]?.ToString() : words.Select(Pair).FirstOrDefault(p => p?.Path == asked.Name)?.Value ?? (element.KindField is null ? first : null);
        if (asked is not null && linked is null)
            throw new ModEditException($"It needs its {asked.Name}, {TypeWords(FieldType.Of(asked))}: {asked.Name}=….");
        var link = linked is null ? (RecordId?)null : Id(linked);
        if (whole is not null)
            words = [.. whole.Where(f => f.Key != element.KindField && f.Value is not null).Select(f => $"{f.Key}={(f.Value is JsonValue v && v.TryGetValue(out string? text) ? text : f.Value!.ToJsonString())}"), .. words];
        // A list keyed by a number or a name may be told which.
        var keyField = of.Keyed?.Keys[0];
        var key = keyField is null ? null : words.Select(Pair).FirstOrDefault(p => p?.Path == keyField)?.Value;
        var isLinked = link is not null && asked!.Name == keyField;
        var at = form.Add(list, kind, link is { } to ? new LinkPick(to) : null);
        if (key is not null && !isLinked && key != at.Name)
            at = form.Rename(at, key);
        // Something with a kind of its own that isn't a type, as a script's Line is, takes it as its first word.
        var choice = whole is null && first is not null && element.KindField is null && asked is null ? FieldType.PropertiesOf(element.Type).FirstOrDefault(p => FieldType.Of(p).Kind == FieldKind.Choice && FormEdits.IsRequired(element.Type, p.Name)) : null;
        if (choice is not null)
            words.Insert(0, $"{choice.Name}={first}");
        else if (whole is null && first is not null && element.KindField is null && asked is null)
            throw new ModEditException($"{first} isn't a field and its value, such as text=Hello.");
        SetAll(form, at, words.Where(w => Pair(w) is not { } pair || pair.Path != keyField && pair.Path != asked?.Name));
        return at;
    }

    private static FieldPath MoveAfter(RecordForm form, FieldPath list, FieldPath at, string after, FieldType of)
    {
        if (!form.CanMove(at))
            throw new ModEditException($"{list}'s order means nothing, or it's someone else's, which a patch can't put in order: leave --after out.");
        var elements = form.In(form.At(list)!).Select(e => e.Path.Name).ToList();
        var target = after == "first" ? -1 : elements.IndexOf(after) is >= 0 and var found ? found : throw new ModEditException($"{list} has no {after}.");
        var by = target + 1 - elements.IndexOf(at.Name);
        return by == 0 ? at : form.Move(at, by);
    }

    private void Remove(ModArgs args)
    {
        Opened();
        var id = Id(args.Need("a record's ID"));
        var typed = args.Next();
        if (id.Type == RecordTypes.Lua && id.Namespace == _mod)
            throw new ModEditException($"{id} is a file of Lua: mod lua {id.Key} --remove takes it out.");
        if (typed is null && id.Type != RecordTypes.MapObject)
        {
            if (id.Namespace != _mod)
                throw new ModEditException($"{id} isn't the mod's, so it can't be taken out. mod revert takes out what the mod changes of it.");
            if (!Session.Mod!.Contains(id) && Session.ChangeTo(id) is null)
                throw new ModEditException(Missing(id));
            var left = Catalog.ReferencesTo(id).Where(r => r.From != id).Select(r => r.From).Distinct().ToList();
            Session.Remove(id);
            Did();
            if (left.Count > 0)
                Say($"What names it still does: {string.Join(", ", left.Take(8))}{(left.Count > 8 ? $" and {left.Count - 8} more" : "")}.", matters: true);
            return;
        }
        var form = FormOver(There(id.ToString()));
        var path = typed is null ? form.Part : PathIn(form, typed).Path;
        if (form.At(path)?.Value is null)
            throw new ModEditException($"{path} isn't set, so there's nothing to take out.");
        form.Remove(path);
        Did();
    }

    private void Move(ModArgs args)
    {
        var form = FormOf(args);
        var (path, _) = PathIn(form, args.Need("an element's path, such as effects[1]"));
        if (!int.TryParse(args.Need("how many places, such as -1"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var by))
            throw new ModEditException("How many places is a whole number, such as -1.");
        if (!form.CanMove(path))
            throw new ModEditException($"{path} has no order to move in.");
        var cost = form.CostOfMoving(path);
        Did(form.Move(path, by).Text);
        if (cost is not null)
            Say(cost, matters: true);
    }

    private void Rename(ModArgs args)
    {
        Opened();
        var id = There(args.Need("a record's ID"));
        var typed = args.Need("the new name, or an element's path, such as nodes[3], and its new name");
        if (args.Next() is { } name)
        {
            var form = FormOver(id);
            if (form.WhyNot is { } why)
                throw new ModEditException(why);
            var at = PathIn(form, typed).Path is { IsRoot: false } path ? path : throw new ModEditException("It needs an element's path, such as nodes[3], before the element's new name.");
            if (id.Type == RecordTypes.Menu && at.Parent!.Text == "elements")
            {
                if (MenuEdits.WhyCantRename(form, at.Name) is { } cant)
                    throw new ModEditException(cant);
                var left = MenuEdits.Rename(form, at.Name, name);
                Did(at.Parent.Entry(name).Text);
                if (left.Count > 0)
                    Say($"The menu's Lua and ops aren't changed, and still say {at.Name} here: {string.Join("; ", left)}.", matters: true);
                return;
            }
            Did(form.Rename(at, name).Text);
            return;
        }
        var done = new RecordRename(Session, id).Do(typed);
        Did(done.Now.ToString());
        if (done.Renamed.Count > 1)
            Say($"Renamed with it: {string.Join(", ", done.Renamed.Skip(1).Select(r => $"{r.Was} is now {r.Now}"))}.");
        if (done.Facts is { Records: > 0 } or { LuaFiles: > 0 })
            Say(done.Facts.Changed);
        foreach (var left in done.Facts.LeftBehind)
            Say(left, matters: true);
    }

    private void Revert(ModArgs args)
    {
        Opened();
        var id = There(args.Need("a record's ID"));
        if (id.Namespace == _mod)
            throw new ModEditException($"{id} is the mod's own, so there's nothing for it to go back to. mod remove takes it out.");
        if (AssetCheck.ExtensionOf(id.Type) is not null)
        {
            Session.Remove(id);
            Did();
            return;
        }
        var form = FormOver(id);
        var path = args.Next() is { } typed ? form.Part.IsRoot ? typed : $"{form.Part}.{typed}" : form.Part.Text;
        if (path.Length == 0)
            Session.Remove(id);
        else
            Session.SetBack(form.Record, path);
        Did();
    }

    // ---- Lua and scripts -------------------------------------------------------------------------------------------------

    private void Lua(ModArgs args)
    {
        var mod = Opened().Mod!;
        var typed = args.Need("the file's path in lua/, such as bounty.lua");
        if (args.Has("remove"))
        {
            // One that got there some other way, by a name no op can say, goes by that.
            var there = typed.StartsWith("lua/", StringComparison.Ordinal) ? typed[4..] : typed;
            there = Has(there) ? there : LuaEdits.PathOf(typed);
            if (!Has(there))
                throw new ModEditException($"There's no lua/{there}.");
            Session.Edit($"Remove lua/{there}", m => m.SetLua(there, null));
            Did();
            return;
        }
        var path = LuaEdits.PathOf(typed);
        var source = Text(args.Next());
        if (source.Length == 0)
            throw new ModEditException("There's nothing to write: name a file, or give the Lua on standard input.");
        Session.Edit($"{(mod.Lua(path) is null ? "Add" : "Change")} lua/{path}", m => m.SetLua(path, source));
        Say($"lua/{path}, which an op calls by \"file\": \"{mod.Id}:{path}\".");

        bool Has(string file) => mod.Files.Contains($"{LuaFiles.Folder}/{file}", StringComparer.OrdinalIgnoreCase);
    }

    private void Bring(ModArgs args)
    {
        var mod = Opened().Mod!;
        var file = Path.Combine(_folder, args.Need("a file: a .png, a .glb, a .gltf, an .ogg, a .wav, an .xm, a .ttf or an .otf"));
        var types = BringIn.TypesFor(file);
        var id = args.Next() is { } typed ? Id(typed) : RecordId.Parse($"{mod.Id}:{types[0]}/{BringIn.NameFor(file, types[0])}");
        var isSomeone = id.Type is RecordTypes.Actor or RecordTypes.Entity;
        if (!types.Contains(id.Type) && !isSomeone)
            throw new ModEditException($"{Path.GetFileName(file)} can be {string.Join(" or ", types.Select(t => $"{(t[0] is 'i' ? "an" : "a")} {t}"))}, and {id} isn't one.");
        var isThere = mod.Asset(id) is not null;
        Brought brought;
        try
        {
            if (id.Type == RecordTypes.CameraMove)
            {
                BringMove(file, id, args);
                return;
            }
            brought = BringIn.Bring(Session, file, id, args.Get("animation"));
        }
        catch (WhichAnimationException e)
        {
            throw new ModEditException($"{Path.GetFileName(file)} can't be used. {e.Message}", e);
        }
        // What's to be looked at of a model in place of the game's goes by the game, so it's only known now.
        IEnumerable<string> says = isSomeone ? [.. brought.Says, .. ModNotes.Of(Session).Where(n => brought.Made.Contains(n.Record)).Select(n => n.Says)] : brought.Says;
        Say($"{(isThere || isSomeone && id.Namespace == mod.Id ? "Changed" : id.Namespace == mod.Id ? "Brought in" : isSomeone ? "Brought in a new model for" : "Replaced")} {id}.{(says.Any() ? "\n  " : "")}{string.Join("\n  ", says)}");
    }

    /// <summary>Brings a camera's move in, and has the shot it was written out of go by it, or the one that's said.</summary>
    private void BringMove(string file, RecordId id, ModArgs args)
    {
        ReadMove move;
        try
        {
            move = BringIn.Move(file, args.Get("animation"), args.Get("camera"));
        }
        catch (WhichCameraException e)
        {
            throw new ModEditException($"{Path.GetFileName(file)} can't be used. {e.Message}", e);
        }
        var isThere = Session.Mod!.Asset(id) is not null;
        // A shot that isn't here is another mod's, or has gone since.
        var shot = args.Get("shot") is { } typed ? There(typed) : move.Shot is { } its && Plugins.Contains(its) ? its : null as RecordId?;
        if (shot is { Type: not RecordTypes.Shot } other)
            throw new ModEditException($"{other} isn't a shot.");
        IReadOnlyList<string> says = [move.Says];
        if (shot is { } of)
            says = new ShotEdits(Session, of).Bring(id, move, ShotEdits.LastOf(Plugins, of));
        else
            BringIn.Bring(Session, file, id, args.Get("animation"), args.Get("camera"));
        Say($"{(isThere ? "Changed" : "Brought in")} {id}{(shot is { } by ? $", which the camera of {by} goes by" : "")}.\n  {string.Join("\n  ", says)}{(shot is null ? $"\n  For a shot's camera to go by it: mod set <shot> camera.move={id}" : "")}");
    }

    private void RunScript(ModArgs args)
    {
        Opened();
        _isOneOfMany = !args.Has("all");
        var count = 0;
        foreach (var (line, words) in ModArgs.Script(Text(args.Next())).ToList())
        {
            // Written as on a command line, or without what they all have.
            var command = new ModArgs(words is ["hbht-cli", ..] ? words.Skip(1) : words);
            try
            {
                var name = command.Need("a command");
                if (name == "mod")
                    name = command.Need("a command");
                var verb = Find(name);
                if (!verb.Edits || verb.Name is "run" or "new")
                    throw new ModEditException($"mod {verb.Name} can't be one of several: only what changes the mod can.");
                verb.Do(this, command);
                command.Done();
                count++;
            }
            catch (Exception e) when (e is ModEditException or IOException or FormatException)
            {
                throw new ModEditException($"Line {line}, {PluginCatalog.Truncate(string.Join(' ', words), 80)}\n  {e.Message}\nNothing was changed: the lines above it weren't saved either.", e);
            }
        }
        if (count == 0)
            throw new ModEditException("There's nothing to do in it.");
        _isOneOfMany = false;
        Say($"Did {(count == 1 ? "it" : $"all {count}")}.");
    }
}
