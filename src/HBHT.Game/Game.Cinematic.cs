using HBHT.Plugins.Records;

namespace HBHT.Game;

/// <summary>
/// Cinematics in the runtime (<see cref="CinematicLayer"/>): the cinematic plays over everything with the game held still. The
/// session stops trek's music and sounds, steps it and ends it (<see cref="Core.GameSession.Cinematic"/>); this
/// draws each tick's shot, caption and fade, and plays each shot's music. See docs/systems/cinematics.md.
/// </summary>
public partial class Game
{
    private CinematicLayer? _cinematic;

    /// <summary>
    /// Shows the cinematic the session has started (<c>Cinematic.Load</c>, <c>Cinematic.Begin</c>), which has stopped every sound,
    /// and trek's music with them.
    /// </summary>
    private void PlayCinematic(CinematicRecord cinematic)
    {
        // A composed shot's sky is set where the game's is, so the game's rests under it (ComposedView).
        if (CinematicLayer.HasComposed(cinematic))
            _sky!.ProcessMode = _skyBackdrop!.ProcessMode = ProcessModeEnum.Disabled;
        _cinematic!.Play(cinematic, _session!.Game, _session.Zone.Sky.Placement, _session.PrecipitationDensity);
    }

    /// <summary>A tick of the cinematic, which the session stepped: its shot, caption and fade as they stand, unless it's held for a screenshot.</summary>
    private void DrawCinematic()
    {
        if (_session!.Cinematic is { } showing && !_session.CinematicHeld)
            _cinematic!.Draw(showing.Player);
    }

    /// <summary>The cinematic has ended (<c>Cinematic.EndCase</c>, <c>0x80053c20</c>): its picture and music go, before what follows it.</summary>
    private void EndCinematic()
    {
        _cinematic!.End();
        if (_sky!.ProcessMode == ProcessModeEnum.Disabled)
        {
            _sky.ProcessMode = _skyBackdrop!.ProcessMode = ProcessModeEnum.Inherit;
            N64Material.SetSkyLayers(0);
            N64Material.SetOtherSkyLayers(0);
            _sky.Push();
        }
        ResetInterpolation();
    }
}
