using HBHT.Core.Flags;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A flag's page: what it means, its journal entry, a derived flag's formula with each input's value,
/// and its own value under the <see cref="EditorGame"/>. A journal entry's page shows its text and
/// its flags. Plain flags can be set and cleared, to see what follows.
/// </summary>
public partial class FlagPanel : VBoxContainer
{
    private static readonly Color Dim = new(0.65f, 0.65f, 0.65f);

    private readonly PluginCatalog _catalog;
    private readonly EditorGame _state;
    private readonly RecordId _id;
    private readonly Action<RecordId> _open;
    private string? _saved;
    private readonly VBoxContainer _body = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly FileDialog _dialog = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenFile,
        Access = FileDialog.AccessEnum.Filesystem,
        Filters = ["*.bs1, *.bs2, *.bs3, *.bs4, *.bs5, *.bs6, *.bs7, *.bs8, *.bs9 ; ares save states"],
        UseNativeDialog = true,
        Title = "A checkpoint: an ares save state of 1.0 or the debug ROM",
    };
    private readonly FileDialog _openSave = SaveDialog(FileDialog.FileModeEnum.OpenFile, "A save to load");
    private readonly FileDialog _saveAs = SaveDialog(FileDialog.FileModeEnum.SaveFile, "Save the game");

    public FlagPanel(PluginCatalog catalog, EditorGame state, RecordId id, Action<RecordId> open)
    {
        (_catalog, _state, _id, _open) = (catalog, state, id, open);
        AddThemeConstantOverride("separation", 8);

        var bar = new HFlowContainer();
        var load = new Button { Text = "Load checkpoint…", TooltipText = "Load a checkpoint's game, and check the network against its flags." };
        var loadSave = new Button { Text = "Load save…", TooltipText = "Load a save's game." };
        var saveAs = new Button { Text = "Save game…", TooltipText = "Save the game as the editor has it, flags, party and all, for the runtime to start from." };
        var newGame = new Button { Text = "New game", TooltipText = "Go back to a new game." };
        bar.AddChild(load);
        bar.AddChild(loadSave);
        bar.AddChild(saveAs);
        bar.AddChild(newGame);
        AddChild(bar);
        AddChild(_body);
        AddChild(_dialog);
        AddChild(_openSave);
        AddChild(_saveAs);

        load.Pressed += () => _dialog.PopupCentered(new Vector2I(800, 500));
        _dialog.FileSelected += path =>
        {
            try
            {
                _state.LoadCheckpoint(path);
            }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                GD.PrintErr(e.ToString());
            }
            Refresh();
        };
        loadSave.Pressed += () => _openSave.PopupCentered(new Vector2I(800, 500));
        _openSave.FileSelected += path =>
        {
            try
            {
                _state.LoadSave(path);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                GD.PrintErr(e.ToString());
            }
            Refresh();
        };
        saveAs.Pressed += () =>
        {
            _saveAs.CurrentFile = _state.Name.Replace(", edited", "", StringComparison.Ordinal) + SaveFile.Extension;
            _saveAs.PopupCentered(new Vector2I(800, 500));
        };
        _saveAs.FileSelected += path =>
        {
            try
            {
                _state.Save(path);
                _saved = $"Saved to {path}.";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _saved = $"Couldn't save to {path}: {e.Message}";
            }
            Refresh();
        };
        newGame.Pressed += () =>
        {
            _state.NewGame();
            Refresh();
        };
        Refresh();
    }

    /// <summary>A file dialog for saves, in the data folder's saves.</summary>
    private static FileDialog SaveDialog(FileDialog.FileModeEnum mode, string title)
    {
        Directory.CreateDirectory(DataPaths.Saves);
        return new FileDialog
        {
            FileMode = mode,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; saves"],
            UseNativeDialog = true,
            Title = title,
            CurrentDir = DataPaths.Saves,
        };
    }

    private void Refresh()
    {
        foreach (var child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        Line($"Values: {_state.Name}.", Dim);
        if (_state.Check is { } check)
            Line(check, Dim);
        if (_saved is { } saved)
        {
            Line(saved, Dim);
            _saved = null;
        }
        if (_id.Type == RecordTypes.Journal)
            ShowJournal();
        else
            ShowFlag();
    }

    private void ShowFlag()
    {
        var network = _state.Network;
        if (!network.TryHandle(_id, out var handle) || _catalog.Plugins.TryGet<FlagRecord>(_id) is not { } flag)
        {
            Line("No plugin defines this flag.");
            return;
        }

        var value = network.Get(handle);
        var heading = $"{(value ? "Set" : "Clear")}{ConsoleNote(handle)}" + (handle is FlagNetwork.False or FlagNetwork.True ? ", always" : "");
        if (!network.IsDerived(handle) && handle > FlagNetwork.True)
        {
            var tick = Tick(_state, _id, heading, this, Refresh);
            tick.TooltipText = "Set or clear it, and see what follows.";
            _body.AddChild(tick);
        }
        else
        {
            Line(heading);
        }
        if (flag.Label is { } label)
            Line(label);

        if (flag.Formula is not { } formula)
        {
            Line($"Plain: scripts, triggers, map objects or the engine set it. A new game starts with it {(flag.Initial ? "set" : "clear")}. The Atlas tab lists what sets and reads it.", Dim);
        }
        else if (formula.Kind == FlagFormulaKind.Check)
        {
            Line(Derived(network, formula));
        }
        else
        {
            Line($"{Derived(network, formula)} Inputs, the first the lowest bit:");
            _body.AddChild(Inputs(formula.Inputs));
        }

        if (flag.Journal is { } journal)
        {
            Line("The journal lists this entry while it's set; turning on adds it, and raises the new-entry flag:");
            Link(journal, _catalog.Plugins.TryGet<JournalRecord>(journal)?.Text ?? "(no such entry)");
        }
    }

    /// <summary>A plain flag's value as a box to tick, which sets or clears it in the editor's game and tells the other pages.</summary>
    /// <param name="page">Whose box it is.</param>
    /// <param name="then">What the page does after.</param>
    internal static CheckBox Tick(EditorGame game, RecordId flag, string text, Node page, Action then)
    {
        var tick = new CheckBox { Text = text, ButtonPressed = game.Network.IsSet(flag) };
        tick.Toggled += on =>
        {
            game.Network.TrySetAndProcess(flag, on);
            game.Edited(page);
            then();
        };
        return tick;
    }

    /// <summary>What a derived flag is worked out from, and what that comes to now.</summary>
    internal static string Derived(FlagNetwork network, FlagFormula formula)
    {
        if (formula.Kind == FlagFormulaKind.Check)
            return $"Derived: {formula.Describe()}. Now {(formula.Check is ScriptOp.Check check && network.Numbers is { } numbers ? numbers(check) : 0)}.";
        var bits = 0;
        for (var i = 0; i < formula.Inputs.Count; i++)
            bits |= network.Get(formula.Inputs[i]) ? 1 << i : 0;
        var count = formula.Inputs.Count(network.Get);
        var now = formula.Kind switch
        {
            FlagFormulaKind.Count => $"{count} set",
            _ when formula.Operation == FlagOperation.Mask || formula.Kind == FlagFormulaKind.Value =>
                $"{bits} (0b{Convert.ToString(bits, 2).PadLeft(formula.Inputs.Count, '0')})",
            _ => $"{count} of {formula.Inputs.Count} set",
        };
        return $"Derived: {formula.Describe()}. Now {now}.";
    }

    private void ShowJournal()
    {
        if (_catalog.Plugins.TryGet<JournalRecord>(_id) is not { } entry)
        {
            Line("No plugin defines this journal entry.");
            return;
        }
        Line(entry.Text);
        var listers = _catalog.ReferencesTo(_id).Select(r => r.From).Where(f => f.Type == RecordTypes.Flag).Distinct().ToList();
        if (listers.Count > 0)
        {
            Line("The journal lists it while this flag is set, and adds it when it turns on:", Dim);
            _body.AddChild(Inputs(listers));
        }
        else
            Line("No flag lists it, so the journal never shows it.", Dim);
    }

    /// <summary>Flags with their values, each opening its page on a double-click.</summary>
    private Tree Inputs(IReadOnlyList<RecordId> flags)
    {
        var tree = new Tree
        {
            Columns = 3,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, Math.Min(flags.Count, 12) * 26 + 8),
            ScrollHorizontalEnabled = false,
        };
        tree.SetColumnExpand(0, false);
        tree.SetColumnCustomMinimumWidth(0, 80);
        tree.SetColumnExpand(1, false);
        tree.SetColumnCustomMinimumWidth(1, 150);
        tree.SetColumnClipContent(2, true);
        var root = tree.CreateItem();
        foreach (var input in flags)
        {
            var row = tree.CreateItem(root);
            var known = _state.Network.TryHandle(input, out var handle);
            row.SetText(0, known ? (_state.Network.Get(handle) ? "set" : "clear") + ConsoleNote(handle) : "?");
            row.SetText(1, input.ToString());
            row.SetMetadata(1, input.ToString());
            row.SetText(2, _catalog.Find(input)?.Summary ?? "");
            row.SetTooltipText(2, _catalog.Find(input)?.Summary ?? "");
        }
        tree.ItemActivated += () =>
        {
            if (tree.GetSelected()?.GetMetadata(1).AsString() is { } text && RecordId.TryParse(text, out var id))
                _open(id);
        };
        return tree;
    }

    /// <summary>A note when the loaded checkpoint's console value differs.</summary>
    private string ConsoleNote(int handle) =>
        _state.Console is { } console && handle < console.Count && console[handle] != _state.Network.Peek(handle)
            ? $" (the console has it {(console[handle] ? "set" : "clear")})"
            : "";

    private void Line(string text, Color? color = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        if (color is { } c)
            label.AddThemeColorOverride("font_color", c);
        _body.AddChild(label);
    }

    private void Link(RecordId id, string text)
    {
        var button = new Button
        {
            Text = $"{id}: {text}",
            TooltipText = "Open it.",
            Flat = true,
            Alignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        button.Pressed += () => _open(id);
        _body.AddChild(button);
    }
}
