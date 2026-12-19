using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// What's open: opening, saving and closing a mod, undoing, and showing what each change to the session changed.
public partial class RecordBrowser
{
    private FileDialog? _folderDialog;
    private bool _asking;

    // ---- Opening ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens a plugins folder to browse everything installed, or with <paramref name="mod"/>, that mod of its. Where the runtime refuses a mod with
    /// mistakes in it, this shows everything that could be loaded, and lists what's wrong on the Problems tab.
    /// </summary>
    public async Task LoadAsync(string pluginsDirectory, string? mod = null)
    {
        _pluginsDirectory = pluginsDirectory;
        Forget();
        if (!File.Exists(Path.Combine(pluginsDirectory, BasePlugin.Folder, PluginManifest.FileName)))
        {
            Say($"No {BasePlugin.Folder} in {pluginsDirectory}. Import a ROM to make one.");
            return;
        }
        // Out of date: the game refuses it, so the editor shows the same words and waits for an import.
        if (BasePlugin.Diagnose(pluginsDirectory) is { } problem)
        {
            Say($"{problem}\nOr press File, Import ROM… here.");
            return;
        }
        if (mod is not null)
        {
            try
            {
                await OpenAsync(() => ModSession.Open(pluginsDirectory, mod));
                return;
            }
            catch (ModEditException e)
            {
                GD.PrintErr(e.Message);
                await Report(OpenAsync(() => ModSession.Browse(pluginsDirectory)));
                Say(e.Message);
                return;
            }
        }
        await Report(OpenAsync(() => ModSession.Browse(pluginsDirectory)));
    }

    /// <summary>
    /// Opens a session in place of the one that's open. The record that's open and the history stay, where they're there, since it's the same
    /// plugins folder. What can't be opened throws, with the old one still open.
    /// </summary>
    private async Task OpenAsync(Func<ModSession> open)
    {
        Say($"Loading {_pluginsDirectory}…");
        var generation = ++_generation;
        EditorState state;
        try
        {
            state = await EditorState.OpenAsync(open);
        }
        catch
        {
            Say("");
            throw;
        }
        if (generation != _generation)
        {
            state.Dispose();
            return;
        }
        var (record, history, position) = (_current, _history.ToList(), _position);
        Forget();
        _state = state;
        state.Changed += OnChanged;
        (_catalog, _quests) = (state.Catalog, state.Session.Quests);
        Say("");
        _model.Plugins = state.Plugins;
        ShowTypes();
        Populate();
        ShowProblems();
        ShowNothing(Introduction(state));
        // A tab picked on the command line stays.
        if (!state.Session.Check.Report.IsClean && _tabs.CurrentTab == PreviewTab)
            _tabs.CurrentTab = ProblemsTab;
        if (record is { } id && state.Catalog.Find(id) is not null)
        {
            _history.AddRange(history);
            _position = position;
            Go(id);
        }
    }

    /// <summary>Shows nothing, and lets go of what's open.</summary>
    private void Forget()
    {
        // Whatever is still being opened comes too late.
        _generation++;
        _map.Clear();
        _model.Clear();
        _state?.Dispose();
        (_state, _catalog, _quests, _current, _position, _previewed) = (null, null, null, null, -1, null);
        _history.Clear();
        _json.Forget();
        UpdateHistoryButtons();
        Populate();
        ShowProblems();
        ShowNothing("");
    }

    private static string Introduction(EditorState state)
    {
        var lines = new List<string>();
        var report = state.Session.Check.Report;
        if (!report.IsClean)
            lines.Add($"{report.Count:N0} {(report.Count == 1 ? "problem" : "problems")} in the plugins, on the Problems tab. The game refuses to load them; the editor shows what it could load.");
        if (state.GameNote is { } note)
            lines.Add(note);
        lines.Add(Welcome(state.Catalog));
        return string.Join('\n', lines);
    }

    /// <summary>Completes once what's worked out behind the last change is done and shown, for scripts.</summary>
    public async Task SettledAsync()
    {
        while (_state is { } state && !state.Behind.IsCompleted)
            await state.Behind;
        await _showing;
    }

    // ---- What changed ----------------------------------------------------------------------------------------------------

    private void OnChanged(SessionChange change)
    {
        if (_state is not { } state)
            return;
        ShowBar();
        if (change.Event == SessionEvent.Saved)
            return;
        ShowProblems();
        if (change.Event == SessionEvent.CaughtUp)
        {
            if (_quests != state.Session.Quests)
            {
                _quests = state.Session.Quests;
                ShowAtlas(followsEdit: true);
            }
            return;
        }
        var before = _catalog;
        _catalog = state.Catalog;
        ShowRows(before, change);
        // Undoing an edit somewhere else goes there, to show what it did.
        if (change.Event is SessionEvent.Undone or SessionEvent.Redone && change.Records.Count > 0 && !change.Everything && !change.Records.Any(IsOpen))
        {
            var changed = change.Records[0];
            Navigate(changed.Type == RecordTypes.Chunk && before is not null && MapObjects.OnlyChanged(before.Plugins, state.Plugins, changed) is { } one ? one : changed);
        }
        else if (_current is { } current)
            _showing = Report(ShowAsync(current, followsEdit: true));
        var said = change.Event switch
        {
            SessionEvent.Undone => $"Undid: {change.What}.",
            SessionEvent.Redone => $"Redid: {change.What}.",
            SessionEvent.Refreshed => "Read what changed in the mod's folder.",
            _ => "",
        };
        Say($"{said} {state.GameNote}".Trim());
    }

    /// <summary>Whether a record that changed is the one open, or the chunk its object is in.</summary>
    private bool IsOpen(RecordId changed) => _current is { } current && (current == changed || current.Type == RecordTypes.MapObject && ChunkRecord.ChunkOf(current) == changed);

    /// <summary>Brings the list up to the catalog after an edit: only the lines that changed are touched, so it stays where it's scrolled to.</summary>
    private void ShowRows(PluginCatalog? before, SessionChange change)
    {
        if (_catalog is not { } catalog)
            return;
        // A search through scripts' text goes by the atlas, so what it finds may be others now.
        if (before is null || change.Everything || _search.Text.Trim().Length >= 3 && change.Records.Any(r => r.Type == RecordTypes.Script))
        {
            ShowTypes();
            Populate();
            return;
        }
        var (type, search) = (PickedType, _search.Text.Trim());
        var counted = before.Entries.Count != catalog.Entries.Count;
        foreach (var gone in before.Entries.Where(e => catalog.Find(e.Id) is null))
            TakeOut(gone.Id);
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            if (before.Find(entry.Id) is { } was)
            {
                if (ReferenceEquals(was, entry))
                    continue;
            }
            else
            {
                counted = true;
            }
            if (type is not null && entry.Id.Type != type || !Matches(entry, search))
            {
                TakeOut(entry.Id);
                continue;
            }
            if (!_rows.TryGetValue(entry.Id, out var row))
            {
                _rows[entry.Id] = row = _list.CreateItem(_list.GetRoot());
                if (catalog.Entries.Skip(i + 1).Select(e => _rows.GetValueOrDefault(e.Id)).FirstOrDefault(r => r is not null) is { } next)
                    row.MoveBefore(next);
            }
            Write(row, entry);
        }
        if (counted)
            ShowTypes();
        ShowCount();

        void TakeOut(RecordId id)
        {
            if (_rows.Remove(id, out var row))
                row.Free();
        }
    }

    private string? PickedType => _types.GetSelectedId() is > 0 and var t && t <= _typeNames.Count ? _typeNames[t - 1] : null;

    /// <summary>Lists the types with how many there are of each, the one picked still picked.</summary>
    private void ShowTypes()
    {
        var picked = PickedType;
        _typeNames.Clear();
        _types.Clear();
        _types.AddItem("All types", 0);
        foreach (var type in (_catalog?.Entries ?? []).CountBy(e => e.Id.Type))
        {
            _typeNames.Add(type.Key);
            _types.AddItem($"{type.Key} ({type.Value:N0})", _typeNames.Count);
            if (type.Key == picked)
                _types.Select(_typeNames.Count);
        }
    }

    /// <summary>Lists what's wrong on the Problems tab, which is there while a mod's open, and otherwise only when something is.</summary>
    private void ShowProblems()
    {
        var check = _state?.Session.Check;
        _problems.Show(check);
        var hidden = _state?.Session.Mod is null && check is null or { Report.IsClean: true };
        if (hidden && _tabs.CurrentTab == ProblemsTab)
            _tabs.CurrentTab = PreviewTab;
        _tabs.SetTabHidden(ProblemsTab, hidden);
        _tabs.SetTabTitle(ProblemsTab, check is null or { Report.Count: 0 } ? Problems : $"{Problems} ({check.Report.Count:N0})");
    }

    private void ShowBar()
    {
        var session = _state?.Session;
        var mod = session?.Mod;
        var remove = mod is not null && _current is { } id && id.Type != RecordTypes.MapObject && mod.FilesOf(id).Count > 0
            ? id.Namespace == mod.Id ? $"Remove {id}" : $"Take out the changes to {id}" : null;
        _bar.Show(session, remove);
        if (IsInsideTree())
            GetWindow().Title = mod is null ? "HBHT Editor" : $"{mod.Manifest.Name}{(session!.HasUnsaved ? " *" : "")} - HBHT Editor";
    }

    // ---- The menus -------------------------------------------------------------------------------------------------------

    private void Choose(ModBar.Command command)
    {
        // One question at a time, as the keys still come through while one's being asked.
        if (!_asking)
            _ = Report(DoAsync(command));
    }

    private async Task DoAsync(ModBar.Command command)
    {
        var session = _state?.Session;
        switch (command)
        {
            case ModBar.Command.New when await MayLeaveAsync():
                ModDialogs.NewMod(this, _pluginsDirectory, manifest => OpenAsync(() => ModSession.New(_pluginsDirectory, manifest)));
                break;
            case ModBar.Command.Open when await MayLeaveAsync():
                ModDialogs.OpenMod(this, _pluginsDirectory, id => OpenAsync(() => ModSession.Open(_pluginsDirectory, id)));
                break;
            case ModBar.Command.Close when await MayLeaveAsync():
                await OpenAsync(() => ModSession.Browse(_pluginsDirectory));
                break;
            case ModBar.Command.Folder when await MayLeaveAsync():
                PickFolder();
                break;
            case ModBar.Command.Import when await MayLeaveAsync():
                ShowImport();
                break;
            case ModBar.Command.Save:
                await SaveAsync();
                break;
            case ModBar.Command.Undo:
                session?.Undo();
                break;
            case ModBar.Command.Redo:
                session?.Redo();
                break;
            case ModBar.Command.NewRecord when session?.Mod is { } mod:
                ModDialogs.NewRecord(this, mod.Id, _current, (id, from) =>
                {
                    session.Create(id, from);
                    _tabs.CurrentTab = JsonTab;
                    Navigate(id);
                });
                break;
            case ModBar.Command.Remove when _current is { } current:
                session?.Remove(current);
                break;
        }
    }

    /// <summary>Saves the mod. Returns whether it was, or had nothing to save.</summary>
    private async Task<bool> SaveAsync()
    {
        if (_state?.Session is not { HasUnsaved: true } session)
            return true;
        for (; ; )
        {
            try
            {
                var files = session.Save();
                Say($"Saved {string.Join(", ", files)}."
                    + (_json.Unapplied.Count > 0 ? $"\nWhat's typed on the JSON tab of {string.Join(", ", _json.Unapplied)} isn't applied, so it isn't saved." : ""));
                return true;
            }
            catch (ModEditException e) when (e.ChangedOnDisk.Count > 0)
            {
                if (!await CheckFilesAsync())
                    return false;
            }
            catch (ModEditException e)
            {
                await AskAsync("Not saved", e.Message, "OK");
                return false;
            }
        }
    }

    /// <summary>
    /// Whether what's open may be left, for another mod or to quit: at once with nothing to lose, else as the author answers. Saving is one of the answers.
    /// </summary>
    public async Task<bool> MayLeaveAsync()
    {
        if (_asking)
            return false;
        if (_state?.Session is not { Mod: { } mod } session)
            return true;
        var typed = _json.Unapplied.Count == 0 ? "" : $"What's typed on the JSON tab of {string.Join(", ", _json.Unapplied)} isn't applied, and would be lost.";
        if (!session.HasUnsaved)
            return typed.Length == 0 || await AskAsync("Typing not applied", typed, "Go back", "Lose it") == "Lose it";
        return await AskAsync("Unsaved changes", $"{mod.Manifest.Name} has changes that aren't saved.{(typed.Length == 0 ? "" : $" {typed}")}", "Save", "Don't save") switch
        {
            "Save" => await SaveAsync(),
            "Don't save" => true,
            _ => false,
        };
    }

    private async Task<string?> AskAsync(string title, string question, params string[] answers)
    {
        _asking = true;
        try
        {
            return await ModDialogs.Ask(this, title, question, answers);
        }
        finally
        {
            _asking = false;
        }
    }

    // ---- The disk --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads what something else changed in the mod's folder, as the window comes back to the front. Where a file has edits here too, the author
    /// chooses. Returns whether nothing is left undecided.
    /// </summary>
    private async Task<bool> CheckFilesAsync()
    {
        if (_state?.Session is not { Mod: not null } session)
            return true;
        IReadOnlyList<string> both;
        try
        {
            both = session.Refresh();
        }
        catch (ModEditException e)
        {
            Say(e.Message);
            return false;
        }
        if (both.Count == 0)
            return true;
        var answer = await AskAsync("Changed outside the editor",
            $"{string.Join(", ", both)} {(both.Count == 1 ? "has" : "have")} been changed by something else, and {(both.Count == 1 ? "has" : "have")} changes here that aren't saved. "
            + "Keeping yours writes over the other ones when you save. Taking the other ones loses yours, and what came before can't be undone.",
            "Keep my changes", "Take the other ones");
        if (answer is null || _state?.Session != session)
            return false;
        try
        {
            session.Settle(both, keepEdits: answer == "Keep my changes");
            return true;
        }
        catch (ModEditException e)
        {
            Say(e.Message);
            return false;
        }
    }

    /// <summary>The window came back to the front: something may have changed the mod's files meanwhile.</summary>
    private void OnFocusIn()
    {
        if (!_asking)
            _ = Report(CheckFilesAsync());
    }

    private void PickFolder()
    {
        if (_folderDialog is null)
        {
            _folderDialog = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenDir,
                Access = FileDialog.AccessEnum.Filesystem,
                UseNativeDialog = true,
                Title = "The plugins folder, which holds aidyn.base",
            };
            _folderDialog.DirSelected += dir =>
            {
                // Picking aidyn.base itself means the folder it's in.
                if (string.Equals(Path.GetFileName(dir.TrimEnd('/', '\\')), BasePlugin.Folder, StringComparison.OrdinalIgnoreCase))
                    dir = Path.GetDirectoryName(dir.TrimEnd('/', '\\'))!;
                _ = Report(LoadAsync(dir));
            };
            AddChild(_folderDialog);
        }
        _folderDialog.CurrentDir = _pluginsDirectory;
        _folderDialog.PopupCentered(new Vector2I(800, 500));
    }

    /// <summary>The import page in a window, into the plugins folder shown, which is loaded again once it's imported.</summary>
    private void ShowImport()
    {
        var page = new ImportPage(_pluginsDirectory, play: null);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "top", "right", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 16);
        margin.AddChild(page);
        var window = new Window { Title = "Import a ROM", Exclusive = true, Transient = true, WrapControls = true };
        window.AddChild(margin);
        // Not while the importer runs.
        window.CloseRequested += () =>
        {
            if (!page.Busy)
                window.QueueFree();
        };
        page.Imported += () =>
        {
            window.QueueFree();
            _ = Report(LoadAsync(_pluginsDirectory));
        };
        AddChild(window);
        window.PopupCentered();
    }

    /// <summary>The keys the menus don't show: redo's other ones.</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, CtrlPressed: true, ShiftPressed: true, Keycode: Key.Z } || !IsVisibleInTree())
            return;
        Choose(ModBar.Command.Redo);
        GetViewport().SetInputAsHandled();
    }
}
