using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A script's cards and the lines between them, drawn where <see cref="ScriptLayout"/> puts them (docs/systems/editor.md#conversations), to scroll, zoom and pick from. It draws everything itself, as
/// hundreds of cards of controls are slow, and has one text box, which goes over the line that's being written. It shows and tells of what's pressed; <see cref="ScriptView"/> does it.
/// </summary>
public partial class ScriptCanvas : Control
{
    private const float ZoomLeast = 0.08f, ZoomMost = 2, PortSize = 5, GlideTime = 0.2f;
    // Smaller than this, text is a smudge, so it's drawn as bars, which are quicker.
    private const float Legible = 0.36f;

    private static readonly Color Back = new(0.13f, 0.135f, 0.15f), Face = new(0.19f, 0.195f, 0.215f), Edge = new(1, 1, 1, 0.08f), Chosen = new(0.42f, 0.66f, 1, 0.16f), ChosenEdge = new(0.55f, 0.76f, 1),
        Playing = new(0.5f, 0.9f, 0.5f), Found = new(0.95f, 0.8f, 0.3f, 0.2f), Line = new(0.55f, 0.58f, 0.64f), Added = new(0.45f, 0.8f, 0.45f), Changed = new(0.95f, 0.75f, 0.35f);

    private readonly ScriptMap _map;
    private readonly StyleBoxFlat _face = Box(Face, Edge, 5), _choice = Box(Face, ScriptCards.Offers with { A = 0.5f }, 5), _test = Box(Face, ScriptCards.Asks with { A = 0.45f }, 5), _beside = Box(Face, ScriptCards.Beside with { A = 0.5f }, 5), _unled = Box(Face, ScriptCards.Wrong with { A = 0.6f }, 5);
    private readonly Dictionary<string, (CardView Card, CardRow Row)> _rows = [];
    private ScriptCards? _cards;
    private ScriptLayout? _layout;
    private List<CardView> _views = [];
    private float _glide = 1;
    private (Vector2 From, Vector2 To, float FromZoom, float ToZoom, float Time)? _flight;
    private Vector2 _scroll;
    private float _zoom = 1;
    private bool _wasInSight;

    public ScriptCanvas()
    {
        (FocusMode, ClipContents, SizeFlagsHorizontal, SizeFlagsVertical) = (FocusModeEnum.All, true, SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        CustomMinimumSize = new Vector2(200, 160);
        AddChild(Text);
        AddChild(Note);
        foreach (var box in new[] { "normal", "focus" })
            Note.AddThemeStyleboxOverride(box, new StyleBoxEmpty { ContentMarginLeft = 4, ContentMarginTop = 4, ContentMarginRight = 4, ContentMarginBottom = 4 });
        // Its lines are as far apart as the card's.
        Note.AddThemeConstantOverride("line_spacing", 0);
        Note.AddThemeFontSizeOverride("font_size", ScriptCards.SmallSize);
        Note.AddThemeColorOverride("font_color", ScriptCards.Remarks);
        AddChild(_map = new ScriptMap(this));
        Resized += () =>
        {
            _map.Place();
            // What was chosen and in sight still is.
            if (Here is { } key && (_wasInSight || _flight is not null))
                Bring(key, instantly: true);
            Redraw();
        };
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        SetProcess(false);
    }

    private static StyleBoxFlat Box(Color fill, Color edge, int round) => new()
    {
        BgColor = fill, BorderColor = edge, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
        CornerRadiusBottomLeft = round, CornerRadiusBottomRight = round, CornerRadiusTopLeft = round, CornerRadiusTopRight = round,
    };

    /// <summary>What a note's on, to be told from what's said.</summary>
    /// <param name="deep">How much of its yellow shows.</param>
    /// <param name="pad">Room about the text.</param>
    internal static StyleBoxFlat NotePaper(float deep, float pad)
    {
        var paper = Box(Face.Lerp(Icons.Note.Colour, deep), Icons.Note.Colour with { A = 0.45f }, 3);
        paper.SetContentMarginAll(pad);
        return paper;
    }

    private readonly StyleBoxFlat _paper = NotePaper(0.13f, 0), _paperInUse = NotePaper(0.28f, 0);

    // ---- What it tells of ------------------------------------------------------------------------------------------------

    /// <summary>The box a line's written in, over it while it is.</summary>
    public TextEdit Text { get; } = new()
    {
        Visible = false, WrapMode = TextEdit.LineWrappingMode.Boundary, ContextMenuEnabled = true, CaretBlink = true, ScrollSmooth = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    /// <summary>The box a note's written in, over it while it is.</summary>
    public TextEdit Note { get; } = new()
    {
        Visible = false, WrapMode = TextEdit.LineWrappingMode.Boundary, ContextMenuEnabled = true, CaretBlink = true, ScrollSmooth = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        PlaceholderText = "Notes show in the editor only",
    };

    /// <summary>A node was chosen by a click, or by the keys.</summary>
    public event Action<string>? Picked;

    /// <summary>Something of a node was pressed: who speaks, its text, what it does.</summary>
    public event Action<string, CardPiece?>? Pressed;

    /// <summary>A node was double-clicked, to write in it.</summary>
    public event Action<string>? Entered;

    /// <summary>A node's menu was asked for, on a piece of it or none, at a place on the canvas.</summary>
    public event Action<string, CardPiece?, Vector2>? MenuWanted;

    /// <summary>A way out was dragged to a node.</summary>
    public event Action<string, int, string>? Dragged;

    /// <summary>A side track's ✕ was dragged to a node, for it to stop there. First its first node.</summary>
    public event Action<string, string>? Stopped;

    /// <summary>A line's shot was dragged to another, and whether it's to be a copy.</summary>
    public event Action<string, string, bool>? ShotDropped;

    /// <summary>A key was pressed with the cards in front. Whether it was for them.</summary>
    public event Func<InputEventKey, bool>? KeyPressed;

    /// <summary>A click on nothing.</summary>
    public event Action? Left;

    // ---- What's shown ----------------------------------------------------------------------------------------------------

    public ScriptGraph? Graph => _layout?.Graph;

    /// <summary>The node that's chosen.</summary>
    public string? Here { get; private set; }

    /// <summary>The node that's being played, lit up.</summary>
    public string? PlaysAt
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    }

    /// <summary>The nodes that what's searched for is in.</summary>
    public IReadOnlySet<string> Finds
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    } = new HashSet<string>();

    public float Zoom => _zoom;

    /// <summary>What the keys do now, along the bottom while they're the canvas's.</summary>
    public string Hint
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    } = "";

    internal IReadOnlyList<CardView> Views => _views;

    internal (Vector2 From, Vector2 Size) InSight => (_scroll, Size / _zoom);

    internal ScriptLayout? Layout => _layout;

    /// <summary>What's wrong with nodes on the stage they play on, by their keys. The cards say it as they're next shown.</summary>
    public ILookup<string, string> Faults { get; set; } = Enumerable.Empty<string>().ToLookup(n => n);

    /// <summary>How the cards are made.</summary>
    public ScriptCards? Cards => _cards;

    /// <summary>
    /// Shows a script as it is now. Cards that were there glide to where they go, and what's chosen stays where it is on the screen, so an edit moves everything else about it.
    /// </summary>
    /// <param name="now">New nodes that were shown by another key while they were being written, by what it was.</param>
    public void Show(ScriptForm form, ScriptGraph graph, (string Was, string Is)? now = null)
    {
        if (_cards?.Form != form)
        {
            // Another script has nodes of its own by the same keys.
            _cards = new ScriptCards(form, GetThemeDefaultFont());
            _rows.Clear();
            (Here, _flight, _over) = (null, null, null);
        }
        var before = _rows.ToDictionary(r => now is var (was, key) && r.Key == was ? key : r.Key, r => r.Value.Card.At + new Vector2(0, r.Value.Row.Y));
        if (now is var (old, renamed) && Here == old)
            Here = renamed;
        _cards.Faults = Faults;
        _cards.Start(graph);
        var views = new CardView[graph.Cards.Count];
        _layout = ScriptLayout.Of(graph, (c, lined) => (views[c.Place] = _cards.Make(graph, c, lined)).Size, new LayoutGaps(ScriptCards.Width));
        _views = [.. views];
        _rows.Clear();
        foreach (var view in _views)
        {
            var place = _layout[view.Card];
            view.Place = new Vector2(place.X, place.Y);
            foreach (var row in view.Rows)
            {
                foreach (var step in row.Steps)
                    _rows[step.Key] = (view, row);
            }
        }
        FindStops(graph);
        var first = before.Count == 0;
        var hold = Here is { } chosen && _rows.TryGetValue(chosen, out var at) && before.TryGetValue(chosen, out var there) ? at.Card.Place + new Vector2(0, at.Row.Y) - there : default;
        foreach (var view in _views)
        {
            var known = view.Rows.SelectMany(r => r.Steps.Select(s => (Row: r, s.Key))).FirstOrDefault(r => before.ContainsKey(r.Key));
            // A new card comes out of the one it's hung from.
            view.From = first ? view.Place : known.Key is not null ? before[known.Key] - new Vector2(0, known.Row.Y) + hold : view.Card.Under is { } under ? _views[under.Place].From : view.Place;
            view.At = view.From;
        }
        if (!first)
            _scroll += hold;
        if (_flight is { } flight)
            _flight = flight with { From = flight.From + hold, To = flight.To + hold };
        _glide = _views.All(v => v.From.IsEqualApprox(v.Place)) ? 1 : 0;
        SetProcess(_glide < 1 || _flight is not null);
        PlaceText();
        Redraw();
    }

    private void Redraw()
    {
        // With all of it in sight there's nowhere for the map to go.
        _wasInSight = Here is { } key && Sees(key);
        _map.Visible = _layout is { } all && !new Rect2(_scroll, Size / _zoom).Encloses(new Rect2(0, 0, all.Width, all.Height));
        QueueRedraw();
        _map.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_glide < 1)
        {
            _glide = Math.Min(1, _glide + (float)delta / GlideTime);
            var eased = 1 - MathF.Pow(1 - _glide, 3);
            foreach (var view in _views)
                view.At = view.From.Lerp(view.Place, eased);
        }
        if (_flight is { } flight)
        {
            var time = Math.Min(1, flight.Time + (float)delta / (GlideTime * 1.3f));
            var eased = 1 - MathF.Pow(1 - time, 3);
            // Zoomed about the middle, or it swings.
            _zoom = Mathf.Lerp(flight.FromZoom, flight.ToZoom, eased);
            _scroll = flight.From.Lerp(flight.To, eased) - Size / _zoom / 2;
            _flight = time < 1 ? flight with { Time = time } : null;
        }
        var isDragging = _held is { Port: not null } && _moved;
        if (isDragging)
        {
            // What's dragged to an edge goes on past it, faster the further out it is.
            const float Edge = 40, Speed = 14;
            var at = _held!.Value.At;
            var by = new Vector2(Math.Min(0, at.X - Edge) + Math.Max(0, at.X - Size.X + Edge), Math.Min(0, at.Y - Edge) + Math.Max(0, at.Y - Size.Y + Edge)).Clamp(-Edge * 2, Edge * 2);
            if (_layout is { } all && by != Vector2.Zero)
                _scroll = (_scroll + by * Speed * (float)delta / _zoom).Clamp(new Vector2(-28, -32), new Vector2(Math.Max(-28, all.Width - Size.X / _zoom + 40), Math.Max(-32, all.Height - Size.Y / _zoom + 60)));
        }
        SetProcess(_glide < 1 || _flight is not null || isDragging);
        PlaceText();
        Redraw();
    }

    // ---- Looking about ---------------------------------------------------------------------------------------------------

    public Vector2 ToWorld(Vector2 at) => _scroll + at / _zoom;

    public Vector2 ToScreen(Vector2 at) => (at - _scroll) * _zoom;

    /// <summary>Where what's looked at is, and how large, to come back to.</summary>
    public (float Zoom, Vector2 Scroll) Looks
    {
        get => _flight is { } f ? (f.ToZoom, f.To - Size / f.ToZoom / 2) : (_zoom, _scroll);
        set
        {
            (_flight, _zoom, _scroll) = (null, value.Zoom, value.Scroll);
            PlaceText();
            Redraw();
        }
    }

    internal void CentreOn(Vector2 world) => Looks = (_zoom, world - Size / _zoom / 2);

    private void FlyTo(Vector2 middle, float zoom)
    {
        _flight = (_scroll + Size / _zoom / 2, middle, _zoom, zoom, 0);
        SetProcess(true);
    }

    /// <summary>Zooms about a place on the canvas, or about the middle.</summary>
    public void ZoomBy(float by, Vector2? about = null)
    {
        var at = about ?? Size / 2;
        var world = ToWorld(at);
        var zoom = Math.Clamp(_zoom * by, ZoomLeast, ZoomMost);
        Looks = (zoom, world - at / zoom);
    }

    /// <summary>Shows all of it at once, or the start of it where that'd be too small to tell anything.</summary>
    public void ShowAll()
    {
        if (_layout is null)
            return;
        var zoom = Math.Clamp(Math.Min(Size.X / (_layout.Width + 80), Size.Y / (_layout.Height + 80)), ZoomLeast, 1);
        FlyTo(new Vector2(_layout.Width / 2, Math.Min(_layout.Height / 2, Size.Y / zoom / 2 - 40)), zoom);
    }

    /// <summary>Shows the start, at a size to read.</summary>
    public void ShowStart() => Looks = (1, new Vector2(-28, -24));

    /// <summary>Brings a node into sight, as little as it takes, or to the middle where it's far, and large enough to read.</summary>
    /// <param name="instantly">At once, for what's only now shown.</param>
    public void Bring(string key, bool instantly = false)
    {
        if (!_rows.TryGetValue(key, out var at) || Size.X < 1)
            return;
        var zoom = _zoom < 0.6f ? 1 : _zoom;
        var size = Size / zoom;
        var row = new Rect2(at.Card.Place + new Vector2(0, at.Row.Y), ScriptCards.Width, Math.Min(at.Row.Height, size.Y - 60));
        // With what it's beside, where there's room for both: a choice is read with what it answers.
        var with = at.Card.Card is { Hang: ScriptHang.Beside, Under: { } under } && size.X > ScriptCards.Width * 2 + 110 ? _views[under.Place].Place.X - row.Position.X : 0;
        var (from, margin) = (_flight is { } f ? f.To - Size / f.ToZoom / 2 : _scroll, new Vector2(24, 40));
        var to = from;
        if (zoom != _zoom || !new Rect2(from, size).Grow(size.Length() * 0.4f).Intersects(row))
        {
            to = row.GetCenter() + new Vector2(with / 2, 0) - size / 2;
        }
        else
        {
            // Where it doesn't fit, its start is what's seen.
            to.X = Math.Min(Math.Max(from.X, row.End.X + margin.X - size.X), row.Position.X + with - margin.X);
            to.Y = Math.Min(Math.Max(from.Y, row.End.Y + margin.Y - size.Y), row.Position.Y - margin.Y);
        }
        // Not under the map.
        if (_map.Visible && (row.End.X - to.X) * zoom > _map.Position.X)
            to.Y = Math.Max(to.Y, row.End.Y + 8 - _map.Position.Y / zoom);
        // Nor out past the script's top left, where there's nothing.
        to = to.Max(new Vector2(-28, -32));
        if (instantly)
            Looks = (zoom, to);
        else if (!to.IsEqualApprox(from) || zoom != _zoom)
            FlyTo(to + size / 2, zoom);
    }

    /// <summary>Scrolls by so much of the screen.</summary>
    public void ScrollBy(Vector2 by) => Looks = (_zoom, _scroll + by / _zoom);

    /// <summary>Whether a node is in sight, where it can be read.</summary>
    public bool Sees(string key) => _rows.TryGetValue(key, out var at) && _zoom > 0.4f
        && new Rect2(_scroll, Size / _zoom).Intersects(new Rect2(at.Card.Place + new Vector2(0, at.Row.Y), ScriptCards.Width, at.Row.Height).Grow(-8));

    // ---- Choosing ----------------------------------------------------------------------------------------------------------

    /// <summary>Chooses a node, or nothing.</summary>
    public void Choose(string? key, bool brings = true)
    {
        // An end that's said with the line before it is that line's.
        if (key is not null && _rows.TryGetValue(key, out var at))
            key = at.Row.Step.Key;
        Here = key;
        if (key is not null && brings)
            Bring(key);
        Redraw();
    }

    /// <summary>The row a node is in, where the canvas has it.</summary>
    internal Rect2? RowOf(string key) => _rows.TryGetValue(key, out var at) ? new Rect2(at.Card.At + new Vector2(0, at.Row.Y), ScriptCards.Width, at.Row.Height) : null;

    /// <summary>Where on the canvas a piece of a node is, for what opens under it.</summary>
    internal Rect2? ScreenOf(string key, PieceKind kind)
    {
        if (!_rows.TryGetValue(key, out var at))
            return null;
        var within = at.Row.Pieces.FirstOrDefault(p => p.Kind == kind)?.At ?? new Rect2(ScriptCards.Pad, 0, ScriptCards.TextWidth, at.Row.Height);
        return new Rect2(ToScreen(at.Card.At + new Vector2(0, at.Row.Y) + within.Position), within.Size * _zoom);
    }

    /// <summary>
    /// The node to go to from the one that's chosen: down and up through what's read, on into the card under or over it, right to what's beside it or where it goes on, and left to what led there.
    /// </summary>
    public string? Next(Vector2I way)
    {
        if (Here is not { } key || !_rows.TryGetValue(key, out var at))
            return _views.FirstOrDefault()?.Card.Head.Key;
        var (view, row) = at;
        var card = view.Card;
        if (way.Y != 0)
        {
            var place = view.Rows.IndexOf(row) + way.Y;
            if (place >= 0 && place < view.Rows.Count)
                return view.Rows[place].Step.Key;
            var column = _views.Where(v => Math.Abs(v.Place.X - view.Place.X) < 1 && v != view);
            return way.Y > 0 ? column.Where(v => v.Place.Y > view.Place.Y).MinBy(v => v.Place.Y)?.Rows[0].Step.Key : column.Where(v => v.Place.Y < view.Place.Y).MaxBy(v => v.Place.Y)?.Rows[^1].Step.Key;
        }
        // A side track is beside the line that starts it.
        if (way.X < 0)
            return card.Under is { } under ? (_views[under.Place].Rows.FirstOrDefault(r => r.Steps.Any(s => s.Starts.Any(t => t.Node == card.Head.Key))) ?? _views[under.Place].Rows[^1]).Step.Key : null;
        if (row.Steps.SelectMany(s => s.Starts).Select(t => t.Node).FirstOrDefault(n => Graph!.CardOf(n)?.Under == card) is { } started)
            return started;
        return card.Hung.FirstOrDefault(h => h.Hang == ScriptHang.Beside)?.Head.Key ?? card.Exits.FirstOrDefault(e => e.Goes == ScriptGoes.On && Graph![e.To] is not null)?.To;
    }

    /// <summary>What's at a place on the canvas.</summary>
    private (CardView Card, CardRow Row, CardPiece? Piece)? At(Vector2 screen)
    {
        var world = ToWorld(screen);
        if (_views.LastOrDefault(v => v.Rect.HasPoint(world)) is not { } view)
            return null;
        var y = world.Y - view.At.Y;
        var row = view.Rows.LastOrDefault(r => r.Y <= y) ?? view.Rows[0];
        var within = world - view.At - new Vector2(0, row.Y);
        return (view, row, row.Pieces.LastOrDefault(p => p.Area.HasPoint(within)));
    }

    // ---- The ways ----------------------------------------------------------------------------------------------------------

    /// <summary>Where a way out of a card can be taken hold of, and which of its last node's links it is.</summary>
    internal IEnumerable<(int Slot, Vector2 At)> PortsOf(CardView view)
    {
        var (card, last) = (view.Card, view.Rows[^1]);
        foreach (var exit in card.Exits)
        {
            // A menu's ways part at the one that another choice is drawn from.
            if (_layout!.Shown(card, exit) is not WayShown.Named and var shown)
            {
                if (card.Tail.Kind is not (ScriptNodeKind.Menu or ScriptNodeKind.Case))
                    yield return (exit.Slot, view.At + Of(_layout.LeavesAt(card, shown)));
            }
            else if (last.Pieces.FirstOrDefault(p => p.Exit == exit) is { } said)
            {
                yield return (exit.Slot, view.At + new Vector2(ScriptCards.Width - 10, last.Y + said.At.GetCenter().Y));
            }
        }
        // Another choice.
        if (card.Tail.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
            yield return (card.Tail.Links.Count, view.At + new Vector2(ScriptCards.Width, view.Size.Port));
    }

    private static Vector2 Of(System.Numerics.Vector2 at) => new(at.X, at.Y);

    private static System.Numerics.Vector2 Of(Vector2 at) => new(at.X, at.Y);

    private void DrawWays()
    {
        // What goes down between the columns goes over what crosses there, with a break in that about it, so that neither can be taken for turning into the other.
        foreach (var to in _layout!.Ways.GroupBy(w => w.Shown == WayShown.Round ? w.To : null).OrderBy(g => g.Key?.Place ?? -1))
        {
            var ways = to.Select(w => (Way: w, IsLit: Here is { } key && _rows.TryGetValue(key, out var at) && (at.Card.Card == w.From || at.Card.Card == w.To),
                Points: Rounded([.. _layout.Path(w, Of(_views[w.From.Place].At), Of(_views[w.To.Place].At)).Select(Of)]))).OrderBy(w => w.IsLit).ToList();
            if (to.Key is not null)
            {
                foreach (var (_, _, points) in ways)
                    DrawPolyline(points, Back, 9);
            }
            foreach (var (way, isLit, points) in ways)
            {
                // Over the back rather than let through, as ways that join are drawn over one another.
                var colour = Back.Lerp(way.From.Tail.Kind switch { ScriptNodeKind.Menu => ScriptCards.Offers, ScriptNodeKind.If or ScriptNodeKind.Case => ScriptCards.Asks, _ => Line }, isLit ? 0.95f : 0.65f);
                Stroke(points, colour, isLit ? 2.5f : 1.8f);
                if (way.From.Tail.Kind == ScriptNodeKind.If && _zoom > Legible)
                    Say(way.Exit.Slot == 0 ? "so" : "else", way.Shown == WayShown.Across ? points[0] + new Vector2(6, -16) : points[0] + new Vector2(6, 4), ScriptCards.Asks with { A = 0.8f });
            }
        }
    }

    /// <summary>Dashes from the row that starts a side track to the track, as nothing goes that way: both go on.</summary>
    private void DrawTracks()
    {
        foreach (var way in _layout!.Tracks.OrderBy(w => IsLit(w.Track)))
        {
            var (by, view) = (_views[way.From.Place], _views[way.Track.Place]);
            var (from, to, isLit) = (by.At + new Vector2(ScriptCards.Width, way.Down), view.At + new Vector2(0, _layout.Gaps.TrackHead), IsLit(way.Track));
            var (colour, width) = (Back.Lerp(ScriptCards.Beside, isLit ? 1 : 0.65f), Math.Max(isLit ? 2.4f : 1.6f, 1.2f / _zoom));
            var lane = to.X - way.Aside;
            Vector2[] path = Math.Abs(from.Y - to.Y) < 1.5f ? [from, to] : [from, new Vector2(lane, from.Y), new Vector2(lane, to.Y), to];
            foreach (var (a, b) in path.Zip(path.Skip(1)))
                DrawDashedLine(a, b, colour, width, 5, antialiased: true);
            DrawColoredPolygon([to, to + new Vector2(-8, -4), to + new Vector2(-8, 4)], colour);
        }
        foreach (var (n, stop) in _stops.Index())
        {
            var (view, at) = (_views[stop.Track.Place], _rows[stop.Key]);
            if (at.Row.DownTo(stop.Op) is not { } down)
                continue;
            var isLit = IsLit(stop.Track);
            // One in another column is told by its name, but for the track that's chosen.
            if (!isLit && Math.Abs(at.Card.Place.X + _layout.Gaps.Step - view.Place.X) > 1)
                continue;
            var (from, to) = (StopPortOf(view), at.Card.At + new Vector2(ScriptCards.Width, down));
            var colour = Back.Lerp(ScriptCards.Beside, isLit ? 0.9f : 0.38f);
            var lane = to.X + 10 + n % 3 * 5;
            Vector2[] path = [from, new Vector2(lane, from.Y), new Vector2(lane, to.Y), to + new Vector2(4, 0)];
            DrawPolyline(Rounded(path), colour, Math.Max(isLit ? 2 : 1.3f, 1.2f / _zoom), antialiased: true);
            Cross(to + new Vector2(3, 0), 4, colour, isLit ? 2.4f : 1.8f);
        }
    }

    /// <summary>Whether a side track's lines stand out: as it's chosen, or what starts or stops it is.</summary>
    private bool IsLit(ScriptCard track) => Here is { } key && Graph!.CardOf(key) is { } card
        && (card.InTrack == track || Graph[key]!.Starts.Any(t => t.Node == track.Head.Key) || _stops.Exists(s => s.Track == track && s.Key == key));

    private void Cross(Vector2 at, float size, Color colour, float width)
    {
        DrawLine(at - new Vector2(size, size), at + new Vector2(size, size), colour, width, antialiased: true);
        DrawLine(at + new Vector2(-size, size), at + new Vector2(size, -size), colour, width, antialiased: true);
    }

    // Where each side track is stopped, by which action of which node.
    private List<(ScriptCard Track, string Key, int Op)> _stops = [];

    private void FindStops(ScriptGraph graph) => _stops = [.. graph.Cards.Where(c => c.Hang == ScriptHang.Track).SelectMany(c => ScriptTracks.StopsOf(graph, c).Select(k => (c, k, Op: graph[k]!.Setup.ToList()
        .FindIndex(o => (string?)o["op"] == "track.stop" && o["track"]?.ToString() == c.Track!.Value.Name))))];

    /// <summary>Where the ✕ of a side track's first card is, which is dragged to where it's to stop.</summary>
    private static Vector2 StopPortOf(CardView view) => view.At + new Vector2(0, view.Size.Height - 14);

    /// <summary>Where a line's shot is taken hold of, left of its card.</summary>
    private static Vector2? GripOf(CardView view, CardRow row) => row.ShotAt is { } shot ? view.At + new Vector2(-12, row.Y + shot.GetCenter().Y) : null;

    private bool CanChange => _cards?.Form.WhyNot is null;

    /// <summary>A line's corners, rounded.</summary>
    private static Vector2[] Rounded(Vector2[] path)
    {
        var points = new List<Vector2> { path[0] };
        for (var i = 1; i < path.Length - 1; i++)
        {
            var (a, b, c) = (path[i - 1], path[i], path[i + 1]);
            var round = Math.Min(8, Math.Min(a.DistanceTo(b), b.DistanceTo(c)) / 2);
            if (round < 0.5f)
                continue;
            var (into, from) = (b + (a - b).Normalized() * round, b + (c - b).Normalized() * round);
            points.Add(into);
            for (var t = 0.25f; t < 1; t += 0.25f)
                points.Add(into.Lerp(b, t).Lerp(b.Lerp(from, t), t));
            points.Add(from);
        }
        points.Add(path[^1]);
        return [.. points];
    }

    /// <summary>A line with an arrow at its end.</summary>
    private void Stroke(Vector2[] points, Color colour, float width)
    {
        var way = (points[^1] - points[^2]).Normalized();
        DrawPolyline(points, colour, Math.Max(width, 1.2f / _zoom), antialiased: true);
        var (tip, across) = (points[^1], way.Orthogonal() * 4.5f);
        DrawColoredPolygon([tip, tip - way * 9 + across, tip - way * 9 - across], colour);
    }

    private void Say(string text, Vector2 at, Color colour) => DrawString(GetThemeDefaultFont(), at + new Vector2(0, 11), text, HorizontalAlignment.Left, -1, ScriptCards.SmallSize, colour, oversampling: Crisp);

    // The size an icon's drawn at, for as many pixels as it has on the screen: a few sizes, as the zoom goes through all between.
    private int Sharp => (int)(ScriptCards.IconSize * _zoom * GetViewport().GetScreenTransform().Scale.X) switch { <= 9 => 9, <= 11 => 11, <= 14 => 14, <= 18 => 18, <= 22 => 22, <= 28 => 28, _ => 42 };

    private float Crisp => Math.Max(1, _zoom) * GetViewport().GetScreenTransform().Scale.X;

    // ---- Drawing ------------------------------------------------------------------------------------------------------------

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Back);
        if (_layout is null)
            return;
        DrawSetTransform(-_scroll * _zoom, 0, new Vector2(_zoom, _zoom));
        var sight = new Rect2(_scroll, Size / _zoom);
        DrawWays();
        DrawTracks();
        foreach (var view in _views)
        {
            if (view.Rect.Grow(20).Intersects(sight))
                DrawCard(view, sight);
        }
        DrawHover();
        DrawSetTransform(Vector2.Zero);
        if (Hint.Length > 0 && (HasFocus() || Text.Visible || Note.Visible))
        {
            var (font, room) = (GetThemeDefaultFont(), (_map.Visible ? _map.Position.X : Size.X) - 24);
            // Two lines of it at most: what's first is what's wanted most.
            var (hint, line) = (Hint, font.GetHeight(ScriptCards.SmallSize));
            while (hint.LastIndexOf(" · ", StringComparison.Ordinal) is > 0 and var end && font.GetMultilineStringSize(hint, HorizontalAlignment.Left, room, ScriptCards.SmallSize).Y > line * 2.5f)
                hint = hint[..end];
            var size = font.GetMultilineStringSize(hint, HorizontalAlignment.Left, room, ScriptCards.SmallSize);
            var at = new Vector2(10, Size.Y - size.Y - 12);
            // A strip to the bottom, as a card's text showing round the words and under them can't be told from them.
            DrawRect(new Rect2(0, at.Y - 8, _map.Visible ? _map.Position.X - 6 : Size.X, Size.Y - at.Y + 8), Back);
            DrawMultilineString(font, at + new Vector2(0, font.GetAscent(ScriptCards.SmallSize)), hint, HorizontalAlignment.Left, room, ScriptCards.SmallSize, modulate: ScriptCards.Dim);
        }
        if (HasFocus())
            DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), ChosenEdge with { A = 0.5f }, filled: false, width: 1);
    }

    private void DrawCard(CardView view, Rect2 sight)
    {
        var card = view.Card;
        DrawStyleBox(!card.IsReached ? _unled : card.IsChoice ? _choice : card.InTrack is not null ? _beside : card.Hang == ScriptHang.Beside ? _test : _face, view.Rect);
        foreach (var row in view.Rows)
        {
            var at = new Rect2(view.At + new Vector2(0, row.Y), ScriptCards.Width, row.Height);
            if (!at.Intersects(sight))
                continue;
            if (row.Steps.Any(s => Finds.Contains(s.Key)))
                DrawRect(at.Grow(-1), Found);
            if (row.Steps.Any(s => s.Key == Here))
            {
                DrawRect(at.Grow(-1), Chosen);
                DrawRect(at.Grow(-1), ChosenEdge with { A = HasFocus() || Text.Visible || Note.Visible ? 0.9f : 0.4f }, filled: false, width: Math.Max(1.5f, 1.2f / _zoom));
            }
            if (PlaysAt is { } plays && row.Steps.Any(s => s.Key == plays))
                DrawRect(at.Grow(1.5f), Playing, filled: false, width: Math.Max(2.5f, 1.5f / _zoom));
            if (row.Mark is { } mark)
                DrawRect(new Rect2(at.Position + new Vector2(1, 4), 3, row.Height - 8), mark == ChangeKind.Added ? Added : Changed);
            foreach (var piece in row.Pieces)
            {
                if (piece.Kind == PieceKind.Text && Text.Visible && _typed == row.Step.Key)
                    continue;
                if (piece.Kind == PieceKind.Remark)
                    DrawStyleBox(Note.Visible && _noted == row.Step.Key ? _paperInUse : _paper, new Rect2(at.Position + piece.At.Position, piece.At.Size).GrowIndividual(ScriptCards.IconWidth + 4, ScriptCards.RemarkPad, 8, ScriptCards.RemarkPad));
                if (piece.Icon is { } icon)
                {
                    var spot = new Rect2(at.Position + piece.At.Position + new Vector2(-ScriptCards.IconWidth, (Math.Min(piece.At.Size.Y, piece.Text.GetLineSize(0).Y) - ScriptCards.IconSize) / 2), ScriptCards.IconSize, ScriptCards.IconSize);
                    // From far off it's a spot of its colour.
                    if (_zoom > Legible)
                        DrawTextureRect(icon.At(Sharp), spot, false);
                    else
                        DrawRect(spot.Grow(-1), icon.Colour with { A = 0.8f });
                }
                if (piece.Kind == PieceKind.Remark && Note.Visible && _noted == row.Step.Key)
                    continue;
                if (_zoom > Legible)
                {
                    piece.Text.Draw(GetCanvasItem(), at.Position + piece.At.Position, piece.Colour, null, Crisp);
                    continue;
                }
                for (var l = 0; l < piece.Text.GetLineCount(); l++)
                {
                    var line = piece.Text.GetLineSize(l);
                    DrawRect(new Rect2(at.Position + piece.At.Position + new Vector2(0, l * line.Y + line.Y * 0.3f), line.X, line.Y * 0.42f), piece.Colour with { A = 0.5f });
                }
            }
        }
        if (_zoom <= Legible)
            return;
        foreach (var (slot, at) in PortsOf(view))
        {
            DrawCircle(at, PortSize, Face.Lightened(0.15f), antialiased: true);
            DrawCircle(at, PortSize, _held?.Port is { Kind: Hold.Way } held && held.Card == view.Card && held.Slot == slot ? ChosenEdge : Line, filled: false, width: 1.5f, antialiased: true);
        }
        if (card.Hang == ScriptHang.Track && CanChange)
        {
            var (at, isOn) = (StopPortOf(view), _on is { Kind: Hold.Stop } on && on.Card == card);
            DrawCircle(at, PortSize + 2, Face.Lightened(0.15f), antialiased: true);
            DrawCircle(at, PortSize + 2, isOn ? ChosenEdge : ScriptCards.Beside, filled: false, width: 1.5f, antialiased: true);
            Cross(at, 2.6f, isOn ? ChosenEdge : ScriptCards.Beside, 1.6f);
        }
        foreach (var row in view.Rows)
        {
            if (!CanChange || GripOf(view, row) is not { } at)
                continue;
            var isOn = _on is { Kind: Hold.Shot } on && on.Key == row.Step.Key;
            if (isOn)
                DrawRect(new Rect2(view.At + new Vector2(0, row.Y) + row.ShotAt!.Value.Position - new Vector2(ScriptCards.IconWidth + 3, 2), row.ShotAt.Value.Size + new Vector2(ScriptCards.IconWidth + 3, 4)), ChosenEdge with { A = 0.7f }, filled: false, width: 1);
            for (var i = 0; i < 6; i++)
                DrawCircle(at + new Vector2(i % 2 * 5 - 2.5f, (i / 2 - 1) * 5), 1.5f, isOn ? ChosenEdge : row.Step.Key == Here || _over?.Row == row ? Line : Line with { A = 0.55f }, antialiased: true);
        }
    }

    private (CardView Card, CardRow Row, CardPiece? Piece)? _over;

    /// <summary>What the mouse is on: what's pressed there is underlined, and a way that's only named shows where it goes. And a way that's being dragged.</summary>
    private void DrawHover()
    {
        if (_held is { Port: { } port, At: var at } && _moved)
        {
            var to = ToWorld(at);
            DrawLine(port.From, to, ChosenEdge, 2.5f, antialiased: true);
            if (At(at) is { } target)
                DrawRect(new Rect2(target.Card.At + new Vector2(0, target.Row.Y), ScriptCards.Width, target.Row.Height), ChosenEdge, filled: false, width: 2);
            if (port.Kind == Hold.Way)
                return;
            var says = port.Kind == Hold.Stop ? $"Stop “{port.Card.Track?.Name}” here" : _copies ? "Copy the shot here" : "Move the shot here (Ctrl copies it)";
            var size = GetThemeDefaultFont().GetStringSize(says, HorizontalAlignment.Left, -1, ScriptCards.SmallSize);
            var tag = new Rect2(to + new Vector2(14, 12) / _zoom, (size + new Vector2(12, 6)));
            DrawStyleBox(_paperInUse, tag);
            Say(says, tag.Position + new Vector2(6, 4), ScriptCards.Ink);
            return;
        }
        if (_held is not null || _over is not { Piece: { } piece } over || !_views.Contains(over.Card) || piece.Kind is PieceKind.Text or PieceKind.Problem)
            return;
        var place = over.Card.At + new Vector2(0, over.Row.Y) + piece.At.Position;
        DrawRect(new Rect2(place + new Vector2(0, piece.At.Size.Y + 1), Math.Min(piece.Text.GetSize().X, piece.At.Size.X), 1), piece.Colour);
        if (piece.Exit?.To is { } goes && _rows.TryGetValue(goes, out var there))
            DrawDashedLine(place + new Vector2(piece.At.Size.X, piece.At.Size.Y / 2), there.Card.At + new Vector2(0, there.Row.Y + 18), piece.Colour, 1.5f / _zoom, 8 / _zoom, antialiased: true);
    }

    // ---- The text box ------------------------------------------------------------------------------------------------------

    private string? _typed;

    /// <summary>Puts the text box over a node's text, or away with null.</summary>
    public void Write(string? key)
    {
        _typed = key;
        Text.Visible = key is not null;
        PlaceText();
        Redraw();
    }

    private string? _noted;

    /// <summary>Puts the note's box over a node's note, or away with null.</summary>
    public void WriteNote(string? key)
    {
        _noted = key;
        Note.Visible = key is not null;
        PlaceText();
        Redraw();
    }

    private void PlaceText()
    {
        if (_noted is { } noted && _rows.TryGetValue(noted, out var on) && on.Row.Pieces.FirstOrDefault(p => p.Kind == PieceKind.Remark) is { } note)
        {
            var paper = new Rect2(on.Card.At + new Vector2(0, on.Row.Y) + note.At.Position, note.At.Size).GrowIndividual(5, 5, 9, 5);
            (Note.Position, Note.Size, Note.Scale) = (ToScreen(paper.Position), paper.Size, new Vector2(_zoom, _zoom));
        }
        if (_typed is not { } key || !_rows.TryGetValue(key, out var at))
            return;
        // The box's own margins are about the text, so that it's where it's drawn.
        var place = new Rect2(at.Card.At + new Vector2(0, at.Row.Y) + at.Row.TextAt.Position, at.Row.TextAt.Size).GrowIndividual(4, 2, 12, 2);
        Text.Position = ToScreen(place.Position);
        Text.Size = place.Size;
        Text.Scale = new Vector2(_zoom, _zoom);
    }

    // ---- The mouse ----------------------------------------------------------------------------------------------------------

    /// <summary>What can be dragged from a card to another.</summary>
    private enum Hold
    {
        /// <summary>A way out, by its ring.</summary>
        Way,
        /// <summary>A side track's ✕.</summary>
        Stop,
        /// <summary>A line's shot, by the dots beside it.</summary>
        Shot,
    }

    /// <param name="Key">The node it's of.</param>
    private sealed record Port(Hold Kind, ScriptCard Card, string Key, int Slot, Vector2 From);

    // What the mouse is on that can be dragged, and whether what's held is to be a copy.
    private Port? _on;
    private bool _copies;

    /// <summary>What can be taken hold of at a place on the canvas.</summary>
    private Port? PortAt(Vector2 screen)
    {
        if (_zoom <= Legible)
            return null;
        var world = ToWorld(screen);
        Port? port = null;
        foreach (var view in _views)
        {
            foreach (var (slot, at) in PortsOf(view))
            {
                if (at.DistanceTo(world) < PortSize + 5)
                    port = new Port(Hold.Way, view.Card, view.Card.Tail.Key, slot, at);
            }
            if (!CanChange)
                continue;
            if (view.Card.Hang == ScriptHang.Track && StopPortOf(view).DistanceTo(world) < PortSize + 6)
                port = new Port(Hold.Stop, view.Card, view.Card.Head.Key, 0, StopPortOf(view));
            foreach (var row in view.Rows)
            {
                if (GripOf(view, row) is { } grip && Math.Abs(world.X - grip.X) < 9 && Math.Abs(world.Y - grip.Y) < 12)
                    port = new Port(Hold.Shot, view.Card, row.Step.Key, 0, grip);
            }
        }
        return port;
    }

    /// <summary>Where on the canvas a side track's ✕ or a line's shot is taken hold of, for a script that drives the editor.</summary>
    internal Vector2? HoldOf(string key, bool isStop) => !_rows.TryGetValue(key, out var at) ? null : (isStop ? StopPortOf(at.Card) : GripOf(at.Card, at.Row)) is { } there ? ToScreen(there) : null;

    private (Vector2 Start, Vector2 At, Vector2 Scroll, Port? Port)? _held;
    private bool _moved;

    private void Over(Vector2 at)
    {
        var (over, on) = (At(at), PortAt(at));
        if (over?.Piece == _over?.Piece && over?.Row == _over?.Row && on == _on)
            return;
        (_over, _on) = (over, on);
        MouseDefaultCursorShape = on is not null ? CursorShape.Drag : over?.Piece is { Kind: not PieceKind.Text and not PieceKind.Problem } ? CursorShape.PointingHand : CursorShape.Arrow;
        QueueRedraw();
    }

    public override string _GetTooltip(Vector2 atPosition) => PortAt(atPosition) is { } port ? port.Kind switch
    {
        Hold.Stop => "Drag this to the line where the side track is to stop. It also ends by itself after its last step.",
        Hold.Shot => "Drag this shot to another line. Hold Ctrl to copy it.",
        _ => "Drag this to where it goes next.",
    } : _zoom <= Legible && At(atPosition) is { } far ? far.Row.Step.Text : At(atPosition)?.Piece?.Tip ?? "";

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight } wheel:
                var by = wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelLeft ? -1 : 1;
                var much = wheel.Factor > 0 ? wheel.Factor : 1;
                if (wheel.CtrlPressed)
                    ZoomBy(MathF.Pow(1.15f, -by * much), wheel.Position);
                else
                    Looks = (_zoom, _scroll + (wheel.ShiftPressed || wheel.ButtonIndex is MouseButton.WheelLeft or MouseButton.WheelRight ? new Vector2(by, 0) : new Vector2(0, by)) * 70 * much / _zoom);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape } when _held is { Port: not null }:
                (_held, _moved) = (null, false);
                Redraw();
                break;
            case InputEventKey { Keycode: Key.Ctrl } ctrl when _held is { Port: not null }:
                _copies = ctrl.Pressed;
                Redraw();
                break;
            case InputEventKey { Pressed: true } key when KeyPressed?.Invoke(key) == true:
                break;
            case InputEventPanGesture pan:
                Looks = (_zoom, _scroll + pan.Delta * 18 / _zoom);
                break;
            case InputEventMagnifyGesture pinch:
                ZoomBy(pinch.Factor, pinch.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Middle } press:
                Press(press);
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left or MouseButton.Middle } release when _held is not null:
                _copies = release.CtrlPressed;
                Release(release.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } menu when At(menu.Position) is { } asked:
                GrabFocus();
                Picked?.Invoke(asked.Row.Step.Key);
                MenuWanted?.Invoke(asked.Row.Step.Key, asked.Piece, menu.Position);
                break;
            case InputEventMouseMotion motion:
                if (_held is { } held)
                {
                    _moved |= motion.Position.DistanceTo(held.Start) > 5;
                    _held = held with { At = motion.Position };
                    _copies = motion.CtrlPressed;
                    SetProcess(true);
                    if (_moved && held.Port is null)
                        Looks = (_zoom, held.Scroll - (motion.Position - held.Start) / _zoom);
                    Redraw();
                }
                else
                {
                    Over(motion.Position);
                }
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    private void Press(InputEventMouseButton press)
    {
        GrabFocus();
        var port = press.ButtonIndex == MouseButton.Left ? PortAt(press.Position) : null;
        _held = (press.Position, press.Position, _scroll, port);
        _moved = false;
        if (press.DoubleClick && port is null && At(press.Position) is { Piece: null or { Kind: PieceKind.Text } } on)
        {
            _held = null;
            Entered?.Invoke(on.Row.Step.Key);
        }
    }

    private void Release(Vector2 position)
    {
        var (held, moved) = (_held!.Value, _moved);
        (_held, _moved) = (null, false);
        Redraw();
        if (moved)
        {
            if (held.Port is { } port && At(position) is { } to)
            {
                if (port.Kind == Hold.Way)
                    Dragged?.Invoke(port.Key, port.Slot, to.Row.Step.Key);
                else if (port.Kind == Hold.Stop)
                    Stopped?.Invoke(port.Key, to.Row.Step.Key);
                else if (to.Row.Step.Key != port.Key)
                    ShotDropped?.Invoke(port.Key, to.Row.Step.Key, _copies);
            }
            return;
        }
        if (held.Port is { Kind: not Hold.Way } pressed)
        {
            Picked?.Invoke(pressed.Key);
            return;
        }
        if (At(position) is not { } on)
        {
            Left?.Invoke();
            return;
        }
        Picked?.Invoke(on.Row.Step.Key);
        Pressed?.Invoke(on.Row.Step.Key, on.Piece);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && (_over is not null || _on is not null))
        {
            (_over, _on) = (null, null);
            QueueRedraw();
        }
    }

    /// <summary>All of the script, small, in the corner, with what's in sight: a click or a drag goes there.</summary>
    private sealed partial class ScriptMap : Control
    {
        private const float Wide = 190, Tall = 150, Margin = 10;
        private readonly ScriptCanvas _of;

        public ScriptMap(ScriptCanvas of)
        {
            _of = of;
            ClipContents = true;
            TooltipText = "All of it. A click goes there.";
        }

        public void Place()
        {
            var size = new Vector2(Math.Min(Wide, _of.Size.X * 0.25f), Math.Min(Tall, _of.Size.Y * 0.35f));
            (Size, Position) = (size, _of.Size - size - new Vector2(Margin, Margin));
        }

        private (float Scale, Vector2 From) Fit()
        {
            var layout = _of.Layout!;
            var scale = Math.Min((Size.X - 12) / Math.Max(1, layout.Width), (Size.Y - 12) / Math.Max(1, layout.Height));
            // A long talk is a column a few pixels wide, which is better too long than too thin to see.
            scale = Math.Clamp(scale, 14 / ScriptCards.Width, 0.16f);
            var (sight, size) = _of.InSight;
            var most = new Vector2(Math.Max(0, layout.Width - Size.X / scale + 40), Math.Max(0, layout.Height - Size.Y / scale + 40));
            var from = (sight + size / 2 - Size / scale / 2).Clamp(new Vector2(-20, -20), new Vector2(-20, -20).Max(most));
            return (scale, from);
        }

        public override void _Draw()
        {
            if (_of.Layout is null)
                return;
            var (scale, from) = Fit();
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.09f, 0.095f, 0.105f, 0.94f));
            foreach (var view in _of.Views)
            {
                var colour = !view.Card.IsReached ? ScriptCards.Wrong : view.Card.IsChoice ? ScriptCards.Offers : view.Card.InTrack is not null ? ScriptCards.Beside : view.Card.Hang == ScriptHang.Beside ? ScriptCards.Asks : new Color(0.75f, 0.77f, 0.8f);
                var at = new Rect2((view.At - from) * scale, Math.Max(2, ScriptCards.Width * scale), Math.Max(1.5f, view.Size.Height * scale));
                DrawRect(at, colour with { A = 0.55f });
                foreach (var row in view.Rows)
                {
                    if (row.Steps.Any(s => s.Key == _of.PlaysAt))
                        DrawRect(new Rect2(at.Position + new Vector2(0, row.Y * scale), at.Size.X, Math.Max(3, row.Height * scale)), Playing);
                    else if (row.Steps.Any(s => s.Key == _of.Here || _of.Finds.Contains(s.Key)))
                        DrawRect(new Rect2(at.Position + new Vector2(0, row.Y * scale), at.Size.X, Math.Max(2, row.Height * scale)), row.Steps.Any(s => s.Key == _of.Here) ? ChosenEdge : Found with { A = 0.9f });
                }
            }
            var (sight, size) = _of.InSight;
            DrawRect(new Rect2((sight - from) * scale, size * scale), new Color(1, 1, 1, 0.08f));
            DrawRect(new Rect2((sight - from) * scale, size * scale), new Color(1, 1, 1, 0.5f), filled: false, width: 1);
            DrawRect(new Rect2(Vector2.Zero, Size), Edge, filled: false, width: 1);
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel)
                _of.ZoomBy(wheel.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1 / 1.15f);
            else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press && _of.Layout is not null)
                _of.CentreOn(press.Position / Fit().Scale + Fit().From);
            else if (e is InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag && _of.Layout is not null)
                _of.CentreOn(_of._scroll + _of.Size / _of._zoom / 2 + drag.Relative / Fit().Scale);
            AcceptEvent();
        }
    }
}
