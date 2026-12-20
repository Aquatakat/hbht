namespace HBHT.Plugins.Forms;

/// <summary>How tall a card is, and how far down it each way out leaves.</summary>
/// <param name="Port">From the card's top, where the way to what's beside it leaves: its last node's row.</param>
public readonly record struct CardSize(float Height, float Port);

/// <summary>The distances a <see cref="ScriptLayout"/> keeps.</summary>
/// <param name="Width">Every card's.</param>
/// <param name="Across">Between a column and the next.</param>
/// <param name="Down">Between a card and what's under it.</param>
/// <param name="Head">How far down a card its way in is, which is level with the way out that leads to it.</param>
/// <param name="Near">How far down a line goes to where ways come together: from further off there's only the name of where it goes.</param>
public sealed record LayoutGaps(float Width = 360, float Across = 64, float Down = 34, float Head = 18, float Near = 520)
{
    public float Step => Width + Across;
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
    /// <summary>A line from the foot of a card, down between the columns, to where ways come together a little further on.</summary>
    Round,
    /// <summary>No line, only the name of where it goes: it goes back, or far.</summary>
    Named,
}

/// <summary>
/// Where a script's cards go, worked out from its <see cref="ScriptGraph"/> and how tall they are: the same every time, so nobody places one. A card beside another starts level with the way to it,
/// and everything hung from a card is kept clear of what's hung before it, column by column, so nothing overlaps and an edit moves only what's under it or beyond.
/// </summary>
public sealed class ScriptLayout
{
    private readonly CardPlace[] _places;
    private readonly IReadOnlyDictionary<ScriptExit, WayShown>? _lined;

    private ScriptLayout(ScriptGraph graph, LayoutGaps gaps, CardPlace[] places, IReadOnlyDictionary<ScriptExit, WayShown>? lined)
    {
        (Graph, Gaps, _places, _lined) = (graph, gaps, places, lined);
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
        return new ScriptLayout(graph, by, places, lined);

        Shape ShapeOf(ScriptCard card)
        {
            var (height, port) = (sizes[card.Place].Height, sizes[card.Place].Port);
            var shape = new Shape { Cards = { (card, 0, 0) }, Reach = { (0, height) } };
            foreach (var hung in card.Hung)
            {
                var its = ShapeOf(hung);
                var across = hung.Hang == ScriptHang.Beside ? 1 : 0;
                // Level with the way to it; or straight under; or, where ways come together, under all that they were.
                var least = across == 1 ? port - by.Head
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
        // Into the middle of a card, or back up, or far, a line would only be in the way.
        if (to.Head.Key != exit.To || b.Y + Gaps.Head < a.Bottom || b.Y - a.Bottom > Gaps.Near || from.Tail.Kind != Records.ScriptNodeKind.Line)
            return WayShown.Named;
        if (a.Column == b.Column + 1)
            return WayShown.Round;
        return a.Column == b.Column && b.Y > a.Bottom && !_places.Any(p => p.Column == a.Column && p.Y > a.Y && p.Y < b.Y) ? WayShown.Down : WayShown.Named;
    }
}
