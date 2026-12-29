using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>Something on a stage that can be moved by hand: a mark, or whoever one put where they are.</summary>
/// <param name="Point">The mark's reference point.</param>
/// <param name="Mark">Its number on the stage.</param>
/// <param name="Mine">What it's moved for, where others use the mark too.</param>
/// <param name="Actor">Who's held, by their place in the film, or null for the mark itself.</param>
/// <param name="Stands">Whether only people go by it, whom the game sets down on the ground whatever height it has.</param>
/// <param name="Name">What to call it.</param>
public sealed record StageHandle(RecordId Point, int Mark, IReadOnlyList<MarkUser> Mine, Vector3 At, int? Actor, bool Stands, string Name);

/// <summary>
/// What a view of a line can do to it (docs/systems/editor.md#changing-it-there): what a camera there would be aimed at, and what of the stage can be taken hold of. It's of one film and one line, and
/// what it does is <see cref="StageEdits"/>'s.
/// </summary>
public sealed class StageHandles
{
    private readonly ModSession _session;
    private readonly StageFilm _film;
    private readonly StageDiagram _diagram;
    private readonly int _marks;

    /// <param name="script">The script that's looked at, and <paramref name="key"/> the line of it.</param>
    public StageHandles(ModSession session, ScriptRecord script, string key, StageFilm film, StageSpan span, StageDiagram diagram)
    {
        (_session, _film, _diagram, _marks, Film, Key) = (session, film, diagram, span.Marks, film, key);
        Edits = new StageEdits(session, script.Id, film.Stage.Chunk.Id, span.Marks);
        Plan = Edits.PlanOf(key, film, span);
        Targets = StageShot.Targets(film, span, script, StageDirector.NodeOf(session.Plugins, script.Id, Plan.Line) ?? 0);
    }

    public StageFilm Film { get; }

    public string Key { get; }

    public StageEdits Edits { get; }

    /// <summary>A number for a mark that the script is to name next (<see cref="StageEdits.NextMark"/>).</summary>
    public int NextMark => _nextMark ??= Edits.NextMark;

    private int? _nextMark;

    /// <summary>What a view would do to the line's camera.</summary>
    public ShotPlan Plan { get; }

    /// <summary>Whom it can be aimed at.</summary>
    public IReadOnlyList<ShotAim> Targets { get; }

    /// <summary>A mark by the number that the script has for it.</summary>
    public StageHandle? Mark(int mark) => _diagram.Marks.FirstOrDefault(m => m.Mark == mark) is { } there
        ? new StageHandle(there.Object, mark + _marks & 0xFFFF, [.. there.Here.Select(Edits.User)], there.Position, null, IsForPeople(mark + _marks & 0xFFFF), $"Mark {mark}") : null;

    /// <summary>The mark that someone is at in a frame, or on their way to.</summary>
    public StageHandle? Actor(int actor, int frame)
    {
        if (StageMove.Of(_session.Plugins, _film, frame, actor) is not { } move || _film.Stage.Point(move.Mark) is not { } point)
            return null;
        return new StageHandle(_film.Stage.Chunk.ObjectId(point), move.Mark, move.Mine, _film.Stage.Origin + point.Position, actor, true, RecordNames.Of(_session.Catalog, _film.Actors[actor].Entity));
    }

    private bool IsForPeople(int mark) => Edits.UsersOf(mark) is { Count: > 0 } all && all.All(u => u.Use.Use is MarkUse.Spawn or MarkUse.Walk or MarkUse.Face);

    /// <summary>Whether a mark isn't the mod's to move until the author says so, as on the map: the base game's and other mods', but for what this one has moved already.</summary>
    public bool IsLocked(StageHandle held) => !MapEdits.IsOwn(_session.Mod?.Id, held.Point) && !MapEdits.IsMoved(_session, held.Point);

    /// <summary>Takes hold of something to drag it.</summary>
    /// <param name="ground">The ground of the stage's map set.</param>
    public MapDrag Drag(MapGround ground, StageHandle held)
    {
        var place = new ChunkPlace(_film.Stage.Set, _film.Stage.Chunk);
        // The game keeps a cut-scene's people in the chunk it's staged in, and nothing keeps its camera there.
        return new MapDrag(ground, [new Dragged(held.At, held.Stands, Stays: Edits.StandsAt(held.Mark) ? $"Nobody leaves {place} in this scene, as it's staged there." : null, Edge: Body.EdgeMargin)]);
    }

    /// <summary>What a mark is to be moved for, with the others that use it, in words to ask by, or null where it's no one's but the line's.</summary>
    /// <param name="to">Where it's to go, for whether whoever starts there would have any ground, by <paramref name="hasGround"/>.</param>
    public string? Others(StageHandle held, Vector3? to = null, Func<Vector3, bool>? hasGround = null) => Edits.Others(held.Mark, held.Mine) is { } others
        ? (Edits.People(held.Mark, held.Mine, to, hasGround) is { } people ? $"{people} " : "") + (held.Mine.Count > 0 ? $"{(held.Actor is null ? "" : $"{held.Name} is there by mark {held.Mark - _marks}. ")}Mark {held.Mark - _marks} is used by {others} too." : $"Mark {held.Mark - _marks} is used by {others}, and not by this line.") : null;
}
