using HBHT.Core.Audio;

namespace HBHT.Core.Ui;

/// <summary>
/// What the pause menu asks of whatever presents it (ADR 0019): its one-off cues, sounds and the scroll's animation steps,
/// through <see cref="Cue"/>, and writing a save. The runtime plays and draws them, and tests record them.
/// </summary>
public interface IPauseMenuHost
{
    /// <summary>A one-off: a sound to play, or a step of the scroll's actor.</summary>
    void Cue(PauseMenuCue cue);

    /// <summary>
    /// The System tab's Save: writes the game to <paramref name="path"/>, with whatever the host keeps beside it, such as the
    /// screenshot of the world as the menu opened. Returns why it couldn't, or null.
    /// </summary>
    string? Save(string path);

    /// <summary>The screen the game is on, which the options' Video page lists its sizes from.</summary>
    ScreenInfo Screen => ScreenInfo.Default;
}

/// <summary>
/// What the title menu asks of the host that presents it, beside <see cref="IPauseMenuHost"/>: which release this is and whether a newer one
/// was found. A host that doesn't implement it shows no version and offers no update.
/// </summary>
public interface ITitleHost
{
    /// <summary>The program's release, "beta 4" or "dev", which the title menu shows under its list, or null to show none.</summary>
    string? Release { get; }

    /// <summary>
    /// A newer release's name ("beta 5"), once the program has found one it can update to, which the title menu offers; null until then, and
    /// if there's none (docs/systems/updates.md).
    /// </summary>
    string? NewerRelease { get; }
}

/// <summary>A one-off the pause menu asks its host for.</summary>
public abstract record PauseMenuCue;

/// <summary>A menu sound (<c>Audio.PlaySound</c> at gain 1): the cursor, A, B, a tab, the member, the coins or a level gained.</summary>
public sealed record MenuSoundCue(OneShot Sound) : PauseMenuCue;

/// <summary>
/// A step of the scroll's actor (<see cref="PauseScrollView"/> in the runtime): toward the cue's request, or into its state
/// partway through, as the original's actors reset their request after each step.
/// </summary>
public sealed record ScrollPlayCue(ScrollCue Cue) : PauseMenuCue;
