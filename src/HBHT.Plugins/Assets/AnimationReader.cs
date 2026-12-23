using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HBHT.Plugins.Assets;

/// <summary>An animation taken from an artist's file.</summary>
/// <param name="Clip">Its file, as a mod keeps it (<see cref="ModClip"/>).</param>
/// <param name="Notes">What of it was changed or left out, a sentence each.</param>
public sealed record ReadAnimation(byte[] Clip, IReadOnlyList<string> Notes);

/// <summary>There are several animations in a file, any of which may be the one that's meant.</summary>
public sealed class WhichAnimationException(IReadOnlyList<string> names, string message) : Exception(message)
{
    public IReadOnlyList<string> Names { get; } = names;
}

/// <summary>
/// Takes an animation alone out of a glTF that began as <see cref="AnimatedModel"/>'s and was saved again by an artist's program, such as Blender (docs/formats/animation.md#a-mods-animations). What it can't take
/// it refuses, as an <see cref="InvalidDataException"/> or a <see cref="WhichAnimationException"/> in words for its author, and what it left out it says.
/// </summary>
public static partial class AnimationReader
{
    private const int DeepestNode = 200;
    private const float Still = 1e-4f;

    [GeneratedRegex(@"\.\d{3,}$")]
    private static partial Regex CopyMark();

    /// <summary>Whether a name is one that Blender gave a copy of something, "transform 3.001".</summary>
    internal static bool IsCopy(string name) => CopyMark().IsMatch(name);

    private static string WithoutMark(string name) => CopyMark().Replace(name, "");

    /// <summary>The scene of the game's that a file has the parts of, by the empty they're all under, or null for a file that isn't of one.</summary>
    public static RecordId? SceneIn(byte[] file)
    {
        try
        {
            return OrdinaryModel.Guarded(() => (OrdinaryModel.Open(file).Root["nodes"] as JsonArray ?? []).Select(n => SceneOf((string?)n!["name"])).FirstOrDefault(s => s is not null));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static RecordId? SceneOf(string? name) => name is not null && RecordId.TryParse(WithoutMark(name), out var id) && id.Type == RecordTypes.Scene ? id : null;

    /// <param name="file">A binary glTF with everything inside it (<see cref="OrdinaryModel.Pack"/>).</param>
    /// <param name="wanted">Which of its animations, by name, or null for the one that isn't the model's already.</param>
    /// <param name="jointsOf">The joints of a scene, null for one there isn't.</param>
    public static ReadAnimation Read(byte[] file, string? wanted, Func<RecordId, SceneJoints?> jointsOf) => OrdinaryModel.Guarded(() =>
    {
        var (root, bin) = OrdinaryModel.Open(file);
        // One that was taken from a mod's folder is one already.
        if (ModClip.IsClip(root))
        {
            return new ReadAnimation(file, ModClip.Read(file).Notes);
        }
        if (OrdinaryModel.IsImporters(System.Text.Json.JsonSerializer.SerializeToElement(root)))
            throw new InvalidDataException("It's one of the game's own files, whose parts all turn about the model's feet. Write the model out with mod model, or Write this model out to animate in the editor's Edit menu, and animate that.");
        return new Reading(root, bin, jointsOf).Read(wanted);
    });

    private sealed record Channel(int Node, string Path, float[] Times, float[] Values, string Interpolation);

    private readonly record struct Pose(Vector3 Place, Quaternion Rotation, Vector3 Scale)
    {
        public static Pose None { get; } = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

        public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Place);

        /// <summary>One thing's place in another's, in the other's own: a size that isn't the same every way, turned, is no size and turn at all.</summary>
        public Pose In(Pose parent) => parent == None ? this
            : Matrix4x4.Decompose(Matrix * parent.Matrix, out var scale, out var rotation, out var place) ? new Pose(place, rotation, scale)
            : throw new InvalidDataException("Something between its parts is stretched more one way than another, or to nothing. In Blender, take out what you put between them, or apply its scale.");
    }

    private sealed class Reading
    {
        private readonly JsonObject _root;
        private readonly byte[] _bin;
        private readonly Func<RecordId, SceneJoints?> _jointsOf;
        private readonly JsonArray _nodes;
        private readonly Dictionary<int, int> _parents = [];
        private readonly List<string> _notes = [];
        private Dictionary<int, Dictionary<string, Channel>> _channels = [];

        public Reading(JsonObject root, byte[] bin, Func<RecordId, SceneJoints?> jointsOf)
        {
            (_root, _bin, _jointsOf) = (root, bin, jointsOf);
            _nodes = root["nodes"] as JsonArray ?? [];
            for (var i = 0; i < _nodes.Count; i++)
            {
                foreach (var child in _nodes[i]!["children"] as JsonArray ?? [])
                    _parents[OrdinaryModel.Whole(child)!.Value] = i;
            }
            for (var i = 0; i < _nodes.Count; i++)
            {
                if (Above(i).Take(DeepestNode + 1).Count() > DeepestNode)
                    throw new InvalidDataException("Its objects are inside each other in a way that never ends. Export it again.");
            }
        }

        private string Name(int node) => (string?)_nodes[node]!["name"] ?? "";

        private IEnumerable<int> Above(int node)
        {
            for (var at = node; _parents.TryGetValue(at, out var parent); at = parent)
                yield return parent;
        }

        public ReadAnimation Read(string? wanted)
        {
            var models = Enumerable.Range(0, _nodes.Count).Where(n => SceneOf(Name(n)) is not null).ToList();
            if (models.Count == 0)
            {
                throw new InvalidDataException("It doesn't say which of the game's models it moves: the model's parts have to be under the empty they came under, called by an ID such as aidyn:scene/0x2A46. "
                    + "Start from the file that mod model writes, or Write this model out to animate in the editor's Edit menu, and leave its names as they are.");
            }
            var animations = (_root["animations"] as JsonArray ?? []).Select(a => a!.AsObject()).ToList();
            if (animations.Count == 0)
                throw new InvalidDataException("There's no animation in it. In Blender's export, turn on Animation, and check that the parts have keyframes.");
            var name = Choose(animations, models, wanted);

            // Someone who opened the model twice animated one of them.
            var moved = models.Where(m => _channels.Keys.Any(n => n == m || Above(n).Contains(m))).ToList();
            if (moved.Count != 1)
            {
                throw new InvalidDataException(moved.Count > 1 ? $"{name} moves {moved.Count} copies of the model at once. Take the others out, and export it again."
                    : $"{name} moves none of the model's parts, which are called transform 3 and so on. It moves {Listed(_channels.Keys.Select(Name))}.");
            }
            var model = moved[0];
            var scene = SceneOf(Name(model))!.Value;
            if (_jointsOf(scene) is not { All.Count: > 0 } joints)
                throw new InvalidDataException($"It's of {scene}, which nothing installed has, or which has no parts to move.");
            return Take(name, scene, joints, model);
        }

        /// <summary>Finds the animation that's meant and reads what it moves, giving its name.</summary>
        private string Choose(List<JsonObject> animations, List<int> models, string? wanted)
        {
            var named = animations.Select((a, i) => (Name: (string?)a["name"] ?? string.Create(CultureInfo.InvariantCulture, $"animation {i + 1}"), Animation: a, Moves: Moves(a))).ToList();
            var ofModel = named.Where(a => a.Moves.Count > 0).ToList();
            List<(string Name, JsonObject Animation, HashSet<int> Moves)> chosen;
            if (wanted is not null)
            {
                chosen = named.Where(a => string.Equals(a.Name, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
                if (chosen.Count == 0)
                    throw new InvalidDataException($"It has no animation called {wanted}. It has {Listed(named.Select(a => a.Name))}.");
            }
            else
            {
                var own = ofModel.Where(a => !AnimatedModel.IsGiven(a.Name)).ToList();
                // With nothing new in it, one of the model's that's there alone was changed under its own name.
                chosen = own.Count > 0 ? own : ofModel;
                if (chosen.Count == 0)
                    chosen = named;
                // Blender may export a part's keyframes apart from another's, each under a name of its own: together they're one.
                var isOneInPieces = own.Count > 1 && own.Sum(a => a.Moves.Count) == own.SelectMany(a => a.Moves).Distinct().Count();
                if (chosen.Select(a => a.Name).Distinct().Count() > 1 && !isOneInPieces)
                {
                    var names = chosen.Select(a => a.Name).Distinct().ToList();
                    throw new WhichAnimationException(names, (own.Count > 0 ? $"It has several animations: {Listed(names)}." : $"All its animations are ones the model has already: {Listed(names)}.")
                        + " Say which is meant (--animation, by command), or export it with Blender's Animation Mode at Active Actions merged.");
                }
                if (isOneInPieces)
                    _notes.Add($"It has {own.Count} animations that each move parts of their own, {Listed(own.Select(a => a.Name))}, which were taken as one.");
            }
            _channels = [];
            foreach (var (_, animation, _) in chosen)
                ReadChannels(animation);
            return chosen[0].Name;

            HashSet<int> Moves(JsonObject animation) =>
                [.. animation["channels"]!.AsArray().Select(c => OrdinaryModel.Whole(c!["target"]!["node"])).OfType<int>().Where(n => models.Any(m => n == m || Above(n).Contains(m)))];
        }

        private void ReadChannels(JsonObject animation)
        {
            foreach (var channel in animation["channels"]!.AsArray())
            {
                var target = channel!["target"]!;
                if (OrdinaryModel.Whole(target["node"]) is not { } node)
                    continue;
                var path = (string)target["path"]!;
                if (path is not (GlbReader.Translation or GlbReader.Rotation or GlbReader.Scale))
                {
                    _notes.Add("Its shape keys are left out: only parts move.");
                    continue;
                }
                var sampler = animation["samplers"]![OrdinaryModel.Whole(channel["sampler"])!.Value]!;
                var interpolation = (string?)sampler["interpolation"] ?? "LINEAR";
                var (times, values) = (Floats(OrdinaryModel.Whole(sampler["input"])!.Value, 1), Floats(OrdinaryModel.Whole(sampler["output"])!.Value, path == GlbReader.Rotation ? 4 : 3));
                if (times.Length == 0 || values.Length != times.Length * (path == GlbReader.Rotation ? 4 : 3) * (interpolation == "CUBICSPLINE" ? 3 : 1))
                    throw new FormatException();
                for (var i = 1; i < times.Length; i++)
                {
                    if (times[i] <= times[i - 1])
                        throw new FormatException();
                }
                if (!_channels.TryGetValue(node, out var of))
                    _channels[node] = of = [];
                of[path] = new Channel(node, path, times, values, interpolation);
            }
        }

        private float[] Floats(int index, int width)
        {
            var accessor = _root["accessors"]![index]!.AsObject();
            if (OrdinaryModel.Whole(accessor["componentType"]) != 5126 || accessor["sparse"] is not null || accessor["bufferView"] is null || (string?)accessor["type"] != width switch { 1 => "SCALAR", 3 => "VEC3", _ => "VEC4" })
                throw new InvalidDataException("Its keyframes have been made smaller in a way the game doesn't read. Use the file as Blender exported it.");
            var view = _root["bufferViews"]![OrdinaryModel.Whole(accessor["bufferView"])!.Value]!;
            var at = (OrdinaryModel.Whole(view["byteOffset"]) ?? 0) + (OrdinaryModel.Whole(accessor["byteOffset"]) ?? 0);
            var stride = OrdinaryModel.Whole(view["byteStride"]) ?? 4 * width;
            var count = OrdinaryModel.Whole(accessor["count"])!.Value;
            if (count < 0 || at < 0 || stride < 4 * width || count > 0 && (long)at + (long)(count - 1) * stride + 4 * width > _bin.Length)
                throw new FormatException();
            var values = new float[count * width];
            for (var i = 0; i < count; i++)
            {
                for (var c = 0; c < width; c++)
                    values[i * width + c] = BinaryPrimitives.ReadSingleLittleEndian(_bin.AsSpan(at + i * stride + 4 * c));
            }
            return values.All(float.IsFinite) ? values : throw new InvalidDataException("Some of its keyframes aren't numbers. Export it again.");
        }

        // ---- Onto the model's joints -------------------------------------------------------------------------------------

        private ReadAnimation Take(string name, RecordId scene, SceneJoints joints, int model)
        {
            var parts = Parts(joints, model);
            var (first, last) = (_channels.Values.SelectMany(c => c.Values).Min(c => c.Times[0]), _channels.Values.SelectMany(c => c.Values).Max(c => c.Times[^1]));
            var ticks = Math.Round((last - (double)first) * SceneNames.AnimationSamplesPerSecond) + 1;
            if (ticks > ModClip.MostTicks)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{name} lasts {(last - first) / 60:0.#} minutes, and an animation may be five at most. Check the scene's end frame."));
            var length = (int)ticks;
            var size = Size(joints, parts, first);

            // Where each part is at every tick, in its parent part.
            var poses = new Dictionary<int, Pose[]>();
            var folded = parts.ToDictionary(p => p.Key, p => Between(joints.All[p.Key], p.Value, parts, model));
            for (var i = 0; i < length; i++)
            {
                // The last tick is the last key, wherever between two ticks that is.
                var time = i == length - 1 ? last : first + i / (float)SceneNames.AnimationSamplesPerSecond;
                foreach (var (t, node) in parts)
                {
                    var pose = At(node, time);
                    foreach (var between in folded[t])
                        pose = pose.In(At(between, time));
                    pose = pose with { Place = pose.Place / size };
                    if (joints.All[t].Parent is null)
                        pose = pose.In(Whole(model, time, size));
                    if (!poses.TryGetValue(t, out var of))
                        poses[t] = of = new Pose[length];
                    of[i] = pose;
                }
            }
            if (Above(model).Prepend(model).Any(n => _channels.TryGetValue(n, out var c) && c.TryGetValue(GlbReader.Scale, out var s) && Enumerable.Range(0, s.Values.Length / 3).Any(i => Vector3.Distance(new(s.Values[3 * i], s.Values[3 * i + 1], s.Values[3 * i + 2]), new(s.Values[0], s.Values[1], s.Values[2])) > 0.01f)))
                _notes.Add("The whole model's growing or shrinking is left out: animate the parts' scale instead.");

            Settle(joints, poses);
            var tracks = new Dictionary<int, ClipTrack>();
            foreach (var (t, of) in poses)
            {
                var rest = joints.All[t];
                if (of.All(p => Vector3.Distance(p.Place, rest.Place) < Still && MathF.Abs(Quaternion.Dot(p.Rotation, Quaternion.Normalize(rest.Rotation))) > 1 - 1e-7f && Vector3.Distance(p.Scale, rest.Scale) < Still))
                    continue;
                tracks[t] = new ClipTrack(rest, Once([.. of.Select(p => p.Place)]), Once([.. of.Select(p => p.Rotation)]), Once([.. of.Select(p => p.Scale)]));
            }
            if (tracks.Count == 0)
                throw new InvalidDataException($"{name} leaves the model standing as it does by itself. Check that the parts' keyframes are in what was exported.");
            Leftovers(joints, parts, model);
            IReadOnlyList<string> notes = [.. _notes.Distinct()];
            return new ReadAnimation(ModClip.Write(scene, joints, WithoutMark(name), length, tracks, notes), notes);
        }

        /// <summary>The model's parts by their transforms, however Blender has renamed them.</summary>
        private Dictionary<int, int> Parts(SceneJoints joints, int model)
        {
            var parts = new Dictionary<int, int>();
            var under = Enumerable.Range(0, _nodes.Count).Where(n => Above(n).Contains(model)).ToLookup(n => WithoutMark(Name(n)));
            foreach (var t in joints.All.Keys)
            {
                var name = SceneNames.Transform(t);
                var found = under[name].ToList();
                if (found.Count > 1 && found.Where(_channels.ContainsKey).ToList() is { Count: > 0 } moved)
                {
                    if (moved.Count > 1)
                        throw new InvalidDataException($"There are {found.Count} parts called {name}, and it moves more than one of them. Take the copies out.");
                    found = moved;
                }
                if (found.Count > 0)
                    parts[t] = found.OrderBy(n => IsCopy(Name(n))).First();
            }
            var missing = joints.All.Keys.Except(parts.Keys).ToList();
            if (missing.Count > 0)
                _notes.Add($"{Listed(missing.Select(SceneNames.Transform))} {(missing.Count == 1 ? "isn't" : "aren't")} in it, and {(missing.Count == 1 ? "stays" : "stay")} as the model has {(missing.Count == 1 ? "it" : "them")} standing.");
            return parts;
        }

        /// <summary>What's between a part and the one it belongs under, nearest first: whatever the author put there.</summary>
        private List<int> Between(SceneJoint joint, int node, Dictionary<int, int> parts, int model)
        {
            var between = new List<int>();
            var wanted = joint.Parent is { } parent ? parts.TryGetValue(parent, out var p) ? p : -1 : model;
            foreach (var above in Above(node))
            {
                if (above == wanted)
                    return between;
                if (above == model || parts.ContainsValue(above))
                    break;
                between.Add(above);
            }
            throw new InvalidDataException($"{SceneNames.Transform(joint.Transform)} isn't {(joint.Parent is { } of ? $"under {SceneNames.Transform(of)}" : "at the top")} any more, where the model has it. Put its parent back in Blender (Ctrl+P, Object, Keep Transform), and export it again.");
        }

        /// <summary>Where the empty that holds the model is, and all that's above it, but for how large that has it, which is a program's unit or the author's own wish to see it larger.</summary>
        private Pose Whole(int model, float time, float size)
        {
            var whole = At(model, time);
            foreach (var above in Above(model))
                whole = whole.In(At(above, time));
            var scale = (MathF.Abs(whole.Scale.X) + MathF.Abs(whole.Scale.Y) + MathF.Abs(whole.Scale.Z)) / 3;
            return new Pose(scale > 0 ? whole.Place / (size * scale) : Vector3.Zero, whole.Rotation, Vector3.One);
        }

        /// <summary>
        /// How many times the model's size its parts are apart, 1 where they're as they were, by those that mostly stay where their joints are. A file that's lying down, with its up another way, is refused.
        /// </summary>
        private float Size(SceneJoints joints, Dictionary<int, int> parts, float time)
        {
            var apart = parts.Where(p => joints.All[p.Key] is { Parent: not null } j && j.Place.Length() > 0.05f).Select(p => (Is: At(p.Value, time).Place, Stands: Stands(_nodes[p.Value]!.AsObject()).Place, Was: joints.All[p.Key].Place)).ToList();
            if (apart.Count < 3)
                return 1;
            var ratios = apart.Select(a => a.Is.Length() / a.Was.Length()).Order().ToList();
            var size = ratios[ratios.Count / 2];
            // A model the game shrinks or spreads as it moves is as large as ever: another size is one it stands at too.
            var stands = apart.Select(a => a.Stands.Length() / a.Was.Length()).Order().ElementAt(apart.Count / 2);
            if (MathF.Abs(stands / size - 1) > 0.03f)
                size = 1;
            if (size < 1e-6f || ratios.Count(r => MathF.Abs(r / size - 1) < 0.03f) * 2 < ratios.Count)
                return 1;
            bool Fits(Vector3 a, Vector3 b) => Vector3.Distance(a / size, b) < 0.1f * b.Length();
            if (apart.Count(a => Fits(a.Is, a.Was)) * 2 < apart.Count && apart.Count(a => Fits(new Vector3(a.Is.X, a.Is.Z, -a.Is.Y), a.Was)) * 2 > apart.Count)
                throw new InvalidDataException("It's lying on its back: Blender's up is another way than glTF's. Export it again with Transform, +Y Up on.");
            if (MathF.Abs(size - 1) < 0.03f)
                return 1;
            _notes.Add(string.Create(CultureInfo.InvariantCulture, $"Its model is {size:0.###} times the size of the game's, so its distances were brought back to the game's."));
            return size;
        }

        /// <summary>
        /// The game draws the root transform where the body stands, whatever its place, and moves the body by how far it goes forward. So what the author gave it up, down and to the sides is given to the
        /// parts under it, or whoever sinks to the ground would hang in the air.
        /// </summary>
        private void Settle(SceneJoints joints, Dictionary<int, Pose[]> poses)
        {
            if (!poses.TryGetValue(SceneJoints.Root, out var root) || joints.All[SceneJoints.Root] is not { Parent: null } rest)
                return;
            var under = poses.Where(p => joints.All[p.Key].Parent == SceneJoints.Root).Select(p => p.Value).ToList();
            for (var i = 0; i < root.Length; i++)
            {
                var off = root[i].Place - rest.Place;
                off.Z = 0;
                if (off.Length() < Still || root[i].Scale is not { X: not 0, Y: not 0, Z: not 0 })
                    continue;
                root[i] = root[i] with { Place = root[i].Place - off };
                var by = Vector3.Transform(off, Quaternion.Conjugate(root[i].Rotation)) / root[i].Scale;
                foreach (var part in under)
                    part[i] = part[i] with { Place = part[i].Place + by };
            }
        }

        private void Leftovers(SceneJoints joints, Dictionary<int, int> parts, int model)
        {
            var known = parts.SelectMany(p => Between(joints.All[p.Key], p.Value, parts, model)).Concat(parts.Values).Append(model).Concat(Above(model)).ToHashSet();
            var left = _channels.Keys.Where(n => !known.Contains(n)).Select(Name).ToList();
            if (left.Count > 0)
                _notes.Add($"{Listed(left)} {(left.Count == 1 ? "isn't one" : "aren't any")} of the model's parts, so what {(left.Count == 1 ? "it does" : "they do")} is left out.");
        }

        private static IReadOnlyList<Vector3> Once(Vector3[] values) => values.All(v => Vector3.Distance(v, values[0]) < 1e-6f) ? [values[0]] : values;

        private static IReadOnlyList<Quaternion> Once(Quaternion[] values) => values.All(v => MathF.Abs(Quaternion.Dot(v, values[0])) > 1 - 1e-7f) ? [values[0]] : values;

        // ---- At a time ---------------------------------------------------------------------------------------------------

        private readonly Dictionary<int, Pose> _still = [];

        private Pose At(int node, float time)
        {
            if (!_still.TryGetValue(node, out var pose))
                _still[node] = pose = Stands(_nodes[node]!.AsObject());
            if (!_channels.TryGetValue(node, out var channels))
                return pose;
            if (channels.TryGetValue(GlbReader.Translation, out var place))
                pose = pose with { Place = Vector(Sample(place, 3, time)) };
            if (channels.TryGetValue(GlbReader.Rotation, out var rotation))
                pose = pose with { Rotation = Turn(Sample(rotation, 4, time)) };
            if (channels.TryGetValue(GlbReader.Scale, out var scale))
                pose = pose with { Scale = Vector(Sample(scale, 3, time)) };
            return pose;
        }

        private static Pose Stands(JsonObject node)
        {
            if (Numbers("matrix", 16) is { } m)
            {
                return Matrix4x4.Decompose(new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]), out var s, out var r, out var t)
                    ? new Pose(t, r, s) : throw new FormatException();
            }
            return new Pose(Numbers(GlbReader.Translation, 3) is { } place ? Vector(place) : Vector3.Zero, Numbers(GlbReader.Rotation, 4) is { } turn ? Turn(turn) : Quaternion.Identity,
                Numbers(GlbReader.Scale, 3) is { } scale ? Vector(scale) : Vector3.One);

            float[]? Numbers(string name, int count) => node[name] is not JsonArray values ? null
                : values.Select(v => (float)double.Parse(v!.ToJsonString(), CultureInfo.InvariantCulture)).ToArray() is var f && f.Length == count && f.All(float.IsFinite) ? f : throw new FormatException();
        }

        private static Vector3 Vector(float[] v) => new(v[0], v[1], v[2]);

        private static Quaternion Turn(float[] v) => new Quaternion(v[0], v[1], v[2], v[3]) is var q && q.LengthSquared() > 1e-8f ? Quaternion.Normalize(q) : throw new FormatException();

        /// <summary>A channel's value at a time, held before its first key and after its last, by glTF's three ways between keys.</summary>
        private static float[] Sample(Channel channel, int width, float time)
        {
            var (times, values) = (channel.Times, channel.Values);
            var isCubic = channel.Interpolation == "CUBICSPLINE";
            float[] Key(int key, int part = 1) => values.AsSpan(isCubic ? (key * 3 + part) * width : key * width, width).ToArray();
            // A tick that's a hair off a key's time, by its rounding, is that key's.
            var next = Array.FindIndex(times, t => t > time + 1e-4f);
            if (next < 0)
                return Key(times.Length - 1);
            if (next == 0)
                return Key(0);
            var (from, to) = (times[next - 1], times[next]);
            var u = Math.Clamp((time - from) / (to - from), 0, 1);
            var (a, b) = (Key(next - 1), Key(next));
            if (channel.Interpolation == "STEP")
                return a;
            if (isCubic)
            {
                var (outOf, into, span, u2, u3) = (Key(next - 1, 2), Key(next, 0), to - from, u * u, u * u * u);
                return [.. Enumerable.Range(0, width).Select(c => (2 * u3 - 3 * u2 + 1) * a[c] + (u3 - 2 * u2 + u) * span * outOf[c] + (3 * u2 - 2 * u3) * b[c] + (u3 - u2) * span * into[c])];
            }
            if (width == 4)
            {
                var q = Quaternion.Slerp(Turn(a), Turn(b), u);
                return [q.X, q.Y, q.Z, q.W];
            }
            return [.. Enumerable.Range(0, width).Select(c => a[c] + (b[c] - a[c]) * u)];
        }

        private static string Listed(IEnumerable<string> names)
        {
            var all = names.Distinct().ToList();
            const int Most = 8;
            return all.Count > Most ? $"{string.Join(", ", all.Take(Most))} and {all.Count - Most} more" : all.Count > 1 ? $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}" : all.FirstOrDefault() ?? "nothing";
        }
    }
}
