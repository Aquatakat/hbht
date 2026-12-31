using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <content>A battle's screen and its held menus.</content>
public static partial class MenuSituations
{
    private static readonly MenuSituation[] Battle =
    [
        new("turn", "A turn of the player's", p => Fight(p)),
        new("enemys-turn", "An enemy's turn", p => Fight(p, turn: 5, line: "Moss Hag attacks Maren!")),
        new("aim-attack", "Aiming an attack", p => Fight(p, aiming: BattleAiming.Attack, line: "Attack whom?")),
        new("aim-spell", "Aiming a spell at a side", p => Fight(p, aiming: BattleAiming.Spell, line: "Cast it at whom?")),
        new("one-fleeing", "One fleeing, and one who has fled", p => Fight(p, fled: 1, line: "Moss Hag flees!")),
        new("many-enemies", "Twelve enemies", p => Fight(p, enemies: 12)),
        new("guest", "Someone summoned", p => Fight(p, guests: 1)),
        new("party-down", "Two of the party dead", p => Fight(p, dead: 2)),
        new("no-line", "Before the first line", p => Fight(p, line: " ", isBefore: true)),
        new("opening", "As the battle begins", p => Fight(p, line: " ", isBefore: true, play: new MenuPlay(180, 20))),
    ];

    private static readonly MenuSituation[] BattleMenu =
    [
        new("spells", "Skills and spells", p => Choose(p, 5)),
        new("items", "Potions and items' spells", p => Choose(p, 4, isItems: true)),
        new("one", "Only one", p => Choose(p, 1)),
        new("many", "More than there's room for", p => Choose(p, 18)),
    ];

    /// <param name="turn">Whose turn it is, counted through the party and then the enemies.</param>
    /// <param name="fled">How many of the enemies have fled, after one who's fleeing.</param>
    /// <param name="dead">How many of the party are dead.</param>
    /// <param name="isBefore">Whether no one has had a turn yet.</param>
    private static MenuSample Fight(PluginSet plugins, int enemies = 6, int guests = 0, int turn = 0, BattleAiming aiming = BattleAiming.Nothing, int fled = 0, int dead = 0, string line = "Maren takes her turn.", bool isBefore = false,
        MenuPlay? play = null)
    {
        const int Members = 4;
        var player = plugins.TrySingleton<NewGameRecord>()?.Leader;
        var others = plugins.IdsOf(RecordTypes.Entity).Where(e => e != player && PortraitOf(plugins, e) is not null).DistinctBy(e => PortraitOf(plugins, e)).Take(Members + 6).Cast<RecordId?>().ToList();
        RecordId? Who(int i) => i == 0 ? player ?? others.FirstOrDefault() : others.Count > 0 ? others[i % others.Count] : null;
        string NameOf(RecordId? id) => (id is { } its ? plugins.PeekString(its, "name") : null) ?? "Someone";
        RecordId? FaceOf(RecordId? id) => id is { } its ? PortraitOf(plugins, its) : null;

        List<Dictionary<string, object?>> party = [], all = [];
        for (var i = 0; i < Members + guests; i++)
        {
            var isDown = i > 0 && i <= dead;
            var its = Fighter(i, i + 1, Who(i), isReserve: false, isGuest: i >= Members, isDown, isFled: false, isFleeing: false, turn == i, share: 1 - 0.28f * i, BattleMark.Nothing);
            var most = 60 - 8 * i;
            its[MenuModels.MemberHealthMost] = isDown ? 0 : most;
            its[MenuModels.MemberHealthNow] = (int)MathF.Round((float)its[MenuModels.MemberHealth]! * most);
            its[MenuModels.FighterEffects] = i == 0 ? "Strength, Shield of Starlight" : "";
            party.Add(its);
        }
        var targets = 0;
        for (var i = 0; i < enemies; i++)
        {
            var (isReserve, isDown) = (i >= Combat.Battle.OnField, i >= 1 && i <= fled);
            var isAimedAt = aiming == BattleAiming.Attack ? i == 1 : aiming == BattleAiming.Spell && !isReserve;
            targets += isAimedAt ? 1 : 0;
            var mark = i == 0 && fled > 0 || isDown ? BattleMark.Fleeing
                : isReserve || aiming == BattleAiming.Nothing ? BattleMark.Nothing
                : aiming == BattleAiming.Attack ? isAimedAt ? BattleMark.Attacked : i < 3 ? BattleMark.CanAttack : BattleMark.Nothing
                : BattleMark.Cast;
            var its = Fighter(Members + CombatGui.Spares + i, i + 1, Who(Members + i % 6), isReserve, isGuest: false, isDown, isDown, isFleeing: i == 0 && fled > 0, turn == Members + i, share: 1 - 0.22f * (i % 4), mark);
            var most = 45 + 5 * (i % 3);
            its[MenuModels.FighterHostile] = true;
            its[MenuModels.HealthKnown] = i == 0;
            its[MenuModels.HiddenHealthMost] = isDown || isReserve ? 0 : most;
            its[MenuModels.HiddenHealthNow] = (int)MathF.Round((float)its[MenuModels.MemberHealth]! * most);
            its[MenuModels.HiddenEffects] = i == 1 ? "Weakness" : "";
            all.Add(its);
        }
        var speaker = isBefore ? null : Who(turn);
        var target = targets == 0 ? null : all[aiming == BattleAiming.Attack ? 1 : 0];
        return new MenuSample(MenuKind.Battle, new Dictionary<string, object?>
        {
            [MenuModels.Line] = line,
            [MenuModels.Speaking] = !isBefore,
            [MenuModels.SpeakerName] = isBefore ? "" : NameOf(speaker),
            [MenuModels.SpeakerPortrait] = FaceOf(speaker),
            [MenuModels.Aiming] = aiming.ToString(),
            [MenuModels.Targets] = targets,
            [MenuModels.TargetName] = target?[MenuModels.MemberName] ?? "",
            [MenuModels.TargetPortrait] = target?[MenuModels.MemberPortrait],
            [MenuModels.TargetHealth] = target?[MenuModels.MemberHealth] ?? 0f,
            [MenuModels.NextName] = isBefore ? "" : NameOf(Who(1)),
            [MenuModels.NextPortrait] = isBefore ? null : FaceOf(Who(1)),
            [MenuModels.Radar] = true,
            [MenuModels.RadarAiming] = aiming == BattleAiming.Spell,
        }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Party] = party,
            [MenuModels.Enemies] = all,
            // The camera goes round them, and the last is past the edge.
            [MenuModels.Bodies] = [.. party.Concat(all).Where(f => (bool)f[MenuModels.FighterFighting]!).Select((f, i) => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                [MenuModels.BodyKey] = f[MenuModels.FighterKey],
                [MenuModels.BodySide] = (i == 0 ? BattleBody.Middle : (bool)f[MenuModels.FighterHostile]! ? BattleBody.Others : BattleBody.Party).ToString(),
                [MenuModels.BodyAimedAt] = (aiming != BattleAiming.Spell ? BattleAimedAt.Unaimed : (string)f[MenuModels.FighterMark]! == nameof(BattleMark.Cast) ? BattleAimedAt.Taken : BattleAimedAt.Passed).ToString(),
                [MenuModels.BodyBearing] = (Func<int, float>)(ticks => (i * 47 + ticks * 360f / TurnTicks) % 360 - 180),
                [MenuModels.BodyDistance] = (Func<int, float>)(_ => i * 7f),
            })],
        }, (_, _) => 0, play: play);

        Dictionary<string, object?> Fighter(int key, int number, RecordId? who, bool isReserve, bool isGuest, bool isDown, bool isFled, bool isFleeing, bool isTurn, float share, BattleMark mark) => new()
        {
            [MenuModels.FighterKey] = key,
            [MenuModels.MemberThere] = true,
            [MenuModels.MemberName] = NameOf(who),
            [MenuModels.MemberPortrait] = FaceOf(who),
            [MenuModels.MemberNumber] = number,
            [MenuModels.FighterReserve] = isReserve,
            [MenuModels.FighterGuest] = isGuest,
            [MenuModels.FighterHostile] = false,
            [MenuModels.FighterFighting] = !isDown && !isReserve,
            [MenuModels.FighterTurn] = isTurn && !isDown && !isBefore,
            [MenuModels.MemberHealth] = isDown || isReserve ? 0f : Math.Clamp(share, 0.05f, 1),
            [MenuModels.FighterDown] = isDown,
            [MenuModels.FighterDownFor] = (Func<int, float>)(ticks => isDown ? 60 + ticks : 0),
            [MenuModels.FighterFled] = isFled,
            [MenuModels.FighterFleeing] = isFleeing,
            [MenuModels.FighterMark] = mark.ToString(),
        };
    }

    private static readonly string[] Spells = ["Perform", "Lantern Light", "Bramble Wall", "Quick Feet", "Ward of the North Wind", "Slow", "Stone Skin", "Kindle"], Potions = ["Healing Potion", "Clarity Potion", "Ring of Embers", "Strength Potion", "Horn of the Hills"];

    private static MenuSample Choose(PluginSet plugins, int count, bool isItems = false)
    {
        var school = plugins.All<SchoolRecord>(RecordTypes.School).Select(s => s.Icon).FirstOrDefault(i => i is not null);
        return new MenuSample(MenuKind.BattleMenu, new Dictionary<string, object?> { [MenuModels.HeldItems] = isItems }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.HeldRows] = [.. Enumerable.Range(0, count).Select(i =>
            {
                var (names, isOther) = (isItems ? Potions : Spells, isItems ? i % 5 is 2 or 4 : i == 0);
                return new Dictionary<string, object?>
                {
                    [MenuModels.HeldText] = names[i % names.Length],
                    [MenuModels.HeldPicture] = isItems && !isOther ? CombatMenu.PotionIcon : school,
                    [MenuModels.HeldKind] = isItems ? isOther ? "ItemSpell" : "Potion" : isOther ? "Skill" : "Spell",
                    [MenuModels.HeldNumber] = i + 1,
                };
            })],
        });
    }
}
