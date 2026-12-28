using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A composed shot's camera on the timeline (docs/systems/editor.md#a-composed-shots-camera): its keys' lane, dragging them, each edit, and shots that more than one cinematic plays. Setting it from a view is in Rom.Tests.</summary>
public sealed class ShotEditsTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Other = RecordId.Parse("aidyn:cinematic/1"), Pier = RecordId.Parse("aidyn:shot/7");

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [
            { "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0002", "length": 101, "near": 0.1, "far": 30 },
            { "shot": "aidyn:shot/7", "length": 303, "captions": [ { "start": 200, "end": 250, "text": "There." } ] } ] },
          { "id": "aidyn:cinematic/1", "name": "The Other", "done": "aidyn:flag/1", "shots": [ { "shot": "aidyn:shot/7", "length": 200 } ] },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "scene": "aidyn:scene/0x0001" },
            "cast": [ { "key": "ada", "entity": "aidyn:entity/0x0001", "path": [ { "tick": 0, "position": [0, 0, 0] } ] }, { "key": "friend", "entity": "hbht:who/companion/1", "path": [ { "tick": 0, "position": [1, 0, 0] } ] } ],
            "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aimAt": "ada" }, { "tick": 60, "position": [4, 2, 9], "easing": "None" }, { "tick": 120, "aimAt": "friend", "cut": true },
              { "tick": 180, "fov": 30, "roll": 5 }, { "tick": 400, "position": [9, 2, 9], "aimAt": "bob" } ] } }
        ]
        """;

    public ShotEditsTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static ShotRecord Shot(ModSession s, RecordId? id = null) => s.Plugins.Get<ShotRecord>(id ?? Pier);

    private static CinematicLanes Lanes(ModSession s, bool friendIsThere = true)
    {
        var timeline = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(Reel), "Brian");
        var lanes = new CinematicLanes();
        lanes.SetWidth(1000);
        lanes.Show(timeline, new ShotKeys(Shot(s), 1, timeline.Shots[1].Drawn, who => who != "friend" || friendIsThere));
        return lanes;
    }

    private static CinematicPick Key(int tick) => new(CinematicLane.Camera, 1, tick);

    private static string Ticks(ModSession s, RecordId? id = null) => string.Join(" ", Shot(s, id).Camera.Path.OrderBy(k => k.Tick).Select(k => k.Tick));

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
        s.Undo();
        Assert.Equal(was, All());
        s.Redo();
        Assert.Equal(now, All());
    }

    // ---- Its lane ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ItsKeysAreAtTheirTicksAndSayWhatTheyDo()
    {
        var lanes = Lanes(Session());
        var keys = lanes.Camera!;
        Assert.Equal(300, keys.Last);
        Assert.Equal([(1, ShotKeyWay.Eased), (60, ShotKeyWay.Even), (120, ShotKeyWay.Cut), (180, ShotKeyWay.Eased), (400, ShotKeyWay.Eased)], keys.Marks.Select(m => (m.Tick, m.Way)));
        Assert.Equal(["place, aimed at Ada", "place", "aimed at Friend", "lens 30°, lean 5°", "place, aimed at Bob"], keys.Marks.Select(m => ShotKeys.Says(m.Key, who => char.ToUpperInvariant(who[0]) + who[1..])));
        // The shot's first picture is its tick 1, on the timeline's tick that it starts on.
        var first = lanes.Timeline!.Shots[1].First;
        Assert.Equal([first, first + 59, first + 119, first + 179, first + 399], lanes.Bars.Where(b => b.Pick.Lane == CinematicLane.Camera).Select(b => b.First));
        foreach (var mark in keys.Marks.Where(m => m.Tick <= keys.Last))
            Assert.Equal(mark.Tick, lanes.Timeline.At(CinematicLanes.TickOf(lanes.Timeline, 1, mark.Tick))!.Value.Time - 1);

        // A mark is found about its middle, and the nearer of two.
        var (x, y, width, height) = lanes.PlaceOf(lanes.BarOf(Key(120))!.Value);
        Assert.Equal(Key(120), lanes.At(x + width / 2 + 3, y + height / 2).Bar!.Value.Pick);
        Assert.Null(lanes.At(x + width / 2 + 20, y + height / 2).Bar);
        Assert.Equal(CinematicLane.Camera, lanes.At(x + width / 2 + 20, y + height / 2).Lane);
    }

    [Fact]
    public void WhatDoesNothingSaysWhy()
    {
        static string Name(string who) => who;
        var s = Session();
        var (there, alone) = (Lanes(s).Camera!, Lanes(s, friendIsThere: false).Camera!);
        Assert.Equal([ShotKeyFault.None, ShotKeyFault.None, ShotKeyFault.None, ShotKeyFault.None, ShotKeyFault.Unknown], there.Marks.Select(m => m.Fault));
        Assert.Equal([ShotKeyFault.None, ShotKeyFault.None, ShotKeyFault.PassedOver, ShotKeyFault.None, ShotKeyFault.Unknown], alone.Marks.Select(m => m.Fault));
        Assert.Contains("friend, who isn't there", alone.Why(120, Name), StringComparison.Ordinal);
        Assert.Contains("“bob”", alone.Why(400, Name), StringComparison.Ordinal);
        Assert.Null(alone.Why(60, Name));
        // Known, but past the end.
        var late = new ShotKeys(Shot(s), 1, 100, _ => true);
        Assert.Equal(ShotKeyFault.Past, late.At(120)!.Fault);
        Assert.Contains("0.33 s after the shot's last picture", late.Why(120, Name), StringComparison.Ordinal);
        Assert.Equal(CinematicFault.Never, Lanes(s, false).BarOf(Key(120))!.Value.Fault);
    }

    /// <summary>A cinematic with none composed has no lane for a camera, and one with any always has.</summary>
    [Fact]
    public void TheLaneIsThereWhereTheresAComposedShot()
    {
        var s = Session();
        var lanes = new CinematicLanes();
        var record = s.Plugins.Get<CinematicRecord>(Reel);
        lanes.Show(new CinematicTimeline(record with { Shots = [record.Shots[0]] }, ""));
        Assert.False(lanes.HasCamera);
        var without = lanes.Height;
        lanes.Show(new CinematicTimeline(record, ""));
        // With one for the cast under it, if only to put someone in, and none for what the shot has none of.
        Assert.Equal(without + CinematicLanes.KeysHigh + CinematicLanes.FoldedHigh + 2 * CinematicLanes.Gap, lanes.Height);
    }

    // ---- Dragging a key ------------------------------------------------------------------------------------------------------------

    private static CinematicDrag Drag(CinematicLanes lanes, int key, int by, bool snaps = false, int playhead = 0)
    {
        var (x, y, width, height) = lanes.PlaceOf(lanes.BarOf(Key(key))!.Value);
        var from = x + width / 2;
        var drag = new CinematicDrag(lanes, lanes.At(from, y + height / 2, Key(key)), from, playhead);
        drag.To(lanes, from + (float)(by * lanes.Zoom), snaps);
        return drag;
    }

    [Fact]
    public void AKeyIsDraggedPastAnotherAndBesideOne()
    {
        var s = Session();
        var lanes = Lanes(s);
        // Past the one at 120, to where there's none.
        var past = Drag(lanes, 60, 90);
        Assert.Equal((150, false, true), (past.KeyTick, past.IsBeside, past.IsChange));
        // Onto it: the tick beside, with nothing lost.
        var onto = Drag(lanes, 60, 60);
        Assert.Equal((119, true), (onto.KeyTick, onto.IsBeside));
        // Out of either end of the shot: its first and last pictures, but for the first's having one.
        Assert.Equal(2, Drag(lanes, 60, -500).KeyTick);
        Assert.Equal(300, Drag(lanes, 60, 900).KeyTick);
        // Back where it was is no change.
        Assert.False(Drag(lanes, 60, 0).IsChange);

        var edits = new ShotEdits(s, Pier);
        IsOneStep(s, () => edits.Move(60, past.KeyTick));
        Assert.Equal("1 120 150 180 400", Ticks(s));
        Assert.Equal((new Vector3(4, 2, 9), true), (Shot(s).Camera.Path.First(k => k.Tick == 150).Position!.Value, Shot(s).Camera.Path.First(k => k.Tick == 150).Easing == ShotEasing.None));
        var refused = Assert.Throws<ModEditException>(() => edits.Move(150, 120));
        Assert.Contains("only one on a tick", refused.Message, StringComparison.Ordinal);
        Assert.Equal("1 120 150 180 400", Ticks(s));
    }

    [Fact]
    public void AKeyGoesToWhatsNearIt()
    {
        var lanes = Lanes(Session());
        // The caption that comes on at 200, but not another key.
        var near = Drag(lanes, 180, 19, snaps: true);
        Assert.Equal((200, lanes.Timeline!.TickAt(1, 200)), (near.KeyTick, near.On));
        Assert.Null(Drag(lanes, 60, 59, snaps: true).On);
        Assert.Equal(71, Drag(lanes, 60, 10, snaps: true, playhead: lanes.Timeline.Shots[1].First + 70).KeyTick);
        Assert.Equal(70, Drag(lanes, 60, 10, snaps: false, playhead: lanes.Timeline.Shots[1].First + 70).KeyTick);
    }

    /// <summary>A tick that has one is passed over for the nearest that's free, and a key at a shot's start has its first picture's.</summary>
    [Fact]
    public void AFreeTickIsTheNearest()
    {
        ShotKeys Of(params int[] ticks) => new(new ShotRecord(Pier, new ShotPlace(), [], new ShotCamera([.. ticks.Select(t => new ShotCameraKey(t, Vector3.Zero, Vector3.One))])), 0, 10, _ => true);
        Assert.Equal(5, Of(4, 6).Free(5, 4));
        Assert.Equal(6, Of(4, 5, 9).Free(5, 9));
        Assert.Equal(7, Of(4, 5, 6, 3, 2, 1, 9).Free(5, 9));
        Assert.Equal(2, Of(0, 9).Free(1, 9));
        Assert.Equal(1, Of(0, 9).Free(1, 0));
    }

    // ---- Its edits -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void KeysAreCopiedTakenOutPutElsewhereAndComeToAnotherWay()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        IsOneStep(s, () => edits.Copy(60, 90));
        Assert.Equal("1 60 90 120 180 400", Ticks(s));
        Assert.Throws<ModEditException>(() => edits.Copy(60, 90));
        IsOneStep(s, () => edits.Remove(120));
        IsOneStep(s, () => edits.Put(90, new Vector3(1.23456f, 2, -0.00001f)));
        Assert.Equal(new Vector3(1.2346f, 2, 0), Shot(s).Camera.Path.First(k => k.Tick == 90).Position);
        ShotCameraKey At(int tick) => Shot(s).Camera.Path.First(k => k.Tick == tick);
        IsOneStep(s, () => edits.SetWay(90, ShotKeyWay.Cut));
        Assert.Equal((true, false), (At(90).Cut, At(90).Easing == ShotEasing.None));
        IsOneStep(s, () => edits.SetWay(90, ShotKeyWay.Eased));
        Assert.Equal((false, false), (At(90).Cut, At(90).Easing == ShotEasing.None));
        IsOneStep(s, () => edits.SetWay(90, ShotKeyWay.Even));
        // It's so already, which is no step.
        var before = s.Mod!.Undoable;
        edits.SetWay(90, ShotKeyWay.Even);
        Assert.Equal(before, s.Mod.Undoable);
        Assert.StartsWith("Go without easing", before, StringComparison.Ordinal);
    }

    /// <summary>A key that eases says so in its fields though its record doesn't: among what isn't set it would seem to have none.</summary>
    [Fact]
    public void AKeysEasingIsAlwaysInItsFields()
    {
        var form = new RecordForm(Session(), Pier);
        var rows = new FormRows(form);
        foreach (var path in new[] { "camera", "camera.path", "camera.path[1]", "camera.path[60]" })
            rows.Open(FieldPath.Find(path, form.Json!, typeof(ShotRecord)));
        var easing = rows.Build().Where(r => r is { Kind: FormRowKind.Value, Field.Name: "easing" }).Select(r => (r.Field.Path.Text, (r.Field.Value ?? r.Field.Default)!.GetValue<string>()));
        Assert.Equal([("camera.path[1].easing", "Smooth"), ("camera.path[60].easing", "None")], easing);
    }

    /// <summary>The keys without which a shot would have no camera, or nothing to look at, stay.</summary>
    [Fact]
    public void AShotIsNotLeftWithoutACamera()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        foreach (var tick in new[] { 400, 120, 60 })
            edits.Remove(tick);
        Assert.Contains("only key that says where", Assert.Throws<ModEditException>(() => edits.Remove(1)).Message, StringComparison.Ordinal);
        Assert.Equal("1 180", Ticks(s));
    }

    /// <summary>A key of the base game's shot, moved, is one out and one in, and the rest of the shot is left to other mods.</summary>
    [Fact]
    public void AnotherPluginsShotIsPatchedByTheKey()
    {
        var s = Session();
        new ShotEdits(s, Pier).Move(60, 70);
        s.Save();
        var written = JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(Path.Combine(_temp.Root, "mm", "records"), "*.json", SearchOption.AllDirectories).Single()))!;
        var patch = (JsonObject)(written is JsonArray all ? all.Single()! : written);
        Assert.Equal(Pier.ToString(), (string?)patch["patch"]);
        Assert.Null(patch["cast"]);
        var path = patch["camera"]!["path"]!.ToJsonString();
        Assert.Contains("70", path, StringComparison.Ordinal);
        Assert.DoesNotContain("180", path, StringComparison.Ordinal);
        Assert.Equal("1 70 120 180 400", Ticks(s));
    }

    /// <summary>What a drag shows is what letting go does.</summary>
    [Fact]
    public void WhatsTriedIsWhatsDone()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        var was = edits.Json!.ToJsonString();
        var tried = edits.Try(r => ShotEdits.Move(r, 60, 150))!;
        Assert.Equal(was, edits.Json!.ToJsonString());
        edits.Move(60, 150);
        Assert.Equal(Shot(s).Camera.Path.OrderBy(k => k.Tick), tried.Path);
    }

    // ---- Shared ones ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AShotThatTwoPlayIsSaidAndOneCanHaveItsOwn()
    {
        var s = Session();
        var here = new ShotUse(Reel, 1);
        Assert.Equal([here, new ShotUse(Other, 0)], ShotEdits.UsesOf(s.Plugins, Pier));
        Assert.Equal("shot 1 of The Other", ShotEdits.Others(s.Catalog, Pier, here));

        // The edit and the copy are one step, and the other's is as it was.
        var was = s.Plugins.GetJson(Pier)!.ToJsonString();
        var edits = new ShotEdits(s, Pier, here);
        IsOneStep(s, () => edits.Move(60, 70));
        Assert.NotEqual(Pier, edits.Shot);
        Assert.Equal("mm", edits.Shot.Namespace);
        Assert.Equal((edits.Shot, Pier), (s.Plugins.Get<CinematicRecord>(Reel).Shots[1].Shot!.Value, s.Plugins.Get<CinematicRecord>(Other).Shots[0].Shot!.Value));
        Assert.Equal(was, s.Plugins.GetJson(Pier)!.ToJsonString());
        Assert.Equal("1 70 120 180 400", Ticks(s, edits.Shot));
        Assert.Null(ShotEdits.Others(s.Catalog, edits.Shot, here));
        // The next is to the copy.
        IsOneStep(s, () => edits.Move(70, 80));
        Assert.Equal("1 80 120 180 400", Ticks(s, edits.Shot));

        // Only a copy, and the same shot twice in one.
        new CinematicEdits(s, Reel).CopyShot(1);
        Assert.Equal("shot 3 here", ShotEdits.Others(s.Catalog, edits.Shot, here));
        var third = new ShotEdits(s, edits.Shot, new ShotUse(Reel, 2));
        IsOneStep(s, () => third.MakeOwn());
        Assert.Equal(3, s.Plugins.IdsOf(RecordTypes.Shot).Count());
    }

    [Fact]
    public void WithNoModOpenNothingIsChanged()
    {
        var s = ModSession.Browse(_temp.Root);
        Assert.NotNull(new ShotEdits(s, Pier).WhyNot);
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).Move(60, 70));
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier, new ShotUse(Reel, 1)).Move(60, 70));
        Assert.Throws<ModEditException>(() => new CinematicEdits(s, Reel).NewShot(0, RecordId.Parse("aidyn:scene/0x0001"), default));
    }

    // ---- Flying and moving -----------------------------------------------------------------------------------------------------------

    private static readonly ShotView From = new(new Vector3(3, 2, 7), new Vector3(1, 1, 2), 40, 10);

    [Fact]
    public void AViewThatsLetGoOfIsTheSameTillItsFlown()
    {
        var flight = new ShotFlight(From);
        Assert.Equal((false, From), (flight.HasMoved, flight.View));

        // About what it looks at, which stays in the middle as far off.
        flight.Orbit(30, -12);
        Assert.True(flight.HasMoved);
        Assert.True(Vector3.Distance(From.Aim, flight.View.Aim) < 1e-4f);
        Assert.Equal(Vector3.Distance(From.Eye, From.Aim), Vector3.Distance(flight.View.Eye, flight.View.Aim), 1e-4f);
        Assert.True(Vector3.Distance(From.Eye, flight.View.Eye) > 0.5f);

        // Where it stands.
        flight = new ShotFlight(From);
        flight.TurnBy(90, 0);
        Assert.Equal(From.Eye, flight.View.Eye);
        var (was, now) = (From.Aim - From.Eye, flight.View.Aim - flight.View.Eye);
        Assert.Equal(0, was.X * now.X + was.Z * now.Z, 1e-3f);
        // To the right: ahead crossed with that is up.
        Assert.True(Vector3.Cross(was with { Y = 0 }, now with { Y = 0 }).Y < 0);

        // Ahead, nearer, and the lens and the lean, each within what a camera can do.
        flight = new ShotFlight(From);
        flight.Fly(0, 0, 1, false, 0.1f);
        Assert.True(Vector3.Distance(flight.View.Eye, From.Aim) < Vector3.Distance(From.Eye, From.Aim));
        flight.Widen(1);
        Assert.Equal(44, flight.Fov, 1e-3f);
        flight.Widen(99);
        Assert.Equal(ShotFlight.Widest, flight.Fov);
        flight.Lean(-15);
        Assert.Equal(-5, flight.View.Roll);
        flight = new ShotFlight(From);
        flight.Dolly(flight.Way, 4, 0.5f);
        Assert.Equal(2, Vector3.Distance(From.Eye, flight.View.Eye), 1e-3f);
    }

    [Fact]
    public void AKeyIsDraggedLevelAndRaised()
    {
        var move = new ShotKeyMove(new Vector3(1, 2, 1));
        Assert.False(move.HasMoved);
        Assert.True(move.Point(new Vector3(0, 6, 0), new Vector3(1, -2, 1)));
        Assert.Equal(new Vector3(2, 2, 2), move.At);
        // Level with it, or away from it, there's nowhere to put it.
        Assert.False(move.Point(new Vector3(0, 6, 0), new Vector3(1, 0, 0)));
        Assert.False(move.Point(new Vector3(0, 6, 0), new Vector3(0, 1, 0)));
        Assert.False(move.Point(new Vector3(0, 6, 0), new Vector3(1, -0.001f, 0)));
        move.Lift(0.5f);
        move.Across(-Vector3.UnitZ, 1, 2);
        Assert.True(Vector3.Distance(new Vector3(3, 2.5f, 0), move.At) < 1e-5f);
        Assert.True(move.HasMoved);
    }

    [Fact]
    public void AKeyIsNudgedPastOnesInItsWay()
    {
        static ShotKeys Keys(params int[] ticks) => new(new ShotRecord(Pier, new ShotPlace(), [], new ShotCamera([.. ticks.Select(t => new ShotCameraKey(t, new Vector3(t, 0, 0)))])), 0, 50, _ => true);
        var keys = Keys(1, 10, 11, 12, 49, 50, 80);
        Assert.Equal(9, keys.Nudged(10, -1));
        Assert.Equal(13, keys.Nudged(10, 1));
        Assert.Equal(9, keys.Nudged(12, -1));
        Assert.Equal(20, keys.Nudged(10, 10));
        // With none free that way it stays.
        Assert.Equal(1, keys.Nudged(1, -1));
        Assert.Equal(49, keys.Nudged(49, 1));
        // One past the shot's end comes back into it.
        Assert.Equal(48, keys.Nudged(80, -1));
    }

    [Fact]
    public void AViewIsFlownByTheKeysHeldDown()
    {
        var flight = new ShotFlight(From);
        Assert.False(flight.Step(default, 0.1f));
        Assert.False(flight.HasMoved);
        flight.LookAt(new Vector3(3, 1, -8));
        Assert.True(flight.HasMoved);
        Assert.Equal(From.Eye, flight.View.Eye);
        Assert.True(Vector3.Distance(new Vector3(3, 1, -8), flight.View.Aim) < 1e-3f);

        // A second in one go or in ten is as far, and faster is further.
        static ShotView Held(ShotFlying held, int parts)
        {
            var flown = new ShotFlight(From);
            for (var i = 0; i < parts; i++)
                Assert.True(flown.Step(held, 1f / parts));
            return flown.View;
        }
        var (one, ten, fast) = (Held(new ShotFlying(Ahead: 1), 1), Held(new ShotFlying(Ahead: 1), 10), Held(new ShotFlying(Ahead: 1, IsFast: true), 1));
        Assert.True(Vector3.Distance(one.Eye, ten.Eye) < 1e-3f, $"{one} {ten}");
        Assert.True(Vector3.Distance(From.Eye, fast.Eye) > 2 * Vector3.Distance(From.Eye, one.Eye));
        Assert.True(Held(new ShotFlying(Lean: 1), 4).Roll > From.Roll);
        Assert.True(Held(new ShotFlying(Widen: 1), 4).Fov > From.Fov);
    }
}
