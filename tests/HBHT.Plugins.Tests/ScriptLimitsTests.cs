using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>What a script can't do where it plays (<see cref="ScriptLimits"/>), a line's menu that says so (<see cref="ScriptMenu"/>), making a script of another kind, and notes (docs/systems/editor.md#what-cant-be-done-here).</summary>
public sealed class ScriptLimitsTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string key) => RecordId.Parse($"my:script/{key}");

    /// <summary>A mod with a talk that runs another, a scene that runs a talk, and a scene with a side track.</summary>
    private ModSession Session()
    {
        _temp.Aidyn();
        _temp.Mod("my", """
            [{ "id": "my:entity/ana" }, { "id": "my:flag/met" }, { "id": "my:backdrop/page" },
             { "id": "my:script/talk", "number": 0, "mode": "Conversation", "nodes": [
               { "index": 0, "kind": "Menu", "text": "Well?", "links": [1, 2] }, { "index": 1, "kind": "Line", "text": "Yes.", "effect": { "op": "flag.set", "flag": "my:flag/met" }, "links": [3] },
               { "index": 2, "kind": "Line", "text": "No.", "effect": { "op": "script.end" } }, { "index": 3, "kind": "If", "condition": { "op": "check.gold" }, "links": [4, 5] },
               { "index": 4, "kind": "Line", "text": "Rich.", "effect": { "op": "script.end" } }, { "index": 5, "kind": "Line", "text": "Poor.", "effect": { "op": "script.call", "scripts": ["my:script/other"] } }] },
             { "id": "my:script/other", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hm.", "effect": { "op": "script.end" } }] },
             { "id": "my:script/staged", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hm.", "setup": [{ "op": "camera.cutTo", "mark": 1 }] }] },
             { "id": "my:script/scene", "number": 0, "mode": "Cutscene", "nodes": [
               { "index": 0, "kind": "Line", "text": "Look!", "setup": [{ "op": "camera.cutTo", "mark": 1 }, { "op": "actor.spawn", "entity": "my:entity/ana", "mark": 2 }, { "op": "track.start", "track": "crowd", "node": 2 }], "links": [1] },
               { "index": 1, "kind": "Line", "text": "", "effect": { "op": "script.call", "scripts": ["my:script/staged"] } },
               { "index": 2, "kind": "Line", "effect": { "op": "script.wait", "ticks": 30 }, "note": "Keep it short." }] }]
            """);
        return ModSession.Open(_temp.Root, "my");
    }

    private static ScriptMenuItem Item(ScriptForm form, string key, ScriptGesture gesture) => Assert.Single(ScriptMenu.Of(form, key).SelectMany(g => g), i => i.Gesture == gesture);

    private static bool Has(ScriptForm form, string key, ScriptGesture gesture) => ScriptMenu.Of(form, key).SelectMany(g => g).Any(i => i.Gesture == gesture);

    [Fact]
    public void WhatOnlyACutSceneCanDoIsSaidOfTheRest()
    {
        var talk = new ScriptLimits(ScriptMode.Conversation, false);
        var scene = new ScriptLimits(ScriptMode.Cutscene, true);
        var staged = new ScriptLimits(ScriptMode.Conversation, true);
        var sign = new ScriptLimits(ScriptMode.Sign, false);
        Assert.Equal("Only a cut-scene can move the camera. This is a conversation: change it at the top of the page.", talk.WhyNot("camera.cutTo", OpUse.Setup));
        foreach (var op in new[] { "camera.cutTo", "camera.wait", "actor.spawn", "actor.walkTo", "actor.hold", "screen.dip", "track.start", "camera.goRound" })
        {
            Assert.NotNull(talk.WhyNot(op, OpUse.Setup));
            Assert.Null(scene.WhyNot(op, OpUse.Setup));
        }
        // One that a cut-scene runs is on its stage, but has no side tracks of its own.
        Assert.Null(staged.WhyNot("camera.cutTo", OpUse.Setup));
        Assert.NotNull(staged.WhyNot("track.start", OpUse.Setup));
        // The loader refuses a fade in any but a cut-scene, whatever runs it.
        Assert.Contains("fade people", staged.WhyNot("actor.fade", OpUse.Setup), StringComparison.Ordinal);
        Assert.Null(scene.WhyNot("actor.fade", OpUse.Setup));
        // Whoever speaks in a talk moves as they do, and a sign has no one.
        Assert.Null(talk.WhyNot("actor.animate", OpUse.Effect));
        Assert.NotNull(sign.WhyNot("actor.animate", OpUse.Effect));
        foreach (var op in new[] { "flag.set", "sound.play", "party.addGold", "script.wait", "shop.open", "script.call" })
            Assert.Null(sign.WhyNot(op, OpUse.Effect));
        // A side track only stages.
        var beside = new ScriptLimits(ScriptMode.Cutscene, true, isBeside: true);
        Assert.NotNull(beside.WhyNot("flag.set", OpUse.Effect));
        Assert.Null(beside.WhyNot("script.wait", OpUse.Effect));
        Assert.Null(beside.WhyNot("camera.cutTo", OpUse.Setup));
        Assert.Null(beside.WhyNot("check.flag", OpUse.Condition));
    }

    /// <summary>Whatever the loader refuses in a conversation is greyed there, by the same prefixes, so that an op added later is too.</summary>
    [Fact]
    public void EveryOpThatStagesIsACutScenes()
    {
        var talk = new ScriptLimits(ScriptMode.Conversation, false);
        foreach (var type in typeof(ScriptOp).GetNestedTypes().Where(t => t.IsSubclassOf(typeof(ScriptOp)) && !t.IsAbstract))
        {
            var name = FieldType.Of(typeof(ScriptOp)).Kinds.First(k => k.Type == type).Discriminator;
            if (name.Split('.')[0] is "camera" or "track" || name.StartsWith("actor.", StringComparison.Ordinal) && name is not ("actor.animate" or "actor.express"))
                Assert.NotNull(talk.WhyNot(name, OpUse.Setup));
            else if (name != "screen.dip")
                Assert.Null(talk.WhyNot(name, OpUse.Setup));
        }
    }

    /// <summary>What's said of a script as refused is what the loader refuses, op by op.</summary>
    [Theory]
    [InlineData("""{ "op": "actor.fade", "entity": "my:entity/ana" }""", true)]
    [InlineData("""{ "op": "actor.look", "entity": "my:entity/ana", "turn": 20 }""", true)]
    [InlineData("""{ "op": "actor.express", "entity": "my:entity/ana", "expression": "hbht:expression/smile" }""", false)]
    [InlineData("""{ "op": "camera.goRound", "mark": 1, "ticks": 60, "distance": 5 }""", true)]
    [InlineData("""{ "op": "camera.lookAt", "entity": "my:entity/ana", "and": "my:entity/ana" }""", true)]
    [InlineData("""{ "op": "track.stop", "track": "crowd" }""", true)]
    [InlineData("""{ "op": "camera.cutTo", "mark": 1 }""", false)]
    [InlineData("""{ "op": "actor.putAway", "entity": "my:entity/ana" }""", false)]
    public void TheLoaderRefusesWhatsSaidToBeRefused(string op, bool isRefused)
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $$"""[{ "id": "my:entity/ana", "name": "Ana" }, { "id": "my:script/talk", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hm.", "setup": [{{op}}] }] }]""")]);
        Assert.Equal(isRefused, ScriptLimits.IsRefused((JsonObject)JsonNode.Parse(op)!));
        Assert.Equal(isRefused, set.ValidateHeld(unread: false).Problems.Any(p => $"{p}".Contains("Only a cut-scene", StringComparison.Ordinal)));
    }

    [Fact]
    public void AMenuGreysWhatCantBeDoneAndLeavesOutWhatMakesNoSense()
    {
        var session = Session();
        var talk = new ScriptForm(session, Id("talk"));
        Assert.Contains("Only a cut-scene can have side tracks", Item(talk, "1", ScriptGesture.Track).WhyNot, StringComparison.Ordinal);
        Assert.Null(Item(talk, "1", ScriptGesture.RemoveAction).WhyNot);
        Assert.Contains("no action yet", Item(talk, "0", ScriptGesture.RemoveAction).WhyNot, StringComparison.Ordinal);
        Assert.Contains("one that goes straight on", Item(talk, "0", ScriptGesture.Copy).WhyNot, StringComparison.Ordinal);
        // Either sort of test is enough for the item, and the list greys the other. A choice can have neither.
        Assert.Null(Item(talk, "0", ScriptGesture.Test).WhyNot);
        Assert.Null(ScriptMenu.WhyNoTest(talk, "0", byNumber: false));
        Assert.Contains("choices", ScriptMenu.WhyNoTest(talk, "0", byNumber: true), StringComparison.Ordinal);
        Assert.Contains("always offered", Item(talk, "1", ScriptGesture.Test).WhyNot, StringComparison.Ordinal);
        Assert.Contains("test already", ScriptMenu.WhyNoTest(talk, "3", byNumber: true), StringComparison.Ordinal);
        Assert.Null(ScriptMenu.WhyNoTest(talk, "4", byNumber: true));
        Assert.Contains("nothing above", Item(talk, "1", ScriptGesture.Up).WhyNot, StringComparison.Ordinal);
        Assert.Null(Item(talk, "1", ScriptGesture.Down).WhyNot);
        // A test says and does nothing, so there's nothing of that to offer.
        foreach (var gesture in new[] { ScriptGesture.Write, ScriptGesture.Speaker, ScriptGesture.Choice, ScriptGesture.Action, ScriptGesture.Run, ScriptGesture.RemoveNote })
            Assert.False(Has(talk, "3", gesture), $"{gesture}");
        Assert.True(Has(talk, "3", ScriptGesture.GoesSo) && Has(talk, "3", ScriptGesture.Note));
        Assert.True(Has(talk, "5", ScriptGesture.StopEarly) && !Has(talk, "5", ScriptGesture.DontStop) && !Has(talk, "1", ScriptGesture.StopEarly));
        // The mod's own has nothing beneath to go back to.
        Assert.False(Has(talk, "1", ScriptGesture.SetBack));

        var scene = new ScriptForm(session, Id("scene"));
        Assert.Null(Item(scene, "0", ScriptGesture.Track).WhyNot);
        Assert.Contains("Nobody speaks on a side track", ScriptMenu.WhyNoTest(scene, "2", byNumber: true), StringComparison.Ordinal);
        Assert.Contains("Nobody speaks on a side track", Item(scene, "2", ScriptGesture.Write).WhyNot, StringComparison.Ordinal);
        Assert.Contains("Nobody speaks on a side track", Item(scene, "2", ScriptGesture.LineAfter).WhyNot, StringComparison.Ordinal);
        Assert.True(Has(scene, "2", ScriptGesture.RemoveNote));
    }

    /// <summary>What the menu says can be done can be, and trying it leaves the script as it was.</summary>
    [Fact]
    public void NothingIsChangedByAskingWhatCanBeDone()
    {
        var session = Session();
        var talk = new ScriptForm(session, Id("talk"));
        var was = talk.Form.Json!.ToJsonString();
        foreach (var step in talk.Graph.Steps.ToList())
            _ = ScriptMenu.Of(talk, step.Key);
        Assert.Equal(was, talk.Form.Json!.ToJsonString());
        Assert.Null(session.Undo());
    }

    [Fact]
    public void AnotherKindIsOneStepAndSaysWhatItLoses()
    {
        var session = Session();
        var scene = new ScriptForm(session, Id("scene"));
        var losses = scene.LossesAs(ScriptMode.Conversation);
        Assert.Contains(losses, l => l is { Stops: true, Says: "Its side track. Only a cut-scene can have one." });
        Assert.Contains(losses, l => l is { Stops: false, Says: "1 step that moves the camera." });
        Assert.Contains(losses, l => l is { Stops: false, Says: "1 step that brings people in or moves them." });
        // A talk that others run can't be a cut-scene any more.
        var other = new ScriptForm(session, Id("other"));
        Assert.Contains("can't run a cut-scene", Assert.Single(other.LossesAs(ScriptMode.Cutscene)).Says, StringComparison.Ordinal);
        var talk = new ScriptForm(session, Id("talk"));
        Assert.Empty(talk.LossesAs(ScriptMode.Conversation));
        Assert.Empty(talk.LossesAs(ScriptMode.Cutscene));

        talk.SetMode(ScriptMode.Cutscene);
        Assert.Equal((ScriptMode.Cutscene, true), (talk.Mode, talk.LimitsAt().IsOnStage));
        session.Undo();
        Assert.Equal(ScriptMode.Conversation, talk.Mode);
        // Words over a picture are over one, and nothing else is.
        other.SetMode(ScriptMode.Backdrop);
        Assert.Equal("my:backdrop/page", (string?)other.Form.Json!["backdrop"]);
        other.SetMode(ScriptMode.Conversation);
        Assert.Null(other.Form.Json!["backdrop"]);
        session.Create(Id("made"), name: "Made", mode: ScriptMode.Cutscene);
        Assert.Equal(ScriptMode.Cutscene, new ScriptForm(session, Id("made")).Mode);
    }

    [Fact]
    public void WhatDoesNothingInATalkIsWorthALook()
    {
        var session = Session();
        string[] Notes(string key) => [.. ScriptNotes.Of(new ScriptForm(session, Id(key)).Graph, session.Plugins, new ScriptForm(session, Id(key)).LimitsAt()).Select(n => n.Says)];
        Assert.DoesNotContain(Notes("staged"), n => n.Contains("nothing in", StringComparison.Ordinal));
        new ScriptForm(session, Id("scene")).SetMode(ScriptMode.Conversation);
        Assert.Contains("“Cut to” does nothing in a conversation. Only a cut-scene can do it.", Notes("staged"));
        Assert.Contains("“Cut to” and “Place actor” do nothing in a conversation. Only a cut-scene can do them.", Notes("scene"));
    }

    [Fact]
    public void ANoteIsKeptWithItsLineAndNeverSaid()
    {
        var session = Session();
        var talk = new ScriptForm(session, Id("talk"));
        talk.WriteNote("1", "  Don’t change “Yes”.\nThe quest waits for it. ");
        talk.WriteNote(null, "Add choices to the first line.");
        Assert.Equal("Don’t change “Yes”.\nThe quest waits for it.", talk.Graph["1"]!.Note);
        Assert.Equal("Add choices to the first line.", talk.Note);
        Assert.Null(talk.Form.Unshown(talk.Form.At(ScriptForm.PathOf("1").Field("note"))!));
        Assert.DoesNotContain(session.Check.Report.All, p => p.About == Id("talk"));
        Assert.Equal(("Add choices to the first line.", "Don’t change “Yes”.\nThe quest waits for it."), (session.Plugins.Get<ScriptRecord>(Id("talk")).Note, session.Plugins.Get<ScriptRecord>(Id("talk")).NodeAt(1)!.Note));
        // It goes with the line as that's moved, and stays with it as it's copied.
        talk.Move("1", 1);
        Assert.Equal("Yes.", Assert.Single(talk.Graph.Steps, s => s.Note is not null).Text);
        talk.Duplicate(Assert.Single(talk.Graph.Steps, s => s.Note is not null).Key);
        Assert.Single(talk.Graph.Steps, s => s.Note is not null);
        talk.WriteNote(null, "");
        Assert.False(talk.Form.Json!.ContainsKey("note"));
    }

    /// <summary>Two mods that note different lines of one script don't conflict, and nor does a note with what another does to that line.</summary>
    [Fact]
    public void ModsNoteWithoutAConflict()
    {
        _temp.Aidyn();
        var mine = _temp.Mod("my", """[{ "id": "my:script/room", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hm.", "links": [1] }, { "index": 1, "kind": "Line", "text": "So." }] }]""");
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), mine,
            _temp.Add("tam", ["aidyn", "my"], ("mod.json", """[{ "patch": "my:script/room", "nodes": [{ "index": 0, "note": "Tam's." }] }]""")),
            _temp.Add("lil", ["aidyn", "my"], ("mod.json", """[{ "patch": "my:script/room", "note": "Lil's.", "nodes": [{ "index": 0, "text": "Ah." }] }]"""))]);
        Assert.Empty(set.Conflicts);
        var room = set.Get<ScriptRecord>(RecordId.Parse("my:script/room"));
        Assert.Equal(("Lil's.", "Tam's.", "Ah."), (room.Note, room.NodeAt(0)!.Note, room.NodeAt(0)!.Text));
    }

    [Fact]
    public void EveryTypeIsInAGroupOnce()
    {
        var all = RecordTypes.Registry.Select(t => t.Name).ToList();
        var groups = TypeGroups.Of(all);
        Assert.Equal(all.Order(), groups.SelectMany(g => g.Types).Order());
        Assert.Equal(TypeGroups.Rest, groups[^1].Name);
        // One that's made later is in the last.
        Assert.Contains("later", TypeGroups.Of(["script", "later"])[^1].Types);
    }

    /// <summary>A form has an op's time in seconds and the record has it in ticks, every one of them its own.</summary>
    [Fact]
    public void AnOpsTimeIsTypedInSeconds()
    {
        var session = Session();
        var scene = new ScriptForm(session, Id("scene"));
        var setup = ScriptForm.PathOf("0").Field("setup");
        var at = scene.Form.Add(setup, "camera.moveTo");
        var ticks = at.Field("ticks");
        var form = new RecordForm(session, Id("scene"));
        Assert.Equal("60", ticks.In(form.Json)!.ToJsonString());
        form.Write(ticks, "1.5");
        Assert.Equal("90", ticks.In(form.Json)!.ToJsonString());
        var type = FormEdits.TypeOf(form.Json, form.Type, ticks)!;
        Assert.Equal("1.5 s", form.Words.Of(ticks.In(form.Json), type));
        Assert.All(Enumerable.Range(0, 5000), n => Assert.Equal($"{n}", FieldText.ReadShown(FieldText.Shown(n, type), type)!.ToJsonString()));
        Assert.Null(FieldText.ReadShown("", type));
        Assert.Throws<ModEditException>(() => FieldText.ReadShown("soon", type));
        // It can be taken out again, by itself.
        Assert.Null(Assert.Single(ScriptMenu.Of(scene, "0", isOnSetup: true).SelectMany(g => g), i => i.Gesture == ScriptGesture.RemoveAction).WhyNot);
        scene.RemoveSetup("0", 3);
        Assert.Equal(3, scene.Graph["0"]!.Setup.Count);
    }

    /// <summary>A camera move that goes by the script's default says what that is there, by every way to it.</summary>
    [Fact]
    public void AMoveWithNoTimeOfItsOwnSaysTheDefault()
    {
        _temp.Aidyn();
        _temp.Mod("my", """
            [{ "id": "my:script/scene", "number": 0, "mode": "Cutscene", "nodes": [
               { "index": 0, "kind": "Menu", "text": "Well?", "setup": [{ "op": "camera.moveTo", "mark": 1 }, { "op": "track.start", "track": "a", "node": 6 }], "links": [1, 2] },
               { "index": 1, "kind": "Line", "text": "Slow.", "setup": [{ "op": "camera.time", "ticks": 180 }, { "op": "camera.turnTo", "mark": 2 }], "links": [3] },
               { "index": 2, "kind": "Line", "text": "As it is.", "setup": [{ "op": "camera.moveTo", "mark": 2 }], "links": [3] },
               { "index": 3, "kind": "Line", "text": "On.", "setup": [{ "op": "camera.moveTo", "mark": 3 }, { "op": "camera.moveTo", "mark": 3, "ticks": 30 }] },
               { "index": 6, "kind": "Line", "setup": [{ "op": "camera.goRound", "mark": 4, "degrees": 90 }], "effect": { "op": "script.call", "scripts": ["my:script/run"] }, "links": [7] },
               { "index": 7, "kind": "Line", "setup": [{ "op": "camera.moveTo", "mark": 5 }] }] },
             { "id": "my:script/run", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "setup": [{ "op": "camera.moveTo", "mark": 1 }, { "op": "camera.time", "ticks": 90 }] }] }]
            """);
        var session = ModSession.Open(_temp.Root, "my");
        var scene = new ScriptForm(session, Id("scene"));
        string Says(string key, int at = 0) => scene.DoesInSetup(scene.Graph[key]!, at);
        Assert.Equal("Move the camera to mark 1, over 1 s (default)", Says("0"));
        Assert.Equal("Turn the camera to mark 2, over 3 s (default)", Says("1", 1));
        // The talk goes back to the choices, so this may come after the slow one.
        Assert.Equal("Move the camera to mark 2, over 1 or 3 s (default)", Says("2"));
        Assert.Equal("Move the camera to mark 3, over 1 or 3 s (default)", Says("3"));
        Assert.Equal("Move the camera to mark 3, over 0.5 s", Says("3", 1));
        Assert.Equal("Take the camera round mark 4, by 90°, over 1 s (default)", Says("6"));
        // What another script leaves it at, or hands on, isn't known here.
        Assert.Equal("Move the camera to mark 5", Says("7"));
        var run = new ScriptForm(session, Id("run"));
        Assert.Equal("Move the camera to mark 1", run.DoesInSetup(run.Graph["0"]!, 0));
    }

    [Fact]
    public void ASideTrackIsStoppedFromTheMenuOfALineOutsideIt()
    {
        var scene = new ScriptForm(Session(), Id("scene"));
        // The line that starts it, and its own, can't.
        Assert.NotNull(Item(scene, "0", ScriptGesture.StopTrack).WhyNot);
        Assert.NotNull(Item(scene, "2", ScriptGesture.StopTrack).WhyNot);
        Assert.Null(Item(scene, "1", ScriptGesture.StopTrack).WhyNot);
        scene.StopTrack("1", Assert.Single(scene.TracksToStop("1")));
        Assert.Equal("Stop a side track: “crowd”", scene.DoesInSetup(scene.Graph["1"]!, 0));
        Assert.Empty(scene.TracksToStop("1"));
    }
}
