namespace HBHT.Core.Characters;

/// <summary>
/// A character's attributes and level (<c>CharStats_s</c>), each held four ways, as bytes that wrap
/// as the original's do:
/// <list type="bullet">
/// <item><b>Trained</b> (<c>Base</c>): what the entity started with, raised by training and levels.</item>
/// <item><b>Current</b> (<c>health</c>): trained, less damage and plus healing. Saved with the trained value.</item>
/// <item><b>Base</b> (<c>magicMod</c>): trained, plus what spells and potions raise the base by. What the
/// sheet shows as the base, and what maximum hit points count.</item>
/// <item><b>Modified</b> (<c>Modded</c>): everything: trained, damage, spells and gear. What rules read.</item>
/// </list>
/// </summary>
/// <remarks>
/// The original writes the party's best stats into flags as these change (<c>Flags.SyncPartyStat</c>), but its lookup never finds them.
/// The port's derived flags read the party itself (ADR 0046), so nothing is written here.
/// </remarks>
public sealed class CharacterStats
{
    private readonly CharacterRules _rules;
    private readonly byte[] _trained;
    private readonly byte[] _current;
    private readonly byte[] _base;
    private readonly byte[] _modified;

    /// <summary>All four start at <paramref name="values"/> (<c>CharStats::Init</c>).</summary>
    /// <param name="values">
    /// By the rules' order (<see cref="CharacterRules.StatIds"/>), as bytes: the original's seven, Intelligence to Level, then a mod's. Those past
    /// the end start at their record's <see cref="StatRecord.Starts"/>, so the original's alone, as a checkpoint's RAM holds them, will do.
    /// </param>
    public CharacterStats(CharacterRules rules, IReadOnlyList<int> values)
    {
        var count = rules.Stats.Count;
        if (values.Count < Stat.BaseCount || values.Count > count)
            throw new ArgumentException($"There are {count} stats, the original's {Stat.BaseCount} first.", nameof(values));
        _rules = rules;
        _trained = new byte[count];
        _current = new byte[count];
        _base = new byte[count];
        _modified = new byte[count];
        for (var i = 0; i < count; i++)
            _trained[i] = _current[i] = _base[i] = _modified[i] = (byte)(i < values.Count ? values[i] : rules.Stats[i].Starts ?? 0);
    }

    /// <summary>
    /// The four values as the original holds them, such as from a save or the checkpoints' RAM:
    /// trained, current, base and modified (<c>CharStats::Load</c> sets the last two from the first two). Each list is by the rules' order, and
    /// those past its end start at their record's start, as in <see cref="CharacterStats(CharacterRules, IReadOnlyList{int})"/>.
    /// </summary>
    public CharacterStats(CharacterRules rules, IReadOnlyList<int> trained, IReadOnlyList<int> current, IReadOnlyList<int> @base,
        IReadOnlyList<int> modified)
        : this(rules, trained)
    {
        for (var i = 0; i < Math.Min(current.Count, _current.Length); i++)
            _current[i] = (byte)current[i];
        for (var i = 0; i < Math.Min(@base.Count, _base.Length); i++)
            _base[i] = (byte)@base[i];
        for (var i = 0; i < Math.Min(modified.Count, _modified.Length); i++)
            _modified[i] = (byte)modified[i];
    }

    private CharacterStats(CharacterStats other)
    {
        _rules = other._rules;
        _trained = [.. other._trained];
        _current = [.. other._current];
        _base = [.. other._base];
        _modified = [.. other._modified];
    }

    /// <summary>The same values, which change apart from these.</summary>
    public CharacterStats Copy() => new(this);

    // A stat no plugin has is −1: it reads as 0, and nothing changes it.
    private int At(Stat stat) => _rules.IndexOf(stat);

    /// <summary>The trained value, unread by the cap (<c>Base</c>). Training and saves use it.</summary>
    public int Trained(Stat stat) => At(stat) is var i and >= 0 ? _trained[i] : 0;

    /// <summary>The trained value less damage (<c>health</c>), unread by the cap.</summary>
    public int Current(Stat stat) => At(stat) is var i and >= 0 ? (sbyte)_current[i] : 0;

    /// <summary>The base value, capped (<c>CharStats::getBase</c>): what the sheet shows and maximum hit points count.</summary>
    public int Base(Stat stat) => At(stat) is var i and >= 0 ? Cap(_base[i], _rules.Stats[i].BaseCap) : 0;

    /// <summary>The trained value, capped (<c>CharStats::GetBase2</c>).</summary>
    public int TrainedCapped(Stat stat) => At(stat) is var i and >= 0 ? Cap(_trained[i], _rules.Stats[i].BaseCap) : 0;

    /// <summary>The modified value, capped and at least 0 (<c>CharStats::getModded</c>). What rules read.</summary>
    public int Modified(Stat stat) => At(stat) is var i and >= 0 ? Cap((sbyte)_modified[i], _rules.Stats[i].Cap) : 0;

    /// <summary>The modified value, unread by the cap. It can be negative.</summary>
    public int RawModified(Stat stat) => At(stat) is var i and >= 0 ? (sbyte)_modified[i] : 0;

    /// <summary>The base value, unread by the cap.</summary>
    public int RawBase(Stat stat) => At(stat) is var i and >= 0 ? _base[i] : 0;

    /// <summary>Whether training can't raise it further (<c>CharStats::isStatCapped</c>). One no plugin has is.</summary>
    public bool IsCapped(Stat stat) => At(stat) is not (var i and >= 0) || _rules.Stats[i].BaseCap <= _trained[i];

    /// <summary>Whether damage has taken it below its trained value (<c>CharStats::someStatCheck</c>).</summary>
    public bool IsHurt(Stat stat) => At(stat) is var i and >= 0 && (sbyte)_current[i] < _trained[i];

    /// <summary>
    /// What training it one point costs in experience: (trained + 1)² × its cost
    /// (<c>CharStats::GetTraningPrice</c>). Null for a stat that isn't trained, such as the level, or that no plugin has.
    /// </summary>
    public int? TrainingCost(Stat stat) =>
        At(stat) is var i and >= 0 && _rules.Stats[i].TrainingCost is { } cost ? CharacterRules.TrainingCost(_trained[i], cost) : null;

    /// <summary>
    /// Raises the trained value, and the others with it, by <paramref name="amount"/>, up to the base
    /// cap (<c>CharStats::AddBase</c>). The cap test is unsigned, so an amount that would take it
    /// below 0 raises it to the cap instead.
    /// </summary>
    public void Train(Stat stat, int amount)
    {
        if (At(stat) is not (var i and >= 0))
            return;
        var cap = _rules.Stats[i].BaseCap;
        if ((uint)cap < (uint)(_trained[i] + amount))
            amount = cap - _trained[i];
        _trained[i] = (byte)(_trained[i] + amount);
        _base[i] = (byte)(_base[i] + amount);
        ChangeCurrent(stat, amount);
    }

    /// <summary>Damage or healing: changes the current and modified values (<c>CharStats::addModdedHealth</c>).</summary>
    public void ChangeCurrent(Stat stat, int amount)
    {
        if (At(stat) is not (var i and >= 0))
            return;
        _current[i] = (byte)(_current[i] + amount);
        _modified[i] = (byte)(_modified[i] + amount);
    }

    /// <summary>A spell or potion changing the base: changes the base and modified values (<c>CharStats::AddModdedMagic</c>).</summary>
    public void ChangeBase(Stat stat, int amount)
    {
        if (At(stat) is not (var i and >= 0))
            return;
        _base[i] = (byte)(_base[i] + amount);
        _modified[i] = (byte)(_modified[i] + amount);
    }

    /// <summary>Gear changing it: changes the modified value alone (<c>CharStats::AddModded</c>).</summary>
    public void ChangeModified(Stat stat, int amount)
    {
        if (At(stat) is var i and >= 0)
            _modified[i] = (byte)(_modified[i] + amount);
    }

    // CharStats::capStatMax: below 0 reads as 0, and above the cap as the cap.
    private static int Cap(int value, int cap) => value < 0 ? 0 : Math.Min(value, cap);
}
