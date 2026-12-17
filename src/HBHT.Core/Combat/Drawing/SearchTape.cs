namespace HBHT.Core.Combat;

/// <summary>
/// A plan searched on the worker (<see cref="CameraTuning.PlannerThread"/> 1) that landed, as a tape keeps it: the plan's number among
/// those searched apart in the session, the drawn tick it was begun on, how many times the driver found it not yet done before it landed
/// (<see cref="CameraDriver"/>'s <c>Landed</c>, which may look more than once a tick), and the check its search was first found hurried at
/// (<see cref="CameraChain.Planning.HurriedAt"/>), if it was.
/// </summary>
/// <remarks>A <see cref="Began"/> under 0 matches any tick (a test's late landings).</remarks>
public readonly record struct TapedSearch(int Plan, int Began, int Polls, int? CapAt);

/// <summary>
/// The session's account of plans searched on the worker, for a tape (docs/systems/cameras.md, the camera recordings): recording, every
/// plan that landed, which the recorder takes each tick; replaying a tape that carries them, each plan's landing, so the search is run at
/// once on the main thread, hurried where it was, and landed on the look it landed on
/// as played. No wall time enters a replay.
/// </summary>
public sealed class SearchTape
{
    /// <summary>Plans searched apart so far in the session, which numbers the next.</summary>
    public int Begun { get; set; }

    /// <summary>Whether a recorder takes what lands; else nothing is kept.</summary>
    public bool Recording { get; set; }

    /// <summary>Plans landed since the recorder last took them.</summary>
    public List<TapedSearch> Landed { get; } = [];

    /// <summary>Replaying a tape that carries them: each plan's landing by its number. A plan with none (cancelled, or in flight as the tape
    /// ended) never lands.</summary>
    public IReadOnlyDictionary<int, TapedSearch>? Replay { get; set; }

    /// <summary>Replaying a tape recorded under the worker that carries no landings: each plan searched and landed at once (mode 2).</summary>
    public bool AtOnce { get; set; }

    /// <summary>
    /// The slowest worker, for tests: a plan isn't searched at all until it's due (<see cref="CameraChain.Planning.Hurry"/>); then it's
    /// searched at once, hurried from its first check, and lands on that tick. What a hurried plan does with no time is what's drawn.
    /// </summary>
    public bool Stalled { get; set; }

    /// <summary>Where a replay's plans parted from the tape's (its camera changed since), after which they're landed at once; null if none did.</summary>
    public string? Parted { get; set; }

    /// <summary>The plans landed since the last call, which are then cleared.</summary>
    public IReadOnlyList<TapedSearch> Take()
    {
        var all = Landed.ToArray();
        Landed.Clear();
        return all;
    }
}
