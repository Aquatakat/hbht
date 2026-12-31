using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What there is of a minimap to draw.</summary>
public interface IMinimap
{
    /// <summary>The map set whose minimap it is, or null where there's none.</summary>
    MapSetRecord? Set { get; }

    /// <summary>The piece the player's in, by its place in the plan, or null for none.</summary>
    int? Section { get; }

    /// <summary>Whether the party has seen a piece.</summary>
    bool IsSeen(int section);
}

/// <summary>
/// The minimap's rules (<c>MiniMap</c>, <c>minimap.cpp</c>), in the map sets that have one: the piece of the plan the player is in, and that he has seen it, which a save keeps. It goes on
/// whether or not anything draws it. How it's drawn is a view's.
/// </summary>
/// <remarks>
/// The original chooses the piece again only when the player changes chunk or crosses one of its rules' bounds
/// (<c>SpecialSections</c>, <c>UpdateSection</c>); choosing every frame comes to the same.
/// </remarks>
public sealed class Minimap(MinimapSeen seen) : IMinimap
{
    /// <summary>The map set whose minimap it is, or null where there's none.</summary>
    public MapSetRecord? Set { get; private set; }

    /// <summary>The plan, if the map set has one.</summary>
    public MinimapPlan? Record => Set?.Minimap;

    /// <summary>The piece the player's in, by its place in the record, or null where the chunk has none.</summary>
    public int? Section { get; private set; }

    /// <summary>Whether the player's chunk has a piece, so the minimap shows in place of the compass (<c>ShowMinimap</c>).</summary>
    public bool Showing => Section is not null;

    /// <summary>Whether the party has seen a piece of it.</summary>
    public bool IsSeen(int section) => Set is { } set && seen.IsSeen(set, section);

    /// <summary>The player is in a map set, whose minimap this is from now on, or none (<c>MiniMap::LoadData</c>, <c>MiniMap::Free</c>).</summary>
    public void Enter(MapSetRecord? set)
    {
        if (set?.Minimap is null)
            set = null;
        if (set == Set)
            return;
        (Set, Section) = (set, null);
    }

    /// <summary>
    /// The piece for where the player stands (<c>UpdateSection</c>): in the chunk at <paramref name="row"/> and
    /// <paramref name="column"/>, at <paramref name="at"/> in its coordinates. A piece not seen before is seen now.
    /// </summary>
    public void Choose(int row, int column, Vector3 at, FlagNetwork flags)
    {
        if (Record is not { } record)
            return;
        var section = Select(record, row, column, at, flags);
        if (section is { } piece && piece != Section)
            seen.See(Set!, piece);
        Section = section;
    }

    /// <summary>
    /// The piece the rules choose for where the player stands: the first rule for the chunk whose flag and bounds hold,
    /// or the chunk's first piece.
    /// </summary>
    public static int? Select(MinimapPlan record, int row, int column, Vector3 at, FlagNetwork flags)
    {
        foreach (var rule in record.Rules)
        {
            if (rule.Row != row || rule.Column != column)
                continue;
            if (rule.Flag is { } flag && !flags.IsSet(flag))
                continue;
            if (rule.Bounds is { } bounds && !bounds.All(b => Within(b, at)))
                continue;
            return rule.Section;
        }
        for (var i = 0; i < record.Sections.Count; i++)
        {
            if (record.Sections[i].Row == row && record.Sections[i].Column == column)
                return i;
        }
        return null;
    }

    private static bool Within(MinimapBound bound, Vector3 at)
    {
        var value = bound.Axis switch { MinimapAxis.X => at.X, MinimapAxis.Y => at.Y, _ => at.Z };
        return (bound.Below is not { } below || value < below) && (bound.Above is not { } above || value > above);
    }
}
