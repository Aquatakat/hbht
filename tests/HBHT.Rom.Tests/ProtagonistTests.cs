using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Cinematics;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// Who the player is (ADR 0049): what the importer carries out of 1.0's code about Alaron, which plays as the code it came out of did,
/// and the game under a mod that makes him someone else or starts with someone else.
/// </summary>
public class ProtagonistTests(Na10Import fixture)
{
    private static readonly RecordId Brenna = Ids.Entity(0x0243);
    private static readonly RecordId AlaronActor = RecordId.Hex(RecordTypes.Actor, 0x25F9);

    private PluginSet Set => fixture.Data.Set;

    private PluginSet Modded(TempPlugins temp, string records) =>
        PluginSet.Load([fixture.Data.Dir, temp.Add("hero", ["aidyn"], ("hero.json", records))]);

    private static GameSession Start(PluginSet plugins)
    {
        var game = GameState.NewGame(plugins);
        var start = GameStart.OfNewGame(plugins);
        var streamer = new ChunkStreamer(plugins, game, new CollisionWorld(), start.Set, new VisibleWorld());
        return GameSession.Start(game, new Host(), new ZoneEngine(game, streamer), start);
    }

    private sealed class Host : ITrekHost
    {
        void ITransitionHost.Transition(Transition next)
        {
        }

        void ITrekHost.Arrived()
        {
        }

        void ITrekHost.ConversationChanged()
        {
        }

        IRootMotion ITrekHost.Motion(Wanderer wanderer) => IActorMotion.Still;

        void ITrekHost.Animate(LoadedMap map, SceneObject actor, int request)
        {
        }

        void ITrekHost.Changed(LoadedMap map, SceneObject scene)
        {
        }

        void ITrekHost.Log(string text)
        {
        }

        void ITrekHost.Warn(string text)
        {
        }

        void IScriptHost.Cue(ScriptCue cue)
        {
        }
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, PluginJson.Options);

    [Fact]
    public void TheImportSaysOfAlaronWhatTheCodeDid()
    {
        // Every body of his actor falls straight (0x800147E8), and no other.
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Body is not null).ToList();
        Assert.Equal(entities.Where(e => e.Body!.Actor == AlaronActor).Select(e => e.Id), entities.Where(e => e.Body!.FallsStraight).Select(e => e.Id));
        Assert.Equal([Ids.Alaron], entities.Where(e => e.Body!.FallsStraight).Select(e => e.Id));

        // Player.Reset's profile, which a cut-scene's actors keep, is his own.
        Assert.Equal(Json(Set.Get<EntityRecord>(Ids.Alaron).Sounds), Json(Set.Singleton<SoundsRecord>().Body));

        // The player's scale was never read: his is 1, so reading it changes nothing.
        Assert.Equal(1, Set.Get<EntityRecord>(Ids.Alaron).Body!.Scale);
    }

    [Fact]
    public void TheCaptionsSayWhatTheyDidUnderAnyName()
    {
        // Text.ReplaceAll (0x800548F0) as the port had it, over the ROM's captions, against the records' tokens.
        var rom = TestRoms.Get(RomVersionId.Na10);
        var captions = GameDb.Read(rom).Captions;
        var original = Cinematics.Read(rom).SelectMany(c => c.Scenes).SelectMany(s => s.Captions is { } list ? captions[list].Select(t => t.Text) : []).ToList();
        var records = Set.All<CinematicRecord>(RecordTypes.Cinematic).OrderBy(c => c.Id.Key, StringComparer.Ordinal)
            .SelectMany(c => c.Shots).SelectMany(s => s.Captions).Select(c => c.Text).ToList();
        Assert.Contains(original, t => t.Contains("ALARON", StringComparison.Ordinal));
        Assert.DoesNotContain(records, t => t.Contains("Alaron", StringComparison.OrdinalIgnoreCase));
        foreach (var name in new[] { "Alaron", "Brian" })
        {
            Assert.Equal(original.Select(t => t.Replace("Alaron", name, StringComparison.Ordinal).Replace("ALARON", name.ToUpperInvariant(), StringComparison.Ordinal)),
                records.Select(t => ScriptRunner.Named(t, name)));
        }
    }

    [Fact]
    public void TheBaseGamesPlayerIsAlaron()
    {
        var session = Start(Set);
        var body = session.Trek.Player.Body;
        Assert.Equal((Ids.Alaron, "Alaron", AlaronActor), (session.Game.Leader, session.Game.PlayerName, session.PlayerActor));
        Assert.Equal((true, 1f, 0.5f), (body.FallsStraight, body.Scale, body.Sphere.Radius));
        Assert.Same(Set.Get<EntityRecord>(Ids.Alaron).Sounds, session.Trek.PlayerSounds);
    }

    /// <summary>A mod that makes Alaron someone else keeps the base story, which names his record: his lines are still the player's.</summary>
    [Fact]
    public void AModCanMakeAlaronSomeoneElse()
    {
        using var temp = new TempPlugins();
        var set = Modded(temp, """
            [{ "patch": "aidyn:entity/0x023F", "name": "Mira", "portrait": "aidyn:image/0x0109",
               "body": { "actor": "aidyn:actor/0x29E3", "fallsStraight": false } }]
            """);
        Assert.Empty(set.Validate(unread: false).Problems);
        var session = Start(set);
        Assert.Equal(("Mira", RecordId.Hex(RecordTypes.Actor, 0x29E3)), (session.Game.PlayerName, session.PlayerActor));
        Assert.False(session.Trek.Player.Body.FallsStraight);
        Assert.Equal(Talker.Player, DialoguePlanner.TalkerOf(Ids.Alaron, session.Game.Leader));
        // The opening calls for her.
        Assert.Contains("Mira! Mira! Mira!!!", Captions(set, session.Game, 0));
    }

    /// <summary>A mod that starts a new game with someone else: they're the player everywhere, and Alaron is an npc like any other.</summary>
    [Fact]
    public void AModCanStartWithSomeoneElse()
    {
        using var temp = new TempPlugins();
        var set = Modded(temp, """[{ "patch": "aidyn:newgame/0", "leader": "aidyn:entity/0x0243" }]""");
        Assert.DoesNotContain(set.Validate(unread: false).Problems, p => p.Record.Type == RecordTypes.NewGame);
        var session = Start(set);
        var game = session.Game;
        var record = set.Get<EntityRecord>(Brenna);

        Assert.Equal(Brenna, Assert.Single(game.Party.Members).Entity);
        Assert.Equal((Brenna, "Brenna", record.Body!.Actor), (game.Leader, game.PlayerName, session.PlayerActor));
        Assert.Same(record.Sounds, session.Trek.PlayerSounds);
        var body = session.Trek.Player.Body;
        // The way through the world is made for the player's sphere, whoever leads.
        Assert.Equal((false, record.Body.Scale, 0.5f), (body.FallsStraight, body.Scale, body.Sphere.Radius));
        // She's in the party as a member who joined, so no script offers her again.
        Assert.True(game.Flags.IsSet(record.Member!.Joined));

        Assert.Equal(Talker.Player, DialoguePlanner.TalkerOf(Brenna, game.Leader));
        Assert.Equal(Talker.Npc, DialoguePlanner.TalkerOf(Ids.Alaron, game.Leader));
        Assert.Contains("Brenna! Brenna! Brenna!!!", Captions(set, game, 0));
        Assert.Contains("BRENNA!", Captions(set, game, 2));

        // A save keeps who leads, whatever a new game would start with.
        var loaded = GameState.Load(Set, game.Save());
        Assert.Equal(Brenna, loaded.Leader);
    }

    [Fact]
    public void TheLeaderIsWhoeverIsFirstInTheParty()
    {
        var game = GameState.NewGame(Set);
        Assert.True(game.AddMember(Brenna));
        Assert.Equal(Ids.Alaron, game.Leader);
        game.Party.Leader!.Name = "Brian";
        Assert.Equal("Brian", game.PlayerName);
        game.RemoveMember(Ids.Alaron);
        Assert.Equal((Brenna, "Brenna"), (game.Leader, game.PlayerName));
        // With no one, whom a new game starts with.
        game.Party.Clear();
        Assert.Equal((Ids.Alaron, "Alaron"), (game.Leader, game.PlayerName));
    }

    [Fact]
    public void TheSessionFollowsTheLeaderAsTheyChange()
    {
        var session = Start(Set);
        session.Game.AddMember(Brenna);
        session.Game.RemoveMember(Ids.Alaron);
        session.Tick(SessionSettings.Original, () => new PlayerInput(Vector2.Zero), false, _ => null);
        var record = Set.Get<EntityRecord>(Brenna);
        Assert.Equal(record.Body!.Actor, session.PlayerActor);
        Assert.Same(record.Sounds, session.Trek.PlayerSounds);
        Assert.Equal((false, record.Body.Scale), (session.Trek.Player.Body.FallsStraight, session.Trek.Player.Body.Scale));
    }

    /// <summary>Alaron with this body, starting a new game.</summary>
    private PluginSet Sized(TempPlugins temp, string trekRadius, string sets = "") =>
        Modded(temp, $$"""[{ "patch": "aidyn:entity/0x023F", "body": { "trekRadius": {{trekRadius}} } }{{sets}}]""");

    private static float Feet(GameSession session) => session.Trek.Player.Feet.Y;

    private static void Run(GameSession session, int ticks)
    {
        for (var i = 0; i < ticks; i++)
            session.Tick(SessionSettings.Original, () => new PlayerInput(Vector2.Zero), false, _ => null);
    }

    [Fact]
    public void EveryBaseBodyAndMapSetHasTheOriginalsSphere()
    {
        Assert.All(Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Body is not null), e => Assert.Equal(0.5f, e.Body!.TrekRadius));
        Assert.All(Set.All<MapSetRecord>(RecordTypes.MapSet), s => Assert.Equal(0.5f, s.MinPlayerRadius));
    }

    /// <summary>A bigger body stands on the same ground, its centre higher, and camera objects and reach go by its sphere.</summary>
    [Fact]
    public void ABodyGivesThePlayersSphereItsSizeInTrek()
    {
        using var temp = new TempPlugins();
        var set = Sized(temp, "0.9");
        Assert.Empty(set.Validate(unread: false).Problems);
        var (alaron, bear) = (Start(Set), Start(set));
        Run(alaron, 30);
        Run(bear, 30);
        Assert.Equal((0.5f, 0.9f, 0.9f), (alaron.Trek.Player.Sphere.Radius, bear.Trek.Player.Sphere.Radius, bear.Trek.Use.PlayerRadius));
        Assert.Equal(Feet(alaron), Feet(bear), 0.1f);
        // A battle's bodies are the record's radius, as ever.
        Assert.Equal(0.7f, set.Get<EntityRecord>(Ids.Alaron).Body!.Radius);
    }

    /// <summary>Someone smaller is held up to the map set's floor, until a mod lowers it or takes it away.</summary>
    [Theory]
    [InlineData("", 0.5f)]
    [InlineData(", { \"patch\": \"aidyn:mapset/0\", \"minPlayerRadius\": 0.4 }", 0.4f)]
    [InlineData(", { \"patch\": \"aidyn:mapset/0\", \"minPlayerRadius\": null }", 0.3f)]
    public void AMapSetsFloorHoldsASmallPlayerUp(string sets, float radius)
    {
        using var temp = new TempPlugins();
        Assert.Equal(radius, Start(Sized(temp, "0.3", sets)).Trek.Player.Sphere.Radius);
    }

    /// <summary>The size changes as he comes into a map set with another floor, before he's set down there, and his feet find the same ground.</summary>
    [Fact]
    public void TheSizeFollowsThePlayerFromOneMapSetToAnother()
    {
        using var temp = new TempPlugins();
        // Oriana's hut, where the Goblin Ambush's end puts him: its map set has no floor for a small hero.
        var hut = Set.All<TriggerRecord>(RecordTypes.Trigger).SelectMany(t => t.Do).OfType<ScriptOp.TrekReturnTo>().Single();
        var mapSet = Set.Get<ChunkRecord>(hut.Place).MapSet;
        var set = Sized(temp, "0.3", $$""", { "patch": "{{mapSet}}", "minPlayerRadius": null }""");
        var (alaron, small) = (Start(Set), Start(set));
        Assert.Equal(0.5f, small.Trek.Player.Sphere.Radius);
        foreach (var session in new[] { alaron, small })
        {
            session.Trek.Free();
            session.Trek.Keep(hut.Place, hut.Position, hut.Heading);
            session.Trek.Resume();
        }
        Assert.Equal((0.5f, 0.3f, 0.3f), (alaron.Trek.Player.Sphere.Radius, small.Trek.Player.Sphere.Radius, small.Trek.Use.PlayerRadius));
        Assert.Equal(Feet(alaron), Feet(small), 1e-4f);
        Run(alaron, 60);
        Run(small, 60);
        Assert.Equal(Feet(alaron), Feet(small), 0.05f);
    }

    /// <summary>Through a door, too, he arrives standing on the floor at the size the place gives him.</summary>
    [Theory]
    [InlineData("0.3", 0.3f)]
    [InlineData("0.7", 0.7f)]
    public void ThroughADoorThePlayerArrivesAtHisSizeThere(string trekRadius, float radius)
    {
        using var temp = new TempPlugins();
        float? feet = null;
        foreach (var (set, expected) in new[]
        {
            (Set, 0.5f),
            (Sized(temp, trekRadius, string.Concat(Enumerable.Range(1, 16).Select(n => $$""", { "patch": "aidyn:mapset/{{n}}", "minPlayerRadius": null }"""))), radius),
        })
        {
            var session = Start(set);
            var trek = session.Trek;
            var map = trek.Chunks.All.Select(c => c.Map).First(m => m.Objects.OfType<TeleporterObject>().Any(Door));
            ((IMapObjectHost)trek).Teleport(map, map.Objects.OfType<TeleporterObject>().First(Door));
            for (var i = 0; i < 60 && trek.Chunks.MapSet.Id.Key == "0"; i++)
                Run(session, 1);
            Assert.NotEqual("0", trek.Chunks.MapSet.Id.Key);
            Run(session, 60);
            Assert.Equal(expected, trek.Player.Sphere.Radius);
            Assert.True(trek.Player.Grounded);
            Assert.Equal(feet ??= Feet(session), Feet(session), 0.05f);
        }

        bool Door(TeleporterObject t) => TeleportArrival.For(Set, t) is { } a && a.Set.Id.Key != "0";
    }

    [Fact]
    public void ASphereWithNoSizeIsAProblem()
    {
        using var temp = new TempPlugins();
        var set = Sized(temp, "0", """, { "patch": "aidyn:mapset/0", "minPlayerRadius": -1 }""");
        Assert.Equal([("aidyn:entity/0x023F", "body.trekRadius"), ("aidyn:mapset/0", "minPlayerRadius")],
            set.Validate(unread: false).Problems.Select(p => (p.Record.ToString(), p.Path)));
    }

    /// <summary>A leader who can't fight or stand in the world is refused: a sign, and one no plugin has.</summary>
    [Theory]
    [InlineData("aidyn:entity/0x1401")]
    [InlineData("aidyn:entity/0x0FFF")]
    [InlineData("aidyn:item/0x0700")]
    public void ALeaderWhoCantLeadIsAProblem(string leader)
    {
        using var temp = new TempPlugins();
        var set = Modded(temp, $$"""[{ "patch": "aidyn:newgame/0", "leader": "{{leader}}" }]""");
        var problem = Assert.Single(set.Validate(unread: false).Problems, p => p.Record.Type == RecordTypes.NewGame);
        Assert.Equal("leader", problem.Path);
    }

    /// <summary>Every caption a cinematic shows, played for the game's player.</summary>
    private static List<string> Captions(PluginSet set, GameState game, int cinematic)
    {
        var player = new CinematicPlayer(set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, cinematic)), game.PlayerName!);
        var shown = new List<string>();
        while (!player.Ended)
        {
            player.Step();
            if (player.Caption is { } caption && shown.LastOrDefault() != caption)
                shown.Add(caption);
        }
        return shown;
    }
}
