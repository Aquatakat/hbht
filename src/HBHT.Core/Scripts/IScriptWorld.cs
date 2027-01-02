using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Scripts;

/// <summary>
/// The game state scripts read and change, apart from flags, which the runner reaches through the
/// flag network. The party (<see cref="Characters.Party"/>) answers the skill and stat questions, and
/// its inventory will answer the item ones with 2.3.
/// </summary>
/// <remarks>
/// Where the debug build crashes on a failed call (taking an item the party doesn't have, adding a
/// member to a full party, giving experience to someone not in it), retail does nothing, and so
/// does the runner.
/// </remarks>
public interface IScriptWorld
{
    bool InParty(RecordId entity);

    /// <summary>Carried or equipped.</summary>
    bool HasItem(RecordId item);

    /// <summary>How many the party has, carried or equipped, which Lua can read (<c>party.itemCount</c>); without a count, 1 if it has any.</summary>
    int ItemCount(RecordId item) => HasItem(item) ? 1 : 0;

    /// <summary>
    /// The party's check of a skill, 0 to 21, rolled from <paramref name="random"/>
    /// (<c>Party::SkillCheck</c>; see <see cref="Characters.Party.SkillCheck"/>): its <c>script</c> check, the original's or a mod's.
    /// </summary>
    int SkillCheck(RecordId skill, IRandom random);

    /// <summary>
    /// Whether the map object that started a script remembers the party's check of a skill (<see cref="HBHT.Plugins.Records.SkillCheck.Forgotten"/>): all
    /// but 1.0's Troubadour.
    /// </summary>
    bool RemembersSkillCheck(RecordId skill) => true;

    /// <summary>The best modified value of a stat in the party, a mod's as the original's.</summary>
    int BestStat(RecordId stat);

    int WorstStat(RecordId stat);

    /// <summary>A party member's value of a stat, or 0 if <paramref name="member"/> isn't one.</summary>
    int MemberStat(RecordId? member, RecordId stat);

    /// <summary>The highest modified level of a skill among the living members (<c>Flags.SyncPartySkill</c>, <c>0x8001fac8</c>).</summary>
    int BestSkill(RecordId skill);

    /// <summary>One of the calendar's or the weather's numbers.</summary>
    int WorldNumber(WorldValue value);

    /// <summary>Whether the chunk the player is in is of this terrain.</summary>
    bool OnTerrain(RecordId terrain);

    /// <summary>
    /// The sheet of a party member, or with none the leader's, which the <c>character.*</c> ops raise and Lua reads; null for someone not in
    /// the party, and where no sheets are kept.
    /// </summary>
    Characters.Character? Member(RecordId? entity) => null;

    /// <summary>The record of a spell some plugin has, which a character can be taught; null where none is known.</summary>
    SpellRecord? Spell(RecordId spell) => null;

    int PartySize { get; }

    /// <summary>Those in the party, the leader first, whose places a script names them by (<see cref="ScriptCast"/>). Whom a new game starts with, where there's no one.</summary>
    IReadOnlyList<RecordId> Members => [];

    /// <summary>What someone is called: a party member by their own name, which the leader's can be changed to, and anyone else by their record's; null for no one any plugin has.</summary>
    string? NameOf(RecordId entity) => null;

    /// <summary>
    /// The first party member's name as it stands, which a page shows where its text says
    /// <see cref="ScriptRunner.PlayerToken"/>; null with no one in the party.
    /// </summary>
    string? PlayerName { get; }

    uint Gold { get; set; }

    void AddItem(RecordId item);

    /// <summary>Takes one, from the inventory or equipment. False if the party has none.</summary>
    bool TakeItem(RecordId item);

    /// <summary>False if the party is full.</summary>
    bool AddMember(RecordId entity);

    /// <summary>Removes a living member without killing them.</summary>
    void RemoveMember(RecordId entity);

    /// <summary>False if <paramref name="member"/> isn't in the party.</summary>
    bool AddExp(RecordId member, int amount);

    /// <summary>
    /// Heals the party by a share of its most, and <paramref name="hours"/> pass for its effects (<c>Party::CampHeal</c>). They pass on the
    /// clock when the script ends.
    /// </summary>
    void CampHeal(float heal, int hours);

    /// <summary>Asks for the loaded chunks' map objects to be gated again by the flags (<see cref="ScriptOp.WorldRegate"/>); nothing where no world is loaded.</summary>
    void Regate()
    {
    }

    /// <summary>Does what an op asks of how people and the player are: <see cref="ScriptOp.BodySize"/>, <see cref="ScriptOp.PlayerJump"/>, <see cref="ScriptOp.WorldShowPlace"/>. Whether it could.</summary>
    bool Change(ScriptOp op) => false;

    /// <summary>Does what an op of a mod's menus asks (<see cref="ScriptOp.MenuOpen"/>, <see cref="ScriptOp.MenuClose"/>, <see cref="ScriptOp.MenuSet"/>). Whether it could; it can't where there are none.</summary>
    bool Menu(ScriptOp op) => false;

    /// <summary>
    /// What the map object that started a script remembers from an earlier run, such as the
    /// party's skill level the last time a check was made (<see cref="MapObjectMemory"/>).
    /// Recalling a memory keeps it for longer.
    /// </summary>
    bool TryRecall(Memory memory, out int value);

    void Remember(Memory memory, int value);
}
