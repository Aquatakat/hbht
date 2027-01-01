using System.Numerics;
using HBHT.Core;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The bugfix mod's fixes to chests, doors, spots and flags on the map (<c>Import/Fixes/places.json</c>, docs/systems/bugfix-mod.md#places), over NA 1.0's import.</summary>
public sealed class FixesPlacesTests(Na10Import fixture, ITestOutputHelper output)
{
    private static readonly RecordId Sword = RecordId.Hex(RecordTypes.Item, 0x073A);

    private PluginSet Fixed => fixture.Data.Fixed;

    private PluginSet Original => fixture.Data.Set;

    private static ChunkRecord Chunk(PluginSet set, string chunk) => set.Get<ChunkRecord>(RecordId.Parse($"aidyn:chunk/{chunk}"));

    private static T Object<T>(PluginSet set, string chunk, int index) where T : MapObject => Chunk(set, chunk).Objects.OfType<T>().Single(o => o.Index == index);

    private static IEnumerable<(ChunkRecord Chunk, ContainerObject Container)> Containers(PluginSet set) =>
        set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.OfType<ContainerObject>().Select(o => (c, o)));

    private static string Name(ChunkRecord chunk, MapObject o) => $"{chunk.Id.Key}/{o.Index}";

    // ---- Chests and pickups -----------------------------------------------------------------------------------------------

    /// <summary>The containers that are there again once used, with the map objects' memory of them gone.</summary>
    private static List<string> Refilling(PluginSet set)
    {
        var game = GameState.NewGame(set);
        List<string> again = [];
        foreach (var (chunk, o) in Containers(set).Where(c => c.Container.Gold != 0 || c.Container.Loot is not null || c.Container.Item is not null))
        {
            var container = new Core.Items.Container(o, Kinds.Container(o.Kind));
            if (container.Kind.Harvest is not null)
                container.Harvest(1, game.Flags, game.Items);
            else
                container.Open(game.Flags, game.Items, set.Get<LootRecord>, game.Random.Loot);
            // It may be there for some other flag that a new game hasn't got.
            if (MapObjectPresence.There(o, f => game.Flags.IsSet(f) || f != o.Used?.Flag && f != o.Opened && o.Visible is { Inverted: false } v && v.Flag == f))
                again.Add(Name(chunk, o));
            if (container.Kind.Stays)
                Assert.Equal(o.Opened is not null, LoadedMap.LookOf(chunk.Id, o, container.Kind, game.Flags.IsSet, game.Memory) == ContainerLook.Opened);
        }
        return again;
    }

    [Fact]
    public void EveryContainerIsOpenedOnce()
    {
        Assert.Equal(["0/G09/36", "0/G09/40", "0/J15/36", "0/K19/52", "0/N21/37", "0/N28/23", "0/P27/10", "0/Q27/12", "0/Q27/14", "0/R26/12", "0/R27/10", "12/O05/119", "6/I09/37", "6/K03/45", "7/C01/25"],
            Refilling(Original).Order(StringComparer.Ordinal));
        Assert.Empty(Refilling(Fixed));
    }

    /// <summary>One whose trap goes off stays destroyed, and looks it.</summary>
    [Fact]
    public void EveryTrappedContainerStaysDestroyed()
    {
        static IEnumerable<string> Whole(PluginSet set) => Containers(set).Where(c => c.Container is { TrapLevel: > 0, Exploded: null }).Select(c => Name(c.Chunk, c.Container)).Order(StringComparer.Ordinal);
        Assert.Equal(["0/G09/40", "0/N21/37", "0/P21/16"], Whole(Original));
        Assert.Empty(Whole(Fixed));
        foreach (var at in new[] { ("0/G09", 40), ("0/N21", 37), ("0/P21", 16) })
        {
            var o = Object<ContainerObject>(Fixed, at.Item1, at.Item2);
            Assert.NotEqual(o.Opened, o.Exploded);
            Assert.Equal(ContainerLook.Destroyed, LoadedMap.LookOf(Chunk(Fixed, at.Item1).Id, o, Kinds.Container(o.Kind), f => f == o.Exploded, GameState.NewGame(Fixed).Memory));
        }
    }

    /// <summary>Gold that had no flag, taken by A: with the memory of it gone, it was there again. Now neither it nor its look is.</summary>
    [Fact]
    public void TheIzakasGoldIsGoneOnceTaken()
    {
        (bool There, bool Drawn) After(PluginSet set)
        {
            var play = MapObjectPlay.NewGame(set);
            var chunk = Chunk(set, "6/I09");
            var map = play.Load(chunk);
            var gold = Object<ContainerObject>(set, "6/I09", 37);
            var before = play.Game.Party.Gold;
            Assert.True(map.IsActive(gold.Index));
            play.Use.Use(map, gold);
            Assert.Equal(before + 555, play.Game.Party.Gold);
            var again = LoadedMap.Activate(chunk, Worlds.Chunk(), play.Game.Flags, GameState.NewGame(set).Memory, Kinds.Container, play.Game.Party, play.Game.Random.World);
            return (again.IsActive(gold.Index), again.IsActive(again.Linked<SceneObject>(gold)!.Index));
        }
        Assert.Equal((true, true), After(Original));
        Assert.Equal((false, false), After(Fixed));
    }

    /// <summary>The flags that a container or its look goes by, and that another container or a fight sets. A loose item that's there only once a fight is won (<c>Enabled</c>) is meant to be.</summary>
    private static SortedSet<string> Shared(PluginSet set)
    {
        var writes = new Dictionary<RecordId, HashSet<string>>();
        List<(string Name, RecordId Flag)> goesBy = [];
        foreach (var chunk in set.All<ChunkRecord>(RecordTypes.Chunk))
        {
            foreach (var o in chunk.Objects)
            {
                RecordId?[] its = o switch
                {
                    ContainerObject c => [c.Opened, c.Exploded, c.Used?.Flag],
                    PartyObject p => [p.Used?.Flag, p is NpcObject npc ? npc.Won : null],
                    _ => [],
                };
                foreach (var flag in its.OfType<RecordId>())
                    (writes.TryGetValue(flag, out var by) ? by : writes[flag] = []).Add(Name(chunk, o));
                if (o is ContainerObject container)
                {
                    var look = chunk.Objects.OfType<SceneObject>().Single(s => chunk.ObjectId(s.Index) == container.Link);
                    goesBy.AddRange(its.Append(container.Visible?.Flag).Append(look.Visible?.Flag).OfType<RecordId>().Select(f => (Name(chunk, o), f)));
                }
            }
        }
        return new(goesBy.Where(g => writes.TryGetValue(g.Flag, out var by) && by.Any(w => w != g.Name)).Select(g => g.Flag.Key), StringComparer.Ordinal);
    }

    [Fact]
    public void NoContainerSharesAFlagWithAnotherOrAFight()
    {
        var was = Shared(Original);
        output.WriteLine(string.Join(' ', was));
        Assert.Superset(new HashSet<string> { "1798", "1853", "1854", "1653", "1654", "1655", "1659", "1927", "1928", "1985", "2081", "3489", "3537", "1861" }, was);
        Assert.Empty(Shared(Fixed));
    }

    /// <summary>The bog's chest of 400 gold is in O16 alone, and nothing of O17's is left.</summary>
    [Fact]
    public void TheBogsChestIsInOnePlace()
    {
        static string[] Places(PluginSet set) =>
            [.. set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.Where(o => o is ContainerObject { Opened: { } f } && f == Flag(1140) || o is SceneObject { Visible.Flag: var v } && v == Flag(1139)).Select(o => Name(c, o))).Order(StringComparer.Ordinal)];
        Assert.Equal(4, Places(Original).Length);
        Assert.Equal(2, Places(Fixed).Length);
        Assert.Equal(400, Object<ContainerObject>(Fixed, "0/O16", 28).Gold);
    }

    // ---- Trahern's sword --------------------------------------------------------------------------------------------------

    private (GameState Game, List<string> Said) Play(PluginSet set, int script, GameState? game = null, params int[] choices)
    {
        game ??= GameState.NewGame(set);
        var runner = game.RunScript(set.Get<ScriptRecord>(Script(script)), new CueLog());
        runner.Start();
        List<string> said = [];
        for (var (pages, chosen) = (0, 0); runner.Status != ScriptStatus.Ended; pages++)
        {
            Assert.True(pages < 300, "It doesn't end.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.Resume();
                continue;
            }
            said.Add(runner.Page!.Line.Text);
            if (runner.Page.Choices.Count == 0)
                runner.Continue();
            else
                runner.Choose(chosen < choices.Length ? choices[chosen++] : 0);
        }
        Assert.Null(runner.Ending!.Fault);
        foreach (var line in said)
            output.WriteLine(line);
        return (game, said);
    }

    /// <summary>A game that Trahern's chest has been opened in, and the sword in it taken or left.</summary>
    private static GameState Opened(PluginSet set, bool asked, bool take)
    {
        var game = GameState.NewGame(set);
        foreach (var flag in new[] { 13, 67 })
            game.Flags.Set(Flag(flag), true);
        game.Flags.Set(Flag(85), asked);
        var chest = Object<ContainerObject>(set, "4/K05", 12);
        var (loot, gold) = new Core.Items.Container(chest, Kinds.Container(chest.Kind)).Open(game.Flags, game.Items, set.Get<LootRecord>, game.Random.Loot);
        List<string> warnings = [];
        var window = BarterMenu.ForLoot(set, game.Party, loot, gold, game.Triggers.InPlace(game, warnings.Add));
        if (take)
            window.Accept();
        Assert.Equal(take, game.Party.Inventory.Has(Sword));
        Assert.Empty(warnings);
        return game;
    }

    private bool ChestIsFullAgain(GameState game) => !game.Flags.IsSet(Flag(87)) && !game.Flags.IsSet(Flag(3230));

    /// <summary>With the sword taken and sold, the chest stays empty, whether Trahern had asked for it or not. Left in the chest, it can still be fetched.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrahernsChestHasTheSwordAgainOnlyIfItWasLeftThere(bool asked)
    {
        foreach (var (set, take, again) in new[] { (Original, true, true), (Fixed, true, false), (Original, false, true), (Fixed, false, true) })
        {
            var game = Opened(set, asked, take);
            if (take)
                game.Party.Inventory.Take(Sword);
            Play(set, 0x03A8, game);
            Assert.Equal(again, ChestIsFullAgain(game));
        }
    }

    /// <summary>Shown the sword, he lets Alaron keep it, as before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrahernStillGivesTheSwordAway(bool asked)
    {
        var game = Opened(Fixed, asked, take: true);
        Play(Fixed, 0x03A8, game);
        Assert.True(game.Flags.IsSet(Flag(86)));
        Assert.False(ChestIsFullAgain(game));
    }

    // ---- Doors, spots and people ------------------------------------------------------------------------------------------

    /// <summary>The stallholder's talk leads to her shop, which is hers and has things in it.</summary>
    [Fact]
    public void TheStallInTheMarketOpens()
    {
        static bool Sells(PluginSet set) => set.Get<ScriptRecord>(Object<NpcObject>(set, "13/A09", 1).Script!).Nodes.Any(n => n.Effect is ScriptOp.ShopOpen);
        Assert.False(Sells(Original));
        Assert.True(Sells(Fixed));
        Assert.NotEmpty(Fixed.All<ShopRecord>(RecordTypes.Shop).Single(s => s.Shopkeeper == Object<NpcObject>(Fixed, "13/A09", 1).Entity).Stock);
    }

    [Fact]
    public void TheLibrarysUnwrittenBookIsGone()
    {
        static bool There(PluginSet set) => set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects).OfType<ScriptObject>().Any(s => s.Plays == Script(0x03E2));
        Assert.True(There(Original));
        Assert.False(There(Fixed));
    }

    /// <summary>The secret door is there for anyone, works for a party with the Mechanic for it, and is found from then on.</summary>
    [Fact]
    public void TheTowersSecretDoorIsThere()
    {
        static bool There(PluginSet set) => MapObjectPlay.NewGame(set).Load(Chunk(set, "12/M05")).IsActive(1);
        Assert.False(There(Original));
        Assert.True(There(Fixed));
        var door = Object<TeleporterObject>(Fixed, "12/M05", 1);
        Assert.Equal((Flag(1083), new FlagGate(Flag(5311))), (door.Found, door.Enabled));
    }

    /// <summary>Going through each of E11's secret doors and straight back comes out by the door gone in by.</summary>
    [Theory]
    [InlineData(5, 19, 2)]
    [InlineData(6, 17, 2)]
    [InlineData(7, 15, 1)]
    public void EachOfTheTowersSecretDoorsLeadsToItsOwnPassage(int door, int column, int back)
    {
        var (there, passage) = (Object<TeleporterObject>(Fixed, "12/E11", door), $"12/E{column}");
        Assert.Equal($"aidyn:mapobject/{passage}", there.Arrival!.ToString()![..$"aidyn:mapobject/{passage}".Length]);
        var returns = Object<TeleporterObject>(Fixed, passage, back);
        var arrival = Chunk(Fixed, "12/E11").Object(returns.Arrival!.Value)!;
        Assert.InRange(Vector3.Distance(arrival.Position, there.Position), 0, 2);
        AssertStands(passage, Chunk(Fixed, passage).Object(there.Arrival!.Value)!.Position);
    }

    private void AssertStands(string chunk, Vector3 position)
    {
        var record = Chunk(Fixed, chunk);
        var footing = new Footing(Fixed, Fixed.Get<MapSetRecord>(record.MapSet));
        var at = footing.At(record, position);
        Assert.True(footing.Under(at, at.Y).Holds, $"{chunk} {position}");
    }

    /// <summary>One Zaratas is on the throne all along until the Barrow has been talked over, the one who asks for the Horn until it's taken.</summary>
    [Fact]
    public void ZaratasIsThereUntilTheHornIsTaken()
    {
        static string There(PluginSet set, params int[] flags)
        {
            var game = GameState.NewGame(set);
            foreach (var flag in flags)
                game.Flags.Set(Flag(flag), true);
            return string.Join(' ', new[] { 8, 9 }.Where(i => MapObjectPresence.There(Object<NpcObject>(set, "13/O03", i), game.Flags.IsSet)));
        }
        Assert.Equal(["8", "", "9", ""], new[] { There(Original), There(Original, 518), There(Original, 518, 551), There(Original, 518, 551, 560) });
        Assert.Equal(["8", "8", "9", ""], new[] { There(Fixed), There(Fixed, 518), There(Fixed, 518, 551), There(Fixed, 518, 551, 560) });
    }

    /// <summary>A reads each of the temple's inscriptions.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TheTemplesInscriptionsAreRead(int index)
    {
        bool Reads(PluginSet set)
        {
            var play = MapObjectPlay.NewGame(set);
            var map = play.Load(Chunk(set, "13/G09"));
            var stone = Object<ScriptObject>(set, "13/G09", index);
            if (play.Use.Reach(map, stone.Position, Vector2.UnitX, 0.5f) != stone)
                return false;
            play.Use.Use(map, stone);
            return play.Host.Scripts.Contains(stone);
        }
        Assert.False(Reads(Original));
        Assert.True(Reads(Fixed));
    }

    /// <summary>Each of the seven dragons moves once its offering is given, and not before or for another's.</summary>
    [Fact]
    public void EachDragonMovesAtItsOwnOffering()
    {
        static List<string> Moves(PluginSet set)
        {
            var play = MapObjectPlay.NewGame(set);
            List<string> moved = [];
            void Pass(int given)
            {
                foreach (var chunk in new[] { "9/D02", "9/D01" })
                {
                    var map = play.Load(Chunk(set, chunk));
                    foreach (var dragon in map.Objects.OfType<TripwireObject>())
                    {
                        var before = play.Host.Animations.Count;
                        if (map.IsActive(dragon.Index))
                            play.Use.Touch(map, dragon.Position);
                        if (play.Host.Animations.Count > before)
                            moved.Add($"{given}:{chunk}/{dragon.Index}");
                    }
                }
            }
            Pass(0);
            for (var offering = 1; offering <= 7; offering++)
            {
                play.Game.Flags.Set(Flag(4272 + offering), true);
                Pass(offering);
            }
            return moved;
        }
        Assert.Equal("0:9/D02/1", Moves(Original)[0]);
        Assert.Equal(["1:9/D02/1", "2:9/D02/0", "3:9/D01/5", "4:9/D01/4", "5:9/D01/3", "6:9/D01/2", "7:9/D01/1"], Moves(Fixed));
    }

    /// <summary>The gardener is there by day, has ground to stand on and a way between her places, the player can walk to her, and she says what was written for her.</summary>
    [Fact]
    public void TheGardenerIsAmongThePlants()
    {
        var garden = Chunk(Fixed, "13/M10");
        var gardener = Assert.Single(garden.Objects.OfType<NpcObject>());
        var places = garden.Objects.OfType<WanderNodeObject>().ToList();
        Assert.Equal(2, places.Count);
        Assert.All(places, p => AssertStands("13/M10", p.Position));
        Assert.Contains(places, p => garden.ObjectId(p.Index) == gardener.Home && p.Position == gardener.Position);
        Assert.All(places, p => Assert.All(p.Next!, n => Assert.IsType<WanderNodeObject>(garden.Object(n))));
        Assert.All(garden.Objects.OfType<SceneObject>(), s => Assert.All(places, p => Assert.True(Vector3.Distance(s.Position, p.Position) > 1, $"{s.Index}")));
        var footing = new Footing(Fixed, Fixed.Get<MapSetRecord>(garden.MapSet));
        Assert.NotNull(footing.Between(footing.At(garden, places[0].Position), footing.At(garden, places[1].Position), TestContext.Current.CancellationToken));
        // From the court before the palace.
        Assert.NotNull(footing.Between(footing.At(Chunk(Fixed, "13/M09"), new(88, 4.86f, 85)), footing.At(garden, gardener.Position), TestContext.Current.CancellationToken));
        for (var choice = 0; choice < 3; choice++)
            Assert.True(Play(Fixed, 0x04BF, null, choice).Game.Flags.IsSet(Flag(515)));
        Assert.Equal(Script(0x04BF), gardener.Script);
    }

    // ---- What's remembered ------------------------------------------------------------------------------------------------

    /// <summary>Beating either pack of zombies counts, and then neither is there.</summary>
    [Fact]
    public void EitherPackOfZombiesCounts()
    {
        foreach (var (chunk, index) in new[] { ("0/K17", 1), ("0/L17", 5) })
        {
            var game = GameState.NewGame(Fixed);
            game.Flags.Set(Flag(391), true);
            Assert.True(MapObjectPresence.There(Object<NpcObject>(Fixed, chunk, index), game.Flags.IsSet));
            game.Flags.TrySetAndProcess(Object<NpcObject>(Fixed, chunk, index).Won, true);
            Assert.True(game.Flags.IsSet(Flag(392)));
            Assert.False(MapObjectPresence.There(Object<NpcObject>(Fixed, "0/K17", 1), game.Flags.IsSet));
            Assert.False(MapObjectPresence.There(Object<NpcObject>(Fixed, "0/L17", 5), game.Flags.IsSet));
        }
    }

    /// <summary>However the talk with the Shadow goes, it's remembered, and he has gone.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    public void TheShadowAfterTalewokIsRemembered(int first, int second)
    {
        bool There(PluginSet set)
        {
            var game = GameState.NewGame(set);
            foreach (var flag in new[] { 351, 249 })
                game.Flags.Set(Flag(flag), true);
            var shadow = Object<NpcObject>(set, "0/J19", 3);
            Assert.True(MapObjectPresence.There(shadow, game.Flags.IsSet));
            // Asked whether it's the spirit, it comes back to the same question.
            Play(set, 0x0450, game, first == 1 ? [1, 0, second] : [first, second]);
            Assert.Equal(set == Fixed, game.Flags.IsSet(Flag(362)));
            return MapObjectPresence.There(shadow, game.Flags.IsSet);
        }
        Assert.True(There(Original));
        Assert.False(There(Fixed));
    }

    /// <summary>Setting sail has the voyage's entry and not the storm's, and reaching the isle has its own.</summary>
    [Fact]
    public void TheVoyageIsInTheJournalInItsOrder()
    {
        (bool Voyage, bool Storm, bool Isle) Told(PluginSet set, params int[] scripts)
        {
            var game = GameState.NewGame(set);
            foreach (var script in scripts)
                Play(set, script, game);
            return (game.Flags.IsSet(Flag(297)), game.Flags.IsSet(Flag(302)), game.Flags.IsSet(Flag(309)));
        }
        Assert.Equal((false, true, false), Told(Original, 0x0420));
        Assert.Equal((true, false, false), Told(Fixed, 0x0420));
        Assert.Equal((true, true, false), Told(Fixed, 0x0420, 0x0428));
        Assert.Equal((false, true, false), Told(Original, 0x0420, 0x0428, 0x042A));
        Assert.Equal((true, true, true), Told(Fixed, 0x0420, 0x0428, 0x042A));
    }

    /// <summary>Only the page about Yorwood has Alaron know of it: closing the other book doesn't.</summary>
    [Fact]
    public void OnlyTheBookAboutYorwoodCounts()
    {
        Assert.Equal(Flag(23), Original.Get<ScriptRecord>(Script(0x036E)).Done);
        Assert.Null(Fixed.Get<ScriptRecord>(Script(0x036E)).Done);
        Assert.Contains(Fixed.Get<ScriptRecord>(Script(0x036F)).Nodes, n => n.Effect is ScriptOp.FlagSet { Flag: var flag } && flag == Flag(23));
    }
}
