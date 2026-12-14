using System.Text.Json;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// 1.0's wanderers (docs/systems/wanderers.md#wandering-noticing-and-chasing) as the importer writes them (<c>WandererFacts</c>, which a real-data test holds this copy to), for the
/// wanderers tests make by hand and the plugins they write.
/// </summary>
public static class WandererData
{
    /// <summary>1.0's wanderers.</summary>
    public static WanderersRecord Wanderers { get; } = new(
        WanderersRecord.Default,
        new NoticeRules(
            Ahead: 0.3f,
            Watch: 2,
            Fog: 0.75f,
            [
                new(Requests.Id(2), 1),
                new(Requests.Id(3), 1.5f),
                new(Requests.Id(25), 0.6f, Hides: true),
            ],
            new NoticeShare(0.55f, Hides: true),
            Lose: 2),
        new SneakRule(RecordId.Decimal(RecordTypes.Skill, 7), Full: 10, Most: 0.8f),
        new ChaseRules(Within: 2, Ambush: 7, Beyond: 2, Stands: 300, new AmbushSight(Above: 1, Radius: 0.5f, Height: 3)),
        Face: 3);

    /// <summary>The rules they give.</summary>
    public static WanderRules Rules { get; } = new(Wanderers);

    /// <summary>A plugin's <c>wanderers.json</c> holding them.</summary>
    public static (string File, string Json) File => ("wanderers.json", JsonSerializer.Serialize(new[] { Wanderers }, PluginJson.Options));
}
