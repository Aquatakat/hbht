using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The session (docs/systems/editor.md#the-session) over NA 1.0: what an edit's own check finds is what a whole one does, in the places where one of
/// the base game's records hangs on another, and over random edits to records of every type. <c>HBHT_FUZZ</c> sets how many rounds of those.
/// </summary>
public sealed class ModSessionImportTests(Na10Import fixture)
{
    private static RecordId Id(string id) => RecordId.Parse(id);

    /// <summary>A session with a new mod over the import, in the folder that's in, where nothing is written as it's never saved.</summary>
    private ModSession New() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("mm", "Mod", "1.0.0", ["aidyn"]));

    private static void Holds(ModSession session)
    {
        SessionProof.Same(session.Plugins.Validate(), session.Check);
        SessionProof.Same(PluginCatalog.Build(session.Plugins), session.Catalog);
    }

    [Fact]
    public async Task AnEditFindsWhatItBreaksElsewhere()
    {
        var session = New();
        Assert.False(session.Check.IsClean);
        Assert.True(await session.CatchUpAsync());
        Assert.True(session.Check.IsClean);

        // A map object taken out of a chunk that others name, a season the weather has no chances for, a date the calendar then lacks, a leader with no
        // sheet, a stat that gives no turns, and the arenas with no spawns. Each is undone, and all is well again.
        var linked = fixture.Data.Objects.First(o => o.Value is TeleporterObject { Arrival: { } to } && ChunkRecord.ChunkOf(to) != ChunkRecord.ChunkOf(o.Key)).Value;
        var arrival = ((TeleporterObject)linked).Arrival!.Value;
        var leader = fixture.Data.Set.Singleton<NewGameRecord>().Leader;
        var turns = fixture.Data.Set.Singleton<CombatRecord>().Round.TurnsBy;
        foreach (var (what, id, change) in new (string, RecordId, Action<JsonObject>)[]
        {
            ("object", ChunkRecord.ChunkOf(arrival), c => ((JsonArray)c["objects"]!).Remove(((JsonArray)c["objects"]!).First(o => o!["index"]!.ToJsonString() == ChunkRecord.KeyOf(arrival)))),
            ("seasons", Id("aidyn:calendar/0"), c => ((JsonArray)c["seasons"]!).RemoveAt(0)),
            ("weeks", Id("aidyn:calendar/0"), c => c["weeksPerSeason"] = 2),
            ("leader", leader, e => e.Remove("sheet")),
            ("turns", turns, s => s.Remove("turns")),
            ("spawns", Id("aidyn:combat/0"), c => c["spawns"]!["sets"] = new JsonArray(c["spawns"]!["sets"]![0]!.DeepClone())),
        })
        {
            session.Edit(what, m => m.Change(id, change));
            Assert.Contains(session.Check.Report.Problems, p => what == "spawns" || p.Record != id || what is "seasons");
            await session.CatchUpAsync();
            Holds(session);
            session.Undo();
            await session.CatchUpAsync();
            Assert.True(session.Check.IsClean, what);
        }
        Holds(session);
    }

    [Fact]
    public async Task RandomEditsAreCheckedAsAWholeCheckWould()
    {
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HBHT_FUZZ"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 12;
        var session = New();
        await session.CatchUpAsync();
        var random = new Random(1);
        var types = RecordTypes.Registry.Where(t => t.Class is not null && fixture.Data.Set.IdsOf(t.Name).Count > 0).ToList();
        for (var round = 0; round < rounds; round++)
        {
            var said = new List<RecordId>();
            for (var edit = 0; edit < 4; edit++)
            {
                var ids = fixture.Data.Set.IdsOf(types[(round * 4 + edit) % types.Count].Name);
                var id = ids[random.Next(ids.Count)];
                said.Add(id);
                session.Edit("edit", m => m.Change(id, r => Break(r, random)));
                if (random.Next(5) == 0)
                    session.Undo();
                // What's said before all of it is checked is true as far as it goes.
                if (random.Next(2) == 0)
                    await session.CatchUpAsync();
            }
            try
            {
                Holds(session);
                await session.CatchUpAsync();
                Assert.True(session.Check.IsWhole);
                Holds(session);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"Round {round}, after {string.Join(", ", said)}", e);
            }
            // The game goes on over whatever's been done to it, or says why not.
            if (session.Check.IsClean)
                GameState.NewGame(session.Plugins);
        }
    }

    /// <summary>Changes, takes out or swaps the value of a field at any depth.</summary>
    private void Break(JsonObject o, Random random)
    {
        for (var depth = 0; ; depth++)
        {
            var fields = o.Select(f => f.Key).Where(f => f is not ("id" or "index" or "type" or "op")).ToList();
            if (fields.Count == 0)
                return;
            var field = fields[random.Next(fields.Count)];
            var value = o[field];
            if (value is JsonArray { Count: > 0 } list && list.OfType<JsonObject>().ToList() is { Count: > 0 } elements && random.Next(5) > 0)
                value = elements[random.Next(elements.Count)];
            if (value is JsonObject { Count: > 0 } inner && depth < 4 && random.Next(5) > 0)
            {
                o = inner;
                continue;
            }
            if (random.Next(4) == 0)
                o.Remove(field);
            else if (o[field] is JsonValue v && v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id))
                o[field] = fixture.Data.Set.IdsOf(RecordTypes.Info(id.Type).Class is null ? RecordTypes.Flag : id.Type) is { Count: > 0 } ids && random.Next(2) == 0
                    ? ids[random.Next(ids.Count)].ToString() : $"mm:{id.Type}/gone";
            else if (o[field] is JsonValue)
                o[field] = random.Next(3) switch { 0 => JsonValue.Create(-1), 1 => JsonValue.Create(3), _ => JsonValue.Create("nonsense") };
            else if (o[field] is JsonArray { Count: > 0 } some)
                some.RemoveAt(random.Next(some.Count));
            return;
        }
    }
}
