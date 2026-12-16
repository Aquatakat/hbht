using HBHT.Plugins.Updates;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The program's release and the check for a newer one (docs/systems/updates.md#the-check): which release this is, from what
/// <c>tools/package.ps1</c> wrote into the project, and GitHub's latest, asked for once a run as the game starts, off the main thread. The
/// title menu shows the one and offers the other; the boot node's update page installs it.
/// </summary>
public static class ProgramUpdates
{
    /// <summary>How long the check waits for GitHub before it gives up, saying nothing.</summary>
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

    private static Task<Release?>? _check;

    /// <summary>The release's number, which rises by one a release: 0 for a development build (<c>application/config/version</c>).</summary>
    public static int Number => int.TryParse(ProjectSettings.GetSetting("application/config/version", "0").AsString(), out var n) ? n : 0;

    /// <summary>The release's name, "beta 4", or "dev" for a development build (<c>application/config/release</c>).</summary>
    public static string Name => ProjectSettings.GetSetting("application/config/release", "dev").AsString() is { Length: > 0 } name ? name : "dev";

    /// <summary>The folder the program runs from, or null in development, where it's the Godot editor's binary.</summary>
    public static string? AppFolder => Views.AppFolder.Exported ? Path.GetDirectoryName(OS.GetExecutablePath()) : null;

    /// <summary>How the program was installed, which says which package updates it; none for a development build.</summary>
    public static InstallKind Kind => Number > 0 ? Installation.Detect(AppFolder) : InstallKind.None;

    /// <summary>
    /// Asks GitHub for the latest release, once a run, if this is a release that can update itself and the player hasn't turned the check off.
    /// What goes wrong (no network, GitHub's limit of 60 calls an hour, a reply it can't read) is only logged: the title shows the version alone.
    /// </summary>
    public static void Check(bool wanted)
    {
        if (_check is not null || !wanted || Kind == InstallKind.None)
            return;
        _check = Task.Run(async () =>
        {
            try
            {
                using var http = Release.Client(CheckTimeout);
                var latest = await Release.LatestAsync(http).ConfigureAwait(false);
                GD.Print(latest is null ? "Update check: GitHub's latest release isn't one to update to."
                    : $"Update check: the latest release is {latest.Name} (v{latest.Number}); this is {Name} (v{Number}).");
                return latest;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or IOException)
            {
                GD.Print($"Update check: GitHub couldn't be asked ({e.Message}).");
                return null;
            }
        });
    }

    /// <summary>
    /// The newer release the check found, with a package for this install, once it has come back; null until then, and if there's none.
    /// </summary>
    public static Release? Newer => _check is { IsCompletedSuccessfully: true, Result: { } latest } && latest.Number > Number
        && latest.Package(Kind) is not null ? latest : null;
}
