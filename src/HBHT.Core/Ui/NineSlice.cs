using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>A part of an image, in its pixels, and where it's drawn, in the screen's.</summary>
public readonly record struct SlicePiece(float SourceX, float SourceY, float SourceWidth, float SourceHeight, float X, float Y, float Width, float Height);

/// <summary>Where the pieces of a <see cref="NineSlice"/> go.</summary>
public static class NineSlices
{
    /// <summary>
    /// Puts the pieces that cover a box in <paramref name="pieces"/>, in place of what's there. A box too small for its corners has them all
    /// made smaller alike, until those along the tighter side meet.
    /// </summary>
    /// <param name="width">The image's width, as it's drawn.</param>
    public static void Lay(this NineSlice slices, int width, int height, float left, float top, float right, float bottom, List<SlicePiece> pieces)
    {
        pieces.Clear();
        if (right <= left || bottom <= top || width <= 0 || height <= 0)
            return;
        var cuts = slices.Cuts ?? default;
        var small = Math.Min(1, Math.Min(Share(right - left, cuts.Left + cuts.Right), Share(bottom - top, cuts.Top + cuts.Bottom)));
        ReadOnlySpan<float> fromX = [0, cuts.Left, width - cuts.Right, width], fromY = [0, cuts.Top, height - cuts.Bottom, height];
        ReadOnlySpan<float> toX = [left, left + cuts.Left * small, right - cuts.Right * small, right],
            toY = [top, top + cuts.Top * small, bottom - cuts.Bottom * small, bottom];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                var fill = (row, column) == (1, 1) ? slices.Middle : slices.Edges;
                Cover(new SlicePiece(fromX[column], fromY[row], fromX[column + 1] - fromX[column], fromY[row + 1] - fromY[row],
                        toX[column], toY[row], toX[column + 1] - toX[column], toY[row + 1] - toY[row]),
                    fill == SliceFill.Tile && column == 1, fill == SliceFill.Tile && row == 1, pieces);
            }
        }

        static float Share(float room, float wanted) => wanted > 0 ? room / wanted : 1;
    }

    /// <summary>A piece over its place, in as many copies as it takes the ways it's tiled.</summary>
    private static void Cover(SlicePiece whole, bool across, bool down, List<SlicePiece> pieces)
    {
        if (whole.SourceWidth <= 0 || whole.SourceHeight <= 0)
            return;
        // One pixel repeated is one stretched, in as many pieces as pixels.
        (across, down) = (across && whole.SourceWidth > 1, down && whole.SourceHeight > 1);
        var (stepX, stepY) = (across ? whole.SourceWidth : whole.Width, down ? whole.SourceHeight : whole.Height);
        for (var y = 0f; y < whole.Height; y += stepY)
        {
            for (var x = 0f; x < whole.Width; x += stepX)
            {
                var (wide, high) = (Math.Min(stepX, whole.Width - x), Math.Min(stepY, whole.Height - y));
                pieces.Add(whole with
                {
                    SourceWidth = whole.SourceWidth * wide / stepX, SourceHeight = whole.SourceHeight * high / stepY,
                    X = whole.X + x, Y = whole.Y + y, Width = wide, Height = high,
                });
            }
        }
    }
}
