using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Everything wrong with the mods, as far as they've been checked (<see cref="SessionCheck"/>): each problem's plugin, file and line, record and
/// message, what loading left out first. Activating one opens its record, if it has one, at the field.
/// </summary>
public partial class ProblemsView : VBoxContainer
{
    private readonly Tree _problems = new()
    {
        Columns = 4,
        HideRoot = true,
        SelectMode = Tree.SelectModeEnum.Row,
        ColumnTitlesVisible = true,
        SizeFlagsVertical = SizeFlags.ExpandFill,
    };
    private readonly Label _check = new();
    private readonly Label _following = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private SessionCheck? _shown, _now;

    public ProblemsView()
    {
        AddThemeConstantOverride("separation", 6);
        string[] titles = ["Plugin", "File", "Record", "Problem"];
        int[] widths = [130, 190, 190, 0];
        for (var c = 0; c < titles.Length; c++)
        {
            _problems.SetColumnTitle(c, titles[c]);
            _problems.SetColumnClipContent(c, true);
            _problems.SetColumnExpand(c, c == 3);
            _problems.SetColumnCustomMinimumWidth(c, widths[c]);
        }
        _problems.ItemActivated += () =>
        {
            if (_problems.GetSelected() is { } row && RecordId.TryParse(row.GetMetadata(0).AsString(), out var id))
            {
                var path = row.GetMetadata(1).AsString() is { Length: > 0 } at ? at : null;
                Callable.From(() => Opened?.Invoke(MapObjects.Within(id, path), path)).CallDeferred();
            }
        };
        AddChild(_check);
        AddChild(_problems);
        AddChild(_following);
        VisibilityChanged += CatchUp;
    }

    /// <summary>A problem was double-clicked: its record, or the object of a chunk's that it's in, and the field's setter path in the record, where that's known.</summary>
    public event Action<RecordId, string?>? Opened;

    /// <summary>Shows what's known of the problems, once it's in sight.</summary>
    public void Show(SessionCheck? check)
    {
        _now = check;
        CatchUp();
    }

    private void CatchUp()
    {
        if (_now == _shown || !IsVisibleInTree())
            return;
        var check = _shown = _now;
        var report = check?.Report;
        _check.Text = check is null ? "" : check.IsWhole ? $"{check}." : $"{check}. {check.Left:N0} records are still to be checked.";
        _problems.Clear();
        _following.Text = report?.DescribeFollowing() ?? "";
        _following.Visible = _following.Text.Length > 0;
        if (report is null)
            return;
        var root = _problems.CreateItem();
        foreach (var problem in report.All)
        {
            var row = _problems.CreateItem(root);
            string[] cells = [problem.Plugin, problem.Where, problem.About?.ToString() ?? "", Message(problem)];
            for (var c = 0; c < cells.Length; c++)
            {
                row.SetText(c, cells[c]);
                row.SetTooltipText(c, cells[c]);
            }
            row.SetAutowrapMode(3, TextServer.AutowrapMode.WordSmart);
            row.SetMetadata(0, cells[2]);
            row.SetMetadata(1, problem switch { RecordProblem r => r.Path, LoadProblem l => l.Path, _ => "" } ?? "");
        }
    }

    /// <summary>What's wrong, after the path in the record where that's known and the message doesn't say it.</summary>
    private static string Message(PluginProblem problem) =>
        problem is RecordProblem { Path.Length: > 0 } record ? $"{record.Path}: {record.Message}" : problem.Message;
}
