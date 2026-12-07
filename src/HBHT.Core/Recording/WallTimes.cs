using System.Diagnostics;
using System.Globalization;

namespace HBHT.Core.Recording;

/// <summary>
/// For measuring (<c>hbht camera replay --times</c>): the main thread's wall time for each drawn tick of a battle, split by part, each
/// plan's search on the worker, and the battle's one-off costs by name. Null (<see cref="On"/>) unless a measuring host sets it, when
/// nothing is timed; it only reads the clock around existing calls, so it changes nothing drawn.
/// </summary>
public sealed class WallTimes
{
    /// <summary>The measure being taken, if any. Set before a replay and read back after; one at a time.</summary>
    public static WallTimes? On { get; set; }

    /// <summary>A part of a drawn tick on the main thread. The camera's parts are within <see cref="Camera"/>.</summary>
    public enum Part
    {
        /// <summary>The rules run ahead (Start Early), or stepped with the drawing.</summary>
        Rules,
        /// <summary>The composer's next frame, its searches for an action's start among it.</summary>
        Compose,
        /// <summary>The director's step, all of the camera.</summary>
        Camera,
        /// <summary>The driver's tick (<c>CameraDriver.Step</c>), a plan landing and finished among it.</summary>
        Driver,
        /// <summary>The battle's first plan from a free start, searched at once (<c>CameraDriver.Open</c>).</summary>
        Open,
        /// <summary>The intro's push in onto the first turn's opening (<c>CameraDriver.Intro</c>).</summary>
        Intro,
        /// <summary>A turn's opening chosen (<c>CameraDriver.Opening</c>).</summary>
        Opening,
        /// <summary>The aim (<c>BattleAim.Step</c>).</summary>
        Aim,
        /// <summary>The follow camera (<c>BattleFollow.Step</c>).</summary>
        Follow,
    }

    private static readonly int Parts = Enum.GetValues<Part>().Length;

    /// <summary>A drawn tick: the battle it's in (from 1 in the process), its number in the battle (from 1), its whole and its parts, in stopwatch ticks.</summary>
    public readonly record struct Tick(int Battle, int Drawn, long Whole, long[] Parts);

    /// <summary>A plan landed: its battle, the drawn ticks it was begun and landed on, its moments, hurried or not, its search's wall time (on the worker, or here if at once) and its finishing's.</summary>
    public readonly record struct Plan(int Battle, int Began, int Landed, int Moments, bool Hurried, long Search, long Finish, bool Apart);

    /// <summary>A one-off cost by name, in a battle.</summary>
    public readonly record struct OneOff(int Battle, int Drawn, string Name, long Took);

    public List<Tick> Ticks { get; } = [];
    public List<Plan> Plans { get; } = [];
    public List<OneOff> OneOffs { get; } = [];

    private long[] _parts = new long[Parts];
    private int _battle, _drawn;

    /// <summary>The clock now if measuring, else 0, which <see cref="Stop"/> ignores.</summary>
    public static long Start() => On is null ? 0 : Stopwatch.GetTimestamp();

    /// <summary>Adds the time since <paramref name="from"/> to the tick's <paramref name="part"/>.</summary>
    public static void Stop(Part part, long from)
    {
        if (from != 0 && On is { } w)
            w._parts[(int)part] += Stopwatch.GetTimestamp() - from;
    }

    /// <summary>A one-off since <paramref name="from"/>, named.</summary>
    public static void Once(string name, long from)
    {
        if (from != 0 && On is { } w)
            w.OneOffs.Add(new OneOff(w._battle, w._drawn + 1, name, Stopwatch.GetTimestamp() - from));
    }

    /// <summary>A battle begins: its ticks count from 1.</summary>
    public static void Battle()
    {
        if (On is { } w)
            (w._battle, w._drawn) = (w._battle + 1, 0);
    }

    /// <summary>A drawn tick ends, begun at <paramref name="from"/>.</summary>
    public static void EndTick(long from)
    {
        if (from == 0 || On is not { } w)
            return;
        w.Ticks.Add(new Tick(w._battle, ++w._drawn, Stopwatch.GetTimestamp() - from, w._parts));
        w._parts = new long[Parts];
    }

    /// <summary>A plan landed on this tick (the main thread's), begun on drawn tick <paramref name="began"/>.</summary>
    public static void Landed(int began, int landed, int moments, bool hurried, long search, long finish, bool apart)
    {
        if (On is { } w)
            w.Plans.Add(new Plan(w._battle, began, landed, moments, hurried, search, finish, apart));
    }

    private static string Ms(long t) => (t * 1000.0 / Stopwatch.Frequency).ToString("0.000", CultureInfo.InvariantCulture);

    /// <summary>Writes the measure: three tables in one file, each line headed by its table's name (tick, plan, once), milliseconds.</summary>
    public void Write(TextWriter to, string run)
    {
        to.WriteLine($"# run\t{run}");
        to.WriteLine("# tick\tbattle\tdrawn\twhole\t" + string.Join('\t', Enum.GetNames<Part>()).ToLowerInvariant());
        foreach (var t in Ticks)
            to.WriteLine($"tick\t{t.Battle}\t{t.Drawn}\t{Ms(t.Whole)}\t{string.Join('\t', t.Parts.Select(Ms))}");
        to.WriteLine("# plan\tbattle\tbegan\tlanded\tmoments\thurried\tsearch\tfinish\tapart");
        foreach (var p in Plans)
            to.WriteLine($"plan\t{p.Battle}\t{p.Began}\t{p.Landed}\t{p.Moments}\t{(p.Hurried ? 1 : 0)}\t{Ms(p.Search)}\t{Ms(p.Finish)}\t{(p.Apart ? 1 : 0)}");
        to.WriteLine("# once\tbattle\tdrawn\tname\ttook");
        foreach (var o in OneOffs)
            to.WriteLine($"once\t{o.Battle}\t{o.Drawn}\t{o.Name}\t{Ms(o.Took)}");
    }
}
