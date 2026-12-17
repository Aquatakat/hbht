using System.Diagnostics;
using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Playthrough;

/// <summary>The trapped containers' exploded flags, for the loss check and for when a build's Mechanic waits.</summary>
public sealed partial class Playthrough
{
    /// <summary>Each trapped container's exploded flag, by the container: the flag its <see cref="ActionKind.Spring"/> action sets.</summary>
    private Dictionary<RecordId, int> Springs => _springs ??= Model.Actions.Where(a => a.Kind == ActionKind.Spring && a.Place is not null)
        .SelectMany(a => a.Effects.OfType<SetFlag>().Where(s => s.Value && Model.Flags.TryHandle(s.Flag, out _)).Select(s => (Place: a.Place!.Value, Handle: Model.Flags.Handle(s.Flag))))
        .DistinctBy(s => s.Place).ToDictionary(s => s.Place, s => s.Handle);

    private Dictionary<RecordId, int>? _springs;

    /// <summary>
    /// Whether the build's pick waits (<see cref="Levelling.Hold"/>): a Mechanic raise, while a target the job still means to set (or the
    /// run's own flag goal) is set only by a trap going off that the party now can let go off (<see cref="CodeGates.DisarmChance"/> below
    /// 1). The Rogue's second tier takes Mechanic to 5, with which Brenna disarms every trap of 1 and 2: a job for 2076 (Overworld J17/28,
    /// a trap of 1) would train it on the way there and give the target up at the chest. Who disarms is the game's choice, so a mechanic
    /// who always can is the end of it.
    /// </summary>
    internal bool HoldsMechanic(Characters.Character member, BuildPick pick)
    {
        if (pick.Skill is not { } skill || skill != Characters.Skill.Mechanic)
            return false;
        bool Pending(int handle) => SpringLevels.TryGetValue(handle, out var level) && !Game.Flags.Get(handle) && CodeGates.DisarmChance(Game.Party, level) < 1;
        return _cover is { } cover
            ? cover.Targets.Any(t => t.State is TargetState.Live or TargetState.Waits && Pending(t.Handle))
            : Goal is FlagGoal { Flag: var flag } && Model.Flags.TryHandle(flag, out var h) && Pending(h);
    }

    /// <summary>Each trap's exploded flag, by its handle, and the trap's level: what a <see cref="ActionKind.Spring"/> action sets, and at what.</summary>
    private Dictionary<int, int> SpringLevels => _springLevels ??= Model.Actions.Where(a => a.Kind == ActionKind.Spring)
        .SelectMany(a => a.Effects.OfType<SetFlag>().Where(s => s.Value && Model.Flags.TryHandle(s.Flag, out _))
            .Select(s => (Handle: Model.Flags.Handle(s.Flag), Level: a.Gates.First(g => g.Check?.Kind == CodeCheckKind.Spring).Check!.Lo)))
        .GroupBy(x => x.Handle).ToDictionary(g => g.Key, g => g.Min(x => x.Level));

    private Dictionary<int, int>? _springLevels;
}
