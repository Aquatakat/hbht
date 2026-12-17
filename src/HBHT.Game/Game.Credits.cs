using HBHT.Core.Ui;

namespace HBHT.Game;

/// <summary>
/// The credits in the runtime (<see cref="CreditsLayer"/>): the System tab's Credits row rolls the menu up, the screen
/// cuts to black and they play over the world held still, its music and sounds going on silently under theirs. The
/// session steps them, plays their music and ends them (<see cref="Core.GameSession.Credits"/>), fading trek in and reopening
/// the menu; this draws them. See docs/systems/ui.md#the-credits.
/// </summary>
public partial class Game
{
    private CreditsLayer? _credits;

    /// <summary>Shows the credits the session has started (<c>Credits.Start</c>, <c>0x8002c0b0</c>).</summary>
    private void PlayCredits() => _credits!.Play();

    /// <summary>A tick of the credits, which the session stepped: their lines as they stand.</summary>
    private void DrawCredits() => _credits!.Draw(_session!.Credits?.Roll);

    /// <summary>
    /// The credits have ended (<c>Credits.Destroy</c>): the screen is as trek's fade leaves it, black as it fades in from the
    /// credits.
    /// </summary>
    private void EndCredits()
    {
        _credits!.End();
        ShowFade(_session!.Trek.Brightness);
    }
}