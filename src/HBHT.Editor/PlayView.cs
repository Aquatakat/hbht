using System.Text.RegularExpressions;
using HBHT.Core.Playtest;
using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>What the game being tried says: a script's or a Lua handler's mistakes and whatever else it warns of. Activating one opens the record it names.</summary>
public partial class PlayView : VBoxContainer
{
    // One that's said at every step shouldn't fill the window's memory.
    private const int Most = 200;

    private readonly Label _state = new() { Text = "The game hasn't been played since the editor opened. Ctrl+F5 plays it, and so does Play here on a map's menu.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Tree _said = new() { HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Dictionary<PlaytestMessage, (TreeItem Row, int Times)> _rows = [];

    public PlayView()
    {
        AddThemeConstantOverride("separation", 6);
        _said.ItemActivated += () =>
        {
            if (_said.GetSelected() is { } row && RecordId.TryParse(row.GetMetadata(0).AsString(), out var id))
                Callable.From(() => Opened?.Invoke(id)).CallDeferred();
        };
        AddChild(_state);
        AddChild(_said);
    }

    /// <summary>A message that names a record was double-clicked.</summary>
    public event Action<RecordId>? Opened;

    /// <summary>How many different things the game has said.</summary>
    public int Count => _rows.Count;

    /// <summary>Says what's being played, or that it has ended.</summary>
    public void Show(string state) => _state.Text = state;

    /// <summary>Forgets what the last game said, as another starts.</summary>
    public void Clear()
    {
        _rows.Clear();
        _said.Clear();
        _said.CreateItem();
    }

    public void Add(PlaytestMessage message)
    {
        if (_rows.TryGetValue(message, out var known))
        {
            _rows[message] = known with { Times = known.Times + 1 };
            known.Row.SetText(0, $"{message.Text} (× {known.Times + 1:N0})");
            return;
        }
        if (_rows.Count >= Most)
            return;
        var row = _said.CreateItem(_said.GetRoot());
        row.SetText(0, message.Text);
        row.SetAutowrapMode(0, TextServer.AutowrapMode.WordSmart);
        row.SetMetadata(0, RecordNamed().Match(message.Text) is { Success: true } named ? named.Value : "");
        if (message.IsError)
            row.SetCustomColor(0, new Color(1, 0.65f, 0.4f));
        _rows[message] = (row, 1);
    }

    /// <summary>A record's ID in what's said, without the full stop after it.</summary>
    [GeneratedRegex(@"\b[a-z0-9_]+:[a-z]+/[A-Za-z0-9_:/]+")]
    private static partial Regex RecordNamed();
}
