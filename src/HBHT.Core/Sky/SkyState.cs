using HBHT.Core.Calendar;

namespace HBHT.Core.Sky;

/// <summary>
/// Which sky is up (<c>gGlobals.sky</c>): a gradient, and the one it's changing to. Entering a
/// chunk chooses its terrain's sky (<c>BorgMaps::GetMapTerrain</c>, then
/// <c>Sky::SetBackgroundType</c> with a change of the weather record's <see cref="Plugins.Records.WeatherRecord.SkyChange"/>, 600 ticks).
/// </summary>
/// <remarks>
/// Every choice restarts the change, even of the sky that's already coming, and choosing the sky
/// that's up abandons it. A sky that starts or stops being drawn behind the scenery changes at once.
/// </remarks>
/// <param name="changeTicks">How many ticks a change of sky takes (<see cref="Plugins.Records.WeatherRecord.SkyChange"/>), at once at 0.</param>
public sealed class SkyState(int changeTicks)
{
    /// <summary>How many ticks a change of sky takes; at 0 or less, every choice is at once, as <c>SetBackgroundType</c> takes it.</summary>
    public int ChangeTicks { get; } = changeTicks;

    private SkyGradient? _next;

    public SkyGradient? Current { get; private set; }
    public bool Drawn { get; private set; }
    /// <summary>The sky being changed to, while it is.</summary>
    public SkyGradient? Next => Changing ? _next : null;
    public bool Changing { get; private set; }
    /// <summary>How far the change has got, 0 to 1.</summary>
    public float Change { get; private set; }

    /// <param name="gradient">The same instance for the same sky, as the original compares sky numbers.</param>
    /// <param name="drawn">Whether the gradient is drawn behind the scenery.</param>
    /// <param name="gradual">False to change at once, as loading a game does.</param>
    public void Choose(SkyGradient gradient, bool drawn, bool gradual = true)
    {
        Change = 0;
        Changing = false;
        if (gradient == Current && drawn == Drawn)
            return;
        if (!gradual || ChangeTicks <= 0 || Current is null || drawn != Drawn)
        {
            (Current, Drawn) = (gradient, drawn);
            return;
        }
        _next = gradient;
        Changing = true;
    }

    /// <summary>
    /// The player enters a chunk whose terrain's sky is <paramref name="terrain"/> (<c>LoadGameBorgScenes</c>,
    /// <c>0x8000b05c</c> in 1.0, after <c>GetMapTerrain</c>). From an outdoor sky to another, it changes over
    /// <see cref="ChangeTicks"/>, unless the weather holds the sky (<see cref="Weather.HoldsSky"/>), when nothing is
    /// chosen. Otherwise, as trek's world is built or the sky starts or stops being drawn, or under a sky that isn't
    /// drawn, it changes at once, to the rain sky if the weather wants rain or snow and the sky is drawn.
    /// </summary>
    /// <param name="atOnce">Whether trek's world is being built, when nothing was up (<c>FreeZoneEngine</c> leaves sky type 2).</param>
    public void Enter(SkyGradient terrain, bool drawn, SkyGradient? rain, Weather weather, bool atOnce = false)
    {
        if (!atOnce && Current is not null && Drawn && drawn)
        {
            if (!weather.HoldsSky)
                Choose(terrain, drawn);
            return;
        }
        Choose(drawn && rain is not null && weather.WantsRainSky ? rain : terrain, drawn, gradual: false);
    }

    /// <summary>Has the sky a share of the way from one to another, whatever was up: a composed shot's, which says each tick how far it is.</summary>
    internal void Show(SkyGradient from, SkyGradient to, float share)
    {
        Changing = share is > 0 and < 1;
        (Current, _next, Change) = (share >= 1 ? to : from, to, Changing ? share : 0);
    }

    /// <summary>Advances the change by <paramref name="ticks"/> (<c>Sky::RenderSky</c>).</summary>
    public void Step(int ticks = 1)
    {
        if (!Changing)
            return;
        Change += ticks / (float)ChangeTicks;
        if (Change >= 1)
        {
            Current = _next;
            Change = 0;
            Changing = false;
        }
    }

    /// <summary>The colours at <paramref name="timeOfDay"/>.</summary>
    public SkyColors Colors(float timeOfDay) =>
        Current is null ? throw new InvalidOperationException("No sky has been chosen.") : SkyColors.At(Current, Next, Change, timeOfDay);
}
