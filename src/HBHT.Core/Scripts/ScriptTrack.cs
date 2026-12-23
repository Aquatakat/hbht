using HBHT.Plugins;

namespace HBHT.Core.Scripts;

/// <summary>
/// A side track of a cut-scene (docs/systems/scripts.md#tracks): nodes that run beside the script that started them, with a walk and waits of their own (<see cref="Runner"/>). It's the same one through
/// all its rounds where it loops, and what it has cued on the stage is known by it (<see cref="ScriptCue.Track"/>).
/// </summary>
public sealed class ScriptTrack
{
    private readonly Func<ScriptRunner> _make;

    internal ScriptTrack(string name, RecordId script, int node, bool loops, Func<ScriptTrack, ScriptRunner> make)
    {
        (Name, Script, Node, Loops) = (name, script, node, loops);
        _make = () => make(this);
        Runner = _make();
    }

    /// <summary>What it's called, by which it's waited for and stopped.</summary>
    public string Name { get; }

    /// <summary>The script its nodes are of, and the one it starts at.</summary>
    public RecordId Script { get; }

    public int Node { get; }

    /// <summary>Whether it starts again each time it's done.</summary>
    public bool Loops { get; }

    /// <summary>Its walk, in the round it's in.</summary>
    public ScriptRunner Runner { get; private set; }

    /// <summary>Whether it's come to its end, or been stopped, or the cut-scene is over.</summary>
    public bool IsDone { get; internal set; }

    /// <summary>How many times it's come to the end of its nodes.</summary>
    public int Rounds { get; private set; }

    /// <summary>Whether its next round waits for the next tick, so that one that waits for nothing goes round once a tick and never for ever.</summary>
    internal bool Rests { get; set; }

    /// <summary>It has come to the end of its nodes: it's done, or starts again with the next tick.</summary>
    internal void CameRound()
    {
        Rounds++;
        if (Loops && Runner.Ending?.Fault is null)
            (Runner, Rests) = (_make(), true);
        else
            IsDone = true;
    }

    public override string ToString() => Name;
}
