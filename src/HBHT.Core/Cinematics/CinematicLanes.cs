using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A lane of a timeline, from the top.</summary>
public enum CinematicLane
{
    Ruler,
    Shots,

    /// <summary>The keys of a composed shot's camera, for the one that's chosen or under the playhead.</summary>
    Camera,

    /// <summary>When that camera shakes.</summary>
    Shakes,

    /// <summary>What its weather and wind come to, and when lightning strikes.</summary>
    Weather,

    /// <summary>What burns and bursts in it.</summary>
    Effects,

    /// <summary>The same shot's cast, a row for each.</summary>
    Cast,
    Captions,
    Fades,

    /// <summary>The sounds that were put in, of all the shots.</summary>
    Sounds,
    Music,
}

/// <summary>What there is on a timeline to pick, by its shot and, for a caption, a fade or a sound, its place in the shot's list; for a key or a shake of the shot's camera or something of one of its cast, <paramref name="At"/> is its tick in the shot.</summary>
/// <param name="Who">Whose it is, of the shot's cast, by their key, or which of its effects.</param>
/// <param name="Part">What of theirs it is.</param>
public readonly record struct CinematicPick(CinematicLane Lane, int Shot, int At = 0, string? Who = null, ShotCastPart Part = ShotCastPart.Member)
{
    /// <summary>One of a shot's cast.</summary>
    public static CinematicPick Of(int shot, string who) => new(CinematicLane.Cast, shot, 0, who);

    /// <summary>The move that a shot's camera goes by in place of its keys.</summary>
    public static CinematicPick MoveOf(int shot) => new(CinematicLane.Camera, shot, 0, null, ShotCastPart.Move);

    public bool IsMove => Part == ShotCastPart.Move;

    /// <summary>A shot's dissolving in from the one before it.</summary>
    public static CinematicPick DissolveInto(int shot) => new(CinematicLane.Shots, shot, 0, null, ShotCastPart.Dissolve);

    public bool IsDissolve => Part == ShotCastPart.Dissolve;

    /// <summary>One of a shot's effects.</summary>
    public static CinematicPick EffectOf(int shot, string key) => new(CinematicLane.Effects, shot, 0, key);

    /// <summary>A key of a shot's weather, or a stroke of its lightning.</summary>
    public static CinematicPick AirOf(int shot, int tick, bool isLightning) => new(CinematicLane.Weather, shot, tick, null, isLightning ? ShotCastPart.Lightning : ShotCastPart.Member);

    public bool IsLightning => Part == ShotCastPart.Lightning;

    public (int, int) Place => (Shot, At);
}

/// <summary>Something on a lane.</summary>
/// <param name="First">The tick it's from, to <paramref name="End"/>.</param>
/// <param name="Full">For a fade, the tick it's all its colour by.</param>
/// <param name="Row">How many rows down its lane it is: those that never show are under the others.</param>
public readonly record struct CinematicBar(CinematicPick Pick, int First, int Full, int End, int Row, CinematicFault Fault = CinematicFault.None);

/// <summary>Where one shot follows another, on the music lane, where the music of the first can go on into the second.</summary>
/// <param name="Shot">The shot after it.</param>
/// <param name="GoesOn">Whether it does.</param>
public readonly record struct CinematicCut(int Shot, int Tick, bool GoesOn);

/// <summary>What part of a bar is at a point.</summary>
public enum CinematicPart
{
    /// <summary>None of one.</summary>
    None,
    Body,
    Start,
    End,

    /// <summary>Where a fade has come to its colour.</summary>
    Full,
}

/// <summary>What's at a point of a timeline.</summary>
/// <param name="Tick">The tick that's over or under it.</param>
/// <param name="Who">Whose row it's on, for one of the cast's.</param>
public readonly record struct CinematicHit(CinematicLane? Lane, CinematicPart Part, CinematicBar? Bar, int Tick, string? Who = null);

/// <summary>A row of the cast's lane: one of them, folded to a line or open.</summary>
/// <param name="At">Their place in the cast.</param>
/// <param name="Y">From the timeline's top.</param>
public readonly record struct CinematicRow(int At, string Who, bool IsOpen, float Y, float High);

/// <summary>
/// Which of the lanes there are for what a cinematic's composed shots may have and mostly don't, so that one that would be empty takes no room, and nothing moves as the playhead goes from one shot to the next.
/// </summary>
/// <param name="Shakes">Whether any of their cameras shakes.</param>
/// <param name="Weather">Whether any one's weather changes, or lightning strikes.</param>
/// <param name="Effects">How many rows the effects need, in the shot that has the most at once: none where no shot has any.</param>
/// <param name="EndOf">The tick from which no more of an effect comes, which for one that plays once is its own to say.</param>
public sealed record CinematicExtras(bool Shakes, bool Weather, int Effects, Func<ShotEffect, int> EndOf)
{
    /// <summary>The most rows there are: past that, effects are over one another.</summary>
    public const int MostRows = 3;

    public static CinematicExtras None { get; } = new(false, false, 0, e => e.Tick + (e.Length ?? 60));

    /// <summary>What a cinematic's shots need.</summary>
    public static CinematicExtras Of(IEnumerable<ShotRecord> shots, Func<ShotEffect, int> endOf)
    {
        var all = shots.ToList();
        return new CinematicExtras(all.Exists(s => s.Camera.Shakes is { Count: > 0 }), all.Exists(s => s.Weather is { } w && (w.Path.Count > 0 || w.Lightning is { Count: > 0 })),
            all.Select(s => RowsOf(s, endOf).Values.DefaultIfEmpty(-1).Max() + 1).DefaultIfEmpty(0).Max(), endOf);
    }

    /// <summary>The row that each of a shot's effects is on, by their keys: clear of those that go on beside it, while there's room.</summary>
    public static IReadOnlyDictionary<string, int> RowsOf(ShotRecord shot, Func<ShotEffect, int> endOf) => RowsOf(shot.Effects ?? [], e => e.Key, e => e.Tick, endOf);

    /// <summary>The row that each of what goes on beside others is on, by its key.</summary>
    public static IReadOnlyDictionary<TKey, int> RowsOf<T, TKey>(IEnumerable<T> all, Func<T, TKey> keyOf, Func<T, int> firstOf, Func<T, int> endOf) where TKey : notnull
    {
        var (rows, ends) = (new Dictionary<TKey, int>(), new List<int>());
        foreach (var one in all.OrderBy(firstOf))
        {
            var row = ends.FindIndex(e => e <= firstOf(one));
            if (row < 0 && ends.Count < MostRows)
            {
                ends.Add(0);
                row = ends.Count - 1;
            }
            // With none free it's over the one that's over the soonest.
            else if (row < 0)
                row = ends.IndexOf(ends.Min());
            ends[row] = Math.Max(ends[row], endOf(one));
            rows[keyOf(one)] = row;
        }
        return rows;
    }
}

/// <summary>
/// Where everything on a cinematic's timeline is drawn, and what's at a point of it (docs/systems/editor.md#a-cinematics-timeline): a ruler with a lane under it for each of the shots, captions, fades and music, zoomed
/// and scrolled along the clock. In pixels from the timeline's top left.
/// </summary>
public sealed class CinematicLanes
{
    public const float RulerHigh = 22, ShotHigh = 60, RowHigh = 24, KeysHigh = 34, ShakesHigh = 18, WeatherHigh = 18, EffectHigh = 17, SoundHigh = 18, MusicHigh = 22, Gap = 4;

    /// <summary>How tall one of the cast's row is, folded, and open: their marks, what they do and what they hold, one under another. However many there are, no more than <see cref="CastMost"/> of them is in sight.</summary>
    public const float FoldedHigh = 18, MarksHigh = 18, CuesHigh = 17, HoldsHigh = 15, OpenHigh = MarksHigh + CuesHigh + HoldsHigh, CastMost = OpenHigh + 4 * FoldedHigh;

    /// <summary>How wide a key's mark is, about its tick.</summary>
    public const float KeyWide = 13;

    /// <summary>As near as a tick is wide enough to see and to put things on.</summary>
    public const double ZoomMost = 8;

    /// <summary>How near something is to be, to be snapped to.</summary>
    public const float Near = 7;

    // How far either side of an edge it's taken hold of, and the most of a bar that each takes.
    private const float Edge = 5, EdgeShare = 0.3f;

    // How much there is to see past the end, where a shot can be put.
    private const float Beyond = 60;

    private CinematicTimeline? _timeline;
    private bool _isFitted = true;
    private int _captionRows = 1, _fadeRows = 1, _soundRows;

    public CinematicTimeline? Timeline => _timeline;

    /// <summary>The keys of the composed shot whose camera has the lane, or null for none.</summary>
    public ShotKeys? Camera { get; private set; }

    /// <summary>The same shot's cast, or null for none.</summary>
    public ShotCast? Cast { get; private set; }

    /// <summary>Whether there's a lane for a camera, which there is while the cinematic has a composed shot at all, so that nothing moves as the playhead goes from one shot to the next.</summary>
    public bool HasCamera => _timeline?.Cinematic.Shots.Any(s => s.Shot is not null) == true;

    /// <summary>Which lanes there are beside those that there always are.</summary>
    public CinematicExtras Extras { get; private set; } = CinematicExtras.None;

    /// <summary>The sounds that were put in, on the clock.</summary>
    public IReadOnlyList<CinematicSpot> Sounds { get; private set; } = [];

    public float Width { get; private set; }

    /// <summary>How many pixels a tick is.</summary>
    public double Zoom { get; private set; } = 0.1;

    /// <summary>The tick at the left edge.</summary>
    public double Scroll { get; private set; }

    /// <summary>Every bar, those drawn over others last.</summary>
    public IReadOnlyList<CinematicBar> Bars { get; private set; } = [];

    /// <summary>How tall all of it is.</summary>
    public float Height => TopOf(CinematicLane.Music) + MusicHigh + Gap;

    /// <summary>Shows a cinematic, or the same one after a change, from where it's zoomed and scrolled to; all of it is in sight until it's been zoomed.</summary>
    /// <param name="camera">The keys of the composed shot that's worked on.</param>
    /// <param name="cast">Its cast.</param>
    /// <param name="most">How many the largest cast of the cinematic's shots has, for which there's room whichever shot it is, so that nothing moves as one goes to the next.</param>
    /// <param name="extras">Which of the other lanes there are for the cinematic's shots, or null to go by the one that's worked on.</param>
    /// <param name="sounds">Its sounds (<see cref="CinematicSounds.SpotsOf"/>), which have a lane once there are any.</param>
    public void Show(CinematicTimeline timeline, ShotKeys? camera = null, ShotCast? cast = null, int most = 0, CinematicExtras? extras = null, IReadOnlyList<CinematicSpot>? sounds = null)
    {
        Extras = extras ?? (camera is null ? CinematicExtras.None : CinematicExtras.Of([camera.Record], CinematicExtras.None.EndOf));
        (_timeline, Camera, Cast, Sounds) = (timeline, camera, cast, sounds ?? []);
        _most = Math.Max(most, cast?.Lanes.Count ?? 0);
        LayRows();
        var bars = new List<CinematicBar>();
        for (var i = 0; i < timeline.Shots.Count; i++)
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Shots, i), timeline.Shots[i].First, timeline.Shots[i].End, timeline.Shots[i].End, 0));
        // Over the shots, as it's of two of them.
        for (var i = 0; i < timeline.Shots.Count; i++)
        {
            if (timeline.Shots[i] is { Dissolve: > 0 and var over, First: var from })
                bars.Add(new CinematicBar(CinematicPick.DissolveInto(i), from, from, from + over, 0));
        }
        if (camera?.Move is { } move)
        {
            var (from, to) = (TickOf(timeline, camera.Shot, move.Start), TickOf(timeline, camera.Shot, move.End));
            bars.Add(new CinematicBar(CinematicPick.MoveOf(camera.Shot), from, to, to + 1, 0, move.Length == 0 || move.Start > camera.Last ? CinematicFault.Never : CinematicFault.None));
        }
        foreach (var mark in camera?.Marks ?? [])
        {
            var tick = TickOf(timeline, camera!.Shot, mark.Tick);
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Camera, camera.Shot, mark.Tick), tick, tick, tick + 1, 0, mark.Fault == ShotKeyFault.None ? CinematicFault.None : CinematicFault.Never));
        }
        foreach (var shake in camera?.Record.Camera.Shakes ?? [])
        {
            var (from, to) = (TickOf(timeline, camera!.Shot, shake.Tick), TickOf(timeline, camera.Shot, shake.Tick + shake.Length));
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Shakes, camera.Shot, shake.Tick), from, from, Math.Max(to, from + 1), 0, shake.Tick > camera.Last || shake.Tick + shake.Length <= 1 ? CinematicFault.Never : CinematicFault.None));
        }
        foreach (var key in Extras.Weather ? camera?.Record.Weather?.Path ?? [] : [])
            PutAir(key.Tick, false);
        foreach (var stroke in Extras.Weather ? camera?.Record.Weather?.Lightning ?? [] : [])
            PutAir(stroke.Tick, true);
        if (Extras.Effects > 0 && camera?.Record is { Effects: { } effects } its)
        {
            var rows = CinematicExtras.RowsOf(its, Extras.EndOf);
            foreach (var effect in effects)
            {
                var until = Extras.EndOf(effect);
                var (from, to) = (TickOf(timeline, camera.Shot, effect.Tick), TickOf(timeline, camera.Shot, until));
                bars.Add(new CinematicBar(CinematicPick.EffectOf(camera.Shot, effect.Key), from, from, Math.Max(to, from + 1), Math.Min(rows[effect.Key], Extras.Effects - 1), effect.Tick > camera.Last || until <= 1 ? CinematicFault.Never : CinematicFault.None));
            }
        }

        void PutAir(int on, bool isLightning)
        {
            var tick = TickOf(timeline, camera!.Shot, on);
            bars.Add(new CinematicBar(CinematicPick.AirOf(camera.Shot, on, isLightning), tick, tick, tick + 1, 0, on > camera.Last ? CinematicFault.Never : CinematicFault.None));
        }

        foreach (var (lane, row) in (cast?.Lanes ?? []).Select((l, i) => (l, i)))
        {
            foreach (var cue in lane.Cues)
                PutCast(ShotCastPart.Cue, cue.Tick, cue.End, cue.Fault switch { ShotCueFault.None => CinematicFault.None, ShotCueFault.Short or ShotCueFault.OnTheWay => CinematicFault.Cut, _ => CinematicFault.Never });
            foreach (var hold in lane.Holds)
                PutCast(ShotCastPart.Hold, hold.Tick, hold.End, hold.IsPast ? CinematicFault.Never : CinematicFault.None);
            foreach (var mark in lane.Marks)
                PutCast(ShotCastPart.Mark, mark.Tick, mark.Tick, mark.IsPast ? CinematicFault.Never : CinematicFault.None);

            void PutCast(ShotCastPart part, int tick, int until, CinematicFault fault)
            {
                var (from, end) = (TickOf(timeline, cast!.Shot, tick), TickOf(timeline, cast.Shot, until));
                bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Cast, cast.Shot, tick, lane.Key, part), from, end, Math.Max(end, from + 1), row, fault));
            }
        }
        _captionRows = Put(CinematicLane.Captions, timeline.Captions);
        _fadeRows = Put(CinematicLane.Fades, timeline.Fades);
        var beside = CinematicExtras.RowsOf(Sounds, s => (s.Shot, s.At), s => s.First, s => Math.Max(s.End, s.First + 1));
        _soundRows = beside.Values.DefaultIfEmpty(-1).Max() + 1;
        foreach (var sound in Sounds)
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Sounds, sound.Shot, sound.At), sound.First, sound.First, Math.Max(sound.End, sound.First + 1), beside[(sound.Shot, sound.At)], sound.Fault));
        foreach (var piece in timeline.Music)
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Music, piece.Shot), piece.First, piece.End, piece.End, 0));
        Bars = bars;
        Refit();

        int Put(CinematicLane lane, IReadOnlyList<CinematicMark> marks)
        {
            // Those that show come one after another. The others are under them, clear of each other.
            var ends = new List<int>();
            foreach (var m in marks.OrderBy(m => m.From))
            {
                var row = 0;
                var (first, end) = m.Fault == CinematicFault.Never ? (m.From, Math.Max(m.To, m.From + 1)) : (m.First, m.End);
                if (m.Fault == CinematicFault.Never)
                {
                    var free = ends.FindIndex(e => e <= first);
                    if (free < 0)
                    {
                        ends.Add(0);
                        free = ends.Count - 1;
                    }
                    (ends[free], row) = (end, free + 1);
                }
                bars.Add(new CinematicBar(new CinematicPick(lane, m.Shot, m.At), first, Math.Clamp(m.Full, first, end), end, row, m.Fault));
            }
            return ends.Count + 1;
        }
    }

    /// <summary>The tick of the timeline that a composed shot's tick is at: its first for one before its first picture, and after its last, past its end.</summary>
    public static int TickOf(CinematicTimeline timeline, int shot, int tick) => timeline.Shots[shot].First + Math.Max(tick, 1) - 1;

    public CinematicBar? BarOf(CinematicPick pick)
    {
        foreach (var bar in Bars)
        {
            if (bar.Pick == pick)
                return bar;
        }
        return null;
    }

    // ---- Along it -----------------------------------------------------------------------------------------------------------

    public float X(double tick) => (float)((tick - Scroll) * Zoom);

    /// <summary>The tick at a place across, which may be before the first or after the last.</summary>
    public int TickAt(float x) => (int)Math.Floor(x / Zoom + Scroll + 1e-6);

    /// <summary>The edge between two ticks that's nearest to a place across: that before the tick it's told by.</summary>
    public int EdgeAt(float x) => (int)Math.Round(x / Zoom + Scroll);

    // Half a minute where there's nothing yet.
    private int Length => _timeline is { Shots.Count: > 0 } ? Math.Max(_timeline.Length, 60) : 1800;

    private double ZoomLeast => Math.Max(1e-4, Math.Max(40, Width - Beyond) / Length);

    // With what never shows past the end, if there's any.
    private double ScrollMost => Math.Max(0, Math.Max(Length, Bars.Count == 0 ? 0 : Bars.Max(b => b.End)) + Beyond / Zoom - Width / Zoom);

    public void SetWidth(float width)
    {
        Width = width;
        Refit();
    }

    /// <summary>Has all of it in sight, and goes on having it as it grows.</summary>
    public void Fit()
    {
        _isFitted = true;
        Refit();
    }

    private void Refit()
    {
        if (_isFitted)
            (Zoom, Scroll) = (Math.Min(ZoomLeast, ZoomMost), 0);
        else
            SetScroll(Scroll);
    }

    /// <summary>Zooms by a factor, with what's at a place across staying there.</summary>
    public void ZoomBy(double factor, float x)
    {
        var at = x / Zoom + Scroll;
        var least = Math.Min(ZoomLeast, ZoomMost);
        Zoom = Math.Clamp(Zoom * factor, least, ZoomMost);
        _isFitted = Zoom <= least;
        SetScroll(at - x / Zoom);
    }

    public void SetScroll(double tick) => Scroll = Math.Clamp(tick, 0, ScrollMost);

    /// <summary>Scrolls by pixels.</summary>
    public void ScrollBy(double pixels) => SetScroll(Scroll + pixels / Zoom);

    /// <summary>Has a tick in sight, scrolling no more than it must, or as it's played, a page at a time.</summary>
    public void Bring(int tick, bool isPlayed = false)
    {
        var x = X(tick);
        var margin = Math.Min(24, Width / 4);
        if (x > Width - margin)
            SetScroll(isPlayed ? tick - margin / Zoom : tick - (Width - margin) / Zoom);
        else if (x < margin && (x < 0 || !isPlayed))
            SetScroll(tick - margin / Zoom);
    }

    /// <summary>The ticks the ruler has a line at, and which of them say their time: a round number of seconds or ticks apart, by how near it's looked at.</summary>
    public IEnumerable<(int Tick, bool IsMain)> Lines()
    {
        const float Apart = 64;
        var (main, small) = Steps.FirstOrDefault(s => s.Main * Zoom >= Apart, Steps[^1]);
        for (var tick = (long)Math.Floor(Scroll / small) * small; X(tick) <= Width; tick += small)
        {
            if (tick >= 0)
                yield return ((int)tick, tick % main == 0);
        }
    }

    private static readonly (int Main, int Small)[] Steps = [(10, 1), (30, 5), (60, 10), (120, 30), (300, 60), (600, 120), (900, 300), (1800, 300), (3600, 600), (7200, 1800), (18000, 3600), (36000, 7200)];

    // ---- Down it -----------------------------------------------------------------------------------------------------------

    public float TopOf(CinematicLane lane) => lane switch
    {
        CinematicLane.Ruler => 0,
        CinematicLane.Shots => RulerHigh + Gap,
        CinematicLane.Camera => TopOf(CinematicLane.Shots) + ShotHigh + Gap,
        CinematicLane.Shakes => TopOf(CinematicLane.Camera) + (HasCamera ? KeysHigh + Gap : 0),
        CinematicLane.Weather => Under(CinematicLane.Shakes),
        CinematicLane.Effects => Under(CinematicLane.Weather),
        CinematicLane.Cast => Under(CinematicLane.Effects),
        CinematicLane.Captions => TopOf(CinematicLane.Cast) + (HasCamera ? CastHigh + Gap : 0),
        CinematicLane.Fades => TopOf(CinematicLane.Captions) + _captionRows * RowHigh + Gap,
        CinematicLane.Sounds => TopOf(CinematicLane.Fades) + _fadeRows * RowHigh + Gap,
        _ => Under(CinematicLane.Sounds),
    };

    // One that isn't there takes no gap either.
    private float Under(CinematicLane lane) => TopOf(lane) + (HeightOf(lane) is > 0 and var high ? high + Gap : 0);

    public float HeightOf(CinematicLane lane) => lane switch
    {
        CinematicLane.Ruler => RulerHigh,
        CinematicLane.Shots => ShotHigh,
        CinematicLane.Camera => HasCamera ? KeysHigh : 0,
        CinematicLane.Shakes => HasCamera && Extras.Shakes ? ShakesHigh : 0,
        CinematicLane.Weather => HasCamera && Extras.Weather ? WeatherHigh : 0,
        CinematicLane.Effects => HasCamera ? Extras.Effects * EffectHigh : 0,
        CinematicLane.Cast => HasCamera ? CastHigh : 0,
        CinematicLane.Captions => _captionRows * RowHigh,
        CinematicLane.Fades => _fadeRows * RowHigh,
        CinematicLane.Sounds => _soundRows * SoundHigh,
        _ => MusicHigh,
    };

    // ---- The cast's rows ----------------------------------------------------------------------------------------------------

    private int _most, _firstRow;
    private string? _open;

    // By whole rows, so that a little more or less room moves nothing.
    private float CastHigh => _most == 0 ? FoldedHigh : OpenHigh + Math.Min(_most - 1, (int)Math.Clamp((_room - OpenHigh) / FoldedHigh, 0, (CastMost - OpenHigh) / FoldedHigh)) * FoldedHigh;

    private float _room = CastMost;

    /// <summary>Has the cast's rows keep to the room there is, so that the lanes under them stay in sight in a low window: whoever's is open is seen however little that is.</summary>
    /// <returns>Whether that's more or less than it was, and everything under them elsewhere.</returns>
    public bool SetCastRoom(float room)
    {
        var was = CastHigh;
        _room = room;
        if (CastHigh == was)
            return false;
        LayRows(bringsOpen: true);
        return true;
    }

    /// <summary>The rows of the cast that are in sight, whole, from the top. One of them's always open, so that choosing another only has the two change places.</summary>
    public IReadOnlyList<CinematicRow> Rows { get; private set; } = [];

    /// <summary>How many of the cast are over those in sight, and how many under them.</summary>
    public (int Over, int Under) Hidden => Rows.Count == 0 ? (0, Cast?.Lanes.Count ?? 0) : (Rows[0].At, Cast!.Lanes.Count - Rows[^1].At - 1);

    /// <summary>Opens one of the cast's row, which brings it in sight.</summary>
    public void Open(string who)
    {
        if (_open == who && Rows.Any(r => r.Who == who))
            return;
        _open = who;
        LayRows(bringsOpen: true);
    }

    /// <summary>Scrolls the cast by rows.</summary>
    /// <returns>Whether there was any further to go.</returns>
    public bool ScrollCast(int by)
    {
        var was = _firstRow;
        _firstRow = Math.Clamp(_firstRow + by, 0, Math.Max(0, (Cast?.Lanes.Count ?? 0) - 1));
        // No further than has the last of them at the bottom.
        while (by > 0 && _firstRow > was && Fits(_firstRow - 1) == Cast!.Lanes.Count - _firstRow + 1)
            _firstRow--;
        LayRows();
        return _firstRow != was;
    }

    /// <summary>How many rows are in sight from one of them on.</summary>
    private int Fits(int from)
    {
        var (many, high) = (0, 0f);
        for (var i = from; i < Cast!.Lanes.Count && high + HighOf(i) <= CastHigh + 0.5f; i++)
            (many, high) = (many + 1, high + HighOf(i));
        return many;
    }

    private float HighOf(int row) => Cast!.Lanes[row].Key == _open ? OpenHigh : FoldedHigh;

    private void LayRows(bool bringsOpen = false)
    {
        if (Cast is not { Lanes: { Count: > 0 } lanes })
        {
            Rows = [];
            return;
        }
        if (Cast.Of(_open) is null)
            _open = lanes[0].Key;
        var open = lanes.ToList().FindIndex(l => l.Key == _open);
        _firstRow = Math.Clamp(_firstRow, 0, lanes.Count - 1);
        if (bringsOpen)
        {
            _firstRow = Math.Min(_firstRow, open);
            while (_firstRow < open && _firstRow + Fits(_firstRow) <= open)
                _firstRow++;
        }
        // Room that's left at the bottom is the rows' above.
        while (_firstRow > 0 && _firstRow - 1 + Fits(_firstRow - 1) >= lanes.Count)
            _firstRow--;
        var y = TopOf(CinematicLane.Cast);
        var rows = new List<CinematicRow>();
        for (var i = _firstRow; i < _firstRow + Fits(_firstRow); i++)
        {
            rows.Add(new CinematicRow(i, lanes[i].Key, i == open, y, HighOf(i)));
            y += HighOf(i);
        }
        Rows = rows;
    }

    private (float Y, float High)? PlaceOf(string who, ShotCastPart part)
    {
        foreach (var row in Rows)
        {
            if (row.Who != who)
                continue;
            return (row.IsOpen, part) switch
            {
                (true, ShotCastPart.Mark) => (row.Y, MarksHigh),
                (true, ShotCastPart.Cue) => (row.Y + MarksHigh, CuesHigh - 1),
                (true, _) => (row.Y + MarksHigh + CuesHigh, HoldsHigh - 2),
                (_, ShotCastPart.Mark) => (row.Y, FoldedHigh / 2 + 1),
                (_, ShotCastPart.Cue) => (row.Y + FoldedHigh / 2 + 1, FoldedHigh / 2 - 2),
                // What's held is only to be seen where there's room to say it.
                _ => null,
            };
        }
        return null;
    }

    /// <summary>Where the middle of a key's mark is, on a tick of the timeline: in the middle of that, once it's wide enough to tell, and where all of the first of them can be seen.</summary>
    public float KeyX(int tick) => X(tick) + (float)Math.Min(Zoom / 2, 4) is var x && tick == 0 && Scroll <= 0 ? Math.Max(x, KeyWide / 2) : x;

    /// <summary>Where a bar is: its left, top, width and height.</summary>
    public (float X, float Y, float Width, float Height) PlaceOf(CinematicBar bar)
    {
        var (x, end) = (X(bar.First), X(bar.End));
        var lane = bar.Pick.Lane;
        // A key is a moment, so its mark is about it.
        if (bar.Pick.IsMove)
            return (x, TopOf(lane) + 4, Math.Max(end - x, 6), KeysHigh - 8);
        if (lane == CinematicLane.Camera)
            return (KeyX(bar.First) - KeyWide / 2, TopOf(lane), KeyWide, KeysHigh);
        if (lane == CinematicLane.Weather)
            return (KeyX(bar.First) - KeyWide / 2, TopOf(lane), KeyWide, WeatherHigh);
        if (lane == CinematicLane.Effects)
            return (x, TopOf(lane) + bar.Row * EffectHigh, Math.Max(end - x, 4), EffectHigh - 1);
        if (lane == CinematicLane.Sounds)
            return (x, TopOf(lane) + bar.Row * SoundHigh, Math.Max(end - x, 4), SoundHigh - 1);
        if (lane == CinematicLane.Cast)
        {
            // One that's out of sight is nowhere.
            if (PlaceOf(bar.Pick.Who!, bar.Pick.Part) is not var (y, high))
                return (x, 0, 0, 0);
            return bar.Pick.Part == ShotCastPart.Mark ? (KeyX(bar.First) - KeyWide / 2, y, KeyWide, high) : (x, y, Math.Max(end - x, 6), high);
        }
        return (x, TopOf(lane) + bar.Row * RowHigh, Math.Max(end - x, 2), lane is CinematicLane.Captions or CinematicLane.Fades ? RowHigh - 2 : HeightOf(lane));
    }

    /// <summary>The cuts that music can go on through or does: those after a shot that has any. Where they're too near each other to press, only the first is one.</summary>
    public IEnumerable<CinematicCut> Cuts()
    {
        if (_timeline is not { } timeline)
            yield break;
        var last = float.MinValue;
        for (var i = 1; i < timeline.Shots.Count; i++)
        {
            var (tick, shot) = (timeline.Shots[i].First, timeline.Cinematic.Shots[i]);
            var x = X(tick);
            // What's heard till the cut, but for the tick before it, which draws nothing.
            if (x - last < 2 * CutNear || !shot.MusicGoesOn && CinematicMusic.At(timeline.Cinematic, i - 1, 2).Sequence is null)
                continue;
            last = x;
            yield return new CinematicCut(i, tick, shot is { MusicGoesOn: true, Music: null });
        }
    }

    /// <summary>The cut that a point on the music lane is on, or null.</summary>
    public CinematicCut? CutAt(float x, float y)
    {
        if (y < TopOf(CinematicLane.Music) || y >= TopOf(CinematicLane.Music) + MusicHigh)
            return null;
        foreach (var cut in Cuts())
        {
            if (Math.Abs(x - X(cut.Tick)) <= CutNear)
                return cut;
        }
        return null;
    }

    /// <summary>Where shots meet with a cut, by the later of the two, with room there to press on it to have that dissolve in.</summary>
    public IEnumerable<(int Shot, int Tick)> Meets()
    {
        if (_timeline is not { } timeline)
            yield break;
        var last = float.MinValue;
        for (var i = 1; i < timeline.Shots.Count; i++)
        {
            var x = X(timeline.Shots[i].First);
            if (timeline.Shots[i].Dissolve > 0 || x - last < 3 * CutNear)
                continue;
            last = x;
            yield return (i, timeline.Shots[i].First);
        }
    }

    /// <summary>How far down the shots' lane what's pressed to have two dissolve is, and how far about that it's taken as on it.</summary>
    public const float MeetsAt = ShotHigh - 10;

    /// <summary>The shot whose meeting with the one before a point is on, or null.</summary>
    public int? MeetAt(float x, float y)
    {
        if (Math.Abs(y - TopOf(CinematicLane.Shots) - MeetsAt) > CutNear)
            return null;
        foreach (var (shot, tick) in Meets())
        {
            if (Math.Abs(x - X(tick)) <= CutNear)
                return shot;
        }
        return null;
    }

    /// <summary>How far either side of a cut is taken as on it.</summary>
    public const float CutNear = 8;

    /// <summary>What's at a point. Near an edge it's the edge, though never so much of a short bar that it couldn't be moved.</summary>
    /// <param name="chosen">What's chosen, whose edges come before those of what's beside it.</param>
    public CinematicHit At(float x, float y, CinematicPick? chosen = null)
    {
        CinematicLane? lane = null;
        foreach (var l in Enum.GetValues<CinematicLane>())
        {
            if (y >= TopOf(l) && y < TopOf(l) + HeightOf(l))
                lane = l;
        }
        var tick = TickAt(x);
        var who = lane == CinematicLane.Cast ? Rows.Where(r => y >= r.Y && y < r.Y + r.High).Select(r => r.Who).FirstOrDefault() : null;
        var best = new CinematicHit(lane, CinematicPart.None, null, tick, who);
        var (nearest, isChosen) = (float.MaxValue, false);
        foreach (var bar in Bars)
        {
            var (left, top, width, height) = PlaceOf(bar);
            if (y < top || y >= top + height || x < left - Edge || x > left + width + Edge)
                continue;
            var (part, off) = PartAt(bar, x, left, width);
            // Of two that meet, the one the point is in.
            off += x >= left && x < left + width ? 0 : 0.5f;
            var its = bar.Pick == chosen;
            if (part == CinematicPart.None || isChosen && !its || isChosen == its && off >= nearest)
                continue;
            (best, nearest, isChosen) = (best with { Part = part, Bar = bar }, off, its);
        }
        return best;
    }

    // Shots aren't stretched: a shot is as long as its length says.
    private (CinematicPart Part, float Off) PartAt(CinematicBar bar, float x, float left, float width)
    {
        if (bar.Pick.IsMove)
            return x >= left && x < left + width ? (CinematicPart.Body, 0) : (CinematicPart.None, 0);
        if (bar.Pick is { Lane: CinematicLane.Camera or CinematicLane.Weather } or { Lane: CinematicLane.Cast, Part: ShotCastPart.Mark })
            return (CinematicPart.Body, Math.Abs(x - left - width / 2));
        // One that's over almost at once is still to be taken hold of.
        if (bar.Pick.Lane == CinematicLane.Cast)
            return (CinematicPart.Body, x >= left && x < left + width ? 0 : Edge);
        var isIn = x >= left && x < left + width;
        if (bar.Pick.IsDissolve)
        {
            var inside = Math.Min(Edge, width * EdgeShare);
            return x < left + inside ? (CinematicPart.Start, Math.Abs(x - left)) : x >= left + width - inside ? (CinematicPart.End, Math.Abs(x - left - width)) : (CinematicPart.Body, Edge - 1);
        }
        if (bar.Pick.Lane is CinematicLane.Captions or CinematicLane.Fades or CinematicLane.Shakes or CinematicLane.Effects or CinematicLane.Sounds)
        {
            var inside = Math.Min(Edge, width * EdgeShare);
            var full = X(bar.Full);
            // Where a fade is gone as it comes to its colour, it's how long it takes that's changed.
            if (bar.Pick.Lane == CinematicLane.Fades && Math.Abs(x - full) <= inside && full > left + inside && width >= 4 * Edge)
                return (CinematicPart.Full, Math.Abs(x - full));
            if (x >= left + width - inside)
                return (CinematicPart.End, Math.Abs(x - left - width));
            if (x < left + inside)
                return (CinematicPart.Start, Math.Abs(x - left));
        }
        // What's in it comes before the edge of what's beside it, but not by much.
        return isIn ? (CinematicPart.Body, Edge) : (CinematicPart.None, 0);
    }

    /// <summary>Where among the shots one let go at a place across would come: before the shot of that number, or after them all.</summary>
    public int GapAt(float x)
    {
        if (_timeline is not { } timeline)
            return 0;
        var at = x / Zoom + Scroll;
        var gap = 0;
        while (gap < timeline.Shots.Count && at > (timeline.Shots[gap].First + timeline.Shots[gap].End) / 2.0)
            gap++;
        return gap;
    }

    // ---- Snapping -----------------------------------------------------------------------------------------------------------

    /// <summary>What there is to snap to: the playhead, where shots begin, where the other captions and fades come and go, the camera's keys, and what the cast do.</summary>
    /// <param name="moved">What's being moved, which isn't snapped to itself.</param>
    public IReadOnlyList<int> Snaps(int playhead, CinematicPick? moved)
    {
        var ticks = new HashSet<int> { playhead };
        foreach (var bar in Bars)
        {
            // One that never shows is where nothing else is.
            if (bar.Pick == moved || bar.Fault == CinematicFault.Never)
                continue;
            // Two keys can't be on one tick.
            if (bar.Pick.Lane is CinematicLane.Camera or CinematicLane.Cast or CinematicLane.Weather && moved is { } its && (its.Lane, its.Who, its.Part) == (bar.Pick.Lane, bar.Pick.Who, bar.Pick.Part))
                continue;
            ticks.Add(bar.First);
            // What's held or goes on is over only as the shot is, or as what comes next begins.
            if (bar.Pick is { Lane: CinematicLane.Camera, IsMove: false } or { Lane: CinematicLane.Weather } || bar.Pick is { Lane: CinematicLane.Cast, Part: not ShotCastPart.Cue })
                continue;
            if (bar.Pick.Lane == CinematicLane.Fades)
                ticks.Add(bar.Full);
            else
                ticks.Add(bar.End);
        }
        return [.. ticks.Order()];
    }

    /// <summary>How far to shift something so that one of its edges is on something near by, with what that is; or none.</summary>
    /// <param name="edges">Where its edges are.</param>
    public (int By, int? On) Snap(IReadOnlyList<int> to, params ReadOnlySpan<int> edges)
    {
        (int By, int? On) best = (0, null);
        foreach (var edge in edges)
        {
            foreach (var tick in to)
            {
                if (Math.Abs(tick - edge) * Zoom <= Near && (best.On is null || Math.Abs(tick - edge) < Math.Abs(best.By)))
                    best = (tick - edge, tick);
            }
        }
        return best;
    }
}
