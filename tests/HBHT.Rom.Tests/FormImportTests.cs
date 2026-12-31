using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The form's model (docs/systems/editor.md#the-form) over every kind of record NA 1.0 has: it reads every field there is, what it reads put back changes nothing, and random gestures leave the
/// record what they say. <c>HBHT_FUZZ</c> sets how many rounds of those.
/// </summary>
public sealed class FormImportTests(Na10Import fixture, ITestOutputHelper output)
{
    private ModSession New() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("mm", "Mod", "1.0.0", ["aidyn"]));

    private static IEnumerable<FormField> All(RecordForm form, FormField field)
    {
        foreach (var inside in form.In(field))
        {
            yield return inside;
            if (inside.Type?.IsNest == true)
            {
                foreach (var deeper in All(form, inside))
                    yield return deeper;
            }
        }
    }

    [Fact]
    public void EveryFieldOfEveryRecordIsShown()
    {
        var session = ModSession.Browse(Path.GetDirectoryName(fixture.Data.Dir)!);
        var kinds = new HashSet<(FieldKind, bool)>();
        var count = 0;
        foreach (var id in session.Plugins.Ids)
        {
            var form = new RecordForm(session, id);
            var leaves = 0;
            foreach (var field in All(form, form.Root!))
            {
                Assert.True(field.Type is not null, $"{id} {field.Path}");
                Assert.False(field.IsMissing, $"{id} {field.Path}");
                kinds.Add((field.Type!.Kind, field.IsSet));
                // A size is only ever where a value may be.
                if (field.Type.Kind == FieldKind.Bound)
                    kinds.Add((field.Type.Element!.Kind, field.IsSet));
                count++;
                if (field.Value is not { } value)
                    continue;
                if (!field.Type.IsNest)
                    leaves++;
                // What it's typed as reads back as the same, and it has words.
                if (!field.Type.IsNest && !FieldText.Same(FieldText.Read(FieldText.Of(value, field.Type), field.Type), value))
                    Assert.Fail($"{id} {field.Path}: {value.ToJsonString()} reads back as {FieldText.Read(FieldText.Of(value, field.Type), field.Type)?.ToJsonString()}");
                Assert.NotNull(form.Words.Of(value, field.Type));
            }
            // As many as the JSON has values, but for the kinds objects say they are.
            Assert.Equal(Leaves(form.Json!, form.Type), leaves);
        }
        // Every kind of field there is, set and not, but for elements, which always are.
        Assert.Equal(Enum.GetValues<FieldKind>().ToHashSet(), kinds.Select(k => k.Item1).ToHashSet());
        output.WriteLine($"{count:N0} fields");
    }

    /// <summary>How many values a record's JSON has, counting a list of numbers, a vector and a colour as one.</summary>
    private static int Leaves(JsonNode? node, FieldType type) => (node, type.Kind) switch
    {
        (JsonObject map, FieldKind.Map) => map.Sum(f => Leaves(f.Value, type.Element!)),
        (JsonObject o, FieldKind.Object) => o.Where(f => f.Key != type.KindField).Sum(f => Leaves(f.Value, FieldType.Of(RecordSchema.Find(type.ConcreteOf(o), f.Key)!))),
        (JsonArray list, FieldKind.List) => list.Sum(e => Leaves(e, type.Element!)),
        (null, _) => 0,
        _ => 1,
    };

    /// <summary>Every field of some records of every type, the largest among them, set to the value it has: the mod says nothing for it.</summary>
    [Fact]
    public void SettingAFieldToWhatItIsChangesNothing()
    {
        var session = New();
        var random = new Random(1);
        foreach (var type in session.Plugins.Ids.GroupBy(i => i.Type))
        {
            var biggest = type.MaxBy(i => session.Plugins.GetJson(i)!.ToJsonString().Length);
            foreach (var id in type.OrderBy(_ => random.Next()).Take(6).Append(biggest))
            {
                var form = new RecordForm(session, id);
                foreach (var field in All(form, form.Root!).Where(f => f is { IsSet: true, Type.IsNest: false } && f.Name != "id").OrderBy(_ => random.Next()).Take(25).ToList())
                {
                    var change = form.Set(field.Path, FieldText.Read(FieldText.Of(field.Value, field.Type!), field.Type!));
                    Assert.True(change.Records.Count == 0, $"{id} {field.Path} = {field.Value!.ToJsonString()}");
                }
                foreach (var field in All(form, form.Root!).Where(f => !f.IsSet && f.Type?.IsNest == false).OrderBy(_ => random.Next()).Take(5).ToList())
                    Assert.Empty(form.Set(field.Path, null).Records);
            }
        }
        Assert.Empty(session.Touched);
        Assert.Null(session.Mod!.Undoable);
    }

    /// <summary>Random gestures on records of every type: each does to the JSON what it says and nothing else, is one step to undo, and is marked; and all undone, nothing's left.</summary>
    [Fact]
    public void RandomGesturesDoWhatTheySay()
    {
        var session = New();
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HBHT_FUZZ"), CultureInfo.InvariantCulture, out var n) ? n : 200;
        var (done, refused) = (new Dictionary<string, int>(), new Dictionary<string, int>());
        for (var round = 0; round < rounds; round++)
        {
            var random = new Random(round);
            var types = session.Plugins.Ids.Select(i => i.Type).Distinct().Order(StringComparer.Ordinal).ToList();
            var type = types[random.Next(types.Count)];
            var ids = session.Plugins.Ids.Where(i => i.Type == type).Order(PluginCatalogOrder).ToList();
            var form = new RecordForm(session, ids[random.Next(ids.Count)]);
            var before = form.Json!.DeepClone();
            var steps = 0;
            foreach (var _ in Enumerable.Range(0, 4))
            {
                var fields = All(form, form.Root!).Where(f => f.Name != "id" && f.Type is not null && !form.IsKey(f.Path)).ToList();
                var field = fields[random.Next(fields.Count)];
                var was = form.Json!.DeepClone();
                var what = "";
                try
                {
                    (what, var path, var expected) = Gesture(form, field, random, session);
                    if (path is null)
                        continue;
                    var now = path.In(form.Json);
                    Assert.True(expected is null || FieldText.Same(now, expected), $"round {round} {form.Record} {what} {path}: {now?.ToJsonString()} rather than {expected?.ToJsonString()}");
                    done[what] = done.GetValueOrDefault(what) + 1;
                }
                catch (ModEditException e)
                {
                    Assert.True(JsonNode.DeepEquals(was, form.Json), $"round {round} {form.Record} {what} {field.Path} was refused and changed something: {e.Message}");
                    refused[e.Message] = refused.GetValueOrDefault(e.Message) + 1;
                    continue;
                }
                if (JsonNode.DeepEquals(was, form.Json))
                    continue;
                steps++;
                Assert.True(form.Mark(FieldPath.Root) is not null || session.ChangeTo(form.Record) is null or { Fields.Count: 0 }, $"round {round} {form.Record} {what} {field.Path} has no mark");
                var rows = new FormRows(form) { ShowsAll = random.Next(2) == 0 };
                rows.OpenSome();
                rows.Reveal(field.Path);
                Assert.NotEmpty(rows.Build());
                Assert.Equal(rows.Build().Count, rows.Build().Select(r => r.Key).Distinct().Count());
            }
            for (; steps > 0; steps--)
                Assert.NotNull(session.Undo());
            Assert.True(JsonNode.DeepEquals(before, form.Json), $"round {round} {form.Record} isn't undone");
        }
        Assert.Empty(session.Touched);
        output.WriteLine(string.Join(", ", done.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value}")));
        output.WriteLine(string.Join("\n", refused.OrderByDescending(d => d.Value).Take(12).Select(d => $"{d.Value} {d.Key}")));
        Assert.True(done.Count >= 10, "some gestures were never made");
    }

    private static readonly Comparer<RecordId> PluginCatalogOrder = Comparer<RecordId>.Create((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));

    /// <summary>Makes a gesture that a field has, and says what's to be where.</summary>
    private static (string What, FieldPath? Path, JsonNode? Expected) Gesture(RecordForm form, FormField field, Random random, ModSession session)
    {
        var type = field.Type!;
        RecordId? Any(IReadOnlyList<string> targets)
        {
            var all = session.Catalog.Entries.Where(e => targets.Contains(e.Id.Type)).ToList();
            return all.Count == 0 ? null : all[random.Next(all.Count)].Id;
        }
        var parent = field.Path.Parent!;
        var holder = form.At(parent)!;
        if (holder.Type!.Kind is FieldKind.List or FieldKind.Map && random.Next(3) == 0)
        {
            var count = holder.Value is JsonArray a ? a.Count : ((JsonObject)holder.Value!).Count;
            switch (random.Next(4))
            {
                case 0:
                    form.Remove(field.Path);
                    Assert.Equal(count - 1, form.At(parent)?.Value switch { JsonArray l => l.Count, JsonObject o => o.Count, _ => 0 });
                    return ("remove", parent, null);
                case 1 when holder.Type.Kind == FieldKind.List:
                    var copy = form.Duplicate(field.Path);
                    Assert.Equal(count + 1, ((JsonArray)form.At(parent)!.Value!).Count);
                    return ("duplicate", copy, holder.Type.Keyed is null ? field.Value!.DeepClone() : null);
                case 2 when form.CanMove(field.Path):
                    var by = random.Next(2) == 0 ? 1 : -1;
                    var value = field.Value!.DeepClone();
                    return ("move", form.Move(field.Path, by), value);
                case 3 when form.Mark(field.Path) is not null:
                    form.SetBack(parent);
                    return ("set back", parent, parent.In(session.Mod!.GetJsonBeneath(form.Record))?.DeepClone());
            }
        }
        switch (type.Kind)
        {
            case FieldKind.List:
                var element = type.Element!;
                var kinds = form.KindsFor(element);
                var kind = kinds.Count == 0 ? null : kinds[random.Next(kinds.Count)].Value;
                var targets = element.Kind == FieldKind.Link ? element.Targets : FormEdits.AsksFirst(element, kind)?.Targets;
                var link = targets is null ? null : Any(targets);
                var at = form.Add(field.Path, kind, link is { } l1 ? l1 : null);
                Assert.NotNull(at.In(form.Json));
                return ("add", at, null);
            case FieldKind.Map:
                return type.Key!.Targets is { } keys && Any(keys) is { } key ? ("add entry", form.AddEntry(field.Path, key.ToString()), null) : ("add entry", form.AddEntry(field.Path, "¤"), null);
            case FieldKind.Object when !field.IsSet:
                var asks = FormEdits.AsksFirst(type)?.Targets;
                form.Make(field.Path, link: asks is null ? null : Any(asks) is { } l2 ? l2 : null);
                return ("make", field.Path, null);
            case FieldKind.Object when type.Kinds.Count > 0:
                var others = form.KindsFor(type);
                var other = others[random.Next(others.Count)].Value;
                form.SetKind(field.Path, other, FormEdits.AsksFirst(type, other)?.Targets is { } t && Any(t) is { } l3 ? l3 : null);
                Assert.Equal(other, (string?)field.Path.In(form.Json)![type.KindField!]);
                return ("set kind", field.Path, null);
            case FieldKind.Object when !field.IsRequired && holder.Type.Kind == FieldKind.Object:
                form.Set(field.Path, null);
                return ("clear object", parent, null);
            case FieldKind.Object:
                return ("", null, null);
            case FieldKind.Link when Any(form.TargetsAt(field)) is { } id:
                form.Link(field.Path, id);
                // What finds an element in a keyed list moves it.
                return field.Path.In(form.Json) is null ? ("link a key", parent.Parent, null) : ("link", field.Path, id.ToString());
            case FieldKind.Link:
                return ("", null, null);
        }
        if (!field.IsRequired && holder.Type.Kind == FieldKind.Object && random.Next(4) == 0)
        {
            form.Set(field.Path, null);
            Assert.Null(field.Path.In(form.Json));
            return ("clear", parent, null);
        }
        var text = type.Kind switch
        {
            FieldKind.Whole or FieldKind.Key => random.Next(1, 100).ToString(CultureInfo.InvariantCulture),
            FieldKind.Number => (random.Next(1, 1000) / 8.0).ToString(CultureInfo.InvariantCulture),
            FieldKind.Vector => string.Join(", ", Enumerable.Range(0, type.Count).Select(_ => random.Next(-50, 50))),
            FieldKind.Colour => "#40302010",
            FieldKind.Numbers => "3, 1, 4, 1, 5",
            FieldKind.Switch => "true",
            FieldKind.Choice or FieldKind.Flags => type.Members[random.Next(type.Members.Count)],
            _ => "Words, “quoted”\nand more",
        };
        form.Write(field.Path, text);
        // In the font's marks, but for a label, which only the editor shows.
        return ($"write {type.Kind}", field.Path, FieldText.Read(type.Kind == FieldKind.Text && field.Name != "label" ? "Words, \"quoted\"\nand more" : text, type));
    }

    /// <summary>One record in seven of each type, folded out as it's first shown, at a panel's width, a narrow page's and a wide one's: every row goes somewhere, inside the form, and none is over another.</summary>
    [Fact]
    public void EveryRowHasAPlaceOfItsOwn()
    {
        var session = New();
        var ruler = new SevenWide();
        foreach (var type in session.Catalog.Entries.Select(e => e.Id).Where(id => RecordTypes.ClassOf(id.Type) is not null && session.Plugins.GetJson(id) is not null).GroupBy(id => id.Type))
        {
            foreach (var id in type.Where((_, i) => i % 7 == 0).Take(60))
            {
                var made = new FormRows(new RecordForm(session, id));
                made.OpenSome();
                var rows = made.Build();
                foreach (var width in new[] { 240f, 520f, 1960f })
                {
                    var spots = new FormFlow(rows, width, ruler).Spots;
                    for (var i = 0; i < spots.Count; i++)
                    {
                        var (at, body) = (spots[i].Place, spots[i].Body);
                        Assert.True(at is { X: >= 0, Y: >= 0, Height: > 0 } && at.Right <= width + 0.5f && body.Right <= at.Width + 0.5f, $"{id} {rows[i].Key} at {width}: {spots[i]}");
                        // What's in reading order goes along a line and then down, so only its neighbours could be under it.
                        for (var j = i + 1; j < spots.Count && spots[j].Line <= spots[i].Line + 1; j++)
                        {
                            var other = spots[j].Place;
                            Assert.False(at.X < other.Right - 0.5f && other.X < at.Right - 0.5f && at.Y < other.Bottom - 0.5f && other.Y < at.Bottom - 0.5f, $"{id} at {width}: {rows[i].Key} is over {rows[j].Key}");
                        }
                    }
                }
            }
        }
    }

    /// <summary>A font whose every character is as wide as the next.</summary>
    private sealed class SevenWide : IFormRuler
    {
        public float WidthOf(string text, FormText kind) => text.Length * 7;

        public float HeightOf(string text, float width, FormText kind) => 18 * text.Split('\n').Sum(l => 1 + (int)(l.Length * 7 / width));

        public string? TypedIn(FormField field) => null;

        public FormSpot? Held(FormRow row) => null;

        public float PanelHeight(string name, float width) => 100;

        public bool HasFix(FormRow note) => false;
    }

    /// <summary>How long the biggest records take, for the docs: it fails only where it's far from what a form needs.</summary>
    [Fact]
    public void TheBiggestRecordsAreQuick()
    {
        var session = New();
        foreach (var id in new[] { "aidyn:chunk/0/I08", "aidyn:combat/0", session.Plugins.All<ScriptRecord>("script").MaxBy(s => s.Nodes.Count)!.Id.ToString() }.Select(RecordId.Parse))
        {
            var rows = new FormRows(new RecordForm(session, id));
            var clock = Stopwatch.StartNew();
            rows.OpenSome();
            var count = rows.Build().Count;
            var first = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            rows.Search = "flag";
            var found = rows.Build().Count;
            output.WriteLine($"{id}: {count} rows in {first:F1} ms, {found} found in {clock.Elapsed.TotalMilliseconds:F1} ms");
            Assert.True(clock.Elapsed.TotalMilliseconds < 2000);
        }
    }
}
