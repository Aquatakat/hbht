using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The menus, with the mod that's open, whether it's saved, how much it changes and what's known of its problems. The File menu opens and saves; Edit undoes and
/// redoes, saying what, and makes and takes out records; View is about the tabs and the panels; Play is the game.
/// </summary>
public partial class ModBar : HBoxContainer
{
    /// <summary>What a menu's line does.</summary>
    public enum Command
    {
        New, Open, Save, Close, Package, NewLua, Folder, Import, Undo, Redo, NewRecord, CopyRecord, Rename, BringIn, ReplaceFile, WriteOut, Remove,
        Find, Back, Forward, CloseTab, NextTab, PreviousTab, SplitRight, SplitDown, NextGroup, TearOff, Changes, Problems, Details,
        Play, PlayAgain, PlayNewGame, StopPlaying, GameSaid,
        /// <summary>The first of a tab's pages (<see cref="PageSlot.All"/>), the others after it.</summary>
        Page,
    }

    private const KeyModifierMask Ctrl = KeyModifierMask.MaskCtrl, Shift = KeyModifierMask.MaskShift, Alt = KeyModifierMask.MaskAlt;

    /// <summary>More keys for what the menus have one of, as other programs have them.</summary>
    private static readonly (Key Keys, Command Command)[] Others =
    [
        ((Key)(Ctrl | Shift | (KeyModifierMask)Key.Z), Command.Redo), ((Key)(Ctrl | (KeyModifierMask)Key.F4), Command.CloseTab),
        ((Key)(Ctrl | (KeyModifierMask)Key.Pagedown), Command.NextTab), ((Key)(Ctrl | (KeyModifierMask)Key.Pageup), Command.PreviousTab),
    ];

    private readonly MenuButton _file = new() { Text = "File", Flat = true }, _edit = new() { Text = "Edit", Flat = true }, _view = new() { Text = "View", Flat = true },
        _play = new() { Text = "Play", Flat = true };
    private readonly Label _mod = new() { MouseFilter = MouseFilterEnum.Stop };
    private readonly Button _back = Arrow("◀", "Back (Alt+Left)"), _forward = Arrow("▶", "Forward (Alt+Right)");
    private readonly LinkButton _changes = Link("What the mod changes"), _check = Link("What's wrong with the mods");

    public ModBar()
    {
        AddThemeConstantOverride("separation", 4);
        var file = _file.GetPopup();
        Add(file, "New mod…", Command.New, Ctrl | (KeyModifierMask)Key.N);
        Add(file, "Open mod…", Command.Open, Ctrl | (KeyModifierMask)Key.O);
        Add(file, "Save", Command.Save, Ctrl | (KeyModifierMask)Key.S);
        Add(file, "Close mod", Command.Close);
        Add(file, "Package the mod…", Command.Package);
        file.AddSeparator();
        Add(file, "New Lua file…", Command.NewLua);
        file.AddSeparator();
        Add(file, "Plugins folder…", Command.Folder);
        Add(file, "Import ROM…", Command.Import);
        var edit = _edit.GetPopup();
        Add(edit, "Undo", Command.Undo, Ctrl | (KeyModifierMask)Key.Z);
        Add(edit, "Redo", Command.Redo, Ctrl | (KeyModifierMask)Key.Y);
        edit.AddSeparator();
        Add(edit, "New record…", Command.NewRecord, Ctrl | Shift | (KeyModifierMask)Key.N);
        Add(edit, "Copy this record…", Command.CopyRecord, Ctrl | Shift | (KeyModifierMask)Key.D);
        Add(edit, "Rename…", Command.Rename, (KeyModifierMask)Key.F2);
        Add(edit, "Bring in pictures, sounds, models, animations and fonts…", Command.BringIn, Ctrl | Shift | (KeyModifierMask)Key.I);
        Add(edit, "Put a file in this one's place…", Command.ReplaceFile);
        Add(edit, "Write this model out to animate…", Command.WriteOut);
        Add(edit, "Remove", Command.Remove);
        edit.AddSeparator();
        Add(edit, "Find in the list", Command.Find, Ctrl | (KeyModifierMask)Key.F);
        var view = _view.GetPopup();
        Add(view, "Back", Command.Back, Alt | (KeyModifierMask)Key.Left);
        Add(view, "Forward", Command.Forward, Alt | (KeyModifierMask)Key.Right);
        view.AddSeparator();
        for (var i = 0; i < PageSlot.All.Count; i++)
            Add(view, PageSlot.All[i].Title, Command.Page + i, Ctrl | (KeyModifierMask)(Key.Key1 + i));
        view.AddSeparator();
        Add(view, "Close tab", Command.CloseTab, Ctrl | (KeyModifierMask)Key.W);
        Add(view, "Next tab", Command.NextTab, Ctrl | (KeyModifierMask)Key.Tab);
        Add(view, "Previous tab", Command.PreviousTab, Ctrl | Shift | (KeyModifierMask)Key.Tab);
        Add(view, "Split right", Command.SplitRight, Ctrl | (KeyModifierMask)Key.Backslash);
        Add(view, "Split down", Command.SplitDown, Ctrl | Shift | (KeyModifierMask)Key.Backslash);
        Add(view, "Next group", Command.NextGroup, (KeyModifierMask)Key.F6);
        Add(view, "Move tab to a window of its own", Command.TearOff, Ctrl | Shift | (KeyModifierMask)Key.W);
        view.AddSeparator();
        Add(view, "Changes", Command.Changes, (KeyModifierMask)Key.F7, checks: true);
        Add(view, "Problems", Command.Problems, (KeyModifierMask)Key.F8, checks: true);
        Add(view, "The mod's name, version and needs", Command.Details, (KeyModifierMask)Key.F9, checks: true);
        Add(view, "What the game says", Command.GameSaid, (KeyModifierMask)Key.F10, checks: true);
        var play = _play.GetPopup();
        Add(play, "Play", Command.Play, Ctrl | (KeyModifierMask)Key.F5);
        Add(play, "Play again from the last spot", Command.PlayAgain, Ctrl | Shift | (KeyModifierMask)Key.F5);
        Add(play, "Play a new game, with its opening", Command.PlayNewGame);
        play.AddSeparator();
        Add(play, "Close the game", Command.StopPlaying);
        play.SetItemTooltip(play.GetItemIndex((int)Command.Play), "From where the editor's game stands, with the mod as it is now, saved or not. A right-click on a map plays from there.");
        _mod.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && _hasMod)
                Chosen?.Invoke(Command.Details);
        };
        _changes.Pressed += () => Chosen?.Invoke(Command.Changes);
        _check.Pressed += () => Chosen?.Invoke(Command.Problems);
        _back.Pressed += () => Chosen?.Invoke(Command.Back);
        _forward.Pressed += () => Chosen?.Invoke(Command.Forward);
        foreach (var control in new Control[] { _file, _edit, _view, _play, new VSeparator(), _back, _forward, new VSeparator(), _mod, _changes, _check })
            AddChild(control);
        _mod.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _mod.ClipText = true;
        _mod.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        Show(null, null, null, false, false);
    }

    private bool _hasMod;

    /// <summary>A menu's line was picked, or its keys pressed.</summary>
    public event Action<Command>? Chosen;

    private static Button Arrow(string text, string tooltip) => new() { Text = text, TooltipText = tooltip, Flat = true, Disabled = true, FocusMode = FocusModeEnum.None };

    private static LinkButton Link(string tooltip) =>
        new() { SizeFlagsVertical = SizeFlags.ShrinkCenter, Underline = LinkButton.UnderlineMode.OnHover, TooltipText = tooltip, FocusMode = FocusModeEnum.None };

    private void Add(PopupMenu menu, string text, Command command, KeyModifierMask keys = 0, bool checks = false)
    {
        if (checks)
            menu.AddCheckItem(text, (int)command, (Key)keys);
        else
            menu.AddItem(text, (int)command, (Key)keys);
        if (menu.ItemCount == 1)
            menu.IdPressed += id => Chosen?.Invoke((Command)id);
    }

    /// <summary>
    /// Does what a key is for, if it's one of the menus', and returns whether it was. In the main window the menus hear their own keys first, so this is for
    /// the rest, and for those pressed in other windows.
    /// </summary>
    public bool Press(InputEventKey key)
    {
        if (key.Echo)
        {
            // Undo and redo go on for as long as they're held, which a menu's own keys don't.
            Command? held = key.GetKeycodeWithModifiers() switch
            {
                (Key)(Ctrl | (KeyModifierMask)Key.Z) => Command.Undo,
                (Key)(Ctrl | (KeyModifierMask)Key.Y) or (Key)(Ctrl | Shift | (KeyModifierMask)Key.Z) => Command.Redo,
                _ => null,
            };
            if (held is not { } again || _edit.GetPopup() is var menu && menu.IsItemDisabled(menu.GetItemIndex((int)again)))
                return false;
            Chosen?.Invoke(again);
            return true;
        }
        if (new[] { _file, _edit, _view, _play }.Any(m => m.GetPopup().ActivateItemByEvent(key)))
            return true;
        foreach (var (keys, command) in Others)
        {
            if (key.GetKeycodeWithModifiers() != keys)
                continue;
            Chosen?.Invoke(command);
            return true;
        }
        return false;
    }

    /// <param name="session">What's open, or null while nothing is.</param>
    /// <param name="remove">What taking the open record out of the mod is called, or null where the mod has nothing of it.</param>
    /// <param name="copy">What making a copy of the open record is called, or null for one there's no copying.</param>
    /// <param name="canRename">Whether the open record is the mod's own, to be given another ID.</param>
    /// <param name="hasTab">Whether there's a tab to do things to.</param>
    /// <param name="lua">How many mistakes there are in the mod's Lua besides.</param>
    /// <param name="notes">How many things in it are worth a look.</param>
    /// <param name="takesFile">Whether what's open is a picture, a model or an animation, which another file can be put in place of.</param>
    /// <param name="hasModel">Whether what's open has a model of the game's, which can be written out to animate, with a mod open or without.</param>
    public void Show(ModSession? session, string? remove, string? copy, bool canRename, bool hasTab, int lua = 0, int notes = 0, bool takesFile = false, bool hasModel = false)
    {
        var mod = session?.Mod;
        var unsaved = session?.HasUnsaved == true;
        Set(_file, Command.New, "New mod…", session is not null);
        Set(_file, Command.Open, "Open mod…", session is not null);
        // Whether or not anything's unsaved yet: what's being typed is the mod's only as it's saved, and a line that's off doesn't hear its keys.
        Set(_file, Command.Save, "Save", mod is not null);
        Set(_file, Command.Close, "Close mod", mod is not null);
        Set(_file, Command.Package, null, mod is not null);
        Set(_file, Command.NewLua, null, mod is not null);
        Set(_edit, Command.Undo, mod?.Undoable is { } undo ? $"Undo: {undo}" : "Undo", mod?.Undoable is not null);
        Set(_edit, Command.Redo, mod?.Redoable is { } redo ? $"Redo: {redo}" : "Redo", mod?.Redoable is not null);
        Set(_edit, Command.NewRecord, "New record…", mod is not null);
        Set(_edit, Command.CopyRecord, copy ?? "Copy this record…", copy is not null);
        Set(_edit, Command.Rename, null, canRename);
        Set(_edit, Command.BringIn, null, mod is not null);
        Set(_edit, Command.ReplaceFile, null, mod is not null && takesFile);
        Set(_edit, Command.WriteOut, null, hasModel);
        Set(_edit, Command.Remove, remove ?? "Remove", remove is not null);
        foreach (var command in new[] { Command.CloseTab, Command.NextTab, Command.PreviousTab, Command.SplitRight, Command.SplitDown, Command.NextGroup, Command.TearOff }
                     .Concat(Enumerable.Range(0, PageSlot.All.Count).Select(i => Command.Page + i)))
            Set(_view, command, null, hasTab);
        Set(_view, Command.Changes, null, mod is not null);
        Set(_view, Command.Details, null, mod is not null);
        Set(_play, Command.Play, null, session is not null);
        Set(_play, Command.PlayNewGame, null, session is not null);
        _hasMod = mod is not null;
        _mod.MouseDefaultCursorShape = _hasMod ? CursorShape.PointingHand : CursorShape.Arrow;
        _mod.Text = mod is null ? session is null ? "" : "No mod open" : $"{PluginCatalog.Truncate(mod.Manifest.Name, 60)}{(unsaved ? " (unsaved changes)" : "")}";
        _mod.TooltipText = mod is null ? "" : $"{mod.Id}, in {mod.Directory}{(unsaved ? $"\nNot saved: {string.Join(", ", mod.Unsaved)}" : "")}\nClick for its name, its version and the mods it needs (F9).";
        var changed = session?.Touched.Count ?? 0;
        _changes.Visible = mod is not null;
        var files = session?.Touched.Count(r => r.Type == RecordTypes.Lua) ?? 0;
        var art = session?.Touched.Count(r => AssetCheck.ExtensionOf(r.Type) is not null) ?? 0;
        var records = changed - files - art;
        string[] parts = [$"{records:N0} {(records == 1 ? "record" : "records")}", .. files == 0 ? [] : new[] { files == 1 ? "a Lua file" : $"{files:N0} Lua files" },
            .. art == 0 ? [] : new[] { art == 1 ? "an asset" : $"{art:N0} assets" }];
        _changes.Text = $"{(parts.Length == 1 ? parts[0] : $"{string.Join(", ", parts[..^1])} and {parts[^1]}")} changed";
        var inLua = lua == 0 ? "" : $"{lua:N0} {(lua == 1 ? "mistake" : "mistakes")} in Lua";
        _check.Text = session is null ? "" : lua == 0 ? session.Check.ToString() : session.Check.IsClean ? inLua : $"{session.Check}, {inLua}";
        if (notes > 0)
            _check.Text += $", {notes:N0} worth a look";
        _check.Modulate = session?.Check.Report.IsClean == false || lua > 0 ? new Color(1, 0.65f, 0.4f) : new Color(1, 1, 1, 0.7f);
    }

    /// <summary>Says whether there's a spot to play from again, and a game to close.</summary>
    public void ShowPlay(bool again, bool isPlaying)
    {
        Set(_play, Command.PlayAgain, null, again);
        Set(_play, Command.StopPlaying, null, isPlaying);
    }

    /// <summary>Says which places there are to go, and which panel is open.</summary>
    public void ShowView(bool back, bool forward, Command? panel)
    {
        Set(_view, Command.Back, null, back);
        Set(_view, Command.Forward, null, forward);
        (_back.Disabled, _forward.Disabled) = (!back, !forward);
        foreach (var command in new[] { Command.Changes, Command.Problems, Command.Details, Command.GameSaid })
            _view.GetPopup().SetItemChecked(_view.GetPopup().GetItemIndex((int)command), panel == command);
    }

    private static void Set(MenuButton menu, Command command, string? text, bool enabled)
    {
        var popup = menu.GetPopup();
        var index = popup.GetItemIndex((int)command);
        if (text is not null)
            popup.SetItemText(index, text);
        popup.SetItemDisabled(index, !enabled);
    }
}
