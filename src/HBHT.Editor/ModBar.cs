using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The menus for the mod that's open, with its name, whether it's saved and what's known of its problems. The File menu opens and saves; Edit undoes and
/// redoes, saying what, and makes and takes out records.
/// </summary>
public partial class ModBar : HBoxContainer
{
    /// <summary>What a menu's line does.</summary>
    public enum Command
    {
        New, Open, Save, Close, Folder, Import, Undo, Redo, NewRecord, Remove,
    }

    private readonly MenuButton _file = new() { Text = "File", Flat = false };
    private readonly MenuButton _edit = new() { Text = "Edit", Flat = false };
    private readonly Label _mod = new() { MouseFilter = MouseFilterEnum.Pass };
    private readonly LinkButton _check = new() { SizeFlagsVertical = SizeFlags.ShrinkCenter, Underline = LinkButton.UnderlineMode.OnHover, TooltipText = "Show the problems" };

    public ModBar()
    {
        var file = _file.GetPopup();
        Add(file, "New mod…", Command.New, KeyModifierMask.MaskCtrl | (KeyModifierMask)Key.N);
        Add(file, "Open mod…", Command.Open, KeyModifierMask.MaskCtrl | (KeyModifierMask)Key.O);
        Add(file, "Save", Command.Save, KeyModifierMask.MaskCtrl | (KeyModifierMask)Key.S);
        Add(file, "Close mod", Command.Close);
        file.AddSeparator();
        Add(file, "Plugins folder…", Command.Folder);
        Add(file, "Import ROM…", Command.Import);
        var edit = _edit.GetPopup();
        Add(edit, "Undo", Command.Undo, KeyModifierMask.MaskCtrl | (KeyModifierMask)Key.Z);
        Add(edit, "Redo", Command.Redo, KeyModifierMask.MaskCtrl | (KeyModifierMask)Key.Y);
        edit.AddSeparator();
        Add(edit, "New record…", Command.NewRecord);
        Add(edit, "Remove", Command.Remove);
        _check.Pressed += () => CheckPressed?.Invoke();
        AddChild(_file);
        AddChild(_edit);
        AddChild(_mod);
        AddChild(_check);
        Show(null, null);
    }

    /// <summary>A menu's line was picked, or its keys pressed.</summary>
    public event Action<Command>? Chosen;

    /// <summary>The words about problems were clicked.</summary>
    public event Action? CheckPressed;

    private void Add(PopupMenu menu, string text, Command command, KeyModifierMask keys = 0)
    {
        menu.AddItem(text, (int)command, (Key)keys);
        if (menu.ItemCount == 1)
            menu.IdPressed += id => Chosen?.Invoke((Command)id);
    }

    /// <param name="session">What's open, or null while nothing is.</param>
    /// <param name="remove">What taking the open record out of the mod is called, or null where the mod has nothing of it.</param>
    public void Show(ModSession? session, string? remove)
    {
        var mod = session?.Mod;
        var unsaved = session?.HasUnsaved == true;
        Set(_file, Command.New, "New mod…", session is not null);
        Set(_file, Command.Open, "Open mod…", session is not null);
        Set(_file, Command.Save, "Save", unsaved);
        Set(_file, Command.Close, "Close mod", mod is not null);
        Set(_edit, Command.Undo, mod?.Undoable is { } undo ? $"Undo: {undo}" : "Undo", mod?.Undoable is not null);
        Set(_edit, Command.Redo, mod?.Redoable is { } redo ? $"Redo: {redo}" : "Redo", mod?.Redoable is not null);
        Set(_edit, Command.NewRecord, "New record…", mod is not null);
        Set(_edit, Command.Remove, remove ?? "Remove", remove is not null);
        _mod.Text = mod is null ? "" : $"{PluginCatalog.Truncate(mod.Manifest.Name, 40)}{(unsaved ? " (unsaved changes)" : "")}";
        _mod.TooltipText = mod is null ? "" : $"{mod.Id}, in {mod.Directory}{(unsaved ? $"\nNot saved: {string.Join(", ", mod.Unsaved)}" : "")}";
        _check.Text = session?.Check.ToString() ?? "";
        _check.Modulate = session?.Check.Report.IsClean == false ? new Color(1, 0.65f, 0.4f) : new Color(1, 1, 1, 0.7f);
    }

    private static void Set(MenuButton menu, Command command, string text, bool enabled)
    {
        var popup = menu.GetPopup();
        var index = popup.GetItemIndex((int)command);
        popup.SetItemText(index, text);
        popup.SetItemDisabled(index, !enabled);
    }
}
