using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a battle's menus know (docs/systems/menu-models.md#battle). What the player isn't told is called <c>hidden</c>.</content>
public static partial class MenuModels
{
    /// <summary>The battle screen's, with <see cref="Line"/>, <see cref="Speaking"/>, the speaker's, and the <see cref="Party"/>'s members' names.</summary>
    public const string Aiming = "aiming", Targets = "targets", TargetName = "target.name", TargetPortrait = "target.portrait", TargetHealth = "target.health", NextName = "hidden.next.name",
        NextPortrait = "hidden.next.portrait", Enemies = "enemies", FighterKey = "key", FighterReserve = "reserve", FighterGuest = "guest", FighterHostile = "hostile", FighterFighting = "fighting", FighterTurn = "turn",
        FighterDown = "down", FighterDownFor = "down.for", FighterFled = "fled", FighterFleeing = "fleeing", FighterMark = "mark", FighterEffects = "effects", HiddenHealthNow = "hidden.health.now",
        HiddenHealthMost = "hidden.health.most", HiddenEffects = "hidden.effects", HealthKnown = "health.known", Radar = "radar", RadarAiming = "radar.aiming", Bodies = "bodies", BodyKey = "key", BodySide = "side",
        BodyAimedAt = "aimed", BodyBearing = "bearing", BodyDistance = "distance";

    /// <summary>A held menu's.</summary>
    public const string HeldItems = "items", HeldRows = "rows", HeldText = "text", HeldPicture = "picture", HeldKind = "kind", HeldNumber = "number";

    /// <summary>What a row of a held menu can be, by name.</summary>
    public static IReadOnlyList<string> HeldKinds { get; } = ["Skill", "Spell", "Potion", "ItemSpell"];

    private static MenuModel OfBattle => new(MenuKind.Battle, "the battle screen",
    [
        new(Line, MenuValueKind.Text, "The last line of the battle's log."),
        new(Speaking, MenuValueKind.Flag, "Whether there's anyone beside the line, which there isn't before the first turn."),
        new(SpeakerName, MenuValueKind.Text, "The name of whoever is beside the line: whose turn it is, or whom the line is about."),
        new(SpeakerPortrait, MenuValueKind.Image, "Their portrait, or none for someone without one."),
        new(Aiming, MenuValueKind.Choice, "What the player is aiming: Nothing; Attack, a skill or a potion too; Throw, which a bow is as well; Spell; or Area, a spell's.", Names: Enum.GetNames<BattleAiming>()),
        new(Targets, MenuValueKind.Number, "How many are aimed at."),
        new(TargetName, MenuValueKind.Text, "The name of the first of them, or nothing."),
        new(TargetPortrait, MenuValueKind.Image, "Their portrait, or none."),
        new(TargetHealth, MenuValueKind.Measure, "How much of their health they have, from 0 to 1."),
        new(NextName, MenuValueKind.Text, "Whose turn is next in this round, or nothing at its end, as the next round's order isn't drawn yet. The game doesn't tell the player."),
        new(NextPortrait, MenuValueKind.Image, "Their portrait, or none. The game doesn't tell the player."),
        new(Radar, MenuValueKind.Flag, "Whether there's anyone on the radar."),
        new(RadarAiming, MenuValueKind.Flag, "Whether a spell, its area or a throw is being aimed, when the game dims everyone it wouldn't take."),
    ],
    [
        new(Party, "The party's places, and under them one for each who fights beside the party and isn't in it.", HasCursor: false,
        [
            .. OfFighters,
            new(MemberHealthNow, MenuValueKind.Number, "Their hit points, or 0 once they're out of the fight."),
            new(MemberHealthMost, MenuValueKind.Number, "The most hit points they can have."),
            new(FighterEffects, MenuValueKind.Text, "The spells and potions working on them, by name, with commas between."),
        ], Key: FighterKey) { IsDrawnByKey = true },
        new(Enemies, "The enemies' places: four for those on the field, and then the reserves'.", HasCursor: false,
        [
            .. OfFighters,
            new(HealthKnown, MenuValueKind.Flag, "Whether Sense Aura has told the player their hit points in this battle."),
            new(HiddenHealthNow, MenuValueKind.Number, "Their hit points, or 0 once they're out of the fight. The game doesn't tell the player, but for how much of it is left."),
            new(HiddenHealthMost, MenuValueKind.Number, "The most hit points they can have. The game doesn't tell the player, but by Sense Aura."),
            new(HiddenEffects, MenuValueKind.Text, "The spells and potions working on them, by name, with commas between. The game doesn't tell the player."),
        ], Key: FighterKey) { IsDrawnByKey = true },
        new(Bodies, "Everyone on the radar.", HasCursor: false,
        [
            new(BodyKey, MenuValueKind.Number, "Which body it is, the same for as long as it's there."),
            new(BodySide, MenuValueKind.Choice, "Whose it is: Middle, whoever the radar is about; Party; or Others.", Names: Enum.GetNames<BattleBody>()),
            new(BodyAimedAt, MenuValueKind.Choice, "What a spell or a throw that's aimed makes of them: Unaimed, with none; Passed, for one it wouldn't take; or Taken.", Names: Enum.GetNames<BattleAimedAt>()),
            new(BodyBearing, MenuValueKind.Measure, "Which way they are from the middle, in degrees clockwise from the way the camera looks, from -180 to 180.", IsMoving: true),
            new(BodyDistance, MenuValueKind.Measure, "How far they are from the middle. A step is about 1, and the original's radar goes to 40.", IsMoving: true),
        ], Key: BodyKey),
    ]);

    /// <summary>What there is of anyone in a battle, whichever side they're on.</summary>
    private static MenuValueInfo[] OfFighters =>
    [
        new(FighterKey, MenuValueKind.Number, "Which portrait it is, the same all through the battle, wherever it goes."),
        new(MemberThere, MenuValueKind.Flag, "Whether there's someone in the place. If not, the rest is empty or 0."),
        new(MemberName, MenuValueKind.Text, "Their name."),
        new(MemberPortrait, MenuValueKind.Image, "Their portrait, or none for someone without one."),
        new(MemberNumber, MenuValueKind.Number, "Which place it is, from 1."),
        new(FighterReserve, MenuValueKind.Flag, "Whether it's one of the reserves' places. An enemy who has fallen goes to one as a reserve takes theirs."),
        new(FighterGuest, MenuValueKind.Flag, "Whether it's a place for someone who's in neither the party nor the enemies, as whoever is summoned is."),
        new(FighterHostile, MenuValueKind.Flag, "Whether they fight against the party, which someone summoned by an enemy does."),
        new(FighterFighting, MenuValueKind.Flag, "Whether they're in the fight: not waiting to come in, dead or fled."),
        new(FighterTurn, MenuValueKind.Flag, "Whether it's their turn."),
        new(MemberHealth, MenuValueKind.Measure, "How much of their health they have, from 0 to 1."),
        new(FighterDown, MenuValueKind.Flag, "Whether they're dead or have fled."),
        new(FighterDownFor, MenuValueKind.Measure, "How many ticks ago that was, or 0. There are 60 in a second.", IsMoving: true),
        new(FighterFled, MenuValueKind.Flag, "Whether they have fled."),
        new(FighterFleeing, MenuValueKind.Flag, "Whether they're on their way out."),
        new(FighterMark, MenuValueKind.Choice, "What marks them: Nothing; Fleeing, for one who has fled too; CanAttack and CanCast, whom an attack or a spell that's aimed could be at; Attacked and Cast, whom it's at. It's the last of these that's so.",
            Names: Enum.GetNames<BattleMark>()),
    ];

    private static MenuModel OfBattleMenu => new(MenuKind.BattleMenu, "a battle's held menu",
    [
        new(HeldItems, MenuValueKind.Flag, "Whether it's the one with potions and items' spells, and not the one with skills and spells."),
    ],
    [
        new(HeldRows, "What there is to choose from. With nothing, a popup says so and this menu isn't there.", HasCursor: true,
        [
            new(HeldText, MenuValueKind.Text, "Its name."),
            new(HeldPicture, MenuValueKind.Image, "Its picture, or none."),
            new(HeldKind, MenuValueKind.Choice, "What it is: Skill, Spell, Potion or ItemSpell, one that an item casts.", Names: HeldKinds),
            new(HeldNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
    ], Commands: [new(Accept, "Chooses the row that the cursor is on, as letting the button go does.")]);
}
