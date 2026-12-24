using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// What a cinematic's music is doing at a moment (docs/systems/cinematics.md#music-across-cuts), worked out from its record alone, for
/// starting midway and scrubbing. <see cref="CinematicPlayer.Music"/> is the same as it plays.
/// </summary>
/// <param name="Sequence">The sequence that sounds, or null for silence.</param>
/// <param name="Ticks">How many ticks it has been playing, 0 on the tick it starts and in silence.</param>
public readonly record struct CinematicMusic(RecordId? Sequence, int Ticks)
{
    /// <summary>
    /// What sounds at <paramref name="time"/> of a shot, a time of its scene as <see cref="CinematicPlayer.Time"/> counts it: a shot's
    /// first picture is 2 and its last its length − 2, but where the next dissolves in, that's on from the tick it starts. Any time after that is the undrawn tick before the next shot, when only music the next
    /// shot goes on with sounds. A shot the cinematic doesn't have is silent.
    /// </summary>
    public static CinematicMusic At(CinematicRecord cinematic, int shot, int time)
    {
        var shots = cinematic.Shots;
        if (shot < 0 || shot >= shots.Count)
            return default;
        var dissolves = CinematicShot.Dissolves(shots);
        var into = Math.Clamp(time - FirstPicture, 0, TicksOf(shot) - 1);
        // The shot's last tick draws nothing, and frees its music unless the next shot goes on with it.
        if (into == TicksOf(shot) - 1 && !IsDissolved(shot) && !GoesOnInto(shots, shot + 1))
            return default;
        var from = shot;
        // One with none of its own has the last's till that has gone.
        while (GoesOnInto(shots, from) || shots[from].Music is null && into < dissolves[from] && from > 0)
            into += TicksOf(--from);
        return shots[from].Music is { } music ? new(music, into) : default;

        // Whether the next dissolves in from it.
        bool IsDissolved(int i) => i + 1 < shots.Count && dissolves[i + 1] > 0;

        // How many ticks there are till the next starts: its pictures, times 2 to its length − 2, but for those that the next dissolves in over, or else with the undrawn tick that frees it.
        int TicksOf(int i) => IsDissolved(i) ? shots[i].Pictures() - dissolves[i + 1] : shots[i].Pictures() + 1;
    }

    /// <summary>Whether the music of the shot before goes on into this one. A shot's own music comes before that, and the first shot has none before it.</summary>
    internal static bool GoesOnInto(IReadOnlyList<CinematicShot> shots, int shot) =>
        shot > 0 && shot < shots.Count && shots[shot] is { Music: null, MusicGoesOn: true };

    /// <summary>The time of a shot's first picture.</summary>
    private const int FirstPicture = 2;
}
