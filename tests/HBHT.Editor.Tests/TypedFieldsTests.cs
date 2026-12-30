using HBHT.Plugins;
using HBHT.Plugins.Forms;

namespace HBHT.Editor.Tests;

/// <summary>What's typed in forms and not the records' yet: kept by record whatever forms there are, and all of it there to be asked about before a mod's left.</summary>
public sealed class TypedFieldsTests
{
    [Fact]
    public void WhatsTypedGoesOnWithARecordThatsRenamed()
    {
        var (fields, json, was, now) = (new TypedFields(), new TypedJson(), RecordId.Parse("mm:flag/a"), RecordId.Parse("mm:flag/b"));
        fields.Of(was)["label"] = ("x", "No.");
        json.Set(was, "{");
        fields.Rename(id => id == was ? now : null);
        json.Rename(id => id == was ? now : null);
        Assert.Equal([(now, "label")], fields.All);
        Assert.Equal((null, "{"), (json.Of(was), json.Of(now)));
    }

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

    /// <summary>What was refused stays with its element as others come and go, and as it's renamed, and goes with it.</summary>
    [Fact]
    public void WhatsTypedFollowsItsElement()
    {
        var (typed, chunk) = (new TypedFields(), RecordId.Parse("aidyn:chunk/0/I08"));
        var enemies = FieldPath.Root.Field("enemies");
        typed.Of(chunk)["enemies[1].max"] = ("abc", "A whole number goes here.");
        typed.Of(chunk)["enemies[2].max"] = ("x", "A whole number goes here.");
        typed.Follow(chunk, PathMoves.Out(enemies.Item(0)));
        Assert.Equal([(chunk, "enemies[0].max"), (chunk, "enemies[1].max")], typed.All);
        Assert.Equal("abc", typed.Of(chunk)["enemies[0].max"].Text);
        typed.Follow(chunk, PathMoves.Out(enemies.Item(0)));
        Assert.Equal("x", Assert.Single(typed.Of(chunk)).Value.Text);
    }

    /// <summary>What's said of a refused gesture is over with the next, and what's typed isn't.</summary>
    [Fact]
    public void WhatWasSaidIsForgotten()
    {
        var (typed, shop) = (new TypedFields(), RecordId.Parse("aidyn:shop/0"));
        typed.Of(shop)["shopkeeper"] = (null, "There's no such entity.");
        typed.Of(shop)["markup"] = ("abc", "A number goes here.");
        Assert.True(typed.ForgetSaid());
        Assert.Equal("markup", Assert.Single(typed.Of(shop)).Key);
        Assert.False(typed.ForgetSaid());
    }
}
