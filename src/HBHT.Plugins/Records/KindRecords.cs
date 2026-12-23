using System.Collections.Concurrent;

namespace HBHT.Plugins.Records;

/// <summary>
/// A school of magic (<c>aidyn:school/n</c>, docs/systems/magic.md#the-records), by the original's number: 0 Chaos, 1 Elemental, 2 Naming, 3 Necromancy,
/// 4 the unschooled and 5 Star. A spell is of one; a character learns spells of its own school and the unschooled
/// (<c>Entity::CanLearnSpell</c>).
/// </summary>
/// <param name="Name">Its name, as the spell lists show it.</param>
/// <param name="Icon">
/// Its icon beside a spell's in the spell lists and on the Party tab (<c>getSchoolIcon</c>, <c>Spell.SchoolIcons</c> at
/// <c>0x800DEFC0</c>). The unschooled have none.
/// </param>
/// <param name="LearnsEverySchool">A character of this school learns any school's spells: Chaos.</param>
/// <param name="Undispellable">
/// A dispel naming this school takes nothing off: the unschooled. That's the port's rule for what a mod could write, not 1.0's: its dispel
/// (<c>Battle.Dispel</c>, <c>0x80071CD8</c>) never tests the school, and picks it from the dispel spell's own number (0x2A school 1, 0x2B 2, 0x2C 3,
/// 0x2D 5, any other 0), so none of the base's four can name the unschooled, whose effects (a potion's and a skill's) it never meets.
/// </param>
/// <param name="Spellbook">
/// The schools whose spells a member's spellbook keeps after the unschooled, in order, as loading a save puts them
/// (<c>SaveParty::LoadSpellsFromSchool</c>, <c>LoadAlaron</c>; docs/systems/magic.md#the-records): Chaos's are Star, Elemental, Naming and Necromancy. With
/// none, its own.
/// </param>
public sealed record SchoolRecord(RecordId Id, string Name, [property: RefersTo(RecordTypes.Image)] RecordId? Icon = null, bool LearnsEverySchool = false, bool Undispellable = false,
    [property: RefersTo(RecordTypes.School)] IReadOnlyList<RecordId>? Spellbook = null);

/// <summary>
/// An aspect (<c>aidyn:aspect/n</c>, docs/systems/magic.md#the-records), by the original's number: 1 Lunar and 2 Solar (0, "Neutral", is no record, and no
/// entity has it). An entity has one, an item may be for one's alone, and a spell may be of one or need its target's to be one.
/// </summary>
/// <param name="Name">Its name, as the Party tab shows it.</param>
/// <param name="Needed">What a spell that needs it says of a target without it (<c>Spell.CastMessages</c>, <c>0x800E2C00</c>): "Target must have Solar aspect!".</param>
/// <param name="Icon">Its icon on the Party tab and beside what needs it (<c>getAspectIcon</c>).</param>
/// <param name="Fighting">
/// What an attack's chance is multiplied by, by the part of the day (<c>Combatant.AspectScale</c>, <c>0x80062CF8</c>): Lunar's 1.25 at
/// night and 0.75 by day (<c>0x800D2990</c>, <c>0x800D2994</c>), Solar's the reverse. Where it's under 1 the time is against it
/// (<see cref="Opposed"/>). With none, the time is nothing to it.
/// </param>
/// <param name="Casting">
/// What its casters' chance is multiplied by, by the part of the day, in place of the magic record's (<see cref="CastChance.ByPartOfDay"/>).
/// </param>
/// <param name="CastingByMoon">
/// The same by the moon's phase, 0 new to 3 full: Lunar's (<c>0x800D29CC</c>, <c>Combatant.CastChance</c>, <c>0x80063CA0</c>). With
/// <paramref name="Casting"/> too, the two multiply.
/// </param>
public sealed record AspectRecord(RecordId Id, string Name, string Needed, [property: RefersTo(RecordTypes.Image)] RecordId? Icon = null, DayFactors? Fighting = null,
    DayFactors? Casting = null, IReadOnlyList<float>? CastingByMoon = null)
{
    /// <summary>The moon's phases, which <see cref="CastingByMoon"/> has a factor for each of.</summary>
    public const int MoonPhases = 4;

    /// <summary>
    /// Whether a part of the day (0 morning to 4 night) is against it (<c>Combatant.AspectOpposesTime</c>, <c>0x800615B4</c>): its
    /// fighting is under 1. An enemy's morale is the less for it, and the AI casts Darkness and Light by whom they'd free of it.
    /// </summary>
    public bool Opposed(int partOfDay) => Fighting?.At(partOfDay) < 1;
}

/// <summary>A factor for each part of the day, 1 for one left out (docs/systems/magic.md#the-records).</summary>
/// <param name="Morning">From 6:00.</param>
/// <param name="Midday">From 9:00.</param>
/// <param name="Afternoon">From 12:00.</param>
/// <param name="Evening">From 18:00.</param>
/// <param name="Night">From 21:00 to 6:00.</param>
public sealed record DayFactors(float Morning = 1, float Midday = 1, float Afternoon = 1, float Evening = 1, float Night = 1)
{
    /// <summary>The factor of a part of the day by the original's number, 0 morning to 4 night.</summary>
    public float At(int partOfDay) => partOfDay switch
    {
        0 => Morning,
        1 => Midday,
        2 => Afternoon,
        3 => Evening,
        4 => Night,
        _ => throw new ArgumentOutOfRangeException(nameof(partOfDay), partOfDay, "A day has five parts."),
    };

    /// <summary>The factors from the original's five, morning first.</summary>
    public static DayFactors From(IReadOnlyList<float> factors) => new(factors[0], factors[1], factors[2], factors[3], factors[4]);
}

/// <summary>
/// A damage and resistance element (<c>aidyn:element/n</c>, docs/systems/magic.md#the-records), by the original's number, 1 to 16 (0, none, is no record).
/// A weapon's damage and a spell's damage effects are of elements, and a resistance multiplies the damage of its element.
/// </summary>
/// <param name="Name">
/// What Sense Aura calls it (<c>String/Common</c>'s lines 241 to 257, which <c>0x800E0C00</c> points at and the element byte
/// indexes).
/// </param>
/// <param name="Covers">
/// The other elements a resistance to it meets on a weapon's blow (<c>Combatant.ApplyResistance</c>, <c>0x80062704</c>):
/// Physical covers Cutting and Smashing, and Magic every element but those three and Holy. A spell's damage of one meets it too.
/// </param>
/// <param name="School">A resistance to it meets every spell of this school (<c>Combatant.SpellResistanceApplies</c>, <c>0x80061C5C</c>; docs/systems/magic.md#the-records).</param>
/// <param name="Aspect">A resistance to it meets every spell of this aspect: Solar's and Lunar's.</param>
/// <param name="MeetsEverySpell">A resistance to it meets any spell: Magic's.</param>
public sealed record ElementRecord(RecordId Id, string Name, [property: RefersTo(RecordTypes.Element)] IReadOnlyList<RecordId>? Covers = null, [property: RefersTo(RecordTypes.School)] RecordId? School = null,
    [property: RefersTo(RecordTypes.Aspect)] RecordId? Aspect = null, bool MeetsEverySpell = false)
{
    /// <summary>Whether a resistance to this element meets damage of <paramref name="element"/>: its own, or one it covers.</summary>
    public bool Meets(RecordId element) => element == Id || Covers?.Contains(element) == true;

    /// <summary>
    /// Whether a resistance to this element meets a spell whose damage is of <paramref name="elements"/>: any spell, one of its school
    /// or aspect, or one that deals damage it meets.
    /// </summary>
    public bool Meets(SpellRecord spell, IReadOnlyList<RecordId> elements) =>
        MeetsEverySpell || School == spell.School || Aspect is not null && Aspect == spell.Aspect || elements.Any(Meets);
}

/// <summary>
/// What a container is (<c>aidyn:containerkind/n</c>, docs/systems/items.md#container-kinds), by the original's number (its
/// <c>TreasureType</c>): 0 a chest, 1 a sack, 2 a crate, 3 a barrel, the sources of herbs (4), spice (5) and gems (6), and 7 a loose item,
/// loot with a model of its own.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Stays">
/// Its model stays once it's opened or destroyed, and shows that (<see cref="SceneObject.Opened"/>, <see cref="SceneObject.Destroyed"/>),
/// and with nothing in it, it can't be used. Without it, its model is there only while it is.
/// </param>
/// <param name="Harvest">
/// The item it gives, which makes it a source: using it takes as many as its <see cref="ContainerObject.Gold"/> times the party's share
/// (the <see cref="SkillChecks.Harvest"/> check), whatever its lock, trap and loot, and it's gone.
/// </param>
/// <param name="Sound">What plays as it's opened or harvested (<c>aidyn:sequence/0x…</c>), or null for nothing.</param>
public sealed record ContainerKindRecord(RecordId Id, string Name, bool Stays = false, [property: RefersTo(RecordTypes.Item)] RecordId? Harvest = null, [property: RefersTo(RecordTypes.Sequence)] RecordId? Sound = null);

/// <summary>
/// An animation request (<c>aidyn:request/n</c>, docs/formats/actors.md): the number the game asks a body's actor for, by the original's
/// number (0 idle, 2 walk, 5 cast and so on). An actor's states and branches say what each request plays, whether it loops and
/// whether it interrupts; the request is its name, and docs/formats/actors.md says what the engine asks it for.
/// </summary>
/// <param name="Label">What it's called (<c>idle</c>, <c>walk</c>), for tools.</param>
/// <param name="OnGround">
/// Whether someone found in it (an npc's <c>pose</c>) is down on the ground, lying, slumped or sitting: the player walks over them, and the camera looks for them down there. Dying, held, is so without
/// saying it.
/// </param>
public sealed record RequestRecord(RecordId Id, string Label, bool OnGround = false);

/// <summary>
/// The numbers requests are played by (ADR 0004's handles): a base request's is its key, the original's number, and a mod's is
/// given one past the base's the first time it's asked for. Handles never leave the running process.
/// </summary>
public static class Requests
{
    /// <summary>What an actor's branch for any request has in the original: 255.</summary>
    public const int Any = 255;

    /// <summary>The first handle a mod's request gets.</summary>
    public const int FirstModHandle = 256;

    private static readonly ConcurrentDictionary<RecordId, int> ModHandles = new();
    private static readonly ConcurrentDictionary<int, RecordId> ModIds = new();
    private static int _next = FirstModHandle - 1;

    /// <summary>The base request <paramref name="number"/>: <c>aidyn:request/n</c>.</summary>
    public static RecordId Id(int number) =>
        number < FirstModHandle ? RecordId.Decimal(RecordTypes.Request, number)
            : ModIds.TryGetValue(number, out var id) ? id : throw new ArgumentOutOfRangeException(nameof(number), $"No request has handle {number}.");

    /// <summary>The number a request is played by.</summary>
    public static int Number(RecordId request)
    {
        if (request.Type != RecordTypes.Request)
            throw new ArgumentException($"{request} isn't a request.", nameof(request));
        if (request.Namespace == RecordId.BaseNamespace && int.TryParse(request.Key, out var n) && n < FirstModHandle)
            return n;
        return ModHandles.GetOrAdd(request, r =>
        {
            var handle = Interlocked.Increment(ref _next);
            ModIds[handle] = r;
            return handle;
        });
    }

    /// <summary>The number a request is played by, or <see cref="Any"/> for none.</summary>
    public static int NumberOrAny(RecordId? request) => request is { } r ? Number(r) : Any;
}
