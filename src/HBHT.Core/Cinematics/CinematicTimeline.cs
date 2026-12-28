using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What the game shows on a tick of a cinematic.</summary>
/// <param name="Shot">The shot in the picture, from 0, or −1 before there's been one. On a tick that draws none it's the last's, as the picture is held.</param>
/// <param name="Time">The time that shot's scene is posed at, from 1.</param>
/// <param name="Drew">Whether the tick drew a picture, and didn't only hold the last.</param>
/// <param name="Caption">What the caption box says, with the leader's name in it, or null with no box.</param>
/// <param name="CaptionPlace">Which caption that is (<see cref="CinematicPlayer.CaptionPlace"/>).</param>
/// <param name="Fade">The colour over everything.</param>
/// <param name="FadePlace">Which fade that is (<see cref="CinematicPlayer.FadePlace"/>).</param>
/// <param name="Leaving">The shot that <paramref name="Shot"/> is dissolving in from, or null while there's only one.</param>
/// <param name="GameSeen">How much of the picture is the game's as it was, which the first shot may dissolve in from (<see cref="CinematicPlayer.GameSeen"/>).</param>
public readonly record struct CinematicMoment(int Shot, int Time, bool Drew, string? Caption, (int Shot, int At)? CaptionPlace, Rgba Fade, (int Shot, int At)? FadePlace, CinematicLeaving? Leaving = null, float GameSeen = 0);

/// <summary>A shot on the clock: from the tick it starts on, to the one the next does, or where that dissolves in, to the one it's gone on.</summary>
/// <param name="Drawn">How many of them draw a picture.</param>
/// <param name="Dissolve">How many of them, its first, it dissolves in over.</param>
public readonly record struct CinematicSpan(int First, int End, int Drawn, int Dissolve = 0)
{
    public int Ticks => End - First;
}

/// <summary>What becomes of a caption or a fade as it's played.</summary>
public enum CinematicFault
{
    None,

    /// <summary>It never shows.</summary>
    Never,

    /// <summary>It goes before its time is up, or a fade before it has come to its colour.</summary>
    Cut,

    /// <summary>It comes later than it says.</summary>
    Late,
}

/// <summary>A caption or a fade on the clock.</summary>
/// <param name="Shot">The shot that has it, and <paramref name="At"/> its place in the shot's list.</param>
/// <param name="From">The tick it's set to come on. It may be past its shot's end, and then of the shots after, or of none.</param>
/// <param name="Full">For a fade, the tick its length is up, when it's all its colour; for a caption, <paramref name="To"/>.</param>
/// <param name="To">The tick it would be gone on, were nothing to come in its way.</param>
/// <param name="First">The tick it does come on, and <paramref name="End"/> the one it's gone on. Both <paramref name="From"/> where it never shows.</param>
/// <param name="By">What cuts it short, of the same kind, or null for the cinematic's end.</param>
public readonly record struct CinematicMark(int Shot, int At, int From, int Full, int To, int First, int End, CinematicFault Fault, (int Shot, int At)? By = null);

/// <summary>A piece of music on the clock, from the tick it starts on to the one it stops on, through however many shots go on with it.</summary>
/// <param name="Shot">The shot that starts it.</param>
public readonly record struct CinematicPiece(RecordId Sequence, int Shot, int First, int End);

/// <summary>
/// A cinematic on one clock, tick by tick from its first (docs/systems/editor.md#a-cinematics-timeline). It's the game's own <see cref="CinematicPlayer"/> played through once and written down, so what's at a
/// tick here is what the game shows there, with what earlier shots leave over it and the ticks between shots that draw nothing. Playing one through takes a few milliseconds, so there's a new one for each change.
/// </summary>
public sealed class CinematicTimeline
{
    /// <summary>As far as one is followed, an hour: a length typed wrong may be of any size.</summary>
    public const int Most = 60 * 60 * 60;

    private readonly CinematicMoment[] _moments;
    private readonly CinematicSpan[] _shots;
    // How many pictures have been drawn before each tick.
    private readonly int[] _drawn;

    /// <param name="leader">The party leader's name, for the captions.</param>
    public CinematicTimeline(CinematicRecord cinematic, string leader)
    {
        Cinematic = cinematic;
        var player = new CinematicPlayer(cinematic, leader);
        var moments = new List<CinematicMoment>(Math.Clamp(cinematic.Shots.Sum(s => (long)Math.Max(0, s.Length)), 0, Most) is var length ? (int)length + 16 : 16);
        var (shots, dissolves) = (new List<CinematicSpan>(), CinematicShot.Dissolves(cinematic.Shots));
        var pieces = new List<CinematicPiece>();
        var (captions, fades) = (new Dictionary<(int, int), Shown>(), new Dictionary<(int, int), Shown>());
        var now = new CinematicMoment(-1, 1, false, null, null, default, null);
        var isIn = false;
        while (!player.Ended && moments.Count < Most)
        {
            player.Step();
            var tick = moments.Count;
            if (player.ShotStarted)
                shots.Add(new CinematicSpan(tick, tick, 0, dissolves[player.ShotIndex]));
            if (player.Drew)
            {
                now = new CinematicMoment(player.ShotIndex, player.Time, true, player.Caption, player.CaptionPlace, player.Fade, player.FadePlace, player.Leaving, player.GameSeen);
                Draw(player.ShotIndex);
                if (player.Leaving is { } leaving)
                    Draw(leaving.Shot);
                Note(captions, now.CaptionPlace, tick);
                Note(fades, now.FadePlace, tick);
            }
            else
            {
                now = now with { Drew = false };
            }
            moments.Add(now);
            if (player is { MusicStarted: true, Music: { } music })
                pieces.Add(new CinematicPiece(music, player.ShotIndex, tick, tick + 1));
            else if (player.Music is not null)
                pieces[^1] = pieces[^1] with { End = tick + 1 };
            // The tick that frees it draws nothing, and is still its own.
            if ((isIn || player.ShotStarted) && player.Shot is null)
                shots[^1] = shots[^1] with { End = tick + 1 };
            isIn = player.Shot is not null;

            void Draw(int shot) => shots[shot] = shots[shot] with { End = tick + 1, Drawn = shots[shot].Drawn + 1 };
        }
        (IsWhole, Music) = (player.Ended, pieces);
        // Those that were never come to.
        while (shots.Count < cinematic.Shots.Count)
            shots.Add(new CinematicSpan(moments.Count, moments.Count, 0));
        (_moments, _shots, _drawn) = ([.. moments], [.. shots], new int[moments.Count + 1]);
        for (var i = 0; i < _moments.Length; i++)
            _drawn[i + 1] = _drawn[i] + (_moments[i].Drew ? 1 : 0);
        Captions = [.. cinematic.Shots.SelectMany((s, shot) => s.Captions.Select((c, at) =>
        {
            var from = TickAt(shot, c.Start);
            var to = After(from, Math.Max(0, c.End - c.Start));
            return Marked(captions, (shot, at), from, to, to, Math.Max(1, c.End - c.Start), m => m.CaptionPlace);
        }))];
        Fades = [.. cinematic.Shots.SelectMany((s, shot) => s.Fades.Select((f, at) =>
        {
            var from = TickAt(shot, f.Start);
            var (ramp, stays) = CinematicPlayer.FadeTicks(f);
            // One that's due as its shot starts has a tick of its ramp behind it.
            return Marked(fades, (shot, at), from, After(from, f.Length), After(from, ramp + stays), ramp - 1, m => m.FadePlace);
        }))];
    }

    public CinematicRecord Cinematic { get; }

    /// <summary>What's shown on each tick, up to the one it has ended on, whose picture is the last's.</summary>
    public IReadOnlyList<CinematicMoment> Moments => _moments;

    /// <summary>How long it is, in ticks.</summary>
    public int Length => _moments.Length;

    /// <summary>Whether it was followed to its end, and isn't longer than <see cref="Most"/>.</summary>
    public bool IsWhole { get; }

    /// <summary>Where each shot is.</summary>
    public IReadOnlyList<CinematicSpan> Shots => _shots;

    /// <summary>Every shot's captions, in order.</summary>
    public IReadOnlyList<CinematicMark> Captions { get; }

    /// <summary>Every shot's fades, in order.</summary>
    public IReadOnlyList<CinematicMark> Fades { get; }

    /// <summary>Every piece of music that plays, in order.</summary>
    public IReadOnlyList<CinematicPiece> Music { get; }

    /// <summary>What's heard on a tick, and how long it has been playing.</summary>
    public CinematicMusic MusicAt(int tick) =>
        // A tick that draws nothing is after all the shot's times.
        At(tick) is { } now ? CinematicMusic.At(Cinematic, now.Shot, now.Drew ? now.Time : int.MaxValue) : default;

    /// <summary>What's shown at a tick, or at the nearest there is; null for one with nothing in it.</summary>
    public CinematicMoment? At(int tick) => _moments.Length == 0 ? null : _moments[Math.Clamp(tick, 0, _moments.Length - 1)];

    /// <summary>The shot that a tick is in, the last for one after them all, or −1 with none. Of two that dissolve it's the one that's more to be seen.</summary>
    public int ShotAt(int tick)
    {
        for (var i = 0; i < _shots.Length; i++)
        {
            if (tick < (i + 1 < _shots.Length ? _shots[i + 1].First + _shots[i + 1].Dissolve / 2 : _shots[i].End))
                return i;
        }
        return _shots.Length - 1;
    }

    /// <summary>The time a shot's scene is posed at on a tick, or null where it isn't in the picture then.</summary>
    public int? PosedAt(int shot, int tick) => At(tick) is not { } now ? null : now.Shot == shot ? now.Time : now.Leaving is { } leaving && leaving.Shot == shot ? leaving.Time : null;

    /// <summary>The tick that a player of the same cinematic is on, by the one it was on before its last step (-1 as it begins): one that draws nothing is the one after that.</summary>
    public int TickOf(CinematicPlayer player, int before) => player.Drew ? _shots[player.ShotIndex].First + player.Time - 2 : before + 1;

    /// <summary>The tick on which a shot's captions and fades are at a time of theirs. The shot's end doesn't stop it: they count what's drawn after it too.</summary>
    public int TickAt(int shot, int time) => time <= 1 ? _shots[shot].First : After(_shots[shot].First, time) - 1;

    /// <summary>The time that a shot's captions and fades are at on one of its ticks: what one that's to come then says. 0 for the shot's first, as the game's own say.</summary>
    public int TimeAt(int shot, int tick) => tick <= _shots[shot].First ? 0 : Math.Min(Between(_shots[shot].First, tick) + 1, Math.Max(_shots[shot].Drawn, 0));

    /// <summary>How many pictures are drawn from a tick to another, as captions and fades count them.</summary>
    public int Between(int from, int to) => Drawn(to) - Drawn(from);

    /// <summary>The tick after so many more pictures.</summary>
    public int After(int tick, int pictures)
    {
        if (pictures <= 0)
            return tick;
        var want = Drawn(tick) + pictures;
        if (want > _drawn[^1])
            return Length + want - _drawn[^1];
        // The first tick by which there have been as many.
        var at = Array.BinarySearch(_drawn, want);
        while (at > 0 && _drawn[at - 1] == want)
            at--;
        return at;
    }

    // Past its end, each tick counts.
    private int Drawn(int tick) => tick > Length ? _drawn[^1] + tick - Length : _drawn[Math.Max(0, tick)];

    /// <summary>What becomes of a caption that isn't what it says, or of a fade, in words; null for one that shows as it's set.</summary>
    public string? Says(CinematicPick pick)
    {
        var isCaption = pick.Lane == CinematicLane.Captions;
        foreach (var m in isCaption ? Captions : Fades)
        {
            if ((m.Shot, m.At) != pick.Place)
                continue;
            var (start, drawn) = (isCaption ? Cinematic.Shots[m.Shot].Captions[m.At].Start : Cinematic.Shots[m.Shot].Fades[m.At].Start, _shots[m.Shot].Drawn);
            return m.Fault switch
            {
                CinematicFault.Never when start > drawn => $"It never shows: it's set to start {Seconds(start - drawn)} after its shot has ended.",
                CinematicFault.Never => $"It never shows: nothing's drawn from when it's set to start, or one before it in the shot's list comes later.",
                CinematicFault.Cut => $"It's cut short after {Seconds(Between(m.First, m.End))}, by {(m.By is not { } by ? "the cinematic's end" : isCaption ? $"“{Cinematic.Shots[by.Shot].Captions[by.At].Text.Trim()}”" : "the next fade")}.",
                CinematicFault.Late => $"It comes {Seconds(Between(m.From, m.First))} later than it's set to, as one before it in the shot's list comes first.",
                _ => null,
            };
        }
        return null;
    }

    /// <summary>So many ticks as seconds: "2.5 s".</summary>
    public static string Seconds(int ticks) => string.Create(CultureInfo.InvariantCulture, $"{ticks / 60f:0.0#} s");

    /// <summary>A tick as a clock has it: "1:05.3".</summary>
    public static string Clock(int tick) => string.Create(CultureInfo.InvariantCulture, $"{tick / 3600}:{tick % 3600 / 60:00}.{tick % 60 / 6}");

    private sealed class Shown
    {
        public int First, End, Pictures;
    }

    private static void Note(Dictionary<(int, int), Shown> all, (int, int)? place, int tick)
    {
        if (place is not { } at)
            return;
        if (!all.TryGetValue(at, out var shown))
            all[at] = shown = new Shown { First = tick };
        (shown.End, shown.Pictures) = (tick + 1, shown.Pictures + 1);
    }

    private CinematicMark Marked(Dictionary<(int, int), Shown> all, (int Shot, int At) place, int from, int full, int to, int needs, Func<CinematicMoment, (int, int)?> of)
    {
        if (!all.TryGetValue(place, out var shown))
            return new CinematicMark(place.Shot, place.At, from, full, to, from, from, CinematicFault.Never);
        var next = shown.End;
        while (next < Length && !_moments[next].Drew)
            next++;
        var fault = shown.Pictures < needs ? CinematicFault.Cut : shown.First > from ? CinematicFault.Late : CinematicFault.None;
        return new CinematicMark(place.Shot, place.At, from, full, to, shown.First, shown.End, fault, next < Length ? of(_moments[next]) : null);
    }
}
