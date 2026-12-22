using System.Numerics;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Core.Playthrough;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// <c>world.regate</c> played in trek over NA 1.0's Overworld (docs/systems/map-objects.md#gating-again): a mod's npc by the new game's start
/// whose words set a flag, and the chest, the friend, the light, the sound and the scene object beside him that are there while it's set.
/// </summary>
public sealed class WorldRegateTests : IDisposable
{
    private static readonly RecordId Here = RecordId.Parse("neighbours:flag/here");
    private static readonly RecordId I08 = RecordId.Parse("aidyn:chunk/0/I08");

    // Level ground with no one by and out of reach of the cut-scenes that start on the way from the new game's start.
    private const float X = 40, Y = -20.7f, Z = 79.5f;

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public WorldRegateTests(Na10Import fixture)
    {
        _set = PluginSet.Load([fixture.Data.Dir, _temp.Add("neighbours", ["aidyn"], ("flags.json", """
            [ { "id": "neighbours:flag/here", "label": "The neighbours are here" }, { "id": "neighbours:flag/opened", "label": "Their chest is opened" } ]
            """), ("talk.json", Scripts), ("i08.json", Objects))]);
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// The host's menu: bring them, send them off, set the flag without a regate, regate and only then set it, or fight; and the hermit, who
    /// goes as they come.
    /// </summary>
    private const string Scripts = """
        [
          { "id": "neighbours:script/host", "number": 0, "mode": "Conversation", "label": "Host", "nodes": [
            { "index": 0, "kind": "Menu", "speaker": "aidyn:entity/0x022F", "text": "Well?", "links": [1, 2, 3, 4, 5] },
            { "index": 1, "kind": "Line", "text": "Bring them.", "effect": { "op": "flag.set", "flag": "neighbours:flag/here" }, "links": [10] },
            { "index": 2, "kind": "Line", "text": "Send them off.", "effect": { "op": "flag.clear", "flag": "neighbours:flag/here" }, "links": [10] },
            { "index": 3, "kind": "Line", "text": "Some day.", "effect": { "op": "flag.set", "flag": "neighbours:flag/here" }, "links": [11] },
            { "index": 4, "kind": "Line", "text": "Now!", "effect": { "op": "world.regate" }, "links": [1] },
            { "index": 5, "kind": "Line", "text": "Fight me.", "setup": [{ "op": "battle.addEnemy", "entity": "aidyn:entity/0x026E" }],
              "effect": { "op": "flag.set", "flag": "neighbours:flag/here" }, "links": [12] },
            { "index": 10, "kind": "Line", "text": "", "effect": { "op": "world.regate" }, "links": [11] },
            { "index": 11, "kind": "Line", "text": "", "effect": { "op": "script.end" } },
            { "index": 12, "kind": "Line", "text": "", "effect": { "op": "world.regate" }, "links": [13] },
            { "index": 13, "kind": "Line", "text": "", "effect": { "op": "battle.start" } }
          ] },
          { "id": "neighbours:script/hermit", "number": 0, "mode": "Conversation", "label": "Hermit", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x022F", "text": "Too crowded for me.",
              "effect": { "op": "flag.set", "flag": "neighbours:flag/here" }, "links": [1] },
            { "index": 1, "kind": "Line", "text": "", "effect": { "op": "world.regate" }, "links": [2] },
            { "index": 2, "kind": "Line", "text": "", "effect": { "op": "script.end" } }
          ] },
          { "id": "neighbours:script/friend", "number": 0, "mode": "Conversation", "label": "Friend", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x022F", "text": "I'm here.", "effect": { "op": "script.end" } }
          ] }
        ]
        """;

    private static string At(float x, float z) => FormattableString.Invariant($"[{x}, {Y}, {z}]");

    private static string Npc(string name, float x, float z, string gate) => $$"""
        { "type": "npc", "index": "neighbours:{{name}}", "position": {{At(x, z)}}, "radius": 4, {{gate}} "entity": "aidyn:entity/0x022F",{{(name == "host" ? """ "facing": [0, 0, 1],""" : "")}}
          "home": "aidyn:mapobject/0/I08/neighbours:{{name}}_home", "flags": "Walks", "script": "neighbours:script/{{name}}" },
        { "type": "wanderNode", "index": "neighbours:{{name}}_home", "position": {{At(x, z)}}, "wanderRadius": 1, "scatter": 0, "wait": 240, "flags": "Move",
          "next": ["aidyn:mapobject/0/I08/neighbours:{{name}}_home"] }
        """;

    private static string Objects => $$"""
        { "patch": "aidyn:chunk/0/I08", "objects": [
          {{Npc("host", X, Z, "")}},
          {{Npc("hermit", X - 3, Z, """ "enabled": { "flag": "neighbours:flag/here", "inverted": true }, """)}},
          {{Npc("friend", X + 3, Z, """ "enabled": { "flag": "neighbours:flag/here" }, """)}},
          { "type": "container", "index": "neighbours:chest", "position": {{At(X + 1.5f, Z - 3)}}, "radius": 10, "visible": { "flag": "neighbours:flag/here" },
            "kind": "aidyn:containerkind/0", "opened": "neighbours:flag/opened", "gold": 7, "reach": 2, "link": "aidyn:mapobject/0/I08/neighbours:chest_look" },
          { "type": "scene", "index": "neighbours:chest_look", "position": {{At(X + 1.5f, Z - 3)}}, "radius": 30, "visible": { "flag": "neighbours:flag/here" },
            "models": [{ "model": "aidyn:scene/0x0907", "drawDistance": 20 }], "rotation": [0, 0, 0], "scale": [1, 1, 1], "tint": [0, 0, 0, 0], "flags": "Solid",
            "opened": { "model": "aidyn:scene/0x0909" }, "destroyed": { "model": "aidyn:scene/0x0905" }, "link": "aidyn:mapobject/0/I08/neighbours:chest" },
          { "type": "scene", "index": "neighbours:crate", "position": {{At(X - 1.5f, Z - 3)}}, "radius": 30, "visible": { "flag": "neighbours:flag/here" },
            "models": [{ "model": "aidyn:scene/0x0907", "drawDistance": 20 }], "rotation": [0, 0, 0], "scale": [1, 1, 1], "tint": [0, 0, 0, 0], "flags": "Solid" },
          { "type": "light", "index": "neighbours:lamp", "position": {{At(X, Z - 3)}}, "radius": 5, "visible": { "flag": "neighbours:flag/here" },
            "from": [255, 200, 100, 255], "to": [255, 200, 100, 255], "kind": "Static", "period": 0, "occludable": false },
          { "type": "container", "index": "neighbours:emptied", "position": {{At(X - 8, Z)}}, "radius": 10, "kind": "aidyn:containerkind/0", "gold": 7, "reach": 2 }
        ] }
        """;

    private sealed class Host : NullTrekHost
    {
        public List<SceneObject> Drawn { get; } = [];
        public int Regates { get; private set; }

        public override void GatedAgain(IReadOnlyList<(LoadedMap Map, IReadOnlyList<SceneObject> Scenery)> changed)
        {
            Regates++;
            Drawn.AddRange(changed.SelectMany(c => c.Scenery));
        }
    }

    private static PlayerInput Still() => new(Vector2.Zero);

    /// <summary>Trek with the player by the host, the world about him loaded.</summary>
    private (TrekLoop Trek, Host Host, LoadedMap Map) Start(GameState? game = null, float x = X, float z = Z - 1.6f)
    {
        game ??= GameState.NewGame(_set);
        var host = new Host();
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var start = GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(x, Y + 1, z) };
        var trek = GameSession.Start(game, host, new ZoneEngine(game, streamer), start).Trek;
        trek.Peaceful = true;
        Tick(trek, 5);
        Assert.Null(trek.Cued);
        return (trek, host, trek.Chunks.MapAt(trek.Player.Sphere.Position)!);
    }

    private static void Tick(TrekLoop trek, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
            trek.Tick(Still);
    }

    private static MapObject Object(LoadedMap map, string name) => map[RecordId.Parse($"aidyn:mapobject/0/I08/neighbours:{name}")]!;

    private static Wanderer? Body(TrekLoop trek, LoadedMap map, string name) => trek.Wanderers.Of(map, (PartyObject)Object(map, name));

    private static bool There(LoadedMap map, string name) => map.IsActive(Object(map, name).Index);

    private static readonly string[] Gated = ["chest", "chest_look", "crate", "lamp", "friend"];

    /// <summary>Talks to one of them as A does once he's reached, and presses on to the end, taking the host's <paramref name="choice"/>.</summary>
    private static void Talk(TrekLoop trek, LoadedMap map, string name, int choice = 0)
    {
        ((IMapObjectHost)trek).Talk(map, (PartyObject)Object(map, name));
        Assert.NotNull(trek.Conversation);
        var chosen = false;
        for (var i = 0; trek.Conversation is not null; i++)
        {
            Assert.True(i < 200, "The conversation never ended.");
            Tick(trek);
            // The line shows alone, then the choices.
            if (trek.Conversation?.Runner.Page is { Choices.Count: > 0 } && !trek.Box.ShowsLineBeforeChoices && !chosen)
            {
                chosen = true;
                for (var c = 0; c < choice; c++)
                    trek.Press(MenuAction.Down);
            }
            trek.Press(MenuAction.Accept);
        }
    }

    [Fact]
    public void TheModLoadsCleanAndNothingIsThereYet()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        var (trek, _, map) = Start();
        Assert.All(Gated, n => Assert.False(There(map, n), n));
        Assert.Null(Body(trek, map, "friend"));
        Assert.NotNull(Body(trek, map, "host"));
        Assert.NotNull(Body(trek, map, "hermit"));
    }

    /// <summary>
    /// The host has a way to face (docs/systems/wanderers.md#a-way-to-face): he appears with it, looks at the player while he's near, through
    /// a talk and after, turns back once he's left, and has it again wherever trek starts anew, as from a save, which keeps no body's.
    /// </summary>
    [Fact]
    public void TheHostFacesHisWayButWhileHesBeingTalkedTo()
    {
        var (trek, _, map) = Start(z: Z - 8);
        Assert.Equal(Vector2.UnitY, Body(trek, map, "host")!.Body.Heading);

        // The player's at -z of him.
        (trek, _, map) = Start();
        var host = Body(trek, map, "host")!.Body;
        Talk(trek, map, "host", 1);
        Tick(trek, 60);
        Assert.True(Vector2.Dot(host.Heading, -Vector2.UnitY) > 0.95f, $"{host.Heading}");
        trek.Player.Sphere.Position += new Vector3(0, 0, -6);
        Tick(trek);
        Assert.True(host.Turning);
        Assert.NotEqual(Vector2.UnitY, host.Heading);
        Tick(trek, 60);
        Assert.Equal(Vector2.UnitY, host.Heading);

        (trek, _, map) = Start(trek.Game, z: Z - 8);
        Assert.Equal(Vector2.UnitY, Body(trek, map, "host")!.Body.Heading);
    }

    [Fact]
    public void WhoAndWhatHisWordsBringAreBesideHimAsTheTalkEndsAndGoAsHeSendsThemOff()
    {
        var (trek, host, map) = Start();
        var game = trek.Game;
        // A chest opened with no flag to say so, whose memory has run down: loading the chunk again would fill it.
        var emptied = Object(map, "emptied");
        trek.Use.Use(map, emptied);
        while (trek.Use.Popup is not null)
        {
            Tick(trek);
            trek.Press(MenuAction.Accept);
        }
        for (var i = 0; i < BattleData.Memory.Opened; i++)
            game.Memory.Age();
        Assert.False(map.Remembered(game.Memory, (ContainerObject)emptied));
        var bodies = trek.Wanderers.All.ToList();
        var places = trek.Chunks.All.ToDictionary(c => c.Map, c => c.Map.HarvestShare);

        Talk(trek, map, "host", 0);
        // The talk is over; the next tick gates them, before anything else is done in it.
        Assert.True(game.RegateAsked);
        Tick(trek);
        Assert.False(game.RegateAsked);
        Assert.All(Gated, n => Assert.True(There(map, n), n));
        Assert.Equal(1, host.Regates);
        Assert.Equal([Object(map, "chest_look").Index, Object(map, "crate").Index], host.Drawn.Select(o => o.Index).Order());
        Assert.Contains(trek.Zone.Lights.In(map), l => l.Active && Vector3.Distance(l.Light.Position, map.Origin + Object(map, "lamp").Position) < 0.01f);

        // The neighbours are as they were: the same bodies, but for the hermit, who left; the same chunks, with the same shares rolled; the
        // chest still empty.
        Assert.Null(Body(trek, map, "hermit"));
        var friend = Body(trek, map, "friend")!;
        Assert.Equal([.. bodies.Where(b => b.Party != Object(map, "hermit")), friend], trek.Wanderers.All);
        Assert.Equal(places, trek.Chunks.All.ToDictionary(c => c.Map, c => c.Map.HarvestShare));
        Assert.False(map.IsActive(emptied.Index));

        // They can be used at once: the friend talks, and the chest pays.
        Talk(trek, map, "friend");
        var gold = game.Party.Gold;
        Assert.True(((ContainerObject)Object(map, "chest")) is var chest && map.IsActive(chest.Index));
        trek.Use.Use(map, chest);
        Assert.Equal(gold + 7, game.Party.Gold);
        while (trek.Use.Popup is not null)
        {
            Tick(trek);
            trek.Press(MenuAction.Accept);
        }
        Assert.Equal(ContainerLook.Opened, map.Look(Object(map, "chest_look").Index));

        // And they go again as the flag clears, the opened chest and its model too, and the hermit's back.
        Talk(trek, map, "host", 1);
        Tick(trek);
        Assert.All(Gated, n => Assert.False(There(map, n), n));
        Assert.Null(Body(trek, map, "friend"));
        Assert.NotNull(Body(trek, map, "hermit"));
        Assert.DoesNotContain(trek.Zone.Lights.In(map), l => l.Active && Vector3.Distance(l.Light.Position, map.Origin + Object(map, "lamp").Position) < 0.01f);

        // Back once more, the chest's as it was left: opened.
        Talk(trek, map, "host", 0);
        Tick(trek);
        Assert.Equal((false, true, ContainerLook.Opened), (There(map, "chest"), There(map, "chest_look"), map.Look(Object(map, "chest_look").Index)));
    }

    [Fact]
    public void AFlagSetWithNoRegateChangesNothingTillTheChunkLoadsAndARegateBeforeItCountsIt()
    {
        var (trek, host, map) = Start();
        Talk(trek, map, "host", 2);
        Tick(trek, 30);
        // Nor does the pause menu's closing, as in 1.0.
        trek.MenuClosed();
        Tick(trek, 30);
        Assert.True(trek.Game.Flags.IsSet(Here));
        Assert.All(Gated, n => Assert.False(There(map, n), n));
        Assert.Equal(0, host.Regates);

        // Asked for twice, the first before the flag's set: gated once, by the flags as the talk leaves them.
        (trek, host, map) = Start();
        Talk(trek, map, "host", 3);
        Tick(trek, 30);
        Assert.All(Gated, n => Assert.True(There(map, n), n));
        Assert.Equal(1, host.Regates);
    }

    [Fact]
    public void TheOneTalkingGoes()
    {
        var (trek, _, map) = Start(x: X - 3);
        Assert.Equal(Object(map, "hermit"), trek.Nearest.Nearest!.Party);
        Talk(trek, map, "hermit");
        Tick(trek);
        Assert.Null(Body(trek, map, "hermit"));
        Assert.NotEqual(Object(map, "hermit"), trek.Nearest.Nearest?.Party);
        Assert.NotNull(Body(trek, map, "friend"));
        // Trek goes on, the camera and his controls his own again.
        Assert.False(trek.Camera.Held);
        Assert.Equal(TrekStep.Ran, trek.Tick(Still));
    }

    [Fact]
    public void OneWhosePlaceThePlayerStandsInComesOnceHesOutOfIt()
    {
        var (trek, _, map) = Start(x: X + 3, z: Z);
        var before = trek.Player.Sphere.Position;
        Talk(trek, map, "host", 0);
        Tick(trek, 20);
        // There by the flags, but not standing in him, and he isn't pushed.
        Assert.True(There(map, "friend"));
        Assert.Null(Body(trek, map, "friend"));
        Assert.Equal(before.X, trek.Player.Sphere.Position.X, 2);
        Assert.Equal(before.Z, trek.Player.Sphere.Position.Z, 2);

        trek.Player.Sphere.Position += new Vector3(2, 0, 0);
        Tick(trek);
        Assert.NotNull(Body(trek, map, "friend"));
        Tick(trek, 5);
        Assert.Single(trek.Wanderers.All, w => w.Party == Object(map, "friend"));
    }

    [Fact]
    public void ABattleTheSameTalkStartsLoadsThemWithTheWorldAfterIt()
    {
        var (trek, host, map) = Start();
        Talk(trek, map, "host", 4);
        Assert.NotNull(trek.CuedBattle);
        // Nothing pops in as trek fades out.
        var step = TrekStep.Ran;
        for (var i = 0; i < 60 && step != TrekStep.Battle; i++)
        {
            Assert.False(There(map, "chest"));
            step = trek.Tick(Still);
        }
        Assert.Equal(TrekStep.Battle, step);
        trek.BeginBattle();
        trek.Resume();
        Assert.False(trek.Game.RegateAsked);
        var again = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        Assert.NotSame(map, again);
        Assert.All(Gated, n => Assert.True(There(again, n), n));
        Assert.Equal(0, host.Regates);
    }

    [Fact]
    public void ASaveMadeBeforeTheTickThatGatesThemLoadsWithThemThere()
    {
        var (trek, _, map) = Start();
        Talk(trek, map, "host", 0);
        Assert.True(trek.Game.RegateAsked);
        var loaded = GameState.Load(_set, trek.Game.Save());
        Assert.False(loaded.RegateAsked);
        var (again, _, there) = Start(loaded);
        Assert.All(Gated, n => Assert.True(There(there, n), n));
        Assert.NotNull(Body(again, there, "friend"));
        Assert.Null(Body(again, there, "hermit"));
    }

    [Fact]
    public void ATriggersRegateIsDoneOnTreksNextTickAndAPopupHoldsIt()
    {
        var (trek, _, map) = Start();
        var fire = _temp.Add("crier", ["aidyn", "neighbours"], ("t.json", """
            { "id": "crier:trigger/news", "on": "journal.added", "do": [{ "op": "flag.set", "flag": "neighbours:flag/here" },
              { "op": "world.regate" }, { "op": "message.show", "text": "The neighbours are here." }] }
            """));
        var triggers = new Core.Events.Triggers(PluginSet.Load([_set.Plugins[0].Directory, Path.Combine(_temp.Root, "neighbours"), fire]));
        Assert.Empty(triggers.Problems);
        triggers.Fire(trek.Game, Core.Events.GameEvents.JournalAdded, null, w => Assert.Fail(w), show: trek.Use.Tell);
        Assert.NotNull(trek.Use.Popup);
        Tick(trek, 20);
        Assert.False(There(map, "chest"));
        trek.Press(MenuAction.Accept);
        Tick(trek);
        Assert.All(Gated, n => Assert.True(There(map, n), n));
        Assert.NotNull(Body(trek, map, "friend"));
    }

    [Fact]
    public void TheBotTakesNoOneARegateSendsAwayToLinger()
    {
        // The hermit goes as his talk ends, where an npc whose gates a talk shuts otherwise stands to be talked to again.
        var model = QuestModel.Build(_set);
        var hermit = Assert.Single(model.Actions, a => a.Place?.ToString() == "aidyn:mapobject/0/I08/neighbours:hermit");
        Assert.Contains(hermit.Effects, e => e is Regate);
        Assert.False(model.Lingers(hermit.Index));
        var friend = Assert.Single(model.Actions, a => a.Place?.ToString() == "aidyn:mapobject/0/I08/neighbours:friend");
        Assert.True(model.Lingers(friend.Index));
    }
}
