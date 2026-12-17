using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Rig;

namespace HBHT.Rom.Tests;

/// <summary>
/// The base plugin through characters that hold their stats and skills by record (docs/systems/characters.md#a-mods-own-stats-and-skills): the
/// rules hold 1.0's seven stats and 24 skills in their numbers, saves of format 2, which held them in fixed rows, come up to format 3 and round
/// trip, and a script checks each skill.
/// </summary>
public sealed class StatAndSkillTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private CharacterRules Rules => _rules ??= CharacterRules.From(Set);

    private CharacterRules? _rules;

    // Format 2's member, as CharacterSaves.Save wrote it: the stats by name, the skills, weapon skills and shield apart.
    private sealed record Format2Stats(int Intelligence, int Willpower, int Dexterity, int Endurance, int Strength, int Stamina, int Level);

    private static JsonNode? Node<T>(T value) => JsonSerializer.SerializeToNode(value, PluginJson.Options);

    private static void ToFormat2(JsonObject sheet, int[] trained, int[] current, int?[] skills)
    {
        static Format2Stats Named(int[] v) => new(v[0], v[1], v[2], v[3], v[4], v[5], v[6]);
        var (named, weapons, shield) = SkillSlots.Split(skills);
        sheet["trained"] = Node(Named(trained));
        sheet["current"] = Node(Named(current));
        sheet["skills"] = Node(named);
        sheet["weaponSkills"] = Node(weapons);
        if (shield is { } level)
            sheet["shieldSkill"] = level;
        else
            sheet.Remove("shieldSkill");
    }

    [Fact]
    public void TheRulesHoldTheOriginalsAloneInTheirNumbers()
    {
        Assert.Equal(Stat.Original, Rules.StatIds);
        Assert.Equal(SkillId.Original, Rules.SkillIds);
        Assert.Equal(SkillId.Original, Rules.SkillsShown);
        for (var i = 0; i < Stat.BaseCount; i++)
            Assert.Equal(i, Rules.IndexOf(Stat.Original[i]));
        for (var i = 0; i < SkillId.BaseCount; i++)
            Assert.Equal(i, Rules.IndexOf(SkillId.Original[i]));
        Assert.All(Rules.Stats.Concat<object>(Rules.Skills), r => Assert.Null(r is StatRecord s ? s.Starts : ((SkillRecord)r).Starts));
    }

    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void ACheckpointsFormat2SaveLoadsAndWritesBackAsFormat3(string name)
    {
        Format2Loads(CheckpointSave.Convert(TestRoms.Checkpoint(name), Set, CheckpointSave.Label(name), []));
    }

    [Theory]
    [InlineData('A')]
    [InlineData('B')]
    [InlineData('C')]
    [InlineData('D')]
    public void AStorySavesFormat2SaveLoadsAndWritesBackAsFormat3(char slot) => Format2Loads(StorySaves.Save(Set, slot));

    private void Format2Loads(SaveGame save)
    {
        var game = GameState.Load(Set, save);
        var format3 = SaveFile.Serialize(game.Save());

        // Format 2, as the port wrote it before: each member from its sheet, each kept sheet from its save, the memories' skills numbered.
        var json = JsonNode.Parse(format3)!.AsObject();
        json["format"] = 2;
        var party = json["party"]!.AsObject();
        var members = party["members"]!.AsArray();
        var sheets = game.Party.Members.ToList();
        for (var i = 0; i < sheets.Count; i++)
        {
            var m = sheets[i];
            ToFormat2(members[i]!.AsObject(), [.. Stat.Original.Select(m.Stats.Trained)], [.. Stat.Original.Select(m.Stats.Current)],
                [.. SkillId.Original.Select(s => m.Skills.RawBase(s) is var level and >= 0 ? level : (int?)null)]);
        }
        if (party["kept"] is JsonArray kept)
        {
            var saved = game.Save().Party.Kept;
            for (var i = 0; i < saved.Count; i++)
                ToFormat2(kept[i]!.AsObject(), SaveStats.Original(saved[i].Trained), SaveStats.Original(saved[i].Current), SkillSlots.ToArray(saved[i].Skills));
        }
        foreach (var memory in (json["memories"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (memory["skill"] is JsonValue skill && skill.TryGetValue(out string? id))
                memory["skill"] = int.Parse(RecordId.Parse(id).Key, System.Globalization.CultureInfo.InvariantCulture);
        }

        var upconverted = SaveFile.Parse(json.ToJsonString(), Set);
        Assert.Equal(2, upconverted.Upconverted!.From);
        Assert.Empty(upconverted.Upconverted.Dropped);
        var loaded = GameState.Load(Set, upconverted);
        Assert.Equal(game.Problems, loaded.Problems);
        Assert.Equal(sheets.Count, loaded.Party.Members.Count());
        foreach (var (was, now) in sheets.Zip(loaded.Party.Members))
        {
            foreach (var stat in Stat.Original)
            {
                Assert.Equal((was.Stats.Trained(stat), was.Stats.Current(stat), was.Stats.RawBase(stat), was.Stats.RawModified(stat)),
                    (now.Stats.Trained(stat), now.Stats.Current(stat), now.Stats.RawBase(stat), now.Stats.RawModified(stat)));
            }
            foreach (var skill in SkillId.Original)
                Assert.Equal((was.Skills.RawBase(skill), was.Skills.RawModified(skill)), (now.Skills.RawBase(skill), now.Skills.RawModified(skill)));
        }
        Assert.Equal(format3, SaveFile.Serialize(loaded.Save()));
        // And format 3 reads as it's written.
        Assert.Equal(format3, SaveFile.Serialize(GameState.Load(Set, SaveFile.Parse(format3, Set)).Save()));
    }

    [Fact]
    public void AScriptsCheckOfEachSkillIsThePartysAndAWeaponSkillsIsZero()
    {
        foreach (var slot in "ABCD")
        {
            for (var seed = 1u; seed <= 40; seed++)
            {
                var game = StorySaves.Game(Set, slot);
                IScriptWorld world = game;
                for (var i = 0; i < SkillId.BaseCount; i++)
                {
                    var skill = SkillId.Original[i];
                    // GameState's check of slot n, and ScriptOps' 0 for a weapon skill without asking.
                    var (old, now) = (new Lcg(seed), new Lcg(seed));
                    var was = i < 12 ? game.Party.SkillCheck(skill, old) : 0;
                    Assert.Equal(was, world.SkillCheck(skill.Record, now));
                    Assert.Equal(old.Seed, now.Seed);
                    Assert.Equal(i != (int)Skill.Troubadour, world.RemembersSkillCheck(skill.Record));
                }
            }
        }
    }
}
