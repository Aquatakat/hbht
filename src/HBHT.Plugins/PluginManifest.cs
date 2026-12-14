namespace HBHT.Plugins;

/// <summary>
/// A plugin's <c>plugin.json</c> (ADR 0005). Its ID is also the namespace its records live in.
/// </summary>
/// <param name="Dependencies">Plugins that must be loaded, and load, before this one.</param>
/// <param name="LoadAfter">Plugins this one loads after when they're present.</param>
/// <param name="Import">Set on the base plugin only: what the importer made it from.</param>
public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<string>? Dependencies = null,
    IReadOnlyList<string>? LoadAfter = null,
    ImportInfo? Import = null)
{
    public const string FileName = "plugin.json";
}

/// <summary>
/// Where <c>aidyn.base</c> came from (ADR 0001). The runtime re-imports when the importer's
/// <see cref="BasePlugin.ImporterVersion"/> or the ROM changes.
/// </summary>
/// <param name="Rom">The ROM's SHA-1.</param>
/// <param name="RomVersion">The version's name, or for an edited ROM, a ROM hack, the name of the version it was made from.</param>
/// <param name="Options">The player's choices for the import. An import without them, before they were recorded, had the defaults.</param>
/// <param name="Edits">
/// For an edited ROM, the parts of it that differ from <paramref name="RomVersion"/>'s (the ROM's <c>RomParts</c>, such as
/// <c>db/Items</c> or <c>code</c>, docs/formats/rom.md#edited-roms); null for the version itself.
/// </param>
public sealed record ImportInfo(int Importer, string Rom, string RomVersion, ImportOptions? Options = null, IReadOnlyList<string>? Edits = null)
{
    /// <summary>The version's name, with ", edited" for an edited ROM.</summary>
    public string Describe() => Edits is null ? RomVersion : RomVersion + ", edited";
}

/// <summary>
/// The player's choices for an import, which the base plugin's manifest records (<see cref="ImportInfo.Options"/>), so the editor
/// and a re-import can tell.
/// </summary>
/// <param name="FixMushroom">
/// Move the Roog Cave's mushroom out of the passage's neck, the correction the importer makes by default
/// (docs/systems/importer.md#the-players-choices). Without it, the mushroom stands where the ROM has it.
/// </param>
/// <param name="WeldSeams">
/// Join the seams where the scenery's meshes miss each other by a hair, which the console shows as dashes of sky
/// (docs/systems/rendering.md#seams-between-meshes). Without it, the meshes are where the ROM has them.
/// </param>
public sealed record ImportOptions(bool FixMushroom = true, bool WeldSeams = true)
{
    public static ImportOptions Default { get; } = new();
}

/// <summary>The base game's plugin, which the importer writes from the user's ROM.</summary>
public static class BasePlugin
{
    /// <summary>The folder it's imported to, under <see cref="DataPaths.Plugins"/>.</summary>
    public const string Folder = "aidyn.base";

    /// <summary>
    /// Raised whenever the importer's output changes, so existing imports are redone. 1 was the
    /// first slice for M1: map sets, chunks, scene objects, actors, and scene and collision assets.
    /// 2 adds locator nodes to scenes and Alaron's head. 3 adds every texture as PNG. 4 writes
    /// vertex colours and tints as linear, and adds terrains and every UI image as PNG.
    /// 5 adds the sky record. 6 gives scenes' billboards a node to turn to the camera and a card that
    /// rolls, and lists the textures each scene scrolls. 7 adds the flags, the journal and the state flags.
    /// 8 adds the dialogue scripts. 9 adds the random skill checks flag to the state flags. 10 adds
    /// every other type of map object, and the loot tables' names. 11 writes the maps a file per map set.
    /// 12 adds the fonts, the string tables and entities' portraits.
    /// 13 gives entities and spells their fields, and adds the stats, skills, weapon skills and progression.
    /// 14 gives weapons, armor, items and loot tables their fields, and adds shops, recipes and the inventory's rules.
    /// 15 gives spells their icons and descriptions, and items their descriptions.
    /// 16 gives spells their place in the spell table, which loading a save orders spellbooks by.
    /// 17 gives collision triangles the object a trigger triangle runs, or a toggle's id (<c>_TARGET</c>).
    /// 18 gives containers their reach, and maps the grid of the objects each cell lists.
    /// 19 names camera objects' flags 0x8, 0x10, 0x100 and 0x200.
    /// 20 gives entities and former dialogue entities their bodies: actor, radius, scale and height.
    /// 21 gives recruitable members their joined, left and died flags, and whether their sheet is kept.
    /// 22 gives weapons, shields and six items their models.
    /// 23 adds the world map and camping. 24 adds the minimaps. 25 adds sequences and samples.
    /// 26 adds the engine's sounds and the map sets' music. 27 adds the weather, on the terrains and its own record. 28 marks the lights that face the camera.
    /// 29 gives maps the neighbours they always draw, and scene objects that go out once reached (Oriana's path lights).
    /// 30 adds the scenes' particle emitters and the cinematics. 31 gives the weather record the rain sky, and how rain and snow are drawn.
    /// 32 marks the scene objects' levels of detail that are empty scenes.
    /// 33 gives the cinematics their titles and each shot its scene, length, captions and fades.
    /// 34 keeps the textures of environment-mapped display lists.
    /// 35 marks the scenes whose transforms mirror a model, and gives the cinematics their aspect ratio.
    /// 36 gives each light node its transform's scale, which tints the light. 37 adds the credits' cards.
    /// 38 adds the new game record. 39 gives each terrain the Battle arenas its battles take, and adds the combat record.
    /// 40 adds to it who never moves in battle.
    /// 41 gives spells and potions their effects (ADR 0020), and adds the magic record.
    /// 42 adds to the combat record the weapons that fly, and Spikes, which may strike in melee.
    /// 43 adds to the combat record the bosses whose AI takes the bosses' styles.
    /// 44 adds to the combat record the boss flags, the weapon classes that drop, the Goblin Ambush's rules and the game over; gives
    /// scripts what follows their end, and terrains their camp ambushes, with the ambush's level tiers on the camping record.
    /// 45 adds to the combat record the combat menus' and Sense Aura's text, which the code keeps as C strings.
    /// 46 adds to the combat record the area spell the AI aims (Fireball) and the flasks that make it spread out.
    /// 47 gives spells and potions what they show in a battle (<c>visuals</c>), and the magic record the actors a refused and a resisted
    /// cast play.
    /// 48 adds to the combat record the Shadow's rules (its aura, slowing, vanishing and merging, with the merge's boost), and to the
    /// Goblin Ambush's encounter its heal as it starts and its hold on Alaron.
    /// 49 adds the triggers (roadmap 2.10): a new game's opening and its script, the scripts' ends that lead to the game over and the
    /// cinematics, which scripts no longer carry, and what follows Roog's cinematic and the ending's.
    /// 50 gives each entity's body the share of its attack's animation at which the blow lands (<c>strike</c>).
    /// 51 gives each scene's locators a node turned by the locator model's rotation, which what a body holds hangs from, and the combat
    /// record the entities whose weapon isn't drawn and those who hold a bow in the other hand.
    /// 52 reads the last of the code's content tables (roadmap 1H): the actors combat always animates (<c>alwaysAnimated</c> on actors),
    /// the title screen's fly-throughs (<c>aidyn:title/0</c>) and the places each map set puts the player by number (<c>spawns</c>).
    /// 53 writes how each potion is used (<c>use</c>: drunk in trek, in a battle, or thrown) and which spells the AI treats as an area
    /// (<c>area</c> on the spell, where the combat record's <c>areaSpells</c> was), docs/systems/magic.md#how-effects-land.
    /// 54 gives the combat record who can't be attacked or cast at (<c>untargetable</c>), apart from who lets the party flee.
    /// 55 turns Alaron toward Oriana where the Goblin Ambush's end leaves him: the original's kept facing is its reversed one.
    /// 56 gives each chunk the world map region flag entering it sets (<c>region</c>).
    /// 57 cuts cut-outs out from an eighth of texel alpha, as the N64's coverage does (<c>alphaCutoff</c> 0.125 for 0.5).
    /// 58 writes how a trapped container's explosion is drawn (<c>aidyn:explosion/0</c>): its particles' texture.
    /// 59 marks a lit list's vertices that the RSP loads second of a pair (<c>TEXCOORD_1</c>'s S of 1), which a body's lights don't reach.
    /// 60 moves the Roog Cave's mushroom (<c>aidyn:mapobject/10/D01/12</c>) and its collision out of the passage's neck (<c>MapCorrections</c>).
    /// 61 gives each title fly-through its animation's length (<c>length</c>), and names its coordinates' origin (<c>originRow</c>, <c>originColumn</c>).
    /// Its manifest later records the import's options (<c>import.options</c>, <see cref="ImportOptions"/>), whose defaults leave the
    /// records as 61 wrote them, and a 61 import without them had the defaults, so the version stayed.
    /// 62 welds the seams between meshes that miss by a hair (<see cref="ImportOptions.WeldSeams"/>).
    /// 63 has Wind on an ally hold combat's weather clear while it lasts (<c>weather</c>'s <c>during</c> 0), where 1.0's sets fog as it ends.
    /// 64 gives each entity's body its combat alpha (<c>alpha</c>): 127 for the seven bosses on actor 0x33DB and the Spirit Wolf, 255 for the rest.
    /// 65 gives each former dialogue entity the sounds 1.0 gives its body (<c>sounds</c>): the profile of the entity at its place in the dialogue entity list.
    /// 66 takes out of the Overworld's chunk scenes what they drew over other chunks' cells: a copy of a chunk is dropped for the chunk
    /// (<c>shows</c>), and the rest moves into the chunk of the cell it's over (<c>fill</c>, <c>aidyn:fill/n</c>), made where there was none;
    /// and marks the chunks Draw Distance's Extended draws the 5×5 round (<c>extended</c>).
    /// 67 cuts the format's noise (the data format overhaul's first slice): no gate that always holds, no <c>pak</c> and none of the four
    /// objects only there without the Expansion Pak, none of the unread fields; the spell's <c>targeting</c>, <c>reagent</c> as an item,
    /// <c>appeal</c> and <c>presentation</c> with its sound; the camera object's <c>ticks</c>, <c>pitch</c> and <c>distance</c>; the scene
    /// object's <c>opened</c> and <c>destroyed</c>; the <c>tripwire</c>; loot's drops as a list with counts; the combat record's
    /// <c>lootGoldMultiplier</c>; and each journal entry listed by its own flag, without the derived flags 5556 on.
    /// 68 is the format's second slice (docs/systems/plugins.md): weapons and armor are items with a kind (<c>aidyn:item/0x07xx</c>), their
    /// requirements and bonuses keyed by stat, skill and element; the dialogue entities are entities with no sheet, the four twins
    /// merged into their entities; the sheet's skills and stats keyed by ID and its weapons named; the combat, inventory, magic and
    /// progression lists about one entity or item on it; and schools, elements and animation requests are records, weapon skills
    /// in place of weapon classes.
    /// 69 is the format's third slice (docs/systems/scripts.md#the-format): <c>dialogue</c> records are <c>script</c> records (<c>aidyn:script/0xHHHH</c>), one
    /// file each under <c>records/scripts/</c> with a <c>label</c>; each node names its <c>speaker</c>, and SetSpeaker is gone; ops are
    /// typed and polymorphic on <c>op</c>, naming their actor, with one <c>condition</c> and one <c>effect</c> per node; the script map
    /// object is <c>script</c> with <c>plays</c> and <c>marks</c>, a reference point's <c>id</c> is its <c>mark</c>; and triggers' <c>if</c>
    /// and <c>do</c> hold the same ops.
    /// 70 is the format's fourth slice (docs/formats/maps.md#chunks-in-the-base-plugin): a <c>chunk</c> record per cell (<c>aidyn:chunk/8/C05</c>), one file each under
    /// <c>records/chunks/&lt;set&gt;/</c> and read on first use, holding what the map set's chunk entry and the <c>map</c> record held,
    /// the shared Borg9s copied into each cell, its collision an asset of its own (<c>aidyn:collision/0xHHHH</c>); map objects keyed by
    /// their chunk (<c>aidyn:mapobject/8/C05/17</c>); references to a cell as chunk IDs, arenas among them; the minimap on its map set;
    /// monster parties as <c>npc</c> and <c>encounter</c>, an npc's stand-in enemies dropped and its <c>stage</c>; and a battle's own
    /// rules (<c>battleRules</c>) on the script, npc or encounter that starts it.
    /// 71 puts the first spell's and first potion's help and the new journal entry's notice on triggers (<c>spell.trained</c>,
    /// <c>item.gained</c>, <c>journal.added</c>), with <c>message.show</c> and <c>check.subjectKind</c>, and drops the
    /// progression record's <c>firstSpellFlag</c> and the inventory record's <c>firstPotionFlag</c>.
    /// 72 makes each Overworld cell that's open sea, a fill of flat water and nothing else, a square of the sea, and cuts other chunks'
    /// sea at its edge.
    /// 73 drops a fill's half-alpha sea where opaque sea lies at its height (S20), and no longer takes the opaque sea for a copy of it.
    /// 74 lays the squares of sea that touch at one height, ends their grid on the cell's edge exactly, and hangs a skirt under each.
    /// 75 hangs a skirt under every fill's opaque sea where it ends on its cell's edge (J20 beside K20).
    /// 76 drops the skirts, which showed through the shallows, and meets the water instead: a square's edge takes the points and
    /// heights of the water beside it, eased in over 20, and a fill's sea a real chunk's (<c>SeaRims</c>).
    /// 77 leaves the islands' scenes whole, as 1.0 draws them: Namer's Isle and Chaos Isle aren't cut, and nothing is made from their art.
    /// 78 welds the islands' scenes wherever they meet, however far past their cells (Namer's Isle's sea along x 200).
    /// 79 lays a floor of sea under the islands' water, below the deepest seabed, so the sky doesn't show under the shallows (<c>SeaFloors</c>).
    /// 80 closes that gap instead of hiding it: ground just under a shore, where see-through water turns opaque, rises onto it, Namer's
    /// Isle's seabed's rim (<c>SeamWelds</c>), and the floor goes.
    /// 81 gives Cadme's "Farewell." (1446 node 6) a copy for Alaron's way in, so it's hers after her closing lines, as 1.0 shows it.
    /// 82 gives each entity from the dialogue entity table <c>trainsAs</c>, the entity DB's record at its place, which 1.0 teaches from:
    /// Fyrsil teaches as STUG02.
    /// 83 takes it away again: that was 1.0 reading the wrong table, which the user chose not to keep, so Fyrsil teaches nothing.
    /// 84 carries the Goblin Ambush's end and the Shadow's cinematic as triggers on <c>battle.ended</c>, the camp scenes on
    /// <c>camp.started</c> and the cheats on <c>cheat.entered</c>, in place of the battle rules' <c>end</c>, the Shadow's <c>cinematic</c>
    /// and the camping record's <c>scenes</c>.
    /// 85 gives the skills their checks (docs/systems/characters.md#skill-checks), each skill's <c>checks</c> (its script check, locks, traps, the harvest, secret
    /// doors, crafting and the battle's ambush roll), the progression record the step table (<c>steps</c>, read from the ROM), and
    /// the camping record the skill that lowers its ambush (<c>skill</c>, with <c>rangerCap</c> now <c>skillCap</c>).
    /// 86 gives the skills their actions (docs/systems/characters.md#skill-actions), each skill's <c>actions</c> and <c>actionsTitle</c> (the Healer's Lay On Hands,
    /// Heal With Herbs and Restore, the Troubadour's Perform, the Alchemist's and the Mechanic's crafting), with the <c>heal</c>
    /// effect's <c>amount</c>, the <c>restoreStat</c> and <c>performance</c> effects and a check's <c>passesAtTotal</c>, in place of
    /// the combat text's three skill rows.
    /// 87 gives the combat record its hitting (docs/systems/combat-actions.md#an-attack): each attack's chance, critical roll and damage, the shield defence, protection
    /// and the blow from behind as terms and factors; Strength's record its <c>tiers</c>, read from the ROM; and the magic record's
    /// cast chance its <c>critical</c>.
    /// 88 writes the AI (docs/systems/combat-ai.md#the-ai-record), <c>aidyn:ai/0</c>: its style table, scores' weights, morale rows, leader, flight and arms, which the
    /// combat record names as its <c>ai</c>; the thirteen bosses' <c>bossStyle</c> becomes their <c>restyle</c>.
    /// 89 writes the wanderers (docs/systems/wanderers.md#wandering-noticing-and-chasing), <c>aidyn:wanderers/0</c>: how they notice, sneak is worked out, chase, ambush and face the
    /// player; and each npc's and encounter's <c>hunts</c>.
    /// 90 makes the derived flags over the runs of flags 1.0 keeps numbers in checks of the numbers themselves (ADR 0046): the calendar's,
    /// the rain's and the party's best stats and skills'. The state flags record no longer names the runs, whose flags lose their labels.
    /// 91 gives the combat record its <c>round</c>, <c>field</c>, <c>enemies</c>, <c>rewards</c> and <c>improvement</c> (docs/systems/combat.md#a-turn), Dexterity's
    /// record its <c>turns</c> and its <c>field</c>, read from the ROM as the enemies' <c>trim</c> is, and the performance its
    /// <c>improvement</c>; the magic record's becomes the same five numbers in place of its share alone.
    /// 92 writes the aspects (docs/systems/magic.md#the-records), <c>aidyn:aspect/1</c> and <c>/2</c>, which entities, items and spells name; the elements' <c>school</c>,
    /// <c>aspect</c> and <c>everySpell</c>; Chaos's <c>spellbook</c>; a spell's <c>needsAspect</c> in place of two specials; and names the parts of
    /// the day in the magic record's cast chance, whose factors by the moon are Lunar's.
    /// 93 takes Alaron out of the code (ADR 0049): his body's <c>fallsStraight</c>, the sounds record's <c>body</c>, and <c>{player}</c> and
    /// <c>{PLAYER}</c> in the cinematics' captions.
    /// 94 gives each map set its <c>minPlayerRadius</c> (docs/systems/movement.md), the 0.5 the player's sphere is in the original.
    /// 95 writes what effects do (docs/systems/magic.md#the-effect-vocabulary): Cheat Death's and Photosynthesis's <c>perMargin</c>, Sense Aura's
    /// levels, the blasts' <c>falloff</c>, and Acid's <c>amount</c> and duration; a placed spell's <c>radius</c> and Sense Aura's <c>anyDistance</c>,
    /// with Teleportation the caster's alone; the magic record's <c>cost</c>, <c>levelsPerTarget</c> and <c>potionMargin</c>; and what the
    /// Shadow <c>bars</c> and <c>harms</c>.
    /// 96 writes the container kinds (docs/systems/items.md#container-kinds), <c>aidyn:containerkind/0</c> to <c>/7</c>, which containers name and which have
    /// the opening sounds the sounds record had; Merchant's <c>barter</c> and <c>appraise</c> checks; the inventory record's <c>leastSale</c> and
    /// <c>appraisal</c>; the explosion record's <c>trap</c>; and an item's <c>battery</c> in place of a bonus to Stamina, with whether its
    /// spell <c>spendsCharges</c> and it's <c>goneWhenSpent</c>.
    /// 97 writes the calendar (docs/systems/weather.md#the-calendar), <c>aidyn:calendar/0</c>: the clock's speed, weeks, seasons with their names, parts of the
    /// day and moon; the new game record's <c>date</c>, <c>wind</c> and <c>firstWeather</c>; the camping record's <c>hours</c> in place of
    /// <c>effectTicks</c>, and <c>party.campHeal</c>'s <c>heal</c> and <c>hours</c>; the title record's <c>cards</c>; how long each of the sounds
    /// record's <c>thunder</c> plays; and the help menu's script, on <c>aidyn:game/0</c>.
    /// 98 writes the combat record's <c>spawns</c>, <c>fleeing</c> and <c>loses</c> (docs/systems/combat.md#the-arenas), an entity's <c>sheet.chest</c> and
    /// <c>combat.spawnLetter</c>, a battle's spared loss's line, hold and waking hour, and <c>aidyn:game/0</c>'s <c>memory</c>.
    /// 99 writes the AI record's <c>morale.checks</c>, <c>danger</c> and <c>flight.name</c> (docs/systems/combat-ai.md#the-ai-record), the combat record's
    /// <c>visuals</c> and <c>flaskSkill</c> (docs/systems/combat-actions.md#what-the-bodies-hold), and the weapon skills' <c>strikesInMelee</c>.
    /// 100 writes the backdrops (<c>aidyn:backdrop/n</c>, docs/systems/ui.md#books-and-the-help-menu), which a backdrop's or the help menu's
    /// <c>backdrop</c> names in place of its picture number, and a terrain's <c>camera</c> (docs/systems/cameras.md#which-mode).
    /// 101 writes the <c>partOfDay</c> effect's <c>part</c> and <c>skyHour</c> (docs/systems/magic.md#the-effect-vocabulary), the Thief's
    /// <c>checks.lockLevels</c> (docs/systems/characters.md#skill-checks), and each skill action's <c>text</c>, its result lines with named
    /// placeholders (docs/systems/characters.md#skill-actions).
    /// 102 writes the wanderers record's <c>chase.sight</c> (docs/systems/wanderers.md#wandering-noticing-and-chasing), the explosion record's
    /// <c>fire</c>, <c>thrown</c>, <c>flames</c> and <c>burst</c> (docs/systems/map-objects.md#containers), and the weather record's <c>skyChange</c>,
    /// <c>area</c> and its looks' sizes and fades (docs/systems/weather.md#rain-and-snow).
    /// 103 writes the magic record's cast and resist weights as maps by stat, <c>chance.stats</c> and <c>baseStats</c>, <c>resist.stats</c> and
    /// <c>baseStats</c>, in place of their fields named for the original's stats (docs/systems/characters.md#a-mods-own-stats-and-skills).
    /// 104 writes entities, actors, sequences and emitters a file each (docs/systems/plugins.md#lazy-loading), leaves a field out where it's
    /// none, nothing, zero or false (docs/systems/plugins.md#how-records-are-written), and drops the fields nothing read: a chunk's <c>borg</c>,
    /// an item's <c>aiSpreadOrder</c>, a school's <c>dispellable</c>, the inventory's <c>defaultIcon</c>, the sky's sun and moon <c>height</c>,
    /// a request's <c>description</c>, an emitter's <c>textureSlot</c>, a map object's <c>reachable</c> and a footstep surface's <c>keys</c>.
    /// 105 writes a title fly-through's <c>origin</c> as a cell, <c>{ "row", "column" }</c>, in place of a chunk ID no chunk had, and no
    /// <c>actor.hold</c> of a spell ID (docs/systems/scripts.md), so that every reference names a record or asset there is
    /// (docs/systems/plugins.md#references).
    /// 106 writes every field by ADR 0051's names (docs/adr/0051-how-content-comes-out-of-the-code.md#names-and-values): the same values
    /// under new names, such as an op's <c>entity</c> for its <c>actor</c>, <c>done</c> for <c>doneFlag</c>, <c>referencePoint</c> for
    /// <c>refPoint</c>, <c>battle.approach</c> and <c>battle.pace</c>, and Sense Aura's lines with <c>{name}</c> placeholders.
    /// 108 writes the objects a chunk's grid cells list on the objects, as their <c>cells</c> or <c>unlisted</c>, for the kinds something
    /// weighs by them, and the grid as its shape alone (docs/formats/maps.md#the-grid-in-the-base-plugin); and a flag record only for a flag
    /// with something to say, the numbers skipping the rest (docs/systems/flags.md#the-records).
    /// 109 writes an actor's states with their <c>index</c>, a positional keyed list (docs/formats/actors.md); the body kinds' footsteps as
    /// records, <c>aidyn:footsteps/n</c>, which a body's <c>sounds.footsteps</c> names in place of its kind's number; and <c>sound.play</c>
    /// naming the sequence it plays, the sounds record without its script sound table (docs/systems/audio.md#bodies-sounds).
    /// </summary>
    public const int ImporterVersion = 109;

    /// <summary>
    /// What's wrong with the imported base plugin under <paramref name="pluginsDirectory"/>, worded for the player, or null if
    /// it's there and the current importer wrote it: it hasn't been imported, or it was imported by another importer, so
    /// it's to be imported again. It reads only the base plugin's manifest. The runtime, the CLI and the editor all go by this.
    /// </summary>
    public static string? Diagnose(string pluginsDirectory)
    {
        var directory = Path.Combine(pluginsDirectory, Folder);
        if (!File.Exists(Path.Combine(directory, PluginManifest.FileName)))
            return $"The game hasn't been imported. Run: hbht import <rom>\n(looked in {directory})";
        ImportInfo? import;
        try
        {
            import = Plugin.Open(directory).Manifest.Import;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return $"The import can't be read ({e.Message}). Run: hbht import <rom>";
        }
        return import?.Importer == ImporterVersion
            ? null
            : $"The import is out of date (imported by importer {import?.Importer.ToString() ?? "unknown"}, now {ImporterVersion}). Run: hbht import <rom>";
    }

    /// <summary>Whether there's a base plugin under <paramref name="pluginsDirectory"/>, current or not.</summary>
    public static bool IsImported(string pluginsDirectory) => File.Exists(Path.Combine(pluginsDirectory, Folder, PluginManifest.FileName));

    /// <summary>What the base plugin under <paramref name="pluginsDirectory"/> was imported from, or null if there's none to read.</summary>
    public static ImportInfo? ImportOf(string pluginsDirectory)
    {
        if (!IsImported(pluginsDirectory))
            return null;
        try
        {
            return Plugin.Open(Path.Combine(pluginsDirectory, Folder)).Manifest.Import;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Throws an <see cref="IOException"/> with <see cref="Diagnose"/>'s words if the base plugin isn't there and current.</summary>
    public static void Require(string pluginsDirectory)
    {
        if (Diagnose(pluginsDirectory) is { } problem)
            throw new IOException(problem);
    }
}

/// <summary>
/// Where the importer writes and the runtime reads, outside the repository: the data folder (<see cref="Root"/>), with the plugins,
/// the saves and the settings.
/// </summary>
public static class DataPaths
{
    /// <summary>The environment variable that sets the data folder outright, which tests, tools and development use.</summary>
    public const string Variable = "HBHT_DATA";

    /// <summary>The file beside a portable install's executables that keeps its data beside them.</summary>
    public const string PortableMarker = "portable.txt";

    /// <summary>The data folder's name in a portable install's folder, and in the local application data folder.</summary>
    public const string PortableFolder = "data", InstalledFolder = "HBHT";

    private static string? _appFolder;

    /// <summary>
    /// The folder the exported program runs from, which its boot node hands in first thing (<c>AppFolder.Use</c>), so a portable
    /// install is found. The CLI, the tests and the program in development never set it.
    /// </summary>
    public static void UseAppFolder(string? folder) => _appFolder = folder;

    /// <summary>
    /// The data folder: <c>HBHT_DATA</c> if set; else a portable install's <c>data</c> beside the executables, when the app folder
    /// holds <c>portable.txt</c> or already holds an import there (<c>data/plugins/aidyn.base</c>); else <c>HBHT</c> in the local
    /// application data folder (<c>%LOCALAPPDATA%</c> on Windows, <c>~/.local/share</c> on Linux).
    /// </summary>
    public static string Root => Resolve(Environment.GetEnvironmentVariable(Variable), _appFolder,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary><see cref="Root"/>'s rule over what it reads: the variable's value, the app folder and the local application data folder.</summary>
    public static string Resolve(string? variable, string? appFolder, string localApplicationData)
    {
        if (variable is { Length: > 0 })
            return variable;
        if (appFolder is { Length: > 0 })
        {
            var portable = Path.Combine(appFolder, PortableFolder);
            if (File.Exists(Path.Combine(appFolder, PortableMarker)) || Directory.Exists(Path.Combine(portable, "plugins", BasePlugin.Folder)))
                return portable;
        }
        return Path.Combine(localApplicationData, InstalledFolder);
    }

    /// <summary>
    /// The ROM the editor's import page last imported from, a path on one line, which it offers again: beside the plugins folder
    /// it imported into, so in the data folder for the data folder's own.
    /// </summary>
    public static string LastRomFor(string pluginsDirectory) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginsDirectory))) ?? pluginsDirectory, "rom.txt");

    public static string Plugins => Path.Combine(Root, "plugins");

    public static string Base => Path.Combine(Plugins, BasePlugin.Folder);

    /// <summary>Where saved games go (<see cref="Saves.SaveGame"/>).</summary>
    public static string Saves => Path.Combine(Root, "saves");

    /// <summary>The player's settings: volumes, graphics and fidelity (<c>HBHT.Core.Settings</c>).</summary>
    public static string Settings => Path.Combine(Root, "settings.json");
}
