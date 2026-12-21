using System.Globalization;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Where the paths in something go as it moves in its record. What a form keeps of a field, whether it's folded out and what's typed in it, is kept by its path (<see cref="FieldPath.Text"/>), so it
/// follows by these: each takes a path and gives where that is now, or null for one that's gone.
/// </summary>
public static class PathMoves
{
    /// <summary>As the elements of a plain list, whose paths are their places, are put in, taken out or moved.</summary>
    /// <param name="moved">Where the element at each place goes, or null for one that's gone.</param>
    public static Func<string, string?> InList(FieldPath list, Func<int, int?> moved)
    {
        var start = list.Text + "[";
        return path =>
        {
            if (!path.StartsWith(start, StringComparison.Ordinal))
                return path;
            var end = path.IndexOf(']', start.Length);
            return !int.TryParse(path[start.Length..end], NumberStyles.None, CultureInfo.InvariantCulture, out var at) ? path
                : moved(at) is { } to ? string.Create(CultureInfo.InvariantCulture, $"{start}{to}{path[end..]}") : null;
        };
    }

    /// <summary>As something is taken out: what's in it is gone, and in a plain list, those after it are each a place nearer the start.</summary>
    public static Func<string, string?> Out(FieldPath gone) => gone.At is { } at ? InList(gone.Parent!, i => i == at ? null : i > at ? i - 1 : i) : path => PluginSet.IsIn(path, gone.Text) ? null : path;

    /// <summary>As an element is put in a plain list after another.</summary>
    public static Func<string, string?> After(FieldPath element) => InList(element.Parent!, i => i > element.At ? i + 1 : i);

    /// <summary>As an element goes to another place in its plain list: those it goes past are each a place nearer to where it was.</summary>
    public static Func<string, string?> To(FieldPath element, FieldPath to) => (element.At, to.At) is ({ } a, { } b)
        ? InList(element.Parent!, i => i == a ? b : a < b && i > a && i <= b ? i - 1 : b < a && i >= b && i < a ? i + 1 : i) : path => path;

    /// <summary>As an element of a keyed list is given another key.</summary>
    public static Func<string, string?> Renamed(FieldPath was, FieldPath now) => path => PluginSet.IsIn(path, was.Text) ? now.Text + path[was.Text.Length..] : path;
}
