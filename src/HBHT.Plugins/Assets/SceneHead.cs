using System.Numerics;
using System.Text.Json;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>How far a head goes from facing ahead, in degrees: turned to either side, nodded down or up, and tilted to either shoulder.</summary>
public readonly record struct HeadReach(float Turn, float Nod, float Tilt)
{
    /// <summary>What a model has that nothing more is known of: about what a person can do without moving their shoulders.</summary>
    public static readonly HeadReach Usual = new(70, 30, 25);
}

/// <summary>How far eyes go from where the head faces, in degrees: to either side, and down or up.</summary>
public readonly record struct EyeReach(float Turn, float Nod)
{
    /// <summary>What they go with ease. Further, and a modelled eye shows little but its white.</summary>
    public static readonly EyeReach Usual = new(35, 25);
}

/// <summary>
/// The head of a scene, which looks at things (docs/formats/actors.md#heads): the parts that turn as one, about what, and how far. Nothing in the game's models says which that is, so it's found from how they were drawn, as
/// their hands are (<see cref="SceneHands"/>). A model of a mod's own has it by its bone's name.
/// </summary>
/// <param name="Nodes">The names of the nodes that turn, the head itself first. None is under another.</param>
/// <param name="Pivot">What they turn about, in the first's coordinates.</param>
/// <param name="Middle">About where its eyes are, in the first's coordinates.</param>
/// <param name="IsDrawnAhead">Whether the first, and the body it's on, were drawn facing ahead, along Z, so that their own coordinates say which way that is. Else they face ahead as they stand at rest.</param>
public sealed record SceneHead(IReadOnlyList<string> Nodes, Vector3 Pivot, Vector3 Middle, bool IsDrawnAhead, HeadReach Reach)
{
    /// <summary>The most eyes that go where someone looks.</summary>
    public const int MostEyes = 2;

    /// <summary>The names of the nodes that are its eyes, one or two that are under it, each turning about its own origin, or none for one with painted eyes, as all of the game's have.</summary>
    public IReadOnlyList<string> Eyes { get; init; } = [];

    public EyeReach EyeReach { get; init; } = EyeReach.Usual;

    // Of the model's height, how near the ground a leg or a skirt comes, and how far off the middle a head may have been drawn; and how big, of the biggest there, a part must be to be a head or go on from a neck; and of the
    // height again, how far under a hat or a crest the head may be, and how far under the neck a hood may hang from.
    private const float Ground = 0.12f, Even = 0.045f, Least = 0.05f, GoesOn = 0.5f, Near = 0.14f, Collar = 0.03f;

    // How many parts there may be from the body to a head: more are a tail.
    private const int Neck = 4;

    // How much of a model's length a head may be at most: a dragon's wings and back are one part, and even.
    private const float Most = 0.6f;

    /// <summary>An actor's: what its record says, or its head's own scene, or what's found in the model. Null for one that has none that can be told.</summary>
    public static SceneHead? For(PluginSet plugins, ActorRecord actor)
    {
        if (SceneJoints.For(plugins, actor.Scene) is not { } joints)
            return null;
        var found = actor.Look?.Head is { Count: > 0 } named ? Named(joints, named) : actor.Head is { } apart ? Apart(plugins, apart) : joints.Head;
        return found is null || actor.Look is not { } look ? found : found with
        {
            Reach = new HeadReach(look.Turn ?? found.Reach.Turn, look.Nod ?? found.Reach.Nod, look.Tilt ?? found.Reach.Tilt), EyeReach = new EyeReach(look.EyesTurn ?? found.EyeReach.Turn, look.EyesNod ?? found.EyeReach.Nod),
            Eyes = look.Eyes is { } eyes ? [.. eyes.Select(joints.Named).OfType<SceneJoint>().Select(j => SceneNames.Transform(j.Transform)).Take(MostEyes)] : found.Eyes,
        };
    }

    private static SceneHead? Named(SceneJoints joints, IReadOnlyList<string> names)
    {
        var parts = names.Select(joints.Named).ToList();
        return parts.Contains(null) ? null : joints.HeadOf([.. parts.Select(p => p!.Transform)]);
    }

    /// <summary>A head that's a scene of its own, as Alaron's is, on a locator of the body's.</summary>
    private static SceneHead Apart(PluginSet plugins, ActorHead apart) =>
        new([SceneNames.Locator(apart.Locator)], Vector3.Zero, SceneJoints.For(plugins, apart.Scene)?.Middle ?? Vector3.Zero, true, HeadReach.Usual);

    /// <summary>Reads what's needed of a file to tell a head in it, once.</summary>
    internal sealed class Finder
    {
        private readonly IReadOnlyDictionary<int, SceneJoint> _joints;
        private readonly SceneHands _hands;
        private readonly Dictionary<int, Part> _parts = [];
        private readonly Dictionary<int, List<int>> _under = [];
        private readonly Dictionary<int, Matrix4x4> _rest = [];

        /// <param name="Low">The corners of its box as it was drawn.</param>
        /// <param name="At">The corners of its box as the model stands at rest.</param>
        /// <param name="Corners">What it draws, three points a triangle, as the model stands at rest.</param>
        private sealed record Part(Vector3 Low, Vector3 High, Vector3 At, Vector3 To, List<Vector3> Corners)
        {
            public Vector3 Centre => (At + To) / 2;
            public float Size => (High.X - Low.X) * (High.Y - Low.Y) * (High.Z - Low.Z);
            public float Aside => MathF.Abs(Low.X + High.X) / 2;
            public bool Has(Vector3 point) => Vector3.Clamp(point, At, To) == point;
        }

        internal Finder(GlbReader file, IReadOnlyDictionary<int, SceneJoint> joints, IReadOnlyDictionary<int, int> parents, SceneHands hands)
        {
            (_joints, _hands) = (joints, hands);
            if (joints.Count == 0)
                return;
            var nodes = file.Root.GetProperty("nodes");
            foreach (var joint in joints.Values)
            {
                _under[joint.Transform] = [];
                var world = Matrix4x4.Identity;
                for (var n = joint.Node; ; n = parents[n])
                {
                    var rest = GlbReader.Rest(nodes[n]);
                    world *= Matrix4x4.CreateScale(rest.Scale) * Matrix4x4.CreateFromQuaternion(rest.Rotation) * Matrix4x4.CreateTranslation(rest.Translation);
                    if (!parents.ContainsKey(n))
                        break;
                }
                _rest[joint.Transform] = world;
                if (Box(file, nodes[joint.Node], world) is { } part)
                    _parts[joint.Transform] = part;
            }
            foreach (var joint in joints.Values)
            {
                for (int? up = joint.Transform; up is { } at; up = joints[at].Parent)
                    _under[at].Add(joint.Transform);
            }
        }

        private static Part? Box(GlbReader file, JsonElement node, Matrix4x4 world)
        {
            if (!node.TryGetProperty("mesh", out var mesh))
                return null;
            var (low, high, at, to) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), new Vector3(float.MaxValue), new Vector3(float.MinValue));
            var corners = new List<Vector3>();
            foreach (var primitive in file.Root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var positions = file.Floats(primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32());
                var order = primitive.TryGetProperty("indices", out var indices) ? file.Indices(indices.GetInt32()) : [.. Enumerable.Range(0, positions.Length / 3)];
                foreach (var i in order)
                    corners.Add(Vector3.Transform(new Vector3(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]), world));
                for (var i = 0; i + 2 < positions.Length; i += 3)
                {
                    var p = new Vector3(positions[i], positions[i + 1], positions[i + 2]);
                    var stands = Vector3.Transform(p, world);
                    (low, high, at, to) = (Vector3.Min(low, p), Vector3.Max(high, p), Vector3.Min(at, stands), Vector3.Max(to, stands));
                }
            }
            return low.X > high.X ? null : new Part(low, high, at, to, corners);
        }

        /// <summary>The middle of all that's drawn, in the scene's coordinates.</summary>
        internal Vector3 Middle => _parts.Count == 0 ? Vector3.Zero : (_parts.Values.Select(p => p.At).Aggregate(Vector3.Min) + _parts.Values.Select(p => p.To).Aggregate(Vector3.Max)) / 2;

        /// <summary>The head that some parts are, the first of them being the one the rest turn with.</summary>
        internal SceneHead? Of(IReadOnlyList<int> parts)
        {
            // One that's under another turns with it.
            var apart = parts.Where(p => !parts.Any(o => o != p && _under[o].Contains(p))).Distinct().ToList();
            if (apart.Count == 0)
                return null;
            var first = apart[0];
            var drawn = _under[first].Where(_parts.ContainsKey).OrderByDescending(p => _parts[p].Size).Select(p => (int?)p).FirstOrDefault();
            var isDrawnOut = _joints.Values.Any(j => j.Pivot != Vector3.Zero);
            if (!Matrix4x4.Invert(_rest[first], out var back))
                return null;
            return new SceneHead([.. apart.Select(SceneNames.Transform)], _joints[first].Pivot, drawn is { } d ? Vector3.Transform(_parts[d].Centre, back) : _joints[first].Pivot,
                // The game's were drawn facing ahead, whichever way they stand at rest, and a mod's own stands as its author left it.
                isDrawnOut, ReachOf(apart, Vector3.Transform(_joints[first].Pivot, _rest[first])))
            {
                Eyes = [.. apart.SelectMany(p => _under[p]).Where(p => _joints[p].Bone is { } bone && ModelWords.IsEye(bone)).Order().Take(MostEyes).Select(SceneNames.Transform)],
            };
        }

        // How far a head goes at least, whatever is about it, in how big steps it's tried, and how much deeper into the body it may come than it is at rest, of the model's height.
        private static readonly HeadReach AtLeast = new(45, 20, 10);
        // A hood that hangs from the body has the face out of sight past this, and stands out off the shoulders behind.
        private const float Hooded = 40;
        private const float Step = 5, Into = 0.045f;

        /// <summary>
        /// How far a head goes before what hangs from it, as a hood, long hair or a beard, sinks into the body as it stands at rest. The parts are stiff, and nothing gives. A neck is what it turns on, and isn't in the way.
        /// </summary>
        private HeadReach ReachOf(IReadOnlyList<int> head, Vector3 pivot)
        {
            var turning = head.SelectMany(p => _under[p]).ToHashSet();
            var neck = new HashSet<int>();
            foreach (var part in head)
            {
                for (var up = _joints[part].Parent; up is { } at && _under[at].Count(_parts.ContainsKey) <= turning.Count(_parts.ContainsKey) + 2; up = _joints[at].Parent)
                    neck.Add(at);
            }
            var body = _parts.Where(p => !turning.Contains(p.Key) && !neck.Contains(p.Key)).SelectMany(p => p.Value.Corners).ToList();
            var corners = _parts.Where(p => turning.Contains(p.Key)).SelectMany(p => p.Value.Corners).Distinct().ToList();
            if (body.Count == 0 || corners.Count == 0)
                return HeadReach.Usual;
            var (top, into) = (body.Max(c => c.Y), Into * (_parts.Values.Max(p => p.To.Y) - _parts.Values.Min(p => p.At.Y)));
            var rests = corners.Select(Depth).ToList();
            return new HeadReach(Far(head.Count > 1 ? Hooded : HeadReach.Usual.Turn, AtLeast.Turn, d => Quaternion.CreateFromAxisAngle(Vector3.UnitY, d)), Far(HeadReach.Usual.Nod, AtLeast.Nod, d => Quaternion.CreateFromAxisAngle(Vector3.UnitX, d)),
                Far(HeadReach.Usual.Tilt, AtLeast.Tilt, d => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, d)));

            float Far(float usual, float least, Func<float, Quaternion> about)
            {
                var far = MathF.Min(least, usual);
                while (far < usual && Clears(about((far + Step) * (MathF.PI / 180))) && Clears(about(-(far + Step) * (MathF.PI / 180))))
                    far += Step;
                return far;
            }

            bool Clears(Quaternion turn) => !corners.Where((c, i) => Depth(pivot + Vector3.Transform(c - pivot, turn)) > rests[i] + into).Any();

            // How far under the body's top a point is, straight up from it.
            float Depth(Vector3 point)
            {
                var deep = 0f;
                if (point.Y >= top)
                    return deep;
                for (var i = 0; i + 2 < body.Count; i += 3)
                {
                    var (a, b, c) = (body[i], body[i + 1], body[i + 2]);
                    var area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                    if (MathF.Abs(area) < 1e-9f)
                        continue;
                    var u = ((point.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (point.Z - a.Z)) / area;
                    var v = ((b.X - a.X) * (point.Z - a.Z) - (point.X - a.X) * (b.Z - a.Z)) / area;
                    if (u >= 0 && v >= 0 && u + v <= 1)
                        deep = MathF.Max(deep, a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y) - point.Y);
                }
                return deep;
            }
        }

        /// <summary>
        /// The parts that are the head. The body is what bears an arm or a leg, and the head is on something of its own that goes up or ahead from there, even about the middle. Its neck, if that's a part, stays as it is, and
        /// hair or a hood that hangs from the body instead goes with it.
        /// </summary>
        internal IReadOnlyList<int> Find()
        {
            if (_parts.Count == 0 || _joints.Values.All(j => j.Pivot == Vector3.Zero))
                return [];
            var floor = _parts.Values.Min(p => p.At.Y);
            var tall = _parts.Values.Max(p => p.To.Y) - floor;
            var along = _parts.Values.Max(p => p.To.Z) - _parts.Values.Min(p => p.At.Z);
            // What the scene marks isn't gone by: a beast's is in its mouth.
            var hands = new[] { SceneHands.Right, SceneHands.Left }.Select(h => _hands.Found(h)?.Transform).OfType<int>().ToList();
            var low = _joints.Keys.Where(t => _under[t].Any(u => _parts.TryGetValue(u, out var p) && p.At.Y < floor + Ground * tall)).ToHashSet();
            if (hands.Count == 0 && !low.Any(a => _joints[a].Pivot.X < 0 && low.Any(b => Vector3.Distance(_joints[a].Pivot with { X = -_joints[a].Pivot.X }, _joints[b].Pivot) < Even * tall)))
                return [];
            var body = _joints.Keys.Where(t => low.Contains(t) || _under[t].Any(hands.Contains)).ToHashSet();
            // One with arms has it where they meet.
            var chest = hands.Count < 2 ? (int?)null : _joints.Keys.Where(t => hands.All(_under[t].Contains)).MinBy(t => _under[t].Count);
            var even = _parts.Where(p => !body.Contains(p.Key) && p.Value.Aside <= Even * tall && Branch(p.Key) is { } b && (chest is null || _joints[b].Parent == chest)).ToDictionary(p => p.Key, p => p.Value);
            if (even.Count == 0)
                return [];
            var least = Least * even.Values.Max(p => p.Size);
            var best = even.Where(p => p.Value.Size >= least).MaxBy(p => Rank(p.Value));
            var branch = Branch(best.Key)!.Value;
            var head = _under[branch].Where(p => even.TryGetValue(p, out var part) && Rank(part) >= Rank(best.Value) - Near * MathF.Max(tall, along)).MaxBy(p => even[p].Size);
            // Its hair may be bigger, and hang from it.
            while (_joints[head].Parent is { } over && even.TryGetValue(over, out var under) && under.Centre.Y > even[head].Centre.Y && even[head].Has(under.Centre))
                head = over;
            // A beast's neck may be bigger, and a head go on from it.
            while (chest is null && _under[head].Where(u => u != head && even.TryGetValue(u, out var p) && p.Size >= GoesOn * even[head].Size && !even[head].Has(p.Centre) && Rank(p) > Rank(even[head]))
                .Select(u => (int?)u).FirstOrDefault() is { } on)
                head = on;
            if (Up(head).TakeWhile(t => t != _joints[branch].Parent).Count(_parts.ContainsKey) > Neck || Longest(even[head].To - even[head].At) > Most * Longest(_parts.Values.Select(p => p.To).Aggregate(Vector3.Max) - _parts.Values.Select(p => p.At).Aggregate(Vector3.Min)))
                return [];
            // What hangs from further down than the neck is a collar.
            var neck = Up(head).TakeWhile(t => t != _joints[branch].Parent).Min(t => _joints[t].Pivot.Y) - Collar * tall;
            var with = even.Where(p => _joints[p.Key].Pivot.Y >= neck && !_under[head].Contains(p.Key) && !_under[p.Key].Contains(head) && p.Value.To.Y > even[head].Centre.Y && (even[head].Has(p.Value.Centre) || p.Value.Has(even[head].Centre))).Select(p => p.Key);
            return [head, .. with];

            // A person's head is on top, though they may stoop, and a beast's as much ahead as up.
            float Rank(Part part) => part.Centre.Y + part.Centre.Z * (chest is null ? 1 : 0.8f);

            static float Longest(Vector3 box) => MathF.Max(box.X, MathF.Max(box.Y, box.Z));

            IEnumerable<int> Up(int part)
            {
                for (int? at = part; at is { } t; at = _joints[t].Parent)
                    yield return t;
            }

            // What it hangs from the body by.
            int? Branch(int part) => Up(part).Where(t => _joints[t].Parent is { } parent && body.Contains(parent)).Select(t => (int?)t).FirstOrDefault();
        }
    }
}
