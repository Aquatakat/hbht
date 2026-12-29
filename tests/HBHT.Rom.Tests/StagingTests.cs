using System.Numerics;
using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Cut-scenes filmed on their stages for the editor (docs/systems/editor.md#a-cut-scene-on-its-stage), over NA 1.0's import.</summary>
public sealed class StagingTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Talk = RecordId.Parse("road:script/talk"), Alaron = Ids.Alaron, Brenna = Entity(0x0243), Abrecan = Entity(0x023E);

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static StageGiven Given(PluginSet set) => new(set, GameState.NewGame(set).Save() with { Plugins = [] }, new Dictionary<RecordId, int>());

    /// <summary>What there's to see of a line, once it's worked out.</summary>
    private static StageLook Look(StageDirector director, RecordId script, string key)
    {
        using var more = new AutoResetEvent(false);
        void Tell() => more.Set();
        director.Changed += Tell;
        try
        {
            StageLook look;
            for (var tries = 0; (look = director.Look(script, key)).IsWorking; tries++)
            {
                Assert.True(tries < 600, $"{script} {key} is never worked out.");
                more.WaitOne(200);
            }
            return look;
        }
        finally
        {
            director.Changed -= Tell;
        }
    }

    private static StageDirector Fresh(PluginSet set, StageStart start)
    {
        var director = new StageDirector();
        director.Follow(Given(set), start);
        return director;
    }

    /// <summary>
    /// Every twelfth of the base game's cut-scenes, filmed, against the same in the headless game with the same presses on the same ticks: the camera and everyone in it are where the game has them,
    /// each tick to its end.
    /// </summary>
    [Fact]
    public void AFilmHasTheCameraAndEveryoneWhereTheGameDoes()
    {
        var set = fixture.Data.Set;
        var catalog = PluginCatalog.Build(set);
        var starts = set.All<ScriptRecord>(RecordTypes.Script).Where(s => s.Mode == ScriptMode.Cutscene).OrderBy(s => s.Id.Key, StringComparer.Ordinal).Select(s => StageStart.Of(catalog, s.Id).FirstOrDefault())
            .OfType<StageStart>().Where((_, i) => i % 12 == 0).ToList();
        Assert.InRange(starts.Count, 15, 30);
        Parallel.ForEach(starts, start =>
        {
            var host = HeadlessHost.NewGame(set);
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            host.Conversations = new NeverReads();
            host.Session.Cue(set.Get<ScriptRecord>(start.Script), start.Start, start.Stage);
            Assert.Equal(HostRun.Done, host.RunUntil(h => h.Session.Scene is not null, 2_000));
            var scene = host.Session.Scene!;
            var run = new StageRun(new StageGiven(set, host.Game.Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), start, StageRoute.Natural);
            run.Pressed = action => host.Press(action);
            var tick = 0;
            while (run.Step() && host.Session.Scene == scene)
            {
                host.Step();
                tick++;
                var frame = run.Film.Frames[run.Film.Frames.Count - 1];
                Assert.True(Vector3.Distance(frame.Eye, scene.Camera.Position) < 0.05f, $"{start.Script} tick {tick}: the camera's at {frame.Eye}, and the game's at {scene.Camera.Position}");
                Assert.True(Vector3.Distance(frame.Aim, scene.Camera.Aim) < 0.05f, $"{start.Script} tick {tick}: the camera looks at {frame.Aim}, and the game's at {scene.Camera.Aim}");
                Assert.Equal(scene.Actors.Count, frame.Bodies.Length);
                for (var i = 0; i < frame.Bodies.Length; i++)
                {
                    Assert.Equal(scene.Actors[i].Entity, run.Film.Actors[i].Entity);
                    Assert.True(Vector3.Distance(frame.Bodies[i].Position, scene.Actors[i].Body.Sphere.Position) < 0.05f,
                        $"{start.Script} tick {tick}: {scene.Actors[i].Entity} is at {frame.Bodies[i].Position}, and the game's at {scene.Actors[i].Body.Sphere.Position}");
                }
                Assert.Equal(scene.Page?.Line.Text, frame.Page?.Line.Text);
            }
            Assert.True(tick > 100, $"{start.Script} was over in {tick} ticks.");
        });
    }

    private sealed class NeverReads : IConversationPolicy
    {
        public int ReadTicks => int.MaxValue;

        public int Choose(ChoiceContext page) => 0;
    }

    /// <summary>
    /// The guide's cut-scene with side tracks, by a mod that's edited: whatever order its lines are looked at in, and after an edit to a line before, at or after the one looked at, each is what it is
    /// when it's worked out afresh.
    /// </summary>
    [Fact]
    public void JumpsAndEditsGiveWhatAFreshRunDoes()
    {
        var plugins = Path.GetDirectoryName(fixture.Data.Dir)!;
        var mod = Path.Combine(plugins, "road");
        try
        {
            Directory.CreateDirectory(Path.Combine(mod, "records"));
            File.WriteAllText(Path.Combine(mod, "plugin.json"), TempPlugins.Manifest("road", "aidyn"));
            File.WriteAllText(Path.Combine(mod, "records", "road.json"), CutSceneTrackTests.Guide());
            var session = ModSession.Open(plugins, "road");
            var form = new ScriptForm(session, Talk);
            using var director = new StageDirector();
            var start = StageStart.Of(session.Catalog, Talk)[0];
            Assert.Equal((RecordId.Parse("aidyn:chunk/0/I08"), RecordId.Parse("aidyn:mapobject/0/I08/road:stage")), (start.Stage, start.By));
            director.Follow(Given(session.Plugins), start);
            string[] keys = ["0", "1", "2", "3", "10", "20", "21"];
            var random = new Random(5);
            Same();
            var film = Look(director, Talk, "0").Film;
            // One that's after what's looked at leaves that as it is, at once.
            form.Write("3", "They'll have us in, and gladly.");
            director.Follow(Given(session.Plugins), start);
            var kept = director.Look(Talk, "1");
            Assert.False(kept.IsWorking);
            Assert.Same(film, kept.Film);
            Assert.True(director.Look(Talk, "3") is { IsWorking: true, Film: not null });
            Same();
            form.Write("0", "Something's wrong.");
            director.Follow(Given(session.Plugins), start);
            Assert.True(director.Look(Talk, "1") is { IsWorking: true, Film: not null });
            Same();
            // Something that the scene hasn't anything to do with.
            film = Look(director, Talk, "2").Film;
            var other = session.Plugins.GetJson(Entity(0x0205))!.DeepClone();
            other["name"] = "Odo";
            session.SetJson(Entity(0x0205), other.ToJsonString());
            director.Follow(Given(session.Plugins), start);
            Assert.Same(film, director.Look(Talk, "2").Film);

            void Same()
            {
                foreach (var key in keys.Concat(keys).OrderBy(_ => random.Next()))
                {
                    using var fresh = Fresh(session.Plugins, start);
                    var (there, expected) = (Look(director, Talk, key), Look(fresh, Talk, key));
                    Assert.Null(there.Why);
                    Assert.Equal(expected.Span, there.Span);
                    AssertSame(expected.Frame!, there.Frame!);
                }
            }
        }
        finally
        {
            Directory.Delete(mod, recursive: true);
        }
    }

    private static void AssertSame(StageFrame expected, StageFrame there)
    {
        Assert.Equal((expected.Eye, expected.Aim, expected.Brightness, expected.Middle, expected.Page?.Line.Text), (there.Eye, there.Aim, there.Brightness, there.Middle, there.Page?.Line.Text));
        Assert.Equal(expected.Bodies, there.Bodies);
    }

    /// <summary>A side track's line has the moment that the track comes to it, and the script's own goes on beside it.</summary>
    [Fact]
    public void ASideTracksLineIsSeenBesideTheScriptsOwn()
    {
        var set = fixture.Data.With(_temp, ("road", CutSceneTrackTests.Guide()));
        var start = StageStart.Of(PluginCatalog.Build(set), Talk)[0];
        using var director = Fresh(set, start);
        var runs = Look(director, Talk, "20");
        Assert.Equal("folk", runs.Span.Track);
        var diagram = StageDiagram.Of(runs.Film!, runs.Span, set, set.Get<ScriptRecord>(Talk), 20);
        var way = Assert.Single(diagram.Ways, w => w.Actor is not null);
        Assert.Equal("folk", way.Track);
        Assert.InRange(Vector3.Distance(way.Points[0], way.Points[^1]), 12, 16);
        Assert.Equal((2006, MarkUse.Walk), diagram.Marks.SelectMany(m => m.Here.Select(h => (m.Mark, h.Use))).Single());
        // The camera goes round the two of them, level.
        Assert.NotNull(runs.Frame!.Middle);
        Assert.Contains(diagram.Ways, w => w.Actor is null);
    }

    private const string Stage = """
        { "patch": "aidyn:chunk/0/I08", "objects": [
            { "type": "referencePoint", "index": "play:a", "position": [15.8, -20.7, 77], "radius": 1, "mark": 3001, "key": "" },
            { "type": "referencePoint", "index": "play:c", "position": [17, -18.6, 72.4], "radius": 1, "mark": 3003, "key": "" },
            { "type": "script", "index": "play:stage", "position": [17, -20.7, 77], "radius": 4, "tangible": true, "plays": "play:script/scene", "stage": "aidyn:chunk/0/I08", "marks": 3000, "label": "x" } ] },
        """;

    private (PluginSet Set, StageDirector Director, ScriptRecord Script) Scene(string nodes, string more = "")
    {
        var set = fixture.Data.With(_temp, ("play", $$"""[ {{Stage}} {{more}} { "id": "play:script/scene", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "aidyn:entity/0x0243"], "nodes": [ {{nodes}} ] } ]"""));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var script = set.Get<ScriptRecord>(RecordId.Parse("play:script/scene"));
        return (set, Fresh(set, StageStart.Of(PluginCatalog.Build(set), script.Id)[0]), script);
    }

    /// <summary>A line behind a test that doesn't hold is come to by supposing that it does, and one behind a choice by that choice. What nothing leads to is said not to be.</summary>
    [Fact]
    public void ALineIsComeToByTheWayThatSupposesTheLeast()
    {
        var (_, director, script) = Scene("""
            { "index": 0, "kind": "Line", "links": [1], "setup": [ { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 1 }, { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F" } ] },
            { "index": 1, "kind": "Menu", "speaker": "aidyn:entity/0x023F", "text": "Which?", "links": [2, 3] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "The one.", "links": [4] },
            { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "The other.", "links": [6] },
            { "index": 4, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:entity/0x0243" }, "links": [5, 6] },
            { "index": 5, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "I'm here.", "effect": { "op": "script.end" } },
            { "index": 6, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "No one is.", "effect": { "op": "script.end" } },
            { "index": 7, "kind": "Line", "text": "Never.", "effect": { "op": "script.end" } }
            """);
        using var _d = director;
        Assert.Empty(Look(director, script.Id, "6").Film!.Supposed.ToList());
        var there = Look(director, script.Id, "5");
        Assert.Equal((4, 1), Assert.Single(there.Film!.Supposed.ToList()) is var supposed ? (supposed.Node, supposed.Value) : default);
        Assert.Equal("I'm here.", there.Frame!.Page!.Line.Text);
        var other = Look(director, script.Id, "3");
        Assert.True(other.Span.Choice);
        Assert.Equal(2, other.Frame!.Page!.Choices.Count);
        Assert.Contains("Nothing", Look(director, script.Id, "7").Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// A line in a script further down a call's list, and one after the call, are come to through the scripts before it, with the menu in one of them ended. What would stop the list early is
    /// supposed not to be so, and what each script tests for is supposed for its own lines.
    /// </summary>
    [Fact]
    public void ALineIsComeToThroughTheScriptsBeforeItInAList()
    {
        var (_, director, script) = Scene("""
            { "index": 0, "kind": "Line", "links": [1], "setup": [ { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 1 }, { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F" } ] },
            { "index": 1, "kind": "Line", "effect": { "op": "script.call", "scripts": ["play:script/first", "play:script/second", "play:script/third"] }, "links": [2] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "That's all.", "links": [3] },
            { "index": 3, "kind": "Line", "effect": { "op": "script.call", "scripts": ["play:script/first", "play:script/third"], "stopWhen": { "op": "check.partySize", "between": { "min": 0, "max": 3 } } }, "links": [4] },
            { "index": 4, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "After the call.", "effect": { "op": "script.end" } }
            """, """
            { "id": "play:script/first", "number": 0, "mode": "Conversation", "nodes": [
              { "index": 0, "kind": "Menu", "speaker": "aidyn:entity/0x023F", "text": "First?", "links": [1, 2] },
              { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Ask again." },
              { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Go on.", "effect": { "op": "script.end" } } ] },
            { "id": "play:script/second", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Second." } ] },
            { "id": "play:script/third", "number": 0, "mode": "Conversation", "nodes": [
              { "index": 0, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:entity/0x0243" }, "links": [1] },
              { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Third." } ] },
            """);
        using var _d = director;
        RecordId second = RecordId.Parse("play:script/second"), third = RecordId.Parse("play:script/third");
        Assert.Equal([], Shown(second, "0", "Second."));
        Assert.Equal([], Shown(script.Id, "2", "That's all."));
        Assert.Equal([], Shown(script.Id, "4", "After the call."));
        // The first list that has it is the one it's shown in.
        Assert.Equal([(third, 0)], Shown(third, "1", "Third."));
        using (var fresh = Fresh(director.Given!.Plugins, director.Start!))
            Assert.Equal([(third, 0)], Look(fresh, third, "1").Film!.Supposed.ToList().Select(s => (s.Script, s.Node)));
        // What's supposed for a line further on isn't for one before it.
        Assert.Equal([], Shown(second, "0", "Second."));

        List<(RecordId, int)> Shown(RecordId of, string key, string text)
        {
            var look = Look(director, of, key);
            Assert.Null(look.Why);
            Assert.Equal(text, look.Frame!.Page!.Line.Text);
            return [.. look.Film!.SupposedBy(look.Span).Select(s => (s.Script, s.Node))];
        }
    }

    /// <summary>A line in a list that would stop at once in the editor's game is come to by supposing that what stops it isn't so, which is said by its range and not as a test's.</summary>
    [Fact]
    public void WhatStopsAListIsSupposedNotToBeSo()
    {
        var (_, director, script) = Scene("""
            { "index": 0, "kind": "Line", "links": [1], "setup": [ { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 1 }, { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F" } ] },
            { "index": 1, "kind": "Line", "effect": { "op": "script.call", "scripts": ["play:script/a", "play:script/b"], "stopWhen": { "op": "check.partySize", "between": { "min": 0, "max": 3 } } }, "links": [2] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "After.", "effect": { "op": "script.end" } }
            """, """
            { "id": "play:script/a", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "One." } ] },
            { "id": "play:script/b", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Two." } ] },
            """);
        using var _d = director;
        foreach (var (key, text) in new[] { ("a", "One."), ("b", "Two.") })
        {
            var look = Look(director, RecordId.Parse($"play:script/{key}"), "0");
            Assert.Null(look.Why);
            Assert.Equal(text, look.Frame!.Page!.Line.Text);
            var supposed = look.Film!.SupposedBy(look.Span).ToList();
            Assert.NotEmpty(supposed);
            Assert.All(supposed, s => Assert.True(s.Script == script.Id && s.Node == 1 && s.Ran is not null && !((ScriptOp.Check)s.Asks).Holds(s.Value)));
        }
        Assert.Equal("After.", Look(director, script.Id, "2").Frame!.Page!.Line.Text);
    }

    /// <summary>What's missing is noted at the line that asks for it.</summary>
    [Fact]
    public void WhatsMissingIsNotedWhereItsAskedFor()
    {
        var (set, director, script) = Scene("""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Before there's a camera.", "links": [1], "setup": [ { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 1 } ] },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Brenna never came.", "links": [2], "setup": [ { "op": "camera.cutTo", "mark": 3 }, { "op": "actor.face", "entity": "aidyn:entity/0x0243", "mark": 1 } ] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "This mark isn't there.", "effect": { "op": "script.end" }, "setup": [ { "op": "actor.face", "entity": "aidyn:entity/0x023F", "mark": 99 } ] }
            """);
        using var _d = director;
        Look(director, script.Id, "2");
        Assert.Equal([new StageNote(0, StageFault.NoCamera), new StageNote(1, StageFault.NoActor, Who: Brenna), new StageNote(2, StageFault.NoMark, 99, Alaron)],
            StageNote.Of(set, script, RecordId.Parse("aidyn:chunk/0/I08"), 3000, director.Films));
    }

    /// <summary>
    /// Someone brought in where there's no ground is noted at the line that brings them in, as is whoever walks off it, and someone who's put on a roof over their mark. A mark that's high over its ground, as a
    /// camera's is that someone starts at too, is nothing of the kind: the game sets them down.
    /// </summary>
    [Fact]
    public void WhoeverHasNoGroundIsNoted()
    {
        const string M06 = "aidyn:chunk/0/M06";
        string Scene(int mark) => $$"""
            [ { "patch": "{{M06}}", "objects": [
                { "type": "referencePoint", "index": "falls:off", "position": [84.57, -14.97, 91.13], "radius": 1, "mark": 3001, "key": "" },
                { "type": "referencePoint", "index": "falls:high", "position": [70.33, -12, 73.81], "radius": 1, "mark": 3002, "key": "" },
                { "type": "referencePoint", "index": "falls:eye", "position": [70, -17, 85], "radius": 1, "mark": 3003, "key": "" },
                { "type": "script", "index": "falls:one", "position": [70, -20.6, 75], "radius": 4, "tangible": true, "plays": "falls:script/one", "stage": "{{M06}}", "marks": 3000, "label": "" } ] },
              { "id": "falls:script/one", "label": "One", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F"], "nodes": [
                { "index": 0, "kind": "Line", "text": "", "links": [1], "setup": [ { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "mark": 1 } ] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Here I am, wherever that may be by now.", "effect": { "op": "script.end" }, "setup": [ { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": {{mark}} } ] } ] } ]
            """;
        foreach (var (mark, falls) in new[] { (1, true), (2, false) })
        {
            using var temp = new TempPlugins();
            var set = fixture.Data.With(temp, ("falls", Scene(mark)));
            var script = set.Get<ScriptRecord>(RecordId.Parse("falls:script/one"));
            using var director = Fresh(set, StageStart.Of(PluginCatalog.Build(set), script.Id)[0]);
            var look = Look(director, script.Id, "1");
            var notes = StageNote.Of(set, script, RecordId.Parse(M06), 3000, director.Films);
            Assert.Equal(falls ? [new StageNote(1, StageFault.NoGround, 1, Alaron)] : [], notes);
            var feet = look.Frame!.Bodies[0].Position.Y;
            Assert.True(falls ? feet < -40 : feet is > -21 and < -19, $"at {feet}");
        }
    }

    /// <summary>The base game's own scenes, as a new game has them play, have two in which someone falls, out of sight: Alaron, back in Port Saiid. No others are said to have anything wrong with their ground.</summary>
    [Fact]
    public void TheBaseGamesScenesHaveTheirGround()
    {
        var set = fixture.Data.Set;
        var catalog = PluginCatalog.Build(set);
        var found = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(set.All<ScriptRecord>(RecordTypes.Script).Where(s => s.Mode == ScriptMode.Cutscene).SelectMany(s => StageStart.Of(catalog, s.Id)).Where((s, i) => i % 6 == 0 || s.Script.Key is "0x0430" or "0x0478").Distinct(), start =>
        {
            var run = new StageRun(Given(set), start, StageRoute.Natural);
            while (run.Step())
            {
            }
            foreach (var one in run.Film.Misplaced.ToList())
                found.Add($"{one.By.Script.Key} {one.By.Node} {run.Film.Actors[one.Actor].Entity == Alaron} {one.Falls}");
        });
        Assert.Equal(["0x0430 2 True True", "0x0478 2 True True"], found.Order(StringComparer.Ordinal));
    }

    /// <summary>With nobody on the stage it's the picked spot that's looked at, or the top of the ground at the middle of the chunk, and never the chunk's corner at no height, which is under most of them.</summary>
    [Fact]
    public void AnEmptyStageIsLookedAtOnItsGround()
    {
        var (set, chunk) = (fixture.Data.Set, RecordId.Parse("aidyn:chunk/0/I08"));
        var place = ChunkPlace.Of(set, chunk)!;
        var origin = place.Set.Origin(place.Chunk);
        var scene = new StageScene(Given(set), new StageStart(Script(0x039B), new ScriptStart(), chunk, null));
        var spot = scene.Middle(new Vector3(17, -20.7f, 77)) - origin;
        Assert.Equal((17, 77), (spot.X, spot.Z));
        Assert.InRange(spot.Y, -21.7f, -19.7f);
        var middle = scene.Middle();
        Assert.Equal(origin + new Vector3(50, 0, 50), middle with { Y = origin.Y });
        Assert.True(scene.HasGround(middle));
        Assert.NotEqual(origin.Y, middle.Y);
    }

    /// <summary>It's played on from a line as the film had it by then, and each press from there is the player's.</summary>
    [Fact]
    public void ItsPlayedOnFromALine()
    {
        var set = fixture.Data.With(_temp, ("road", CutSceneTrackTests.Guide()));
        using var director = Fresh(set, StageStart.Of(PluginCatalog.Build(set), Talk)[0]);
        var look = Look(director, Talk, "2");
        var run = StageDirector.Again(director.Given!, look.Film!, look.Span.First);
        AssertSame(look.Film!.Frames[look.Span.First], run.Film.Frames[run.Film.Frames.Count - 1]);
        for (var i = 0; i < 600; i++)
            Assert.True(run.Step());
        Assert.Equal("And if they won't have us in?", run.Scene.Page!.Line.Text);
        Assert.True(run.Press(HBHT.Core.Ui.MenuAction.Accept));
        Assert.Equal("They will.", run.Scene.Page!.Line.Text);
    }
}
