using HBHT.Core.Movement;

namespace HBHT.Core.Actors;

/// <summary>
/// An actor's animations as a body plays them (<see cref="ActorMotion"/>): their root motion, how long the state playing
/// lasts, which a cut-scene's animation waits for, and its frame, which footsteps are keyed to.
/// </summary>
public interface IActorMotion : IRootMotion
{
    /// <summary>The length in ticks of the animation of the state it's in (<c>aniLength</c>).</summary>
    int StateLength { get; }

    /// <summary>The frame of the state it's in, from 1 (<see cref="ActorStateMachine.Clock"/>).</summary>
    int Frame => 1;

    /// <summary>The state it's in (<see cref="ActorStateMachine.State"/>), or -1 for one with none to tell.</summary>
    int State => -1;

    /// <summary>
    /// Whether its last tick entered a state, by a branch or by starting its state again (<c>ActorStateMachine.Tick</c>'s return).
    /// One with no animations enters one every tick, so a request is played at once.
    /// </summary>
    bool Entered => true;

    /// <summary>Where in the animation for a request a foot comes down, for an actor that says (<see cref="Plugins.Records.ActorRecord.Steps"/>), or null for one whose steps are heard where the ground's are.</summary>
    IReadOnlyList<float>? StepsIn(int request) => null;

    /// <summary>
    /// Starts its initial state from its first tick, cutting short the state it plays, as the player stands on coming through a
    /// door (<see cref="Movement.PlayerMotion.Stand"/>). Nothing for one with no animations.
    /// </summary>
    void Restart()
    {
    }

    /// <summary>For a body with no animations, or none yet: it stands, and its state lasts a tick.</summary>
    static readonly IActorMotion Still = new StillMotion();

    private sealed class StillMotion : IActorMotion
    {
        public int StateLength => 1;

        public float Tick(int request) => 0;
    }
}
