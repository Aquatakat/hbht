using System.Numerics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>A mark as it's seen from outside.</summary>
/// <param name="Mark">Its number as the script writes it, before what its marks count from.</param>
/// <param name="Object">The reference point's own number in its chunk, by which it's edited.</param>
/// <param name="Uses">What the script does with it, everywhere.</param>
/// <param name="Here">What the line that's looked at does with it.</param>
public sealed record DiagramMark(int Mark, RecordId Object, Vector3 Position, IReadOnlyList<NamedMark> Uses, IReadOnlyList<NamedMark> Here);

/// <summary>The way that someone, or the camera, goes in a line.</summary>
/// <param name="Actor">Who, by their place in the film, or null for the camera.</param>
/// <param name="Track">The side track that sent them, by its name.</param>
public sealed record DiagramWay(int? Actor, string? Track, IReadOnlyList<Vector3> Points);

/// <summary>
/// A line of a cut-scene as it's drawn over its stage from outside: the script's marks, where everyone and the camera go in it, and what the camera goes round. It's all in the map set's coordinates,
/// and what's drawn at a point is that object's, so that a view can say what's under the mouse.
/// </summary>
public sealed record StageDiagram(IReadOnlyList<DiagramMark> Marks, IReadOnlyList<DiagramWay> Ways)
{
    /// <summary>The 180° line that holds there, on the ground between the two, or null for none or for two who aren't both there.</summary>
    public ShotSides? Sides { get; init; }

    // How often a way has a point, in ticks, and how far a camera goes in one at most: what's further is a cut.
    private const int Apart = 4;
    private const float Cut = 1;

    /// <param name="script">The one that's looked at, whose marks they are.</param>
    public static StageDiagram Of(StageFilm film, StageSpan span, PluginSet plugins, ScriptRecord script, int node)
    {
        var marks = new List<DiagramMark>();
        var points = StageMarks.On(plugins, film.Stage.Chunk.Id);
        foreach (var uses in StageMarks.Of(script).GroupBy(m => m.Mark).OrderBy(g => g.Key))
        {
            if (points.TryGetValue((uses.Key + span.Marks) & 0xFFFF, out var point))
                marks.Add(new DiagramMark(uses.Key, film.Stage.Chunk.ObjectId(point), film.Stage.Origin + point.Position, [.. uses], [.. uses.Where(u => u.Node == node)]));
        }
        return new StageDiagram(marks, WaysOf(film, span)) { Sides = span.Moment < film.Frames.Count && StageSides.At(plugins, film, span, script.Id, node) is { } sides ? Ground(sides) : null };

        ShotSides? Ground(StageSides sides)
        {
            var people = ShotFinder.People(film, span, []);
            Vector3? Feet(RecordId who) => people.LastOrDefault(p => p.Entity == who)?.Feet;
            return Feet(sides.Left) is { } left && Feet(sides.Right) is { } right ? new ShotSides(left, right) : null;
        }
    }

    private static List<DiagramWay> WaysOf(StageFilm film, StageSpan span)
    {
        var (ways, last) = (new List<DiagramWay>(), Math.Min(span.Last, film.Frames.Count - 1));
        var line = new List<Vector3>();
        for (var i = span.First; i <= last; i++)
        {
            var eye = film.Frames[i].Eye;
            if (line.Count > 0 && Vector3.Distance(film.Frames[i - 1].Eye, eye) > Cut)
                End(null, null);
            if (film.Frames[i].HasCamera && ((i - span.First) % Apart == 0 || i == last))
                line.Add(eye);
        }
        End(null, null);
        var there = span.First <= last ? film.Frames[last].Bodies.Length : 0;
        for (var actor = 0; actor < there; actor++)
        {
            string? track = null;
            for (var i = span.First; i <= last; i++)
            {
                if (film.Frames[i].Bodies is not { } bodies || actor >= bodies.Length)
                    continue;
                if (bodies[actor].IsSent)
                    track = bodies[actor].Track;
                if ((i - span.First) % Apart == 0 || i == last)
                    line.Add(bodies[actor].Position - new Vector3(0, film.Actors[actor].Radius, 0));
            }
            End(actor, track);
        }
        return ways;

        // One that comes to nothing isn't a way.
        void End(int? actor, string? track)
        {
            if (line.Count > 1 && line.Max(p => Vector3.Distance(p, line[0])) > 0.15f)
                ways.Add(new DiagramWay(actor, track, [.. line]));
            line.Clear();
        }
    }
}

/// <summary>What's wrong at a script's node on its stage.</summary>
public enum StageFault
{
    /// <summary>It names a mark that the stage hasn't.</summary>
    NoMark,
    /// <summary>It's done to someone who hasn't come in.</summary>
    NoActor,
    /// <summary>It says something, or takes time, and the script hasn't placed the camera yet.</summary>
    NoCamera,
    /// <summary>Someone is brought in where there's no ground, or walks to where there's none, and falls out of the world.</summary>
    NoGround,
    /// <summary>Someone is brought in on another floor than their mark is on, as the game sets them down on the highest.</summary>
    OtherFloor,
    /// <summary>Something else that the game would say as it's played.</summary>
    Other,
}

/// <param name="Mark">The mark that isn't there, or that they're on or on their way to, as the script writes it.</param>
/// <param name="Who">Whom the mark's for, or who hasn't come in.</param>
/// <param name="Says">What the game says, for <see cref="StageFault.Other"/>.</param>
/// <param name="Walks">For <see cref="StageFault.NoGround"/>, whether it's on their way to the mark, rather than where they come in.</param>
public readonly record struct StageNote(int Node, StageFault Fault, int? Mark = null, RecordId? Who = null, string? Says = null, bool Walks = false)
{
    /// <summary>What's wrong, in words, with no full stop.</summary>
    /// <param name="place">The chunk that it's staged in, in words.</param>
    public string Words(PluginCatalog catalog, string place)
    {
        var who = Who is { } id ? RecordNames.Of(catalog, id) : null;
        return Fault switch
        {
            StageFault.NoMark => $"There's no mark {Mark} in {place}, where it plays",
            StageFault.NoActor => $"{who ?? "Whoever it's for"} hasn't come in by now, so nothing's done",
            StageFault.NoCamera => "The camera hasn't been put anywhere yet",
            StageFault.NoGround when Walks => $"{who} falls out of the world: there's no ground on the way to mark {Mark}",
            StageFault.NoGround => $"{who} falls out of the world: there's no ground under mark {Mark}",
            StageFault.OtherFloor => $"{who} stands on top of what's over mark {Mark}, such as a roof: the game puts people on the highest floor there",
            _ => Says ?? "",
        };
    }

    /// <summary>What's wrong with a script on a stage: the marks it names that aren't there, wherever it names them, and what came of playing it as far as its film goes.</summary>
    /// <param name="marks">What its marks count from there.</param>
    public static IReadOnlyList<StageNote> Of(PluginSet plugins, ScriptRecord script, RecordId stage, int marks, IEnumerable<StageFilm> films)
    {
        var points = StageMarks.On(plugins, stage);
        var notes = StageMarks.Of(script).Where(m => !points.ContainsKey((m.Mark + marks) & 0xFFFF)).Select(m => new StageNote(m.Node, StageFault.NoMark, m.Mark, m.Who)).ToList();
        foreach (var film in films)
        {
            foreach (var problem in film.Problems.ToList().Where(p => p.Script == script.Id))
            {
                // Those of the marks are said already.
                if (problem.What.Contains("isn't spawned", StringComparison.Ordinal))
                    notes.Add(new StageNote(problem.Node, StageFault.NoActor, Who: problem.What.Split(' ').Select(w => RecordId.TryParse(w, out var id) && id.Type == RecordTypes.Entity ? id : (RecordId?)null).FirstOrDefault(w => w is not null)));
                else if (!problem.What.Contains("names mark", StringComparison.Ordinal))
                    notes.Add(new StageNote(problem.Node, StageFault.Other, Says: problem.What));
            }
            foreach (var one in film.Misplaced.ToList().Where(m => m.By.Script == script.Id))
                notes.Add(new StageNote(one.By.Node, one.Falls ? StageFault.NoGround : StageFault.OtherFloor, one.By.Mark - one.By.Marks & 0xFFFF, film.Actors[one.Actor].Entity, Walks: !one.By.ComesIn));
            foreach (var e in film.Events.ToList().Where(e => e.Script == script.Id && e.Kind is StageEventKind.Came or StageEventKind.Chosen))
            {
                if (film.Find(e.Script, e.Node) is { IsWhole: true } span && span.Moment < film.Frames.Count && film.Frames[span.Moment] is { HasCamera: false } && (script.NodeAt(e.Node)?.Text.Length > 0 || span.Last - span.First > 30))
                {
                    notes.Add(new StageNote(e.Node, StageFault.NoCamera));
                    // The first is where it's to be put.
                    break;
                }
            }
        }
        return [.. notes.Distinct().OrderBy(n => n.Node)];
    }
}
