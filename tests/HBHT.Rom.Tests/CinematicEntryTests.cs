using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A cinematic that dissolves in from the cut-scene it follows (docs/systems/cinematics.md#dissolves), over NA 1.0's import.</summary>
public sealed class CinematicEntryTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    // A cut-scene of the game's of one line.
    private static readonly RecordId Script = RecordId.Hex(RecordTypes.Script, 0x185B);

    /// <summary>The scene's picture stays till the cinematic takes its place, with nothing said over it, where one that dissolves is what follows; and otherwise it fades out as it does in the game.</summary>
    [Theory]
    [InlineData(30, "", true)]
    [InlineData(0, "", false)]
    [InlineData(30, """, "if": [ { "op": "check.flag", "flag": "aidyn:flag/0" } ]""", false)]
    [InlineData(30, """, "if": [ { "op": "check.flag", "flag": "aidyn:flag/1" } ]""", true)]
    [InlineData(30, """, "subject": "aidyn:script/0x04E6" """, false)]
    public void ACutSceneStaysToBeDissolvedFrom(int dissolve, string when, bool stays)
    {
        var set = fixture.Data.With(_temp, ("door", $$"""
            [ { "id": "door:flag/seen" },
              { "id": "door:cinematic/memory", "name": "Memory", "done": "door:flag/seen", "shots": [ { "scene": "aidyn:scene/0x2218", "animation": "aidyn:animation/0x2219", "length": 60, "near": 0.1, "far": 35, "dissolve": {{dissolve}} } ] },
              { "id": "door:trigger/enter", "on": "script.ended"{{when}}, "do": [ { "op": "cinematic.play", "cinematic": "door:cinematic/memory" } ] } ]
            """));
        var host = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        var (at, _, its) = fixture.Data.Of<ScriptObject>().First(d => d.Object.Plays == Script && d.Object.Stage is not null);
        host.Session.Cue(set.Get<ScriptRecord>(Script), new ScriptStart(its.Marks, at), its.Stage!.Value);
        Assert.Equal(HostRun.Done, host.RunUntil(h => h.Session.Scene is { Runner.Status: ScriptStatus.Showing, Page: not null }, 2_000));
        var scene = host.Session.Scene!;
        var (ticks, fades) = (0, false);
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            if (h.Session.Scene != scene)
                return true;
            if (scene.Runner.Status == ScriptStatus.Ended)
            {
                (ticks, fades) = (ticks + 1, fades || scene.Fade.Fading);
                Assert.Null(scene.Page);
            }
            return false;
        }, 5_000));
        Assert.Equal(!stays, fades);
        Assert.InRange(ticks, stays ? 5 : 55, stays ? 15 : 70);
        Assert.Equal(when.Contains("flag/0", StringComparison.Ordinal) || when.Contains("subject", StringComparison.Ordinal), host.Session.Cinematic is null);
    }
}
