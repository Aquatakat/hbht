using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Assets;

/// <summary>How one joint goes through a clip: where it is from its parent's, its turn and its size, each a value a tick, or one for all of it.</summary>
/// <param name="Rest">The joint at rest in the scene the clip was made for.</param>
public sealed record ClipTrack(SceneJoint Rest, IReadOnlyList<Vector3> Places, IReadOnlyList<Quaternion> Rotations, IReadOnlyList<Vector3> Scales)
{
    public bool IsStill => Places.Count == 1 && Rotations.Count == 1 && Scales.Count == 1;

    /// <summary>The value at a sample, the only one there is for one that never changes.</summary>
    public static T At<T>(IReadOnlyList<T> values, int sample) => values[Math.Min(sample, values.Count - 1)];
}

/// <summary>
/// A mod's own animation (docs/formats/animation.md#a-mods-animations): <c>assets/&lt;mod&gt;/animation/&lt;name&gt;.glb</c>, a glTF with the joints of the scene it was made for and one animation of them, a sample a tick,
/// and nothing to draw. It's told by joints, so it plays on every scene with the same ones (<see cref="Misfit"/>). <see cref="AnimationReader"/> makes one of what an artist's program saved.
/// </summary>
public sealed class ModClip
{
    /// <summary>What <see cref="Write"/> signs its files with.</summary>
    public const string Generator = "hbht animation";

    /// <summary>The longest a clip may be: five minutes.</summary>
    public const int MostTicks = 5 * 60 * SceneNames.AnimationSamplesPerSecond;

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), ModClip> Known = [];

    private ModClip(RecordId scene, int length, IReadOnlyDictionary<int, ClipTrack> tracks, IReadOnlyList<string> notes) =>
        (Scene, Length, Tracks, Notes) = (scene, length, tracks, notes);

    /// <summary>The scene it was made for.</summary>
    public RecordId Scene { get; }

    /// <summary>How long it lasts, in ticks. The last tick shows the last key, so that a pose held at its end is the one its author ended on.</summary>
    public int Length { get; }

    /// <summary>The joints that it moves, or holds somewhere other than at rest, by their transform's number.</summary>
    public IReadOnlyDictionary<int, ClipTrack> Tracks { get; }

    /// <summary>The shape keys that it moves, by their names: how much of each there is, a value a tick, or one for all of it.</summary>
    public IReadOnlyDictionary<string, float[]> Shapes { get; private init; } = new Dictionary<string, float[]>();

    /// <summary>What of the author's file was changed or left out as it was brought in, which the clip keeps so that it can be said again.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>A mod's clip, read once for a file, or null where no plugin has it or it can't be read, which is a problem of its own.</summary>
    public static ModClip? For(PluginSet plugins, RecordId animation)
    {
        return animation.Namespace == RecordId.BaseNamespace || plugins.FindAsset(animation, "glb") is not { } path ? null : Of(path);
    }

    /// <summary>A clip's file, read once, or null for one that can't be read.</summary>
    internal static ModClip? Of(string path)
    {
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            return Known.TryGetValue(key, out var known) ? known : Known[key] = Read(File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Whether a file is one of these, by its generator.</summary>
    public static bool IsClip(JsonObject root) => (root["asset"]?["generator"] as JsonValue)?.TryGetValue(out string? by) == true && by == Generator;

    /// <summary>The names of the joints that those it moves are under, for a model of a mod's own.</summary>
    private Dictionary<int, string> _under = [];

    /// <summary>The joint of a scene that one of the clip's is: by its bone's name for a model of a mod's own, and by its number for the game's.</summary>
    private static SceneJoint? In(SceneJoints joints, SceneJoint joint) => joint.Bone is { } bone ? joints.Find(bone) : joints.All.GetValueOrDefault(joint.Transform);

    /// <summary>Why it can't play on a scene, as a sentence, or null where it can: every joint it moves has to be there, under the same one.</summary>
    public string? Misfit(SceneJoints joints, RecordId scene)
    {
        foreach (var track in Tracks.Values.OrderBy(t => t.Rest.Transform))
        {
            var (name, was) = (track.Rest.Name, _under.GetValueOrDefault(track.Rest.Transform));
            var there = In(joints, track.Rest);
            var now = there?.Parent is { } parent ? joints.All[parent].Name : null;
            var why = there is null ? $"has no {name}" : now != was ? $"has its {name} {Under(now)}, not {Under(was)}" : null;
            if (why is not null)
                return $"It was made for {Scene}, and {scene} {why}, so it can't play there: {(track.Rest.Bone is null && !joints.HasBones ? "write that model out and animate it" : "animate that model, and bring it in from there")}.";
        }
        return null;

        static string Under(string? parent) => parent is not null ? $"under {parent}" : "at the top";
    }

    /// <summary>Its tracks by the numbers of a scene that it fits, which for a model of a mod's own may be others since it was made.</summary>
    private IEnumerable<(SceneJoint Joint, ClipTrack Track)> On(SceneJoints joints) => Tracks.Values.Select(t => (Joint: In(joints, t.Rest)!, Track: t)).OrderBy(t => t.Joint.Transform);

    /// <summary>How each joint it moves is turned at one of its samples, in what it's under, by the numbers of a scene, but for those that the scene hasn't got.</summary>
    internal IEnumerable<(int Transform, Quaternion Turn)> TurnsAt(SceneJoints joints, int sample) =>
        Tracks.Values.Select(t => (Joint: In(joints, t.Rest), Turn: ClipTrack.At(t.Rotations, sample))).Where(t => t.Joint is not null).Select(t => (t.Joint!.Transform, t.Turn));

    // ---- The file --------------------------------------------------------------------------------------------------------

    /// <summary>A clip's file.</summary>
    /// <param name="joints">The scene's joints, all of which it names, so that the file stands by itself in Blender.</param>
    public static byte[] Write(RecordId scene, SceneJoints joints, string name, int length, IReadOnlyDictionary<int, ClipTrack> tracks, IReadOnlyList<string>? notes = null, IReadOnlyDictionary<string, float[]>? shapes = null)
    {
        var glb = new GlbParts(Generator);
        if (notes is { Count: > 0 })
            glb.Root["asset"]!["extras"] = new JsonObject { ["notes"] = new JsonArray([.. notes.Select(n => (JsonNode)n)]) };
        var nodes = glb.List("nodes");
        var at = joints.All.Keys.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i + 1);
        nodes.Add(new JsonObject { ["name"] = scene.ToString(), ["children"] = Children(null) });
        foreach (var joint in joints.All.Values)
        {
            var node = new JsonObject { ["name"] = SceneNames.Transform(joint.Transform), ["translation"] = GlbParts.Json(joint.Place), ["rotation"] = GlbParts.Json(joint.Rotation), ["scale"] = GlbParts.Json(joint.Scale) };
            if (joint.Bone is { } bone)
                node["extras"] = new JsonObject { [ExtrasKeys.Bone] = bone };
            if (Children(joint.Transform) is { Count: > 0 } children)
                node["children"] = children;
            nodes.Add(node);
        }
        glb.Root["scene"] = 0;
        glb.Root["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) });
        var animation = new JsonObject { ["name"] = name, ["channels"] = new JsonArray(), ["samplers"] = new JsonArray(), ["extras"] = new JsonObject { [ExtrasKeys.Length] = length } };
        glb.List("animations").Add(animation);
        var (every, first) = (glb.AddTicks(length), length == 1 ? 0 : glb.AddTicks(1));
        foreach (var (t, track) in tracks.OrderBy(t => t.Key))
        {
            GlbParts.AddChannel(animation, at[t], GlbReader.Translation, track.Places.Count == 1 ? first : every, glb.Add(GlbParts.Floats(track.Places), 3));
            GlbParts.AddChannel(animation, at[t], GlbReader.Rotation, track.Rotations.Count == 1 ? first : every, glb.Add(GlbParts.Floats(track.Rotations), 4));
            GlbParts.AddChannel(animation, at[t], GlbReader.Scale, track.Scales.Count == 1 ? first : every, glb.Add(GlbParts.Floats(track.Scales), 3));
        }
        if (shapes is { Count: > 0 })
            animation["extras"]![ExtrasKeys.Shapes] = new JsonObject([.. shapes.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)glb.Add(s.Value, 1)))]);
        return glb.Bytes();

        JsonArray Children(int? of) => new([.. joints.All.Values.Where(j => j.Parent == of).Select(j => (JsonNode)at[j.Transform])]);
    }

    /// <summary>Reads a clip's file. Anything else is an <see cref="InvalidDataException"/>, in words for the mod's author.</summary>
    public static ModClip Read(byte[] glb) => OrdinaryModel.Guarded(() =>
    {
        if (!IsClip(OrdinaryModel.Open(glb).Root))
            throw new InvalidDataException("It hasn't been made ready for the game: bring in what Blender saved with the editor or mod bring, rather than copying it here.");
        using var file = GlbReader.Parse(glb);
        var (nodes, animation) = (file.Root.GetProperty("nodes"), file.Root.GetProperty("animations")[0]);
        var scene = RecordId.Parse(nodes[0].GetProperty("name").GetString()!);
        var length = animation.GetProperty("extras").GetProperty(ExtrasKeys.Length).GetInt32();
        if (scene.Type != RecordTypes.Scene || length is < 1 or > MostTicks)
            throw new FormatException();
        var numbers = new int[nodes.GetArrayLength()];
        for (var i = 1; i < numbers.Length; i++)
            numbers[i] = SceneNames.TryTransform(nodes[i].GetProperty("name").GetString()!, out var t) ? t : throw new FormatException();
        var parents = new Dictionary<int, int>();
        for (var i = 1; i < numbers.Length; i++)
        {
            if (nodes[i].TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                    parents.Add(numbers[child.GetInt32()], numbers[i]);
            }
        }
        string? BoneOf(int node) => nodes[node].TryGetProperty("extras", out var said) && said.TryGetProperty(ExtrasKeys.Bone, out var bone) ? bone.GetString() : null;
        var names = Enumerable.Range(1, numbers.Length - 1).ToDictionary(i => numbers[i], i => BoneOf(i) ?? SceneNames.Transform(numbers[i]));
        var tracks = new Dictionary<int, ClipTrack>();
        foreach (var channels in GlbReader.Channels(animation).GroupBy(c => c.Node))
        {
            var rest = GlbReader.Rest(nodes[channels.Key]);
            var joint = new SceneJoint(numbers[channels.Key], parents.TryGetValue(numbers[channels.Key], out var parent) ? parent : null, channels.Key, Vector3.Zero, rest.Translation, rest.Rotation, rest.Scale, BoneOf(channels.Key));
            var by = channels.ToDictionary(c => c.Path, c => file.Floats(c.Keys));
            tracks.Add(joint.Transform, new ClipTrack(joint, Vectors(by[GlbReader.Translation]), Turns(by[GlbReader.Rotation]), Vectors(by[GlbReader.Scale])));
        }
        var shapes = animation.GetProperty("extras").TryGetProperty(ExtrasKeys.Shapes, out var moved) ? moved.EnumerateObject().ToDictionary(s => s.Name, s => Checked(file.Floats(s.Value.GetInt32()), v => v)) : [];
        return new ModClip(scene, length, tracks, file.Root.GetProperty("asset").TryGetProperty("extras", out var extras) && extras.TryGetProperty("notes", out var notes) ? [.. notes.EnumerateArray().Select(n => n.GetString()!)] : []) { _under = parents.ToDictionary(p => p.Key, p => names[p.Value]), Shapes = shapes };

        Vector3[] Vectors(float[] f) => Checked([.. Enumerable.Range(0, f.Length / 3).Select(i => new Vector3(f[3 * i], f[3 * i + 1], f[3 * i + 2]))], v => v.X + v.Y + v.Z);
        Quaternion[] Turns(float[] f) => Checked([.. Enumerable.Range(0, f.Length / 4).Select(i => new Quaternion(f[4 * i], f[4 * i + 1], f[4 * i + 2], f[4 * i + 3]))], q => 1 / q.LengthSquared());
        T[] Checked<T>(T[] values, Func<T, float> sum) => (values.Length == 1 || values.Length == length) && values.All(v => float.IsFinite(sum(v))) ? values : throw new FormatException();
    });

    // ---- On a scene ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A scene's glTF with mods' clips among its animations, written as the importer writes the game's own, so that everything that plays a scene plays them (docs/formats/animation.md#a-mods-animations).
    /// A clip that doesn't fit is left out.
    /// </summary>
    /// <remarks>
    /// Every one of a base actor's animations drives the same nodes, and one that no animation drives keeps what the last left it with. So a node that a clip moves and the game's own animations don't is held
    /// at rest in those, and one that they move and the clip doesn't, in the clip: whatever plays next, nothing is left as it was.
    /// </remarks>
    public static byte[] AddTo(byte[] scene, RecordId id, IReadOnlyList<(RecordId Id, ModClip Clip)> clips)
    {
        using var file = GlbReader.Parse(scene);
        var joints = SceneJoints.Read(file);
        clips = [.. clips.Where(c => c.Clip.Misfit(joints, id) is null)];
        if (clips.Count == 0)
            return scene;
        var glb = new GlbParts(scene);
        var nodes = file.Root.GetProperty("nodes");
        var billboards = Billboards(nodes, joints);
        var list = glb.List("animations");
        var extras = glb.Root["scenes"]![(int?)glb.Root["scene"] ?? 0]!.AsObject();
        if (extras["extras"] is not JsonObject)
            extras["extras"] = new JsonObject();
        extras = extras["extras"]!.AsObject();

        // One that only holds the scene still has to hold it at rest now, so it has channels like the others.
        foreach (var still in extras[ExtrasKeys.StillAnimations] as JsonArray ?? [])
        {
            list.Add(new JsonObject { ["name"] = SceneNames.Animation((int)still![ExtrasKeys.Borg6]!), ["channels"] = new JsonArray(), ["samplers"] = new JsonArray(), ["extras"] = still.DeepClone() });
        }
        extras.Remove(ExtrasKeys.StillAnimations);
        var games = list.Count;

        foreach (var (clip, of) in clips)
        {
            var animation = new JsonObject
            {
                ["name"] = SceneNames.Animation(clip), ["channels"] = new JsonArray(), ["samplers"] = new JsonArray(),
                ["extras"] = new JsonObject { [ExtrasKeys.Animation] = clip.ToString(), [ExtrasKeys.Length] = of.Length },
            };
            var count = of.Length + 1;
            var every = glb.AddTicks(count);
            var ends = Ends(of.Length);
            var tracks = of.On(joints).ToDictionary(t => t.Joint.Transform, t => t.Track);
            foreach (var (t, track) in tracks)
            {
                var joint = joints.All[t];
                var samples = track.IsStill ? 2 : count;
                var (translations, rotations, scales) = (new Vector3[samples], new Quaternion[samples], new Vector3[samples]);
                for (var i = 0; i < samples; i++)
                {
                    // The last is the first again, as the game's own end where they begin.
                    var (place, rotation, scale) = Posed(joint, track, i % (samples - 1));
                    translations[i] = joint.Translation(place, rotation, scale, joints.ParentPivot(joint));
                    (rotations[i], scales[i]) = (rotation, scale);
                }
                if (scales.Any(s => s.X * s.Y * s.Z < 0))
                    extras[ExtrasKeys.Mirrors] = true;
                Drive(animation, joint.Node, track.IsStill ? ends : every, translations, rotations, scales);
            }
            // A billboard isn't under its transform's node, so it's put where that would have it.
            foreach (var (t, node) in billboards.Where(b => Line(joints, b.Transform).Any(tracks.ContainsKey)))
            {
                var (translations, scales) = (new Vector3[count], new Vector3[count]);
                for (var i = 0; i < count; i++)
                {
                    var world = Matrix4x4.Identity;
                    foreach (var joint in Line(joints, t).Select(j => joints.All[j]))
                    {
                        var (place, rotation, scale) = tracks.TryGetValue(joint.Transform, out var track) ? Posed(joint, track, i % of.Length) : (joint.Place, joint.Rotation, joint.Scale);
                        world *= Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(joint.Translation(place, rotation, scale, joints.ParentPivot(joint)));
                        if (joint.Transform == t)
                            scales[i] = scale;
                    }
                    translations[i] = world.Translation;
                }
                GlbParts.AddChannel(animation, node, GlbReader.Translation, every, glb.Add(GlbParts.Floats(translations), 3));
                GlbParts.AddChannel(animation, node, GlbReader.Scale, every, glb.Add(GlbParts.Floats(scales), 3));
            }
            if (of.Shapes.Count > 0)
                animation["extras"]![ExtrasKeys.Shapes] = new JsonObject([.. of.Shapes.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)glb.Add(s.Value.Length == 1 ? s.Value : [.. s.Value, s.Value[0]], 1)))]);
            list.Add(animation);
        }

        var driven = list.Select(Driven).ToList();
        var (byGame, byClips) = (driven.Take(games).SelectMany(d => d).ToHashSet(), driven.Skip(games).SelectMany(d => d).ToHashSet());
        for (var i = 0; i < list.Count; i++)
        {
            var missing = (i < games ? byClips.Except(byGame) : byGame.Union(byClips)).Except(driven[i]).Order().ToList();
            // One of the game's that held the scene still had nothing at all, and holds all that any other moves.
            if (i < games && driven[i].Count == 0)
                missing = [.. byGame.Union(byClips).Order()];
            if (missing.Count == 0)
                continue;
            var ends = Ends((int)list[i]!["extras"]![ExtrasKeys.Length]!);
            foreach (var (node, path) in missing)
            {
                var rest = GlbReader.Rest(nodes[node]);
                float[] value = path switch
                {
                    GlbReader.Rotation => [rest.Rotation.X, rest.Rotation.Y, rest.Rotation.Z, rest.Rotation.W],
                    GlbReader.Translation => [rest.Translation.X, rest.Translation.Y, rest.Translation.Z],
                    _ => [rest.Scale.X, rest.Scale.Y, rest.Scale.Z],
                };
                GlbParts.AddChannel(list[i]!.AsObject(), node, path, ends, glb.Add([.. value, .. value], value.Length));
            }
        }
        return glb.Bytes();

        // What never changes has a sample at each end, so that the clip lasts as long.
        int Ends(int length) => glb.Add([0, length / (float)SceneNames.AnimationSamplesPerSecond], 1, bounded: true);

        void Drive(JsonObject animation, int node, int times, Vector3[] translations, Quaternion[] rotations, Vector3[] scales)
        {
            GlbParts.AddChannel(animation, node, GlbReader.Translation, times, glb.Add(GlbParts.Floats(translations), 3));
            GlbParts.AddChannel(animation, node, GlbReader.Rotation, times, glb.Add(GlbParts.Floats(rotations), 4));
            GlbParts.AddChannel(animation, node, GlbReader.Scale, times, glb.Add(GlbParts.Floats(scales), 3));
        }

        static HashSet<(int Node, string Path)> Driven(JsonNode? animation) =>
            [.. animation!["channels"]!.AsArray().Select(c => ((int)c!["target"]!["node"]!, (string)c["target"]!["path"]!))];
    }

    /// <summary>A joint of the scene it plays on: moved from its rest as the one it was made for is, so that a limb of another length keeps its own.</summary>
    private static (Vector3 Place, Quaternion Rotation, Vector3 Scale) Posed(SceneJoint joint, ClipTrack track, int sample) =>
        (joint.Place + (ClipTrack.At(track.Places, sample) - track.Rest.Place), ClipTrack.At(track.Rotations, sample), ClipTrack.At(track.Scales, sample));

    /// <summary>A transform and those it's under, itself first.</summary>
    private static IEnumerable<int> Line(SceneJoints joints, int transform)
    {
        for (int? t = transform; t is { } at; t = joints.All[at].Parent)
            yield return at;
    }

    private static List<(int Transform, int Node)> Billboards(JsonElement nodes, SceneJoints joints)
    {
        var found = new List<(int, int)>();
        for (var i = 0; i < nodes.GetArrayLength(); i++)
        {
            if (nodes[i].TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object && extras.TryGetProperty(ExtrasKeys.Transform, out var t)
                && nodes[i].GetProperty("name").GetString() == SceneNames.Billboard(t.GetInt32()) && joints.All.ContainsKey(t.GetInt32()))
                found.Add((t.GetInt32(), i));
        }
        return found;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Length} ticks of {Tracks.Count} joints for {Scene}");
}
