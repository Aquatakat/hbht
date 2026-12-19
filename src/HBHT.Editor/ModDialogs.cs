using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The questions the editor asks about mods, each a window over it. What can't be done is said in the window, which stays open with what was
/// put in it.
/// </summary>
internal static partial class ModDialogs
{
    private static FormDialog? _form;

    /// <summary>
    /// Brings a window that asks for something to the front, if one's up, and returns whether it was. It keeps the window it's over from being used, but not the others, whose keys are
    /// to do nothing meanwhile.
    /// </summary>
    public static bool BringUp()
    {
        if (_form is not { } form || !GodotObject.IsInstanceValid(form) || form.IsQueuedForDeletion())
            return false;
        form.GrabFocus();
        return true;
    }

    /// <summary>Asks for a new mod's name, ID and what it needs, and hands them to <paramref name="make"/>, whose refusal is shown.</summary>
    public static void NewMod(Window over, string pluginsFolder, Func<PluginManifest, Task> make)
    {
        var name = new LineEdit { CustomMinimumSize = new Vector2(380, 0), PlaceholderText = "The Hermit's Isle" };
        var id = new LineEdit { PlaceholderText = "the_hermits_isle", TooltipText = "It names the mod's folder and each of its records. It can't change later, as saves and other mods go by it." };
        var needs = new VBoxContainer();
        needs.AddChild(new CheckBox { Text = "Aidyn Chronicles", ButtonPressed = true, Disabled = true, TooltipText = "Every mod is made over the base game for now." });
        var others = ModSession.ModsIn(pluginsFolder).Select(m => (m.Id, Box: new CheckBox { Text = $"{m.Name} ({m.Id})" })).ToList();
        foreach (var (_, box) in others)
            needs.AddChild(box);
        // The ID follows the name until it's given one of its own.
        var made = "";
        name.TextChanged += text =>
        {
            if (id.Text != made)
                return;
            id.Text = made = ModSession.IdFor(text);
        };
        var dialog = Form(over, "New mod", "Make it", ("Name", name), ("ID", id), ("Needs", needs));
        dialog.Submitted = async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
                throw new ModEditException("Give the mod a name.");
            await make(new PluginManifest(id.Text.Trim(), name.Text.Trim(), "1.0.0", [RecordId.BaseNamespace, .. others.Where(o => o.Box.ButtonPressed).Select(o => o.Id)]));
        };
        dialog.RegisterTextEnter(name);
        dialog.RegisterTextEnter(id);
        dialog.Ask(name);
    }

    /// <summary>Asks which of the mods installed to open.</summary>
    public static void OpenMod(Window over, string pluginsFolder, Func<string, Task> open)
    {
        var mods = ModSession.ModsIn(pluginsFolder);
        var list = new ItemList { CustomMinimumSize = new Vector2(420, 220) };
        foreach (var mod in mods)
            list.AddItem($"{mod.Name} ({mod.Id})");
        var dialog = Form(over, "Open mod", "Open", ("", mods.Count > 0 ? list : new Label { Text = $"There are no mods in {pluginsFolder}." }));
        dialog.Submitted = () => list.GetSelectedItems() is [var at, ..] ? open(mods[at].Id) : throw new ModEditException("Pick one first.");
        dialog.GetOkButton().Disabled = mods.Count == 0;
        list.ItemActivated += _ => dialog.Submit();
        if (mods.Count > 0)
            list.Select(0);
        dialog.Ask(list);
    }

    /// <summary>Asks for a new record's type and name, and whether it starts as a copy of the one that's open.</summary>
    public static void NewRecord(Window over, string mod, RecordId? open, Action<RecordId, RecordId?> make)
    {
        var types = RecordTypes.Registry.Where(t => t is { Class: not null, Singleton: false }).Select(t => t.Name).Order(StringComparer.Ordinal).ToList();
        var type = new OptionButton();
        foreach (var t in types)
            type.AddItem(t);
        var key = new LineEdit { CustomMinimumSize = new Vector2(320, 0), PlaceholderText = "met_maren", TooltipText = "Letters, digits and underscores." };
        var id = new Label { Modulate = new Color(1, 1, 1, 0.7f) };
        var copy = new CheckBox { Text = $"As a copy of {open}" };
        if (open is { } of && types.IndexOf(of.Type) is >= 0 and var at)
        {
            type.Select(at);
            copy.ButtonPressed = true;
        }
        else
        {
            type.Select(types.IndexOf(RecordTypes.Flag));
        }
        string Id() => string.Create(CultureInfo.InvariantCulture, $"{mod}:{types[type.Selected]}/{key.Text.Trim()}");
        void Tell()
        {
            id.Text = Id();
            copy.Visible = open?.Type == types[type.Selected];
        }
        type.ItemSelected += _ => Tell();
        key.TextChanged += _ => Tell();
        Tell();
        var dialog = Form(over, "New record", "Make it", ("Type", type), ("Name", key), ("ID", id), ("", copy));
        dialog.Submitted = () =>
        {
            if (!RecordId.TryParse(Id(), out var made, out var error))
                throw new ModEditException(key.Text.Trim().Length == 0 ? "Give the record a name." : $"{Id()} can't be a record's ID: {error}.");
            make(made, copy.Visible && copy.ButtonPressed ? open : null);
            return Task.CompletedTask;
        };
        dialog.RegisterTextEnter(key);
        dialog.Ask(key);
    }

    /// <summary>Asks a question with up to three answers. What it returns is the answer picked, or null where the window was just closed.</summary>
    public static Task<string?> Ask(Window over, string title, string question, params string[] answers)
    {
        var picked = new TaskCompletionSource<string?>();
        var dialog = new AcceptDialog
        {
            Title = title, DialogText = question, OkButtonText = answers[0], DialogAutowrap = true, MinSize = new Vector2I(520, 120), Exclusive = true,
        };
        foreach (var answer in answers.Skip(1))
            dialog.AddButton(answer, right: true, action: answer);
        void Answer(string? answer)
        {
            picked.TrySetResult(answer);
            dialog.QueueFree();
        }
        dialog.Confirmed += () => Answer(answers[0]);
        dialog.CustomAction += action => Answer(action.ToString());
        dialog.Canceled += () => Answer(null);
        // Over whatever question is up already, as the program's own window may be closed with one up.
        while (over.GetChildren().OfType<AcceptDialog>().LastOrDefault(w => w.Visible && !w.IsQueuedForDeletion()) is { } open)
            over = open;
        over.AddChild(dialog);
        PopUp(dialog, over);
        return picked.Task;
    }

    /// <summary>Shows a window over the middle of the one it's in, which Godot's own centring puts in the middle of the screen.</summary>
    public static void PopUp(Window dialog, Window over, Vector2I size = default)
    {
        dialog.PopupCentered(size);
        if (dialog.IsEmbedded())
            return;
        var screen = DisplayServer.ScreenGetUsableRect(over.CurrentScreen);
        var at = over.Position + (over.Size - dialog.Size) / 2;
        dialog.Position = at.Clamp(screen.Position, (screen.End - dialog.Size).Max(screen.Position));
    }

    private static FormDialog Form(Window over, string title, string ok, params (string Label, Control Control)[] rows)
    {
        var dialog = _form = new FormDialog(rows) { Title = title, OkButtonText = ok };
        over.AddChild(dialog);
        return dialog;
    }

    /// <summary>A window of labelled controls, which closes once what it asks for is done.</summary>
    private sealed partial class FormDialog : ConfirmationDialog
    {
        private readonly Label _error = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 0.5f, 0.4f), Visible = false, CustomMinimumSize = new Vector2(420, 0) };
        private bool _busy;

        public FormDialog((string Label, Control Control)[] rows)
        {
            DialogHideOnOk = false;
            Exclusive = true;
            var body = new VBoxContainer();
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 12);
            grid.AddThemeConstantOverride("v_separation", 8);
            foreach (var (label, control) in rows)
            {
                grid.AddChild(new Label { Text = label, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin });
                control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                grid.AddChild(control);
            }
            body.AddChild(grid);
            body.AddChild(_error);
            AddChild(body);
            Confirmed += Submit;
            Canceled += QueueFree;
        }

        /// <summary>Does what was asked for. A <see cref="ModEditException"/> from it is shown.</summary>
        public Func<Task> Submitted { get; set; } = () => Task.CompletedTask;

        public void Ask(Control first)
        {
            PopUp(this, (Window)GetParent());
            first.GrabFocus();
        }

        public async void Submit()
        {
            if (_busy)
                return;
            _busy = true;
            GetOkButton().Disabled = true;
            try
            {
                await Submitted();
                // Opening another mod may close the window it was over, and this with it.
                if (IsInstanceValid(this))
                    QueueFree();
            }
            catch (Exception e)
            {
                if (!IsInstanceValid(this))
                {
                    GD.PrintErr(e.ToString());
                    return;
                }
                if (e is not ModEditException)
                    GD.PrintErr(e.ToString());
                _error.Text = e.Message;
                _error.Visible = true;
                _busy = false;
                GetOkButton().Disabled = false;
            }
        }
    }
}
