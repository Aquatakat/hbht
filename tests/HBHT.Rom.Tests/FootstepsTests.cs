using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// Bodies' footsteps as records (<c>aidyn:footsteps/n</c>, keyed by 1.0's body kind), which an entity's <c>sounds.footsteps</c> names
/// (docs/systems/audio.md#bodies-sounds): the base plugin's against 1.0's profiles, and mods' kinds.
/// </summary>
public sealed class FootstepsTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Kind(int n) => RecordId.Decimal(RecordTypes.Footsteps, n);

    [Fact]
    public void EveryEntitysFootstepsAreTheKindItsProfileNumbers()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var db = GameDb.Read(rom);
        var tables = BodySoundTables.Read(rom);
        var set = fixture.Data.Set;

        // An entity's profile is at its place in the entity DB; a dialogue entity's at its place in the dialogue entity DB.
        var places = db.Entities.Select((e, place) => (e.Id, place))
            .Concat(db.DialogEntities.Select((e, place) => (e.Id, place)).Where(e => !DbRecordIds.Twins.ContainsKey(e.Id.Value)));
        var counts = new Dictionary<int, int>();
        foreach (var (rawId, place) in places)
        {
            if (DbRecordIds.For(rawId) is not { } id || set.TryGet<EntityRecord>(id) is not { } entity || place >= tables.Profiles.Count)
                continue;
            var kind = tables.Profiles[place].Kind;
            if (kind == 0)
            {
                Assert.Null(entity.Sounds);
                continue;
            }
            Assert.Equal(Kind(kind), entity.Sounds?.Footsteps);
            Assert.NotNull(set.TryGet<FootstepsRecord>(Kind(kind)));
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
        }
        Assert.Equal([(1, 6), (2, 227), (3, 17)], counts.OrderBy(c => c.Key).Select(c => (c.Key, c.Value)));

        // Every kind 1.0 has step sets for, at its loudness; the cut-scenes' bodies step as Alaron's kind does.
        Assert.Equal([0.5f, 0.75f, 1, 1, 1], Enumerable.Range(1, 5).Select(n => set.Get<FootstepsRecord>(Kind(n)).Loudness));
        Assert.Equal(Kind(2), set.Singleton<SoundsRecord>().Body?.Footsteps);
    }

    /// <summary>A mod's footsteps, louder than people's, and an entity of its own that makes them: Alaron's record under a new ID.</summary>
    private string Mod(string mod)
    {
        var entity = (JsonObject)fixture.Data.Set.GetJson(RecordId.Parse("aidyn:entity/0x023F"))!.DeepClone();
        entity["id"] = $"{mod}:entity/stomper";
        entity["sounds"]!["footsteps"] = $"{mod}:footsteps/stomp";
        var footsteps = (JsonObject)fixture.Data.Set.GetJson(Kind(2))!.DeepClone();
        footsteps["id"] = $"{mod}:footsteps/stomp";
        footsteps["loudness"] = 1;
        return _temp.Add(mod, ["aidyn"], ("entities.json", new JsonArray(entity).ToJsonString()), ("footsteps.json", new JsonArray(footsteps).ToJsonString()));
    }

    [Fact]
    public void TwoModsEachAddAKindOfFootstepsAndAnEntityThatMakesThem()
    {
        var set = PluginSet.Load([fixture.Data.Dir, Mod("amod"), Mod("bmod")]);
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        foreach (var mod in new[] { "amod", "bmod" })
        {
            var entity = set.Get<EntityRecord>(RecordId.Parse($"{mod}:entity/stomper"));
            var footsteps = set.Get<FootstepsRecord>(entity.Sounds!.Footsteps!.Value);
            Assert.Equal((RecordId.Parse($"{mod}:footsteps/stomp"), 1f), (footsteps.Id, footsteps.Loudness));
            Assert.Equal(26, footsteps.Surfaces.Count);
        }
        Assert.Equal(7, set.All<FootstepsRecord>(RecordTypes.Footsteps).Count());
    }
}
