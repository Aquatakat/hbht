namespace HBHT.Editor;

/// <summary>How large the pictures of a grid are shown, and how large they're drawn for it, in pixels across.</summary>
public static class PictureSizes
{
    /// <summary>What a model's picture is drawn at unless a larger one's in sight, and all that's drawn ahead of being seen.</summary>
    public const int Small = 128;

    /// <summary>What a model's picture is drawn at for a grid of larger ones.</summary>
    public const int Large = 256;

    /// <summary>What a grid starts at.</summary>
    public const int Default = 128;

    /// <summary>The sizes a grid goes through.</summary>
    public static IReadOnlyList<int> Shown { get; } = [64, 96, Default, 192, Large];

    /// <summary>The one of them nearest to a size.</summary>
    public static int Nearest(int size) => Shown.MinBy(s => Math.Abs(s - size));

    /// <summary>The next larger or smaller, or the same where there's none.</summary>
    public static int Next(int size, bool larger) => larger ? Shown.FirstOrDefault(s => s > size, size) : Shown.LastOrDefault(s => s < size, size);

    /// <summary>
    /// What a picture is to be had at to be shown at a size: a model's is drawn at one of two, as it takes a moment and is kept, and an image is brought down from its file to just the size it's shown at.
    /// </summary>
    public static int Had(int shown, bool isModel) => !isModel ? shown : shown <= Small ? Small : Large;
}
