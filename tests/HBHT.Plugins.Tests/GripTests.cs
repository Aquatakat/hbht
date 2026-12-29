using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>How a mod's own model closes its fingers on what it holds (docs/formats/actors.md#grips): the poses its author made, what does for those they didn't, and the closed hand that's made up.</summary>
public sealed class GripTests : IDisposable
{
    private static readonly RecordId Scene = RecordId.Parse("mymod:scene/person"), Actor = RecordId.Parse("mymod:actor/person"), Pinch = RecordId.Parse("mymod:grip/pinch");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private ModSession Session()
    {
        _temp.Add("aidyn", [], ("requests.json", string.Concat("[", string.Join(",", Enumerable.Range(0, 26).Select(i => $$"""{ "id": "aidyn:request/{{i}}", "label": "request {{i}}" }""")), "]")));
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "Mine", "1.0.0", ["aidyn"]));
        session.Save();
        return session;
    }

    private string Desktop(string model)
    {
        var path = Path.Combine(_temp.Root, "desktop", "person.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, MovingModels.Exported(model));
        return path;
    }

    private static ActorGrips Of(ModSession session) => ActorGrips.For(session.Plugins, session.Plugins.Get<ActorRecord>(Actor))!;

    private static (HandFingers Right, HandFingers Left) Hands(ActorGrips grips) => grips.Hands.ToList() is [var right, var left] ? (right, left) : throw new InvalidOperationException();

    /// <summary>How far a finger's first joint is from how it rests, in degrees.</summary>
    private static float Bend(HandPose pose, string finger)
    {
        var joint = pose.Hand.Joints.Single(j => j.Bone == $"{finger}.{(pose.Hand.IsRight ? "R" : "L")}");
        return 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(joint.Rotation, pose.Turns[SceneNames.Transform(joint.Transform)])))) * 180 / MathF.PI;
    }

    [Fact]
    public void AModelsOwnPosesAreItsGrips()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person_grips"), Scene);
        var actor = session.Plugins.Get<ActorRecord>(Actor);
        Assert.Equal([Grips.Bow, Grips.Haft, Grips.Hilt, Grips.Shield], actor.Grips!.Select(g => g.Grip).OrderBy(g => g.Key, StringComparer.Ordinal));
        // They're no animations of anything it does.
        Assert.Equal(7, actor.States.Count);
        Assert.True(session.CheckRest().Report.IsClean);
        Assert.Empty(ModNotes.Of(session));

        var grips = Of(session);
        var (right, left) = Hands(grips);
        Assert.Equal(15, right.Joints.Count);
        Assert.Equal(66, Bend(grips.In(right, Grips.Hilt)!, "index1"), 0.5f);
        Assert.Equal(48, Bend(grips.In(right, Grips.Haft)!, "index1"), 0.5f);
        // The first finger's straight on a bow, and the last on a shield.
        Assert.Equal((8f, 52f), (MathF.Round(Bend(grips.In(left, Grips.Bow)!, "index1")), MathF.Round(Bend(grips.In(left, Grips.Bow)!, "middle1"))));
        Assert.Equal((60f, 8f), (MathF.Round(Bend(grips.In(left, Grips.Shield)!, "index1")), MathF.Round(Bend(grips.In(left, Grips.Shield)!, "little1"))));
    }

    [Fact]
    public void ANearerGripDoesForOneItHasNone()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person_grips"), Scene);
        session.Edit("A grip", mod => mod.Set(Pinch, new JsonObject { ["label"] = "two fingers", ["near"] = "hbht:grip/haft" }));
        var grips = Of(session);
        var (right, left) = Hands(grips);
        Assert.Equal(Grips.Hilt, grips.In(right, Grips.Dagger)!.Grip);
        Assert.Equal(Grips.Hilt, grips.In(right, Grips.Closed)!.Grip);
        Assert.Equal(Grips.Haft, grips.In(right, Pinch)!.Grip);
        // Those for the bow and the shield are of the left hand alone.
        Assert.Equal(Grips.Haft, grips.In(right, Grips.Bow)!.Grip);
        Assert.Equal(Grips.Bow, grips.In(left, Grips.Bow)!.Grip);
        Assert.Equal(Grips.Hilt, grips.In(right, Grips.Shield)!.Grip);
    }

    /// <summary>With no poses a hand is closed as anyone's is, but one that its animations have closed is let be.</summary>
    [Fact]
    public void AHandWithNoPoseIsSimplyClosed()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person_hands"), Scene);
        var grips = Of(session);
        var (right, left) = Hands(grips);
        Assert.Null(grips.In(right, Grips.Hilt));
        var made = grips.In(left, Grips.Bow)!;
        Assert.Null(made.Grip);
        foreach (var finger in new[] { "index", "middle", "ring", "little" })
            Assert.InRange(Bend(made, $"{finger}1"), 40, 75);

        // Closed is with the tips by the palm: nearer the hand than they are at rest.
        var joints = SceneJoints.For(session.Plugins, Scene)!;
        var hand = joints.All[left.Hand];
        var tip = joints.Find("middle3.L")!;
        Assert.True(At(tip, made).Length() < At(tip, null).Length() * 0.8f);

        Vector3 At(SceneJoint joint, HandPose? pose)
        {
            var at = Vector3.Zero;
            for (var j = joint; j.Transform != hand.Transform; j = joints.All[j.Parent!.Value])
            {
                at = Vector3.Transform(at, pose?.Turns.GetValueOrDefault(SceneNames.Transform(j.Transform), j.Rotation) ?? j.Rotation) + j.Place;
            }
            return at;
        }
    }

    [Fact]
    public void BringingItAgainKeepsWhatItsAuthorPut()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person_grips"), Scene);
        // Their own word that a bow is held as a staff is.
        var haft = session.Plugins.Get<ActorRecord>(Actor).Grips!.Single(g => g.Grip == Grips.Haft).Animation;
        session.Edit("Another", mod =>
        {
            var json = mod.GetJson(Actor)!;
            json["grips"]!.AsArray().Single(g => g!["grip"]!.ToString() == Grips.Bow.ToString())!["animation"] = haft.ToString();
            mod.Set(Actor, json);
        });
        BringIn.Bring(session, Desktop("person_grips"), Scene);
        Assert.Equal(haft, session.Plugins.Get<ActorRecord>(Actor).Grips!.Single(g => g.Grip == Grips.Bow).Animation);
        // One without them any more has none left.
        BringIn.Bring(session, Desktop("person_hands"), Scene);
        Assert.Null(session.Plugins.Get<ActorRecord>(Actor).Grips);
        Assert.True(session.CheckRest().Report.IsClean);
    }

    [Theory]
    [InlineData("Grip Hilt", "hilt")]
    [InlineData("Armature|grip_staff.R", "haft")]
    [InlineData("Grip", "closed")]
    [InlineData("Grip Fist", "closed")]
    [InlineData("Knife Grip", "dagger")]
    [InlineData("Grip Bow.L", "bow")]
    [InlineData("Two Fingers", "pinch")]
    [InlineData("Grip Two Fingers", "pinch")]
    [InlineData("Grip Teacup", null)]
    public void AnAnimationIsOfAGripByItsName(string name, string? key)
    {
        Assert.True(ModelWords.IsGrip(name, [(Pinch, "two fingers")], out var grip));
        Assert.Equal(key, grip?.Key);
    }

    [Theory]
    [InlineData("Shoot Bow")]
    [InlineData("Walk")]
    [InlineData("Idle Hand")]
    public void WhatIsDoneIsNoGrip(string name) => Assert.False(ModelWords.IsGrip(name, [(Pinch, "two fingers")], out _));

    [Fact]
    public void TheEnginesOwnAreTheOnlyOnesInItsNamespace()
    {
        Assert.True(RecordId.TryParse("hbht:grip/bow", out var bow));
        Assert.Equal(Grips.Bow, bow);
        Assert.False(RecordId.TryParse("hbht:grip/teacup", out _));
        Assert.False(RecordId.TryParse("hbht:item/bow", out _));
    }

    /// <summary>A hand that has just closed goes there from how the animation has it, and one that has let go goes back.</summary>
    [Fact]
    public void AHandClosesAndOpensOverSomeTicks()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person_grips"), Scene);
        var grips = Of(session);
        var hand = Hands(grips).Right;
        var hilt = grips.In(hand, Grips.Hilt)!;
        var (node, target) = hilt.Turns.First(t => hand.Joints.Any(j => j.Bone == "index1.R" && SceneNames.Transform(j.Transform) == t.Key));
        float Off(int since, bool takes)
        {
            var layers = new List<GripLayer>();
            GripLayer.Add(layers, hand, ago => ago <= since == takes ? hilt : null);
            var turn = GripLayer.Turn(layers, node, Quaternion.Identity);
            return MathF.Abs(Quaternion.Dot(turn, target));
        }
        Assert.Equal(MathF.Abs(target.W), Off(-1, true), 1e-4f);
        Assert.Equal(1, Off(GripLayer.Ticks, true), 1e-4f);
        Assert.Equal(1, Off(-1, false), 1e-4f);
        for (var i = 0; i < GripLayer.Ticks; i++)
        {
            Assert.True(Off(i, true) > Off(i - 1, true));
            Assert.True(Off(i, false) < Off(i - 1, false));
        }
    }
}
