using HBHT.Plugins;

namespace HBHT.Editor.Tests;

/// <summary>What's typed in forms and not the records' yet: kept by record whatever forms there are, and all of it there to be asked about before a mod's left.</summary>
public sealed class TypedFieldsTests
{
    [Fact]
    public void WhatsTypedIsKeptByRecordAndListedUntilItsCleared()
    {
        var (typed, shop) = (new TypedFields(), RecordId.Parse("aidyn:shop/0"));
        typed.Of(shop)["stock[aidyn:item/0x0906].priceMultiplier"] = ("abc", "A number goes here.");
        // A gesture that was refused has nothing typed to lose.
        typed.Of(shop)["shopkeeper"] = (null, "There's no such entity.");
        Assert.Same(typed.Of(shop), typed.Of(shop));
        Assert.Equal([(shop, "stock[aidyn:item/0x0906].priceMultiplier")], typed.All);
        typed.Clear();
        Assert.Empty(typed.All);
    }
}
