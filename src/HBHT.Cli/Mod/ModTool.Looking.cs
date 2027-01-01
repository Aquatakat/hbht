using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Music;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

// Finding and showing.
internal sealed partial class ModTool
{
    // As many lines of JSON as a record is shown whole in, and lines of a list told in words.
    private const int ShownWhole = 120, ShownLines = 150;

    // ---- Finding ---------------------------------------------------------------------------------------------------------

    private void FindRecords(ModArgs args)
    {
        var (types, most, texts) = (TypesOf(args), args.Number("most", 20), args.Has("text"));
        var words = string.Join(' ', args.Rest());
        if (words.Length == 0 && types.Count == 0)
            throw new ModEditException("It needs words to look for, or a --type.");
        var found = 0;
        if (!texts)
        {
            var choices = new LinkSearch(Catalog, types.Count > 0 ? types : [.. Catalog.Types]).Find(words, most, out found);
            foreach (var choice in choices)
                Row(choice.Id, NameOf(choice.Id) is var called && called.StartsWith(choice.Name, StringComparison.Ordinal) ? called : choice.Name, choice.Detail.Replace(choice.Id.ToString(), "", StringComparison.Ordinal).TrimEnd(' ', '·'));
            More(found, choices.Count, "name more words, or a --type");
        }
        if (found > 0)
            return;
        // What nothing's called may be what someone says.
        var said = Texts(types, words.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        if (said.Count > 0 && !texts && !_json)
            _out.WriteLine("Nothing is called that, but it's in these:");
        // A line for each record, unless a program wants all it has.
        var by = said.GroupBy(t => _json ? (t.Id, t.Path) : (t.Id, "")).ToList();
        foreach (var record in by.Take(most))
        {
            var (id, path, text) = record.First();
            Row(id, NameOf(id), $"{path}: “{Around(text, words)}”{(record.Count() > 1 ? $" and {record.Count() - 1} more" : "")}", path, text);
        }
        More(by.Count, Math.Min(most, by.Count), "name more words, or a --type");
        if (said.Count == 0 && !_json)
            _out.WriteLine("Nothing has that.");
    }

    private List<string> TypesOf(ModArgs args)
    {
        var types = args.Many("type").Select(t => t.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant()).ToList();
        foreach (var type in types.Where(t => RecordTypes.TryInfo(t) is null))
            throw new ModEditException($"There's no type {type}.{TypedPath.Likely(type, [.. RecordTypes.Names])}");
        return types;
    }

    private void Row(RecordId id, string name, string detail, string? path = null, string? text = null)
    {
        if (_json)
        {
            var row = new JsonObject { ["id"] = id.ToString(), ["name"] = name };
            if (path is null)
                row["detail"] = detail;
            else
                (row["path"], row["text"]) = (path, text);
            Json([row]);
            return;
        }
        _out.WriteLine($"{id,-30}  {name}{(detail.Length == 0 ? "" : $"  ({PluginCatalog.Truncate(detail, 140)})")}");
    }

    private void More(int found, int shown, string how)
    {
        if (found > shown && !_json)
            _out.WriteLine($"… and {found - shown:N0} more: {how}, or --most.");
    }

    /// <summary>Every text in the records that has all the words, with its path.</summary>
    private IEnumerable<(RecordId Id, string Path, string Text)> Texts(List<string> types, string[] words)
    {
        foreach (var id in Plugins.Ids.Where(id => types.Count == 0 || types.Contains(id.Type)).OrderBy(id => id, PluginCatalog.InOrder))
        {
            if (RecordTypes.ClassOf(id.Type) is { } type && Plugins.GetJson(id) is { } record)
            {
                foreach (var (path, text) in In(record, FieldType.Of(type), FieldPath.Root))
                {
                    if (words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
                        yield return (id, path.Text, text.Replace('\n', ' '));
                }
            }
        }

        static IEnumerable<(FieldPath, string)> In(JsonNode? node, FieldType? type, FieldPath path) => (node, type?.Kind) switch
        {
            // What kind it is counts too, so that the conversations that open a shop are found by shop.open.
            (JsonObject o, FieldKind.Object) => o.SelectMany(f => f.Key == type!.KindField ? [(path.Field(f.Key), f.Value!.ToString())] : In(f.Value, RecordSchema.Find(type.ConcreteOf(o), f.Key) is { } p ? FieldType.Of(p) : null, path.Field(f.Key))),
            (JsonObject o, FieldKind.Map) => o.SelectMany(f => In(f.Value, type!.Element, path.Entry(f.Key))),
            (JsonArray a, FieldKind.List) => a.SelectMany((e, i) => In(e, type!.Element, type.Keyed is { } keyed && keyed.KeyOf(e) is { } key ? path.Element(key, keyed) : path.Item(i))),
            (JsonValue v, FieldKind.Text) when type!.Words is null && v.TryGetValue(out string? text) => [(path, text)],
            _ => [],
        };
    }

    /// <summary>A text cut to what's around the first of some words.</summary>
    private static string Around(string text, string words)
    {
        const int Before = 40, Longest = 120;
        var at = text.IndexOf(words.Split(' ')[0], StringComparison.OrdinalIgnoreCase);
        return text.Length <= Longest ? text : PluginCatalog.Truncate(at > Before ? "…" + text[(at - Before)..] : text, Longest);
    }

    // ---- What names what -------------------------------------------------------------------------------------------------

    /// <summary>Writes one of the game's models out for its author to animate.</summary>
    private void Model(ModArgs args)
    {
        var id = Id(args.Need("whose model it is: an actor, an entity or a scene, or a shot"));
        var typed = args.Need("the file to write, a .glb");
        var file = Path.Combine(_folder, typed.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ? typed : typed + ".glb");
        if (Catalog.Find(id) is null)
            throw new ModEditException(Missing(id));
        if (id.Type == RecordTypes.Shot)
        {
            if (BringIn.WhyNotThere(file, _plugins) is { } why)
                throw new ModEditException(why);
            ShotOutTo(file, id, args);
            return;
        }
        File.WriteAllBytes(file, AnimatedModel.Write(Catalog.Plugins, id, r => RecordNames.Of(Catalog, r)));
        _out.WriteLine($"{file} has {AnimatedModel.SceneOf(Catalog.Plugins, id)}, its parts and its animations. Animate it, and bring in what you export. It's the game's own model, so don't put it in a mod.");
    }

    /// <summary>Writes one of the game's sequences out as a module, for a tracker.</summary>
    private void Song(ModArgs args)
    {
        var id = There(args.Need("which music or sound it is: a sequence"));
        if (id.Type != RecordTypes.Sequence)
            throw new ModEditException($"{id} isn't a sequence, which is what music and sounds are.");
        var typed = args.Need("the file to write, an .xm");
        var file = Path.Combine(_folder, typed.EndsWith(".xm", StringComparison.OrdinalIgnoreCase) ? typed : typed + ".xm");
        if (BringIn.WhyNotThere(file, _plugins, "samples") is { } why)
            throw new ModEditException(why);
        WrittenModule song;
        try
        {
            song = ModuleSong.Write(Plugins, id, id.Key);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException(e.Message, e);
        }
        File.WriteAllBytes(file, song.File.Write());
        _out.WriteLine($"{file} has {id}: {song.File.Channels} tracks, {song.File.Patterns.Count} patterns and {song.File.Instruments.Count} instruments. Change it in a tracker, and bring it back in. It has the game's own samples, so don't put it in a mod.");
        foreach (var says in song.Says)
            _out.WriteLine($"  {says}");
    }

    /// <summary>A composed shot, with its place, its cast and its camera, for the camera to be moved in Blender.</summary>
    private void ShotOutTo(string file, RecordId id, ModArgs args)
    {
        var shot = Plugins.TryGet<ShotRecord>(id) ?? throw new ModEditException($"{id} can't be read: mod check says what's wrong with it.");
        // As long as the longest that plays it, or as its keys and what its people do take where none does yet.
        var last = ShotEdits.LastOf(Plugins, id) ?? ShotEdits.LastOfKeys(Plugins, shot);
        var play = new ShotPlay(Plugins, new ShotStage(Plugins, GameFor(args).Save(), shot), shot);
        File.WriteAllBytes(file, ShotOut.Write(Plugins, play, last, key => ShotCast.NameOf(Catalog, shot.Cast, key)));
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{file} has the place of {id}, its cast as they go through it, and its camera, {ShotModel.Camera}, for {last} ticks: at 60 frames a second, a frame is a tick. Set Blender's frame rate to 60 first. Move the camera there, export it with Cameras on, and bring in what you export. It's the game's own place and people, so don't put it in a mod."));
        foreach (var gone in play.Cast.Where(a => !a.IsThere))
            _out.WriteLine($"  {gone.Key} isn't in it, as nobody has their place in the party: --join says who has.");
    }

    private void Links(ModArgs args)
    {
        var id = There(args.Need("a record's ID"));
        var (types, most) = (TypesOf(args), args.Number("most", 20));
        if (id.Type == RecordTypes.Flag && !_json && types.Count == 0)
        {
            _out.WriteLine(new FlagReport(Catalog, QuestIndex.Build(Plugins)).Describe(id).TrimEnd());
            return;
        }
        var from = Catalog.ReferencesTo(id).Where(r => types.Count == 0 || types.Contains(r.From.Type)).GroupBy(r => r.From).OrderBy(g => g.Key, PluginCatalog.InOrder).ToList();
        var to = types.Count > 0 && !_json ? [] : Named(id).Where(n => types.Count == 0 || types.Contains(n.To.Type)).GroupBy(n => n.To).OrderBy(g => g.Key, PluginCatalog.InOrder).ToList();
        if (_json)
        {
            Json(from.SelectMany(g => g.Select(r => (JsonNode)new JsonObject { ["from"] = g.Key.ToString(), ["path"] = Keyed(g.Key, r.Path), ["name"] = NameOf(g.Key) })));
            Json(to.SelectMany(g => g.Select(n => (JsonNode)new JsonObject { ["to"] = g.Key.ToString(), ["path"] = n.Path, ["name"] = NameOf(g.Key) })));
            return;
        }
        _out.WriteLine(from.Count == 0 ? $"Nothing names {NameOf(id)}{(types.Count == 0 ? "" : $" that's {FieldWords.Either(types)}")}." : $"{NameOf(id)} is named by {from.Count:N0}:");
        foreach (var by in from.Take(most))
            _out.WriteLine($"  {by.Key,-30}  {NameOf(by.Key)}  at {string.Join(", ", by.Take(3).Select(r => Keyed(by.Key, r.Path)))}{(by.Count() > 3 ? $" and {by.Count() - 3} more places" : "")}");
        More(from.Count, Math.Min(most, from.Count), "name a --type");
        if (MenuImages.Of(id) is { } drawn)
            _out.WriteLine($"The game's own code draws it by its ID: {drawn}.");
        if (to.Count == 0)
            return;
        _out.WriteLine($"It names {to.Count:N0}:");
        foreach (var named in to.Take(most))
            _out.WriteLine($"  {named.Key,-30}  {NameOf(named.Key)}  at {string.Join(", ", named.Take(3).Select(n => n.Path))}{(named.Count() > 3 ? $" and {named.Count() - 3} more places" : "")}{(RecordNames.IsThere(Catalog, named.Key) ? "" : "  (there's none)")}");
        More(to.Count, Math.Min(most, to.Count), "name a --type");
    }

    /// <summary>What a record names, with where.</summary>
    private IEnumerable<(RecordId To, string Path)> Named(RecordId id)
    {
        // An asset names nothing.
        return RecordTypes.ClassOf(id.Type) is null && id.Type != RecordTypes.MapObject || new RecordForm(Session, id) is not { Root: { } root } form ? [] : In(root);

        IEnumerable<(RecordId, string)> In(FormField field)
        {
            foreach (var to in RecordForm.LinksIn(field))
                yield return (to, field.Path.Text);
            foreach (var inner in field.Value is null ? [] : form.In(field))
            {
                if (field.Type!.Kind == FieldKind.Map && field.Type.Key!.Kind == FieldKind.Link && RecordId.TryParse(inner.Name, out var key))
                    yield return (key, inner.Path.Text);
                foreach (var named in In(inner))
                    yield return named;
            }
        }
    }

    /// <summary>A path by places, as the catalog has one, by its elements' keys, as everything here takes one.</summary>
    private string Keyed(RecordId id, string path)
    {
        var (node, type, keyed) = ((JsonNode?)Plugins.GetJson(id), RecordTypes.ClassOf(id.Type) is { } c ? FieldType.Of(c) : null, "");
        foreach (Match step in Steps().Matches(path))
        {
            var name = step.Value.Trim('.', '[', ']');
            if (step.Value[0] == '[' && node is JsonArray list && int.TryParse(name, CultureInfo.InvariantCulture, out var at) && at < list.Count)
            {
                keyed += $"[{type?.Keyed?.KeyOf(list[at]) ?? name}]";
                (node, type) = (list[at], type?.Element);
            }
            else if (node is JsonObject o)
            {
                keyed += keyed.Length == 0 ? name : "." + name;
                type = type is null ? null : type.Kind == FieldKind.Map ? type.Element : RecordSchema.Find(type.ConcreteOf(o), name) is { } property ? FieldType.Of(property) : null;
                node = o[name];
            }
        }
        return keyed;
    }

    [GeneratedRegex(@"\[\d+\]|\.?[^.\[\]]+")]
    private static partial Regex Steps();

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    private void Show(ModArgs args)
    {
        var id = There(args.Need("a record's ID"));
        var (typed, all, plain, find) = (args.Next(), args.Has("all"), args.Has("plain") || _json, args.Get("find"));
        if (Who.Is(id))
        {
            _out.WriteLine($"{id} is a place in the party, which a script names someone by, and no record. {Who.Means(id)}");
            return;
        }
        if (Grips.Is(id))
        {
            _out.WriteLine($"{id} is a way of holding something that the game has itself, and no record. {Grips.Means(id)}");
            return;
        }
        if (Expressions.Is(id))
        {
            _out.WriteLine($"{id} is one of the expressions there always are, and no record. {Expressions.Means(id)}");
            return;
        }
        if (RecordTypes.ClassOf(id.Type) is null && id.Type != RecordTypes.MapObject)
        {
            _out.WriteLine($"{id} is an asset, a file and not a record: {string.Join(", ", Catalog.Find(id)?.Assets.Select(a => a.Path) ?? [])}. {Catalog.Find(id)?.Summary}");
            return;
        }
        var form = new RecordForm(Session, id);
        var field = At(form, typed);
        if (field.Value is null)
        {
            _out.WriteLine($"{field.Path} isn't set{(field.Default is { } normal ? $", so it's {normal.ToJsonString()}" : "")}.");
            return;
        }
        var text = typed is null ? JsonLayout.Lines(field.Value, ModProject.DefaultStyle, "") : JsonLayout.Fit(field.Value, ModProject.DefaultStyle, "", 0);
        var lines = text.Split('\n');
        if (find is null && (all || _json || lines.Length <= ShownWhole))
        {
            foreach (var line in lines)
                _out.WriteLine(plain ? line : line + Beside(line, id));
            return;
        }
        if (field.Type is { IsNest: true, Kind: not FieldKind.Object })
        {
            Elements(form, field, find, all ? int.MaxValue : ShownLines);
            return;
        }
        // The record in words, with what's short of it as it is.
        foreach (var inner in form.In(field).Where(f => f.Value is not null && (find is null || f.Type?.IsNest == true)))
        {
            var said = JsonLayout.Fit(inner.Value!, ModProject.DefaultStyle, "", inner.Name.Length + 2).Split('\n');
            if (find is null && said.Length <= 8)
            {
                foreach (var (line, i) in said.Select((l, i) => (l, i)))
                    _out.WriteLine($"{(i == 0 ? $"{inner.Name}: " : "")}{line}{(plain ? "" : Beside(line, id))}");
                continue;
            }
            _out.WriteLine($"{inner.Name}{(inner.Value is JsonArray list ? $", {list.Count:N0} of them" : "")}:");
            if (inner.Type is { Kind: FieldKind.List or FieldKind.Map })
                Elements(form, inner, find, ShownLines);
            else
                _out.WriteLine($"  {Words.Of(inner.Value, inner.Type!)}");
        }
        if (find is null)
            _out.WriteLine($"(It's long, so it's told in words. mod show {id} {(typed is null ? "" : typed + (field.Type?.Kind == FieldKind.Object ? "." : ""))}<path> shows a part of it, and --all all.)");
    }

    /// <summary>A list's elements or a map's values, a line each in words.</summary>
    private void Elements(RecordForm form, FormField list, string? find, int most)
    {
        var words = find?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var said = form.In(list).Select(e => $"  [{e.Path.Name}] {Words.Of(e.Value, e.Type!)}{(e.Value is JsonObject o && o["links"] is JsonArray { Count: > 0 } links ? $" → {string.Join(", ", links.Select(l => l!.ToString()))}" : "")}")
            .Where(l => words.All(w => l.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var line in said.Take(most))
            _out.WriteLine(line);
        More(said.Count, Math.Min(most, said.Count), "--find <words> picks some, --all has all");
        if (said.Count == 0)
            _out.WriteLine(find is null ? "  nothing" : $"  nothing with {find}");
    }

    /// <summary>What a line of JSON names that its IDs don't say, as a comment.</summary>
    private string Beside(string line, RecordId not)
    {
        var names = Ids().Matches(line).Select(m => RecordId.TryParse(m.Groups[1].Value, out var id) && id != not
            ? (RecordNames.IsThere(Catalog, id) ? RecordNames.Given(Catalog, id) : $"there's no {id}") : null).OfType<string>().Where(n => !line.Contains($"\"{n}\"", StringComparison.Ordinal)).Distinct().ToList();
        return names.Count == 0 ? "" : $"  // {string.Join("; ", names.Take(6))}{(names.Count > 6 ? "; …" : "")}";
    }

    [GeneratedRegex("\"([a-z0-9_]+:[a-z]+/[^\"]+)\"")]
    private static partial Regex Ids();

    /// <summary>A part of what a form is over, by its path as typed.</summary>
    private static FormField At(RecordForm form, string? typed)
    {
        if (typed is null)
            return form.Root!;
        var path = PathIn(form, typed).Path;
        return form.At(path) ?? throw new ModEditException($"There's nothing at {path}.");
    }

    /// <summary>A path typed within what a form is over, which for a map object is the object.</summary>
    private static (FieldPath Path, FieldType Type) PathIn(RecordForm form, string typed) =>
        TypedPath.Read(form.Part.IsRoot ? typed : $"{form.Part}.{typed}", form.Json, form.Type);

    // ---- What may go there -----------------------------------------------------------------------------------------------

    private void Fields(ModArgs args)
    {
        var (what, words, whole) = (args.Need("a record type, such as item, or a record's ID"), args.Rest().ToList(), args.Has("long"));
        RecordForm? form = null;
        FieldType type;
        JsonNode? set = null;
        if (what.Contains(':', StringComparison.Ordinal))
        {
            form = FormOver(There(what));
            (type, set) = (form.Root!.Type!, form.Root.Value);
        }
        else
        {
            what = what.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
            // An object is asked for as a type, as its ID is one.
            if (what == RecordTypes.MapObject)
            {
                what = RecordTypes.Chunk;
                words.Insert(0, "objects");
            }
            var info = RecordTypes.TryInfo(what) ?? throw new ModEditException($"There's no type {what}.{TypedPath.Likely(what, [.. RecordTypes.Names])}");
            type = FieldType.Of(info.Class ?? throw new ModEditException(what == RecordTypes.Lua ? "A file of Lua has no fields: mod help lua says what goes in one." : $"{MapEdits.Capital(FieldWords.A(what))} is an asset, a file with no fields."));
        }
        // Each word goes on from where the last got to: a path, or which of the kinds there.
        var (list, concrete, kind) = (type, type.ConcreteOf(set), (string?)null);
        foreach (var word in words)
        {
            if (type.Kinds.FirstOrDefault(k => k.Discriminator == word) is { Type: { } one })
            {
                (concrete, kind, set) = (one, word, set is JsonObject o && type.KindField is { } f && o[f]?.ToString() == word ? set : null);
                continue;
            }
            if (type.Kinds.Count > 0 && concrete == type.Type)
                throw new ModEditException($"There's no {word} there.{TypedPath.Likely(word, [.. KindsFor(type, form).Select(k => k.Value)])}");
            var (path, at) = TypedPath.Read(word, set as JsonObject, FieldType.Of(concrete));
            (set, type, list, kind) = (path.In(set), at, at, null);
            while (type.Kind is FieldKind.List or FieldKind.Map && type.Element is { } element)
                type = element;
            concrete = type.ConcreteOf(set);
        }
        if (type.Kind != FieldKind.Object)
        {
            _out.WriteLine(TypeWords(list) + (set is null ? "" : $", now {Words.Of(set, list)}"));
            return;
        }
        if (type.Kinds.Count > 0 && concrete == type.Type)
        {
            var kinds = KindsFor(type, form);
            _out.WriteLine($"{(list != type ? "Each is" : "It's")} one of {kinds.Count} kinds, which its \"{type.KindField}\" says:");
            foreach (var one in kinds)
                _out.WriteLine($"  {one.Value,-24}  {(whole ? one.Description : FieldWords.First(one.Description))}");
            _out.WriteLine($"mod fields {string.Join(' ', words.Prepend(what))} <kind> has one's fields.");
            return;
        }
        if (FieldWords.Plain(RecordSchema.Description(concrete)) is { } about)
            _out.WriteLine(whole ? about : FieldWords.First(about));
        if (type.KindField is { } kindField)
            _out.WriteLine($"  {kindField,-18}  {kind ?? (set as JsonObject)?[kindField]?.ToString()}");
        foreach (var property in FieldType.PropertiesOf(concrete))
        {
            var fact = FormEdits.FactOf(concrete, property.Name)!;
            var value = (set as JsonObject)?[property.Name];
            _out.WriteLine($"  {property.Name,-18}  {TypeWords(fact.Type)}{(fact.IsRequired ? ", needed" : fact.Default is { } normal ? $", else {normal.ToJsonString()}" : "")}"
                + $"{(value is null ? "" : $", now {PluginCatalog.Truncate(fact.Type.IsNest ? Words.Of(value, fact.Type) : FieldText.Of(value, fact.Type), 80)}")}."
                + $"{((whole ? fact.Description : FieldWords.First(fact.Description)) is { Length: > 0 } says ? " " + says : "")}");
        }
    }

    private IReadOnlyList<Word> KindsFor(FieldType type, RecordForm? form) => form?.KindsFor(type)
        ?? [.. KindsOf(type).Select(k => new Word(k.Discriminator, "", FieldWords.Plain(RecordSchema.Description(k.Type))))];

    /// <summary>The kinds there can be: of ops, those that can run there.</summary>
    private static IEnumerable<(string Discriminator, Type Type)> KindsOf(FieldType type)
    {
        var allowed = type.Type == typeof(ScriptOp) ? OpWords.Allowed(type.Place).ToHashSet() : null;
        return type.Kinds.Where(k => allowed?.Contains(k.Discriminator) != false);
    }

    /// <summary>What may go in a field, in a few words.</summary>
    private static string TypeWords(FieldType type) => type.Kind switch
    {
        FieldKind.Whole => type.Range is (var least, var most) && most < int.MaxValue ? $"a whole number, {least:0} to {most:0}" : "a whole number",
        FieldKind.Number => "a number",
        FieldKind.Text => type.Words is { } words ? $"one of {string.Join(", ", Vocabulary.Of(words).Select(w => w.Value))}" : "text",
        FieldKind.Switch => "true or false",
        FieldKind.Choice => $"one of {string.Join(", ", type.Members)}",
        FieldKind.Flags => $"any of {string.Join(", ", type.Members)}, with commas between",
        FieldKind.Link => type.Targets is { } targets ? $"the ID of {FieldWords.Either(targets)}" : "a record's ID",
        FieldKind.Id => "the record's own ID",
        FieldKind.Key => $"the number or name of one of its {type.KeyOf}",
        FieldKind.Vector => type.Count == 2 ? "two numbers, such as [0.5, 1]" : "three numbers, [x, y, z]",
        FieldKind.Colour => "a colour, [red, green, blue, how solid] from 0 to 255",
        FieldKind.Size => "a whole number of pixels, a share such as \"50%\", \"content\" or \"fill\"",
        FieldKind.Told => "words, a picture's ID, a number, or true or false",
        FieldKind.Bound when MenuValueConverter.HasBetween(type.Element!.Type) => $"{TypeWords(type.Element!)}, or {{ \"bind\": a number it goes by, or one of a few names, \"stops\": [[at which, what it is there], ...] }}"
            + (MenuValueConverter.HasEach(type.Element.Type) ? ", or { \"bind\": a number it goes by, \"from\": what it is at 0, \"each\": how much more for each one }" : ""),
        FieldKind.Bound when MenuValueConverter.HasStops(type.Element!.Type) => $"{TypeWords(type.Element!)}, or {{ \"bind\": one of a few names or a flag that it goes by, \"stops\": [[at which, what it is then], ...] }}"
            + (type.Targets?.Contains(RecordTypes.Image) == true ? ", or { \"bind\": what it comes from, \"otherwise\": what it is while there's none }" : ""),
        FieldKind.Bound when type.Element!.Kind == FieldKind.Switch => $"{TypeWords(type.Element!)}, or {{ \"bind\": a flag it goes by }}",
        FieldKind.Bound => $"{TypeWords(type.Element!)}, or {{ \"bind\": what it comes from, \"otherwise\": what it is while there's none }}",
        FieldKind.Names => "a name or a number, or a list of them",
        FieldKind.Numbers => $"a list: each {TypeWords(type.Element!)}",
        FieldKind.List => type.Element!.Kind == FieldKind.Object ? $"a list of {(type.Element.Kinds.Count > 0 ? $"{KindsOf(type.Element).Count()} kinds of object" : "objects")}" : $"a list: each {TypeWords(type.Element)}",
        FieldKind.Map => $"a map, by {TypeWords(type.Key!)}: each {TypeWords(type.Element!)}",
        _ => type.Kinds.Count > 0 ? $"an object of one of {KindsOf(type).Count()} kinds" : "an object",
    };

    // ---- What the mod says -----------------------------------------------------------------------------------------------

    private void Changes(ModArgs args)
    {
        var session = Opened();
        var changes = args.Next() is { } text ? [session.ChangeTo(Id(text)) ?? throw new ModEditException($"The mod says nothing of {text}.")] : session.Changes;
        if (_json)
        {
            Json(changes.SelectMany(c => c.Fields.Select(f => (JsonNode)new JsonObject
            {
                ["record"] = c.Id.ToString(), ["kind"] = f.Kind.ToString(), ["path"] = f.Path, ["beneath"] = f.Beneath?.DeepClone(), ["now"] = f.Now?.DeepClone(),
            })));
            return;
        }
        if (changes.Count == 0)
            _out.WriteLine("The mod says nothing yet.");
        // One record is asked for to see all of it.
        var whole = changes.Count == 1;
        foreach (var change in changes)
        {
            var files = string.Join(", ", session.Mod!.FilesOf(change.Id));
            _out.WriteLine($"{(change.Kind == ChangeKind.Added ? "+" : "~")} {change.Id}  {NameOf(change.Id)}  ({files})");
            if (change.Kind == ChangeKind.Added && !whole)
                continue;
            foreach (var field in change.Fields)
            {
                var (was, now) = (Words.Of(field.Beneath, change.Id.Type, field.Path), Words.Of(field.Now, change.Id.Type, field.Path));
                _out.WriteLine(field.Kind switch
                {
                    ChangeKind.Added => $"    + {field.Path}: {now}",
                    ChangeKind.Removed => $"    - {field.Path}: {was}",
                    _ => $"    ~ {field.Path}: {was} → {now}",
                });
            }
        }
    }

    private void List()
    {
        var mods = ModSession.ModsIn(_plugins);
        _out.WriteLine(mods.Count == 0 ? $"There are no mods in {_plugins} yet." : $"In {_plugins}:");
        foreach (var mod in mods)
            _out.WriteLine($"  {mod.Id}  {mod.Name}, {mod.Version}{(mod.Dependencies?.Where(d => d != RecordId.BaseNamespace).ToList() is { Count: > 0 } needs ? $", needs {string.Join(", ", needs)}" : "")}");
    }
}
