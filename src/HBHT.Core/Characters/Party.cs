using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Characters;

/// <summary>
/// The party (<c>Party</c>): up to four characters in slots, its leader first, and its gold. It answers
/// the questions scripts ask of it: skill checks, the best and worst of a stat, a member's stat.
/// </summary>
/// <remarks>
/// It also holds the sheets kept for members who left (<see cref="Kept"/>). The game state adds and
/// removes members for scripts, with their flags. Its items are in <c>Party.Items.cs</c>.
/// </remarks>
public sealed partial class Party
{
    public const int MaxSize = 4;

    private readonly Character?[] _slots = new Character?[MaxSize];
    private readonly Dictionary<RecordId, SaveCharacter> _kept = [];

    /// <summary>The four slots. Members are packed to the front as others leave.</summary>
    public IReadOnlyList<Character?> Slots => _slots;

    public IEnumerable<Character> Members => _slots.OfType<Character>();

    /// <summary>
    /// Who leads the party, and so who the player is (ADR 0049): whoever is in its first slot, which is whom a new game starts with
    /// (<see cref="NewGameRecord.Leader"/>, Alaron) unless a script has them leave. Null for an empty party.
    /// </summary>
    public Character? Leader => _slots[0];

    /// <summary>The longest name a player gives (<c>IMNameLength</c>).</summary>
    public const int LongestName = 10;

    /// <summary>
    /// The player names the leader, for a new game or from the options. False, and the name stays, for one that's blank or longer than
    /// <see cref="LongestName"/>.
    /// </summary>
    public bool NameLeader(string name)
    {
        if (Leader is not { } leader || string.IsNullOrWhiteSpace(name) || name.Length > LongestName)
            return false;
        leader.Name = name;
        return true;
    }

    public int Count => _slots.Count(m => m is not null);

    public uint Gold { get; set; }

    /// <summary>
    /// Puts a character in the first free slot (<c>Party::AddMember</c>), and the weapons they bring but
    /// don't wield in the inventory (<see cref="Character.Spares"/>). False if the party is full.
    /// </summary>
    public bool Add(Character member)
    {
        var slot = Array.IndexOf(_slots, null);
        if (Count == MaxSize || slot < 0)
            return false;
        _slots[slot] = member;
        foreach (var spare in member.Spares)
            Inventory.Add(spare);
        member.Spares.Clear();
        return true;
    }

    /// <summary>Takes a member out and packs the rest to the front (<c>Party::RemoveAliveMember</c>).</summary>
    public bool Remove(RecordId entity)
    {
        var slot = Array.FindIndex(_slots, m => m?.Entity == entity);
        if (slot < 0)
            return false;
        _slots[slot] = null;
        var packed = _slots.OfType<Character>().ToArray();
        Array.Clear(_slots);
        packed.CopyTo(_slots, 0);
        return true;
    }

    /// <summary>
    /// The sheets kept for members who left, by entity (<c>SaveEntity</c>'s slots 4 to 8): what they
    /// come back with if they rejoin. Only members whose record says so are kept (<see cref="MemberFlags.Kept"/>).
    /// </summary>
    public IReadOnlyDictionary<RecordId, SaveCharacter> Kept => _kept;

    /// <summary>Keeps a sheet for a member who left, in place of any kept before.</summary>
    public void Keep(SaveCharacter sheet) => _kept[sheet.Entity] = sheet;

    /// <summary>Takes the sheet kept for a member who rejoins, if there is one.</summary>
    public SaveCharacter? TakeKept(RecordId entity) => _kept.Remove(entity, out var sheet) ? sheet : null;

    /// <summary>Empties the party: its members, the sheets it keeps, its gold and its inventory. Key items' flags stay as they are.</summary>
    public void Clear()
    {
        Array.Clear(_slots);
        _kept.Clear();
        Gold = 0;
        Inventory.Clear();
    }

    public Character? Get(RecordId entity) => Members.FirstOrDefault(m => m.Entity == entity);

    public bool Contains(RecordId entity) => Get(entity) is not null;

    /// <summary>
    /// The members' modified Level, averaged and truncated (<c>Party::GetAvgLevel</c>). Being the
    /// modified value, damage lowers it.
    /// </summary>
    public int AverageLevel => Count == 0 ? 0 : (int)((uint)Members.Sum(m => m.Stats.Modified(Stat.Level)) / (uint)Count);

    /// <summary>The highest modified value of a stat among the members (<c>Party::BestStat</c>).</summary>
    public int BestStat(Stat stat)
    {
        var best = 0;
        foreach (var member in _slots)
            best = Math.Max(best, member?.Stats.Modified(stat) ?? 0);
        return best;
    }

    /// <summary>The highest modified level of a skill among the living members, 0 with none (<c>Flags.SyncPartySkill</c>, <c>0x8001fac8</c>).</summary>
    public int BestSkill(SkillId skill)
    {
        var best = 0;
        foreach (var member in _slots)
            best = Math.Max(best, member is { IsDead: false } living ? living.Skills.Modified(skill) : 0);
        return best;
    }

    /// <summary>The lowest modified value of a stat among the members (<c>Party::WorstStat</c>).</summary>
    public int WorstStat(Stat stat) => Members.Select(m => m.Stats.Modified(stat)).DefaultIfEmpty().Min();

    /// <summary>A member's modified value of a stat, or 0 if they aren't one (<c>Party::GetMemberStat</c>).</summary>
    public int MemberStat(RecordId entity, Stat stat) => Get(entity)?.Stats.Modified(stat) ?? 0;

    /// <summary>
    /// The member with the highest modified level in a skill, the later on a tie, dead or not, or
    /// null if the party is empty (<c>Party::GetMostSkilledMember</c>). A member at 0 still counts.
    /// </summary>
    public Character? MostSkilled(SkillId skill)
    {
        Character? best = null;
        var level = 0;
        foreach (var member in Members)
        {
            var own = member.Skills.Modified(skill);
            if (own >= level)
                (best, level) = (member, own);
        }
        return best;
    }

    /// <summary>
    /// Camping heals the living members by <paramref name="fraction"/> (<c>Party::CampHeal</c>, <c>camp_healing</c>): hit
    /// points and their worn batteries, and <paramref name="hours"/> of the clock's pass for their effects. Then every
    /// battery in the inventory refills by the same fraction (<c>multi_equip_StamMod</c>); the decomp's loop skips
    /// the last stack, but the machine code's doesn't. Camping heals by half, and the base game's script camp heal fully.
    /// </summary>
    public void CampHeal(float fraction, int hours, IRandom random)
    {
        foreach (var member in Members.Where(m => !m.IsDead))
        {
            member.CampHeal(fraction);
            member.AgeEffects((ulong)hours * Calendar.GameClock.Hour, random: random);
        }
        foreach (var stack in Inventory.Stacks)
            Items.Equipment.Recharge(stack.Instance, fraction);
    }

    /// <summary>
    /// The rules its checks are made by (<see cref="CharacterRules.Checks"/>): the game's, or else its first member's; none for an
    /// empty party with none given, which checks nothing.
    /// </summary>
    public CharacterRules? Rules { get; init; }

    /// <summary>The skill checks (<see cref="Rules"/>'), or null with none.</summary>
    public SkillCheckRules? Checks => (Rules ?? Members.FirstOrDefault()?.Rules)?.Checks;

    /// <summary>
    /// The party's check of a skill for scripts (<c>Party::SkillCheck</c>), 0 to 21: the skill record's <see cref="SkillChecks.Script"/>
    /// (docs/systems/characters.md#skill-checks); 0 for a skill with none, 1.0's Stealth.
    /// </summary>
    public int SkillCheck(SkillId skill, IRandom random) =>
        Checks is { } checks && checks.Of(skill, CheckUse.Script) is { } check ? checks.Check(this, skill, check, random) : 0;

    /// <summary>
    /// The party's search for a secret door (<c>Party::SecretLock</c>): the check of the skill with a <see cref="SkillChecks.SecretDoor"/>,
    /// 1.0's Ranger, where the best of Intelligence × 3 + Ranger × 10, dead or not, rolls d100. Below it, the step for what's left;
    /// otherwise 0.
    /// </summary>
    public int SecretSearch(IRandom random) => Checks?.Check(this, CheckUse.SecretDoor, random) ?? 0;
}
