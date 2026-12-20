namespace HBHT.Plugins.Records;

/// <summary>
/// An event flag (<c>aidyn:flag/n</c>, one of the original's <c>GameStateFunnel</c> entries). A
/// plain flag is set by scripts, map objects or the engine. A derived flag has a
/// <see cref="Formula"/> over other flags, and the flag network keeps it up to date.
/// </summary>
/// <remarks>
/// <c>aidyn:flag/0</c> always reads as clear and <c>aidyn:flag/1</c> as set, whatever they hold.
/// Base-game flags keep their numbers as the network's handles, and the network evaluates derived
/// flags in that order, which the original's results depend on.
/// </remarks>
/// <param name="Label">What the flag means, by the rules in docs/systems/flags.md#labels. Most base flags have none.</param>
/// <param name="Initial">Whether a plain flag starts a new game set. Written only where it does; one base flag does.</param>
/// <param name="Formula">How a derived flag is worked out from other flags; null for a plain flag.</param>
/// <param name="Journal">
/// The journal entry this flag lists. The journal shows the entry while the flag is set, and when the flag turns on the game raises
/// the new-entry flag (<see cref="StateFlagsRecord.NewJournalEntry"/>) and opens the journal at it, as the derived flags next come up
/// to date (docs/systems/flags.md). The original keeps a derived flag a journal entry, <c>count(entry's flag) &gt; 0</c>, whose
/// writes do it (<c>GameStateFunnel.Write</c>, <c>0x800cb33c</c>: flags from 5556 on); the importer leaves those out.
/// </param>
public sealed record FlagRecord(
    RecordId Id,
    string? Label = null,
    bool Initial = false,
    FlagFormula? Formula = null,
    [property: RefersTo(RecordTypes.Journal)] RecordId? Journal = null);

/// <summary>How a derived flag's inputs are combined (the original's <c>event_flag_typeA</c>).</summary>
public enum FlagFormulaKind
{
    /// <summary>A gate over the inputs: <see cref="FlagOperation.And"/> to <see cref="FlagOperation.Mask"/>.</summary>
    Logic,
    /// <summary>The inputs as the bits of a number, the first the lowest, compared with the operand.</summary>
    Value,
    /// <summary>How many inputs are set, compared with the operand.</summary>
    Count,
    /// <summary>
    /// The value of <see cref="FlagFormula.Check"/>, compared with the operand: the time of day, the party's best in a skill. 1.0 writes
    /// such numbers into runs of plain flags, for a <see cref="Value"/> formula to read back, which the importer makes these (ADR 0046).
    /// </summary>
    Check,
}

/// <summary>A derived flag's operation (the original's <c>Event_flag_typeB</c>).</summary>
public enum FlagOperation
{
    /// <summary>Every input is set.</summary>
    And,
    /// <summary>Any input is set.</summary>
    Or,
    /// <summary>Exactly one input is set.</summary>
    Xor,
    /// <summary>No input is set.</summary>
    Not,
    /// <summary>The inputs as bits equal the operand.</summary>
    Mask,
    Equal,
    Greater,
    Less,
    NotEqual,
}

/// <summary>How a derived flag is worked out from other flags.</summary>
/// <param name="Kind">How the inputs are combined.</param>
/// <param name="Operation">The operation applied to them.</param>
/// <param name="Operand">What value, count and check flags compare with, and what a mask must equal.</param>
/// <param name="Inputs">At most 16, as the original counts them in 16 bits. A check flag has none.</param>
/// <param name="Check">A check flag's condition op, one that runs in a formula (<see cref="OpUse.Formula"/>).</param>
public sealed record FlagFormula(FlagFormulaKind Kind, FlagOperation Operation, [property: KeepZero] int Operand, IReadOnlyList<RecordId>? Inputs = null, [property: OpPlace(OpUse.Formula)] ScriptOp? Check = null)
{
    /// <summary>The flags it works from, at most 16.</summary>
    [RefersTo(RecordTypes.Flag)]
    public IReadOnlyList<RecordId> Inputs { get; init; } = Inputs ?? [];

    /// <summary>What it tests, without its inputs' IDs, such as "any of 3 set" or "5 as bits > 20".</summary>
    public string Describe()
    {
        var n = Inputs.Count;
        var compare = Operation switch
        {
            FlagOperation.Equal => "=",
            FlagOperation.Greater => ">",
            FlagOperation.Less => "<",
            FlagOperation.NotEqual => "≠",
            _ => null,
        };
        return (Kind, Operation) switch
        {
            (FlagFormulaKind.Logic, FlagOperation.And) => $"all of {n} set",
            (FlagFormulaKind.Logic, FlagOperation.Or) => $"any of {n} set",
            (FlagFormulaKind.Logic, FlagOperation.Xor) => $"one of {n} set",
            (FlagFormulaKind.Logic, FlagOperation.Not) => $"none of {n} set",
            (FlagFormulaKind.Logic, FlagOperation.Mask) => $"{n} as bits = {Operand}",
            (FlagFormulaKind.Value, _) when compare is not null => $"{n} as bits {compare} {Operand}",
            (FlagFormulaKind.Count, _) when compare is not null => $"how many of {n} set {compare} {Operand}",
            (FlagFormulaKind.Check, _) when compare is not null => $"{Subject()} {compare} {Operand}",
            _ => $"{Kind} {Operation}, always clear",
        };
    }

    private string Subject() => Check switch
    {
        ScriptOp.CheckWorld { Value: var value } => value switch
        {
            WorldValue.MoonPhase => "the moon's phase",
            WorldValue.PartOfDay => "the part of the day",
            WorldValue.DayOfSeason => "the day of the season",
            WorldValue.Season => "the season",
            WorldValue.DayOfWeek => "the day of the week",
            WorldValue.Week => "the week of the season",
            WorldValue.Precipitation => "rain or snow",
            _ => value.ToString(),
        },
        ScriptOp.CheckTerrain terrain => $"on {terrain.Terrain}",
        ScriptOp.CheckBestStat best => $"the party's best {best.Stat}",
        ScriptOp.CheckBestSkill best => $"the party's best {best.Skill}",
        { } other => other.Name ?? "an unknown op",
        null => "nothing",
    };
}

/// <summary>
/// A journal entry (<c>aidyn:journal/n</c>). The flag that lists it names it (<see cref="FlagRecord.Journal"/>): the journal shows
/// it while that flag is set.
/// </summary>
/// <param name="Text">What the journal says.</param>
public sealed record JournalRecord(RecordId Id, string Text);

/// <summary>
/// The flags the engine itself writes and reads (<c>aidyn:stateflags/0</c>, the only one; <c>gameStateFunnel.cpp</c>). The numbers 1.0
/// also writes into runs of flags, the calendar's, the rain's and the terrain's, are what check flags read (<see cref="FlagFormulaKind.Check"/>, ADR 0046).
/// </summary>
/// <param name="NewJournalEntry">Set when a flag with a journal entry turns on, until the player sees the notice.</param>
/// <param name="RandomSkillChecks">
/// A flag the engine reads: while it's set, party skill checks in scripts roll 0–21. A debug
/// option that nothing in the game sets.
/// </param>
public sealed record StateFlagsRecord(RecordId Id, [property: RefersTo(RecordTypes.Flag)] RecordId NewJournalEntry, [property: RefersTo(RecordTypes.Flag)] RecordId? RandomSkillChecks = null);
