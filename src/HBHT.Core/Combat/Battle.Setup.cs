using System.Globalization;
using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

public sealed partial class Battle
{
    /// <summary>Where the zone engine's point is put in the arena chunk (<c>Zones.SetMapSet</c>'s case for the Battle arenas).</summary>
    public static readonly Vector3 ZonePoint = new(20, 0, 20);

    /// <summary>The fade in as a battle starts: a sixtieth a tick (<c>Combat.Init</c>, <c>0x800CE308</c>).</summary>
    public const float FadePerTick = 1f / 60;

    /// <summary>The height a body is made at before it's set down (<c>Combat.CreateBody</c>).</summary>
    private const float BodyHeight = 1;

    /// <summary>
    /// The way each direction faces, 0–7 from north round to north-west (<c>Combat.DirectionVectors</c>, <c>0x800D27A8</c>),
    /// normalised.
    /// </summary>
    public static readonly IReadOnlyList<Vector2> Directions =
        [.. new Vector2[] { new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1) }.Select(Vector2.Normalize)];

    /// <summary>
    /// A battle set up from <paramref name="setup"/> on its arena, whose chunks are loaded in <paramref name="world"/>
    /// (<c>Combat.Init</c>, <c>0x80022D1C</c>, and <c>Combat.Setup</c>, <c>0x8005D15C</c>): the enemy list rolled, Sholeh
    /// taken to the party's side, the grid sized and filled, a combatant and a body for each living party member, Sholeh
    /// and each enemy of the first four on its spawn, the leader, whether there are flee points, the turn order and whether
    /// the party can flee; then the camera, the first turn's line and the fade in. The draws are on the combat stream, in
    /// the original's order: the enemy list, the Ranger's roll, each combatant's direction, the turn order.
    /// </summary>
    /// <param name="host">What presents its one-offs (<see cref="Host"/>), from the first bodies made; none headless.</param>
    /// <param name="drawn">The surfaces the arena's chunks draw, loaded with <paramref name="world"/>: what the battle camera's lens takes
    /// as solid (<see cref="Lens"/>), copied once here.</param>
    public static Battle Begin(GameState game, BattleSetup setup, Arena arena, CollisionWorld world, ICombatHost? host = null, VisibleWorld? drawn = null)
    {
        var plugins = game.Plugins;
        var rules = plugins.Singleton<CombatRecord>();
        var random = game.Random.Combat;
        var list = setup.EnemyList(game.Party, e => plugins.TryGet<EntityRecord>(e)?.Sheet?.Level ?? 0, random, rules).ToList();

        // Combat.FindSholeh: she's taken from the first four to fight with the party, and the list closes up
        // (EntityCombat.FightsForParty; the first such).
        var onField = Math.Min(list.Count, rules.Enemies.OnField);
        var ally = list.Take(rules.Enemies.OnField).Cast<RecordId?>().FirstOrDefault(e => plugins.TryGet<EntityRecord>(e!.Value)?.Combat?.FightsForParty == true);
        if (ally is { } sholeh)
        {
            list.RemoveAt(list.IndexOf(sholeh));
            onField--;
        }
        var battle = new Battle(game, setup, arena, world, list)
        {
            EnemiesOnField = onField, NextReserve = onField, Host = host,
            StartPartOfDay = game.Weather.PartOfDay ?? game.Clock.Date.PartOfDay,
        };
        battle.Build(rules, ally);
        if (drawn is not null)
        {
            var lens = Recording.WallTimes.Start();
            battle.Lens = LensWorld.Of(drawn, CameraScene.FieldOf(battle), CameraArena.Reach);
            Recording.WallTimes.Once("LensWorld.Of", lens);
        }
        return battle;
    }

    /// <summary>
    /// A battle of combatants already made, for tests of the rules that read only its sides, setup, arena and combat record
    /// (<paramref name="rules"/>): no game, grid, camera or turn yet.
    /// </summary>
    internal static Battle Of(BattleSetup setup, CombatRecord rules, Arena? arena, int partySize, int enemiesOnField, IReadOnlyList<Combatant?> slots)
    {
        var battle = new Battle(null!, setup, arena!, new CollisionWorld(), [])
        {
            PartySize = partySize, EnemiesOnField = enemiesOnField, _rules = rules, CanFlee = rules.Fleeing is { } fleeing && setup.CanFleeBy(fleeing),
        };
        for (var i = 0; i < slots.Count; i++)
            battle._slots[i] = slots[i];
        battle.Gui = Ui.CombatGui.For(battle);
        return battle;
    }

    /// <summary>
    /// A battle on <paramref name="game"/> with only its enemy list and the combat record, for tests of what its end does to the
    /// game: the rewards, the flags and the party. No arena, grid, combatants or turn.
    /// </summary>
    internal static Battle Ending(GameState game, BattleSetup setup, IReadOnlyList<RecordId> enemies)
    {
        var battle = new Battle(game, setup, null!, new CollisionWorld(), enemies) { NextReserve = enemies.Count };
        battle._rules = game.Plugins.Singleton<CombatRecord>();
        return battle;
    }

    /// <summary>
    /// The arenas' convention (docs/systems/combat.md#the-arenas), the combat record's: where combatants start, and how the battle was come to.
    /// </summary>
    internal SpawnRules Spawns => SpawnsOf(_rules);

    /// <inheritdoc cref="Spawns"/>
    internal static SpawnRules SpawnsOf(CombatRecord rules) =>
        rules.Spawns ?? throw new InvalidOperationException("The combat record has no spawns (docs/systems/combat.md#the-arenas), which every battle needs.");

    /// <summary>
    /// What the battle draws that's no one record's (docs/systems/combat-actions.md#what-the-bodies-hold), the combat record's: the flask, the notes, the ring
    /// and the aim, the digits, where a body holds what it holds, and the body of an entity with none.
    /// </summary>
    public CombatVisuals Visuals => VisualsOf(_rules);

    /// <inheritdoc cref="Visuals"/>
    internal static CombatVisuals VisualsOf(CombatRecord rules) =>
        rules.Visuals ?? throw new InvalidOperationException("The combat record has no visuals (docs/systems/combat-actions.md#what-the-bodies-hold), which every battle needs.");

    /// <summary>What the battle's collision byte does (<see cref="SpawnRules.Approaches"/>): an ambush's, or the setup's own.</summary>
    private Approach Approach => Spawns.ApproachOf(Setup.Ambush ? Spawns.Ambush : Setup.CollisionByte);

    /// <summary><c>Combat.Setup</c> and the rest of <c>Combat.Init</c> once the list is made.</summary>
    private void Build(CombatRecord rules, RecordId? ally)
    {
        var random = Game.Random.Combat;
        _rules = rules;
        _ai = Game.Plugins.Get<AiRecord>(rules.Ai ?? throw new InvalidOperationException("The combat record names no AI (docs/systems/combat-ai.md#the-ai-record), which every battle needs."));
        Grid.Init(Arena.Chunk);
        Grid.Fill(World, Arena.Origin, Chunks.ChunkKey.Of(Arena.Chunk));
        // BattleSetup's source says whether the party may flee, before the bosses and the battle's own rules.
        CanFlee = Setup.CanFleeBy(rules.Fleeing ?? throw new InvalidOperationException(
            "The combat record doesn't say when the party may flee (docs/systems/combat.md#in-and-out), which every battle needs."));
        var roll = Approach.IsAmbush ? AmbushRoll(Game.Party, random) : null;

        // Combat.CreatePartyCombatants: the living members in order, each its spawn's letter by the count so far.
        var slot = 0;
        foreach (var member in Game.Party.Slots)
        {
            if (member is null || member.IsDead)
                continue;
            Add(slot, member, hostile: false, party: true, letter: slot, roll);
            slot++;
        }
        // Combat.CreateSholeh: after the party, at her own letter (1.0's d) whatever the party's size.
        if (ally is { } sholeh && Game.Recruit(sholeh) is { } allySheet)
        {
            var spare = ArmFromList(allySheet, Game.Items, AiFor(allySheet.Record).Arms);
            var letter = allySheet.Record.Combat?.SpawnLetter is [var l] ? l - 'a' : slot;
            GiveAi(Add(slot, allySheet, hostile: false, party: true, letter, roll), spare);
            slot++;
        }
        PartySize = slot;
        Danger = PartyDanger();

        // Combat.CreateEnemyCombatants: the first four of the list, each at the letter of its place in it; bystanders
        // are dropped, leaving their letter unused.
        for (var i = 0; i < EnemiesOnField; i++)
        {
            var entity = Enemies[i];
            var record = Game.Plugins.TryGet<EntityRecord>(entity);
            if (record?.Combat?.Bystander == true)
            {
                _problems.Add($"{entity} never fights, and is left out.");
                continue;
            }
            if (record is { Sheet: null })
            {
                _problems.Add($"{entity} has no character sheet, so it can't fight, and is left out.");
                continue;
            }
            if (Game.Recruit(entity) is not { } sheet)
            {
                _problems.Add($"{entity} is in no plugin.");
                continue;
            }
            var spare = ArmFromList(sheet, Game.Items, AiFor(sheet.Record).Arms);
            QuickenShadow(sheet);
            var enemy = Add(slot, sheet, hostile: true, party: false, letter: i, roll);
            GiveAi(enemy, spare);
            // Combat.ForbidFleeForBosses: the last on the field with a say has it.
            if (record?.Combat?.Flee is { } say)
                CanFlee = say == FleeSay.Allows;
            // The leader: the first enemy, unless a later one has strictly more of the AI's stat's base (1.0's Intelligence).
            if (Leader is null || BaseOf(sheet, _ai.Leader.Stat) > BaseOf(Leader.Sheet, _ai.Leader.Stat))
                Leader = enemy;
            // Combat.CreateEnemyCombatants: the leader's morale starts as its record's.
            LeaderSlot = Leader.Slot;
            LeaderMorale = Leader.Ai!.Morale;
            slot++;
        }

        // Combat.FindFleePoints: whether any of the AI's flee points (1.0's flee0–flee7) is there; the AI finds them by name as it flees.
        HasFleePoints = _ai.Flight.PointNames.Any(name => Arena.Point(name) is not null);
        Order.Build(this, random);
        Current = Order.Current(this);
        FocusAt(Current?.Cell ?? default);
        // Combat.ApplyFleeRuleByFlag has the last word: the battle's own rules, which 1.0 keys by its encounter flag.
        if (Setup.Rules?.Flee is { } flee)
            CanFlee = flee;

        // Combat.CreateBody: each body as it's made works its radius out and is held in its field where it stands.
        foreach (var combatant in Combatants)
        {
            // 1.0 makes the bodies here, in slot order, after Combat.Setup has built the turn order (Combat.Init, 0x80022ED8), so a
            // body that finds no floor where it's made tries to the side (Body.SetDown's draws) after the turn order's draws.
            // The cell isn't moved with it: the target sets' reach tests read a nudged body into it (Combat.ResetTargetSets, next).
            combatant.Body.Sphere.Position = OnFloor(Body.SetDown(World, BodyStart(Arena.Origin, combatant.Cell), combatant.Look.Radius,
                Game.Random.Combat), combatant.Look.Radius);
            combatant.UpdateRadius(this);
            combatant.PlaceField(this);
        }
        var at = Current?.Body.Sphere.Position ?? Arena.Origin + ZonePoint;
        CombatCamera = new CombatCamera(at, Current?.Body.Heading ?? Vector2.UnitX);
        // CombatGui.Create, then each combatant's portrait into its frame as its body is made (Combat.CreateBody).
        Gui = Ui.CombatGui.For(this);
        StartFirstTurn();
        Fade.In(FadePerTick);
        // Combat.Init: a battle with its own rules (the Goblin Ambush's) heals the party's first member, and counts the hits it holds.
        if (Rule is { } own)
        {
            if (own.HealsLeader && Game.Party.Leader is { } leader)
                leader.Heal(leader.MaxHp - leader.Hp);
            KeelOverHits = own.KeelOver?.Hits ?? 0;
        }
    }

    /// <summary>
    /// What a combatant from the enemy list wields (the entity's enemy build, <c>0x8006E2E8</c>, through <c>0x8006E434</c>), by its
    /// AI's <paramref name="arms"/> (docs/systems/combat-ai.md#the-ai-record): the first of its slots to wield it has and can hold; 1.0's tries the entity's third
    /// weapon, then its first, and never reads the second. Returns the spare its AI keeps: the spare slot's, when a slot listed before
    /// it has a weapon too (1.0's first weapon, when it has a third).
    /// </summary>
    internal static Items.ItemInstance? ArmFromList(Character sheet, Items.ItemCatalog items, ArmsRule arms)
    {
        var weapons = sheet.Sheet.Weapons;
        sheet.Equipment.RemoveWeapon();
        sheet.Spares.Clear();
        foreach (var slot in arms.Wields)
        {
            if (weapons.In(slot) is { } weapon && sheet.Equipment.Weapon is null)
                sheet.Equipment.EquipWeapon(new Items.ItemInstance(items[weapon]));
        }
        if (arms.Spare is not { } spareSlot || weapons.In(spareSlot) is not { } spare)
            return null;
        var at = arms.Wields.ToList().IndexOf(spareSlot);
        return (at < 0 ? arms.Wields : arms.Wields.Take(at)).Any(s => weapons.In(s) is not null) ? new Items.ItemInstance(items[spare]) : null;
    }

    /// <summary>A stat's base value, or 0 for a stat the core doesn't keep.</summary>
    private static int BaseOf(Character sheet, RecordId stat) => StatId.TryFromRecord(stat) is { } s ? sheet.Stats.Base(s) : 0;

    /// <summary>The combat record's AI (docs/systems/combat-ai.md#the-ai-record): every combatant's whose entity names none, and who leads and where the arena's flee points are.</summary>
    private AiRecord _ai = null!;

    /// <summary>The AIs entities name of their own, as they're read.</summary>
    private readonly Dictionary<RecordId, AiRecord> _ais = [];

    /// <summary>The combat record's AI (docs/systems/combat-ai.md#the-ai-record).</summary>
    internal AiRecord AiRules => _ai;

    /// <summary>The AI an entity plays by: its own (<see cref="EntityCombat.Ai"/>), else the combat record's.</summary>
    internal AiRecord AiFor(EntityRecord? entity)
    {
        if (entity?.Combat?.Ai is not { } id)
            return _ai;
        if (!_ais.TryGetValue(id, out var ai))
            _ais[id] = ai = Game.Plugins.Get<AiRecord>(id);
        return ai;
    }

      /// <summary>
    /// For tests: the combatant at <paramref name="slot"/> made again from another sheet where it stands (<c>Combatant.Init</c> on a
    /// new entity), keeping its body, cell, turn's start, direction, footprint and flags, with the new entity's look (the heights the attack's sight reads); armed, with its first spell selected, its
    /// action from its weapon and a new AI record, as an enemy is made. Its field radius is worked out again.
    /// </summary>
    internal Combatant Recast(int slot, Character sheet)
    {
        var old = _slots[slot]!;
        var spare = ArmFromList(sheet, Game.Items, AiFor(sheet.Record).Arms);
        var c = new Combatant(slot, sheet, sheet.Record.Body ?? old.Look, old.Body, old.Flags)
        {
            MagicHost = this,
            Cell = old.Cell,
            TurnStart = old.TurnStart,
            Direction = old.Direction,
            Facing = old.Facing,
            ReadFrom = old.ReadFrom,
            Footprint = old.Footprint,
            Party = old.Party,
            Sounds = sheet.Record.Sounds,
        };
        c.SetDefaultAction(_rules, AllowsMelee);
        if (sheet.Spells.Count > 0)
            c.Spell = new SpellChoice(SpellSourceKind.Known);
        _slots[slot] = c;
        GiveAi(c, spare);
        c.UpdateRadius(this);
        return c;
    }

  /// <summary>A combatant the AI plays, with its record (<see cref="EnemyAI.Init"/>).</summary>
    private void GiveAi(Combatant c, Items.ItemInstance? spare)
    {
        c.Controlled = true;
        c.Ai = EnemyAI.Init(c, spare, AllowsMelee, AiFor(c.Sheet.Record), c.Sheet.Record.Combat);
    }

    /// <summary>
    /// Hands a party member's turns to the AI, as Sholeh's are played on the party's side: it gets an AI record from its sheet as she does
    /// (<see cref="EnemyAI.Init"/>, with no spare weapon) and from then on plays as she does, a turn it's already in going to the AI's state
    /// at its next tick. The playthrough bot's seam, not the original's; a battle that never calls it plays as before. Whether it did: not
    /// for one the AI already plays, or one on the enemies' side.
    /// </summary>
    /// <remarks>
    /// The AI's rules hold for it as for Sholeh: a spell it casts takes no reagent and a flask it throws isn't taken from the inventory,
    /// and it never flees, as fleeing is the enemies' alone (<see cref="EnemyAI.IsFleeing"/>).
    /// </remarks>
    public bool PlayByAi(Combatant c)
    {
        if (c.Controlled || c.Hostile)
            return false;
        GiveAi(c, null);
        return true;
    }

    /// <summary>
    /// The names of the flee points an arena may have, by the combat record's AI (<see cref="FlightRules.PointNames"/>, docs/systems/combat-ai.md#the-ai-record): 1.0's
    /// eight, <c>flee0</c> to <c>flee7</c>. None where the plugins have no combat record or AI.
    /// </summary>
    public static IReadOnlyList<string> FleePoints(PluginSet plugins) =>
        plugins.TrySingleton<CombatRecord>()?.Ai is { } id && plugins.TryGet<AiRecord>(id) is { } ai ? [.. ai.Flight.PointNames] : [];

    /// <summary>
    /// A spawn's name (<c>%s%u%c</c>, <c>Combat.SpawnPosition</c>, <c>0x8005C294</c>), by the arenas' convention
    /// (<see cref="SpawnRules.PointName"/>): the party's side's word or the enemies', the set and the letter.
    /// </summary>
    public string SpawnPoint(bool partySide, int set, int letter) => Spawns.PointName(partySide, set, letter);

    /// <summary>
    /// Where a combatant starts, and which way it faces (<c>Combat.SpawnPosition</c>), by the arenas' convention (<see cref="SpawnRules"/>):
    /// one draw for the direction, its side's of the battle's approach (<see cref="Approach"/>; 1.0's 1–3, or 5–7 for the enemies with
    /// collision byte 0); the set by the pace (<see cref="SpawnRules.Sets"/>), the reserves' first (<see cref="SpawnRules.Reserves"/>); the
    /// party on its side's points and the enemies on theirs, swapped in an ambush, where the Ranger's <paramref name="roll"/> moves the
    /// party's set (<see cref="SpawnRules.Shifted"/>). Returns the spawn's name, its point if the arena has it, and the direction.
    /// </summary>
    public (string Name, ReferencePointObject? Point, int Direction) Spawn(bool party, bool reserve, int letter, int? roll, IRandom random)
    {
        var (name, direction) = SpawnOf(Spawns, Approach, Setup.AniByte, party, reserve, letter, roll, random);
        return (name, Arena.Point(name), direction);
    }

    /// <summary><see cref="Spawn"/>'s name and direction, from the convention, the battle's approach and its pace.</summary>
    internal static (string Name, int Direction) SpawnOf(SpawnRules spawns, Approach approach, int pace, bool party, bool reserve, int letter,
        int? roll, IRandom random)
    {
        var range = party ? approach.Party : approach.Enemies;
        var direction = random.Range(range.From, range.To);
        var set = reserve ? spawns.Reserves[0] : spawns.SetOf(pace);
        if (approach.IsAmbush && party)
            set = spawns.Shifted(set, roll);
        // The party's on its own side's points and the enemies on theirs, the other way round in an ambush.
        return (spawns.PointName(party != approach.IsAmbush, set, letter), direction);
    }

    /// <summary>
    /// The party's roll in an ambush (<c>Party.BattleAmbushRoll</c>, <c>0x80076C60</c>): the skill with a <see cref="SkillChecks.Ambush"/>
    /// check, 1.0's Ranger, whose maker is the member with the strictly best modified level who has the Stamina for it, dead or not,
    /// rolling a d100 against Intelligence × 3 + Ranger × 10. Under it, the step for what's left, for the Stamina it costs (5 less
    /// the Ranger, at least 1); otherwise 0. With no one to roll, none, with no draw: 1.0's 2, which moves nothing.
    /// </summary>
    public static int? AmbushRoll(Party party, IRandom random)
    {
        if (party.Checks is not { } checks || checks.For(CheckUse.Ambush) is not var (skill, check)
            || SkillCheckRules.Maker(party, skill, check) is not { } ranger)
            return null;
        return checks.Check(ranger, skill, check, random);
    }

    /// <summary>
    /// A combatant on its spawn (<c>Combatant.Init</c>, <c>0x8005EAE0</c>, and <c>Combat.CreateBody</c>, <c>0x8005C474</c>):
    /// its cell the spawn's, truncated; its footprint twice its scaled radius, rounded, at least 1, taken on the grid; its
    /// facing by its direction, its body heading that way; and its body made a unit up at the cell and set down.
    /// </summary>
    private Combatant Add(int slot, Character sheet, bool hostile, bool party, int letter, int? roll)
    {
        var (name, point, direction) = Spawn(party, reserve: false, letter, roll, Game.Random.Combat);
        if (point is null)
            _problems.Add($"{Arena.Chunk.Id} has no spawn {name}, where the original stops (FindReferencePointName).");
        return Make(slot, sheet, hostile, party, CellOf(point), direction, nudge: false);
    }

    /// <summary>A spawn's cell: its X and Z truncated, or the zone engine's point for one the arena lacks.</summary>
    internal static Vector2 CellOf(ReferencePointObject? point) =>
        point is null ? new Vector2(ZonePoint.X, ZonePoint.Z) : new Vector2((byte)(int)point.Position.X, (byte)(int)point.Position.Z);

    /// <summary>
    /// A combatant's body where its set-down left it, or, where every try missed, rested on the floor under there
    /// (<see cref="Body.RestOnFloor"/>): the port's fix, the user's choice. 1.0 leaves it a unit up, under the arena's floor, and
    /// it falls through the world: about one battle in 14 with the party on G11's set 4, whose <c>good4a</c> lies in a band
    /// the sweep misses (<c>docs/systems/combat.md</c>). The draws are the original's either way.
    /// </summary>
    private Vector3 OnFloor((Vector3 Position, bool Grounded) setDown, float radius) =>
        setDown.Grounded ? setDown.Position : Body.RestOnFloor(World, setDown.Position, radius) ?? setDown.Position;

    /// <inheritdoc cref="OnFloor((Vector3, bool), float)"/>
    private Vector3 OnFloor(Vector3 position, float radius) =>
        position.Y != Arena.Origin.Y + BodyHeight ? position : Body.RestOnFloor(World, position, radius) ?? position;

    /// <summary>Where a body is made for a combatant at <paramref name="cell"/> of an arena at <paramref name="origin"/>, before it's set down.</summary>
    internal static Vector3 BodyStart(Vector3 origin, Vector2 cell) => origin + new Vector3(cell.X, BodyHeight, cell.Y);

    /// <summary>
    /// A combatant at a cell, facing a direction (<c>Combatant.Init</c> and <c>Combat.CreateBody</c>): its footprint taken on the
    /// grid, its body made a unit up and set down, and what A does with its weapon (<see cref="Combatant.SetDefaultAction"/>).
    /// Without <paramref name="nudge"/>, a body that finds no floor stays where it was made, for the setup's bodies to try to the side
    /// on the combat stream after the turn order is built, as 1.0's <c>Combat.CreateBody</c> does (<see cref="Build"/>).
    /// </summary>
    private Combatant Make(int slot, Character sheet, bool hostile, bool party, Vector2 cell, int direction, bool nudge = true)
    {
        var look = sheet.Record.Body ?? Visuals.NoBody;
        var footprint = Footprint(look);
        var at = BodyStart(Arena.Origin, cell);
        // A body walking to a point in combat gives it up where it stands after 30 ticks of coming no nearer (Body.StepTowardGoal).
        var body = Body.Spawn(World, at, look, nudge ? Game.Random.Combat : null);
        if (nudge)
            body.Sphere.Position = OnFloor(body.Sphere.Position, look.Radius);
        body.Heading = Directions[direction];
        body.GiveUpTicks = 30;
        body.StaysWhenStalled = true;
        var flags = CombatantFlags.Active | (hostile ? CombatantFlags.Hostile | CombatantFlags.FromEnemyList : 0);
        var combatant = new Combatant(slot, sheet, look, body, flags)
        {
            MagicHost = this,
            Cell = cell,
            TurnStart = cell,
            Direction = direction,
            Facing = Directions[direction],
            ReadFrom = body.Sphere.Position,
            Footprint = footprint,
            Party = party,
            Sounds = sheet.Record.Sounds,
        };
        Grid.Occupy((int)cell.X, (int)cell.Y, footprint);
        combatant.SetDefaultAction(_rules, AllowsMelee);
        // Combatant.Init: the first spell it knows is selected.
        if (sheet.Spells.Count > 0)
            combatant.Spell = new SpellChoice(SpellSourceKind.Known);
        // The core owns its actor's animations, which roll on the bodies' stream as the views' did (Start Early).
        if (Game.Plugins.TryGet<ActorRecord>(look.Actor) is { } actor)
        {
            combatant.Actor = Actors.ActorMotion.AsDrawn(Game.Plugins, actor, Game.Random.Animation);
            // A request that loses the tie with its state's end isn't dropped, as the original drops it (docs/formats/actors.md).
            if (combatant.Actor is { } motion)
                motion.Machine.KeepsLostRequests = true;
        }
        _slots[slot] = combatant;
        combatant.OnField = true;
        Cue(new CombatantJoined(combatant));
        return combatant;
    }

    /// <summary>How many cells across a body stands on: twice its scaled radius, rounded half away from zero, at least 1.</summary>
    public static int Footprint(EntityBody look)
    {
        var across = look.Radius * look.Scale;
        across += across;
        var cells = Rounding.HalfAwayToByte(across);
        return cells == 0 ? 1 : cells;
    }

    /// <summary>The combat strings' "%s begins action" (offset 0).</summary>
    public const int BeginsAction = 0x00;


    /// <summary>A line of the combat strings (String/Combat), by its byte offset in the original's table, a line every 4.</summary>
    public string CombatText(int offset) =>
        Game.Plugins.All<StringsRecord>(RecordTypes.Strings).FirstOrDefault(s => s.Name == "Combat")?.Lines.ElementAtOrDefault(offset / 4) ?? "";
}
