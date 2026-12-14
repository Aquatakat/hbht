using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Import;

/// <summary>
/// How 1.0's wanderers notice, hunt and give up (docs/systems/wanderers.md#wandering-noticing-and-chasing), as the base plugin's <c>aidyn:wanderers/0</c>. Facts from <c>Wanderer.Tick</c>
/// (<c>0x8000F6A4</c>) and its sneak value (<c>WanderRules.SneakFor</c>, <c>0x8000EC20</c>), which the port ported from the machine code
/// before they came out onto the record: the doubles at <c>0x800CD988</c>–<c>0x800CD9B0</c> as the port's single-precision floats, the
/// floats at <c>0x800CD950</c>, <c>0x800CD980</c> and <c>0x800CD9B8</c>–<c>0x800CD9CC</c> (the ambush's sight among them), and the immediates
/// 300 (<c>0x8000FA44</c>), 2.0 (<c>0x8000FC18</c>) and the sight's 0.5 (<c>0x8000FCFC</c>). Whether a party hunts is its own (<see cref="PartyObject.Hunts"/>). docs/systems/wanderers.md has each.
/// </summary>
public static class WandererFacts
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
}
