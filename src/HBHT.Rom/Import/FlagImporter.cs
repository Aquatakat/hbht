using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Quests;

namespace HBHT.Rom.Import;

/// <summary>
/// The flags, the journal and the flags the engine writes its state into.
/// </summary>
internal static class FlagImporter
{
    public static void Import(ImportContext ctx)
    {
        ctx.Report("Flags");
        ctx.Flags = BuildFlags(ctx.Db, FlagLabels.Read(ctx.Rom, ctx.Db));
        ctx.WriteRecords("journal.json", BuildJournal(ctx.Db));
        ctx.WriteRecords("stateflags.json", new[] { BuildStateFlags() });
    }

    /// <summary>
    /// Writes the flags with something to say (<see cref="Says"/>), once every other record is written, which the references are read from.
    /// </summary>
    public static void WriteFlags(ImportContext ctx)
    {
        var flags = ctx.Flags ?? throw new InvalidOperationException("The flags weren't built.");
        var named = Named(ctx.Built.Where(b => b.Key.Type != RecordTypes.Flag), flags);
        ctx.WriteRecords("flags.json", flags.Where(f => Says(f, named)).ToList());
    }

    /// <summary>
    /// The flags the records name (every reference to a flag, by its declared target, <see cref="RecordSchema.References"/>), and the
    /// inputs of the flags' formulas.
    /// </summary>
    internal static HashSet<RecordId> Named(IEnumerable<KeyValuePair<RecordId, System.Text.Json.Nodes.JsonObject>> records, IEnumerable<FlagRecord> flags)
    {
        var named = new HashSet<RecordId>();
        foreach (var (id, json) in records)
        {
            if (RecordTypes.ClassOf(id.Type) is not { } type)
                continue;
            foreach (var reference in RecordSchema.References(json, type))
            {
                if (RecordId.TryParse(reference.Text, out var target) && target.Type == RecordTypes.Flag)
                    named.Add(target);
            }
        }
        foreach (var formula in flags.Select(f => f.Formula).OfType<FlagFormula>())
            named.UnionWith(formula.Inputs);
        return named;
    }

    /// <summary>
    /// Whether the base plugin has a record for a flag: one with a label (the engine's code names it, or <c>FlagNames.tsv</c> does), a
    /// formula, a journal entry or an initial value, one a record names, or one of the runs 1.0 writes the calendar, the rain and the
    /// terrain into (<see cref="EngineFlags.Numbers"/> but the party's best, which it never writes), which its saves and checkpoints hold
    /// though nothing reads them now. Any other number is no flag (docs/systems/flags.md#the-records): of 1.0's, none is set in any
    /// checkpoint or save the user has (<c>FlagRecordTests</c>).
    /// </summary>
    internal static bool Says(FlagRecord flag, IReadOnlySet<RecordId> named) =>
        flag.Label is not null || flag.Formula is not null || flag.Journal is not null || flag.Initial || named.Contains(flag.Id)
        || int.Parse(flag.Id.Key, System.Globalization.CultureInfo.InvariantCulture) is var n && EngineFlags.Numbers.Except(EngineFlags.Best).Any(r => n >= r.First && n <= r.Last);

    internal static List<JournalRecord> BuildJournal(GameDb db) =>
        db.Journal.Select((e, i) => new JournalRecord(RecordId.Decimal(RecordTypes.Journal, i), e.Text)).ToList();

    /// <summary>The flags the engine writes and reads for itself (<see cref="EngineFlags"/>).</summary>
    internal static StateFlagsRecord BuildStateFlags() => new(
        RecordId.Decimal(RecordTypes.StateFlags, 0),
        DbRecordIds.Flag(EngineFlags.NewJournalEntry),
        DbRecordIds.Flag(EngineFlags.RandomSkillChecks));

    /// <summary>
    /// A derived flag's formula. One that reads a whole run of flags the engine writes a number into, as bits, becomes a comparison with
    /// the number itself (ADR 0046), and the run's own flags are left plain, with nothing writing or reading them. One that read part of a
    /// run, or a run with other flags, couldn't, and none does.
    /// </summary>
    private static FlagFormula Formula(int flag, FlagFormulaKind kind, FlagOperation op, int operand, List<ushort> inputs)
    {
        if (!inputs.Any(n => EngineFlags.Numbers.Any(r => n >= r.First && n <= r.Last)))
            return new FlagFormula(kind, op, operand, [.. inputs.Select(n => DbRecordIds.Flag(n))]);
        if (kind != FlagFormulaKind.Value
            || EngineFlags.Numbers.FirstOrDefault(r => inputs.SequenceEqual(Enumerable.Range(r.First, r.Bits).Select(n => (ushort)n))) is not { Reads: { } check })
            throw new InvalidDataException($"Derived flag {flag} reads some of a number's flags as {kind} over {string.Join(", ", inputs)}.");
        return new FlagFormula(FlagFormulaKind.Check, op, operand, Check: check);
    }

    /// <summary>
    /// Every flag of the <c>GameStateFunnel</c>, with the labels engine code gives them (<see cref="FlagLabels"/>), but the
    /// journal's. Derived flag <see cref="EngineFlags.JournalTriggers"/> + i is <c>count(entry i's flag) &gt; 0</c>, whose
    /// write adds entry i (<c>GameStateFunnel.Write</c>, <c>0x800cb33c</c>); nothing else reads those 71, so they're left out
    /// and each entry's own flag names it (<see cref="FlagRecord.Journal"/>), the network doing what their writes did.
    /// </summary>
    internal static List<FlagRecord> BuildFlags(GameDb db, IReadOnlyDictionary<ushort, string> labels)
    {
        var funnel = db.GameStateFunnel;
        var listing = new Dictionary<int, RecordId>();
        for (var e = 0; e < db.Journal.Count; e++)
        {
            if (!listing.TryAdd(db.Journal[e].Flag, RecordId.Decimal(RecordTypes.Journal, e)))
                throw new InvalidDataException($"Journal entries {listing[db.Journal[e].Flag]} and {e} have the same flag, {db.Journal[e].Flag}.");
        }
        var records = new List<FlagRecord>(funnel.Flags.Count);
        for (var i = 0; i < funnel.Flags.Count; i++)
        {
            if (i >= EngineFlags.JournalTriggers)
            {
                CheckJournalTrigger(db, i);
                continue;
            }
            var flag = funnel.Flags[i];
            var label = labels.GetValueOrDefault((ushort)i) ?? i switch { 0 => "Always clear", 1 => "Always set", _ => null };
            if (i < funnel.BitFlagCount)
            {
                if (flag.Kind != Db.FlagKind.Bit)
                    throw new InvalidDataException($"Flag {i} is below the derived flags, but it's {flag.Kind}.");
                records.Add(new FlagRecord(DbRecordIds.Flag(i), label, flag.InitialValue != 0,
                    Journal: listing.TryGetValue(i, out var listed) ? listed : null));
                continue;
            }

            var kind = flag.Kind switch
            {
                Db.FlagKind.Logic => FlagFormulaKind.Logic,
                Db.FlagKind.Value => FlagFormulaKind.Value,
                Db.FlagKind.Count => FlagFormulaKind.Count,
                _ => throw new InvalidDataException($"Derived flag {i} is {flag.Kind}."),
            };
            var inputs = Enumerable.Range(flag.InputStart, flag.InputCount).Select(n => funnel.Inputs[n]).ToList();
            // An unused input still takes its bit, so leaving it out would move the others.
            if (flag.Op == Db.FlagOp.Invalid || inputs.Contains((ushort)0xFFFF) || inputs.Count > 16 || flag.InitialValue != 0)
                throw new InvalidDataException($"Derived flag {i} ({flag}) can't be written as a formula.");
            var formula = Formula(i, kind, (FlagOperation)flag.Op, flag.Operand, inputs);
            records.Add(new FlagRecord(DbRecordIds.Flag(i), label, false, formula, listing.TryGetValue(i, out var lists) ? lists : null));
        }
        if (listing.Keys.Any(f => f >= EngineFlags.JournalTriggers))
            throw new InvalidDataException("A journal entry's flag is a journal trigger.");
        return records;
    }

    /// <summary>
    /// Checks that journal trigger <paramref name="i"/> is what the network does in its place: <c>count(entry's flag) &gt; 0</c>
    /// over its entry's own flag.
    /// </summary>
    private static void CheckJournalTrigger(GameDb db, int i)
    {
        var funnel = db.GameStateFunnel;
        var flag = funnel.Flags[i];
        var entry = i - EngineFlags.JournalTriggers;
        if (entry >= db.Journal.Count || flag.Kind != Db.FlagKind.Count || flag.Op != Db.FlagOp.Greater || flag.Operand != 0
            || flag.InputCount != 1 || funnel.Inputs[flag.InputStart] != db.Journal[entry].Flag)
            throw new InvalidDataException($"Journal trigger {i} ({flag}) isn't its entry's flag counted above 0.");
    }
}
