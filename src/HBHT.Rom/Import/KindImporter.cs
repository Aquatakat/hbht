using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Text;

namespace HBHT.Rom.Import;

/// <summary>
/// The schools, elements and animation requests (docs/formats/actors.md), the aspects (docs/systems/magic.md#the-records) and the container kinds
/// (docs/systems/items.md#container-kinds), keyed by the original's numbers.
/// </summary>
internal static class KindImporter
{
    public static void Import(ImportContext ctx)
    {
        ctx.Report("Schools, elements, aspects, requests and container kinds");
        ctx.WriteRecords("schools.json", BuildSchools(ctx.Items));
        ctx.WriteRecords("elements.json", BuildElements(ctx.Db));
        ctx.WriteRecords("aspects.json", BuildAspects(ctx.Items, ctx.Db, CastingFactors.Read(ctx.Rom)));
        ctx.WriteRecords("requests.json", BuildRequests());
        ctx.WriteRecords("containerkinds.json", BuildContainerKinds(ctx.Db, ctx.Audio));
    }

    /// <summary>The container kinds' names by number, the port's: the game never shows one.</summary>
    private static readonly string[] ContainerKindNames = ["Chest", "Sack", "Crate", "Barrel", "Herb", "Spice", "Gem", "Loose item"];

    /// <summary>The first source among the container kinds, herbs, and the last kind, loot with a model of its own.</summary>
    internal const int FirstSource = 4, LooseItem = 7;

    /// <summary>
    /// Whether a container of the kind keeps its model once opened (<c>0x80010F00</c>, which gates kinds 4 to 7 by flags and the rest by
    /// their opened and exploded flags alone).
    /// </summary>
    internal static bool Stays(int kind) => kind < FirstSource;

    /// <summary>
    /// The eight container kinds. A herb, spice or gem source gives its reagent (<c>MapObjectUse.Harvest</c>, <c>0x800103D0</c>, as
    /// <c>MapObjectUse.Loot</c>, <c>0x800105EC</c>, sends kinds 4 to 6). The sounds are <c>MapObjectUse.ContainerSounds</c>' first four:
    /// its other four are never played, since a source and a loose item open in silence.
    /// </summary>
    public static List<ContainerKindRecord> BuildContainerKinds(GameDb db, AudioTables audio)
    {
        var (spice, herb, gemstone) = ItemImporter.Reagents(db);
        return
        [
            .. ContainerKindNames.Select((name, n) => new ContainerKindRecord(RecordId.Decimal(RecordTypes.ContainerKind, n), name, Stays(n),
                Harvest: n switch { 4 => herb, 5 => spice, 6 => gemstone, _ => null },
                Sound: Stays(n) ? RecordId.Hex(RecordTypes.Sequence, audio.Containers[n]) : null)),
        ];
    }

    /// <summary>
    /// The schools' names by number, the port's: the game never shows one, so no string table holds them.
    /// </summary>
    private static readonly string[] SchoolNames = ["Chaos", "Elemental", "Naming", "Necromancy", "Unschooled", "Star"];

    /// <summary>
    /// The six schools, with their icons (<c>Spell.SchoolIcons</c>, <c>0x800DEFC0</c>, by school; 0 for none). A Chaos character learns
    /// any school's spells (<c>Entity::CanLearnSpell</c>), and the unschooled's effects can't be dispelled (<c>Entity.Dispel</c>,
    /// <c>0x80071CD8</c>, returns at once for school 4). Chaos's spellbook is Alaron's, its only member: the Star spells' block, then the
    /// three his save has of his own (<c>SaveParty::LoadAlaron</c>).
    /// </summary>
    public static List<SchoolRecord> BuildSchools(ItemTables tables) =>
    [
        .. Enum.GetValues<MagicSchool>().Select(school => new SchoolRecord(Numbering.School(school), SchoolNames[(int)school],
            (int)school < tables.SchoolIcons.Count && tables.SchoolIcons[(int)school] != 0
                ? RecordId.Hex(RecordTypes.Image, tables.SchoolIcons[(int)school]) : null,
            LearnsEverySchool: school == MagicSchool.Chaos, Dispellable: school != MagicSchool.None,
            Spellbook: school != MagicSchool.Chaos ? null
                : [.. new[] { MagicSchool.Star, MagicSchool.Elemental, MagicSchool.Naming, MagicSchool.Necromancy }.Select(Numbering.School)])),
    ];

    /// <summary>
    /// Where the element names are in <c>String/Common</c>: lines 241 to 257, one per <see cref="Element"/> in its order, in all three
    /// versions. The code reaches them by a pointer at <c>0x800E0C00</c> (<c>0x80083620</c> sets it to the table's line 241, and
    /// <c>Entity.AppendResistanceLine</c>, <c>0x8006FFB0</c>, indexes it by a resistance's element byte).
    /// </summary>
    internal const int ElementNameLine = 241;

    /// <summary>
    /// The elements but none, with their names and what a resistance to each covers on a blow (<c>Combatant.ApplyResistance</c>,
    /// <c>0x80062704</c>): Physical Cutting and Smashing, and Magic every element but none, Physical, Cutting, Smashing and Holy; and
    /// which spells it meets (<c>Combatant.SpellResistanceApplies</c>, <c>0x80061C5C</c>): the five schools' those of their school,
    /// Solar and Lunar those of their aspect, and Magic all.
    /// </summary>
    public static List<ElementRecord> BuildElements(GameDb db)
    {
        var common = db.Strings[RomStringTable.Common];
        var magical = Enum.GetValues<Element>()
            .Where(e => e is not (Element.None or Element.Physical or Element.Cutting or Element.Smashing or Element.Holy or Element.Magic))
            .Select(e => Numbering.Element(e)!.Value).ToList();
        return
        [
            .. Enum.GetValues<Element>().Where(e => e != Element.None).Select(e => new ElementRecord(Numbering.Element(e)!.Value,
                (int)e + ElementNameLine < common.Count ? DialogueText.Unescape(common[ElementNameLine + (int)e])
                    : throw new InvalidDataException($"The Common strings have no line {ElementNameLine + (int)e} for the element {e}."),
                e switch
                {
                    Element.Physical => [Numbering.Element(Element.Cutting)!.Value, Numbering.Element(Element.Smashing)!.Value],
                    Element.Magic => magical,
                    _ => null,
                },
                School: e switch
                {
                    Element.Necromancy => Numbering.School(MagicSchool.Necromancy),
                    Element.Naming => Numbering.School(MagicSchool.Naming),
                    Element.Star => Numbering.School(MagicSchool.Star),
                    Element.Elemental => Numbering.School(MagicSchool.Elemental),
                    Element.Chaos => Numbering.School(MagicSchool.Chaos),
                    _ => null,
                },
                Aspect: e switch
                {
                    Element.Solar => Numbering.Aspect(Aspect.Solar),
                    Element.Lunar => Numbering.Aspect(Aspect.Lunar),
                    _ => null,
                },
                EverySpell: e == Element.Magic)),
        ];
    }

    /// <summary>
    /// Where <c>String/Common</c> says what a spell needs (<c>Spell.CastMessages</c>, <c>0x800E2C00</c>, from line 258): a Solar
    /// target, then a Lunar one.
    /// </summary>
    private const int NeedsSolarLine = 267, NeedsLunarLine = 268;

    /// <summary>What an aspect's blows are multiplied by with the time for it and against it (<c>Combatant.AspectScale</c>, <c>0x80062CF8</c>).</summary>
    private const float Favoured = 1.25f, Against = 0.75f;

    /// <summary>
    /// The two aspects: Lunar, for which the night is and every other part of the day isn't, and whose casters go by the moon
    /// (<see cref="CastingFactors.ByMoon"/>); and Solar, the other way round. Their names are the port's, as the schools' are.
    /// </summary>
    public static List<AspectRecord> BuildAspects(ItemTables tables, GameDb db, CastingFactors factors)
    {
        var common = db.Strings[RomStringTable.Common];
        return
        [
            Build(Aspect.Lunar, NeedsLunarLine, new DayFactors(Against, Against, Against, Against, Favoured), factors.ByMoon),
            Build(Aspect.Solar, NeedsSolarLine, new DayFactors(Favoured, Favoured, Favoured, Favoured, Against), null),
        ];

        AspectRecord Build(Aspect aspect, int line, DayFactors fighting, IReadOnlyList<float>? byMoon) => new(
            Numbering.Aspect(aspect)!.Value, aspect.ToString(),
            line < common.Count ? DialogueText.Unescape(common[line]) : throw new InvalidDataException($"The Common strings have no line {line} for {aspect}."),
            RecordId.Hex(RecordTypes.Image, tables.AspectIcons[(int)aspect]), fighting, CastingByMoon: byMoon);
    }

    /// <summary>
    /// The requests 0 to 25, named by what the engine asks each for in 1.0 (docs/formats/animation.md has the code that asks). The
    /// numbers are the actors' own: a door's or a lever's actor (a map object's) reads 1 and 2 as already used and use, and the pause
    /// menu's scroll 10, 11, 19 and 22 as its opening and closing.
    /// </summary>
    internal static readonly IReadOnlyList<(string Name, string Description)> RequestNames =
    [
        ("Idle", "Standing: what every body is asked for when it's asked for nothing else, and what a talker and a cut-scene's actors are asked for each frame."),
        ("Used", "A map object's actor made while its flag shows it already used, such as a door that's open (RenderVoxelScenes)."),
        ("Walk", "A steered body whose stick is short of running; a tripwire's animate asks a map object's actor for it."),
        ("Run", "A steered body whose stick is past the run tilt."),
        ("Talk", "The speaker, at each press that moves a conversation or a cut-scene on."),
        ("Cast", "A spell cast, a potion drunk, a healing, or a performance begun; and a spell's visual."),
        ("Gesture", "Nothing in the engine; scripts' PlayAnimation."),
        ("Hit", "A blow or spell that does damage."),
        ("Dodge", "An opponent's blow or spell that does none."),
        ("Dying", "The fall. Held: the actor plays to the end of its state and stops there."),
        ("Helped", "A spell cast at the target's own side; the pause menu's scroll opening on the Party tab."),
        ("Open Container", "The player opening a container; the pause menu's scroll closing from the System or World tab."),
        ("Swing", "An attack with a weapon whose animation is a swing: axes, maces, most swords and staves."),
        ("Thrust", "An attack with a weapon whose animation is a thrust: claws, daggers and short swords, spears, stings."),
        ("Shoot", "An attack with a bow."),
        ("Throw", "An attack with a thrown weapon, or a flask thrown."),
        ("Bite", "An attack with a bite, tusk or spit."),
        ("Breath", "An attack with a breath or a gaze."),
        ("Other Attack", "An attack with a weapon animation the table doesn't list; no base weapon has one."),
        ("Use", "The player using a door or another teleporter; a give or take in scripts; the pause menu's scroll closing from the Party tab."),
        ("Gesture 20", "Nothing in the engine; scripts' PlayAnimation."),
        ("Gesture 21", "Nothing in the engine; scripts' PlayAnimation."),
        ("Gesture 22", "Nothing in the engine; the pause menu's scroll opening on the System or World tab."),
        ("Gesture 23", "Nothing in the engine, and no actor has a branch for it; scripts' PlayAnimation asks for it, which never plays."),
        ("Unused 24", "Nothing asks for it, and no actor has a branch for it."),
        ("Sneak", "A steered body moving while sneaking."),
    ];

    public static List<RequestRecord> BuildRequests() =>
        [.. RequestNames.Select((r, n) => new RequestRecord(Requests.Id(n), r.Name, r.Description))];
}
