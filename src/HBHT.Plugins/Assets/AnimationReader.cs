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

    private sealed class Reading
    {
        private readonly JsonObject _root;
        private readonly Func<RecordId, SceneJoints?> _jointsOf;
        private readonly JsonArray _nodes;
        private readonly List<string> _notes = [];
        private readonly GltfMotion _motion;

        public Reading(JsonObject root, byte[] bin, Func<RecordId, SceneJoints?> jointsOf)
        {
            (_root, _jointsOf) = (root, jointsOf);
            _motion = new GltfMotion(root, bin, _notes);
            _nodes = _motion.Nodes;
        }

        private Dictionary<int, Dictionary<string, GltfChannel>> Channels => _motion.Channels;

        private string Name(int node) => _motion.Name(node);

        private IEnumerable<int> Above(int node) => _motion.Above(node);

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
            var moved = models.Where(m => Channels.Keys.Any(n => n == m || Above(n).Contains(m))).ToList();
            if (moved.Count != 1)
            {
                throw new InvalidDataException(moved.Count > 1 ? $"{name} moves {moved.Count} copies of the model at once. Take the others out, and export it again."
                    : $"{name} moves none of the model's parts, which are called transform 3 and so on. It moves {Listed(Channels.Keys.Select(Name))}.");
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
            _motion.Play(chosen.Select(c => c.Animation));
            return chosen[0].Name;

            HashSet<int> Moves(JsonObject animation) =>
                [.. animation["channels"]!.AsArray().Select(c => OrdinaryModel.Whole(c!["target"]!["node"])).OfType<int>().Where(n => models.Any(m => n == m || Above(n).Contains(m)))];
        }

        // ---- Onto the model's joints -------------------------------------------------------------------------------------

        private ReadAnimation Take(string name, RecordId scene, SceneJoints joints, int model)
        {
            var parts = Parts(joints, model);
            var (first, last) = (Channels.Values.SelectMany(c => c.Values).Min(c => c.Times[0]), Channels.Values.SelectMany(c => c.Values).Max(c => c.Times[^1]));
            var ticks = Math.Round((last - (double)first) * SceneNames.AnimationSamplesPerSecond) + 1;
            if (ticks > ModClip.MostTicks)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{name} lasts {(last - first) / 60:0.#} minutes, and an animation may be five at most. Check the scene's end frame."));
            var length = (int)ticks;
            var size = Size(joints, parts, first);

            // Where each part is at every tick, in its parent part.
            var poses = new Dictionary<int, GltfPose[]>();
            var folded = parts.ToDictionary(p => p.Key, p => Between(joints.All[p.Key], p.Value, parts, model));
            for (var i = 0; i < length; i++)
            {
                // The last tick is the last key, wherever between two ticks that is.
                var time = i == length - 1 ? last : first + i / (float)SceneNames.AnimationSamplesPerSecond;
                foreach (var (t, node) in parts)
                {
                    var pose = _motion.At(node, time);
                    foreach (var between in folded[t])
                        pose = pose.In(_motion.At(between, time));
                    pose = pose with { Place = pose.Place / size };
                    if (joints.All[t].Parent is null)
                        pose = pose.In(Whole(model, time, size));
                    if (!poses.TryGetValue(t, out var of))
                        poses[t] = of = new GltfPose[length];
                    of[i] = pose;
                }
            }
            if (Above(model).Prepend(model).Any(n => Channels.TryGetValue(n, out var c) && c.TryGetValue(GlbReader.Scale, out var s) && Enumerable.Range(0, s.Values.Length / 3).Any(i => Vector3.Distance(new(s.Values[3 * i], s.Values[3 * i + 1], s.Values[3 * i + 2]), new(s.Values[0], s.Values[1], s.Values[2])) > 0.01f)))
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
                if (found.Count > 1 && found.Where(Channels.ContainsKey).ToList() is { Count: > 0 } moved)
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
        private GltfPose Whole(int model, float time, float size)
        {
            var whole = _motion.At(model, time);
            foreach (var above in Above(model))
                whole = whole.In(_motion.At(above, time));
            var scale = (MathF.Abs(whole.Scale.X) + MathF.Abs(whole.Scale.Y) + MathF.Abs(whole.Scale.Z)) / 3;
            return new GltfPose(scale > 0 ? whole.Place / (size * scale) : Vector3.Zero, whole.Rotation, Vector3.One);
        }

        /// <summary>
        /// How many times the model's size its parts are apart, 1 where they're as they were, by those that mostly stay where their joints are. A file that's lying down, with its up another way, is refused.
        /// </summary>
        private float Size(SceneJoints joints, Dictionary<int, int> parts, float time)
        {
            var apart = parts.Where(p => joints.All[p.Key] is { Parent: not null } j && j.Place.Length() > 0.05f).Select(p => (Is: _motion.At(p.Value, time).Place, Stands: GltfMotion.Stands(_nodes[p.Value]!.AsObject()).Place, Was: joints.All[p.Key].Place)).ToList();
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
        private void Settle(SceneJoints joints, Dictionary<int, GltfPose[]> poses)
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
            var left = Channels.Keys.Where(n => !known.Contains(n)).Select(Name).ToList();
            if (left.Count > 0)
                _notes.Add($"{Listed(left)} {(left.Count == 1 ? "isn't one" : "aren't any")} of the model's parts, so what {(left.Count == 1 ? "it does" : "they do")} is left out.");
        }

        private static IReadOnlyList<Vector3> Once(Vector3[] values) => values.All(v => Vector3.Distance(v, values[0]) < 1e-6f) ? [values[0]] : values;

        private static IReadOnlyList<Quaternion> Once(Quaternion[] values) => values.All(v => MathF.Abs(Quaternion.Dot(v, values[0])) > 1 - 1e-7f) ? [values[0]] : values;

        private static string Listed(IEnumerable<string> names)
        {
            var all = names.Distinct().ToList();
            const int Most = 8;
            return all.Count > Most ? $"{string.Join(", ", all.Take(Most))} and {all.Count - Most} more" : all.Count > 1 ? $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}" : all.FirstOrDefault() ?? "nothing";
        }
    }
}
