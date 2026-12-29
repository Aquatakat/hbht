using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>Someone in a cut-scene at a tick of it, as they're to be drawn.</summary>
/// <param name="Position">Their sphere's centre, in the map set.</param>
/// <param name="State">The state of their actor's animations, and <paramref name="Clock"/> how far it is through that.</param>
/// <param name="IsHidden">Not drawn, as the camera looks out of their eyes.</param>
/// <param name="IsSent">On their way somewhere, or turning.</param>
/// <param name="Alpha">How much of them is seen, as the script has faded them, and <paramref name="HeldScale"/> how many times its own size what they hold is.</param>
/// <param name="Gaze">Which way their head and their eyes are turned over their animation, or null for as that has it.</param>
/// <param name="Shows">What's on their face, or null for nothing, and <paramref name="Age"/> how many ticks they've been there, which they blink by.</param>
/// <param name="Track">The side track that has them, by its name, or null for the script itself.</param>
public readonly record struct StageBody(Vector3 Position, Vector2 Heading, int State, int Clock, bool IsHidden, bool IsSent, RecordId? Held, string? Track, byte Alpha = byte.MaxValue, float HeldScale = 1, Gaze? Gaze = null, FaceMix? Shows = null, int Age = 0);

/// <summary>A tick of a cut-scene: the camera, the screen's fade, and everyone there, in the order of <see cref="StageFilm.Actors"/>.</summary>
/// <param name="HasCamera">Whether the script has put the camera anywhere yet. Till then it's at the stage's corner.</param>
/// <param name="Page">What the conversation box shows, or null while it isn't up.</param>
/// <param name="Middle">What the camera's going round, if it is.</param>
public sealed record StageFrame(Vector3 Eye, Vector3 Aim, float Brightness, bool HasCamera, ScriptPage? Page, Vector3? Middle, StageBody[] Bodies);

/// <summary>Who came into a cut-scene: an actor of it, whose bodies are at the same place in each frame's from when they did.</summary>
public sealed record StageActor(RecordId Entity, EntityBody Look, float Radius, bool IsLeader);

/// <summary>What a cut-scene came to, and when.</summary>
/// <param name="At">The frame that was being made.</param>
/// <param name="First">The first frame that shows it.</param>
/// <param name="Cast">Who has the places that the node's script names someone by.</param>
public readonly record struct StageEvent(StageEventKind Kind, int At, int First, string? Track, RecordId Script, int Node, int Marks, ScriptCast? Cast = null);

/// <summary>The camera was put somewhere, or set moving there.</summary>
/// <param name="First">The first frame that shows it.</param>
/// <param name="Until">The frame by which it's there.</param>
public readonly record struct StagePlaced(int First, int Until, string? Track, RecordId Script, int Node);

/// <summary>Someone was brought in at a mark, or sent to one.</summary>
/// <param name="First">The first frame that shows it.</param>
/// <param name="Script">The script that did, by one of its nodes.</param>
/// <param name="Mark">The mark's number on the stage.</param>
/// <param name="Marks">What the script's marks count from.</param>
public readonly record struct StageSent(RecordId Entity, bool ComesIn, int First, RecordId Script, int Node, int Mark, int Marks);

public enum StageEventKind
{
    /// <summary>A node was come to.</summary>
    Came,
    /// <summary>A choice was taken, which is come to by that.</summary>
    Chosen,
    /// <summary>A node is shown among the choices.</summary>
    Offered,
    /// <summary>The player has read what's shown and goes on.</summary>
    Read,
    /// <summary>The script, or a side track, has come to its end.</summary>
    Ended,
}

/// <summary>The time that a line has in a film.</summary>
/// <param name="Moment">The frame that shows it best: as the player has read it, or for one that says nothing, as it's done.</param>
/// <param name="Choice">For a choice, whether it's that, shown among its menu's.</param>
/// <param name="IsWhole">Whether its last frame is known, or it's still going on.</param>
/// <param name="Marks">What its script's marks count from.</param>
/// <param name="Track">The side track it's in, by its name.</param>
public readonly record struct StageSpan(int First, int Moment, int Last, bool Choice, bool IsWhole, int Marks, string? Track);

/// <summary>Something went wrong at a node, as a mark that isn't there. The game says it once and goes on.</summary>
public readonly record struct StageProblem(RecordId Script, int Node, string What);

/// <summary>
/// A cut-scene as it was played, tick by tick, from its start (<see cref="StageRun"/>): where the camera and everyone were, and which node it was at. One thread writes it as it plays, and any may
/// read it meanwhile.
/// </summary>
public sealed class StageFilm
{
    public StageFilm(StageStart start, CutSceneStage stage, StageRoute route) => (Start, Stage, Route) = (start, stage, route);

    public StageStart Start { get; }

    public CutSceneStage Stage { get; }

    /// <summary>The way it was led.</summary>
    public StageRoute Route { get; }

    public Growing<StageFrame> Frames { get; } = new(1024);

    public Growing<StageActor> Actors { get; } = new(8);

    public Growing<StageEvent> Events { get; } = new(64);

    /// <summary>Everyone's comings in and walks, in order.</summary>
    public Growing<StageSent> Sent { get; } = new(16);

    /// <summary>Each time that the camera was put somewhere or sent there, in order.</summary>
    public Growing<StagePlaced> Placed { get; } = new(16);

    public Growing<StageProblem> Problems { get; } = new(4);

    /// <summary>Everyone who isn't on the ground that they were meant to be on, as it was found out.</summary>
    public Growing<StageMisplaced> Misplaced { get; } = new(4);

    /// <summary>The conditions that were answered otherwise than the game would have, in order.</summary>
    public Growing<StageStep.Answer> Supposed { get; } = new(4);

    /// <summary>What was supposed by the end of a line. What's supposed for one further on doesn't bear on how it's come to.</summary>
    public IReadOnlyList<StageStep.Answer> SupposedBy(StageSpan span)
    {
        if (Supposed.Count == 0)
            return [];
        var come = Events.ToList().Where(e => e.First <= span.Last).Select(e => (e.Script, e.Node)).ToHashSet();
        return [.. Supposed.ToList().Where(s => come.Contains((s.Script, s.Node)))];
    }

    /// <summary>What was settled on the way: each condition and each choice, in order.</summary>
    public Growing<StageStep> Steps { get; } = new(16);

    /// <summary>Whether it's been played to its end.</summary>
    public bool IsWhole { get; internal set; }

    /// <summary>The time a node has, the first time it's come to, or shown among the choices where it's never taken. Null where the film doesn't come to it, or hasn't yet.</summary>
    public StageSpan? Find(RecordId script, int node)
    {
        int? offered = null;
        for (var i = 0; i < Events.Count; i++)
        {
            var e = Events[i];
            if (e.Node != node || e.Script != script)
                continue;
            if (e.Kind == StageEventKind.Came)
                return Of(i);
            if (e.Kind == StageEventKind.Chosen)
                return OfChoice(i, i);
            if (e.Kind == StageEventKind.Offered)
                offered ??= i;
        }
        return offered is { } at ? OfChoice(at, null) : null;
    }

    /// <summary>The time of a node that was come to, by its event.</summary>
    private StageSpan Of(int at)
    {
        var came = Events[at];
        int? read = null;
        for (var i = at + 1; i < Events.Count; i++)
        {
            var e = Events[i];
            if (e.Track != came.Track || e.Kind == StageEventKind.Offered)
                continue;
            if (e.Kind == StageEventKind.Read)
            {
                read = e.At - 1;
                continue;
            }
            var last = Math.Max(came.First, e.At - 1);
            return new StageSpan(came.First, Math.Max(came.First, read ?? last), last, false, true, came.Marks, came.Track);
        }
        var now = Math.Max(came.First, Frames.Count - 1);
        return new StageSpan(came.First, read ?? now, now, false, read is not null || IsWhole, came.Marks, came.Track);
    }

    /// <summary>A choice has its menu's time, and what follows from taking it.</summary>
    private StageSpan OfChoice(int at, int? taken)
    {
        var menu = at;
        while (menu > 0 && (Events[menu].Track is not null || Events[menu].Kind is not (StageEventKind.Came or StageEventKind.Chosen) || menu == at))
            menu--;
        var shown = Of(menu);
        return shown with { Choice = true, Marks = Events[at].Marks, Last = taken is { } own && Of(own) is var after && after.Last > after.First ? after.Last : shown.Last };
    }

    /// <summary>What put an actor where they are in a frame, or has them on their way: how they came in, or the last place they were sent to since. Null for no mark that the stage has.</summary>
    public StageSent? SentTo(int actor, int frame)
    {
        var entity = Actors[actor].Entity;
        // Someone brought in again leaves the first standing.
        var which = Enumerable.Range(0, actor).Count(i => Actors[i].Entity == entity);
        StageSent? last = null;
        var came = -1;
        for (var i = 0; i < Sent.Count && Sent[i].First <= frame; i++)
        {
            var sent = Sent[i];
            if (sent.Entity != entity || Stage.Point(sent.Mark) is null)
                continue;
            came += sent.ComesIn ? 1 : 0;
            if (came == which)
                last = sent;
        }
        return last;
    }

    /// <summary>What brought an actor in. Null for no mark that the stage has.</summary>
    public StageSent? CameBy(int actor)
    {
        var entity = Actors[actor].Entity;
        var which = Enumerable.Range(0, actor).Count(i => Actors[i].Entity == entity);
        return Sent.ToList().Where(s => s.ComesIn && s.Entity == entity && Stage.Point(s.Mark) is not null).Skip(which).Select(s => (StageSent?)s).FirstOrDefault();
    }

    /// <summary>Where a camera that's put on an actor is, or looks: their eyes, as <see cref="CutSceneActor.Eyes"/> has them.</summary>
    public Vector3 EyesOf(int actor, int frame)
    {
        var (who, body) = (Actors[actor], Frames[frame].Bodies[actor]);
        return body.Position + new Vector3(body.Heading.X * CutSceneActor.EyeForward, who.Look.Height * who.Look.Scale - CutSceneActor.EyeBelowTop - who.Radius * who.Look.Scale, body.Heading.Y * CutSceneActor.EyeForward);
    }

    /// <summary>Who has the places that a node's script names someone by, once it's been come to.</summary>
    public ScriptCast? CastAt(RecordId script, int node) => Events.ToList().Where(e => e.Script == script && e.Node == node && e.Cast is not null).Select(e => e.Cast).FirstOrDefault();

    /// <summary>The node of the script itself that a frame is at.</summary>
    public (RecordId Script, int Node)? At(int frame)
    {
        (RecordId, int)? at = null;
        for (var i = 0; i < Events.Count && Events[i].First <= frame; i++)
        {
            if (Events[i] is { Track: null, Kind: StageEventKind.Came or StageEventKind.Chosen } e)
                at = (e.Script, e.Node);
        }
        return at;
    }
}

/// <summary>A list that one thread adds to while others read what's there so far.</summary>
public sealed class Growing<T>(int size)
{
    private volatile T[] _items = new T[size];
    private volatile int _count;

    public int Count => _count;

    public T this[int index] => (uint)index < (uint)_count ? _items[index] : throw new ArgumentOutOfRangeException(nameof(index));

    internal void Add(T item)
    {
        var items = _items;
        if (_count == items.Length)
        {
            Array.Resize(ref items, items.Length * 2);
            _items = items;
        }
        items[_count] = item;
        _count++;
    }

    public IReadOnlyList<T> ToList() => _items[.._count];
}
