using HBHT.Core.Characters;
using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>What a combatant does with A (<c>+0x25</c>).</summary>
public enum CombatAction : byte
{
    /// <summary>Nothing: it has no weapon, and can't attack.</summary>
    None = 0,

    /// <summary>A melee attack, at a target within reach.</summary>
    Melee = 1,

    /// <summary>A ranged attack, at a target 3 or more cells away and in range, with no opponent within reach.</summary>
    Ranged = 2,

    /// <summary>A flask thrown or a potion drunk.</summary>
    Flask = 3,

    /// <summary>A ranged weapon that strikes in melee too: melee within reach, else ranged, out to its range.</summary>
    MeleeOrRanged = 4,
}

/// <summary>
/// A model a combatant's body holds (one of the body's three attachment records, <c>+0x730</c>, 12 bytes each, set by
/// <c>AttachItemToPlayer</c>, <c>0x80014BA0</c>): a scene drawn on a locator of its actor, turned and scaled with it as the actor's
/// animation moves the locator (<c>RenderPlayers</c>, <c>0x80013DCC</c>, through <c>SceneGetLocatorMtx</c>).
/// </summary>
/// <param name="Scene">The scene drawn.</param>
/// <param name="Locator">The locator of the body's actor it's drawn at; none on the actor draws nothing.</param>
/// <param name="Raise">How far it's raised in the world's Y after it's placed: the Troubadour's notes' (<see cref="CombatVisuals.NotesRaise"/>, 1.0's 1).</param>
/// <param name="Place">Where it's held in place of the locator, for a hand the actor's record says or a mod's body whose model marks none (<see cref="SceneHands"/>).</param>
public readonly record struct HeldModel(RecordId Scene, int Locator, float Raise = 0, HandPlace? Place = null, float Scale = 1);

public sealed partial class Combatant
{
    /// <summary>The weapon's, the arrow's or the flask's attachment slot; the shield's or the bow's; and the Troubadour's notes'.</summary>
    public const int HandSlot = 0, ArmSlot = 1, NotesSlot = 2;

    private readonly HeldModel?[] _held = new HeldModel?[3];

    /// <summary>
    /// What its body holds in each attachment slot (<see cref="HandSlot"/>, <see cref="ArmSlot"/>, <see cref="NotesSlot"/>), which
    /// the runtime draws: in battle alone, as trek's bodies hold nothing but what a script shows.
    /// </summary>
    public IReadOnlyList<HeldModel?> Held => _held;

    /// <summary>
    /// Puts in its body's hands what its action holds (<c>Combatant.EquipVisuals</c>, <c>0x80066AEC</c>), the hand and the arm
    /// emptied first and the notes left be, at the combat record's locators (<see cref="CombatVisuals.Locators"/>). The arm holds the
    /// shield (its armor's model, at 1.0's locator 2), unless its entity can never learn the shield skill (<c>Combatant.CannotUseShield</c>,
    /// <c>0x80066C18</c>). With no action the hand holds nothing; a flask or a potion in hand holds the record's flask; a bow holds its
    /// arrow in the hand and the bow itself in the arm in place of the shield, at 1.0's locators 0 and 1, or 1 and 0 for a body whose
    /// <see cref="EntityBody.BowHand"/> is the other; any other weapon holds its own model, none for a bite or a claw. The hand stays
    /// empty for a body whose model has its weapons (<see cref="EntityBody.WeaponsModelled"/>). Whether it aims freely is worked out
    /// again here too (<see cref="UpdateDrawn"/>), as the original's does, whatever changed the action.
    /// </summary>
    internal void EquipVisuals(CombatRecord rules)
    {
        UpdateDrawn();
        _held[HandSlot] = _held[ArmSlot] = null;
        var visuals = Battle.VisualsOf(rules);
        var locators = visuals.Locators;
        var handLocator = locators.Hand;
        var armLocator = locators.Arm;
        var arm = Sheet.Skills.CanLearn(SkillId.Shield) ? Sheet.Equipment.Shield?.Item.Record.Model : null;
        RecordId? hand = null;
        if (Action == CombatAction.Flask)
        {
            hand = visuals.Flask;
        }
        else if (Action != CombatAction.None && Sheet.Equipment.Weapon?.Item is { Weapon: { } weapon } held)
        {
            // Combatant.WeaponIsBowKind (0x80066908): the weapons that fly as the arrow.
            if (weapon.Missile is { Scene: { } arrow })
            {
                hand = arrow;
                arm = held.Record.Model;
                var other = Look.BowHand == BowHand.Other;
                armLocator = other ? locators.Hand : locators.Bow;
                handLocator = other ? locators.Bow : locators.Hand;
            }
            else
            {
                hand = held.Record.Model;
            }
        }
        if (arm is { } a)
            _held[ArmSlot] = new HeldModel(a, armLocator, Place: PlaceOf(armLocator));
        if (hand is { } h && !Look.WeaponsModelled)
            _held[HandSlot] = new HeldModel(h, handLocator, Place: PlaceOf(handLocator));
        HandLocator = handLocator;
    }

    /// <summary>
    /// Whether it aims freely (<c>Combatant.UpdateDrawnFlag</c>, <c>0x80066A2C</c>, whose one caller is <c>EquipVisuals</c>, at
    /// <c>0x80066BBC</c>, whichever way the hand was filled): with a potion's action, a flask (kinds 0 to 3, <c>+0x27</c>); with any
    /// other, a weapon that flies, a bow (<c>WeaponIsBowKind</c>) or one of the missiles' table (<c>0x800E0C14</c>); with no weapon, not.
    /// </summary>
    private void UpdateDrawn() =>
        Drawn = Action == CombatAction.Flask
            ? Potion is { } potion && Items.Potions.IsFlask(potion)
            : Sheet.Equipment.Weapon?.Item.Weapon?.Missile is not null;

    /// <summary>The arrow, flask or thrown weapon leaves the hand as it flies (<c>Combat.StartCastCamera</c>, <c>0x80023434</c>).</summary>
    internal void EmptyHand() => _held[HandSlot] = null;

    /// <summary>The locator the hand's slot holds at (<c>+0x88</c>), which an arrow, flask or thrown weapon leaves from.</summary>
    public int HandLocator { get; private set; }

    /// <summary>The hands it holds things in where those aren't its scene's locators, right and left (<see cref="SceneHands.For"/>): none in the base game.</summary>
    internal (HandPlace? Right, HandPlace? Left) Places { get; init; }

    private HandPlace? PlaceOf(int locator) => locator switch { SceneHands.Right => Places.Right, SceneHands.Left => Places.Left, _ => null };

    /// <summary>Where the hand's slot is held (<see cref="HandLocator"/>), as <see cref="LocatorAt"/>. Null for a body with no such hand.</summary>
    public Matrix4x4? HandAt => PlaceOf(HandLocator) is { } place ? Actor?.At(place) is { } local ? local * BodyTransform : null : LocatorAt(HandLocator);

    /// <summary>
    /// Its actor's animations, which the battle steps its body by and the views pose its scene where they stand, or null for a body the
    /// views draw still (<see cref="Actors.ActorMotion.AsDrawn"/>). The battle makes it as the combatant comes onto the field: the core
    /// owns it, so a battle plays the same with a view or without (Start Early).
    /// </summary>
    public Actors.ActorMotion? Actor { get; internal set; }

    /// <summary>What its body steps by: its <see cref="Actor"/>, or standing still with none.</summary>
    public Actors.IActorMotion Motion => (Actors.IActorMotion?)Actor ?? Actors.IActorMotion.Still;

    /// <summary>
    /// Where its actor's locator <paramref name="locator"/> is in the world (<c>SceneGetLocatorPos</c>, <c>0x8009ECD0</c>), as the views
    /// draw the body: its actor's scene posed where its motion stands, scaled by the body's scale, turned to its heading and stood at its
    /// feet. Null if it has no actor or the actor has no such locator.
    /// </summary>
    public Matrix4x4? LocatorAt(int locator) =>
        Actor?.Locator(locator) is { } local ? local * BodyTransform : null;

    /// <summary>Its body's place in the world as the views draw it: its scale, the turn to its heading, at its feet.</summary>
    public Matrix4x4 BodyTransform =>
        Matrix4x4.CreateScale(Body.Scale)
        * Matrix4x4.CreateRotationY(MathF.Atan2(Body.Heading.X, Body.Heading.Y))
        * Matrix4x4.CreateTranslation(Body.Sphere.Position - new Vector3(0, Body.Sphere.Radius, 0));

    /// <summary>
    /// The notes over the body's head as it performs (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>): the combat record's
    /// (<see cref="CombatVisuals.Notes"/>, 1.0's a billboard of music notes, 1.64 square, standing on its foot, whose texture scrolls),
    /// at its head's locator and raised by its raise (<c>RenderPlayers</c>, slot 2 alone).
    /// </summary>
    internal void HoldNotes(CombatVisuals visuals) =>
        _held[NotesSlot] = new HeldModel(visuals.Notes, visuals.Locators.Head, visuals.NotesRaise);

    /// <summary>The notes taken off as the performance stops (<c>StopPerforming</c>).</summary>
    internal void DropNotes() => _held[NotesSlot] = null;

    /// <summary>What A does (<c>+0x25</c>), which its weapon sets (<see cref="SetDefaultAction"/>).</summary>
    public CombatAction Action { get; internal set; }

    /// <summary>
    /// Whether it aims freely rather than at a target in reach (<c>+0x8A</c>, <c>Combatant.UpdateDrawnFlag</c>, <c>0x80066A2C</c>):
    /// a bow or a thrown weapon that flies (<see cref="CombatRecord.Missiles"/>), or a flask. Its A goes to state 18, and its
    /// attack flies to the target.
    /// </summary>
    public bool Drawn { get; internal set; }

    /// <summary>
    /// The skill action it's aiming at an ally (docs/systems/characters.md#skill-actions), which C-down's skill row sets (<c>Combatant.SetHealingMode</c>): 1.0's flags 8
    /// and 9, Lay On Hands and Heal With Herbs. Null with none.
    /// </summary>
    public SkillActionChoice? SkillAction { get; internal set; }

    /// <summary>Whether it's aiming a skill action at an ally (<see cref="SkillAction"/>), healing in the base game.</summary>
    public bool Healing => SkillAction is not null;

    /// <summary>
    /// The damage an attack on it has done and is yet to show (<c>+0x29</c>, a byte): the action stores it, and the hit takes it
    /// as the attacker's swing ends (<c>Combat.ApplyHit</c>).
    /// </summary>
    public int Damage { get; internal set; }

    /// <summary>The healing done to it and yet to show (<c>+0x2A</c>).</summary>
    public int Healed { get; internal set; }

    /// <summary>
    /// How many blows have hurt it in this battle: each attack or spell's damage that landed on it through <c>blow.landing</c>'s place, whether
    /// or not a trigger listened (<see cref="Battle.Blow"/>), as <c>check.hitsTaken</c> reads. Not an effect's, the Shadow's aura's or a
    /// flask's blast.
    /// </summary>
    public int HitsTaken { get; internal set; }

    /// <summary>
    /// The round ends its aura has hurt at (<c>battle.aura</c>), which its ending's hold is counted from (<c>battle.interrupt</c>; 1.0's Shadow's
    /// <c>+0x52C8</c>, which counts both).
    /// </summary>
    public int AuraRounds { get; internal set; }

    /// <summary>Whether its body touches the one its entity <see cref="EntityCombat.Touches"/>, so <c>combatant.touching</c> isn't fired again till they part.</summary>
    public bool Touching { get; internal set; }

    /// <summary>Whose combatant its AI walks at, whatever its style chose (<c>battle.seek</c> as it joined), or none.</summary>
    public RecordId? Seeks { get; internal set; }

    /// <summary>Whether the blow about to land keeled it over (<c>battle.keelOver</c>), so it falls as it lands, alive.</summary>
    internal bool KeelingOver { get; set; }

    /// <summary>
    /// Whether its body has gone from the field (<c>Combat.FreeBody</c>, <c>0x80021C6C</c>, which empties its place in
    /// <c>Combat.Bodies</c>): dead, once its fall has played, or fled. The combatant stays in its slot until a reserve takes it.
    /// </summary>
    public bool Freed { get; internal set; }

    /// <summary>
    /// Whether its body is still drawn: from coming onto the field (<see cref="CombatantJoined"/>) until a freed body's fade is over
    /// (<see cref="CombatantGone"/>). A spell's visual's emitters attached to its locators run while it is.
    /// </summary>
    public bool OnField { get; internal set; }

    /// <summary>
    /// The target mark's pulse on its body (<c>CombatTargetMarks.Draw</c>, <c>0x80089830</c>), 0–1, while it's selected in the
    /// target set the state shows; null when it isn't. Its light goes toward this grey, once a second (<c>Body.SetTint</c>).
    /// </summary>
    public float? Mark { get; internal set; }

    /// <summary>Ticks it has been marked, for <see cref="Mark"/>'s pulse.</summary>
    internal int MarkTicks { get; set; }

    /// <summary>Its body's tint (<c>+0x75C</c>), which the target mark pulses and a cast glows: its ambient light, and the moon's on it.</summary>
    public BodyTint Tint { get; } = new();

    /// <summary>A cast's glow has turned its body's fog off (its scene's flag <c>0x100</c> cleared, <c>CombatSpellFx.GlowBody</c>).</summary>
    public bool Unfogged { get; internal set; }

    /// <summary>
    /// A web or hold keeps its body's idle pose (body <c>+0x70E</c>, <c>CombatSpellFx.HoldBody</c>): while it's asked for nothing, its
    /// animation doesn't step (<c>Body.IsHeld</c>, <c>0x80012754</c>).
    /// </summary>
    public bool PoseHeld { get; internal set; }

    /// <summary>
    /// The ticks left of a freed body's fade, a dead one's or a fled one's (<c>Body.FadeOut</c>, <c>0x80014AD4</c>, its <c>+0x708</c>,
    /// which <c>Combat.FreeBody</c> starts): it's gone from the battle, but its body stays where it lay or stood, its animation no longer
    /// stepped, pushing and pushed as any body, until this reaches 0.
    /// </summary>
    public int Fading { get; internal set; }

    /// <summary>
    /// The body's own alpha (its <c>+0x70C</c>), which caps its distance's fade and its shadow's: its entity's
    /// (<see cref="EntityBody.Alpha"/>, 255 but for the half-alpha few) until it's freed and through the first half of its fade, then
    /// <c>(u8)(ticks left / 60 × alpha)</c>. The original's fade (<c>ProcessPlayers</c>, <c>0x80012CA4</c>–<c>0x80012D40</c>) is of 255
    /// whatever the body's alpha was, so a half-alpha body jumps to nearly opaque as it starts to fade; the port's fades from its own
    /// (the user's choice).
    /// </summary>
    public byte Alpha => Freed && Fading < Battle.FadeShownTicks ? (byte)(int)((float)Fading / Battle.FadeShownTicks * Look.Alpha) : Look.Alpha;

    /// <summary>
    /// Whether its body has played its fall to the end and holds its last frame (the body's <c>+0x77C</c>): its animation no
    /// longer steps.
    /// </summary>
    internal bool Fallen { get; set; }

    /// <summary>
    /// The one-shot request its body has been asked for, and for how many ticks (<see cref="Battle.AfterBodies"/>): the original asks
    /// for one through a whole frame's ticks and lets it go as the frame ends (<c>Combat.AfterFrame</c>).
    /// </summary>
    internal (int Request, int Ticks) OneShot { get; set; }

    /// <summary>
    /// What A does with its weapon (<c>Combatant.SetDefaultAction</c>, <c>0x800672D4</c>): nothing without one; melee with no range;
    /// with a range, ranged, or melee or ranged for a weapon that may strike in melee too (<paramref name="allowsMelee"/>,
    /// <c>Weapon.AllowsMelee</c>, <c>0x8007B730</c>: the battle's <see cref="Battle.AllowsMelee(WeaponStats)"/>). Its hands, and with
    /// them whether it aims freely, follow (<see cref="EquipVisuals"/>).
    /// </summary>
    internal void SetDefaultAction(CombatRecord rules, Func<WeaponStats, bool> allowsMelee)
    {
        var item = Sheet.Equipment.Weapon;
        if (item?.Item.Weapon is not { } weapon)
        {
            Action = CombatAction.None;
            EquipVisuals(rules);
            return;
        }
        if (weapon.Range == 0)
            Action = CombatAction.Melee;
        else if (allowsMelee(weapon))
            Action = CombatAction.MeleeOrRanged;
        else
            Action = CombatAction.Ranged;
        EquipVisuals(rules);
    }
}
