using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What a record does with a flag.</summary>
public enum FlagAccess
{
    Read,
    Set,
    Clear,
}

/// <summary>Where a use of a flag comes from, which says what the use means.</summary>
public enum FlagRole
{
    /// <summary>A script node's SetFlag, ClearFlag or CheckFlag op.</summary>
    ScriptOp,
    /// <summary>
    /// A trigger's own op on a flag: <c>flag.set</c> or <c>flag.clear</c> in its <c>do</c>, <c>check.flag</c> or <c>check.encounter</c> in its
    /// <c>if</c>. <see cref="FlagUse.By"/> is the trigger.
    /// </summary>
    TriggerOp,
    /// <summary>The encounter flag whose battle a trigger goes off about (<see cref="TriggerRecord.Subject"/>), which it reads.</summary>
    TriggerSubject,
    /// <summary>
    /// The encounter flag of a battle whose loss a trigger spares (<c>battle.spare</c>), which sets it as winning would. It's the one the
    /// trigger is about or checks for.
    /// </summary>
    BattleSpared,
    /// <summary>A script's done flag, set when it ends.</summary>
    ScriptDone,
    /// <summary>
    /// A script's battle flag, by which the original keys its battle's own rules. Winning doesn't set it
    /// (<c>BattleSetup.EncounterFlag</c>), so the use is a read.
    /// </summary>
    ScriptBattle,
    /// <summary>
    /// Something that gives a key item, and so sets its held flag and its region flag: a script's or a trigger's
    /// AddItem op (<see cref="FlagUse.At"/> is a script's node), a container's item or loot, a fought monster
    /// party's loot, or a shop's stock. <see cref="FlagUse.By"/> is the giver.
    /// </summary>
    ItemGiven,
    /// <summary>
    /// A script's or a trigger's TakeItem op on a key item, which clears its held flag once the party has none. The
    /// region flag stays set.
    /// </summary>
    ItemTaken,
    /// <summary>
    /// A key item's own flags: its held flag and its region flag. <see cref="FlagUse.By"/> is the item
    /// record, which sets them when the party gains it.
    /// </summary>
    KeyItem,
    /// <summary>
    /// A script's or a trigger's AddMember op on a recruitable member, which sets their joined flag and clears their
    /// left flag. <see cref="FlagUse.At"/> is a script's node.
    /// </summary>
    MemberAdded,
    /// <summary>
    /// A script's or a trigger's RemoveMember op on a recruitable member, which clears their joined flag and sets their
    /// left flag. <see cref="FlagUse.At"/> is a script's node.
    /// </summary>
    MemberRemoved,
    /// <summary>
    /// A recruitable member's own flags: joined, left and died. <see cref="FlagUse.By"/> is the entity
    /// record, which the engine keeps them in step with.
    /// </summary>
    Member,
    /// <summary>An input of a derived flag's formula. <see cref="FlagUse.By"/> is the derived flag, which reads it.</summary>
    DerivedInput,
    /// <summary>
    /// A journal entry's flag (<see cref="FlagRecord.Journal"/>). <see cref="FlagUse.By"/> is the entry, which the journal lists
    /// while the flag is set and adds when it turns on, so the entry reads the flag.
    /// </summary>
    JournalListed,
    /// <summary>A map object's visibility gate. <see cref="FlagUse.By"/> is the object (<c>aidyn:mapobject/…</c>), which reads the flag.</summary>
    ObjectVisible,
    /// <summary>A map object's enabled gate: whether it works, or for an npc or an encounter whether it's there.</summary>
    ObjectEnabled,
    /// <summary>What a container or trigger writes when it's used.</summary>
    ObjectUsed,
    /// <summary>An encounter: it's gone while the flag is set, and beating it sets it.</summary>
    PartyBeaten,
    /// <summary>An npc: talking to it sets the flag.</summary>
    PartyTalkedTo,
    /// <summary>An npc's battle flag, which winning the battle its script starts sets.</summary>
    PartyFought,
    /// <summary>A container's opened flag: it's empty while set, and opening it sets it.</summary>
    ContainerOpened,
    /// <summary>A container's exploded flag: it's destroyed while set, and its trap going off sets it.</summary>
    ContainerExploded,
    /// <summary>A locked teleporter's lock flag, which unlocks it while set.</summary>
    DoorLocked,
    /// <summary>A locked teleporter's picked flag, which picking the lock sets.</summary>
    DoorUnlocked,
    /// <summary>A trapped teleporter's trap flag, which disarms it while set.</summary>
    TrapArmed,
    /// <summary>A trapped teleporter's disarm flag, which disarming it sets.</summary>
    TrapDisarmed,
    /// <summary>A secret door's flag: it works while set, and finding it sets it.</summary>
    SecretFound,
    /// <summary>A tripwire that sets a flag.</summary>
    TripwireSets,
    /// <summary>What whoever comes to a wander node does there (<see cref="WanderNodeObject.Errand"/>). <see cref="FlagUse.By"/> is the node.</summary>
    Errand,
    /// <summary>A boss's flag, which winning a battle with the entity (<see cref="FlagUse.By"/>) among the enemy list's first four sets.</summary>
    BossFlag,
    /// <summary>A cinematic's done flag, set when it ends or is skipped. <see cref="FlagUse.By"/> is the cinematic.</summary>
    CinematicDone,
    /// <summary>
    /// A world map region's flag, which entering a chunk of the map set (<see cref="FlagUse.By"/>) in the region sets
    /// (<see cref="ChunkRecord.Region"/>), where the sky is drawn and the set has no minimap.
    /// </summary>
    ChunkEntered,
    /// <summary>The state flags record: the engine writes the flags it keeps its state in, and reads the random skill check option.</summary>
    Engine,
    /// <summary>
    /// A <c>lua</c> op's declaration of a flag its handler reads or writes (docs/systems/lua.md#declaring-what-a-handler-touches): a script
    /// node's (<see cref="FlagUse.At"/> is the node) or a trigger's (<see cref="FlagUse.By"/> is the trigger). A write may set or clear it,
    /// and is <see cref="FlagAccess.Set"/>. A key item it writes, which it may give or take, is a write of the item's flags.
    /// </summary>
    Lua,
    /// <summary>
    /// Not a use of a flag, but an edge of the graph: from a map object to the script it starts, from a
    /// trigger to the script or cinematic it starts, from a script to one that it runs or that its RandomLine op takes a
    /// line from, or from an entity to their farewell (<see cref="ScriptStarter"/>).
    /// Its access is <see cref="FlagAccess.Set"/>.
    /// </summary>
    StartsScript,
}

/// <summary>One use of a flag.</summary>
/// <param name="Flag">The flag used.</param>
/// <param name="By">The record that uses it, which the role explains.</param>
/// <param name="Access">Whether the record reads the flag, sets it or clears it.</param>
/// <param name="Role">Where the use comes from.</param>
/// <param name="At">The script node, for <see cref="FlagRole.ScriptOp"/>. Null for other roles.</param>
/// <param name="Inverted">For an object gate: whether it holds while the flag is clear.</param>
public sealed record FlagUse(RecordId Flag, RecordId By, FlagAccess Access, FlagRole Role, int? At = null, bool Inverted = false);

/// <summary>
/// What starts a script: a script object or an npc (<c>aidyn:mapobject/…</c>), a trigger whose <c>script.start</c> names a
/// script object that plays it, an entity whose farewell it is, or another script, whose op at node <see cref="At"/> runs it or takes a line from it. Or what
/// plays a cinematic, which <see cref="Script"/> then is: a trigger's <c>cinematic.play</c>.
/// </summary>
public sealed record ScriptStarter(RecordId Script, RecordId By, int? At = null);

/// <summary>
/// An edge of the atlas graph, pointing the way things happen: from a setter to the flag it sets,
/// from a flag to what reads it, and from what starts a script to the script.
/// </summary>
public sealed record QuestEdge(RecordId From, RecordId To, FlagRole Role, FlagAccess Access);

/// <summary>
/// The quest atlas over plugin records: how each record uses each event flag, the atlas's
/// upstream and downstream graph, and a search over script text. Built once over a
/// <see cref="PluginSet"/>, like <see cref="PluginCatalog"/>.
/// </summary>
/// <remarks>
/// A new kind of record that uses flags is one more loop in <see cref="Build"/>, and a new op that does one more case in its
/// <c>AddOp</c>, which script nodes and triggers share. A trigger that's disabled never goes off, so it uses nothing.
/// </remarks>
public sealed class QuestIndex
{
    private readonly ILookup<RecordId, FlagUse> _byFlag;
    private readonly ILookup<RecordId, FlagUse> _byUser;
    private readonly ILookup<RecordId, QuestEdge> _into;
    private readonly ILookup<RecordId, QuestEdge> _outOf;
    private readonly List<(RecordId Script, int Node, string Text)> _text;
    private readonly ILookup<RecordId, ScriptStarter> _startersOf;
    private readonly ILookup<RecordId, ScriptStarter> _startedBy;

    private QuestIndex(List<FlagUse> uses, List<ScriptStarter> starters, List<(RecordId, int, string)> text)
    {
        _text = text;
        _byFlag = uses.OrderBy(u => u, Comparer<FlagUse>.Create(CompareByUser)).ToLookup(u => u.Flag);
        _byUser = uses.OrderBy(u => u, Comparer<FlagUse>.Create(CompareByFlag)).ToLookup(u => u.By);
        var byStarter = Comparer<ScriptStarter>.Create((a, b) => Compare(a.By, b.By) is var c and not 0 ? c : Nullable.Compare(a.At, b.At));
        _startersOf = starters.OrderBy(s => s, byStarter).ToLookup(s => s.Script);
        _startedBy = starters.OrderBy(s => s.Script, Comparer<RecordId>.Create(Compare)).ThenBy(s => s.At).ToLookup(s => s.By);
        var edges = uses.Select(Edge)
            .Concat(starters.Select(s => new QuestEdge(s.By, s.Script, FlagRole.StartsScript, FlagAccess.Set)))
            .Distinct().ToList();
        _into = edges.OrderBy(e => e, Comparer<QuestEdge>.Create((a, b) => CompareEdges(a, b, a.From, b.From))).ToLookup(e => e.To);
        _outOf = edges.OrderBy(e => e, Comparer<QuestEdge>.Create((a, b) => CompareEdges(a, b, a.To, b.To))).ToLookup(e => e.From);
    }

    /// <summary>
    /// Whom each script that's called is about, as far as the records say (<see cref="Who.Subject"/>): whoever a call names, whoever has it for a farewell, and through a call that hands its own
    /// subject on, theirs. One that's called about a place in the party is about whoever has it, which isn't known.
    /// </summary>
    public static IReadOnlyDictionary<RecordId, IReadOnlySet<RecordId>> SubjectsOf(PluginSet plugins)
    {
        var about = new Dictionary<RecordId, HashSet<RecordId>>();
        var handed = new List<(RecordId From, RecordId To)>();
        foreach (var entity in plugins.All<EntityRecord>(RecordTypes.Entity))
        {
            if (entity.Farewell is { } farewell)
                Add(farewell, entity.Id);
        }
        foreach (var script in plugins.All<ScriptRecord>(RecordTypes.Script))
        {
            foreach (var node in script.Nodes)
            {
                var (called, who) = node.Effect switch
                {
                    ScriptOp.ScriptCall call => (call.Script, call.About ?? Who.Subject),
                    ScriptOp.ScriptFarewell { Otherwise: { } otherwise } asks => (otherwise, asks.Entity),
                    _ => ((RecordId?)null, Who.Subject),
                };
                if (called is not { } to)
                    continue;
                if (who == Who.Subject)
                    handed.Add((script.Id, to));
                else if (!Who.Is(who))
                    Add(to, who);
            }
        }
        for (var changed = handed.Count > 0; changed;)
        {
            changed = false;
            foreach (var (from, to) in handed)
            {
                foreach (var who in about.TryGetValue(from, out var known) ? known.ToList() : [])
                    changed |= Add(to, who);
            }
        }
        return about.ToDictionary(a => a.Key, a => (IReadOnlySet<RecordId>)a.Value);

        bool Add(RecordId script, RecordId who)
        {
            if (!about.TryGetValue(script, out var all))
                about[script] = all = [];
            return all.Add(who);
        }
    }

    /// <summary>Reads every script, trigger, flag, journal entry, map and the state flags. The base plugin takes a second or two.</summary>
    public static QuestIndex Build(PluginSet plugins)
    {
        var uses = new List<FlagUse>();
        var starters = new List<ScriptStarter>();
        var text = new List<(RecordId, int, string)>();
        var battles = new HashSet<RecordId>();
        var keyItems = plugins.All<ItemRecord>(RecordTypes.Item)
            .Where(i => i.KeyItem is not null)
            .ToDictionary(i => i.Id, i => i.KeyItem!);
        var loot = plugins.All<LootRecord>(RecordTypes.Loot).ToDictionary(l => l.Id);
        var members = plugins.All<EntityRecord>(RecordTypes.Entity)
            .Where(e => e.Member is not null)
            .ToDictionary(e => e.Id, e => e.Member!);

        // The key items that something gives. A loot field names either a loot table, which gives
        // whatever its drops name, or a single item.
        IEnumerable<KeyItemFlags> KeyItemsIn(params RecordId?[] given) => given
            .OfType<RecordId>()
            .SelectMany(i => i.Type == RecordTypes.Loot && loot.TryGetValue(i, out var table)
                ? table.Drops.Select(d => d.Item).OfType<RecordId>()
                : [i])
            .Where(keyItems.ContainsKey)
            .Select(i => keyItems[i])
            .Distinct();

        void GiveKeyItems(IEnumerable<KeyItemFlags> keys, RecordId giver, int? at = null)
        {
            foreach (var key in keys)
            {
                Use(key.Held, giver, FlagAccess.Set, FlagRole.ItemGiven, at: at);
                Use(key.Region, giver, FlagAccess.Set, FlagRole.ItemGiven, at: at);
            }
        }

        var subjects = SubjectsOf(plugins);
        foreach (var script in plugins.All<ScriptRecord>(RecordTypes.Script))
        {
            foreach (var node in script.Nodes)
            {
                if (node.Text.Length > 0)
                    text.Add((script.Id, node.Index, node.Text));
                foreach (var op in node.Ops)
                    AddOp(op, script.Id, FlagRole.ScriptOp, node.Index);
            }
            if (script.Done is { } done)
                uses.Add(new FlagUse(done, script.Id, FlagAccess.Set, FlagRole.ScriptDone));
            if (script.Won is { } battle)
                uses.Add(new FlagUse(battle, script.Id, FlagAccess.Read, FlagRole.ScriptBattle));
        }

        foreach (var trigger in plugins.All<TriggerRecord>(RecordTypes.Trigger).Where(t => !t.Disabled))
        {
            var about = trigger.Subject is { Type: RecordTypes.Flag } encounter ? encounter : (RecordId?)null;
            Use(about, trigger.Id, FlagAccess.Read, FlagRole.TriggerSubject);
            foreach (var op in (trigger.If ?? []).Concat(trigger.Do))
                AddOp(op, trigger.Id, FlagRole.TriggerOp);
            // A spared loss sets the flag the battle is fought under, where the trigger says which that is.
            if (trigger.Do.OfType<ScriptOp.BattleSpare>().Any())
            {
                var under = (trigger.If ?? []).OfType<ScriptOp.CheckEncounter>().Where(c => c.Between?.Holds(1) ?? true).Select(c => c.Flag);
                foreach (var flag in about is { } only ? [only] : under)
                    Use(flag, trigger.Id, FlagAccess.Set, FlagRole.BattleSpared);
            }
        }

        foreach (var cinematic in plugins.All<CinematicRecord>(RecordTypes.Cinematic))
            Use(cinematic.Done, cinematic.Id, FlagAccess.Set, FlagRole.CinematicDone);

        foreach (var entity in plugins.All<EntityRecord>(RecordTypes.Entity))
        {
            if (entity.Farewell is { } farewell)
                starters.Add(new ScriptStarter(farewell, entity.Id));
        }

        // Whose flags an op on a member writes: theirs, or where it's whoever a called script is about, those of everyone it's known to be about. Who has a place in the party isn't known.
        IEnumerable<MemberFlags> MembersMeant(RecordId entity, RecordId by) => (entity == Who.Subject ? subjects.GetValueOrDefault(by) ?? new HashSet<RecordId>() : new HashSet<RecordId> { entity })
            .Where(members.ContainsKey).Select(m => members[m]);

        // What an op does with flags and what it starts, wherever it runs: a script's node, which at is, or a trigger.
        void AddOp(ScriptOp op, RecordId by, FlagRole own, int? at = null)
        {
            switch (op)
            {
                case ScriptOp.CheckFlag check:
                    Use(check.Flag, by, FlagAccess.Read, own, at: at);
                    break;
                case ScriptOp.CheckEncounter check:
                    Use(check.Flag, by, FlagAccess.Read, own, at: at);
                    break;
                case ScriptOp.FlagSet set:
                    Use(set.Flag, by, FlagAccess.Set, own, at: at);
                    break;
                case ScriptOp.FlagClear clear:
                    Use(clear.Flag, by, FlagAccess.Clear, own, at: at);
                    break;
                case ScriptOp.ScriptCall call:
                    starters.Add(new ScriptStarter(call.Script, by, at));
                    break;
                case ScriptOp.ScriptFarewell asks:
                    if (asks.Otherwise is { } otherwise)
                        starters.Add(new ScriptStarter(otherwise, by, at));
                    if (!Who.Is(asks.Entity) && plugins.TryGet<EntityRecord>(asks.Entity)?.Farewell is { } farewell)
                        starters.Add(new ScriptStarter(farewell, by, at));
                    break;
                case ScriptOp.ScriptRandomLine lines:
                    starters.Add(new ScriptStarter(lines.Script, by, at));
                    break;
                case ScriptOp.StartScript start when ChunkRecord.Find(plugins, start.ScriptObject) is ScriptObject started:
                    starters.Add(new ScriptStarter(started.Plays, by, at));
                    break;
                case ScriptOp.CinematicPlay play:
                    starters.Add(new ScriptStarter(play.Cinematic, by, at));
                    break;
                case ScriptOp.BattleStart:
                    battles.Add(by);
                    break;
                case ScriptOp.PartyAddItem given when keyItems.TryGetValue(given.Item, out var key):
                    GiveKeyItems([key], by, at);
                    break;
                case ScriptOp.PartyTakeItem taken when keyItems.TryGetValue(taken.Item, out var lost):
                    Use(lost.Held, by, FlagAccess.Clear, FlagRole.ItemTaken, at: at);
                    break;
                case ScriptOp.PartyAddMember joins:
                    foreach (var flags in MembersMeant(joins.Entity, by))
                    {
                        Use(flags.Joined, by, FlagAccess.Set, FlagRole.MemberAdded, at: at);
                        Use(flags.Left, by, FlagAccess.Clear, FlagRole.MemberAdded, at: at);
                    }
                    break;
                case ScriptOp.PartyRemoveMember leaves:
                    foreach (var flags in MembersMeant(leaves.Entity, by))
                    {
                        Use(flags.Joined, by, FlagAccess.Clear, FlagRole.MemberRemoved, at: at);
                        Use(flags.Left, by, FlagAccess.Set, FlagRole.MemberRemoved, at: at);
                    }
                    break;
                // What it says its handler reads and writes: the handler's own code isn't read.
                case ScriptOp.Lua lua:
                    foreach (var read in (lua.Reads ?? []).Where(r => r.Type == RecordTypes.Flag))
                        Use(read, by, FlagAccess.Read, FlagRole.Lua, at: at);
                    foreach (var written in lua.Writes ?? [])
                    {
                        if (written.Type == RecordTypes.Flag)
                            Use(written, by, FlagAccess.Set, FlagRole.Lua, at: at);
                        else if (keyItems.TryGetValue(written, out var item))
                        {
                            Use(item.Held, by, FlagAccess.Set, FlagRole.Lua, at: at);
                            Use(item.Region, by, FlagAccess.Set, FlagRole.Lua, at: at);
                        }
                    }
                    break;
            }
        }

        foreach (var flag in plugins.All<FlagRecord>(RecordTypes.Flag))
        {
            foreach (var input in flag.Formula?.Inputs ?? [])
                uses.Add(new FlagUse(input, flag.Id, FlagAccess.Read, FlagRole.DerivedInput));
            if (flag.Journal is { } entry)
                uses.Add(new FlagUse(flag.Id, entry, FlagAccess.Read, FlagRole.JournalListed));
        }

        foreach (var map in plugins.All<ChunkRecord>(RecordTypes.Chunk))
        {
            foreach (var mapObject in map.Objects)
                AddObject(map.ObjectId(mapObject.Index), mapObject);
        }

        // Flags 0 and 1 are constants, not quest state, so neither reads nor writes of them count.
        void Use(RecordId? flag, RecordId by, FlagAccess access, FlagRole role, bool inverted = false, int? at = null)
        {
            if (flag is { } f && !IsConstant(f))
                uses.Add(new FlagUse(f, by, access, role, at, inverted));
        }

        void AddObject(RecordId voxel, MapObject o)
        {
            if (o.Visible is { } visible)
                Use(visible.Flag, voxel, FlagAccess.Read, FlagRole.ObjectVisible, visible.Inverted);
            if (o.Enabled is { } enabled)
                Use(enabled.Flag, voxel, FlagAccess.Read, FlagRole.ObjectEnabled, enabled.Inverted);
            var used = o.Used is { Clear: true } ? FlagAccess.Clear : FlagAccess.Set;
            switch (o)
            {
                case ContainerObject c:
                    Use(c.Opened, voxel, FlagAccess.Read, FlagRole.ContainerOpened);
                    Use(c.Opened, voxel, FlagAccess.Set, FlagRole.ContainerOpened);
                    Use(c.Exploded, voxel, FlagAccess.Read, FlagRole.ContainerExploded);
                    Use(c.Exploded, voxel, FlagAccess.Set, FlagRole.ContainerExploded);
                    Use(c.Used?.Flag, voxel, used, FlagRole.ObjectUsed);
                    GiveKeyItems(KeyItemsIn(c.Item, c.Loot), voxel);
                    break;
                case TripwireObject t:
                    if (t.Does is SetFlagAction set)
                        Use(set.Flag, voxel, FlagAccess.Set, FlagRole.TripwireSets);
                    Use(t.Used?.Flag, voxel, used, FlagRole.ObjectUsed);
                    break;
                // A silent party does nothing when the player uses it.
                case NpcObject m:
                    if (!m.Flags.HasFlag(PartyFlags.Silent) && m.Script is var script)
                    {
                        starters.Add(new ScriptStarter(script, voxel));
                        Use(m.Used?.Flag, voxel, FlagAccess.Set, FlagRole.PartyTalkedTo);
                        // The script decides whether there's a fight, and only a fought party drops its loot.
                        if (battles.Contains(script))
                        {
                            Use(m.Won, voxel, FlagAccess.Set, FlagRole.PartyFought);
                            GiveKeyItems(KeyItemsIn(m.Loot), voxel);
                        }
                    }
                    break;
                case EncounterObject m:
                    Use(m.Used?.Flag, voxel, FlagAccess.Read, FlagRole.PartyBeaten);
                    Use(m.Used?.Flag, voxel, FlagAccess.Set, FlagRole.PartyBeaten);
                    GiveKeyItems(KeyItemsIn(m.Loot), voxel);
                    break;
                case TeleporterObject t:
                    if (t.LockLevel != 0)
                    {
                        Use(t.Unlocked, voxel, FlagAccess.Read, FlagRole.DoorLocked);
                        Use(t.Picked, voxel, FlagAccess.Set, FlagRole.DoorUnlocked);
                    }
                    if (t.TrapLevel != 0)
                    {
                        Use(t.TrapDisarmed, voxel, FlagAccess.Read, FlagRole.TrapArmed);
                        Use(t.Disarmed, voxel, FlagAccess.Set, FlagRole.TrapDisarmed);
                    }
                    Use(t.Found, voxel, FlagAccess.Read, FlagRole.SecretFound);
                    Use(t.Found, voxel, FlagAccess.Set, FlagRole.SecretFound);
                    break;
                case WanderNodeObject { Errand: { } errand }:
                    foreach (var op in errand)
                        AddOp(op, voxel, FlagRole.Errand);
                    break;
                case ScriptObject d:
                    starters.Add(new ScriptStarter(d.Plays, voxel));
                    break;
            }
        }

        // The importer has already left out what the game doesn't stock.
        foreach (var shop in plugins.All<ShopRecord>(RecordTypes.Shop))
            GiveKeyItems(KeyItemsIn([.. shop.Stock.Select(s => (RecordId?)s.Item)]), shop.Id);

        foreach (var (entity, flags) in members)
        {
            Use(flags.Joined, entity, FlagAccess.Set, FlagRole.Member);
            Use(flags.Left, entity, FlagAccess.Set, FlagRole.Member);
            Use(flags.Died, entity, FlagAccess.Set, FlagRole.Member);
        }

        // Winning a battle with the boss sets its flag, however the battle started.
        foreach (var entity in plugins.All<EntityRecord>(RecordTypes.Entity))
            if (entity.Combat?.Defeated is { } boss)
                Use(boss, entity.Id, FlagAccess.Set, FlagRole.BossFlag);

        foreach (var (item, key) in keyItems)
        {
            Use(key.Held, item, FlagAccess.Set, FlagRole.KeyItem);
            Use(key.Region, item, FlagAccess.Set, FlagRole.KeyItem);
        }

        // One use a map set and region, however many of its chunks find the region.
        foreach (var set in plugins.All<MapSetRecord>(RecordTypes.MapSet))
            foreach (var region in plugins.ChunksIn(set.Id).Select(c => c.RegionFound(plugins)).OfType<RecordId>().Distinct())
                Use(region, set.Id, FlagAccess.Set, FlagRole.ChunkEntered);

        foreach (var state in plugins.All<StateFlagsRecord>(RecordTypes.StateFlags))
        {
            uses.Add(new FlagUse(state.NewJournalEntry, state.Id, FlagAccess.Set, FlagRole.Engine));
            if (state.RandomSkillChecks is { } option)
                uses.Add(new FlagUse(option, state.Id, FlagAccess.Read, FlagRole.Engine));
        }

        return new QuestIndex(uses, starters, text);
    }

    /// <summary>Every use of a flag, by role, then by the record that uses it, then by script node.</summary>
    public IReadOnlyList<FlagUse> UsesOf(RecordId flag) => [.. _byFlag[flag]];

    /// <summary>
    /// Every flag a script, trigger, flag, journal entry, map object or the state flags record uses, by role,
    /// then by script node, then by flag.
    /// </summary>
    public IReadOnlyList<FlagUse> UsesBy(RecordId record) => [.. _byUser[record]];

    /// <summary>
    /// The edges into <paramref name="key"/>, by where they come from: for a flag, its setters and,
    /// if it's derived, its inputs; for a script, the flags it checks and what starts it; for a map
    /// object, the flags that gate it.
    /// </summary>
    public IReadOnlyList<QuestEdge> Upstream(RecordId key) => [.. _into[key]];

    /// <summary>
    /// The edges out of <paramref name="key"/>, by where they lead: for a flag, what reads it; for a
    /// script, the flags it sets or clears, its done and battle flags included, and the scripts it
    /// takes random lines from; for a map object, the flags it writes and the script it starts.
    /// </summary>
    public IReadOnlyList<QuestEdge> Downstream(RecordId key) => [.. _outOf[key]];

    /// <summary>What starts a script, by the record that does, then by script node.</summary>
    public IReadOnlyList<ScriptStarter> StartersOf(RecordId script) => [.. _startersOf[script]];

    /// <summary>
    /// The scripts a map object or a trigger starts, the cinematics a trigger plays, or the scripts that a script's RandomLine ops take
    /// lines from, by script, then by node.
    /// </summary>
    public IReadOnlyList<ScriptStarter> StartedBy(RecordId record) => [.. _startedBy[record]];

    /// <summary>The nodes whose text holds <paramref name="text"/>, ignoring case, in script order and then node order.</summary>
    public IReadOnlyList<(RecordId Script, int Node)> FindText(string text) =>
        text.Length == 0 ? [] : [.. _text.Where(t => t.Text.Contains(text, StringComparison.OrdinalIgnoreCase)).Select(t => (t.Script, t.Node))];

    /// <summary>Flag 0 always reads as clear and flag 1 as set, so a gate on either is a constant, not quest state.</summary>
    private static bool IsConstant(RecordId flag) =>
        flag.Namespace == RecordId.BaseNamespace && flag.Type == RecordTypes.Flag && flag.Key is "0" or "1";

    private static QuestEdge Edge(FlagUse use) => use.Access == FlagAccess.Read
        ? new QuestEdge(use.Flag, use.By, use.Role, use.Access)
        : new QuestEdge(use.By, use.Flag, use.Role, use.Access);

    private static int CompareByUser(FlagUse a, FlagUse b)
    {
        var c = a.Role.CompareTo(b.Role);
        if (c == 0)
            c = Compare(a.By, b.By);
        if (c == 0)
            c = Nullable.Compare(a.At, b.At);
        return c != 0 ? c : a.Access.CompareTo(b.Access);
    }

    private static int CompareByFlag(FlagUse a, FlagUse b)
    {
        var c = a.Role.CompareTo(b.Role);
        if (c == 0)
            c = Nullable.Compare(a.At, b.At);
        if (c == 0)
            c = Compare(a.Flag, b.Flag);
        return c != 0 ? c : a.Access.CompareTo(b.Access);
    }

    private static int CompareEdges(QuestEdge a, QuestEdge b, RecordId otherA, RecordId otherB)
    {
        var c = Compare(otherA, otherB);
        if (c == 0)
            c = a.Role.CompareTo(b.Role);
        return c != 0 ? c : a.Access.CompareTo(b.Access);
    }

    /// <summary>By type, then namespace, then key, with shorter keys first so that 47 comes before 5423.</summary>
    private static int Compare(RecordId a, RecordId b)
    {
        var c = string.CompareOrdinal(a.Type, b.Type);
        if (c == 0)
            c = string.CompareOrdinal(a.Namespace, b.Namespace);
        if (c == 0)
            c = a.Key.Length.CompareTo(b.Key.Length);
        return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
    }
}
