using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A model of a mod's own in place of one of the game's actors (docs/formats/actors.md#one-in-place-of-another), over a small game written here: what reads as what, whose word goes, and how it's brought in, again, and taken back.</summary>
public sealed class InPlaceTests : IDisposable
{
    private static readonly RecordId Old = RecordId.Parse("aidyn:actor/0x0001"), New = RecordId.Parse("mymod:actor/person"), Bren = RecordId.Parse("aidyn:entity/0x0001"), Twin = RecordId.Parse("aidyn:entity/0x0002"),
        Script = RecordId.Parse("aidyn:script/0x0001");

    private const string OldActor = """
        { "id": "aidyn:actor/0x0001", "scene": "aidyn:scene/0x0001", "rootTransform": 1, "initialState": 0, "states": [
          { "index": 0, "animation": "aidyn:animation/0x0001", "branches": [{ "request": "aidyn:request/19", "chance": 100, "interrupts": true, "state": 1 }, { "request": "aidyn:request/12", "chance": 100, "interrupts": true, "state": 1 }] },
          { "index": 1, "animation": "aidyn:animation/0x0002", "branches": [{ "chance": 100, "interrupts": false, "state": 0 }] } ] }
        """;

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private ModSession Session()
    {
        var requests = string.Join(",", Enumerable.Range(0, 26).Select(i => $$"""{ "id": "aidyn:request/{{i}}", "label": "request {{i}}" }"""));
        var aidyn = _temp.Add("aidyn", [], ("records.json", $$"""
            [ {{requests}}, {{OldActor}},
              { "id": "{{Bren}}", "name": "Bren", "body": { "actor": "{{Old}}", "radius": 0.65, "scale": 1, "height": 1.2, "strike": 0.7, "weaponsModelled": true, "bowHand": "Other" } },
              { "id": "{{Twin}}", "name": "Twin", "body": { "actor": "{{Old}}", "radius": 0.5, "scale": 0.9, "height": 1.2 } },
              { "id": "{{Script}}", "label": "A nod", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "{{Bren}}", "request": "aidyn:request/19" }, "links": [1] },
                { "index": 1, "kind": "Line", "text": "Yes.", "effect": { "op": "script.end" } } ] } ]
            """));
        var scene = Path.Combine(aidyn, "assets", "aidyn", "scene", "0x0001.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(scene)!);
        File.WriteAllBytes(scene, TestArt.Hut());
        return Mine("mymod");
    }

    private ModSession Mine(string id)
    {
        var session = ModSession.New(_temp.Root, new PluginManifest(id, id, "1.0.0", ["aidyn"]));
        session.Save();
        return session;
    }

    private string Person(string name = "person.glb", byte[]? file = null)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, file ?? MovingModels.Exported("person"));
        return path;
    }

    [Fact]
    public void WhoeverHasTheOldOneHasTheNewAndKeepsWhatIsTheirs()
    {
        var session = Session();
        var brought = BringIn.Bring(session, Person(), Old);
        Assert.Contains(Old, brought.Made);
        Assert.Contains(brought.Says, s => s.Contains("Bren") && s.Contains("Twin") && s.Contains($"mod revert {Old}"));
        Assert.Contains(brought.Says, s => s.Contains("inPlace.weaponsModelled"));

        // All the game's record says is which.
        Assert.Equal(["replacedBy"], session.ChangeTo(Old)!.Fields.Select(f => f.Path));
        var (now, made) = (session.Plugins.Get<ActorRecord>(Old), session.Plugins.Get<ActorRecord>(New));
        Assert.Equal((Old, made.Scene, made.RootTransform), (now.Id, now.Scene, now.RootTransform));
        Assert.Same(made.States, now.States);
        Assert.Same(now, session.Plugins.Get<ActorRecord>(Old));
        Assert.Equal(RecordId.Parse("aidyn:scene/0x0001"), session.Plugins.ActorAsWritten(Old)!.Scene);

        var (body, twin) = (session.Plugins.Get<DbRecord>(Bren).Body!, session.Plugins.Get<DbRecord>(Twin).Body!);
        Assert.Equal((Old, 1.7f, false, BowHand.Usual), (body.Actor, body.Height, body.WeaponsModelled, body.BowHand));
        Assert.InRange(body.Strike, 0.2f, 0.6f);
        Assert.Equal((0.65f, 1f), (body.Radius, body.Scale));
        Assert.Equal((0.5f, 0.9f, 1.7f), (twin.Radius, twin.Scale, twin.Height));
        Assert.Equal(body.Strike, session.Plugins.Get<EntityRecord>(Bren).Body!.Strike);
    }

    [Fact]
    public void RevertedTheOldOneIsBackWhole()
    {
        var session = Session();
        var before = session.Plugins.GetJson(Old)!.ToJsonString();
        BringIn.Bring(session, Person(), Bren);
        session.Remove(Old);
        Assert.Null(session.ChangeTo(Old));
        Assert.Equal(before, session.Plugins.GetJson(Old)!.ToJsonString());
        Assert.Equal((2, 0.7f, 1.2f), (session.Plugins.Get<ActorRecord>(Old).States.Count, session.Plugins.Get<DbRecord>(Bren).Body!.Strike, session.Plugins.Get<DbRecord>(Bren).Body!.Height));
        Assert.True(session.Plugins.Contains(New));

        session.Undo();
        Assert.Equal(7, session.Plugins.Get<ActorRecord>(Old).States.Count);
        session.Undo();
        Assert.False(session.Plugins.Contains(New));
        Assert.Equal(before, session.Plugins.GetJson(Old)!.ToJsonString());
    }

    [Fact]
    public void BroughtInAgainWhateverItsCalledItKeepsWhatWasChanged()
    {
        var session = Session();
        BringIn.Bring(session, Person(), Old);
        session.Edit("By hand", mod =>
        {
            var record = mod.GetJson(New)!;
            record["inPlace"]!["strike"] = 0.55;
            record["hands"] = new JsonObject { ["right"] = new JsonObject { ["turn"] = new JsonArray(0, 0, 30) } };
            mod.Set(New, record);
        });
        var again = BringIn.Bring(session, Person("person_v2_final.glb"), Old);
        Assert.Contains(again.Says, s => s.StartsWith("Updated", StringComparison.Ordinal));
        Assert.False(session.Plugins.Contains(RecordId.Parse("mymod:actor/person_v2_final")));
        var now = session.Plugins.Get<ActorRecord>(Old);
        Assert.Equal((0.55f, 1.7f, 30f), (now.InPlace!.Strike, now.InPlace.Height, now.Hands!.Right!.Turn!.Value.Z));
        // The mod's own is as good a name for it.
        BringIn.Bring(session, Person(), New);
        Assert.Equal(0.55f, session.Plugins.Get<ActorRecord>(New).InPlace!.Strike);
        Assert.True(session.CheckRest().Report.All.All(p => !p.ToString().Contains(Old.ToString()) && !p.ToString().Contains(New.ToString())), session.CheckRest().Report.Describe());
    }

    /// <summary>What another mod says of the old one's states is of the old one, before or after: the new one is whole either way, and it all holds again without it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnotherModsChangesToTheOldOneDontReachTheNew(bool isAfter)
    {
        var session = Session();
        BringIn.Bring(session, Person(), Old);
        session.Save();
        var other = _temp.Add("other", ["aidyn"], ("a.json", $$"""{ "patch": "{{Old}}", "rootTransform": 3, "states": [{ "index": "other:wave", "animation": "aidyn:animation/0x0002", "branches": [] }, { "index": 1, "$remove": true }] }"""));
        string[] mods = [Path.Combine(_temp.Root, "mymod"), other];
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), .. isAfter ? mods : mods.Reverse()]);
        var (now, made) = (set.Get<ActorRecord>(Old), set.Get<ActorRecord>(New));
        Assert.Equal((made.States.Count, made.RootTransform), (now.States.Count, now.RootTransform));
        Assert.Equal((2, 3), (set.ActorAsWritten(Old)!.States.Count, set.ActorAsWritten(Old)!.RootTransform));
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void OfTwoInPlaceOfOneTheLastIsAllOfIt()
    {
        var first = Session();
        BringIn.Bring(first, Person(), Old);
        first.Save();
        var second = Mine("second");
        BringIn.Bring(second, Person("guard.glb"), Old);
        second.Save();
        var set = PluginSet.Load([.. new[] { "aidyn", "mymod", "second" }.Select(p => Path.Combine(_temp.Root, p))]);
        Assert.Equal(RecordId.Parse("second:scene/guard"), set.Get<ActorRecord>(Old).Scene);
        Assert.Equal("replacedBy", Assert.Single(set.Conflicts).Path);
    }

    [Fact]
    public void OneThatComesRoundToItselfIsAProblemAndTheOldOneStays()
    {
        Session();
        var mod = _temp.Mod("round", $$"""
            [ { "patch": "{{Old}}", "replacedBy": "round:actor/a" },
              {{OldActor.Replace("aidyn:actor/0x0001", "round:actor/a").Replace("\"scene\"", $"\"replacedBy\": \"{Old}\", \"scene\"")}} ]
            """);
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), mod]);
        Assert.Equal(RecordId.Parse("aidyn:scene/0x0001"), set.Get<ActorRecord>(Old).Scene);
        Assert.Contains(set.Validate().All, p => p.ToString().Contains("replacedBy") && p.Message.Contains("comes round"));
    }

    [Fact]
    public void ItsSaidWhatTheNewOneCantDoAndWhatNothingGoesBy()
    {
        var session = Session();
        BringIn.Bring(session, Person(), Old);
        session.Edit("Both", mod =>
        {
            var (actor, bren) = (mod.GetJson(Old)!, mod.GetJson(Bren)!);
            actor["rootTransform"] = 4;
            mod.Set(Old, actor);
            bren["body"]!["strike"] = 0.3;
            bren["body"]!["scale"] = 1.1;
            mod.Set(Bren, bren);
        });
        var notes = ModNotes.Of(session);
        Assert.Contains(notes, n => n.Record == Old && n.Says.Contains("request 19 in A nod"));
        Assert.DoesNotContain(notes, n => n.Says.Contains("request 12"));
        Assert.Contains(notes, n => n.Record == Old && n.Says.Contains("1.7 tall") && n.Says.Contains("scale the whole of it by 0.71"));
        Assert.Contains(notes, n => n.Record == Old && n.Path == "rootTransform" && n.Says.Contains(New.ToString()));
        Assert.Equal("body.strike", Assert.Single(notes, n => n.Record == Bren).Path);
    }

    [Fact]
    public void WhatCantGoInTheirPlaceIsSaidWhy()
    {
        var session = Session();
        string Refused(string path, RecordId to) => Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, to)).Message;
        Assert.Contains("doesn't move", Refused(Person("post.glb", TestArt.Hut()), Old));
        Assert.Contains("There's no", Refused(Person(), RecordId.Parse("aidyn:actor/0x0099")));
        session.Edit("Odo", mod => mod.Set(RecordId.Parse("mymod:entity/odo"), JsonNode.Parse($$"""{ "id": "mymod:entity/odo", "name": "Odo", "body": { "actor": "{{Old}}", "radius": 0.5, "scale": 1, "height": 1 } }""")!.AsObject()));
        Assert.Contains("the body of everyone", Refused(Person(), RecordId.Parse("mymod:entity/odo")));
        Assert.Null(session.ChangeTo(Old));
    }
}
