using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Movement;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Changing a cut-scene on its stage (docs/systems/editor.md#changing-it-there), over NA 1.0's import: what's set from a view or moved is what the scene, played afresh, then shows.</summary>
public sealed class StageEditsTests(Na10Import fixture)
{
    private static readonly RecordId I08 = RecordId.Parse("aidyn:chunk/0/I08"), Talk = RecordId.Parse("shots:script/talk"), Alaron = Ids.Alaron, Brenna = Entity(0x0243);

    /// <summary>A mod with two scenes on one stage, which share mark 3's place, and the third of whose own marks is a base one's number.</summary>
    private const string Two = """
        [ { "patch": "aidyn:chunk/0/I08", "objects": [
            { "type": "referencePoint", "index": "shots:a", "position": [15.8, -20.7, 77], "radius": 1, "mark": 3001, "key": "" },
            { "type": "referencePoint", "index": "shots:b", "position": [18.2, -20.7, 77], "radius": 1, "mark": 3002, "key": "" },
            { "type": "referencePoint", "index": "shots:eye", "position": [17, -18.6, 72.4], "radius": 1, "mark": 3003, "key": "" },
            { "type": "referencePoint", "index": "shots:look", "position": [17, -19, 77], "radius": 1, "mark": 3004, "key": "" },
            { "type": "script", "index": "shots:one", "position": [17, -20.7, 77], "radius": 4, "tangible": true, "plays": "shots:script/talk", "stage": "aidyn:chunk/0/I08", "marks": 3000, "label": "One" },
            { "type": "script", "index": "shots:two", "position": [40, -20.7, 77], "radius": 4, "tangible": true, "plays": "shots:script/other", "stage": "aidyn:chunk/0/I08", "marks": 2999, "label": "Two" } ] },
          { "id": "shots:script/other", "label": "The other", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F"], "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Elsewhere.", "effect": { "op": "script.end" }, "setup": [
              { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 2 }, { "op": "camera.cutTo", "mark": 4 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F" } ] } ] },
          { "id": "shots:script/talk", "label": "The talk", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "aidyn:entity/0x0243"], "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "First.", "links": [1], "setup": [
              { "op": "actor.spawn", "entity": "hbht:who/leader", "mark": 1 }, { "op": "actor.spawn", "entity": "aidyn:entity/0x0243", "mark": 2 }, { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "mark": 4 } ] },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "No camera of its own.", "links": [2] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "It glides.", "links": [3], "setup": [ { "op": "camera.moveTo", "mark": 3, "ticks": 40 } ] },
            { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "And this one goes round.", "links": [4], "setup": [
              { "op": "camera.goRound", "entity": "aidyn:entity/0x0243", "degrees": 90, "ticks": 60 } ] },
            { "index": 4, "kind": "Menu", "speaker": "aidyn:entity/0x0243", "text": "Which?", "links": [5, 6] },
            { "index": 5, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "This.", "links": [6] },
            { "index": 6, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Neither.", "links": [7] },
            { "index": 7, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "No mark for this.", "effect": { "op": "script.end" }, "setup": [ { "op": "actor.face", "entity": "aidyn:entity/0x0243", "mark": 77 } ] } ] } ]
        """;

    /// <summary>The mod open over the import, for the time a test takes. It's never saved.</summary>
    private void With(string records, Action<ModSession> test)
    {
        var s = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("shots", "Shots", "1.0.0", ["aidyn"]));
        s.Edit("Stage them", mod =>
        {
            foreach (var record in JsonNode.Parse(records)!.AsArray().Select(r => (JsonObject)r!.DeepClone()))
            {
                if ((string?)record["patch"] is { } patched)
                {
                    record.Remove("patch");
                    mod.Merge(RecordId.Parse(patched), record);
                }
                else
                {
                    mod.Set(RecordId.Parse((string)record["id"]!), record);
                }
            }
        });
        IsFine(s);
        test(s);
    }

    private static StageStart Start(ModSession s, RecordId script) => StageStart.Of(s.Catalog, script)[0];

    private static StageEdits Edits(ModSession s) => new(s, Talk, I08, Start(s, Talk).Start.Marks);

    private static (StageFilm Film, StageSpan Span) Film(ModSession s, string key, RecordId? script = null)
    {
        var id = script ?? Talk;
        var run = new StageRun(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), Start(s, id), StageRoute.Natural);
        while (run.Step())
        {
        }
        return (run.Film, run.Film.Find(id, StageDirector.NodeOf(s.Plugins, id, key)!.Value)!.Value);
    }

    private static StageFrame Shown(ModSession s, string key, RecordId? script = null) => Film(s, key, script) is var (film, span) ? film.Frames[span.Moment] : null!;

    private static ShotPlan Plan(ModSession s, string key) => Film(s, key) is var (film, span) ? Edits(s).PlanOf(key, film, span) : null!;

    private static ShotAim At(ModSession s, string key, Vector3 eye, Vector3 at)
    {
        var (film, span) = Film(s, key);
        return StageShot.Of(eye, at - eye, StageShot.Targets(film, span, s.Plugins.Get<ScriptRecord>(Talk), StageDirector.NodeOf(s.Plugins, Talk, key)!.Value), null);
    }

    private static Vector3 Origin(ModSession s) => ChunkPlace.Of(s.Plugins, I08) is { } place ? place.Set.Origin(place.Chunk) : default;

    private static JsonArray Setup(ModSession s, string key) => (JsonArray)new ScriptForm(s, Talk).Graph[key]!.Json["setup"]!;

    private static int Points(ModSession s) => s.Plugins.Get<ChunkRecord>(I08).Objects.OfType<ReferencePointObject>().Count();

    private static void IsFine(ModSession s) => Assert.Empty(s.CheckRest().Report.Problems);

    /// <summary>The view is what the line shows: where the camera is, and which way it looks.</summary>
    private static void IsShot(ModSession s, string key, Vector3 eye, Vector3 at)
    {
        var frame = Shown(s, key);
        Assert.True(Vector3.Distance(eye, frame.Eye) < 0.02f, $"at {frame.Eye}, not {eye}");
        Assert.True(Vector3.Dot(Vector3.Normalize(at - eye), Vector3.Normalize(frame.Aim - frame.Eye)) > 0.99998f, $"towards {frame.Aim}, not {at}");
    }

    /// <summary>A view of a spot moves the line's own marks, and undoing it puts back all of it at once. Its marks are shared, so what's to be done is asked first.</summary>
    [Fact]
    public void AViewOfASpotIsWhatTheLineShows() => With(Two, s =>
    {
        var (origin, was, before) = (Origin(s), Points(s), s.Plugins.GetJson(I08)!.ToJsonString());
        var (eye, at) = (origin + new Vector3(21.5f, -17.25f, 70), origin + new Vector3(15, -20, 80));
        var aim = At(s, "0", eye, at);
        Assert.Null(aim.Who);
        // Line 2 has the camera's mark too, and the other scene, which counts from another number.
        var asked = Assert.Throws<ModEditException>(() => Edits(s).SetCamera(Plan(s, "0"), eye, aim, SharedMark.Ask)).Message;
        Assert.Equal("Mark 3, where its camera is, is used by another line of this scene and a line of The other too.", asked);
        Assert.Equal(before, s.Plugins.GetJson(I08)!.ToJsonString());

        var done = Edits(s).SetCamera(Plan(s, "0"), eye, aim, SharedMark.New);
        // Numbered on the stage from 2001, but the script counts from 3000, so its 1 to 4 are taken there and 5 is the next.
        Assert.Equal((5, 4), (Assert.Single(done.Made), Assert.Single(done.Moved)));
        Assert.Equal(was + 1, Points(s));
        IsShot(s, "0", eye, at);
        IsFine(s);
        Assert.Equal(17, Shown(s, "0", RecordId.Parse("shots:script/other")).Eye.X - origin.X, 2);
        s.Undo();
        Assert.Equal(before, s.Plugins.GetJson(I08)!.ToJsonString());
        Assert.Equal(3, (int)Setup(s, "0")[2]!["mark"]!);

        Edits(s).SetCamera(Plan(s, "0"), eye, aim, SharedMark.Move);
        Assert.Equal(was, Points(s));
        IsShot(s, "0", eye, at);
        Assert.Equal(21.5f, Shown(s, "0", RecordId.Parse("shots:script/other")).Eye.X - origin.X, 2);
    });

    /// <summary>Someone who's looked at is aimed at by the name the script has for them, and the shot goes with them as they're moved. The spot it was aimed at has no use left, and goes.</summary>
    [Fact]
    public void AViewOfSomeoneGoesWithThem() => With(Two, s =>
    {
        var origin = Origin(s);
        var eye = origin + new Vector3(13, -19, 73);
        var (film, span) = Film(s, "0");
        var alaron = film.EyesOf(0, span.Moment);
        var aim = At(s, "0", eye, alaron + new Vector3(0, -0.2f, 0));
        Assert.Equal((RecordId.Parse("hbht:who/leader"), Alaron), (aim.Who, aim.Entity));
        var was = Points(s);
        Edits(s).SetCamera(Plan(s, "0"), eye, aim, SharedMark.New);
        Assert.Equal("""{"op":"camera.lookAt","entity":"hbht:who/leader"}""", Setup(s, "0")[3]!.ToJsonString());
        // One made and one gone.
        Assert.Equal(was, Points(s));
        Assert.False(StageMarks.On(s.Plugins, I08).ContainsKey(3004));
        IsShot(s, "0", eye, aim.At);
        IsFine(s);

        // What put him there is moved.
        (film, span) = Film(s, "1");
        var sent = film.SentTo(0, span.Moment)!.Value;
        Assert.Equal((Talk, 0, 3001, true), (sent.Script, sent.Node, sent.Mark, sent.ComesIn));
        var user = new MarkUser(sent.Script, sent.Marks, new NamedMark(0, 1, MarkUse.Spawn, RecordId.Parse("hbht:who/leader")));
        Edits(s).MoveMark(3001, origin + new Vector3(14, -20.7f, 78), [user], SharedMark.Move, "Move Alaron");
        var frame = Shown(s, "0");
        Assert.Equal((14, 78), ((int)MathF.Round(frame.Bodies[0].Position.X - origin.X), (int)MathF.Round(frame.Bodies[0].Position.Z - origin.Z)));
        Assert.True(Vector3.Distance(frame.Aim, frame.Bodies[0].Position) < 1.5f);
        Assert.Equal("Move Alaron", s.Undo()!.What);
    });

    /// <summary>A line with no camera gets a cut, a glide ends at the view, turning as it goes, one that goes round begins from it, and a choice's is its menu's.</summary>
    [Fact]
    public void WhatTheLineDoesWithItsCameraStays() => With(Two, s =>
    {
        var origin = Origin(s);
        var (eye, at) = (origin + new Vector3(12.5f, -18, 71), origin + new Vector3(24, -19, 84));
        Assert.Equal(ShotWay.Added, Plan(s, "1").Way);
        Edits(s).SetCamera(Plan(s, "1"), eye, At(s, "1", eye, at), SharedMark.Ask);
        Assert.Equal(["camera.cutTo", "camera.lookAt"], Setup(s, "1").Select(o => (string?)o!["op"]));
        IsShot(s, "1", eye, at);
        IsFine(s);

        Assert.Equal(ShotWay.Move, Plan(s, "2").Way);
        eye += new Vector3(3, 1, 0);
        Edits(s).SetCamera(Plan(s, "2"), eye, At(s, "2", eye, at), SharedMark.New);
        Assert.Equal(["camera.moveTo", "camera.turnTo"], Setup(s, "2").Select(o => (string?)o!["op"]));
        Assert.All(Setup(s, "2"), o => Assert.Equal(40, (int)o!["ticks"]!));
        IsShot(s, "2", eye, at);

        Assert.Equal(ShotWay.Round, Plan(s, "3").Way);
        Edits(s).SetCamera(Plan(s, "3"), eye, At(s, "3", eye, at), SharedMark.New);
        Assert.Equal(["camera.cutTo", "camera.goRound"], Setup(s, "3").Select(o => (string?)o!["op"]));
        var (film, span) = Film(s, "3");
        Assert.True(Vector3.Distance(eye, film.Frames[span.First].Eye) < 0.3f);

        // One that says nothing sets it moving, and the line after it is come to at once.
        s.Edit("Begin the glide a step before", mod => mod.Change(Talk, r => r["nodes"]!.AsArray()[1]!["setup"] = JsonNode.Parse("""[ { "op": "camera.moveTo", "mark": 1, "ticks": 30 } ]""")));
        s.Edit("With nothing said", mod => mod.Change(Talk, r => r["nodes"]!.AsArray()[1]!["text"] = ""));
        s.Edit("And none in the next", mod => mod.Change(Talk, r => r["nodes"]!.AsArray()[2]!.AsObject().Remove("setup")));
        Assert.Equal(new ShotPlan("1", ShotWay.Move, 0, null), Plan(s, "2"));
        eye += new Vector3(-1, 0, 1);
        Edits(s).SetCamera(Plan(s, "2"), eye, At(s, "2", eye, at), SharedMark.New);
        IsShot(s, "2", eye, at);

        Assert.Equal("4", Plan(s, "5").Line);
        eye += new Vector3(1, 0, 1);
        Edits(s).SetCamera(Plan(s, "5"), eye, At(s, "5", eye, at), SharedMark.New);
        Assert.Null(new ScriptForm(s, Talk).Graph["5"]!.Json["setup"]);
        IsShot(s, "5", eye, at);
        IsFine(s);
    });

    /// <summary>Every shot that's found for a line is what the line then shows, in place of what it did with the camera, and what else used its marks keeps them.</summary>
    [Fact]
    public void AShotThatsFoundIsWhatTheLineShows() => With(Two, s =>
    {
        var script = s.Plugins.Get<ScriptRecord>(Talk);
        var start = Start(s, Talk);
        var scene = new StageScene(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), start);
        IReadOnlyList<FoundShot> Found(string key, int[] focus)
        {
            var (film, span) = Film(s, key);
            var people = ShotFinder.People(film, span, StageShot.Targets(film, span, script, StageDirector.NodeOf(s.Plugins, Talk, key)!.Value));
            Assert.Equal(2, people.Count);
            return new ShotFinder(people, scene.Zone.World, scene.Drawn, hasBox: true).Find([0, 1], focus);
        }

        var shots = Found("0", [1]);
        Assert.Contains(shots, f => f.Size == ShotSize.Close);
        Assert.Contains(shots, f => f is { Size: ShotSize.Shoulder, Over: 0 });
        foreach (var shot in shots.DistinctBy(f => f.Size))
        {
            Edits(s).SetShot(Plan(s, "0"), shot.Eye, shot.Aim);
            Assert.Equal(["actor.spawn", "actor.spawn", "camera.cutTo", "camera.lookAt"], Setup(s, "0").Select(o => (string?)o!["op"]));
            IsShot(s, "0", shot.Eye, shot.Aim.At);
            IsFine(s);
            Assert.Equal(17, Shown(s, "0", RecordId.Parse("shots:script/other")).Eye.X - Origin(s).X, 2);
            s.Undo();
        }

        // A glide and a turn round her are given up for it, and a choice's is its menu's.
        var both = Found("2", [0, 1])[0];
        Assert.Equal((RecordId.Parse("hbht:who/leader"), Brenna), (both.Aim.Who, both.Aim.And));
        foreach (var (key, line) in new[] { ("2", "2"), ("3", "3"), ("5", "4") })
        {
            Edits(s).SetShot(Plan(s, key), both.Eye, both.Aim);
            Assert.Equal(["camera.cutTo", "camera.lookAt"], Setup(s, line).Select(o => (string?)o!["op"]));
            IsShot(s, key, both.Eye, both.Aim.At);
            IsFine(s);
        }

        // How long later moves take stays, and one that a step before set going is given up where it's set going.
        s.Edit("Two shots in one line", mod => mod.Change(Talk, r => r["nodes"]!.AsArray()[7]!["setup"] = JsonNode.Parse("""
            [ { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.time", "ticks": 40 }, { "op": "camera.moveTo", "mark": 1 } ]
            """)));
        Edits(s).SetShot(Plan(s, "7"), both.Eye, both.Aim);
        Assert.Equal(["camera.cutTo", "camera.lookAt", "camera.time"], Setup(s, "7").Select(o => (string?)o!["op"]));
        IsShot(s, "7", both.Eye, both.Aim.At);
        s.Edit("A glide from a step that says nothing", mod => mod.Change(Talk, r =>
        {
            r["nodes"]!.AsArray()[0]!["text"] = "";
            r["nodes"]!.AsArray()[0]!["setup"]!.AsArray().Add(JsonNode.Parse("""{ "op": "camera.moveTo", "mark": 1, "ticks": 90 }"""));
        }));
        Edits(s).SetShot(Plan(s, "1"), both.Eye, both.Aim);
        IsShot(s, "1", both.Eye, both.Aim.At);
    });

    /// <summary>A shot that moves goes as it was shown to, on a side track of its own, and the player reads on as before. Another takes its place, and a still one, here or on the next line, ends it.</summary>
    [Fact]
    public void AMovingShotGoesAsItWasShown() => With(Two, s =>
    {
        // Nothing of the talk's own has the camera after the first line.
        s.Edit("Leave the camera be", mod => mod.Change(Talk, r =>
        {
            foreach (var n in new[] { 2, 3 })
                r["nodes"]!.AsArray()[n]!.AsObject().Remove("setup");
        }));
        var script = s.Plugins.Get<ScriptRecord>(Talk);
        var scene = new StageScene(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), Start(s, Talk));
        var (film, span) = Film(s, "1");
        var (length, points, count) = (span.Last - span.First, Points(s), script.Nodes.Count);
        var finder = new ShotFinder(ShotFinder.People(film, span, StageShot.Targets(film, span, script, 1)), scene.Zone.World, scene.Drawn, hasBox: true);
        var ticks = length - 20;
        foreach (var (move, focus, atSpot) in new[] { (ShotMove.PushIn, new[] { 1 }, false), (ShotMove.PullOut, [0, 1], false), (ShotMove.Orbit, [1], false), (ShotMove.PushIn, [1], true), (ShotMove.Orbit, [0, 1], true), (ShotMove.Drift, [1], false) })
        {
            var found = finder.Find([0, 1], focus, move: move, ticks: ticks, atSpot: atSpot);
            Assert.NotEmpty(found);
            var shot = found[0];
            var motion = shot.Motion!;
            Assert.Equal((move, ticks, atSpot), (motion.Move, motion.Ticks, shot.Aim.Who is null));
            Edits(s).SetShot(Plan(s, "1"), shot.Eye, shot.Aim, motion);
            IsFine(s);
            Assert.Equal(("track.start", "camera"), Setup(s, "1") is [{ } only] ? ((string?)only["op"], (string?)only["track"]) : default);
            var (played, at) = Film(s, "1");
            Assert.Equal(length, at.Last - at.First);
            // It starts within a few ticks of the line.
            var worst = Enumerable.Range(0, 6).Min(late => Enumerable.Range(6, ticks - 6).Max(i => motion.At(i - late) is var (eye, aim) && played.Frames[at.First + i] is var frame
                ? Math.Max(Vector3.Distance(eye, frame.Eye), 2 * (1 - Vector3.Dot(Vector3.Normalize(aim - eye), Vector3.Normalize(frame.Aim - frame.Eye)))) : 0));
            Assert.True(worst < 0.05f, $"{move} is {worst} off");
        }
        // Each took the last one's place, marks and all: the drift has four of its own, and two nodes.
        Assert.Equal((points + 4, count + 2), (Points(s), s.Plugins.Get<ScriptRecord>(Talk).Nodes.Count));

        // Another on the next line has a track of its own, which takes the camera, and a cut after that takes it back with nothing to stop.
        var orbit = finder.Find([0, 1], [0], move: ShotMove.Orbit)[0];
        Edits(s).SetShot(Plan(s, "2"), orbit.Eye, orbit.Aim, orbit.Motion);
        Assert.Equal("camera2", (string?)Setup(s, "2")[0]!["track"]);
        var still = finder.Find([0, 1], [0, 1])[0];
        Edits(s).SetShot(Plan(s, "3"), still.Eye, still.Aim);
        IsShot(s, "3", still.Eye, still.Aim.At);
        Assert.DoesNotContain(Film(s, "3").Film.Problems.ToList(), p => p.Node < 4);

        // A still one in its place takes it out, as does a view.
        Edits(s).SetShot(Plan(s, "1"), still.Eye, still.Aim);
        Edits(s).SetCamera(Plan(s, "2"), still.Eye, still.Aim, SharedMark.Ask);
        foreach (var key in new[] { "1", "2" })
        {
            Assert.Equal(["camera.cutTo", "camera.lookAt"], Setup(s, key).Select(o => (string?)o!["op"]));
            IsShot(s, key, still.Eye, still.Aim.At);
        }
        Assert.Equal((points + 3, count), (Points(s), s.Plugins.Get<ScriptRecord>(Talk).Nodes.Count));
        IsFine(s);
    });

    /// <summary>Aimed at a mark, a shot of someone is the same on a line where they're elsewhere, as before they walk into it. Aimed at them it turns to where they are.</summary>
    [Fact]
    public void AShotAtAMarkWaitsForWhoWalksIn() => With(Two, s =>
    {
        // She starts well off to the side, and walks in to her place after the first line.
        var origin = Origin(s);
        s.Edit("Have her walk in", mod => mod.Change(Talk, r =>
        {
            r["nodes"]!.AsArray()[0]!["setup"]!.AsArray()[1]!["mark"] = 1;
            r["nodes"]!.AsArray()[0]!["setup"]!.AsArray()[0]!["mark"] = 3;
            r["nodes"]!.AsArray()[1]!["effect"] = JsonNode.Parse("""{ "op": "actor.walkTo", "entity": "aidyn:entity/0x0243", "mark": 2 }""");
            r["nodes"]!.AsArray()[2]!.AsObject().Remove("setup");
        }));
        IsFine(s);
        var (film, span) = Film(s, "2");
        var people = ShotFinder.People(film, span, StageShot.Targets(film, span, s.Plugins.Get<ScriptRecord>(Talk), 2));
        var her = people.Single(p => p.Entity == Brenna);
        var scene = new StageScene(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), Start(s, Talk));
        var finder = new ShotFinder(people, scene.Zone.World, scene.Drawn, hasBox: true);
        var all = people.Select(p => p.Actor).ToList();
        foreach (var atSpot in new[] { true, false })
        {
            var shot = finder.Find(all, [her.Actor], atSpot: atSpot)[0];
            Assert.Equal(atSpot, shot.Aim.Who is null);
            Edits(s).SetShot(Plan(s, "2"), shot.Eye, shot.Aim);
            Edits(s).MoveShot("2", "1", copies: true);
            IsFine(s);
            var frame = Shown(s, "1");
            var isSame = Vector3.Dot(Vector3.Normalize(frame.Aim - frame.Eye), Vector3.Normalize(her.Eyes - shot.Eye)) > 0.9999f;
            Assert.Equal(atSpot, isSame);
        }
    });

    /// <summary>A shot that's copied or moved to another line is seen there as it was, and the marks of the one that was there go.</summary>
    [Fact]
    public void AShotIsSeenTheSameOnAnotherLine() => With(Two, s =>
    {
        var (points, eye, other) = (Points(s), Origin(s) + new Vector3(15, -18.9f, 73), Origin(s) + new Vector3(19, -18.9f, 73));
        var at = Origin(s) + new Vector3(17, -19, 77);
        Edits(s).SetShot(Plan(s, "1"), eye, ShotAim.Spot(at));
        Edits(s).SetShot(Plan(s, "3"), other, ShotAim.Spot(at));
        Assert.Equal(points + 4, Points(s));
        Assert.Equal("3", Edits(s).MoveShot("1", "3", copies: true));
        IsFine(s);
        IsShot(s, "1", eye, at);
        IsShot(s, "3", eye, at);
        Assert.Equal(points + 2, Points(s));
        // All of it is one step back.
        s.Undo();
        IsShot(s, "3", other, at);
        Assert.Equal(points + 4, Points(s));
        Edits(s).MoveShot("1", "3", copies: false);
        IsShot(s, "3", eye, at);
        Assert.Null(new ScriptForm(s, Talk).Graph["1"]!.Json["setup"]);
        IsFine(s);
    });

    /// <summary>A 180° line holds from the line that sets it until one that sets another or ends it, whoever has the place in the party, and the scene plays as it did.</summary>
    [Fact]
    public void ALineOfActionHoldsTillItsChanged() => With(Two, s =>
    {
        var leader = RecordId.Parse("hbht:who/leader");
        StageSides? At(string key, bool hasOwn = true) => Film(s, key) is var (film, span) ? StageSides.At(s.Plugins, film, span, Talk, StageDirector.NodeOf(s.Plugins, Talk, key)!.Value, hasOwn) : null;
        var form = new ScriptForm(s, Talk);
        var frames = Film(s, "0").Film.Frames.ToList();
        Assert.Null(At("2"));
        form.SetLineOfAction("1", new LineOfAction(leader, Brenna));
        IsFine(s);
        Assert.Equal("180° line: The party's leader left, Brenna right", form.SaysLineOfAction(form.Graph["1"]!), ignoreCase: true);
        Assert.Null(At("0"));
        Assert.Equal(new StageSides(Alaron, Brenna, Talk, 1), At("1"));
        Assert.Null(At("1", hasOwn: false));
        Assert.Equal(new StageSides(Alaron, Brenna, Talk, 1), At("5"));
        form.SetLineOfAction("2", new LineOfAction(Brenna, leader));
        Assert.Equal((Brenna, Alaron, 2), At("3") is { } now ? (now.Left, now.Right, now.Node) : default);
        Assert.Equal(1, At("2", hasOwn: false)!.Node);
        form.SetLineOfAction("2", new LineOfAction(Off: true));
        IsFine(s);
        Assert.Equal("""{"off":true}""", form.Graph["2"]!.LineOfAction!.ToJsonString());
        Assert.Null(At("3"));
        form.SetLineOfAction("2", null);
        Assert.Null(form.Graph["2"]!.LineOfAction);
        Assert.Equal(1, At("3")!.Node);
        Assert.Equal(frames.Select(f => (f.Eye, f.Aim)), Film(s, "0").Film.Frames.ToList().Select(f => (f.Eye, f.Aim)));
    });

    /// <summary>A mark that others use is given to the line alone, or moved for them all, and one that's missing is made with the number that's named.</summary>
    [Fact]
    public void AMarkIsMovedForAllOrForOne() => With(Two, s =>
    {
        var origin = Origin(s);
        var use = Edits(s).User(new NamedMark(0, 2, MarkUse.Spawn, Brenna));
        // The two scenes: 2 of the talk's is 3002, which the other's calls 3 and doesn't use, and 3001 is its 2.
        Assert.Null(Edits(s).Others(3002, [use]));
        var alaron = Edits(s).User(new NamedMark(0, 1, MarkUse.Spawn, RecordId.Parse("hbht:who/leader")));
        Assert.Equal("a line of The other", Edits(s).Others(3001, [alaron]));
        Assert.Contains("is used by a line of The other too", Assert.Throws<ModEditException>(() => Edits(s).MoveMark(3001, origin, [alaron], SharedMark.Ask, "Move Alaron")).Message);
        Assert.Equal([5], Edits(s).MoveMark(3001, origin + new Vector3(20, -20.7f, 80), [alaron], SharedMark.New, "Move Alaron").Made);
        Assert.Equal((5, 2), ((int)Setup(s, "0")[0]!["mark"]!, (int)Setup(s, "0")[1]!["mark"]!));
        Assert.Equal(20, Shown(s, "0").Bodies[0].Position.X - origin.X, 1);
        Assert.Equal(15.8, Shown(s, "0", RecordId.Parse("shots:script/other")).Bodies[0].Position.X - origin.X, 1);

        Assert.Contains(StageNote.Of(s.Plugins, s.Plugins.Get<ScriptRecord>(Talk), I08, 3000, []), n => n is { Fault: StageFault.NoMark, Mark: 77 });
        Edits(s).MakeMark(77, origin + new Vector3(18, -20.7f, 60));
        Assert.Empty(StageNote.Of(s.Plugins, s.Plugins.Get<ScriptRecord>(Talk), I08, 3000, []));
        Assert.Equal(origin + new Vector3(18, -20.7f, 60), Film(s, "7").Film.Stage.PointAt(3077));
        Assert.Throws<ModEditException>(() => Edits(s).MakeMark(77, origin));
        IsFine(s);
        Assert.DoesNotContain(ModNotes.Of(s), n => n.Record == I08);
    });

    /// <summary>
    /// A camera set on a mark that someone starts at says who, with whether they'd have any ground where it's to go, and with a mark of its own for the camera they stay where they were: the user's Alaron, who
    /// fell out of the world as the camera's mark 39 was moved over the water.
    /// </summary>
    [Fact]
    public void ACamerasMarkSaysWhoStartsThere() => With(Two, s =>
    {
        var id = Script(0x039B);
        var start = StageStart.Of(s.Catalog, id)[0];
        var edits = new StageEdits(s, id, start.Stage, start.Start.Marks);
        var origin = ChunkPlace.Of(s.Plugins, start.Stage) is { } place ? place.Set.Origin(place.Chunk) : default;
        var scene = new StageScene(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), start);
        var (film, span) = Film(s, "11", id);
        var plan = edits.PlanOf("11", film, span);
        var (water, bridge) = (origin + new Vector3(84.57f, -14.97f, 91.13f), origin + new Vector3(70, -18, 85));
        var aim = ShotAim.Spot(origin + new Vector3(70, -19, 74));
        const string Who = "Alaron starts at mark 39, so moving it moves Alaron too. ";
        Assert.StartsWith($"{Who}There's no ground at the new place, so Alaron would fall out of the world. Mark 39, where its camera is, is used by ", edits.ShotOthers(plan, aim, water, scene.HasGround));
        Assert.StartsWith($"{Who}Mark 39, where its camera is", edits.ShotOthers(plan, aim, bridge, scene.HasGround));
        // Whoever it's moved for needn't be told of themselves.
        var spawn = edits.User(new NamedMark(4, 39, MarkUse.Spawn, Alaron));
        Assert.Null(edits.People(spawn.Mark, [spawn]));

        var stood = Shown(s, "4", id).Bodies[2].Position;
        edits.SetCamera(plan, water, aim, SharedMark.New);
        Assert.Equal(stood, Shown(s, "4", id).Bodies[2].Position);
        Assert.Empty(Film(s, "11", id).Film.Misplaced.ToList());
        IsFine(s);
        s.Undo();
        edits.SetCamera(plan, water, aim, SharedMark.Move);
        Assert.Contains(Film(s, "11", id).Film.Misplaced.ToList(), m => m.Falls && m.By.Node == 4);
    });

    /// <summary>One of the base game's scenes is changed as a patch, whose lines and marks are otherwise the game's.</summary>
    [Fact]
    public void ABaseScenesCameraIsAPatchOfTheMods() => With(Two, s =>
    {
        var id = Script(0x0391);
        var start = StageStart.Of(s.Catalog, id)[0];
        var script = s.Plugins.Get<ScriptRecord>(id);
        var node = script.Nodes.First(n => (n.Setup ?? []).OfType<ScriptOp.CameraCutTo>().Any(c => c.Mark is not null));
        var edits = new StageEdits(s, id, start.Stage, start.Start.Marks);
        var origin = ChunkPlace.Of(s.Plugins, start.Stage) is { } place ? place.Set.Origin(place.Chunk) : default;
        var (film, span) = Film(s, StageDirector.KeyOf(node), id);
        edits.SetCamera(edits.PlanOf(StageDirector.KeyOf(node), film, span), origin + new Vector3(20, -18, 70), ShotAim.Spot(origin + new Vector3(20, -20, 80)), SharedMark.New);
        IsFine(s);
        Assert.Equal(ChangeKind.Changed, s.ChangeTo(id)!.Kind);
        var changed = s.Plugins.Get<ScriptRecord>(id);
        Assert.Equal(script.Nodes.Count, changed.Nodes.Count);
        Assert.All(changed.Nodes.Where(n => n.Index != node.Index), n => Assert.Equal(script.NodeAt(n.Index)!.Text, n.Text));
    });

    /// <summary>A mark of a mod's that repeats one of its chunk's is noted, with one that's free. The base game's own that do aren't.</summary>
    [Fact]
    public void AMarkThatRepeatsOneIsNoted() => With(Two, s =>
    {
        IEnumerable<ModNote> Marks() => ModNotes.Of(s).Where(n => n.Record == I08);
        Assert.Empty(Marks());
        s.Edit("Repeat it", mod => mod.Change(I08, json => json["objects"]!.AsArray().First(o => o!["index"]!.ToString() == "shots:b")!["mark"] = 3001));
        var note = Assert.Single(Marks());
        Assert.Equal((I08, "objects[shots:b].mark"), (note.Record, note.Path));
        Assert.Contains("Mark 3001 is", note.Says);
        Assert.Contains("3002 is free", note.Says);
        // The base's.
        var taken = s.Plugins.Get<ChunkRecord>(I08).Objects.OfType<ReferencePointObject>().First(p => p.Mark is > 0 and < 2000).Mark!.Value;
        s.Edit("Take the game's", mod => mod.Change(I08, json => json["objects"]!.AsArray().First(o => o!["index"]!.ToString() == "shots:b")!["mark"] = taken));
        Assert.Equal("objects[shots:b].mark", Assert.Single(Marks()).Path);
    });

    /// <summary>A conversation that a cut-scene runs is on the cut-scene's stage, at the moment it's run, and its camera is set there as the cut-scene's own is.</summary>
    [Fact]
    public void AConversationThatASceneRunsIsOnItsStage() => With(Two, s =>
    {
        var shared = RecordId.Parse("shots:script/shared");
        s.Edit("Share a talk", mod =>
        {
            mod.Set(shared, (JsonObject)JsonNode.Parse("""
                { "id": "shots:script/shared", "label": "Shared", "number": 0, "mode": "Conversation", "entities": ["aidyn:entity/0x0243"], "nodes": [
                  { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Said in both." } ] }
                """)!);
            mod.Change(Talk, r => r["nodes"]!.AsArray()[1]!["effect"] = JsonNode.Parse("""{ "op": "script.call", "scripts": ["shots:script/shared"], "marks": 0 }"""));
        });
        IsFine(s);
        Assert.Equal(Talk, Start(s, shared).Script);
        var (film, span) = Film(s, "0", shared);
        Assert.Equal(2, film.Frames[span.Moment].Bodies.Length);
        var origin = Origin(s);
        var (eye, edits) = (origin + new Vector3(20, -18, 71), new StageEdits(s, shared, I08, span.Marks));
        edits.SetCamera(edits.PlanOf("0", film, span), eye, ShotAim.Spot(origin + new Vector3(17, -20, 77)), SharedMark.Ask);
        IsFine(s);
        Assert.True(Vector3.Distance(eye, Shown(s, "0", shared).Eye) < 0.02f);
    });

    /// <summary>What's drawn of the stage needn't be made again for a mark that was moved, which would have it flicker at each drag.</summary>
    [Fact]
    public void AMovedMarkLeavesTheSceneryAsItIs() => With(Two, s =>
    {
        StageScene Scene() => new(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), Start(s, Talk));
        var before = Scene();
        Edits(s).MoveMark(3004, Origin(s) + new Vector3(16, -19, 78), [], SharedMark.Move, "Move it");
        Assert.True(Scene().IsLike(before));
        s.Edit("Move a thing", mod => mod.Change(I08, json => json["objects"]!.AsArray().First(o => (string?)o!["type"] == "scene")!["position"]![0] = 1));
        Assert.False(Scene().IsLike(before));
    });

    /// <summary>Someone who's dragged over the edge of the stage's chunk stops inside it, with why said, and is where they were let go of as the scene is played. No edit puts them past it either.</summary>
    [Fact]
    public void NobodyIsPutPastTheEdgeOfTheStage() => With(Two, s =>
    {
        var origin = Origin(s);
        // By the west edge, where the ground goes on into the next chunk.
        Edits(s).MoveMark(3002, origin + new Vector3(5, -20.7f, 52), [], SharedMark.Move, "Move it there");
        var (film, span) = Film(s, "0");
        var script = s.Plugins.Get<ScriptRecord>(Talk);
        var handles = new StageHandles(s, script, "0", film, span, StageDiagram.Of(film, span, s.Plugins, script, 0));
        var brenna = Enumerable.Range(0, film.Frames[span.Moment].Bodies.Length).First(i => film.Actors[i].Entity == Brenna);
        var held = handles.Actor(brenna, span.Moment)!;
        var drag = handles.Drag(new MapGround(s.Plugins, film.Stage.Set), held);
        var (eye, to) = (origin + new Vector3(9, -8, 45), origin + new Vector3(-9, -20.7f, 52));
        Assert.True(drag.Point(eye, Vector3.Normalize(to - eye)));
        Assert.Equal("Nobody leaves Overworld I08 in this scene, as it's staged there.", drag.Held);
        Assert.Equal(Body.EdgeMargin, drag.Places[0].X - origin.X, 3);

        Edits(s).MoveMark(held.Mark, drag.Places[0], held.Mine, SharedMark.Move, "Let go of her");
        IsFine(s);
        (film, span) = Film(s, "0");
        var (stands, mark) = (film.Frames[span.Moment].Bodies[brenna].Position, film.Stage.PointAt(3002)!.Value);
        Assert.True(Vector2.Distance(new(stands.X, stands.Z), new(mark.X, mark.Z)) < 0.01f, $"at {stands - origin}, not {mark - origin}");

        Assert.Throws<ModEditException>(() => Edits(s).MoveMark(3002, to, [], SharedMark.Move, "Past it"));
        // A camera may be anywhere, and its mark is the stage's all the same.
        Edits(s).MoveMark(3003, to, [], SharedMark.Move, "Past it");
        Assert.True(Vector3.Distance(to, Shown(s, "0").Eye) < 0.02f);
    });

    /// <summary>A scene that's staged in two chunks, each with marks of its own: a new mark's number is free in both, the one that hasn't it is told of, and making it there has the shot there too.</summary>
    [Fact]
    public void AnotherStageIsToldOfAndPutRight() => With(Two, s =>
    {
        var k08 = RecordId.Parse("aidyn:chunk/0/K08");
        var other = ChunkPlace.Of(s.Plugins, k08)! is var there ? there.Set.Origin(there.Chunk) : default;
        s.Edit("Stage it in K08 too", mod => mod.Merge(k08, (JsonObject)JsonNode.Parse("""
            { "objects": [
              { "type": "referencePoint", "index": "shots:c", "position": [74.8, -27, 48], "radius": 1, "mark": 5001, "key": "" },
              { "type": "referencePoint", "index": "shots:d", "position": [77.2, -27, 48], "radius": 1, "mark": 5002, "key": "" },
              { "type": "referencePoint", "index": "shots:e", "position": [76, -24.9, 43.4], "radius": 1, "mark": 5003, "key": "" },
              { "type": "referencePoint", "index": "shots:f", "position": [76, -25, 48], "radius": 1, "mark": 5004, "key": "" },
              { "type": "referencePoint", "index": "shots:taken", "position": [70, -27, 48], "radius": 1, "mark": 5005, "key": "" },
              { "type": "script", "index": "shots:three", "position": [76, -27, 48], "radius": 4, "tangible": true, "plays": "shots:script/talk", "stage": "aidyn:chunk/0/K08", "marks": 5000, "label": "Three" } ] }
            """)!));
        IsFine(s);
        var starts = StageStart.Of(s.Catalog, Talk);
        var (here, second) = (starts.Single(t => t.Stage == I08), starts.Single(t => t.Stage == k08));
        (StageFilm, StageSpan) On(StageStart start)
        {
            var run = new StageRun(new StageGiven(s.Plugins, GameState.NewGame(s.Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), start, StageRoute.Natural);
            while (run.Step())
            {
            }
            return (run.Film, run.Film.Find(Talk, 1)!.Value);
        }

        var (film, span) = On(here);
        var edits = new StageEdits(s, Talk, I08, 3000);
        var done = edits.SetCamera(edits.PlanOf("1", film, span), Origin(s) + new Vector3(20, -18, 71), ShotAim.Spot(Origin(s) + new Vector3(17, -20, 77)), SharedMark.Ask);
        // 5 is free in I08 and some other mark in K08.
        Assert.Equal([6, 7], done.Made);
        Assert.Equal([k08], done.Without);
        Assert.Equal("It's staged in Overworld K08 too, which has no mark 6 or 7 yet", done.SaysWithout(s.Plugins));

        IEnumerable<int?> Missing() => StageNote.Of(s.Plugins, s.Plugins.Get<ScriptRecord>(Talk), k08, 5000, []).Where(n => n.Fault == StageFault.NoMark).Select(n => n.Mark).Where(m => m != 77);
        Assert.Equal([6, 7], Missing());
        var eye = other + new Vector3(80, -23, 42);
        Assert.Empty(new StageEdits(s, Talk, k08, 5000).MakeMark(6, eye).Without);
        new StageEdits(s, Talk, k08, 5000).MakeMark(7, other + new Vector3(76, -26, 48));
        Assert.Empty(Missing());
        IsFine(s);
        (film, span) = On(second);
        Assert.True(Vector3.Distance(eye, film.Frames[span.Moment].Eye) < 0.02f);
    });
}
