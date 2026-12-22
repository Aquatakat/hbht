using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Everything wrong with the mods, as far as they've been checked (<see cref="SessionCheck"/>): each problem's plugin, file and line, record and
/// message, what loading left out first. What's only worth a look (<see cref="ModNotes"/>) is after them, dimmed. Activating one opens its record, if it has one, at the field.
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
    private IReadOnlyList<(RecordId File, int Line, string Message)> _shownLua = [], _lua = [];
    private IReadOnlyList<ModNote> _shownNotes = [], _notes = [];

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
                Callable.From(() => Opened?.Invoke(id.Type == RecordTypes.Lua ? id : MapObjects.Within(id, path), path)).CallDeferred();
            }
        };
        AddChild(_check);
        AddChild(_problems);
        AddChild(_following);
        VisibilityChanged += CatchUp;
    }

    /// <summary>A problem was double-clicked: its record, or the object of a chunk's that it's in, and the field's setter path in the record, where that's known.</summary>
    public event Action<RecordId, string?>? Opened;

    /// <summary>Shows what's known of the problems, once it's in sight, and what's wrong in the mod's Lua, which the game finds only as that runs, and what's worth a look.</summary>
    public void Show(SessionCheck? check, IReadOnlyList<(RecordId File, int Line, string Message)> lua, IReadOnlyList<ModNote> notes)
    {
        (_now, _lua, _notes) = (check, lua, notes);
        CatchUp();
    }

    private void CatchUp()
    {
        if (_now == _shown && _lua == _shownLua && _notes == _shownNotes || !IsVisibleInTree())
            return;
        var check = _shown = _now;
        (_shownLua, _shownNotes) = (_lua, _notes);
        var report = check?.Report;
        var inLua = _lua.Count == 0 ? "" : $"{_lua.Count:N0} {(_lua.Count == 1 ? "mistake" : "mistakes")} in the mod's Lua, which the game may find only as that runs.";
        string[] said = check is null ? [] : [check.IsClean && _lua.Count > 0 ? "" : $"{check}.", inLua, check.IsWhole ? "" : $"{check.Left:N0} records are still to be checked.",
            _notes.Count == 0 ? "" : $"{_notes.Count:N0} {(_notes.Count == 1 ? "thing is" : "things are")} worth a look, though the game starts with {(_notes.Count == 1 ? "it" : "them")}."];
        _check.Text = string.Join(' ', said.Where(s => s.Length > 0));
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
            // One with a Lua file is put right in that, at its line.
            var (about, path) = (cells[2], problem switch { RecordProblem r => r.Path, LoadProblem l => l.Path, _ => "" } ?? "");
            if (InLua().Match(problem.Message) is { Success: true } lua && LuaFiles.IdOf($"{lua.Groups[1].Value}:{lua.Groups[2].Value}") is { } file)
                (about, path) = (file.ToString(), lua.Groups[3].Value);
            row.SetMetadata(0, about);
            row.SetMetadata(1, path);
        }
        foreach (var (file, line, message) in _lua)
        {
            var row = _problems.CreateItem(root);
            string[] cells = [file.Namespace, $"{LuaFiles.Folder}/{file.Key}:{line}", "", message];
            for (var c = 0; c < cells.Length; c++)
            {
                row.SetText(c, cells[c]);
                row.SetTooltipText(c, c == 3 ? PickList.Wrapped(message) : cells[c]);
            }
            row.SetAutowrapMode(3, TextServer.AutowrapMode.WordSmart);
            row.SetMetadata(0, file.ToString());
            row.SetMetadata(1, line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        foreach (var note in _notes)
        {
            var row = _problems.CreateItem(root);
            string[] cells = ["", "", note.Record.ToString(), $"{note.Path}: {note.Says}"];
            for (var c = 0; c < cells.Length; c++)
            {
                row.SetText(c, cells[c]);
                row.SetTooltipText(c, c == 3 ? PickList.Wrapped($"Worth a look, though the game starts with it. {note.Says}") : cells[c]);
                row.SetCustomColor(c, new Color(1, 1, 1, 0.6f));
            }
            row.SetText(0, "worth a look");
            row.SetAutowrapMode(3, TextServer.AutowrapMode.WordSmart);
            row.SetMetadata(0, note.Record.ToString());
            row.SetMetadata(1, note.Path);
        }
    }

    // As the interpreter says where something is: sample/lua/bounty.lua:24:
    [System.Text.RegularExpressions.GeneratedRegex(@"([a-z0-9_]+)/lua/([\w\-/]+\.lua):(\d+):")]
    private static partial System.Text.RegularExpressions.Regex InLua();

    /// <summary>What's wrong, after the path in the record where that's known and the message doesn't say it.</summary>
    private static string Message(PluginProblem problem) =>
        problem is RecordProblem { Path.Length: > 0 } record ? $"{record.Path}: {record.Message}" : problem.Message;
}
