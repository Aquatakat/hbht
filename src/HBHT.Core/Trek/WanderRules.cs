using HBHT.Core.Characters;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// A wanderers record (docs/systems/wanderers.md#wandering-noticing-and-chasing) made ready for <c>WanderTick</c>: its ranges by the numbers requests are played by, and the skill
/// that hides the party as the core's slot.
/// </summary>
public sealed class WanderRules
{
    private readonly SkillId? _hides;

    public WanderRules(WanderersRecord record)
    {
        Record = record;
        Ranges = [.. record.Notice.Ranges.Select(r => (Requests.Number(r.Request), r.Times, r.Sneak))];
        _hides = SkillId.TryFromRecord(record.Sneak.Skill);
    }

    public WanderersRecord Record { get; }

    public NoticeRules Notice => Record.Notice;

    public ChaseRules Chase => Record.Chase;

    /// <summary>How near the player one that doesn't hunt turns to face him (<see cref="WanderersRecord.Face"/>).</summary>
    public float Face => Record.Face;

    /// <summary>Each request's range, as a share of the walking range, and whether the party's hiding counts.</summary>
    internal (int Request, float Times, bool Sneak)[] Ranges { get; }

    /// <summary>
    /// What the party's best skill at hiding leaves of the ranges it hides from (1.0's <c>0x8000EC20</c>, which
    /// <c>Wanderer.Tick</c> passes 0.8): 1 − min(the most skilled member's modified level ÷ <see cref="SneakRule.Full"/>, 1) ×
    /// <see cref="SneakRule.Most"/>, or 0 with no party. A skill the core doesn't play counts as 0.
    /// </summary>
    public float SneakFor(Party? party)
    {
        var sneak = Record.Sneak;
        var best = party is null ? null : _hides is { } skill ? party.MostSkilled(skill) : party.Members.FirstOrDefault();
        if (best is null)
            return 0;
        var level = _hides is { } hides ? best.Skills.Modified(hides) : 0;
        return 1 - MathF.Min(level / sneak.Full, 1) * sneak.Most;
    }
}
