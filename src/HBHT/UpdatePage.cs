using System.Diagnostics;
using System.Globalization;
using HBHT.Plugins.Updates;
using HBHT.Views;
using Godot;

namespace HBHT;

/// <summary>
/// The update page (docs/systems/updates.md#the-update-page), which the title menu's Update shows in the game's place, laid out as the
/// import page is: it downloads the newer release's package for this install at once, showing what's changed, and installs it. A folder
/// install's files are replaced and the program starts again; the installer's MSI is run, and starts it again once it's done. Back,
/// before it's installing, goes back to the game.
/// </summary>
public partial class UpdatePage : VBoxContainer
{
    private static readonly Color Dim = new(0.65f, 0.65f, 0.65f);
    private static readonly Color Problem = new(1f, 0.5f, 0.45f);
    private static readonly Color Accent = new(0.27f, 0.49f, 0.78f);
    private static readonly FontVariation Bold = new() { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.7f };

    /// <summary>A download stalls at most this long before it's given up on; the whole may take as long as it takes.</summary>
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(30);

    private readonly Release _release;
    private readonly InstallKind _kind;
    private readonly string _app;
    private readonly Action _back;
    private readonly ProgressBar _bar = new() { MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false };
    private readonly Label _status = Wrapped("");
    private readonly Button _retry = new() { Text = "Try Again" };
    private readonly Button _page = new() { Text = "Open the Release Page" };
    private readonly Button _backButton = new() { Text = "Back" };
    private CancellationTokenSource? _cancel;

    /// <param name="release">The newer release, with a package for this install.</param>
    /// <param name="kind">How the program was installed.</param>
    /// <param name="app">The folder the program runs from.</param>
    /// <param name="back">Goes back to the game.</param>
    public UpdatePage(Release release, InstallKind kind, string app, Action back)
    {
        (_release, _kind, _app, _back) = (release, kind, app, back);
        CustomMinimumSize = new Vector2(680, 0);
        Theme = new Theme { DefaultFontSize = 18 };
        AddThemeConstantOverride("separation", 0);

        var heading = new Label { Text = $"Update to {release.Name}" };
        heading.AddThemeFontOverride("font", Bold);
        heading.AddThemeFontSizeOverride("font_size", 30);
        AddChild(heading);
        Gap(10);
        AddChild(Wrapped($"HBHT {ProgramUpdates.Name} is installed. {(kind == InstallKind.Installer
            ? "The installer will replace it, then start HBHT again."
            : "Its files will be replaced, then HBHT starts again.")} Your import, saves and settings stay as they are."));
        Gap(24);

        if (release.Changes() is { Count: > 0 } changes)
        {
            AddChild(Caption("What's changed"));
            Gap(6);
            var list = new VBoxContainer();
            list.AddThemeConstantOverride("separation", 8);
            var height = 8;
            foreach (var change in changes)
            {
                var line = Wrapped(change.Kind == NoteKind.Bullet ? "•  " + change.Text : change.Text);
                line.AddThemeFontSizeOverride("font_size", change.Kind == NoteKind.Heading ? 17 : 16);
                if (change.Kind == NoteKind.Heading)
                    line.AddThemeFontOverride("font", Bold);
                list.AddChild(line);
                // About 70 characters a line of the box, 24 pixels each, for its height up to the most it takes.
                height += 8 + 24 * (change.Text.Length / 70 + 1);
            }
            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(0, Math.Min(280, height)),
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(list);
            AddChild(Boxed(scroll, new Color(0, 0, 0, 0.16f), new Color(1, 1, 1, 0.07f)));
            Gap(24);
        }

        _bar.CustomMinimumSize = new Vector2(0, 10);
        var fill = new StyleBoxFlat { BgColor = Accent };
        fill.SetCornerRadiusAll(5);
        var track = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.08f) };
        track.SetCornerRadiusAll(5);
        _bar.AddThemeStyleboxOverride("fill", fill);
        _bar.AddThemeStyleboxOverride("background", track);
        AddChild(_bar);
        Gap(10);
        AddChild(_status);
        Gap(20);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 20);
        foreach (var button in new[] { _retry, _page, _backButton })
        {
            button.CustomMinimumSize = new Vector2(160, 46);
            buttons.AddChild(button);
        }
        Primary(_retry);
        Primary(_page);
        AddChild(buttons);

        _retry.Pressed += () => _ = Report(UpdateAsync());
        _page.Pressed += () => OS.ShellOpen(_release.Page.ToString());
        _backButton.Pressed += Back;
    }

    public override void _Ready()
    {
        // The folder has to take the new files: a portable install unzipped where the player can't write can't update itself.
        if (_kind == InstallKind.Folder && !Installation.CanWrite(_app))
        {
            Buttons(retry: false, page: true, back: true);
            _bar.Visible = false;
            Say($"HBHT can't update itself here, as it can't write to its folder ({_app}). Download {_release.Name} from its release page instead.",
                problem: true);
            return;
        }
        _ = Report(UpdateAsync());
    }

    /// <summary>
    /// Downloads the package, checked against what GitHub lists, and installs it: a folder install's is unpacked beside the program, which
    /// starts the new one to put it in place (<see cref="Installation.FinishOption"/>) on Windows, or puts it in place itself elsewhere; the
    /// installer's MSI is run. The program then quits. What goes wrong is said, with Try Again and Back.
    /// </summary>
    private async Task UpdateAsync()
    {
        if (_release.Package(_kind) is not { } asset)
            return;
        Buttons(retry: false, page: false, back: true);
        _bar.Visible = true;
        _bar.Value = 0;
        _cancel = new CancellationTokenSource();
        var folder = _kind == InstallKind.Installer ? Installation.InstallerFolder : Path.Combine(_app, Installation.UpdateFolder);
        var download = Path.Combine(folder, asset.Name);
        try
        {
            Say($"Downloading {asset.Name}…");
            using (var http = Release.Client(DownloadTimeout))
            {
                var progress = new Progress<(long Done, long Total)>(p =>
                {
                    if (p.Total > 0)
                        _bar.Value = (double)p.Done / p.Total;
                    Say(p.Total > 0 ? $"Downloading {asset.Name}: {Megabytes(p.Done)} of {Megabytes(p.Total)} MB" : $"Downloading {asset.Name}: {Megabytes(p.Done)} MB");
                });
                await Installation.DownloadAsync(http, asset, download, progress, _cancel.Token);
            }
            _bar.Value = 1;
            Buttons(retry: false, page: false, back: false);
            if (_kind == InstallKind.Installer)
            {
                Say("Starting the installer…");
                RunInstaller(download);
            }
            else
            {
                Say("Unpacking…");
                var windows = OperatingSystem.IsWindows();
                var unpacked = await Task.Run(() => Installation.Unpack(download, Path.Combine(folder, Installation.NewFolder), windows));
                if (windows)
                {
                    Say("Restarting…");
                    FinishFrom(unpacked);
                }
                else
                {
                    Say("Installing…");
                    await Task.Run(() => Installation.Apply(unpacked, _app, Path.Combine(folder, Installation.OldFolder), copy: false));
                    Say("Restarting…");
                    Start(Path.Combine(_app, Installation.ProgramFile(windows: false)), _app);
                }
            }
            GetTree().Quit();
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException
            or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            GD.PrintErr($"The update to {_release.Name} failed: {e}");
            Say($"The update failed: {e.Message}", problem: true);
            Buttons(retry: true, page: true, back: true);
        }
    }

    /// <summary>
    /// On Windows a running program's files can't be replaced, so the new program, unpacked beside this one, is started without a window to
    /// replace them once this one has quit, and to start the updated program (<c>Boot.FinishUpdate</c>).
    /// </summary>
    private static void FinishFrom(string unpacked)
    {
        var start = new ProcessStartInfo(Path.Combine(unpacked, Installation.ProgramFile(windows: true))) { UseShellExecute = false, WorkingDirectory = unpacked };
        start.ArgumentList.Add("--headless");
        start.ArgumentList.Add("--" + Installation.FinishOption);
        start.ArgumentList.Add(System.Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Process.Start(start)?.Dispose();
    }

    /// <summary>
    /// Runs the MSI with its progress bar alone (<c>/passive</c>), which asks to install for everyone as the first install did, once this
    /// program has had a moment to quit; if it installs, the updated program starts. A command prompt without a window waits for it, as
    /// nothing of the program's own can run while the installer replaces it.
    /// </summary>
    private void RunInstaller(string msi)
    {
        var program = Path.Combine(_app, Installation.ProgramFile(windows: true));
        var command = $"/d /c ping -n 3 127.0.0.1 >nul & start \"\" /wait msiexec /i \"{msi}\" /passive & if not errorlevel 1 start \"\" \"{program}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", command) { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
    }

    private static void Start(string program, string folder) =>
        Process.Start(new ProcessStartInfo(program) { UseShellExecute = false, WorkingDirectory = folder })?.Dispose();

    /// <summary>Back stops a download and goes back to the game.</summary>
    private void Back()
    {
        _cancel?.Cancel();
        _back();
    }

    private void Buttons(bool retry, bool page, bool back) => (_retry.Visible, _page.Visible, _backButton.Visible) = (retry, page, back);

    private void Say(string text, bool problem = false)
    {
        _status.Text = text;
        _status.AddThemeColorOverride("font_color", problem ? Problem : Dim);
    }

    /// <summary>Prints what a task started and not waited for threw, which would otherwise vanish.</summary>
    private static async Task Report(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            GD.PrintErr(e.ToString());
        }
    }

    private static string Megabytes(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);

    private static Label Wrapped(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };

    private void Gap(float height) => AddChild(new Control { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore });

    private static Label Caption(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", Bold);
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", Dim);
        return label;
    }

    private static PanelContainer Boxed(Control content, Color fill, Color border)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        style.SetCornerRadiusAll(10);
        style.SetContentMarginAll(20);
        style.SetBorderWidthAll(1);
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", style);
        box.AddChild(content);
        return box;
    }

    /// <summary>The page's actions, filled in the accent colour, as the import page's.</summary>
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
        foreach (var color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(color, Colors.White);
        button.AddThemeFontOverride("font", Bold);
    }
}
