using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

// The marks a cut-scene goes by, as part of a step that changes its script too (docs/systems/editor.md#changing-it-there). They stay in their chunk wherever they're put, as a script finds them there alone.
public static partial class MapEdits
{
    /// <summary>What a mark of a mod's own is numbered from (docs/modding-by-command.md).</summary>
    public const int FirstMark = 2001;

    /// <summary>Changes a stage's marks.</summary>
    /// <param name="made">New ones, by their numbers there, each at its place in the chunk.</param>
    /// <param name="moved">Reference points that are there, and where they go in the chunk.</param>
    /// <param name="gone">Reference points to take out.</param>
    /// <returns>What the new ones are called, in order.</returns>
    public static IReadOnlyList<RecordId> SetMarks(ModProject project, RecordId chunk, IReadOnlyCollection<(int Mark, Vector3 At)> made, IReadOnlyCollection<(RecordId Point, Vector3 At)> moved, IReadOnlyCollection<RecordId> gone)
    {
        var ids = new List<RecordId>();
        if (made.Count + moved.Count + gone.Count == 0)
            return ids;
        project.Change(chunk, json =>
        {
            foreach (var (point, at) in moved)
                Put(json, new Going(point, chunk, at, 0));
            foreach (var point in gone)
                FormEdits.Remove(json, Chunk, PathOf(point));
            var make = new Maker(project.Id, chunk, json);
            foreach (var (mark, at) in made)
                ids.Add(make.Add("referencePoint", string.Create(CultureInfo.InvariantCulture, $"mark{mark}"), at, ("radius", 1), ("mark", mark)));
        });
        return ids;
    }
}
