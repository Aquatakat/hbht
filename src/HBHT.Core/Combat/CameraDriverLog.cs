namespace HBHT.Core.Combat;

/// <summary>
/// What the chain's driver gathers for measuring (docs/systems/battle-camera.md, section 10): the tests, <c>camera plan</c> and the camera
/// log ask for it (<see cref="CameraDriver.Log"/>) before the battle's first sequence, and with none asked for the driver gathers
/// nothing, so a battle in play keeps no list that grows. Its lists run the whole battle; <see cref="Events"/> alone is emptied as read.
/// </summary>
public sealed class CameraDriverLog
{
    /// <summary>The cuts it made while watching, each with its cause.</summary>
    public List<DriverCut> Cuts { get; } = [];

    /// <summary>Strikes while it had the picture that no take of the plan was for as they struck, each with why.</summary>
    public List<string> UnplannedNotes { get; } = [];

    /// <summary>Plans put in place over moments with no take, or with a take over no moments (the idle orbit, with no moments, aside).</summary>
    public List<string> EmptyNotes { get; } = [];

    /// <summary>Every bridge: the drawn tick it began, its ticks, its kind (what the path under the camera changed to), and whether it
    /// fit the watch's limits.</summary>
    public List<(int Tick, int Ticks, BridgeKind Kind, bool Fits)> Bridges { get; } = [];

    /// <summary>Sequences begun on an aim's pan in flight: the tick, the pan's end, and the first strike's tick then.</summary>
    public List<(int Tick, int End, int? Strike)> LeadIns { get; } = [];

    /// <summary>Each plan that landed: the tick begun, the tick landed, its moments, whether it was hurried, and why it was begun.</summary>
    public List<(int Began, int Landed, int Moments, bool Hurried, PlanReason Why)> Landings { get; } = [];

    /// <summary>Each sequence's first plan: drawn ticks from the sequence's beginning to its landing.</summary>
    public List<int> FirstLate { get; } = [];

    /// <summary>Every move not begun because the turn's opening would cut it off: the drawn tick, the ticks it needed, and the ticks
    /// till the turn may open (<see cref="BattleTimeline.TurnOpensBy"/>).</summary>
    public List<(int Tick, int Need, int Had)> NotBegun { get; } = [];

    /// <summary>Every opening shot chosen: the drawn tick, whose, the choice (null: none sees them), and whether the pose shown was kept.</summary>
    public List<(int Tick, Combatant Who, CameraOpeningChoice? Choice, bool Kept)> Openings { get; } = [];

    /// <summary>What happened since the camera log last read it (<see cref="TakeEvents"/>): plans, replans, cuts and openings with their
    /// reasons, drawn tick first. Bounded at <see cref="EventsKept"/>, the oldest dropped, where nothing reads it as it goes.</summary>
    public List<string> Events { get; } = [];

    /// <summary>The most events kept unread.</summary>
    public const int EventsKept = 512;

    /// <summary>The last few events, which a strike no take was for names.</summary>
    internal List<string> Recent { get; } = [];

    /// <summary>The events since the last call, which are then cleared: the camera log carries them to the next line it writes.</summary>
    public IReadOnlyList<string> TakeEvents()
    {
        var all = Events.ToArray();
        Events.Clear();
        return all;
    }

    internal void Note(string e)
    {
        Recent.Add(e);
        if (Recent.Count > 8)
            Recent.RemoveAt(0);
        Events.Add(e);
        if (Events.Count > EventsKept)
            Events.RemoveRange(0, Events.Count - EventsKept);
    }
}
