using System.Numerics;
using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Playthrough;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The restored content's <c>scenes.json</c> and <c>cameras.json</c> (docs/systems/restored-mod.md): finished scenes and letters that nothing in the original reaches, played where they now are.</summary>
public sealed class FixesScenesTests(Na10Import fixture, ITestOutputHelper output)
{
    private static readonly RecordId Brenna = Entity(0x0243), Niesen = Entity(0x024A), Rheda = Entity(0x024C), Arturo = Entity(0x0240), Abrecan = Entity(0x023E), Godric = Entity(0x0248);

    private PluginSet Fixed => fixture.Data.Fixed;

    private PluginSet Original => fixture.Data.Set;

    private static GameState Game(PluginSet plugins, RecordId[] party, params int[] flags)
    {
        var game = GameState.NewGame(plugins);
        game.Clock.SetTimeOfDay(12);
        foreach (var member in party)
            Assert.True(game.AddMember(member), member.ToString());
        // 5 and 11 are the opening's.
        foreach (var flag in flags.Concat([5, 11]))
            game.Flags.Set(Flag(flag), true);
        return game;
    }

    /// <summary>What plays, by script and the lines said, where the player stands in the Overworld, until a second goes by with nothing. He's set down on the highest ground there, unless there's a height.</summary>
    private List<(int Script, int[] Lines)> Stand(GameState game, string chunk, float x, float z, float? y = null)
    {
        var set = game.Plugins.Get<MapSetRecord>(RecordId.Parse("aidyn:mapset/0"));
        var settings = HeadlessOptions.Default with { Settings = SessionSettings.Original with { Peaceful = true } };
        var host = HeadlessHost.From(game, settings, new GameStart(set, chunk, new Vector3(x, y ?? 1000, z), Vector2.UnitX, SetDown: y is null), opening: false);
        var idle = 0;
        Assert.Equal(HostRun.Done, host.RunUntil(h => (idle = h.PlayerHasControl ? idle + 1 : 0) > 60, 200_000));
        Assert.Empty(host.Warnings);
        List<(int, int[])> played = [];
        foreach (var scene in host.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().Select(s => s.Scene))
        {
            Assert.Null(scene.Runner.Ending!.Fault);
            Assert.Empty(scene.Problems);
            played.Add((Convert.ToInt32(scene.Runner.Script.Id.Key, 16), [.. host.Pages.Where(p => p.Script == scene.Runner.Script.Id).Select(p => p.Node)]));
        }
        foreach (var scene in played)
            output.WriteLine($"{chunk} {x},{z}: 0x{scene.Item1:X4} {string.Join(' ', scene.Item2)}");
        return played;
    }

    private List<int> Scripts(GameState game, string chunk, float x, float z) => [.. Stand(game, chunk, x, z).Select(s => s.Script)];

    // ---- The tower ------------------------------------------------------------------------------------------------------------

    /// <summary>By day he panics as the tower comes near and charges at its foot. By night Cradawgh's spirit comes between. Niesen is still with the party, the door knows him, and the tower is reached.</summary>
    [Theory]
    [InlineData(12, new[] { 0x047A }, 0)]
    [InlineData(23, new[] { 0x047A, 0x047B }, 15)]
    public void NiesensScenesAtTheTowerPlay(int hour, int[] near, int spirit)
    {
        var game = Game(Fixed, [Niesen], 403, 414);
        game.Clock.SetTimeOfDay(hour);
        Assert.Equal(near, Scripts(game, "P17", 66, 64));
        Assert.Equal(spirit > 0, game.Flags.IsSet(Flag(423)));
        Assert.False(game.Flags.IsSet(Flag(438)));
        game.Clock.SetTimeOfDay(12);
        Assert.Equal([0x0487], Scripts(game, "P17", 79, 55));
        Assert.True(game.Flags.IsSet(Flag(438)));
        Assert.True(game.Party.Contains(Niesen));
        Assert.True(game.Flags.IsSet(Flag(412)));
        Assert.Empty(Scripts(game, "P17", 79, 55));
    }

    /// <summary>In the original the tripwire goes off before any of them, and no one says a word.</summary>
    [Fact]
    public void InTheOriginalNoneOfThemPlays()
    {
        var game = Game(Original, [Niesen], 403, 414);
        Assert.Empty(Scripts(game, "P17", 66, 64));
        Assert.Empty(Scripts(game, "P17", 79, 55));
        Assert.True(game.Flags.IsSet(Flag(438)));
    }

    /// <summary>Where Niesen died on the way there's no charge to mark the tower as reached, and the door does, which opens as it did.</summary>
    [Fact]
    public void WithoutNiesenTheDoorMarksTheTowerAsReached()
    {
        var game = Game(Fixed, [], 403, 414, 412, 448);
        Assert.Equal([0x047A], Scripts(game, "P17", 66, 64));
        Assert.False(game.Flags.IsSet(Flag(438)));
        Assert.Empty(Stand(game, "P17", 84.5f, 46.5f, -32));
        Assert.True(game.Flags.IsSet(Flag(438)));
    }

    /// <summary>Everywhere the door's tripwire goes off, Niesen's charge has gone off before it: its circle is inside the scene's, and its cells are among the scene's.</summary>
    [Fact]
    public void TheTripwireIsInsideTheLastScene()
    {
        var chunk = Fixed.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/P17"));
        var (wire, door, charge) = (chunk.Objects.Single(o => o.Index == 3), chunk.Objects.Single(o => o.Index == 4), chunk.Objects.Single(o => o.Index == 7));
        Assert.True(Vector3.Distance(wire.Position, charge.Position) + wire.Radius < charge.Radius);
        Assert.True(wire.Position == door.Position && wire.Radius > door.Radius);
        Assert.Equal(door.Cells, wire.Cells);
        Assert.Empty(wire.Cells!.Except(charge.Cells!));
    }

    /// <summary>
    /// The visions are seen only while they're at it: whoever speaks is there, and those who have spoken have gone. Niesen, who's no vision, is there throughout. The camera looks at Cradawgh's face as he stoops.
    /// </summary>
    [Theory]
    [InlineData(0x047A, new[] { 111, 113 })]
    [InlineData(0x047C, new[] { 10, 15, 18, 22 })]
    public void TheVisionsComeAndGoAndCradawghsFaceIsSeen(int script, int[] his)
    {
        var host = HeadlessHost.From(Game(Fixed, [Niesen]), HeadlessOptions.Default, null, opening: false);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        host.Session.Cue(Fixed.Get<ScriptRecord>(Script(script)), new ScriptStart(256), RecordId.Parse("aidyn:chunk/6/C03"));
        RecordId[] visions = [Entity(0x0213), Entity(0x0228), Entity(0x022C), Entity(0x0230), Entity(0x0236)];
        Dictionary<int, (List<RecordId> Seen, RecordId? Speaker, float Aim)> lines = [];
        host.RunUntil(h =>
        {
            if (h.Session.Scene is { Runner.Page.Line: { Text.Length: > 0 } line } scene && scene.Runner.Script.Id == Script(script))
            {
                // As the line goes, so that what fades with it has.
                var seen = scene.Actors.Where(a => a.Alpha > 0).Select(a => a.Entity).ToList();
                lines[line.Node] = (seen, line.Speaker, scene.Camera.Aim.Y - scene.Stage.Origin.Y);
            }
            return lines.Count > 0 && h.PlayerHasControl;
        }, 200_000);
        Assert.Empty(host.Warnings);
        Assert.All(his.Where(lines.ContainsKey), n => Assert.InRange(lines[n].Aim, 0.5f, 1.35f));
        Assert.Contains(his, lines.ContainsKey);
        if (script != 0x047A)
            return;
        Assert.All(lines.Values, l => Assert.Contains(l.Speaker!.Value, l.Seen));
        Assert.All(lines.Values, l => Assert.Contains(Niesen, l.Seen));
        Assert.All(lines.Values, l => Assert.True(l.Seen.Count(visions.Contains) <= 2));
        // Shamsuk and Cradawgh are there together, and no one else is with another.
        Assert.DoesNotContain(lines.Where(l => l.Key > 155), l => l.Value.Seen.Contains(Entity(0x0213)));
        Assert.DoesNotContain(Entity(0x022C), lines[118].Seen);
    }

    // ---- The letters ----------------------------------------------------------------------------------------------------------

    /// <summary>Each letter is read from ground the player walks to, by a party with a good Loremaster, as Niesen is, and it's what A uses there rather than a door or a chest.</summary>
    [Theory]
    [InlineData("G05", "ardras_letter", 0x0489)]
    [InlineData("E07", "yerazas_letter", 0x048A)]
    [InlineData("K03", "cradawghs_letter", 0x0488)]
    [InlineData("K05", "rabisats_letter", 0x048B)]
    public void ShamsuksLettersCanBeRead(string room, string name, int script)
    {
        var chunk = Fixed.Get<ChunkRecord>(RecordId.Parse($"aidyn:chunk/12/{room}"));
        var id = RecordId.Parse($"aidyn:mapobject/12/{room}/restored:{name}");
        var letter = Assert.IsType<ScriptObject>(chunk.Object(id));
        var paper = Assert.IsType<SceneObject>(chunk.Object(RecordId.Parse($"{id}_paper")));
        Assert.Equal((Script(script), letter.Position, false), (letter.Plays, paper.Position, paper.Blocks));

        var set = Fixed.Get<MapSetRecord>(chunk.MapSet);
        var walk = new WorldGraph(Fixed, Path.Combine(Path.GetTempPath(), "hbht-playthrough-cache")).Walk(set.Id);
        var stand = WorldGraph.StandNear(walk, set.Origin(chunk) + letter.Position, letter.Radius);
        Assert.NotEmpty(stand);
        var feet = walk.Center(stand.MinBy(s => s.Distance).Cell) - set.Origin(chunk);
        var at = feet + new Vector3(0, PlayerMotion.Radius, 0);
        var heading = Vector2.Normalize(new Vector2(letter.Position.X - at.X, letter.Position.Z - at.Z));

        MapObject? Reached(params RecordId[] party)
        {
            var play = MapObjectPlay.NewGame(Fixed);
            foreach (var member in party)
                Assert.True(play.Game.AddMember(member));
            return play.Use.Reach(play.Load(chunk), at, heading, PlayerMotion.Radius);
        }
        Assert.Equal(letter.Index, Reached(Niesen)?.Index);
        Assert.NotEqual(letter.Index, Reached(Brenna)?.Index);
    }

    // ---- Cradawgh's Isle ------------------------------------------------------------------------------------------------------

    /// <summary>Brenna talks as they land, once Amann has said where he'll be, and says nothing of it twice.</summary>
    [Fact]
    public void BrennaTalksOnTheBeach()
    {
        var game = Game(Fixed, [Brenna], 308);
        var played = Stand(game, "A22", 84, 91);
        Assert.Equal([0x042A, 0x042B], played.Select(p => p.Script));
        Assert.DoesNotContain(played[1].Lines, l => l is < 10 or 19 or 20);
        Assert.True(game.Flags.IsSet(Flag(309)));
        Assert.Empty(Stand(game, "A22", 84, 91));
    }

    /// <summary>She doesn't where she isn't there, nor to a party that has been inland, as a save from before the mod may have, and she does where the isle was reached already (309) but for that.</summary>
    [Fact]
    public void BrennaTalksOnlyAsTheyLand()
    {
        Assert.Equal([0x042A], Scripts(Game(Fixed, [Rheda], 308), "A22", 84, 91));
        Assert.Equal([0x042A], Scripts(Game(Original, [Brenna], 308), "A22", 84, 91));
        Assert.Empty(Scripts(Game(Fixed, [Brenna], 308, 3214, 316), "A22", 84, 91));
        Assert.Empty(Scripts(Game(Fixed, [Brenna], 308, 3214, 319), "A22", 84, 91));
        Assert.Equal([0x042B], Scripts(Game(Fixed, [Brenna], 308, 3214, 309), "A22", 84, 91));
    }

    // ---- The desert -----------------------------------------------------------------------------------------------------------

    public static TheoryData<int, int[], string, float, float, string, float, float> Desert => new()
    {
        { 0x04A6, [0x0243, 0x024C], "P25", 25, 82, "R27", 90, 50 },
        { 0x04A7, [0x023E, 0x0240], "P26", 30, 20, "R27", 90, 50 },
        { 0x04A8, [0x0248], "Q26", 50, 50, "S27", 8, 77 },
    };

    /// <summary>The first talk plays where it did and the other near Ugarit, each once, and the second only after the first.</summary>
    [Theory]
    [MemberData(nameof(Desert))]
    public void BothDesertTalksPlay(int script, int[] party, string first, float x, float z, string second, float x2, float z2)
    {
        RecordId[] members = [.. party.Select(Entity)];
        var game = Game(Fixed, members, 458, 477, 478, 480, 481);
        Assert.Empty(Stand(game, second, x2, z2));
        var one = Assert.Single(Stand(game, first, x, z));
        Assert.Empty(Stand(game, first, x, z));
        var two = Assert.Single(Stand(game, second, x2, z2));
        Assert.Equal((script, script), (one.Script, two.Script));
        // All they share is Alaron's word as he sees Godric.
        Assert.DoesNotContain(one.Lines.Intersect(two.Lines), l => (script, l) != (0x04A8, 9));
        Assert.Empty(Stand(game, second, x2, z2));

        var was = Game(Original, members, 458, 477, 478, 480, 481);
        Assert.Equal(one.Lines, Assert.Single(Stand(was, first, x, z)).Lines);
        Assert.Empty(Stand(was, second, x2, z2));
    }

    /// <summary>Once Ugarit has been entered, or Zaratas met, no one looks ahead to it.</summary>
    [Theory]
    [MemberData(nameof(Desert))]
    public void NoOneLooksAheadToUgaritOnceThere(int script, int[] party, string first, float x, float z, string second, float x2, float z2)
    {
        _ = (first, x, z);
        Assert.Empty(Stand(Game(Fixed, [.. party.Select(Entity)], 458, 480, 481, script - 0x04A6 + 483, 492, 518), second, x2, z2));
    }
}
