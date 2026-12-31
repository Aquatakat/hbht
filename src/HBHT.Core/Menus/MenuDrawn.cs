using HBHT.Core.Ui;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>Where a piece of a menu is drawn now, and how (<see cref="MenuRun.DrawnOf"/>): where it's laid out, but for what moves it and all it's in (docs/systems/menus.md#what-moves-without-laying-out).</summary>
/// <param name="Box">Where its look's box goes.</param>
/// <param name="Inside">Where it is within its padding, which its text begins at the top left of.</param>
/// <param name="Image">Where its image goes.</param>
/// <param name="Opacity">How solid it is, by its own opacity and those of what it's in, up to its <see cref="MenuPiece.Group"/>, which is as solid as that says besides.</param>
/// <param name="Tint">What its image is multiplied by, by its look and its own.</param>
/// <param name="Fill">What its box is filled with, by its own tint too, or null for its look's.</param>
/// <param name="Turn">How far its image is turned about its middle, in degrees clockwise.</param>
/// <param name="Clip">What it's cut to by what it's in, or null.</param>
/// <param name="ClipInside">What its image and text are cut to, which are in it themselves.</param>
public readonly record struct MenuDrawn(MenuRect Box, MenuRect Inside, MenuRect Image, float Opacity, Rgba Tint, float Turn, MenuRect? Clip, MenuRect? ClipInside, Rgba? Fill)
{
    internal static readonly Rgba White = new(255, 255, 255, 255);

    /// <param name="tint">What its look multiplies its image by now.</param>
    internal static MenuDrawn Of(MenuPiece piece, bool onQuarters, Rgba tint)
    {
        var mover = piece.Mover;
        var inside = Moved(piece.Inside, mover, piece.MovesItself, onQuarters);
        var image = piece.ImageSize is var (width, height) ? new MenuRect(inside.Left, inside.Top, inside.Left + width, inside.Top + height) : inside;
        var fill = piece.Fill;
        if (mover is not null && piece.MovesItself)
        {
            var own = mover.Tint;
            if (fill is not null)
            {
                var by = mover.Fill;
                fill = new(Of(by.X * own.X), Of(by.Y * own.Y), Of(by.Z * own.Z), Of(by.W * own.W));
            }
            tint = new(Times(tint.R, own.X), Times(tint.G, own.Y), Times(tint.B, own.Z), Times(tint.A, own.W));
        }
        return new(Moved(piece.Box, mover, piece.MovesItself, onQuarters), inside, image, piece.Opacity * (mover?.Within ?? 1), tint, mover is not null && piece.MovesItself ? mover.Turn : 0,
            piece.Cut?.Now ?? (piece.Clip is { } clip ? MenuRect.Of(clip) : null), piece.CutInside?.Now ?? (piece.ClipInside is { } within ? MenuRect.Of(within) : null), fill);

        static byte Of(float times) => (byte)Math.Clamp(MathF.Round(times / 255), 0, 255);

        static byte Times(byte look, float own) => (byte)Math.Clamp(MathF.Round(look * own / 255), 0, 255);
    }

    /// <summary>Where something that's laid out in a rectangle is once it has been moved.</summary>
    /// <param name="isItself">Whether what moves it is its own, so that its size is too.</param>
    /// <param name="onQuarters">
    /// Whether it goes on quarters of a unit, as 1.0's display hands its pictures' places to the hardware (<c>N64BorgImageDraw</c>), which a menu drawn at the menus' lines does.
    /// </param>
    internal static MenuRect Moved(ScreenRect box, MenuMover? mover, bool isItself, bool onQuarters)
    {
        if (mover is null)
            return MenuRect.Of(box);
        var (left, top) = (On(box.Left + mover.Dx), On(box.Top + mover.Dy));
        var (wider, taller) = isItself ? (mover.WiderBy, mover.TallerBy) : (0, 0);
        return new(left, top, wider == 0 ? left + (box.Right - box.Left) : Math.Max(On(box.Right + mover.Dx + wider), left), taller == 0 ? top + (box.Bottom - box.Top) : Math.Max(On(box.Bottom + mover.Dy + taller), top));

        float On(float at) => onQuarters ? MathF.Floor(at * 4) / 4 : at;
    }
}
