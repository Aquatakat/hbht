using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Borg;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Quests;

namespace HBHT.Rom.Import;

/// <summary>
/// What casting is, as records (ADR 0020): each spell's effects, duration, resist rule, filter and AI value, each potion's effects
/// and duration, and casting's numbers (<c>aidyn:magic/0</c>). The ROM keeps none of it as data: the original's code switches on a
/// spell's kind, its place in <c>SpellList</c> (<c>0x800E2B40</c>), so these are facts, read from 1.0's machine code (the cites are on
/// each). Importing checks every fact against the ROM: a spell the ROM lacks, a spell with no fact, a name that differs or an entity
/// not in the place the code names is an error.
/// </summary>
internal static class MagicImporter
{
    /// <summary>Writes the magic record.</summary>
    public static void Import(ImportContext ctx)
    {
        ctx.Report("Magic");
        var visuals = ctx.SpellVisuals;
        ctx.WriteRecords("magic.json", new[]
        {
            BuildMagic(CastingFactors.Read(ctx.Rom)) with
            {
                Refused = Visual(ctx.Archive, visuals.Refused, BorgType.Actor, RecordTypes.Actor, "The refused cast's actor"),
                Resisted = Visual(ctx.Archive, visuals.Resisted, BorgType.Actor, RecordTypes.Actor, "The resisted cast's actor"),
            },
        });
    }

    /// <summary>
    /// The magic record. The weights are the code's integers (<c>Combatant.CastChance</c>: Intelligence × 4 + level × 6 + character
    /// level, at least 5; <c>Combatant.ResistRoll</c>: Willpower × 3 + Endurance + level), the 600 a round is
    /// <c>EffectRecord.Age</c> (<c>0x8007ABD8</c>), the 2 enemies disabled at most is <c>Combatant.CheckDisableLimit</c>
    /// (<c>0x80063A00</c>), the improvement (<see cref="BattleFacts.Spell"/>) and its top, 10, are <c>ResolveCastRoll</c>'s, and 15 and 7 the sizes of the arrays at
    /// <c>entity+0x34</c> and <c>+0x38</c>. A cast costs a point less a level, at least 1 (<c>0x80070EFC</c>); a by-level spell takes
    /// (level + 1) ÷ 2 targets (<c>Combatant.SpellTargetCount</c>, <c>0x80060818</c>); and <c>DrinkPotion</c>'s Antidote adds its
    /// Remove Poison at 255 (<c>0x80064C84</c>). The roll is turned by Wizard, as a blow's by Warrior (<see cref="HitFacts.CastCritical"/>).
    /// The floats are the code segment's, read per ROM; those by the moon's phase are Lunar's (<see cref="KindImporter.BuildAspects"/>).
    /// </summary>
    internal static MagicRecord BuildMagic(CastingFactors factors) => new(
        RecordId.Decimal(RecordTypes.Magic, 0),
        new CastChance(new Dictionary<RecordId, int> { [Stat(0)] = 4 }, Level: 6, Minimum: 5, DayFactors.From(factors.ByPartOfDay), HitFacts.CastCritical,
            BaseStats: new Dictionary<RecordId, int> { [Stat(6)] = 1 }),
        new ResistRoll(new Dictionary<RecordId, int> { [Stat(1)] = 3, [Stat(3)] = 1 }, factors.SameAspect, factors.OtherAspect,
            BaseStats: new Dictionary<RecordId, int> { [Stat(6)] = 1 }),
        RoundTicks: 600,
        MostDisabled: 2,
        BattleFacts.Spell(factors.Improvement),
        MaxLevel: 10,
        new CastCost(PerLevel: 1, Least: 1),
        LevelsPerTarget: 2,
        PotionMargin: 255);

    /// <summary>The Stealth potion, whose effects alone outlast a battle (<c>Entity.ClearEffects</c>, <c>0x80071830</c>; <see cref="ItemRecord.KeptAfterBattle"/>).</summary>
    internal const int StealthPotion = 16;

    /// <summary>
    /// The record of a Borg a visual names, which must be of <paramref name="type"/> in the archive: an actor for roles 0 to 4, a scene for
    /// 5 and 6.
    /// </summary>
    private static RecordId Visual(BorgArchive archive, int borg, BorgType type, string recordType, string what) =>
        borg >= 0 && borg < archive.Count && archive.Listings[borg].Type == type
            ? RecordId.Hex(recordType, borg)
            : throw new InvalidDataException($"{what}, Borg 0x{borg:X}, isn't a {type}.");

    private static RecordId? Actor(BorgArchive archive, IReadOnlyDictionary<int, VisualBorg> table, int kind, string what) =>
        table.TryGetValue(kind, out var v) ? Visual(archive, v.Borg, BorgType.Actor, RecordTypes.Actor, $"{what} {kind}'s actor") : null;

    private static RecordId? Aura(BorgArchive archive, IReadOnlyDictionary<int, VisualBorg> table, int kind, string what) =>
        table.TryGetValue(kind, out var v) ? Visual(archive, v.Borg, BorgType.Scene, RecordTypes.Scene, $"{what} {kind}'s aura") : null;

    /// <summary>
    /// Gives each spell what casting it shows (<see cref="SpellVisualTables"/>), by its place in <c>SpellList</c>, its kind. Every actor and
    /// scene must be the Borg of its type; a spell with nothing keeps none. A spell with an actor strikes at its share of that actor's
    /// cast (<see cref="SpellStrike"/>): the target's if it has one, else the caster's.
    /// </summary>
    public static List<SpellRecord> WithVisuals(List<SpellRecord> spells, SpellVisualTables tables, BorgArchive archive) =>
    [
        .. spells.Select(s =>
        {
            var kind = s.Position ?? throw new InvalidDataException($"{s.Id} has no place in the spell list.");
            var caster = Actor(archive, tables.Caster, kind, "Spell");
            var target = Actor(archive, tables.Target, kind, "Spell");
            var aura = Aura(archive, tables.Aura, kind, "Spell");
            if (caster is null && target is null && aura is null)
                return s;
            return s with
            {
                Presentation = (s.Presentation ?? new MagicPresentation()) with
                {
                    Caster = caster, Target = target, HeadHigh = tables.TargetAtHead.Contains(kind), Aura = aura,
                },
                Strike = target is not null ? SpellStrike.Share(SpellStrike.CastLength(archive, tables.Target[kind].Borg))
                    : caster is not null ? SpellStrike.Share(SpellStrike.CastLength(archive, tables.Caster[kind].Borg))
                    : SpellRecord.DefaultStrike,
            };
        }),
    ];

    /// <summary>
    /// Gives each potion what drinking it (or a flask's blast) shows: its actor and its aura. The potions are
    /// <paramref name="items"/>' of kind <see cref="ItemKind.Potion"/>, in the order of their index.
    /// </summary>
    public static List<ItemRecord> WithPotionVisuals(List<ItemRecord> items, SpellVisualTables tables, BorgArchive archive)
    {
        var kinds = Enumerable.Range(0, ItemTables.PotionCount)
            .ToDictionary(i => DbRecordIds.Required(ItemId.Of(DbType.Potion, (byte)i)), i => i);
        return [.. items.Select(item =>
        {
            if (!kinds.TryGetValue(item.Id, out var kind))
                return item;
            var actor = Actor(archive, tables.Potion, kind, "Potion");
            var aura = Aura(archive, tables.PotionAura, kind, "Potion");
            return actor is null && aura is null
                ? item
                : item with { Presentation = new MagicPresentation(Target: actor, Aura: aura) };
        })];
    }

    // Records the facts name.
    private const int Intelligence = 0, Willpower = 1, Dexterity = 2, Endurance = 3, Strength = 4, Stamina = 5;
    private const int Diplomat = 1, Loremaster = 3, Stealth = 7;

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);

    private static RecordId Skill(int n) => RecordId.Decimal(RecordTypes.Skill, n);

    private static RecordId Spell(int id) => RecordId.Hex(RecordTypes.Spell, id);

    private static RecordId[] Elements(params Element[] elements) => [.. elements.Select(e => Numbering.Element(e)!.Value)];

    /// <summary>The ticks a cast's effects last for each level (<c>ApplySpellEffect</c>, <c>0x800646E0</c>: <c>level × 1800</c>).</summary>
    private static readonly EffectDuration Lasting = new(PerLevel: 1800);

    /// <summary>A potion's, drunk or thrown: <c>0x9E340</c> (<c>Entity.AddPotion</c>, <c>0x8006F84C</c>).</summary>
    private static readonly EffectDuration PotionLasts = new(Flat: 648000);

    /// <summary>Wraith Touch's record has the timer <c>0xFFFFFFFF</c>, which only the battle's end undoes (<c>Entity.WraithDrain</c>, <c>0x80071B0C</c>).</summary>
    private static readonly EffectDuration UntilBattleEnds = new(EndsWithBattle: true);

    /// <summary>One spell's facts.</summary>
    private sealed record Fact(
        int Id, string Name, int Ai, IReadOnlyList<Effect> Effects, EffectDuration? Duration = null, Resisted Resisted = Resisted.Never,
        TargetFilter? Filter = null, IReadOnlyList<RecordId>? NotResistedBy = null, bool Area = false);

    private static Fact F(int id, string name, int ai, Effect[] effects, EffectDuration? duration = null, Resisted resisted = Resisted.Never,
        TargetFilter? filter = null, RecordId[]? notResistedBy = null, bool area = false) =>
        new(id, name, ai, effects, duration, resisted, filter, notResistedBy, area);

    private static Effect Boost(int stat, float perLevel) => new StatEffect(Stat(stat), Magnitude.Per(perLevel));

    /// <summary>
    /// Every spell's facts, by the ROM's spell ID. The effects are what <c>Entity.AddEffect</c> (<c>0x800702F0</c>) and
    /// <c>ApplySpellEffect</c> (<c>0x800646E0</c>) do for the spell's kind; the AI values are <c>EnemyAI.SpellValue</c>'s
    /// (<c>0x80057498</c>); the resist rule is <c>Combatant.IsResistable</c> (<c>0x800641B8</c>): a spell at enemies or with a
    /// placed area is resisted by all, Wind across sides, the dispels and Teleportation never, the rest never. The entities are by
    /// their places in the entity list, as <c>SpellKindAllowsTarget</c> (<c>0x8006088C</c>) names them. Fireball, kind 8, is the one
    /// area the AI centres and the party's casters of make it spread out (<c>EnemyAI.AreaCentre</c>, <c>0x80058008</c>;
    /// <c>EnemyAI.AimAreaSpell</c>, <c>0x8005974C</c>; <c>Combat.CreatePartyCombatants</c>, <c>0x8005C7C8</c>).
    /// </summary>
    private static IReadOnlyList<Fact> Facts(EngineTables tables)
    {
        RecordId At(int place, int expected) => tables.EntityList[place] == new ItemId((ushort)expected)
            ? DbRecordIds.Required(tables.EntityList[place], $"entity list place {place}")
            : throw new InvalidDataException($"Entity list place {place} is {tables.EntityList[place]}, not 0x{expected:X4}.");

        // The Air, Earth, Fire and Water Elementals and the Firelord (Ids.IsElemental, 0x8006E110).
        RecordId[] elementals = [.. new[] { 0xC2, 0xC4, 0xC5, 0xC7, 0xBF }.Select(p => DbRecordIds.Required(tables.EntityList[p], $"entity list place {p}"))];
        var shadow = DbRecordIds.Required(tables.EntityList[0xAC], "entity list place 172");
        var marquis = At(0xAA, 0x0221);
        var zombie = At(0xBE, 0x0266);
        var plagueZombie = At(0xB6, 0x028C);
        RecordId[] immuneShadow = [shadow];

        // Wraith Touch's four (0x800D34B0: Intelligence, Willpower, Dexterity, Strength); Restore's six (0x800D34B4).
        RecordId[] wraithStats = [Stat(Intelligence), Stat(Willpower), Stat(Dexterity), Stat(Strength)];

        Effect Ward(MagicSchool school) => new WardEffect(Numbering.School(school), Magnitude.Per(6));
        Effect Dispel(MagicSchool school) => new DispelEffect(Numbering.School(school));
        Effect Burn(int count) => new DamagePerRoundEffect(new Dice(count));
        Effect Hit(int dice, params Element[] elements) => new DamageEffect(Magnitude.Fixed(dice), Elements(elements));
        Effect Shield() => new ProtectionEffect(Magnitude.Per(2));
        Effect LeakyShield() => new ProtectionEffect(Magnitude.Per(2), Magnitude.Per(1));

        return
        [
            F(0x033D, "Immolation", 22, [Burn(1)], Lasting, Resisted.Always),
            F(0x033C, "Escape", 0, [new FleeEffect()]),
            F(0x0338, "Remove Poison", 83, [new CureEffect([Spell(0x0332)], BeatsMargin: true)]),
            F(0x0300, "Air Shield", 61, [Shield()], Lasting),
            F(0x0301, "Control Elem", 84, [new CharmEffect()], Lasting, Resisted.Always, new TargetFilter(Entities: elementals)),
            F(0x0302, "Debilitation", 31, [Boost(Strength, -2)], Lasting, Resisted.Always),
            F(0x0303, "Dragon Flames", 12, [Hit(2, Element.Fire)], resisted: Resisted.Always),
            F(0x0304, "Earth Smite", 13, [Hit(4, Element.Earth)], resisted: Resisted.Always),
            F(0x0305, "Fireball", 14, [new DamageEffect(Magnitude.Per(1), Elements(Element.Fire))], resisted: Resisted.Always, area: true),
            F(0x0306, "Lightning", 11, [Hit(2, Element.Water)], resisted: Resisted.Always),
            F(0x0308, "Strength", 51, [Boost(Strength, 2)], Lasting),
            F(0x0309, "Wind", 12,
            [
                new DamageEffect(Magnitude.Fixed(2), Elements(Element.Air)) { For = EffectFor.Opponents },
                new StaminaEffect(Magnitude.Per(2), RaisesMaximum: true) { For = EffectFor.Allies },
                new WeatherEffect(During: 0) { For = EffectFor.Allies },
            ], Lasting, Resisted.Opponents),
            F(0x033A, "Teleportation", 0, [new TeleportEffect()]),
            F(0x0337, "Brilliance", 53, [Boost(Intelligence, 2)], Lasting),
            F(0x0336, "Stupidity", 33, [Boost(Intelligence, -2)], Lasting, Resisted.Always),
            F(0x030A, "Banishing", 82, [new BanishEffect()], resisted: Resisted.Always, filter: new TargetFilter(Entities: elementals)),
            F(0x030C, "Charming", 84, [new CharmEffect()], Lasting, Resisted.Always, new TargetFilter(NotCategories: [EntityCategory.Chaos])),
            F(0x030D, "Control Marquis", 0, [new CharmEffect()], Lasting, Resisted.Always, new TargetFilter(Entities: [marquis])),
            F(0x030F, "Detecting Traps", 0, []),
            F(0x0310, "Endurance", 52, [Boost(Endurance, 2)], Lasting),
            F(0x0311, "Opening", 0, []),
            F(0x0312, "Sense Aura", 0, [new SenseAuraEffect(Rank: 1, HitPoints: 3, Level: 5, Resistances: 7, Protection: 9)], resisted: Resisted.Always),
            F(0x0313, "Weakness", 32, [Boost(Endurance, -2)], Lasting, Resisted.Always),
            F(0x033F, "Cheat Death", 82, [new CheatDeathEffect(PerMargin: 2)], Lasting),
            F(0x033B, "Acid Bolt", 22, [Burn(1)], Lasting, Resisted.Always),
            F(0x0334, "Aura of Death", 0, [new MoraleEffect(Magnitude.Per(-1))], Lasting, Resisted.Always),
            F(0x0333, "Wraith Touch", 36, [new DrainStatEffect(wraithStats, new Dice(2))], UntilBattleEnds, Resisted.Always),
            F(0x0314, "Control Zombies", 84, [new CharmEffect()], Lasting, Resisted.Always, new TargetFilter(Entities: [zombie, plagueZombie])),
            F(0x0315, "Crushing Death", 13, [Hit(4)], resisted: Resisted.Always),
            // Entity.SetLight (0x80071BDC) holds night, 4 (0x80071CAC), or midday, 1 (0x80071CB0); CombatSpellFx.Start eases the sky to 1.0 of
            // a day (0x8008C604), the coming midnight, or 0.5 (0x8008C624), noon.
            F(0x0316, "Darkness", 85, [new PartOfDayEffect(PartOfDay.Night, SkyHour: 24)], Lasting),
            F(0x0317, "Haste", 73, [new FieldRadiusEffect(Magnitude.Per(1))], Lasting),
            F(0x0318, "Exhaustion", 34, [Boost(Stamina, -2)], Lasting, Resisted.Always),
            F(0x0319, "Stamina", 54, [Boost(Stamina, 2)], Lasting),
            F(0x031A, "Tap Stamina", 55,
                [new StaminaEffect(Magnitude.Per(-2)), new StaminaEffect(Magnitude.Per(2), TargetsCaster: true)], Lasting, Resisted.Always),
            F(0x031B, "Wall Of Bones", 42, [new ImmobiliseEffect(Immune: immuneShadow)], Lasting, Resisted.Always, notResistedBy: [marquis]),
            F(0x031C, "Spirit Shield", 61, [LeakyShield()], Lasting),
            F(0x0332, "Poison", 21, [new PoisonEffect(Magnitude.Per(0.5f))], Lasting, Resisted.Always),
            F(0x033E, "Mirror", 72, [new ReflectEffect(Magnitude.Per(3))], Lasting),
            F(0x031D, "vs. Elemental", 71, [Ward(MagicSchool.Elemental)], Lasting),
            F(0x031E, "vs. Naming", 71, [Ward(MagicSchool.Naming)], Lasting),
            F(0x031F, "vs. Necromancy", 71, [Ward(MagicSchool.Necromancy)], Lasting),
            F(0x0320, "vs. Star", 71, [Ward(MagicSchool.Star)], Lasting),
            F(0x0321, "Dispel Elemental", 81, [Dispel(MagicSchool.Elemental)]),
            F(0x0322, "Dispel Naming", 81, [Dispel(MagicSchool.Naming)]),
            F(0x0323, "Dispel Necro", 81, [Dispel(MagicSchool.Necromancy)]),
            F(0x0324, "Dispel Star", 81, [Dispel(MagicSchool.Star)]),
            F(0x0339, "Photosynthesis", 83, [new HealPerRoundEffect(DayOnly: true, PerMargin: 1)], Lasting),
            F(0x0335, "Solar Wrath", 0, [new MoraleEffect(Magnitude.Per(-1))], Lasting, Resisted.Always),
            F(0x0326, "Starlight Shield", 61, [LeakyShield()], Lasting),
            F(0x0327, "Detect Moon Phase", 0, [new RevealPhaseEffect(Solar: false)]),
            F(0x0328, "Detect Sun Phase", 0, [new RevealPhaseEffect(Solar: true)]),
            F(0x0329, "Dexterity", 56, [Boost(Dexterity, 2)], Lasting),
            F(0x032A, "Clumsiness", 35, [Boost(Dexterity, -2)], Lasting, Resisted.Always),
            F(0x032B, "Frozen Doom", 42, [new ImmobiliseEffect(Immune: immuneShadow)], Lasting, Resisted.Always),
            F(0x032D, "Light", 85, [new PartOfDayEffect(PartOfDay.Midday, SkyHour: 12)], Lasting),
            F(0x032E, "Stealth", 0, [new SkillEffect(Skill(Stealth), Magnitude.Per(6))], Lasting),
            F(0x032F, "Stellar Gravity", 41, [new FieldRadiusEffect(Magnitude.Per(-1))], Lasting, Resisted.Always),
            F(0x0330, "Web Of Starlight", 43, [new ImmobiliseEffect(Escape: 2, Immune: immuneShadow), Burn(2)], Lasting, Resisted.Always),
            F(0x0331, "Whitefire", 13, [Hit(4)], resisted: Resisted.Always),
        ];
    }

    /// <summary>
    /// Gives every spell its facts. The facts and the ROM's spells must name each other exactly, but for an <paramref name="edited"/>
    /// ROM's names, which may differ (Aidyn Plus calls Lightning Rainstorm): the code goes by the spell's ID, so the facts are its.
    /// </summary>
    public static List<SpellRecord> WithEffects(List<SpellRecord> spells, EngineTables tables, bool edited = false)
    {
        var facts = Facts(tables).ToDictionary(f => Spell(f.Id));
        var byId = spells.ToDictionary(s => s.Id);
        foreach (var missing in facts.Keys.Where(id => !byId.ContainsKey(id)))
            throw new InvalidDataException($"A fact names {missing}, which the ROM lacks.");
        return [.. spells.Select(s =>
        {
            if (!facts.TryGetValue(s.Id, out var fact))
                throw new InvalidDataException($"The ROM's {s.Id} ({s.Name}) has no fact.");
            if (!edited && fact.Name != s.Name)
                throw new InvalidDataException($"The fact for {s.Id} is for {fact.Name}, but the ROM's spell is {s.Name}.");
            if (fact.Area && s.Position != AreaKind)
                throw new InvalidDataException($"{s.Id} ({s.Name}) is an area, but the code keys the area by kind {AreaKind}, not {s.Position}.");
            return s with
            {
                Effects = fact.Effects is { Count: > 0 } ? fact.Effects : null, Duration = fact.Duration, Resisted = fact.Resisted,
                NotResistedBy = fact.NotResistedBy, Filter = fact.Filter, Appeal = fact.Ai,
                Targeting = Targeting(s.Targeting, fact),
            };
        })];
    }

    /// <summary>
    /// A spell's targeting with what <c>Combatant.CanCast</c> (<c>0x80060C38</c>) does by its kind: a placed area's radius is the cast's
    /// level; Teleportation takes only its caster, where the DB has one of the party, and its marker is 1 wide
    /// (<c>Combat.DrawTargetCounts</c>, <c>0x80021448</c>); and Sense Aura's range isn't tested.
    /// </summary>
    private static SpellTargeting Targeting(SpellTargeting db, Fact fact)
    {
        var teleports = fact.Effects.Any(e => e is TeleportEffect);
        return db with
        {
            Count = teleports ? SpellTargetCount.Self : db.Count,
            Blast = fact.Area,
            Radius = teleports ? Magnitude.Fixed(1) : db.Placed ? Magnitude.Per(1) : null,
            ReachesAnyDistance = fact.Effects.Any(e => e is SenseAuraEffect),
        };
    }

    /// <summary>The spell kind the AI's area code keys by (Fireball's, the byte at <c>0x800E2B48</c> or'd with <c>0x300</c>).</summary>
    private const int AreaKind = 8;

    /// <summary>
    /// How a potion is used, by its index (docs/systems/magic.md#how-effects-land): the four flasks are thrown (<c>Combatant.ThrowFlask</c>, <c>0x80065600</c>, and
    /// <c>Entity::CanUsePotion</c>, <c>0x8006FBE8</c>, which refuses them in trek); the rest are drunk in trek and in a battle, but
    /// Stealth, which C-up's menu leaves out (<c>CombatMenu.ListPotions</c>, <c>0x80088190</c>: kinds below 4, and kind 16, are skipped).
    /// The Aspect and Jumping potions are offered as the rest are, and their want of effects keeps them from being drunk.
    /// </summary>
    public static PotionUse PotionUse(int potion) => potion switch
    {
        < 4 => Plugins.Records.PotionUse.Throw,
        StealthPotion => Plugins.Records.PotionUse.DrinkInTrek,
        _ => Plugins.Records.PotionUse.DrinkInTrek | Plugins.Records.PotionUse.DrinkInBattle,
    };

    /// <summary>
    /// A potion's effects and duration, by its index (<c>DrinkPotion</c>, <c>0x80064C84</c>; <c>Entity.AddPotion</c>, <c>0x8006F84C</c>;
    /// <c>FlaskDamage</c>, <c>0x80065270</c>; <c>FlaskExplosion</c>, <c>0x800652F8</c>). The Aspect and Jumping potions do nothing.
    /// </summary>
    public static (IReadOnlyList<Effect>? Effects, EffectDuration? Duration) Potion(int potion) => potion switch
    {
        // The flasks: 4d6, 8d6, 15 flat from Stamina, and 2d6 with a radius of 2d6 for the corrosion (FlaskDamage rolls all three), each
        // over the squared distance; the corrosion is a potion record of kind 3 and that power, a point of protection off for each.
        0 => ([new BlastEffect(new Dice(4))], null),
        1 => ([new BlastEffect(new Dice(8))], null),
        2 => ([new BlastEffect(new Dice(0, 6, 15), HitsStamina: true)], null),
        3 => ([new BlastEffect(new Dice(2)), new CorrodeEffect(new Dice(2), Magnitude.Per(-1))], PotionLasts),
        // Healing and Curing heal 15-25 and 40-60 percent of the maximum (Entity.HealPercent, 0x800715DC).
        4 => ([new HealEffect(15, 25)], null),
        5 => ([new CureEffect([Spell(0x0318)]), new StaminaEffect(Magnitude.Fixed(0), RestoresFully: true)], null),
        6 => ([new HealEffect(40, 60)], null),
        7 => ([new CureEffect([Spell(0x0332)])], null),
        // Entity.CureWeakness's list (0x800D34B4): Wraith Touch, Debilitation, Weakness, Exhaustion, Stupidity, Clumsiness.
        8 => ([new CureEffect([Spell(0x0333), Spell(0x0302), Spell(0x0313), Spell(0x0318), Spell(0x0336), Spell(0x032A)])], null),
        9 => ([new StatEffect(Stat(Strength), Magnitude.Fixed(10))], PotionLasts),
        10 => ([new StatEffect(Stat(Dexterity), Magnitude.Fixed(10))], PotionLasts),
        13 => ([new SkillEffect(Skill(Loremaster), Magnitude.Fixed(3))], PotionLasts),
        14 => ([new SkillEffect(Skill(Diplomat), Magnitude.Fixed(3))], PotionLasts),
        15 => ([new ProtectionEffect(Magnitude.Fixed(15))], PotionLasts),
        16 => ([new SkillEffect(Skill(Stealth), Magnitude.Fixed(3))], PotionLasts),
        _ => (null, null),
    };
}
