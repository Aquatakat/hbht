using System.Text.Json.Nodes;
using System.Numerics;
using HBHT.Core.Cinematics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A composed shot's cast on the timeline (docs/systems/editor.md#a-composed-shots-cast): their rows, dragging what's on them, and each edit. What needs actors with animations is in Rom.Tests.</summary>
public sealed class ShotCastTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Pier = RecordId.Parse("aidyn:shot/7"), Talk = RecordId.Parse("aidyn:request/4"), Stone = RecordId.Parse("aidyn:item/0x0701");

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:entity/0x0001", "name": "Ada Fell" }, { "id": "aidyn:entity/0x0002", "name": "Bo" },
          { "id": "aidyn:request/4", "label": "Talk" }, { "id": "aidyn:item/0x0701", "name": "Stone", "kind": "Weapon" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [ { "shot": "aidyn:shot/7", "length": 303 } ] },
          { "id": "aidyn:cinematic/1", "name": "The Other", "done": "aidyn:flag/1", "shots": [ { "shot": "aidyn:shot/7", "length": 200 } ] },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "scene": "aidyn:scene/0x0001" },
            "cast": [
              { "key": "ada", "entity": "aidyn:entity/0x0001", "path": [ { "tick": 1, "position": [0, 0, 0] }, { "tick": 60, "position": [3, 0, 0] }, { "tick": 90, "facing": [0, 0, 1] }, { "tick": 400, "position": [9, 0, 0] } ],
                "cues": [ { "tick": 100, "request": "aidyn:request/4" }, { "tick": 150, "request": "aidyn:request/4", "mode": "Held" } ], "holds": [ { "tick": 20, "item": "aidyn:item/0x0701" }, { "tick": 200 } ] },
              { "key": "friend", "entity": "hbht:who/companion/1", "path": [ { "tick": 1, "position": [1, 0, 0] } ] } ],
            "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aimAt": "ada" }, { "tick": 60, "aimAt": "friend" }, { "tick": 120, "aimAt": "ada" } ] } }
        ]
        """;

    public ShotCastTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static ShotRecord Shot(ModSession s, RecordId? id = null) => s.Plugins.Get<ShotRecord>(id ?? Pier);

    private static ShotMember Of(ModSession s, string who) => Shot(s).Cast.Single(m => m.Key == who);

    private static CinematicLanes Lanes(ModSession s, ShotRecord? shot = null, int most = 0)
    {
        var timeline = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(Reel), "Brian");
        var lanes = new CinematicLanes();
        lanes.SetWidth(1000);
        Show(s, lanes, timeline, shot ?? Shot(s), most);
        return lanes;
    }

    private static void Show(ModSession s, CinematicLanes lanes, CinematicTimeline timeline, ShotRecord shot, int most = 0) =>
        lanes.Show(timeline, new ShotKeys(shot, 0, timeline.Shots[0].Drawn, _ => true), new ShotCast(s.Plugins, shot, 0, timeline.Shots[0].Drawn, ScriptCast.Of(new ScriptRunnerTests.World())), most);

    private static CinematicPick On(string who, ShotCastPart part, int tick) => new(CinematicLane.Cast, 0, tick, who, part);

    /// <summary>An edit is one step and gives a shot the game reads, and undoing it leaves every record as it was.</summary>
    private static void IsOneStep(ModSession s, Action edit)
    {
        string All() => string.Join("\n", new[] { RecordTypes.Cinematic, RecordTypes.Shot }.SelectMany(s.Plugins.IdsOf).Select(id => s.Plugins.GetJson(id)!.ToJsonString()).Order(StringComparer.Ordinal));
        var (was, steps) = (All(), 0);
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit();
        s.Changed -= Count;
        var now = All();
        Assert.Equal(1, steps);
        Assert.NotEqual(was, now);
        Assert.NotNull(Shot(s));
        s.Undo();
        Assert.Equal(was, All());
        s.Redo();
        Assert.Equal(now, All());
    }

    // ---- Their rows ----------------------------------------------------------------------------------------------------------------

    /// <summary>However many there are, the lanes under them stay in sight, whoever's chosen has their row open and seen, and each is to be got to.</summary>
    [Fact]
    public void ALargeCastDoesntBuryTheRest()
    {
        var s = Session();
        var crowd = Shot(s) with { Cast = [.. Enumerable.Range(0, 30).Select(i => new ShotMember($"m{i}", [new ShotPathKey(1, new Vector3(i, 0, 0))], RecordId.Parse("aidyn:entity/0x0002")))] };
        var lanes = Lanes(s, crowd);
        Assert.True(lanes.HeightOf(CinematicLane.Cast) <= CinematicLanes.CastMost);
        Assert.Equal(lanes.TopOf(CinematicLane.Cast) + lanes.HeightOf(CinematicLane.Cast) + CinematicLanes.Gap, lanes.TopOf(CinematicLane.Captions));
        foreach (var who in new[] { "m17", "m0", "m29", "m28", "m3" })
        {
            lanes.Open(who);
            var row = Assert.Single(lanes.Rows, r => r.IsOpen);
            Assert.Equal(who, row.Who);
            Assert.All(lanes.Rows, r => Assert.True(r.Y >= lanes.TopOf(CinematicLane.Cast) && r.Y + r.High <= lanes.TopOf(CinematicLane.Captions)));
            Assert.Equal(30, lanes.Hidden.Over + lanes.Rows.Count + lanes.Hidden.Under);
        }
        // With little room it's only the open one, and the rest are to be got to still.
        Assert.True(lanes.SetCastRoom(20));
        Assert.Equal((CinematicLanes.OpenHigh, "m3"), (lanes.HeightOf(CinematicLane.Cast), Assert.Single(lanes.Rows).Who));
        Assert.False(lanes.SetCastRoom(CinematicLanes.OpenHigh + 3));
        Assert.True(lanes.SetCastRoom(1000));
        while (lanes.ScrollCast(-1))
        {
        }
        var seen = lanes.Rows.Select(r => r.Who).ToHashSet();
        while (lanes.ScrollCast(1))
            seen.UnionWith(lanes.Rows.Select(r => r.Who));
        Assert.Equal(30, seen.Count);
        Assert.Equal(0, lanes.Hidden.Under);
    }

    /// <summary>The lanes under the cast stay where they are as one shot's cast makes way for another's.</summary>
    [Fact]
    public void ItsRoomIsTheLargestCasts()
    {
        var s = Session();
        Assert.Equal(Lanes(s, Shot(s) with { Cast = [] }, most: 2).TopOf(CinematicLane.Captions), Lanes(s, most: 2).TopOf(CinematicLane.Captions));
    }

    [Fact]
    public void WhatsOnARowIsFoundWhereItsDrawn()
    {
        var s = Session();
        var lanes = Lanes(s);
        foreach (var bar in lanes.Bars.Where(b => b.Pick.Lane == CinematicLane.Cast && b.Pick.Who == "ada"))
        {
            var (x, y, width, high) = lanes.PlaceOf(bar);
            var hit = lanes.At(x + Math.Min(width / 2, 4), y + high / 2);
            Assert.Equal((bar.Pick, "ada"), (hit.Bar?.Pick, hit.Who));
        }
        var row = lanes.Rows.Single(r => r.Who == "friend");
        Assert.Equal((CinematicLane.Cast, "friend"), (lanes.At(900, row.Y + 2).Lane, lanes.At(900, row.Y + 2).Who));
    }

    [Fact]
    public void WhatsHeldLastsTillTheNext()
    {
        var lane = Lanes(Session()).Cast!.Of("ada")!;
        Assert.Equal([(20, 200), (200, 301)], lane.Holds.Select(h => (h.Tick, h.End)));
        Assert.Equal([false, false, false, true], lane.Marks.Select(m => m.IsPast));
    }

    /// <summary>A hold's size is of that thing that time: another taken up there keeps it, and putting it away leaves none behind.</summary>
    [Fact]
    public void TheSizeOfWhatsHeldGoesWithIt()
    {
        var record = JsonNode.Parse("""{ "cast": [ { "key": "ada", "path": [], "holds": [ { "tick": 20, "item": "aidyn:item/0x0701", "scale": 1.5 } ] } ] }""")!.AsObject();
        ShotEdits.SetHold(record, "ada", 20, null);
        Assert.Equal("""{"tick":20}""", record["cast"]![0]!["holds"]![0]!.ToJsonString());
    }

    /// <summary>Someone who waits somewhere is moved whole, and those who go with them are by where they are then.</summary>
    [Fact]
    public void WhoeverWaitsIsMovedWhole()
    {
        var s = Session();
        ShotPathKey At(int tick, float x) => new(tick, new Vector3(x, 0, 0));
        var shot = Shot(s) with { Cast = [new ShotMember("a", [At(1, 0), At(40, 0), new ShotPathKey(50, Facing: Vector3.UnitX), At(120, 3)], RecordId.Parse("aidyn:entity/0x0001")), new ShotMember("b", [At(1, 5), At(40, 5), At(90, 8)], RecordId.Parse("aidyn:entity/0x0002"))] };
        var cast = Lanes(s, shot).Cast!;
        Assert.Equal([1, 40], cast.Of("a")!.StandsBy(40));
        Assert.Equal([120], cast.Of("a")!.StandsBy(120));
        Assert.Equal([("a", 1), ("b", 1), ("b", 40)], cast.MovedWith("a", 40, ["a", "b"]));
        Assert.Equal([("b", 90)], cast.MovedWith("a", 120, ["a", "b"]));
        Assert.Empty(cast.MovedWith("a", 120, ["a"]));
    }

    // ---- Dragging ---------------------------------------------------------------------------------------------------------------------

    /// <summary>Something that's dragged snaps to what else there is, never lands on another of its own list, and stays among the shot's pictures.</summary>
    [Fact]
    public void ADragSnapsAndKeepsClear()
    {
        var s = Session();
        var lanes = Lanes(s);
        CinematicDrag Drag(ShotCastPart part, int tick, int by, bool snaps)
        {
            var (x, y, width, high) = lanes.PlaceOf(lanes.BarOf(On("ada", part, tick))!.Value);
            var from = x + Math.Min(width / 2, 4);
            var drag = new CinematicDrag(lanes, lanes.At(from, y + high / 2, On("ada", part, tick)), from, playhead: 0);
            drag.To(lanes, from + (float)(by * lanes.Zoom), snaps);
            return drag;
        }

        // The camera has a key at 120.
        var near = Drag(ShotCastPart.Cue, 100, 19, snaps: true);
        Assert.Equal((120, true, true), (near.KeyTick, near.On is not null, near.IsChange));
        var onto = Drag(ShotCastPart.Cue, 100, 50, snaps: false);
        Assert.Equal((149, true), (onto.KeyTick, onto.IsBeside));
        Assert.Equal(lanes.Cast!.Last, Drag(ShotCastPart.Cue, 100, 2000, snaps: false).KeyTick);
        Assert.Equal(2, Drag(ShotCastPart.Mark, 60, -500, snaps: false).KeyTick);
    }

    // ---- Edits ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SomeonesPutInUnderANameOfTheirOwn()
    {
        var s = Session();
        var own = new ShotEdits(s, Pier, new ShotUse(Reel, 0));
        IsOneStep(s, () => Assert.Equal("bo", own.Add(RecordId.Parse("aidyn:entity/0x0002"), new Vector3(1, 0, 2), new Vector2(0, -2))));
        var shot = own.Shot;
        Assert.Equal("mm", shot.Namespace);
        var bo = Shot(s, shot).Cast[^1];
        Assert.Equal((RecordId.Parse("aidyn:entity/0x0002"), new Vector3(1, 0, 2), new Vector3(0, 0, -1)), (bo.Entity, bo.Path[0].Position, bo.Path[0].Facing));
        Assert.Equal("bo_2", new ShotEdits(s, shot).Add(RecordId.Parse("aidyn:entity/0x0002"), default, Vector2.UnitX));
        Assert.Equal("leader", new ShotEdits(s, shot).Add(RecordId.Parse("hbht:who/leader"), default, Vector2.UnitX));
        // The one that The Other plays has nobody new.
        Assert.Equal(["ada", "friend"], Shot(s).Cast.Select(m => m.Key));
        // In a record that isn't the mod's, the name's in the mod's namespace.
        Assert.Equal("mm:bo", new ShotEdits(s, Pier).Add(RecordId.Parse("aidyn:entity/0x0002"), default, Vector2.UnitX));
    }

    /// <summary>The camera's aims at someone are at them still under another name, whether it's given on the timeline or in the fields.</summary>
    [Fact]
    public void TheAimFollowsAName()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier, new ShotUse(Reel, 0));
        IsOneStep(s, () => Assert.Equal("the_keeper", edits.Rename("ada", "The Keeper")));
        Assert.Equal(["the_keeper", "friend", "the_keeper"], Shot(s, edits.Shot).Camera.Path.Select(k => k.AimAt));
        var again = new ShotEdits(s, edits.Shot);
        Assert.Throws<ModEditException>(() => again.Rename("the_keeper", "friend"));
        Assert.Throws<ModEditException>(() => again.Rename("the_keeper", "!!"));

        var form = new RecordForm(s, edits.Shot);
        form.Rename(ShotEdits.PathOf("the_keeper", ShotCastPart.Member, 0), "warden");
        Assert.Equal(["warden", "friend", "warden"], Shot(s, edits.Shot).Camera.Path.Select(k => k.AimAt));
        // Someone the base put there is what other mods change them by.
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).Rename("ada", "keeper"));
    }

    [Fact]
    public void TakingSomeoneOutLeavesTheCameraWhereItLooked()
    {
        var s = Session();
        Assert.Equal("0.02 s and 2.0 s", ShotCast.AimedAt(Shot(s).Camera, "ada"));
        IsOneStep(s, () => new ShotEdits(s, Pier).TakeOut(["ada"], (who, tick) => new Vector3(tick, 1.5f, 0)));
        Assert.Equal(["friend"], Shot(s).Cast.Select(m => m.Key));
        Assert.Equal([(null, new Vector3(1, 1.5f, 0)), ("friend", null), (null, new Vector3(120, 1.5f, 0))], Shot(s).Camera.Path.Select(k => (k.AimAt, k.Aim)));
    }

    /// <summary>Whoever looks at someone goes on doing so under another name, looks where they were once they're gone, and does so as much later as their own walk is longer.</summary>
    [Fact]
    public void LooksFollowANameAndAWalk()
    {
        var s = Session();
        s.Edit("Look", mod => mod.Change(Pier, r => r["cast"]![0]!["looks"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["tick"] = 30, ["at"] = "friend" }, new System.Text.Json.Nodes.JsonObject { ["tick"] = 80, ["at"] = "friend", ["tilt"] = 5 })));
        var record = s.Plugins.GetJson(Pier)!.DeepClone().AsObject();
        HBHT.Plugins.Forms.ShotNames.Follow(record, "friend", "pal");
        Assert.All(record["cast"]![0]!["looks"]!.AsArray(), l => Assert.Equal("pal", (string?)l!["at"]));
        ShotEdits.SetPace(record, "ada", new ShotWalk(1, 60, 3, 2, 1, 3), 100);
        Assert.Equal([30, 120], record["cast"]![0]!["looks"]!.AsArray().Select(l => (int)l!["tick"]!));
        IsOneStep(s, () => new ShotEdits(s, Pier).TakeOut(["friend"], (who, tick) => new Vector3(tick, 1.5f, 0)));
        Assert.Equal([new ShotLook(30, Position: new Vector3(30, 1.5f, 0)), new ShotLook(80, Position: new Vector3(80, 1.5f, 0), Tilt: 5)], Of(s, "ada").Looks!);
    }

    [Fact]
    public void WhatsOnALaneIsMovedCopiedAndTakenOut()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        IsOneStep(s, () => edits.Move("ada", ShotCastPart.Cue, 100, 130));
        IsOneStep(s, () => edits.Copy("ada", ShotCastPart.Mark, 60, 240));
        IsOneStep(s, () => edits.Remove("ada", ShotCastPart.Hold, 20));
        IsOneStep(s, () => edits.Put([new ShotPut("ada", 60, new Vector3(4, 0, 1)), new ShotPut("friend", 1, new Vector3(5, 0, 1))]));
        IsOneStep(s, () => edits.Turn([new ShotTurn("ada", 60, new Vector2(3, 0))]));
        IsOneStep(s, () => edits.SetWay("ada", 60, ShotKeyWay.Cut));
        IsOneStep(s, () => edits.SetCue("ada", 10, Talk, ShotCueMode.Repeated));
        IsOneStep(s, () => edits.SetMode("ada", 10, ShotCueMode.Held));
        IsOneStep(s, () => edits.SetHold("friend", 30, Stone));
        IsOneStep(s, () => edits.SetHold("friend", 50, null));
        var (ada, friend) = (Of(s, "ada"), Of(s, "friend"));
        Assert.Equal([1, 60, 90, 240, 400], ada.Path.Select(k => k.Tick).Order());
        Assert.Equal(new ShotPathKey(60, new Vector3(4, 0, 1), Vector3.UnitX, Cut: true), ada.Path.Single(k => k.Tick == 60));
        Assert.Equal([new ShotCue(10, Talk, Mode: ShotCueMode.Held), new ShotCue(130, Talk), new ShotCue(150, Talk, Mode: ShotCueMode.Held)], ada.Cues!.OrderBy(c => c.Tick));
        Assert.Equal([new ShotHold(200)], ada.Holds!);
        Assert.Equal([new ShotHold(30, Stone), new ShotHold(50)], friend.Holds!);
        Assert.Equal(new Vector3(5, 0, 1), friend.Path[0].Position);
        // What can't be done says why, and changes nothing.
        Assert.Throws<ModEditException>(() => edits.Remove("friend", ShotCastPart.Mark, 1));
        Assert.Throws<ModEditException>(() => edits.Move("ada", ShotCastPart.Mark, 60, 90));
        Assert.Equal(ada, Of(s, "ada"), (a, b) => ShotCast.IsSame(a, b));
    }

    /// <summary>A walk given another length takes what comes after with it, in all of their lists, and leaves what's on the way.</summary>
    [Fact]
    public void AWalksPaceTakesTheRestWithIt()
    {
        var s = Session();
        // 3 at 1.5 a second is two seconds, and the setting off and stopping a quarter of one.
        var walk = new ShotWalk(1, 60, 3, 2, 1.5f, 6.5f);
        Assert.Equal(ShotPace.Between, walk.Fit);
        IsOneStep(s, () => Assert.Equal(136, new ShotEdits(s, Pier).SetPace("ada", walk, walk.Walk)));
        var ada = Of(s, "ada");
        Assert.Equal([1, 136, 166, 476], ada.Path.Select(k => k.Tick).Order());
        Assert.Equal([176, 226], ada.Cues!.Select(c => c.Tick).Order());
        Assert.Equal([20, 276], ada.Holds!.Select(c => c.Tick).Order());
        Assert.Equal(ShotPace.Own, (walk with { To = 136 }).Fit);
        Assert.Equal(1.5f, (walk with { To = 136 }).Pace, 0.01f);
    }

    /// <summary>What a walk takes at a pace is what has it go at that pace, however short it is.</summary>
    [Fact]
    public void ThePaceItsGivenIsThePaceItGoes()
    {
        foreach (var length in new[] { 0.4f, 1, 2.5f, 12 })
        {
            foreach (var rests in new[] { 0, 1, 2 })
            {
                var ticks = ShotWalk.TicksFor(length, 1.4f, rests);
                Assert.InRange(new ShotWalk(0, ticks, length, rests, 1.4f, 4).Pace, 1.3f, 1.5f);
            }
        }
    }

    /// <summary>Whose run is no faster than their walk only walks, and at twice that they're hurried.</summary>
    [Fact]
    public void WhoHasNoRunOfTheirOwnWalks()
    {
        var walk = new ShotWalk(0, ShotWalk.TicksFor(3, 1.8f, 2), 3, 2, 0.9f, 0.9f);
        Assert.Equal((false, false, ShotPace.Fast), (walk.IsRun, walk.HasRun, walk.Fit));
        var other = walk with { Walk = 0.9f, Run = 1.8f };
        Assert.Equal((true, true, ShotPace.Own), (other.IsRun, other.HasRun, other.Fit));
    }

    /// <summary>Turned where they've no mark, they get one that only says which way they face.</summary>
    [Fact]
    public void TurningWhereTheresNoMarkMakesOne()
    {
        var s = Session();
        IsOneStep(s, () => new ShotEdits(s, Pier).Turn([new ShotTurn("ada", 75, Vector2.UnitX)]));
        Assert.Equal([1, 60, 75, 90, 400], Of(s, "ada").Path.Select(k => k.Tick).Order());
        Assert.Equal(new ShotPathKey(75, Facing: Vector3.UnitX), Of(s, "ada").Path.Single(k => k.Tick == 75));
        IsOneStep(s, () => new ShotEdits(s, Pier).Turn([new ShotTurn("ada", 90, Vector2.UnitX)]));
        Assert.Equal(5, Of(s, "ada").Path.Count);
    }

    /// <summary>Someone goes by who they are, until the shot calls them something else or has two of them.</summary>
    [Fact]
    public void TheyreCalledWhatTellsThemApart()
    {
        var s = Session();
        string Name(string key, params string[] keys) => ShotCast.NameOf(s.Catalog, [.. keys.Select(k => new ShotMember(k, [], RecordId.Parse("aidyn:entity/0x0002")))], key);
        Assert.Equal("Bo", Name("bo", "bo"));
        Assert.Equal("Bo", Name("mm:bo", "mm:bo"));
        Assert.Equal("guest", Name("guest", "guest"));
        Assert.Equal("bo_2", Name("bo_2", "bo", "bo_2"));
    }

    [Fact]
    public void AMarkIsTurnedAsAskedAndByFifteens()
    {
        Assert.Equal(new Vector2(1, 0), ShotCastMove.Turned(Vector3.Zero, new Vector3(4, 9, 0)));
        Assert.Null(ShotCastMove.Turned(Vector3.Zero, Vector3.Zero));
        var way = ShotCastMove.Turned(Vector3.Zero, new Vector3(1, 0, 2.05f), 15)!.Value;
        Assert.Equal(30, MathF.Atan2(way.X, way.Y) * 180 / MathF.PI, 0.01f);
        Assert.True(Vector2.Distance(Vector2.UnitX, ShotCastMove.Turned(Vector2.UnitY, 90)) < 1e-5f);
    }
}
