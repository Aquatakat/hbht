using System.Text.Json.Nodes;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A cinematic's timeline (docs/systems/editor.md#a-cinematics-timeline): its clock, what's at a point of it, and what each gesture on it does to the record. The base game's own are in Rom.Tests.</summary>
public sealed class CinematicTimelineTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Old = RecordId.Parse("aidyn:cinematic/0"), New = RecordId.Parse("mm:cinematic/mine");

    // The second shot's own caption has the first's last go early, the third has a caption that starts after its end, and a fade the same.
    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Old One", "done": "aidyn:flag/1", "shots": [
            { "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0002", "length": 101, "music": "aidyn:sequence/0x0001", "near": 0.1, "far": 30,
              "captions": [ { "start": 10, "end": 40, "text": "First." }, { "start": 50, "end": 130, "text": "It runs over." } ],
              "fades": [ { "color": "Clear", "start": 0, "length": 20 }, { "color": "White", "start": 80, "length": 20 } ] },
            { "scene": "aidyn:scene/0x0003", "animation": "aidyn:animation/0x0004", "length": 201, "music": "aidyn:sequence/0x0002", "near": 0.1, "far": 30,
              "captions": [ { "start": 20, "end": 60, "text": "Second, {player}." } ], "fades": [ { "color": "Clear", "start": 0, "length": 20 } ] },
            { "scene": "aidyn:scene/0x0005", "animation": "aidyn:animation/0x0006", "length": 101, "music": "aidyn:sequence/0x0003", "near": 1, "far": 60,
              "captions": [ { "start": 120, "end": 150, "text": "Never." } ], "fades": [ { "color": "Black", "start": 150, "length": 20 } ] } ] }
        ]
        """;

    public CinematicTimelineTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static CinematicRecord Read(ModSession s, RecordId id) => CinematicEdits.Read(s.Plugins.GetJson(id))!;

    private static CinematicTimeline Timeline(ModSession s, RecordId? id = null) => new(Read(s, id ?? Old), "Brian");

    private static CinematicPick Caption(int shot, int at) => new(CinematicLane.Captions, shot, at);

    private static CinematicPick Fade(int shot, int at) => new(CinematicLane.Fades, shot, at);

    /// <summary>What the mod's one patch of a record says.</summary>
    private static JsonObject Patch(ModSession s, RecordId id)
    {
        s.Save();
        return JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(Path.Combine(s.PluginsFolder, "mm", "records"), "*.json", SearchOption.AllDirectories).Single())) switch
        {
            JsonArray all => all.OfType<JsonObject>().Single(o => (string?)o["patch"] == id.ToString()),
            var one => (JsonObject)one!,
        };
    }

    // ---- The clock -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void EachShotIsAsLongAsThePlayerTakesOverIt()
    {
        var t = Timeline(Session());

        // A shot of 101 draws times 2 to 99, and the tick after frees it.
        Assert.Equal([new CinematicSpan(0, 99, 98), new CinematicSpan(99, 298, 198), new CinematicSpan(298, 397, 98)], t.Shots);
        Assert.Equal(400, t.Length);
        Assert.True(t.IsWhole);
        Assert.Equal((0, 99, false), (t.At(98)!.Value.Shot, t.At(98)!.Value.Time, t.At(98)!.Value.Drew));
        Assert.Equal((1, 2, true), (t.At(99)!.Value.Shot, t.At(99)!.Value.Time, t.At(99)!.Value.Drew));
        Assert.Equal([0, 0, 1, 2, 2], new[] { 0, 98, 99, 298, 9999 }.Select(t.ShotAt));
    }

    [Fact]
    public void ATimeOfAShotsIsTheTickItComesOn()
    {
        var t = Timeline(Session());

        foreach (var c in t.Captions.Where(c => c.Fault != CinematicFault.Never))
        {
            Assert.Equal(c.First, t.TickAt(c.Shot, t.Cinematic.Shots[c.Shot].Captions[c.At].Start));
            Assert.Equal(t.Cinematic.Shots[c.Shot].Captions[c.At].Start, t.TimeAt(c.Shot, c.First));
        }
        Assert.Equal(0, t.TimeAt(1, t.Shots[1].First));
        // The tick that draws nothing has the last picture's time, so that what's put there shows.
        Assert.Equal(98, t.TimeAt(0, 98));
    }

    [Fact]
    public void WhatNeverShowsAndWhatsCutShortAreTold()
    {
        var t = Timeline(Session());

        Assert.Equal([CinematicFault.None, CinematicFault.Cut, CinematicFault.None, CinematicFault.Never], t.Captions.Select(c => c.Fault));
        // It goes on over the next shot until that one's own comes.
        Assert.Equal((49, 99 + 19, (1, 0)), (t.Captions[1].First, t.Captions[1].End, t.Captions[1].By!.Value));
        Assert.Equal([CinematicFault.None, CinematicFault.None, CinematicFault.None, CinematicFault.Never], t.Fades.Select(f => f.Fault));
    }

    [Fact]
    public void WhatsWrongWithSomethingIsSaidInWords()
    {
        var t = Timeline(Session());

        Assert.Null(t.Says(Caption(0, 0)));
        Assert.Equal("It's cut short after 1.13 s, by “Second, {player}.”.", t.Says(Caption(0, 1)));
        // The third shot's last picture is at 99, and it's set to start at 120.
        Assert.StartsWith("It never shows: it's set to start 0.", t.Says(Caption(2, 0)));
        Assert.StartsWith("It never shows", t.Says(Fade(2, 0)));
        Assert.Equal("1:05.3", CinematicTimeline.Clock(65 * 60 + 18));
    }

    [Fact]
    public void ALengthOfAnySizeIsFollowedOnlySoFar()
    {
        var shot = Read(Session(), Old).Shots[0];
        var t = new CinematicTimeline(Read(Session(), Old) with { Shots = [shot with { Length = int.MaxValue }, shot with { Length = -5 }, shot] }, "Brian");

        Assert.False(t.IsWhole);
        Assert.Equal(CinematicTimeline.Most, t.Length);
        Assert.Equal(3, t.Shots.Count);
    }

    [Fact]
    public void AShotTooShortToDrawAndOneWithNoneAreTakenAsTheyAre()
    {
        var record = Read(Session(), Old);
        var t = new CinematicTimeline(record with { Shots = [record.Shots[0] with { Length = 2 }, record.Shots[1]] }, "Brian");
        Assert.Equal([new CinematicSpan(0, 1, 0), new CinematicSpan(1, 200, 198)], t.Shots);

        var none = new CinematicTimeline(record with { Shots = [] }, "Brian");
        Assert.Empty(none.Shots);
        Assert.Equal((-1, -1), (none.ShotAt(0), none.At(0)!.Value.Shot));
    }

    // ---- What's at a point ------------------------------------------------------------------------------------------------------

    private static CinematicLanes Lanes(CinematicTimeline t, float width = 1000)
    {
        var lanes = new CinematicLanes();
        lanes.SetWidth(width);
        lanes.Show(t);
        return lanes;
    }

    private static CinematicHit On(CinematicLanes lanes, CinematicPick pick, float across)
    {
        var (x, y, width, height) = lanes.PlaceOf(lanes.BarOf(pick)!.Value);
        return lanes.At(x + width * across, y + height / 2);
    }

    [Fact]
    public void ABarIsFoundByItsMiddleAndItsEdges()
    {
        var lanes = Lanes(Timeline(Session()));

        foreach (var bar in lanes.Bars)
        {
            var hit = On(lanes, bar.Pick, bar.Pick.Lane == CinematicLane.Fades ? 0.6f : 0.5f);
            Assert.Equal((bar.Pick, CinematicPart.Body), (hit.Bar!.Value.Pick, hit.Part));
        }
        Assert.Equal(CinematicPart.Start, On(lanes, Caption(0, 0), 0.01f).Part);
        Assert.Equal(CinematicPart.End, On(lanes, Caption(0, 0), 0.99f).Part);
        Assert.Equal(CinematicPart.Full, lanes.At(lanes.X(20), lanes.TopOf(CinematicLane.Fades) + 5).Part);
        // Those that never show are under the rest, where nothing covers them.
        Assert.Equal([0, 1], new[] { Caption(0, 0), Caption(2, 0) }.Select(p => lanes.BarOf(p)!.Value.Row));
        Assert.Null(lanes.At(500, lanes.TopOf(CinematicLane.Ruler) + 3).Bar);
        Assert.Equal(CinematicLane.Ruler, lanes.At(500, 3).Lane);
    }

    [Fact]
    public void ZoomingKeepsWhatsUnderTheMouseThere()
    {
        var lanes = Lanes(Timeline(Session()));
        Assert.True(lanes.X(400) < 1000);

        var before = lanes.TickAt(600);
        lanes.ZoomBy(3, 600);
        Assert.InRange(lanes.TickAt(600), before - 1, before + 1);
        lanes.ZoomBy(1000, 600);
        Assert.Equal(CinematicLanes.ZoomMost, lanes.Zoom);
        Assert.InRange(lanes.TickAt(600), before - 1, before + 1);
        lanes.Bring(0);
        Assert.InRange(lanes.X(0), 0, 1000);
        lanes.ZoomBy(0.00001, 600);
        Assert.Equal((0, true), ((int)lanes.Scroll, lanes.X(400) < 1000));
        Assert.All(lanes.Lines().Where(l => l.IsMain).Zip(lanes.Lines().Where(l => l.IsMain).Skip(1)), p => Assert.True((p.Second.Tick - p.First.Tick) * lanes.Zoom >= 60));
    }

    // ---- Dragging ---------------------------------------------------------------------------------------------------------------------

    private static CinematicTiming Dragged(CinematicLanes lanes, CinematicPick pick, CinematicPart part, int from, int to, bool snaps = false, int playhead = 0)
    {
        var drag = new CinematicDrag(lanes, new CinematicHit(pick.Lane, part, lanes.BarOf(pick), from), lanes.X(from), playhead);
        drag.To(lanes, lanes.X(to), snaps);
        return drag.Timing;
    }

    [Fact]
    public void WhatsDraggedGoesWhereItsLetGo()
    {
        var t = Timeline(Session());
        var lanes = Lanes(t, 3000);

        Assert.Equal(new CinematicTiming(0, 15, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, 25));
        Assert.Equal(new CinematicTiming(0, 0, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, -300));
        Assert.Equal(new CinematicTiming(0, 10, 35), Dragged(lanes, Caption(0, 0), CinematicPart.End, 39, 44));
        Assert.Equal(new CinematicTiming(0, 15, 25), Dragged(lanes, Caption(0, 0), CinematicPart.Start, 9, 14));
        Assert.Equal(new CinematicTiming(0, 10, 1), Dragged(lanes, Caption(0, 0), CinematicPart.End, 39, 1));
        // The first shot has 98 pictures, so the tick between it and the next doesn't count.
        Assert.Equal(new CinematicTiming(0, 10, 100), Dragged(lanes, Caption(0, 0), CinematicPart.End, 39, 110));
        // Into the next shot, by whose clock it then is.
        Assert.Equal(new CinematicTiming(1, 102, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 9, 200));
        Assert.Equal(new CinematicTiming(0, 80, 25), Dragged(lanes, Fade(0, 1), CinematicPart.Full, 98, 105) with { Hold = 0 });
        Assert.Equal(new CinematicTiming(0, 70, 30), Dragged(lanes, Fade(0, 1), CinematicPart.Start, 79, 69));
    }

    [Fact]
    public void AFadesHoldIsWhatTheGameHasItStay()
    {
        var s = Session();
        s.Edit("One shot", mod => mod.Change(Old, r => ((JsonArray)r["shots"]!)[0]!["length"] = 1000));
        s.Edit("One fade", mod => mod.Change(Old, r => ((JsonArray)r["shots"]![0]!["fades"]!).RemoveAt(0)));
        var lanes = Lanes(Timeline(s), 3000);
        var end = lanes.BarOf(Fade(0, 0))!.Value.End;

        var held = Dragged(lanes, Fade(0, 0), CinematicPart.End, end, end + 90);
        Assert.Equal(90, held.Hold);
        var edits = new CinematicEdits(s, Old);
        edits.Retime(Fade(0, 0), held);
        Assert.Equal(end + 90, Timeline(s).Fades[0].End);
        Assert.Equal(0, Dragged(Lanes(Timeline(s), 3000), Fade(0, 0), CinematicPart.End, end + 90, 100).Hold);
    }

    [Fact]
    public void AnEdgeGoesToWhatsNearIt()
    {
        var lanes = Lanes(Timeline(Session()));
        Assert.InRange(lanes.Zoom, 2, 3);

        // Its end is 2 short of the next one's start, and further on nothing's near.
        Assert.Equal(new CinematicTiming(0, 20, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, 28, snaps: true));
        Assert.Equal(new CinematicTiming(0, 14, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, 24, snaps: true));
        Assert.Equal(new CinematicTiming(0, 14, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, 22, snaps: true, playhead: 13));
        Assert.Equal(new CinematicTiming(0, 12, 30), Dragged(lanes, Caption(0, 0), CinematicPart.Body, 20, 22, snaps: false, playhead: 13));
    }

    [Fact]
    public void AShotIsPutWhereItsLetGo()
    {
        var lanes = Lanes(Timeline(Session()));
        CinematicDrag Drag(int to)
        {
            var drag = new CinematicDrag(lanes, On(lanes, new CinematicPick(CinematicLane.Shots, 0), 0.5f), lanes.X(50), 0);
            drag.To(lanes, lanes.X(to), true);
            return drag;
        }

        Assert.Equal([(0, false), (1, false), (2, true), (3, true)], new[] { 20, 120, 250, 390 }.Select(Drag).Select(d => (d.Before, d.IsChange)));
    }

    // ---- What it does to the record -------------------------------------------------------------------------------------------------

    /// <summary>An edit is one step, gives a record the game reads, and is gone once it's undone.</summary>
    private static void IsOneStep(ModSession s, Action edit, RecordId? id = null)
    {
        var was = s.Plugins.GetJson(id ?? Old)!.ToJsonString();
        var steps = 0;
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit();
        s.Changed -= Count;
        Assert.Equal(1, steps);
        var now = s.Plugins.GetJson(id ?? Old)!.ToJsonString();
        Assert.NotEqual(was, now);
        Assert.NotNull(s.Plugins.TryGet<CinematicRecord>(id ?? Old));
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(id ?? Old)!.ToJsonString());
        s.Redo();
        Assert.Equal(now, s.Plugins.GetJson(id ?? Old)!.ToJsonString());
    }

    [Fact]
    public void ShotsAreMovedTakenOutCopiedAndPutIn()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);
        List<string> Scenes() => [.. Read(s, Old).Shots.Select(x => x.Scene!.Value.Key[^1..])];

        IsOneStep(s, () => Assert.Equal(1, edits.MoveShot(0, 2)));
        Assert.Equal(["3", "1", "5"], Scenes());
        IsOneStep(s, () => Assert.Equal(0, edits.MoveShot(2, 0)));
        Assert.Equal(["5", "3", "1"], Scenes());
        Assert.Equal(1, edits.MoveShot(1, 2));
        Assert.Equal(["5", "3", "1"], Scenes());
        IsOneStep(s, () => edits.RemoveShot(1));
        Assert.Equal(["5", "1"], Scenes());
        IsOneStep(s, () => Assert.Equal(2, edits.CopyShot(1)));
        Assert.Equal(["5", "1", "1"], Scenes());
        Assert.Equal(2, Read(s, Old).Shots[2].Captions.Count);
        Assert.Throws<ModEditException>(() => edits.RemoveShot(9));
    }

    [Fact]
    public void AShotFromElsewhereComesWithItsLengthAndNotWhatsSaidThere()
    {
        var s = Session();
        s.Create(New, name: "Mine");
        var sources = CinematicEdits.Sources(s.Catalog);
        Assert.Equal(["Shot 1 of The Old One", "Shot 2 of The Old One", "Shot 3 of The Old One"], sources.Select(x => x.Name));

        var edits = new CinematicEdits(s, New);
        Assert.Equal(0, edits.AddShot(5, sources[1]));
        Assert.Equal(0, edits.AddShot(0, sources[2]));
        var shots = Read(s, New).Shots;
        Assert.Equal([101, 201], shots.Select(x => x.Length));
        Assert.Equal((1, 60), (shots[0].Near, shots[0].Far));
        Assert.All(shots, x => Assert.True(x.Captions.Count == 0 && x.Fades.Count == 0));
        // The same shot is offered once.
        Assert.Equal(3, CinematicEdits.Sources(s.Catalog).Count);
    }

    [Fact]
    public void ANewCinematicIsMadeFromNothing()
    {
        var s = Session();
        s.Create(New, name: "Mine");
        var edits = new CinematicEdits(s, New);
        Assert.Null(edits.WhyNot);
        Assert.Empty(new CinematicTimeline(Read(s, New), "Brian").Shots);

        IsOneStep(s, () => Assert.Equal(RecordId.Parse("mm:flag/mine_has_been_seen"), edits.MakeFlag()), New);
        Assert.Equal("Mine has been seen", (string?)s.Plugins.GetJson(RecordId.Parse("mm:flag/mine_has_been_seen"))!["label"]);
        edits.SetName("Mine, again");
        edits.AddShot(0, CinematicEdits.Sources(s.Catalog)[0]);
        edits.AddFade(0, 0, CinematicFadeColor.Clear);
        edits.AddCaption(0, 30, "Hello.");
        Assert.True(s.CheckRest().Report.All.All(p => p.Message.Contains("asset", StringComparison.Ordinal) || p.Message.Contains("0x00", StringComparison.Ordinal)), string.Join('\n', s.Check.Report.All.Select(p => p.Message)));
        var record = s.Plugins.Get<CinematicRecord>(New);
        Assert.Equal(("Mine, again", 1), (record.Name, record.Shots.Count));
        Assert.Equal(new CinematicCaption(30, 150, "Hello."), record.Shots[0].Captions.Single());
    }

    /// <summary>The numbers of the music that's heard over each shot, with + for what goes on from the shot before.</summary>
    private static string Heard(ModSession s)
    {
        var record = Read(s, Old);
        Assert.DoesNotContain(s.CheckRest().Report.All, p => p.Message.Contains("music", StringComparison.Ordinal));
        return string.Join(' ', record.Shots.Select((x, i) => $"{(x.MusicGoesOn ? "+" : "")}{CinematicMusic.At(record, i, 2).Sequence?.Key[^1..] ?? "-"}"));
    }

    [Fact]
    public void MusicIsHadGoOnStartAndStop()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);

        Assert.Equal("1 2 3", Heard(s));
        IsOneStep(s, () => edits.SetGoesOn(1, true));
        IsOneStep(s, () => edits.SetGoesOn(2, true));
        Assert.Equal("1 +1 +1", Heard(s));
        // It's one piece from the first tick to the last picture.
        Assert.Equal([new CinematicPiece(RecordId.Parse("aidyn:sequence/0x0001"), 0, 0, 396)], Timeline(s).Music);
        IsOneStep(s, () => edits.SetGoesOn(1, false));
        Assert.Equal("1 1 +1", Heard(s));
        Assert.Equal([0, 99], Timeline(s).Music.Select(m => m.First));
        IsOneStep(s, () => edits.SetMusic(1, RecordId.Parse("aidyn:sequence/0x0002")));
        IsOneStep(s, () => edits.SetMusic(0, null));
        Assert.Equal("- 2 +2", Heard(s));
        Assert.Throws<ModEditException>(() => edits.SetGoesOn(0, true));
    }

    [Fact]
    public void ShotsKeepWhatsHeardOverThem()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);
        edits.SetGoesOn(1, true);

        // The one that starts it is moved after the other, and then away from it.
        edits.MoveShot(0, 2);
        Assert.Equal("1 +1 3", Heard(s));
        edits.MoveShot(1, 3);
        Assert.Equal("1 3 +3", Heard(s));
        s.Undo();
        // The one that goes on comes first, and what's left has its own.
        edits.MoveShot(1, 0);
        Assert.Equal("1 1 3", Heard(s));
        s.Undo();
        edits.RemoveShot(0);
        Assert.Equal("1 3", Heard(s));
        s.Undo();
        // What's put between them is one of them, and what's put before isn't.
        edits.MoveShot(2, 1);
        Assert.Equal("1 +1 +1", Heard(s));
        s.Undo();
        edits.AddShot(1, CinematicEdits.Sources(s.Catalog)[2]);
        Assert.Equal("1 +1 +1 3", Heard(s));
        edits.CopyShot(0);
        Assert.Equal("1 +1 +1 +1 3", Heard(s));
        edits.AddShot(0, CinematicEdits.Sources(s.Catalog)[1]);
        Assert.Equal("1 1 +1 +1 +1 3", Heard(s));
    }

    [Fact]
    public void ACutIsWhereMusicCanGoOn()
    {
        var s = Session();
        new CinematicEdits(s, Old).SetGoesOn(1, true);
        var lanes = Lanes(Timeline(s));
        var y = lanes.TopOf(CinematicLane.Music) + 5;

        Assert.Equal([new CinematicCut(1, 99, true), new CinematicCut(2, 298, false)], lanes.Cuts());
        Assert.Equal(1, lanes.CutAt(lanes.X(99) + 3, y)!.Value.Shot);
        Assert.Null(lanes.CutAt(lanes.X(99) + 3, y - CinematicLanes.MusicHigh));
        Assert.Null(lanes.CutAt(lanes.X(200), y));
        Assert.Equal(new CinematicPick(CinematicLane.Music, 0), lanes.At(lanes.X(200), y).Bar!.Value.Pick);
        new CinematicEdits(s, Old).SetMusic(0, null);
        // Going on from nothing is there to be taken off, and there's nothing to go on after it.
        Assert.Equal([new CinematicCut(1, 99, true)], Lanes(Timeline(s)).Cuts());
    }

    [Fact]
    public void WhatsHeardOnATickIsWhatThePlayerPlays()
    {
        var s = Session();
        new CinematicEdits(s, Old).SetGoesOn(1, true);
        HearsWhatThePlayerPlays(Timeline(s));
    }

    private static void HearsWhatThePlayerPlays(CinematicTimeline t)
    {
        var (player, began) = (new CinematicPlayer(t.Cinematic, "Brian"), 0);
        for (var tick = 0; tick < t.Length; tick++)
        {
            player.Step();
            if (player.MusicStarted)
                began = tick;
            Assert.Equal(new CinematicMusic(player.Music, player.Music is null ? 0 : tick - began), t.MusicAt(tick));
            var piece = t.Music.Where(m => tick >= m.First && tick < m.End).ToList();
            Assert.Equal(player.Music, piece.Count == 0 ? null : piece.Single().Sequence);
        }
    }

    [Fact]
    public void CaptionsAndFadesStayInTheOrderTheGameReadsThemIn()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);

        IsOneStep(s, () => Assert.Equal(Caption(0, 1), edits.Retime(Caption(0, 0), new CinematicTiming(0, 60, 20))));
        Assert.Equal(["It runs over.", "First."], Read(s, Old).Shots[0].Captions.Select(c => c.Text));
        IsOneStep(s, () => Assert.Equal(Caption(1, 0), edits.Retime(Caption(0, 1), new CinematicTiming(1, 5, 20))));
        Assert.Equal([new CinematicCaption(5, 25, "First."), new CinematicCaption(20, 60, "Second, {player}.")], Read(s, Old).Shots[1].Captions);
        // The last of a list leaves none behind.
        IsOneStep(s, () => edits.Retime(Fade(2, 0), new CinematicTiming(1, 100, 30, 5)));
        Assert.Null(s.Plugins.GetJson(Old)!["shots"]![2]!["fades"]);
        Assert.Equal(new CinematicFade(CinematicFadeColor.Black, 100, 30, 5), Read(s, Old).Shots[1].Fades[1]);
        // One that's put where it is already is no step.
        var steps = s.Mod!.Undoable;
        Assert.Equal(Fade(1, 1), edits.Retime(Fade(1, 1), new CinematicTiming(1, 100, 30, 5)));
        Assert.Equal(steps, s.Mod.Undoable);
    }

    [Fact]
    public void CaptionsAndFadesAreAddedChangedAndTakenOut()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);

        // It's up till the next where that's soon.
        IsOneStep(s, () => Assert.Equal(Caption(1, 0), edits.AddCaption(1, 0, " “Well…” ")));
        Assert.Equal(new CinematicCaption(0, 120, "\"Well...\""), Read(s, Old).Shots[1].Captions[0]);
        IsOneStep(s, () => edits.SetText(Caption(1, 0), "Well?"));
        Assert.Equal("Well?", Read(s, Old).Shots[1].Captions[0].Text);
        IsOneStep(s, () => edits.SetText(Caption(1, 0), ""));
        Assert.Single(Read(s, Old).Shots[1].Captions);
        Assert.Throws<ModEditException>(() => edits.AddCaption(1, 0, "  "));
        IsOneStep(s, () => Assert.Equal(Fade(1, 1), edits.AddFade(1, 50, CinematicFadeColor.Red)));
        IsOneStep(s, () => edits.SetColor(Fade(1, 1), CinematicFadeColor.Black));
        Assert.Equal(new CinematicFade(CinematicFadeColor.Black, 50, 60, 0), Read(s, Old).Shots[1].Fades[1]);
        IsOneStep(s, () => edits.Remove(Fade(1, 1)));
        IsOneStep(s, () => edits.Remove(new CinematicPick(CinematicLane.Shots, 1)));
    }

    [Fact]
    public void ASmallEditOfTheGamesOwnSaysTheShotAgain()
    {
        var s = Session();
        new CinematicEdits(s, Old).Retime(Caption(1, 0), new CinematicTiming(1, 25, 40));

        // Its list of shots isn't replaced, so what another mod adds to it stays.
        var shots = Assert.IsType<JsonObject>(Patch(s, Old)["shots"]);
        Assert.Equal("[1]", shots["$remove"]!.ToJsonString());
        Assert.Equal(25, (int)shots["$after"]!["1"]![0]!["captions"]![0]!["start"]!);
        Assert.Null(new CinematicEdits(s, New).Json);
    }

    [Fact]
    public void MovingAShotOfTheGamesOwnSaysThemAll()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Old);
        Assert.NotNull(edits.CostOfMoving(0));
        edits.MoveShot(0, 3);
        Assert.Equal(3, Assert.IsType<JsonArray>(Patch(s, Old)["shots"]).Count);
    }

    [Fact]
    public void WithNoModOpenNothingIsChanged()
    {
        var s = ModSession.Browse(_temp.Root);
        var edits = new CinematicEdits(s, Old);
        Assert.Contains("Open a mod", edits.WhyNot);
        Assert.Throws<ModEditException>(() => edits.RemoveShot(0));
    }

    [Fact]
    public void AFieldIsOfWhatItsIn()
    {
        foreach (var pick in new[] { Caption(1, 2), Fade(0, 1), new CinematicPick(CinematicLane.Shots, 2) })
        {
            Assert.Equal(pick, CinematicEdits.PickOf(CinematicEdits.PathOf(pick)));
            Assert.Equal(pick, CinematicEdits.PickOf(CinematicEdits.PathOf(pick).Field("start")));
        }
        Assert.Null(CinematicEdits.PickOf(HBHT.Plugins.Forms.FieldPath.Root.Field("done")));
    }
}
