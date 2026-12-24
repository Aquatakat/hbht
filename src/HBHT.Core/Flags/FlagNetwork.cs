using System.Globalization;
using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Flags;

/// <summary>
/// The event flags and the network of derived flags over them: the original's <c>GameStateFunnel</c>,
/// with <c>ProcessGameStates</c> and the getters and setters of <c>gamestatelib.cpp</c> and
/// <c>gameStateFunnel.cpp</c>, checked against 1.0's machine code.
/// </summary>
/// <remarks>
/// Flags are addressed by handle (ADR 0004): a base-game flag's handle is its number, and other
/// plugins' flags follow in load order, after the highest. The base's numbers may skip: a number with no
/// record isn't a flag (<see cref="IsFlag"/>), and its handle, which nothing finds by ID, is never set.
/// Setting a flag only marks the network out of date; derived flags are brought up to date when one is
/// read, as the original does.
/// </remarks>
public sealed class FlagNetwork
{
    /// <summary><c>aidyn:flag/0</c> always reads as clear, and <c>aidyn:flag/1</c> as set.</summary>
    public const int False = 0, True = 1;

    private readonly RecordId[] _ids;
    private readonly bool[] _isFlag;
    private readonly Dictionary<RecordId, int> _handles;
    private readonly bool[] _initial;
    private readonly Formula?[] _formulas;
    /// <summary>
    /// The numbers check flags read, each once however many flags compare it, and what each was as the network last came up to date: they
    /// can't change while it does, and trek brings it up to date every tick.
    /// </summary>
    private readonly List<ScriptOp.Check> _checks = [];
    private readonly int[] _numbers;
    /// <summary>The derived flags, in the order they're evaluated.</summary>
    private readonly int[] _derived;
    /// <summary>The flags that list journal entries, with their entries, in the entries' order (the journal table's).</summary>
    private readonly (int Handle, RecordId Entry)[] _journal;
    /// <summary>
    /// Each of <see cref="_journal"/>'s flags as the network last saw it come up to date: the original's derived flag
    /// <c>count(entry's flag) &gt; 0</c>, whose turning on raised the notice.
    /// </summary>
    private readonly bool[] _journalSeen;
    private readonly HashSet<RecordId> _entries;
    private readonly List<RecordId> _journalOrder = [];
    private readonly int _newJournalEntry;
    private readonly byte[] _values;

    private readonly record struct Formula(FlagFormulaKind Kind, FlagOperation Op, int Operand, int[] Inputs, int Check);

    /// <param name="flags">Every flag. A base-game flag's number is its handle; the numbers may skip, but flags 0 and 1 are there.</param>
    /// <param name="newJournalEntry">The plain flag set when a flag that lists a journal entry turns on.</param>
    /// <param name="loadOrder">Where each non-base flag's plugin loads, which orders their handles.</param>
    public FlagNetwork(IEnumerable<FlagRecord> flags, RecordId newJournalEntry, Func<RecordId, int>? loadOrder = null)
    {
        var all = flags.ToList();
        var numbered = all.Where(f => f.Id.Namespace == RecordId.BaseNamespace).ToList();
        var count = numbered.Count == 0 ? 0 : numbered.Max(f => int.Parse(f.Id.Key, CultureInfo.InvariantCulture)) + 1;
        // A number with no record is a gap: no flag, read as clear, never written.
        var byNumber = new FlagRecord?[Math.Max(count, True + 1)];
        foreach (var f in numbered)
        {
            ref var at = ref byNumber[int.Parse(f.Id.Key, CultureInfo.InvariantCulture)];
            if (at is not null)
                throw new InvalidDataException($"Flag {f.Id} is defined twice.");
            at = f;
        }
        if (byNumber[False] is null || byNumber[True] is null)
            throw new InvalidDataException("The base game's flags 0 and 1, always clear and always set, aren't there.");
        var others = all.Where(f => f.Id.Namespace != RecordId.BaseNamespace)
            .OrderBy(f => loadOrder?.Invoke(f.Id) ?? 0).ThenBy(f => f.Id.ToString(), StringComparer.Ordinal);
        var ordered = byNumber.Concat(others).ToList();

        _ids = [.. ordered.Select((f, h) => f?.Id ?? RecordId.Decimal(RecordTypes.Flag, h))];
        _isFlag = [.. ordered.Select(f => f is not null)];
        _handles = [];
        for (var h = 0; h < _ids.Length; h++)
        {
            if (_isFlag[h] && !_handles.TryAdd(_ids[h], h))
                throw new InvalidDataException($"Flag {_ids[h]} is defined twice.");
        }
        _initial = [.. ordered.Select(f => f is { Formula: null, Initial: true })];
        _journal = [.. ordered.Select((f, h) => (Handle: h, Entry: f?.Journal)).Where(j => j.Entry is not null)
            .Select(j => (j.Handle, j.Entry!.Value))
            .OrderBy(j => j.Value.Namespace == RecordId.BaseNamespace ? 0 : 1)
            .ThenBy(j => j.Value.Namespace == RecordId.BaseNamespace && int.TryParse(j.Value.Key, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue)
            .ThenBy(j => j.Value.ToString(), StringComparer.Ordinal)];
        _journalSeen = new bool[_journal.Length];
        _entries = [.. _journal.Select(j => j.Entry)];
        _formulas = [.. ordered.Select(f => f?.Formula is { } formula ? Compile(f.Id, formula) : (Formula?)null)];
        _numbers = new int[_checks.Count];
        _derived = [.. Enumerable.Range(0, _ids.Length).Where(h => _formulas[h] is not null)];
        _values = new byte[_ids.Length];
        _newJournalEntry = Handle(newJournalEntry);
        if (IsDerived(_newJournalEntry))
            throw new InvalidDataException($"The new journal entry flag, {newJournalEntry}, is derived.");
        NewGame();
    }

    /// <summary>The flags of the loaded plugins, as a new game starts.</summary>
    public static FlagNetwork Load(PluginSet plugins)
    {
        var state = plugins.Singleton<StateFlagsRecord>();
        var order = plugins.Plugins.Select((p, i) => (p.Manifest.Id, i)).ToDictionary(p => p.Id, p => p.i);
        return new FlagNetwork(plugins.All<FlagRecord>(RecordTypes.Flag), state.NewJournalEntry,
            id => plugins.DefinedBy(id) is { } plugin ? order[plugin] : int.MaxValue);
    }

    /// <summary>How many handles there are: the highest base flag's number and one, and the other plugins' flags. Not every one is a flag (<see cref="IsFlag"/>).</summary>
    public int Count => _ids.Length;

    /// <summary>
    /// Whether a handle is a flag: false for a number the base game skips, which no record has. Its <see cref="Id"/> is the ID it would have,
    /// which nothing finds it by; it reads as clear and nothing writes it.
    /// </summary>
    public bool IsFlag(int handle) => _isFlag[handle];

    /// <summary>
    /// What notes each flag that turns on, plain or derived, from here on; none if null. Not part of a save: loading or a new game sets
    /// flags without noting them.
    /// </summary>
    public FlagLedger? Ledger { get; set; }

    /// <summary>
    /// What a check flag's condition op reads now (<see cref="FlagFormulaKind.Check"/>, ADR 0046): the game's clock, weather and party.
    /// The network asks as it comes up to date, so whoever changes what one reads marks it (<see cref="MarkOutOfDate"/>). Without it every
    /// number is 0.
    /// </summary>
    public Func<ScriptOp.Check, int>? Numbers { get; set; }

    /// <summary>True while a flag has changed since the derived flags were last brought up to date.</summary>
    public bool Dirty { get; private set; }

    /// <summary>
    /// The journal entry most recently added, which the journal opens at (<c>newestJournal</c>). The
    /// journal clears it.
    /// </summary>
    public RecordId? NewestJournalEntry { get; set; }

    /// <summary>
    /// The journal entries in the order they were added, which the journal lists them in. The original lists them in
    /// its table's order, and its saves keep only the flags; the port keeps the order, the user's choice.
    /// An entry whose flag clears stays in its place, and the journal shows it if it's set again.
    /// </summary>
    public IReadOnlyList<RecordId> JournalOrder => _journalOrder;

    /// <summary>Whether a flag lists this journal entry.</summary>
    public bool HasJournalEntry(RecordId entry) => _entries.Contains(entry);

    /// <summary>Every journal entry a flag lists, in the entries' order: for the base game, the journal table's.</summary>
    public IEnumerable<RecordId> JournalEntries => _journal.Select(j => j.Entry).Distinct();

    /// <summary>
    /// Whether the journal shows an entry: whether a flag that lists it is set (<c>Journal.AddEntry</c>, <c>0x8005256c</c>, reads
    /// each entry's own flag). Reading a derived one, as entry 32's is, brings the network up to date.
    /// </summary>
    public bool Lists(RecordId entry) => _journal.Any(j => j.Entry == entry && Get(j.Handle));

    public RecordId Id(int handle) => _ids[handle];

    public int Handle(RecordId id) =>
        _handles.TryGetValue(id, out var handle) ? handle : throw new KeyNotFoundException($"No flag {id}.");

    public bool TryHandle(RecordId id, out int handle) => _handles.TryGetValue(id, out handle);

    public bool IsDerived(int handle) => _formulas[handle] is not null;

    /// <summary>Whether a flag is one a write changes: a plain flag some plugin has, not flag 0 or 1 (<see cref="Set(int, bool)"/>).</summary>
    public bool IsWritable(RecordId id) => TryHandle(id, out var handle) && handle > True && !IsDerived(handle) && _isFlag[handle];

    /// <summary>
    /// A flag's value (<c>getEventFlag</c>). Reading a derived flag brings the network up to date first.
    /// Reading a plain one doesn't, so the new journal entry flag can lag until something else does.
    /// </summary>
    public bool Get(int handle)
    {
        switch (handle)
        {
            case False:
                return false;
            case True:
                return true;
        }
        if (Dirty && IsDerived(handle))
            Process();
        return _values[handle] != 0;
    }

    /// <summary>
    /// A flag's value by record, throwing if no loaded plugin has it. For where an unknown flag is a mistake, as in
    /// tests; the rules use <see cref="IsSet(RecordId)"/>.
    /// </summary>
    public bool Get(RecordId id) => Get(Handle(id));

    /// <summary>
    /// Whether a flag is set, an unknown one reading as clear: a number the base game skips, or a flag of a plugin that isn't loaded,
    /// which another plugin's records may still name (the base's never do), and the rules read such a flag as clear rather than fail.
    /// </summary>
    public bool IsSet(RecordId id) => TryHandle(id, out var handle) && Get(handle);

    /// <summary>
    /// Whether a flag is set as it's stored, an unknown one reading as clear, without bringing the network up to date: reading
    /// it changes nothing, so what only draws can ask, such as the scenery beyond the 3×3 (<see cref="Chunks.SceneryRing"/>).
    /// A derived flag can lag a plain one written since the network was last brought up to date, which trek does every tick.
    /// </summary>
    public bool IsSetAsStored(RecordId id) => TryHandle(id, out var handle) && handle != False && (handle == True || Peek(handle));

    /// <summary>
    /// Whether a gate holds: whether its flag differs from its <see cref="FlagGate.Inverted"/>, an unknown flag reading
    /// as clear (see <see cref="IsSet(RecordId)"/>).
    /// </summary>
    public bool Holds(FlagGate gate) => IsSet(gate.Flag) != gate.Inverted;

    /// <summary>A flag as it's stored, without bringing the network up to date (<c>get_EventFlag</c>).</summary>
    public bool Peek(int handle) => _values[handle] != 0;

    /// <summary>
    /// Sets or clears a plain flag (<c>setEventFlag</c>). The game refuses to write flags 0 and 1 and
    /// derived flags, so those writes do nothing.
    /// </summary>
    public void Set(int handle, bool value)
    {
        if (handle > True && !IsDerived(handle) && _isFlag[handle])
            Write(handle, value);
    }

    /// <summary>A flag set or cleared by record, throwing if no loaded plugin has it; see <see cref="TrySet"/>.</summary>
    public void Set(RecordId id, bool value) => Set(Handle(id), value);

    /// <summary>
    /// Sets or clears a plain flag, ignoring an unknown one, which a plugin's records may still write (see <see cref="IsSet(RecordId)"/>):
    /// a number the base game skips, or a flag of a plugin that isn't loaded. Returns whether the flag was there; the game's refusal to write
    /// derived flags is <see cref="Set(int, bool)"/>'s, as ever.
    /// </summary>
    public bool TrySet(RecordId id, bool value)
    {
        if (!TryHandle(id, out var handle))
            return false;
        Set(handle, value);
        return true;
    }

    /// <summary>
    /// Sets or clears a plain flag as a map object does, and brings the network up to date at once (see
    /// <see cref="TrySet"/>). The original follows every map object's flag write with a read of derived flag 5626, whose
    /// value it never uses (<c>getEventFlag(0x15FA)</c>: a trigger's flag at <c>0x80010bc4</c>, a used flag at
    /// <c>0x80011760</c>, a container's opened flag at <c>0x800105ec</c>, an explosion's at <c>0x8000ffe4</c>, a secret
    /// door's at <c>0x800117c0</c>, a talker's at <c>0x800109fc</c>), and reading a derived flag while anything has changed
    /// processes the network (<c>0x800cb3ac</c>). So what the write turns on is there before the next tick, and a journal
    /// entry's notice with it.
    /// </summary>
    public bool TrySetAndProcess(RecordId id, bool value)
    {
        var known = TrySet(id, value);
        Process();
        return known;
    }

    /// <summary>
    /// <see cref="TrySetAndProcess(RecordId, bool)"/> for an object's slot that may be empty: the original writes the slot,
    /// which <c>setEventFlag</c> refuses when it's 0, and reads 5626 either way (a trigger's or harvest's Used flag through
    /// <c>MapObjects.WriteUsed</c>, <c>0x80011760</c>, a container's opened flag at <c>0x800105ec</c>, an exploded flag at
    /// <c>0x8000ffe4</c>, a talker's B at <c>0x800109fc</c>), so the network comes up to date whether or not there's a flag.
    /// </summary>
    public bool TrySetAndProcess(RecordId? id, bool value)
    {
        var known = id is { } flag && TrySet(flag, value);
        Process();
        return known;
    }

    /// <summary>
    /// Marks the network out of date, so the next read of a derived flag brings it up to date: time has passed, the weather or the terrain
    /// has changed, or the party has. 1.0 writes these as numbers into runs of flags (<c>FlagNetwork.SetBits</c>, <c>0x8001fbd0</c>), which
    /// marks it even when nothing changes, so it's out of date after every frame of trek.
    /// </summary>
    public void MarkOutOfDate() => Dirty = true;

    /// <summary>
    /// Has flags be what a composed shot supposes of them (docs/systems/cinematics.md#composed-shots), over a game of its own that nothing else plays: a plain one is written, and a derived one is that whatever it's
    /// computed from, as long as this network lasts. One no plugin has is passed over.
    /// </summary>
    internal void Suppose(IReadOnlyDictionary<RecordId, bool> flags)
    {
        foreach (var (id, value) in flags)
        {
            if (!TryHandle(id, out var handle))
                continue;
            if (IsDerived(handle))
                (_supposed ??= [])[handle] = value;
            else
                Set(handle, value);
        }
        Dirty = true;
        Process();
    }

    private Dictionary<int, bool>? _supposed;

    /// <summary>
    /// Every flag as a new game starts: plain flags at their initial values and derived flags
    /// evaluated from them (<c>load_gamestateFunnel</c>).
    /// </summary>
    public void NewGame()
    {
        var ledger = Ledger;
        Ledger = null;
        for (var h = 0; h < _values.Length; h++)
            _values[h] = (byte)(_initial[h] ? 1 : 0);
        Array.Clear(_journalSeen);
        NewestJournalEntry = null;
        _journalOrder.Clear();
        Dirty = true;
        Process();
        Ledger = ledger;
    }

    /// <summary>
    /// Sets every plain flag and brings the derived flags up to date, as loading a save does
    /// (<c>LoadGameState</c>). Journal flags that turn on add their entries, but none is left the newest,
    /// as the original's journal highlights nothing just after loading.
    /// </summary>
    /// <param name="journal">
    /// The journal's order as saved. Entries that turn on and aren't in it, as from a save made before the port kept
    /// the order or from a checkpoint, come first, in their flags' order, the table's.
    /// </param>
    public void Restore(Func<int, bool> plain, IReadOnlyList<RecordId>? journal = null)
    {
        var ledger = Ledger;
        Ledger = null;
        for (var h = 0; h < _values.Length; h++)
        {
            if (!IsDerived(h) && _isFlag[h])
                _values[h] = (byte)(plain(h) ? 1 : 0);
        }
        Dirty = true;
        Process();
        Ledger = ledger;
        var on = _journal.Where(j => _values[j.Handle] != 0).Select(j => j.Entry).Distinct().ToList();
        var saved = (journal ?? []).Where(_entries.Contains).Distinct().ToList();
        _journalOrder.Clear();
        _journalOrder.AddRange(on.Where(e => !saved.Contains(e)));
        _journalOrder.AddRange(saved);
        NewestJournalEntry = null;
    }

    /// <summary>
    /// Brings the derived flags up to date (<c>ProcessGameStates</c>): evaluates every derived flag in
    /// order, each seeing the ones before it as already updated, and starts again from the first
    /// while anything changed. At the end of each pass the journal's flags are looked at (<see cref="SeeJournal"/>).
    /// </summary>
    public void Process()
    {
        if (Dirty)
        {
            for (var i = 0; i < _numbers.Length; i++)
                _numbers[i] = Numbers?.Invoke(_checks[i]) ?? 0;
        }
        while (Dirty)
        {
            Dirty = false;
            foreach (var handle in _derived)
                Write(handle, _supposed?.TryGetValue(handle, out var supposed) == true ? supposed : Evaluate(_formulas[handle]!.Value));
            SeeJournal();
        }
    }

    /// <summary>
    /// Adds the entries whose flags have turned on since the network last came up to date, in the entries' order: each raises
    /// the new-entry flag and becomes the newest. The original's derived flags 5556 on, one an entry and the last it evaluates,
    /// are <c>count(entry's flag) &gt; 0</c>, and a write that turns one on does this (<c>GameStateFunnel.Write</c>,
    /// <c>0x800cb33c</c>, which only <c>ProcessGameStates</c> calls for a derived flag), so the notice waits for the network as
    /// theirs did. Nothing else reads them, and the port keeps them as these bits.
    /// </summary>
    private void SeeJournal()
    {
        for (var i = 0; i < _journal.Length; i++)
        {
            var on = _values[_journal[i].Handle] != 0;
            if (on == _journalSeen[i])
                continue;
            _journalSeen[i] = on;
            if (!on)
                continue;
            var entry = _journal[i].Entry;
            if (_values[_newJournalEntry] == 0)
                Ledger?.Mark(_newJournalEntry);
            _values[_newJournalEntry] = 1;
            NewestJournalEntry = entry;
            if (!_journalOrder.Contains(entry))
                _journalOrder.Add(entry);
        }
    }

    /// <summary><c>set_journalentry_flag</c>: a change marks the network out of date.</summary>
    private void Write(int handle, bool value)
    {
        var bit = (byte)(value ? 1 : 0);
        if (_values[handle] == bit)
            return;
        _values[handle] = bit;
        if (bit != 0)
            Ledger?.Mark(handle);
        Dirty = true;
    }

    private bool Evaluate(Formula formula)
    {
        if (formula.Kind == FlagFormulaKind.Check)
        {
            // One with no check a formula can read is 0.
            var number = formula.Check < 0 ? 0 : _numbers[formula.Check];
            return formula.Op switch
            {
                FlagOperation.Equal => number == formula.Operand,
                FlagOperation.Greater => number > formula.Operand,
                FlagOperation.Less => number < formula.Operand,
                FlagOperation.NotEqual => number != formula.Operand,
                _ => false,
            };
        }

        // The inputs as bits, the first the lowest, or how many are set (gameStateBitmask).
        var bits = 0;
        var count = 0;
        for (var i = 0; i < formula.Inputs.Length; i++)
        {
            if (_values[formula.Inputs[i]] != 0)
            {
                bits |= 1 << i;
                count++;
            }
        }
        var all = (1 << formula.Inputs.Length) - 1;
        var value = formula.Kind == FlagFormulaKind.Count ? count : bits;

        // A kind with the other kind's operation is an error the original reports and reads as clear.
        return (formula.Kind, formula.Op) switch
        {
            (FlagFormulaKind.Logic, FlagOperation.And) => (bits & all) == all,
            (FlagFormulaKind.Logic, FlagOperation.Or) => (bits & all) != 0,
            (FlagFormulaKind.Logic, FlagOperation.Xor) => BitOperations.PopCount((uint)(bits & all)) == 1,
            (FlagFormulaKind.Logic, FlagOperation.Not) => (bits & all) == 0,
            (FlagFormulaKind.Logic, FlagOperation.Mask) => (bits & all) == formula.Operand,
            (not FlagFormulaKind.Logic, FlagOperation.Equal) => value == formula.Operand,
            (not FlagFormulaKind.Logic, FlagOperation.Greater) => value > formula.Operand,
            (not FlagFormulaKind.Logic, FlagOperation.Less) => value < formula.Operand,
            (not FlagFormulaKind.Logic, FlagOperation.NotEqual) => value != formula.Operand,
            _ => false,
        };
    }

    private Formula Compile(RecordId id, FlagFormula formula)
    {
        // The original counts inputs in 16 bits and compares with a u16.
        if (formula.Inputs.Count > 16 || formula.Operand is < 0 or > ushort.MaxValue)
            throw new InvalidDataException($"Flag {id} has {formula.Inputs.Count} inputs and operand {formula.Operand}; the most is 16 and 65535.");
        // One a formula can't read, such as a check that rolls, reads as 0; validation reports it.
        var reads = -1;
        if (formula.Check is ScriptOp.Check check && (check.Use & OpUse.Formula) != 0 && (reads = _checks.IndexOf(check)) < 0)
        {
            reads = _checks.Count;
            _checks.Add(check);
        }
        return new Formula(formula.Kind, formula.Operation, formula.Operand, [.. formula.Inputs.Select(Handle)], reads);
    }
}
