using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Whose animation a place in one is of (docs/systems/editor.md#a-place-in-an-animation), over the game's own records.</summary>
public sealed class ShareFieldTests(Na10Import fixture)
{
    private ModSession New() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("dial", "Dial", "1.0.0", ["aidyn"]));

    [Fact]
    public void AnEntitysStrikesAndSoundsAreInItsOwnAnimations()
    {
        var bandit = new RecordForm(New(), RecordId.Parse("aidyn:entity/0x021B"));
        var body = FieldPath.Root.Field("body");
        var strike = ShareField.Of(bandit, body.Field("strike"))!;
        // Every attack it has but a shot and a throw, which have places of their own.
        Assert.Contains(strike.Clips, c => c is { Request: 12, Length: 101 });
        Assert.DoesNotContain(strike.Clips, c => c.Request is EntityBody.ShotRequest or EntityBody.ThrowRequest);
        Assert.Null(strike.Stretch);
        Assert.Equal(EntityBody.ThrowRequest, Assert.Single(ShareField.Of(bandit, body.Field("strikes").Entry("aidyn:request/15"))!.Clips).Request);

        var key = FieldPath.Find("sounds.keys[0].at", bandit.Json!, bandit.Type.Type);
        Assert.Equal("aidyn:request/12", key.Parent!.In(bandit.Json)!["request"]!.ToString());
        Assert.Equal(12, Assert.Single(ShareField.Of(bandit, key)!.Clips).Request);

        foreach (var other in new[] { "radius", "height", "stopReach" })
            Assert.False(ShareField.Is(bandit, body.Field(other)));
    }

    /// <summary>A spell's is of its effect at the target, or with none there, at the caster.</summary>
    [Fact]
    public void ASpellsStrikeIsInItsEffect()
    {
        var s = New();
        var shown = 0;
        foreach (var spell in s.Plugins.All<SpellRecord>(RecordTypes.Spell))
        {
            var its = ShareField.Of(new RecordForm(s, spell.Id), FieldPath.Root.Field("strike"));
            Assert.Equal((spell.Presentation?.Target ?? spell.Presentation?.Caster) is null, its is null);
            if (its is null)
                continue;
            Assert.Equal(spell.Presentation!.Target ?? spell.Presentation.Caster, its.Actor.Id);
            shown++;
        }
        Assert.True(shown > 30, $"{shown}");
    }
}
