using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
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

    /// <summary>
    /// Asks what a new record is to be called, which makes its ID, of what type it is, and which record it starts as a copy of, if any, and hands those to
    /// <paramref name="make"/> with its name, for a script what it's to be, and for a menu that isn't a copy what it begins with.
    /// </summary>
    /// <param name="type">The type to start on, or null for a flag.</param>
    /// <param name="copied">The record to start as a copy of.</param>
    public static void NewRecord(Window over, ModSession session, string? type, RecordId? copied, Action<RecordId, RecordId?, string, ScriptMode?, MenuBeginning?> make)
    {
        var mod = session.Mod!.Id;
        var types = RecordTypes.Registry.Where(t => t is { Class: not null, Singleton: false }).Select(t => t.Name).OrderBy(FieldWords.TypeName, StringComparer.Ordinal).ToList();
        var kind = new OptionButton { FitToLongestItem = false };
        foreach (var t in types)
            kind.AddIconItem(Icons.OfType(t).At(14), FieldWords.Label(FieldWords.TypeName(t)));
        kind.Select(Math.Max(0, types.IndexOf(type is not null && types.Contains(type) ? type : RecordTypes.Flag)));
        var name = new LineEdit { CustomMinimumSize = new Vector2(380, 0), PlaceholderText = "Maren's Bow" };
        var start = new Label { Modulate = new Color(1, 1, 1, 0.6f) };
        var key = new LineEdit { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, PlaceholderText = "marens_bow", TooltipText = "The record's ID, made from its name until you change it. Rename (F2) changes it later." };
        var id = new HBoxContainer();
        id.AddThemeConstantOverride("separation", 0);
        id.AddChild(start);
        id.AddChild(key);
        var from = new Button { Alignment = HorizontalAlignment.Left, ClipText = true, TooltipText = "Pick a record to start from a copy of, which is the quick way to one that works, or none, to start with only what it can't be without." };
        // A copy is what it's a copy of, until another's picked.
        var modes = new ScriptModePick();
        ScriptMode ModeOf(RecordId? script) => ScriptLimits.ModeOf(script is { Type: RecordTypes.Script } s ? session.GetJson(s) : null);
        modes.Mode = ModeOf(copied);
        var menus = new MenuBeginningPick(session.Catalog, copied);
        // The ID follows the name until it's given one of its own.
        var made = "";
        string Type() => types[kind.Selected];
        void Follow()
        {
            start.Text = $"{mod}:{Type()}/";
            if (copied?.Type != Type())
                copied = null;
            modes.Visible = Type() == RecordTypes.Script;
            // There are few enough menus that those to copy are listed with the rest.
            (menus.Visible, from.Visible) = (Type() == RecordTypes.Menu, Type() != RecordTypes.Menu);
            name.PlaceholderText = RecordNames.WordsOf(Type()) switch { null => "It has no name, so this only makes its ID", "text" => "What it says", _ => "Maren's Bow" };
            from.Text = copied is { } c ? $"A copy of {RecordNames.Of(session.Catalog, c)}" : "Nothing but what it needs";
            if (key.Text == made)
                key.Text = made = RecordNames.KeyFor(session.Plugins, mod, Type(), name.Text);
        }
        kind.ItemSelected += _ => Follow();
        name.TextChanged += _ => Follow();
        from.Pressed += () =>
        {
            var search = new LinkSearch(session.Catalog, [Type()]);
            var isPictures = AssetUses.IsFor(Type());
            new PickList(new PickOffer($"Find {FieldWords.A(FieldWords.TypeName(Type()))} to copy", text => ([.. search.Find(text, PickList.Most(text), out var found).Select(c => new PickItem(c.Id.ToString(), c.Name, c.Detail, isPictures ? c.Id : null) { Use = c.Use })], found), picked =>
            {
                copied = RecordId.Parse(picked);
                modes.Mode = ModeOf(copied);
                Follow();
            })
            {
                IsPictures = isPictures,
                Current = copied?.ToString(),
                Cleared = () =>
                {
                    copied = null;
                    Follow();
                },
            }, _ => null).Open(from);
        };
        Follow();
        var dialog = Form(over, "New record", "Make it", ("Type", kind), ("Kind", modes), ("Begins with", menus), ("Name", name), ("ID", id), ("Starts as", from));
        dialog.Submitted = () =>
        {
            if (key.Text.Trim().Length == 0)
                throw new ModEditException("Give the record a name.");
            if (!RecordId.TryParse($"{start.Text}{key.Text.Trim()}", out var record, out var error))
                throw new ModEditException($"{start.Text}{key.Text.Trim()} can't be a record's ID: {error}");
            var isMenu = Type() == RecordTypes.Menu;
            make(record, isMenu ? menus.Copied : copied, name.Text.Trim(), Type() == RecordTypes.Script ? modes.Mode : null, isMenu ? menus.Beginning : null);
            return Task.CompletedTask;
        };
        dialog.RegisterTextEnter(name);
        dialog.RegisterTextEnter(key);
        dialog.Ask(name);
    }

    /// <summary>Asks what a new Lua file is to be called, and hands <paramref name="make"/> its path.</summary>
    /// <param name="copied">The file it's to be a copy of, or null for one with nothing in it.</param>
    public static void NewLua(Window over, ModSession session, RecordId? copied, Action<string> make)
    {
        var name = new LineEdit { CustomMinimumSize = new Vector2(380, 0), PlaceholderText = "bounty.lua", TooltipText = "Letters, digits, _ and -, with / for a folder." };
        if (copied is { } from)
            name.Text = LuaEdits.FileOf(session, from.Key) is var file && session.Catalog.Find(file) is null ? from.Key : $"{from.Key[..^4]}_2.lua";
        var dialog = Form(over, copied is null ? "New Lua file" : $"A copy of {copied.Value.Key}", "Make it", ("Name", name));
        dialog.Submitted = () =>
        {
            make(LuaEdits.PathOf(name.Text));
            return Task.CompletedTask;
        };
        dialog.RegisterTextEnter(name);
        dialog.Ask(name);
        name.SelectAll();
    }

    /// <summary>Asks for another name for something, and hands it to <paramref name="rename"/>, whose refusal is shown.</summary>
    public static void Rename(Window over, string title, string about, string now, Action<string> rename)
    {
        var name = new LineEdit { CustomMinimumSize = new Vector2(380, 0), Text = now };
        var dialog = Form(over, title, "Rename", ("Name", name), ("", new Label { Text = about, Modulate = new Color(1, 1, 1, 0.6f) }));
        dialog.Submitted = () =>
        {
            rename(name.Text);
            return Task.CompletedTask;
        };
        dialog.RegisterTextEnter(name);
        dialog.Ask(name);
        name.SelectAll();
    }

    /// <summary>
    /// Asks for another ID for one of the mod's own (docs/systems/editor.md#renaming), saying as it's typed why it can't be, and once it's been looked for, what follows it and what's left behind.
    /// </summary>
    /// <param name="done">Told what was done.</param>
    public static void RenameRecord(Window over, ModSession session, RecordId id, Action<RenameDone> done)
    {
        const int Wide = 480;
        var rename = new RecordRename(session, id);
        var key = new LineEdit { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Text = rename.Key, Editable = rename.WhyNot is null };
        var name = new HBoxContainer();
        name.AddThemeConstantOverride("separation", 0);
        name.AddChild(new Label { Text = id.Type == RecordTypes.Lua ? $"{LuaFiles.Folder}/" : rename.Stays, Modulate = new Color(1, 1, 1, 0.6f) });
        name.AddChild(key);
        Label Said(Color colour) => new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Wide, 0), Modulate = colour };
        var (why, with) = (Said(Colors.White), Said(new Color(1, 1, 1, 0.8f)));
        var together = rename.Together;
        const int Told = 5;
        var goes = together.Count == 0 ? "" : $"Renamed with it: {string.Join(", ", together.Take(Told))}{(together.Count > Told ? $" and {together.Count - Told} more" : "")}.\n";
        with.Text = $"{goes}Looking for what names it…";
        with.Visible = rename.WhyNot is null;
        var dialog = Form(over, $"Rename {PluginCatalog.Truncate(RecordNames.Of(session.Catalog, id), 50)}", "Rename", ("ID", name), ("", why), ("", with));
        void Follow()
        {
            var said = rename.Called(key.Text);
            // Nothing's wrong with what it's called now: it's what there is to change.
            why.Text = rename.WhyNot is null && key.Text == rename.Key ? "" : said.WhyNot ?? (said.Now is { } now && !now.ToString().EndsWith(key.Text.Trim(), StringComparison.Ordinal) ? $"It will be {now}." : "");
            why.Visible = why.Text.Length > 0;
            why.Modulate = said.Now is null ? new Color(1, 0.65f, 0.4f) : with.Modulate;
            dialog.GetOkButton().Disabled = said.Now is null;
        }
        key.TextChanged += _ => Follow();
        Follow();
        dialog.Submitted = async () =>
        {
            // What has changed on disk meanwhile may be read by now.
            var now = session.Catalog == rename.Of ? rename : new RecordRename(session, id);
            if (now.Called(key.Text).WhyNot is { } not)
                throw new ModEditException(not);
            await Task.Run(() => now.Facts);
            done(now.Do(key.Text));
        };
        dialog.RegisterTextEnter(key);
        dialog.Ask(key);
        key.SelectAll();
        if (rename.WhyNot is null)
            _ = BackgroundTask.Report(ShowFacts());

        async Task ShowFacts()
        {
            var facts = await Task.Run(() => rename.Facts);
            if (!GodotObject.IsInstanceValid(with))
                return;
            with.Text = $"{goes}{string.Join('\n', facts.LeftBehind.Prepend(facts.Follows))}";
            Callable.From(dialog.ResetSize).CallDeferred();
        }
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
            // It goes first, as what waits for the answer goes on at once, and may ask something else, which would be put over this and go with it.
            dialog.Hide();
            dialog.QueueFree();
            picked.TrySetResult(answer);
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

    /// <summary>Types in the first field of the window that's asking something, for a script, and returns that.</summary>
    public static Window? Type(string text)
    {
        if (_form is not { } form || !GodotObject.IsInstanceValid(form) || Nodes.FindAll<LineEdit>(form).FirstOrDefault() is not { } field)
            return null;
        field.Text = text;
        field.EmitSignal(LineEdit.SignalName.TextChanged, text);
        return form;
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
                var beside = new Label { Text = label, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, Visible = control.Visible };
                // A row that's put away goes whole, and the window's as small as the rest need.
                control.VisibilityChanged += () =>
                {
                    if (beside.Visible == control.Visible)
                        return;
                    beside.Visible = control.Visible;
                    Callable.From(ResetSize).CallDeferred();
                };
                grid.AddChild(beside);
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

/// <summary>Picks what a new script is to be: the two that most are, plain to see, the others under them, and what the one picked is.</summary>
internal sealed partial class ScriptModePick : VBoxContainer
{
    private readonly Dictionary<ScriptMode, Button> _buttons = [];
    private readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.6f), CustomMinimumSize = new Vector2(380, 0) };

    // Plain to tell from the rest.
    private static readonly StyleBoxFlat Picked = new()
    {
        BgColor = new Color(0.2f, 0.25f, 0.34f), BorderColor = new Color(0.55f, 0.72f, 1), BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4,
    };

    public ScriptModePick()
    {
        var (group, most, rest) = (new ButtonGroup(), new HBoxContainer(), new HBoxContainer());
        foreach (var mode in ScriptLimits.Modes)
        {
            var isMost = mode is ScriptMode.Conversation or ScriptMode.Cutscene;
            var button = new Button
            {
                Text = ScriptLimits.TitleOf(mode), Icon = Icons.OfMode(mode).At(isMost ? 20 : 14), ToggleMode = true, ButtonGroup = group, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, isMost ? 40 : 0), TooltipText = PickList.Wrapped(ScriptLimits.About(mode), 60),
            };
            foreach (var box in new[] { "pressed", "hover_pressed" })
                button.AddThemeStyleboxOverride(box, Picked);
            button.Toggled += isOn =>
            {
                if (isOn)
                    _about.Text = ScriptLimits.About(mode);
            };
            _buttons[mode] = button;
            (isMost ? most : rest).AddChild(button);
        }
        AddChild(most);
        AddChild(rest);
        AddChild(_about);
        Mode = ScriptMode.Conversation;
    }

    public ScriptMode Mode
    {
        get => _buttons.First(b => b.Value.ButtonPressed).Key;
        set => _buttons[value].ButtonPressed = true;
    }
}
