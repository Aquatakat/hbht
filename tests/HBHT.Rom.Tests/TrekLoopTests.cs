using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Calendar;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Trek's loop, headless, on NA 1.0's data and a new game: the chunks around the player and their
/// wanderers, a door's fade, the clock under a conversation, chunk crossings and the fade into a cut-scene.
/// </summary>
public sealed class TrekLoopTests(Na10Import fixture)
{
    private static readonly RecordId Overworld = RecordId.Parse("aidyn:mapset/0");

    private Na10Import.Loaded Data => fixture.Data;

    private sealed class Host : NullTrekHost
    {
        public int Arrivals { get; set; }
        public int ConversationChanges { get; set; }

        public override void Arrived() => Arrivals++;

        public override void ConversationChanged() => ConversationChanges++;

        public List<Transition> Transitions { get; } = [];

        public override void Transition(Transition next) => Transitions.Add(next);

        /// <summary>What trek put out, in order.</summary>
        public List<(LoadedMap Map, SceneObject Scene)> PutOuts { get; } = [];

        public override void PutOut(LoadedMap map, SceneObject scene) => PutOuts.Add((map, scene));
    }

    /// <summary>Trek as a new game starts it, with the player on the ground at a chunk's point.</summary>
    private (TrekLoop Trek, Host Host) Start(string chunkName = "I08", float x = 16, float z = 62, int mapSet = 0, ParticleHead? particles = null,
        Action<GameState>? prepare = null)
    {
        var game = GameState.NewGame(Data.Set);
        prepare?.Invoke(game);
        var host = new Host();
        var set = Data.Set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, mapSet));
        var streamer = new ChunkStreamer(Data.Set, game, new CollisionWorld(), set, new VisibleWorld());
        var start = GameStart.OfNewGame(Data.Set) with { Set = set, Chunk = chunkName, Local = new Vector3(x, 10, z) };
        var trek = GameSession.Start(game, host, new ZoneEngine(game, streamer, particles: particles), start).Trek;
        return (trek, host);
    }

    private static PlayerInput Still() => new(Vector2.Zero);

    [Fact]
    public void RainOverGwerniaLandsOnTheSurfacesTheChunksDraw()
    {
        var particles = new ParticleHead(new Lcg());
        var (trek, _) = Start("M07", 40, 55, particles: particles);
        trek.Game.Weather!.Force(WeatherKind.Precipitation, Precipitation.Rain, 0.5f);
        for (var i = 0; i < 600; i++)
        {
            trek.Tick(Still);
            particles.Step();
        }
        var drops = trek.Zone.Precipitation!.Drops!;
        var splashes = particles.Sprites.Where(s => s.Emitter == trek.Zone.Precipitation.Splashes!.Slot).ToList();
        Assert.InRange(particles.Sprites.Count(s => s.Emitter == drops.Slot), 10, 40);
        Assert.InRange(splashes.Count, 20, 80);
        // Each splash lies 0.05 over a surface the chunks draw, laid flat on it, which faces within 60° of up.
        foreach (var s in splashes)
        {
            Assert.True(trek.Chunks.Visible!.Raycast(s.Position + 0.3f * Vector3.UnitY, s.Position - 0.3f * Vector3.UnitY, out var ground, out var normal, out var absorbs));
            Assert.False(absorbs);
            Assert.Equal(trek.Game.Plugins.Singleton<WeatherRecord>().Rain!.SplashLift, Vector3.Dot(s.Position - ground, normal), 3);
            var up = -Vector3.Transform(Vector3.UnitZ, s.Orientation!.Value);
            Assert.True(Vector3.Dot(up, normal) > 0.99f);
            Assert.True(normal.Y >= WeatherParticles.SplashSlope);
        }

        // Through a door into an interior, whose sky isn't drawn: the pair is forgotten and killed, none is made there,
        // and the weather's one decision says so; the rain loop stops there.
        var weather = trek.Game.Weather;
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        var door = map.Objects.OfType<TeleporterObject>().First(t => t.LockLevel == 0 && t.TrapLevel == 0 && t.Found is null
            && TeleportArrival.For(Data.Set, t) is { } a && a.Set.Id != Overworld
            && Data.Set.Get<TerrainRecord>(a.Chunk.Terrain) is { SkyDrawn: false });
        ((IMapObjectHost)trek).Teleport(map, door);
        for (var i = 0; i < 120; i++)
        {
            trek.Tick(Still);
            particles.Step();
            Assert.Equal(weather.Emitting, trek.Zone.Precipitation.Drops is not null);
        }
        Assert.False(weather.Emitting || weather.RainLoop);
        Assert.Equal(0, particles.EmittersInUse);
    }

    /// <summary>
    /// I08's path light 90, lit once Oriana's conversation sets flag 50. Walking north at 104 instead treads on a trigger
    /// that cues a cut-scene.
    /// </summary>
    private SceneObject PathLight => Assert.IsType<SceneObject>(Data.Chunk(Ids.Chunk(0, "I08")).Objects.Single(o => o.Index == 90));

    /// <summary>Trek in I08 with the path lights lit and the player <paramref name="south"/> south of light 90, facing it.</summary>
    private (TrekLoop Trek, Host Host, LoadedMap Map) StartByPathLight(float south)
    {
        var light = PathLight;
        var (trek, host) = Start("I08", light.Position.X, light.Position.Z + south, prepare: game => game.Flags.Set(Flag(50), true));
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        Assert.Equal(Ids.Chunk(0, "I08"), map.Record.Id);
        Assert.True(map.IsActive(light.Index));
        return (trek, host, map);
    }

    [Fact]
    public void APathLightGoesOutInTreksTickAsThePlayerWalksUpToItOnTheSameTickEveryTime()
    {
        var light = PathLight;
        (int Tick, Vector3 At) Walk()
        {
            var (trek, host, map) = StartByPathLight(8);
            trek.PlayerAnimation = new SteadyMotion(0.1f);
            var at = map.Origin + light.Position;
            // The first tick tells of the new journal entry, which holds the player still till it's closed. A frame passes.
            trek.Tick(Still);
            trek.Use.Accept();
            trek.Tick(Still);
            Assert.Null(trek.Use.Popup);
            for (var tick = 0; tick < 600; tick++)
            {
                Assert.Equal(TrekStep.Ran, trek.Tick(() => new PlayerInput(new Vector2(0, 1))));
                if (host.PutOuts.Count == 0)
                    continue;
                // Within 3 of it, on a tick that ends a frame, and remembered under the player's chunk for 16 map loads.
                var (outMap, scene) = Assert.Single(host.PutOuts);
                Assert.Same(map, outMap);
                Assert.Equal(light.Index, scene.Index);
                Assert.False(map.IsActive(light.Index));
                Assert.InRange(Vector3.Distance(trek.Player.Sphere.Position, at), 2, 3);
                Assert.Equal(0, (tick + 1) % Cadence.FrameTicks);
                var memory = Assert.Single(trek.Game.Memory.Entries, e => e.Key.Kind == MemoryKind.PutOut);
                Assert.Equal((map.Record.ObjectId(light.Index), BattleData.Memory.PutOut), (memory.Key.MapObject, memory.Lifetime));

                // Walking on past it doesn't bring it back.
                var position = trek.Player.Sphere.Position;
                for (var i = 0; i < 60; i++)
                    trek.Tick(() => new PlayerInput(new Vector2(0, 1)));
                Assert.False(map.IsActive(light.Index));
                Assert.Single(host.PutOuts);
                return (tick, position);
            }
            Assert.Fail($"The light never went out: the player got to {trek.Player.Sphere.Position}, the light's at {at}.");
            return default;
        }

        // Nothing the runtime draws at goes into it: the same steps put it out on the same tick, at the same place.
        Assert.Equal(Walk(), Walk());
    }

    [Fact]
    public void APathLightStaysLitWhileTheFreeCameraFlies()
    {
        var (trek, host, map) = StartByPathLight(2);
        for (var i = 0; i < 10; i++)
            Assert.Equal(TrekStep.Frozen, trek.Tick(Still, frozen: true));
        Assert.Empty(host.PutOuts);
        Assert.True(map.IsActive(PathLight.Index));

        // The frame it lands, within 3 of it and looking at it, it goes out.
        for (var i = 0; i < Cadence.FrameTicks; i++)
            trek.Tick(Still);
        Assert.Equal(PathLight.Index, Assert.Single(host.PutOuts).Scene.Index);
    }

    /// <summary>How many chunks the map set has in the 3×3 around one: fewer at its edges.</summary>
    private int Around(ChunkStreamer chunks, ChunkRecord chunk) =>
        Data.Set.ChunksIn(chunks.MapSet.Id).Count(c => Math.Abs(c.Row - chunk.Row) <= 1 && Math.Abs(c.Column - chunk.Column) <= 1);

    private static PlayerInput NotRead() => throw new InvalidOperationException("Trek read the player's input.");

    [Fact]
    public void TheChunksAroundThePlayerLoadWithTheirWanderersAndGoWithThem()
    {
        var (trek, _) = Start();
        var chunks = trek.Chunks;

        // I08 is at the overworld's edge.
        Assert.Equal(Around(chunks, chunks.Find("I08")!), chunks.All.Count());
        Assert.InRange(chunks.All.Count(), 4, 8);
        Assert.NotEmpty(trek.Wanderers.All);
        Assert.True(chunks.World.Count > 0);
        Assert.All(trek.Wanderers.All, w => Assert.Contains(chunks.All, c => c.Map == w.Map));

        // Far off, every chunk the 3×3 left is gone, and its wanderers with it.
        var before = chunks.All.Select(c => c.Map).ToList();
        var i08 = chunks.Find("I08")!;
        var far = Data.Set.ChunksIn(chunks.MapSet.Id).MaxBy(c => Math.Abs(c.Row - i08.Row) + Math.Abs(c.Column - i08.Column))!;
        chunks.Update(chunks.Origin(far) + new Vector3(50, 0, 50));
        Assert.DoesNotContain(chunks.All, c => before.Contains(c.Map));
        Assert.All(trek.Wanderers.All, w => Assert.Contains(chunks.All, c => c.Map == w.Map));
    }

    [Fact]
    public void ADoorFadesOutHoldsBlackThenTakesThePlayerThroughAndFadesIn()
    {
        var (trek, host) = Start("M07", 40, 55);
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        // A door in Gwernia to another map set, with nothing to stop it.
        var door = map.Objects.OfType<TeleporterObject>().First(t => t.LockLevel == 0 && t.TrapLevel == 0 && t.Found is null
            && TeleportArrival.For(Data.Set, t) is { } a && a.Set.Id != Overworld);
        var arrival = TeleportArrival.For(Data.Set, door)!;
        var memory = trek.Game.Memory.Remember(new Memory(map.Record.ObjectId(door.Index), MemoryKind.Opened), 0);
        var time = trek.Game.Clock.Time;

        ((IMapObjectHost)trek).Teleport(map, door);
        Assert.True(trek.Teleporting);

        // Out at 2/3 a tick, then three frames at black, with the player's input dead throughout.
        var brightness = new List<float>();
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(TrekStep.Ran, trek.Tick(NotRead));
            brightness.Add(trek.Brightness);
            if (i < 7)
                Assert.Equal(Overworld, trek.Chunks.MapSet.Id);
        }
        Assert.Equal(1 - TrekLoop.TeleportFadeOutPerTick, brightness[0]);
        Assert.All(brightness.Skip(1), b => Assert.Equal(0, b));
        Assert.Equal(arrival.Set.Id, trek.Chunks.MapSet.Id);
        Assert.False(trek.Teleporting);
        Assert.Equal(1, host.Arrivals);
        Assert.Equal(arrival.Chunk, trek.Chunks.ChunkAt(trek.Player.Sphere.Position));
        Assert.Equal(BattleData.Memory.Opened - 1, memory.Lifetime);
        // A fade passes no less time than any other tick.
        Assert.NotEqual(time, trek.Game.Clock.Time);

        // In at 1/15 a tick, without input until the tick it's done.
        for (var i = 0; i < 14; i++)
            trek.Tick(NotRead);
        Assert.True(trek.TeleportFade.Fading);
        trek.Tick(Still);
        Assert.False(trek.TeleportFade.Fading);
        Assert.Equal(1, trek.Brightness);
    }

    [Fact]
    public void ASignStopsTheClockAndTheWanderersButNotTheWorld()
    {
        var (trek, host) = Start();
        var (_, record, sign) = Data.Of<ScriptObject>()
            .First(d => Data.Set.TryGet<ScriptRecord>(d.Object.Plays) is { Mode: ScriptMode.Sign });
        var map = LoadedMap.Activate(record, Worlds.Chunk(), trek.Game.Flags, trek.Game.Memory, Kinds.Container, trek.Game.Party, new Lcg());

        ((IMapObjectHost)trek).StartScript(map, sign);
        Assert.NotNull(trek.Conversation);
        Assert.True(host.ConversationChanges > 0);

        var time = trek.Game.Clock.Time;
        var timers = trek.Wanderers.All.Select(w => w.Timer).ToList();
        for (var i = 0; i < 10; i++)
            Assert.Equal(TrekStep.Ran, trek.Tick(NotRead));
        Assert.Equal(time, trek.Game.Clock.Time);
        Assert.Equal(timers, trek.Wanderers.All.Select(w => w.Timer));
    }

    [Fact]
    public void AScriptObjectsConversationShowsInTheBoxAndEnds()
    {
        // The Erromon library's unfinished book, the base game's one script object with a conversation.
        var (trek, host) = Start();
        var (_, record, book) = Data.Of<ScriptObject>()
            .Single(d => Data.Set.TryGet<ScriptRecord>(d.Object.Plays) is { Mode: ScriptMode.Conversation });
        Assert.Equal("aidyn:script/0x03E2", book.Plays.ToString());
        var map = LoadedMap.Activate(record, Worlds.Chunk(), trek.Game.Flags, trek.Game.Memory, Kinds.Container, trek.Game.Party, new Lcg());

        ((IMapObjectHost)trek).StartScript(map, book);
        Assert.Equal("Hey, dude, this dialog isn't BORGED yet", trek.Conversation?.Runner.Page?.Line.Text);
        for (var i = 0; i < 10 && trek.Conversation is not null; i++)
        {
            trek.Press(MenuAction.Accept);
            trek.Tick(Still);
        }
        Assert.Null(trek.Conversation);
    }

    [Fact]
    public void CrossingIntoAnotherChunkAgesWhatMapObjectsRemember()
    {
        var (trek, _) = Start();
        var memory = trek.Game.Memory.Remember(new Memory(Ids.MapObject(0, "H08", 0), MemoryKind.Opened), 0);
        trek.Tick(Still);
        Assert.Equal(BattleData.Memory.Opened, memory.Lifetime);

        var next = trek.Chunks.Find("I09")!;
        trek.Player.Sphere.Position = trek.Chunks.Origin(next) + new Vector3(16, trek.Player.Sphere.Position.Y, 2);
        trek.Tick(Still);
        Assert.Equal(BattleData.Memory.Opened - 1, memory.Lifetime);
        trek.Tick(Still);
        Assert.Equal(BattleData.Memory.Opened - 1, memory.Lifetime);
    }

    [Fact]
    public void ACueFadesTrekOutThenItsWorldGoesForTheCutSceneAndComesBackAfter()
    {
        var (trek, _) = Start();
        var (id, map, dialogue) = Data.Of<ScriptObject>()
            .First(d => Data.Set.TryGet<ScriptRecord>(d.Object.Plays) is { Mode: ScriptMode.Cutscene } && d.Object.Stage is not null);
        var script = Data.Set.Get<ScriptRecord>(dialogue.Plays);

        trek.Cue(script, new ScriptStart(dialogue.Marks, id), dialogue.Stage!.Value);
        var ticks = 0;
        while (trek.Tick(NotRead) == TrekStep.Ran)
            Assert.InRange(++ticks, 1, 60);
        // 1/30 a tick down to black, then three frames there; the tick the fade ends, the cut-scene takes over.
        Assert.InRange(ticks, 30 + 6 - 1, 31 + 6 - 1);
        Assert.Equal(0, trek.Brightness);

        var cued = trek.BeginCutScene();
        Assert.Equal(script, cued.Script);
        Assert.Null(trek.Cued);
        Assert.Empty(trek.Chunks.All);
        Assert.Equal(0, trek.Chunks.World.Count);
        Assert.Empty(trek.Wanderers.All);

        trek.Resume();
        Assert.Equal(Around(trek.Chunks, trek.Chunks.Find("I08")!), trek.Chunks.All.Count());
        Assert.NotEmpty(trek.Wanderers.All);
        Assert.True(trek.CutSceneFade.Fading);
        Assert.Equal(0, trek.Brightness);
    }

    [Fact]
    public void TheRainFallsOnThroughACutSceneAndTreksWorldBuiltAgain()
    {
        var particles = new ParticleHead(new Lcg());
        var (trek, _) = Start("M07", 40, 55, particles: particles);
        var weather = trek.Game.Weather!;
        weather.Force(WeatherKind.Precipitation, Precipitation.Rain, 0.9f);
        weather.FallIntensity = 0.05f;
        for (var i = 0; i < 60; i++)
        {
            trek.Tick(Still);
            particles.Step();
        }
        Assert.True(trek.Zone.WeatherSounds.RainPlaying && weather.SkyOverridden && weather.Emitting);
        var loops = weather.RainLoopStarts;
        var (id, _, dialogue) = Data.Of<ScriptObject>()
            .First(d => Data.Set.TryGet<ScriptRecord>(d.Object.Plays) is { Mode: ScriptMode.Cutscene } && d.Object.Stage is not null);
        trek.Cue(Data.Set.Get<ScriptRecord>(dialogue.Plays), new ScriptStart(dialogue.Marks, id), dialogue.Stage!.Value);
        while (trek.Tick(Still) == TrekStep.Ran)
            particles.Step();
        var before = weather.FallIntensity;

        // Trek's world goes for the stage: the pair with it, but what falls, the rain sky and the loop carry on.
        trek.BeginCutScene();
        Assert.Equal(0, particles.EmittersInUse);
        Assert.False(weather.Emitting);
        Assert.True(weather.WantsRainSky && weather.SkyOverridden && trek.Zone.WeatherSounds.RainPlaying);
        Assert.Equal(before, weather.FallIntensity);
        // The stage's ticks, under an outdoor sky.
        for (var i = 0; i < 30; i++)
            trek.Zone.StepWeather(true, null);
        Assert.Equal(before + 30f / 300, weather.FallIntensity, 1e-5f);

        // And back in trek, a new pair about the player, the loop never restarted.
        trek.Resume();
        Assert.True(weather.WantsRainSky && trek.Zone.WeatherSounds.RainPlaying);
        trek.Tick(Still);
        Assert.True(weather.Emitting);
        Assert.NotNull(trek.Zone.Precipitation!.Drops);
        Assert.Equal(loops, weather.RainLoopStarts);
        Assert.True(weather.FallIntensity > before + 30f / 300);
    }

    [Fact]
    public void TheMinimapShowsThePlayersPieceLargeWithThePortraitsUpAndSmallWhenHeMoves()
    {
        // Gwernia castle's M05, a corridor (image 0x97, 41 × 12, at (10, 49) in its plan), where the user's captures stood.
        var (trek, _) = Start("M05", 50, 50, mapSet: 4);
        var drawing = new TrekHudDrawing(trek.Game, trek.Hud);
        for (var i = 0; i < 4; i++)
            trek.Tick(Still);
        var minimap = trek.Hud.Minimap;
        Assert.True(minimap.Showing);
        var gwernia = Data.Set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 4));
        Assert.Equal(RecordId.Hex(RecordTypes.Image, 0x97), minimap.Record!.Sections[minimap.Section!.Value].Image);
        Assert.True(trek.Game.Minimaps.IsSeen(gwernia, minimap.Section.Value));
        // Seeing it is saved, and the pieces seen from the start aren't.
        var save = trek.Game.Save();
        Assert.Equal([minimap.Section.Value], save.Minimaps.Single(m => m.MapSet == gwernia.Id).Seen.Except(
            minimap.Record.Sections.Select((s, i) => (s, i)).Where(p => p.s.Seen).Select(p => p.i)));
        Assert.True(GameState.Load(Data.Set, HBHT.Plugins.Saves.SaveFile.Parse(HBHT.Plugins.Saves.SaveFile.Serialize(save))).Minimaps
            .IsSeen(gwernia, minimap.Section.Value));
        Assert.Equal((187f, 101f), Piece());

        // Moving lowers the portraits and shrinks the minimap over 14 frames, the piece centred in the small box.
        trek.Tick(() => new PlayerInput(new Vector2(0, 0.3f)));
        for (var i = 0; i < 2 * 14 + 2; i++)
            trek.Tick(Still);
        Assert.False(trek.Hud.Raised);
        Assert.Equal((247f, 187f), Piece());

        // B raises them again.
        trek.PressB();
        Assert.True(trek.Hud.Raised);

        (float, float) Piece()
        {
            drawing.CatchUp();
            return drawing.Draw(Vector2.UnitY, 1).Where(s => s.Image == RecordId.Hex(RecordTypes.Image, 0x97)).Select(s => (s.X, s.Y)).Single();
        }
    }

    [Fact]
    public void TheCompassShowsOutdoorsAndNoMinimapLoadsThere()
    {
        var (trek, _) = Start();
        for (var i = 0; i < 4; i++)
            trek.Tick(Still);
        Assert.Null(trek.Hud.Minimap.Record);
        Assert.True(trek.Hud.Outdoors);
        var drawing = new TrekHudDrawing(trek.Game, trek.Hud);
        drawing.CatchUp();
        var sprites = drawing.Draw(new Vector2(0, -1), 1).ToList();
        Assert.Contains(sprites, s => s.Image == HBHT.Core.Ui.Compass.North);
        Assert.Contains(sprites, s => s.Image == HBHT.Core.Ui.Sundial.Rays);
        Assert.Contains(sprites, s => s.Image == HBHT.Core.Ui.Sundial.SunGlow);

        // Walking into a cave hides the sun and moon, and out shows them. Trek starting in a cave, as on loading there,
        // leaves them hidden, where the original showed them until the player left and came back.
        trek.Hud.Arrive(false);
        Assert.False(trek.Hud.SunAndMoon);
        trek.Hud.Start();
        Assert.False(trek.Hud.SunAndMoon);
        trek.Hud.Arrive(true);
        Assert.True(trek.Hud.SunAndMoon);

        // On a 16:9 screen of 360 lines, the sundial keeps its place from the bottom left and the compass's ring from
        // the bottom right; the portraits' frames stay centred.
        var wide = drawing.Draw(new Vector2(0, -1), 1, 640, 360).ToList();
        Assert.Equal((19f, 289f), wide.Where(s => s.Image == HBHT.Core.Ui.Sundial.Ring).Select(s => (s.X, s.Y)).First());
        Assert.Equal((561f, 289f), wide.Where(s => s.Image == HBHT.Core.Ui.Sundial.Ring).Select(s => (s.X, s.Y)).Last());
        for (var i = 0; i < 2 * 14; i++)
            trek.Tick(Still);
        drawing.CatchUp();
        Assert.Equal(244f, drawing.Draw(new Vector2(0, -1), 1, 640, 360).First(s => s.Image == HBHT.Core.Ui.PartyPortraits.Frame).X);
    }

    /// <summary>
    /// The Jundar gate in P24 (object 1, a ChangeCollision trigger on flag 480, which the riddle's cut-scene sets) holds the
    /// player back until the riddle is solved, then lets him walk through to the desert: O24's copy of the gate's wall, where
    /// the chunks overlap, opens with P24's toggles.
    /// </summary>
    [Fact]
    public void TheJundarGateLetsThePlayerThroughOnceItsRiddleIsSolved()
    {
        var (trek, _) = Start("P24", 3.9f, 70f);
        trek.PlayerAnimation = new SteadyMotion(0.1f);
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        Assert.Equal(Ids.Chunk(0, "P24"), map.Record.Id);
        float Walk(int ticks)
        {
            // Down on the stick, away from the camera behind him, is south through the gate.
            for (var i = 0; i < ticks; i++)
            {
                if (trek.Use.Popup is not null)
                    trek.Use.Accept();
                trek.Tick(() => new PlayerInput(new Vector2(0, -1)));
            }
            return (trek.Player.Sphere.Position - map.Origin).Z;
        }

        // The gate's walls are at z 74.1 and 75.4; the passage runs between them to the desert at 76.8.
        Assert.InRange(Walk(300), 73.5f, 74);
        trek.Game.Flags.Set(Flag(480), true);
        Assert.True(Walk(120) > 77);
    }

    /// <summary>
    /// Trek in Gwernia with the player standing on a door to another map set that A reaches alone, with nothing to stop it.
    /// </summary>
    private (TrekLoop Trek, LoadedMap Map, TeleporterObject Door) StartOnADoor()
    {
        var (trek, _) = Start("M07", 40, 55);
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        var door = map.Objects.OfType<TeleporterObject>().First(t => t.LockLevel == 0 && t.TrapLevel == 0 && t.Found is null
            && TeleportArrival.For(Data.Set, t) is { } a && a.Set.Id != Overworld
            && trek.Use.Reach(map, t.Position, trek.Player.Heading, trek.Player.Sphere.Radius) == t);
        trek.Player.Sphere.Position = map.Origin + door.Position;
        return (trek, map, door);
    }

    /// <summary>
    /// A on a door the player reaches alone asks for his animation for it (request 19), which 1.0 asks for only when A weighed
    /// more than one object: it's used at once, as in 1.0, the animation plays under the fade out, and he comes through standing,
    /// his actor back in its idle state.
    /// </summary>
    [Fact]
    public void ADoorAsksForThePlayersAnimationUntilHeComesThroughStanding()
    {
        var (trek, _, _) = StartOnADoor();
        var motion = new StatesOf(91);
        trek.PlayerAnimation = motion;
        Assert.Equal(PressOutcome.Used, trek.Press(MenuAction.Accept));
        Assert.True(trek.Teleporting);
        Assert.Null(trek.Using);
        for (var i = 0; i < 7; i++)
        {
            trek.Tick(NotRead);
            Assert.Equal(Body.UseTeleporter, trek.Player.Request);
        }
        Assert.Equal(0, motion.Restarts);
        // Through the door, at black.
        trek.Tick(NotRead);
        Assert.False(trek.Teleporting);
        Assert.Equal(1, motion.Restarts);
        Assert.Null(trek.Player.Latched);
        for (var i = 0; i < 14; i++)
        {
            trek.Tick(NotRead);
            Assert.Equal(Body.Idle, trek.Player.Request);
        }
        trek.Tick(Still);
        Assert.False(trek.TeleportFade.Fading);
        Assert.Equal(1, motion.Restarts);
    }

    /// <summary>
    /// A on a locked chest the player reaches alone asks for his animation for opening it (request 11), which plays once while the
    /// lock's popup is up: on its last frame he's asked to stand again, so the tick that plays it ends standing.
    /// </summary>
    [Fact]
    public void ALockedChestPlaysThePlayersAnimationOnceUnderItsPopup()
    {
        var (trek, _) = Start("J09", 60, 40);
        var map = trek.Chunks.MapAt(trek.Player.Sphere.Position)!;
        var chest = map.Objects.OfType<ContainerObject>().First(c => c.LockLevel != 0 && c.TrapLevel == 0
            && trek.Use.Reach(map, c.Position, trek.Player.Heading, trek.Player.Sphere.Radius) == c);
        trek.Player.Sphere.Position = map.Origin + chest.Position;
        trek.PlayerAnimation = new StatesOf(20);

        Assert.Equal(PressOutcome.Used, trek.Press(MenuAction.Accept));
        Assert.NotNull(trek.Use.Popup);
        for (var i = 0; i < 19; i++)
        {
            trek.Tick(NotRead);
            Assert.Equal(Body.OpenContainer, trek.Player.Request);
        }
        for (var i = 0; i < 31; i++)
        {
            trek.Tick(NotRead);
            Assert.Equal(Body.Idle, trek.Player.Request);
        }
        Assert.NotNull(trek.Use.Popup);
    }

    /// <summary>An actor whose every request enters a state of a set length, which plays out before the next.</summary>
    private sealed class StatesOf(int length) : IActorMotion
    {
        private int _request = -1;

        public int StateLength => length;

        public int Frame { get; private set; }

        public bool Entered { get; private set; }

        /// <summary>How many times it has been put back in its initial state.</summary>
        public int Restarts { get; private set; }

        public void Restart() => (Frame, Restarts) = (1, Restarts + 1);

        public float Tick(int request)
        {
            Entered = Frame >= length || _request < 0;
            if (Entered)
                (_request, Frame) = (request, 1);
            else
                Frame++;
            return 0;
        }
    }

    /// <summary>
    /// A mod's leader whose teleport strike is 0.5 uses a door at half his animation for it, once his actor has entered a state
    /// for the request, with the controls dead meanwhile; A and Start do nothing till then.
    /// </summary>
    [Fact]
    public void ALeadersTeleporterStrikeTimesTheDoorByItsAnimation()
    {
        var (trek, _, door) = StartOnADoor();
        trek.PlayerLook = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x25F9), 0.5f, 1, 1, Strikes: new Dictionary<RecordId, float> { [Requests.Id(EntityBody.UseTeleporterRequest)] = 0.5f });
        var motion = new StatesOf(20);
        trek.PlayerAnimation = motion;
        // The state he's in plays out first: 5 frames of idling are left.
        for (var i = 0; i < 15; i++)
            motion.Tick(Body.Idle);

        Assert.Equal(PressOutcome.Used, trek.Press(MenuAction.Accept));
        Assert.Same(door, trek.Using);
        Assert.False(trek.Teleporting);
        Assert.Equal(PressOutcome.Ignored, trek.Press(MenuAction.Accept));
        Assert.Equal(PressOutcome.Ignored, trek.Press(MenuAction.Start));
        var ticks = 0;
        while (!trek.Teleporting)
        {
            Assert.True(++ticks < 60, "The door was never used.");
            trek.Tick(NotRead);
            Assert.Equal(Body.UseTeleporter, trek.Player.Request);
        }
        // 5 ticks finishing the idle, then frames 1 to 10 of the new state.
        Assert.Equal(15, ticks);
        Assert.Equal(10, motion.Frame);
        Assert.Null(trek.Using);
    }

    /// <summary>
    /// At a faster pace a tick of the game can play two of his actor's ticks. One whose first entered the state for the door, or
    /// played its last frame, went unseen when only the second was read: the door was never used, the latch never went, and the
    /// animation looped with the controls dead. Each is read now, and the rest of a tick after the last frame stands.
    /// </summary>
    [Fact]
    public void AFasterPaceStillUsesTheDoorAndLetsTheAnimationGo()
    {
        var (trek, _, door) = StartOnADoor();
        trek.PlayerLook = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x25F9), 0.5f, 1, 1, Strikes: new Dictionary<RecordId, float> { [Requests.Id(EntityBody.UseTeleporterRequest)] = 0.5f });
        var motion = new StatesOf(20);
        trek.PlayerAnimation = motion;
        trek.Player.Pace = 2;
        // 6 frames of idling are left: the state for the door is entered on the first of a pair of the actor's ticks.
        for (var i = 0; i < 14; i++)
            motion.Tick(Body.Idle);

        Assert.Equal(PressOutcome.Used, trek.Press(MenuAction.Accept));
        Assert.Same(door, trek.Using);
        var ticks = 0;
        while (!trek.Teleporting)
        {
            Assert.True(++ticks < 60, "The door was never used.");
            trek.Tick(NotRead);
        }
        Assert.Null(trek.Using);
        // The animation plays out once, and he stands.
        while (trek.Player.Latched is not null)
        {
            Assert.True(++ticks < 60, "The animation for the door never let go.");
            trek.Tick(NotRead);
        }
        Assert.Equal(Body.Idle, trek.Player.Body.Request);
    }
}
