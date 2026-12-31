using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>How a base-game record of a type is keyed (ADR 0004).</summary>
public enum KeyKind
{
    /// <summary>The DB record's full u16 <c>ItemID</c>, as <c>0x</c> and four uppercase hex digits: <c>aidyn:entity/0x023F</c>.</summary>
    Db,
    /// <summary>The Borg's archive index, as <c>0x</c> and four uppercase hex digits: <c>aidyn:scene/0x0A0E</c>.</summary>
    Borg,
    /// <summary>A decimal index without leading zeros: <c>aidyn:flag/47</c>; a singleton's is 0.</summary>
    Decimal,
    /// <summary>A name, spelled as a mod's are, for what the original has no number for: <c>aidyn:menu/conversation</c>.</summary>
    Name,
    /// <summary>
    /// A chunk's: its map set's decimal number, then the original's name for its cell (<c>ChunkRecord.NameOf</c>):
    /// <c>aidyn:chunk/8/C05</c>. In a mod, a name: <c>mymod:chunk/hermit_isle</c>.
    /// </summary>
    Chunk,
    /// <summary>
    /// A map object's: its chunk's key, then its decimal index within the chunk: <c>aidyn:mapobject/8/C05/17</c>. In a mod's chunk, the
    /// chunk's name then the index: <c>mymod:mapobject/hermit_isle/3</c>.
    /// </summary>
    MapObject,
    /// <summary>A file's: its path in the plugin's folder for them, whatever plugin that is: <c>mymod:lua/quests/bounty.lua</c> (<see cref="LuaFiles.IdOf"/>).</summary>
    File,
    /// <summary>One of a fixed few: whom a script means by a place rather than by name, <c>hbht:who/companion/1</c> (<see cref="Records.Who"/>).</summary>
    Who,
}

/// <summary>What the registry knows of a record type.</summary>
/// <param name="Name">The type as IDs spell it.</param>
/// <param name="Class">The class its records read as, or null for a type with no records of its own: an asset's, or a map object's.</param>
/// <param name="Key">How its base-game keys are spelled.</param>
/// <param name="Singleton">Whether there's one record, <c>aidyn:&lt;type&gt;/0</c>, which plugins patch rather than add to.</param>
/// <param name="Views">Other classes its records read as: <see cref="DbRecord"/> reads a DB record's name, portrait, body and sounds alone.</param>
/// <param name="LazyFolder">
/// The folder under the base plugin's <c>records/</c> that holds its records a file each, by their key (<c>records/chunks/8/C05.json</c>),
/// which the plugin set reads only once one is asked for (docs/systems/plugins.md#lazy-loading); null for a type the base plugin writes otherwise.
/// </param>
public sealed record RecordTypeInfo(string Name, Type? Class, KeyKind Key, bool Singleton = false, IReadOnlyList<Type>? Views = null,
    string? LazyFolder = null)
{
    /// <summary>Whether its records read as <paramref name="type"/>: the class or a view.</summary>
    public bool Reads(Type type) => type == Class || Views?.Contains(type) == true;

    /// <summary>The one record's ID, for a singleton type.</summary>
    public RecordId SingletonId => Singleton ? RecordId.Decimal(Name, 0) : throw new InvalidOperationException($"There are many {Name} records.");
}

/// <summary>
/// The fixed registry of record types (ADR 0004): each type's name, class, key shape and whether there's one of it
/// (<see cref="Info"/>). Borg assets are named by what they are, and one archive index space is shared by all of them, so
/// <c>aidyn:scene/0x0A0E</c> is Borg 0x0A0E. Scenes, textures, UI images, samples and animations are assets alone, with
/// no record and no class; a map object is nested in its chunk's record.
/// </summary>
public static class RecordTypes
{
    // DB records, keyed by ItemID.
    /// <summary>Anyone who stands, talks or fights, with or without a character sheet (docs/systems/characters.md#the-records).</summary>
    public const string Entity = "entity";
    public const string Spell = "spell";
    /// <summary>Any item: weapons, armor and shields among them (docs/systems/items.md#the-records).</summary>
    public const string Item = "item";
    /// <summary>A loot table (<c>ChestDB</c>), which containers and npcs and encounters roll.</summary>
    public const string Loot = "loot";

    // Event flags, keyed by their decimal index.
    public const string Flag = "flag";

    // Borg assets, keyed by archive index.
    public const string Texture = "texture";
    public const string Scene = "scene";
    public const string Animation = "animation";
    public const string Actor = "actor";
    public const string Image = "image";
    /// <summary>
    /// A Borg9's collision, an asset alone (<c>assets/aidyn/collision/0xHHHH.glb</c>), which every chunk the Borg9 is copied into names
    /// (docs/formats/maps.md#chunks-in-the-base-plugin).
    /// </summary>
    public const string Collision = "collision";
    public const string Sample = "sample";
    public const string Sequence = "sequence";
    /// <summary>A Borg13: a conversation, cut-scene, backdrop, sign or the help menu (docs/systems/scripts.md#the-format).</summary>
    public const string Script = "script";

    /// <summary>
    /// One cell of a map set, with its scenery, collision and map objects (docs/formats/maps.md#chunks-in-the-base-plugin): <c>aidyn:chunk/8/C05</c>, keyed by its map set's
    /// number and the original's name for the cell.
    /// </summary>
    public const string Chunk = "chunk";

    /// <summary>A map object, nested in its <see cref="Chunk"/>: <c>aidyn:mapobject/8/C05/17</c>.</summary>
    public const string MapObject = "mapobject";

    /// <summary>A set of chunks loaded as one world, keyed by the original's set number.</summary>
    public const string MapSet = "mapset";

    /// <summary>A terrain type, which chunks carry, keyed by its decimal number.</summary>
    public const string Terrain = "terrain";

    /// <summary>A journal entry, keyed by its decimal position in the journal.</summary>
    public const string Journal = "journal";

    /// <summary>Which flags the engine itself writes and reads, such as the new journal entry's. There's one, <c>aidyn:stateflags/0</c>.</summary>
    public const string StateFlags = "stateflags";

    /// <summary>The World tab's map: its pieces, towns and the party's ring. There's one, <c>aidyn:worldmap/0</c>.</summary>
    public const string WorldMap = "worldmap";


    /// <summary>How camping goes: the ambush, the heal and the camp scenes. There's one, <c>aidyn:camping/0</c>.</summary>
    public const string Camping = "camping";

    /// <summary>What combat keeps of content that isn't about one entity or battle: the fallback enemy, the default arena, loot's gold multiplier, its text, the game over scene and the Shadow's rules. There's one, <c>aidyn:combat/0</c>.</summary>
    public const string Combat = "combat";

    /// <summary>Casting's numbers: the chance, the resist roll, a round's ageing and the rest (ADR 0020). There's one, <c>aidyn:magic/0</c>.</summary>
    public const string Magic = "magic";

    /// <summary>What the outdoor sky draws: its sun, moon, stars, clouds and lens flare. There's one, <c>aidyn:sky/0</c>.</summary>
    public const string Sky = "sky";

    /// <summary>A font: its sheet, its glyphs' widths and which character draws which, keyed by its decimal number.</summary>
    public const string Font = "font";

    /// <summary>A string table, keyed by its decimal position in the ROM.</summary>
    public const string Strings = "strings";

    /// <summary>An attribute or the level, keyed by the original's decimal stat number.</summary>
    public const string Stat = "stat";

    /// <summary>A skill, keyed by the original's decimal skill number.</summary>
    public const string Skill = "skill";

    /// <summary>A weapon skill, keyed by the original's decimal weapon class; 11 is the shield.</summary>
    public const string WeaponSkill = "weaponskill";

    /// <summary>A school of magic, keyed by the original's decimal number (docs/systems/magic.md#the-records).</summary>
    public const string School = "school";

    /// <summary>A damage and resistance element, keyed by the original's decimal number (docs/systems/magic.md#the-records).</summary>
    public const string Element = "element";

    /// <summary>An aspect, keyed by the original's decimal number (docs/systems/magic.md#the-records).</summary>
    public const string Aspect = "aspect";

    /// <summary>What a container is, a chest, a herb source and so on, keyed by the original's decimal number (docs/systems/items.md#container-kinds).</summary>
    public const string ContainerKind = "containerkind";

    /// <summary>An animation request a body asks its actor for, keyed by the original's decimal number (docs/formats/actors.md).</summary>
    public const string Request = "request";

    /// <summary>A way of holding something that a mod adds to the engine's few (<see cref="Records.Grips"/>), which have IDs in its own namespace, <c>hbht:grip/hilt</c>, and no records. The base game's plugin has none.</summary>
    public const string Grip = "grip";

    /// <summary>
    /// What someone's face shows, <c>hbht:expression/smile</c> or a mod's own <c>mymod:expression/smirk</c> (docs/formats/actors.md#expressions). The base plugin has none: the engine's are few, with no record (<see cref="Records.Expressions"/>).
    /// </summary>
    public const string Expression = "expression";

    /// <summary>How characters level and train. There's one, <c>aidyn:progression/0</c>.</summary>
    public const string Progression = "progression";

    /// <summary>A shop, keyed by its decimal position in the original's shop DB.</summary>
    public const string Shop = "shop";

    /// <summary>A potion or piece of armor a skill makes, keyed by a decimal number: potions first.</summary>
    public const string Recipe = "recipe";

    /// <summary>How the party carries, buys and finds items. There's one, <c>aidyn:inventory/0</c>.</summary>
    public const string Inventory = "inventory";

    /// <summary>The sounds engine code plays: the menus', the scripts', the weather's and so on. There's one, <c>aidyn:sounds/0</c>.</summary>
    public const string Sounds = "sounds";

    /// <summary>
    /// A kind of body's footsteps by surface, keyed by the original's decimal body kind (1–5), which an entity's <c>sounds.footsteps</c>
    /// names (docs/systems/audio.md#bodies-sounds).
    /// </summary>
    public const string Footsteps = "footsteps";

    /// <summary>How the weather changes. There's one, <c>aidyn:weather/0</c>.</summary>
    public const string Weather = "weather";

    /// <summary>A scene's particle emitters, keyed by the scene's archive index, as <c>aidyn:emitters/0x2BCB</c> for Oriana's.</summary>
    public const string Emitters = "emitters";

    /// <summary>One of the four cinematics, keyed by its decimal place in the cinematic table: 0 is the opening.</summary>
    public const string Cinematic = "cinematic";

    /// <summary>A cinematic's shot that's made of the game's places and people (docs/systems/cinematics.md#composed-shots). Only mods have them.</summary>
    public const string Shot = "shot";

    /// <summary>A composed shot's camera's move, made elsewhere and brought in: an asset alone (docs/systems/cinematics.md#a-move-from-blender). Only mods have them.</summary>
    public const string CameraMove = "cameramove";

    /// <summary>The credits' cards. There's one, <c>aidyn:credits/0</c>.</summary>
    public const string Credits = "credits";

    /// <summary>How a new game starts: where the player arrives and who leads. There's one, <c>aidyn:newgame/0</c>.</summary>
    public const string NewGame = "newgame";

    /// <summary>The title screen: the intro cards before it and the fly-throughs behind its menu. There's one, <c>aidyn:title/0</c>.</summary>
    public const string Title = "title";

    /// <summary>How time goes: the clock's speed, the weeks and seasons, the parts of the day and the moon. There's one, <c>aidyn:calendar/0</c>.</summary>
    public const string Calendar = "calendar";

    /// <summary>What the engine asks for that's no one system's, such as the help menu's script. There's one, <c>aidyn:game/0</c>.</summary>
    public const string Game = "game";

    /// <summary>A trigger: on an event, if its conditions hold, its effects (roadmap 2.10), keyed by a decimal number.</summary>
    public const string Trigger = "trigger";

    /// <summary>What a trap does as it goes off, and how a container's explosion is drawn. There's one, <c>aidyn:explosion/0</c>.</summary>
    public const string Explosion = "explosion";

    /// <summary>
    /// A chunk's fill (<see cref="Records.ChunkRecord.Fill"/>): an asset alone, a glTF of what other chunks' scenes drew over its cell, keyed by
    /// a decimal number.
    /// </summary>
    public const string Fill = "fill";

    /// <summary>
    /// A font's outlines: an asset alone, a TTF or an OTF of a mod's, which a font record names with the size it's drawn at (docs/formats/text.md#a-font-from-a-ttf-or-an-otf).
    /// The base game has none.
    /// </summary>
    public const string Typeface = "typeface";

    /// <summary>How the combat AI plays: its styles, scores, morale, leader, flight and arms (docs/systems/combat-ai.md#the-ai-record), keyed by a decimal number; the base game's is <c>aidyn:ai/0</c>.</summary>
    public const string Ai = "ai";

    /// <summary>
    /// How trek's wanderers notice, hunt and give up (docs/systems/wanderers.md#wandering-noticing-and-chasing), keyed by a decimal number; the base game's, <c>aidyn:wanderers/0</c>, is what
    /// a wanderer that names none plays by.
    /// </summary>
    public const string Wanderers = "wanderers";

    /// <summary>
    /// How a backdrop's page is dressed: its picture, colours and shadow (docs/systems/ui.md#books-and-the-help-menu), keyed by the original's decimal
    /// picture number, which a backdrop script names.
    /// </summary>
    public const string Backdrop = "backdrop";

    /// <summary>
    /// A menu or a part of the screen's display, as elements a mod can patch one by one (docs/systems/menus.md), keyed by a name. The game record names the one used for each
    /// kind (<see cref="Records.GameRecord.Menus"/>).
    /// </summary>
    public const string Menu = "menu";

    /// <summary>What the player picks the menus to be like in the options (docs/systems/menus.md#styles), keyed by a name, which menus' <c>styles</c> name.</summary>
    public const string MenuStyle = "menustyle";

    /// <summary>How a menu's boxes and text look (docs/systems/menus.md#looks), keyed by a name, which menus' elements name.</summary>
    public const string MenuLook = "menulook";

    /// <summary>A switch of a mod's own for the player, in the options (docs/systems/menus.md#a-players-switches), keyed by a name.</summary>
    public const string Setting = "setting";

    /// <summary>
    /// A plugin's Lua file, by its path in <c>lua/</c>: <c>mymod:lua/bounty.lua</c>. No record names one so, as an op names its file <c>mymod:bounty.lua</c>: it's what the catalog,
    /// and so the editor and the command line, list and open the file by (docs/systems/lua.md#the-file-as-an-entry).
    /// </summary>
    public const string Lua = "lua";

    /// <summary>
    /// Whom a script means by a place rather than by name: the party's leader, a companion, or whoever a called script is about (<see cref="Records.Who"/>). Only
    /// scripts name one, where an entity goes, and there's no record of any.
    /// </summary>
    public const string Who = "who";

    private static readonly Type[] DbViews = [typeof(DbRecord)];

    /// <summary>Every type, in the registry's order: the DB records, the flags, the Borgs, then the rest as they were added.</summary>
    public static IReadOnlyList<RecordTypeInfo> Registry { get; } =
    [
        new(Entity, typeof(EntityRecord), KeyKind.Db, Views: DbViews, LazyFolder: "entities"),
        new(Spell, typeof(SpellRecord), KeyKind.Db, Views: DbViews),
        new(Item, typeof(ItemRecord), KeyKind.Db, Views: DbViews),
        new(Loot, typeof(LootRecord), KeyKind.Db, Views: DbViews),
        new(Flag, typeof(FlagRecord), KeyKind.Decimal),
        new(Texture, null, KeyKind.Borg),
        new(Scene, null, KeyKind.Borg),
        new(Animation, null, KeyKind.Borg),
        new(Actor, typeof(ActorRecord), KeyKind.Borg, LazyFolder: "actors"),
        new(Image, null, KeyKind.Borg),
        new(Collision, null, KeyKind.Borg),
        new(Sample, null, KeyKind.Borg),
        new(Sequence, typeof(SequenceRecord), KeyKind.Borg, LazyFolder: "sequences"),
        new(Script, typeof(ScriptRecord), KeyKind.Borg, LazyFolder: "scripts"),
        new(Chunk, typeof(ChunkRecord), KeyKind.Chunk, LazyFolder: "chunks"),
        new(MapObject, null, KeyKind.MapObject),
        new(MapSet, typeof(MapSetRecord), KeyKind.Decimal),
        new(Terrain, typeof(TerrainRecord), KeyKind.Decimal),
        new(Sky, typeof(SkyRecord), KeyKind.Decimal, Singleton: true),
        new(Journal, typeof(JournalRecord), KeyKind.Decimal),
        new(StateFlags, typeof(StateFlagsRecord), KeyKind.Decimal, Singleton: true),
        new(WorldMap, typeof(WorldMapRecord), KeyKind.Decimal, Singleton: true),
        new(Camping, typeof(CampingRecord), KeyKind.Decimal, Singleton: true),
        new(Font, typeof(FontRecord), KeyKind.Decimal),
        new(Strings, typeof(StringsRecord), KeyKind.Decimal),
        new(Stat, typeof(StatRecord), KeyKind.Decimal),
        new(Skill, typeof(SkillRecord), KeyKind.Decimal),
        new(WeaponSkill, typeof(SkillRecord), KeyKind.Decimal),
        new(Progression, typeof(ProgressionRecord), KeyKind.Decimal, Singleton: true),
        new(Shop, typeof(ShopRecord), KeyKind.Decimal),
        new(Recipe, typeof(RecipeRecord), KeyKind.Decimal),
        new(Inventory, typeof(InventoryRecord), KeyKind.Decimal, Singleton: true),
        new(Sounds, typeof(SoundsRecord), KeyKind.Decimal, Singleton: true),
        new(Footsteps, typeof(FootstepsRecord), KeyKind.Decimal),
        new(Weather, typeof(WeatherRecord), KeyKind.Decimal, Singleton: true),
        new(Emitters, typeof(EmittersRecord), KeyKind.Borg, LazyFolder: "emitters"),
        new(Cinematic, typeof(CinematicRecord), KeyKind.Decimal),
        new(Shot, typeof(ShotRecord), KeyKind.Decimal),
        new(CameraMove, null, KeyKind.Decimal),
        new(Credits, typeof(CreditsRecord), KeyKind.Decimal, Singleton: true),
        new(NewGame, typeof(NewGameRecord), KeyKind.Decimal, Singleton: true),
        new(Title, typeof(TitleRecord), KeyKind.Decimal, Singleton: true),
        new(Calendar, typeof(CalendarRecord), KeyKind.Decimal, Singleton: true),
        new(Game, typeof(GameRecord), KeyKind.Decimal, Singleton: true),
        new(Combat, typeof(CombatRecord), KeyKind.Decimal, Singleton: true),
        new(Magic, typeof(MagicRecord), KeyKind.Decimal, Singleton: true),
        new(Trigger, typeof(TriggerRecord), KeyKind.Decimal),
        new(Explosion, typeof(ExplosionRecord), KeyKind.Decimal, Singleton: true),
        new(School, typeof(SchoolRecord), KeyKind.Decimal),
        new(Element, typeof(ElementRecord), KeyKind.Decimal),
        new(Aspect, typeof(AspectRecord), KeyKind.Decimal),
        new(Request, typeof(RequestRecord), KeyKind.Decimal),
        new(Grip, typeof(GripRecord), KeyKind.Decimal),
        new(Expression, typeof(ExpressionRecord), KeyKind.Decimal),
        new(ContainerKind, typeof(ContainerKindRecord), KeyKind.Decimal),
        new(Fill, null, KeyKind.Decimal),
        new(Ai, typeof(AiRecord), KeyKind.Decimal),
        new(Wanderers, typeof(WanderersRecord), KeyKind.Decimal),
        new(Backdrop, typeof(BackdropRecord), KeyKind.Decimal),
        new(Typeface, null, KeyKind.Decimal),
        new(Menu, typeof(MenuRecord), KeyKind.Name),
        new(MenuStyle, typeof(MenuStyleRecord), KeyKind.Name),
        new(MenuLook, typeof(MenuLookRecord), KeyKind.Name),
        new(Setting, typeof(SettingRecord), KeyKind.Name),
        new(Lua, null, KeyKind.File),
        new(Who, null, KeyKind.Who),
    ];

    private static readonly Dictionary<string, RecordTypeInfo> ByName = Registry.ToDictionary(t => t.Name, StringComparer.Ordinal);

    public static bool IsKnown(string type) => ByName.ContainsKey(type);

    /// <summary>Every record type's name, in the registry's order.</summary>
    public static IEnumerable<string> Names => Registry.Select(t => t.Name);

    /// <summary>What the registry knows of <paramref name="type"/>, or an <see cref="ArgumentException"/> for a name that isn't a type.</summary>
    public static RecordTypeInfo Info(string type) =>
        ByName.GetValueOrDefault(type) ?? throw new ArgumentException($"\"{type}\" isn't a record type.", nameof(type));

    /// <summary><see cref="Info"/>, or null for a name that isn't a type.</summary>
    public static RecordTypeInfo? TryInfo(string type) => ByName.GetValueOrDefault(type);

    /// <summary>
    /// The class a type's records read as, which says which of their lists are keyed (<see cref="KeyedListAttribute"/>), or null
    /// for a type with no records of its own, such as an asset's or a map object's.
    /// </summary>
    public static Type? ClassOf(string type) => Info(type).Class;

    /// <summary>
    /// The one type whose records read as <typeparamref name="T"/> as their class, such as <see cref="RecordTypes.Entity"/> for
    /// <see cref="EntityRecord"/>, or an <see cref="ArgumentException"/> where there's none or more than one
    /// (<see cref="SkillRecord"/> is a skill's and a weapon skill's).
    /// </summary>
    public static RecordTypeInfo Of<T>() where T : class
    {
        var found = Registry.Where(t => t.Class == typeof(T)).ToList();
        return found.Count == 1
            ? found[0]
            : throw new ArgumentException(found.Count == 0 ? $"No record type reads as {typeof(T).Name}." : $"{typeof(T).Name} is the class of {string.Join(" and ", found.Select(t => t.Name))}: say which.");
    }

    /// <summary>The one singleton type whose record reads as <typeparamref name="T"/>, such as <see cref="RecordTypes.Combat"/> for <see cref="CombatRecord"/>.</summary>
    public static RecordTypeInfo SingletonOf<T>() where T : class =>
        Registry.SingleOrDefault(t => t.Singleton && t.Class == typeof(T))
            ?? throw new ArgumentException($"No singleton record type reads as {typeof(T).Name}.");
}
