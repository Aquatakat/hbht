using System.Globalization;
using System.Numerics;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A side of an opening's box that's moved by hand: one of the four round it, by its own axes, or its top. Its foot stays on the ground.</summary>
public enum BoxSide { Right, Left, Back, Front, Top }

// How big an opening is, changed a side at a time.
public static partial class MapEdits
{
    /// <summary>The least an opening's box may be made by hand, along any of its ways.</summary>
    private const float LeastSize = 0.5f;

    /// <summary>The middle of a side of an opening's box in its chunk, and the way out from it.</summary>
    public static (Vector3 At, Vector3 Out) SideOf(OpeningObject o, BoxSide side)
    {
        var turn = SceneObject.OrientationOf(o.Rotation ?? Vector3.Zero);
        var (size, own) = (Vector3.Abs(o.Size), Way(side));
        var at = own * size / 2 + new Vector3(0, size.Y / 2, 0);
        return (o.Position + Vector3.Transform(at, turn), Vector3.Transform(own, turn));
    }

    /// <summary>
    /// An opening with a side of its box moved out so far, or in for less than nothing, and the side across from it where it was: its size
    /// to the tenth, or to the whole number, and its place, the middle of its foot, half as far over.
    /// </summary>
    public static OpeningObject Sized(OpeningObject o, BoxSide side, float by, bool isWhole = false)
    {
        var (size, own) = (Vector3.Abs(o.Size), Way(side));
        var axis = side switch { BoxSide.Right or BoxSide.Left => 0, BoxSide.Top => 1, _ => 2 };
        var was = size[axis];
        size[axis] = MathF.Max(isWhole ? 1 : LeastSize, (float)Math.Round(was + by, isWhole ? 0 : 1));
        var over = side == BoxSide.Top ? Vector3.Zero : Vector3.Transform(own, SceneObject.OrientationOf(o.Rotation ?? Vector3.Zero)) * (size[axis] - was) / 2;
        return o with { Size = size, Position = o.Position + over };
    }

    /// <summary>How far along a line the place on it is that's nearest to another line, as from the eye through the mouse, or null where they go much the same way.</summary>
    public static float? Along(Vector3 at, Vector3 way, Vector3 from, Vector3 look)
    {
        var (w, l) = (Vector3.Normalize(way), Vector3.Normalize(look));
        var across = Vector3.Dot(w, l);
        var apart = 1 - across * across;
        // Looked at from nearly end on, a hair of the mouse is a mile.
        if (apart < 0.01f)
            return null;
        var between = from - at;
        return (Vector3.Dot(between, w) - across * Vector3.Dot(between, l)) / apart;
    }

    /// <summary>How big an opening is, in words: "Opening is 2 wide, 3 high and 2 deep".</summary>
    public static string SizeWords(PluginCatalog catalog, RecordId id, OpeningObject o)
    {
        string Number(float of) => Math.Round(of, 2).ToString("0.##", CultureInfo.InvariantCulture);
        return $"{Capital(NameOf(catalog, id))} is {Number(o.Size.X)} wide, {Number(o.Size.Y)} high and {Number(o.Size.Z)} deep";
    }

    /// <summary>Has an opening be the size and in the place that <see cref="Sized"/> gave it, as one step.</summary>
    public static SessionChange SetSize(ModSession session, RecordId id, OpeningObject now)
    {
        NeedsMod(session);
        return session.Edit($"Change the size of {NameOf(session.Catalog, id)}", mod => mod.Change(ChunkRecord.ChunkOf(id), json =>
        {
            if (ChunkRecord.Find(session.Plugins, id) is not OpeningObject was)
                throw new ModEditException($"There's no {id} any more.");
            FormEdits.Set(json, Chunk, PathOf(id).Field("size"), Numbers(now.Size, 2));
            if (now.Position != was.Position)
                FormEdits.Set(json, Chunk, PathOf(id).Field("position"), Place(now.Position));
        }));
    }

    private static Vector3 Way(BoxSide side) => side switch
    {
        BoxSide.Right => Vector3.UnitX,
        BoxSide.Left => -Vector3.UnitX,
        BoxSide.Back => Vector3.UnitZ,
        BoxSide.Front => -Vector3.UnitZ,
        _ => Vector3.UnitY,
    };
}
