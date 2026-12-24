using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// An actor the map places, standing by itself in a composed shot, by the tick (docs/systems/cinematics.md#composed-shots). A state machine can't say where it will be without being played, so it's played from the start as far
/// as is asked for and kept, on a stream of its own.
/// </summary>
public sealed class ActorTape
{
    private readonly ActorMotion _motion;
    private readonly List<(int State, int Clock)> _played = [];

    private ActorTape(ActorMotion motion) => _motion = motion;

    /// <param name="seed">Which roll of its branches it has, so that two of the same don't move as one.</param>
    /// <returns>Null for an actor with no animations.</returns>
    public static ActorTape? For(PluginSet plugins, ActorRecord actor, uint seed) =>
        ActorMotion.AsDrawn(plugins, actor, new Lcg(seed)) is { } motion ? new ActorTape(motion) : null;

    /// <summary>The state its scene is posed by on a tick from 0, and that state's clock, or −1 for one that nothing has moved.</summary>
    public (int State, int Clock) At(int tick)
    {
        while (_played.Count <= tick)
        {
            _motion.TickMotion(0);
            _played.Add(_motion.Pose ?? (-1, 0));
        }
        return _played[Math.Max(0, tick)];
    }
}
