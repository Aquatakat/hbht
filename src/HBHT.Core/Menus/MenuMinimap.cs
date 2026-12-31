using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A piece of the minimap as it's drawn: its image over a rectangle, times a colour.</summary>
public readonly record struct MenuMapPiece(RecordId Image, MenuRect Place, Rgba Color);

/// <summary>
/// The minimap as an element shows it (<see cref="MenuElement.Map"/>, <c>MiniMap</c> in 1.0): the player's piece of the plan, bright, and the pieces of its group seen so far, dim. The plan is whole from
/// its top left, or slid so that the player's piece is in the middle. Another piece of the group slides into place, and another group's comes at once as the old group fades out where it was.
/// </summary>
/// <param name="name">The element's name.</param>
/// <param name="scale">How many of the menu's units there are to a pixel of a piece's.</param>
/// <param name="size">How many pixels an image is.</param>
internal sealed class MenuMinimap(string name, float scale, Func<RecordId, (int Width, int Height)> size)
{
    /// <summary>How long the plan takes to slide.</summary>
    private const int SlideTicks = 14 * Cadence.FrameTicks;

    private readonly List<MenuMapPiece> _drawn = [];
    /// <summary>The group's seen pieces, in the order they're drawn.</summary>
    private List<Piece> _pieces = [];
    /// <summary>The group before, fading out where it was.</summary>
    private List<Piece> _fading = [];
    private Piece? _current;
    private int? _group;
    private MapSetRecord? _set;
    private bool _isWhole;
    // Where the plan's top left goes in the element, and how far off it was when it set out.
    private (float X, float Y) _place, _off;
    private int _from;

    public string Name => name;

    public float Scale => scale;

    /// <summary>How large the element was that it's in, when it was last there.</summary>
    public (int Width, int Height) Room { get; private set; }

    /// <summary>What it draws, in order, in the menu's units.</summary>
    public IReadOnlyList<MenuMapPiece> Drawn => _drawn;

    /// <summary>Whether anything of it is on its way anywhere, or to another colour.</summary>
    public bool IsMoving { get; private set; } = true;

    /// <summary>Takes what the rules have now, and whether it's to be whole.</summary>
    /// <param name="room">How large the element is that it's in.</param>
    /// <param name="isAfresh">Whether it's there at once, rather than sliding from where it was.</param>
    /// <param name="isSeen">Whether it was there to be seen. If not, a new place is taken at once, and a slide that had begun goes on.</param>
    /// <param name="from">The tick that what's new began at.</param>
    public void Take(IMinimap map, bool isWhole, (int Width, int Height) room, bool isAfresh, bool isSeen, int from)
    {
        (IsMoving, Room, _isWhole) = (true, room, isWhole);
        if (map.Set != _set)
        {
            (_set, _pieces, _fading, _current, _group) = (map.Set, [], [], null, null);
            isAfresh = true;
        }
        if (_set?.Minimap is not { } plan)
            return;
        if (map.Section is not { } index || index < 0 || index >= plan.Sections.Count)
            _current = null;
        else if (_current?.Section != index)
        {
            if (plan.Sections[index].Group == _group)
            {
                _current = _pieces.Find(p => p.Section == index);
                if (_current is null)
                    _pieces.Insert(0, _current = new Piece(index));
            }
            else
            {
                // The new group is every piece of it seen, the first on top.
                _group = plan.Sections[index].Group;
                _fading = _pieces;
                _pieces = [.. Enumerable.Range(0, plan.Sections.Count).Reverse().Where(i => plan.Sections[i].Group == _group && (i == index || map.IsSeen(i))).Select(i => new Piece(i))];
                _current = _pieces.Find(p => p.Section == index)!;
                isAfresh = true;
            }
            _current.Recolour();
        }
        var place = PlaceOf(plan);
        if (isAfresh || place != _place && !isSeen)
            _off = default;
        else if (place != _place && _off != default && MenuMover.IsBack(place.X - _place.X, _off.X) && MenuMover.IsBack(place.Y - _place.Y, _off.Y) && from - _from < SlideTicks)
            (_off, _from) = ((-_off.X, -_off.Y), from - SlideTicks + Math.Max(from - _from, 0));
        else if (place != _place)
        {
            var (x, y) = Off(from);
            (_off, _from) = ((_place.X + x - place.X, _place.Y + y - place.Y), from);
        }
        _place = place;
    }

    /// <summary>Where the plan's top left goes: the element's, or so that the player's piece is in its middle.</summary>
    private (float X, float Y) PlaceOf(MinimapPlan plan)
    {
        if (_isWhole || _current is null)
            return (0, 0);
        var section = plan.Sections[_current.Section];
        var (width, height) = size(section.Image);
        return (Room.Width / 2 - (section.X + (width >> 1)) * scale, Room.Height / 2 - (section.Y + (height >> 1)) * scale);
    }

    private (float X, float Y) Off(int tick)
    {
        var left = 1 - Math.Clamp((float)(tick - _from) / SlideTicks, 0, 1);
        return (_off.X * left, _off.Y * left);
    }

    /// <summary>
    /// A frame of its colours (<c>MiniMap::Update</c>), whether it's showing or not: the old group fades out 10 an alpha, the player's piece brightens in with a shimmer, and the others settle at grey 96
    /// and alpha 128.
    /// </summary>
    public void StepFrame(int tick)
    {
        if (!IsMoving)
            return;
        if (tick - _from >= SlideTicks)
            _off = default;
        var isMoving = _off != default;
        foreach (var piece in _fading)
            isMoving |= piece.Fade();
        foreach (var piece in _pieces)
            isMoving |= piece == _current ? piece.Brighten() : piece.Settle();
        IsMoving = isMoving;
    }

    /// <summary>Puts what it draws where it goes in an element that's at a corner now. Whether any of it is other than it was.</summary>
    /// <param name="onWhole">Whether its pieces go on whole units, as 1.0's do on whole pixels.</param>
    public bool Lay(float left, float top, int tick, bool onWhole)
    {
        var (x, y) = Off(tick);
        (x, y) = (_place.X + x, _place.Y + y);
        var count = 0;
        var isOther = false;
        if (_set?.Minimap is { } plan && _current is not null)
        {
            // One that fades stays where it was as its group went.
            foreach (var piece in _fading)
                Put(plan.Sections[piece.Section], piece, piece.X, piece.Y);
            foreach (var piece in _pieces)
            {
                var section = plan.Sections[piece.Section];
                (piece.X, piece.Y) = (x + section.X * scale, y + section.Y * scale);
                Put(section, piece, piece.X, piece.Y);
            }
        }
        if (count == _drawn.Count)
            return isOther;
        _drawn.RemoveRange(count, _drawn.Count - count);
        return true;

        void Put(MinimapSection section, Piece piece, float x, float y)
        {
            if (piece.Alpha == 0)
                return;
            var (width, height) = size(section.Image);
            (x, y) = (left + x, top + y);
            if (onWhole)
                (x, y) = (MathF.Floor(x + 0.001f), MathF.Floor(y + 0.001f));
            var drawn = new MenuMapPiece(section.Image, new(x, y, x + width * scale, y + height * scale), new(piece.Grey, piece.Grey, piece.Grey, piece.Alpha));
            isOther |= count == _drawn.Count || _drawn[count] != drawn;
            if (count == _drawn.Count)
                _drawn.Add(drawn);
            else
                _drawn[count] = drawn;
            count++;
        }
    }

    /// <summary>A piece shown, with its colour, a grey, and where in the element it was last put.</summary>
    private sealed class Piece(int section)
    {
        public int Section { get; } = section;
        public byte Grey { get; private set; } = 96;
        public byte Alpha { get; private set; }
        public float X { get; set; }
        public float Y { get; set; }

        /// <summary>Made the player's piece, it starts again from nothing.</summary>
        public void Recolour() => (Grey, Alpha) = (155, 0);

        /// <summary>The player's piece: up 10 an alpha to 255, its grey shimmering between 165 and 175 until it's past 145, then 155. Whether it changed.</summary>
        public bool Brighten() => Become(Grey switch
        {
            < 166 when Next(Alpha) < 145 => (byte)(Grey + 10),
            < 166 => 155,
            _ => (byte)(Grey - 10),
        }, Next(Alpha));

        private static byte Next(byte alpha) => alpha switch { < 240 => (byte)(alpha + 10), < 245 => 250, _ => 255 };

        /// <summary>Another piece: toward grey 96 and alpha 128, 10 a frame, landing within 10. Whether it changed.</summary>
        public bool Settle() => Become(Toward(Grey, 96), Toward(Alpha, 128));

        /// <summary>A piece of the group before: 10 less an alpha. Whether it changed.</summary>
        public bool Fade() => Become(Grey, (byte)(Alpha <= 10 ? 0 : Alpha - 10));

        private bool Become(byte grey, byte alpha)
        {
            var isOther = (Grey, Alpha) != (grey, alpha);
            (Grey, Alpha) = (grey, alpha);
            return isOther;
        }

        private static byte Toward(byte value, int target) =>
            value < target - 10 ? (byte)(value + 10) : value <= target + 10 ? (byte)target : (byte)(value - 10);
    }
}
