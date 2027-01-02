using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Ui;

/// <summary>What the save and load screens ask the runtime to do.</summary>
public enum SaveRequest
{
    None,

    /// <summary>Write the game to <see cref="SaveMenu.Target"/>, then call <see cref="SaveMenu.Saved"/>.</summary>
    Save,

    /// <summary>Load the save at <see cref="SaveMenu.Target"/>, closing the menu.</summary>
    Load,
}

/// <summary>
/// The System tab's Save Game and Load Game screens (<c>WidgetContPakData</c>, <c>ControllerPakSliders</c>): one
/// saved game at a time, with its screenshot, the party's portraits, Alaron's name and the time played, which the
/// stick's left and right step through, and a list of what to do with it.
/// </summary>
/// <remarks>
/// <para>
/// The original's saves are notes on the Controller Pak, up to 16, in the pak's order; the port's are the files
/// in the saves folder (<see cref="SaveSlot.List"/>), the newest first. Saving offers "Create New Save" too, which
/// the original puts last and the port first, so a new save is a press away whatever's saved.
/// </para>
/// <para>
/// The list is Save, Delete and Exit, or Load, Delete and Exit, with no Delete on "Create New Save". Saving over a
/// game asks first, and so does deleting one; saving a new one doesn't, nor does loading, but for a game saved with a mod that isn't on, the port's (<see cref="WithoutMods"/>). After saving, "Game
/// successfully saved." with Continue leads back to the System tab's list, as the original's does, and deleting
/// starts the list again from the first save. B, like Exit, goes back to the list.
/// </para>
/// </remarks>
public sealed class SaveMenu
{
    /// <summary>The common strings: the actions, the questions and their answers, the time played and the new slot.</summary>
    public const int LoadLine = 423, SaveLine = 424, DeleteLine = 425, ExitLine = 426, DeleteQuestion = 372, DeleteAnswer = 373,
        Cancel = 374, OverwriteQuestion = 410, OverwriteAnswer = 411, SavedLine = 422, ContinueLine = 176, HoursLine = 481,
        CreateNewSaveLine = 553;

    /// <summary>The port's own line for an empty folder, in place of the original's about the Controller Pak.</summary>
    public const string NoSaves = "There are no saved games.";

    /// <summary>The port's own answer to <see cref="WithoutMods"/>.</summary>
    public const string LoadAnyway = "Load Anyway";

    private readonly Func<string, IReadOnlyList<SaveSlot>> _list;
    private readonly string _folder;
    private readonly MenuText _text;
    private readonly Func<RecordId, string?> _names;
    private readonly Func<RecordId, RecordId?> _portraits;
    private readonly Func<SaveGame, IReadOnlyList<string>> _lacks;

    /// <param name="saving">The Save Game screen, or else Load Game.</param>
    /// <param name="folder">Where the saves are.</param>
    /// <param name="text">The common strings.</param>
    /// <param name="names">An entity's name, for a save whose leader has their record's.</param>
    /// <param name="portraits">An entity's portrait.</param>
    /// <param name="list">Lists the saves in the folder; <see cref="SaveSlot.List"/> by default.</param>
    /// <param name="clock">What its question goes by, which goes on fading once this screen is gone.</param>
    /// <param name="lacks">The mods a save was made with that aren't loaded, which loading it asks about; none by default.</param>
    public SaveMenu(bool saving, string folder, MenuText text, Func<RecordId, string?> names, Func<RecordId, RecordId?> portraits,
        Func<string, IReadOnlyList<SaveSlot>>? list = null, IMenuClock? clock = null, Func<SaveGame, IReadOnlyList<string>>? lacks = null)
    {
        _lacks = lacks ?? (_ => []);
        Clock = clock ?? (_own = new MenuClock());
        Overlay = new MenuOverlay(Clock);
        ShownFrom = ActionsFrom = Clock.Ticks;
        Saving = saving;
        _folder = folder;
        _text = text;
        _names = names;
        _portraits = portraits;
        _list = list ?? SaveSlot.List;
        Actions = new MenuList<SaveAction>([]);
        Refresh(0);
    }

    public static SaveMenu From(PluginSet plugins, bool saving, string folder, Func<string, IReadOnlyList<SaveSlot>>? list = null, IMenuClock? clock = null) =>
        new(saving, folder, MenuText.From(plugins),
            id => plugins.TryGet<EntityRecord>(id)?.Name, id => plugins.TryGet<EntityRecord>(id)?.Portrait, list, clock,
            save => [.. save.Plugins.Select(p => p.Id).Except(plugins.Plugins.Select(p => p.Manifest.Id))]);

    /// <summary>
    /// What loading a save without mods it was made with warns of, the port's: what they added is left out of the game, and out of the next save of it. It's short, as the box has room for
    /// four lines, and has a mod's ID with spaces, as the game's font has no underscore and a save no name for it.
    /// </summary>
    public static string WithoutMods(IReadOnlyList<string> mods) => mods.Count == 1
        ? $"Saved with a mod that isn't on: {mods[0].Replace('_', ' ')}. What it added will be lost."
        : $"Saved with {mods.Count} mods that aren't on. What they added will be lost.";

    public bool Saving { get; }

    /// <summary>What its menu goes by (<see cref="Menus.SavesModel"/>), and the ticks of it that it came up or went at, and that what can be done was last listed at.</summary>
    public IMenuClock Clock { get; }
    public int ShownFrom { get; private set; }
    public int ActionsFrom { get; private set; }
    private readonly MenuClock? _own;

    /// <summary>Whether it has been left.</summary>
    public bool IsLeft { get; private set; }

    /// <summary>Goes up whenever anything it shows is otherwise, but for its question.</summary>
    public int Revision { get; private set; } = 1;

    internal void Leave() => (IsLeft, ShownFrom) = (true, Clock.Ticks);

    /// <summary>The slots the stick steps through: each save, and when saving, null first for "Create New Save".</summary>
    public IReadOnlyList<SaveSlot?> Slots { get; private set; } = [];

    /// <summary>The slot shown, or being slid to, which the actions are for.</summary>
    public int Slot { get; private set; }

    /// <summary>How far the player has turned through them (<see cref="Shift"/>), which a game that's saved or deleted leaves as it is.</summary>
    public int Turned { get; private set; }

    public SaveSlot? Current => Slots.ElementAtOrDefault(Slot);

    /// <summary>What to do with the slot: Save or Load, Delete and Exit.</summary>
    public MenuList<SaveAction> Actions { get; }

    /// <summary>The question over the screen, which takes every press until it's answered.</summary>
    public MenuOverlay Overlay { get; }

    /// <summary>A question over the screen, which takes every press until it's answered.</summary>
    public MenuChoice? Choice => Overlay.Choice;

    /// <summary>What the runtime is asked to do, and with which file.</summary>
    public SaveRequest Request { get; private set; }

    public string? Target { get; private set; }

    /// <summary>Whether the screen is done, back to the System tab's list.</summary>
    public bool Closed { get; private set; }

    /// <summary>Common line <paramref name="line"/>.</summary>
    public string Text(int line) => _text[line];

    /// <summary>What an action is called.</summary>
    public string Label(SaveAction action) => Text(action switch { SaveAction.Load => LoadLine, SaveAction.Save => SaveLine, SaveAction.Delete => DeleteLine, _ => ExitLine });

    /// <summary>What the slot shows in place of a save: "Create New Save", or that there are none.</summary>
    public string? Blank => BlankOf(Slot);

    /// <summary>What a slot shows in place of a save, as <see cref="Blank"/>.</summary>
    public string? BlankOf(int slot) => Slots.ElementAtOrDefault(slot) is not null ? null : Saving ? Text(CreateNewSaveLine) : NoSaves;

    /// <summary>
    /// The name a slot shows: the save's label, such as the checkpoint it was made from, or else its party's
    /// leader's name, as the original shows Alaron's, which a rename changes.
    /// </summary>
    public string Name(SaveSlot slot)
    {
        if (slot.Save.Label is { Length: > 0 } label)
            return label;
        return slot.Save.Party.Members is [var leader, ..] ? leader.Name ?? _names(leader.Entity) ?? "" : "";
    }

    /// <summary>
    /// "Hours: h:mm:ss" from the time played in 60 Hz ticks. The original prints the minutes and seconds unpadded,
    /// as in 18:4:28; the port pads them, which the user chose.
    /// </summary>
    public string Hours(SaveSlot slot)
    {
        var t = slot.Save.PlayTime;
        return _text.Format(HoursLine, t / 216000, $"{t % 216000 / 3600:D2}", $"{t % 3600 / 60:D2}");
    }

    /// <summary>The save's party's portraits, in slot order.</summary>
    public IReadOnlyList<RecordId> Portraits(SaveSlot slot) =>
        [.. slot.Save.Party.Members.Select(m => _portraits(m.Entity)).OfType<RecordId>()];

    public void Step()
    {
        _own?.Step();
        Overlay.Step();
    }

    /// <summary>
    /// The stick's left and right: shows the slot that way, if there is one (<c>WidgetGroup.Next</c>, <c>WidgetGroup.Previous</c>), at once. The original drops every press while one slides in
    /// (<c>0x8007d508</c>); the port takes them, the user's choice.
    /// </summary>
    public void Shift(int by)
    {
        if (Choice is not null)
            return;
        var slot = Math.Clamp(Slot + by, 0, Math.Max(0, Slots.Count - 1));
        if (slot == Slot)
            return;
        (Slot, Turned) = (slot, Turned + slot - Slot);
        Build();
    }

    /// <summary>The stick's up and down: the action, or the question's answer.</summary>
    public void MoveCursor(int by)
    {
        if (Overlay.MoveCursor(by))
            return;
        Actions.Move(by);
        Revision++;
    }

    public void Point(int row)
    {
        if (Choice is not null || row == Actions.Cursor)
            return;
        Actions.Point(row);
        Revision++;
    }

    /// <summary>A: the action, or the question's answer.</summary>
    public void Accept()
    {
        if (Choice is { } choice)
        {
            Answer(choice.Choices.Cursor);
            return;
        }
        switch (Actions.Rows[Actions.Cursor])
        {
            case SaveAction.Save when Current is not null:
                Ask(OverwriteQuestion, [Text(OverwriteAnswer), Text(Cancel)]);
                _asking = OverwriteQuestion;
                break;
            case SaveAction.Save:
                (Request, Target) = (SaveRequest.Save, SaveSlot.NewPath(_folder));
                break;
            case SaveAction.Load when Current is { } lacking && _lacks(lacking.Save) is { Count: > 0 } mods:
                Ask(WithoutMods(mods), [LoadAnyway, Text(Cancel)]);
                _asking = WithoutModsQuestion;
                break;
            case SaveAction.Load when Current is { } slot:
                (Request, Target) = (SaveRequest.Load, slot.Path);
                break;
            case SaveAction.Delete when Current is not null:
                Ask(DeleteQuestion, [Text(DeleteAnswer), Text(Cancel)]);
                _asking = DeleteQuestion;
                break;
            case SaveAction.Exit:
                Closed = true;
                break;
        }
    }

    /// <summary>B: back to the System tab's list, but a question has no B.</summary>
    public void Back()
    {
        if (Choice is null)
            Closed = true;
    }

    /// <summary>The runtime has written the save it was asked to: says so, with Continue back to the list.</summary>
    public void Saved()
    {
        var target = Target;
        (Request, Target) = (SaveRequest.None, null);
        Refresh(0);
        // The slot shown is the one just written.
        if (Slots.ToList().FindIndex(s => s?.Path == target) is var written and >= 0)
        {
            Slot = written;
            Build();
        }
        Ask(SavedLine, [Text(ContinueLine)]);
        _asking = SavedLine;
    }

    /// <summary>The runtime couldn't do what it was asked: says why.</summary>
    public void Failed(string why)
    {
        (Request, Target) = (SaveRequest.None, null);
        Ask(why, [Text(ContinueLine)]);
        _asking = -1;
    }

    // Not one of the common lines, which the rest are.
    private const int WithoutModsQuestion = -2;

    private int _asking;

    private void Answer(int choice)
    {
        Overlay.CloseChoice();
        Revision++;
        switch (_asking)
        {
            case OverwriteQuestion when choice == 0:
                (Request, Target) = (SaveRequest.Save, Current!.Path);
                break;
            case WithoutModsQuestion when choice == 0:
                (Request, Target) = (SaveRequest.Load, Current!.Path);
                break;
            case DeleteQuestion when choice == 0:
                SaveSlot.Delete(Current!.Path);
                Refresh(0);
                break;
            case SavedLine:
                Closed = true;
                break;
        }
    }

    private void Ask(int line, IReadOnlyList<string> answers) => Ask(Text(line), answers);

    // WidgetChoiceDia.
    private void Ask(string question, IReadOnlyList<string> answers)
    {
        Overlay.Ask(MenuChoice.Question(question, answers, PopupAbout.Save));
        Revision++;
    }

    /// <summary>Lists the saves again and shows the slot.</summary>
    private void Refresh(int slot)
    {
        var saves = _list(_folder);
        Slots = Saving ? [null, .. saves] : [.. saves];
        Slot = Math.Clamp(slot, 0, Math.Max(0, Slots.Count - 1));
        Build();
    }

    /// <summary>The slot's actions: no Delete on the new slot, and only Exit with nothing to load.</summary>
    private void Build()
    {
        Actions.Rows = Current is null
            ? Saving ? [SaveAction.Save, SaveAction.Exit] : [SaveAction.Exit]
            : [Saving ? SaveAction.Save : SaveAction.Load, SaveAction.Delete, SaveAction.Exit];
        Actions.Point(0);
        ActionsFrom = Clock.Ticks;
        Revision++;
    }
}
