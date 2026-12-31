using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Rig;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's records go by their own keys, which are names (<c>keys:recipe/k</c>), never numbers (docs/systems/plugins.md): a record
/// of every type, copied from the base game's under a mod's key, loads, validates and reads as its class; and what lists or
/// numbers records of a type (the pause menu's recipes, the theatre's cinematics, the flags, a save, the original's Controller
/// Pak) takes it, where code once read every key as a number.
/// </summary>
public sealed class ModKeysTests(Na10Import fixture) : IDisposable
{
    private const string Mod = "keys";
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private PluginSet Base => fixture.Data.Set;

    private static RecordId Key(string type) => RecordId.Parse($"{Mod}:{type}/k");

    /// <summary>The types a mod adds records of: those with a class of their own, but not the singletons, which a mod patches.</summary>
    private static IEnumerable<RecordTypeInfo> Types => RecordTypes.Registry.Where(t => t.Class is not null && !t.Singleton);

    /// <summary>A base record of the type to copy: the first, or for some the first that shows where a copy is listed.</summary>
    private RecordId Source(string type) => type switch
    {
        RecordTypes.Cinematic => Base.IdsOf(type).First(id => Base.Get<CinematicRecord>(id).Name is not null),
        RecordTypes.Item => Base.IdsOf(type).First(id => Base.Get<ItemRecord>(id) is { Kind: ItemKind.Weapon, KeyItem: null }),
        _ => Base.IdsOf(type).First(),
    };

    private const string Shot = """
        { "id": "", "place": { "chunk": "aidyn:chunk/0/I08" }, "cast": [], "camera": { "path": [ { "tick": 0, "position": [14, -18, 74], "aim": [17, -20, 77] } ] } }
        """;

    /// <summary>A mod with a copy of a base record of every type, each under the mod's key.</summary>
    private PluginSet LoadEveryType()
    {
        var records = new JsonArray();
        foreach (var type in Types)
        {
            // The base game has no composed shots, nor expressions, nor ways of holding things, but the engine's, nor settings of a mod's.
            var copy = type.Name switch
            {
                RecordTypes.Shot => JsonNode.Parse(Shot)!.AsObject(),
                RecordTypes.Grip => new JsonObject { ["label"] = "pinch", ["near"] = "hbht:grip/dagger" },
                RecordTypes.Setting => new JsonObject { ["name"] = "Hints" },
                RecordTypes.Expression => new JsonObject { ["label"] = "smirk" },
                _ => Base.GetJson(Source(type.Name))!.DeepClone().AsObject(),
            };
            copy["id"] = Key(type.Name).ToString();
            // A chunk holds a cell no other chunk does.
            if (type.Name == RecordTypes.Chunk)
                (copy["row"], copy["column"]) = (90, 90);
            // A shop's keeper runs no other.
            if (type.Name == RecordTypes.Shop)
                copy["shopkeeper"] = Key(RecordTypes.Entity).ToString();
            records.Add(copy);
        }
        var mod = _temp.Add(Mod, ["aidyn"], ("every.json", records.ToJsonString()));
        // A sequence's notes are in a file of its own, which a copy needs as well.
        var sequence = Key(RecordTypes.Sequence);
        var notes = Path.Combine(mod, "assets", sequence.Namespace, sequence.Type, $"{sequence.Key}.dcm");
        Directory.CreateDirectory(Path.GetDirectoryName(notes)!);
        File.Copy(Base.FindAsset(Source(RecordTypes.Sequence), "dcm")!, notes);
        return PluginSet.Load([fixture.Data.Dir, mod]);
    }

    [Fact]
    public void AModsRecordOfEveryTypeLoadsByItsOwnKeyAndValidates()
    {
        var set = LoadEveryType();
        var report = set.Validate(unread: false);
        Assert.True(report.IsClean, report.Describe());
        foreach (var type in Types)
        {
            var id = Key(type.Name);
            Assert.True(set.Contains(id), $"{id} isn't loaded.");
            // Read as its class, it's the base record it was copied from but for its ID.
            var read = typeof(PluginSet).GetMethod(nameof(PluginSet.TryGet))!.MakeGenericMethod(type.Class!).Invoke(set, [id]);
            Assert.NotNull(read);
            Assert.Equal(id, (RecordId)type.Class!.GetProperty("Id")!.GetValue(read)!);
        }
        // Listed after the base's, by load order.
        Assert.Equal(Key(RecordTypes.Recipe), set.InOrder(set.All<RecipeRecord>(RecordTypes.Recipe), r => r.Id).Last().Id);
    }

    [Fact]
    public void WhatListsOrNumbersRecordsTakesAModsWithoutReadingItsKeyAsANumber()
    {
        var set = LoadEveryType();
        var game = GameState.NewGame(set);

        // The pause menu's recipes and the theatre's cinematics: the base game's by number, then the mod's.
        var recipes = PartyMenu.From(set, game.Party).Recipes;
        Assert.Equal(Key(RecordTypes.Recipe), recipes[^1].Id);
        Assert.Equal(Base.All<RecipeRecord>(RecordTypes.Recipe).Select(r => int.Parse(r.Id.Key, System.Globalization.CultureInfo.InvariantCulture)).Order(),
            recipes.SkipLast(1).Select(r => int.Parse(r.Id.Key, System.Globalization.CultureInfo.InvariantCulture)));
        var theatre = new TheatreMenu(set, _ => true).Items;
        Assert.Equal(Key(RecordTypes.Cinematic), theatre.Rows[^1].Cinematic.Id);

        // The mod's flag and item through a save.
        var flag = Key(RecordTypes.Flag);
        var item = Key(RecordTypes.Item);
        game.Flags.Set(flag, true);
        Assert.True(game.Party.Inventory.Add(item));
        var save = game.Save();
        var loaded = GameState.Load(set, save);
        Assert.True(loaded.Flags.IsSet(flag));
        Assert.True(loaded.Party.HasItem(item));

        // The original's save leaves them out, and says so.
        var problems = new List<string>();
        var pak = new PakSaves(set, TestRoms.Get(RomVersionId.Na10)).FromSave(save, problems);
        Assert.Contains($"{flag} is a mod's, which the original doesn't save.", problems);
        Assert.Contains($"{item} is a mod's, which the original doesn't save.", problems);
        Assert.DoesNotContain(pak.Inventory, s => s.Item is null && s.Quantity > 0);
    }

    [Fact]
    public void AModsActorPlaysTheBasesAnimationsAndValidationRefusesOneThatIsntThere()
    {
        var actor = Base.IdsOf(RecordTypes.Actor).First();
        var copy = Base.GetJson(actor)!.DeepClone().AsObject();
        copy["id"] = Key(RecordTypes.Actor).ToString();
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Add(Mod, ["aidyn"], ("actor.json", copy.ToJsonString()))]);
        var record = set.Get<ActorRecord>(Key(RecordTypes.Actor));
        Assert.NotNull(ActorMotion.AsDrawn(set, record, new Lcg(0)));
        Assert.Equal(EmittersRecord.IdOf(record.Scene), RecordId.Parse($"{record.Scene.Namespace}:emitters/{record.Scene.Key}"));

        // A clip of the mod's own needs its file (ModAnimationPlayTests has those that have one).
        var state = copy["states"]!.AsArray()[0]!.AsObject();
        state["animation"] = $"{Mod}:animation/wave";
        var own = PluginSet.Load([fixture.Data.Dir, _temp.Add("ownclip", ["aidyn"], ("actor.json", copy.ToJsonString().Replace($"\"{Mod}:", "\"ownclip:", StringComparison.Ordinal)))]);
        var problem = Assert.Single(own.Validate(unread: false).Problems);
        Assert.Equal((ProblemKind.Dangling, "ownclip"), (problem.Kind, problem.Plugin));
        Assert.Contains("ownclip:animation/wave names an asset no plugin has", problem.Message, StringComparison.Ordinal);
    }
}
