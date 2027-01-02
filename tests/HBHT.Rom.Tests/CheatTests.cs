using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>
/// The cheat codes (<c>Cheats.Check</c>, <c>0x8003E940</c>) as the base plugin's triggers on <c>cheat.entered</c>, over a new game on NA
/// 1.0's records: which names are codes, what each does, and that the once-only ones are rejected the second time.
/// </summary>
public sealed class CheatTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    /// <summary>Enters a code: whether a trigger went off, and what it showed; nothing's to be warned of.</summary>
    private static (bool Accepted, List<string> Shown) Enter(GameState game, string code)
    {
        var shown = new List<string>();
        var warnings = new List<string>();
        var accepted = game.Triggers.Cheat(game, code, warnings.Add, shown.Add);
        Assert.Empty(warnings);
        return (accepted, shown);
    }

    [Fact]
    public void TheCodesAreTheCheatsTablesAsTheNameEntryWritesThem()
    {
        var game = GameState.NewGame(Set);
        Assert.Equal(["!slashing", "!darkside", "!cheater", "!bingo", "Keepbusy", "Imadoofus", "!balloon", "!bigw", "!flea", "!version"],
            Set.All<TriggerRecord>(RecordTypes.Trigger).Where(t => t.On == GameEvents.CheatEntered)
                .Select(t => t.If!.OfType<ScriptOp.CheckName>().Single().Text));
        Assert.True(game.Triggers.IsCode("!bingo"));
        // The model swaps aren't ported, so they're names; !gene and !gotmilk are no codes in 1.0.
        Assert.False(game.Triggers.IsCode("!tweety"));
        Assert.False(game.Triggers.IsCode("!gene"));
        Assert.False(game.Triggers.IsCode("Alaron"));
        Assert.False(game.Triggers.IsCode("!BINGO"));
    }

    [Fact]
    public void BingoGivesAHundredThousandGoldOnceAndIsRejectedAfter()
    {
        var game = GameState.NewGame(Set);
        var gold = game.Party.Gold;
        Assert.True(Enter(game, "!bingo").Accepted);
        Assert.Equal(gold + 100_000, game.Party.Gold);
        Assert.True(game.Flags.IsSet(Flag(3694)));

        Assert.False(Enter(game, "!bingo").Accepted);
        Assert.Equal(gold + 100_000, game.Party.Gold);
    }

    [Fact]
    public void CheaterGivesEachMemberHalfAMillionExperienceOnce()
    {
        var game = GameState.NewGame(Set);
        var alaron = game.Party.Slots[0]!;
        var level = alaron.Level;
        Assert.True(Enter(game, "!cheater").Accepted);
        Assert.True(alaron.Level > level);
        Assert.True(game.Flags.IsSet(Flag(3693)));
        var after = alaron.Level;
        Assert.False(Enter(game, "!cheater").Accepted);
        Assert.Equal(after, alaron.Level);
    }

    [Fact]
    public void SlashingAndDarksideSetTheirFlagsAndTheHintsNameEachOther()
    {
        var game = GameState.NewGame(Set);
        Assert.True(Enter(game, "!slashing").Accepted);
        Assert.True(game.Flags.IsSet(Flag(3673)));
        Assert.True(Enter(game, "!darkside").Accepted);
        Assert.True(game.Flags.IsSet(Flag(3675)));
        // Again and again: no flag keeps them to once.
        Assert.True(Enter(game, "!slashing").Accepted);

        var (accepted, shown) = Enter(game, "Keepbusy");
        Assert.True(accepted);
        Assert.EndsWith("Imadoofus", Assert.Single(shown).Trim(), StringComparison.Ordinal);
        Assert.EndsWith("Keepbusy", Assert.Single(Enter(game, "Imadoofus").Shown).Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTogglesGoOnAndOffAndASaveKeepsThem()
    {
        var game = GameState.NewGame(Set);
        var (alaron, other) = (Set.Get<EntityRecord>(Ids.Alaron).Body!, Set.Get<EntityRecord>(TestBattles.Rat).Body!);
        Assert.Same(alaron, game.Sizes.Of(Ids.Alaron, alaron));
        foreach (var code in new[] { "!balloon", "!bigw", "!flea" })
            Assert.True(Enter(game, code).Accepted);
        Check(game);
        var save = SaveFile.Parse(SaveFile.Serialize(game.Save()));
        Check(GameState.Load(Set, save));

        foreach (var code in new[] { "!flea", "!bigw", "!balloon" })
            Assert.True(Enter(game, code).Accepted);
        Assert.Same(alaron, game.Sizes.Of(Ids.Alaron, alaron));
        Assert.False(game.Jumps);
        var plain = SaveFile.Serialize(game.Save());
        Assert.DoesNotContain("\"sizes\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"jumps\"", plain, StringComparison.Ordinal);

        void Check(GameState on)
        {
            Assert.Equal(alaron with { Scale = alaron.Scale / 4, HeadScale = 2, HeldScale = 2 }, on.Sizes.Of(Ids.Alaron, alaron));
            Assert.Equal(other with { HeadScale = 2, HeldScale = 2 }, on.Sizes.Of(TestBattles.Rat, other));
            Assert.True(on.Jumps);
        }
    }

    [Fact]
    public void VersionSaysTheOriginalsVersion()
    {
        var game = GameState.NewGame(Set);
        Assert.Equal("Aidyn Chronicles\nVersion: 02.02a-LOT-CHECK\nCompile: Feb  2 2001-06:04:39", Assert.Single(Enter(game, "!version").Shown));
        Assert.True(game.ShowsPlace);
        Assert.False(GameState.Load(Set, game.Save()).ShowsPlace);
    }
}
