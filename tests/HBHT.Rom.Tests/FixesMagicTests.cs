using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>What the bugfix mod finishes of magic (docs/systems/bugfix-mod.md): what Fyrsil teaches, and the Aspect Potion.</summary>
public sealed class FixesMagicTests(Na10Import import)
{
    private static readonly RecordId Potion = RecordIds.Item(0x100B), Lunar = RecordId.Decimal(RecordTypes.Aspect, 1), Solar = RecordId.Decimal(RecordTypes.Aspect, 2);

    private static readonly RecordId VsStar = RecordId.Hex(RecordTypes.Spell, 0x0320), VsNecromancy = RecordId.Hex(RecordTypes.Spell, 0x031F);

    private Na10Import.Loaded Data => import.Data;

    [Fact]
    public void FyrsilTeachesAlaronWhatHelpsAgainstLugash()
    {
        var fyrsil = Data.Fixed.Get<EntityRecord>(Ids.Entity(0x140D));
        var game = GameState.NewGame(Data.Fixed);
        var trainer = Trainer.Of(fyrsil, game.Rules, Data.Fixed);
        Assert.NotNull(trainer);
        Assert.Null(Trainer.Of(Data.Set.Get<EntityRecord>(Ids.Entity(0x140D)), game.Rules, Data.Set));

        Assert.Equal(["Loremaster", "Wizard"], trainer.SkillsOffered.Select(s => Data.Fixed.Get<SkillRecord>(s.Record).Name));
        var alaron = game.Party.Members.First();
        alaron.SpendableExp = 1_000_000;
        Assert.All(new[] { VsStar, VsNecromancy }, s => Assert.True(Training.QuoteSpell(alaron, Data.Fixed.Get<SpellRecord>(s), trainer, 10_000).Allowed));

        // They're the schools of every spell of Lugash's.
        var wards = new[] { VsStar, VsNecromancy }.Select(s => Data.Fixed.Get<SpellRecord>(s).Effects!.OfType<WardEffect>().Single().School).ToHashSet();
        var lugash = Data.Set.All<EntityRecord>(RecordTypes.Entity).Single(e => e.Name == "Lugash" && e.Sheet is not null);
        Assert.All(lugash.Sheet!.Spells.Keys, s => Assert.Contains(Data.Set.Get<SpellRecord>(s).School, wards));
    }

    [Fact]
    public void TheAspectPotionIsKeptAndTurnsTheDrinkersAspectAroundForADay()
    {
        var game = GameState.NewGame(Data.Fixed);
        var alaron = game.Party.Members.First();
        var was = alaron.Aspect;
        game.Party.Inventory.Add(Potion, 2);
        Assert.Equal(2, game.Party.Inventory.Count(Potion));

        var random = new Lcg(1);
        var potion = game.Party.Inventory.Catalog[Potion];
        Assert.Equal(DrinkResult.Drunk, Potions.Drink(game.Party, alaron, potion, random));
        Assert.Equal(was == Solar ? Lunar : Solar, alaron.Aspect);
        Assert.Equal(game.Rules.AspectOf(alaron.Aspect)!.Icon, game.Rules.AspectIcon(alaron.Aspect));
        // One at a time.
        Assert.NotEqual(DrinkResult.Drunk, Potions.Drink(game.Party, alaron, potion, random));
        Assert.Equal(1, game.Party.Inventory.Count(Potion));

        // A battle doesn't end it, and a day does.
        alaron.EndBattleEffects();
        alaron.AgeEffects(23 * (ulong)GameClock.Hour, random: random);
        Assert.NotEqual(was, alaron.Aspect);
        alaron.AgeEffects(GameClock.Hour, random: random);
        alaron.AgeEffects(1, random: random);
        Assert.Equal(was, alaron.Aspect);
    }
}
