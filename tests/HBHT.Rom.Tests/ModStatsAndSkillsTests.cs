using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's own stat, skill and weapon skill over the base plugin (docs/systems/characters.md#a-mods-own-stats-and-skills): Charisma, which every sheet
/// starts at 10; Herbalism, which everyone can learn, with a script check that weighs Charisma and the Healer's Lay On Hands as its own; and the
/// Whip, a weapon skill with a whip that needs it and 12 Charisma. Each is checked, offered, trained, shown and saved, and loads back.
/// </summary>
public sealed class ModStatsAndSkillsTests(Na10Import fixture)
{
    private static readonly RecordId CharismaId = RecordId.Parse("testmod:stat/charisma"), HerbalismId = RecordId.Parse("testmod:skill/herbalism"),
        WhipSkillId = RecordId.Parse("testmod:weaponskill/whip"), WhipId = RecordId.Parse("testmod:item/whip");

    private static readonly Stat Charisma = Stat.Of(CharismaId);

    private static readonly SkillId Herbalism = SkillId.Of(HerbalismId), WhipSkill = SkillId.Of(WhipSkillId);

    private PluginSet Base => fixture.Data.Set;

    private static string Json<T>(params T[] records) => new JsonArray([.. records.Select(r => JsonSerializer.SerializeToNode(r, PluginJson.Options))]).ToJsonString();

    /// <summary>The base plugin with the mod after it, and the mod's folder.</summary>
    private (PluginSet Set, TempPlugins Temp) Modded()
    {
        var charisma = new StatRecord(CharismaId, "Charisma", "How others take to you.", BaseCap: 30, Cap: 40, TrainingCost: 12, Starts: 10);
        var healer = Base.Get<SkillRecord>(((SkillId)Skill.Healer).Record);
        var herbalism = new SkillRecord(HerbalismId, "Herbalism", "Knowing the plants.", TrainingCost: 500, BaseCap: 10, Cap: 15, Icon: healer.Icon,
            Checks: new SkillChecks(Script: new SkillCheck(SkillCheckWho.MostSkilled, PerLevel: 10, Stats: new Dictionary<RecordId, int> { [CharismaId] = 2 })),
            Actions: [healer.Actions!.Single(a => a.Key == "layOnHands")], Starts: 0);
        var whipSkill = new SkillRecord(WhipSkillId, "Whip", "Lashing.", TrainingCost: 400, BaseCap: 10, Cap: 15, Drops: true, Starts: 0);
        var sword = Base.All<ItemRecord>(RecordTypes.Item).First(i => i.Kind == ItemKind.Weapon && i.Weapon!.WeaponSkill == SkillId.WeaponSkill(8).Record);
        var whip = sword with
        {
            Id = WhipId,
            Name = "Whip",
            Weapon = sword.Weapon! with { WeaponSkill = WhipSkillId },
            Requirements = new Dictionary<RecordId, int> { [CharismaId] = 12 },
        };
        var temp = new TempPlugins();
        var dir = temp.Add("testmod", ["aidyn"], ("stats.json", Json(charisma)), ("skills.json", Json(herbalism, whipSkill)), ("items.json", Json(whip)));
        return (PluginSet.Load([fixture.Data.Dir, dir]), temp);
    }

    [Fact]
    public void TheModLoadsCleanAndItsStatsAndSkillsFollowTheOriginals()
    {
        var (set, temp) = Modded();
        using var _ = temp;
        Assert.DoesNotContain(set.Validate().Problems, p => p.Record.Namespace == "testmod");
        var rules = CharacterRules.From(set);
        Assert.Equal([.. Stat.Original, Charisma], rules.StatIds);
        Assert.Equal([.. SkillId.Original, Herbalism, WhipSkill], rules.SkillIds);
        // The menus: the skills, the original's then Herbalism; the weapon skills, the original's then the Whip; the shield.
        Assert.Equal([.. SkillId.Original.Take(12), Herbalism, .. SkillId.Original.Skip(12).Take(11), WhipSkill, SkillId.Shield], rules.SkillsShown);
    }

    [Fact]
    public void AModsStatAndSkillsAreShownTrainedCheckedOfferedAndSaved()
    {
        var (set, temp) = Modded();
        using var _ = temp;
        var game = GameState.NewGame(set);
        var alaron = game.Party.Members.First();
        var rules = alaron.Rules;

        // Every sheet starts at the record's start: Charisma 10, and Herbalism and the Whip at 0, learnable.
        Assert.Equal(10, alaron.Stats.Base(Charisma));
        Assert.Equal((0, true), (alaron.Skills.Base(Herbalism), alaron.Skills.CanLearn(Herbalism)));
        Assert.Equal((0, true), (alaron.Skills.Base(WhipSkill), alaron.Skills.CanLearn(WhipSkill)));

        // Shown: Charisma after the original's six in the Party tab; a skill at 0 isn't.
        var stats = PartyMenuRows.Stats(alaron);
        Assert.Equal(7, stats.Count);
        Assert.Equal((Charisma, "Charisma", 10), (stats[6].Stat, stats[6].Name, stats[6].Value));
        Assert.DoesNotContain(PartyMenuRows.Skills(alaron), r => r.Skill == Herbalism);

        // The Party tab shows six at once over the experience lines, so the seventh is a press past them.
        var menu = PartyMenu.From(set, game.Party);
        menu.ShowList(PartyList.Stats);
        var shown = new MenuRun(set, new PartyModel(menu, new PartySurround()));
        shown.Resize(320, 240);
        int[] Seen()
        {
            for (var i = 0; i < 30; i++)
            {
                menu.Step();
                shown.Update();
            }
            return [.. Enumerable.Range(0, 11).Select(i => shown.RowAt(200, 104 + 11 * i)).Where(r => r?.List == MenuModels.Stats).Select(r => r!.Value.Row)];
        }

        Assert.Equal([0, 1, 2, 3, 4, 5], Seen());
        menu.MoveCursor(-1);
        Assert.Equal(Charisma, menu.Stats.Current!.Stat);
        Assert.Equal([1, 2, 3, 4, 5, 6], Seen());

        // Trained after a battle: Charisma at its record's cost, (10 + 1)² × 12.
        alaron.SpendableExp = 10_000_000;
        Assert.Equal(new TrainingQuote(TrainingRefusal.None, 1452, 0), Training.QuoteStat(alaron, Charisma));
        Assert.True(Training.TrainStat(alaron, Charisma).Allowed);
        Assert.Equal(11, alaron.Stats.Base(Charisma));
        // Not a skill at 0, which only a trainer starts; a trainer who knows Herbalism and the Whip teaches both.
        Assert.DoesNotContain(Herbalism, Training.SkillsOffered(alaron, null));
        var keeper = set.Get<EntityRecord>(game.Leader!.Value);
        var sheet = keeper.CharacterSheet;
        var trainer = Trainer.From(keeper, sheet with
        {
            Skills = new Dictionary<RecordId, int>(sheet.Skills) { [HerbalismId] = 5 },
            WeaponSkills = new Dictionary<RecordId, int>(sheet.WeaponSkills) { [WhipSkillId] = 5 },
        }, rules, id => set.Get<SpellRecord>(id));
        Assert.Contains(Herbalism, trainer.SkillsOffered);
        Assert.Contains(WhipSkill, trainer.SkillsOffered);
        var gold = 10_000u;
        Assert.Equal(new TrainingQuote(TrainingRefusal.None, (uint)(500 * 0.8f), 200), Training.QuoteSkill(alaron, Herbalism, trainer, gold));
        for (var i = 0; i < 3; i++)
            Assert.True(Training.TrainSkill(alaron, Herbalism, trainer, ref gold).Allowed);
        Assert.Equal(3, alaron.Skills.Base(Herbalism));
        Assert.Contains(Herbalism, Training.SkillsOffered(alaron, null));

        // Shown again: Herbalism after the original's skills, with its icon.
        var skills = PartyMenuRows.Skills(alaron);
        var herbal = skills.Single(r => r.Skill == Herbalism);
        Assert.Equal(("Herbalism", rules[Herbalism].Icon, 3), (herbal.Name, herbal.Icon, herbal.Value));
        Assert.True(skills.TakeWhile(r => r.Skill != Herbalism).All(r => r.Skill.IsSkill && r.Skill.IsBase));
        Assert.True(skills.SkipWhile(r => r.Skill != Herbalism).Skip(1).All(r => !r.Skill.IsSkill));

        // Checked: a script's check.skill asks its own script check, Herbalism × 10 + Charisma × 2.
        var check = rules.Checks.Of(Herbalism, CheckUse.Script)!;
        Assert.Equal(3 * 10 + 11 * 2, SkillCheckRules.Total(alaron, Herbalism, check));
        IScriptWorld world = game;
        Assert.True(world.RemembersSkillCheck(HerbalismId));
        Assert.Equal(alaron.Skills.Modified(Herbalism), world.BestSkill(HerbalismId));
        Assert.Equal(11, world.BestStat(CharismaId));
        alaron.Skills.Train(Herbalism, 10);
        for (var seed = 1u; seed <= 50; seed++)
            Assert.InRange(world.SkillCheck(HerbalismId, new Lcg(seed)), 1, 21);

        // Offered: Herbalism's own action, in the battle's list after the original's skills' and in the Party tab's popup.
        alaron.Stats.ChangeCurrent(Stat.Stamina, 50);
        Assert.Contains(SkillActions.InBattle(alaron, game.Party.Inventory), a => a.Skill == Herbalism && a.Action.Key == "layOnHands");
        Assert.Equal(["layOnHands"], SkillActions.InMenu(rules, Herbalism).Select(a => a.Key));

        // The whip: 12 Charisma, then the Whip above 0.
        var whip = ItemCatalog.From(set)[WhipId];
        Assert.Equal(EquipRefusal.NeedsStat, alaron.Equipment.CanWield(whip));
        // The refusal is the general one, so the details say what it needs.
        var details = menu.ItemDetails(new ItemInstance(whip))!;
        Assert.Contains(details.Lines, l => l.Left is [DetailText { Text: "Min. Charisma" }] && l.Right is [DetailText { Text: "12" }]);
        Assert.True(Training.TrainStat(alaron, Charisma).Allowed);
        Assert.Equal(EquipRefusal.CantUse, alaron.Equipment.CanWield(whip));
        Assert.True(Training.TrainSkill(alaron, WhipSkill, trainer, ref gold).Allowed);
        Assert.Equal(EquipRefusal.None, alaron.Equipment.CanWield(whip));

        // A cast weighs Charisma once the magic record says so.
        var magic = set.Singleton<MagicRecord>();
        var weighed = magic.Casting with { Stats = new Dictionary<RecordId, int>(magic.Casting.Stats) { [CharismaId] = 1 } };
        Assert.Equal(Casting.Weighed(alaron, magic.Casting.Stats, magic.Casting.BaseStats) + 12, Casting.Weighed(alaron, weighed.Stats, weighed.BaseStats));

        // Saved, keyed by record, and loaded back.
        var text = SaveFile.Serialize(game.Save());
        Assert.Contains("\"testmod:stat/charisma\": 12", text);
        Assert.Contains("\"testmod:skill/herbalism\": 10", text);
        Assert.Contains("\"testmod:weaponskill/whip\": 1", text);
        var loaded = GameState.Load(set, SaveFile.Parse(text, set));
        Assert.Empty(loaded.Problems);
        var back = loaded.Party.Members.First();
        Assert.Equal((12, 12), (back.Stats.Trained(Charisma), back.Stats.Current(Charisma)));
        Assert.Equal((10, 1), (back.Skills.Base(Herbalism), back.Skills.Base(WhipSkill)));
        Assert.Equal(text, SaveFile.Serialize(loaded.Save()));

        // Without the mod, the save loads with what's the mod's left out, and said.
        var unmodded = GameState.Load(Base, SaveFile.Parse(text, Base));
        Assert.Contains(unmodded.Problems, p => p.Contains("testmod:stat/charisma", StringComparison.Ordinal));
        Assert.Contains(unmodded.Problems, p => p.Contains("testmod:skill/herbalism", StringComparison.Ordinal));
        Assert.Equal(alaron.Stats.Trained(Stat.Intelligence), unmodded.Party.Members.First().Stats.Trained(Stat.Intelligence));
    }

    [Fact]
    public void ASaveMadeBeforeTheModTakesTheRecordsStarts()
    {
        var (set, temp) = Modded();
        using var _ = temp;
        var text = SaveFile.Serialize(StorySaves.Game(Base, 'A').Save());
        var game = GameState.Load(set, SaveFile.Parse(text, set));
        Assert.Empty(game.Problems);
        Assert.All(game.Party.Members, m =>
        {
            Assert.Equal((10, 10), (m.Stats.Trained(Charisma), m.Stats.Current(Charisma)));
            Assert.Equal(0, m.Skills.Base(Herbalism));
        });
    }

    [Fact]
    public void AStartOutsideTheCapsIsAProblem()
    {
        using var temp = new TempPlugins();
        var dir = temp.Add("badmod", ["aidyn"],
            ("stats.json", Json(new StatRecord(RecordId.Parse("badmod:stat/luck"), "Luck", null, 30, 40, 12, Starts: 31))),
            ("skills.json", Json(new SkillRecord(RecordId.Parse("badmod:skill/fishing"), "Fishing", null, 100, 10, 15, Starts: -1))));
        var set = PluginSet.Load([fixture.Data.Dir, dir]);
        Assert.Equal([("badmod:skill/fishing", "starts"), ("badmod:stat/luck", "starts")],
            set.Validate().Problems.Where(p => p.Record.Namespace == "badmod").Select(p => (p.Record.ToString(), p.Path)).Order());
    }
}
