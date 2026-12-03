using System.Diagnostics;
using HBHT.Core.Playthrough;
using HBHT.Core.Recording;

/// <summary>
/// For measuring a camera that plans on another thread (env <c>HBHT_REPLAY_PACE</c>): a replay's battle ticks paced at the game's 60 a
/// second, as the runtime steps them, rather than back to back, so a worker's search spans as many ticks as it would in play. Trek's
/// ticks run free.
/// </summary>
internal static class ReplayPace
{
    private static readonly bool On = Environment.GetEnvironmentVariable("HBHT_REPLAY_PACE") is not null;

    public static Action<PlaythroughHost, TapeTick>? Wrap(Action<PlaythroughHost, TapeTick>? visit)
    {
        if (!On)
            return visit;
        var tick = Stopwatch.Frequency / 60.0;
        double? next = null;
        return (host, t) =>
        {
            visit?.Invoke(host, t);
            if (host.Session.Drawing is null)
            {
                next = null;
                return;
            }
            var now = Stopwatch.GetTimestamp();
            next = next is { } n && n > now - 4 * tick ? n + tick : now + tick;
            // Spun, not slept: a sleep's granularity on Windows (up to 15.6 ms) would bunch the ticks.
            while (Stopwatch.GetTimestamp() < next)
                Thread.Yield();
        };
    }
}
