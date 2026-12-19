using HBHT.Plugins;

namespace HBHT.TestSupport;

/// <summary>Validation for tests whose small hand-written plugins name records they don't hold.</summary>
public static class Validation
{
    /// <summary>
    /// <see cref="PluginSet.Validate"/> without its dangling references (<see cref="ProblemKind.Dangling"/>): a test of another check
    /// needn't write every record its records name. An ID of a type its field doesn't allow is still a problem.
    /// </summary>
    public static ValidationReport ValidateHeld(this PluginSet set, bool unread = true)
    {
        var report = set.Validate(unread);
        return new([.. report.Problems.Where(p => p.Kind != ProblemKind.Dangling)], report.Load, report.Following);
    }
}
