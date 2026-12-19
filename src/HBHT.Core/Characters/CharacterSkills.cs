namespace HBHT.Core.Characters;

/// <summary>
/// A character's skills, weapon skills and shield skill (<c>CharSkills</c>), each held as a base
/// level and a modified one, as signed bytes. A base of −1 is a skill the character can never
/// learn; gear and spells change the modified level.
/// </summary>
/// <remarks>
/// The original writes the party's best skills into flags as these change (<c>Flags.SyncPartySkill</c>), but its lookup never finds them.
/// The port's derived flags read the party itself (ADR 0046), so nothing is written here.
/// </remarks>
public sealed class CharacterSkills
{
    /// <summary>A base level that can never be raised.</summary>
    public const int CantLearn = -1;

    private readonly CharacterRules _rules;
    private readonly sbyte[] _base;
    private readonly sbyte[] _modified;

    /// <summary>
    /// Starts at <paramref name="levels"/>, with the modified levels at least 0 (<c>CharSkills::Init</c>).
    /// </summary>
    /// <param name="levels">
    /// By the rules' order (<see cref="CharacterRules.SkillIds"/>), null for one that can't be learnt: the original's 24, then a mod's. Those past the
    /// end start at their record's <see cref="SkillRecord.Starts"/>, so the original's alone, as a checkpoint's RAM holds them, will do.
    /// </param>
    public CharacterSkills(CharacterRules rules, IReadOnlyList<int?> levels)
    {
        var count = rules.Skills.Count;
        if (levels.Count < SkillId.BaseCount || levels.Count > count)
            throw new ArgumentException($"There are {count} skills, weapon skills and the shield, the original's {SkillId.BaseCount} first.", nameof(levels));
        _rules = rules;
        _base = new sbyte[count];
        _modified = new sbyte[count];
        for (var i = 0; i < count; i++)
        {
            _base[i] = (sbyte)((i < levels.Count ? levels[i] : rules.Skills[i].Starts) ?? CantLearn);
            _modified[i] = Math.Max(_base[i], (sbyte)0);
        }
    }

    /// <summary>The levels as the original holds them, such as from the checkpoints' RAM.</summary>
    public CharacterSkills(CharacterRules rules, IReadOnlyList<int> @base, IReadOnlyList<int> modified)
        : this(rules, [.. @base.Select(b => (int?)b)])
    {
        for (var i = 0; i < Math.Min(modified.Count, _modified.Length); i++)
            _modified[i] = (sbyte)modified[i];
    }

    private CharacterSkills(CharacterSkills other)
    {
        _rules = other._rules;
        _base = [.. other._base];
        _modified = [.. other._modified];
    }

    /// <summary>The same levels, which change apart from these.</summary>
    public CharacterSkills Copy() => new(this);

    // A skill no plugin has is −1: it can't be learnt, reads as 0, and nothing changes it.
    private int At(SkillId skill) => _rules.IndexOf(skill);

    /// <summary>The base level, unread by the cap. −1 can't be learnt.</summary>
    public int RawBase(SkillId skill) => At(skill) is var i and >= 0 ? _base[i] : CantLearn;

    /// <summary>The modified level, unread by the cap. It can be negative.</summary>
    public int RawModified(SkillId skill) => At(skill) is var i and >= 0 ? _modified[i] : 0;

    /// <summary>
    /// The base level, down to the base cap, or −1 if it can't be learnt
    /// (<c>CharSkills::capSkillBaseMax</c>). What the skill screen shows and trainers teach up to.
    /// </summary>
    public int Base(SkillId skill) => At(skill) is var i and >= 0 ? Math.Min(_base[i], _rules.Skills[i].BaseCap) : CantLearn;

    /// <summary>The modified level, capped and at least 0 (<c>CharSkills::getModdedSkill</c>). What rules read.</summary>
    public int Modified(SkillId skill) => At(skill) is var i and >= 0 ? Math.Clamp((int)_modified[i], 0, _rules.Skills[i].Cap) : 0;

    public bool CanLearn(SkillId skill) => At(skill) is var i and >= 0 && _base[i] != CantLearn;

    /// <summary>The skills, weapon skills and shield it's above level 0 in, in the menus' order (<see cref="CharacterRules.SkillsShown"/>).</summary>
    public IEnumerable<SkillId> Learnt => _rules.SkillsShown.Where(s => Base(s) > 0);

    /// <summary>Whether training can't raise it further (<c>CharSkills::isSkillCapped</c>). One no plugin has is.</summary>
    public bool IsCapped(SkillId skill) => At(skill) is not (var i and >= 0) || _rules.Skills[i].BaseCap <= _base[i];

    /// <summary>
    /// What training it one level costs in full experience: (base + 1)² × its cost
    /// (<c>CharSkills::GetSkillXpMod</c>, <c>GetWeaponXpMod</c>, <c>GetShieldXpPrice</c>).
    /// </summary>
    public int TrainingCost(SkillId skill) =>
        At(skill) is var i and >= 0 ? CharacterRules.TrainingCost(_base[i], _rules.Skills[i].TrainingCost) : 0;

    /// <summary>
    /// Raises the base level by <paramref name="amount"/>, up to the base cap, and the modified level
    /// by what the base's capped reading gained (<c>AddToSkill</c>). One that can't be learnt stays so.
    /// </summary>
    public void Train(SkillId skill, int amount)
    {
        if (At(skill) is not (var i and >= 0))
            return;
        var cap = _rules.Skills[i].BaseCap;
        var before = (sbyte)Math.Min((int)_base[i], cap);
        if (before == CantLearn)
            return;
        if (_base[i] + (sbyte)amount > cap)
            amount = (sbyte)(cap - _base[i]);
        _base[i] = (sbyte)(_base[i] + (sbyte)amount);
        var after = (sbyte)Math.Min((int)_base[i], cap);
        Modify(skill, (sbyte)(after - before));
    }

    /// <summary>
    /// Gear, a potion or a spell changing the modified level; nothing for one that can't be learnt
    /// (<c>AddToModdedSkill</c>).
    /// </summary>
    public void Modify(SkillId skill, int amount)
    {
        if (At(skill) is var i and >= 0 && _base[i] >= 0)
            _modified[i] = (sbyte)(_modified[i] + (sbyte)amount);
    }
}
