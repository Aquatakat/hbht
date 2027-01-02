using System.Numerics;

namespace HBHT.Plugins.Forms;

/// <summary>How tall a card is, and how far down it each way out leaves.</summary>
/// <param name="Port">From the card's top, where the way to what's beside it leaves: its last node's row.</param>
/// <param name="Starts">How far down it each side track that it starts is started, by the track's first node. One that isn't there is by <paramref name="Port"/>.</param>
public readonly record struct CardSize(float Height, float Port, IReadOnlyDictionary<string, float>? Starts = null);

/// <summary>The distances a <see cref="ScriptLayout"/> keeps.</summary>
/// <param name="Width">Every card's.</param>
/// <param name="Across">Between a column and the next.</param>
/// <param name="Down">Between a card and what's under it.</param>
/// <param name="Head">How far down a card its way in is, which is level with the way out that leads to it.</param>
/// <param name="Near">How far down a line goes to where ways come together: from further off there's only the name of where it goes.</param>
/// <param name="Foot">From a card's left, where a way leaves its foot, and where one from the card above comes in at its top.</param>
/// <param name="Side">From a card's right, where a way from the column beside comes in at its top.</param>
/// <param name="Out">How far under a card a way to the column before turns to its lane.</param>
/// <param name="In">How far over a card a way from the column beside turns to come in.</param>
/// <param name="Lane">Between two lanes that ways go down side by side.</param>
public sealed record LayoutGaps(float Width = 360, float Across = 64, float Down = 34, float Head = 18, float Near = 520, float Foot = 22, float Side = 40, float Out = 10, float In = 14, float Lane = 8)
{
    public float Step => Width + Across;

    /// <summary>How far down a side track's first card its name is, which is level with what starts it where there's room.</summary>
    public float TrackHead => 15;

    /// <summary>From a card's right, where the ways to what's beside it part. The lanes are beyond.</summary>
    public float Fork => Across * 0.45f;
}

/// <summary>Where a card is.</summary>
/// <param name="Column">Which column it's in, from 0.</param>
public readonly record struct CardPlace(int Column, float X, float Y, float Height)
{
    public float Bottom => Y + Height;
}

/// <summary>How a way from a card to another is shown.</summary>
public enum WayShown
{
    /// <summary>A line to the card beside it, or up to the one beside a test above, where this one goes there too.</summary>
    Across,
    /// <summary>A line straight down to the card under it.</summary>
    Down,
    /// <summary>A line from the foot of a card, down a lane between the columns, to where ways come together a little further on.</summary>
    Round,
    /// <summary>No line, only the name of where it goes: it goes back, or far.</summary>
    Named,
}

/// <summary>A way that's drawn as a line.</summary>
/// <param name="Aside">For <see cref="WayShown.Round"/>, how far its lane is from the column it comes from. Ways to the same card share one.</param>
public sealed record ScriptWay(ScriptCard From, ScriptExit Exit, ScriptCard To, WayShown Shown, float Aside = 0);

/// <summary>A line to a side track.</summary>
/// <param name="Down">How far down the card it leaves.</param>
/// <param name="Aside">How far before the track it turns.</param>
public sealed record ScriptTrackWay(ScriptCard From, ScriptCard Track, float Down, float Aside);

/// <summary>
/// Where a script's cards go, worked out from its <see cref="ScriptGraph"/> and how tall they are: the same every time, so nobody places one. A card beside another starts level with the way to it,
/// and everything hung from a card is kept clear of what's hung before it, column by column, so nothing overlaps and an edit moves only what's under it or beyond.
/// </summary>
/// <remarks>
/// The lines keep to a rule each, so that any one can be followed: a way leaves a card by its right side or its foot, and comes in at its left side or its top. What comes from the card above comes in
/// at the top's left, and what comes from the column beside at the top's right, so nothing comes in where something leaves. Ways join only where they go to the same card.
/// </remarks>
public sealed class ScriptLayout
{
    private readonly CardPlace[] _places;
    private readonly CardSize[] _sizes;
    private readonly IReadOnlyDictionary<ScriptExit, WayShown>? _lined;

    private ScriptLayout(ScriptGraph graph, LayoutGaps gaps, CardPlace[] places, CardSize[] sizes, IReadOnlyDictionary<ScriptExit, WayShown>? lined)
    {
        (Graph, Gaps, _places, _sizes, _lined) = (graph, gaps, places, sizes, lined);
        (Width, Height) = (places.Select(p => p.X + gaps.Width).DefaultIfEmpty().Max(), places.Select(p => p.Bottom).DefaultIfEmpty().Max());
    }

    public ScriptGraph Graph { get; }

    public LayoutGaps Gaps { get; }

    public float Width { get; }

    public float Height { get; }

    public CardPlace this[ScriptCard card] => _places[card.Place];

    /// <summary>Cards hung together, placed from the top left of the first: where each is, and how far up and down they reach in each column.</summary>
    private sealed class Shape
    {
        public List<(ScriptCard Card, int Column, float Y)> Cards { get; } = [];
        public List<(float Top, float Bottom)> Reach { get; } = [];
    }

    /// <summary>
    /// Places a script's cards twice: first with every way out that the cards' places don't show named on its card, then without the names of those near enough for a line
    /// (<see cref="Lined"/>), as a card that doesn't say so is shorter.
    /// </summary>
    /// <param name="size">How tall a card is, given the ways out that needn't be named on it.</param>
    public static ScriptLayout Of(ScriptGraph graph, Func<ScriptCard, IReadOnlyDictionary<ScriptExit, WayShown>, CardSize> size, LayoutGaps? gaps = null)
    {
        var none = new Dictionary<ScriptExit, WayShown>(ReferenceEqualityComparer.Instance);
        var first = Place(graph, c => size(c, none), gaps ?? new LayoutGaps(), null);
        var lined = new Dictionary<ScriptExit, WayShown>(ReferenceEqualityComparer.Instance);
        foreach (var card in graph.Cards)
        {
            foreach (var exit in card.Exits.Where(e => !card.Leads(e)))
            {
                if (first.Shown(card, exit) is not WayShown.Named and var shown)
                    lined[exit] = shown;
            }
        }
        return lined.Count == 0 ? first : Place(graph, c => size(c, lined), first.Gaps, lined);
    }

    /// <summary>The ways out that a line shows where the cards' places alone don't: those aren't named.</summary>
    public IReadOnlyDictionary<ScriptExit, WayShown> Lined => _lined ?? new Dictionary<ScriptExit, WayShown>();

    private static ScriptLayout Place(ScriptGraph graph, Func<ScriptCard, CardSize> size, LayoutGaps by, IReadOnlyDictionary<ScriptExit, WayShown>? lined)
    {
        var sizes = graph.Cards.Select(size).ToArray();
        var places = new CardPlace[graph.Cards.Count];
        var bottom = 0f;
        foreach (var root in graph.Cards.Where(c => c.Under is null))
        {
            var shape = ShapeOf(root);
            // What nothing leads to starts again at the left, under all the rest.
            foreach (var (card, column, y) in shape.Cards)
                places[card.Place] = new CardPlace(column, column * by.Step, y + bottom, sizes[card.Place].Height);
            bottom += shape.Reach.Max(r => r.Bottom) + by.Down * 2;
        }
        return new ScriptLayout(graph, by, places, sizes, lined);

        Shape ShapeOf(ScriptCard card)
        {
            var (height, port) = (sizes[card.Place].Height, sizes[card.Place].Port);
            var shape = new Shape { Cards = { (card, 0, 0) }, Reach = { (0, height) } };
            // Those to the right as far down as what they're level with, so that a side track is beside its line however long the card is, and then those below.
            foreach (var hung in card.Hung.OrderBy(h => h.Hang == ScriptHang.Below).ThenBy(h => h.Hang == ScriptHang.Below ? 0 : LevelOf(h)))
            {
                var its = ShapeOf(hung);
                var across = hung.Hang is ScriptHang.Beside or ScriptHang.Track ? 1 : 0;
                // Level with the way to it; or straight under; or, where ways come together, under all that they were.
                var least = across == 1 ? LevelOf(hung)
                    : hung.Slot is not null ? height + by.Down
                    : shape.Reach.Take(2).Max(r => r.Bottom) + by.Down;
                for (var c = 0; c < its.Reach.Count && c + across < shape.Reach.Count; c++)
                    least = Math.Max(least, shape.Reach[c + across].Bottom + by.Down - its.Reach[c].Top);
                foreach (var (at, column, y) in its.Cards)
                    shape.Cards.Add((at, column + across, y + least));
                for (var c = 0; c < its.Reach.Count; c++)
                {
                    var (top, foot) = (its.Reach[c].Top + least, its.Reach[c].Bottom + least);
                    if (c + across < shape.Reach.Count)
                        shape.Reach[c + across] = (Math.Min(shape.Reach[c + across].Top, top), Math.Max(shape.Reach[c + across].Bottom, foot));
                    else
                        shape.Reach.Add((top, foot));
                }
            }
            return shape;

            float LevelOf(ScriptCard hung) => hung.Hang == ScriptHang.Track ? Math.Max(0, (sizes[card.Place].Starts?.TryGetValue(hung.Head.Key, out var start) == true ? start : port) - by.TrackHead) : port - by.Head;
        }
    }

    /// <summary>How a way out of a card is shown. One that the cards don't show by where they are is also named on the card (<see cref="ScriptCard.Leads"/>).</summary>
    public WayShown Shown(ScriptCard from, ScriptExit exit)
    {
        if (exit.Goes != ScriptGoes.On || Graph.CardOf(exit.To) is not { } to)
            return WayShown.Named;
        if (from.Hung.FirstOrDefault(h => h.Slot == exit.Slot) is { } hung)
            return hung.Hang == ScriptHang.Beside ? WayShown.Across : WayShown.Down;
        if (_lined is not null)
            return _lined.GetValueOrDefault(exit, WayShown.Named);
        var (a, b) = (this[from], this[to]);
        // Tests one under another that go to the same card share the line to it, with nothing of their own between.
        if (to.Head.Key == exit.To && to.IsShared && b.Column == a.Column + 1 && b.Y <= a.Y && a.Y - b.Y <= Gaps.Near
            && !_places.Any(p => p.Column == b.Column && p.Y > b.Y && p.Y < a.Bottom))
            return WayShown.Across;
        // Into the middle of a card, or back up, or far, a line would only be in the way, and where it's nearly level there's no room for its turns.
        if (to.Head.Key != exit.To || b.Y - Gaps.In < a.Bottom + Gaps.Out || b.Y - a.Bottom > Gaps.Near || from.Tail.Kind != Records.ScriptNodeKind.Line)
            return WayShown.Named;
        if (a.Column == b.Column + 1)
            return WayShown.Round;
        return a.Column == b.Column && b.Y > a.Bottom && !_places.Any(p => p.Column == a.Column && p.Y > a.Y && p.Y < b.Y) ? WayShown.Down : WayShown.Named;
    }

    // ---- The lines ---------------------------------------------------------------------------------------------------------

    /// <summary>The ways that are drawn as lines, in their cards' order.</summary>
    public IReadOnlyList<ScriptWay> Ways => field ??= [.. FindWays()];

    private List<ScriptWay> FindWays()
    {
        var ways = Graph.Cards.SelectMany(c => c.Exits.Select(e => (From: c, Exit: e, Shown: Shown(c, e)))).Where(w => w.Shown != WayShown.Named)
            .Select(w => new ScriptWay(w.From, w.Exit, Graph.CardOf(w.Exit.To)!, w.Shown)).ToList();
        var aside = new Dictionary<ScriptCard, float>();
        foreach (var beside in ways.Where(w => w.Shown == WayShown.Round).GroupBy(w => this[w.To].Column))
        {
            // Ways that are side by side for a while have a lane each, those that go furthest nearest the cards they come from: one that turns off before then crosses nothing.
            var lanes = new List<List<(float Top, float Bottom)>>();
            var laneOf = new Dictionary<ScriptCard, int>();
            foreach (var to in beside.GroupBy(w => w.To).OrderByDescending(t => this[t.Key].Y))
            {
                var (top, bottom) = (to.Min(w => this[w.From].Bottom), this[to.Key].Y);
                var lane = lanes.FindIndex(l => l.All(o => o.Bottom <= top || o.Top >= bottom));
                if (lane < 0)
                {
                    lane = lanes.Count;
                    lanes.Add([]);
                }
                lanes[lane].Add((top, bottom));
                laneOf[to.Key] = lane;
            }
            // However many there are, they're between where the ways to what's beside part and the arrows' heads.
            var (first, last) = (Gaps.Across * 0.22f, Gaps.Across - Gaps.Fork - Gaps.Lane / 2);
            var apart = Math.Min(Gaps.Lane, (last - first) / Math.Max(1, lanes.Count - 1));
            foreach (var (to, lane) in laneOf)
                aside[to] = first + lane * apart;
        }
        return [.. ways.Select(w => w.Shown == WayShown.Round ? w with { Aside = aside[w.To] } : w)];
    }

    /// <summary>
    /// The lines from what starts each side track to the track: how far down the card it leaves, and how far before the track it turns. Those that are side by side for a while have a lane each, the
    /// first to leave nearest to the tracks, so that none crosses another.
    /// </summary>
    public IReadOnlyList<ScriptTrackWay> Tracks => field ??= [.. FindTracks()];

    private List<ScriptTrackWay> FindTracks()
    {
        const float First = 12, Apart = 7;
        var ways = new List<ScriptTrackWay>();
        foreach (var column in Graph.Cards.Where(c => c.Hang == ScriptHang.Track).GroupBy(c => this[c].Column))
        {
            var lanes = new List<(float Top, float Bottom, int Lane)>();
            foreach (var (track, from, y) in column.Select(c => (c, c.Under!, _sizes[c.Under!.Place] is var size && size.Starts?.TryGetValue(c.Head.Key, out var start) == true ? start : size.Port)).OrderBy(w => this[w.Item2].Y + w.Item3))
            {
                var (a, b) = (this[from].Y + y, this[track].Y + Gaps.TrackHead);
                var (top, bottom) = (Math.Min(a, b) - Apart, Math.Max(a, b) + Apart);
                // Level, it needs none.
                var lane = bottom - top < Apart * 2 + 1 ? 0 : lanes.Where(l => l.Bottom > top && l.Top < bottom).Select(l => l.Lane + 1).DefaultIfEmpty(0).Max();
                if (bottom - top >= Apart * 2 + 1)
                    lanes.Add((top, bottom, lane));
                ways.Add(new ScriptTrackWay(from, track, y, Math.Min(First + lane * Apart, Gaps.Across * 0.72f)));
            }
        }
        return ways;
    }

    /// <summary>Where a way leaves a card, from the card's top left.</summary>
    public Vector2 LeavesAt(ScriptCard card, WayShown shown) => shown == WayShown.Across ? new Vector2(Gaps.Width, _sizes[card.Place].Port) : new Vector2(Gaps.Foot, _sizes[card.Place].Height);

    /// <summary>Where a way comes in at a card, from the card's top left.</summary>
    public Vector2 ComesInAt(WayShown shown) => shown switch
    {
        WayShown.Across => new Vector2(0, Gaps.Head),
        WayShown.Down => new Vector2(Gaps.Foot, 0),
        _ => new Vector2(Gaps.Width - Gaps.Side, 0),
    };

    /// <summary>The corners of a line, from where it leaves to where it comes in.</summary>
    public IReadOnlyList<Vector2> Path(ScriptWay way) => Path(way, new Vector2(this[way.From].X, this[way.From].Y), new Vector2(this[way.To].X, this[way.To].Y));

    /// <summary>The corners of a line between cards that are on their way to their places, given their top lefts.</summary>
    public IReadOnlyList<Vector2> Path(ScriptWay way, Vector2 from, Vector2 to)
    {
        var (a, b) = (from + LeavesAt(way.From, way.Shown), to + ComesInAt(way.Shown));
        var lane = to.X + Gaps.Step - way.Aside;
        return way.Shown switch
        {
            WayShown.Across => [a, new Vector2(a.X + Gaps.Fork, a.Y), new Vector2(a.X + Gaps.Fork, b.Y), b],
            WayShown.Down => [a, b],
            _ => [a, a + new Vector2(0, Gaps.Out), new Vector2(lane, a.Y + Gaps.Out), new Vector2(lane, b.Y - Gaps.In), b - new Vector2(0, Gaps.In), b],
        };
    }
}
