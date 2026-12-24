using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Assets;

/// <summary>What a camera has on a tick of a move.</summary>
/// <param name="Place">Where it is, in the shot's coordinates.</param>
/// <param name="Turn">How it's turned: it looks along its −Z, with its +Y up, as a glTF's camera does.</param>
/// <param name="Fov">How much it sees from top to bottom, in degrees.</param>
public readonly record struct CameraSample(Vector3 Place, Quaternion Turn, float Fov);

/// <summary>
/// A composed shot's camera's move, made in an artist's program (docs/systems/cinematics.md#a-move-from-blender): <c>assets/&lt;mod&gt;/cameramove/&lt;name&gt;.glb</c>, a glTF with a camera and nothing else, whose one animation has
/// a sample a tick. <see cref="CameraMoveReader"/> makes one of what the program saved.
/// </summary>
public sealed class CameraMove
{
    /// <summary>What <see cref="Write"/> signs its files with.</summary>
    public const string Generator = "hbht camera move";

    /// <summary>The longest a move may be: five minutes, as an animation.</summary>
    public const int MostTicks = ModClip.MostTicks;

    /// <summary>What a glTF's animation names a camera's lens by, with its number for the {0}: the extension that Blender writes with <i>Export Animation Pointer</i>.</summary>
    internal const string Pointer = "KHR_animation_pointer";

    // A jump from one tick to the next that's so many times the steps about it, and so far or so much of a turn at least, is a cut.
    private const float CutTimes = 8, CutFar = 0.25f, CutTurn = 0.12f;

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), CameraMove> Known = [];

    private CameraMove(int begins, IReadOnlyList<CameraSample> samples, IReadOnlyList<string> notes)
    {
        (Begins, Samples, Notes) = (begins, samples, notes);
        Cuts = [.. Enumerable.Range(1, Math.Max(0, samples.Count - 1)).Where(IsCut)];
    }

    /// <summary>The tick of the file's own clock that it begins on, 60 to a second.</summary>
    public int Begins { get; }

    /// <summary>What the camera has on each tick, from its first.</summary>
    public IReadOnlyList<CameraSample> Samples { get; }

    /// <summary>How many ticks it lasts.</summary>
    public int Length => Samples.Count;

    /// <summary>Which of its samples the camera jumps to, rather than having gone there.</summary>
    public IReadOnlyList<int> Cuts { get; }

    /// <summary>What of the author's file was changed or left out as it was brought in.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>What it has so many ticks after it began: before that its first, and once it's over its last.</summary>
    public CameraSample At(int tick) => Samples[Math.Clamp(tick, 0, Samples.Count - 1)];

    private bool IsCut(int i)
    {
        var (far, turn) = Step(i);
        var (before, after) = (i > 1 ? Step(i - 1) : default, i + 1 < Samples.Count ? Step(i + 1) : default);
        return far > CutFar && far > CutTimes * Math.Max(before.Far, after.Far) || turn > CutTurn && turn > CutTimes * Math.Max(before.Turn, after.Turn);
    }

    private (float Far, float Turn) Step(int i) =>
        (Vector3.Distance(Samples[i].Place, Samples[i - 1].Place), 2 * MathF.Acos(Math.Min(1, MathF.Abs(Quaternion.Dot(Samples[i].Turn, Samples[i - 1].Turn)))));

    /// <summary>A mod's move, read once for a file, or null where no plugin has it or it can't be read, which is a problem of its own.</summary>
    public static CameraMove? For(PluginSet plugins, RecordId move)
    {
        if (plugins.FindAsset(move, "glb") is not { } path)
            return null;
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            return Known.TryGetValue(key, out var known) ? known : Known.GetOrAdd(key, Read(File.ReadAllBytes(path)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Whether a file is one of these, by its generator.</summary>
    internal static bool IsMove(JsonObject root) => (root["asset"]?["generator"] as JsonValue)?.TryGetValue(out string? by) == true && by == Generator;

    // ---- The file --------------------------------------------------------------------------------------------------------

    /// <summary>A move's file, which stands by itself in Blender too.</summary>
    public static byte[] Write(int begins, IReadOnlyList<CameraSample> samples, IReadOnlyList<string>? notes = null)
    {
        var glb = new GlbParts(Generator);
        if (notes is { Count: > 0 })
            glb.Root["asset"]!["extras"] = new JsonObject { ["notes"] = new JsonArray([.. notes.Select(n => (JsonNode)n)]) };
        var animation = AddCamera(glb, "camera", samples, begins);
        glb.List("animations").Add(animation);
        glb.Root["scene"] = 0;
        glb.Root["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) });
        return glb.Bytes();
    }

    /// <summary>Puts a camera that moves in a file, as its last node, and gives the animation that has it, which isn't in the file yet.</summary>
    internal static JsonObject AddCamera(GlbParts glb, string name, IReadOnlyList<CameraSample> samples, int begins)
    {
        var (nodes, cameras, first) = (glb.List("nodes"), glb.List("cameras"), samples[0]);
        cameras.Add(new JsonObject { ["name"] = name, ["type"] = "perspective", ["perspective"] = new JsonObject { ["aspectRatio"] = 4 / 3.0, ["yfov"] = Radians(first.Fov), ["znear"] = 0.1, ["zfar"] = 1000 } });
        nodes.Add(new JsonObject { ["name"] = name, ["camera"] = cameras.Count - 1, ["translation"] = GlbParts.Json(first.Place), ["rotation"] = GlbParts.Json(first.Turn) });
        var times = glb.Add(Enumerable.Range(begins, samples.Count).Select(t => t / (float)SceneNames.AnimationSamplesPerSecond).ToArray(), 1, bounded: true);
        var animation = new JsonObject { ["name"] = name, ["channels"] = new JsonArray(), ["samplers"] = new JsonArray() };
        GlbParts.AddChannel(animation, nodes.Count - 1, GlbReader.Translation, times, glb.Add(GlbParts.Floats([.. samples.Select(s => s.Place)]), 3));
        GlbParts.AddChannel(animation, nodes.Count - 1, GlbReader.Rotation, times, glb.Add(GlbParts.Floats([.. samples.Select(s => s.Turn)]), 4));
        if (samples.All(s => s.Fov == first.Fov))
            return animation;
        var samplers = animation["samplers"]!.AsArray();
        animation["channels"]!.AsArray().Add(new JsonObject
        {
            ["sampler"] = samplers.Count,
            ["target"] = new JsonObject { ["path"] = "pointer", ["extensions"] = new JsonObject { [Pointer] = new JsonObject { ["pointer"] = LensOf(cameras.Count - 1) } } },
        });
        samplers.Add(new JsonObject { ["input"] = times, ["output"] = glb.Add(samples.Select(s => Radians(s.Fov)).ToArray(), 1), ["interpolation"] = "LINEAR" });
        glb.Root["extensionsUsed"] = new JsonArray(Pointer);
        return animation;
    }

    /// <summary>What names a camera's lens.</summary>
    internal static string LensOf(int camera) => $"/cameras/{camera}/perspective/yfov";

    private static float Radians(float degrees) => degrees * MathF.PI / 180;

    /// <summary>Reads a move's file. Anything else is an <see cref="InvalidDataException"/>, in words for the mod's author.</summary>
    public static CameraMove Read(byte[] glb) => OrdinaryModel.Guarded(() =>
    {
        if (!IsMove(OrdinaryModel.Open(glb).Root))
            throw new InvalidDataException("It hasn't been made ready for the game: bring in what Blender saved with the editor or mod bring, rather than copying it here.");
        using var file = GlbReader.Parse(glb);
        var animation = file.Root.GetProperty("animations")[0];
        var (channels, samplers) = (animation.GetProperty("channels").EnumerateArray().ToList(), animation.GetProperty("samplers"));
        var times = file.Floats(samplers[0].GetProperty("input").GetInt32());
        var (places, turns, lens) = (Of(GlbReader.Translation)!, Of(GlbReader.Rotation)!, Of("pointer"));
        var still = file.Root.GetProperty("cameras")[0].GetProperty("perspective").GetProperty("yfov").GetSingle();
        if (times.Length is 0 or > MostTicks || places.Length != 3 * times.Length || turns.Length != 4 * times.Length || lens is not null && lens.Length != times.Length)
            throw new FormatException();
        var samples = new CameraSample[times.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = new CameraSample(new Vector3(places[3 * i], places[3 * i + 1], places[3 * i + 2]), new Quaternion(turns[4 * i], turns[4 * i + 1], turns[4 * i + 2], turns[4 * i + 3]),
                // As it was before it was made radians of.
                MathF.Round((lens?[i] ?? still) * 180 / MathF.PI, 4));
        }
        List<string> notes = file.Root.GetProperty("asset").TryGetProperty("extras", out var extras) && extras.TryGetProperty("notes", out var said) ? [.. said.EnumerateArray().Select(n => n.GetString()!)] : [];
        return new CameraMove((int)MathF.Round(times[0] * SceneNames.AnimationSamplesPerSecond), samples, notes);

        float[]? Of(string path) => channels.Where(c => c.GetProperty("target").GetProperty("path").GetString() == path).Select(c => file.Floats(samplers[c.GetProperty("sampler").GetInt32()].GetProperty("output").GetInt32())).FirstOrDefault();
    });
}
