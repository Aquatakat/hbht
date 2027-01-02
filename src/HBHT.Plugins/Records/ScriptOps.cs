using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>Where an op can run: a script node's setup, condition or effect, or a trigger's <c>do</c>.</summary>
[Flags]
public enum OpUse
{
    None = 0,
    /// <summary>A node's <see cref="ScriptNode.Setup"/>, run as it's reached.</summary>
    Setup = 0x1,
    /// <summary>A node's <see cref="ScriptNode.Condition"/>, or a trigger's <c>if</c>.</summary>
    Condition = 0x2,
    /// <summary>A node's <see cref="ScriptNode.Effect"/>, run as it's left.</summary>
    Effect = 0x4,
    /// <summary>A trigger's <c>do</c>.</summary>
    Trigger = 0x8,
    /// <summary>A trigger's <c>if</c> alone: a condition on what the event is about, which a script node has none of.</summary>
    EventCondition = 0x10,
    /// <summary>A derived flag's <see cref="FlagFormula.Check"/>: a condition that only reads, whose value changes as time passes or the party does (ADR 0046).</summary>
    Formula = 0x20,
    /// <summary>
    /// A trigger's <c>do</c> on an event fired inside a battle (<see cref="BattleEvents"/>): an op that changes nothing the battle is
    /// playing with, so it can run while one is.
    /// </summary>
    InBattle = 0x40,
    /// <summary>
    /// A wander node's <see cref="WanderNodeObject.Errand"/>: what whoever comes there does (docs/systems/wanderers.md#errands). An op that names an actor is theirs, and names them by
    /// <see cref="Who.Subject"/>.
    /// </summary>
    Errand = 0x80,
}

/// <summary>Which side of a battle a combatant fights on, as <see cref="ScriptOp.CheckSubjectSide"/> asks.</summary>
public enum BattleSide
{
    /// <summary>The party's, Sholeh's among them when she fights for it.</summary>
    Party,

    /// <summary>The enemies'.</summary>
    Enemies,
}

/// <summary>What <see cref="ScriptOp.CheckWorld"/> reads: the calendar's numbers and the weather's, which 1.0 writes into runs of flags.</summary>
public enum WorldValue
{
    /// <summary>0 new, 1 crescent, 2 quarter, 3 full.</summary>
    MoonPhase,
    /// <summary>0 morning (from 6:00), 1 midday (9:00), 2 afternoon (12:00), 3 evening (18:00), 4 night (21:00).</summary>
    PartOfDay,
    /// <summary>The week of the season × 7 + the day of the week, 0–55.</summary>
    DayOfSeason,
    /// <summary>0–5.</summary>
    Season,
    /// <summary>0–6.</summary>
    DayOfWeek,
    /// <summary>The week of the season, 0–7.</summary>
    Week,
    /// <summary>0 clear, 1 rain, 2 snow: what falls or is setting in. Fog is 0.</summary>
    Precipitation,
}

/// <summary>
/// One op of a script or a trigger (docs/systems/scripts.md#the-format): a type the core implements, with named parameters, written with its <c>op</c>.
/// docs/systems/scripts.md lists every op with the original's command number. Each type says where it can run
/// (<see cref="Use"/>); validation refuses it anywhere else, and the core passes over it there. A type no build knows loads as
/// a plain <see cref="ScriptOp"/>, which does nothing and is reported.
/// </summary>
/// <remarks>
/// <para>
/// A <b>mark</b> is a reference point's <see cref="ReferencePointObject.Mark"/>, counted from the number the script was
/// started with (a script object's <see cref="ScriptObject.Marks"/>), and looked for in the cut-scene's stage. An
/// <b>actor</b> is an entity the cut-scene has spawned, or in a conversation the one talking. Where an op names an entity it can name a place in
/// the party instead, or whoever a called script is about (<see cref="Who"/>).
/// </para>
/// <para>
/// Ops that take time wait for it, as 1.0's do, unless their <c>continues</c> is true. The runner runs a node's effect and then
/// its wait; a camera move doesn't wait (<see cref="CameraWait"/> does).
/// </para>
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "op", IgnoreUnrecognizedTypeDiscriminators = true)]
// Setup.
[JsonDerivedType(typeof(CameraCutTo), "camera.cutTo")]
[JsonDerivedType(typeof(CameraLookAt), "camera.lookAt")]
[JsonDerivedType(typeof(CameraTurnTo), "camera.turnTo")]
[JsonDerivedType(typeof(CameraMoveTo), "camera.moveTo")]
[JsonDerivedType(typeof(CameraFollow), "camera.follow")]
[JsonDerivedType(typeof(CameraGoRound), "camera.goRound")]
[JsonDerivedType(typeof(CameraTime), "camera.time")]
[JsonDerivedType(typeof(ActorSpawn), "actor.spawn")]
[JsonDerivedType(typeof(ActorFace), "actor.face")]
[JsonDerivedType(typeof(ActorFade), "actor.fade")]
[JsonDerivedType(typeof(ActorLook), "actor.look")]
[JsonDerivedType(typeof(ActorExpress), "actor.express")]
[JsonDerivedType(typeof(BattleAddEnemy), "battle.addEnemy")]
[JsonDerivedType(typeof(BattleArena), "battle.arena")]
[JsonDerivedType(typeof(BattleApproach), "battle.approach")]
[JsonDerivedType(typeof(BattlePace), "battle.pace")]
[JsonDerivedType(typeof(ScriptResetChoices), "script.resetChoices")]
[JsonDerivedType(typeof(TrackStart), "track.start")]
[JsonDerivedType(typeof(TrackStop), "track.stop")]
[JsonDerivedType(typeof(TrackSignal), "track.signal")]
// Conditions.
[JsonDerivedType(typeof(CheckMember), "check.member")]
[JsonDerivedType(typeof(CheckFlag), "check.flag")]
[JsonDerivedType(typeof(CheckSkill), "check.skill")]
[JsonDerivedType(typeof(CheckItem), "check.item")]
[JsonDerivedType(typeof(CheckBestStat), "check.bestStat")]
[JsonDerivedType(typeof(CheckBestSkill), "check.bestSkill")]
[JsonDerivedType(typeof(CheckWorld), "check.world")]
[JsonDerivedType(typeof(CheckTerrain), "check.terrain")]
[JsonDerivedType(typeof(CheckWorstStat), "check.worstStat")]
[JsonDerivedType(typeof(CheckStat), "check.stat")]
[JsonDerivedType(typeof(CheckPartySize), "check.partySize")]
[JsonDerivedType(typeof(CheckGold), "check.gold")]
[JsonDerivedType(typeof(CheckSubjectKind), "check.subjectKind")]
[JsonDerivedType(typeof(CheckOutcome), "check.outcome")]
[JsonDerivedType(typeof(CheckName), "check.name")]
[JsonDerivedType(typeof(CheckRound), "check.round")]
[JsonDerivedType(typeof(CheckSubjectSide), "check.subjectSide")]
[JsonDerivedType(typeof(CheckEnemy), "check.enemy")]
[JsonDerivedType(typeof(CheckEncounter), "check.encounter")]
[JsonDerivedType(typeof(CheckDamage), "check.damage")]
[JsonDerivedType(typeof(CheckStriker), "check.striker")]
[JsonDerivedType(typeof(CheckHitsTaken), "check.hitsTaken")]
// Effects.
[JsonDerivedType(typeof(FlagSet), "flag.set")]
[JsonDerivedType(typeof(FlagClear), "flag.clear")]
[JsonDerivedType(typeof(ScriptEnd), "script.end")]
[JsonDerivedType(typeof(ScreenDip), "screen.dip")]
[JsonDerivedType(typeof(PartyAddGold), "party.addGold")]
[JsonDerivedType(typeof(PartyTakeGold), "party.takeGold")]
[JsonDerivedType(typeof(PartyAddItem), "party.addItem")]
[JsonDerivedType(typeof(PartyTakeItem), "party.takeItem")]
[JsonDerivedType(typeof(ActorWalkTo), "actor.walkTo")]
[JsonDerivedType(typeof(ActorRunTo), "actor.runTo")]
[JsonDerivedType(typeof(ActorAnimate), "actor.animate")]
[JsonDerivedType(typeof(SoundPlay), "sound.play")]
[JsonDerivedType(typeof(ShopOpen), "shop.open")]
[JsonDerivedType(typeof(BattleStart), "battle.start")]
[JsonDerivedType(typeof(TrainingOpen), "training.open")]
[JsonDerivedType(typeof(PartyAddMember), "party.addMember")]
[JsonDerivedType(typeof(PartyRemoveMember), "party.removeMember")]
[JsonDerivedType(typeof(ScriptRandomLine), "script.randomLine")]
[JsonDerivedType(typeof(ScriptCall), "script.call")]
[JsonDerivedType(typeof(ActorHold), "actor.hold")]
[JsonDerivedType(typeof(ActorPutAway), "actor.putAway")]
[JsonDerivedType(typeof(PartyCampHeal), "party.campHeal")]
[JsonDerivedType(typeof(PartyAddExperience), "party.addExperience")]
[JsonDerivedType(typeof(ScriptWait), "script.wait")]
[JsonDerivedType(typeof(CameraWait), "camera.wait")]
[JsonDerivedType(typeof(TrackWait), "track.wait")]
// A character's sheet.
[JsonDerivedType(typeof(CharacterRaiseStat), "character.raiseStat")]
[JsonDerivedType(typeof(CharacterRaiseSkill), "character.raiseSkill")]
[JsonDerivedType(typeof(CharacterRaiseSpell), "character.raiseSpell")]
[JsonDerivedType(typeof(CharacterRaiseProtection), "character.raiseProtection")]
// The world's.
[JsonDerivedType(typeof(WorldRegate), "world.regate")]
[JsonDerivedType(typeof(WorldShowPlace), "world.showPlace")]
// How big people are, and the player's jump.
[JsonDerivedType(typeof(BodySize), "body.size")]
[JsonDerivedType(typeof(PlayerJump), "player.jump")]
// A menu of a mod's own.
[JsonDerivedType(typeof(MenuOpen), "menu.open")]
[JsonDerivedType(typeof(MenuClose), "menu.close")]
[JsonDerivedType(typeof(MenuSet), "menu.set")]
// A trigger's alone.
[JsonDerivedType(typeof(CinematicPlay), "cinematic.play")]
[JsonDerivedType(typeof(StartScript), "script.start")]
[JsonDerivedType(typeof(CreditsRoll), "credits.roll")]
[JsonDerivedType(typeof(GameOver), "game.over")]
[JsonDerivedType(typeof(PartyLearnTrueName), "party.learnTrueName")]
[JsonDerivedType(typeof(MessageShow), "message.show")]
[JsonDerivedType(typeof(PartyHeal), "party.heal")]
[JsonDerivedType(typeof(PartyRestoreStat), "party.restoreStat")]
[JsonDerivedType(typeof(TrekReturnTo), "trek.returnTo")]
// A battle's, on the events inside one.
[JsonDerivedType(typeof(BattleHeal), "battle.heal")]
[JsonDerivedType(typeof(BattleLockLine), "battle.lockLine")]
[JsonDerivedType(typeof(BattleVictoryLine), "battle.victoryLine")]
[JsonDerivedType(typeof(BattleSpare), "battle.spare")]
[JsonDerivedType(typeof(BattleHold), "battle.hold")]
[JsonDerivedType(typeof(BattleDamage), "battle.damage")]
[JsonDerivedType(typeof(BattleKeelOver), "battle.keelOver")]
[JsonDerivedType(typeof(BattleAura), "battle.aura")]
[JsonDerivedType(typeof(BattleInterrupt), "battle.interrupt")]
[JsonDerivedType(typeof(BattleSeek), "battle.seek")]
// Lua.
[JsonDerivedType(typeof(Lua), "lua")]
public partial record ScriptOp
{
    /// <summary>Where it can run. None for a type this build doesn't know.</summary>
    [JsonIgnore]
    public OpUse Use => Places();

    /// <summary>Each type's <see cref="Use"/>: a method, so that no type's is written.</summary>
    protected virtual OpUse Places() => OpUse.None;

    /// <summary>
    /// The events it can run on, for an op that acts on what one of them is in the middle of (the battle's, <see cref="BattleEvents"/>);
    /// null for any its places allow. Validation refuses it on another, and firing passes over it there.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string>? OnlyOn => Events();

    /// <summary>Each type's <see cref="OnlyOn"/>.</summary>
    protected virtual IReadOnlyList<string>? Events() => null;

    /// <summary>
    /// The events inside a battle it can run on, for an op that also runs outside one (a character's raises): null for any its places
    /// allow. On the others it would change what the battle is playing with.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string>? InBattleOnlyOn => InBattleEvents();

    /// <summary>Each type's <see cref="InBattleOnlyOn"/>.</summary>
    protected virtual IReadOnlyList<string>? InBattleEvents() => null;

    /// <summary>The op's name as plugins write it, or null for one this build doesn't know.</summary>
    [JsonIgnore]
    public string? Name => Names.GetValueOrDefault(GetType());

    private static readonly Dictionary<Type, string> Names = typeof(ScriptOp)
        .GetCustomAttributes(typeof(JsonDerivedTypeAttribute), false).Cast<JsonDerivedTypeAttribute>()
        .ToDictionary(a => a.DerivedType, a => (string)a.TypeDiscriminator!);

    /// <summary>Whether it only stages a scene: cameras, actors, sounds, waits and tracks, which change nothing in the game.</summary>
    [JsonIgnore]
    public bool IsStaging => Name is { } name && Stages(name);

    /// <summary>Whether the op of a name only stages a scene (<see cref="IsStaging"/>).</summary>
    public static bool Stages(string name) => name.StartsWith("camera.", StringComparison.Ordinal) || name.StartsWith("actor.", StringComparison.Ordinal) || name.StartsWith("track.", StringComparison.Ordinal)
        || name is "script.wait" or "screen.dip" or "sound.play";

    /// <summary>
    /// Whether a side track can run it (docs/systems/scripts.md#tracks): it stages the scene, asks something, or runs another script. What changes the game, or ends the scene, is the main line's, as how far a
    /// track has got goes by how fast the player reads.
    /// </summary>
    /// <param name="place">Where the node has it.</param>
    public bool RunsBeside(OpUse place) => IsStaging || place == OpUse.Condition && this is Check || this is ScriptCall or ScriptEnd;

    // ---- Setup -------------------------------------------------------------------------------------------------------------

    /// <summary>A move of the cut-scene's camera: to a mark, or to an actor's eyes. Exactly one of the two.</summary>
    public abstract record CameraMove : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
        /// <summary>The mark to move to, counted from the script's marks. Null if it's an actor.</summary>
        public int? Mark { get; init; }
        /// <summary>The actor whose eyes it goes to. Null if it's a mark.</summary>
        [RefersTo(RecordTypes.Entity, RecordTypes.Who)]
        public RecordId? Entity { get; init; }
    }

    /// <summary>The camera jumps to the mark, or to the actor's eyes, hiding the actor (Borg13 4 and 5).</summary>
    public sealed record CameraCutTo : CameraMove;

    /// <summary>A camera move that aims it, which can be at the middle of two actors.</summary>
    public abstract record CameraAim : CameraMove
    {
        /// <summary>A second actor, for the middle of the two. In a cut-scene alone. Where it's a place that no one has, it's the first by themself.</summary>
        [RefersTo(RecordTypes.Entity, RecordTypes.Who)]
        public RecordId? And { get; init; }

        /// <summary>At the actor's face as their animation has it just then, rather than at the height their body is said to have, which is over the head of one who stoops. In a cut-scene alone.</summary>
        public bool Face { get; init; }
    }

    /// <summary>The camera turns at once to look at the mark or the actor (6 and 7).</summary>
    public sealed record CameraLookAt : CameraAim;

    /// <summary>
    /// The camera turns to look at the mark or the actor over <see cref="Ticks"/>, eased, or at a steady speed if
    /// <see cref="Steady"/> (8–11: 1.0's angle-to a point and pan-to an actor are steady, the other two eased).
    /// </summary>
    /// <param name="Ticks">How long it takes; without, the latest <see cref="CameraTime"/>'s.</param>
    /// <param name="Steady">It turns at a steady speed rather than eased.</param>
    public sealed record CameraTurnTo(
        int? Ticks = null,
        bool Steady = false) : CameraAim;

    /// <summary>The camera moves to the mark or the actor's eyes over <see cref="Ticks"/>, eased (12 and 13).</summary>
    /// <param name="Ticks">How long it takes; without, the latest <see cref="CameraTime"/>'s.</param>
    public sealed record CameraMoveTo(int? Ticks = null) : CameraMove;

    /// <summary>The camera keeps aiming at the actor (14, which follows the speaker).</summary>
    /// <param name="Entity">The actor it keeps aiming at.</param>
    public sealed record CameraFollow([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>
    /// The camera goes round the mark, the actor or the middle of two, from where it is, aimed at them all the way and going with them as they walk (docs/systems/scripts.md#going-round). In a cut-scene alone.
    /// </summary>
    /// <param name="Degrees">How far round it goes: clockwise as seen from above, and the other way below 0. With 0 it only stays with them.</param>
    /// <param name="Ticks">How long that takes; without, the latest <see cref="CameraTime"/>'s.</param>
    /// <param name="Distance">How far from them it comes to be, across the ground; without, as far as it is.</param>
    /// <param name="Height">How high over what it's aimed at, the actors' eyes or the mark, it comes to be; without, as high as it is.</param>
    /// <param name="Steady">It goes at a steady speed rather than easing in and out.</param>
    /// <param name="Loops">It goes on at that pace, as far again each time, until another move takes the camera or its track is stopped. Nothing waits for it, and the player reads on.</param>
    public sealed record CameraGoRound(
        float Degrees = 0,
        int? Ticks = null,
        float? Distance = null,
        float? Height = null,
        bool Steady = false,
        bool Loops = false) : CameraAim;

    /// <summary>How long the camera moves after it take, until another says otherwise, across nodes. It starts at 60 (15).</summary>
    /// <param name="Ticks">How long later camera moves take, where they don't say themselves.</param>
    public sealed record CameraTime(int Ticks) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>The actor, one of the script's <see cref="ScriptRecord.Entities"/>, appears standing at the mark (18).</summary>
    /// <param name="Entity">The actor that appears.</param>
    /// <param name="Mark">The mark it stands at.</param>
    public sealed record ActorSpawn([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: KeepZero] int Mark) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>The actor turns to face the mark (17).</summary>
    /// <param name="Entity">The actor that turns.</param>
    /// <param name="Mark">The mark it faces.</param>
    public sealed record ActorFace([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: KeepZero] int Mark) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup | OpUse.Errand;
    }

    /// <summary>
    /// The actor fades out of sight, or back into it, with their shadow and what they hold. The scene goes on meanwhile, and so does whatever they're doing: to wait for it, wait as many ticks. In the setup that
    /// brings them in, at once, it has them come in unseen. The port's own.
    /// </summary>
    /// <param name="Entity">The actor that fades.</param>
    /// <param name="Alpha">How much of them is left to see at the end: 0 for nothing, 255 for all of them, and 128 to be half seen through. Left out, they fade away.</param>
    /// <param name="Ticks">How long it takes. Left out, or 0, it's at once.</param>
    public sealed record ActorFade([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, byte Alpha = 0, int Ticks = 0) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>
    /// The actor turns their head, and before it their eyes where their model has any: to look at another actor or a mark, or by so much, or both, over whatever they're doing. They go on looking, and follow whoever it is as they move, until another look, and with nothing to look at
    /// and no turn they're as their animation has them again. The scene goes on meanwhile: to wait for it, wait as many ticks. The port's own.
    /// </summary>
    /// <param name="Entity">The actor whose head turns.</param>
    /// <param name="At">The actor they look at, in the eyes. Left out, it's a mark, or no one.</param>
    /// <param name="Mark">The mark they look at, where that isn't an actor.</param>
    /// <param name="Turn">How far they turn their head to their right, in degrees, or to their left for less than 0: from what they look at, or from where their animation has it.</param>
    /// <param name="Nod">How far they nod it down, in degrees, or up for less than 0.</param>
    /// <param name="Tilt">How far they tilt it to their right shoulder, in degrees, or to their left for less than 0.</param>
    /// <param name="Ticks">How long they take to come to it. Left out, it's 20, a third of a second, and with 0 it's at once.</param>
    /// <param name="EyesOnly">Only their eyes go there, as far as eyes do, and their head stays where it is or goes on to what it was told: a glance. The turn and the nod are the eyes' then.</param>
    public sealed record ActorLook(
        [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity,
        [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? At = null,
        int? Mark = null,
        float Turn = 0,
        float Nod = 0,
        float Tilt = 0,
        int? Ticks = null,
        bool EyesOnly = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;

        /// <summary>Whether it has them stop looking.</summary>
        [JsonIgnore]
        public bool IsStop => At is null && Mark is null && Turn == 0 && Nod == 0 && Tilt == 0;

        /// <summary>What's wrong with a look of the eyes' alone that tilts.</summary>
        internal const string NoTilt = "Eyes don't tilt: with eyesOnly there's a turn and a nod.";
    }

    /// <summary>
    /// The actor has an expression on their face, over whatever they're doing, until they're told to have another, or with none to be as they were. A model that hasn't got it does nothing: only a mod's own have any. The scene goes on
    /// meanwhile: to wait for it, wait as many ticks. In a conversation it's the talkers', and is over as it ends. The port's own.
    /// </summary>
    /// <param name="Entity">The actor whose face it is.</param>
    /// <param name="Expression">The expression, or left out for none.</param>
    /// <param name="Strength">How much of it, from 0 to 1. Left out, it's all of it.</param>
    /// <param name="Ticks">How long they take to come to it. Left out, it's 15, a quarter of a second, and with 0 it's at once.</param>
    public sealed record ActorExpress(
        [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity,
        [property: RefersTo(RecordTypes.Expression)] RecordId? Expression = null,
        [property: KeepZero] float? Strength = null,
        int? Ticks = null) : ScriptOp
    {
        /// <summary>What's wrong with a strength past its ends.</summary>
        internal const string NoStrength = "An expression's strength goes from 0 to 1.";

        /// <summary>What's wrong with a time under 0.</summary>
        internal const string NoTime = "Coming to an expression takes 0 ticks or more.";

        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>Adds an enemy to the battle <see cref="BattleStart"/> starts, up to 12 (16).</summary>
    /// <param name="Entity">The enemy (<c>aidyn:entity/0x…</c>).</param>
    public sealed record BattleAddEnemy([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>
    /// The battle's arena, a chunk of the Battle arenas (21). The original names it by its number (<c>Zones.ArenaChunks</c>, the order of
    /// map set 16's chunks), and one above 27 is arena 0, which the importer resolves.
    /// </summary>
    /// <param name="Arena">The arena chunk.</param>
    public sealed record BattleArena([property: RefersTo(RecordTypes.Chunk)] RecordId Arena) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>How the battle was come to (20, the script's byte at <c>0x1C6</c>, which <c>BattleSetup.Scripted</c> copies to <c>0x800D947E</c>).</summary>
    /// <param name="Approach">An index into the combat record's <see cref="SpawnRules.Approaches"/>: 0 facing, 1 behind, 2 an ambush; any other plays as behind's.</param>
    public sealed record BattleApproach([property: KeepZero] int Approach) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>The player's pace as the battle began (22, the script's byte at <c>0x1C7</c>, which <c>BattleSetup.Scripted</c> copies to <c>0x800D9480</c>).</summary>
    /// <param name="Pace">An index into the combat record's <see cref="SpawnRules.Sets"/>: 0 standing, 1 sneaking, 2 walking, 3 running.</param>
    public sealed record BattlePace([property: KeepZero] int Pace) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>Every choice counts as not taken again (60).</summary>
    public sealed record ScriptResetChoices : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>
    /// Starts a side track: nodes of this script, or another cut-scene, that run beside the rest from here on, with waits of their own (docs/systems/scripts.md#tracks). A track that's running already from
    /// the same place runs on, and one of the same name from elsewhere is stopped for it.
    /// </summary>
    /// <param name="Track">What it's called, to wait for it or stop it by.</param>
    /// <param name="Node">The node of this script that it starts at. This or a script.</param>
    /// <param name="Script">The cut-scene that it runs, from its start. This or a node.</param>
    /// <param name="About">For a script, whom it's about, who is <c>hbht:who/subject</c> in it; without, whoever this script is about.</param>
    /// <param name="Marks">For a script, what its marks count from, on top of what this script's do.</param>
    /// <param name="Loops">It starts again each time it's done, until it's stopped or the cut-scene ends.</param>
    public sealed record TrackStart(
        string Track,
        [property: KeyOf("nodes")] int? Node = null,
        [property: RefersTo(RecordTypes.Script)] RecordId? Script = null,
        [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? About = null,
        int Marks = 0,
        bool Loops = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>Stops a side track where it is: its camera moves end there, whoever it has walking stands, and an animation plays out. For one that's done, what it left going.</summary>
    /// <param name="Track">Which.</param>
    public sealed record TrackStop(string Track) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    /// <summary>Says that the script has come this far, for a track that waits for it (<see cref="TrackWait"/>). It stays said to the end of the cut-scene.</summary>
    /// <param name="Signal">What the signal's called.</param>
    public sealed record TrackSignal(string Signal) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Setup;
    }

    // ---- Conditions --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A value an If or Case branches on, or a trigger tests. A Case takes the links whose selects hold it. A node's If takes its first link where it holds,
    /// which is at exactly 1, or in <see cref="Between"/>, as do a trigger's and what stops a call.
    /// </summary>
    public abstract record Check : ScriptOp
    {
        protected override OpUse Places() => OpUse.Condition;

        /// <summary>The values it holds at, in an If's condition, a trigger's <c>if</c> or a call's <c>stopWhen</c>. Without it, 1 alone. A Case's has none, as its links select by theirs.</summary>
        public ScriptRange? Between { get; init; }

        /// <summary>Whether it holds at a value, where it's one that can have a <see cref="Between"/>.</summary>
        public bool Holds(int value) => Between is { } range ? range.Holds(value) : value == 1;

        /// <summary>A value at which it holds, or doesn't, to suppose where it's asked.</summary>
        public int At(bool holds) => Between is not { } range ? holds ? 1 : 0 : holds ? range.Min : range.Min > 0 ? range.Min - 1 : (range.Max ?? int.MaxValue - 1) + 1;
    }

    /// <summary>1 if the entity is in the party (23).</summary>
    /// <param name="Entity">The entity looked for in the party.</param>
    public sealed record CheckMember([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : Check;

    /// <summary>The flag's value (24).</summary>
    /// <param name="Flag">The flag read.</param>
    public sealed record CheckFlag([property: RefersTo(RecordTypes.Flag)] RecordId Flag) : Check;

    /// <summary>
    /// The party's best level in the skill, rolled 0–21 while the random flag is set (25). A script keeps its first check of
    /// each skill, and the map object that started it remembers it.
    /// </summary>
    /// <param name="Skill">The skill (<c>aidyn:skill/n</c>).</param>
    public sealed record CheckSkill([property: RefersTo(RecordTypes.Skill)] RecordId Skill) : Check;

    /// <summary>1 if the party has the item, carried or equipped (26).</summary>
    /// <param name="Item">The item looked for.</param>
    public sealed record CheckItem([property: RefersTo(RecordTypes.Item)] RecordId Item) : Check;

    /// <summary>The party's best value of the stat (27).</summary>
    /// <param name="Stat">The stat (<c>aidyn:stat/n</c>).</param>
    public sealed record CheckBestStat([property: RefersTo(RecordTypes.Stat)] RecordId Stat) : Check
    {
        protected override OpUse Places() => OpUse.Condition | OpUse.Formula;
    }

    /// <summary>
    /// The highest modified level of the skill among the party's living members, with no roll and nothing paid or remembered: the port's
    /// own op, for what 1.0's flags for the party's best skills were to hold (ADR 0046). <see cref="CheckSkill"/> is a check made.
    /// </summary>
    /// <param name="Skill">The skill (<c>aidyn:skill/n</c>).</param>
    public sealed record CheckBestSkill([property: RefersTo(RecordTypes.Skill)] RecordId Skill) : Check
    {
        protected override OpUse Places() => OpUse.Condition | OpUse.Formula;
    }

    /// <summary>One of the calendar's or the weather's numbers: the port's own op, for what 1.0 writes into runs of flags (ADR 0046).</summary>
    /// <param name="Value">Which number it reads.</param>
    public sealed record CheckWorld(WorldValue Value) : Check
    {
        protected override OpUse Places() => OpUse.Condition | OpUse.Formula;
    }

    /// <summary>1 if the chunk the player is in is of this terrain: the port's own op, in place of 1.0's four flags for 28 terrains (ADR 0046).</summary>
    /// <param name="Terrain">The terrain (<c>aidyn:terrain/n</c>).</param>
    public sealed record CheckTerrain([property: RefersTo(RecordTypes.Terrain)] RecordId Terrain) : Check
    {
        protected override OpUse Places() => OpUse.Condition | OpUse.Formula;
    }

    /// <summary>The party's worst value of the stat (28).</summary>
    /// <param name="Stat">The stat (<c>aidyn:stat/n</c>).</param>
    public sealed record CheckWorstStat([property: RefersTo(RecordTypes.Stat)] RecordId Stat) : Check;

    /// <summary>The member's value of the stat (29, the speaker's).</summary>
    /// <param name="Member">The party member whose value it reads.</param>
    /// <param name="Stat">The stat (<c>aidyn:stat/n</c>).</param>
    public sealed record CheckStat([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Member, [property: RefersTo(RecordTypes.Stat)] RecordId Stat) : Check;

    /// <summary>How many are in the party (30).</summary>
    public sealed record CheckPartySize : Check;

    /// <summary>The party's gold (31). 1.0 reads its low 16 bits; the port reads it whole.</summary>
    public sealed record CheckGold : Check;

    /// <summary>
    /// 1 if the event is about an item of this kind, such as the potion <c>item.gained</c> is about. A trigger's alone: a script
    /// node's condition has no event.
    /// </summary>
    /// <param name="Kind">The kind of item.</param>
    public sealed record CheckSubjectKind(ItemKind Kind) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// 1 if the battle <c>battle.ended</c> is about ended so: won, lost, spared, fled or interrupted; on <c>battle.ending</c>, is ending so. A
    /// trigger's alone, and 0 on any event but those and <c>battle.won</c>, <c>battle.lost</c> and <c>battle.fled</c>.
    /// </summary>
    /// <param name="Outcome">How the battle ended.</param>
    public sealed record CheckOutcome(BattleOutcome Outcome) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// 1 if the name typed into the name entry, as <c>cheat.entered</c> is fired about, is exactly <paramref name="Text"/>, as the
    /// entry writes it (its first letter and any after a space capitals, the rest small). A trigger's alone. A name some trigger on
    /// <c>cheat.entered</c> checks for is a code, which isn't taken as the name.
    /// </summary>
    /// <param name="Text">The name it must be.</param>
    public sealed record CheckName(string Text) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// The battle's round, counted from 1, on an event fired inside a battle (<see cref="BattleEvents"/>): the round that has just ended
    /// on <c>round.ended</c>, the one being played on the others, 1 on <c>battle.started</c>. A trigger's alone, and 0 outside a battle.
    /// </summary>
    public sealed record CheckRound : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// 1 if the combatant the event is about fights on <paramref name="Side"/>: <c>combatant.died</c>'s, or <c>battle.lost</c>'s where the
    /// leader's death lost it. A trigger's alone, and 0 on an event about no combatant, so with a <see cref="Check.Between"/> of 0 to 0 it
    /// asks that the event be about none on that side.
    /// </summary>
    /// <param name="Side">The side.</param>
    public sealed record CheckSubjectSide(BattleSide Side) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// How many of the entity's combatants stand on the enemies' side of the battle an event is fired in (<see cref="BattleEvents"/>): on the
    /// field, neither dead nor gone, reserves still to come not counted. A trigger's alone, and 0 outside a battle.
    /// </summary>
    /// <param name="Entity">The enemy's entity.</param>
    public sealed record CheckEnemy([property: RefersTo(RecordTypes.Entity)] RecordId Entity) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// 1 if the battle an event is fired in (<see cref="BattleEvents"/>) is fought under the encounter flag <paramref name="Flag"/>, the one
    /// its source gives, by which 1.0 keys a battle's own rules (the Goblin Ambush's 978): for an event about something else, such as
    /// <c>blow.landing</c>'s struck combatant. A trigger's alone, and 0 outside a battle.
    /// </summary>
    /// <param name="Flag">The encounter flag.</param>
    public sealed record CheckEncounter([property: RefersTo(RecordTypes.Flag)] RecordId Flag) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// The hit points the blow about to land will take, on <c>blow.landing</c>, as an earlier trigger's <see cref="BattleDamage"/> left it:
    /// 1 or more. A trigger's alone, and 0 on any other event.
    /// </summary>
    public sealed record CheckDamage : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>1 if the blow about to land, on <c>blow.landing</c>, is struck by one of <paramref name="Entity"/>'s combatants. A trigger's alone, and 0 on any other event.</summary>
    /// <param name="Entity">The striker's entity.</param>
    public sealed record CheckStriker([property: RefersTo(RecordTypes.Entity)] RecordId Entity) : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    /// <summary>
    /// How many blows have hurt the combatant the event is about in this battle (<c>blow.landing</c>'s, each that landed with damage;
    /// <c>combatant.died</c>'s; <c>battle.lost</c>'s leader): on <c>blow.landing</c> those before the one about to land. What a battle's rule
    /// counts by, as the Goblin Ambush's keel-over at Alaron's second (1.0's <c>Combat.ShadowTurnsLeft</c>, <c>0x800D94CE</c>). A trigger's
    /// alone, and 0 on an event about no combatant.
    /// </summary>
    public sealed record CheckHitsTaken : Check
    {
        protected override OpUse Places() => OpUse.EventCondition;
    }

    // ---- Effects -----------------------------------------------------------------------------------------------------------

    /// <summary>Sets the flag.</summary>
    /// <param name="Flag">The flag.</param>
    public sealed record FlagSet([property: RefersTo(RecordTypes.Flag)] RecordId Flag) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle | OpUse.Errand;
    }

    /// <summary>Clears the flag.</summary>
    /// <param name="Flag">The flag.</param>
    public sealed record FlagClear([property: RefersTo(RecordTypes.Flag)] RecordId Flag) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle | OpUse.Errand;
    }

    /// <summary>Ends the script (34).</summary>
    public sealed record ScriptEnd : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>The screen dips to black over a second and comes back over another, while the script carries on (35).</summary>
    public sealed record ScreenDip : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>Gives the party gold (36).</summary>
    /// <param name="Amount">How much gold.</param>
    public sealed record PartyAddGold(int Amount) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle;
    }

    /// <summary>Takes gold, or does nothing if the party has less (37).</summary>
    /// <param name="Amount">How much gold.</param>
    public sealed record PartyTakeGold(int Amount) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle;
    }

    /// <summary>Gives the party the item.</summary>
    /// <param name="Item">The item.</param>
    public sealed record PartyAddItem([property: RefersTo(RecordTypes.Item)] RecordId Item) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle;
    }

    /// <summary>Takes the item, if the party has it; the debug build crashes if it hasn't (39).</summary>
    /// <param name="Item">The item.</param>
    public sealed record PartyTakeItem([property: RefersTo(RecordTypes.Item)] RecordId Item) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>The actor walks to the mark, and the script waits until it's there unless it <see cref="Continues"/> (40).</summary>
    /// <param name="Entity">The actor that walks.</param>
    /// <param name="Mark">The mark it walks to.</param>
    /// <param name="Continues">The script goes on at once rather than waiting for it, as the original always waits.</param>
    public sealed record ActorWalkTo([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: KeepZero] int Mark, bool Continues = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>The actor runs to the mark, and the script waits until it's there unless it <see cref="Continues"/> (41).</summary>
    /// <param name="Entity">The actor that runs.</param>
    /// <param name="Mark">The mark it runs to.</param>
    /// <param name="Continues">The script goes on at once rather than waiting for it, as the original always waits.</param>
    public sealed record ActorRunTo([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: KeepZero] int Mark, bool Continues = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>
    /// The actor plays the request's animation, and a cut-scene waits until it ends unless it <see cref="Continues"/> (42). In a
    /// conversation the speaker of the line plays it as the line shows, in place of the talk, and nothing waits: the port's fix. In an errand they
    /// see it through before the next thing, or where it <see cref="Continues"/> keep it up while they do the rest, until they go on.
    /// </summary>
    /// <param name="Entity">The actor that plays it.</param>
    /// <param name="Request">The request (<c>aidyn:request/n</c>) whose animation it plays.</param>
    /// <param name="Continues">A cut-scene goes on at once rather than waiting until it ends, as the original always waits. In an errand they go on doing it, over and over, until they leave.</param>
    public sealed record ActorAnimate([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: RefersTo(RecordTypes.Request)] RecordId Request, bool Continues = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Errand;
    }

    /// <summary>Plays a sound for five seconds (43): 1.0's operand is an entry of its script sound table (<c>dialoug_SFX</c>), which the importer names.</summary>
    /// <param name="Sound">What it plays (<c>aidyn:sequence/…</c>).</param>
    public sealed record SoundPlay([property: RefersTo(RecordTypes.Sequence)] RecordId Sound) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Errand;
    }

    /// <summary>Ends the script and opens the keeper's shop (44). Talking to a wanderer, the wanderer keeps it.</summary>
    /// <param name="Keeper">The keeper when no wanderer is talking (a script object's script); a talking wanderer is the keeper, as 1.0's <c>Conversation.Keeper</c> (<c>0x80050A34</c>) takes the speaker in force.</param>
    public sealed record ShopOpen([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Keeper) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>Ends the script and starts a battle with the enemies <see cref="BattleAddEnemy"/> added (45).</summary>
    public sealed record BattleStart : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>Ends the script and opens the trainer's training (46). Talking to a wanderer, the wanderer trains.</summary>
    /// <param name="Trainer">The trainer when no wanderer is talking (a script object's script); a talking wanderer is the trainer, as in 1.0.</param>
    public sealed record TrainingOpen([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Trainer) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>The entity joins the party, if there's room (47).</summary>
    /// <param name="Entity">Who joins.</param>
    public sealed record PartyAddMember([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>A living member leaves the party without dying (48).</summary>
    /// <param name="Entity">Who leaves.</param>
    public sealed record PartyRemoveMember([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>
    /// Shows a random line of another script, under this node's speaker, and waits for the player (50). The roll sticks to the
    /// map object that started the script, so talking again shows the same line.
    /// </summary>
    /// <param name="Script">The script whose lines it picks from.</param>
    /// <param name="FirstLineWeight">
    /// How many chances the other script's first node has, against one each for the rest: 2 where 1.0 counted the empty node a
    /// script ended with, which shows the first node's text. Left out for 1.
    /// </param>
    public sealed record ScriptRandomLine([property: RefersTo(RecordTypes.Script)] RecordId Script, int? FirstLineWeight = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>
    /// Runs other scripts on the same stage, one after another, and then this one carries on (docs/systems/scripts.md#calling-a-script). They say how it went by setting
    /// flags. If it's about someone's place in the party and no one has that place, it does nothing.
    /// </summary>
    /// <param name="Scripts">
    /// The scripts, in order. Each plays from its start to its end. Each is of the same mode as this one, or a conversation in a cut-scene. Another mod can add its own to the
    /// list with <c>$append</c>. If the list is empty, this script just carries on.
    /// </param>
    /// <param name="About">Whom they're about, who is <c>hbht:who/subject</c> in them; without, whoever this script is about.</param>
    /// <param name="Marks">What their marks count from, on top of what this script's do: with 20, their mark 1 is this script's 21.</param>
    /// <param name="StopWhen">Checked before each script. Once it's true, the scripts that are left aren't run. Without it, they all are.</param>
    public sealed record ScriptCall(
        [property: RefersTo(RecordTypes.Script)] IReadOnlyList<RecordId> Scripts,
        [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? About = null,
        int Marks = 0,
        [property: OpPlace(OpUse.Condition)] ScriptOp? StopWhen = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>The actor holds the item's model (51).</summary>
    /// <param name="Entity">The actor that holds it.</param>
    /// <param name="Item">The item whose model it holds.</param>
    /// <param name="Scale">How many times its own size it is this time, where it isn't that: 0.6 for a bucket that would drag along the ground. It shrinks or grows about where it's held.</param>
    public sealed record ActorHold([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity, [property: RefersTo(RecordTypes.Item)] RecordId Item, float? Scale = null) : ScriptOp
    {
        internal const string NoSize = "What's held is more than 0 times its own size.";

        protected override OpUse Places() => OpUse.Effect | OpUse.Errand;
    }

    /// <summary>The actor holds nothing (52).</summary>
    /// <param name="Entity">The actor that puts it away.</param>
    public sealed record ActorPutAway([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId Entity) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Errand;
    }

    /// <summary>Heals the party and ends the script, and hours pass (54).</summary>
    /// <param name="Heal">The share of maximum hit points and of every battery's capacity it restores: 1, all.</param>
    /// <param name="Hours">
    /// How long it takes, for the members' effects at once and on the clock as the script ends: 8. A script marked
    /// <see cref="ScriptRecord.Rests"/> adds its camp's.
    /// </param>
    public sealed record PartyCampHeal(float Heal, int Hours) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>Gives a member experience (56, the speaker); in a trigger, with no member, each member (as <c>!cheater</c> does).</summary>
    /// <param name="Member">Who gets it, or null for the speaker, or in a trigger each member.</param>
    /// <param name="Amount">How much experience.</param>
    public sealed record PartyAddExperience([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? Member, int Amount) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>Waits this many ticks (57).</summary>
    /// <param name="Ticks">How long it waits.</param>
    public sealed record ScriptWait(int Ticks) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Errand;
    }

    /// <summary>Waits for a side track to be done, or one that loops to come to the end of its round, or for a signal. One of the two.</summary>
    /// <param name="Track">The track it waits for. One that isn't running isn't waited for.</param>
    /// <param name="Signal">The signal it waits for (<see cref="TrackSignal"/>). One that's been given isn't waited for.</param>
    public sealed record TrackWait(string? Track = null, string? Signal = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    /// <summary>Waits for the camera to finish moving (58).</summary>
    public sealed record CameraWait : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect;
    }

    // ---- A character's sheet ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Raises something on a character's sheet for good, as training does but for no experience or gold: a stat, a skill, a spell or
    /// protection. In a script and on an event outside a battle it's a party member's. Inside a battle it runs where nothing has been worked
    /// out from the sheet yet, or nothing more will be: on <c>combatant.joining</c>, the joining enemy's, before its combatant is made,
    /// and on <c>battle.ending</c>, a member's, the battle played out. Elsewhere in one it would change a fighting member's hit points, turns
    /// and field under the battle, and could stand one who has fallen up. Nothing for someone not in the party. Exactly one of
    /// <see cref="By"/> and <see cref="To"/>.
    /// </summary>
    public abstract record CharacterRaise : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? InBattleEvents() => [BattleEvents.Joining, BattleEvents.Ending];

        /// <summary>Whose sheet: a party member, or on <c>combatant.joining</c> the enemy joining. With none, the party's leader, or the enemy joining.</summary>
        [RefersTo(RecordTypes.Entity, RecordTypes.Who)]
        public RecordId? Entity { get; init; }

        /// <summary>How much it's raised by, 1 to 255, up to its cap.</summary>
        public int? By { get; init; }

        /// <summary>What it's raised to, 1 to 255, up to its cap: nothing if it's there already.</summary>
        public int? To { get; init; }
    }

    /// <summary>
    /// Raises a stat's base, and its current and modified values with it, up to its base cap (as 1.0 makes the Shadow quick while the party
    /// carries the Horn of Kynon, <c>Combatant.Init</c>, <c>0x8005EAE0</c>, and raises Alaron's as they merge, <c>Combat.MergeShadow</c>,
    /// <c>0x800675C0</c>; <c>Stats.AddTrained</c>). Raising Endurance, Stamina or the Level raises hit points with it. A member's Level follows their
    /// experience (<see cref="PartyAddExperience"/>), so only a joining enemy's can be raised.
    /// </summary>
    /// <param name="Stat">The stat (<c>aidyn:stat/n</c>).</param>
    public sealed record CharacterRaiseStat([property: RefersTo(RecordTypes.Stat)] RecordId Stat) : CharacterRaise;

    /// <summary>
    /// Raises the base level of a skill, a weapon skill or the shield skill, and its modified level with it, up to its base cap
    /// (<c>Skills.AddSkillBase</c>). One the character can never learn stays so.
    /// </summary>
    /// <param name="Skill">The skill (<c>aidyn:skill/n</c>, <c>aidyn:weaponskill/n</c>).</param>
    public sealed record CharacterRaiseSkill([property: RefersTo(RecordTypes.Skill, RecordTypes.WeaponSkill)] RecordId Skill) : CharacterRaise;

    /// <summary>
    /// Raises a spell the character knows, up to a spell's highest level, or teaches one they don't at that level, as though they knew it at 0,
    /// whatever their school and Wizard skill.
    /// </summary>
    /// <param name="Spell">The spell.</param>
    public sealed record CharacterRaiseSpell([property: RefersTo(RecordTypes.Spell)] RecordId Spell) : CharacterRaise;

    /// <summary>Raises protection, the one number the sheet keeps of the character's own and what's worn, up to 255.</summary>
    public sealed record CharacterRaiseProtection : CharacterRaise;

    // ---- The world's ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The map objects of the chunks loaded round the player are gated again by the flags, once trek next has nothing up: as the
    /// conversation that runs it ends, or on trek's next tick for a trigger's (docs/systems/map-objects.md#gating-again). One whose gates
    /// have come to hold appears, as its chunk loading would make it, and one whose no longer do goes; the rest are left as they are.
    /// Without it, an object's gates are tested only as its chunk loads. A battle or a cut-scene needs none: trek's world is loaded again after it.
    /// </summary>
    public sealed record WorldRegate : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger | OpUse.InBattle | OpUse.Errand;
    }

    /// <summary>
    /// The chunk the player's in and where in it they stand are shown at the bottom of the screen, or no longer (<c>!version</c>, docs/hardcoded-content.md#cheats). It's
    /// forgotten as the game is left or another is loaded.
    /// </summary>
    /// <param name="On">Whether it's shown.</param>
    /// <param name="Toggle">It's shown if it wasn't and not if it was, whatever <paramref name="On"/> says.</param>
    public sealed record WorldShowPlace(bool On = true, bool Toggle = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    // ---- How big people are --------------------------------------------------------------------------------------------------

    /// <summary>
    /// Someone, or everyone, is another size from now on, wherever they are, until it's said again (docs/systems/characters.md#sizes). Each size is how many times what their
    /// own record has, so 1 puts it back. One that's left out stays as it is. A save keeps it.
    /// </summary>
    /// <param name="Entity">Who, or null for everyone. Someone's own goes over everyone's: the two are multiplied.</param>
    /// <param name="Scale">All of them. They also move that many times as far with each step.</param>
    /// <param name="Head">Their head.</param>
    /// <param name="Held">Whatever they hold.</param>
    /// <param name="Toggle">Where they're already these sizes, they go back to their own.</param>
    public sealed record BodySize([property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? Entity = null, float? Scale = null, float? Head = null, float? Held = null, bool Toggle = false) : ScriptOp
    {
        /// <summary>What's wrong with one, or null.</summary>
        public string? Problem => Scale is null && Head is null && Held is null ? "It changes no size: give it a scale, a head or a held."
            : new[] { Scale, Head, Held }.Any(s => s is { } size && !(size > 0 && float.IsFinite(size))) ? "A size is more than 0 times their own." : null;

        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>The player jumps with A where it has nothing to use, or no longer does (<c>!flea</c>, docs/systems/movement.md#jumping). A save keeps it.</summary>
    /// <param name="On">Whether they jump.</param>
    /// <param name="Toggle">They jump if they didn't and don't if they did, whatever <paramref name="On"/> says.</param>
    public sealed record PlayerJump(bool On = true, bool Toggle = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    // ---- A trigger's alone ---------------------------------------------------------------------------------------------------

    /// <summary>The cinematic plays, over everything; trek comes back after it, unless its own end leads elsewhere. Takes over.</summary>
    /// <param name="Cinematic">The cinematic that plays.</param>
    public sealed record CinematicPlay([property: RefersTo(RecordTypes.Cinematic)] RecordId Cinematic) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    /// <summary>
    /// The script a script object starts (<paramref name="ScriptObject"/>, an <c>aidyn:mapobject/…</c>) plays as walking into it would,
    /// a cut-scene on the object's stage from its marks, but at once, with no trek before it. Takes over.
    /// </summary>
    /// <param name="ScriptObject">The script object whose script plays.</param>
    public sealed record StartScript([property: RefersTo(RecordTypes.MapObject)] RecordId ScriptObject) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    /// <summary>The credits roll; the ending's end with "The End", and end the game. Takes over.</summary>
    /// <param name="Final">They're the ending's.</param>
    public sealed record CreditsRoll(bool Final = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    /// <summary>The game is over: the original goes back to the title. Takes over.</summary>
    public sealed record GameOver : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    /// <summary>The party member who is <paramref name="Member"/> knows his True Name (as Roog's cinematic gives Alaron his).</summary>
    /// <param name="Member">Who learns it.</param>
    public sealed record PartyLearnTrueName([property: RefersTo(RecordTypes.Entity)] RecordId Member) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
    }

    /// <summary>
    /// Shows <paramref name="Text"/> where the event was fired: over a menu, as its help on the parchment, which A, B or Start
    /// closes; in trek, in the message box. An event fired where nothing can be shown passes over it, and says so.
    /// </summary>
    /// <param name="Text">What it shows.</param>
    public sealed record MessageShow(string Text) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
    }

    /// <summary>The party member who is <paramref name="Member"/> is healed in full, if he's in the party (as the Goblin Ambush's end heals Alaron).</summary>
    /// <param name="Member">Who's healed.</param>
    public sealed record PartyHeal([property: RefersTo(RecordTypes.Entity)] RecordId Member) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    /// <summary>
    /// The stat's current value goes back to its base: <see cref="Member"/>'s, or with none the party's leader's (as the Goblin
    /// Ambush's end gives back the Strength its second blow took).
    /// </summary>
    /// <param name="Stat">The stat (<c>aidyn:stat/n</c>).</param>
    public sealed record PartyRestoreStat([property: RefersTo(RecordTypes.Stat)] RecordId Stat) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;

        /// <summary>Whose stat it restores, or null for the party's leader.</summary>
        [RefersTo(RecordTypes.Entity)]
        public RecordId? Member { get; init; }
    }

    /// <summary>
    /// Trek comes back at <paramref name="Place"/>, a chunk, at <paramref name="Position"/> in it and facing <paramref name="Heading"/>
    /// across the ground, rather than where it would. Only on an event after which trek comes back: <c>battle.ended</c>,
    /// <c>script.ended</c> and <c>cinematic.ended</c>.
    /// </summary>
    /// <param name="Place">The chunk.</param>
    /// <param name="Position">Where in the chunk.</param>
    /// <param name="Heading">Which way it faces across the ground.</param>
    public sealed record TrekReturnTo([property: RefersTo(RecordTypes.Chunk)] RecordId Place, System.Numerics.Vector3 Position, System.Numerics.Vector2 Heading) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger;
    }

    // ---- A battle's --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A party member fighting in the battle is healed: in full, or by <see cref="Amount"/> hit points (as 1.0 heals the party's first
    /// member as the Goblin Ambush begins, <c>Combat.Init</c>, <c>0x80022D1C</c>). What the battle shows follows at once. One who has
    /// fallen, or isn't fighting, isn't: a heal never stands a body up. Only on an event inside a battle.
    /// </summary>
    /// <param name="Member">Who's healed; with none, the party's leader.</param>
    /// <param name="Amount">The hit points; with none, in full.</param>
    public sealed record BattleHeal([property: RefersTo(RecordTypes.Entity)] RecordId? Member = null, int? Amount = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => BattleEvents.All;
    }

    /// <summary>
    /// The battle's log box shows <paramref name="Text"/> for the rest of the battle, under <paramref name="Speaker"/>'s portrait, and no
    /// line after it replaces it (as 1.0 holds Alaron's words over the party's fall in the Goblin Ambush, <c>TurnOrder.Defeat</c>,
    /// <c>0x8006A780</c>). Once one is held, a second does nothing. Only on an event inside a battle.
    /// </summary>
    /// <param name="Text">What it shows.</param>
    /// <param name="Speaker">Whose portrait it shows under; with none, the portrait the box has.</param>
    public sealed record BattleLockLine(string Text, [property: RefersTo(RecordTypes.Entity)] RecordId? Speaker = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => BattleEvents.All;
    }

    /// <summary>
    /// On <c>battle.won</c>, which is fired before the battle writes its victory line: <paramref name="Text"/> is written in its place, or
    /// with none, nothing (as 1.0's Goblin Ambush is won quietly, <c>TurnOrder.Victory</c>, <c>0x8006A804</c>).
    /// </summary>
    /// <param name="Text">The line written in the victory line's place; with none, no line.</param>
    public sealed record BattleVictoryLine(string? Text = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.Won];
    }

    /// <summary>
    /// On <c>battle.lost</c>: the loss isn't the game's end (as 1.0 spares the party in the Goblin Ambush, <c>Combat.NonLethal</c>,
    /// <c>0x800DA0DC</c>). Once faded out, the encounter flag is set, the npc or encounter fought is remembered whatever its gate, the
    /// clock goes on to <see cref="Wakes"/> if it says, and trek comes back where the battle began, unless a trigger on <c>battle.ended</c>
    /// says where (<c>Combat.StateDefeat</c>, <c>0x80022590</c>); the outcome is <see cref="BattleOutcome.Spared"/>. With none, a loss heals
    /// the leader and plays the game over.
    /// </summary>
    /// <param name="Wakes">
    /// The hour of the next day the clock goes on to as the battle leaves, whatever the hour it is (<c>World.SetDate</c>, <c>0x8007B914</c>,
    /// the Goblin Ambush's 6): the weather may change, no effect ages and time played doesn't move on. With none, the clock stays.
    /// </param>
    public sealed record BattleSpare(int? Wakes = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.Lost];
    }

    /// <summary>
    /// On <c>battle.lost</c>: the field goes on being drawn for <paramref name="Frames"/> frames of 30 a second before the screen fades out
    /// (<c>Combat.StateDefeatWait</c>, <c>0x80022998</c>, 120 in the Goblin Ambush). With none, the fade begins at once. The last asked
    /// for holds.
    /// </summary>
    /// <param name="Frames">The frames, 0 or more.</param>
    public sealed record BattleHold([property: KeepZero] int Frames) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.Lost];
    }

    /// <summary>
    /// On <c>blow.landing</c>: the blow takes <paramref name="Amount"/> hit points instead, and shows that number as it lands, and the line it
    /// queues says so ("%s loses 1 hit point", "%s loses %d hit points"), in place of the attack's or the cast's own (as 1.0's Goblin Ambush
    /// lets each blow on Alaron take 1, <c>Combatant.ShadowFightTrick</c>, <c>0x80065DCC</c>). A blow that now takes all the struck's hit
    /// points kills it, and one that no longer does doesn't. The last asked for holds.
    /// </summary>
    /// <param name="Amount">The hit points, 1 to 255 (the damage waits on the target in a byte as the blow plays, 1.0's <c>+0x29</c>).</param>
    public sealed record BattleDamage(int Amount) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.BlowLanding];
    }

    /// <summary>
    /// On <c>blow.landing</c>: the struck combatant keels over, alive. Its Strength goes to 0, so it can't act (as 1.0's Goblin Ambush does
    /// Alaron at his second hit, <c>Combatant.ShadowFightTrick</c>, <c>0x80065DCC</c>), and as the blow lands it falls as the dead do
    /// (<c>Combat.ApplyHit</c>, <c>0x80021930</c>), but it hasn't died: no died flag, no <c>combatant.died</c>. A side with none left able
    /// to act has lost, or been beaten, at the next turn's change. Its Strength stays 0 after the battle unless a trigger gives it back
    /// (<see cref="PartyRestoreStat"/> on <c>battle.ended</c>). A blow that kills it anyway kills it.
    /// </summary>
    public sealed record BattleKeelOver : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.BlowLanding];
    }

    /// <summary>
    /// On <c>round.ending</c>: <paramref name="Entity"/>'s aura hurts (its <see cref="EntityCombat.Aura"/>; as 1.0's Shadow's does at each
    /// round's end, <c>Combat.ShadowAura</c>, <c>0x80023AD0</c>). Once the round's triggers have gone off, each other combatant in slot
    /// order that its aura harms, not gone or dead, strictly within its radius of it, takes the radius less the distance, squared if
    /// <paramref name="Squared"/>, truncated, shown over its head. A hurt that would take all of someone's hit points first fires
    /// <c>aura.overwhelming</c> about the entity: if a trigger there ends the battle (<see cref="BattleInterrupt"/>),
    /// it isn't dealt and no one after is hurt; otherwise it's dealt, and the aura goes on. Nothing without its entity standing in the battle.
    /// </summary>
    /// <param name="Entity">Whose aura: an entity with an <see cref="EntityCombat.Aura"/>.</param>
    /// <param name="Squared">Whether the hurt is squared (the Shadow's without the Horn of Kynon).</param>
    public sealed record BattleAura([property: RefersTo(RecordTypes.Entity)] RecordId Entity, bool Squared = false) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.RoundEnding];
    }

    /// <summary>
    /// The battle ends, neither won, lost nor fled: no rewards, no flag set and the npc or encounter not remembered, the outcome
    /// <see cref="BattleOutcome.Interrupted"/>. With <see cref="Frames"/>, every body goes back to its idle and the field is held so long,
    /// <see cref="Text"/> shown, then fades out (as 1.0's Shadow dissipates without the Horn of Kynon, <c>Combat.ShadowDissipates</c>,
    /// <c>0x800239B4</c>, state 29); with none the battle leaves at the next tick (as it merges with Alaron with the Horn, state 17).
    /// Either way <c>battle.ending</c> is fired as it leaves, and <c>battle.ended</c> once it has, whose trigger may take over; else trek comes
    /// back where the battle began. The first ending asked for holds. Only on the events where the battle can stop: <c>round.ending</c>,
    /// <c>combatant.touching</c> and <c>aura.overwhelming</c>.
    /// </summary>
    public sealed record BattleInterrupt : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.RoundEnding, BattleEvents.Touching, BattleEvents.AuraOverwhelming];

        /// <summary>The line shown while the field's held. With none, the log box is left as it is.</summary>
        public string? Text { get; init; }

        /// <summary>
        /// The frames, of 30 a second, the field is held before it fades, 0 or more: 1.0's 60 for the Shadow's dissipating. With none it
        /// neither holds nor fades.
        /// </summary>
        public int? Frames { get; init; }

        /// <summary>
        /// Whose ending it is, if it's someone's: without them standing in the battle it doesn't end, and the hold is counted from the rounds'
        /// ends their aura has hurt at (<see cref="BattleAura"/>; 1.0 counts both in one place, <c>+0x52C8</c>), one frame less for each.
        /// </summary>
        [RefersTo(RecordTypes.Entity)]
        public RecordId? Entity { get; init; }
    }

    /// <summary>
    /// On <c>combatant.joining</c>: the joining enemy's AI walks at <paramref name="Target"/>'s combatant whatever its style chose, while
    /// one stands in the battle (as 1.0's Shadow walks at Alaron while the party carries the Horn of Kynon, <c>EnemyAI.RunStyle</c>,
    /// <c>0x80059628</c>).
    /// </summary>
    /// <param name="Target">Whose combatant it walks at, on either side.</param>
    public sealed record BattleSeek([property: RefersTo(RecordTypes.Entity)] RecordId Target) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Trigger | OpUse.InBattle;
        protected override IReadOnlyList<string>? Events() => [BattleEvents.Joining];
    }

    // ---- Lua ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Calls a function in a plugin's Lua (ADR 0008's layer 4, docs/systems/lua.md), wherever the op runs: as a trigger's effect, which is
    /// how a handler hangs on an event, in a trigger's <c>if</c>, and in a script node's setup, condition or effect. Its file runs afresh in
    /// an environment of its own, then the handler, given what the op runs on (the event, its subject, the round), which runs to completion
    /// within its budget. What it does (a flag set, gold given, a message) are the ops a trigger runs, taken where the op is when the
    /// handler returns, and only those this op's place allows; a handler that fails or overruns does nothing.
    /// As a condition, what it returns is the value: true 1, false or nil 0, or a whole number.
    /// </summary>
    /// <param name="File">The file: its plugin's ID, a colon and its path in the plugin's <c>lua/</c> folder, as <c>mymod:quest.lua</c>.</param>
    /// <param name="Handler">
    /// The function it calls: one the file defines as a global, or a field of the table the file returns, given one argument, a table of
    /// what the op runs on.
    /// </param>
    public sealed record Lua(string File, string Handler) : Check
    {
        protected override OpUse Places() => OpUse.Setup | OpUse.Condition | OpUse.Effect | OpUse.Trigger | OpUse.InBattle;

        /// <summary>
        /// The records the handler reads and doesn't change: flags, items, and the entities whose sheets it reads or that it names, such as a line's speaker. Reading
        /// one not listed here or in <see cref="Writes"/> stops the handler, blamed on its plugin, so the quest atlas sees all it reads.
        /// </summary>
        [RefersTo(RecordTypes.Flag, RecordTypes.Item, RecordTypes.Entity, RecordTypes.Who)]
        public IReadOnlyList<RecordId>? Reads { get; init; }

        /// <summary>
        /// The records the handler changes, and may read: the flags it sets or clears, the items it gives or takes and the characters it
        /// heals or raises. Changing one not listed here stops the handler, blamed on its plugin.
        /// </summary>
        [RefersTo(RecordTypes.Flag, RecordTypes.Item, RecordTypes.Entity, RecordTypes.Who)]
        public IReadOnlyList<RecordId>? Writes { get; init; }

        /// <summary>
        /// Strings the handler is given as its argument's <c>args</c>, by name: what a trigger tells a handler that serves several, such as
        /// the record it's about or a line to say.
        /// </summary>
        public IReadOnlyDictionary<string, string>? Args { get; init; }
    }
}
