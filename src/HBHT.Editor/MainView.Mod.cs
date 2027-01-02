using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// What's open: opening, saving and closing a mod, undoing, and showing what each change to the session changed.
public partial class MainView
{
    private FileDialog? _folderDialog;
    private bool _asking;

    // ---- Opening ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens a plugins folder to browse everything installed, or with <paramref name="mod"/>, that mod of its. Where the runtime refuses a mod with
    /// mistakes in it, this shows everything that could be loaded, and lists what's wrong in the Problems panel.
    /// </summary>
    public async Task LoadAsync(string pluginsDirectory, string? mod = null)
    {
        // Its tabs are kept beside the folder it's in, before that's another.
        Forget("");
        _pluginsDirectory = pluginsDirectory;
        if (!File.Exists(Path.Combine(pluginsDirectory, BasePlugin.Folder, PluginManifest.FileName)))
        {
            Forget($"No {BasePlugin.Folder} in {pluginsDirectory}. Import a ROM to make one.");
            return;
        }
        // Out of date: the game refuses it, so the editor shows the same words and waits for an import.
        if (BasePlugin.Diagnose(pluginsDirectory) is { } problem)
        {
            Forget($"{problem}\nOr press File, Import ROM… here.");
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
    /// Opens a session in place of the one that's open. The tabs stay, where their records are there, or are those the mod was left with. What can't be opened throws,
    /// with the old one still open.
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
        KeepLayout();
        Let(go: false);
        _state = state;
        if (RemembersLayout && state.Session.Mod is { } opened)
            state.Spots = new StageSpots(SpotsFile(opened.Id));
        state.Changed += OnChanged;
        Say(state.GameNote ?? "");
        _pictures.Follow(state.Catalog, _pluginsDirectory);
        TakeListChoices();
        _list.Show(state.Catalog, state.Session.Quests);
        _dock.Show(state);
        // What's wrong is shown as the plugins load, but for a panel picked on the command line.
        if (!state.Session.Check.Report.IsClean && _dock.Open is null)
            _dock.Open = ModBar.Command.Problems;
        else if (state.Session.Mod is null && _dock.Open == ModBar.Command.Changes)
            _dock.Open = null;
        Workspace.Show(state, Welcome(state));
        if (RemembersLayout && KeptLayout() is { } kept)
            Workspace.Restore(kept);
        ShowBar();
    }

    /// <summary>Shows nothing but what there is to say, and lets go of what's open.</summary>
    private void Forget(string text)
    {
        KeepLayout();
        Let(go: true);
        Say("");
        _pictures.Follow(null, _pluginsDirectory);
        _list.Show(null, null);
        _dock.Show(null);
        _dock.Open = null;
        Workspace.Show(null, text);
        ShowBar();
    }

    /// <summary>Lets go of the state, and with <paramref name="go"/>, of the tabs.</summary>
    private void Let(bool go)
    {
        // Whatever is still being opened comes too late.
        _generation++;
        // The game is of what was open.
        StopPlaying();
        _playedAt = null;
        Workspace.Typed.Clear();
        Workspace.TypedFields.Clear();
        if (go)
            Workspace.Layout.Clear();
        var state = _state;
        _state = null;
        // The pages go first, as they draw with its models.
        Workspace.Show(null, "");
        state?.Dispose();
    }

    private static string Welcome(EditorState state)
    {
        var plugins = string.Join(", ", state.Plugins.Plugins.Select(p =>
            p.Manifest.Id == RecordId.BaseNamespace && p.Manifest.Import is { } import ? $"{p.Manifest.Id} ({p.Manifest.Name}, imported from {import.Describe()} by importer {import.Importer}, " +
                $"{((import.Options ?? ImportOptions.Default).FixMushroom ? "the mushroom fixed" : "the mushroom not fixed")}, " +
                $"{((import.Options ?? ImportOptions.Default).WeldSeams ? "the seams welded" : "the seams not welded")})" : p.Manifest.Id));
        var conflicts = state.Plugins.Conflicts.Count();
        var lines = new List<string> { $"Loaded {plugins}." };
        if (conflicts > 0)
            lines.Add($"{conflicts:N0} {(conflicts == 1 ? "field or asset is" : "fields and assets are")} changed by more than one plugin (hbht-cli conflicts lists them).");
        if (state.Session.Check.Report is { IsClean: false } report)
            lines.Add($"{report.Count:N0} {(report.Count == 1 ? "problem" : "problems")} in the plugins, listed below. The game refuses to load them; the editor shows what it could load.");
        lines.Add("Choose a record in the list, or type an ID such as aidyn:mapset/0 over it and press Enter.");
        return string.Join('\n', lines);
    }

    // ---- Where everything was --------------------------------------------------------------------------------------------

    /// <summary>Whether tabs come back as a mod is opened, and are noted as it's left. Off for a run that a script starts, so that it always shows the same.</summary>
    public bool RemembersLayout { get; set; }

    private static readonly JsonSerializerOptions LayoutFormat = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The file with a mod's layout: in the data folder, beside the plugins folder, as it's no part of the mod.</summary>
    private string LayoutFile(string mod) => Path.Combine(DataPaths.Beside(_pluginsDirectory), "editor", $"{mod}.json");

    /// <summary>The file with where a mod's cut-scenes are tried, beside its layout. No mod's ID has a hyphen, so it's none's layout.</summary>
    private string SpotsFile(string mod) => Path.Combine(DataPaths.Beside(_pluginsDirectory), "editor", $"{mod}-scenes.json");

    /// <summary>The file with how the list is shown, whatever mod is open. No mod's ID has a hyphen, so none has its layout there.</summary>
    private string ListFile => Path.Combine(DataPaths.Beside(_pluginsDirectory), "editor", "list-view.json");

    private void KeepListChoices()
    {
        if (!RemembersLayout)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ListFile)!);
            File.WriteAllText(ListFile, JsonSerializer.Serialize(_list.Choices, LayoutFormat));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It's only how a list looks.
            GD.PrintErr($"How the list is shown couldn't be kept: {e.Message}");
        }
    }

    private void TakeListChoices()
    {
        if (!RemembersLayout || !File.Exists(ListFile))
            return;
        try
        {
            if (JsonSerializer.Deserialize<RecordList.ListChoices>(File.ReadAllText(ListFile), LayoutFormat) is { AsRows: not null } choices)
                _list.Choices = choices;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PrintErr($"How the list was shown couldn't be read: {e.Message}");
        }
    }

    /// <summary>Notes which tabs are open in the mod that's open, for when it's opened again.</summary>
    private void KeepLayout()
    {
        if (!RemembersLayout || _state?.Session is not { Mod: { } mod } || !Directory.Exists(mod.Directory))
            return;
        var file = LayoutFile(mod.Id);
        try
        {
            if (Workspace.Save() is { } layout)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, JsonSerializer.Serialize(layout, LayoutFormat));
            }
            else
            {
                File.Delete(file);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing's lost but which tabs were open.
            GD.PrintErr($"Couldn't note the open tabs: {e.Message}");
        }
    }

    /// <summary>The program is quitting, with nothing left to ask.</summary>
    public void Leave()
    {
        KeepLayout();
        _plays++;
        StopPlaying();
        _closing.Wait(TimeSpan.FromSeconds(10));
    }

    private SavedWorkspace? KeptLayout()
    {
        if (_state?.Session.Mod is not { } mod || LayoutFile(mod.Id) is var file && !File.Exists(file))
            return null;
        try
        {
            return JsonSerializer.Deserialize<SavedWorkspace>(File.ReadAllText(file), LayoutFormat);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"Couldn't read which tabs were open: {e.Message}");
            return null;
        }
    }

    /// <summary>Completes once what's worked out behind the last change is done and shown, for scripts.</summary>
    public async Task SettledAsync()
    {
        while (_state is { } state && !state.Behind.IsCompleted)
            await state.Behind;
        await Workspace.SettledAsync();
        // A cut-scene's line is played to behind its page, and a cinematic's shot read, once the page is in sight, which one that was just opened is a frame later.
        await CommandLine.Frames(this, 2);
        while (Page<GraphPage>()?.Script is { Stage.IsWorking: true } || Page<TimelinePage>()?.View is { IsWorking: true })
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // ---- What changed ----------------------------------------------------------------------------------------------------

    private void OnChanged(SessionChange change)
    {
        if (_state is not { } state)
            return;
        ShowBar();
        if (change.Event == SessionEvent.Saved)
            return;
        var before = _list.Catalog;
        if (change.Renamed is { } renamed && _playedAt is { } spot && renamed.For(spot.Set.Id) is { } set && state.Plugins.TryGet<MapSetRecord>(set) is { } its)
            _playedAt = spot with { Set = its };
        if (change.Event == SessionEvent.CaughtUp)
            _list.Follow(state.Session.Quests);
        else
        {
            _pictures.Follow(state.Catalog, _pluginsDirectory);
            _list.Follow(state.Catalog, change);
        }
        _dock.Show(state);
        Workspace.Follow(change);
        if (change.Event == SessionEvent.CaughtUp || Workspace.IsTakingLua)
            return;
        // What's been renamed is there only by the ID it has now.
        var changes = change.Renamed is { } gone ? [.. change.Records.Where(r => !gone.All.ContainsKey(r) || state.Catalog.Find(r) is not null)] : change.Records;
        // Undoing an edit goes to what it changed, unless some of that is in sight, as a stage's marks and the shots of a cinematic are.
        if (change.Event is SessionEvent.Undone or SessionEvent.Redone && changes.Count > 0 && !change.Everything && !changes.Any(r => Workspace.IsInSight(r) || Workspace.IsShotInSight(r)
            || r.Type == RecordTypes.Chunk && Workspace.IsStageInSight(r) && before is not null && MapObjects.OnlyMarksChanged(before.Plugins, state.Plugins, r)))
        {
            var changed = changes.FirstOrDefault(r => Workspace.Layout.Find(r) is not null, changes[0]);
            _ = Report(Workspace.Open(changed.Type == RecordTypes.Chunk && before is not null && MapObjects.OnlyChanged(before.Plugins, state.Plugins, changed) is { } one ? one : changed,
                OpenIn.Reusable, Workspace.Layout.ActiveWindow.IsMain ? null : Workspace.Active));
        }
        var said = change.Event switch
        {
            SessionEvent.Undone => $"Undid: {change.What}.",
            SessionEvent.Redone => $"Redid: {change.What}.",
            SessionEvent.Refreshed => change.What is { } outside ? $"{outside}." : "",
            _ => "",
        };
        Say($"{said} {state.GameNote}".Trim());
    }

    private void ShowBar()
    {
        var session = _state?.Session;
        var mod = session?.Mod;
        var remove = mod is not null && Workspace.Record is { Type: RecordTypes.Lua } lua ? lua.Namespace == mod.Id && session!.Catalog.Find(lua) is not null ? $"Remove {lua.Key}" : null
            : mod is not null && Workspace.Record is { } asset && AssetCheck.ExtensionOf(asset.Type) is not null
            ? session!.ChangeTo(asset) is { Kind: var kind } ? kind == ChangeKind.Added ? $"Remove {asset}" : $"Take out the file for {asset}" : null
            : mod is not null && Workspace.Record is { } id && id.Type != RecordTypes.MapObject && mod.FilesOf(id).Count > 0
            ? id.Namespace == mod.Id ? $"Remove {id}" : $"Take out the changes to {id}" : null;
        var copy = mod is not null && Workspace.Record is { } open && RecordTypes.TryInfo(open.Type) is { Class: not null, Singleton: false } && session!.Plugins.Contains(open) ? $"Copy {PluginCatalog.Truncate(RecordNames.Of(session.Catalog, open), 40)}…" : null;
        if (mod is not null && Workspace.Record is { Type: RecordTypes.Lua } file && session!.Catalog.Find(file) is not null)
            copy = $"Copy {file.Key}…";
        _bar.Show(session, remove, copy, session is not null && Workspace.Record is { } its && RecordRename.IsFor(session, its), Workspace.Layout.ActiveTab is not null, _state?.WrongInLua.Count ?? 0, _state?.Notes.Count ?? 0, Workspace.Record is { } shown && TakesFile(shown), Workspace.Record is { } modelled && HasModel(modelled));
        _bar.ShowPlay(_playedAt is not null, _run is not null);
        _bar.ShowView(Workspace.CanGoBack, Workspace.CanGoForward, _dock.Open);
        if (IsInsideTree())
            GetWindow().Title = mod is null ? "HBHT Editor" : $"{mod.Manifest.Name}{(session!.HasUnsaved ? " *" : "")} - HBHT Editor";
    }

    // ---- The menus -------------------------------------------------------------------------------------------------------

    private void Choose(ModBar.Command command)
    {
        // One question at a time, as the keys still come through while one's being asked.
        if (_asking || ModDialogs.BringUp())
            return;
        // What's being typed counts: it's saved with the rest, and it's what Undo takes back.
        CommitTyping();
        _ = Report(DoAsync(command));
    }

    private async Task DoAsync(ModBar.Command command)
    {
        var session = _state?.Session;
        switch (command)
        {
            case ModBar.Command.New when await MayLeaveAsync():
                ModDialogs.NewMod(InUse, _pluginsDirectory, manifest => OpenAsync(() => ModSession.New(_pluginsDirectory, manifest)));
                break;
            case ModBar.Command.Open when await MayLeaveAsync():
                ModDialogs.OpenMod(InUse, _pluginsDirectory, id => OpenAsync(() => ModSession.Open(_pluginsDirectory, id)));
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
                if (session?.HasUnsaved == true)
                    await SaveAsync();
                else
                    Say($"Everything's saved.{NotSaved()}");
                break;
            case ModBar.Command.Package when session?.Mod is not null:
                await PackageAsync(session);
                break;
            case ModBar.Command.Undo:
                session?.Undo();
                break;
            case ModBar.Command.Redo:
                session?.Redo();
                break;
            case ModBar.Command.NewLua:
                NewLua(null);
                break;
            case ModBar.Command.NewRecord:
                NewRecord(Workspace.Record is { Type: not RecordTypes.Lua } here ? here.Type : _list.PickedType, null);
                break;
            case ModBar.Command.CopyRecord when Workspace.Record is { } copied:
                NewRecord(copied.Type, copied);
                break;
            case ModBar.Command.Rename when Workspace.Record is { } renamed:
                Rename(renamed);
                break;
            case ModBar.Command.BringIn:
                PickFiles(null);
                break;
            case ModBar.Command.ReplaceFile when Workspace.Record is { } replaced && TakesFile(replaced):
                PickFiles(replaced);
                break;
            case ModBar.Command.WriteOut when Workspace.Record is { } written:
                PickWhereToWrite(written);
                break;
            case ModBar.Command.Remove when Workspace.Record is { } current:
                var callers = session is not null && current.Type == RecordTypes.Lua ? LuaCaller.Of(session.Catalog, current).Count + MenuLuaUses.Of(session.Catalog, current).Count : 0;
                session?.Remove(current);
                if (callers > 0)
                    Say($"Took out {current.Key}, which {(callers == 1 ? "something still calls" : $"{callers} things still call")}: the Problems panel says what. Undo brings it back.");
                break;
            case ModBar.Command.Find:
                _list.Find();
                break;
            case ModBar.Command.Back or ModBar.Command.Forward:
                Workspace.Go(command == ModBar.Command.Back ? -1 : 1);
                break;
            case ModBar.Command.CloseTab:
                Workspace.CloseActive();
                break;
            case ModBar.Command.NextTab or ModBar.Command.PreviousTab:
                Workspace.Next(command == ModBar.Command.NextTab ? 1 : -1);
                break;
            case ModBar.Command.SplitRight or ModBar.Command.SplitDown:
                Workspace.SplitActive(command == ModBar.Command.SplitRight ? Side.Right : Side.Bottom);
                break;
            case ModBar.Command.NextGroup:
                Workspace.NextGroup(1);
                break;
            case ModBar.Command.TearOff:
                Workspace.TearOffActive();
                break;
            case ModBar.Command.Play:
                await PlayAsync(PlayFrom.Game);
                break;
            case ModBar.Command.PlayAgain when _playedAt is { } again:
                await PlayAsync(PlayFrom.Spot, again);
                break;
            case ModBar.Command.PlayNewGame:
                await PlayAsync(PlayFrom.NewGame);
                break;
            case ModBar.Command.StopPlaying:
                StopPlaying();
                break;
            case ModBar.Command.Changes or ModBar.Command.Problems or ModBar.Command.Details or ModBar.Command.GameSaid:
                OpenPanel(_dock.Open == command ? null : command);
                if (_dock.Open == ModBar.Command.Details)
                    _dock.Details.Start();
                break;
            case >= ModBar.Command.Page:
                Workspace.ShowPage(command - ModBar.Command.Page);
                break;
        }
    }

    /// <summary>Asks what to call a new Lua file, or a copy of one, makes it and opens it to write in.</summary>
    private void NewLua(RecordId? copied)
    {
        if (_state?.Session is not { Mod: not null } session)
        {
            Say("Open a mod, or make one, to add Lua to it.");
            return;
        }
        var from = Workspace.Layout.ActiveWindow.IsMain ? null : Workspace.Active;
        ModDialogs.NewLua(InUse, session, copied, path =>
        {
            var file = LuaEdits.Make(session, path, copied);
            _ = Report(Workspace.OpenAt(file, "", OpenIn.Kept, from));
        });
    }

    /// <summary>Asks what to call a new record, of a type or a copy of another, makes it and opens it to fill in.</summary>
    private void NewRecord(string? type, RecordId? copied)
    {
        if ((copied?.Type ?? type) == RecordTypes.Lua)
        {
            NewLua(copied);
            return;
        }
        if (_state?.Session is not { Mod: not null } session)
        {
            Say("Open a mod, or make one, to add a record to it.");
            return;
        }
        var from = Workspace.Layout.ActiveWindow.IsMain ? null : Workspace.Active;
        ModDialogs.NewRecord(InUse, session, type, copied, (id, original, name, mode, menu) =>
        {
            session.Create(id, original, name, mode: mode, menu: menu);
            // A script is written on its own page, from its first line, and a cinematic or a menu put together on its.
            _ = Report(Workspace.Open(id, OpenIn.Kept, from, id.Type is RecordTypes.Script or RecordTypes.Cinematic or RecordTypes.Menu ? PageSlot.Preview : PageSlot.Fields));
        });
    }

    /// <summary>Asks for another ID for one of the mod's own, a record, an asset, a map object or a Lua file, and gives it that, with all that names it.</summary>
    private void Rename(RecordId id)
    {
        if (_asking || ModDialogs.BringUp())
            return;
        CommitTyping();
        if (_state?.Session is { Mod: not null } session)
            ModDialogs.RenameRecord(InUse, session, id, done => Say($"{session.Mod!.Undoable}. {done.Facts.Changed}{string.Concat(done.Facts.LeftBehind.Select(l => $"\n{l}"))}"));
    }

    private void CommitTyping()
    {
        Workspace.CommitTyping();
        _dock.Details.CommitTyping();
    }

    /// <summary>The fields with something typed in them that was refused, once what's being typed is taken. One that's gone, as its record is or the element it's in, has nothing to ask about.</summary>
    private List<(RecordId Record, string Path, string Words)> Refused()
    {
        var refused = new List<(RecordId, string, string)>();
        foreach (var (record, path) in _state?.Session is { Mod: not null } ? Workspace.TypedFields.All : [])
        {
            if (new RecordForm(_state!.Session, record) is { Json: { } json } form && FieldPath.Find(path, json, form.Type.Type) is var field && field.Text == path && form.At(field) is not null)
                refused.Add((record, path, form.InWords(field, whole: true)));
        }
        return refused;
    }

    private Window InUse => Workspace.WindowInUse;

    /// <summary>Sets a field of a record back to what it is without the mod, or with no path, takes everything the mod says of the record out.</summary>
    private async Task SetBackAsync(RecordId id, string? path)
    {
        if (_state?.Session is { } session)
            Say($"{(path is null ? session.Remove(id) : session.SetBack(id, path)).What}.");
        await Task.CompletedTask;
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
                Say($"Saved {string.Join(", ", files)}.{NotSaved()}");
                return true;
            }
            catch (ModEditException e) when (e.ChangedOnDisk.Count > 0)
            {
                if (!await CheckFilesAsync())
                    return false;
            }
            catch (ModEditException e)
            {
                await AskAsync(null, "Not saved", e.Message, "OK");
                return false;
            }
        }
    }

    /// <summary>What's typed and isn't the mod's, so saving it leaves it out, in a line for each kind, or nothing.</summary>
    private string NotSaved() => (Workspace.Typed.Records.Count > 0 ? $"\nWhat's typed on the JSON tab of {string.Join(", ", Workspace.Typed.Records)} isn't applied, so it isn't saved." : "")
        + (Refused() is { Count: > 0 } refused ? $"\nWhat's typed in {Listed(refused)} was refused, so it isn't saved." : "");

    /// <summary>
    /// Whether what's open may be left, for another mod or to quit: at once with nothing to lose, else as the author answers, in a question over
    /// <paramref name="over"/>, or the window in use. Saving is one of the answers.
    /// </summary>
    public async Task<bool> MayLeaveAsync(Window? over = null)
    {
        CommitTyping();
        if (_asking)
            return false;
        if (_state?.Session is not { Mod: { } mod } session)
            return true;
        var refused = Refused();
        var typed = string.Join(' ', new[]
        {
            Workspace.Typed.Records.Count == 0 ? "" : $"What's typed on the JSON tab of {string.Join(", ", Workspace.Typed.Records)} isn't applied, and would be lost.",
            refused.Count == 0 ? "" : $"What's typed in {Listed(refused)} was refused, and would be lost.",
        }.Where(t => t.Length > 0));
        if (!session.HasUnsaved)
        {
            if (typed.Length == 0 || await AskAsync(over, "Typing not applied", typed, "Go back", "Lose it") == "Lose it")
                return true;
            // Back to what's to be put right.
            if (refused is [var first, ..])
                _ = Report(Workspace.OpenAt(MapObjects.Within(first.Record, first.Path), first.Path));
            return false;
        }
        return await AskAsync(over, "Unsaved changes", $"{mod.Manifest.Name} has changes that aren't saved.{(typed.Length == 0 ? "" : $" {typed}")}", "Save", "Don't save") switch
        {
            "Save" => await SaveAsync(),
            "Don't save" => true,
            _ => false,
        };
    }

    private static string Listed(List<(RecordId Record, string Path, string Words)> refused) => refused.Count == 1 ? refused[0].Words : $"{refused[0].Words} and {refused.Count - 1} other {(refused.Count == 2 ? "field" : "fields")}";

    private async Task<string?> AskAsync(Window? over, string title, string question, params string[] answers)
    {
        _asking = true;
        try
        {
            return await ModDialogs.Ask(over ?? InUse, title, question, answers);
        }
        finally
        {
            _asking = false;
        }
    }

    // ---- The plugins folder ---------------------------------------------------------------------------------------------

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

    /// <summary>Loads the plugins folder again with what was imported, and the mod that's open. The windows torn off could be worked in meanwhile, so it's asked about again.</summary>
    private async Task ImportedAsync()
    {
        // Once the page's window has gone, as a question can't come up over it.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (await MayLeaveAsync())
            await LoadAsync(_pluginsDirectory, _state?.Session.Mod is { } mod && Directory.Exists(mod.Directory) ? mod.Id : null);
        else
            Say("The new import is used once the mod is opened again.");
    }

    private FileDialog? _packageDialog;

    /// <summary>Makes the mod into one file to give away (docs/systems/mods.md#packages): saved first, and only with nothing wrong with it, as the game wouldn't start with it.</summary>
    private async Task PackageAsync(ModSession session)
    {
        if (!await SaveAsync())
            return;
        // What an edit left to check is still being checked behind the page.
        await session.CatchUpAsync();
        if (_state is not { } state || state.Session != session || session.Mod is not { } mod)
            return;
        if (session.Check is { IsClean: false } check || state.WrongInLua.Count > 0)
        {
            OpenPanel(ModBar.Command.Problems);
            Say("The mod isn't packaged, as the game can't start with a mod that has problems. They're listed below.");
            return;
        }
        if (_packageDialog is null)
        {
            _packageDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, FileMode = FileDialog.FileModeEnum.SaveFile, Title = "Package the mod, to share it", Filters = [$"*{HBHT.Plugins.Installed.ModArchive.Extension};HBHT mod"] };
            _packageDialog.FileSelected += file => _ = Report(WritePackageAsync(file));
            AddChild(_packageDialog);
        }
        _packageDialog.CurrentFile = ModPackage.NameFor(mod.Manifest);
        _packageDialog.PopupCentered(new Vector2I(800, 500));
    }

    private async Task WritePackageAsync(string file)
    {
        if (_state?.Session.Mod is not { } mod)
            return;
        try
        {
            var package = await Task.Run(() => ModPackage.Write(mod.Directory, file));
            Say($"Packaged {mod.Manifest.Name} {mod.Manifest.Version} as {package.Path}." + (package.LeftOut.Count == 0 ? ""
                : $"\nLeft out, as the game doesn't use {(package.LeftOut.Count == 1 ? "it" : "them")}: {string.Join(", ", package.LeftOut.Take(8))}{(package.LeftOut.Count > 8 ? $" and {package.LeftOut.Count - 8} more" : "")}."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say($"The mod couldn't be packaged: {e.Message}");
        }
    }

    /// <summary>The import page in a window, into the plugins folder shown, which is loaded again once it's imported.</summary>
    private void ShowImport()
    {
        var page = new ImportPage(_pluginsDirectory, play: null);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "top", "right", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 16);
        margin.AddChild(page);
        var window = new Window { Title = "Import a ROM", Exclusive = true, Transient = true, WrapControls = true, Visible = false };
        var ground = new PanelContainer();
        ground.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = HBHT.Views.PageStyle.Forest });
        ground.AddChild(margin);
        window.AddChild(ground);
        // Not while the importer runs.
        window.CloseRequested += () =>
        {
            if (!page.Busy)
                window.QueueFree();
        };
        page.Imported += () =>
        {
            window.QueueFree();
            _ = Report(ImportedAsync());
        };
        AddChild(window);
        ModDialogs.PopUp(window, GetWindow());
    }
}
