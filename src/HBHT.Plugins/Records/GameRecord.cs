namespace HBHT.Plugins.Records;

/// <summary>What the engine asks for that's no one system's (<c>aidyn:game/0</c>, the only one).</summary>
/// <param name="Help">The script the System tab's Help starts, on the book's page: 1355, which only code starts (docs/systems/ui.md#books-and-the-help-menu).</param>
/// <param name="MainFont">The font the menus, the conversations and all the rest are written in, but for what's in the slim one.</param>
/// <param name="SlimFont">The font of the Party tab's lists and details, and of a name too long for the main one.</param>
/// <param name="Memory">
/// How much map objects remember, and for how long (docs/systems/saves.md#map-objects-memory): conversations', containers', beaten npcs' and
/// encounters' and put-out lights' alike, so no one system's. The game needs it.
/// </param>
/// <param name="Menus">The menu used for each kind there is (docs/systems/menus.md). A mod that replaces one whole names its own here. The game needs one for every kind.</param>
/// <param name="Alongside">HUDs that are shown besides the one that <see cref="Menus"/> names for their kind, so that mods can each add one (docs/systems/menus.md#more-than-one-hud).</param>
/// <param name="NameColumns">
/// How many keys are in a row as a name is entered, which up and down go by: 13. The menu used for it (<see cref="MenuKind.Naming"/>) lays them out, and is told which row each is in and where along it.
/// </param>
public sealed record GameRecord(RecordId Id, [property: RefersTo(RecordTypes.Script)] RecordId Help,
    [property: RefersTo(RecordTypes.Font)] RecordId MainFont, [property: RefersTo(RecordTypes.Font)] RecordId SlimFont, MemoryRules? Memory = null,
    [property: RefersTo(RecordTypes.Menu)] IReadOnlyDictionary<MenuKind, RecordId>? Menus = null, int? NameColumns = null,
    [property: RefersTo(RecordTypes.Menu)] IReadOnlyDictionary<RecordId, MenuAlongside>? Alongside = null);

/// <summary>How a HUD is shown alongside the game's.</summary>
/// <param name="Order">Its place among them: a higher is over a lower. Those of one order go by their IDs.</param>
public sealed record MenuAlongside(int Order = 0);

/// <summary>
/// What map objects remember (the original's <c>VoxelChart</c>, <c>MapObjectMemory.Write</c>, <c>0x80056950</c>): how many memories it
/// holds, and how many map loads, teleports or chunks crossed, each kind lasts. Which kinds it forgets first to make room stays the
/// engine's.
/// </summary>
/// <param name="Slots">How many it holds (<c>VCHARTCOUNT</c>): 19, all a save as the original's has room for.</param>
/// <param name="Lines">A conversation's random line, and its lifetime again each time it's recalled (<c>dialougSkillCheck</c>): 10.</param>
/// <param name="Checks">A conversation's kept skill check, and its lifetime again each time it's recalled: 10.</param>
/// <param name="Opened">A container emptied that has no opened flag: 10.</param>
/// <param name="Beaten">An npc or encounter beaten, which stays away while it's remembered (<c>Combat.StateVictory</c>, <c>Combat.StateDefeat</c>): 3.</param>
/// <param name="PutOut">A path light put out as the player reached it (<c>RenderVoxelScenes</c>, <c>0x8000CDEC</c>): 16.</param>
public sealed record MemoryRules(int Slots, int Lines, int Checks, int Opened, int Beaten, int PutOut);
