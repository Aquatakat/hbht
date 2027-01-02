using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Installed;
using HBHT.Views;
using static HBHT.Views.PageStyle;
using Godot;

namespace HBHT;

/// <summary>
/// The mods page (docs/systems/mods.md#the-mods-page), in the game's place: the mods installed, to turn on and off, put in order, install and remove. The title menu's Mods shows it, and so
/// does a start that the mods stopped, as nothing of it needs them loaded. All of it can be done with a controller but picking a file in the system's window, in whose place it offers what's in
/// the plugins folder. Each change is kept as it's made, and what it comes to is checked behind the page, as the game would when it starts.
/// </summary>
public partial class ModsPage : VBoxContainer
{
    /// <summary>The problems shown for one mod before it says how many more there are.</summary>
    private const int MostProblems = 3;

    private static readonly Texture2D Up = Arrow("M4 13l6-7 6 7"), Down = Arrow("M4 7l6 7 6-7");

    private static Texture2D Arrow(string path) => PageStyle.Icon($"<path d='{path}' fill='none' stroke='#{Ink.ToHtml(false)}' stroke-width='2.4' stroke-linecap='round' stroke-linejoin='round'/>");

    private readonly ModLibrary _library;
    private readonly string? _failure;
    private readonly Action<bool> _leave;
    private readonly string _was;
    private readonly VBoxContainer _list = new(), _waiting = new(), _question = new() { Visible = false };
    private readonly VBoxContainer _page = new();
    private readonly PanelContainer _trouble;
    private readonly Label _troubleText = Wrapped("");
    private readonly Button _without = new() { Text = "Play Without Mods" };
    private readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
    private readonly Button _back, _install = new() { Text = "Install from a File…" }, _folder = new() { Text = "Open the Folder" };
    private readonly FileDialog _dialog = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenFile,
        Access = FileDialog.AccessEnum.Filesystem,
        Filters = ["*.hbhp, *.zip ; Mods"],
        UseNativeDialog = true,
        Title = "A mod to install",
    };
    // What the last check found, by mod, or null while one's under way.
    private ILookup<string, PluginProblem>? _problems;
    private int _checks;
    private bool _busy, _checked;
    private Action? _dismiss;

    /// <param name="failure">What stopped the game from starting, or null where the page was asked for.</param>
    /// <param name="leave">Goes back to the game, told whether the mods are other than they were.</param>
    public ModsPage(string pluginsDirectory, string? failure, Action<bool> leave)
    {
        (_library, _failure, _leave) = (new ModLibrary(pluginsDirectory), failure, leave);
        _was = State();
        CustomMinimumSize = new Vector2(860, 0);
        foreach (var box in new[] { this, _page, _question })
            box.AddThemeConstantOverride("separation", 0);
        _list.AddThemeConstantOverride("separation", 10);
        _waiting.AddThemeConstantOverride("separation", 10);
        AddChild(_page);
        AddChild(_question);
        AddChild(_dialog);

        // The buttons are beside the title, as a long list would have them out of sight.
        _back = new Button { Text = failure is null ? "Back" : "Play" };
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 12);
        var title = Heading("Mods");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(title);
        foreach (var button in new[] { _folder, _install, _back })
        {
            button.CustomMinimumSize = new Vector2(120, 44);
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            top.AddChild(button);
        }
        Primary(_back);
        _page.AddChild(top);
        _page.AddChild(Gap(6));
        var about = Wrapped("Mods load from the top down. If two change the same thing, the lower one wins.");
        about.AddThemeColorOverride("font_color", Dim);
        _page.AddChild(about);
        _page.AddChild(_status);
        _page.AddChild(Gap(14));

        var trouble = new VBoxContainer();
        trouble.AddThemeConstantOverride("separation", 12);
        trouble.AddChild(_troubleText);
        _without.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        trouble.AddChild(_without);
        _trouble = Boxed(trouble, Leather with { A = 0.2f }, Problem, accentEdge: true);
        _page.AddChild(_trouble);
        var room = new MarginContainer();
        room.AddThemeConstantOverride("margin_top", 16);
        room.AddChild(_list);
        _page.AddChild(room);
        _page.AddChild(_waiting);

        _back.Pressed += Leave;
        _without.Pressed += PlayWithout;
        _install.Pressed += () => _dialog.PopupCentered(new Vector2I(800, 500));
        _dialog.FileSelected += path => _ = BackgroundTask.Report(InstallAsync(path));
        _folder.Pressed += () =>
        {
            Directory.CreateDirectory(_library.Directory);
            OS.ShellOpen(_library.Directory);
        };
    }

    public override void _Ready()
    {
        GetWindow().FilesDropped += Dropped;
        Changed();
        // With nothing chosen, a controller's stick would do nothing.
        Callable.From(() => (Rows().FirstOrDefault() ?? _back).GrabFocus()).CallDeferred();
    }

    public override void _ExitTree() => GetWindow().FilesDropped -= Dropped;

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("ui_cancel"))
            return;
        GetViewport().SetInputAsHandled();
        if (_dismiss is { } dismiss)
            dismiss();
        else
            Leave();
    }

    /// <summary>Asks to install a file that's handed to the program, as Windows does with one that's opened.</summary>
    public void Offer(string file) => Callable.From(() => { _ = BackgroundTask.Report(InstallAsync(file, asks: true)); }).CallDeferred();

    private void Dropped(string[] files)
    {
        // One after another, each with its own question if it has one.
        _ = BackgroundTask.Report(All());
        async Task All()
        {
            foreach (var file in files)
                await InstallAsync(file);
        }
    }

    private void Leave()
    {
        if (!_busy)
            _leave(State() != _was);
    }

    /// <summary>What the game would load, to tell whether it's other than it was: which mods are on, in order, and when each was put there.</summary>
    private string State() => string.Join('\n', _library.Mods.Where(m => m.IsOn).Select(m => $"{m.Folder} {m.Version} {Directory.GetCreationTimeUtc(Path.Combine(_library.Directory, m.Folder)).Ticks}"));

    // ---- What's shown ----------------------------------------------------------------------------------------------------

    private IEnumerable<Button> Rows() => _list.FindChildren("*", nameof(CheckBox), owned: false).OfType<Button>();

    /// <summary>The mods are other than they were: shows them, and checks them again.</summary>
    private void Changed()
    {
        _problems = null;
        ShowAll();
        _ = BackgroundTask.Report(CheckAsync());
    }

    /// <summary>Loads the mods that are on, as the game would, for what's wrong with them. One that's overtaken by another is dropped.</summary>
    private async Task CheckAsync()
    {
        var check = ++_checks;
        // A mod may be turned on and off a few times in a row, and each check is a load of the whole game's records.
        await Task.Delay(250);
        if (check != _checks)
            return;
        var directory = _library.Directory;
        string? failed = null;
        var found = await Task.Run(() =>
        {
            try
            {
                return PluginSet.LoadInstalledWithProblems(directory).Validate(unread: false).All.ToLookup(p => p.Plugin, StringComparer.Ordinal);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                failed = e.Message;
                return Enumerable.Empty<PluginProblem>().ToLookup(p => p.Plugin, StringComparer.Ordinal);
            }
        });
        if (check != _checks || !IsInsideTree())
            return;
        // The first look finds something wrong: what puts it right has the focus, unless the player has gone somewhere since.
        var first = _checked ? null : GetViewport().GuiGetFocusOwner();
        (_problems, _checked) = (found, true);
        if (failed is not null)
            Say(failed, problem: true);
        var wasFirst = first is not null && first == Rows().FirstOrDefault();
        ShowAll();
        if (wasFirst && _without.IsVisibleInTree())
            _without.GrabFocus();
    }

    /// <summary>The mods that are on and have something wrong with them, which keep the game from starting.</summary>
    private List<InstalledMod> Broken() => [.. _library.Mods.Where(m => m.IsOn && (m.Error is not null || _problems?[m.Folder].Any() == true))];

    private void ShowAll()
    {
        // The same button of the same mod has the focus afterwards.
        var focused = GetViewport().GuiGetFocusOwner()?.Name.ToString();
        foreach (var box in new[] { _list, _waiting })
            foreach (var child in box.GetChildren())
            {
                box.RemoveChild(child);
                child.QueueFree();
            }
        if (_library.Mods.Count == 0)
            _list.AddChild(Wrapped("There are no mods yet. Drag one onto this window, or choose Install from a File."));
        foreach (var mod in _library.Mods)
            _list.AddChild(Row(mod));
        // Left and right stay in a mod's row: Godot would go to whichever control it takes to be nearest, such as the last mod's name.
        foreach (var card in _list.GetChildren())
        {
            var buttons = card.FindChildren("*", nameof(Button), owned: false).OfType<Button>().ToList();
            for (var i = 0; i < buttons.Count; i++)
            {
                buttons[i].FocusNeighborLeft = buttons[i].GetPathTo(buttons[Math.Max(0, i - 1)]);
                buttons[i].FocusNeighborRight = buttons[i].GetPathTo(buttons[Math.Min(buttons.Count - 1, i + 1)]);
            }
        }
        var waiting = _library.Waiting();
        if (waiting.Count > 0)
        {
            _waiting.AddChild(Gap(8));
            _waiting.AddChild(Caption("Ready to install, from the plugins folder"));
        }
        foreach (var archive in waiting)
            _waiting.AddChild(Row(archive));

        var broken = Broken();
        // Nothing found, and yet it didn't start: it's said as it was, for as long as the mods are those that did it.
        var unexplained = broken.Count == 0 && _problems is not null && _failure is not null && State() == _was;
        _trouble.Visible = broken.Count > 0 || unexplained || _failure is not null && State() == _was;
        _without.Visible = broken.Count > 0 || unexplained;
        _troubleText.Text = broken.Count > 0
            ? $"The game can't start with {Names(broken)}."
            : unexplained ? $"The game couldn't start with these mods: {_failure}" : "The game couldn't start with these mods. Looking for what's wrong…";
        _without.Text = broken.Count is 1 or 2 ? $"Turn Off {Names(broken)}" : broken.Count > 0 ? $"Turn Off All {broken.Count}" : "Turn Off Every Mod";
        _back.Disabled = broken.Count > 0;
        // A row that's gone leaves the focus nowhere, which a controller can't get back from.
        if (_page.Visible && IsInsideTree() && (focused is null || FindChild(focused, owned: false) is not Button { Disabled: false, Visible: true } same || !TryFocus(same)))
            (broken.Count > 0 ? _without : Rows().FirstOrDefault() ?? _back).GrabFocus();
    }

    private static bool TryFocus(Button button)
    {
        if (!button.IsVisibleInTree())
            return false;
        button.GrabFocus();
        return true;
    }

    private static string Names(IReadOnlyList<InstalledMod> mods) =>
        mods.Count > 3 ? $"{mods.Count} of these mods" : mods.Count == 1 ? mods[0].Name : $"{string.Join(", ", mods.SkipLast(1).Select(m => m.Name))} and {mods[^1].Name}";

    private Control Row(InstalledMod mod)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("separation", 2);
        var on = new CheckBox { Name = $"on_{mod.Folder}", Text = mod.Name, ButtonPressed = mod.IsOn, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, ClipText = false };
        on.AddThemeFontOverride("font", Display);
        on.AddThemeFontSizeOverride("font_size", 24);
        on.Toggled += pressed => Turn(mod, pressed);
        words.AddChild(on);
        // Under the name, past the box.
        var under = new MarginContainer();
        under.AddThemeConstantOverride("margin_left", 34);
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 2);
        under.AddChild(lines);
        words.AddChild(under);
        string[] facts = [.. mod.Version.Length > 0 ? [$"Version {mod.Version}"] : Array.Empty<string>(), .. mod.Manifest?.Author is { Length: > 0 } author ? [$"by {author}"] : Array.Empty<string>(),
            .. mod.IsImporters ? ["from your import"] : Array.Empty<string>(), .. mod.Needs.Count > 0 ? [$"needs {string.Join(", ", mod.Needs.Select(NameOf))}"] : Array.Empty<string>()];
        if (facts.Length > 0)
            lines.AddChild(Small(string.Join("  ·  ", facts), Dim));
        if (mod.Manifest?.Description is { Length: > 0 } description)
            lines.AddChild(Small(description, Ink));
        if (mod.Error is { } error)
            lines.AddChild(Small(error, Problem));
        else if (mod.IsOn && _problems?[mod.Folder].ToList() is { Count: > 0 } problems)
        {
            foreach (var problem in problems.Take(MostProblems))
                lines.AddChild(Small(problem.ToString(), Problem));
            if (problems.Count > MostProblems)
                lines.AddChild(Small($"And {problems.Count - MostProblems:N0} more.", Problem));
        }
        row.AddChild(words);

        var moves = new HBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin };
        moves.AddThemeConstantOverride("separation", 8);
        foreach (var (by, icon, what) in new[] { (-1, Up, "Load it earlier"), (1, Down, "Load it later") })
        {
            var why = _library.WhyNotMove(mod.Folder, by);
            // Never off, so that a controller that's moved a mod to the end is still on its button, and is told why it goes no further.
            var move = new Button { Name = $"move{(by < 0 ? "up" : "down")}_{mod.Folder}", Icon = icon, IconAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(48, 42), TooltipText = why ?? what, Modulate = why is null ? Colors.White : new Color(1, 1, 1, 0.4f) };
            move.Pressed += () => Try(() => _library.Move(mod.Folder, by));
            moves.AddChild(move);
        }
        if (!mod.IsImporters)
        {
            var remove = new Button { Name = $"remove_{mod.Folder}", Text = "Remove" };
            remove.Pressed += () => _ = BackgroundTask.Report(RemoveAsync(mod));
            moves.AddChild(remove);
        }
        row.AddChild(moves);
        var card = Card(row);
        card.Modulate = mod.IsOn ? Colors.White : new Color(1, 1, 1, 0.65f);
        return card;
    }

    private Control Row(ModArchive archive)
    {
        var row = new HBoxContainer();
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddChild(Heading(archive.Manifest.Name, 24));
        words.AddChild(Small($"Version {archive.Manifest.Version}  ·  {Path.GetFileName(archive.Path)}{(_library.Find(archive.Manifest.Id) is { } there ? $"  ·  {there.Version} is installed" : "")}", Dim));
        row.AddChild(words);
        var install = new Button { Name = $"install_{archive.Manifest.Id}_{Path.GetFileNameWithoutExtension(archive.Path).ValidateNodeName()}", Text = "Install", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        install.Pressed += () => _ = BackgroundTask.Report(InstallAsync(archive.Path));
        row.AddChild(install);
        return Card(row);
    }

    private static Label Small(string text, Color color)
    {
        var label = Wrapped(text);
        label.AddThemeFontSizeOverride("font_size", 18);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private string NameOf(string id) => _library.Find(id)?.Name ?? $"{id}, which isn't installed";

    private void Say(string text, bool problem = false)
    {
        _status.Text = text;
        _status.Visible = text.Length > 0;
        _status.AddThemeColorOverride("font_color", problem ? Problem : Dim);
    }

    // ---- What's done -----------------------------------------------------------------------------------------------------

    /// <summary>Does something to the mods and shows them, or says why it can't be done.</summary>
    private void Try(Action change, Func<string>? done = null)
    {
        if (_busy)
        {
            // A box that was ticked goes back.
            ShowAll();
            return;
        }
        try
        {
            Say("");
            change();
            if (done is not null)
                Say(done());
        }
        catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException)
        {
            GD.PrintErr(e.Message);
            Say(e.Message, problem: true);
            _library.Read();
        }
        Changed();
    }

    private void Turn(InstalledMod mod, bool on)
    {
        IReadOnlyList<InstalledMod> others = [];
        Try(() => others = _library.Turn(mod.Folder, on), () => others.Count == 0 ? "" : on
            ? $"{Names(others)} {(others.Count == 1 ? "is" : "are")} on too, as {mod.Name} needs {(others.Count == 1 ? "it" : "them")}."
            : $"{Names(others)} {(others.Count == 1 ? "is" : "are")} off too, as {(others.Count == 1 ? "it needs" : "they need")} {mod.Name}.");
    }

    /// <summary>Turns off the mods that have something wrong with them, or with nothing found, all of them.</summary>
    private void PlayWithout() => Try(() =>
    {
        var broken = Broken();
        foreach (var mod in broken.Count > 0 ? broken : [.. _library.Mods.Where(m => m.IsOn)])
            _library.Turn(mod.Folder, on: false);
    });

    private async Task RemoveAsync(InstalledMod mod)
    {
        var needing = _library.NeededBy(mod.Folder);
        if (!await AskAsync($"Remove {mod.Name}?", $"Its folder goes to the {Bin}.{(needing.Count == 0 ? "" : $" {Names(needing)} {(needing.Count == 1 ? "needs it, and is" : "need it, and are")} turned off.")}" +
            " A game saved with it can still be loaded, without what came from it.", "Remove"))
            return;
        Try(() => _library.Remove(mod.Folder, folder =>
        {
            if (OS.MoveToTrash(folder) != Error.Ok)
                throw new ModEditException($"{mod.Name} couldn't be moved to the {Bin}. Delete its folder yourself: {folder}");
        }), () => $"Removed {mod.Name}.");
    }

    private static string Bin => OperatingSystem.IsWindows() ? "Recycle Bin" : "trash";

    /// <summary>Installs a mod from a file, once the player has said so where there's another version of it, and says how it went.</summary>
    /// <param name="asks">Whether it's asked about even where it's new, as for a file that was opened outside the program.</param>
    private async Task InstallAsync(string file, bool asks = false)
    {
        if (_busy || _dismiss is not null)
            return;
        ModArchive archive;
        try
        {
            archive = ModArchive.Open(file);
        }
        catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException)
        {
            Say(e.Message, problem: true);
            return;
        }
        var (name, version) = (archive.Manifest.Name, archive.Manifest.Version);
        var there = _library.Find(archive.Manifest.Id);
        if (there is not null && !await AskAsync($"Replace {there.Name}?", $"Version {there.Version} is installed, and this is {version}. The one that's installed goes to the {Bin}.", "Replace"))
            return;
        if (there is null && asks && !await AskAsync($"Install {name}?", $"Version {version}{(archive.Manifest.Author is { Length: > 0 } author ? $", by {author}" : "")}.{(archive.Manifest.Description is { Length: > 0 } description ? $"\n{description}" : "")}", "Install"))
            return;
        _busy = true;
        Say($"Installing {name}…");
        try
        {
            // Off the main thread, as a mod may have a lot of music in it. Nothing else changes the library meanwhile (_busy).
            await Task.Run(() => _library.Install(file, replace: there is not null, folder =>
            {
                if (OS.MoveToTrash(folder) != Error.Ok)
                    GD.PushWarning($"{folder} couldn't be moved to the {Bin}, so it's deleted.");
            }));
            var lacks = _library.Lacks(archive.Manifest.Id);
            Say(lacks.Count == 0 ? $"Installed {name} {version}." : $"Installed {name} {version}. It also needs {string.Join(", ", lacks)}, which you'll have to install too.", problem: lacks.Count > 0);
        }
        catch (Exception e) when (e is ModEditException or IOException or UnauthorizedAccessException)
        {
            GD.PrintErr(e.ToString());
            Say($"{name} couldn't be installed. {e.Message}", problem: true);
            _library.Read();
        }
        finally
        {
            _busy = false;
        }
        Changed();
    }

    /// <summary>Asks something in the page's place, rather than in a window over it, so that a controller can't wander off it. B is no.</summary>
    private async Task<bool> AskAsync(string question, string more, string yes)
    {
        var answered = new TaskCompletionSource<bool>();
        foreach (var child in _question.GetChildren())
            child.QueueFree();
        _question.AddChild(Heading(question));
        _question.AddChild(Gap(10));
        _question.AddChild(Wrapped(more));
        _question.AddChild(Gap(24));
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 16);
        var (ok, no) = (new Button { Text = yes }, new Button { Text = "Cancel" });
        foreach (var button in new[] { ok, no })
        {
            button.CustomMinimumSize = new Vector2(170, 46);
            buttons.AddChild(button);
        }
        Primary(ok);
        _question.AddChild(buttons);
        ok.Pressed += () => answered.TrySetResult(true);
        no.Pressed += () => answered.TrySetResult(false);
        _dismiss = () => answered.TrySetResult(false);
        var focused = GetViewport().GuiGetFocusOwner();
        (_page.Visible, _question.Visible) = (false, true);
        no.GrabFocus();
        var answer = await answered.Task;
        _dismiss = null;
        (_page.Visible, _question.Visible) = (true, false);
        if (focused is not null && IsInstanceValid(focused) && focused.IsInsideTree())
            focused.GrabFocus();
        return answer;
    }
}
