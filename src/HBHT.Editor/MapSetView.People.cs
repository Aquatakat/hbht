using System.Diagnostics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// The npcs and encounters, standing where the game first has them.
public partial class MapSetView
{
    // How near the camera someone has a model, and how near they move in it. Further off a person is a few pixels, and there are hundreds in a map set.
    private const float ModelsWithin = 160, MovesWithin = 70;

    // How long is spent on making models in a frame, in milliseconds.
    private const int MakingTime = 6;

    /// <summary>Someone who stands there: where the game sets them down, and their model once they've been near enough to be seen.</summary>
    private sealed class Person(EntityBody look, BodyPose? pose)
    {
        public EntityBody Look => look;
        /// <summary>The pose the game has them in, or null for one who stands.</summary>
        public BodyPose? Pose => pose;
        public Vector3 Feet { get; set; }
        /// <summary>The way they face, about the vertical, in radians.</summary>
        public float Turn { get; set; }
        /// <summary>Whether there's ground where they were put. The game has one with none fall.</summary>
        public bool IsGrounded { get; set; }
        public Node3D? Node { get; set; }
        public GeometryInstance3D[] Meshes { get; set; } = [];
        public bool IsTried { get; set; }
    }

    private readonly CheckBox _people = new() { Text = "People", ButtonPressed = true, TooltipText = "Npcs and encounters, standing where the game first has them" };
    private readonly Dictionary<RecordId, Person> _standing = [];
    // Those an edit took away, for a moment, as whoever comes in their place is mostly the same one, moved.
    private readonly List<Person> _gone = [];
    private Vector3 _peopleFrom = new(float.MaxValue, 0, 0);
    private bool _makesPeople;
    private MapGround? _ground;

    /// <summary>The ground of the map set shown.</summary>
    private MapGround Ground => _ground is { } ground && ground.Set.Id == _set!.Id ? ground : _ground = new MapGround(_catalog!.Plugins, _set!);

    /// <summary>What's no ground for a thing: what's being moved, or the thing itself with what goes with it.</summary>
    private HashSet<RecordId> NotUnder(Marked marked) => _live.Count > 0 ? [.. _live.Keys] : [.. MapEdits.With(_catalog!.Plugins, marked.Id)];

    /// <summary>Has whoever an object is stand there, with the model they had if they're the same.</summary>
    private void Stand(Marked marked, PartyObject party)
    {
        if (_catalog!.Plugins.TryGet<DbRecord>(party.Entity)?.Body is not { } look)
            return;
        var pose = BodyPose.Of(_catalog.Plugins, party);
        var person = _standing[marked.Id] = _gone.Find(p => p.Look == look && p.Pose == pose) ?? new Person(look, pose);
        _gone.Remove(person);
        SetDown(person, marked.Position, HeadingOf(marked));
        _makesPeople |= person.Node is null;
    }

    /// <summary>Sets someone down where the game would with this for their place, facing a way.</summary>
    private void SetDown(Person person, Vector3 at, float turn)
    {
        var (feet, grounded) = Ground.Stands(at.ToNumerics(), person.Look);
        (person.Feet, person.IsGrounded) = (feet.ToGodot(), grounded);
        // The billboards among what they're made of are turned with the rest.
        if (person.Turn != turn)
            (person.Turn, _facedChunks) = (turn, -1);
        if (person.Node is { } node)
            (node.Position, node.Rotation) = (person.Feet, new Vector3(0, turn, 0));
    }

    /// <summary>Sets those down again who are in or beside chunks where a scene object that blocks the way changed, as they may have stood on it.</summary>
    private void StandAgain(IReadOnlyList<ChunkKey> changed)
    {
        foreach (var (id, person) in changed.Count > 0 ? _standing : [])
        {
            if (_objects.GetValueOrDefault(id) is { } marked && changed.Any(c => Math.Abs(c.Row - marked.Chunk.Row) <= 1 && Math.Abs(c.Column - marked.Chunk.Column) <= 1))
                SetDown(person, marked.Position, HeadingOf(marked));
        }
        if (changed.Count > 0)
            RebuildMarkers();
    }

    private void TakeAway(RecordId id)
    {
        if (_standing.Remove(id, out var person))
            _gone.Add(person);
    }

    /// <summary>Makes those again whose bodies an edit changed: a model picked, a size.</summary>
    private void FollowPeople()
    {
        foreach (var (id, marked) in _objects.Where(o => o.Value.Object is PartyObject).ToList())
        {
            var (party, there) = ((PartyObject)marked.Object, _standing.GetValueOrDefault(id));
            if (_catalog!.Plugins.TryGet<DbRecord>(party.Entity)?.Body == there?.Look && BodyPose.Of(_catalog.Plugins, party) == there?.Pose)
                continue;
            TakeAway(id);
            Stand(marked, party);
        }
        ShowPeople();
    }

    private void ClearPeople()
    {
        foreach (var id in _standing.Keys.ToList())
            TakeAway(id);
        FreeGone();
    }

    private void FreeGone()
    {
        foreach (var person in _gone)
            person.Node?.QueueFree();
        _gone.Clear();
    }

    /// <summary>Where an object's marker is: over someone's head, as their feet are in the grass, and else where it is.</summary>
    private Vector3 MarkerOf(Marked marked) => _people.ButtonPressed && _standing.GetValueOrDefault(marked.Id) is { } person
        ? person.Feet + new Vector3(0, (person.Pose is { Lies: true } ? 0.5f : Math.Max(person.Look.Height, 0.5f)) * person.Look.Scale + 0.35f, 0) : _live.TryGetValue(marked.Id, out var live) ? live.At : marked.Position;

    /// <summary>Shows those who are near and there with the switches as they are, and makes models for those who have come near.</summary>
    private void ShowPeople()
    {
        _peopleFrom = _camera.GlobalPosition;
        _makesPeople = false;
        foreach (var (id, person) in _standing)
        {
            var far = person.Feet.DistanceTo(_peopleFrom);
            var isSeen = _people.ButtonPressed && far < ModelsWithin && _objects.GetValueOrDefault(id) is { } marked && Shown(marked.Object) && !HiddenKinds.Contains(marked.Object.GetType());
            if (person.Node is { } node)
            {
                node.Visible = isSeen;
                node.ProcessMode = isSeen && far < MovesWithin ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
            }
            else
            {
                _makesPeople |= isSeen && !person.IsTried;
            }
        }
    }

    private void StepPeople()
    {
        if (_gone.Count > 0)
            FreeGone();
        if (_camera.GlobalPosition.DistanceSquaredTo(_peopleFrom) > 4)
            ShowPeople();
        if (!_makesPeople || _catalog is null || _models is null)
            return;
        var clock = Stopwatch.StartNew();
        foreach (var (id, person) in _standing.Where(p => p.Value is { Node: null, IsTried: false } && p.Value.Feet.DistanceTo(_peopleFrom) < ModelsWithin).OrderBy(p => p.Value.Feet.DistanceSquaredTo(_peopleFrom)).ToList())
        {
            Make(id, person);
            if (clock.ElapsedMilliseconds >= MakingTime)
                return;
        }
        ShowPeople();
    }

    /// <summary>Gives someone their model, idling or in their pose, at their size, facing as the game has them appear.</summary>
    private void Make(RecordId id, Person person)
    {
        person.IsTried = true;
        if (_catalog!.Plugins.TryGet<ActorRecord>(person.Look.Actor) is not { } actor || _models!.InstantiateActor(actor, particles: false) is not var (node, animator))
            return;
        if (person.Pose is { } pose && animator is not null)
        {
            animator.Motion.Strike(pose);
            // Held, it's never ticked; one that goes on ticks with the frame, as one who idles does.
            animator.Driven = !pose.Plays;
            animator.Follow();
        }
        var turn = new Node3D { Name = $"Person {_standing.Count}", Scale = Vector3.One * person.Look.Scale, Rotation = new Vector3(0, person.Turn, 0), Position = person.Feet };
        turn.AddChild(node);
        _peopleNode.AddChild(turn);
        person.Node = turn;
        person.Meshes = [.. Nodes.FindAll<GeometryInstance3D>(turn)];
        turn.Visible = _objects.GetValueOrDefault(id) is { } marked && Shown(marked.Object);
        // The billboards among what they're made of are turned with the rest.
        _facedChunks = -1;
    }
}
