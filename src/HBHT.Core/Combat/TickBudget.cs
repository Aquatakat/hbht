using System.Diagnostics;

namespace HBHT.Core.Combat;

/// <summary>
/// A share of a drawn tick's time for work that can go on next tick (Start Early): the battle run ahead of its drawing
/// (<see cref="BattleDrawing.Budget"/>) and the composer's search for an action's start (<see cref="BattleComposer.SearchBudget"/>). The
/// work asks after each step whether it's spent (<see cref="Spent"/>). In play the clock answers, so how much is done goes by the
/// machine's speed; a replay answers from what the tape says it came to as played (<see cref="Taped"/>), so the same work is done on any
/// machine (docs/systems/cameras.md, the camera recordings).
/// </summary>
public sealed class TickBudget
{
    private readonly long _from = Stopwatch.GetTimestamp();
    private readonly TimeSpan? _limit;
    private readonly int? _taped;

    private TickBudget(TimeSpan? limit, int? taped) => (_limit, _taped) = (limit, taped);

    /// <summary>A budget of time from now: spent at the first check after <paramref name="limit"/> has passed, or never if there's none.</summary>
    public static TickBudget Timed(TimeSpan? limit) => new(limit, null);

    /// <summary>A budget as it came to as played: spent on its <paramref name="spentAt"/>th check, or never if that's 0.</summary>
    public static TickBudget Taped(int spentAt) => new(null, spentAt);

    /// <summary>How many times it has been asked.</summary>
    public int Checks { get; private set; }

    /// <summary>The check it was spent on, from 1; 0 while it isn't. What a tape keeps of it.</summary>
    public int SpentAt { get; private set; }

    /// <summary>Whether the clock answered any check: not a taped budget's, nor one with no limit.</summary>
    public bool ByClock => _limit is not null && Checks > 0;

    /// <summary>Whether it's spent, asked after a step of the work: the work stops there and goes on next tick.</summary>
    public bool Spent()
    {
        Checks++;
        var spent = _taped is { } at ? Checks == at : _limit is { } limit && Stopwatch.GetElapsedTime(_from) > limit;
        if (spent)
            SpentAt = Checks;
        return spent;
    }
}

/// <summary>
/// What the budgets of a drawn tick of a battle came to (<see cref="TickBudget"/>): the check each was spent on, or 0. A replay hands
/// the tape's to the drawing in place of the clock (<see cref="BattleDrawing.Tick"/>).
/// </summary>
/// <param name="Ahead">The tick of running the battle ahead that spent <see cref="BattleDrawing.Budget"/>, from 1, or 0.</param>
/// <param name="Search">The start tried that spent <see cref="BattleComposer.SearchBudget"/>, counted over the tick's searches from 1, or 0.</param>
/// <param name="ByClock">Whether the clock answered either, so what they came to goes by the machine's speed.</param>
public readonly record struct DrawnBudgets(int Ahead, int Search, bool ByClock = false);
