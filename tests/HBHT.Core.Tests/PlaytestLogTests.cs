using HBHT.Core.Playtest;

namespace HBHT.Core.Tests;

/// <summary>What the editor hears of a game it has started, off Godot's log (docs/systems/editor.md#trying-it-in-the-game).</summary>
public class PlaytestLogTests
{
    private const string Log = """
        Godot Engine v4.7.2.stable.mono.official.ed1daf0bf - https://godotengine.org
        Vulkan 1.4.349 - Forward+ - Using Device #0: AMD - AMD Radeon RX 9070 XT

        WARNING: sample: sample:bounty.lua onKill: sample/lua/bounty.lua:3: attempt to index a nil value
        it changed nothing.
           at: void HBHT.Game.Game.HBHT.Core.Trek.ITrekHost.Warn(string) (C:/hbht/src/HBHT.Game/Game.cs:813)
           C# backtrace (most recent call first):
               [0] void Godot.GD.PushWarning(string) (/root/godot/modules/mono/glue/GodotSharp/GodotSharp/Core/GD.cs:396)
        WARNING: [Physics interpolation] Interpolated Camera3D triggered from outside physics process (possibly benign).
           at: _notification (scene/3d/camera_3d.cpp:218)
        Saved out/shot.png
        ERROR: aidyn:npc/3 has no body.
           at: void HBHT.Game.Game._Ready()

        """;

    private static readonly PlaytestMessage[] Said =
    [
        new("sample: sample:bounty.lua onKill: sample/lua/bounty.lua:3: attempt to index a nil value\nit changed nothing.", false),
        new("aidyn:npc/3 has no body.", true),
    ];

    [Fact]
    public void TheGamesOwnWarningsAndErrorsAreFoundAndGodotsArent() => Assert.Equal(Said, new PlaytestLog().Take(Log));

    /// <summary>The editor looks while the game is writing, so a warning and where it came from may be read apart.</summary>
    [Fact]
    public void AWarningReadInPartsIsOne()
    {
        var log = new PlaytestLog();
        Assert.Equal(Said, Log.ReplaceLineEndings("\n").Split('\n').SelectMany(l => log.Take(l + "\n")));
    }
}
