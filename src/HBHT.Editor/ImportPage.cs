using HBHT.Plugins;
using HBHT.Rom;
using HBHT.Rom.Import;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The import page (docs/systems/editor.md#the-import-page): the ROM to import, what an edited one changes, the player's choices about the Roog Cave's mushroom
/// and the cracks between meshes (<see cref="ImportOptions"/>), and the importer run off the main thread with its steps shown. The editor shows it in place of the
/// record browser when there's no current import, and in a window from the browser's Import ROM…. Started by the game
/// (<see cref="AppLauncher.FromGame"/>), it ends with Play; otherwise with <see cref="Imported"/>.
/// </summary>
public partial class ImportPage : VBoxContainer
{
    private static readonly Color Dim = new(0.65f, 0.65f, 0.65f);
    private static readonly Color Problem = new(1f, 0.5f, 0.45f);
    private static readonly Color Accent = new(0.27f, 0.49f, 0.78f);
    private static readonly FontVariation Bold = new() { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.7f };

    private readonly string _pluginsDirectory;
    private readonly bool _fromGame;
    private readonly LineEdit _rom = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "The ROM file: .z64, .n64 or .v64" };
    private readonly Button _browse = new() { Text = "Browse..." };
    private readonly CheckBox _fix = new() { Text = "Fix the mushroom (recommended)" };
    private readonly CheckBox _keep = new() { Text = "Don't fix the mushroom" };
    private readonly CheckBox _weld = new() { Text = "Join the seams in the scenery (recommended)" };
    private readonly CheckBox _cracks = new() { Text = "Leave the seams" };
    private readonly Button _import = new() { Text = "Import", CustomMinimumSize = new Vector2(120, 0) };
    private readonly Button _play = new() { Text = "Play", CustomMinimumSize = new Vector2(120, 0), Visible = false };
    private readonly Label _status = Wrapped("");
    private readonly Label _edits = Wrapped("");
    private readonly PanelContainer _editsBox;
    private readonly Control _editsGap;
    private int _checks;
    private readonly FileDialog _dialog = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenFile,
        Access = FileDialog.AccessEnum.Filesystem,
        Filters = ["*.z64, *.n64, *.v64 ; N64 ROMs"],
        UseNativeDialog = true,
        Title = "A North American ROM of Aidyn Chronicles: The First Mage",
    };

    /// <summary>The import finished, when the game didn't start the editor: the editor goes on with the new plugins.</summary>
    public event Action? Imported;

    /// <summary>Whether the importer is running, when the page can't be closed.</summary>
    public bool Busy { get; private set; }

    /// <param name="pluginsDirectory">The plugins folder the base plugin goes in.</param>
    /// <param name="fromGame">The game started the editor for this: it ends with Play, which starts the game and closes the editor.</param>
    public ImportPage(string pluginsDirectory, bool fromGame)
    {
        (_pluginsDirectory, _fromGame) = (pluginsDirectory, fromGame);
        CustomMinimumSize = new Vector2(680, 0);
        // Everything on the page a size up from the editor's 16, and the sections spaced by the gaps below rather than evenly.
        Theme = new Theme { DefaultFontSize = 18 };
        AddThemeConstantOverride("separation", 0);

        // Out of date rather than missing: the import has to be done again.
        var outOfDate = BasePlugin.IsImported(pluginsDirectory) && BasePlugin.Diagnose(pluginsDirectory) is not null;
        var heading = new Label { Text = outOfDate ? "Update your import" : "Import the game" };
        heading.AddThemeFontOverride("font", Bold);
        heading.AddThemeFontSizeOverride("font_size", 30);
        AddChild(heading);
        Gap(10);
        if (outOfDate)
        {
            AddChild(Wrapped("Your import is from an older version of HBHT and needs to be updated."));
            Gap(6);
        }
        AddChild(Wrapped(ImportableRom.Wanted));
        Gap(24);

        AddChild(Caption("ROM"));
        Gap(6);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        _rom.CustomMinimumSize = new Vector2(0, 40);
        _browse.CustomMinimumSize = new Vector2(110, 40);
        row.AddChild(_rom);
        row.AddChild(_browse);
        AddChild(row);
        Gap(24);

        var options = new VBoxContainer();
        options.AddThemeConstantOverride("separation", 0);
        _fix.ButtonGroup = _keep.ButtonGroup = new ButtonGroup();
        Choice(options, _fix, _keep, "Moves the mushroom slightly so you can walk past it. If you don't know what this is, select fix the mushroom. " +
            "If left unfixed, it's still possible to get by, but you may need to turn off the smoother movement enhancement.");
        var rule = new HSeparator();
        rule.AddThemeConstantOverride("separation", 36);
        options.AddChild(rule);
        _weld.ButtonGroup = _cracks.ButtonGroup = new ButtonGroup();
        Choice(options, _weld, _cracks, "Where pieces of the scenery almost meet, the original shows thin seams of sky between them. " +
            "Joining them edits the models slightly to remove the visible seam.");
        AddChild(Boxed(options, new Color(0, 0, 0, 0.16f), new Color(1, 1, 1, 0.07f)));
        Gap(24);

        // The importer's steps and what went wrong beside the button that started it.
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 20);
        foreach (var button in new[] { _import, _play })
        {
            button.CustomMinimumSize = new Vector2(160, 46);
            button.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            Primary(button);
            buttons.AddChild(button);
        }
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status.CustomMinimumSize = new Vector2(0, 46);
        _status.VerticalAlignment = VerticalAlignment.Center;
        buttons.AddChild(_status);
        AddChild(buttons);
        _editsGap = Gap(20);
        _editsGap.Visible = false;
        _edits.AddThemeFontSizeOverride("font_size", 16);
        _editsBox = Boxed(_edits, new Color(0.35f, 0.55f, 0.85f, 0.14f), Accent, accentEdge: true);
        _editsBox.Visible = false;
        AddChild(_editsBox);
        AddChild(_dialog);

        // What the last import was made from and with, to do again.
        if (File.Exists(DataPaths.LastRomFor(pluginsDirectory)))
            _rom.Text = File.ReadAllText(DataPaths.LastRomFor(pluginsDirectory)).Trim();
        var last = BasePlugin.ImportOf(pluginsDirectory)?.Options ?? ImportOptions.Default;
        FixMushroom = last.FixMushroom;
        WeldSeams = last.WeldSeams;

        _browse.Pressed += () =>
        {
            if (Path.GetDirectoryName(RomPath) is { Length: > 0 } folder && Directory.Exists(folder))
                _dialog.CurrentDir = folder;
            _dialog.PopupCentered(new Vector2I(800, 500));
        };
        _dialog.FileSelected += path => RomPath = path;
        _rom.TextChanged += text => _ = BackgroundTask.Report(CheckAsync(TimeSpan.FromSeconds(0.25)));
        _rom.TextSubmitted += text => _ = BackgroundTask.Report(ImportAsync());
        _import.Pressed += () => _ = BackgroundTask.Report(ImportAsync());
        _play.Pressed += Play;
        _ = BackgroundTask.Report(CheckAsync(TimeSpan.Zero));
    }

    /// <summary>The ROM's path, as typed or picked (<c>--rom</c>).</summary>
    public string RomPath
    {
        get => _rom.Text.Trim().Trim('"');
        set
        {
            _rom.Text = value;
            Say("");
            _ = BackgroundTask.Report(CheckAsync(TimeSpan.Zero));
        }
    }

    /// <summary>The mushroom choice (<c>--keep-mushroom</c>).</summary>
    public bool FixMushroom
    {
        get => _fix.ButtonPressed;
        set => (value ? _fix : _keep).ButtonPressed = true;
    }

    /// <summary>The cracks choice (<c>--keep-seams</c>).</summary>
    public bool WeldSeams
    {
        get => _weld.ButtonPressed;
        set => (value ? _weld : _cracks).ButtonPressed = true;
    }

    /// <summary>
    /// What Import does (and <c>--import 1</c>): checks the importer takes the ROM, says what an edited one changes, and runs the
    /// importer into the plugins folder off the main thread, showing its steps, then remembers the ROM for next time. What's wrong is
    /// shown on the page, and the controls come back.
    /// </summary>
    public async Task ImportAsync()
    {
        if (Busy)
            return;
        var path = RomPath;
        var options = new ImportOptions(FixMushroom, WeldSeams);
        SetBusy(true);
        Say("Reading the ROM…");
        _checks++;
        try
        {
            var rom = await Task.Run(() => ImportableRom.Open(path));
            ShowEdits(rom);
            var progress = new Progress<string>(step => Say($"Importing: {step}…"));
            var directory = Path.Combine(_pluginsDirectory, BasePlugin.Folder);
            await Task.Run(() => BaseImporter.Import(rom, directory, progress, options));
        }
        catch (Exception e)
        {
            // A bad ROM or a file that can't be read is the player's to fix, and worded for them; anything else comes with its stack.
            GD.PrintErr(e is InvalidDataException or IOException ? e.Message : e.ToString());
            ShowEdits(null);
            Say(e.Message, problem: true);
            SetBusy(false);
            return;
        }
        try
        {
            File.WriteAllText(DataPaths.LastRomFor(_pluginsDirectory), Path.GetFullPath(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Couldn't remember the ROM: {e.Message}");
        }
        GD.Print($"Imported {path} to {_pluginsDirectory}.");
        if (_fromGame)
        {
            Busy = false;
            Say("The import is complete.");
            _import.Visible = false;
            _play.Visible = true;
            _play.GrabFocus();
            return;
        }
        SetBusy(false);
        Say("");
        Imported?.Invoke();
    }

    /// <summary>
    /// The ROM read as its path changes, a moment after the last key (<paramref name="wait"/>), to say what an edited one changes before
    /// it's imported. Reading one takes well under a tenth of a second. What's wrong with it waits for Import, so typing a path flashes
    /// no errors; a check overtaken by another, or by Import, is dropped.
    /// </summary>
    private async Task CheckAsync(TimeSpan wait)
    {
        var check = ++_checks;
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait);
        var path = RomPath;
        RomImage? rom = null;
        if (check == _checks && File.Exists(path))
        {
            try
            {
                rom = await Task.Run(() => ImportableRom.Open(path));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
            }
        }
        if (check == _checks && !Busy)
            ShowEdits(rom);
    }

    /// <summary>For an edited ROM, a ROM hack, what it changes from the version it was made from, which the import carries; nothing otherwise.</summary>
    private void ShowEdits(RomImage? rom)
    {
        _editsBox.Visible = _editsGap.Visible = rom?.Edits is not null;
        if (rom?.Edits is not { } edits)
            return;
        _edits.Text = $"This is an edited {rom.Version.Name} ROM. Its changes to the game will be imported. " +
            string.Join(" ", edits.Describe());
        _editsBox.Visible = _editsGap.Visible = true;
    }

    /// <summary>Starts the game and closes the editor, or says to start it if it can't.</summary>
    private void Play()
    {
        if (AppLauncher.LaunchGame())
            GetTree().Quit();
        else
            Say("The game couldn't be started, but the import completed successfully. Close this window and run hbht.", problem: true);
    }

    private void SetBusy(bool busy)
    {
        Busy = busy;
        _rom.Editable = !busy;
        _browse.Disabled = _fix.Disabled = _keep.Disabled = _weld.Disabled = _cracks.Disabled = _import.Disabled = busy;
    }

    private void Say(string text, bool problem = false)
    {
        _status.Text = text;
        if (problem)
            _status.AddThemeColorOverride("font_color", Problem);
        else
            _status.RemoveThemeColorOverride("font_color");
    }

    private static Label Wrapped(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };

    /// <summary>A fixed space between sections.</summary>
    private Control Gap(float height)
    {
        var gap = new Control { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(gap);
        return gap;
    }

    /// <summary>A small dim label over a field.</summary>
    private static Label Caption(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", Bold);
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", Dim);
        return label;
    }

    /// <summary>A choice of two, with what it means beneath, set in under the buttons' text.</summary>
    private static void Choice(VBoxContainer into, CheckBox yes, CheckBox no, string about)
    {
        into.AddChild(yes);
        into.AddChild(no);
        var text = Wrapped(about);
        text.AddThemeColorOverride("font_color", Dim);
        text.AddThemeFontSizeOverride("font_size", 16);
        var indent = new MarginContainer();
        indent.AddThemeConstantOverride("margin_left", 24);
        indent.AddThemeConstantOverride("margin_top", 6);
        indent.AddChild(text);
        into.AddChild(indent);
    }

    /// <summary>A rounded box around a section; with <paramref name="accentEdge"/>, a notice, edged on the left in the border's colour.</summary>
    private static PanelContainer Boxed(Control content, Color fill, Color border, bool accentEdge = false)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        style.SetCornerRadiusAll(10);
        style.SetContentMarginAll(20);
        if (accentEdge)
        {
            style.BorderWidthLeft = 4;
            style.SetContentMarginAll(14);
            style.ContentMarginLeft = 18;
        }
        else
            style.SetBorderWidthAll(1);
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", style);
        box.AddChild(content);
        return box;
    }

    /// <summary>The page's one action, filled in the accent colour.</summary>
    private static void Primary(Button button)
    {
        StyleBoxFlat Fill(Color color)
        {
            var style = new StyleBoxFlat { BgColor = color };
            style.SetCornerRadiusAll(8);
            return style;
        }
        button.AddThemeStyleboxOverride("normal", Fill(Accent));
        button.AddThemeStyleboxOverride("hover", Fill(Accent.Lightened(0.12f)));
        button.AddThemeStyleboxOverride("pressed", Fill(Accent.Darkened(0.15f)));
        button.AddThemeStyleboxOverride("disabled", Fill(new Color(1, 1, 1, 0.08f)));
        var focus = new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(1, 1, 1, 0.75f) };
        focus.SetBorderWidthAll(2);
        focus.SetCornerRadiusAll(8);
        button.AddThemeStyleboxOverride("focus", focus);
        button.AddThemeColorOverride("font_color", Colors.White);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", Colors.White);
        button.AddThemeFontOverride("font", Bold);
    }
}
