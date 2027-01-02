using HBHT.Core.Flags;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Scripts;

/// <summary>
/// The condition ops, and the effect ops that change the game's state, against the flags and the world: what a script's
/// nodes run (<see cref="ScriptRunner"/>, <c>DialogEvalCallback</c> and <c>DialogCallbackC</c>) and the plugins' triggers run
/// the same way (<see cref="Events.Triggers"/>). What differs between them is given: whether skill checks are kept, the map
/// object that remembers them, and where the sounds go.
/// </summary>
public sealed class ScriptOps
{
    private readonly FlagNetwork _flags;
    private readonly IScriptWorld _world;
    private readonly IRandom _random;
    private readonly int? _randomSkillChecks;
    private readonly IScriptHost? _host;
    private readonly IDictionary<RecordId, int>? _keptChecks;
    private readonly RecordId? _mapObject;

    /// <param name="random">The stream skill checks roll from.</param>
    /// <param name="randomSkillChecks">While this flag is set, skill checks roll 0–21 (<see cref="StateFlagsRecord.RandomSkillChecks"/>).</param>
    /// <param name="host">Where the gold and experience sounds go, or nowhere.</param>
    /// <param name="keptChecks">
    /// The skill checks kept so far, by skill: a script keeps its first check of each for the rest of it. Without it, as for a
    /// trigger, every check rolls.
    /// </param>
    /// <param name="mapObject">The map object that remembers skill checks, which started the script. A trigger has none.</param>
    public ScriptOps(FlagNetwork flags, IScriptWorld world, IRandom random, RecordId? randomSkillChecks = null, IScriptHost? host = null,
        IDictionary<RecordId, int>? keptChecks = null, RecordId? mapObject = null)
    {
        _flags = flags;
        _world = world;
        _random = random;
        _randomSkillChecks = randomSkillChecks is { } flag ? flags.Handle(flag) : null;
        _host = host;
        _keptChecks = keptChecks;
        _mapObject = mapObject;
    }

    /// <summary>The effect ops this runs: those that change the game's state, with no actor, camera or ending in them.</summary>
    public static bool ChangesState(ScriptOp op) => op is ScriptOp.FlagSet or ScriptOp.FlagClear or ScriptOp.PartyAddGold
        or ScriptOp.PartyTakeGold or ScriptOp.PartyAddItem or ScriptOp.PartyTakeItem or ScriptOp.PartyAddMember
        or ScriptOp.PartyRemoveMember or ScriptOp.PartyAddExperience or ScriptOp.CharacterRaise
        or ScriptOp.WorldRegate or ScriptOp.MenuOpen or ScriptOp.MenuClose or ScriptOp.MenuSet
        or ScriptOp.BodySize or ScriptOp.PlayerJump or ScriptOp.WorldShowPlace;

    /// <summary>Whether a raise is of the Level, which a member's experience sets, so that only a joining enemy's can be (<see cref="ScriptOp.CharacterRaiseStat"/>).</summary>
    internal static bool RaisesLevel(ScriptOp.CharacterRaise op) => op is ScriptOp.CharacterRaiseStat raise && raise.Stat == Characters.Stat.Level.Record;

    /// <summary>
    /// A condition op's value (<c>DialogEvalCallback</c>); 0 for an op this build doesn't know. The party's gold is whole, the port's
    /// fix: 1.0 reads its low 16 bits (<c>0x8004f77c</c>), so a party with 65,536 gold has none.
    /// </summary>
    public int Condition(ScriptOp.Check check)
    {
        var result = check switch
        {
            ScriptOp.CheckMember member => _world.InParty(member.Entity) ? 1 : 0,
            ScriptOp.CheckFlag flag => _flags.IsSet(flag.Flag) ? 1 : 0,
            ScriptOp.CheckSkill skill => SkillCheck(skill.Skill),
            ScriptOp.CheckItem item => _world.HasItem(item.Item) ? 1 : 0,
            ScriptOp.CheckWorstStat worst => _world.WorstStat(worst.Stat),
            ScriptOp.CheckStat of => _world.MemberStat(of.Member, of.Stat),
            ScriptOp.CheckPartySize => _world.PartySize,
            ScriptOp.CheckGold => (int)Math.Min(_world.Gold, int.MaxValue),
            _ => Number(check, _world),
        };
        return check is ScriptOp.CheckGold ? result : result & 0xFFFF;
    }

    /// <summary>
    /// The value of a condition op that only reads the party, the calendar or the weather, which a derived flag's formula can compare too
    /// (<see cref="OpUse.Formula"/>, ADR 0046); 0 for any other.
    /// </summary>
    public static int Number(ScriptOp.Check check, IScriptWorld world) => check switch
    {
        ScriptOp.CheckBestStat best => world.BestStat(best.Stat),
        ScriptOp.CheckBestSkill best => world.BestSkill(best.Skill),
        ScriptOp.CheckWorld number => world.WorldNumber(number.Value),
        ScriptOp.CheckTerrain on => world.OnTerrain(on.Terrain) ? 1 : 0,
        _ => 0,
    };

    /// <summary>
    /// The party's check of a skill (<c>dialougSkillCheck</c>). The first check is kept, where checks are, and the map object
    /// remembers it, unless the skill's check is forgotten (<see cref="IScriptWorld.RemembersSkillCheck"/>: 1.0's Troubadour). While the random flag is set, the result is a roll instead, which isn't kept.
    /// </summary>
    public int SkillCheck(RecordId skill)
    {
        if (_keptChecks is null || !_keptChecks.TryGetValue(skill, out var level))
        {
            level = _world.SkillCheck(skill, _random) & 0xFF;
            if (_mapObject is { } source && _world.RemembersSkillCheck(skill))
            {
                var memory = new Memory(source, MemoryKind.SkillCheck, skill);
                if (_world.TryRecall(memory, out var recalled))
                    level = recalled;
                else
                    _world.Remember(memory, level);
            }
            if (_keptChecks is not null)
                _keptChecks[skill] = level;
        }
        return _randomSkillChecks is { } flag && _flags.Get(flag) ? _random.Range(0, 21) : level;
    }

    /// <summary>
    /// Runs an effect op that changes the game's state (<see cref="ChangesState"/>, <c>DialogCallbackC</c>), with its sound.
    /// False where it does nothing: an op this doesn't run, taking more gold than the party has or an item it lacks, adding a
    /// member to a full party, experience or a raise for someone not in it.
    /// </summary>
    public bool Effect(ScriptOp op)
    {
        switch (op)
        {
            case ScriptOp.FlagSet set:
                return _flags.TrySet(set.Flag, true);
            case ScriptOp.FlagClear clear:
                return _flags.TrySet(clear.Flag, false);
            case ScriptOp.PartyAddGold add:
                _world.Gold += (uint)add.Amount;
                _host?.Cue(new SoundCue(ScriptSound.GoldGained));
                return true;
            case ScriptOp.PartyTakeGold take:
                if (_world.Gold < (uint)take.Amount)
                    return false;
                _world.Gold -= (uint)take.Amount;
                _host?.Cue(new SoundCue(ScriptSound.GoldPaid));
                return true;
            case ScriptOp.PartyAddItem item:
                _world.AddItem(item.Item);
                return true;
            case ScriptOp.PartyTakeItem taken:
                return _world.TakeItem(taken.Item);
            case ScriptOp.PartyAddMember joining:
                return _world.AddMember(joining.Entity);
            case ScriptOp.PartyRemoveMember leaving:
                _world.RemoveMember(leaving.Entity);
                return true;
            case ScriptOp.PartyAddExperience { Member: { } member } exp when _world.AddExp(member, exp.Amount):
                _host?.Cue(new SoundCue(ScriptSound.Experience));
                return true;
            case ScriptOp.CharacterRaise raise:
                return !RaisesLevel(raise) && _world.Member(raise.Entity) is { } raised && raised.Raise(raise, _world.Spell) is null;
            case ScriptOp.WorldRegate:
                _world.Regate();
                return true;
            case ScriptOp.MenuOpen or ScriptOp.MenuClose or ScriptOp.MenuSet:
                return _world.Menu(op);
            case ScriptOp.BodySize or ScriptOp.PlayerJump or ScriptOp.WorldShowPlace:
                return _world.Change(op);
            default:
                return false;
        }
    }
}
