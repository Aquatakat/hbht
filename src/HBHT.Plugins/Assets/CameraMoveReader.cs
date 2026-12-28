using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HBHT.Plugins.Assets;

/// <summary>A camera's move taken from an artist's file.</summary>
/// <param name="File">Its file, as a mod keeps it (<see cref="CameraMove"/>).</param>
/// <param name="Shot">The shot that the file says it was written out of, or null where it says none.</param>
/// <param name="Says">What it came to, a sentence.</param>
public sealed record ReadMove(byte[] File, RecordId? Shot, string Says);

/// <summary>There are several cameras in a file, any of which may be the one that's meant.</summary>
public sealed class WhichCameraException(IReadOnlyList<string> names, string message) : Exception(message)
{
    public IReadOnlyList<string> Names { get; } = names;
}

/// <summary>
/// Takes a camera's move alone out of a glTF that an artist's program saved, such as Blender, which may have begun as <see cref="ShotModel"/>'s (docs/systems/cinematics.md#a-move-from-blender). What it can't take it
/// refuses, as an <see cref="InvalidDataException"/>, a <see cref="WhichCameraException"/> or a <see cref="WhichAnimationException"/> in words for its author.
/// </summary>
public static partial class CameraMoveReader
{
    // As far apart as the frames of a slow film may be, in seconds: keys that are further are somebody's own, with a way between them.
    private const float FrameMost = 1 / 11f;

    [GeneratedRegex(@"\.\d{3,}$")]
    private static partial Regex CopyMark();

    private static string WithoutMark(string? name) => CopyMark().Replace(name ?? "", "");

    private static RecordId? ShotOf(string? name) => RecordId.TryParse(WithoutMark(name), out var id) && id.Type == RecordTypes.Shot ? id : null;

    private static IEnumerable<JsonNode> All(JsonObject root, string name) => (root[name] as JsonArray ?? []).OfType<JsonNode>();

    /// <summary>Whether a file is a shot's place and people as they were written out, by the empty they're under or by what's drawn, so that none of it's ever taken for a mod's own model.</summary>
    public static bool IsOfShot(byte[] file) => Looks(file, root => All(root, "nodes").Any(n => ShotOf((string?)n["name"]) is not null) || All(root, "meshes").Any(m => ((string?)m["name"])?.StartsWith(ShotModel.Mesh, StringComparison.Ordinal) == true));

    /// <summary>Whether a file is for a camera's move: a shot's that was written out, one with a camera and nothing that's drawn, or a mod's own move already.</summary>
    public static bool IsFor(byte[] file) => IsOfShot(file) || Looks(file, root => CameraMove.IsMove(root) || All(root, "nodes").Any(n => n["camera"] is not null) && !All(root, "nodes").Any(n => n["mesh"] is not null));

    private static bool Looks(byte[] file, Func<JsonObject, bool> isSo)
    {
        try
        {
            return OrdinaryModel.Guarded(() => isSo(OrdinaryModel.Open(file).Root));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <param name="file">A binary glTF with everything inside it (<see cref="OrdinaryModel.Pack"/>).</param>
    /// <param name="camera">Which of its cameras, by its name, or null for the only one.</param>
    /// <param name="wanted">Which of its animations, by name, or null for whatever moves the camera.</param>
    public static ReadMove Read(byte[] file, string? camera = null, string? wanted = null) => OrdinaryModel.Guarded(() =>
    {
        var (root, bin) = OrdinaryModel.Open(file);
        // One that was taken from a mod's folder is one already.
        if (CameraMove.IsMove(root))
            return new ReadMove(file, null, Says(CameraMove.Read(file)));
        return new Reading(root, bin).Read(camera, wanted);
    });

    /// <summary>How long a move is and what its lens does, in words.</summary>
    public static string Says(CameraMove move)
    {
        var (least, most, first, last) = (move.Samples.Min(s => s.Fov), move.Samples.Max(s => s.Fov), move.Samples[0].Fov, move.Samples[^1].Fov);
        var isPast = Math.Min(first, last) - least > 0.05f || most - Math.Max(first, last) > 0.05f;
        var lens = most - least < 0.01f ? FormattableString.Invariant($"a lens of {least:0.#}° throughout")
            : FormattableString.Invariant($"a lens that goes from {first:0.#}° to {last:0.#}°") + (isPast ? FormattableString.Invariant($", between {least:0.#}° and {most:0.#}°") : "");
        return FormattableString.Invariant($"It's {move.Length / 60f:0.0#} s long, {move.Length} ticks, with {lens}.");
    }

    private sealed class Reading
    {
        private readonly JsonObject _root;
        private readonly GltfMotion _motion;
        private readonly List<string> _notes = [];

        public Reading(JsonObject root, byte[] bin)
        {
            _root = root;
            // What it says of what's left out is of the place and the people, none of which is wanted.
            _motion = new GltfMotion(root, bin, []);
        }

        public ReadMove Read(string? wantedCamera, string? wanted)
        {
            var node = Camera(wantedCamera);
            var name = NameOf(node);
            var number = OrdinaryModel.Whole(_motion.Nodes[node]!["camera"])!.Value;
            var camera = _root["cameras"]![number]!;
            if ((string?)camera["type"] != "perspective" || camera["perspective"] is not JsonObject seen)
                throw new InvalidDataException($"{name} is an orthographic camera, and the game has none: in Blender, set its lens's Type to Perspective.");
            // The one it's under, where the shot was opened twice in the one scene.
            var shot = _motion.Above(node).Concat(Enumerable.Range(0, _motion.Nodes.Count)).Where(n => ShotOf(_motion.Name(n)) is not null).Select(n => (int?)n).FirstOrDefault();
            CheckUp(shot);

            var lens = Play(name, node, number, shot, wanted);
            var still = (float)double.Parse(seen["yfov"]!.ToJsonString(), CultureInfo.InvariantCulture);
            var chain = Chain(node, shot).ToHashSet();
            var channels = _motion.Channels.Where(c => chain.Contains(c.Key)).SelectMany(c => c.Value.Values).Append(lens).OfType<GltfChannel>().ToList();
            if (channels.Count == 0)
                _notes.Add($"{name} doesn't move. If it does in Blender, by a constraint, a driver or a path, turn on Bake All Objects Animations under Animation in its export; or if it was exported without its animation, turn that on.");
            var (first, last) = channels.Count == 0 ? (0, 0) : (channels.Min(c => c.Times[0]), channels.Max(c => c.Times[^1]));
            const int PerSecond = SceneNames.AnimationSamplesPerSecond;
            // Every tick that has any of it: those a frame falls between see it on its way.
            var (begins, ends) = ((int)MathF.Floor(first * PerSecond + 1e-2f), (int)MathF.Ceiling(last * PerSecond - 1e-2f));
            if (ends - begins + 1 > CameraMove.MostTicks)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Its move lasts {(last - first) / 60:0.#} minutes, and one may be five at most. Check the scene's end frame."));

            CameraSample At(float time) => Seen(node, shot, time, lens is null ? still : GltfMotion.Value(lens, time));
            var cuts = Cuts(channels, At);
            var samples = new CameraSample[Math.Max(1, ends - begins + 1)];
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (begins + i) / (float)PerSecond;
                // A cut between two frames of a slower film is on the later of them, with nothing in between.
                foreach (var (from, to) in cuts)
                {
                    if (time > from && time < to - 1e-4f)
                        time = from;
                }
                samples[i] = At(time);
            }
            var move = CameraMove.Write(Math.Max(0, begins), samples, [.. _notes.Distinct()]);
            return new ReadMove(move, shot is { } its ? ShotOf(_motion.Name(its)) : null, CameraMoveReader.Says(CameraMove.Read(move)));
        }

        /// <summary>What a camera's called. Blender may give one a node of its own under its object, to turn it, which is named for that.</summary>
        private string NameOf(int node) => _motion.Name(node) is { Length: > 0 } name ? name.EndsWith("_Orientation", StringComparison.Ordinal) ? name[..^"_Orientation".Length] : name : string.Create(CultureInfo.InvariantCulture, $"camera {node}");

        private int Camera(string? wanted)
        {
            var cameras = Enumerable.Range(0, _motion.Nodes.Count).Where(n => _motion.Nodes[n]!["camera"] is not null).ToList();
            if (cameras.Count == 0)
                throw new InvalidDataException("There's no camera in it. In Blender's export, turn on Cameras, under Data, which is off until it's asked for; and with Selected Objects on, have the camera be among them.");
            var names = cameras.Select(NameOf).ToList();
            if (wanted is not null)
                return names.FindIndex(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? cameras[i] : throw new InvalidDataException($"It has no camera called {wanted}. It has {Listed(names)}.");
            return cameras.Count == 1 ? cameras[0] : throw new WhichCameraException(names, $"It has several cameras: {Listed(names)}. Say which is meant (--camera, by command), or export it with only that one.");
        }

        /// <summary>A file whose up is another way than glTF's is refused, where the empty that says which is up came back with it.</summary>
        private void CheckUp(int? shot)
        {
            if (shot is null || Enumerable.Range(0, _motion.Nodes.Count).Where(n => _motion.Parent(n) == shot && WithoutMark(_motion.Name(n)) == ShotModel.Up).Select(n => (int?)n).FirstOrDefault() is not { } up)
                return;
            var at = GltfMotion.Stands(_motion.Nodes[up]!.AsObject()).Place;
            if (at.Length() > 1e-6f && Vector3.Dot(Vector3.Normalize(at), Vector3.UnitZ) > 0.99f)
                throw new InvalidDataException("It's lying on its side: Blender's up is another way than glTF's. Export it again with Transform, +Y Up on.");
        }

        /// <summary>A camera and all that carries it, up to the empty that the shot is under, whose place is where the shot's coordinates start.</summary>
        private IEnumerable<int> Chain(int node, int? shot) => _motion.Above(node).Prepend(node).TakeWhile(n => n != shot);

        /// <summary>Finds what moves the camera and has it played, giving what its lens does, if it does anything.</summary>
        private GltfChannel? Play(string name, int node, int number, int? shot, string? wanted)
        {
            var chain = Chain(node, shot).ToHashSet();
            var all = All(_root, "animations").Select((a, i) => (Name: (string?)a["name"] ?? string.Create(CultureInfo.InvariantCulture, $"animation {i + 1}"), Animation: a.AsObject())).Select(a => (a.Name, a.Animation, Moves: Moves(a.Animation))).ToList();
            var chosen = all.Where(a => a.Moves.Count > 0).ToList();
            if (wanted is not null)
            {
                chosen = chosen.Where(a => string.Equals(a.Name, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
                if (chosen.Count == 0)
                    throw new InvalidDataException($"None of its animations that moves {name} is called {wanted}. It has {Listed(all.Select(a => a.Name))}.");
            }
            // The move it was written out with, where there's a new one.
            if (IsTwice() && chosen.Where(a => !a.Name.StartsWith(ShotModel.Animation, StringComparison.Ordinal)).ToList() is { Count: > 0 } own)
                chosen = own;
            // Blender may export the lens, the camera and what carries it each under a name of its own: together they're one.
            if (IsTwice())
            {
                var names = chosen.Select(a => a.Name).Distinct().ToList();
                throw new WhichAnimationException(names, $"It has several animations that move {name}: {Listed(names)}. Say which is meant (--animation, by command), or export it with Blender's Animation Mode at Active Actions merged.");
            }
            _motion.Play(chosen.Select(c => Of(c.Animation)));
            return chosen.Select(c => Lens(c.Animation, number)).FirstOrDefault(l => l is not null);

            // Only what's of the camera is read: the people's keys are many.
            JsonObject Of(JsonObject animation) => new()
            {
                ["channels"] = new JsonArray([.. animation["channels"]!.AsArray().Where(c => OrdinaryModel.Whole(c!["target"]!["node"]) is { } n && chain.Contains(n)).Select(c => c!.DeepClone())]),
                ["samplers"] = animation["samplers"]!.DeepClone(),
            };

            bool IsTwice() => chosen.Sum(a => a.Moves.Count) > chosen.SelectMany(a => a.Moves).Distinct().Count();

            // What of the camera an animation has: a part of it by its node, or its lens.
            HashSet<(int, string)> Moves(JsonObject animation) =>
                [.. animation["channels"]!.AsArray().Select(c => c!["target"]!).Select(t => OrdinaryModel.Whole(t["node"]) is { } n ? chain.Contains(n) ? (n, (string)t["path"]!) : ((int, string)?)null : IsLens(t, number) ? (-1, "lens") : null).OfType<(int, string)>()];
        }

        private static bool IsLens(JsonNode target, int camera) => (string?)target["extensions"]?[CameraMove.Pointer]?["pointer"] == CameraMove.LensOf(camera);

        private GltfChannel? Lens(JsonObject animation, int camera)
        {
            if (animation["channels"]!.AsArray().FirstOrDefault(c => IsLens(c!["target"]!, camera)) is not { } channel)
                return null;
            return _motion.Channel(animation, channel, 1);
        }

        /// <summary>What the camera has at a time, in the shot's coordinates.</summary>
        private CameraSample Seen(int node, int? shot, float time, float lens)
        {
            Matrix4x4 Place(int at) => _motion.Above(at).Prepend(at).Aggregate(Matrix4x4.Identity, (m, n) => m * _motion.At(n, time).Matrix);
            var at = Place(node);
            if (shot is { } origin)
                at *= Matrix4x4.Invert(Place(origin), out var back) ? back : throw new InvalidDataException($"The empty that the shot is under, {_motion.Name(origin)}, has been shrunk to nothing. Set its scale back to 1.");
            // By which way it looks and what's up to it, as a camera has no size, whatever carries it.
            var (ahead, up) = (-new Vector3(at.M31, at.M32, at.M33), new Vector3(at.M21, at.M22, at.M23));
            if (ahead.Length() < 1e-9f || Vector3.Cross(ahead, up).Length() < 1e-9f * ahead.Length())
                throw new InvalidDataException($"{NameOf(node)} is shrunk to nothing somewhere in its move, so it looks nowhere. Move what carries it without changing its scale.");
            var back2 = -Vector3.Normalize(ahead);
            var right = Vector3.Normalize(Vector3.Cross(up, back2));
            var top = Vector3.Cross(back2, right);
            var turn = Quaternion.CreateFromRotationMatrix(new Matrix4x4(right.X, right.Y, right.Z, 0, top.X, top.Y, top.Z, 0, back2.X, back2.Y, back2.Z, 0, 0, 0, 0, 1));
            var fov = lens * 180 / MathF.PI;
            if (!float.IsFinite(fov) || fov is < 0.1f or >= 180)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Its lens comes to {fov:0.#} degrees, which is none. Check the camera's field of view."));
            return new CameraSample(at.Translation, Quaternion.Normalize(turn), MathF.Round(fov, 4));
        }

        /// <summary>Between which frames the camera cuts, where they're further apart than the game's ticks.</summary>
        private static List<(float From, float To)> Cuts(List<GltfChannel> channels, Func<float, CameraSample> at)
        {
            var times = channels.SelectMany(c => c.Times).Distinct().Order().ToList();
            if (times.Count is < 3 or > CameraMove.MostTicks)
                return [];
            var frames = CameraMove.Read(CameraMove.Write(0, [.. times.Select(at)]));
            return [.. frames.Cuts.Select(i => (times[i - 1], times[i])).Where(c => c.Item2 - c.Item1 is <= FrameMost and > 1.01f / SceneNames.AnimationSamplesPerSecond)];
        }

        private static string Listed(IEnumerable<string> names)
        {
            var all = names.Distinct().ToList();
            const int Most = 8;
            return all.Count > Most ? $"{string.Join(", ", all.Take(Most))} and {all.Count - Most} more" : all.Count > 1 ? $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}" : all.FirstOrDefault() ?? "none";
        }
    }
}
